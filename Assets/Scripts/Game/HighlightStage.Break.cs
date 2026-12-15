using RefereeGame.Core;
using UnityEngine;

namespace RefereeGame.Game
{
    /// <summary>
    /// 전반·후반 종료 휘슬의 연출. 달리던 선수들은 멈춰 서고, 하프타임에는 터널 쪽으로 걸어가며,
    /// 경기 종료에는 중앙에서 두 줄로 서서 상대와 악수한 뒤 결과에 따라 기뻐하거나 낙담한다.
    /// </summary>
    public sealed partial class HighlightStage
    {
        const float StopTime = 1.0f, BreakWalk = 1.9f, GreetTime = 1.8f;

        readonly Vector3[] breakFrom = new Vector3[OpenPlaySim.Count], breakVelocity = new Vector3[OpenPlaySim.Count];
        readonly float[] breakStride = new float[OpenPlaySim.Count], breakArrive = new float[OpenPlaySim.Count];
        readonly Vector3[] keeperBreakFrom = new Vector3[2];
        readonly float[] keeperArrive = new float[2];
        Vector3 breakCameraAt;
        Quaternion breakCameraTurn;
        float breakView;

        /// <summary>휘슬 연출을 시작하기 전에 선수와 카메라의 지금 모습을 기억한다.</summary>
        public void BeginBreak()
        {
            var frame = OpenFrame;
            for (int i = 0; i < openPlayers.Length; i++)
            {
                var at = openPlayers[i].Root.localPosition;
                at.y = 0;
                breakFrom[i] = at;
                breakVelocity[i] = Vector3.zero;
                breakStride[i] = 0;
                if (frame == null) continue;
                var state = frame.Players[i];
                breakVelocity[i] = new Vector3(state.VelocityX, 0, state.VelocityZ);
                breakStride[i] = state.Stride * OpenPlaySim.Effort(breakVelocity[i].magnitude);
            }
            if (goalkeepers != null)
                for (int i = 0; i < goalkeepers.Length; i++)
                {
                    var at = goalkeepers[i].Root.localPosition;
                    at.y = 0;
                    keeperBreakFrom[i] = at;
                }
            breakCameraAt = camera.transform.position;
            breakCameraTurn = camera.transform.rotation;
            breakView = camera.fieldOfView;
        }

        // 하프타임에 선수들이 들어가는 터널 앞(터치라인 밖)과, 경기 종료 때 서는 두 줄의 자리
        static Vector3 Tunnel(int slot, bool home)
        {
            return new Vector3(-TouchX - 3f - slot % 3 * 0.8f, 0, (slot - 5f) * 0.55f + (home ? -1.2f : 1.2f));
        }

        static Vector3 Row(int slot, bool home) { return new Vector3(-11f + slot * 2.4f, 0, home ? -0.55f : 0.55f); }

        // 휘슬 뒤 걷기 시작하기까지의 기다림. 선수마다 조금씩 달라 한꺼번에 움직이지 않는다.
        static float Delay(int slot, bool home, bool full) { return slot * (full ? 0.12f : 0.28f) + (home ? 0f : 0.15f); }

        // 멈춘 자리에서 목표까지 걸어 도착하는 때(휘슬 뒤 초).
        static float Arrival(Vector3 rest, Vector3 goal, float delay)
        {
            return delay + Flat(rest, goal) / BreakWalk + 0.25f;
        }

        // 감속이 끝난 자리
        static Vector3 Rest(Vector3 from, Vector3 velocity) { return from + velocity * (StopTime * 0.5f); }

        // 달리던 선수가 멈추고(StopTime), 기다렸다가 목표로 걷는 동안의 자세를 잡는다. 도착했으면 false를 돌려주고 자세는 부른 쪽이 잡는다.
        bool PoseWalk(PlayerFigure figure, Vector3 from, Vector3 velocity, float stride, Vector3 goal, float t, float since, float delay)
        {
            var facing = figure.Root.localRotation * Vector3.forward;
            var rest = Rest(from, velocity);
            float s = since - delay;
            figure.Reset();
            if (s <= 0f)
            {
                float tau = Mathf.Min(t, StopTime);
                var at = from + velocity * (tau - tau * tau / (2f * StopTime));
                float speed = velocity.magnitude * (1f - tau / StopTime);
                if (speed > 0.6f)
                {
                    figure.Place(at, velocity);
                    figure.Run(stride + Flat(from, at), speed);
                }
                else
                {
                    figure.Place(at, facing);
                    figure.Idle(t, figure.RestStance, 1f);
                }
                return true;
            }

            var way = goal - rest;
            way.y = 0;
            float length = way.magnitude;
            float walked = BreakWalk * (s < 0.5f ? s * s : s - 0.25f);
            if (walked >= length) return false;
            figure.Place(rest + way / length * walked, way);
            figure.Run(walked, BreakWalk * Mathf.Min(1f, s / 0.5f));
            return true;
        }

