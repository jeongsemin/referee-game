using RefereeGame.Core;
using UnityEngine;

namespace RefereeGame.Game
{
    /// <summary>
    /// 부상과 교체. 경기가 멈추고 한 선수가 쓰러지면 의료진이 달려와 치료한 뒤 부축해 내보낸다.
    /// 화면이 잠깐 어두워진 사이에 교체 선수가 그 자리에 들어와 서 있다.
    /// 모든 모습은 시간만으로 정해져서, 어느 시각을 물어도 같은 장면이 나온다.
    /// </summary>
    public sealed partial class HighlightStage
    {
        // blueExtras[k]가 일반 진행에서 맡는 자리 (HighlightStage.OpenPlay.cs의 순서)
        static readonly int[] BlueExtraSlots = { 18, 13, 14, 16, 17, 19 };
        static readonly Color SubRed = new Color(0.85f, 0.12f, 0.12f), SubBlue = new Color(0.12f, 0.28f, 0.85f);

        const float InjuryStop = 1f, FallStart = 0.5f, FallLength = 0.7f, MedicStart = 1.4f, TreatLength = 4.5f,
            UpLength = 1.6f, LimpLength = 5f, LimpSpeed = 1.8f, FadePause = 1f, SubRun = 1.6f, SubHold = 1.5f;

        PlayerFigure[] medics;
        PlayerFigure substitute, injured;
        PlayFrame injuryFrame;
        Side injuredTeam;
        int injuredExtra, injuredSlot;
        // 부상마다 달라지는 연출. 선수 자리·번호·시각으로 정해져 같은 부상은 늘 같다.
        // injuryStyle: 0 앞으로 엎어져 무릎, 1 뒤로 넘어져 발목, 2 옆으로 넘어져 허벅지 뒤. medicStyle: 의료진 역할 조합.
        int injuryStyle, medicStyle;
        float injurySide = 1f;
        Vector3 injuredAt, refereeFrom, refereeTo;
        float arriveAt, upAt, walkAt, refereeMove, medicRun, injuryAt;

        /// <summary>걷는 모습이 끝나고 화면이 어두워지기 시작하는 시각. 그 사이에 교체가 이루어진다.</summary>
        public float InjuryCutAt { get { return walkAt + LimpLength; } }

        /// <summary>어두워진 뒤 시간이 이어지는 곳. 교체 선수가 들어오는 모습부터 보인다.</summary>
        public float InjuryAfterCut { get { return InjuryCutAt + FadePause; } }

        /// <summary>교체 선수가 자리를 잡고 재개 휘슬을 불 수 있는 시각.</summary>
        public float InjurySeconds { get { return InjuryAfterCut + SubRun + SubHold; } }

        /// <summary>치료하는 구간(의료진이 닿은 뒤)과 부축해 걷는 구간의 시작. 안내문에 쓴다.</summary>
        public float InjuryTreatAt { get { return arriveAt; } }
        public float InjuryLimpAt { get { return walkAt; } }

        /// <summary>
        /// 일반 진행이 멈춘 자리에서 부상 장면을 시작한다. team의 slot번 여분 선수가 쓰러지고 number번 선수가 교체로 들어온다.
        /// </summary>
        /// <summary>쓰러진 선수의 등번호. 부상 장면이 아니면 0.</summary>
        public int InjuredNumber { get { return injured == null ? 0 : injured.Number; } }

