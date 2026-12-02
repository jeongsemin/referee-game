using System.Collections.Generic;
using RefereeGame.Core;
using UnityEngine;
using Position = RefereeGame.Core.Position;

namespace RefereeGame.Game
{
    /// <summary>
    /// 하이라이트 장면을 시간 t(0~Duration)의 함수로 그린다.
    /// 덕분에 일시정지, 슬로모션, 다시 보기가 시간 값만 바꾸면 된다.
    /// 사건 지점은 원점, 공격 방향은 +z.
    /// </summary>
    public sealed class HighlightStage
    {
        public const float Duration = 3.2f;
        public const float Moment = 1.9f;   // 접촉 또는 패스 순간

        readonly Transform root;
        readonly Camera camera;
        readonly PlayerFigure attacker, defender, passer, support;
        readonly List<PlayerFigure> others = new List<PlayerFigure>();
        readonly Transform ball, goalArea;
        readonly PlayerFigure keeper;
        readonly Transform counterGoal;
        Scenario scenario;
        public readonly Stadium Stadium;

        public HighlightStage(Camera camera)
        {
            this.camera = camera;
            root = new GameObject("Stage").transform;
            BuildPitch();
            Stadium = new Stadium(root);

            var red = new Color(0.85f, 0.12f, 0.12f);
            var blue = new Color(0.12f, 0.28f, 0.85f);
            attacker = new PlayerFigure(root, red, Color.white, 9);
            passer = new PlayerFigure(root, red, Color.white, 10);
            defender = new PlayerFigure(root, blue, Color.black, 4);
            support = new PlayerFigure(root, blue, Color.black, 5);
            int[] numbers = { 7, 2, 11, 6 };
            for (int i = 0; i < 4; i++)
                others.Add(new PlayerFigure(root, i % 2 == 0 ? red : blue, i % 2 == 0 ? Color.white : Color.black, numbers[i]));

            // 연속 장면에서 쓰는 반대편 골대와 골키퍼
            counterGoal = new GameObject("CounterGoal").transform;
            counterGoal.SetParent(root, false);
            Line(counterGoal, new Vector3(0, 0, -26), new Vector3(30, 0.02f, 0.12f));
            Shapes.Make(PrimitiveType.Cube, counterGoal, new Vector3(-3.66f, 1.22f, -26), new Vector3(0.12f, 2.44f, 0.12f), Color.white);
            Shapes.Make(PrimitiveType.Cube, counterGoal, new Vector3(3.66f, 1.22f, -26), new Vector3(0.12f, 2.44f, 0.12f), Color.white);
            Shapes.Make(PrimitiveType.Cube, counterGoal, new Vector3(0, 2.44f, -26), new Vector3(7.44f, 0.12f, 0.12f), Color.white);
            keeper = new PlayerFigure(root, new Color(0.95f, 0.55f, 0.1f), Color.black, 1);
            counterGoal.gameObject.SetActive(false);
            keeper.Root.gameObject.SetActive(false);

            ball = Shapes.Make(PrimitiveType.Sphere, root, Vector3.zero, Vector3.one * 0.24f, Color.white);

            goalArea = new GameObject("PenaltyArea").transform;
            goalArea.SetParent(root, false);
            Line(goalArea, new Vector3(0, 0, -5), new Vector3(30, 0.02f, 0.12f));
            Line(goalArea, new Vector3(-15, 0, 3), new Vector3(0.12f, 0.02f, 16));
            Line(goalArea, new Vector3(15, 0, 3), new Vector3(0.12f, 0.02f, 16));
            Line(goalArea, new Vector3(0, 0, 11), new Vector3(60, 0.02f, 0.12f));
            Shapes.Make(PrimitiveType.Cube, goalArea, new Vector3(-3.66f, 1.22f, 11), new Vector3(0.12f, 2.44f, 0.12f), Color.white);
            Shapes.Make(PrimitiveType.Cube, goalArea, new Vector3(3.66f, 1.22f, 11), new Vector3(0.12f, 2.44f, 0.12f), Color.white);
            Shapes.Make(PrimitiveType.Cube, goalArea, new Vector3(0, 2.44f, 11), new Vector3(7.44f, 0.12f, 0.12f), Color.white);
        }

