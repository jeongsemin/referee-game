using UnityEngine;

namespace RefereeGame.Game
{
    /// <summary>판정 장면 사이의 일반 진행: 공을 돌리고 선수들이 움직인다. 시간의 순수 함수다.</summary>
    public sealed partial class HighlightStage
    {
        const float PassTime = 1.8f;

        static readonly Vector3[] Homes =
        {
            new Vector3(-2f, 0, -9f), new Vector3(5f, 0, -3f), new Vector3(0f, 0, 4f), new Vector3(7f, 0, 7f),
            new Vector3(-4f, 0, 9f), new Vector3(3f, 0, -12f), new Vector3(9f, 0, 0f), new Vector3(-1f, 0, -2f),
        };

        PlayerFigure[] openPlayers;

        public void LoadOpenPlay()
        {
            fromKickoff = false;
            Load(new RefereeGame.Core.Scenario { Incident = RefereeGame.Core.Incident.CleanTackle }, 1);
            // 앞의 넷은 홍룡, 뒤의 넷은 청해. 공은 이 순서로 돈다.
            openPlayers = new[] { attacker, passer, others[0], others[2], defender, support, others[1], others[3] };
        }

        static Vector3 OpenAt(int i, float t)
        {
            return Homes[i] + new Vector3(Mathf.Sin(t * (0.37f + i * 0.05f) + i * 1.9f) * 2.6f, 0,
                                          Mathf.Sin(t * (0.29f + i * 0.04f) + i * 0.7f) * 3.6f);
        }

        static Vector3 OpenBall(float t)
        {
            int pass = (int)(t / PassTime);
            float part = t / PassTime - pass;
            int from = pass % Homes.Length, to = (pass + 1) % Homes.Length;
            // 앞의 60%는 발밑에 두고, 나머지 시간에 다음 선수에게 보낸다.
            float flight = Mathf.Clamp01((part - 0.6f) / 0.4f);
            var at = Vector3.Lerp(OpenAt(from, t) + Vector3.forward * 0.6f, OpenAt(to, (pass + 1) * PassTime) + Vector3.forward * 0.6f, flight);
            at.y = 0.12f;
            return at;
        }

        public void PoseOpenPlay(float t)
        {
            // 킥오프 직후에는 첫 패스를 보여 주고, 대형에서 일반 진행으로 서서히 풀린다.
            float spread = fromKickoff ? Mathf.SmoothStep(0, 1, (t - 1f) / 3f) : 1f;
            var ballAt = Vector3.Lerp(KickoffBall(t), OpenBall(t), spread);
            ball.localPosition = ballAt;

            int pass = (int)(t / PassTime);
            float part = t / PassTime - pass;
            for (int i = 0; i < openPlayers.Length; i++)
            {
                var figure = openPlayers[i];
                var at = OpenAt(i, t);
                var velocity = (OpenAt(i, t + 0.1f) - at) / 0.1f;
                if (spread < 1f)
                {
                    var from = KickoffSpot(i);
                    float next = Mathf.SmoothStep(0, 1, (t - 0.9f) / 3f);
                    velocity = (Vector3.Lerp(from, OpenAt(i, t + 0.1f), next) - Vector3.Lerp(from, at, spread)) / 0.1f;
                    at = Vector3.Lerp(from, at, spread);
                }
                float pace = velocity.magnitude;
                figure.Reset();
                if (pace > 0.8f)
                {
                    figure.Place(at, velocity);
                    figure.Run(t * 1.6f + i, Mathf.Max(2f, pace * 2f));
                }
                else
                {
                    figure.Place(at, ballAt - at);
                    figure.Ready(t);
                }
                if (spread < 1f)
                {
                    if (i == Kicker) figure.Kick(Mathf.Clamp01(t / 0.6f));
                }
                else if (i == pass % openPlayers.Length) figure.Kick(Mathf.Clamp01((part - 0.35f) / 0.5f));
            }

            // 심판은 옆에서 공의 흐름을 따라 움직인다.
            var follow = Vector3.zero;
            const int samples = 10;
            for (int i = 0; i < samples; i++) follow += OpenBall(Mathf.Max(0, t - i * 0.35f));
            follow /= samples;
            follow = Vector3.Lerp(Vector3.zero, follow, spread);
            var eye = new Vector3(-13f, 1.72f, follow.z * 0.5f);
            Head(eye, follow, 8f, t * 1.4f, 1.6f, SettledView);
        }
    }
}
