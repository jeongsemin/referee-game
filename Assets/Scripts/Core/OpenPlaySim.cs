using System;
using System.Collections.Generic;

namespace RefereeGame.Core
{
    public struct PlayerState
    {
        public float X, Z, VelocityX, VelocityZ;
        /// <summary>다리 동작용 누적 값. 속도가 바뀌어도 걸음이 튀지 않게 속도별 보폭으로 나눠 쌓는다.</summary>
        public float Stride;
        /// <summary>차는 동작의 진행(0~1). 0.45가 공을 맞히는 순간, 0이면 차지 않는다.</summary>
        public float Kick;
        public bool Absent;     // 퇴장당해 경기에 없음
        /// <summary>공을 받는 동작의 진행(0~1). 0.6이 공이 닿는 순간, 0이면 받지 않는다.</summary>
        public float Receive;
        /// <summary>차거나 받는 패스의 세기(0~1). 짧게 미는 패스는 0, 멀리 띄우는 패스는 1에 가깝다.</summary>
        public float Power;
        /// <summary>떠서 온 공을 머리로 받는 동작의 진행(0~1). 0.5가 공이 닿는 순간이고, 0이면 뛰지 않는다.</summary>
        public float Header;
        /// <summary>공을 두고 부딪치는 동작의 진행(0~1)과 종류. 0이면 부딪치지 않는다.</summary>
        public float Duel;
        public DuelKind DuelKind;
        /// <summary>부딪친 상대가 선수의 오른쪽(1)에 있는지 왼쪽(-1)에 있는지.</summary>
        public float DuelSide;
        /// <summary>쓰러진 정도: 0 가볍게, 1 크게(경고감), 2 일어나지 못함(퇴장감).</summary>
        public int Severity;
        public float Speed { get { return (float)Math.Sqrt(VelocityX * VelocityX + VelocityZ * VelocityZ); } }
    }

    /// <summary>공을 빼앗는 몸싸움. 이긴 선수는 슬라이딩하거나 어깨로 밀고, 진 선수는 휘청인다.</summary>
    /// <summary>공을 뺏는 몸싸움 한 번. Trigger는 심판이 휘슬을 불 수 있는 순간(경기 시각, 초)이다.</summary>
    public struct DuelEvent
    {
        public float Start, Trigger;
        public DuelKind Kind;
        public int Winner, Loser;
        /// <summary>진 선수가 쓰러졌으면(공이 아니라 몸을 건드린 것) 파울이다.</summary>
        public bool Foul;
        /// <summary>파울일 때 알맞은 카드. 쓰러진 정도(Severity)와 같다: 가벼움 None, 크게 Yellow, 일어나지 못함 Red.</summary>
        public Card Card;
    }

    public enum DuelKind { None, Slide, Shoulder, Stumble, Fall }

    public sealed class PlayFrame
    {
        public PlayerState[] Players = new PlayerState[OpenPlaySim.Count];
        public float BallX, BallZ;
        /// <summary>공이 땅에서 뜬 높이(m). 먼 패스는 떠서 날아간다.</summary>
        public float BallLift;
        public int Holder;      // 공을 가졌거나 받을 선수
        public bool InFlight;
        /// <summary>심판의 위치. 공을 따라 뛰며 선수들은 심판을 피한다.</summary>
        public float RefereeX, RefereeZ, RefereeStride;
    }