        void BuildPitch()
        {
            for (int i = -6; i <= 6; i++)
            {
                var green = i % 2 == 0 ? new Color(0.09f, 0.30f, 0.10f) : new Color(0.11f, 0.35f, 0.12f);
                Shapes.Make(PrimitiveType.Cube, root, new Vector3(0, -0.06f, i * 6f), new Vector3(90, 0.1f, 6), green);
            }
        }

        static void Line(Transform parent, Vector3 position, Vector3 scale)
        {
            Shapes.Make(PrimitiveType.Cube, parent, position, scale, Color.white);
        }

        /// <summary>두 달리기 유형을 같은 속도로 나란히 보여 준다.</summary>
        public void PoseRunCompare(float time, float speed)
        {
            ShowOnly(attacker, defender);
            goalArea.gameObject.SetActive(false);
            ball.gameObject.SetActive(false);

            float distance = time * speed;
            float z = Mathf.Repeat(distance, 30f) - 15f;
            // 가까운 쪽이 총총형(9번), 뒤쪽이 성큼형(4번). 서로 가리지 않게 앞뒤를 어긋나게 둔다.
            attacker.Reset();
            attacker.Place(new Vector3(-0.4f, 0, z + 1f), Vector3.forward);
            attacker.Run(distance, speed);
            defender.Reset();
            defender.Place(new Vector3(0.4f, 0, z - 1f), Vector3.forward);
            defender.Run(distance, speed);

            // 옆에서 나란히 따라가며 본다.
            camera.transform.position = new Vector3(-4.6f, 1.15f, z);
            camera.transform.LookAt(new Vector3(0, 0.9f, z));
            camera.fieldOfView = 40f;
        }

        void ShowOnly(params PlayerFigure[] shown)
        {
            var all = new List<PlayerFigure>(others) { attacker, defender, passer, support };
            foreach (var figure in all)
                figure.Root.gameObject.SetActive(shown.Length == 0 || System.Array.IndexOf(shown, figure) >= 0);
        }

        public void Load(Scenario next, int seed)
        {
            ShowOnly();
            ball.gameObject.SetActive(true);
            counterGoal.gameObject.SetActive(false);
            keeper.Root.gameObject.SetActive(false);
            scenario = next;
            goalArea.gameObject.SetActive(next.InBox);
            var random = new System.Random(seed);
            for (int i = 0; i < others.Count; i++)
            {
                // 심판 위치는 모두 -x 쪽이므로 주변 선수는 +x 쪽에 두어 시야 앞을 막지 않는다.
                var spot = new Vector3(5f + (float)random.NextDouble() * 8f, 0, -5f + i * 3.5f);
                others[i].Reset();
                others[i].Place(spot, -spot);
            }
        }

        bool IsOffsideScene { get { return scenario.Incident == Incident.Offside || scenario.Incident == Incident.Onside; } }
        bool IsArmScene { get { return scenario.Incident == Incident.Handball || scenario.Incident == Incident.NaturalArm; } }

        public void Pose(float t)
        {
            attacker.Reset();
            defender.Reset();
            passer.Reset();
            support.Reset();

            if (IsOffsideScene) PoseOffside(t);
            else if (IsArmScene) PoseArm(t);
            else PoseTackle(t);
        }

