using System;
using System.Collections.Generic;

namespace RefereeGame.Core
{
    public enum Stage
    {
        Intro,        // 팀 소개
        CoinToss,     // 동전 던지기
        Kickoff,      // 선수 위치를 확인하고 킥오프 휘슬을 분다
        OpenPlay,     // 일반 진행: 시계가 빠르게 흐른다
        Scene,        // 판정 장면
        Goal,         // 득점: 심판의 득점 인정을 기다린다
        Out,          // 공이 나갔다: 재개 방법을 판정한다
        Penalty,      // 페널티킥: 심판의 휘슬 뒤에 찬다
        Injury,       // 선수가 쓰러졌다: 치료와 교체를 마치면 재개 휘슬을 분다
        Challenge,    // 몸싸움 뒤 경기가 멈췄다: 파울인지 정상인지 판정한다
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

        /// <summary>동전 던지기: 홍룡 주장이 부른 면과 실제로 나온 면.</summary>
        public bool CalledHeads { get; private set; }
        public bool Heads { get; private set; }
        public bool Tossed { get; private set; }
        public Side TossWinner { get { return CalledHeads == Heads ? Side.Attack : Side.Defence; } }
        /// <summary>이긴 팀이 킥오프를 골랐는가. 아니면 진영을 골랐고 상대가 킥오프한다.</summary>
        public bool WinnerTakesKickoff { get; private set; }
        /// <summary>지금 하프에 킥오프하는 팀. Attack이 홍룡이다. 후반은 반대 팀이다.</summary>
        public Side KickoffTeam
        {
            get
            {
                // 득점 뒤에는 실점한 팀이 찬다.
                if (AfterGoal) return Other(Scorer);
                var first = WinnerTakesKickoff ? TossWinner : Other(TossWinner);
                return Half == 1 ? first : Other(first);
            }
        }
        /// <summary>킥오프를 기다리는데 상대 선수가 센터서클 안에 있다.</summary>
        public bool Encroaching { get; private set; }

        /// <summary>마지막으로 득점한 팀.</summary>
        public Side Scorer { get; private set; }
        /// <summary>득점 인정부터 재킥오프까지.</summary>
        public bool AfterGoal { get; private set; }

        /// <summary>득점을 인정하고 선수들을 중앙으로 돌려보낸다.</summary>
        public void ConfirmGoal()
        {
            Require(Stage.Goal);
            EnterKickoff();
        }

        void Scored(Side side)
        {
            if (side == Side.Attack) Home++;
            else Away++;
            stoppages++;
            Scorer = side;
            AfterGoal = true;
            Stage = Stage.Goal;
        }

        static Side Other(Side side) { return side == Side.Attack ? Side.Defence : Side.Attack; }

        readonly Random random;
        float fromMinute, toMinute;
        int stoppages;
        bool addedAnnounced;
        int awayGoalAt = -1;   // 이 일반 진행에서 원정 팀이 득점하면 1

        /// <summary>지금(또는 직전) 공이 나간 상황.</summary>
        public OutOfPlay Out { get; private set; }
        public int OutCalls { get; private set; }
        public int OutCorrect { get; private set; }
        readonly Random outRandom;
        bool outPending;

        void RollOut()
        {
            Out = new OutOfPlay
            {
                GoalLine = outRandom.Next(100) < 45,
                Defending = outRandom.Next(2) == 0 ? Side.Attack : Side.Defence,
                Kicker = outRandom.Next(2) == 0 ? Side.Attack : Side.Defence,
                Deflected = outRandom.Next(100) < 45,
            };
            Stage = Stage.Out;
        }

        /// <summary>재개 방법을 판정하고 경기를 잇는다. 평점에는 넣지 않고 따로 센다.</summary>
        public void JudgeOut(Restart call)
        {
            Require(Stage.Out);
            if (!Out.Allows(call)) throw new InvalidOperationException("그 라인에서는 할 수 없는 재개입니다: " + call);
            OutCalls++;
            if (call == Out.Correct) OutCorrect++;
            string team = Out.TeamFor(call) == Side.Attack ? "홍룡 FC" : "청해 FC";
            string how = call == Restart.Corner ? "코너킥" : call == Restart.GoalKick ? "골킥" : "스로인";
            Event = team + " " + how + "으로 재개";
            Stage = Stage.OpenPlay;
        }