    /// <summary>
    /// 판정 장면 사이의 일반 진행. 선수 0~9는 홈(+z 공격), 10~19는 원정이다.
    /// 고정 간격으로 계산해 쌓아 두므로 어느 시각을 어떤 순서로 물어도 같은 결과가 나온다.
    /// </summary>
    public sealed class OpenPlaySim
    {
        public const int Count = Tactic.Size * 2;
        public const float Step = 0.05f;
        public const float MinX = -18f, MaxX = 21f, MaxZ = 28f;
        public const float RefereeSpace = 3.5f;
        /// <summary>양쪽 골라인의 z. 홈 골은 -GoalZ, 원정 골은 +GoalZ다.</summary>
        public const float GoalZ = 31f;
        const float KickLength = 0.5f;
        /// <summary>몸싸움 동작의 길이(초). 슬라이딩은 일어나기까지 포함한다.</summary>
        public const float SlideLength = 1.8f, ShoulderLength = 0.8f, StumbleLength = 0.9f;
        /// <summary>머리로 받는 순간 공의 높이(m).</summary>
        const float HeaderLift = 1.9f;
        /// <summary>수비수가 이 거리 안에 들어오면 공을 뺏으러 부딪친다(m).</summary>
        const float ChallengeRange = 3.6f;

        // Role 순서: 풀백, 센터백, 미드필더, 윙, 공격수
        static readonly float[] TopSpeed = { 7.3f, 6.1f, 6.0f, 7.8f, 7.1f };
        static readonly float[] Acceleration = { 4.4f, 3.2f, 4.0f, 5.2f, 4.6f };

        readonly Tactic[] tactics;
        readonly List<PlayFrame> frames = new List<PlayFrame>();

        // 계산 중인 상태
        int pass;               // 이번 공격에서 몇 번째 패스인가
        bool passSeeded;
        float held, flight, flightTime, fromX, fromZ, sinceTurnover = 100f, sinceKick = 100f, passPower;
        int kicker = -1;
        // 이번 패스의 모양: 공이 가장 높이 뜨는 높이, 머리로 받는지, 몸싸움으로 빼앗는지
        float arc, sinceDuel = 100f, duelLength;
        bool header, closeDefender;
        int duels, attacks;
        bool duelFoul;
        int duelSeverity;
        float fallLength = 1.8f;
        /// <summary>같은 대형에서 시작해도 몸싸움의 종류와 파울 여부가 구간마다 달라지게 하는 수.</summary>
        public int Variation;
        readonly System.Collections.Generic.List<DuelEvent> duelLog = new System.Collections.Generic.List<DuelEvent>();   // 지금까지 공을 뺏긴 횟수. 공격 지역에서 슛과 몸싸움을 섞는 데 쓴다.
        int duelWinner = -1, duelLoser = -1;
        DuelKind duelKind;
        float winnerSide, loserSide;
        readonly bool[] absent = new bool[Count];

        /// <summary>선수를 퇴장시킨다. 이미 계산한 시각은 그대로이고 이후부터 한 명이 빠진다.</summary>
        public void SendOff(int player) { absent[player] = true; }

        static Side TeamOf(int player) { return player < Tactic.Size ? Side.Attack : Side.Defence; }
        static Role RoleOf(int player) { return Tactic.Of(TeamOf(player)).Roles[player % Tactic.Size]; }

        /// <summary>파울로 쓰러진 선수가 누워 있다 일어나기까지 걸리는 시간(초). 심한 반칙일수록 오래 누워 있다.</summary>
        public static float FallSeconds(int severity) { return severity >= 2 ? 4f : severity == 1 ? 2.6f : 1.8f; }

        /// <summary>카드를 받으면 실제로 경기에서 빠질 수 있는 자리: 홍룡은 0~5번과 공격수(8번), 청해는 11·13·14·16~19번 자리다.</summary>
        public static bool CanBeDismissed(int slot)
        {
            return slot <= 5 || slot == 8 || slot == 11 || slot == 13 || slot == 14 || (slot >= 16 && slot <= 19);
        }

        public static float MaxSpeed(int player)
        {
            // 같은 포지션이라도 선수마다 ±4% 다르다.
            float own = 1f + (player * 7 % 9 - 4) * 0.01f;
            return TopSpeed[(int)RoleOf(player)] * own * (player < Tactic.Size ? 1f : 0.97f);
        }

