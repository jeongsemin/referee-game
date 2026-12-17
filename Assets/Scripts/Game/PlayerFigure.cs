using System.Collections.Generic;
using UnityEngine;

namespace RefereeGame.Game
{
    /// <summary>서 있는 자세의 종류. 앞의 셋은 쉬는 자세, 나머지는 몸 풀기다.</summary>
    public enum Stance { Relaxed, HandsBack, HandsOnHips, QuadStretch, ArmStretch, SideBend, Twist, Hop }

    /// <summary>선수 한 명. 자세는 코드로 관절을 돌려 잡고, 겉모습은 PlayerSkin이 맡는다.</summary>
    public sealed class PlayerFigure
    {
        public readonly Transform Root;
        readonly Transform body, chest, head, leftLeg, rightLeg, leftKnee, rightKnee, leftArm, rightArm, leftElbow, rightElbow;

        public readonly RunStyle Style;
        /// <summary>바닥에 내려간 정도(0~1). 일어나는 동작을 이어 그릴 때 쓴다.</summary>
        public float Down { get; private set; }
        public bool Sliding { get; private set; }
        readonly float variation;   // 같은 유형이라도 선수마다 ±6%
        // 선수마다 다른 버릇. 번호와 팀으로 정해져 늘 같다.
        readonly float stepScale, armScale, rightArmScale, kneeScale, elbowScale, bounceScale, twistScale, leanBias;
        /// <summary>서 있을 때 즐겨 취하는 자세.</summary>
        public readonly Stance RestStance;
        float bank;   // 방향을 바꾸는 빠르기(도/초). 몸이 도는 쪽으로 기운다.
        float lastSpeed, accel;   // 가속과 감속(m/s²). 몸이 쏠리는 데 쓴다.
        float headYaw, headPitch;
        readonly bool leftFooted;
        // 득점을 기뻐하는 법과 실점에 낙담하는 법, 골키퍼의 서는 폭·무릎·팔과 몸을 날리는 버릇. 번호와 팀으로 정해진다.
        readonly int celebration, dejection;
        readonly float keepSpread, keepBend, keepArms, diveLean, diveHeight, diveTrail;
        /// <summary>페널티를 찰 때 도움닫기 길이(m)와 멈칫하는 버릇, 골키퍼가 골라인에서 움직이는 폭(0~1).</summary>
        public readonly float PenaltyRun, Nerve;
        public readonly bool Stutters;

        /// <summary>등번호.</summary>
        public readonly int Number;

        public PlayerFigure(Transform parent, Color shirt, Color shorts, int number)
        {
            Number = number;
            Style = number % 2 == 0 ? RunStyle.Strider : RunStyle.Patter;
            variation = 1f + (number * 7 % 13 - 6) * 0.01f;
            int seed = number * 13 + (shirt.r > shirt.b ? 0 : 7);
            stepScale = 0.93f + 0.14f * Trait(seed, 1);
            armScale = 0.8f + 0.45f * Trait(seed, 2);
            rightArmScale = 0.85f + 0.25f * Trait(seed, 3);
            kneeScale = 0.87f + 0.26f * Trait(seed, 4);
            elbowScale = 0.87f + 0.26f * Trait(seed, 5);
            bounceScale = 0.7f + 0.6f * Trait(seed, 6);
            twistScale = 0.75f + 0.5f * Trait(seed, 7);
            leanBias = -3f + 7f * Trait(seed, 8);
            float rest = Trait(seed, 9);
            leftFooted = Trait(seed, 10) < 0.2f;
            celebration = Mathf.Min(3, (int)(Trait(seed, 11) * 4f));
            dejection = Mathf.Min(3, (int)(Trait(seed, 12) * 4f));
            keepSpread = 3f + 6f * Trait(seed, 13);
            keepBend = 22f + 14f * Trait(seed, 14);
            keepArms = 13f + 11f * Trait(seed, 15);
            diveLean = 78f + 10f * Trait(seed, 16);
            diveHeight = 0.8f + 0.3f * Trait(seed, 17);
            diveTrail = 125f + 47f * Trait(seed, 18);
            PenaltyRun = 2.6f + 1.6f * Trait(seed, 19);
            Stutters = Trait(seed, 20) > 0.55f;
            Nerve = Trait(seed, 21);
            RestStance = rest < 0.4f ? Stance.Relaxed : rest < 0.7f ? Stance.HandsOnHips : Stance.HandsBack;
            Root = new GameObject("Player " + number).transform;
            Root.SetParent(parent, false);
            body = new GameObject("Body").transform;
            body.SetParent(Root, false);

            chest = Joint(body, new Vector3(0, 1.05f, 0));   // 허리 위. 골반과 따로 비틀고 숙인다.
            head = Joint(chest, new Vector3(0, 0.5f, 0));   // 목 위. 시선을 따라 따로 돈다.
            leftLeg = Joint(body, new Vector3(-0.12f, 0.86f, 0));
            rightLeg = Joint(body, new Vector3(0.12f, 0.86f, 0));
            leftKnee = Joint(leftLeg, new Vector3(0, -0.42f, 0));
            rightKnee = Joint(rightLeg, new Vector3(0, -0.42f, 0));
            leftArm = Joint(chest, new Vector3(-0.28f, 0.38f, 0));
            rightArm = Joint(chest, new Vector3(0.28f, 0.38f, 0));
            leftElbow = Joint(leftArm, new Vector3(0, -0.3f, 0));
            rightElbow = Joint(rightArm, new Vector3(0, -0.3f, 0));

            PlayerSkin.Attach(Root, body, chest, head, new[] { leftLeg, rightLeg, leftKnee, rightKnee, leftArm, rightArm, leftElbow, rightElbow },
                              number, shirt, shorts, variation);
        }

        // 번호마다 0~1 사이의 고정된 값 하나.
        static float Trait(int seed, int k)
        {
            float x = Mathf.Sin(seed * 12.9898f + k * 78.233f) * 43758.5453f;
            return x - Mathf.Floor(x);
        }

        // 보이지 않는 관절. 자세는 이 객체들을 돌려서 만들고 PlayerSkin이 뼈대에 옮긴다.
        static Transform Joint(Transform parent, Vector3 at)
        {
            var pivot = new GameObject("Joint").transform;
            pivot.SetParent(parent, false);
            pivot.localPosition = at;
            return pivot;
        }

        public void Place(Vector3 position, Vector3 facing)
        {
            bank = 0;
            Root.localPosition = position;
            facing.y = 0;
            if (facing.sqrMagnitude > 0.001f) Root.localRotation = Quaternion.LookRotation(facing);
        }

        const float TurnRate = 480f;   // 도/초. 사람이 달리며 몸을 돌리는 빠르기.

        /// <summary>Place와 같되 방향을 한 번에 바꾸지 않고 돌려 간다. 달리는 선수의 방향 바꿈에 쓴다.</summary>
        public void PlaceSmooth(Vector3 position, Vector3 facing, float dt)
        {
            Root.localPosition = position;
            facing.y = 0;
            if (facing.sqrMagnitude <= 0.001f) return;
            var from = Root.localRotation;
            if (dt <= 0f) return;
            dt = Mathf.Min(dt, 0.1f);
            var to = Quaternion.RotateTowards(from, Quaternion.LookRotation(facing), TurnRate * dt);
            float signed = Quaternion.Angle(from, to) * Mathf.Sign(Vector3.Cross(from * Vector3.forward, to * Vector3.forward).y);
            bank = Mathf.Lerp(bank, signed / dt, 1f - Mathf.Exp(-8f * dt));
            Root.localRotation = to;
        }

        public void Reset()
        {
            Down = 0;
            Sliding = false;
            body.localPosition = Vector3.zero;
            body.localRotation = Quaternion.identity;
            chest.localRotation = Quaternion.identity;
            head.localRotation = Quaternion.identity;
            leftLeg.localRotation = rightLeg.localRotation = Quaternion.identity;
            leftKnee.localRotation = rightKnee.localRotation = Quaternion.identity;
            leftArm.localRotation = rightArm.localRotation = Quaternion.identity;
            leftElbow.localRotation = rightElbow.localRotation = Quaternion.identity;
        }