        public void BeginInjury(Side team, int slot, int number, float openTime)
        {
            injuryFrame = openPlay.At(openTime);
            injuryAt = openTime;
            injuredTeam = team;
            injuredExtra = slot;
            var extras = team == Side.Attack ? redExtras : blueExtras;
            injuredSlot = team == Side.Attack ? slot : BlueExtraSlots[slot];
            injured = extras[slot];
            injured.Root.gameObject.SetActive(true);
            int hash = injuredSlot * 31 + number * 7 + Mathf.FloorToInt(openTime * 10f) + (team == Side.Attack ? 0 : 5);
            hash = Mathf.Abs(hash);
            injuryStyle = hash % 3;
            injurySide = hash / 3 % 2 == 0 ? 1f : -1f;
            medicStyle = hash / 7 % 3;
            var state = injuryFrame.Players[injuredSlot];
            // 달리던 채 쓰러지므로 멈추는 자리에서 넘어진다.
            injuredAt = StopAt(state, InjuryStop);

            if (medics == null)
            {
                var vest = new Color(0.15f, 0.75f, 0.85f);
                medics = new[] { new PlayerFigure(root, vest, Color.white, 90), new PlayerFigure(root, vest, Color.white, 91) };
            }
            foreach (var medic in medics) medic.Root.gameObject.SetActive(false);
            substitute = new PlayerFigure(root, team == Side.Attack ? SubRed : SubBlue, team == Side.Attack ? Color.white : Color.black, number);
            substitute.Root.gameObject.SetActive(false);

            // 의료진은 심판과 같은 쪽의 반대편 터치라인(+x)에서 달려온다.
            float distance = Mathf.Abs(MedicEntry(0).x - injuredAt.x);
            medicRun = Mathf.Clamp(distance / 6.5f, 2f, 6.5f);
            arriveAt = MedicStart + medicRun;
            upAt = arriveAt + TreatLength;
            walkAt = upAt + UpLength;

            // 심판은 쓰러진 선수에게서 7m 떨어진 곳까지 다가간다.
            refereeFrom = new Vector3(injuryFrame.RefereeX, 0, injuryFrame.RefereeZ);
            var away = refereeFrom - injuredAt;
            away.y = 0;
            float far = away.magnitude;
            refereeTo = far > 7f ? injuredAt + away / far * 7f : refereeFrom;
            refereeMove = Mathf.Clamp(Mathf.Abs(far - 7f) / 5.5f, 0.6f, 5f);
        }

        // 속도 v로 달리다 time초에 걸쳐 일정하게 멈출 때 멈추는 자리
        static Vector3 StopAt(PlayerState state, float time)
        {
            return new Vector3(state.X + state.VelocityX * time * 0.5f, 0, state.Z + state.VelocityZ * time * 0.5f);
        }

        Vector3 MedicEntry(int which)
        {
            return new Vector3(TouchX - 0.5f, 0, Mathf.Clamp(injuredAt.z + (which == 0 ? -1.4f : 1.4f), -OpenPlaySim.MaxZ, OpenPlaySim.MaxZ));
        }

        // 쓰러진 선수 곁에 무릎 꿇는 자리. 선수는 z축 방향으로 눕는다.
        Vector3 MedicSpot(int which) { return injuredAt + new Vector3(which == 0 ? 0.95f : -0.95f, 0, 0); }

        // 옆으로 넘어지면 머리가 옆(z축)으로 놓이도록 몸을 x축 방향으로 돌려 세우고, 나머지는 z축 방향으로 눕는다.
        Vector3 LyingFacing
        {
            get
            {
                if (injuryStyle == 2) return new Vector3(1f, 0, 0);
                return new Vector3(0, 0, injuredTeam == Side.Attack ? 1f : -1f);
            }
        }

        /// <summary>
        /// 교체를 마치고 일반 진행으로 돌아가기 전에 자리를 정리한다. 교체 선수가 그 자리를 이어받고 쓰러진 선수는 빠진다.
        /// 이 뒤에 ShowField를 불러 일반 진행으로 돌아간다.
        /// </summary>
        public void EndInjury()
        {
            if (injured == null) return;
            var extras = injuredTeam == Side.Attack ? redExtras : blueExtras;
            extras[injuredExtra] = substitute;
            openPlayers[injuredSlot] = substitute;
            injured.Root.gameObject.SetActive(false);
            foreach (var medic in medics) medic.Root.gameObject.SetActive(false);
            substitute.Root.gameObject.SetActive(true);
            injured = null;
        }