        /// <summary>start는 선수 20명의 (x, z). holder가 처음 공을 가진다. 심판은 (refereeX, refereeZ)에서 뛰기 시작한다.</summary>
        public OpenPlaySim(Tactic home, Tactic away, float[,] start, int holder, float refereeX = -13f, float refereeZ = 0f)
        {
            tactics = new[] { home, away };
            var first = new PlayFrame { Holder = holder, RefereeX = refereeX, RefereeZ = refereeZ };
            for (int i = 0; i < Count; i++)
            {
                first.Players[i].X = start[i, 0];
                first.Players[i].Z = start[i, 1];
            }
            first.BallX = start[holder, 0];
            first.BallZ = start[holder, 1];
            frames.Add(first);
        }

        public PlayFrame At(float t)
        {
            float steps = Math.Max(0, t) / Step;
            int index = (int)steps;
            while (frames.Count <= index + 1) frames.Add(Next(frames[frames.Count - 1]));

            PlayFrame a = frames[index], b = frames[index + 1];
            float part = steps - index;
            var result = new PlayFrame { Holder = a.Holder, InFlight = a.InFlight, BallX = Mix(a.BallX, b.BallX, part), BallZ = Mix(a.BallZ, b.BallZ, part), BallLift = Mix(a.BallLift, b.BallLift, part),
                RefereeX = Mix(a.RefereeX, b.RefereeX, part), RefereeZ = Mix(a.RefereeZ, b.RefereeZ, part), RefereeStride = Mix(a.RefereeStride, b.RefereeStride, part) };
            for (int i = 0; i < Count; i++)
            {
                var p = a.Players[i];
                var q = b.Players[i];
                p.X = Mix(p.X, q.X, part);
                p.Z = Mix(p.Z, q.Z, part);
                p.Stride = Mix(p.Stride, q.Stride, part);
                result.Players[i] = p;
            }
            return result;
        }

        /// <summary>
        /// 골키퍼 자리. 필드 플레이어 20명과 달리 공만 보고 정한다: 공 쪽으로 좌우를 맞추고,
        /// 공이 멀수록 골라인에서 앞으로 나온다. 패스에 휙 끌려가지 않게 최근 공 위치를 평균한다.
        /// </summary>
        /// <summary>시각 (from, to] 사이에 휘슬을 불 수 있게 된 몸싸움이 있으면 돌려준다.</summary>
        public bool DuelBetween(float from, float to, out DuelEvent found)
        {
            At(to);
            foreach (var e in duelLog)
                if (e.Trigger > from && e.Trigger <= to)
                {
                    found = e;
                    return true;
                }
            found = new DuelEvent();
            return false;
        }

        public void Keeper(Side side, float t, out float x, out float z)
        {
            const int samples = 8;
            float ballX = 0, ballZ = 0;
            for (int i = 0; i < samples; i++)
            {
                var past = At(Math.Max(0, t - i * 0.15f));
                ballX += past.BallX / samples;
                ballZ += past.BallZ / samples;
            }
            float forward = side == Side.Attack ? 1f : -1f;
            float goal = -forward * GoalZ;
            x = Clamp(ballX * 0.2f, -3f, 3f);
            z = goal + forward * Clamp((Math.Abs(ballZ - goal) - 10f) * 0.14f, 0.8f, 5f);
        }

