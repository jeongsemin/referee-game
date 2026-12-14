using RefereeGame.Core;
using UnityEngine;

namespace RefereeGame.Game
{
    /// <summary>일반 진행·킥오프·득점 장면의 양쪽 골대와 골키퍼. 판정 장면에서는 숨긴다.</summary>
    public sealed partial class HighlightStage
    {
        static readonly Color HomeKeeperShirt = new Color(0.9f, 0.85f, 0.1f), AwayKeeperShirt = new Color(0.15f, 0.7f, 0.3f);

        Transform pitchEnds;
        PlayerFigure[] goalkeepers;   // [0] 홍룡, [1] 청해
        readonly GoalNet[] endNets = new GoalNet[2];   // [0] -z 골, [1] +z 골

        /// <summary>미니맵용 골키퍼 위치. 0은 홍룡, 1은 청해.</summary>
        public Vector3 KeeperAt(int i) { return goalkeepers == null ? Vector3.zero : goalkeepers[i].Root.localPosition; }

        void ShowKeepers()
        {
            if (pitchEnds == null)
            {
                pitchEnds = new GameObject("PitchEnds").transform;
                pitchEnds.SetParent(root, false);
                BuildEnd(-1f);
                BuildEnd(1f);
                goalkeepers = new[]
                {
                    new PlayerFigure(pitchEnds, HomeKeeperShirt, Color.black, 1),
                    new PlayerFigure(pitchEnds, AwayKeeperShirt, Color.black, 1),
                };
            }
            pitchEnds.gameObject.SetActive(true);
            foreach (var net in endNets) net.Ripple(Vector3.zero, -1f);
        }

        void HideKeepers()
        {
            if (pitchEnds != null) pitchEnds.gameObject.SetActive(false);
        }

        // 골라인, 골대, 페널티 지역 선
        void BuildEnd(float end)
        {
            float line = end * OpenPlaySim.GoalZ, edge = end * (OpenPlaySim.GoalZ - BoxDepth);
            Line(pitchEnds, new Vector3(0, 0, line), new Vector3(60, 0.02f, 0.12f));
            Line(pitchEnds, new Vector3(0, 0, edge), new Vector3(30, 0.02f, 0.12f));
            foreach (float x in new[] { -15f, 15f })
                Line(pitchEnds, new Vector3(x, 0, (line + edge) / 2f), new Vector3(0.12f, 0.02f, BoxDepth));
            Shapes.Make(PrimitiveType.Cylinder, pitchEnds, new Vector3(0, 0, end * (OpenPlaySim.GoalZ - SpotDistance)),
                new Vector3(0.25f, 0.01f, 0.25f), Color.white);
            foreach (float x in new[] { -3.66f, 3.66f })
                Shapes.Make(PrimitiveType.Cube, pitchEnds, new Vector3(x, 1.22f, line), new Vector3(0.12f, 2.44f, 0.12f), Color.white);
            Shapes.Make(PrimitiveType.Cube, pitchEnds, new Vector3(0, 2.44f, line), new Vector3(7.44f, 0.12f, 0.12f), Color.white);
            // 이쪽 절반의 터치라인과 코너 깃발
            foreach (float x in new[] { -TouchX, TouchX })
            {
                Line(pitchEnds, new Vector3(x, 0, line / 2f), new Vector3(0.12f, 0.02f, OpenPlaySim.GoalZ));
                Shapes.Make(PrimitiveType.Cylinder, pitchEnds, new Vector3(x, 0.75f, line), new Vector3(0.05f, 0.75f, 0.05f), Color.white);
                Shapes.Make(PrimitiveType.Cube, pitchEnds, new Vector3(x - Mathf.Sign(x) * 0.17f, 1.35f, line), new Vector3(0.3f, 0.2f, 0.02f), Color.yellow);
            }
            endNets[end < 0 ? 0 : 1] = Net(pitchEnds, new Vector3(0, 0, line), Vector3.right, Vector3.forward * end);
        }