        /// <summary>
        /// 달리기 자세. 다리 주기를 시간이 아니라 이동 거리에 맞춰 발 미끄러짐을 줄인다.
        /// speed는 이 구간의 대표 속도이며, 느릴수록 보폭과 동작을 함께 줄인다.
        /// </summary>
        public void Run(float distance, float speed)
        {
            var s = Style;
            float effort = RefereeGame.Core.OpenPlaySim.Effort(speed);
            float step = s.StepLength * variation * stepScale * effort;
            // 반 주기 = 한 걸음
            float phase = Mathf.PI * distance / step;
            float wave = Mathf.Sin(phase);
            float turn = Mathf.Cos(phase);
            float amount = effort * variation;

            // 속도가 바뀌는 정도로 몸이 쏠린다: 속도를 올릴 때는 숙이고, 줄일 때는 젖히며 무릎을 굽혀 버틴다.
            float dt = Time.deltaTime;
            if (dt > 0f && dt < 0.25f)
                accel = Mathf.Lerp(accel, Mathf.Clamp((speed - lastSpeed) / dt, -9f, 9f), 1f - Mathf.Exp(-7f * dt));
            lastSpeed = speed;
            float brake = Mathf.Clamp01(-accel / 5f);

            // 걷기·조깅·질주를 속도에 따라 이어서 섞는다. 걸을 때는 무릎과 팔을 덜 쓰고 상체를 세운다.
            float walk = 1f - Mathf.SmoothStep(0, 1, (speed - 1.8f) / 1.4f);
            float sprint = Mathf.SmoothStep(0, 1, (speed - 4.6f) / 2.2f);
            float gate = Mathf.SmoothStep(0, 1, (speed - 0.5f) / 1.1f);   // 거의 멈추면 동작도 0으로
            amount *= gate;

            float lean = (s.Lean * 1.4f * amount * Mathf.Lerp(1f, 0.3f, walk) * (1f + 0.2f * sprint)) + leanBias * gate * (1f - 0.5f * walk) + Mathf.Clamp(accel * 1.1f, -7f, 4f) * gate;
            // 방향을 바꾸는 쪽으로 몸이 기운다.
            float roll = -Mathf.Clamp(bank * 0.03f, -9f, 9f) * Mathf.Clamp01(speed / 5f);
            float twist = s.Twist * twistScale;
            // 골반과 어깨는 반대로 비틀고, 디딘 발 쪽으로 몸이 살짝 기운다.
            body.localRotation = Quaternion.Euler(lean, wave * twist * 0.7f * amount * Mathf.Lerp(1f, 0.7f, walk), turn * 3f * amount + roll);
            chest.localRotation = Quaternion.Euler(6f * amount * Mathf.Lerp(1f, 0.3f, walk) + Mathf.Abs(turn) * 4f * amount, -wave * twist * 2.2f * amount * Mathf.Lerp(1f, 0.7f, walk), -turn * 3f * amount - roll * 0.5f);
            body.localPosition = new Vector3(0, wave * wave * s.Bounce * 1.6f * amount * bounceScale * Mathf.Lerp(1f, 0.4f, walk) - 0.035f * brake * gate, 0);

            // 다리는 몸통의 자식이라 상체 기울기를 빼 준다. 음수가 앞쪽.
            float lift = s.KneeLift * 1.2f * amount * kneeScale * Mathf.Lerp(1f, 0.62f, walk) * (1f + 0.1f * sprint);
            leftLeg.localRotation = Quaternion.Euler(Hip(wave, lift) - lean, 0, 0);
            rightLeg.localRotation = Quaternion.Euler(Hip(-wave, lift) - lean, 0, 0);
            // 다리를 앞으로 가져오는 동안 뒤꿈치를 접어 올린다.
            float heel = Mathf.Min(135f, s.HeelKick * 1.15f * amount * kneeScale * Mathf.Lerp(1f, 0.68f, walk));
            float bend = Mathf.Lerp(12f, 8f, walk) + 12f * brake * gate;
            leftKnee.localRotation = Quaternion.Euler(bend + Mathf.Max(0, turn) * (heel - bend), 0, 0);
            rightKnee.localRotation = Quaternion.Euler(bend + Mathf.Max(0, -turn) * (heel - bend), 0, 0);

            // 팔은 같은 쪽 다리와 반대로 흔든다.
            float swing = s.ArmSwing * 1.45f * amount * armScale * Mathf.Lerp(1f, 0.55f, walk) * (1f + 0.15f * sprint);
            float spread = Mathf.Lerp(3f, s.ArmSpread, gate);
            leftArm.localRotation = Quaternion.Euler(wave * swing, 0, -spread);
            rightArm.localRotation = Quaternion.Euler(-wave * swing * rightArmScale, 0, spread);
            // 팔이 앞으로 갈 때 팔꿈치가 더 접힌다.
            float elbow = s.Elbow * amount * elbowScale * Mathf.Lerp(1f, 0.45f, walk);
            leftElbow.localRotation = Quaternion.Euler(-elbow * (1f - 0.35f * wave), 0, 0);
            rightElbow.localRotation = Quaternion.Euler(-elbow * (1f + 0.35f * wave), 0, 0);
        }

        /// <summary>
        /// 머리를 target(무대 좌표) 쪽으로 돌린다. 몸이 향한 방향에서 너무 꺾이지 않게 제한하고, 천천히 따라간다.
        /// 몸의 자세를 다 잡은 뒤에 부른다. amount는 얼마나 따라갈지(0~1).
        /// </summary>
        public void Look(Vector3 target, float amount, float dt)
        {
            var world = Root.parent != null ? Root.parent.TransformPoint(target) : target;
            var dir = chest.InverseTransformDirection(world - head.position);
            float flat = Mathf.Sqrt(dir.x * dir.x + dir.z * dir.z);
            float yaw = dir.z < 0 && flat < 0.01f ? 0f : Mathf.Clamp(Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg, -75f, 75f);
            float pitch = Mathf.Clamp(-Mathf.Atan2(dir.y, flat) * Mathf.Rad2Deg, -35f, 32f);
            float follow = dt > 0 ? 1f - Mathf.Exp(-9f * Mathf.Min(dt, 0.1f)) : 0f;
            headYaw = Mathf.Lerp(headYaw, yaw * amount, follow);
            headPitch = Mathf.Lerp(headPitch, pitch * amount, follow);
            head.localRotation = Quaternion.Euler(headPitch, headYaw, 0);
        }

        // swing 1이면 다리가 가장 앞, -1이면 가장 뒤. 뒤로는 덜 뻗는다.
        static float Hip(float swing, float lift)
        {
            return swing > 0 ? -swing * lift : -swing * lift * 0.55f;
        }

        /// <summary>슬라이딩 태클. amount 0→1.</summary>
        public void Tackle(float amount)
        {
            Down = amount;
            Sliding = true;
            float air = Mathf.Sin(amount * Mathf.PI);   // 몸을 날리는 중간 구간
            body.localPosition = new Vector3(0, -0.55f * amount + 0.1f * air, 0);
            body.localRotation = Quaternion.Euler(-42f * amount, 0, 12f * amount);
            chest.localRotation = Quaternion.Euler(14f * amount, -20f * amount, 0);
            rightLeg.localRotation = Quaternion.Euler(-58f * amount - 18f * air, 0, 0);
            rightKnee.localRotation = Quaternion.Euler(28f * air, 0, 0);
            leftLeg.localRotation = Quaternion.Euler(-12f * amount, 0, -14f * amount);
            leftKnee.localRotation = Quaternion.Euler(118f * amount, 0, 0);
            // 한 팔은 뒤로 짚고 다른 팔은 들어 균형을 잡는다.
            leftArm.localRotation = Quaternion.Euler(62f * amount, 0, -42f * amount);
            rightArm.localRotation = Quaternion.Euler(-45f * amount - 40f * air, 0, 55f * amount);
            leftElbow.localRotation = Quaternion.Euler(-10f * amount, 0, 0);
            rightElbow.localRotation = Quaternion.Euler(-45f * amount, 0, 0);
        }

