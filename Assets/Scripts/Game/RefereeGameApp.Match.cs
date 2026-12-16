using RefereeGame.Core;
using UnityEngine;

namespace RefereeGame.Game
{
    /// <summary>경기 뼈대의 진행과 화면: 킥오프, 일반 진행, 하프타임, 종료.</summary>
    public sealed partial class RefereeGameApp
    {
        MatchFlow flow;
        float openTime;
        float sceneTime, tossedAt, clearedAt;
        bool wasEncroaching;
        OutOfPlay shownOut;
        float cheerUntil;
        Side cheerSide;

        void StartFlow()
        {
            flow = new MatchFlow(match, seed, true);
            breakTime = -1f;
            injuryTime = -1f;
            sceneCount = 0;
            openTime = 0;
            cheerUntil = 0;
            holding = false;
            stage.SetSentOff(0, 0);
            restarting = false;
            pendingCut = null;
            cutTime = -1f;
            stage.LoadIntro();
            stage.PoseIntro(0);
            hands.Show(Gesture.None);
            sceneTime = 0;
            phase = Phase.Flow;
        }

        // 판정 장면이 아닌 화면으로 돌아간다.
        void ShowField()
        {
            holding = false;
            notice = null;   // 다음에 그릴 때 안내 시간을 새로 잰다.
            stage.BeginReturn();
            ApplySendOffs();
            stage.LoadOpenPlay();
            stage.PoseOpenPlay(openTime);
            hands.Show(Gesture.None);
            phase = Phase.Flow;
        }

        bool holding;   // 화면이 어두워지는 동안 장면을 멈춰 둔다

        // 판정 장면에서 돌아간다. 멀리 있는 선수가 있으면 뛰어 돌아가는 대신 화면을 전환한다.
        void ReturnToField()
        {
            if (stage.ReturnDistance(openTime) <= HighlightStage.FarReturn)
            {
                ShowField();
                return;
            }
            holding = true;
            phase = Phase.Flow;
            CutTo(() =>
            {
                ShowField();
                stage.SkipReturn();
                stage.PoseOpenPlay(openTime);
            });
        }

        void UpdateFlow()
        {
            if (holding) return;
            sceneTime += Time.deltaTime;
            if (flow.Stage == Stage.Intro) stage.PoseIntro(sceneTime);
            else if (flow.Stage == Stage.CoinToss) stage.PoseCoinToss(sceneTime, tossedAt < 0 ? -1 : sceneTime - tossedAt, flow.Heads);
            else if (flow.Stage == Stage.Kickoff) PoseKickoffNow();
            else if (flow.Stage == Stage.Penalty || (flow.Stage == Stage.Goal && penaltyShown)) PosePenaltyNow();
            else if (flow.Stage == Stage.Goal) stage.PoseGoal(sceneTime, flow.Scorer);
            else if (flow.Stage == Stage.Out && shownOut == flow.Out) stage.PoseOut(sceneTime, flow.Out);
            else if (flow.Stage == Stage.Injury) PoseInjuryNow();
            else if (flow.Stage == Stage.Challenge) PoseChallengeNow();
            else if (flow.Stage == Stage.HalfWhistle || flow.Stage == Stage.HalfTime || flow.Stage == Stage.FullTime) PoseBreakNow();
            // 들어가는 페널티킥은 공이 골망에 닿는 순간 점수에 넣는다.
            if (flow.Stage == Stage.Penalty && flow.PenaltyScored && SinceKick >= HighlightStage.PenaltyResolveTime)
            {
                flow.TakePenalty();
                Cheer(Side.Attack);
            }
            int home = flow.Home, away = flow.Away;
            if (restarting)
            {
                // 던지거나 차는 모습이 끝난 뒤에 일반 진행의 시계가 다시 흐른다.
                stage.PoseRestart(sceneTime);
                if (sceneTime >= stage.RestartSeconds)
                {
                    restarting = false;
                    // 재개가 끝난 자리에서 일반 진행을 이어 간다.
                    stage.ContinueAfterRestart();
                    openTime = 0;
                    ShowField();
                }
            }
            else if (flow.Stage == Stage.OpenPlay)
            {
                stage.SetDuelVariation(flow.Bridge);
                float before = openTime;
                openTime += Time.deltaTime;
                flow.Tick(Time.deltaTime);
                // 몸싸움이 끝나는 순간 심판이 휘슬을 불 수 있다.
                DuelEvent duel;
                if (flow.Stage == Stage.OpenPlay && stage.DuelBetween(before, openTime, out duel) && flow.OfferChallenge(duel))
                {
                    openTime = duel.Trigger;
                    challengeTime = 0f;
                    challengeCall = -1;
                    challengeReplay = false;
                    hands.Show(Gesture.ArmUp);
                }
                stage.PoseOpenPlay(openTime);
            }
            // 건너뛰기 버튼으로 바뀐 경우도 화면이 아직 아웃 장면이 아니므로 여기서 잡는다.
            // 선수 배치가 한순간에 바뀌므로 화면이 어두운 사이에 아웃 장면으로 간다.
            if (flow.Stage == Stage.Out && shownOut != flow.Out)
            {
                holding = true;
                CutTo(() =>
                {
                    holding = false;
                    ShowOut();
                });
            }
            if (flow.Away != away) Cheer(Side.Defence);
            if (flow.Home != home) Cheer(Side.Attack);
            if (flow.Stage == Stage.Scene) NextHighlight();
            else if (flow.Stage == Stage.Goal && home + away != flow.Home + flow.Away) ShowGoal();
        }

