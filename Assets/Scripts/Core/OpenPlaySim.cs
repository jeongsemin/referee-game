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
        public float Speed { get { return (float)Math.Sqrt(VelocityX * VelocityX + VelocityZ * VelocityZ); } }
    }

    public sealed class PlayFrame
    {
        public PlayerState[] Players = new PlayerState[OpenPlaySim.Count];
        public float BallX, BallZ;
        public int Holder;      // 공을 가졌거나 받을 선수
        public bool InFlight;
    }

    /// <summary>
    /// 판정 장면 사이의 일반 진행. 선수 0~3은 홈(+z 공격), 4~7은 원정이다.
    /// 고정 간격으로 계산해 쌓아 두므로 어느 시각을 어떤 순서로 물어도 같은 결과가 나온다.
    /// </summary>
    public sealed class OpenPlaySim
    {
        public const int Count = 8;
        public const float Step = 0.05f;
        public const float MinX = -6.5f, MaxX = 11f, MaxZ = 15f;
        const float KickLength = 0.5f;

        // Role 순서: 공격수, 미드필더, 수비수, 윙
        static readonly float[] TopSpeed = { 7.1f, 5.9f, 6.2f, 7.8f };
        static readonly float[] Acceleration = { 4.6f, 4.0f, 3.2f, 5.2f };

        readonly Tactic[] tactics;
        readonly List<PlayFrame> frames = new List<PlayFrame>();

        // 계산 중인 상태
        int pass;               // 이번 공격에서 몇 번째 패스인가
        float held, flight, flightTime, fromX, fromZ, sinceTurnover = 100f, sinceKick = 100f;
        int kicker = -1;

        public static float MaxSpeed(int player) { return TopSpeed[player % 4] * (player < 4 ? 1f : 0.96f); }
        static Side TeamOf(int player) { return player < 4 ? Side.Attack : Side.Defence; }

        /// <summary>start는 선수 8명의 (x, z). holder가 처음 공을 가진다.</summary>
        public OpenPlaySim(Tactic home, Tactic away, float[,] start, int holder)
        {
            tactics = new[] { home, away };
            var first = new PlayFrame { Holder = holder };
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
            var result = new PlayFrame { Holder = a.Holder, InFlight = a.InFlight, BallX = Mix(a.BallX, b.BallX, part), BallZ = Mix(a.BallZ, b.BallZ, part) };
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

        PlayFrame Next(PlayFrame now)
        {
            var next = new PlayFrame { Holder = now.Holder, InFlight = now.InFlight, BallX = now.BallX, BallZ = now.BallZ };
            sinceTurnover += Step;
            sinceKick += Step;

            var side = TeamOf(now.Holder);
            var tactic = tactics[(int)side];

            // 공: 가진 선수가 잠시 몰고 가다가 다음 역할의 동료에게 보낸다.
            if (now.InFlight)
            {
                flight += Step;
                float part = Math.Min(1f, flight / flightTime);
                next.BallX = Mix(fromX, now.Players[now.Holder].X, part);
                next.BallZ = Mix(fromZ, now.Players[now.Holder].Z, part);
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
                if (held >= tactic.HoldTime)
                {
                    int receiver = Receiver(now.Holder);
                    kicker = now.Holder;
                    sinceKick = 0;
                    fromX = next.BallX;
                    fromZ = next.BallZ;
                    float dx = now.Players[receiver].X - fromX, dz = now.Players[receiver].Z - fromZ;
                    flightTime = Math.Max(0.35f, (float)Math.Sqrt(dx * dx + dz * dz) / tactic.PassSpeed);
                    flight = 0;
                    next.Holder = receiver;
                    next.InFlight = true;
                }
            }

            for (int i = 0; i < Count; i++) Move(i, now, next);
            return next;
        }

        // 전술의 순서대로 돌리다가, 다 돌면 상대의 수비수나 미드필더가 끊는다.
        int Receiver(int holder)
        {
            var side = TeamOf(holder);
            var passes = tactics[(int)side].Passes;
            int team = side == Side.Attack ? 0 : 4;
            if (pass >= passes.Length)
            {
                pass = 0;
                sinceTurnover = 0;
                var other = side == Side.Attack ? 4 : 0;
                return other + (int)Role.Defender;
            }
            int receiver = team + (int)passes[pass++];
            if (receiver == holder) receiver = team + (int)Role.Midfielder;
            if (receiver == holder) receiver = team + (int)Role.Defender;
            return receiver;
        }

        void Move(int i, PlayFrame now, PlayFrame next)
        {
            var p = now.Players[i];
            var side = TeamOf(i);
            var tactic = tactics[(int)side];
            int role = i % 4;
            float dir = side == Side.Attack ? 1f : -1f;
            float ballForward = now.BallZ * dir;
            bool possession = TeamOf(now.Holder) == side;

            float x, forward, effort;
            if (possession)
            {
                x = tactic.AttackSide[role];
                forward = ballForward * tactic.AttackFollow + tactic.AttackForward[role];
                effort = 0.5f;
                // 역습 전술은 공을 뺏은 직후 앞의 두 명이 전력으로 뛴다.
                if (tactic.RunInBehind && sinceTurnover < 6f && (role == (int)Role.Forward || role == (int)Role.Winger))
                {
                    forward += 4f;
                    effort = 1f;
                }
            }
            else
            {
                x = tactic.DefendSide[role] + now.BallX * tactic.BallShift;
                forward = Clamp(ballForward * tactic.DefendFollow + tactic.DefendForward[role], tactic.DeepestLine, tactic.HighestLine);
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
            float change = (float)Math.Sqrt(ax * ax + az * az), limit = Acceleration[role] * Step;
            if (change > limit)
            {
                ax *= limit / change;
                az *= limit / change;
            }

            var q = p;
            q.VelocityX = p.VelocityX + ax;
            q.VelocityZ = p.VelocityZ + az;
            q.X = Clamp(p.X + q.VelocityX * Step, MinX, MaxX);
            q.Z = Clamp(p.Z + q.VelocityZ * Step, -MaxZ, MaxZ);
            q.Stride = p.Stride + q.Speed * Step / Effort(q.Speed);
            q.Kick = i == kicker && sinceKick < KickLength * 0.55f ? 0.45f + sinceKick / KickLength
                : i == now.Holder && !now.InFlight && tactic.HoldTime - held < KickLength * 0.45f ? 0.45f - (tactic.HoldTime - held) / KickLength
                : 0;
            next.Players[i] = q;
        }

        // 공에 가까운 순서로 정해진 인원만 압박한다.
        bool Presses(int i, PlayFrame now, Tactic tactic, float dir)
        {
            bool counter = sinceTurnover < tactic.CounterPress;
            if (!counter && now.BallZ * dir > tactic.PressFrom) return false;
            int team = i < 4 ? 0 : 4, closer = 0;
            float mine = Distance(now, i);
            for (int j = team; j < team + 4; j++)
                if (j != i && Distance(now, j) < mine) closer++;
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
