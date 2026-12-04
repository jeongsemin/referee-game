namespace RefereeGame.Core
{
    /// <summary>포지션. 속도와 가속, 뒷공간 침투 여부를 정한다.</summary>
    public enum Role { Fullback, CentreBack, Midfielder, Winger, Forward }

    /// <summary>
    /// 팀 전술(필드 플레이어 10명). 실제 구단이 아니라 유럽 상위 리그에서 흔히 보이는 유형이다.
    /// 거리는 m. side는 경기장의 x, forward는 상대 골 방향이 +이며 대형의 중심에서 잰다.
    /// </summary>
    public sealed class Tactic
    {
        public const int Size = 10;

        public string Name, ShortName, Formation;
        public Role[] Roles;
        public float[] AttackSide, AttackForward;   // 공을 가졌을 때의 자리
        public float[] DefendSide, DefendForward;   // 공을 뺏겼을 때의 자리
        public float AttackFollow, DefendFollow;    // 대형이 공을 따라 오르내리는 정도 (0~1)
        public float BallShift;                     // 수비 때 대형이 공 쪽으로 좁히는 정도
        public float DeepestLine, HighestLine;      // 수비 대형 중심이 머무는 범위
        public int Pressers;                        // 압박에 나서는 인원
        public float CounterPress;                  // 공을 잃은 직후 압박하는 시간(초)
        public float PressFrom;                     // 평소에는 공이 이 위치보다 앞이면 압박하지 않는다
        public float HoldTime;                      // 패스하기 전에 공을 갖는 시간
        public float PassSpeed;
        public int[] Passes;                        // 공격 한 번의 패스 순서(선수 번호 0~9). 다 돌면 상대가 끊는다.
        public bool RunInBehind;                    // 공을 뺏으면 공격수와 윙이 바로 뒷공간으로 뛴다

        /// <summary>점유 4-3-3: 라인을 올리고 윙을 넓게 벌려 짧게 돌리며, 잃으면 바로 압박한다.</summary>
        public static readonly Tactic Possession = new Tactic
        {
            Name = "점유 · 높은 라인 · 즉시 압박", ShortName = "점유 4-3-3", Formation = "4-3-3",
            // 왼풀백, 센터백, 센터백, 오른풀백, 수비형 미드필더, 미드필더, 미드필더, 왼윙, 공격수, 오른윙
            Roles = new[] { Role.Fullback, Role.CentreBack, Role.CentreBack, Role.Fullback, Role.Midfielder, Role.Midfielder, Role.Midfielder, Role.Winger, Role.Forward, Role.Winger },
            AttackSide = new[] { -13f, -5f, 7f, 15f, 1f, -6f, 8f, -17f, 1f, 19f },
            AttackForward = new[] { -3f, -11f, -11f, -3f, -6f, 3f, 3f, 9f, 11f, 9f },
            DefendSide = new[] { -10f, -3f, 5f, 12f, 1f, -4f, 6f, -10f, 1f, 12f },
            DefendForward = new[] { -6f, -8f, -8f, -6f, -2f, 2f, 2f, 6f, 8f, 6f },
            AttackFollow = 0.85f, DefendFollow = 0.85f, BallShift = 0.3f, DeepestLine = -13f, HighestLine = 11f,
            Pressers = 3, CounterPress = 5f, PressFrom = 4f, HoldTime = 0.7f, PassSpeed = 12f,
            Passes = new[] { 5, 1, 2, 6, 3, 6, 4, 0, 7, 5, 8, 9 },
        };

        /// <summary>블록 4-4-2: 자기 진영에 두 줄로 촘촘히 서고, 뺏으면 긴 패스로 뒷공간을 노린다.</summary>
        public static readonly Tactic CounterBlock = new Tactic
        {
            Name = "두 줄 블록 · 직선 역습", ShortName = "블록 4-4-2", Formation = "4-4-2",
            // 왼풀백, 센터백, 센터백, 오른풀백, 왼미드필더, 미드필더, 미드필더, 오른미드필더, 공격수, 공격수
            Roles = new[] { Role.Fullback, Role.CentreBack, Role.CentreBack, Role.Fullback, Role.Winger, Role.Midfielder, Role.Midfielder, Role.Winger, Role.Forward, Role.Forward },
            AttackSide = new[] { -11f, -4f, 6f, 13f, -15f, -3f, 5f, 17f, -3f, 6f },
            AttackForward = new[] { -6f, -10f, -10f, -6f, 6f, -2f, -3f, 6f, 12f, 14f },
            DefendSide = new[] { -8f, -2.5f, 4.5f, 10f, -8f, -2.5f, 4.5f, 10f, -1.5f, 3.5f },
            DefendForward = new[] { -6f, -7f, -7f, -6f, 0f, -1f, -1f, 0f, 7f, 7f },
            AttackFollow = 0.55f, DefendFollow = 0.4f, BallShift = 0.5f, DeepestLine = -15f, HighestLine = -2f,
            Pressers = 1, CounterPress = 0f, PressFrom = -2f, HoldTime = 0.45f, PassSpeed = 19f,
            Passes = new[] { 5, 8, 7, 9 },
            RunInBehind = true,
        };

        public static Tactic Of(Side side) { return side == Side.Attack ? Possession : CounterBlock; }
    }
}
