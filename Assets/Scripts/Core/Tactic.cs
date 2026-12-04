namespace RefereeGame.Core
{
    /// <summary>역할. 팀 안의 선수 번호 0~3과 같은 순서다.</summary>
    public enum Role { Forward, Midfielder, Defender, Winger }

    /// <summary>
    /// 팀 전술. 실제 구단이 아니라 유럽 상위 리그에서 흔히 보이는 유형을 4대4 규모로 줄인 것이다.
    /// 거리는 m. forward는 상대 골 방향이 +이고, 배열은 Role 순서다.
    /// </summary>
    public sealed class Tactic
    {
        public string Name, ShortName;
        public float[] AttackSide, AttackForward;   // 공을 가졌을 때의 자리 (공의 앞뒤 위치에 더한다)
        public float[] DefendSide, DefendForward;   // 공을 뺏겼을 때의 자리
        public float AttackFollow, DefendFollow;    // 대형이 공을 따라 오르내리는 정도 (0~1)
        public float BallShift;                     // 수비 때 대형이 공 쪽으로 좁히는 정도
        public float DeepestLine, HighestLine;      // 수비 대형이 머무는 범위
        public int Pressers;                        // 압박에 나서는 인원
        public float CounterPress;                  // 공을 잃은 직후 압박하는 시간(초)
        public float PressFrom;                     // 평소에는 공이 이 위치보다 앞(상대 골 쪽)이면 압박하지 않는다
        public float HoldTime;                      // 패스하기 전에 공을 갖는 시간
        public float PassSpeed;
        public Role[] Passes;                       // 공격 한 번의 패스 순서. 다 돌면 상대에게 넘어간다.
        public bool RunInBehind;                    // 공을 뺏으면 전방 두 명이 바로 뒷공간으로 뛴다

        /// <summary>점유 · 높은 라인: 짧은 패스를 길게 돌리고, 윙은 넓게 벌리며, 잃으면 바로 압박한다.</summary>
        public static readonly Tactic Possession = new Tactic
        {
            Name = "점유 · 높은 라인 · 즉시 압박", ShortName = "점유 압박",
            AttackSide = new[] { 1f, -2.5f, -1f, 9.5f }, AttackForward = new[] { 7f, -1.5f, -6f, 3.5f },
            DefendSide = new[] { 0f, -2f, 0f, 4.5f }, DefendForward = new[] { 6f, 2f, -3f, 3f },
            AttackFollow = 0.85f, DefendFollow = 0.85f, BallShift = 0.35f, DeepestLine = -11f, HighestLine = 6f,
            Pressers = 2, CounterPress = 5f, PressFrom = 3f, HoldTime = 0.7f, PassSpeed = 11f,
            Passes = new[] { Role.Midfielder, Role.Defender, Role.Midfielder, Role.Winger, Role.Midfielder, Role.Forward, Role.Winger },
        };

        /// <summary>두 줄 블록 · 직선 역습: 자기 진영에 촘촘히 서고, 뺏으면 긴 패스로 뒷공간을 노린다.</summary>
        public static readonly Tactic CounterBlock = new Tactic
        {
            Name = "두 줄 블록 · 직선 역습", ShortName = "블록 역습",
            AttackSide = new[] { 1.5f, -1f, -2.5f, 7f }, AttackForward = new[] { 11f, 0f, -7f, 8f },
            DefendSide = new[] { 0.5f, -2.5f, 0f, 3.5f }, DefendForward = new[] { 1f, -4f, -7f, -4f },
            AttackFollow = 0.5f, DefendFollow = 0.35f, BallShift = 0.55f, DeepestLine = -14f, HighestLine = -1f,
            Pressers = 1, CounterPress = 0f, PressFrom = -2f, HoldTime = 0.45f, PassSpeed = 17f,
            Passes = new[] { Role.Midfielder, Role.Forward, Role.Winger },
            RunInBehind = true,
        };

        public static Tactic Of(Side side) { return side == Side.Attack ? Possession : CounterBlock; }
    }
}
