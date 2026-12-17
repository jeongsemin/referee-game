using RefereeGame.Core;
using UnityEngine;

namespace RefereeGame.Game
{
    /// <summary>경기 전 장면: 팀 소개, 동전 던지기, 킥오프 대형.</summary>
    public sealed partial class HighlightStage
    {
        public const float TossTime = 1.6f;
        static readonly Vector3 IntroEye = new Vector3(-8.5f, 1.72f, 0);
        public const float WalkTime = 2.5f;
        /// <summary>터널에서 걸어 나와 줄을 서기까지의 시간(초).</summary>
        const float IntroWalk = 7.5f;
        const float TunnelWalk = 7f;
        bool kickoffFromTunnel;
        /// <summary>선수들이 킥오프 자리에 도착하기까지의 시간. 이 뒤에 버튼을 보인다.</summary>
        public float KickoffWalkSeconds { get { return kickoffFromTunnel ? TunnelWalk + 1.2f : WalkTime; } }

        Transform centreMarks, coin;
        Side kickingSide;

        // 공격 방향(+z) 기준 홍룡 진영은 -z, 청해 진영은 +z. 값은 (옆, 중앙선에서의 거리)이며 순서는 Tactic의 자리와 같다.
        static readonly Vector2[] HomeKicking =
        {
            new Vector2(-12f, 8f), new Vector2(-4f, 13f), new Vector2(5f, 13f), new Vector2(11f, 8f), new Vector2(0.5f, 9f),
            new Vector2(1.8f, 2.2f), new Vector2(7f, 5f), new Vector2(-13f, 0.8f), new Vector2(0f, 0.45f), new Vector2(12.5f, 0.8f),
        };
        static readonly Vector2[] HomeWaiting =
        {
            new Vector2(-12f, 14f), new Vector2(-4f, 17f), new Vector2(5f, 17f), new Vector2(11f, 14f), new Vector2(0.5f, 13f),
            new Vector2(-5.5f, 10f), new Vector2(7f, 9.5f), new Vector2(-12f, 4f), new Vector2(0.6f, 10.5f), new Vector2(12f, 4f),
        };
        static readonly Vector2[] AwayKicking =
        {
            new Vector2(-12f, 8f), new Vector2(-4f, 12f), new Vector2(5f, 12f), new Vector2(11f, 8f), new Vector2(-12.5f, 0.8f),
            new Vector2(1.8f, 2.2f), new Vector2(7f, 5f), new Vector2(12.5f, 0.8f), new Vector2(0f, 0.45f), new Vector2(-5f, 3f),
        };
        static readonly Vector2[] AwayWaiting =
        {
            new Vector2(-11f, 15f), new Vector2(-4f, 17f), new Vector2(5f, 17f), new Vector2(11f, 15f), new Vector2(-11f, 7f),
            new Vector2(-4f, 10.5f), new Vector2(6f, 9.5f), new Vector2(11f, 6f), new Vector2(0.6f, 10f), new Vector2(-9.5f, 3.5f),
        };
        static readonly Vector2 EncroachSpot = new Vector2(-1.5f, 4.5f);

        // 킥오프를 기다리는 심판의 자리. 공격수 둘이 중앙선 위 바로 앞(2.5m)에 서므로 정면을 피해 선다.
        // 일반 진행도 이 자리에서 시작해 시점이 끊기지 않는다.
        const float KickoffEyeX = -18f, KickoffEyeZ = 5f;

        int Kicker { get { return (kickingSide == Side.Attack ? 0 : Size) + 8; } }

        // 빠른 선수일수록 먼저 도착한다 (0.7~1)
        static float Pace(int i) { return Mathf.Min(1f, 5.4f / OpenPlaySim.MaxSpeed(i)); }

