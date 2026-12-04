using System;

namespace RefereeGame.Core
{
    public enum Stage
    {
        Kickoff,      // 심판의 킥오프 휘슬을 기다린다
        OpenPlay,     // 일반 진행: 시계가 빠르게 흐른다
        Scene,        // 판정 장면
        HalfWhistle,  // 추가시간까지 끝나 종료 휘슬을 기다린다
        HalfTime,
        FullTime,
    }

    /// <summary>
    /// 한 경기의 뼈대: 킥오프 → 전반 장면들 → 하프타임 → 후반 장면들 → 종료.
    /// 판정 점수는 MatchSession이, 시계·득점·추가시간은 여기서 맡는다.
    /// 홈(홍룡)이 판정 장면의 공격 팀이다.
    /// </summary>
    public sealed class MatchFlow
    {
        /// <summary>한 판의 목표 길이(초). 10~15분 범위의 가운데보다 조금 아래.</summary>
        public const float TargetSeconds = 720f;
        /// <summary>장면 하나(위치 선택·재생·판정·항의)에 걸린다고 보는 시간.</summary>
        public const float SceneSeconds = 38f;

        public readonly MatchSession Session;
        public Stage Stage { get; private set; }
        public int Half { get; private set; }
        public int Home { get; private set; }
        public int Away { get; private set; }
        public int Added { get; private set; }
        /// <summary>직전에 일어난 일. 일반 진행 화면의 자막.</summary>
        public string Event { get; private set; }
        /// <summary>일반 진행 구간 하나의 길이(초).</summary>
        public readonly float BridgeSeconds;
        public float Elapsed { get; private set; }

        readonly Random random;
        float fromMinute, toMinute;
        int stoppages;
        bool addedAnnounced;
        int awayGoalAt = -1;   // 이 일반 진행에서 원정 팀이 득점하면 1

        public MatchFlow(MatchSession session, int seed)
        {
            Session = session;
            random = new Random(seed ^ 0x5f3759);
            int count = session.Scenarios.Count;
            // 장면 사이와 전후반 끝의 구간 수는 장면 수 + 2
            float rest = TargetSeconds - 90f - count * SceneSeconds;
            BridgeSeconds = Math.Max(12f, Math.Min(35f, rest / (count + 2)));
            Half = 1;
            Stage = Stage.Kickoff;
        }

        int HalfEnd { get { return Half * 45; } }
        bool SceneLeftInHalf { get { return !Session.Finished && Session.Current.Minute <= HalfEnd; } }

        /// <summary>지금의 경기 시각(분).</summary>
        public float Minute
        {
            get
            {
                if (Stage == Stage.Kickoff) return (Half - 1) * 45;
                if (Stage == Stage.Scene) return Session.Current.Minute;
                if (Stage == Stage.OpenPlay) return fromMinute + (toMinute - fromMinute) * Math.Min(1f, Elapsed / BridgeSeconds);
                return toMinute;
            }
        }

        /// <summary>"전반 12'" 또는 추가시간이면 "전반 45+2'".</summary>
        public string Clock
        {
            get
            {
                int minute = (int)Minute;
                string half = Half == 1 ? "전반 " : "후반 ";
                return minute > HalfEnd ? half + HalfEnd + "+" + (minute - HalfEnd) + "'" : half + minute + "'";
            }
        }

        /// <summary>킥오프 또는 전·후반 종료 휘슬.</summary>
        public void Whistle()
        {
            if (Stage == Stage.Kickoff)
            {
                Event = Half == 1 ? "전반 시작" : "후반 시작";
                Open((Half - 1) * 45);
            }
            else if (Stage == Stage.HalfWhistle)
            {
                Event = Half == 1 ? "전반 종료" : "경기 종료";
                Stage = Half == 1 ? Stage.HalfTime : Stage.FullTime;
            }
            else throw new InvalidOperationException("휘슬을 불 때가 아닙니다: " + Stage);
        }

        public void StartSecondHalf()
        {
            Require(Stage.HalfTime);
            Half = 2;
            stoppages = 0;
            Added = 0;
            addedAnnounced = false;
            Stage = Stage.Kickoff;
        }

        /// <summary>일반 진행을 dt초만큼 흘린다.</summary>
        public void Tick(float dt)
        {
            if (Stage != Stage.OpenPlay) return;
            Elapsed += dt;
            if (awayGoalAt == 1 && Elapsed >= BridgeSeconds * 0.6f)
            {
                awayGoalAt = -1;
                Away++;
                stoppages++;
                Event = "청해 FC 역습 득점!";
            }
            if (Elapsed < BridgeSeconds) return;

            if (SceneLeftInHalf) Stage = Stage.Scene;
            else if (!addedAnnounced)
            {
                // 45분이 지나면 추가시간을 알리고 그만큼 더 진행한다.
                addedAnnounced = true;
                Added = Math.Max(1, Math.Min(6, 1 + stoppages / 2));
                Event = "추가시간 " + Added + "분";
                Open(HalfEnd);
            }
            else Stage = Stage.HalfWhistle;
        }

        /// <summary>판정이 확정된 장면을 닫고 경기를 잇는다.</summary>
        public void ResolveScene(Verdict verdict)
        {
            Require(Stage.Scene);
            if (verdict.Card != Card.None) stoppages++;
            if (verdict.Reviewed) stoppages++;

            Event = null;
            bool inBox = verdict.Scenario.InBox;
            if (inBox && verdict.Call == Call.Foul) Goal(75, "페널티킥 성공! 홍룡 FC 득점", "페널티킥 실축");
            else if (inBox && verdict.Call == Call.PlayOn) Goal(30, "이어진 슛이 골! 홍룡 FC 득점", null);

            int minute = Session.Current.Minute;
            Session.Next();
            Open(minute);
        }

        void Goal(int chance, string scored, string missed)
        {
            if (random.Next(100) < chance)
            {
                Home++;
                stoppages++;
                Event = scored;
            }
            else Event = missed;
        }

        void Open(float from)
        {
            fromMinute = from;
            if (addedAnnounced) toMinute = HalfEnd + Added;
            else toMinute = SceneLeftInHalf ? Session.Current.Minute : HalfEnd;
            Elapsed = 0;
            awayGoalAt = random.Next(100) < 7 ? 1 : -1;
            Stage = Stage.OpenPlay;
        }

        void Require(Stage stage) { if (Stage != stage) throw new InvalidOperationException("지금은 할 수 없습니다: " + Stage); }
    }
}