        /// <summary>앞으로 넘어짐. 발이 걸려 몸이 떴다가 떨어진다. flail이 true면 두 팔을 과장해서 든다.</summary>
        public void Fall(float amount, bool flail)
        {
            Down = amount;
            Sliding = false;
            float air = Mathf.Sin(amount * Mathf.PI);
            body.localRotation = Quaternion.Euler(85f * amount, 14f * air, 10f * air);
            body.localPosition = new Vector3(0, 0.12f * amount + 0.28f * air, 0);
            chest.localRotation = Quaternion.Euler(-16f * amount, -12f * air, 0);
            float arms = flail ? -170f : -95f;
            leftArm.localRotation = Quaternion.Euler(arms * amount - 55f * air, 0, (flail ? -25f : -8f) * amount - 35f * air);
            rightArm.localRotation = Quaternion.Euler(arms * amount + 30f * air, 0, (flail ? 25f : 8f) * amount + 45f * air);
            leftElbow.localRotation = rightElbow.localRotation = Quaternion.Euler(-35f * amount, 0, 0);
            leftLeg.localRotation = Quaternion.Euler(25f * air - 6f * amount, 0, 0);
            rightLeg.localRotation = Quaternion.Euler(-30f * air + 4f * amount, 0, 0);
            leftKnee.localRotation = Quaternion.Euler((flail ? 95f : 30f) * amount + 60f * air, 0, 0);
            rightKnee.localRotation = Quaternion.Euler((flail ? 70f : 15f) * amount + 25f * air, 0, 0);
        }

        /// <summary>
        /// 넘어진 자세(down, sliding)에서 일어나기. progress 0→1: 한쪽 무릎을 꿇고 앉았다가 선다.
        /// 넘어지는 동작을 거꾸로 돌리면 몸이 떠오르므로 따로 만든다.
        /// </summary>
        public void GetUp(float progress, float down, bool sliding)
        {
            if (sliding) Tackle(down);
            else Fall(down, false);
            KneelUp(progress);
            Down = down * (1f - Mathf.Clamp01(progress));
            Sliding = sliding;
        }

        /// <summary>지금 자세에서 한쪽 무릎 앉기를 거쳐 선다(progress 0→1).</summary>
        public void KneelUp(float progress)
        {
            var joints = new[] { body, chest, leftLeg, rightLeg, leftKnee, rightKnee, leftArm, rightArm, leftElbow, rightElbow };
            // 한쪽 무릎 앉기: 왼발은 앞에 딛고 오른 무릎은 땅에, 두 손은 앞 무릎 쪽
            var kneel = new[]
            {
                new Vector3(6f, 0, 0), new Vector3(28f, 0, 0), new Vector3(-88f, 0, 0), new Vector3(0, 0, 0), new Vector3(92f, 0, 0),
                new Vector3(95f, 0, 0), new Vector3(-45f, 0, -10f), new Vector3(-30f, 0, 12f), new Vector3(-40f, 0, 0), new Vector3(-30f, 0, 0),
            };
            const float Half = 0.55f;
            bool rising = progress >= Half;
            float k = Mathf.SmoothStep(0, 1, rising ? (progress - Half) / (1f - Half) : progress / Half);
            for (int i = 0; i < joints.Length; i++)
            {
                var knelt = Quaternion.Euler(kneel[i]);
                joints[i].localRotation = rising ? Quaternion.Slerp(knelt, Quaternion.identity, k)
                    : Quaternion.Slerp(joints[i].localRotation, knelt, k);
            }
            var low = new Vector3(0, -0.42f, 0);
            body.localPosition = rising ? Vector3.Lerp(low, Vector3.zero, k) : Vector3.Lerp(body.localPosition, low, k);
        }

        /// <summary>골키퍼 다이빙. side 1은 자기 오른쪽, -1은 왼쪽. amount 0→1 동안 몸을 눕히며 뛰어오른다.</summary>
        public void Dive(float amount, float side)
        {
            float jump = Mathf.Sin(amount * Mathf.PI * 0.75f);
            float push = Mathf.Sin(amount * Mathf.PI);
            body.localRotation = Quaternion.Euler(0, 0, -side * diveLean * amount);
            body.localPosition = new Vector3(0, 0.85f * diveHeight * jump - 0.1f * (1f - amount), 0);
            chest.localRotation = Quaternion.Euler(0, 0, -side * 14f * amount);
            // 공 쪽 팔은 끝까지 뻗고 반대 팔은 골키퍼마다 덜 뻗는다.
            leftArm.localRotation = Quaternion.Euler(-10f, 0, -(side < 0 ? 172f : diveTrail) * amount);
            rightArm.localRotation = Quaternion.Euler(-10f, 0, (side > 0 ? 172f : diveTrail) * amount);
            leftElbow.localRotation = rightElbow.localRotation = Quaternion.identity;
            // 차고 오른 뒤 한쪽 다리는 뻗고 반대쪽은 접힌다.
            (side > 0 ? leftLeg : rightLeg).localRotation = Quaternion.Euler(-35f * amount, 0, 0);
            (side > 0 ? leftKnee : rightKnee).localRotation = Quaternion.Euler(75f * amount, 0, 0);
            (side > 0 ? rightLeg : leftLeg).localRotation = Quaternion.Euler(18f * push, 0, side * 12f * amount);
        }

        /// <summary>다이빙해 쓰러진 채(Dive 1 다음) 땅을 치며 분해한다. 공 반대쪽 팔을 올렸다 내리친다.</summary>
        public void Pound(float time, float side, float weight)
        {
            float hit = Mathf.Abs(Mathf.Sin(time * 4.2f));
            var trailing = side > 0 ? leftArm : rightArm;
            float sign = side > 0 ? -1f : 1f;
            Mix(trailing, -10f, 0, sign * (172f - 105f * hit), weight);
            Mix(head, 22f, 0, 0, weight);
        }

        /// <summary>두 손의 가운데(월드 좌표). 던지기 전의 공을 여기에 둔다.</summary>
        public Vector3 Hands
        {
            get { return (leftElbow.TransformPoint(new Vector3(0.18f, -0.32f, 0)) + rightElbow.TransformPoint(new Vector3(-0.18f, -0.32f, 0))) * 0.5f; }
        }

        /// <summary>스로인. progress 0→1: 두 손을 머리 뒤로 넘기고(0.5), 앞으로 던진 뒤(0.75), 내린다.</summary>
        public void ThrowIn(float progress)
        {
            if (progress <= 0 || progress >= 1) return;
            float up = Mathf.SmoothStep(0, 1, progress / 0.5f);
            float through = Mathf.SmoothStep(0, 1, (progress - 0.5f) / 0.25f);
            float down = Mathf.SmoothStep(0, 1, (progress - 0.75f) / 0.25f);
            float shoulder = Mathf.Lerp(Mathf.Lerp(-40f, -185f, up), -105f, through) * (1f - down);
            float elbow = Mathf.Lerp(Mathf.Lerp(-40f, -95f, up), -15f, through) * (1f - down);
            leftArm.localRotation = Quaternion.Euler(shoulder, 0, 6f);
            rightArm.localRotation = Quaternion.Euler(shoulder, 0, -6f);
            leftElbow.localRotation = rightElbow.localRotation = Quaternion.Euler(elbow, 0, 0);
            chest.localRotation = Quaternion.Euler(Mathf.Lerp(-18f * up, 22f, through) * (1f - down), 0, 0);
        }

        public void ArmOut(float amount)
        {
            rightArm.localRotation = Quaternion.Euler(0, 0, 88f * amount);
            rightElbow.localRotation = Quaternion.identity;
        }

        public void Protest(float time)
        {
            float wave = Mathf.Sin(time * 8f);
            float step = Mathf.Sin(time * 3.1f);
            body.localPosition = new Vector3(0.04f * step, 0.015f * Mathf.Abs(wave), 0);
            chest.localRotation = Quaternion.Euler(9f + 5f * wave, 11f * step, 0);
            leftArm.localRotation = Quaternion.Euler(-35f + wave * 28f, 0, -42f - step * 12f);
            rightArm.localRotation = Quaternion.Euler(-35f - wave * 28f, 0, 42f - step * 12f);
            leftElbow.localRotation = Quaternion.Euler(-70f - wave * 20f, 0, 0);
            rightElbow.localRotation = Quaternion.Euler(-70f + wave * 20f, 0, 0);
        }

        /// <summary>득점 세리머니: 두 팔을 치켜들고 뛰어오른다. 뛰는 동작 위에 겹쳐 쓸 수 있다.</summary>
        public void Celebrate(float time) { Celebrate(time, 1f); }