        // ── 몸싸움 판정 ──
        /// <summary>몸싸움 판정 횟수와 정확한 횟수. 평점에는 넣지 않고 따로 센다.</summary>
        public int ChallengeCalls { get; private set; }
        public int ChallengeCorrect { get; private set; }
        /// <summary>지금 판정할 몸싸움. 공을 뺏은 쪽이 Winner, 뺏긴 쪽이 Loser다.</summary>
        public DuelEvent Challenge { get; private set; }
        public Side ChallengeTeam { get; private set; }   // 공을 뺏은 팀
        /// <summary>직전 판정이 맞았는가.</summary>
        public bool ChallengeRight { get; private set; }
        /// <summary>일반 진행 구간을 연 횟수. 구간마다 몸싸움이 달라지게 하는 데 쓴다.</summary>
        public int Bridge { get; private set; }
        readonly Random challengeRandom;
        int challengesInBridge;
        float lastChallengeAt;
        /// <summary>이 구간부터는 몸싸움 판정이 한 번도 없었으면 만나는 첫 몸싸움을 반드시 묻는다.</summary>
        const int GuaranteeBridge = 3;

        /// <summary>파울이면 알맞은 카드. 경고가 이미 있는 선수의 파울은 퇴장이 정답이다(경고 누적).</summary>
        public Card ChallengeCorrectCard { get; private set; }
        public bool ChallengeAccumulated { get; private set; }
        /// <summary>반칙한 선수가 퇴장 카드를 받으면 실제로 경기에서 빠질 수 있는가.</summary>
        public bool ChallengeCanDismiss { get; private set; }
        public bool ChallengeCallRight { get; private set; }
        public bool ChallengeCardRight { get; private set; }
        /// <summary>직전 판정으로 실제 적용된 카드.</summary>
        public Card ChallengeApplied { get; private set; }
        /// <summary>직전 판정으로 경기에서 빠진 선수의 일반 진행 자리. 없으면 -1.</summary>
        public int ChallengeDismissedSlot { get; private set; }
        readonly int[] openYellows = new int[OpenPlaySim.Count];

        /// <summary>보고서에 싣는 몸싸움 판정 한 건.</summary>
        public struct ChallengeRecord
        {
            public string Clock;
            public Side Team;          // 공을 뺏은 팀
            public DuelKind Kind;
            public bool Foul;          // 실제로 파울이었나
            public Card CorrectCard;
            public bool Accumulated;
            public bool Call;          // 내 판정(파울이면 true)
            public Card Card;          // 내가 준 카드
            public Card Applied;       // 실제 적용된 카드
            public bool Dismissed;
            public bool Right;
        }
        readonly List<ChallengeRecord> challengeLog = new List<ChallengeRecord>();
        public IList<ChallengeRecord> ChallengeLog { get { return challengeLog; } }