        PlayFrame Next(PlayFrame now)
        {
            var next = new PlayFrame { Holder = now.Holder, InFlight = now.InFlight, BallX = now.BallX, BallZ = now.BallZ };
            sinceTurnover += Step;
            sinceKick += Step;
            sinceDuel += Step;
            // 구간마다 첫 공 뺏김이 오는 때가 달라지게, 패스 순서를 중간쯤에서 시작한다(없으면 매번 22초쯤에 첫 몸싸움이 난다).
            if (!passSeeded)
            {
                passSeeded = true;
                pass = 6 + Variation % 5;
            }

            // 공을 가졌거나 받을 선수가 퇴장당했으면 가장 가까운 동료가 잡는다.
            if (absent[now.Holder])
            {
                int heir = Nearest(now.Players, now.Holder < Tactic.Size ? 0 : Tactic.Size, now.Holder);
                now = new PlayFrame { Players = now.Players, Holder = heir, BallX = now.BallX, BallZ = now.BallZ,
                    RefereeX = now.RefereeX, RefereeZ = now.RefereeZ, RefereeStride = now.RefereeStride };
                next.Holder = heir;
                next.InFlight = false;
                held = 0;
            }

            var side = TeamOf(now.Holder);
            var tactic = tactics[(int)side];

            // 공: 가진 선수가 잠시 몰고 가다가 다음 역할의 동료에게 보낸다.
            if (now.InFlight)
            {
                flight += Step;
                float part = Math.Min(1f, flight / flightTime);
                next.BallX = Mix(fromX, now.Players[now.Holder].X, part);
                next.BallZ = Mix(fromZ, now.Players[now.Holder].Z, part);
                // 짧은 패스는 땅으로 구르고, 먼 패스는 포물선으로 뜬다.
                next.BallLift = arc * 4f * part * (1f - part) + (header ? HeaderLift * part * part * part : 0f);
                if (part >= 1f)
                {
                    next.InFlight = false;
                    held = 0;
                }
            }
            else
            {
                held += Step;
                float forward = side == Side.Attack ? 0.6f : -0.6f;
                next.BallX = now.Players[now.Holder].X;
                next.BallZ = now.Players[now.Holder].Z + forward;
                // 머리로 받은 공은 머리에서 발밑으로 금방 떨어진다.
                next.BallLift = Math.Max(0f, now.BallLift - 9f * Step);
                // 공을 뺏기기 직전에는 수비수가 달려들 때까지 공을 몰고 버틴다. 공격 지역에서는 곧바로 슛한다.
                bool due = held >= tactic.HoldTime && WouldTurnOver(now.Holder);
                bool finalThird = Math.Abs(now.BallZ) > 14f && (now.Holder < Tactic.Size) == (now.BallZ > 0f);
                bool shooting = finalThird && attacks % 3 != 0;   // 공격 지역에서는 세 번 중 두 번 슛으로 끝낸다.
                bool chase = false;
                if (due)
                {
                    var near = now.Players[Nearest(now.Players, now.Holder < Tactic.Size ? Tactic.Size : 0, now.Holder)];
                    float gap = Square(near.X - next.BallX, near.Z - next.BallZ);
                    closeDefender = gap <= ChallengeRange * ChallengeRange;
                    chase = !closeDefender && !shooting && held < tactic.HoldTime + 2.5f;
                }
                if (held >= tactic.HoldTime && sinceDuel >= duelLength && !chase)
                {
                    int receiver = Receiver(now.Holder);
                    kicker = now.Holder;
                    sinceKick = 0;
                    fromX = next.BallX;
                    fromZ = next.BallZ;
                    float dx = now.Players[receiver].X - fromX, dz = now.Players[receiver].Z - fromZ;
                    float distance = (float)Math.Sqrt(dx * dx + dz * dz);
                    float speed = distance / tactic.PassSpeed;
                    bool turnover = TeamOf(receiver) != side;
                    float runSpeed = now.Players[receiver].Speed;
                    passPower = Clamp(distance / 22f - 0.25f, 0f, 1f);
                    arc = passPower > 0.3f ? 0.4f + 2.6f * passPower : 0f;
                    header = false;
                    duelKind = DuelKind.None;
                    if (turnover && closeDefender && !shooting && distance < ChallengeRange + 0.4f && (runSpeed >= 3.5f || distance < 2.6f)
                        && (!duelFoul || sinceDuel >= 0.15f + fallLength))   // 쓰러진 선수가 일어난 뒤에야 다음 몸싸움이 난다
                    {
                        // 가까운 수비수가 달려들어 공을 빼앗는다: 빠르면 슬라이딩, 가까우면 어깨로 민다.
                        duelKind = runSpeed >= 3.5f && distance >= 2f && (duels + Variation) % 3 != 1 ? DuelKind.Slide : DuelKind.Shoulder;   // 세 번에 한 번은 어깨로 민다.
                        duelFoul = (duels * 7 + Variation * 3 + 3) % 5 < (duelKind == DuelKind.Slide ? 3 : 2);
                        // 심한 정도: 절반은 가볍게, 3분의 1은 경고감, 나머지는 퇴장감. 어깨로 민 것은 경고까지만이다.
                        int rough = (duels * 5 + Variation * 2 + 1) % 6;
                        // 퇴장감은 카드를 받으면 실제로 경기에서 뺄 수 있는 선수가 반칙했을 때만 나온다.
                        bool hero = CanBeDismissed(receiver);
                        duelSeverity = !duelFoul ? 0 : rough < 3 ? 0 : hero && rough == 5 && duelKind == DuelKind.Slide ? 2 : 1;
                        fallLength = FallSeconds(duelSeverity);
                        duelLog.Add(new DuelEvent
                        {
                            Start = frames.Count * Step,
                            Trigger = frames.Count * Step + (duelFoul ? 0.15f + 1.1f : duelLength * 0.6f + 0.3f),
                            Kind = duelKind, Winner = receiver, Loser = now.Holder, Foul = duelFoul, Card = (Card)duelSeverity,
                        });
                        duels++;
                        duelLength = duelKind == DuelKind.Slide ? SlideLength : ShoulderLength;
                        kicker = -1;
                        duelWinner = receiver;
                        duelLoser = now.Holder;
                        sinceDuel = 0;
                        winnerSide = Lateral(now.Players[receiver], dx, dz);
                        loserSide = -Lateral(now.Players[now.Holder], -dx, -dz);
                        speed = 0.5f;
                        passPower = 0.4f;
                        arc = 0f;
                    }
                    else if (turnover && finalThird)
                    {
                        // 공격 지역에서 공을 뺏기기 직전의 슛: 낮고 빠르게 날아가 수비수가 막는다.
                        speed = distance / (tactic.PassSpeed * 1.7f);
                        passPower = 1f;
                        arc = 0.7f;
                    }
                    else if (passPower > 0.4f && (receiver + pass) % 2 == 0)
                    {
                        header = true;   // 높이 뜬 공은 머리로 받는다.
                    }
                    if (turnover) attacks++;
                    flightTime = Math.Max(0.35f, speed);
                    flight = 0;
                    next.Holder = receiver;
                    next.InFlight = true;
                }
            }

            for (int i = 0; i < Count; i++) Move(i, now, next);
            MoveReferee(now, next);
            return next;
        }

