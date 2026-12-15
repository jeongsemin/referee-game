namespace RefereeGame.Core
{
    public enum Restart { HomeThrow, AwayThrow, Corner, GoalKick, FreeKick }

    /// <summary>
    /// 공이 라인 밖으로 나간 상황. 홈(홍룡)은 Side.Attack이고 +z 골을 공격한다.
    /// 한 선수가 찬 공이 상대에게 맞고 나갈 수 있어, 마지막에 누가 건드렸는지가 판정을 가른다.
    /// </summary>
    public sealed class OutOfPlay
    {
        /// <summary>골라인이면 true, 터치라인이면 false.</summary>
        public bool GoalLine;
        /// <summary>골라인일 때 그 골을 지키는 팀.</summary>
        public Side Defending;
        /// <summary>처음에 공을 찬 팀.</summary>
        public Side Kicker;
        /// <summary>상대 선수에게 맞고 방향이 바뀌었는가.</summary>
        public bool Deflected;

        public static Side Other(Side side) { return side == Side.Attack ? Side.Defence : Side.Attack; }

        public Side LastTouch { get { return Deflected ? Other(Kicker) : Kicker; } }

        public Restart Correct
        {
            get
            {
                if (GoalLine) return LastTouch == Defending ? Restart.Corner : Restart.GoalKick;
                return LastTouch == Side.Attack ? Restart.AwayThrow : Restart.HomeThrow;
            }
        }

        /// <summary>그 재개 방법으로 공을 갖게 되는 팀.</summary>
        public Side TeamFor(Restart restart)
        {
            switch (restart)
            {
                case Restart.HomeThrow: return Side.Attack;
                case Restart.AwayThrow: return Side.Defence;
                case Restart.Corner: return Other(Defending);
                default: return Defending;
            }
        }

        public bool Allows(Restart restart)
        {
            bool goalLineRestart = restart == Restart.Corner || restart == Restart.GoalKick;
            return goalLineRestart == GoalLine;
        }
    }
}