        // ── 몸싸움 판정 ──
        float challengeTime;
        int challengeCall = -1;   // -1 아직, 0 정상, 1 파울
        bool challengeReplay;

        // 몸싸움 직후의 모습에서 경기를 멈춘다. 다시 보기는 몸싸움 직전부터 같은 순간까지 돌린다.
        void PoseChallengeNow()
        {
            challengeTime += Time.deltaTime;
            if (challengeReplay)
            {
                openTime += Time.deltaTime;
                if (openTime >= flow.Challenge.Trigger)
                {
                    openTime = flow.Challenge.Trigger;
                    challengeReplay = false;
                }
            }
            stage.SetDuelZoom(Mathf.SmoothStep(0f, 1f, challengeTime / 0.8f), flow.Challenge.Winner, flow.Challenge.Loser);
            stage.PoseOpenPlay(openTime);
        }

        int challengeCard = -1;   // 파울일 때 고른 카드: -1 아직, 0 없음, 1 경고, 2 퇴장

        void DrawChallenge()
        {
            string team = TeamName(flow.ChallengeTeam);
            if (challengeCall < 0)
            {
                if (challengeTime < 0.8f || challengeReplay) return;   // 멈춘 장면을 잠깐 보여 준 뒤에 묻는다.
                Panel(new Rect(290, 550, 700, 150), () =>
                {
                    GUILayout.Label(team + " 선수가 공을 뺏는 과정에서 상대와 부딪혔습니다. 판정은?", label);
                    GUILayout.FlexibleSpace();
                    GUILayout.BeginHorizontal();
                    if (Button("파울")) { challengeCall = 1; challengeCard = -1; hands.Show(Gesture.PointFoul); }
                    if (Button("정상 (경기 속개)")) { challengeCall = 0; hands.Show(Gesture.PlayOn); }
                    // 다시 보기는 스트리머 모드에서만
                    if (match.StreamerMode && Button("다시 보기"))
                    {
                        openTime = Mathf.Max(0f, flow.Challenge.Start - 1f);
                        challengeReplay = true;
                    }
                    GUILayout.EndHorizontal();
                });
                return;
            }
            if (challengeCall == 1 && challengeCard < 0)
            {
                Panel(new Rect(290, 550, 700, 150), () =>
                {
                    GUILayout.Label("파울입니다. 카드를 줍니까?", label);
                    GUILayout.FlexibleSpace();
                    GUILayout.BeginHorizontal();
                    if (Button("카드 없음")) challengeCard = 0;
                    if (Button("경고")) { challengeCard = 1; hands.Show(Gesture.YellowCard); }
                    if (flow.ChallengeCanDismiss && Button("퇴장")) { challengeCard = 2; hands.Show(Gesture.RedCard); }
                    GUILayout.EndHorizontal();
                });
                return;
            }
            FlowPanel(ChallengeFeedback(), "경기 재개 휘슬", ResumeAfterChallenge);
        }

