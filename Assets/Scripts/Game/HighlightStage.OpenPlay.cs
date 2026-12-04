using RefereeGame.Core;
using UnityEngine;

namespace RefereeGame.Game
{
    /// <summary>판정 장면 사이의 일반 진행. 움직임은 팀 전술을 따르는 OpenPlaySim이 정한다.</summary>
    public sealed partial class HighlightStage
    {
        const int Size = Tactic.Size;

        PlayerFigure[] openPlayers;
        OpenPlaySim openPlay;

        public void LoadOpenPlay()
        {
            Load(new Scenario { Incident = Incident.CleanTackle }, 1);
            // 앞의 10명은 홍룡(4-3-3), 뒤의 10명은 청해(4-4-2). 순서는 Tactic의 자리와 같다.
            openPlayers = new[]
            {
                redExtras[0], redExtras[1], redExtras[2], redExtras[3], redExtras[4], redExtras[5], passer, others[2], attacker, others[0],
                others[1], defender, support, blueExtras[1], blueExtras[2], others[3], blueExtras[3], blueExtras[4], blueExtras[0], blueExtras[5],
            };
            foreach (var figure in openPlayers) figure.Root.gameObject.SetActive(true);
        }

        /// <summary>일반 진행의 지금 위치. 미니맵이 읽는다.</summary>
        public PlayFrame OpenFrame { get; private set; }

        // 장면 연출의 기준 위치 (득점 뒤 제자리)
        static Vector3 Home(int i)
        {
            var tactic = Tactic.Of(i < Size ? Side.Attack : Side.Defence);
            float forward = tactic.DefendForward[i % Size] - 9f;
            return new Vector3(tactic.DefendSide[i % Size], 0, i < Size ? forward : -forward);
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
            OpenFrame = frame;
            ShowCentreMarks();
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
                    // 경기 중에는 몸 풀기 없이, 멈춘 정도에 따라 쉬는 자세만 섞는다.
                    var rest = i % 3 == 0 ? Stance.HandsOnHips : Stance.Relaxed;
                    figure.Idle(t, rest, Mathf.Clamp01((0.6f - speed) / 0.4f));
                }
                if (state.Kick > 0) figure.Kick(state.Kick);
            }

            // 심판은 공의 흐름을 따라 뛴다.
            var follow = Vector3.zero;
            const int samples = 10;
            for (int i = 0; i < samples; i++)
            {
                var past = openPlay.At(Mathf.Max(0, t - i * 0.25f));
                follow += new Vector3(past.BallX, 0, past.BallZ);
            }
            follow /= samples;
            // 킥오프 직후에는 중앙을 보다가 서서히 공을 따라간다.
            follow = Vector3.Lerp(Vector3.zero, follow, Mathf.SmoothStep(0, 1, t / 3f));
            var eye = new Vector3(frame.RefereeX, 1.9f, frame.RefereeZ);
            float refereeSpeed = t > 0.2f ? (frame.RefereeStride - openPlay.At(t - 0.2f).RefereeStride) / 0.2f : 0;
            Head(eye, follow, 9f, frame.RefereeStride, refereeSpeed, SettledView);
        }
    }
}