        void PoseTackle(float t)
        {
            float approach = Mathf.Clamp01(t / Moment);
            float after = Mathf.Clamp01((t - Moment) / 0.5f);
            bool dive = scenario.Incident == Incident.Dive;
            bool clean = scenario.Incident == Incident.CleanTackle;
            bool foul = scenario.Incident == Incident.FoulTackle;

            // 강도가 셀수록 태클 속도가 빠르고 더 깊게 들어간다.
            float depth = foul ? (int)scenario.Severity * 0.22f : 0f;
            Vector3 attackerAt = Vector3.Lerp(new Vector3(0, 0, -7), new Vector3(0, 0, -0.1f), approach);
            float startDistance = 4f + (foul ? (int)scenario.Severity * 1.8f : 0f);
            // 다이브는 발이 닿지 않는 거리에서 태클이 멈춘다.
            float stopDistance = dive ? 0.8f + scenario.Margin : 0.75f - depth;
            Vector3 defenderAt = Vector3.Lerp(new Vector3(startDistance, 0, 0.35f), new Vector3(stopDistance, 0, 0.15f), approach * approach);

            attackerAt.z += after * (dive ? 1.4f : 0.7f);
            attacker.Place(attackerAt, Vector3.forward);
            defender.Place(defenderAt, Vector3.left);
            passer.Place(new Vector3(4, 0, -7), new Vector3(-1, 0, 1));
            support.Place(new Vector3(-1.5f, 0, 6), Vector3.back);

            if (t < Moment) attacker.Run(6.9f * approach, 6.9f / Moment);
            // 수비수는 태클을 시작하기 전까지 달려온다.
            float reach = startDistance - stopDistance;
            if (t < Moment - 0.45f) defender.Run(reach * approach * approach, reach / Moment);
            else defender.Tackle(Mathf.Clamp01((t - Moment + 0.45f) / 0.4f));

            // 다이브는 한 박자 늦게 넘어진다.
            float fall = dive ? Mathf.Clamp01((t - Moment - 0.25f) / 0.45f) : after;
            if (fall > 0) attacker.Fall(fall, dive || (foul && scenario.Severity == Severity.Excessive));

            Vector3 ballAt = attackerAt + new Vector3(0.1f, 0.12f, 0.65f);
            if (t > Moment)
            {
                float roll = t - Moment;
                // 깨끗한 태클은 공이 옆으로 튀어 나간다.
                ballAt = new Vector3(0.1f, 0.12f, 0.55f) + (clean ? new Vector3(-6f, 0, 1.5f) : new Vector3(0, 0, 2.5f)) * roll;
            }
            ball.localPosition = ballAt;
        }

        void PoseArm(float t)
        {
            bool handball = scenario.Incident == Incident.Handball;
            float flight = Mathf.Clamp01((t - 1.0f) / (Moment - 1.0f));
            float after = Mathf.Max(0, t - Moment);

            attacker.Place(new Vector3(0, 0, -9), Vector3.forward);
            defender.Place(Vector3.zero, Vector3.back);
            passer.Place(new Vector3(6, 0, -6), Vector3.left);
            support.Place(new Vector3(2.5f, 0, 1), Vector3.back);

            // 수비수는 -z를 보므로 오른팔은 -x 쪽이다.
            if (handball) defender.ArmOut(Mathf.Clamp01((t - 1.2f) / 0.5f));

            Vector3 hit = handball ? new Vector3(-0.31f - 0.4f, 1.45f, -0.05f) : new Vector3(-0.31f, 1.15f, -0.12f);
            Vector3 start = new Vector3(0, 0.15f, -8.4f);
            Vector3 at = Vector3.Lerp(start, hit, flight);
            if (after > 0) at = hit + new Vector3(-1.5f, -1.4f, -3f) * after;
            at.y = Mathf.Max(0.12f, at.y);
            ball.localPosition = at;
            if (t > 0.7f && t < 1.15f) attacker.Tackle(0.25f);
        }

        void PoseOffside(float t)
        {
            // 패스 순간(Moment) 공격수와 최종 수비수의 앞뒤 차이가 정답이다.
            float lead = scenario.Incident == Incident.Offside ? scenario.Margin : -scenario.Margin;
            float line = 2f;
            float attackerZ = line + lead + (t - Moment) * 4.2f;
            float defenderZ = line + (t - Moment) * 1.2f;

            passer.Place(new Vector3(-3, 0, -9), new Vector3(0.4f, 0, 1));
            attacker.Place(new Vector3(4, 0, attackerZ), Vector3.forward);
            defender.Place(new Vector3(-1, 0, defenderZ), Vector3.forward);
            support.Place(new Vector3(0, 0, 10), Vector3.back);
            attacker.Run(4.2f * t, 4.2f);
            defender.Run(1.2f * t + 0.5f, 1.2f);

            Vector3 from = new Vector3(-2.8f, 0.12f, -8.4f);
            Vector3 to = new Vector3(4, 0.12f, line + lead + 6f);
            float flight = Mathf.Clamp01((t - Moment) / (Duration - Moment));
            ball.localPosition = Vector3.Lerp(from, to, flight);
        }