        /// <summary>부상 장면의 t초. t가 InjuryCutAt를 넘으면 걷는 모습은 거기서 멈춰 있고, InjuryAfterCut부터 교체 뒤의 모습이다.</summary>
        public void PoseInjury(float t)
        {
            var frame = injuryFrame;
            ShowCentreMarks();
            var ballAt = new Vector3(frame.BallX, 0.12f, frame.BallZ);
            ball.localPosition = ballAt;
            bool replaced = t >= InjuryAfterCut;
            float live = Mathf.Min(t, InjuryCutAt);

            var toRef = refereeFrom - injuredAt;
            float refAngle = Mathf.Atan2(toRef.x, toRef.z) * Mathf.Rad2Deg;

            for (int i = 0; i < openPlayers.Length; i++)
            {
                var figure = openPlayers[i];
                figure.Reset();
                if (figure == injured)
                {
                    if (replaced) figure.Root.gameObject.SetActive(false);
                    else PoseInjured(figure, frame.Players[i], live);
                    continue;
                }
                PoseBystander(figure, i, frame.Players[i], t, refAngle);
            }

            PoseMedics(live, replaced);
            PoseSubstitute(t, ballAt);
            PoseKeepersStopped(t, ballAt);

            // 심판은 쓰러진 선수 쪽으로 다가가 서서 지켜본다.
            float k = Mathf.SmoothStep(0, 1, (t - 0.8f) / refereeMove);
            var eye = Vector3.Lerp(refereeFrom, refereeTo, k);
            eye.y = 1.9f;
            float travelled = frame.RefereeStride + Flat(refereeFrom, refereeTo) * k;
            float walking = k > 0f && k < 1f ? Flat(refereeFrom, refereeTo) / refereeMove * 6f * k * (1f - k) : 0f;
            var focus = Vector3.Lerp(ballAt, injuredAt, Mathf.SmoothStep(0, 1, (t - 0.3f) / 1.2f));
            if (Flat(focus, eye) < 0.5f) focus = eye + Vector3.forward;
            Head(eye, focus, 9f, travelled, walking, SettledView);
        }

        // 골키퍼는 멈춘 자리에서 준비 자세를 풀고 허리에 손을 얹는다.
        void PoseKeepersStopped(float t, Vector3 ballAt)
        {
            ShowKeepers();
            float relax = Mathf.SmoothStep(0, 1, (t - 0.3f) / 1.2f);
            for (int i = 0; i < goalkeepers.Length; i++)
            {
                float x, z;
                openPlay.Keeper(i == 0 ? Side.Attack : Side.Defence, injuryAt, out x, out z);
                var at = new Vector3(x, 0, z);
                var keeperFigure = goalkeepers[i];
                keeperFigure.Reset();
                keeperFigure.PlaceSmooth(at, ballAt - at, Time.deltaTime);
                if (Mathf.Abs(ballAt.z - z) < 20f) keeperFigure.Set(injuryAt + t);
                else keeperFigure.Idle(t, Stance.Relaxed, 1f);
                keeperFigure.Remember();
                keeperFigure.Idle(t, Stance.HandsOnHips, 1f);
                keeperFigure.BlendFromRemembered(relax);
            }
        }