        // 지금 공을 보내면 상대가 끊는 차례인가. 순서는 건드리지 않는다.
        bool WouldTurnOver(int holder)
        {
            int savedPass = pass;
            float savedTurnover = sinceTurnover;
            int receiver = Receiver(holder);
            pass = savedPass;
            sinceTurnover = savedTurnover;
            return TeamOf(receiver) != TeamOf(holder);
        }

        // 전술의 순서대로 돌리다가, 다 돌면 가장 가까운 상대가 끊는다.
        int Receiver(int holder)
        {
            var side = TeamOf(holder);
            var passes = tactics[(int)side].Passes;
            int team = side == Side.Attack ? 0 : Tactic.Size;
            if (pass >= passes.Length)
            {
                pass = 0;
                sinceTurnover = 0;
                return Nearest(frames[frames.Count - 1].Players, Tactic.Size - team, holder);
            }
            int receiver = team + passes[pass++];
            if (receiver == holder) receiver = team + passes[pass % passes.Length];
            // 퇴장당한 선수의 차례는 건너뛴다.
            return absent[receiver] ? Receiver(holder) : receiver;
        }

        // team(첫 번호)에서 of에게 가장 가까운, 경기에 남아 있는 다른 선수
        int Nearest(PlayerState[] players, int team, int of)
        {
            int nearest = -1;
            float best = float.MaxValue;
            for (int j = team; j < team + Tactic.Size; j++)
            {
                float d = Square(players[j].X - players[of].X, players[j].Z - players[of].Z);
                if (j == of || absent[j] || d >= best) continue;
                best = d;
                nearest = j;
            }
            return nearest;
        }

