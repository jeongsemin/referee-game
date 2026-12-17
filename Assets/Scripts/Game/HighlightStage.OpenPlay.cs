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
        int duelVariation, zoomA = -1, zoomB = -1;
        float duelZoom;
        /// <summary>몸싸움 판정 때 두 선수 쪽으로 시선과 화각을 모은다(0이면 평소). </summary>
        public void SetDuelZoom(float zoom, int a, int b)
        {
            duelZoom = zoom;
            zoomA = a;
            zoomB = b;
        }

        /// <summary>구간마다 다른 몸싸움이 나오게 하는 수. 일반 진행을 그리기 전에 정한다.</summary>
        public void SetDuelVariation(int value)
        {
            duelVariation = value;
            if (openPlay != null) openPlay.Variation = value;
        }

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
            returning = false;
            var start = new float[OpenPlaySim.Count, 2];
            for (int i = 0; i < OpenPlaySim.Count; i++)
            {
                var spot = KickoffSpot(i);
                start[i, 0] = spot.x;
                start[i, 1] = spot.z;
            }
            openPlay = new OpenPlaySim(Tactic.Of(Side.Attack), Tactic.Of(Side.Defence), start, Kicker, KickoffEyeX, KickoffEyeZ) { Variation = duelVariation };
            lookFromCentre = true;
            ApplyAbsences();
        }

        bool lookFromCentre;   // 킥오프에서 시작한 진행만 처음에 중앙을 본다

        // 킥오프를 기다리던 심판의 시점. 휘슬 뒤 일반 진행의 시점으로 서서히 옮긴다.
        const float KickoffTurn = 1.2f;
        bool leavingKickoff;
        Vector3 kickoffCameraAt;
        Quaternion kickoffCameraTurn;
        float kickoffView;

        /// <summary>킥오프 휘슬을 불 때 부른다. 일반 진행의 시각은 0부터여야 한다.</summary>
        public void BeginKickoffPlay()
        {
            BeginKeeperReturn();
            leavingKickoff = true;
            kickoffCameraAt = camera.transform.position;
            kickoffCameraTurn = camera.transform.rotation;
            kickoffView = camera.fieldOfView;
        }

        /// <summary>뛰어 돌아가기에 먼 거리. 이보다 멀면 전력 질주보다 훨씬 빨라지므로 화면을 전환한다.</summary>
        public const float FarReturn = 3.5f * TransitionSpeed;

        /// <summary>지금 보이는 자리에서 일반 진행의 자리까지, 가장 멀리 가야 하는 선수의 거리.</summary>
        public float ReturnDistance(float t)
        {
            if (openPlay == null || openPlayers == null) return float.MaxValue;
            var frame = openPlay.At(t);
            float far = 0;
            for (int i = 0; i < openPlayers.Length; i++)
            {
                var root = openPlayers[i].Root;
                if (!root.gameObject.activeInHierarchy || IsSentOff(openPlayers[i])) continue;
                far = Mathf.Max(far, Flat(root.localPosition, new Vector3(frame.Players[i].X, 0, frame.Players[i].Z)));
            }
            return far;
        }

        /// <summary>화면이 어두운 사이에 자리를 바꿀 때, 선수·골키퍼·시점이 옮겨 가는 모습을 생략한다.</summary>
        public void SkipReturn()
        {
            returning = false;
            keepersReturning = false;
            leavingKickoff = false;
        }

        /// <summary>일반 진행 시각 (from, to] 사이에 휘슬을 불 수 있게 된 몸싸움이 있는가.</summary>
        public bool DuelBetween(float from, float to, out DuelEvent found) 
        {
            found = new DuelEvent();
            if (openPlay != null) openPlay.Variation = duelVariation;
            return openPlay != null && openPlay.DuelBetween(from, to, out found);
        }

        public void PoseOpenPlay(float t)
        {
            if (openPlay == null) StartOpenPlay();
            var frame = openPlay.At(t);
            OpenFrame = frame;
            ShowCentreMarks();
            var ballAt = new Vector3(frame.BallX, 0.12f + frame.BallLift, frame.BallZ);
            ball.localPosition = ballAt;

            // 판정 장면에서 돌아온 직후에는 장면의 자리에서 일반 진행의 자리로 뛰어 돌아온다.
            if (returning && returnStart < 0)
            {
                returnStart = t;
                float far = 0;
                returnRise = 0;
                for (int i = 0; i < openPlayers.Length; i++)
                {
                    if (!fromSpots[i].Has) continue;
                    far = Mathf.Max(far, Flat(fromSpots[i].At, new Vector3(frame.Players[i].X, 0, frame.Players[i].Z)));
                    returnRise = Mathf.Max(returnRise, fromSpots[i].Rise);
                }
                returnSeconds = Mathf.Clamp(far / TransitionSpeed, 1.2f, 3.5f);
            }
            if (returning && t - returnStart >= returnSeconds + returnRise) returning = false;
            float back = returning ? ReturnEase(t) : 1f;

            for (int i = 0; i < openPlayers.Length; i++)
            {
                var figure = openPlayers[i];
                var state = frame.Players[i];
                var at = new Vector3(state.X, 0, state.Z);
                float speed = state.Speed;
                figure.Reset();
                if (returning && fromSpots[i].Has)
                {
                    float rise = fromSpots[i].Rise;
                    if (t - returnStart < rise)
                    {
                        PoseRising(figure, fromSpots[i], t - returnStart);
                        continue;
                    }
                    // 기억한 자리와 지금 자리를 섞은 위치를 쓰고, 속도는 0.1초 전과의 차이로 구한다.
                    float own = ReturnEase(t, rise);
                    var now = ReturnAt(i, t, own);
                    float before = Mathf.Max(returnStart + rise, t - 0.1f);
                    var velocity = t - before > 0.02f ? (now - ReturnAt(i, before, ReturnEase(before, rise))) / (t - before) : Vector3.zero;
                    float pace = velocity.magnitude;
                    if (pace > 0.6f)
                    {
                        figure.PlaceSmooth(now, velocity, Time.deltaTime);
                        float stride = Mathf.Lerp(Flat(now, fromSpots[i].At), state.Stride, own);
                        figure.Run(stride * OpenPlaySim.Effort(pace), pace);
                    }
                    else
                    {
                        figure.Place(now, ballAt - now);
                        figure.Idle(t, figure.RestStance, 1f);
                    }
                    // 서 있던 방향에서 달리는 방향으로 서서히 돌아선다.
                    figure.Root.localRotation = Quaternion.Slerp(fromSpots[i].Facing, figure.Root.localRotation, Mathf.SmoothStep(0, 1, (t - returnStart - rise) / 0.5f));
                    continue;
                }
                if (state.DuelKind == DuelKind.Slide)
                {
                    // 미끄러지는 동안은 달리던 방향을 유지한다.
                    figure.PlaceSmooth(at, speed > 0.6f ? new Vector3(state.VelocityX, 0, state.VelocityZ) : Vector3.zero, Time.deltaTime);
                    // 달리던 자세에서 몸을 던지는 자세로 이어서 바뀐다.
                    const float Entry = 0.12f;
                    if (state.Duel < Entry && speed > 0.6f)
                    {
                        figure.Run(state.Stride * OpenPlaySim.Effort(speed), speed);
                        figure.Remember();
                        figure.Slide(state.Duel);
                        figure.BlendFromRemembered(Mathf.SmoothStep(0, 1, state.Duel / Entry));
                    }
                    else figure.Slide(state.Duel);
                    continue;
                }
                if (state.DuelKind == DuelKind.Fall)
                {
                    // 파울로 넘어진 선수: 달리던 자세에서 앞으로 쓰러지고, 뒹굴다가 일어난다.
                    figure.PlaceSmooth(at, speed > 0.6f ? new Vector3(state.VelocityX, 0, state.VelocityZ) : Vector3.zero, Time.deltaTime);
                    // 쓰러지는 데 0.4초, 일어나는 데 1초. 심하게 넘어질수록 그 사이에 오래 누워 있다.
                    float seconds = OpenPlaySim.FallSeconds(state.Severity);
                    float fallPart = 0.4f / seconds, upStart = 1f - 1f / seconds, entry = 0.2f / seconds;
                    float p = state.Duel;
                    bool flail = state.Severity >= 1;
                    // 달리던 자세를 먼저 잡아 두고, 넘어지는 자세로 이어서 바뀐다.
                    figure.Gait(state.Stride * OpenPlaySim.Effort(speed), speed, t, figure.RestStance, Mathf.Clamp01((0.6f - speed) / 0.4f));
                    figure.Remember();
                    if (p < fallPart) figure.Fall(Mathf.SmoothStep(0, 1, p / fallPart), flail);
                    else if (p < upStart)
                    {
                        // 일어나지 못할 만큼 아프면 다리를 잡고 뒹군다.
                        if (state.Severity >= 2) figure.Writhe((p - fallPart) * seconds);
                        else figure.Fall(1f, flail);
                    }
                    else figure.GetUp((p - upStart) / (1f - upStart), 1f, false);
                    if (p < entry) figure.BlendFromRemembered(Mathf.SmoothStep(0, 1, p / entry));
                    continue;
                }
                figure.PlaceSmooth(at, speed > 0.6f ? new Vector3(state.VelocityX, 0, state.VelocityZ) : ballAt - at, Time.deltaTime);
                // 경기 중에는 몸 풀기 없이, 멈춘 정도에 따라 쉬는 자세만 섞는다.
                figure.Gait(state.Stride * OpenPlaySim.Effort(speed), speed, t, figure.RestStance, Mathf.Clamp01((0.6f - speed) / 0.4f));
                if (state.Kick > 0) figure.Kick(state.Kick, state.Power, true);
                if (state.Receive > 0) figure.Receive(state.Receive, state.Power);
                if (state.Header > 0) figure.Header(state.Header);
                if (state.DuelKind == DuelKind.Shoulder) figure.Shoulder(state.Duel, state.DuelSide);
                else if (state.DuelKind == DuelKind.Stumble) figure.Stumble(state.Duel, state.DuelSide);
                // 공을 보고, 빠르게 달릴 때는 가는 쪽도 본다.
                var gaze = ballAt;
                if (speed > 4.5f && i != frame.Holder)
                    gaze = Vector3.Lerp(ballAt, at + new Vector3(state.VelocityX, 0, state.VelocityZ).normalized * 8f + Vector3.up * 1.4f, 0.55f);
                figure.Look(gaze, 0.85f, Time.deltaTime);
            }

            PoseKeepers(t, ballAt);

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
            if (lookFromCentre) follow = Vector3.Lerp(Vector3.zero, follow, Mathf.SmoothStep(0, 1, t / 3f));
            var eye = new Vector3(frame.RefereeX, 1.9f, frame.RefereeZ);
            float refereeSpeed = t > 0.2f ? (frame.RefereeStride - openPlay.At(t - 0.2f).RefereeStride) / 0.2f : 0;
            if (duelZoom > 0f && zoomA >= 0)
            {
                var one = frame.Players[zoomA];
                var other = frame.Players[zoomB];
                follow = Vector3.Lerp(follow, new Vector3((one.X + other.X) * 0.5f, 0.5f, (one.Z + other.Z) * 0.5f), duelZoom);
            }
            Head(eye, follow, 9f, frame.RefereeStride, refereeSpeed, SettledView);
            if (duelZoom > 0f) camera.fieldOfView = Mathf.Lerp(camera.fieldOfView, 17f, duelZoom);

            if (leavingKickoff)
            {
                float ease = Mathf.SmoothStep(0, 1, t / KickoffTurn);
                var view = camera.transform;
                view.position = Vector3.Lerp(kickoffCameraAt, view.position, ease);
                view.rotation = Quaternion.Slerp(kickoffCameraTurn, view.rotation, ease);
                camera.fieldOfView = Mathf.Lerp(kickoffView, camera.fieldOfView, ease);
                if (t >= KickoffTurn) leavingKickoff = false;
            }

            if (returning)
            {
                var blended = Vector3.Lerp(fromBall, ballAt, back);
                blended.y = Mathf.Max(0.12f, blended.y);
                ball.localPosition = blended;
                BlendCamera(back);
            }
        }
    }
}
