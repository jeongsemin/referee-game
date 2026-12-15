using RefereeGame.Core;
using UnityEngine;

namespace RefereeGame.Game
{
    /// <summary>
    /// 아웃 판정 뒤의 재개: 스로인, 코너킥, 골킥. 심판이 선언한 대로(틀렸어도) 보여 준다.
    /// 공에 관여하는 몇 명만 자리를 잡고, 나머지는 일반 진행의 자리에서 천천히 따라간다.
    /// 끝나면 BeginReturn으로 일반 진행에 이어진다.
    /// </summary>
    public sealed partial class HighlightStage
    {
        public const float TouchX = 30f;
        const float RestartSet = 1f, RestartAct = 1.6f;

        // 관여하는 선수의 자리 번호(팀 안). 퇴장자가 비우는 자리는 쓰지 않는다. 첫 번째가 던지거나 차는 선수다.
        static readonly int[] HomeKeys = { 9, 8, 6, 7, 2 }, AwayKeys = { 8, 5, 3, 4, 2 };

        Restart restartCall;
        Side restartTeam;
        float restartEnd, restartSide, restartAlong;   // 골라인 방향(±1), 왼·오른쪽(±1), 스로인 위치(z)
        float restartFrom;                              // 일반 진행의 시각

        Vector3 freeKickSpot;
        public float RestartSeconds { get; private set; }

        /// <summary>
        /// 파울 뒤 프리킥. 쓰러진 선수가 있던 자리에서 상대 팀이 9.15m 이상 물러나 벽을 세우고, 파울을 당한 팀이 앞으로 찬다.
        /// </summary>
        public void LoadFreeKick(Side fouled, int loser, float openTime)
        {
            LoadOpenPlay();
            ShowCentreMarks();
            if (openPlay == null) StartOpenPlay();
            restartCall = Restart.FreeKick;
            restartTeam = fouled;
            restartFrom = openTime;
            var at = openPlay.At(openTime).Players[loser];
            freeKickSpot = new Vector3(Mathf.Clamp(at.X, OpenPlaySim.MinX + 2f, OpenPlaySim.MaxX - 2f), 0, Mathf.Clamp(at.Z, -OpenPlaySim.MaxZ + 2f, OpenPlaySim.MaxZ - 2f));
            RestartSeconds = RestartAct + Flight + 1.5f;
        }

        public void LoadRestart(Restart call, OutOfPlay situation, float openTime)
        {
            LoadOpenPlay();
            ShowCentreMarks();
            if (openPlay == null) StartOpenPlay();
            restartCall = call;
            restartTeam = situation.TeamFor(call);
            restartFrom = openTime;
            // 홍룡은 -z 골을, 청해는 +z 골을 지킨다.
            restartEnd = situation.Defending == Side.Attack ? -1f : 1f;
            // 골라인 아웃은 아웃 장면에서 공이 나간 골대의 왼쪽·오른쪽에서 재개한다.
            restartSide = situation.GoalLine ? -restartEnd * outFlip : situation.Kicker == Side.Attack ? 1f : -1f;
            restartAlong = Mathf.Clamp(openPlay.At(openTime).BallZ, -20f, 20f);
            // 던지거나 찬 선수가 경기장 안으로 뛰어 들어올 시간이 필요하다 (골킥은 골키퍼라 그대로 선다).
            RestartSeconds = RestartAct + Flight + (call == Restart.GoalKick ? 1f : 1.5f);
        }