        /// <summary>
        /// t는 연출이 시작된 뒤의 시간, since는 휘슬을 분 뒤의 시간(불기 전에는 음수)이다.
        /// 경기 종료(full)에서는 결과(홍룡 득점 homeGoals, 청해 득점 awayGoals)에 따라 반응이 달라진다.
        /// </summary>
        public void PoseBreak(float t, float since, bool full, int homeGoals, int awayGoals)
        {
            for (int i = 0; i < openPlayers.Length; i++)
            {
                var figure = openPlayers[i];
                if (!figure.Root.gameObject.activeInHierarchy || IsSentOff(figure)) continue;
                bool home = i < Size;
                int slot = i % Size;
                var goal = full ? Row(slot, home) : Tunnel(slot, home);
                breakArrive[i] = Arrival(Rest(breakFrom[i], breakVelocity[i]), goal, Delay(slot, home, full));
            }
            if (goalkeepers != null)
                for (int i = 0; i < goalkeepers.Length; i++)
                {
                    var goal = full ? Row(Size, i == 0) : Tunnel(Size, i == 0);
                    keeperArrive[i] = Arrival(keeperBreakFrom[i], goal, Delay(Size, i == 0, full));
                }

            for (int i = 0; i < openPlayers.Length; i++)
            {
                var figure = openPlayers[i];
                if (!figure.Root.gameObject.activeInHierarchy || IsSentOff(figure)) continue;
                bool home = i < Size;
                int slot = i % Size;
                var goal = full ? Row(slot, home) : Tunnel(slot, home);
                if (PoseWalk(figure, breakFrom[i], breakVelocity[i], breakStride[i], goal, t, since, Delay(slot, home, full))) continue;
                int partner = home ? i + Size : i - Size;
                PoseArrived(figure, goal, t, since, full, home, breakArrive[i], breakArrive[partner], homeGoals, awayGoals, i);
            }

            if (goalkeepers != null)
                for (int i = 0; i < goalkeepers.Length; i++)
                {
                    var figure = goalkeepers[i];
                    bool home = i == 0;
                    var goal = full ? Row(Size, home) : Tunnel(Size, home);
                    if (PoseWalk(figure, keeperBreakFrom[i], Vector3.zero, 0f, goal, t, since, Delay(Size, home, full))) continue;
                    PoseArrived(figure, goal, t, since, full, home, keeperArrive[i], keeperArrive[1 - i], homeGoals, awayGoals, 20 + i);
                }

            if (full && since >= 0f) PoseHandshakeView(since);
        }

        // 도착한 뒤: 하프타임에는 터널 앞에 서 있고, 경기 종료에는 마주 본 상대와 악수하고 결과에 반응한다.
        void PoseArrived(PlayerFigure figure, Vector3 goal, float t, float since, bool full, bool home, float arrive, float partnerArrive,
                         int homeGoals, int awayGoals, int index)
        {
            figure.Reset();
            if (!full)
            {
                figure.Place(goal, Vector3.right);
                figure.Idle(t + index * 0.4f, figure.RestStance, 1f);
                return;
            }

            figure.Place(goal, new Vector3(0, 0, home ? 1f : -1f));
            float g = since - (Mathf.Max(arrive, partnerArrive) + 0.4f);
            if (g < 0f)
            {
                figure.Idle(t + index * 0.4f, figure.RestStance, 1f);
                return;
            }
            if (g < GreetTime)
            {
                figure.Greet(g, 1f);
                return;
            }
            float react = Mathf.Clamp01((g - GreetTime) / 0.6f);
            if (homeGoals == awayGoals) figure.Idle(t + index * 0.4f, Stance.HandsOnHips, react);
            else if ((homeGoals > awayGoals) == home) figure.Celebrate(t + index * 0.2f, 0.6f * react);
            else figure.Dejected(t + index * 0.4f, react);
        }

        // 경기가 끝나면 심판의 시점은 두 줄이 한눈에 보이는 자리로 옮겨 간다.
        void PoseHandshakeView(float since)
        {
            float k = Mathf.SmoothStep(0, 1, since / 1.6f);
            Head(new Vector3(1f, 1.9f, -13f), new Vector3(1f, 0, 0), 6f, 0, 0, SettledView);
            var view = camera.transform;
            view.position = Vector3.Lerp(breakCameraAt, view.position, k);
            view.rotation = Quaternion.Slerp(breakCameraTurn, view.rotation, k);
            camera.fieldOfView = Mathf.Lerp(breakView, camera.fieldOfView, k);
        }
    }
}
