using RefereeGame.Core;
using UnityEngine;

namespace RefereeGame.Game
{
    /// <summary>경기 전 장면: 팀 소개, 동전 던지기, 킥오프 대형.</summary>
    public sealed partial class HighlightStage
    {
        public const float TossTime = 1.6f;
        public const float WalkTime = 2.5f;

        Transform centreMarks, coin;
        bool fromKickoff;
        Side kickingSide;

        // 공격 방향(+z) 기준 홍룡 진영은 -z, 청해 진영은 +z. 값은 (옆, 중앙선에서의 거리)
        static readonly Vector2[] KickingSpots = { new Vector2(0f, 0.45f), new Vector2(1.8f, 2.2f), new Vector2(-5f, 7f), new Vector2(7f, 8f) };
        static readonly Vector2[] WaitingSpots = { new Vector2(0.6f, 10f), new Vector2(-5.5f, 9f), new Vector2(6f, 9.5f), new Vector2(-1f, 14f) };
        static readonly Vector2 EncroachSpot = new Vector2(-1.5f, 4.5f);

        int Kicker { get { return kickingSide == Side.Attack ? 0 : 4; } }

        void HideCeremony()
        {
            if (centreMarks != null) centreMarks.gameObject.SetActive(false);
            if (coin != null) coin.gameObject.SetActive(false);
            if (sideLine != null) sideLine.gameObject.SetActive(false);
        }

        // 중앙선, 반지름 9.15m의 센터서클, 중앙점
        void ShowCentreMarks()
        {
            if (centreMarks == null)
            {
                centreMarks = new GameObject("CentreMarks").transform;
                centreMarks.SetParent(root, false);
                Line(centreMarks, Vector3.zero, new Vector3(60, 0.02f, 0.12f));
                const int pieces = 72;
                for (int i = 0; i < pieces; i++)
                {
                    float angle = i * 360f / pieces;
                    var piece = Shapes.Make(PrimitiveType.Cube, centreMarks, Quaternion.Euler(0, angle, 0) * new Vector3(0, 0, 9.15f),
                        new Vector3(2f * Mathf.PI * 9.15f / pieces + 0.02f, 0.02f, 0.12f), Color.white);
                    piece.localRotation = Quaternion.Euler(0, angle, 0);
                }
                Shapes.Make(PrimitiveType.Cylinder, centreMarks, Vector3.zero, new Vector3(0.3f, 0.01f, 0.3f), Color.white);
            }
            centreMarks.gameObject.SetActive(true);
        }

        public void LoadIntro()
        {
            LoadOpenPlay();
            ShowCentreMarks();
            ball.localPosition = new Vector3(0, 0.12f, 0);
        }

        /// <summary>두 팀이 중앙선 너머에 한 줄로 서서 심판을 본다.</summary>
        public void PoseIntro(float t)
        {
            for (int i = 0; i < openPlayers.Length; i++)
            {
                float z = i < 4 ? -1.2f - i * 1.4f : 1.2f + (i - 4) * 1.4f;
                openPlayers[i].Reset();
                openPlayers[i].Place(new Vector3(1.5f, 0, z), Vector3.left);
                openPlayers[i].Ready(t * 0.3f + i);
            }
            Head(new Vector3(-8.5f, 1.72f, 0), new Vector3(1.5f, 0, 0), 5f, 0, 0, SettledView);
        }

        /// <summary>두 주장만 남아 동전을 본다. tossed는 던진 뒤 지난 시간이고 던지기 전은 음수다.</summary>
        public void PoseCoinToss(float t, float tossed, bool heads)
        {
            var captains = new[] { openPlayers[0], openPlayers[4] };
            ShowOnly(captains);
            ball.gameObject.SetActive(false);   // 동전이 잘 보이게 공은 치운다
            for (int i = 0; i < captains.Length; i++)
            {
                var at = new Vector3(-0.2f, 0, i == 0 ? -0.8f : 0.8f);
                captains[i].Reset();
                captains[i].Place(at, new Vector3(-2.4f, 0, 0) - at);
                captains[i].Ready(t * 0.3f + i);
            }

            if (coin == null)
            {
                coin = Shapes.Make(PrimitiveType.Cylinder, root, Vector3.zero, new Vector3(0.13f, 0.008f, 0.13f), new Color(0.95f, 0.75f, 0.2f));
                // 앞면에만 검은 점이 있다.
                var dot = Shapes.Make(PrimitiveType.Cylinder, coin, new Vector3(0, 1.1f, 0), new Vector3(0.45f, 0.2f, 0.45f), Color.black);
                dot.localRotation = Quaternion.identity;
            }
            coin.gameObject.SetActive(true);
            float flight = Mathf.Clamp01(tossed / TossTime);
            float height = 1.2f + Mathf.Sin(flight * Mathf.PI) * 0.65f;
            coin.localPosition = new Vector3(-1.6f, height, 0);
            // 다 떨어지면 나온 면이 심판 쪽을 본다.
            float spin = flight < 1f ? flight * 1800f : 0f;
            coin.localRotation = Quaternion.Euler(0, 0, spin + (tossed >= TossTime && !heads ? -90f : 90f));

            Head(new Vector3(-2.7f, 1.72f, 0), new Vector3(0, 0, 0), 14f, 0, 0, SettledView);
        }

