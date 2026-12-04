using RefereeGame.Core;
using UnityEngine;

namespace RefereeGame.Game
{
    /// <summary>공이 라인 밖으로 나가는 장면. 라인은 x=3에 두고 심판은 안쪽에서 본다.</summary>
    public sealed partial class HighlightStage
    {
        public const float OutDuration = 2.6f;
        const float KickAt = 0.8f, TouchAt = 1.15f;

        Transform sideLine, goalFrame;

        static readonly Vector3 OutFrom = new Vector3(-0.7f, 0.12f, -0.8f), OutContact = new Vector3(1.1f, 0.12f, 0f),
            OutStraight = new Vector3(5.8f, 0.12f, 2.1f), OutBent = new Vector3(4.6f, 0.12f, 4.6f);

        public void LoadOut(OutOfPlay situation)
        {
            LoadOpenPlay();
            if (sideLine == null)
            {
                sideLine = new GameObject("OutLine").transform;
                sideLine.SetParent(root, false);
                Line(sideLine, new Vector3(3f, 0, 0), new Vector3(0.12f, 0.02f, 40));
                goalFrame = new GameObject("OutGoal").transform;
                goalFrame.SetParent(sideLine, false);
                Shapes.Make(PrimitiveType.Cube, goalFrame, new Vector3(3, 1.22f, -3f), new Vector3(0.12f, 2.44f, 0.12f), Color.white);
                Shapes.Make(PrimitiveType.Cube, goalFrame, new Vector3(3, 1.22f, -10.32f), new Vector3(0.12f, 2.44f, 0.12f), Color.white);
                Shapes.Make(PrimitiveType.Cube, goalFrame, new Vector3(3, 2.44f, -6.66f), new Vector3(0.12f, 0.12f, 7.44f), Color.white);
            }
            sideLine.gameObject.SetActive(true);
            goalFrame.gameObject.SetActive(situation.GoalLine);
        }

        /// <summary>t=0부터: 한 선수가 차고, 상대가 발을 뻗고, 공이 라인을 넘는다.</summary>
        public void PoseOut(float t, OutOfPlay situation)
        {
            var kicker = situation.Kicker == Side.Attack ? attacker : defender;
            var other = situation.Kicker == Side.Attack ? defender : attacker;
            ShowOnly(kicker, other);

            Vector3 at;
            if (t < KickAt) at = OutFrom;
            else if (t < TouchAt) at = Vector3.Lerp(OutFrom, OutContact, Part(t, KickAt, TouchAt));
            else at = Vector3.Lerp(OutContact, situation.Deflected ? OutBent : OutStraight, Part(t, TouchAt, 2.4f));
            ball.localPosition = at;

            kicker.Reset();
            var run = Vector3.Lerp(new Vector3(-3f, 0, -1.8f), new Vector3(-1.15f, 0, -0.95f), Part(t, 0, KickAt));
            kicker.Place(run, OutContact - OutFrom);
            if (t < KickAt - 0.2f) kicker.Run(t * 4f, 4f);
            else kicker.Kick(Part(t, KickAt - 0.3f, KickAt + 0.25f));

            // 맞고 나갈 때는 발이 공의 길에 닿고, 아니면 한 걸음 비켜 헛발질한다.
            other.Reset();
            var stand = OutContact + (situation.Deflected ? new Vector3(0.45f, 0, 0.1f) : new Vector3(0.2f, 0, 1.15f));
            stand.y = 0;
            other.Place(stand, new Vector3(-1f, 0, -0.2f));
            if (t > TouchAt - 0.35f) other.Kick(Part(t, TouchAt - 0.35f, TouchAt + 0.2f));
            else other.Ready(t);

            // 차는 선수가 맞는 순간을 가리지 않게 공의 길 옆에서 본다.
            var focus = Vector3.Lerp(OutContact, at, 0.35f);
            Head(new Vector3(-1.8f, 1.72f, -5.6f), focus, 11f, 0, 0, SettledView);
        }
    }
}