        void HideCeremony()
        {
            HideKeepers();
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
                float z = i < Size ? -0.9f - i * 0.95f : 0.9f + (i - Size) * 0.95f;
                openPlayers[i].Reset();
                var spot = new Vector3(1.5f, 0, z);
                // 나란히 앞만 보면 줄 끝의 선수가 비스듬히 보이므로 모두 심판 쪽으로 선다.
                var toEye = IntroEye - spot;
                // 터널에서 한 줄로 걸어 나와 선다. 앞 번호부터 먼저 나온다.
                var tunnel = new Vector3(TouchX + 2f, 0, (i < Size ? -1f : 1f) * (1.4f + i % Size * 0.15f));
                float walk = Mathf.Clamp01((t - i % Size * 0.32f) / IntroWalk);
                if (walk < 1f)
                {
                    var path = spot - tunnel;
                    var at = Vector3.Lerp(tunnel, spot, walk);
                    // 다 와 갈 때쯤 걷는 방향에서 심판 쪽으로 돌아선다.
                    var heading = Vector3.Slerp(path.normalized, toEye.normalized, Mathf.SmoothStep(0, 1, (walk - 0.8f) / 0.2f));
                    openPlayers[i].Place(at, heading);
                    float speed = path.magnitude / IntroWalk;
                    openPlayers[i].Run(path.magnitude * walk, speed);
                    continue;
                }
                openPlayers[i].Place(spot, toEye);
                // 줄을 설 때는 대부분 뒷짐을 지고, 몇 명은 편하게 선다.
                openPlayers[i].Idle(t, i % 4 == 2 ? Stance.Relaxed : Stance.HandsBack, Mathf.Clamp01((t - i % Size * 0.32f - IntroWalk) / 0.6f));
            }
            PoseKeepersWaiting(t);
            // 멀리서 걸어 나오는 모습이 작지 않게 처음에는 화각을 좁혀 당겨 보다가, 줄이 서는 동안 평소 화각으로 넓힌다.
            float widen = Mathf.SmoothStep(0, 1, (t - 0.5f) / (IntroWalk + 1.5f));
            Head(IntroEye, new Vector3(1.5f, 0, 0), 5f, 0, 0, Mathf.Lerp(30f, SettledView, widen));
        }

