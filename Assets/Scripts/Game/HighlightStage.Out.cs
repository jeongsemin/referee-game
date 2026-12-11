using RefereeGame.Core;
using UnityEngine;

namespace RefereeGame.Game
{
    /// <summary>공이 라인 밖으로 나가는 장면. 라인은 x=3에 두고 심판은 안쪽에서 본다.</summary>
    public sealed partial class HighlightStage
    {
        public const float OutDuration = 4.4f;
        const float KickAt = 0.8f, TouchAt = 1.15f, EndAt = 2.4f;
        const float SlowFrom = 0.9f, SlowTo = 1.55f, SlowRate = 0.25f;

        // 접촉 전후는 느리게 보여 준다. 화면 시간 → 장면 시간.
        static float OutClock(float t)
        {
            float slow = (SlowTo - SlowFrom) / SlowRate;
            if (t < SlowFrom) return t;
            if (t < SlowFrom + slow) return SlowFrom + (t - SlowFrom) * SlowRate;
            return SlowTo + (t - SlowFrom - slow);
        }

        Transform sideLine, goalFrame;

        static readonly Vector3 OutFrom = new Vector3(-0.7f, 0.12f, -0.8f), OutContact = new Vector3(1.1f, 0.12f, 0f),
            OutStraight = new Vector3(5.8f, 0.12f, 2.1f), OutBent = new Vector3(4.8f, 0.12f, -2.2f);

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
                Net(goalFrame, new Vector3(3, 0, -6.66f), Vector3.forward, Vector3.right);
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
            if (centreMarks != null) centreMarks.gameObject.SetActive(false);
            float screen = t;
            t = OutClock(t);
            // 장면마다 앞뒤를 뒤집어 보여 줄 수 있다. 골라인 장면은 골대도 함께 반대쪽으로 간다.
            // 어느 쪽인지는 정답과 상관없이 정해진다.
            float zf = outFlip;
            goalFrame.localScale = new Vector3(1, 1, zf);
            System.Func<Vector3, Vector3> flip = v => new Vector3(v.x, v.y, v.z * zf);

            Vector3 at;
            if (t < KickAt) at = flip(OutFrom);
            else if (t < TouchAt) at = Vector3.Lerp(flip(OutFrom), flip(OutContact), Part(t, KickAt, TouchAt));
            else
            {
                float after = Part(t, TouchAt, EndAt);
                at = Vector3.Lerp(flip(OutContact), flip(situation.Deflected ? OutBent : OutStraight), after);
                // 발에 맞은 공은 떠오르며 방향이 꺾인다. 맞지 않으면 낮게 그대로 간다.
                if (situation.Deflected) at.y += Mathf.Sin(after * Mathf.PI) * 1.1f;
            }
            ball.localPosition = at;

            kicker.Reset();
            var run = Vector3.Lerp(new Vector3(-3f, 0, -1.8f * zf), new Vector3(-1.15f, 0, -0.95f * zf), Part(t, 0, KickAt));
            kicker.Place(run, flip(OutContact - OutFrom));
            if (t < KickAt - 0.2f) kicker.Run(t * 4f, 4f);
            else kicker.Kick(Part(t, KickAt - 0.3f, KickAt + 0.25f));

            // 맞고 나갈 때는 발이 공의 길에 닿고, 아니면 한 걸음 비켜 헛발질한다.
            other.Reset();
            // 오른발(몸 중심에서 0.12m 옆, 0.6m 앞)이 공의 위치에 오도록 선다.
            var facing = new Vector3(-1f, 0, -0.2f * zf).normalized;
            var foot = Quaternion.LookRotation(facing) * new Vector3(0.12f, 0, 0.6f);
            var stand = flip(OutContact) - foot + (situation.Deflected ? Vector3.zero : new Vector3(0.1f, 0, 0.9f * zf));
            stand.y = 0;
            other.Place(stand, facing);
            if (t > TouchAt - 0.35f) other.Kick(Part(t, TouchAt - 0.35f, TouchAt + 0.2f));
            else other.Ready(t);

            // 차는 선수가 맞는 순간을 가리지 않게 공의 길 옆에서 본다.
            var focus = Vector3.Lerp(flip(OutContact), at, 0.35f);
            // 느린 구간에는 조금 당겨 본다.
            float zoom = Part(screen, 0.6f, 1.1f) * (1f - Part(screen, 3.4f, 4f));
            Head(new Vector3(-1.4f - eyeBack * 0.3f, 1.72f, (-4.4f - eyeBack * 0.4f) * zf), focus, 13f, 0, 0, Mathf.Lerp(SettledView, outZoom, zoom));
        }
    }
}
