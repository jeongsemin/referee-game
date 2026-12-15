using RefereeGame.Core;
using UnityEngine;

namespace RefereeGame.Game
{
    /// <summary>
    /// 페널티킥(+z 골, 홍룡의 공격). 선수들이 박스 밖으로 물러나고, 휘슬 뒤 9번 자리의 선수가 찬다.
    /// 들어가면 골키퍼는 반대로 날고, 실축이면 골키퍼가 같은 쪽으로 날아 쳐 낸다.
    /// </summary>
    public sealed partial class HighlightStage
    {
        /// <summary>골라인에서 페널티 지역 선까지와 페널티 지점까지의 거리.</summary>
        const float BoxDepth = 16.5f, SpotDistance = 11f;

        const float PenaltyStrike = 1.2f;
        /// <summary>휘슬부터 공이 골망에 닿거나 골키퍼 손에 닿기까지.</summary>
        public const float PenaltyResolveTime = 1.7f;
        /// <summary>휘슬부터 막힌 뒤 골키퍼가 일어나기까지.</summary>
        public const float PenaltySavedTime = 3.8f;

        // 차기를 기다리는 자리 (x, z). 모두 박스 밖이고 페널티 지점에서 9.15m 넘게 떨어진다. 홍룡의 9번째 자리는 키커라 쓰지 않는다.
        static readonly Vector2[] PenaltyHome =
        {
            new Vector2(-7f, 9.5f), new Vector2(-3f, 7f), new Vector2(4f, 6f), new Vector2(8f, 10f), new Vector2(-4.5f, 10f),
            new Vector2(0.8f, 10f), new Vector2(3f, 10.2f), new Vector2(6f, 8f), new Vector2(0f, 0f), new Vector2(-1f, 10.3f),
        };
        static readonly Vector2[] PenaltyAway =
        {
            new Vector2(-5.8f, 10.2f), new Vector2(-2.2f, 9.2f), new Vector2(2f, 9f), new Vector2(4.7f, 9.6f), new Vector2(7f, 10.3f),
            new Vector2(9.5f, 9f), new Vector2(-9f, 10f), new Vector2(0f, 8f), new Vector2(1f, 4f), new Vector2(-5f, 5f),
        };

        /// <summary>선수들이 자리를 잡는 시간. 이 뒤에 휘슬을 불 수 있다.</summary>
        public float PenaltyEntrySeconds { get; private set; }

        /// <summary>자리를 잡으러 가장 멀리 가는 선수의 거리. 너무 멀면 달려가는 대신 화면을 어둡게 한다.</summary>
        public float PenaltyFar { get; private set; }

        /// <summary>장면을 부르기 전에 지금 자리를 기억해 둔다.</summary>
        public void BeginPenalty()
        {
            CaptureStart();
            PenaltyEntrySeconds = 0;
            PenaltyFar = 0;
        }

        /// <summary>BeginPenalty와 선수 정리 뒤에 부른다.</summary>
        public void LoadPenalty()
        {
            LoadGoal();
            PenaltyEntrySeconds = 0;
            PenaltyFar = 0;
            if (!hasFrom) return;
            PoseKick(0, -1f, true);
            float far = 0, rise = 0;
            for (int i = 0; i < openPlayers.Length; i++)
            {
                var root = openPlayers[i].Root;
                toAt[i] = root.localPosition;
                toFacing[i] = root.localRotation;
                if (!fromSpots[i].Has) continue;
                far = Mathf.Max(far, Flat(fromSpots[i].At, toAt[i]));
                rise = Mathf.Max(rise, fromSpots[i].Rise);
            }
            toBall = ball.localPosition;
            PenaltyFar = far;
            PenaltyEntrySeconds = Mathf.Clamp(far / TransitionSpeed, 1.2f, 3.5f) + rise;
        }

        /// <summary>t는 장면이 시작한 뒤의 시간, kick은 휘슬 뒤의 시간(휘슬 전은 음수).</summary>
        public void PosePenalty(float t, float kick, bool scored)
        {
            PoseKick(t, kick, scored);
            if (t < PenaltyEntrySeconds) RunIn(t, PenaltyEntrySeconds);
        }