        /// <summary>
        /// 재개가 끝난 자리에서 일반 진행을 이어 간다. 선수들이 서 있는 자리와 공을 받는 선수가 새 진행의 출발이 되므로,
        /// 장면이 끝난 뒤 공과 선수가 원래 위치로 되돌아가지 않는다. 부른 쪽은 일반 진행의 시계를 0으로 돌려야 한다.
        /// </summary>
        public void ContinueAfterRestart()
        {
            var start = new float[OpenPlaySim.Count, 2];
            for (int i = 0; i < OpenPlaySim.Count; i++)
            {
                var at = openPlayers[i].Root.localPosition;
                // 일반 진행의 구역 밖이어도 서 있는 자리 그대로 시작한다.
                start[i, 0] = at.x;
                start[i, 1] = at.z;
            }
            // 스로인과 골킥은 재개한 팀이, 코너킥은 걷어 낸 수비 쪽이 공을 받는다.
            var receiving = restartCall == Restart.Corner ? (restartTeam == Side.Attack ? Side.Defence : Side.Attack) : restartTeam;
            int first = receiving == Side.Attack ? 0 : Size, holder = -1;
            float nearest = float.MaxValue;
            for (int i = first; i < first + Size; i++)
            {
                if (IsSentOff(openPlayers[i])) continue;
                float away = Flat(openPlayers[i].Root.localPosition, ball.localPosition);
                if (away < nearest) { nearest = away; holder = i; }
            }
            if (holder < 0) holder = first;
            // 심판도 재개를 지켜본 자리에서 뛰기 시작한다. 그러지 않으면 시점이 한순간에 중앙 쪽으로 쓸려 간다.
            var seen = camera.transform.position;
            openPlay = new OpenPlaySim(Tactic.Of(Side.Attack), Tactic.Of(Side.Defence), start, holder, seen.x, seen.z) { Variation = duelVariation };
            lookFromCentre = false;
            ApplyAbsences();
        }

        // 던지거나 찬 공이 날아가는 시간
        float Flight { get { return restartCall == Restart.FreeKick ? 1.2f : restartCall == Restart.Corner ? 1.4f : restartCall == Restart.GoalKick ? 1.8f : 0.8f; } }