        /// <summary>
        /// 기뻐하는 법은 선수마다 다르다: 두 팔 번쩍, 주먹 쥐고 흔들기, 팔 벌려 달리기, 얼싸안기.
        /// weight(0~1)만큼 지금 자세 위에 겹치므로 서서히 시작하거나 달리면서 쓸 수 있다.
        /// </summary>
        public void Celebrate(float time, float weight)
        {
            if (weight <= 0f) return;
            float hop = Mathf.Abs(Mathf.Sin(time * 6.5f));
            float beat = Mathf.Sin(time * 6.5f);
            float sway = Mathf.Sin(time * 3.2f);
            float lift = 0.22f;
            Vector3 chestTo, leftTo, rightTo, leftElbowTo, rightElbowTo;
            switch (celebration)
            {
                case 1:   // 주먹을 쥐고 번갈아 치켜든다.
                    lift = 0.18f;
                    chestTo = new Vector3(-6f, 14f * sway, 0);
                    leftTo = new Vector3(-25f, 0, -50f - 20f * Mathf.Max(0, beat));
                    rightTo = new Vector3(-40f, 0, 120f + 35f * Mathf.Max(0, -beat));
                    leftElbowTo = new Vector3(-95f, 0, 0);
                    rightElbowTo = new Vector3(-20f - 55f * Mathf.Max(0, beat), 0, 0);
                    break;
                case 2:   // 두 팔을 수평으로 벌리고 몸을 기울인다.
                    lift = 0.1f;
                    chestTo = new Vector3(-4f, 0, 14f * sway);
                    leftTo = new Vector3(-6f, 0, -88f - 6f * sway);
                    rightTo = new Vector3(-6f, 0, 88f - 6f * sway);
                    leftElbowTo = rightElbowTo = new Vector3(-8f, 0, 0);
                    break;
                case 3:   // 두 팔을 앞으로 모아 동료를 끌어안으려 한다.
                    lift = 0.14f;
                    chestTo = new Vector3(10f, 9f * sway, 0);
                    leftTo = new Vector3(-70f - 10f * hop, 0, -22f);
                    rightTo = new Vector3(-70f - 10f * hop, 0, 22f);
                    leftElbowTo = new Vector3(-40f, 0, 25f);
                    rightElbowTo = new Vector3(-40f, 0, -25f);
                    break;
                default:   // 두 팔을 치켜들고 뛴다.
                    chestTo = new Vector3(-14f, 8f * sway, 0);
                    leftTo = new Vector3(-15f, 0, -145f - 15f * hop);
                    rightTo = new Vector3(-15f, 0, 145f + 15f * hop);
                    leftElbowTo = rightElbowTo = new Vector3(-30f + 20f * hop, 0, 0);
                    break;
            }
            body.localPosition = Vector3.Lerp(body.localPosition, new Vector3(0, lift * hop, 0), weight);
            Mix(chest, chestTo.x, chestTo.y, chestTo.z, weight);
            Mix(leftArm, leftTo.x, leftTo.y, leftTo.z, weight);
            Mix(rightArm, rightTo.x, rightTo.y, rightTo.z, weight);
            Mix(leftElbow, leftElbowTo.x, leftElbowTo.y, leftElbowTo.z, weight);
            Mix(rightElbow, rightElbowTo.x, rightElbowTo.y, rightElbowTo.z, weight);
        }

        /// <summary>마주 본 상대와 악수. time은 악수를 시작한 뒤의 시간이다. 손을 내밀어 흔들고 고개를 끄덕인다.</summary>
        public void Greet(float time, float weight)
        {
            Ready(time);
            float reach = Mathf.SmoothStep(0, 1, time / 0.35f) * Mathf.SmoothStep(0, 1, (1.8f - time) / 0.35f);
            float shake = Mathf.Sin(time * 11f);
            float nod = Mathf.Sin(time * 3.4f);
            float w = weight * reach;
            Mix(rightArm, -62f + 3f * shake, -18f, -6f, w);
            Mix(rightElbow, -38f + 7f * shake, 0, 0, w);
            Mix(chest, 6f, -10f, 0, w);
            Mix(head, 8f + 5f * nod, 0, 0, weight);
        }

        /// <summary>
        /// 실점한 선수의 낙담. 선수마다 다르다: 고개 숙이고 허리에 손, 머리를 감싸 쥠, 무릎에 손 짚고 숙임, 하늘을 봄.
        /// 편한 자세 위에 weight(0~1)만큼 겹친다.
        /// </summary>
        public void Dejected(float time, float weight)
        {
            Ready(time);
            if (weight <= 0f) return;
            float slow = Mathf.Sin(time * 0.9f + variation * 31f);
            switch (dejection)
            {
                case 1:   // 두 손으로 머리를 감싼다.
                    Mix(leftArm, -150f, 0, -18f, weight);
                    Mix(rightArm, -150f, 0, 18f, weight);
                    Mix(leftElbow, -125f, 0, 0, weight);
                    Mix(rightElbow, -125f, 0, 0, weight);
                    Mix(chest, 10f + 2f * slow, 0, 0, weight);
                    Mix(head, 12f, 0, 0, weight);
                    break;
                case 2:   // 허리를 숙이고 무릎에 손을 짚는다.
                    Mix(chest, 40f + 3f * slow, 0, 0, weight);
                    Mix(leftKnee, 18f, 0, 0, weight);
                    Mix(rightKnee, 18f, 0, 0, weight);
                    Mix(leftArm, 22f, 0, -6f, weight);
                    Mix(rightArm, 22f, 0, 6f, weight);
                    Mix(leftElbow, -18f, 0, 0, weight);
                    Mix(rightElbow, -18f, 0, 0, weight);
                    Mix(head, -22f, 0, 0, weight);
                    break;
                case 3:   // 허리에 손을 얹고 하늘을 올려다본다.
                    Idle(time, Stance.HandsOnHips, weight);
                    Mix(head, -24f, 6f * slow, 0, weight);
                    break;
                default:  // 허리에 손을 얹고 고개를 떨군다.
                    Idle(time, Stance.HandsOnHips, weight);
                    Mix(head, 24f, 8f * slow, 0, weight);
                    break;
            }
        }

        /// <summary>
        /// 오른발 차기. progress 0→1: 뒤로 당기고(0.45), 휘둘러 맞히고, 끝까지 뻗는다. 달리기 자세 위에 겹쳐 쓴다.
        /// </summary>
        public void Kick(float progress) { Kick(progress, 0.7f, false); }

        /// <summary>
        /// power가 낮으면 발 안쪽으로 가볍게 밀고, 높으면 몸을 젖혀 크게 휘두른다. 맞히기 전까지는 같은 동작이라 이어진다.
        /// natural이면 이 선수의 주발로 찬다.
        /// </summary>
        public void Kick(float progress, float power, bool natural)
        {
            if (progress <= 0 || progress >= 1) return;
            bool left = natural && leftFooted;
            var kickLeg = left ? leftLeg : rightLeg;
            var kickKnee = left ? leftKnee : rightKnee;
            var plantKnee = left ? rightKnee : leftKnee;
            var plantArm = left ? rightArm : leftArm;
            var swingArm = left ? leftArm : rightArm;
            float side = left ? -1f : 1f;

            float back = Mathf.SmoothStep(0, 1, progress / 0.45f);
            float through = Mathf.SmoothStep(0, 1, (progress - 0.45f) / 0.35f);
            float blend = Mathf.SmoothStep(0, 1, Mathf.Min(progress / 0.2f, (1f - progress) / 0.2f));
            float reach = Mathf.Lerp(45f, 92f, power);   // 휘두르는 폭
            Mix(kickLeg, Mathf.Lerp(48f * back, -reach, through), 0, 0, blend);
            Mix(kickKnee, Mathf.Lerp(105f * back, Mathf.Lerp(20f, 8f, power), through), 0, 0, blend);
            Mix(plantKnee, 28f, 0, 0, blend);
            Mix(chest, Mathf.Lerp(12f, Mathf.Lerp(2f, -14f, power), through), side * Mathf.Lerp(22f, -26f * Mathf.Lerp(0.6f, 1f, power), through), 0, blend);
            Mix(plantArm, -35f, 0, -80f * side, blend);
            Mix(swingArm, Mathf.Lerp(-20f, Mathf.Lerp(20f, 45f, power), through), 0, 35f * side, blend);
            // 차는 순간 디딤발 쪽으로 몸이 살짝 가라앉았다가 일어난다.
            body.localPosition += new Vector3(0, -0.05f * Mathf.Sin(Mathf.PI * Mathf.Clamp01((progress - 0.25f) / 0.6f)) * blend, 0);
        }