        void PoseKick(float t, float kick, bool scored)
        {
            float line = OpenPlaySim.GoalZ;
            var spot = new Vector3(0, 0.12f, line - SpotDistance);
            // 들어가는 공은 골망의 구석으로, 막히는 공은 골키퍼 손끝으로 간다.
            var target = scored ? new Vector3(-shotWide * mirror, shotHeight, line + 1.2f) : new Vector3(-2.4f * mirror, 0.85f, line - 0.25f);
            var aim = target - spot;
            aim.y = 0;
            aim.Normalize();
            float after = kick - PenaltyResolveTime;
            var meet = new Vector3(-3f * mirror, 0, 17f);

            for (int i = 0; i < openPlayers.Length; i++)
            {
                var figure = openPlayers[i];
                bool red = i < Size;
                var place = (red ? PenaltyHome : PenaltyAway)[i % Size];
                var set = new Vector3(place.x * mirror, 0, place.y);
                bool taker = i == 8;
                figure.Reset();

                if (taker)
                {
                    var strikeFrom = new Vector3(spot.x, 0, spot.z) - aim * 0.55f - Vector3.Cross(Vector3.up, aim) * 0.12f;
                    // 도움닫기의 길이는 키커마다, 또 차는 때마다 조금 다르다.
                    float runLength = figure.PenaltyRun * (0.85f + 0.3f * Mathf.Repeat(shotWide * 7.3f, 1f));
                    var back = strikeFrom - aim * runLength;
                    if (kick < 0)
                    {
                        figure.Place(back, aim);
                        figure.Idle(t, Stance.HandsOnHips, 1f);
                        continue;
                    }
                    if (after < 0 || !scored)
                    {
                        float run = Mathf.Clamp01((kick - 0.2f) / (PenaltyStrike - 0.2f));
                        // 멈칫하는 키커는 달리다가 잠깐 서서 골키퍼를 살핀 뒤 마저 달린다.
                        float v = run, rate = 1f;
                        if (figure.Stutters)
                        {
                            if (run < 0.5f) { v = 1.2f * run; rate = 1.2f; }
                            else if (run < 0.65f) { v = 0.6f; rate = 0f; }
                            else { v = 0.6f + 0.4f * (run - 0.65f) / 0.35f; rate = 0.4f / 0.35f; }
                        }
                        figure.Place(Vector3.Lerp(back, strikeFrom, v), aim);
                        float speed = runLength * rate / (PenaltyStrike - 0.2f);
                        if (run > 0 && run < 1)
                        {
                            if (speed > 1.2f) figure.Run(runLength * v, speed);
                            else figure.Idle(t, Stance.Relaxed, 0f);
                        }
                        figure.Kick((kick - (PenaltyStrike - 0.36f)) / 0.8f, 0.9f, true);
                        // 막히거나 빗나가면 낙담한다.
                        if (!scored && after > 0.6f) figure.Dejected(t, Mathf.Clamp01((after - 0.6f) / 0.5f));
                        continue;
                    }
                    set = strikeFrom;
                }

                // 득점: 홍룡은 키커 곁으로 달려가 환호하고, 청해는 허리에 손을 얹는다.
                if (scored && after >= 0 && red)
                {
                    var to = meet + Quaternion.Euler(0, i * 36f + 18f, 0) * new Vector3(0, 0, 2.4f);
                    float length = Vector3.Distance(set, to);
                    float seconds = Mathf.Max(0.6f, length / 6f) * Pace(i);
                    float gather = Mathf.Clamp01(after / seconds);
                    var at = Vector3.Lerp(set, to, gather);
                    if (gather < 1f)
                    {
                        figure.Place(at, to - set);
                        figure.Run(length * gather, length / seconds);
                    }
                    else
                    {
                        figure.Place(at, meet - at);
                        figure.Celebrate(t + i * 0.2f);
                    }
                    continue;
                }

                figure.Place(set, new Vector3(spot.x, 0, spot.z) - set);
                // 골이 들어간 뒤 실점한 팀은 낙담한다.
                if (scored && after > 0 && !red) figure.Dejected(t + i * 0.4f, Mathf.Clamp01((after - 0.3f) / 0.7f));
                else figure.Idle(t + i * 0.4f, i % 3 == 0 ? Stance.HandsOnHips : Stance.Relaxed, 1f);
            }

            PoseKeepersWaiting(t);
            var ballAt = PosePenaltyKeeper(t, kick, scored, spot, target);
            ball.localPosition = ballAt;
            endNets[1].Ripple(target, scored ? after : -1f);

            // 심판은 페널티 지점 옆에서 키커와 골문을 함께 본다.
            var eye = new Vector3(-(14f + eyeBack) * mirror, 1.9f, 21f + eyeBack * 0.5f);
            float follow = Mathf.SmoothStep(0, 1, (kick - PenaltyStrike) / (PenaltyResolveTime - PenaltyStrike));
            var focus = Vector3.Lerp(new Vector3(-4.3f * mirror, 0, 23.4f), new Vector3(-5.5f * mirror, 0, 26.3f), follow);
            float turn = scored ? Mathf.SmoothStep(0, 1, (after - 0.9f) / 1f) : 0f;
            focus = Vector3.Lerp(focus, meet, turn);
            Head(eye, focus, 5f, 0, 0, Mathf.Lerp(Mathf.Lerp(46f, 36f, follow), SettledView, turn));
        }

