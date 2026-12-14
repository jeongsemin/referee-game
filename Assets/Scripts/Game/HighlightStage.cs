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
    public sealed partial class HighlightStage
    {
        public const float Duration = 3.2f;
        public const float Moment = 1.9f;   // 접촉 또는 패스 순간

        readonly Transform root;
        readonly Camera camera;
        readonly PlayerFigure passer, support;
        PlayerFigure attacker, defender;   // 퇴장당하면 같은 팀 다른 선수로 바뀐다
        readonly List<PlayerFigure> others = new List<PlayerFigure>();
        readonly Transform ball, goalArea;
        readonly PlayerFigure keeper;
        readonly Transform counterGoal;
        readonly GoalNet counterNet;
        Scenario scenario;
        public readonly Stadium Stadium;
        // 일반 진행과 경기 전후에만 나오는 나머지 선수 (팀당 6명)
        readonly PlayerFigure[] redExtras = new PlayerFigure[6], blueExtras = new PlayerFigure[6];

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

            int[] redNumbers = { 2, 4, 5, 3, 6, 8 }, blueNumbers = { 9, 3, 11, 8, 7, 10 };
            for (int i = 0; i < 6; i++)
            {
                redExtras[i] = new PlayerFigure(root, red, Color.white, redNumbers[i]);
                blueExtras[i] = new PlayerFigure(root, blue, Color.black, blueNumbers[i]);
                redExtras[i].Root.gameObject.SetActive(false);
                blueExtras[i].Root.gameObject.SetActive(false);
            }

            // 연속 장면에서 쓰는 반대편 골대와 골키퍼
            counterGoal = new GameObject("CounterGoal").transform;
            counterGoal.SetParent(root, false);
            Line(counterGoal, new Vector3(0, 0, -26), new Vector3(30, 0.02f, 0.12f));
            Shapes.Make(PrimitiveType.Cube, counterGoal, new Vector3(-3.66f, 1.22f, -26), new Vector3(0.12f, 2.44f, 0.12f), Color.white);
            Shapes.Make(PrimitiveType.Cube, counterGoal, new Vector3(3.66f, 1.22f, -26), new Vector3(0.12f, 2.44f, 0.12f), Color.white);
            Shapes.Make(PrimitiveType.Cube, counterGoal, new Vector3(0, 2.44f, -26), new Vector3(7.44f, 0.12f, 0.12f), Color.white);
            counterNet = Net(counterGoal, new Vector3(0, 0, -26), Vector3.right, Vector3.back);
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
            Net(goalArea, new Vector3(0, 0, 11), Vector3.right, Vector3.forward);
            // +z 골문은 청해의 것이므로 청해 골키퍼 색을 쓴다.
            sceneKeeper = new PlayerFigure(goalArea, AwayKeeperShirt, Color.black, 1);
        }

        // 잔디 질감은 ambientCG의 CC0 텍스처다(Assets/Resources/Grass/SOURCE.txt).
        void BuildPitch()
        {
            var pitch = Shapes.Make(PrimitiveType.Cube, root, new Vector3(0, -0.06f, 0), new Vector3(90, 0.1f, 78), Color.white);
            var material = new Material(Resources.Load<Shader>("Grass/Pitch"));
            material.SetTexture("_BaseMap", Resources.Load<Texture2D>("Grass/GrassColor"));
            material.SetTexture("_NormalMap", Resources.Load<Texture2D>("Grass/GrassNormal"));
            pitch.GetComponent<Renderer>().sharedMaterial = material;
        }

        static void Line(Transform parent, Vector3 position, Vector3 scale)
        {
            Shapes.Make(PrimitiveType.Cube, parent, position, scale, Color.white);
        }

        /// <summary>두 달리기 유형을 같은 속도로 나란히 보여 준다.</summary>
        public void PoseRunCompare(float time, float speed)
        {
            ShowOnly(attacker, defender);
            HideKeepers();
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
            RunAmount = 0;
        }

        void ShowOnly(params PlayerFigure[] shown)
        {
            var all = new List<PlayerFigure>(others) { attacker, defender, passer, support };
            foreach (var figure in all)
                figure.Root.gameObject.SetActive(shown.Length == 0 || System.Array.IndexOf(shown, figure) >= 0);
            // 나머지 선수는 지정했을 때만 보인다.
            foreach (var extras in new[] { redExtras, blueExtras })
                foreach (var figure in extras)
                    figure.Root.gameObject.SetActive(System.Array.IndexOf(shown, figure) >= 0);
        }

        public void Load(Scenario next, int seed)
        {
            HideCeremony();
            ShowVarLines(false);
            protester = null;
            RunAmount = 0;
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

        // 장면에 직접 나오지 않는 12명. 판정 장면에서도 경기장에 선수가 가득 차 보이도록 주변에 세운다.
        PlayerFigure[] bystanders;
        static readonly Stance[] BystanderStances = { Stance.HandsOnHips, Stance.Relaxed, Stance.HandsBack, Stance.Relaxed, Stance.HandsOnHips };

        /// <summary>판정 장면을 불러오고 나머지 선수를 사건 지점 둘레에 세운다.</summary>
        public void LoadScene(Scenario next, int seed)
        {
            Load(next, seed);
            // 퇴장 교체로 구성이 바뀔 수 있어 장면마다 다시 모은다.
            bystanders = new PlayerFigure[12];
            for (int i = 0; i < 6; i++) { bystanders[i * 2] = redExtras[i]; bystanders[i * 2 + 1] = blueExtras[i]; }
            var random = new System.Random(seed * 31 + 7);
            for (int i = 0; i < bystanders.Length; i++)
            {
                float angle, distance = 11f + (float)random.NextDouble() * 13f;
                Vector3 spot;
                if (IsOffsideScene)
                {
                    // 오프사이드 줄(z=2) 뒤쪽에만 세워 마지막 수비수 판단에 끼어들지 않게 한다.
                    spot = new Vector3(4f + (float)random.NextDouble() * 14f, 0, -4f - (float)random.NextDouble() * 22f);
                }
                else
                {
                    // 심판이 서는 쪽(-x와 -z 사이)은 비우고 사건 뒤쪽에 둔다.
                    angle = Mathf.Lerp(-30f, 150f, (i + (float)random.NextDouble() * 0.8f) / bystanders.Length) * Mathf.Deg2Rad;
                    spot = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * distance;
                }
                spot.x = Mathf.Clamp(spot.x, -16f, 22f);
                spot.z = Mathf.Clamp(spot.z, -26f, 26f);
                bystanders[i].Root.gameObject.SetActive(true);
                bystanders[i].Reset();
                bystanders[i].Place(spot, -spot);
            }
        }

        void PoseBystanders(float t)
        {
            if (bystanders == null) return;
            for (int i = 0; i < bystanders.Length; i++)
            {
                if (!bystanders[i].Root.gameObject.activeSelf) continue;
                bystanders[i].Reset();
                bystanders[i].Idle(t, BystanderStances[i % BystanderStances.Length], 1f);
            }
        }

        bool IsOffsideScene { get { return scenario.Incident == Incident.Offside || scenario.Incident == Incident.Onside; } }

        /// <summary>지금 불러온 장면이 오프사이드 판정인가.</summary>
        public bool OffsideScene { get { return IsOffsideScene; } }
        bool IsArmScene { get { return scenario.Incident == Incident.Handball || scenario.Incident == Incident.NaturalArm; } }

        public void Pose(float t)
        {
            attacker.Reset();
            defender.Reset();
            passer.Reset();
            support.Reset();

            // 장면에 직접 관여하지 않는 선수도 가만히 굳어 있지 않게 한다.
            foreach (var figure in others) { figure.Reset(); figure.Ready(t); }
            passer.Ready(t);
            support.Ready(t);
            PoseBystanders(t);

            if (IsOffsideScene) PoseOffside(t);
            else if (IsArmScene) PoseArm(t);
            else PoseTackle(t);
            PoseSceneKeeper(t);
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

        /// <summary>뛰는 정도(0~1)와 걸음 위상. 화면 가장자리의 팔 흔들림에 쓴다.</summary>
        public float RunAmount { get; private set; }
        public float RunPhase { get; private set; }

        // 심판 카메라는 광각이라 세로 화각이 넓고, 시선은 수평에 가깝다.
        const float RunningView = 66f, SettledView = 58f, StrideLength = 1.5f;

        /// <summary>
        /// 심판의 머리. 바라볼 곳은 방향(좌우)에만 쓰고 고개 각도는 거의 수평으로 둔다.
        /// 걸음의 흔들림은 이동 거리와 속도에서 계산해 다시 보기에서 똑같이 재현된다.
        /// </summary>
        void Head(Vector3 eye, Vector3 focus, float pitch, float travelled, float speed, float view)
        {
            float amount = Mathf.Clamp01(speed / 4.5f);
            float phase = Mathf.PI * travelled / StrideLength;
            var heading = focus - eye;
            heading.y = 0;
            var facing = Quaternion.LookRotation(heading);
            eye.y += (Mathf.Abs(Mathf.Sin(phase)) - 0.5f) * 0.1f * amount;
            eye += facing * Vector3.right * (Mathf.Sin(phase) * 0.04f * amount);
            camera.transform.position = eye;
            camera.transform.rotation = facing * Quaternion.Euler(
                pitch + Mathf.Abs(Mathf.Cos(phase)) * 0.8f * amount, Mathf.Sin(phase) * 0.6f * amount, Mathf.Sin(phase) * 1.5f * amount);
            camera.fieldOfView = view;
            RunAmount = amount;
            RunPhase = phase;
        }

        /// <summary>
        /// 심판 1인칭 시점. 위치에 따라 가려지는 정도가 달라진다.
        /// 심판은 곡선으로 뛰어 위치를 잡고 접촉 직전에 멈춘다.
        /// </summary>
        public void Look(Position position, float t = Duration)
        {
            ShowVarLines(false);
            Vector3 spot;
            switch (position)
            {
                case Position.Behind: spot = new Vector3(-1.2f, 1.72f, -9.5f); break;
                case Position.Side: spot = new Vector3(-8f, 1.72f, 0.2f); break;
                default: spot = new Vector3(-13f, 1.72f, -11f); break;
            }
            if (IsOffsideScene && position == Position.Side) spot = new Vector3(-12f, 1.72f, 2f);

            float run = Mathf.Clamp01(t / (Moment - 0.15f));
            float running = 1f - Mathf.SmoothStep(0, 1, run);
            var back = new Vector3(spot.x, 0, spot.z).normalized;
            var side = new Vector3(-back.z, 0, back.x);
            var eye = spot + back * (6f * running) + side * (2.5f * running * (1f - running) * 2f);
            float travelled = 6.5f * (1f - running);
            float speed = 6.5f * 6f * run * (1f - run) / (Moment - 0.15f);

            // 시선은 공을 조금 늦게 따라가며, 접촉 지점과 함께 담는다.
            var contact = new Vector3(0, 0, IsOffsideScene ? 1f : 0f);
            var focus = Vector3.Lerp(contact, ball.localPosition, 0.3f * running);
            Head(eye, focus, position == Position.Far ? 6f : 9f, travelled, speed,
                Mathf.Lerp(position == Position.Far ? 48f : SettledView, RunningView, running));
        }

        // VAR의 오프사이드 기준선: 패스 순간 마지막 수비수(파랑)와 공격수(빨강)의 자리에 긋는다.
        Transform varLines, varDefenderLine, varAttackerLine;

        void ShowVarLines(bool show)
        {
            if (show && varLines == null)
            {
                varLines = new GameObject("VarLines").transform;
                varLines.SetParent(root, false);
                varDefenderLine = Shapes.Make(PrimitiveType.Cube, varLines, Vector3.zero, new Vector3(40f, 0.02f, 0.09f), new Color(0.3f, 0.6f, 1f));
                varAttackerLine = Shapes.Make(PrimitiveType.Cube, varLines, Vector3.zero, new Vector3(40f, 0.02f, 0.09f), new Color(1f, 0.25f, 0.2f));
            }
            if (varLines == null) return;
            varLines.gameObject.SetActive(show);
            if (!show) return;
            float lead = scenario.Incident == Incident.Offside ? scenario.Margin : -scenario.Margin;
            varDefenderLine.localPosition = new Vector3(0, 0.04f, 2f);
            varAttackerLine.localPosition = new Vector3(0, 0.05f, 2f + lead);
        }

        /// <summary>
        /// VAR 시점. 접촉이 가까워질수록 접촉 지점을 당겨 본다. 장면의 시각만으로 정해져 다시 보기가 똑같다.
        /// 오프사이드는 패스하는 선수와 줄이 함께 보여야 하므로 당기지 않는다.
        /// </summary>
        public void LookFromVar(float t)
        {
            ShowVarLines(IsOffsideScene);
            float zoom = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(1.1f, Moment - 0.2f, t));
            Vector3 eye, focus;
            float view;
            if (IsOffsideScene)
            {
                // 거의 수직
                eye = new Vector3(0.2f, 24f, 1.9f);
                focus = new Vector3(0.8f, 0f, 2f);
                view = 48f;
            }
            else if (IsArmScene)
            {
                // 팔과 몸 사이가 벌어졌는지 보이도록 팔 쪽 앞에서 낮게 본다.
                eye = new Vector3(-2.2f, 3f, -6f);
                focus = new Vector3(-0.35f, 1.25f, 0f);
                view = Mathf.Lerp(34f, 20f, zoom);
            }
            else
            {
                // 공격수 앞쪽에서 비스듬히 내려다본다. 발 앞의 공이 몸에 가리지 않는다.
                // 다가올 때는 두 선수를 함께 담고, 접촉 때는 당겨 보고, 넘어지는 쪽으로 따라간다.
                eye = new Vector3(-2.5f, 6.5f, 6f);
                focus = Vector3.Lerp(new Vector3(1.2f, 0f, -1f), new Vector3(0.3f, 0.4f, 0.4f), zoom);
                focus.z += 0.8f * Mathf.Clamp01((t - Moment) / 0.5f);
                view = Mathf.Lerp(40f, 24f, zoom);
            }
            camera.transform.position = eye;
            camera.transform.LookAt(focus);
            camera.fieldOfView = view;
            RunAmount = 0;
        }

        /// <summary>연속 장면 준비. 이후 PoseSequence/LookSequence를 시간만 바꿔 부른다.</summary>
        public void LoadSequence(int seed)
        {
            Load(new Scenario { Incident = Incident.CleanTackle }, seed);
            counterGoal.gameObject.SetActive(true);
            counterNet.Ripple(GoalAt, -1f);
            keeper.Root.gameObject.SetActive(true);
        }

        static float Part(float t, float from, float to) { return Mathf.Clamp01((t - from) / (to - from)); }

        /// <summary>
        /// (시각, x, z) 지점을 차례로 지나는 달리기. 마지막에 도착하면 공을 바라보고 선다.
        /// 거리를 누적해 다리 동작을 맞추므로 시간만 바꾸면 그대로 재현된다.
        /// </summary>
        static void Follow(PlayerFigure figure, float t, Vector3 look, params Vector3[] keys)
        {
            float travelled = 0;
            var at = new Vector3(keys[0].y, 0, keys[0].z);
            var heading = look - at;
            float speed = 0;
            for (int i = 1; i < keys.Length && t > keys[i - 1].x; i++)
            {
                var from = new Vector3(keys[i - 1].y, 0, keys[i - 1].z);
                var to = new Vector3(keys[i].y, 0, keys[i].z);
                float part = Part(t, keys[i - 1].x, keys[i].x);
                float length = Vector3.Distance(from, to);
                at = Vector3.Lerp(from, to, part);
                travelled += length * part;
                bool moving = part < 1f && length > 0.1f;
                heading = moving ? to - from : look - at;
                speed = moving ? length / (keys[i].x - keys[i - 1].x) : 0;
            }
            figure.Place(at, heading);
            if (speed > 0) figure.Run(travelled, speed);
            else figure.Ready(t);
        }

        // (시각, x, z)
        static Vector3 Key(float time, float x, float z) { return new Vector3(time, x, z); }

        static readonly Vector3 Pickup = new Vector3(-1.2f, 0, -3f), ShootFrom = new Vector3(0.5f, 0, -18f), GoalAt = new Vector3(3f, 1.1f, -27.3f);   // 골망에 닿는 곳

        static Vector3 AttackerAt(float t)
        {
            var at = Vector3.Lerp(new Vector3(0, 0, -7), new Vector3(0, 0, -0.1f), Part(t, 0, Moment));
            at.z += Part(t, Moment, Moment + 0.5f) * 0.7f;
            return at;
        }

        // 공: 홍룡 9번 → 태클 → 청해 5번 → 골대
        static Vector3 SequenceBall(float t)
        {
            var dribble = new Vector3(0.05f, 0.12f, -0.7f);
            var atContact = new Vector3(0.1f, 0.12f, 0.55f);
            if (t < Moment) return AttackerAt(t) + new Vector3(0.1f, 0.12f, 0.65f);
            if (t < 2.7f) return Vector3.Lerp(atContact, Pickup + dribble, Part(t, Moment, 2.7f));
            if (t < 6.4f) return Vector3.Lerp(Pickup, ShootFrom, Part(t, 2.7f, 6.4f)) + dribble;
            float flight = Part(t, 6.4f, PlaySequence.GoalTime);
            var at = Vector3.Lerp(ShootFrom + dribble, GoalAt, flight);
            at.y += Mathf.Sin(flight * Mathf.PI) * 0.45f;
            if (t > PlaySequence.GoalTime) at.y = Mathf.Lerp(GoalAt.y, 0.12f, Part(t, PlaySequence.GoalTime, 7.6f));
            return at;
        }

        /// <summary>태클(1.9초) → 청해 5번이 공을 잡아 역습 → 슛(6.4초) → 득점(7.2초).</summary>
        public void PoseSequence(float t, bool foul)
        {
            attacker.Reset(); defender.Reset(); passer.Reset(); support.Reset(); keeper.Reset();
            foreach (var figure in others) figure.Reset();

            var pickup = Pickup;
            var shootFrom = ShootFrom;
            var goalAt = GoalAt;
            float approach = Part(t, 0, Moment);
            var attackerAt = AttackerAt(t);
            var ballAt = SequenceBall(t);
            ball.localPosition = ballAt;
            counterNet.Ripple(GoalAt, t - PlaySequence.GoalTime);

            // 홍룡 9번: 넘어졌다가 일어나 뒤따라간다.
            if (t < 3.2f)
            {
                attacker.Place(attackerAt, Vector3.forward);
                if (t < Moment) attacker.Run(6.9f * approach, 6.9f / Moment);
                else attacker.Fall(Part(t, Moment, Moment + 0.5f), false);
            }
            else if (t < 3.9f)
            {
                attacker.Place(attackerAt, Vector3.forward);
                attacker.Fall(1f - Part(t, 3.2f, 3.9f), false);
            }
            else Follow(attacker, t, ballAt, Key(3.9f, 0, 0.6f), Key(7.6f, -1f, -12f));

            // 청해 4번: 파울은 다리 깊숙이, 정상 태클은 공만 닿는 거리에서 멈춘다.
            float stop = foul ? 0.55f : 1.15f;
            var tackleAt = new Vector3(stop, 0, 0.15f);
            if (t < PlaySequence.StopTime)
            {
                defender.Place(Vector3.Lerp(new Vector3(4, 0, 0.35f), tackleAt, approach * approach), Vector3.left);
                if (t < Moment - 0.45f) defender.Run((4f - stop) * approach * approach, (4f - stop) / Moment);
                else defender.Tackle(Part(t, Moment - 0.45f, Moment - 0.05f));
            }
            else if (t < 3.6f)
            {
                defender.Place(tackleAt, Vector3.left);
                defender.Tackle(1f - Part(t, PlaySequence.StopTime, 3.6f));
            }
            else Follow(defender, t, ballAt, Key(3.6f, stop, 0.15f), Key(7.4f, 2.5f, -9f));

            // 청해 5번: 흐른 공을 잡고 반대편 골대로 달린다.
            Follow(support, t, goalAt, Key(0.8f, -3f, 3f), Key(2.7f, pickup.x, pickup.z),
                Key(6.4f, shootFrom.x, shootFrom.z), Key(7.2f, 0.2f, -19f), Key(8.6f, -5f, -22f));
            support.Kick(Part(t, 6.1f, 6.8f));   // 6.4초에 공이 발을 떠난다.
            if (t > PlaySequence.GoalTime) support.Celebrate(t - PlaySequence.GoalTime);

            // 나머지 선수도 공의 흐름을 따라 움직인다.
            Follow(passer, t, ballAt, Key(0f, 4f, -7f), Key(1.9f, 3f, -3.5f), Key(7f, 2.2f, -17.5f), Key(8.2f, 1.8f, -20f));
            Follow(others[0], t, ballAt, Key(0.2f, 6f, -5f), Key(2.2f, 5f, -2f), Key(7.4f, 3.5f, -14f));
            Follow(others[1], t, ballAt, Key(0f, 7f, -1.5f), Key(2f, 6.5f, -4f), Key(7.2f, 6f, -19f), Key(8.4f, 3f, -21f));
            Follow(others[2], t, ballAt, Key(0.4f, 9f, 2f), Key(2.4f, 7f, -1f), Key(7.8f, 7f, -13f));
            Follow(others[3], t, ballAt, Key(0.1f, 8f, 6f), Key(2.5f, 6f, 2f), Key(8f, 8f, -8f));

            // 골키퍼: 공 쪽으로 자리를 옮기다가 슛이 날아가는 방향으로 몸을 던진다.
            // 골키퍼는 +z를 보므로 자기 오른쪽이 +x다.
            float side = Mathf.Sign(goalAt.x);
            float set = Mathf.Clamp(ballAt.x * 0.4f, -0.6f, 0.6f) * (1f - Part(t, 5.8f, 6.4f));
            float dive = Part(t, 6.55f, 7.1f);
            keeper.Place(new Vector3(set + side * 0.8f * dive, 0, -25f), Vector3.forward);
            if (dive > 0) keeper.Dive(dive, side);
            else keeper.Set(t);
        }

        // 심판의 동선 (시각, x, z). 접촉은 가까이서 보고, 역습은 10m 안팎을 두고 대각선으로 따라간다.
        static readonly Vector3[] RefereePath =
        {
            new Vector3(0f, -10.5f, -8f), new Vector3(1.7f, -7.5f, -2.5f), new Vector3(2.8f, -7.2f, -2.2f),
            new Vector3(4.4f, -9f, -7f), new Vector3(6.4f, -10f, -14.5f), new Vector3(8.6f, -9f, -18f),
        };

        // 지점을 부드러운 곡선으로 잇는다(Catmull-Rom). 가속과 감속이 자연스럽게 생긴다.
        static Vector3 RefereeAt(float t)
        {
            var p = RefereePath;
            int i = 0;
            while (i < p.Length - 2 && t > p[i + 1].x) i++;
            float span = p[i + 1].x - p[i].x;
            float u = Mathf.Clamp01((t - p[i].x) / span), u2 = u * u, u3 = u2 * u;
            Vector3 a = p[i], b = p[i + 1], before = p[Mathf.Max(0, i - 1)], after = p[Mathf.Min(p.Length - 1, i + 2)];
            var slopeA = (b - before) / (b.x - before.x) * span;
            var slopeB = (after - a) / (after.x - a.x) * span;
            var at = a * (2 * u3 - 3 * u2 + 1) + slopeA * (u3 - 2 * u2 + u) + b * (-2 * u3 + 3 * u2) + slopeB * (u3 - u2);
            return new Vector3(at.y, 1.72f, at.z);
        }

        /// <summary>심판은 곡선으로 뛰며, 고개는 조금 전의 공 위치를 따라 늦게 돌아간다.</summary>
        public void LookSequence(float t)
        {
            float travelled = 0;
            var last = RefereeAt(0);
            for (float s = 0.1f; s < t; s += 0.1f)
            {
                var next = RefereeAt(s);
                travelled += Vector3.Distance(last, next);
                last = next;
            }
            var eye = RefereeAt(t);
            travelled += Vector3.Distance(last, eye);
            float speed = Vector3.Distance(RefereeAt(Mathf.Max(0, t - 0.1f)), RefereeAt(t + 0.1f)) / 0.2f;

            var focus = Vector3.zero;
            const int samples = 8;
            for (int i = 0; i < samples; i++) focus += SequenceBall(Mathf.Max(0, t - 0.15f - i * 0.09f));
            focus /= samples;
            // 접촉 전후에는 공보다 선수들이 부딪히는 지점을 본다.
            float contact = Part(t, 0.4f, 1.5f) * (1f - Part(t, 2.6f, 3.6f));
            focus = Vector3.Lerp(focus, Vector3.zero, contact * 0.7f);

            Head(eye, focus, 9f, travelled, speed, Mathf.Lerp(SettledView, RunningView, Mathf.Clamp01(speed / 4.5f)));
        }

        PlayerFigure protester;
        Vector3 protestFrom, protestTo, protestFacing;
        Quaternion protestLookFrom, protestLookTo;
        float protestDown, protestRise, protestWalk, protestFov;
        bool protestSliding;

        /// <summary>
        /// 항의를 시작한다. 선수는 지금 있는 자리에서(넘어져 있으면 일어나서) 심판에게 온다.
        /// 걸리는 시간(초)을 돌려준다.
        /// </summary>
        public float BeginProtest(Call call)
        {
            // 내 판정으로 손해를 본 쪽이 항의한다(정답이 드러나지 않게).
            protester = call == Call.Foul ? defender : attacker;
            protestFrom = protester.Root.localPosition;
            protestDown = protester.Down;
            protestSliding = protester.Sliding;

            var eye = new Vector3(camera.transform.position.x, 0, camera.transform.position.z);
            var away = protestFrom - eye;
            away.y = 0;
            float distance = away.magnitude;
            away.Normalize();
            protestTo = eye + away * Mathf.Min(distance, 2.8f);
            protestFacing = -away;

            protestLookFrom = camera.transform.rotation;
            protestLookTo = Quaternion.LookRotation(protestTo + Vector3.up * 1.2f - camera.transform.position);
            protestFov = camera.fieldOfView;
            RunAmount = 0;

            protestRise = protestDown > 0.05f ? 0.6f : 0f;
            protestWalk = Mathf.Clamp(Vector3.Distance(protestFrom, protestTo) / 4.5f, 0.6f, 3.5f);
            return protestRise + protestWalk;
        }

        /// <summary>progress 0→1. 심판은 다가오는 선수 쪽으로 고개를 돌린다.</summary>
        public void PoseProtest(float progress, float time)
        {
            float elapsed = progress * (protestRise + protestWalk);
            protester.Reset();
            if (elapsed < protestRise)
            {
                protester.Place(protestFrom, protestFacing);
                float down = protestDown * (1f - elapsed / protestRise);
                if (protestSliding) protester.Tackle(down);
                else protester.Fall(down, false);
            }
            else
            {
                float walk = Mathf.Clamp01((elapsed - protestRise) / protestWalk);
                protester.Place(Vector3.Lerp(protestFrom, protestTo, walk), protestFacing);
                float length = Vector3.Distance(protestFrom, protestTo);
                if (progress < 1f) protester.Run(length * walk, length / protestWalk);
                else protester.Protest(time);
            }

            float turn = Mathf.SmoothStep(0, 1, Mathf.Clamp01(elapsed / 0.9f));
            camera.transform.rotation = Quaternion.Slerp(protestLookFrom, protestLookTo, turn);
            camera.fieldOfView = Mathf.Lerp(protestFov, SettledView, turn);
        }

        /// <summary>장면을 다시 그린 뒤에도 항의하던 선수가 사라지지 않고 앞에 서 있게 한다.</summary>
        public void HoldProtester()
        {
            if (protester == null) return;
            protester.Reset();
            protester.Place(protestTo, protestFacing);
            camera.transform.rotation = protestLookTo;
            camera.fieldOfView = SettledView;
            RunAmount = 0;
        }
    }
}