        // 판정이 맞았는지와 정답을 알려 준다.
        string ChallengeFeedback()
        {
            bool foul = flow.Challenge.Foul;
            bool said = challengeCall == 1;
            if (said != foul)
                return "오심입니다. " + (foul ? "상대를 걸어 넘어뜨린 파울이었습니다." : "공을 먼저 건드린 정상적인 몸싸움이었습니다.");
            if (!foul) return "정확합니다. 공을 먼저 건드린 정상적인 몸싸움이었습니다.";
            var correct = flow.ChallengeCorrectCard;
            string line = "파울 판정은 맞았습니다. ";
            if (challengeCard == (int)correct) line += "카드도 정확합니다 (" + CardName(correct) + ").";
            else line += "카드는 " + CardName(correct) + "가 맞았습니다.";
            if (flow.ChallengeAccumulated) line += " 이미 경고를 받은 선수라 퇴장입니다.";
            return line;
        }

        void ResumeAfterChallenge()
        {
            bool foul = challengeCall == 1;
            var card = foul ? (Card)Mathf.Max(0, challengeCard) : Card.None;
            var fouled = flow.ChallengeTeam == Side.Attack ? Side.Defence : Side.Attack;
            int loser = flow.Challenge.Loser;
            flow.JudgeChallenge(foul, card);
            int dismissed = flow.ChallengeDismissedSlot;
            challengeCall = -1;
            challengeCard = -1;
            stage.SetDuelZoom(0f, -1, -1);
            // 정상이면 같은 자리에서 이어서 뛴다. 넘어졌던 선수는 일어난 뒤 뛴다.
            if (!foul) return;
            // 파울이면 화면이 어두운 사이에 프리킥 자리로 옮긴다.
            holding = true;
            CutTo(() =>
            {
                holding = false;
                if (dismissed >= 0) stage.PrepareDismissal(dismissed);
                ShowFreeKick(fouled, loser);
                hands.Show(Gesture.PointFoul);
            });
        }

        void ShowFreeKick(Side team, int loser)
        {
            Vary();
            restarting = true;
            sceneTime = 0;
            ApplySendOffs();
            stage.LoadFreeKick(team, loser, openTime);
            stage.PoseRestart(0);
            phase = Phase.Flow;
        }

        // ── 부상과 교체 ──
        float injuryTime = -1f;
        bool injuryCut;

        // 경기가 멈춘 자리에서 선수가 쓰러지고, 의료진이 치료한 뒤 교체한다. 부축해 나가는 사이는 화면이 어두워지며 건너뛴다.
        void PoseInjuryNow()
        {
            if (injuryTime < 0f)
            {
                injuryTime = 0f;
                injuryCut = false;
                stage.BeginInjury(flow.InjuredTeam, flow.InjuredSlot, 12 + flow.Substitutes(flow.InjuredTeam), openTime);
                hands.Show(Gesture.ArmUp);
            }
            injuryTime += Time.deltaTime;
            // 멈춤을 알리는 팔은 잠깐만 들고 내려 쓰러진 선수가 보이게 한다.
            if (injuryTime >= 2f && injuryTime - Time.deltaTime < 2f) hands.Show(Gesture.None);
            if (!injuryCut && !Cutting && injuryTime >= stage.InjuryCutAt)
            {
                injuryCut = true;
                CutTo(() => injuryTime = Mathf.Max(injuryTime, stage.InjuryAfterCut));
            }
            stage.PoseInjury(injuryTime);
        }