        // 선수가 가는 쪽을 보았을 때 (dx, dz) 방향의 상대가 오른쪽(1)인지 왼쪽(-1)인지.
        static float Lateral(PlayerState p, float dx, float dz)
        {
            return p.VelocityX * dz - p.VelocityZ * dx < 0f ? 1f : -1f;
        }

        static float Square(float x, float z) { return x * x + z * z; }

        // 심판은 공의 옆(-x) 12m, 조금 뒤에서 따라 뛴다.
        static void MoveReferee(PlayFrame now, PlayFrame next)
        {
            float x = Clamp(now.BallX - 12f, -24f, 6f), z = now.BallZ * 0.8f;
            float dx = x - now.RefereeX, dz = z - now.RefereeZ;
            float distance = (float)Math.Sqrt(dx * dx + dz * dz);
            float move = Math.Min(distance * 0.8f, 5.5f) * Step;
            next.RefereeX = now.RefereeX + (distance > 0.01f ? dx / distance * move : 0);
            next.RefereeZ = now.RefereeZ + (distance > 0.01f ? dz / distance * move : 0);
            next.RefereeStride = now.RefereeStride + move;
        }

        void Move(int i, PlayFrame now, PlayFrame next)
        {
            var p = now.Players[i];
            if (absent[i])
            {
                p.VelocityX = p.VelocityZ = p.Kick = 0;
                p.Absent = true;
                next.Players[i] = p;
                return;
            }
            var side = TeamOf(i);
            var tactic = tactics[(int)side];
            int slot = i % Tactic.Size;
            var role = tactic.Roles[slot];
            float dir = side == Side.Attack ? 1f : -1f;
            float ballForward = now.BallZ * dir;
            bool possession = TeamOf(now.Holder) == side;

            float x, forward, effort;
            if (possession)
            {
                x = tactic.AttackSide[slot];
                forward = ballForward * tactic.AttackFollow + tactic.AttackForward[slot];
                effort = 0.5f;
                // 역습 전술은 공을 뺏은 직후 앞의 두 명이 전력으로 뛴다.
                if (tactic.RunInBehind && sinceTurnover < 6f && (role == Role.Forward || role == Role.Winger))
                {
                    forward += 4f;
                    effort = 1f;
                }
            }
            else
            {
                // 대형 전체가 함께 오르내려야 줄 간격이 유지된다.
                x = tactic.DefendSide[slot] + (now.BallX - 1f) * tactic.BallShift;
                forward = Clamp(ballForward * tactic.DefendFollow, tactic.DeepestLine, tactic.HighestLine) + tactic.DefendForward[slot];
                effort = 0.55f;
            }
            float z = forward * dir;

            if (i == now.Holder)
            {
                if (now.InFlight)
                {
                    // 받을 선수는 속도를 줄이며 공을 기다린다.
                    x = p.X + (x - p.X) * 0.25f;
                    z = p.Z + (z - p.Z) * 0.25f;
                }
                else
                {
                    x = p.X;
                    z = p.Z + dir * 3f;   // 몰고 전진
                }
                effort = 0.6f;
            }
            else if (!possession && Presses(i, now, tactic, dir))
            {
                x = now.BallX;
                z = now.BallZ + dir * -0.9f;   // 자기 골 쪽에서 막아선다
                effort = 1f;
            }

            // 빼앗는 동안 이긴 선수는 그 자리에서 멈춘다.
            bool winning = i == duelWinner && sinceDuel < duelLength;
            if (winning)
            {
                x = p.X;
                z = p.Z;
                effort = 0.3f;
            }

            // 파울로 쓰러진 선수는 그 자리에서 넘어진다.
            bool fallen = i == duelLoser && duelFoul && sinceDuel > 0.15f && sinceDuel < 0.15f + fallLength;
            if (fallen)
            {
                x = p.X;
                z = p.Z;
                effort = 0.3f;
            }

            x = Clamp(x, MinX, MaxX);
            z = Clamp(z, -MaxZ, MaxZ);

            float dx = x - p.X, dz = z - p.Z;
            float distance = (float)Math.Sqrt(dx * dx + dz * dz);
            // 자리에서 멀리 벗어나면 전력으로 돌아가거나 뛰어 들어간다.
            if (distance > 5f && i != now.Holder) effort = 1f;
            // 가까우면 천천히 걸어가고 멀면 역할의 최고 속도까지 올린다.
            float wanted = Math.Min(MaxSpeed(i) * effort, distance * (effort >= 1f ? 2.5f : 0.9f));
            float vx = distance > 0.01f ? dx / distance * wanted : 0, vz = distance > 0.01f ? dz / distance * wanted : 0;
            float ax = vx - p.VelocityX, az = vz - p.VelocityZ;
            float change = (float)Math.Sqrt(ax * ax + az * az), limit = Acceleration[(int)role] * Step;
            if (change > limit)
            {
                ax *= limit / change;
                az *= limit / change;
            }

            // 미끄러지는 동안은 마찰로 속도가 줄어든다.
            if ((winning && duelKind == DuelKind.Slide) || fallen)
            {
                ax = -p.VelocityX * 0.1f;
                az = -p.VelocityZ * 0.1f;
            }
            var q = p;
            q.VelocityX = p.VelocityX + ax;
            q.VelocityZ = p.VelocityZ + az;
            float newX = p.X + q.VelocityX * Step, newZ = p.Z + q.VelocityZ * Step;
            // 서로 겹치지 않게 밀어 내고, 심판 앞은 비워 둔다.
            for (int j = 0; j < Count; j++)
                if (j != i && !absent[j]) Push(ref newX, ref newZ, now.Players[j].X, now.Players[j].Z, 1.1f, 0.03f);
            Push(ref newX, ref newZ, now.RefereeX, now.RefereeZ, RefereeSpace, 0.15f);
            // 밀려나더라도 한 걸음에 최고 속도를 크게 넘어 움직이지는 않는다.
            float stepX = newX - p.X, stepZ = newZ - p.Z, stepLength = (float)Math.Sqrt(stepX * stepX + stepZ * stepZ), most = MaxSpeed(i) * 1.2f * Step;
            if (stepLength > most)
            {
                newX = p.X + stepX / stepLength * most;
                newZ = p.Z + stepZ / stepLength * most;
            }
            // 구역 밖에서 출발한 선수(스로인을 받던 선수 등)는 끌어다 놓지 않고 걸어 들어오게 한다.
            q.X = Clamp(newX, Math.Min(MinX, p.X), Math.Max(MaxX, p.X));
            q.Z = Clamp(newZ, Math.Min(-MaxZ, p.Z), Math.Max(MaxZ, p.Z));
            q.Stride = p.Stride + q.Speed * Step / Effort(q.Speed);
            q.Kick = i == kicker && sinceKick < KickLength * 0.55f ? 0.45f + sinceKick / KickLength
                : i == now.Holder && !now.InFlight && held < tactic.HoldTime && tactic.HoldTime - held < KickLength * 0.45f ? 0.45f - (tactic.HoldTime - held) / KickLength
                : 0;
            // 공이 다가오면 받을 준비를 하고, 닿은 뒤 잠깐 다듬는다.
            q.Receive = 0;
            if (i == now.Holder)
            {
                if (now.InFlight) q.Receive = flight / flightTime > 0.6f ? (Math.Min(1f, flight / flightTime) - 0.6f) / 0.4f * 0.6f : 0;
                else if (held < 0.35f) q.Receive = 0.6f + held / 0.35f * 0.4f;
            }
            // 떠서 온 공은 뛰어올라 머리로 받는다. 공이 닿는 순간(0.5)까지가 마지막 20%의 비행이다.
            q.Header = 0;
            if (header && q.Receive > 0)
            {
                float part = now.InFlight ? Math.Min(1f, flight / flightTime) : 1f;
                if (now.InFlight) q.Header = part > 0.75f ? (part - 0.75f) / 0.25f * 0.5f : 0;
                else q.Header = 0.5f + held / 0.35f * 0.5f;
                if (q.Header > 0) q.Receive = 0;
            }
            // 몸싸움: 이긴 쪽은 슬라이딩하거나 어깨로 밀고, 진 쪽은 휘청인다.
            q.Duel = 0;
            q.DuelKind = DuelKind.None;
            if (i == duelWinner && sinceDuel < duelLength)
            {
                q.Duel = sinceDuel / duelLength;
                q.DuelKind = duelKind;
                q.DuelSide = winnerSide;
                q.Receive = 0;
            }
            else if (i == duelLoser && duelFoul && sinceDuel > 0.15f && sinceDuel < 0.15f + fallLength)
            {
                q.Duel = (sinceDuel - 0.15f) / fallLength;
                q.DuelKind = DuelKind.Fall;
                q.Severity = duelSeverity;
                q.DuelSide = loserSide;
            }
            else if (i == duelLoser && !duelFoul && sinceDuel > 0.15f && sinceDuel < 0.15f + StumbleLength)
            {
                q.Duel = (sinceDuel - 0.15f) / StumbleLength;
                q.DuelKind = DuelKind.Stumble;
                q.DuelSide = loserSide;
            }
            q.Power = q.Kick >= 0.45f || q.Receive > 0 ? passPower : 0;
            next.Players[i] = q;
        }