        /// <summary>일반 진행 중 몸싸움이 끝났다. 휘슬을 불 상황이면 경기를 멈추고 true. 한 구간에 한 번까지다.</summary>
        public bool OfferChallenge(DuelEvent duel)
        {
            if (Stage != Stage.OpenPlay || !Challenges) return false;
            // 긴 구간(20초 이상)에서는 한 번 더 낼 수 있다. 두 번 사이는 8초 이상 벌린다.
            int allowed = BridgeSeconds >= 20f ? 2 : 1;
            if (challengesInBridge >= allowed || (challengesInBridge > 0 && Elapsed < lastChallengeAt + 8f)) return false;
            if (Elapsed < 2.5f || Elapsed > BridgeSeconds - 3.5f) return false;
            // 파울과 정상이 비슷하게 섞이도록 묻는다. 다만 세 번째 구간부터는 아직 한 번도 묻지 않았다면 무조건 묻는다(경기당 최소 1회).
            bool none = challengeLog.Count == 0;
            if (!(none && Bridge >= GuaranteeBridge) && challengeRandom.Next(100) >= 75) return false;
            challengesInBridge++;
            lastChallengeAt = Elapsed;
            Challenge = duel;
            ChallengeTeam = duel.Winner < Tactic.Size ? Side.Attack : Side.Defence;
            ChallengeCanDismiss = OpenPlaySim.CanBeDismissed(duel.Winner);
            // 빼낼 수 없는 선수는 경고까지만 준다. 이미 경고가 있는 선수의 또 한 번의 경고는 퇴장이다(경고 누적).
            var card = duel.Foul ? duel.Card : Card.None;
            if (card == Card.Red && !ChallengeCanDismiss) card = Card.Yellow;
            ChallengeAccumulated = false;
            if (card == Card.Yellow && ChallengeCanDismiss && openYellows[duel.Winner] >= 1)
            {
                card = Card.Red;
                ChallengeAccumulated = true;
            }
            ChallengeCorrectCard = card;
            Event = (ChallengeTeam == Side.Attack ? "홍룡 FC" : "청해 FC") + " 선수와 상대 선수가 부딪혔습니다.";
            Stage = Stage.Challenge;
            return true;
        }

        /// <summary>몸싸움을 파울(카드 포함)로 보는지 정상으로 보는지 정하고 경기를 잇는다. 카드는 파울일 때만 뜻이 있다.</summary>
        public void JudgeChallenge(bool foul, Card card = Card.None)
        {
            Require(Stage.Challenge);
            if (!foul) card = Card.None;
            ChallengeCalls++;
            ChallengeCallRight = foul == Challenge.Foul;
            ChallengeCardRight = !foul || card == ChallengeCorrectCard;
            ChallengeRight = ChallengeCallRight && ChallengeCardRight;
            if (ChallengeRight) ChallengeCorrect++;
            var record = new ChallengeRecord
            {
                Clock = Clock,
                Team = ChallengeTeam,
                Kind = Challenge.Kind,
                Foul = Challenge.Foul,
                CorrectCard = ChallengeCorrectCard,
                Accumulated = ChallengeAccumulated,
                Call = foul,
                Card = card,
                Right = ChallengeRight,
            };
            string team = ChallengeTeam == Side.Attack ? "홍룡 FC" : "청해 FC";
            string fouled = ChallengeTeam == Side.Attack ? "청해 FC" : "홍룡 FC";
            ChallengeApplied = Card.None;
            ChallengeDismissedSlot = -1;
            if (foul)
            {
                stoppages++;
                string how = "";
                if (card != Card.None)
                {
                    stoppages++;
                    int winner = Challenge.Winner;
                    // 부른 카드가 경고라도 두 번째 경고면 퇴장이다. 빼낼 수 없는 선수의 퇴장은 경고로 줄어든다.
                    if (card == Card.Yellow && ++openYellows[winner] >= 2 && ChallengeCanDismiss) card = Card.Red;
                    if (card == Card.Red && !ChallengeCanDismiss) card = Card.Yellow;
                    if (card == Card.Red)
                    {
                        openYellows[winner] = 0;
                        Session.DismissOpenPlay(ChallengeTeam);
                        ChallengeDismissedSlot = winner;
                    }
                    ChallengeApplied = card;
                    how = card == Card.Red ? ", 퇴장" : ", 경고";
                }
                Event = team + " 파울" + how + ", " + fouled + " 프리킥으로 재개";
            }
            else Event = "정상적인 몸싸움, 경기 속개";
            record.Applied = ChallengeApplied;
            record.Dismissed = ChallengeDismissedSlot >= 0;
            challengeLog.Add(record);
            Stage = Stage.OpenPlay;
        }

        /// <summary>이 경기에서 몸싸움 판정을 낼 것인가. 부상 설정과 함께 켠다.</summary>
        public bool Challenges { get { return Injuries; } }