        void DrawInjury()
        {
            string team = TeamName(flow.InjuredTeam);
            string line = injuryTime < stage.InjuryTreatAt ? team + " 선수가 쓰러졌습니다. 의료진이 들어옵니다."
                : injuryTime < stage.InjuryLimpAt ? "의료진이 " + team + " 선수를 치료하고 있습니다."
                : injuryTime < stage.InjuryAfterCut ? team + " 선수가 부축을 받아 나갑니다."
                : "교체  OUT " + stage.InjuredNumber + "번  →  IN " + (12 + flow.Substitutes(flow.InjuredTeam)) + "번 (" + team + ", 교체 "
                    + (flow.Substitutes(flow.InjuredTeam) + 1) + "/" + MatchFlow.MaxSubstitutes + ")";
            if (injuryTime < stage.InjurySeconds)
            {
                Panel(new Rect(390, 640, 500, 52), () => GUILayout.Label(line, label));
                return;
            }
            FlowPanel(line + "\n교체를 마쳤습니다. 휘슬로 경기를 재개합니다.", "경기 재개 휘슬", ResumeAfterInjury);
        }

        void ResumeAfterInjury()
        {
            stage.EndInjury();
            flow.ResumeAfterInjury();
            injuryTime = -1f;
            hands.Show(Gesture.PointFoul);
            ReturnToField();
        }

        float breakTime = -1f, whistledAt = -1f;   // 종료 휘슬 연출의 시간과 휘슬을 분 시각

        // 추가시간이 끝나면 선수들이 멈춰 서고, 휘슬 뒤에는 하프타임에 걸어 나가거나 경기 종료에 악수한다.
        void PoseBreakNow()
        {
            if (breakTime < 0f)
            {
                breakTime = 0f;
                whistledAt = -1f;
                stage.BeginBreak();
            }
            breakTime += Time.deltaTime;
            if (flow.Stage != Stage.HalfWhistle && whistledAt < 0f) whistledAt = breakTime;
            stage.PoseBreak(breakTime, whistledAt < 0f ? -1f : breakTime - whistledAt, flow.Stage == Stage.FullTime, flow.Home, flow.Away);
        }

        void PoseKickoffNow()
        {
            float inside = flow.Encroaching ? 1f : clearedAt < 0 ? 0f : 1f - Mathf.Clamp01((sceneTime - clearedAt) / 1.2f);
            stage.PoseKickoff(sceneTime, inside, flow.KickoffTeam);
        }

        // 선수들이 자리로 걸어간 뒤 킥오프를 기다린다.
        void ShowKickoff()
        {
            breakTime = -1f;
            sceneTime = 0;
            clearedAt = -1;
            wasEncroaching = flow.Encroaching;
            // 후반 시작에는 선수들이 터널에서 다시 걸어 나온다.
            stage.LoadKickoff(flow.Half == 2 && !flow.AfterGoal);
            PoseKickoffNow();
            hands.Show(Gesture.None);
        }

        // ── 화면 전환 ──
        // 선수들이 멀리 옮겨 가거나 화면의 선수 구성이 바뀔 때는, 화면이 어두운 사이에 바꾼다.

        const float FadeOut = 0.35f, FadeHold = 0.15f, FadeIn = 0.45f;
        System.Action pendingCut;
        float cutTime = -1f;

        bool Cutting { get { return cutTime >= 0; } }

        void CutTo(System.Action change)
        {
            if (pendingCut != null) return;
            // 앞 전환이 밝아지는 중이면 지금의 어둡기에서 이어서 어두워진다.
            cutTime = Cutting ? FadeOut * Darkness() : 0f;
            pendingCut = change;
        }

        void UpdateCut()
        {
            if (!Cutting) return;
            // 장면을 새로 부르느라 한 프레임이 길어져도 어두운 구간을 건너뛰지 않게 한다.
            cutTime += Mathf.Min(Time.deltaTime, 0.05f);
            if (pendingCut != null && cutTime >= FadeOut)
            {
                var change = pendingCut;
                pendingCut = null;
                change();
            }
            if (cutTime >= FadeOut + FadeHold + FadeIn) cutTime = -1f;
        }