        /// <summary>
        /// 공 받기. progress 0→1에서 0.6이 공이 닿는 순간이다. power가 낮으면 발 안쪽으로 공을 세우고,
        /// 높으면(떠서 온 공) 발을 들어 공의 힘을 죽인다. 달리기나 서 있는 자세 위에 겹쳐 쓴다.
        /// </summary>
        public void Receive(float progress, float power)
        {
            if (progress <= 0 || progress >= 1) return;
            float ease = progress < 0.6f ? Mathf.SmoothStep(0, 1, progress / 0.6f) : Mathf.SmoothStep(0, 1, (1f - progress) / 0.4f);
            float high = Mathf.SmoothStep(0, 1, (power - 0.35f) / 0.3f);
            var leg = leftFooted ? leftLeg : rightLeg;
            var knee = leftFooted ? leftKnee : rightKnee;
            var other = leftFooted ? rightKnee : leftKnee;
            Mix(leg, Mathf.Lerp(-28f, -78f, high), 0, 0, ease);
            Mix(knee, Mathf.Lerp(22f, 95f, high), 0, 0, ease);
            Mix(other, Mathf.Lerp(12f, 20f, high), 0, 0, ease);
            Mix(chest, Mathf.Lerp(8f, -6f, high), 0, 0, ease * 0.9f);
            Mix(leftArm, Mathf.Lerp(-10f, -18f, high), 0, Mathf.Lerp(-35f, -55f, high), ease);
            Mix(rightArm, Mathf.Lerp(-10f, -18f, high), 0, Mathf.Lerp(35f, 55f, high), ease);
            body.localPosition += new Vector3(0, -0.03f * ease * (0.4f + high), 0);
        }

        // ── 자세 섞기 ──
        // 서로 다른 두 자세를 같은 프레임에 잡아 놓고 섞으면, 자세가 바뀌는 순간에 몸이 튀지 않는다.
        Transform[] blendJoints;
        Quaternion[] remembered;
        Vector3 rememberedBody;

        /// <summary>지금 몸의 자세를 기억한다. 다음 자세를 잡은 뒤 BlendFromRemembered로 두 자세를 섞는다.</summary>
        public void Remember()
        {
            if (blendJoints == null)
            {
                blendJoints = new[] { body, chest, head, leftLeg, rightLeg, leftKnee, rightKnee, leftArm, rightArm, leftElbow, rightElbow };
                remembered = new Quaternion[blendJoints.Length];
            }
            for (int i = 0; i < blendJoints.Length; i++) remembered[i] = blendJoints[i].localRotation;
            rememberedBody = body.localPosition;
        }

        /// <summary>기억해 둔 자세에서 지금 자세로 옮겨 간다. weight 0이면 기억한 자세 그대로, 1이면 지금 자세 그대로다.</summary>
        public void BlendFromRemembered(float weight)
        {
            if (blendJoints == null) return;
            weight = Mathf.Clamp01(weight);
            for (int i = 0; i < blendJoints.Length; i++)
                blendJoints[i].localRotation = Quaternion.Slerp(remembered[i], blendJoints[i].localRotation, weight);
            body.localPosition = Vector3.Lerp(rememberedBody, body.localPosition, weight);
        }

        /// <summary>
        /// 달리거나 걷는 모습과 서 있는 자세를 속도에 따라 이어서 섞는다. 멈추려 할 때와 움직이기 시작할 때 자세가 튀지 않는다.
        /// restWeight는 멈춰 있을 때 쉬는 자세(stance)를 얼마나 취할지(0~1)다.
        /// </summary>
        public void Gait(float distance, float speed, float time, Stance stance, float restWeight)
        {
            float moving = Mathf.SmoothStep(0, 1, (speed - 0.25f) / 0.6f);
            if (moving >= 1f)
            {
                Run(distance, speed);
                return;
            }
            Idle(time, stance, restWeight);
            if (moving <= 0f) return;
            Remember();
            Run(distance, speed);
            BlendFromRemembered(moving);
        }

        /// <summary>
        /// 머리로 받기. progress 0→1에서 0.5가 공이 머리에 닿는 순간이다. 무릎을 굽혀 뛰어올라 몸을 젖혔다가 머리를 앞으로 던진다.
        /// 달리기나 서 있는 자세 위에 겹쳐 쓴다.
        /// </summary>
        public void Header(float progress)
        {
            if (progress <= 0 || progress >= 1) return;
            float jump = Mathf.Sin(Mathf.PI * Mathf.Clamp01((progress - 0.12f) / 0.76f));
            float arch = Mathf.SmoothStep(0, 1, progress / 0.35f) * (1f - Mathf.SmoothStep(0, 1, (progress - 0.35f) / 0.17f));
            float snap = Mathf.SmoothStep(0, 1, (progress - 0.38f) / 0.17f) * (1f - Mathf.SmoothStep(0, 1, (progress - 0.6f) / 0.3f));
            float blend = Mathf.SmoothStep(0, 1, Mathf.Min(progress / 0.12f, (1f - progress) / 0.12f));
            body.localPosition += new Vector3(0, 0.34f * jump, 0);
            Mix(chest, -16f * arch + 20f * snap, 0, 0, blend);
            Mix(head, -14f * arch + 16f * snap, 0, 0, blend);
            // 공중에서 다리를 모으고 팔을 벌려 균형을 잡는다.
            Mix(leftLeg, -26f * jump, 0, 0, blend);
            Mix(rightLeg, 10f * jump, 0, 0, blend);
            Mix(leftKnee, 70f * jump, 0, 0, blend);
            Mix(rightKnee, 48f * jump, 0, 0, blend);
            Mix(leftArm, -22f * jump, 0, -62f * jump, blend);
            Mix(rightArm, -22f * jump, 0, 62f * jump, blend);
            Mix(leftElbow, -30f * jump, 0, 0, blend);
            Mix(rightElbow, -30f * jump, 0, 0, blend);
        }

        /// <summary>
        /// 뺏으러 미끄러지는 태클. progress 0→1: 몸을 던지고(0.2), 미끄러진 채 공을 걷어내고(0.55), 일어난다.
        /// </summary>
        public void Slide(float progress)
        {
            const float Down = 0.2f, Lie = 0.55f;
            if (progress < Down) Tackle(Mathf.SmoothStep(0, 1, progress / Down));
            else if (progress < Lie) Tackle(1f);
            else GetUp((progress - Lie) / (1f - Lie), 1f, true);
        }

        /// <summary>어깨로 밀어 공을 뺏는 몸싸움. side 1이면 상대가 오른쪽에 있다. 달리는 자세 위에 겹쳐 쓴다.</summary>
        public void Shoulder(float progress, float side)
        {
            if (progress <= 0 || progress >= 1) return;
            float k = Mathf.Sin(Mathf.PI * progress);
            float push = Mathf.SmoothStep(0, 1, (progress - 0.15f) / 0.3f) * (1f - Mathf.SmoothStep(0, 1, (progress - 0.55f) / 0.4f));
            // 상대 쪽 팔은 몸에 붙이고 반대 팔은 균형을 위해 벌린다.
            var near = side > 0 ? rightArm : leftArm;
            var far = side > 0 ? leftArm : rightArm;
            body.localRotation = Quaternion.Slerp(body.localRotation, Quaternion.Euler(10f * k, -side * 14f * push, side * 10f * push), k);
            body.localPosition += new Vector3(side * 0.12f * push, -0.04f * k, 0);
            Mix(chest, 12f * k, -side * 18f * push, 0, k);
            Mix(near, 10f, 0, side * 14f, k);
            Mix(far, -25f * k, 0, -side * 70f * k, k);
            Mix(side > 0 ? rightElbow : leftElbow, -80f, 0, 0, k);
            Mix(head, 6f * k, side * 14f * push, 0, k);
        }