        // 일반 진행: 공을 따라 움직이고, 공이 가까우면 낮은 준비 자세를 잡는다.
        void PoseKeepers(float t, Vector3 ballAt)
        {
            ShowKeepers();
            for (int i = 0; i < goalkeepers.Length; i++)
            {
                var side = i == 0 ? Side.Attack : Side.Defence;
                float x, z, beforeX, beforeZ;
                openPlay.Keeper(side, t, out x, out z);
                openPlay.Keeper(side, Mathf.Max(0, t - 0.2f), out beforeX, out beforeZ);
                var at = new Vector3(x, 0, z);
                var velocity = new Vector3(x - beforeX, 0, z - beforeZ) / 0.2f;
                float speed = velocity.magnitude;

                var keeperFigure = goalkeepers[i];
                keeperFigure.Reset();
                keeperFigure.Place(at, ballAt - at);
                if (Mathf.Abs(ballAt.z - z) < 20f) keeperFigure.Set(t);
                else if (speed > 1.2f) keeperFigure.Run(t * speed * OpenPlaySim.Effort(speed), speed);
                else keeperFigure.Idle(t, Stance.Relaxed, 1f);
                keeperFigure.Look(ballAt, 0.9f, Time.deltaTime);
            }
            BlendKeepers(t);
        }

        // ── 멈춰 있던 자리에서 일반 진행의 자리로 ──

        readonly Spot[] returnKeepers = new Spot[2];
        bool keepersReturning;
        float keeperReturnStart, keeperReturnSeconds;

        /// <summary>장면이나 킥오프에서 일반 진행으로 넘어가기 전에, 보이는 골키퍼의 자리를 기억해 둔다.</summary>
        public void BeginKeeperReturn()
        {
            keepersReturning = pitchEnds != null && pitchEnds.gameObject.activeSelf;
            keeperReturnStart = -1f;
            if (!keepersReturning) return;
            for (int i = 0; i < goalkeepers.Length; i++)
            {
                var root = goalkeepers[i].Root;
                var at = root.localPosition;
                at.y = 0;
                returnKeepers[i] = new Spot { Has = true, At = at, Facing = root.localRotation };
            }
        }

        // PoseKeepers가 일반 진행의 자세를 잡은 뒤에, 기억한 자리에서 그 자리로 걸어가는 모습으로 바꾼다.
        void BlendKeepers(float t)
        {
            if (!keepersReturning) return;
            if (keeperReturnStart < 0)
            {
                keeperReturnStart = t;
                float far = 0;
                for (int i = 0; i < goalkeepers.Length; i++)
                    far = Mathf.Max(far, Flat(returnKeepers[i].At, goalkeepers[i].Root.localPosition));
                keeperReturnSeconds = Mathf.Clamp(far / 3f, 0.6f, 2.5f);
            }
            float k = Mathf.Clamp01((t - keeperReturnStart) / keeperReturnSeconds);
            if (k >= 1f)
            {
                keepersReturning = false;
                return;
            }

            float moved = Mathf.SmoothStep(0, 1, k);
            for (int i = 0; i < goalkeepers.Length; i++)
            {
                var figure = goalkeepers[i];
                var from = returnKeepers[i].At;
                var target = figure.Root.localPosition;
                var facing = figure.Root.localRotation;
                var path = target - from;
                path.y = 0;
                float length = path.magnitude;
                float speed = length * 6f * k * (1f - k) / keeperReturnSeconds;
                var at = Vector3.Lerp(from, target, moved);
                if (speed > 0.6f)
                {
                    figure.Reset();
                    figure.Place(at, path);
                    figure.Run(length * moved * OpenPlaySim.Effort(speed), speed);
                    // 서 있던 방향에서 걷는 방향으로, 도착할 때쯤 공 쪽으로 돌아선다.
                    var turn = Quaternion.Slerp(returnKeepers[i].Facing, figure.Root.localRotation, Mathf.SmoothStep(0, 1, (t - keeperReturnStart) / 0.4f));
                    figure.Root.localRotation = Quaternion.Slerp(turn, facing, Mathf.SmoothStep(0, 1, (k - 0.7f) / 0.3f));
                }
                else
                {
                    figure.Root.localPosition = at;
                    figure.Root.localRotation = Quaternion.Slerp(returnKeepers[i].Facing, facing, moved);
                }
            }
        }

        // 경기가 멈춘 동안에는 자기 골문 앞에서 기다린다.
        void PoseKeepersWaiting(float t)
        {
            ShowKeepers();
            for (int i = 0; i < goalkeepers.Length; i++)
            {
                var at = new Vector3(0, 0, (i == 0 ? -1f : 1f) * (OpenPlaySim.GoalZ - 1.5f));
                goalkeepers[i].Reset();
                goalkeepers[i].Place(at, -at);
                goalkeepers[i].Idle(t, Stance.HandsOnHips, 1f);
            }
        }
    }
}