        float Darkness()
        {
            return cutTime < FadeOut ? cutTime / FadeOut : 1f - Mathf.Clamp01((cutTime - FadeOut - FadeHold) / FadeIn);
        }

        void DrawCut()
        {
            if (!Cutting) return;
            var keep = GUI.color;
            GUI.matrix = Matrix4x4.identity;
            Dot(new Rect(0, 0, Screen.width, Screen.height), new Color(0, 0, 0, Darkness()));
            GUI.color = keep;
        }

        void AcceptGoal()
        {
            CutTo(() =>
            {
                flow.ConfirmGoal();
                ShowKickoff();
                hands.Show(Gesture.PointFoul);
            });
        }

        void BeginSecondHalf()
        {
            CutTo(() =>
            {
                flow.StartSecondHalf();
                ShowKickoff();
            });
        }

        void WhistleKickoff()
        {
            flow.Whistle();
            hands.Show(Gesture.PointFoul);
            if (flow.Stage == Stage.OpenPlay)
            {
                openTime = 0;
                stage.BeginKickoffPlay();   // 심판 시점과 골키퍼를 지금 자리에서 이어 간다.
            }
            // 위치 위반: 선수를 내보내고 다시 기다린다.
            else if (wasEncroaching) clearedAt = sceneTime;
            wasEncroaching = false;
        }

        static string TeamName(Side side) { return side == Side.Attack ? RedTeam : BlueTeam; }

        void DrawIntro()
        {
            FlowPanel(match.League.Name + "   " + RedTeam + " (빨강·" + Tactic.Of(Side.Attack).ShortName + ")  대  "
                + BlueTeam + " (파랑·" + Tactic.Of(Side.Defence).ShortName + ")\n"
                + "당신이 주심입니다. 판정 장면 " + match.Scenarios.Count + "개, 평점 " + match.League.PassRating + " 이상이면 통과합니다.",
                "주장 부르기", () => CutTo(() =>
                {
                    flow.CallCaptains();
                    sceneTime = 0;
                    tossedAt = -1;
                }));
        }

        void DrawCoinToss()
        {
            string called = flow.CalledHeads ? "앞면" : "뒷면";
            if (!flow.Tossed)
            {
                FlowPanel(RedTeam + " 주장: \"" + called + "!\"", "동전 던지기", () =>
                {
                    flow.TossCoin();
                    tossedAt = sceneTime;
                });
                return;
            }
            if (sceneTime - tossedAt < HighlightStage.TossTime) return;
            string winner = TeamName(flow.TossWinner);
            FlowPanel((flow.Heads ? "앞면" : "뒷면") + "입니다. " + winner + " 승리, "
                + (flow.WinnerTakesKickoff ? "킥오프를 선택했습니다." : "진영을 선택했습니다.")
                + "\n" + TeamName(flow.KickoffTeam) + "의 킥오프로 시작합니다.", "선수 위치로", () => CutTo(() =>
                {
                    flow.TakePositions();
                    ShowKickoff();
                }));
        }

        void DrawKickoff()
        {
            // 선수들이 도착하기 전에는 버튼을 보여 주지 않는다.
            if (sceneTime < stage.KickoffWalkSeconds) return;
            string text = flow.Event ?? (TeamName(flow.KickoffTeam) + "의 킥오프입니다. 선수 위치를 확인하세요.");
            Panel(new Rect(290, 550, 700, 150), () =>
            {
                GUILayout.Label(text, label);
                GUILayout.FlexibleSpace();
                GUILayout.BeginHorizontal();
                if (Button("선수 위치 정리") && flow.ClearPlayers()) clearedAt = sceneTime;
                if (Button(flow.Half == 1 || flow.AfterGoal ? "킥오프 휘슬" : "후반 킥오프 휘슬")) WhistleKickoff();
                GUILayout.EndHorizontal();
            });
        }

        int sceneCount;