        /// <summary>
        /// 공을 뺏기며 휘청인다. progress 0→1, side는 밀린 쪽(1이면 오른쪽). 한 걸음 밀려나며 팔을 휘젓고 곧 자세를 되찾는다.
        /// </summary>
        public void Stumble(float progress, float side)
        {
            if (progress <= 0 || progress >= 1) return;
            float k = Mathf.Sin(Mathf.PI * Mathf.Pow(progress, 0.7f));
            body.localRotation = Quaternion.Slerp(body.localRotation, Quaternion.Euler(-8f * k, 0, -side * 16f * k), k);
            body.localPosition += new Vector3(side * 0.16f * k, -0.05f * k, 0);
            Mix(chest, -6f * k, 0, -side * 8f * k, k);
            Mix(leftArm, -35f * k, 0, -(side > 0 ? 25f : 85f) * k, k);
            Mix(rightArm, -35f * k, 0, (side > 0 ? 85f : 25f) * k, k);
            Mix(leftElbow, -30f * k, 0, 0, k);
            Mix(rightElbow, -30f * k, 0, 0, k);
            Mix(side > 0 ? rightKnee : leftKnee, 28f * k, 0, 0, k);
            Mix(head, 8f * k, 0, 0, k);
        }

        /// <summary>
        /// 다리를 잡고 쓰러져 괴로워하는 모습. 엎드려 넘어진 자세(Fall 1) 위에서 몸을 뒤척이며 한쪽 다리를 감싼다.
        /// time은 쓰러진 뒤의 시간. 넘어지는 동작은 이 함수 밖에서 Fall로 이어 그린다.
        /// </summary>
        public void Writhe(float time)
        {
            Fall(1f, false);
            float roll = Mathf.Sin(time * 1.6f);
            float grip = 0.5f + 0.5f * Mathf.Sin(time * 3.1f);
            body.localRotation = Quaternion.Euler(85f, 0, 14f * roll);
            chest.localRotation = Quaternion.Euler(-26f + 6f * roll, 0, 0);
            // 한 손은 무릎 쪽으로 뻗어 다리를 잡고, 다른 팔은 땅을 짚는다.
            leftArm.localRotation = Quaternion.Euler(-150f + 20f * grip, 0, -10f);
            leftElbow.localRotation = Quaternion.Euler(-30f, 0, 0);
            rightArm.localRotation = Quaternion.Euler(-70f, 0, 30f);
            rightKnee.localRotation = Quaternion.Euler(95f + 25f * grip, 0, 0);
            leftKnee.localRotation = Quaternion.Euler(30f, 0, 0);
            head.localRotation = Quaternion.Euler(-20f + 8f * roll, 12f * roll, 0);
        }

        // ── 부상 변형 ──
        // style 0: 앞으로 엎어져 무릎을 잡음(위의 Fall·Writhe), 1: 뒤로 넘어져 발목을 감쌈, 2: 옆으로 넘어져 허벅지 뒤를 잡음.
        // side는 다친 다리 쪽(1이면 오른쪽).

        /// <summary>부상으로 쓰러지는 모습. amount 0→1. 호출 전에 Reset한 상태에서 부른다.</summary>
        public void InjuryFall(int style, float amount, float side)
        {
            if (style == 0)
            {
                Fall(amount, false);
                return;
            }
            Down = amount;
            Sliding = false;
            float air = Mathf.Sin(amount * Mathf.PI);
            InjuryLie(style, 0f, side);
            // 눕는 자세를 amount만큼 섞고, 쓰러지는 도중에는 팔을 휘저으며 몸이 뜬다.
            var lie = new[] { body, chest, head, leftLeg, rightLeg, leftKnee, rightKnee, leftArm, rightArm, leftElbow, rightElbow };
            foreach (var joint in lie) joint.localRotation = Quaternion.Slerp(Quaternion.identity, joint.localRotation, Mathf.SmoothStep(0, 1, amount));
            body.localPosition = new Vector3(0, 0.14f * amount + 0.25f * air, 0);
            leftArm.localRotation *= Quaternion.Euler(-40f * air, 0, -35f * air);
            rightArm.localRotation *= Quaternion.Euler(-40f * air, 0, 35f * air);
        }

        /// <summary>쓰러진 채 괴로워하는 모습. time은 쓰러진 뒤의 시간.</summary>
        public void InjuryLie(int style, float time, float side)
        {
            if (style == 0)
            {
                Writhe(time);
                return;
            }
            Down = 1f;
            Sliding = false;
            var hurtLeg = side > 0 ? rightLeg : leftLeg;
            var hurtKnee = side > 0 ? rightKnee : leftKnee;
            var freeLeg = side > 0 ? leftLeg : rightLeg;
            var freeKnee = side > 0 ? leftKnee : rightKnee;
            float roll = Mathf.Sin(time * 1.6f);
            float grip = 0.5f + 0.5f * Mathf.Sin(time * 3.1f);
            body.localPosition = new Vector3(0, style == 1 ? -0.05f : 0.14f, 0);
            if (style == 1)
            {
                // 등을 대고 누워 몸을 일으키며 발목을 감싼다.
                body.localRotation = Quaternion.Euler(-85f, 0, 6f * roll * side);
                chest.localRotation = Quaternion.Euler(30f + 8f * grip, 0, 0);
                head.localRotation = Quaternion.Euler(24f, 0, 4f * roll);
                hurtLeg.localRotation = Quaternion.Euler(-52f + 8f * grip, 0, 0);
                hurtKnee.localRotation = Quaternion.Euler(72f + 14f * grip, 0, 0);
                freeLeg.localRotation = Quaternion.Euler(-12f, 0, -side * 6f);
                freeKnee.localRotation = Quaternion.Euler(14f, 0, 0);
                leftArm.localRotation = Quaternion.Euler(-50f + 8f * grip, 0, -6f);
                rightArm.localRotation = Quaternion.Euler(-50f + 8f * grip, 0, 6f);
                leftElbow.localRotation = rightElbow.localRotation = Quaternion.Euler(-25f, 0, 0);
            }
            else
            {
                // 옆으로 누워 몸을 웅크리고 다친 쪽 허벅지 뒤를 움켜쥔다. 다친 다리가 위로 온다.
                body.localRotation = Quaternion.Euler(0, 0, side * 85f) * Quaternion.Euler(0, 6f * roll, 0);
                chest.localRotation = Quaternion.Euler(30f + 5f * grip, 0, 0);
                head.localRotation = Quaternion.Euler(18f, 0, 0);
                hurtLeg.localRotation = Quaternion.Euler(-58f + 6f * grip, 0, 0);
                hurtKnee.localRotation = Quaternion.Euler(78f, 0, 0);
                freeLeg.localRotation = Quaternion.Euler(-36f, 0, 0);
                freeKnee.localRotation = Quaternion.Euler(64f, 0, 0);
                var hurtArm = side > 0 ? rightArm : leftArm;
                var otherArm = side > 0 ? leftArm : rightArm;
                hurtArm.localRotation = Quaternion.Euler(-48f + 8f * grip, 0, side * 6f);
                otherArm.localRotation = Quaternion.Euler(-35f, 0, -side * 25f);
                leftElbow.localRotation = rightElbow.localRotation = Quaternion.Euler(-14f, 0, 0);
            }
        }

        /// <summary>쓰러진 자세에서 부축받아 일어나기. progress 0→1.</summary>
        public void InjuryGetUp(int style, float progress, float side)
        {
            if (style == 0)
            {
                GetUp(progress, 1f, false);
                return;
            }
            InjuryLie(style, 0f, side);
            KneelUp(progress);
            Down = 1f - Mathf.Clamp01(progress);
            Sliding = false;
        }

        /// <summary>서서 몸을 숙이고 냉각 스프레이를 뿌리는 의료진.</summary>
        public void Spray(float time)
        {
            float work = Mathf.Sin(time * 5f);
            body.localRotation = Quaternion.Euler(8f, 0, 0);
            chest.localRotation = Quaternion.Euler(34f, 0, 0);
            head.localRotation = Quaternion.Euler(22f, 0, 0);
            leftLeg.localRotation = Quaternion.Euler(-14f, 0, -4f);
            rightLeg.localRotation = Quaternion.Euler(10f, 0, 4f);
            leftKnee.localRotation = Quaternion.Euler(26f, 0, 0);
            rightKnee.localRotation = Quaternion.Euler(14f, 0, 0);
            rightArm.localRotation = Quaternion.Euler(-72f + 4f * work, 0, 6f);
            rightElbow.localRotation = Quaternion.Euler(-18f, 0, 0);
            leftArm.localRotation = Quaternion.Euler(-30f, 0, -10f);
            leftElbow.localRotation = Quaternion.Euler(-55f, 0, 0);
        }