        public void LoadGoal()
        {
            LoadOpenPlay();
            ShowCentreMarks();
            ball.gameObject.SetActive(false);   // 공은 골망 안에 있다
        }

        /// <summary>득점한 팀은 모여 환호하고, 실점한 팀은 제자리로 걸어간다.</summary>
        public void PoseGoal(float t, Side scorer)
        {
            float gather = Mathf.Clamp01(t / 1.8f);
            float end = scorer == Side.Attack ? 1f : -1f;   // 득점한 팀이 공격하는 방향
            var meet = new Vector3(-2f, 0, end * 7f);
            for (int i = 0; i < openPlayers.Length; i++)
            {
                var figure = openPlayers[i];
                bool scored = (i < 4) == (scorer == Side.Attack);
                var from = Homes[i];
                var to = scored ? meet + Quaternion.Euler(0, i % 4 * 90f + 45f, 0) * new Vector3(0, 0, 1.3f)
                    : Vector3.Lerp(from, new Vector3(from.x, 0, end * 11f), 0.5f);
                var at = Vector3.Lerp(from, to, gather);
                figure.Reset();
                if (gather < 1f)
                {
                    figure.Place(at, to - from);
                    figure.Run(Vector3.Distance(from, at), scored ? 5f : 2f);
                }
                else
                {
                    figure.Place(at, scored ? meet - at : -at);
                    if (scored) figure.Celebrate(t + i * 0.2f);
                    else figure.Ready(t * 0.3f + i);
                }
            }
            Head(new Vector3(-12f, 1.72f, end * 3f), meet, 7f, 0, 0, SettledView);
        }

        public void LoadKickoff()
        {
            LoadOpenPlay();
            ShowCentreMarks();
            fromKickoff = true;
            ball.localPosition = new Vector3(0, 0.12f, 0);
        }

        Vector3 KickoffSpot(int i)
        {
            bool red = i < 4;
            bool kicking = red == (kickingSide == Side.Attack);
            var spot = (kicking ? KickingSpots : WaitingSpots)[i % 4];
            return new Vector3(spot.x, 0, red ? -spot.y : spot.y);
        }

        // 킥오프: 공이 중앙점에서 뒤쪽 동료에게 간다.
        Vector3 KickoffBall(float t)
        {
            var mate = KickoffSpot(Kicker + 1);
            var at = Vector3.Lerp(Vector3.zero, mate, Mathf.Clamp01((t - 0.3f) / 0.8f));
            at.y = 0.12f;
            return at;
        }

        /// <summary>선수들이 자리로 걸어간다. encroach 1이면 상대 선수 하나가 센터서클 안에 서 있다.</summary>
        public void PoseKickoff(float t, float encroach, Side kicking)
        {
            kickingSide = kicking;
            float walk = Mathf.Clamp01(t / WalkTime);
            int wrong = kicking == Side.Attack ? 4 : 0;
            for (int i = 0; i < openPlayers.Length; i++)
            {
                var figure = openPlayers[i];
                var target = KickoffSpot(i);
                if (i == wrong)
                {
                    float sign = i < 4 ? -1f : 1f;
                    target = Vector3.Lerp(target, new Vector3(EncroachSpot.x, 0, sign * EncroachSpot.y), encroach);
                }
                var start = target + new Vector3(2.5f, 0, i < 4 ? -2f : 2f);
                var at = Vector3.Lerp(start, target, walk);
                figure.Reset();
                bool leaving = i == wrong && encroach > 0f && encroach < 1f;
                if (walk < 1f || leaving)
                {
                    var heading = leaving ? KickoffSpot(i) - at : target - start;
                    figure.Place(at, heading);
                    figure.Run(leaving ? t * 3f : walk * 3.2f, 2f);
                }
                else
                {
                    figure.Place(at, -at);
                    figure.Ready(t * 0.4f + i);
                }
            }
            // 중앙선 옆에서 양 진영을 함께 본다.
            Head(new Vector3(-13f, 1.9f, 0), Vector3.zero, 8f, 0, 0, SettledView);
        }
    }
}