        // 장면마다 구도가 달라지게 한다. 같은 경기(씨앗)에서는 같은 순서로 같은 구도가 나온다.
        void Vary() { stage.Vary(seed + ++sceneCount * 7919); }

        void ShowOut()
        {
            Vary();
            shownOut = flow.Out;
            sceneTime = 0;
            stage.LoadOut(flow.Out);
            stage.PoseOut(0, flow.Out);
            hands.Show(Gesture.None);
        }

        void DrawOut()
        {
            var situation = flow.Out;
            if (sceneTime < HighlightStage.OutDuration) return;
            string where = situation.GoalLine ? TeamName(situation.Defending) + " 골라인" : "터치라인";
            Panel(new Rect(290, 550, 700, 150), () =>
            {
                GUILayout.Label("공이 " + where + " 밖으로 나갔습니다. 어떻게 재개합니까?", label);
                GUILayout.FlexibleSpace();
                GUILayout.BeginHorizontal();
                if (situation.GoalLine)
                {
                    if (Button("코너킥 (" + TeamName(situation.TeamFor(Restart.Corner)) + ")")) Judge(Restart.Corner);
                    if (Button("골킥 (" + TeamName(situation.TeamFor(Restart.GoalKick)) + ")")) Judge(Restart.GoalKick);
                }
                else
                {
                    if (Button(RedTeam + " 스로인")) Judge(Restart.HomeThrow);
                    if (Button(BlueTeam + " 스로인")) Judge(Restart.AwayThrow);
                }
                // 다시 보기는 스트리머 모드에서만
                if (match.StreamerMode && Button("다시 보기")) sceneTime = 0;
                GUILayout.EndHorizontal();
            });
        }

        void Judge(Restart call)
        {
            var situation = flow.Out;
            flow.JudgeOut(call);
            // 아웃 장면과 재개 장면은 자리가 달라서 화면이 어두운 사이에 바꾼다.
            holding = true;
            CutTo(() =>
            {
                holding = false;
                ShowRestart(call, situation);
                // 코너 선언의 팔은 키커를 가리지 않게 차기 전에 내린다.
                if (call == Restart.Corner) hands.Show(Gesture.ArmUp, 1f);
                else hands.Show(Gesture.PointFoul);
            });
        }

        bool restarting;   // 아웃 판정 뒤 스로인·코너킥·골킥을 보여 주는 중

        void ShowRestart(Restart call, OutOfPlay situation)
        {
            restarting = true;
            sceneTime = 0;
            ApplySendOffs();
            stage.LoadRestart(call, situation, openTime);
            stage.PoseRestart(0);
            phase = Phase.Flow;
        }

        void ApplySendOffs()
        {
            stage.SetSentOff(match.SentOff(Side.Attack), match.SentOff(Side.Defence));
        }

        // ── 페널티킥 ──

        bool penaltyShown;          // 지금 득점 화면이 페널티킥 장면에서 이어진 것인가
        float kickedAt = -1f;       // 페널티킥 휘슬을 분 시각

        float SinceKick { get { return kickedAt < 0 ? -1f : sceneTime - kickedAt; } }

        void PosePenaltyNow() { stage.PosePenalty(sceneTime, SinceKick, flow.PenaltyScored); }

        void ShowPenalty()
        {
            Vary();
            sceneTime = 0;
            kickedAt = -1f;
            penaltyShown = true;
            stage.BeginPenalty();
            ApplySendOffs();
            stage.LoadPenalty();
            PosePenaltyNow();
            hands.Show(Gesture.None);
            phase = Phase.Flow;
            // 자리까지 너무 멀면 달려가는 대신 화면을 어둡게 하고 자리를 잡은 모습으로 이어 간다.
            if (stage.PenaltyFar > HighlightStage.FarReturn)
            {
                holding = true;
                CutTo(() =>
                {
                    holding = false;
                    sceneTime = stage.PenaltyEntrySeconds;
                    PosePenaltyNow();
                });
            }
        }

