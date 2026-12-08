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

        /// <summary>LoadScene 뒤에 불러, 장면 첫 순간의 자리를 읽고 걸리는 시간을 정한다.</summary>
        public void PrepareArrival()
        {
            ArrivalSeconds = 0;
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
            ArrivalSeconds = Mathf.Clamp(far / TransitionSpeed, 1.2f, 3.5f);
        }

        /// <summary>장면 자리로 걸어 들어오는 모습. time이 ArrivalSeconds에 닿으면 장면 첫 모습과 같아진다.</summary>
        public void PoseArrival(float time, Position look)
        {
            Pose(0);
            Look(look);
            if (ArrivalSeconds <= 0 || time >= ArrivalSeconds) return;

            float k = time / ArrivalSeconds;
            float ease = Mathf.SmoothStep(0, 1, k);
            for (int i = 0; i < openPlayers.Length; i++)
            {
                if (!fromSpots[i].Has) continue;
                var figure = openPlayers[i];
                var from = fromSpots[i].At;
                var path = toAt[i] - from;
                path.y = 0;
                float length = path.magnitude;
                float speed = length * 6f * k * (1f - k) / ArrivalSeconds;

                figure.Reset();
                figure.Place(Vector3.Lerp(from, toAt[i], ease), path);
                // 도착할 때쯤 장면에서 바라보던 방향으로 돌아선다.
                figure.Root.localRotation = Quaternion.Slerp(figure.Root.localRotation, toFacing[i], Mathf.SmoothStep(0.7f, 1f, k));
                if (speed > 0.6f) figure.Run(length * ease * OpenPlaySim.Effort(speed), speed);
                else figure.Idle(time, Stance.Relaxed, 1f);
            }

            var ballAt = Vector3.Lerp(fromBall, toBall, ease);
            ballAt.y = Mathf.Max(0.12f, ballAt.y);
            ball.localPosition = ballAt;
            BlendCamera(ease);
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
