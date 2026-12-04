using UnityEngine;

namespace RefereeGame.Game
{
    /// <summary>
    /// 파울 뒤 프리킥. 선수는 판정 때 있던 자리에서 걸어가 위치를 잡고(순간이동 없음),
    /// 수비 팀은 9.15m 밖으로 물러난다. 휘슬 뒤 홍룡 9번이 차서 경기를 잇는다.
    /// </summary>
    public sealed partial class HighlightStage
    {
        public const float KickDuration = 3.6f;
        const float WalkSpeed = 4.5f, RiseTime = 0.7f;

        static readonly Vector3 FreeKickSpot = new Vector3(0.1f, 0.12f, 0.4f);

        struct Move
        {
            public PlayerFigure figure;
            public Vector3 from, to;
            public Quaternion facing;
            public float down;
            public bool sliding, leaves;
            public float Rise { get { return down > 0.05f ? RiseTime : 0f; } }
        }

        Move[] moves;
        float setupDuration;
        Vector3 ballFrom, eyeFrom;
        Quaternion lookFrom;
        float fovFrom;

        // 프리킥 지점 기준 위치. 청해 선수는 모두 9.15m보다 멀다.
        static Vector3 FromSpot(float x, float z) { return new Vector3(FreeKickSpot.x + x, 0, FreeKickSpot.z + z); }

        /// <summary>sentOff면 청해 4번은 퇴장해 터치라인 쪽으로 나간다. 걸리는 시간(초)을 돌려준다.</summary>
        public float BeginFreeKick(bool sentOff)
        {
            protester = null;
            var figures = new[] { attacker, passer, support, defender, others[0], others[1], others[2], others[3] };
            var targets = new[]
            {
                FromSpot(-0.1f, -1.5f), FromSpot(3f, 9f), FromSpot(-2f, 12f),
                sentOff ? FromSpot(16f, -4f) : FromSpot(-6f, 9.5f),
                FromSpot(7f, 2f), FromSpot(9.5f, 6f), FromSpot(7f, -4f), FromSpot(4f, 13f),
            };

            moves = new Move[figures.Length];
            setupDuration = 1f;
            for (int i = 0; i < figures.Length; i++)
            {
                var figure = figures[i];
                var m = new Move
                {
                    figure = figure, from = figure.Root.localPosition, to = targets[i], facing = figure.Root.localRotation,
                    down = figure.Down, sliding = figure.Sliding, leaves = sentOff && figure == defender,
                };
                moves[i] = m;
                setupDuration = Mathf.Max(setupDuration, m.Rise + Vector3.Distance(m.from, m.to) / WalkSpeed);
            }

            ballFrom = ball.localPosition;
            eyeFrom = camera.transform.position;
            lookFrom = camera.transform.rotation;
            fovFrom = camera.fieldOfView;
            return setupDuration;
        }

        /// <summary>progress 0→1. 다 모인 뒤에도 time을 바꿔 부르면 대기 자세가 이어진다.</summary>
        public void PoseFreeKickSetup(float progress, float time)
        {
            float elapsed = progress * setupDuration;
            foreach (var m in moves) Walk(m, elapsed, time);
            keeper.Reset();
            keeper.Ready(time);

            ball.localPosition = Vector3.Lerp(ballFrom, FreeKickSpot, Mathf.Clamp01(elapsed / 1.2f));

            // 심판은 공과 받는 선수가 함께 보이는 옆자리로 옮긴다.
            float turn = Mathf.SmoothStep(0, 1, Mathf.Clamp01(elapsed / 2.2f));
            var eye = new Vector3(-9.5f, 1.72f, 0.5f);
            var look = Quaternion.LookRotation(new Vector3(0.5f, 1.72f, 4f) - eye) * Quaternion.Euler(9f, 0, 0);
            camera.transform.position = Vector3.Lerp(eyeFrom, eye, turn);
            camera.transform.rotation = Quaternion.Slerp(lookFrom, look, turn);
            camera.fieldOfView = Mathf.Lerp(fovFrom, SettledView, turn);
            RunAmount = 0;
        }

        void Walk(Move m, float elapsed, float time)
        {
            var figure = m.figure;
            figure.Reset();
            if (elapsed < m.Rise)
            {
                // 넘어져 있던 선수는 먼저 일어난다.
                figure.Root.localPosition = m.from;
                figure.Root.localRotation = m.facing;
                float down = Mathf.Lerp(m.down, 0, elapsed / m.Rise);
                if (m.sliding) figure.Tackle(down);
                else figure.Fall(down, false);
                return;
            }

            float length = Vector3.Distance(m.from, m.to);
            float walked = Mathf.Min(length, (elapsed - m.Rise) * WalkSpeed);
            var at = length > 0.01f ? Vector3.Lerp(m.from, m.to, walked / length) : m.to;
            if (walked < length - 0.01f)
            {
                figure.Place(at, m.to - m.from);
                figure.Run(walked, WalkSpeed);
            }
            else
            {
                figure.Place(at, FreeKickSpot - at);
                figure.Ready(time);
                if (m.leaves) figure.Root.gameObject.SetActive(false);
            }
        }

        /// <summary>t 0→KickDuration. 도움닫기, 킥(1.25초), 10번이 받아 앞으로 몰고 간다.</summary>
        public void PoseFreeKick(float t)
        {
            foreach (var m in moves)
            {
                if (m.leaves || m.figure == attacker || m.figure == passer) continue;
                Walk(m, setupDuration, t);
            }
            keeper.Reset();
            keeper.Ready(t);

            var kickFrom = FromSpot(-0.1f, -1.5f);
            var strikeAt = FromSpot(-0.15f, -0.55f);
            float approach = Part(t, 0.5f, 1.2f);
            attacker.Reset();
            attacker.Place(Vector3.Lerp(kickFrom, strikeAt, approach), Vector3.forward);
            if (approach > 0 && approach < 1) attacker.Run(Vector3.Distance(kickFrom, strikeAt) * approach, 2.5f);
            else if (approach <= 0) attacker.Ready(t);
            attacker.Kick(Part(t, 0.8f, 1.6f));

            var receive = FromSpot(3f, 9f);
            var carry = FromSpot(3.5f, 13f);
            var heading = carry - receive;
            float dribble = Part(t, 2.5f, KickDuration);
            var receiver = Vector3.Lerp(receive, carry, dribble);
            passer.Reset();
            passer.Place(receiver, dribble > 0 ? heading : FreeKickSpot - receive);
            if (dribble > 0 && dribble < 1) passer.Run(heading.magnitude * dribble, heading.magnitude / (KickDuration - 2.5f));
            else passer.Ready(t);

            var feet = receive + (FreeKickSpot - receive).normalized * 0.6f;
            feet.y = 0.12f;
            var at = Vector3.Lerp(FreeKickSpot, feet, Part(t, 1.25f, 2.4f));
            if (t > 2.4f) at = Vector3.Lerp(feet, receiver + heading.normalized * 0.7f + Vector3.up * 0.12f, Part(t, 2.4f, 2.8f));
            ball.localPosition = at;

            var eye = new Vector3(-9.5f, 1.72f, 0.5f);
            var focus = Vector3.Lerp(new Vector3(0.5f, 1.72f, 4f), new Vector3(at.x, 1.72f, at.z), 0.6f * Part(t, 1.25f, 2.4f));
            camera.transform.position = eye;
            camera.transform.rotation = Quaternion.LookRotation(focus - eye) * Quaternion.Euler(9f, 0, 0);
            camera.fieldOfView = SettledView;
        }
    }
}
