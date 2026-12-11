using RefereeGame.Core;
using UnityEngine;

namespace RefereeGame.Game
{
    /// <summary>
    /// 일반 진행과 판정 장면 사이를 끊김 없이 잇는다.
    /// 선수는 서 있던 자리에서 장면의 자리까지 뛰어 가고(또는 반대로 돌아오고), 공과 카메라도 함께 움직인다.
    /// </summary>
    public sealed partial class HighlightStage
    {
        const float TransitionSpeed = 6.5f;

        struct Spot
        {
            public bool Has, Sliding;
            public Vector3 At;
            public Quaternion Facing;
            public float Down;
            /// <summary>넘어져 있던 선수가 일어나는 데 쓰는 시간.</summary>
            public float Rise { get { return Down > 0.05f ? RiseTime : 0f; } }
        }

        readonly Spot[] fromSpots = new Spot[OpenPlaySim.Count];
        readonly Vector3[] toAt = new Vector3[OpenPlaySim.Count];
        readonly Quaternion[] toFacing = new Quaternion[OpenPlaySim.Count];
        Vector3 fromBall, toBall, fromCameraAt;
        Quaternion fromCameraTurn;
        float fromView;
        bool hasFrom;

        // 지금 화면의 선수·공·카메라 자리를 기억한다.
        void CaptureStart()
        {
            hasFrom = openPlayers != null;
            if (!hasFrom) return;
            for (int i = 0; i < openPlayers.Length; i++)
            {
                var root = openPlayers[i].Root;
                var at = root.localPosition;
                at.y = 0;
                fromSpots[i] = new Spot { Has = root.gameObject.activeInHierarchy && !IsSentOff(openPlayers[i]), At = at, Facing = root.localRotation,
                    Down = openPlayers[i].Down, Sliding = openPlayers[i].Sliding };
            }
            fromBall = ball.localPosition;
            fromCameraAt = camera.transform.position;
            fromCameraTurn = camera.transform.rotation;
            fromView = camera.fieldOfView;
        }

        static float Flat(Vector3 a, Vector3 b) { return new Vector2(a.x - b.x, a.z - b.z).magnitude; }

        // ── 일반 진행 → 판정 장면 ──

        /// <summary>장면을 부르기 전에 일반 진행의 자리를 기억해 둔다.</summary>
        public void BeginArrival() { CaptureStart(); ArrivalSeconds = 0; }

        /// <summary>장면의 첫 자리까지 가는 데 걸리는 시간. 0이면 곧바로 보인다.</summary>
        public float ArrivalSeconds { get; private set; }

        /// <summary>가장 멀리서 오는 선수의 거리.</summary>
        public float ArrivalDistance { get; private set; }

        /// <summary>화면이 어두운 사이에 장면 자리로 옮길 때, 뛰어 들어오는 모습을 생략한다.</summary>
        public void SkipArrival()
        {
            if (ArrivalSeconds <= 0) return;
            // 주변 선수는 Pose가 자리를 다시 잡지 않으므로 여기서 직접 옮긴다.
            for (int i = 0; i < openPlayers.Length; i++)
            {
                openPlayers[i].Root.localPosition = toAt[i];
                openPlayers[i].Root.localRotation = toFacing[i];
            }
            ArrivalSeconds = 0;
        }

        /// <summary>LoadScene 뒤에 불러, 장면 첫 순간의 자리를 읽고 걸리는 시간을 정한다.</summary>
        public void PrepareArrival()
        {
            ArrivalSeconds = 0;
            ArrivalDistance = 0;
            if (!hasFrom) return;
            Pose(0);
            float far = 0;
            for (int i = 0; i < openPlayers.Length; i++)
            {
                var root = openPlayers[i].Root;
                toAt[i] = root.localPosition;
                toFacing[i] = root.localRotation;
                if (fromSpots[i].Has) far = Mathf.Max(far, Flat(fromSpots[i].At, toAt[i]));
            }
            toBall = ball.localPosition;
            ArrivalDistance = far;
            ArrivalSeconds = Mathf.Clamp(far / TransitionSpeed, 1.2f, 3.5f);
        }

        /// <summary>장면 자리로 걸어 들어오는 모습. time이 ArrivalSeconds에 닿으면 장면 첫 모습과 같아진다.</summary>
        public void PoseArrival(float time, Position look)
        {
            Pose(0);
            Look(look);
            if (ArrivalSeconds <= 0 || time >= ArrivalSeconds) return;

            RunIn(time, ArrivalSeconds);
        }

        // 기억한 자리에서 toAt의 자리로 선수·공·카메라를 옮긴다. 넘어져 있던 선수는 먼저 일어난다.
        void RunIn(float time, float seconds)
        {
            float ease = Mathf.SmoothStep(0, 1, time / seconds);
            for (int i = 0; i < openPlayers.Length; i++)
            {
                if (!fromSpots[i].Has) continue;
                var figure = openPlayers[i];
                figure.Reset();
                float rise = fromSpots[i].Rise;
                if (time < rise)
                {
                    PoseRising(figure, fromSpots[i], time);
                    continue;
                }
                float k = Mathf.Clamp01((time - rise) / (seconds - rise));
                float moved = Mathf.SmoothStep(0, 1, k);
                var from = fromSpots[i].At;
                var path = toAt[i] - from;
                path.y = 0;
                float length = path.magnitude;
                float speed = length * 6f * k * (1f - k) / (seconds - rise);

                figure.Place(Vector3.Lerp(from, toAt[i], moved), path);
                // 도착할 때쯤 장면에서 바라보던 방향으로 돌아선다.
                figure.Root.localRotation = Quaternion.Slerp(figure.Root.localRotation, toFacing[i], Mathf.SmoothStep(0, 1, (k - 0.7f) / 0.3f));
                if (speed > 0.6f) figure.Run(length * moved * OpenPlaySim.Effort(speed), speed);
                else figure.Idle(time, Stance.Relaxed, 1f);
            }

            var ballAt = Vector3.Lerp(fromBall, toBall, ease);
            ballAt.y = Mathf.Max(0.12f, ballAt.y);
            ball.localPosition = ballAt;
            BlendCamera(ease);
        }