        /// <summary>두 주장만 남아 동전을 본다. tossed는 던진 뒤 지난 시간이고 던지기 전은 음수다.</summary>
        public void PoseCoinToss(float t, float tossed, bool heads)
        {
            var captains = new[] { openPlayers[0], openPlayers[Size] };
            ShowOnly(captains);
            ball.gameObject.SetActive(false);   // 동전이 잘 보이게 공은 치운다
            for (int i = 0; i < captains.Length; i++)
            {
                var at = new Vector3(-0.2f, 0, i == 0 ? -0.8f : 0.8f);
                captains[i].Reset();
                captains[i].Place(at, new Vector3(-2.4f, 0, 0) - at);
                captains[i].Idle(t, Stance.HandsBack, 1f);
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
        }

        const float StrikeTime = 0.9f;
        /// <summary>슛한 공이 골망에 닿는 시각. 득점 인정 버튼은 그 뒤에 보인다.</summary>
        public const float GoalShotTime = 1.65f;

        // 슛이 닿는 순간의 자리: (x, 득점하는 골 쪽으로 중앙선에서 나간 거리). 순서는 Tactic의 자리와 같다.
        // 심판(x -9, 거리 16)과 공의 길 사이에는 아무도 서지 않게 정했다.
        static readonly Vector2[] ShotScorers =
        {
            new Vector2(-6f, 6f), new Vector2(-1f, 3f), new Vector2(5f, 3f), new Vector2(10f, 7f), new Vector2(1f, 11f),
            new Vector2(0f, 15f), new Vector2(8f, 14f), new Vector2(-3f, 14.5f), new Vector2(3.1f, 19.2f), new Vector2(9f, 23f),
        };
        static readonly Vector2[] ShotConceding =
        {
            new Vector2(4.8f, 22f), new Vector2(5f, 24.5f), new Vector2(6.5f, 27.5f), new Vector2(10f, 28f), new Vector2(7f, 18f),
            new Vector2(5.5f, 15.5f), new Vector2(0.5f, 15f), new Vector2(-5f, 13f), new Vector2(2f, 6f), new Vector2(-4f, 7f),
        };

        /// <summary>
        /// 9번 자리의 선수가 달려와 차고, 골키퍼는 반대로 몸을 날리며, 공이 골망을 흔든다.
        /// 그 뒤 득점한 팀은 모여 환호하고 실점한 팀은 제자리로 걸어간다.
        /// </summary>
        void PoseShot(float t, Side scorer)
        {
            float end = scorer == Side.Attack ? 1f : -1f;   // 득점한 팀이 공격하는 방향
            var strikeAt = new Vector3(2.75f * mirror, 0.12f, end * 19.75f);
            var impact = new Vector3(-shotWide * mirror, shotHeight, end * (OpenPlaySim.GoalZ + 1.3f));
            var aim = impact - strikeAt;
            aim.y = 0;
            aim.Normalize();
            var meet = new Vector3(1f * mirror, 0, end * 21f);
            float after = t - GoalShotTime;
            kickingSide = scorer == Side.Attack ? Side.Defence : Side.Attack;   // 돌아갈 킥오프 대형

            for (int i = 0; i < openPlayers.Length; i++)
            {
                var figure = openPlayers[i];
                bool scored = (i < Size) == (scorer == Side.Attack);
                var spot = (scored ? ShotScorers : ShotConceding)[i % Size];
                var set = new Vector3(spot.x * mirror, 0, end * spot.y);
                figure.Reset();

                if (scored && i % Size == 8)
                {
                    // 차는 선수: 공 뒤 왼쪽에 디딤발이 오도록 선다.
                    set = new Vector3(strikeAt.x, 0, strikeAt.z) - aim * 0.55f - Vector3.Cross(Vector3.up, aim) * 0.12f;
                    if (after < 0)
                    {
                        float run = Mathf.Clamp01(t / StrikeTime);
                        figure.Place(set - aim * 3.5f * (1f - run), aim);
                        if (run < 1f) figure.Run(3.5f * run, 4f);
                        figure.Kick((t - (StrikeTime - 0.36f)) / 0.8f, 1f, true);   // 진행 0.45에서 발이 공에 닿는다
                        continue;
                    }
                }
                else if (after < 0)
                {
                    float run = t / GoalShotTime;
                    figure.Place(set - new Vector3(0, 0, end * 2f * (1f - run)), new Vector3(0, 0, end));
                    figure.Run(2f * run + i * 0.37f, 1.6f);
                    continue;
                }

                // 골을 넣은 선수가 환호의 중심이고, 동료들은 그 둘레로 모인다.
                bool star = scored && i % Size == 8;
                var to = star ? meet : scored ? meet + Quaternion.Euler(0, i % Size * 36f + 18f, 0) * new Vector3(0, 0, 2.4f)
                    : Vector3.Lerp(set, new Vector3(set.x, 0, end * 11f), 0.5f);
                float length = Vector3.Distance(set, to);
                float seconds = Mathf.Max(0.6f, length / (scored ? 6f : 2.2f)) * Pace(i);
                float gather = Mathf.Clamp01(after / seconds);
                var at = Vector3.Lerp(set, to, gather);
                if (gather < 1f)
                {
                    figure.Place(at, to - set);
                    figure.Run(length * gather, length / seconds);
                    // 달리면서부터 팔을 들어 기뻐한다.
                    if (scored) figure.Celebrate(t + i * 0.2f, 0.7f * Mathf.Clamp01(after / 0.35f));
                }
                else
                {
                    // 한동안 기뻐하고 낙담한 뒤에는 킥오프 자리로 돌아간다. 환호한 쪽은 뛰고 실점한 쪽은 걷는다.
                    float back = after - seconds - (scored ? 3.2f : 1.4f);
                    var home = KickoffSpot(i);
                    float way = Flat(to, home);
                    float trip = Mathf.Max(0.8f, way / (scored ? 4.2f : 2.4f));
                    float k = Mathf.Clamp01(back / trip);
                    if (back <= 0f)
                    {
                        figure.Place(at, star ? Eye(end) - at : scored ? meet - at : -at);
                        if (scored) figure.Celebrate(t + i * 0.2f);
                        else figure.Dejected(t, Mathf.Clamp01((after - seconds) / 0.6f));
                    }
                    else if (k < 1f)
                    {
                        float moved = Mathf.SmoothStep(0, 1, k);
                        float speed = way * 6f * k * (1f - k) / trip;
                        var here = Vector3.Lerp(to, home, moved);
                        figure.Place(here, home - to);
                        if (speed > 0.6f) figure.Run(way * moved * OpenPlaySim.Effort(speed), speed);
                        else if (scored) figure.Celebrate(t + i * 0.2f, 1f - k);
                        else figure.Dejected(t, 1f - k);
                    }
                    else
                    {
                        figure.Place(home, -home);
                        figure.Idle(t, figure.RestStance, 1f);
                    }
                }
            }

            PoseKeepersWaiting(t);
            // 득점한 팀의 골키퍼도 먼 골문 앞에서 주먹을 쥐고 기뻐한다.
            goalkeepers[end < 0 ? 1 : 0].Celebrate(t, Mathf.Clamp01((after - 0.6f) / 0.6f) * 0.6f);
            PoseBeatenKeeper(t, end, strikeAt);

            // 공: 차기 전에는 제자리, 맞은 뒤에는 포물선으로 날아가 골망을 흔들고 떨어진다.
            float flight = Mathf.Clamp01((t - StrikeTime) / (GoalShotTime - StrikeTime));
            var ballAt = Vector3.Lerp(strikeAt, impact, flight);
            ballAt.y += 2f * flight * (1f - flight);
            if (after > 0)
                ballAt.y = Mathf.Lerp(impact.y, 0.12f, Mathf.SmoothStep(0, 1, after / 0.6f));
            ball.localPosition = ballAt;
            endNets[end < 0 ? 0 : 1].Ripple(impact, after);

            // 심판은 공을 눈으로 따라가 골망을 확인한 뒤 환호하는 선수들 쪽으로 고개를 돌린다.
            float follow = Mathf.SmoothStep(0, 1, flight);
            float turn = Mathf.SmoothStep(0, 1, (after - 0.9f) / 1f);
            // 시작할 때는 넓게 잡아 도움닫기하는 선수와 골문이 함께 보인다.
            var focus = Vector3.Lerp(new Vector3(-0.7f * mirror, 0, end * 21.6f), Vector3.Lerp(strikeAt, impact, 0.8f), follow);
            focus = Vector3.Lerp(focus, meet, turn);
            // 날아가는 동안 골망 쪽으로 당겨 보고, 고개를 돌리며 평소 화각으로 돌아온다.
            float view = Mathf.Lerp(Mathf.Lerp(52f, 34f, follow), SettledView, turn);
            Head(Eye(end) + Vector3.up * 1.72f, focus, Mathf.Lerp(4f, 7f, turn), 0, 0, view);
        }

        // 실점한 골키퍼는 공을 보고 준비하다가 반대쪽으로 몸을 날려 넘어진다.
        void PoseBeatenKeeper(float t, float end, Vector3 strikeAt)
        {
            var figure = goalkeepers[end < 0 ? 0 : 1];
            var at = new Vector3(0, 0, end * (OpenPlaySim.GoalZ - 1.5f));
            var facing = new Vector3(strikeAt.x, 0, strikeAt.z) - at;
            float dive = Mathf.Clamp01((t - StrikeTime - 0.15f) / 0.55f);
            float drop = Mathf.SmoothStep(0, 1, (t - StrikeTime - 0.7f) / 0.4f);
            // 한동안 누워 땅을 치다가 무릎을 짚고 일어나 낙담한 채 선다.
            float lying = t - StrikeTime - 1.1f;
            float riseAt = 1.6f, riseFor = 1.5f;
            float rise = Mathf.Clamp01((lying - riseAt) / riseFor);
            float side = -end * mirror;
            // 다 일어서서 낙담하다가 골문 한가운데로 걸어 돌아간다.
            float since = lying - riseAt - riseFor;
            float walk = Mathf.Clamp01((since - 1.6f) / 1.4f);
            figure.Reset();
            figure.Place(at + new Vector3(1.1f * mirror * dive * (1f - Mathf.SmoothStep(0, 1, walk)), -0.4f * drop * (1f - Mathf.Clamp01(rise / 0.3f)), 0), facing);
            if (dive <= 0) { figure.Set(t); return; }
            figure.Dive(dive, side);
            if (lying > 0) figure.Pound(lying, side, Mathf.Clamp01(lying / 0.3f) * (1f - Mathf.Clamp01((lying - riseAt + 0.3f) / 0.3f)));
            if (rise > 0)
            {
                figure.KneelUp(rise);
                if (rise >= 1f)
                {
                    if (walk > 0f && walk < 1f)
                    {
                        figure.Reset();
                        figure.Place(figure.Root.localPosition, new Vector3(-mirror, 0, 0));
                        figure.Run(1.1f * 1.4f * walk * 1.4f, 1.2f);
                    }
                    else figure.Dejected(t, Mathf.Clamp01(since / 0.6f));
                }
            }
        }

        // 득점 장면에서 심판이 서 있는 자리(바닥 기준). 환호하는 선수가 이쪽을 본다.
        Vector3 Eye(float end) { return new Vector3(-9f * mirror, 0, end * (16f + eyeBack)); }

        /// <summary>fromTunnel이 true이면(후반 시작) 선수들이 터널에서 걸어 나와 자리로 간다.</summary>
        public void LoadKickoff(bool fromTunnel = false)
        {
            kickoffFromTunnel = fromTunnel;
            LoadOpenPlay();
            ShowCentreMarks();
            openPlay = null;   // 다음 일반 진행은 킥오프 대형에서 새로 시작한다
            ball.localPosition = new Vector3(0, 0.12f, 0);
        }

        Vector3 KickoffSpot(int i)
        {
            bool red = i < Size;
            bool kicking = red == (kickingSide == Side.Attack);
            var spot = (red ? (kicking ? HomeKicking : HomeWaiting) : (kicking ? AwayKicking : AwayWaiting))[i % Size];
            return new Vector3(spot.x, 0, red ? -spot.y : spot.y);
        }

        // 후반 시작: 골키퍼도 터널에서 걸어 자기 골문 앞으로 간다.
        void WalkKeepersIn(float t)
        {
            for (int i = 0; i < goalkeepers.Length; i++)
            {
                float walk = Mathf.Clamp01((t - Size * 0.12f) / TunnelWalk);
                if (walk >= 1f) continue;
                var start = Tunnel(Size, i == 0);
                var target = new Vector3(0, 0, (i == 0 ? -1f : 1f) * (OpenPlaySim.GoalZ - 1.5f));
                float way = Flat(start, target);
                goalkeepers[i].Reset();
                goalkeepers[i].Place(Vector3.Lerp(start, target, walk), target - start);
                goalkeepers[i].Run(way * walk, way / TunnelWalk);
            }
        }

        /// <summary>선수들이 자리로 걸어간다. encroach 1이면 상대 선수 하나가 센터서클 안에 서 있다.</summary>
        public void PoseKickoff(float t, float encroach, Side kicking)
        {
            kickingSide = kicking;
            int wrong = (kicking == Side.Attack ? Size : 0) + 8;
            for (int i = 0; i < openPlayers.Length; i++)
            {
                var figure = openPlayers[i];
                // 후반 시작에는 터널에서 걸어 나온다. 앞 번호부터 먼저 나오고 모두 같은 걸음으로 걷는다.
                float walk = kickoffFromTunnel
                    ? Mathf.Clamp01((t - i % Size * 0.12f) / TunnelWalk)
                    : Mathf.Clamp01(t / (WalkTime * Pace(i)));
                var target = KickoffSpot(i);
                if (i == wrong)
                {
                    float sign = i < Size ? -1f : 1f;
                    target = Vector3.Lerp(target, new Vector3(EncroachSpot.x, 0, sign * EncroachSpot.y), encroach);
                }
                var start = kickoffFromTunnel ? Tunnel(i % Size, i < Size) : target + new Vector3(2.5f, 0, i < Size ? -2f : 2f);
                var at = Vector3.Lerp(start, target, walk);
                figure.Reset();
                bool leaving = i == wrong && encroach > 0f && encroach < 1f;
                if (walk < 1f || leaving)
                {
                    var heading = leaving ? KickoffSpot(i) - at : target - start;
                    figure.Place(at, heading);
                    if (kickoffFromTunnel && !leaving)
                    {
                        float way = Flat(start, target);
                        figure.Run(way * walk, way / TunnelWalk);
                    }
                    else figure.Run(leaving ? t * 3f : walk * 3.2f, 2f);
                }
                else
                {
                    figure.Place(at, -at);
                    // 도착한 때(터널에서 오면 선수마다 다르다)부터 센다.
                    float arrived = kickoffFromTunnel ? TunnelWalk + i % Size * 0.12f : WalkTime * Pace(i);
                    // 공 앞의 두 명은 휘슬을 기다리고, 나머지는 몸을 푼다.
                    if (i == Kicker) figure.Idle(t, Stance.HandsOnHips, Mathf.Clamp01((t - arrived) / 0.7f));
                    else figure.WarmUp(t - arrived, i);
                }
            }
            PoseKeepersWaiting(t);
            if (kickoffFromTunnel) WalkKeepersIn(t);
            // 중앙선 옆에서 양 진영을 함께 본다. 중앙선 바로 앞은 선수들이 서 있어 시야가 막히므로 비스듬히 비켜선다.
            Head(new Vector3(KickoffEyeX, 2.2f, KickoffEyeZ), Vector3.zero, 8f, 0, 0, SettledView);
        }
    }
}