        /// <summary>서서 한 팔을 머리 위로 들어 벤치를 부르는 의료진.</summary>
        public void Beckon(float time)
        {
            float wave = Mathf.Sin(time * 4f);
            chest.localRotation = Quaternion.Euler(4f, 0, 0);
            rightArm.localRotation = Quaternion.Euler(-8f, 0, 168f + 8f * wave);
            rightElbow.localRotation = Quaternion.Euler(-14f, 0, 0);
            leftArm.localRotation = Quaternion.Euler(-12f, 0, -18f);
            leftElbow.localRotation = Quaternion.Euler(-50f, 0, 0);
            head.localRotation = Quaternion.Euler(-6f, 0, 0);
        }

        /// <summary>쓰러진 선수 곁에 한쪽 무릎을 꿇고 치료하는 의료진. 두 팔로 다리를 살핀다.</summary>
        public void Treat(float time)
        {
            KneelUp(0.55f);
            float work = Mathf.Sin(time * 2.4f);
            chest.localRotation = Quaternion.Euler(34f + 3f * work, 0, 0);
            leftArm.localRotation = Quaternion.Euler(-62f + 10f * work, 0, -8f);
            rightArm.localRotation = Quaternion.Euler(-70f - 10f * work, 0, 8f);
            leftElbow.localRotation = Quaternion.Euler(-40f, 0, 0);
            rightElbow.localRotation = Quaternion.Euler(-48f, 0, 0);
            head.localRotation = Quaternion.Euler(24f, 0, 0);
        }

        /// <summary>
        /// 다친 다리를 끌며 부축받아 걷는다. side 1이면 부축하는 사람이 오른쪽에 있고 그쪽 어깨에 팔을 두른다.
        /// 달리기 자세 위에 겹친다(느린 걸음).
        /// </summary>
        public void Limp(float time, float side)
        {
            float step = Mathf.Sin(time * 3.4f);
            var holding = side > 0 ? rightArm : leftArm;
            var free = side > 0 ? leftArm : rightArm;
            Mix(chest, 12f, 0, side * 8f, 1f);
            Mix(head, 22f, 0, 0, 1f);
            Mix(holding, -20f, 0, side * 72f, 1f);
            Mix(side > 0 ? rightElbow : leftElbow, -30f, 0, 0, 1f);
            Mix(free, 6f, 0, -side * 12f, 1f);
            // 다친 쪽 다리(부축받는 쪽의 반대)는 거의 디디지 않고 끌려온다.
            var hurt = side > 0 ? leftKnee : rightKnee;
            Mix(hurt, 24f + 14f * Mathf.Max(0, step), 0, 0, 1f);
            body.localPosition += new Vector3(side * 0.04f, -0.05f - 0.03f * Mathf.Abs(step), 0);
        }

        /// <summary>
        /// 편하게 서 있는 자세. 발을 어깨너비쯤 벌리고 무릎을 살짝 굽힌 채, 체중을 한쪽 발에 실었다가 옮긴다.
        /// 선수마다 발 벌림, 한쪽 발을 내미는 정도, 상체가 도는 정도, 팔 굽힘이 다르다.
        /// 팔의 기준 자세가 약간 벌어져 있어 몸 쪽으로 조금 모은다.
        /// </summary>
        public void Ready(float time)
        {
            float own = variation * 97f;   // 선수마다 박자와 자세가 다르게
            float breath = Mathf.Sin(time * 1.7f + own);
            float shift = Mathf.Sin(time * 0.55f + own);   // -1 왼발, 1 오른발에 체중
            float left = Mathf.Max(0, shift), right = Mathf.Max(0, -shift);   // 힘을 뺀 쪽 무릎
            float spread = 6f + Mathf.Repeat(own, 3f) * 1.5f;   // 발 벌림
            float stagger = Mathf.Sin(own * 1.7f);   // 양수면 왼발, 음수면 오른발을 조금 내민다
            float twist = 9f * Mathf.Sin(own * 2.3f);   // 선수마다 상체가 도는 정도
            float kneeL = 6f + 16f * left, kneeR = 6f + 16f * right;
            // 무릎이 굽으면 엉덩이도 함께 굽혀 발이 몸 아래에 오게 한다.
            float hipL = 3f + kneeL * 0.5f + 5f * Mathf.Max(0, stagger), hipR = 3f + kneeR * 0.5f + 5f * Mathf.Max(0, -stagger);
            // 곧은 쪽 다리가 땅에 닿도록 몸이 낮아지는 만큼 내린다.
            float dropL = LegDrop(hipL, kneeL), dropR = LegDrop(hipR, kneeR);

            body.localPosition = new Vector3(0.05f * shift, -Mathf.Min(dropL, dropR), 0);
            body.localRotation = Quaternion.Euler(0, 0, -2.4f * shift);
            chest.localRotation = Quaternion.Euler(4f + 1.4f * breath, twist + 2.5f * Mathf.Sin(time * 0.3f + own), 1.6f * shift);
            head.localRotation = Quaternion.Euler(-2f, 0, 0);
            leftLeg.localRotation = Quaternion.Euler(-hipL, 0, -spread);
            rightLeg.localRotation = Quaternion.Euler(-hipR, 0, spread);
            leftKnee.localRotation = Quaternion.Euler(kneeL, 0, 0);
            rightKnee.localRotation = Quaternion.Euler(kneeR, 0, 0);
            float armGap = Mathf.Sin(own * 3.1f);
            leftArm.localRotation = Quaternion.Euler(-5f + 1.4f * breath, 0, 1f - 0.8f * breath);
            rightArm.localRotation = Quaternion.Euler(-5f + 1.4f * breath, 0, -1f + 0.8f * breath);
            leftElbow.localRotation = Quaternion.Euler(-(22f + 8f * armGap), 0, 0);
            rightElbow.localRotation = Quaternion.Euler(-(22f - 8f * armGap), 0, 0);
        }

        // 엉덩이를 hip도, 무릎을 knee도 굽힌 다리가 곧게 선 다리(0.84m)보다 짧아지는 길이.
        static float LegDrop(float hip, float knee)
        {
            float h = hip * Mathf.Deg2Rad, k = knee * Mathf.Deg2Rad;
            return 0.84f - 0.42f * (Mathf.Cos(h) + Mathf.Cos(k - h));
        }