        // ── 판정 장면·일반 진행 → 득점 장면 ──

        readonly Spot[] fromKeepers = new Spot[2];

        /// <summary>득점 장면을 부르기 전에 선수와 골키퍼의 자리를 기억해 둔다.</summary>
        public void BeginGoal()
        {
            CaptureStart();
            GoalEntrySeconds = 0;
            bool shown = pitchEnds != null && pitchEnds.gameObject.activeSelf;
            for (int i = 0; i < fromKeepers.Length; i++)
                fromKeepers[i] = shown ? new Spot { Has = true, At = new Vector3(KeeperAt(i).x, 0, KeeperAt(i).z) } : new Spot();
        }

        /// <summary>슛 전에 선수들이 자리를 잡는 시간. 0이면 곧바로 슛 장면이다.</summary>
        public float GoalEntrySeconds { get; private set; }

        /// <summary>LoadGoal 뒤에 불러, 슛 장면의 첫 자리를 읽고 걸리는 시간을 정한다.</summary>
        public void PrepareGoal(Side scorer)
        {
            GoalEntrySeconds = 0;
            if (!hasFrom) return;
            PoseShot(0, scorer);
            float far = 0, rise = 0;
            for (int i = 0; i < openPlayers.Length; i++)
            {
                var root = openPlayers[i].Root;
                toAt[i] = root.localPosition;
                toFacing[i] = root.localRotation;
                if (!fromSpots[i].Has) continue;
                far = Mathf.Max(far, Flat(fromSpots[i].At, toAt[i]));
                rise = Mathf.Max(rise, fromSpots[i].Rise);
            }
            toBall = ball.localPosition;
            // 반대편에서 오는 선수가 비현실적으로 빨라지지 않게 장면 진입보다 길게 잡을 수 있다.
            GoalEntrySeconds = Mathf.Clamp(far / TransitionSpeed, 1.2f, 5f) + rise;
        }

        /// <summary>득점 장면 전체. 먼저 자리를 잡고(GoalEntrySeconds), 이어서 슛과 세리머니를 보여 준다.</summary>
        public void PoseGoal(float t, Side scorer)
        {
            if (t >= GoalEntrySeconds)
            {
                PoseShot(t - GoalEntrySeconds, scorer);
                return;
            }
            PoseShot(0, scorer);
            RunIn(t, GoalEntrySeconds);
            float ease = Mathf.SmoothStep(0, 1, t / GoalEntrySeconds);
            for (int i = 0; i < goalkeepers.Length; i++)
            {
                if (!fromKeepers[i].Has) continue;
                var root = goalkeepers[i].Root;
                root.localPosition = Vector3.Lerp(fromKeepers[i].At, root.localPosition, ease);
            }
        }

        // 카메라를 기억해 둔 자리에서 지금 계산된 자리로 섞는다 (ease 0 = 기억한 자리).
        void BlendCamera(float ease)
        {
            var t = camera.transform;
            t.position = Vector3.Lerp(fromCameraAt, t.position, ease);
            t.rotation = Quaternion.Slerp(fromCameraTurn, t.rotation, ease);
            camera.fieldOfView = Mathf.Lerp(fromView, camera.fieldOfView, ease);
        }

        // ── 판정 장면 → 일반 진행 ──

        bool returning;
        float returnStart, returnSeconds, returnRise;   // returnRise: 가장 늦게 일어나는 선수의 시간

        /// <summary>일반 진행으로 돌아가기 전에 장면의 자리를 기억해 둔다.</summary>
        public void BeginReturn()
        {
            CaptureStart();
            BeginKeeperReturn();
            leavingKickoff = false;
            returning = hasFrom;
            returnStart = -1f;
        }

        // 돌아오는 동안 i번 선수의 자리: 기억한 자리에서 일반 진행의 자리로 옮겨 간다.
        Vector3 ReturnAt(int i, float time, float ease)
        {
            var state = openPlay.At(time).Players[i];
            return Vector3.Lerp(fromSpots[i].At, new Vector3(state.X, 0, state.Z), ease);
        }

        // delay는 일어나느라 늦게 출발하는 시간이다.
        float ReturnEase(float time, float delay = 0f) { return Mathf.SmoothStep(0, 1, Mathf.Clamp01((time - returnStart - delay) / returnSeconds)); }

        // 넘어져 있던 선수는 그 자리에서 일어난다.
        void PoseRising(PlayerFigure figure, Spot spot, float elapsed)
        {
            figure.Root.localPosition = spot.At;
            figure.Root.localRotation = spot.Facing;
            figure.GetUp(elapsed / spot.Rise, spot.Down, spot.Sliding);
        }
    }
}
