using RefereeGame.Core;
using UnityEngine;

namespace RefereeGame.Game
{
    /// <summary>판정 장면 사이의 일반 진행. 움직임은 팀 전술을 따르는 OpenPlaySim이 정한다.</summary>
    public sealed partial class HighlightStage
    {
        // 장면 연출의 기준 위치 (득점 뒤 모이는 장면 등)
        static readonly Vector3[] Homes =
        {
            new Vector3(-2f, 0, -9f), new Vector3(5f, 0, -3f), new Vector3(0f, 0, 4f), new Vector3(7f, 0, 7f),
            new Vector3(-4f, 0, 9f), new Vector3(3f, 0, -12f), new Vector3(9f, 0, 0f), new Vector3(-1f, 0, -2f),
        };

        PlayerFigure[] openPlayers;
        OpenPlaySim openPlay;

        public void LoadOpenPlay()
        {
            Load(new Scenario { Incident = Incident.CleanTackle }, 1);
            // 앞의 넷은 홍룡, 뒤의 넷은 청해. 팀 안의 순서는 Role과 같다.
            openPlayers = new[] { attacker, passer, others[0], others[2], defender, support, others[1], others[3] };
        }

        // 킥오프 휘슬 때의 대형에서 시작하며, 찬 선수가 공을 가진다.
        void StartOpenPlay()
        {
            var start = new float[OpenPlaySim.Count, 2];
            for (int i = 0; i < OpenPlaySim.Count; i++)
            {
                var spot = KickoffSpot(i);
                start[i, 0] = spot.x;
                start[i, 1] = spot.z;
            }
            openPlay = new OpenPlaySim(Tactic.Of(Side.Attack), Tactic.Of(Side.Defence), start, Kicker);
        }

        public void PoseOpenPlay(float t)
        {
            if (openPlay == null) StartOpenPlay();
            var frame = openPlay.At(t);
            var ballAt = new Vector3(frame.BallX, 0.12f, frame.BallZ);
            ball.localPosition = ballAt;

            for (int i = 0; i < openPlayers.Length; i++)
            {
                var figure = openPlayers[i];
                var state = frame.Players[i];
                var at = new Vector3(state.X, 0, state.Z);
                float speed = state.Speed;
                figure.Reset();
                if (speed > 0.6f)
                {
                    figure.Place(at, new Vector3(state.VelocityX, 0, state.VelocityZ));
                    figure.Run(state.Stride * OpenPlaySim.Effort(speed), speed);
                }
                else
                {
                    figure.Place(at, ballAt - at);
                    figure.Ready(t);
                }
                if (state.Kick > 0) figure.Kick(state.Kick);
            }

            // 심판은 옆에서 공의 흐름을 따라 움직인다.
            var follow = Vector3.zero;
            const int samples = 10;
            for (int i = 0; i < samples; i++)
            {
                var past = openPlay.At(Mathf.Max(0, t - i * 0.35f));
                follow += new Vector3(past.BallX, 0, past.BallZ);
            }
            follow /= samples;
            // 킥오프 직후에는 중앙을 보다가 서서히 공을 따라간다.
            follow = Vector3.Lerp(Vector3.zero, follow, Mathf.SmoothStep(0, 1, t / 3f));
            var eye = new Vector3(-13f, 1.72f, follow.z * 0.5f);
            Head(eye, follow, 8f, t * 1.4f, 1.6f, SettledView);
        }
    }
}