        /// <summary>
        /// 편한 자세 위에 stance를 weight(0~1)만큼 겹친다. weight를 서서히 바꾸면 자세가 자연스럽게 이어진다.
        /// </summary>
        public void Idle(float time, Stance stance, float weight)
        {
            Ready(time);
            if (weight <= 0f) return;
            float own = variation * 97f;
            switch (stance)
            {
                case Stance.HandsBack:
                    Mix(leftArm, 18f, 0, -3f, weight);
                    Mix(rightArm, 18f, 0, 3f, weight);
                    Mix(leftElbow, 0, 0, 55f, weight);
                    Mix(rightElbow, 0, 0, -55f, weight);
                    break;
                case Stance.HandsOnHips:
                    Mix(leftArm, 12f, 0, -38f, weight);
                    Mix(rightArm, 12f, 0, 38f, weight);
                    Mix(leftElbow, -8f, 0, 103f, weight);
                    Mix(rightElbow, -8f, 0, -103f, weight);
                    break;
                case Stance.QuadStretch:   // 왼발로 서서 오른발을 뒤로 당겨 잡는다.
                    Mix(rightLeg, 8f, 0, 0, weight);
                    Mix(rightKnee, 132f, 0, 0, weight);
                    Mix(leftKnee, 6f, 0, 0, weight);
                    Mix(rightArm, 30f, 0, 4f, weight);
                    Mix(rightElbow, 8f, 0, 0, weight);
                    Mix(leftArm, -15f, 0, -48f + 6f * Mathf.Sin(time * 2.3f + own), weight);
                    Mix(chest, 8f, 0, 0, weight);
                    break;
                case Stance.ArmStretch:    // 오른팔을 가슴 앞으로 가로질러 왼팔로 당긴다.
                    Mix(rightArm, -82f, -62f, 0, weight);
                    Mix(rightElbow, -6f, 0, 0, weight);
                    Mix(leftArm, -42f, 22f, 0, weight);
                    Mix(leftElbow, -105f, 0, 0, weight);
                    Mix(chest, 3f, -10f, 0, weight);
                    break;
                case Stance.SideBend:      // 두 팔을 머리 위로 올리고 좌우로 숙인다.
                    float side = Mathf.Sin(time * 1.9f + own);
                    Mix(leftArm, -6f, 0, -168f, weight);
                    Mix(rightArm, -6f, 0, 168f, weight);
                    Mix(leftElbow, 0, 0, 12f, weight);
                    Mix(rightElbow, 0, 0, -12f, weight);
                    Mix(chest, 0, 0, 24f * side, weight);
                    break;
                case Stance.Twist:         // 팔꿈치를 들고 상체를 좌우로 돌린다.
                    float turn = Mathf.Sin(time * 3f + own);
                    Mix(leftArm, -20f, 0, -75f, weight);
                    Mix(rightArm, -20f, 0, 75f, weight);
                    Mix(leftElbow, -110f, 0, 0, weight);
                    Mix(rightElbow, -110f, 0, 0, weight);
                    Mix(chest, 4f, 42f * turn, 0, weight);
                    break;
                case Stance.Hop:           // 제자리에서 가볍게 뛴다.
                    float beat = Mathf.Sin(time * 8f + own);
                    float up = Mathf.Abs(beat);
                    body.localPosition = new Vector3(0, 0.09f * up * weight, 0);
                    Mix(leftLeg, -14f - 22f * Mathf.Max(0, beat), 0, 0, weight);
                    Mix(rightLeg, -14f - 22f * Mathf.Max(0, -beat), 0, 0, weight);
                    Mix(leftKnee, 22f + 45f * Mathf.Max(0, beat), 0, 0, weight);
                    Mix(rightKnee, 22f + 45f * Mathf.Max(0, -beat), 0, 0, weight);
                    Mix(leftArm, -10f - 14f * beat, 0, -8f, weight);
                    Mix(rightArm, -10f + 14f * beat, 0, 8f, weight);
                    Mix(leftElbow, -70f, 0, 0, weight);
                    Mix(rightElbow, -70f, 0, 0, weight);
                    break;
            }
        }

        static readonly Stance[] WarmUps = { Stance.QuadStretch, Stance.HandsOnHips, Stance.ArmStretch, Stance.Hop, Stance.HandsBack, Stance.SideBend, Stance.Relaxed, Stance.Twist };
        const float WarmUpLength = 4.5f, WarmUpFade = 0.7f;

        /// <summary>기다리는 동안 몸 풀기를 차례로 바꾼다. slot이 다르면 동작과 박자가 다르다.</summary>
        public void WarmUp(float time, int slot)
        {
            float local = time + slot * 1.37f % WarmUpLength;
            int turn = (int)(local / WarmUpLength);
            float part = local - turn * WarmUpLength;
            float weight = Mathf.SmoothStep(0, 1, Mathf.Min(part, WarmUpLength - part) / WarmUpFade);
            // 막 자리에 선 순간에는 편한 자세에서 시작한다.
            weight *= Mathf.Clamp01(time / WarmUpFade);
            Idle(time, WarmUps[(slot * 3 + turn) % WarmUps.Length], weight);
        }

        /// <summary>골키퍼의 준비 자세. 무릎을 굽히고 두 팔을 벌려 슛에 대비한다.</summary>
        public void Set(float time)
        {
            float t = time * 3.4f + variation * 40f;   // 선수마다 박자가 다르게
            float sway = Mathf.Sin(t * 0.5f);
            float bob = Mathf.Abs(Mathf.Sin(t));
            body.localPosition = new Vector3(0.035f * sway, -0.045f + 0.025f * bob, 0);
            body.localRotation = Quaternion.Euler(6f, 0, 0);
            chest.localRotation = Quaternion.Euler(7f, 7f * sway, 0);
            // 골키퍼마다 다리를 벌리는 폭, 무릎을 굽히는 정도, 팔을 벌리는 폭이 다르다.
            leftLeg.localRotation = Quaternion.Euler(-20f, 0, -keepSpread);
            rightLeg.localRotation = Quaternion.Euler(-20f, 0, keepSpread);
            leftKnee.localRotation = Quaternion.Euler(keepBend + 6f * sway, 0, 0);
            rightKnee.localRotation = Quaternion.Euler(keepBend - 6f * sway, 0, 0);
            leftArm.localRotation = Quaternion.Euler(-12f + 5f * bob, 0, -keepArms);
            rightArm.localRotation = Quaternion.Euler(-12f + 5f * bob, 0, keepArms);
            leftElbow.localRotation = rightElbow.localRotation = Quaternion.Euler(-45f, 0, 0);
        }

        static void Mix(Transform joint, float x, float y, float z, float amount)
        {
            joint.localRotation = Quaternion.Slerp(joint.localRotation, Quaternion.Euler(x, y, z), amount);
        }
    }

    /// <summary>등번호. 글꼴 대신 막대 7개로 숫자를 만들어 다른 물체에 올바르게 가려진다.</summary>
    static class Digits
    {
        // 위, 오른쪽위, 오른쪽아래, 아래, 왼쪽아래, 왼쪽위, 가운데
        static readonly string[] Segments = { "1111110", "0110000", "1101101", "1111001", "0110011", "1011011", "1011111", "1110000", "1111111", "1111011" };

        /// <summary>surface는 상의의 꼭짓점(root 좌표). 막대마다 그 자리의 가장 뒤쪽 면에 붙인다.</summary>
        public static void Make(Transform root, Transform bone, int number, Vector3 center, Color color, List<Vector3> surface)
        {
            string text = number.ToString();
            for (int i = 0; i < text.Length; i++)
            {
                float x = center.x + (i - (text.Length - 1) / 2f) * 0.11f;
                var on = Segments[text[i] - '0'];
                Vector3[] at = { new Vector3(0, 0.08f), new Vector3(0.035f, 0.04f), new Vector3(0.035f, -0.04f), new Vector3(0, -0.08f), new Vector3(-0.035f, -0.04f), new Vector3(-0.035f, 0.04f), Vector3.zero };
                for (int s = 0; s < 7; s++)
                {
                    if (on[s] != '1') continue;
                    bool flat = s == 0 || s == 3 || s == 6;
                    var spot = new Vector3(x, center.y, 0) + at[s];
                    spot.z = Back(surface, spot) - 0.004f;
                    var bar = Shapes.Make(PrimitiveType.Cube, root, spot,
                        flat ? new Vector3(0.085f, 0.022f, 0.008f) : new Vector3(0.022f, 0.085f, 0.008f), color);
                    bar.SetParent(bone, true);
                }
            }
        }

        static float Back(List<Vector3> surface, Vector3 spot)
        {
            // 꼭짓점이 드문 곳은 범위를 넓혀 찾는다.
            for (float reach = 0.05f; reach < 0.3f; reach *= 1.6f)
            {
                float z = float.MaxValue;
                foreach (var v in surface)
                    if (Mathf.Abs(v.x - spot.x) < reach && Mathf.Abs(v.y - spot.y) < reach) z = Mathf.Min(z, v.z);
                if (z < float.MaxValue) return z;
            }
            return -0.14f;
        }
    }

    public static class Shapes
    {
        static readonly Dictionary<Color, Material> Cache = new Dictionary<Color, Material>();
        static Material lit;

        public static Transform Make(PrimitiveType type, Transform parent, Vector3 position, Vector3 scale, Color color)
        {
            var go = GameObject.CreatePrimitive(type);
            Object.Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localScale = scale;

            var renderer = go.GetComponent<Renderer>();
            Material material;
            // 같은 색은 재질을 공유해 개수를 줄인다.
            if (!Cache.TryGetValue(color, out material) || material == null)
            {
                // 빌드한 게임에서는 도형의 기본 재질이 URP용이 아니라 자홍색이 되므로,
                // 빌드에 담아 둔 URP Lit 재질을 바탕으로 만든다. 아직 빌드한 적이 없는 프로젝트의 에디터에서는 기본 재질을 쓴다.
                if (lit == null) lit = Resources.Load<Material>("Build/Lit");
                material = new Material(lit != null ? lit : renderer.sharedMaterial) { color = color };
                material.SetFloat("_Smoothness", 0.12f);   // 잔디와 천이 번들거리지 않게
                Cache[color] = material;
            }
            renderer.sharedMaterial = material;
            return go.transform;
        }
    }
}