        // ── 부상과 교체 ──
        /// <summary>한 팀이 교체할 수 있는 인원.</summary>
        public const int MaxSubstitutes = 3;
        /// <summary>부상이 날 수 있는 선수는 팀마다 세 명(교체 대상 자리 번호 0~2)이다.</summary>
        public const int InjurySlots = 3;
        public Side InjuredTeam { get; private set; }
        public int InjuredSlot { get; private set; }
        public int HomeSubstitutes { get; private set; }
        public int AwaySubstitutes { get; private set; }
        /// <summary>이 경기에서 부상과 교체를 낼 것인가. 끄면 경기 진행이 이전과 같다.</summary>
        public readonly bool Injuries;
        readonly Random injuryRandom;
        bool injuryPending;

        /// <summary>부상 선수가 생겼다. 팀과 자리를 정하고 경기를 멈춘다.</summary>
        void RollInjury()
        {
            InjuredTeam = injuryRandom.Next(2) == 0 ? Side.Attack : Side.Defence;
            // 교체를 다 쓴 팀이면 상대 팀의 선수가 쓰러진다.
            if (Substitutes(InjuredTeam) >= MaxSubstitutes) InjuredTeam = Other(InjuredTeam);
            InjuredSlot = injuryRandom.Next(InjurySlots);
            Event = (InjuredTeam == Side.Attack ? "홍룡 FC" : "청해 FC") + " 선수가 쓰러졌습니다.";
            Stage = Stage.Injury;
        }

        public int Substitutes(Side team) { return team == Side.Attack ? HomeSubstitutes : AwaySubstitutes; }

        /// <summary>치료를 마치고 교체를 한 뒤 휘슬로 경기를 잇는다. 치료와 교체에 쓴 시간은 추가시간이 된다.</summary>
        public void ResumeAfterInjury()
        {
            Require(Stage.Injury);
            if (InjuredTeam == Side.Attack) HomeSubstitutes++;
            else AwaySubstitutes++;
            stoppages += 2;
            Event = (InjuredTeam == Side.Attack ? "홍룡 FC" : "청해 FC") + " 선수 교체 뒤 경기 재개";
            Stage = Stage.OpenPlay;
        }

        public MatchFlow(MatchSession session, int seed, bool injuries = false)
        {
            Session = session;
            Injuries = injuries;
            injuryRandom = new Random(seed ^ 0x1badf00d);
            challengeRandom = new Random(seed ^ 0x7e57ab1e);
            random = new Random(seed ^ 0x5f3759);
            outRandom = new Random(seed ^ 0x2468ace);
            int count = session.Scenarios.Count;
            // 장면 사이와 전후반 끝의 구간 수는 장면 수 + 2
            float rest = TargetSeconds - 90f - count * SceneSeconds;
            BridgeSeconds = Math.Max(12f, Math.Min(35f, rest / (count + 2)));
            Half = 1;
            Stage = Stage.Intro;
        }

        /// <summary>팀 소개를 마치고 주장들을 부른다.</summary>
        public void CallCaptains()
        {
            Require(Stage.Intro);
            CalledHeads = random.Next(2) == 0;
            Stage = Stage.CoinToss;
        }

        public void TossCoin()
        {
            Require(Stage.CoinToss);
            if (Tossed) throw new InvalidOperationException("동전은 한 번만 던집니다.");
            Heads = random.Next(2) == 0;
            WinnerTakesKickoff = random.Next(2) == 0;
            Tossed = true;
        }

        /// <summary>선수들을 킥오프 위치로 보낸다.</summary>
        public void TakePositions()
        {
            Require(Stage.CoinToss);
            if (!Tossed) throw new InvalidOperationException("동전을 먼저 던지세요.");
            EnterKickoff();
        }

        void EnterKickoff()
        {
            Stage = Stage.Kickoff;
            Event = null;
            Encroaching = random.Next(100) < 40;
        }

        /// <summary>선수 위치를 정리시킨다. 실제로 잘못 선 선수가 있었으면 true.</summary>
        public bool ClearPlayers()
        {
            Require(Stage.Kickoff);
            bool was = Encroaching;
            Encroaching = false;
            Event = was ? "센터서클 안의 선수를 내보냈습니다." : "모두 제자리에 있습니다.";
            return was;
        }