        public void PoseRestart(float t)
        {
            var frame = openPlay.At(restartFrom);
            bool goalKick = restartCall == Restart.GoalKick;
            bool corner = restartCall == Restart.Corner;
            bool freeKick = restartCall == Restart.FreeKick;
            float dir = restartTeam == Side.Attack ? 1f : -1f;   // 공을 가진 팀의 공격 방향
            var inward = new Vector3(-restartSide, 0, 0);

            // 공이 놓이는 곳과 떨어지는 곳
            Vector3 from, to;
            if (corner)
            {
                from = new Vector3(restartSide * (TouchX - 0.3f), 0.12f, restartEnd * (OpenPlaySim.GoalZ - 0.3f));
                to = new Vector3(restartSide * 2.6f, 2.45f, restartEnd * 22.7f);   // 뛰어오른 선수의 머리 위
            }
            else if (freeKick)
            {
                from = new Vector3(freeKickSpot.x, 0.12f, freeKickSpot.z);
                // 앞으로 14m, 가운데 쪽으로 띄워 동료에게 보낸다.
                to = new Vector3(Mathf.Lerp(freeKickSpot.x, 0f, 0.5f), 0.12f, Mathf.Clamp(freeKickSpot.z + dir * 14f, -27f, 27f));
            }
            else if (goalKick)
            {
                from = new Vector3(restartSide * 3f, 0.12f, restartEnd * (OpenPlaySim.GoalZ - 5.5f));
                to = new Vector3(-restartSide * 6f, 0.12f, restartEnd * 1f);
            }
            else
            {
                from = new Vector3(restartSide * (TouchX + 0.2f), 0.12f, restartAlong);
                to = new Vector3(restartSide * (TouchX - 7f), 0.12f, restartAlong + dir * 2f);
            }
            var heading = to - from;
            heading.y = 0;
            heading.Normalize();

            float settle = Mathf.SmoothStep(0, 1, t / RestartSet);
            float fly = Mathf.Clamp01((t - RestartAct) / Flight);
            float after = t - RestartAct - Flight;

            for (int i = 0; i < openPlayers.Length; i++)
            {
                var figure = openPlayers[i];
                var state = frame.Players[i];
                var at = new Vector3(state.X, 0, state.Z);
                // 골킥 때 상대는 페널티 지역 밖에 선다.
                bool opponent = (i < Size ? Side.Attack : Side.Defence) != restartTeam;
                float edge = OpenPlaySim.GoalZ - BoxDepth - 0.5f;
                if (goalKick && opponent && at.z * restartEnd > edge) at.z = restartEnd * edge;
                // 프리킥 때 상대는 공에서 9.15m 이상 떨어진다.
                if (freeKick && opponent)
                {
                    var off = at - new Vector3(from.x, 0, from.z);
                    off.y = 0;
                    if (off.magnitude < 9.6f) at = new Vector3(from.x, 0, from.z) + (off.magnitude > 0.1f ? off.normalized : Vector3.forward * -dir) * 9.6f;
                }

                int key = System.Array.IndexOf(i < Size ? HomeKeys : AwayKeys, i % Size);
                Vector3 spot;
                if (key >= 0 && KeySpot(key, opponent, from, to, inward, dir, out spot))
                {
                    var start = spot + new Vector3(-heading.x, 0, -heading.z) * 2.5f;
                    figure.Reset();
                    figure.Place(Vector3.Lerp(start, spot, settle), spot - start);
                    if (settle < 1f) figure.Run(2.5f * settle, 2.5f);
                    else
                    {
                        var look = ball.localPosition - spot;
                        figure.Place(spot, look);
                        figure.Ready(t + i);
                        // 코너킥: 공이 닿을 때 첫 짝이 뛰어오른다.
                        if (corner && key == 1)
                            figure.Root.localPosition += Vector3.up * 0.45f * Mathf.Clamp01(1f - Mathf.Abs(t - RestartAct - Flight) / 0.35f);
                    }
                    continue;
                }

                // 나머지는 공이 갈 곳으로 조금씩 옮긴다.
                var drift = new Vector3(to.x - at.x, 0, to.z - at.z) * 0.1f;
                if (goalKick) drift *= 0.3f;
                float k = Mathf.Clamp01(t / RestartSeconds);
                figure.Reset();
                figure.Place(at + drift * k, drift);
                float pace = drift.magnitude / RestartSeconds;
                if (pace > 0.6f) figure.Run(drift.magnitude * k, pace);
                else
                {
                    figure.Place(at + drift * k, new Vector3(from.x, 0, from.z) - at);
                    figure.Idle(t + i * 0.4f, Stance.Relaxed, 1f);
                }
            }

            PoseKeepersWaiting(t);
            PoseTaker(t, from, to, heading, corner, goalKick);

            var ballAt = Vector3.Lerp(from, to, fly);
            if (corner) ballAt.y += 4f * 4f * fly * (1f - fly) * 0.5f;
            else if (goalKick) ballAt.y += 7f * 4f * fly * (1f - fly) * 0.5f;
            else if (freeKick) ballAt.y += 5f * 4f * fly * (1f - fly) * 0.5f;
            else
            {
                // 던진 공은 머리 위에서 받는 선수의 발 앞으로 떨어진다.
                ballAt = Vector3.Lerp(new Vector3(from.x, 2.1f, from.z), to, fly);
                ballAt.y += 1.2f * fly * (1f - fly);
            }
            if (corner && after > 0)
            {
                // 수비수가 머리로 걷어 낸다.
                float clear = Mathf.Clamp01(after / 0.9f);
                ballAt = Vector3.Lerp(to, new Vector3(restartSide * 1f, 0.12f, restartEnd * 15f), clear);
                ballAt.y += 6f * clear * (1f - clear);
            }
            if (t >= RestartAct || goalKick || corner || freeKick) ball.localPosition = t < RestartAct ? from : ballAt;

            // 심판의 자리
            Vector3 eye, focus;
            float view = 54f;
            if (corner)
            {
                // 선수들이 서지 않는 터치라인 가까이에서 키커를 크게 보다가,
                // 공이 날아가면 문전 쪽으로 고개를 돌리며 따라간다.
                float turn = Mathf.SmoothStep(0, 1, fly * 1.2f);
                eye = new Vector3(restartSide * 27f, 1.9f, restartEnd * 19f);
                focus = Vector3.Lerp(new Vector3(from.x, 0.3f, from.z), new Vector3(to.x, 0, to.z), turn);
                view = Mathf.Lerp(32f, 46f, turn);
            }
            else if (goalKick)
            {
                eye = new Vector3(-restartSide * 12f, 1.9f, restartEnd * 12f);
                focus = Vector3.Lerp(from, to, Mathf.SmoothStep(0, 1, fly));
            }
            else if (freeKick)
            {
                // 공 뒤쪽 옆에서 공과 벽이 함께 보이게 서고, 공이 날아가면 따라간다.
                eye = new Vector3(from.x + (from.x > 0f ? -6f : 6f), 1.9f, from.z - dir * 8f);
                focus = Vector3.Lerp(new Vector3(from.x, 0.6f, from.z + dir * 5f), to, Mathf.SmoothStep(0, 1, fly));
                view = 46f;
            }
            else
            {
                eye = new Vector3(restartSide * (TouchX - 9f), 1.9f, restartAlong - dir * 7f);
                focus = new Vector3(restartSide * (TouchX - 2.5f), 0, restartAlong + dir * 0.5f);
            }
            Head(eye, focus, corner || goalKick || freeKick ? 4f : 8f, 0, 0, view);
        }