        void DrawPenalty()
        {
            if (sceneTime < stage.PenaltyEntrySeconds) return;
            if (kickedAt < 0)
            {
                FlowPanel("페널티킥입니다. 키커와 골키퍼만 남았습니다.", "킥 휘슬", () =>
                {
                    kickedAt = sceneTime;
                    hands.Show(Gesture.PointFoul);
                });
                return;
            }
            if (flow.PenaltyScored || SinceKick < HighlightStage.PenaltySavedTime) return;
            FlowPanel("골키퍼가 막았습니다. " + RedTeam + " 페널티킥 실축.", "경기 계속", () =>
            {
                flow.TakePenalty();
                ReturnToField();
            });
        }

        void ShowGoal()
        {
            Vary();
            penaltyShown = false;
            sceneTime = 0;
            stage.BeginGoal();
            ApplySendOffs();
            stage.LoadGoal();
            stage.PrepareGoal(flow.Scorer);
            stage.PoseGoal(0, flow.Scorer);
            hands.Show(Gesture.None);
            phase = Phase.Flow;
        }

        void Cheer(Side side)
        {
            cheerSide = side;
            cheerUntil = Time.time + 6f;
        }

        // 판정이 끝난 장면을 닫고 일반 진행으로 돌아간다.
        void Continue()
        {
            int home = flow.Home;
            flow.ResolveScene(verdict);
            if (flow.Home != home) Cheer(Side.Attack);
            if (flow.Stage == Stage.Penalty) ShowPenalty();
            else if (flow.Stage == Stage.Goal) ShowGoal();
            else ReturnToField();
        }

        void FinishMatch()
        {
            if (match.Promoted && match.LeagueIndex + 1 < League.All.Length && match.LeagueIndex + 1 > unlocked)
            {
                unlocked = match.LeagueIndex + 1;
                PlayerPrefs.SetInt(UnlockKey, unlocked);
                PlayerPrefs.Save();
            }
            scroll = Vector2.zero;
            phase = Phase.Report;
        }

        void DrawFlow()
        {
            // 전환하는 동안에는 버튼을 숨겨 두 번 눌리지 않게 한다.
            if (Cutting) return;
            switch (flow.Stage)
            {
                case Stage.Intro: DrawIntro(); break;
                case Stage.CoinToss: DrawCoinToss(); break;
                case Stage.Kickoff: DrawKickoff(); break;
                case Stage.Out: DrawOut(); break;
                case Stage.Injury: DrawInjury(); break;
                case Stage.Challenge: DrawChallenge(); break;
                case Stage.Penalty: DrawPenalty(); break;

                case Stage.Goal:
                    // 슛이 골망에 닿는 것을 본 뒤에 판정한다.
                    if (penaltyShown ? SinceKick < HighlightStage.PenaltyResolveTime + 0.5f
                        : sceneTime < stage.GoalEntrySeconds + HighlightStage.GoalShotTime + 0.5f) break;
                    FlowPanel(flow.Event + "\n" + TeamName(flow.Scorer == Side.Attack ? Side.Defence : Side.Attack) + "의 킥오프로 다시 시작합니다.",
                        "득점 인정 (센터 스팟 지시)", AcceptGoal);
                    break;

                case Stage.OpenPlay:
                    if (restarting)
                    {
                        notice = flow.Event;
                        noticeAt = Time.time;
                        Panel(new Rect(390, 640, 500, 52), () => GUILayout.Label(flow.Event, label));
                        break;
                    }
                    DrawMap();
                    Panel(new Rect(390, 640, 500, 52), () => GUILayout.Label(Notice(), label));
                    // 스트리머 모드에서만 일반 진행을 건너뛸 수 있다.
                    if (match.StreamerMode)
                        Panel(new Rect(910, 634, 240, 66), () => { if (Button("건너뛰기")) flow.Tick(flow.BridgeSeconds); });
                    break;

                case Stage.HalfWhistle:
                    FlowPanel("추가시간 " + flow.Added + "분이 지났습니다.", flow.Half == 1 ? "전반 종료 휘슬" : "경기 종료 휘슬", () =>
                    {
                        flow.Whistle();
                        hands.Show(Gesture.ArmUp);
                    });
                    break;

                case Stage.HalfTime:
                    int wrong = 0;
                    foreach (var v in match.Verdicts) if (!v.CallCorrect) wrong++;
                    // 정답 여부는 보고서 전에는 알려 주지 않는다.
                    FlowPanel("하프타임  " + RedTeam + " " + flow.Home + " : " + flow.Away + " " + BlueTeam
                        + "\n전반에 " + match.Verdicts.Count + "번 판정했습니다.", "후반 시작 준비", BeginSecondHalf);
                    break;

                case Stage.FullTime:
                    FlowPanel("경기 종료  " + RedTeam + " " + flow.Home + " : " + flow.Away + " " + BlueTeam, "심판 평가 보고서 보기", FinishMatch);
                    break;
            }
        }