        // 쓰러지는 선수: 멈춘 뒤 넘어져 괴로워하고, 부축받아 일어나 다친 다리를 끌며 터치라인으로 걷는다.
        void PoseInjured(PlayerFigure figure, PlayerState state, float t)
        {
            var heading = Vector3.right;
            if (t < FallStart)
            {
                PoseStopping(figure, state, t);
                return;
            }
            if (t < walkAt)
            {
                figure.PlaceSmooth(injuredAt, LyingFacing, Time.deltaTime);
                float lying = t - FallStart - FallLength;
                if (t < upAt)
                {
                    if (lying < 0f) figure.InjuryFall(injuryStyle, Mathf.SmoothStep(0, 1, (t - FallStart) / FallLength), injurySide);
                    else figure.InjuryLie(injuryStyle, lying, injurySide);
                }
                else figure.InjuryGetUp(injuryStyle, (t - upAt) / UpLength, injurySide);
                return;
            }
            // 부축받아 걷는다.
            float along = LimpSpeed * (t - walkAt);
            figure.PlaceSmooth(injuredAt + heading * along, heading, Time.deltaTime);
            figure.Run(along * OpenPlaySim.Effort(LimpSpeed), LimpSpeed);
            figure.Limp(t, 1f);
        }

        // 일반 진행 중이던 속도에서 InjuryStop초에 걸쳐 멈춘다.
        void PoseStopping(PlayerFigure figure, PlayerState state, float t)
        {
            var v = new Vector3(state.VelocityX, 0, state.VelocityZ);
            float k = Mathf.Clamp01(t / InjuryStop);
            var at = new Vector3(state.X, 0, state.Z) + v * (InjuryStop * (k - k * k * 0.5f));
            float speed = v.magnitude * (1f - k);
            figure.PlaceSmooth(at, speed > 0.25f || v.sqrMagnitude < 0.01f ? v : injuredAt - at, Time.deltaTime);
            figure.Gait((state.Stride + Flat(new Vector3(state.X, 0, state.Z), at)) * OpenPlaySim.Effort(speed), speed, t, figure.RestStance, 1f);
        }

        // 나머지 선수: 멈춰 서서 쓰러진 선수 둘레로 천천히 모여들고, 허리에 손을 얹고 지켜본다.
        void PoseBystander(PlayerFigure figure, int i, PlayerState state, float t, float refAngle)
        {
            var from = new Vector3(state.X, 0, state.Z);
            var v = new Vector3(state.VelocityX, 0, state.VelocityZ);
            if (t < InjuryStop)
            {
                PoseStopping(figure, state, t);
                return;
            }
            var stopped = StopAt(state, InjuryStop);
            // 심판이 서는 쪽은 비워 두고 둘레에 흩어진다.
            float angle = refAngle + 40f + Mathf.Repeat(i * 0.618f, 1f) * 280f;
            float radius = 5f + i % 4 * 1.6f;
            var target = injuredAt + new Vector3(Mathf.Sin(angle * Mathf.Deg2Rad), 0, Mathf.Cos(angle * Mathf.Deg2Rad)) * radius;
            target.x = Mathf.Clamp(target.x, -26f, 26f);
            target.z = Mathf.Clamp(target.z, -OpenPlaySim.MaxZ, OpenPlaySim.MaxZ);
            float speed = 1.7f + i % 3 * 0.35f;
            float distance = Flat(stopped, target);
            float start = InjuryStop + 0.15f * (i % 7);
            float k = distance > 0.01f ? Mathf.Clamp01((t - start) * speed / distance) : 1f;
            var at = Vector3.Lerp(stopped, target, k);
            if (k < 1f)
            {
                figure.PlaceSmooth(at, target - stopped, Time.deltaTime);
                figure.Run((state.Stride + Flat(from, stopped) + distance * k) * OpenPlaySim.Effort(speed), speed);
            }
            else
            {
                figure.PlaceSmooth(at, injuredAt - at, Time.deltaTime);
                var stance = i % 3 == 0 ? Stance.HandsOnHips : i % 3 == 1 ? Stance.Relaxed : Stance.HandsBack;
                figure.Idle(t, stance, Mathf.Clamp01((t - start - distance / speed) / 0.6f));
            }
            figure.Look(injuredAt + Vector3.up * 0.3f, 0.85f, Time.deltaTime);
        }