        // 차기 전 골라인에서 좌우로 움직이는 폭. 골키퍼마다 다르다.
        static float LineShuffle(PlayerFigure keeper, float t) { return Mathf.Sin(t * 1.7f) * (0.15f + 0.5f * keeper.Nerve); }

        // 골라인 위의 골키퍼를 움직이고 그에 맞는 공의 자리를 돌려준다.
        Vector3 PosePenaltyKeeper(float t, float kick, bool scored, Vector3 spot, Vector3 target)
        {
            var figure = goalkeepers[1];
            var at = new Vector3(0, 0, OpenPlaySim.GoalZ - 0.1f);
            // 골키퍼는 -z를 보므로 자기 오른쪽(side 1)이 -x다.
            float side = (scored ? -1f : 1f) * mirror;
            var move = new Vector3(-side * (scored ? 1.1f : 0.45f), 0, 0);
            var back = Vector3.back;

            figure.Reset();
            float dive = Mathf.Clamp01((kick - PenaltyStrike) / (PenaltyResolveTime - PenaltyStrike));
            float drop = Mathf.SmoothStep(0, 1, (kick - PenaltyResolveTime - 0.1f) / 0.4f);
            if (dive <= 0)
            {
                // 차기 전에는 골라인에서 좌우로 조금씩 움직이며 키커를 흔든다.
                figure.Place(at + new Vector3(LineShuffle(figure, t), 0, 0), back);
                figure.Set(t);
            }
            else
            {
                // 막은 뒤에는 한쪽 무릎을 짚고 일어나 기뻐한다. 먹힌 뒤에는 한동안 누워 땅을 치다가 일어나 낙담한다.
                float lying = kick - PenaltyResolveTime - 0.5f;
                float up = scored ? Mathf.Clamp01((lying - 1.4f) / 1.5f) : Mathf.Clamp01((kick - PenaltySavedTime + 1.1f) / 1.1f);
                var shuffled = at + new Vector3(LineShuffle(figure, t) * (1f - Mathf.Clamp01(dive * 8f)), 0, 0);
                figure.Place(shuffled + move * dive + Vector3.down * (0.4f * drop * (1f - Mathf.Clamp01(up * 2f))), back);
                figure.Dive(dive, side);
                if (scored && lying > 0) figure.Pound(lying, side, Mathf.Clamp01(lying / 0.3f) * (1f - Mathf.Clamp01((lying - 1.1f) / 0.3f)));
                if (up > 0) figure.KneelUp(up);
                if (up >= 1f)
                {
                    if (scored) figure.Dejected(t, Mathf.Clamp01((lying - 2.9f) / 0.6f));
                    else figure.Celebrate(t, Mathf.Clamp01((kick - PenaltySavedTime) / 0.5f));
                }
            }

            float flight = Mathf.Clamp01((kick - PenaltyStrike) / (PenaltyResolveTime - PenaltyStrike));
            var ballAt = Vector3.Lerp(spot, target, flight);
            ballAt.y += 0.8f * flight * (1f - flight);
            float after = kick - PenaltyResolveTime;
            if (after <= 0) return ballAt;
            if (scored)
            {
                ballAt.y = Mathf.Lerp(target.y, 0.12f, Mathf.SmoothStep(0, 1, after / 0.6f));
                return ballAt;
            }
            // 쳐 낸 공은 골대 옆으로 튀어 나간다.
            float away = Mathf.Clamp01(after / 1f);
            var loose = Vector3.Lerp(target, new Vector3(-8f * mirror, 0.12f, OpenPlaySim.GoalZ - 3f), away);
            loose.y += 1.6f * away * (1f - away);
            return loose;
        }
    }
}