        int HalfEnd { get { return Half * 45; } }
        bool SceneLeftInHalf { get { return !Session.Finished && Session.Current.Minute <= HalfEnd; } }

        /// <summary>지금의 경기 시각(분).</summary>
        public float Minute
        {
            get
            {
                if (Stage == Stage.Intro || Stage == Stage.CoinToss || (Stage == Stage.Kickoff && !AfterGoal)) return (Half - 1) * 45;
                if (Stage == Stage.Scene) return Session.Current.Minute;
                if (Stage == Stage.OpenPlay || Stage == Stage.Out || Stage == Stage.Injury || Stage == Stage.Challenge || Stage == Stage.Goal || Stage == Stage.Penalty || Stage == Stage.Kickoff) return fromMinute + (toMinute - fromMinute) * Math.Min(1f, Elapsed / BridgeSeconds);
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
                // 위치가 잘못된 채 시작하면 킥오프를 다시 해야 한다.
                if (Encroaching)
                {
                    Encroaching = false;
                    Event = "상대 선수가 센터서클 안에 있었습니다. 킥오프를 다시 합니다.";
                    return;
                }
                if (AfterGoal)
                {
                    // 득점 전에 흐르던 구간을 이어서 진행한다.
                    AfterGoal = false;
                    Event = "경기 재개";
                    Stage = Stage.OpenPlay;
                    return;
                }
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
            EnterKickoff();
        }

        /// <summary>일반 진행을 dt초만큼 흘린다.</summary>
        public void Tick(float dt)
        {
            if (Stage != Stage.OpenPlay) return;
            Elapsed += dt;
            if (outPending && Elapsed >= BridgeSeconds * 0.35f)
            {
                outPending = false;
                RollOut();
                return;
            }
            if (injuryPending && Elapsed >= BridgeSeconds * 0.5f)
            {
                injuryPending = false;
                RollInjury();
                return;
            }
            if (awayGoalAt == 1 && Elapsed >= BridgeSeconds * 0.6f)
            {
                awayGoalAt = -1;
                Event = "청해 FC 역습 득점!";
                Scored(Side.Defence);
                return;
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

            int minute = Session.Current.Minute;
            Session.Next();
            Open(minute);

            Event = null;
            bool inBox = verdict.Scenario.InBox;
            if (inBox && verdict.Call == Call.Foul)
            {
                PenaltyScored = random.Next(100) < 75;
                Event = "페널티킥";
                Stage = Stage.Penalty;
            }
            else if (inBox && verdict.Call == Call.PlayOn && random.Next(100) < 30)
            {
                Event = "이어진 슛이 골! 홍룡 FC 득점";
                Scored(Side.Attack);
            }
        }

        /// <summary>이번 페널티킥이 들어가는가. 화면이 장면을 고를 때 쓴다.</summary>
        public bool PenaltyScored { get; private set; }

        /// <summary>찬 결과를 경기에 반영한다. 들어갔으면 득점 인정 단계, 아니면 일반 진행.</summary>
        public void TakePenalty()
        {
            Require(Stage.Penalty);
            if (PenaltyScored)
            {
                Event = "페널티킥 성공! 홍룡 FC 득점";
                Scored(Side.Attack);
            }
            else
            {
                Event = "페널티킥 실축";
                Stage = Stage.OpenPlay;
            }
        }

        void Open(float from)
        {
            fromMinute = from;
            if (addedAnnounced) toMinute = HalfEnd + Added;
            else toMinute = SceneLeftInHalf ? Session.Current.Minute : HalfEnd;
            Elapsed = 0;
            challengesInBridge = 0;
            Bridge++;
            outPending = outRandom.Next(100) < 40;
            // 공이 나가는 구간에는 부상이 겹치지 않게 한다.
            injuryPending = Injuries && !outPending && injuryRandom.Next(100) < 14;
            awayGoalAt = random.Next(100) < 7 ? 1 : -1;
            Stage = Stage.OpenPlay;
        }

        void Require(Stage stage) { if (Stage != stage) throw new InvalidOperationException("지금은 할 수 없습니다: " + Stage); }
    }
}
