using System;
using System.Collections.Generic;

namespace RefereeGame.Core
{
    public sealed class Verdict
    {
        public Scenario Scenario;
        public Call Call;
        public Card Card;
        public bool TimedOut;
        /// <summary>부심과 상의했는지. 상의했다면 Original 값이 처음 판정이다.</summary>
        public bool Reviewed;
        public Call OriginalCall;
        public Card OriginalCard;
        public int Score;
        public bool Changed { get { return Reviewed && (Call != OriginalCall || Card != OriginalCard); } }
        /// <summary>이 판정으로 이득을 보는 쪽. 정답과는 무관하다.</summary>
        public Side Favoured { get { return Call == Call.Foul ? Side.Attack : Side.Defence; } }
        public Mood Mood { get { return !CallCorrect ? Mood.Angry : CardCorrect && !TimedOut ? Mood.Cheer : Mood.Murmur; } }
        public bool CallCorrect { get { return Call == Scenario.CorrectCall; } }
        /// <summary>이 판정을 내릴 때 해당 선수가 이미 받은 경고 수.</summary>
        public int PriorYellows;
        public Card CorrectCard { get { return Scenario.CardFor(PriorYellows); } }
        /// <summary>카드를 받은 쪽. 시뮬레이션 선언이면 공격수, 그 밖에는 수비수다.</summary>
        public Side Booked { get { return Call == Call.Simulation ? Side.Attack : Side.Defence; } }
        public bool CardCorrect { get { return Card == CorrectCard; } }
    }

    /// <summary>한 경기의 상태. 같은 입력에는 항상 같은 결과가 나온다(항의 발생만 시드 난수).</summary>
    public sealed class MatchSession
    {
        public readonly int LeagueIndex;
        public readonly League League;
        public readonly bool StreamerMode;
        public readonly List<Scenario> Scenarios;
        public readonly List<Verdict> Verdicts = new List<Verdict>();

        public int Index { get; private set; }
        public int Control { get; private set; }
        public int Crowd { get; private set; }
        public int ReplaysLeft { get; private set; }
        public int VarLeft { get; private set; }
        /// <summary>선언했지만 아직 확정하지 않은 판정.</summary>
        public Verdict Pending { get; private set; }

        readonly Random random;

        public MatchSession(int leagueIndex, bool streamerMode, int seed)
        {
            LeagueIndex = leagueIndex;
            League = League.All[leagueIndex];
            StreamerMode = streamerMode;
            random = new Random(seed);
            Scenarios = ScenarioFactory.Create(leagueIndex, random);
            Control = 70;
            Crowd = 20;
            ReplaysLeft = League.Replays;
            VarLeft = League.VarChecks;
        }

        public Scenario Current { get { return Scenarios[Index]; } }
        public bool Finished { get { return Index >= Scenarios.Count; } }

        public bool TryReplay()
        {
            if (StreamerMode) return true;
            if (ReplaysLeft <= 0) return false;
            ReplaysLeft--;
            Crowd = Clamp(Crowd + 4);   // 경기 지연
            return true;
        }

        public bool TryVar()
        {
            if (VarLeft <= 0) return false;
            VarLeft--;
            Crowd = Clamp(Crowd + 8);
            return true;
        }

        /// <summary>판정을 선언한다. 점수와 수치는 Confirm 전까지 바뀌지 않는다.</summary>
        public Verdict Decide(Call call, Card card, bool timedOut = false)
        {
            Pending = new Verdict { Scenario = Current, Call = call, Card = card, TimedOut = timedOut, PriorYellows = YellowsNow };
            return Pending;
        }

        /// <summary>카드 대상 선수의 번호. 앞의 선수가 퇴장당하면 다음 번호가 그 역할을 맡는다.</summary>
        static readonly int[] AttackerNumbers = { 9, 8, 6, 3 }, DefenderNumbers = { 4, 10, 8, 7 };

        public int NumberOf(Side side)
        {
            return (side == Side.Attack ? AttackerNumbers : DefenderNumbers)[SentOff(side)];
        }

        /// <summary>내가 퇴장시킨 인원. 바꿔 세울 선수가 있는 3명까지만 센다.</summary>
        public int SentOff(Side side)
        {
            int yellows, sentOff;
            Tally(side, out yellows, out sentOff);
            return sentOff;
        }

        readonly int[] openOff = new int[2];

        /// <summary>일반 진행 중 몸싸움에서 카드를 받아 경기에서 빠지는 선수를 센다. 장면 판정의 퇴장과 함께 3명까지 센다.</summary>
        public void DismissOpenPlay(Side side) { openOff[(int)side]++; }