        /// <summary>
        /// 심판 1인칭 시점. 위치에 따라 가려지는 정도가 달라진다.
        /// 심판은 뛰어서 위치로 이동하며, 흔들림도 t의 함수라 다시 보기에서 똑같이 재현된다.
        /// </summary>
        public void Look(Position position, float t = Duration)
        {
            Vector3 eye;
            switch (position)
            {
                case Position.Behind: eye = new Vector3(-0.6f, 1.75f, -11f); break;
                case Position.Side: eye = new Vector3(-9f, 1.75f, 0.2f); break;
                default: eye = new Vector3(-15f, 1.75f, -13f); break;
            }
            if (IsOffsideScene && position == Position.Side) eye = new Vector3(-13f, 1.75f, 2f);
            // 접촉 순간까지 달려가 멈춘다.
            float arrive = Mathf.SmoothStep(0, 1, Mathf.Clamp01(t / (Moment - 0.15f)));
            float running = 1f - arrive;
            var back = new Vector3(eye.x, 0, eye.z).normalized;
            eye += back * (5f * running);
            float step = Mathf.Min(1f, running * 4f);
            eye.y += Mathf.Abs(Mathf.Sin(t * 9f)) * 0.09f * step;
            eye.x += Mathf.Sin(t * 9f) * 0.03f * step;
            camera.transform.position = eye;

            // 달리는 동안에는 공 쪽을 조금 따라간다. 시선을 낮게 두어 판정창에 가리지 않게 한다.
            var target = new Vector3(0, position == Position.Far ? -1.2f : -0.5f, IsOffsideScene ? 1f : 0f);
            var follow = ball.localPosition - target;
            follow.y = 0;
            target += follow * (0.25f * running);
            camera.transform.LookAt(target);
            camera.transform.Rotate(0, 0, Mathf.Sin(t * 9f) * 0.9f * step, Space.Self);
            // 뛸 때는 넓게, 멈춰서 볼 때는 시선이 좁아진다.
            camera.fieldOfView = Mathf.Lerp(position == Position.Far ? 36f : 44f, 58f, running);
        }

        public void LookFromVar()
        {
            // 오프사이드는 거의 수직, 핸드볼은 팔 쪽 대각선, 태클은 위에서 비스듬히.
            Vector3 eye = IsOffsideScene ? new Vector3(0.2f, 24f, 1.9f)
                : IsArmScene ? new Vector3(-4.5f, 5f, -4.5f)
                : new Vector3(0.5f, 8f, -6f);
            camera.transform.position = eye;
            camera.transform.LookAt(new Vector3(0.8f, 0f, IsOffsideScene ? 2f : 0f));
            camera.fieldOfView = 48f;
        }

        /// <summary>연속 장면 준비. 이후 PoseSequence/LookSequence를 시간만 바꿔 부른다.</summary>
        public void LoadSequence(int seed)
        {
            Load(new Scenario { Incident = Incident.CleanTackle }, seed);
            counterGoal.gameObject.SetActive(true);
            keeper.Root.gameObject.SetActive(true);
        }

        static float Part(float t, float from, float to) { return Mathf.Clamp01((t - from) / (to - from)); }