        static void Push(ref float x, ref float z, float fromX, float fromZ, float space, float step)
        {
            float dx = x - fromX, dz = z - fromZ, d = (float)Math.Sqrt(dx * dx + dz * dz);
            if (d >= space || d < 0.001f) return;
            float move = Math.Min(step, space - d);
            x += dx / d * move;
            z += dz / d * move;
        }

        // 공에 가까운 순서로 정해진 인원만 압박한다.
        bool Presses(int i, PlayFrame now, Tactic tactic, float dir)
        {
            bool counter = sinceTurnover < tactic.CounterPress;
            if (!counter && now.BallZ * dir > tactic.PressFrom) return false;
            int team = i < Tactic.Size ? 0 : Tactic.Size, closer = 0;
            float mine = Distance(now, i);
            for (int j = team; j < team + Tactic.Size; j++)
                if (j != i && !absent[j] && Distance(now, j) < mine) closer++;
            return closer < tactic.Pressers;
        }

        static float Distance(PlayFrame f, int i)
        {
            float dx = f.Players[i].X - f.BallX, dz = f.Players[i].Z - f.BallZ;
            return dx * dx + dz * dz;
        }

        /// <summary>속도에 따른 보폭 비율. PlayerFigure.Run의 계산과 같아야 한다.</summary>
        public static float Effort(float speed) { return Clamp((float)Math.Sqrt(speed / 7.5f), 0.55f, 1f); }

        static float Mix(float a, float b, float part) { return a + (b - a) * part; }
        static float Clamp(float v, float min, float max) { return v < min ? min : v > max ? max : v; }
    }
}