        /// <summary>지금 장면의 선수가 앞서 내가 준 경고 수.</summary>
        public int YellowsNow
        {
            get
            {
                if (!Current.CardsApply) return 0;
                int yellows, sentOff;
                Tally(Current.Offender, out yellows, out sentOff);
                return yellows;
            }
        }

        // 퇴장 카드를 받거나 경고가 두 번 쌓이면 그 선수는 나가고, 다음 선수의 경고는 0부터 센다.
        void Tally(Side side, out int yellows, out int sentOff)
        {
            // 일반 진행 중 몸싸움에서 퇴장당한 선수가 먼저 쌓여 있다.
            yellows = 0;
            sentOff = Math.Min(openOff[(int)side], DefenderNumbers.Length - 1);
            foreach (var v in Verdicts)
            {
                if (v.Card == Card.None || v.Booked != side) continue;
                if (v.Card == Card.Yellow && ++yellows < 2) continue;
                yellows = 0;
                sentOff = Math.Min(sentOff + 1, DefenderNumbers.Length - 1);
            }
        }
        /// <summary>경고 누적까지 따진 지금 장면의 정답 카드.</summary>
        public Card CorrectCardNow { get { return Current.CardFor(YellowsNow); } }

        /// <summary>판정이 맞아도 항의는 올 수 있고, 틀려도 없을 수 있다. 페널티킥에는 반드시 온다.</summary>
        public bool RollProtest(Verdict v)
        {
            if (v.Scenario.InBox && v.Call == Call.Foul) return true;
            int chance = League.ProtestBase + Crowd / 4;
            if (!v.CallCorrect) chance += 30;
            if (v.Card != Card.None) chance += 15;
            if (v.Scenario.InBox && v.Call != Call.PlayOn) chance += 10;
            if (v.Scenario.Protester == Temper.Hothead) chance += 15;
            if (v.Scenario.Protester == Temper.Calm) chance -= 15;
            return random.Next(100) < Math.Min(95, Math.Max(0, chance));
        }

        /// <summary>
        /// 부심·대기심과 무전으로 상의한다. 돌려주는 값은 두 사람의 의견이며 틀릴 수도 있다.
        /// 상위 리그일수록 장면이 미묘해 의견이 덜 정확하다.
        /// </summary>
        public Call[] Consult()
        {
            if (Pending == null || Pending.Reviewed) throw new InvalidOperationException("상의할 판정이 없습니다.");
            Pending.Reviewed = true;
            Pending.OriginalCall = Pending.Call;
            Pending.OriginalCard = Pending.Card;
            Crowd = Clamp(Crowd + 6);   // 경기 지연
            return new[] { Opinion(), Opinion() };
        }

        Call Opinion()
        {
            var truth = Current.CorrectCall;
            if (random.Next(100) < 80 - LeagueIndex * 7) return truth;
            switch (Current.Incident)
            {
                case Incident.Offside:
                case Incident.Onside: return truth == Call.Offside ? Call.PlayOn : Call.Offside;
                case Incident.Handball:
                case Incident.NaturalArm: return truth == Call.Foul ? Call.PlayOn : Call.Foul;
                default: return truth == Call.PlayOn ? Call.Foul : Call.PlayOn;
            }
        }

        /// <summary>상의한 뒤 판정을 바꾼다.</summary>
        public void Revise(Call call, Card card)
        {
            if (Pending == null || !Pending.Reviewed) throw new InvalidOperationException("상의한 뒤에만 바꿀 수 있습니다.");
            Pending.Call = call;
            Pending.Card = card;
        }

        /// <summary>판정을 확정하고 점수와 수치에 반영한다.</summary>
        public Verdict Confirm()
        {
            if (Pending == null) throw new InvalidOperationException("확정할 판정이 없습니다.");
            var v = Pending;
            Pending = null;
            v.Score = (v.CallCorrect ? 70 : 0) + (v.CallCorrect && v.CardCorrect ? 30 : 0);
            Verdicts.Add(v);

            if (v.Score == 100) Control = Clamp(Control + 5);
            else if (v.CallCorrect) Control = Clamp(Control - 4);
            else
            {
                Control = Clamp(Control - 12);
                Crowd = Clamp(Crowd + 12);
            }
            if (v.TimedOut) Control = Clamp(Control - 5);
            return v;
        }

        public void Next()
        {
            Index++;
            Crowd = Clamp(Crowd - 3);
        }

        public int Accuracy
        {
            get
            {
                if (Verdicts.Count == 0) return 0;
                int sum = 0;
                foreach (var v in Verdicts) sum += v.Score;
                return sum / Verdicts.Count;
            }
        }

        public int Rating { get { return (Accuracy * 8 + Control * 2) / 10; } }
        public bool Promoted { get { return Finished && Rating >= League.PassRating; } }

        static int Clamp(int value) { return Math.Max(0, Math.Min(100, value)); }
    }
}