        // 관여하는 선수의 자리. key 0은 던지거나 차는 선수라 따로 다룬다.
        bool KeySpot(int key, bool opponent, Vector3 from, Vector3 to, Vector3 inward, float dir, out Vector3 spot)
        {
            spot = Vector3.zero;
            if (restartCall == Restart.FreeKick)
            {
                var ball2 = new Vector3(from.x, 0, from.z);
                if (!opponent)
                {
                    if (key == 0 || key > 2) return false;
                    // 받는 선수 둘이 떨어지는 곳 가까이에 선다.
                    spot = new Vector3(to.x + (key == 1 ? 0f : 4f), 0, to.z + (key == 1 ? 0f : -dir * 3f));
                    return true;
                }
                // 상대: 처음 셋은 골 쪽으로 9.4m에 벽을 세우고, 나머지는 받는 선수를 막는다.
                if (key <= 2)
                {
                    var toGoal = new Vector3(-from.x, 0, dir * OpenPlaySim.GoalZ - from.z);
                    toGoal.y = 0;
                    var along = toGoal.sqrMagnitude > 0.01f ? toGoal.normalized : Vector3.forward * dir;
                    var side = Vector3.Cross(Vector3.up, along);
                    spot = ball2 + along * 9.6f + side * (key - 1) * 0.9f;
                }
                else spot = new Vector3(to.x + (key == 3 ? 1.2f : 5f), 0, to.z + (key == 3 ? dir * 1.2f : -dir * 2f));
                return true;
            }
            if (restartCall == Restart.Corner)
            {
                if (key == 0 && !opponent) return false;
                // 문전에서 공격과 수비가 짝을 지어 선다. 첫 짝이 머리로 다툰다.
                var place = new[]
                {
                    new Vector2(2.1f, 23f), new Vector2(2.3f, 22.7f), new Vector2(-2.5f, 24f), new Vector2(4.5f, 21f), new Vector2(-1f, 20f),
                }[key];
                spot = new Vector3(restartSide * place.x, 0, restartEnd * place.y);
                if (opponent) spot += new Vector3(-restartSide * 0.7f, 0, restartEnd * 0.8f);
                return true;
            }
            if (restartCall == Restart.GoalKick)
            {
                // 골키퍼가 차므로 첫 선수도 앞에서 기다린다. 첫 짝이 떨어지는 공을 받는다.
                var offset = new[]
                {
                    new Vector2(0f, 0f), new Vector2(7f, 3f), new Vector2(-6f, 2f), new Vector2(3f, -6f), new Vector2(-4f, -5f),
                }[key];
                spot = new Vector3(to.x + offset.x, 0, to.z + restartEnd * offset.y);
                if (opponent) spot += new Vector3(1f, 0, -restartEnd * 1.2f);
                return true;
            }
            if (key == 0 && !opponent) return false;
            if (key > 2) return false;
            var p = new Vector3(from.x, 0, from.z);
            var near = key == 1 ? inward * 7.4f + Vector3.forward * dir * 2f : key == 2 ? inward * 5f - Vector3.forward * dir * 5f
                : inward * 11f + Vector3.forward * dir * 6f;
            spot = p + near;
            if (opponent) spot += inward * -1.1f + Vector3.forward * dir * 1.1f;
            return true;
        }