        // 치료하는 동안 의료진의 역할. 0 무릎 꿇고 살핌, 1 서서 스프레이, 2 서서 벤치를 부름.
        int MedicRole(int m)
        {
            if (medicStyle == 1) return m == 0 ? 0 : 1;
            if (medicStyle == 2) return m == 0 ? 2 : 0;
            return 0;
        }

        void PoseMedics(float t, bool gone)
        {
            for (int m = 0; m < medics.Length; m++)
            {
                var medic = medics[m];
                bool visible = !gone && t >= MedicStart;
                medic.Root.gameObject.SetActive(visible);
                if (!visible) continue;
                medic.Reset();
                var entry = MedicEntry(m);
                var spot = MedicSpot(m);
                if (t < arriveAt)
                {
                    // 터치라인에서 곧장 달려온다. 도착이 가까울수록 속도를 줄인다.
                    float k = Mathf.Clamp01((t - MedicStart) / medicRun);
                    float speed = Flat(entry, spot) / medicRun;
                    medic.Place(Vector3.Lerp(entry, spot, k), spot - entry);
                    medic.Run(Flat(entry, spot) * k * OpenPlaySim.Effort(speed), speed);
                }
                else if (t < upAt)
                {
                    int role = MedicRole(m);
                    if (role == 2)
                    {
                        // 선 채 터치라인 쪽 벤치에 손을 흔든다.
                        medic.Place(spot, Vector3.right + Vector3.forward * 0.3f);
                        medic.Beckon(t + m);
                    }
                    else if (role == 1)
                    {
                        medic.Place(spot, injuredAt - spot);
                        medic.Spray(t + m);
                    }
                    else
                    {
                        medic.Place(spot, injuredAt - spot);
                        medic.Treat(t + m * 1.3f);
                        // 도착하자마자 무릎을 꿇는다.
                        float kneel = Mathf.SmoothStep(0, 1, (t - arriveAt) / 0.5f);
                        if (kneel < 1f) medic.KneelUp(0.55f * kneel);
                    }
                }
                else if (t < walkAt)
                {
                    // 쓰러진 선수를 일으켜 세우며 함께 일어선다. 서 있던 의료진은 그대로 곁에 선다.
                    medic.Place(spot, injuredAt - spot);
                    if (MedicRole(m) == 0) medic.KneelUp(Mathf.Lerp(0.55f, 1f, (t - upAt) / UpLength));
                    else medic.Idle(t, Stance.Relaxed, 1f);
                }
                else
                {
                    // 한 명은 곁에서 부축하고 한 명은 뒤따른다.
                    float along = LimpSpeed * (t - walkAt);
                    var beside = injuredAt + Vector3.right * along + (m == 0 ? new Vector3(0, 0, -0.7f) : new Vector3(-1.8f, 0, 0.5f));
                    medic.Place(beside, Vector3.right);
                    medic.Run(along * OpenPlaySim.Effort(LimpSpeed), LimpSpeed);
                }
            }
        }

        // 교체 선수: 어두워졌다 밝아진 뒤 터치라인 쪽에서 뛰어 들어와 쓰러졌던 선수의 자리에 선다.
        void PoseSubstitute(float t, Vector3 ballAt)
        {
            float after = t - InjuryAfterCut;
            substitute.Root.gameObject.SetActive(after >= 0f);
            if (after < 0f) return;
            substitute.Reset();
            var entry = injuredAt + Vector3.right * 7f;
            float k = Mathf.Clamp01(after / SubRun);
            var at = Vector3.Lerp(entry, injuredAt, Mathf.SmoothStep(0, 1, k));
            float speed = 7f / SubRun * 6f * k * (1f - k);
            if (k < 1f && speed > 0.6f)
            {
                substitute.Place(at, injuredAt - entry);
                substitute.Run(7f * k * OpenPlaySim.Effort(speed), speed);
            }
            else
            {
                substitute.Place(at, ballAt - at);
                substitute.Idle(t, Stance.HandsOnHips, Mathf.Clamp01((after - SubRun) / 0.6f));
            }
        }
    }
}