        /// <summary>태클(1.9초) → 청해 5번이 공을 잡아 역습 → 슛(6.4초) → 득점(7.2초).</summary>
        public void PoseSequence(float t, bool foul)
        {
            attacker.Reset(); defender.Reset(); passer.Reset(); support.Reset(); keeper.Reset();

            float approach = Part(t, 0, Moment);
            var attackerAt = Vector3.Lerp(new Vector3(0, 0, -7), new Vector3(0, 0, -0.1f), approach);
            attackerAt.z += Part(t, Moment, Moment + 0.5f) * 0.7f;
            attacker.Place(attackerAt, Vector3.forward);
            if (t < Moment) attacker.Run(6.9f * approach, 6.9f / Moment);
            else attacker.Fall(Part(t, Moment, Moment + 0.5f), false);

            // 파울은 다리 깊숙이, 정상 태클은 공만 닿는 거리에서 멈춘다.
            float stop = foul ? 0.55f : 1.15f;
            defender.Place(Vector3.Lerp(new Vector3(4, 0, 0.35f), new Vector3(stop, 0, 0.15f), approach * approach), Vector3.left);
            if (t < Moment - 0.45f) defender.Run((4f - stop) * approach * approach, (4f - stop) / Moment);
            else defender.Tackle(Part(t, Moment - 0.45f, Moment - 0.05f));

            // 청해 5번: 흐른 공을 잡고 반대편 골대로 달린다.
            var pickup = new Vector3(-1.2f, 0, -3f);
            var shootFrom = new Vector3(0.5f, 0, -18f);
            float toBall = Part(t, 0.8f, 2.7f), carry = Part(t, 2.7f, 6.4f);
            var runnerStart = new Vector3(-3, 0, 3);
            var runnerAt = t < 2.7f ? Vector3.Lerp(runnerStart, pickup, toBall) : Vector3.Lerp(pickup, shootFrom, carry);
            support.Place(runnerAt, t < 2.7f ? pickup - runnerStart : shootFrom - pickup);
            if (t < 2.7f) support.Run(Vector3.Distance(runnerStart, pickup) * toBall, 4f);
            else if (t < 6.4f) support.Run(Vector3.Distance(pickup, shootFrom) * carry, 4.5f);
            else if (t > PlaySequence.GoalTime) support.Protest(t);   // 골 세리머니

            // 홍룡 10번이 뒤쫓는다.
            float chase = Part(t, 2.2f, 7f);
            passer.Place(Vector3.Lerp(new Vector3(4, 0, -4), new Vector3(2.5f, 0, -17f), chase), new Vector3(-0.1f, 0, -1));
            if (t > 2.2f && t < 7f) passer.Run(13f * chase, 3.5f);

            keeper.Place(new Vector3(Mathf.Lerp(0, -0.9f, Part(t, 6.5f, 7f)), 0, -25f), Vector3.forward);
            if (t > 6.6f) keeper.Fall(Part(t, 6.6f, 7.1f), true);

            var dribble = new Vector3(0.05f, 0.12f, -0.7f);
            var atContact = new Vector3(0.1f, 0.12f, 0.55f);
            Vector3 ballAt;
            if (t < Moment) ballAt = attackerAt + new Vector3(0.1f, 0.12f, 0.65f);
            else if (t < 2.7f) ballAt = Vector3.Lerp(atContact, pickup + dribble, Part(t, Moment, 2.7f));
            else if (t < 6.4f) ballAt = runnerAt + dribble;
            else ballAt = Vector3.Lerp(shootFrom + dribble, new Vector3(2.4f, 0.5f, -27f), Part(t, 6.4f, PlaySequence.GoalTime));
            ball.localPosition = ballAt;
        }

        /// <summary>심판은 접촉을 지켜본 뒤 역습을 따라 뛴다.</summary>
        public void LookSequence(float t)
        {
            float follow = Mathf.SmoothStep(0, 1, Part(t, 2.6f, 7f));
            float running = Mathf.Sin(follow * Mathf.PI);
            var eye = new Vector3(-10f, 1.75f, Mathf.Lerp(0.2f, -17f, follow));
            eye.y += Mathf.Abs(Mathf.Sin(t * 9f)) * 0.09f * running;
            camera.transform.position = eye;
            var ballAt = ball.localPosition;
            var target = Vector3.Lerp(new Vector3(0, -0.5f, 0), new Vector3(ballAt.x, -0.2f, ballAt.z), Part(t, 2.3f, 3.5f));
            camera.transform.LookAt(target);
            camera.fieldOfView = 46f + 8f * running;
        }

        /// <summary>항의하러 다가오는 선수. progress 0→1.</summary>
        public void PoseProtest(Call call, float progress, float time)
        {
            var eye = camera.transform.position;
            var ahead = camera.transform.forward;
            ahead.y = 0;
            ahead.Normalize();
            var near = new Vector3(eye.x, 0, eye.z) + ahead * 2.8f;
            // 내 판정으로 손해를 본 쪽이 항의한다(정답이 드러나지 않게).
            var protester = call == Call.Foul ? defender : attacker;
            protester.Reset();
            protester.Place(Vector3.Lerp(near + ahead * 5f, near, progress), -ahead);
            if (progress < 1f) protester.Run(5f * progress, 4.5f);
            else protester.Protest(time);
        }
    }
}
