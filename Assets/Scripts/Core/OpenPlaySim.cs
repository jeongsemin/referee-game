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
        public float Speed { get { return (float)Math.Sqrt(VelocityX * VelocityX + VelocityZ * VelocityZ); } }
    }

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

        // Role 순서: 풀백, 센터백, 미드필더, 윙, 공격수
        static readonly float[] TopSpeed = { 7.3f, 6.1f, 6.0f, 7.8f, 7.1f };
        static readonly float[] Acceleration = { 4.4f, 3.2f, 4.0f, 5.2f, 4.6f };

        readonly Tactic[] tactics;
        readonly List<PlayFrame> frames = new List<PlayFrame>();

        // 계산 중인 상태
        int pass;               // 이번 공격에서 몇 번째 패스인가
        float held, flight, flightTime, fromX, fromZ, sinceTurnover = 100f, sinceKick = 100f, passPower;
        int kicker = -1;
        readonly bool[] absent = new bool[Count];

        /// <summary>선수를 퇴장시킨다. 이미 계산한 시각은 그대로이고 이후부터 한 명이 빠진다.</summary>
        public void SendOff(int player) { absent[player] = true; }

        static Side TeamOf(int player) { return player < Tactic.Size ? Side.Attack : Side.Defence; }
        static Role RoleOf(int player) { return Tactic.Of(TeamOf(player)).Roles[player % Tactic.Size]; }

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
            var result = new PlayFrame { Holder = a.Holder, InFlight = a.InFlight, BallX = Mix(a.BallX, b.BallX, part), BallZ = Mix(a.BallZ, b.BallZ, part),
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
                next.BallLift = passPower > 0.3f ? (0.4f + 2.6f * passPower) * 4f * part * (1f - part) : 0f;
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
                    passPower = Clamp((float)Math.Sqrt(dx * dx + dz * dz) / 22f - 0.25f, 0f, 1f);
                    next.Holder = receiver;
                    next.InFlight = true;
                }
            }

            for (int i = 0; i < Count; i++) Move(i, now, next);
            MoveReferee(now, next);
            return next;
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

            var q = p;
            q.VelocityX = p.VelocityX + ax;
            q.VelocityZ = p.VelocityZ + az;
            float newX = p.X + q.VelocityX * Step, newZ = p.Z + q.VelocityZ * Step;
            // 서로 겹치지 않게 밀어 내고, 심판 앞은 비워 둔다.
            for (int j = 0; j < Count; j++)
                if (j != i && !absent[j]) Push(ref newX, ref newZ, now.Players[j].X, now.Players[j].Z, 1.1f, 0.03f);
            Push(ref newX, ref newZ, now.RefereeX, now.RefereeZ, RefereeSpace, 0.15f);
            // 구역 밖에서 출발한 선수(스로인을 받던 선수 등)는 끌어다 놓지 않고 걸어 들어오게 한다.
            q.X = Clamp(newX, Math.Min(MinX, p.X), Math.Max(MaxX, p.X));
            q.Z = Clamp(newZ, Math.Min(-MaxZ, p.Z), Math.Max(MaxZ, p.Z));
            q.Stride = p.Stride + q.Speed * Step / Effort(q.Speed);
            q.Kick = i == kicker && sinceKick < KickLength * 0.55f ? 0.45f + sinceKick / KickLength
                : i == now.Holder && !now.InFlight && tactic.HoldTime - held < KickLength * 0.45f ? 0.45f - (tactic.HoldTime - held) / KickLength
                : 0;
            // 공이 다가오면 받을 준비를 하고, 닿은 뒤 잠깐 다듬는다.
            q.Receive = 0;
            if (i == now.Holder)
            {
                if (now.InFlight) q.Receive = flight / flightTime > 0.6f ? (Math.Min(1f, flight / flightTime) - 0.6f) / 0.4f * 0.6f : 0;
                else if (held < 0.35f) q.Receive = 0.6f + held / 0.35f * 0.4f;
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