        void PoseTaker(float t, Vector3 from, Vector3 to, Vector3 heading, bool corner, bool goalKick)
        {
            var ground = new Vector3(from.x, 0, from.z);
            bool freeKick = restartCall == Restart.FreeKick;
            bool thrown = !corner && !goalKick && !freeKick;
            PlayerFigure taker;
            if (goalKick)
            {
                taker = goalkeepers[restartTeam == Side.Attack ? 0 : 1];
                taker.Reset();
            }
            else
            {
                int team = restartTeam == Side.Attack ? 0 : Size;
                taker = openPlayers[team + (restartTeam == Side.Attack ? HomeKeys : AwayKeys)[0]];
                taker.Reset();
            }

            if (thrown)
            {
                // 라인 밖에서 두 손으로 머리 뒤로 넘겼다가 던진다.
                var stand = ground - heading * 0.1f;
                taker.Place(stand, heading);
                taker.Idle(t, Stance.Relaxed, 1f);
                float swing = Mathf.Clamp01((t - (RestartAct - 0.9f)) / 1.2f);
                taker.ThrowIn(swing);
                if (t < RestartAct) ball.position = taker.Hands;
                else JogBack(taker, t, stand, heading);
                return;
            }

            var strikeFrom = ground - heading * 0.55f - Vector3.Cross(Vector3.up, heading) * 0.12f;
            var back = strikeFrom - heading * 2.5f;
            float run = Mathf.Clamp01((t - (RestartAct - 0.7f)) / 0.7f);
            taker.Place(Vector3.Lerp(back, strikeFrom, run), heading);
            if (run > 0 && run < 1) taker.Run(2.5f * run, 3.5f);
            else if (run <= 0) taker.Idle(t, Stance.HandsOnHips, 1f);
            taker.Kick((t - (RestartAct - 0.36f)) / 0.8f);
            if (!goalKick) JogBack(taker, t, strikeFrom, heading);
        }

        // 던지거나 찬 선수는 선 밖에 있으므로, 공이 떠난 뒤 경기장 안으로 뛰어 들어온다.
        void JogBack(PlayerFigure taker, float t, Vector3 stood, Vector3 heading)
        {
            float start = RestartAct + 0.45f;
            if (t <= start) return;
            stood.y = 0;
            float wide = TouchX - 1.5f, deep = OpenPlaySim.GoalZ - 1.5f;
            var inside = new Vector3(Mathf.Clamp(stood.x, -wide, wide), 0, Mathf.Clamp(stood.z, -deep, deep));
            float length = Flat(stood, inside);
            if (length < 0.05f) return;
            float k = Mathf.Clamp01((t - start) / (RestartSeconds - start));
            float moved = Mathf.SmoothStep(0, 1, k);
            float speed = length * 6f * k * (1f - k) / (RestartSeconds - start);
            taker.Reset();
            taker.Place(Vector3.Lerp(stood, inside, moved), inside - stood);
            taker.Gait(length * moved * OpenPlaySim.Effort(speed), speed, t, Stance.Relaxed, 1f);
        }
    }
}