        // 전술이 한눈에 보이는 위에서 본 그림. 심판 시점과 같게 화면 위쪽이 +x, 왼쪽이 +z다.
        void DrawMap()
        {
            var frame = stage.OpenFrame;
            if (frame == null) return;
            var area = new Rect(1010, 120, 260, 176);
            var keep = GUI.color;
            Dot(area, new Color(0.04f, 0.18f, 0.08f, 0.85f));
            var field = new Rect(area.x + 6, area.y + 26, area.width - 12, area.height - 32);
            Dot(new Rect(field.center.x, field.y, 1, field.height), new Color(1, 1, 1, 0.4f));
            for (int i = 0; i < OpenPlaySim.Count; i++)
            {
                var p = frame.Players[i];
                if (p.Absent) continue;
                var at = OnMap(field, p.X, p.Z);
                Dot(new Rect(at.x - 3, at.y - 3, 7, 7), i < Tactic.Size ? new Color(1f, 0.25f, 0.2f) : new Color(0.35f, 0.6f, 1f));
            }
            for (int i = 0; i < 2; i++)
            {
                var spot = stage.KeeperAt(i);
                var at = OnMap(field, spot.x, spot.z);
                Dot(new Rect(at.x - 3, at.y - 3, 7, 7), i == 0 ? new Color(0.9f, 0.85f, 0.1f) : new Color(0.2f, 0.85f, 0.4f));
            }
            var ballAt = OnMap(field, frame.BallX, frame.BallZ);
            Dot(new Rect(ballAt.x - 2, ballAt.y - 2, 5, 5), Color.white);
            GUI.color = keep;
            var holding = frame.Holder < Tactic.Size ? Side.Attack : Side.Defence;
            GUI.Label(new Rect(area.x + 8, area.y + 2, area.width - 10, 26), TeamName(holding) + " 공 · " + Tactic.Of(holding).ShortName, label);
        }

        static Vector2 OnMap(Rect field, float x, float z)
        {
            return new Vector2(Mathf.Lerp(field.xMax, field.x, Mathf.InverseLerp(-OpenPlaySim.GoalZ, OpenPlaySim.GoalZ, z)),
                               Mathf.Lerp(field.yMax, field.y, Mathf.InverseLerp(OpenPlaySim.MinX, OpenPlaySim.MaxX, x)));
        }

        static void Dot(Rect rect, Color color)
        {
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
        }

        const float NoticeSeconds = 4f;
        string notice;
        float noticeAt;

        // 일반 진행 아래의 안내. 새 소식은 몇 초만 보여 주고 "경기 진행 중"으로 돌아간다.
        string Notice()
        {
            if (flow.Event != notice)
            {
                notice = flow.Event;
                noticeAt = Time.time;
            }
            return notice != null && Time.time - noticeAt < NoticeSeconds ? notice : "경기 진행 중";
        }

        void FlowPanel(string text, string action, System.Action act)
        {
            Panel(new Rect(290, 550, 700, 150), () =>
            {
                GUILayout.Label(text, label);
                GUILayout.FlexibleSpace();
                if (Button(action)) act();
            });
        }
    }
}
