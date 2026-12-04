using System;

namespace RefereeGame.Core
{
    public enum Step
    {
        Live,       // 경기 진행 중
        CardChoice, // 파울을 불고 카드를 고르는 중
        Protest,    // 선수의 항의·건의
        Review,     // 부심·대기심과 상의
        Done,
        FreeKick,   // 프리킥 위치를 잡고 휘슬을 기다린다
        Resumed,    // 프리킥으로 경기 재개
    }

    /// <summary>
    /// 끊김없이 이어지는 장면 하나: 태클 → (파울 / 노파울) → 역습 → 득점.
    /// 파울 선택지는 접촉 순간에만 열리고, 누르지 않으면 노파울이다.
    /// 파울이면 프리킥으로 경기를 잇는다. 판정은 확정(Done) 전에만 바꿀 수 있다.
    /// </summary>
    public sealed class PlaySequence
    {
        public const float WindowStart = 1.75f, WindowEnd = 2.9f;
        public const float StopTime = 2.9f;   // 휘슬 뒤 플레이가 멈추는 시점
        public const float GoalTime = 7.2f, EndTime = 8.6f;

        public readonly bool WasFoul;
        public Step Step { get; private set; }
        public bool CalledFoul { get; private set; }
        public Card Card { get; private set; }
        /// <summary>득점 뒤의 항의인지. false면 휘슬에 대한 항의다.</summary>
        public bool AfterGoal { get; private set; }
        public bool Reviewed { get; private set; }

        readonly Random random;

        public PlaySequence(int seed)
        {
            random = new Random(seed);
            WasFoul = random.Next(2) == 0;
        }

        public bool CanCallFoul(float t) { return Step == Step.Live && !CalledFoul && t >= WindowStart && t <= WindowEnd; }

        public bool CallFoul(float t)
        {
            if (!CanCallFoul(t)) return false;
            CalledFoul = true;
            return true;
        }

        /// <summary>플레이 시간을 알려 주면 멈출 곳에서 다음 단계로 넘어간다.</summary>
        public void Advance(float t)
        {
            if (Step != Step.Live) return;
            if (CalledFoul)
            {
                if (t >= StopTime) Step = Step.CardChoice;
            }
            else if (t >= EndTime)
            {
                // 득점은 결정적인 상황이라 항의가 자주 나온다.
                AfterGoal = true;
                Step = Roll(WasFoul ? 90 : 55) ? Step.Protest : Step.Done;
            }
        }

        public void ChooseCard(Card card)
        {
            Require(Step.CardChoice);
            Card = card;
            Step = Roll(WasFoul ? 25 : 65) ? Step.Protest : Step.Done;
        }

        public Call[] Consult()
        {
            Require(Step.Protest);
            Reviewed = true;
            Step = Step.Review;
            return new[] { Opinion(), Opinion() };
        }

        public void Keep()
        {
            Require(Step.Protest);
            Step = Step.Done;
        }

        public void FinalDecision(bool foul, Card card)
        {
            Require(Step.Review);
            CalledFoul = foul;
            Card = foul ? card : Card.None;
            Step = Step.Done;
        }

        /// <summary>파울로 확정된 장면만 프리킥으로 잇는다.</summary>
        public bool CanTakeFreeKick { get { return Step == Step.Done && CalledFoul; } }

        public void SetUpFreeKick()
        {
            if (!CanTakeFreeKick) throw new InvalidOperationException("프리킥 상황이 아닙니다: " + Step);
            Step = Step.FreeKick;
        }

        public void Whistle()
        {
            Require(Step.FreeKick);
            Step = Step.Resumed;
        }

        /// <summary>청해 FC의 점수. 파울이 선언되면 득점은 없거나 취소된다.</summary>
        public bool GoalCounts { get { return !CalledFoul; } }
        public bool Correct { get { return CalledFoul == WasFoul; } }
        public Card CorrectCard { get { return WasFoul ? Card.Yellow : Card.None; } }
        public Mood Mood { get { return !Correct ? Mood.Angry : Card == CorrectCard ? Mood.Cheer : Mood.Murmur; } }

        Call Opinion() { return (random.Next(100) < 75) == WasFoul ? Call.Foul : Call.PlayOn; }
        bool Roll(int chance) { return random.Next(100) < chance; }
        void Require(Step step) { if (Step != step) throw new InvalidOperationException("지금은 할 수 없습니다: " + Step); }
    }
}
