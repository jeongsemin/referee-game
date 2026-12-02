namespace RefereeGame.Game
{
    /// <summary>
    /// 달리기 유형의 수치. 특정 선수가 아니라 일반적인 유형이며, 장면의 정답과 무관하게 선수에게 고정한다.
    /// 거리는 m, 각도는 도.
    /// </summary>
    public sealed class RunStyle
    {
        public const float SprintSpeed = 7.5f;

        public string Name;
        public float StepLength;   // 전력 질주 때 한 걸음
        public float Lean;         // 상체 앞 기울기
        public float ArmSwing;     // 팔 앞뒤 흔들기 (한쪽)
        public float ArmSpread;    // 팔 벌림
        public float Elbow;        // 팔꿈치 굽힘
        public float KneeLift;     // 무릎 올림
        public float HeelKick;     // 뒤꿈치 올림 (무릎 접힘)
        public float Bounce;       // 위아래 흔들림
        public float Twist;        // 어깨 비틀림

        public static readonly RunStyle Strider = new RunStyle
        {
            Name = "성큼형", StepLength = 2.0f, Lean = 8, ArmSwing = 45, ArmSpread = 6,
            Elbow = 80, KneeLift = 60, HeelKick = 120, Bounce = 0.07f, Twist = 8,
        };

        public static readonly RunStyle Patter = new RunStyle
        {
            Name = "총총형", StepLength = 1.55f, Lean = 12, ArmSwing = 30, ArmSpread = 14,
            Elbow = 100, KneeLift = 40, HeelKick = 80, Bounce = 0.03f, Twist = 6,
        };
    }
}
