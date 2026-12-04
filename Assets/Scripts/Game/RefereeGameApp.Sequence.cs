using RefereeGame.Core;
using UnityEngine;

namespace RefereeGame.Game
{
    /// <summary>끊김없는 연속 장면(시범)의 진행과 화면.</summary>
    public sealed partial class RefereeGameApp
    {
        PlaySequence play;
        float playTime, replayEnd, replayRate;
        bool replayingPlay;
        Card finalCard;
        Call[] playOpinions;
        float setupProgress, setupSeconds, kickTime;

        void StartSequence()
        {
            int newSeed = System.Environment.TickCount;
            play = new PlaySequence(newSeed);
            stage.LoadSequence(newSeed);
            playTime = 0;
            replayingPlay = false;
            finalCard = Card.None;
            hands.Show(Gesture.None);
            ShowPlay(0);
            phase = Phase.Sequence;
        }

        void ShowPlay(float t)
        {
            stage.PoseSequence(t, play.WasFoul);
            stage.LookSequence(t);
        }

        void UpdateSequence()
        {
            if (replayingPlay)
            {
                playTime = Mathf.Min(replayEnd, playTime + Time.deltaTime * replayRate);
                ShowPlay(playTime);
                if (playTime >= replayEnd)
                {
                    replayingPlay = false;
                    ShowSettled();
                }
            }
            else if (play.Step == Step.Live)
            {
                // 접촉 순간에는 장면을 끊지 않고 느리게만 흘려 판단할 시간을 준다.
                float rate = play.CanCallFoul(playTime) ? 0.3f : 1f;
                playTime += Time.deltaTime * rate;
                play.Advance(playTime);
                ShowPlay(Mathf.Min(playTime, PlaySequence.EndTime));
                if (play.Step == Step.Protest) StartProtest(SequenceProtestCall);
            }
            else if (play.Step == Step.FreeKick)
            {
                setupProgress = Mathf.Min(1f, setupProgress + Time.deltaTime / setupSeconds);
                stage.PoseFreeKickSetup(setupProgress, Time.time);
            }
            else if (play.Step == Step.Resumed)
            {
                kickTime = Mathf.Min(HighlightStage.KickDuration, kickTime + Time.deltaTime);
                stage.PoseFreeKick(kickTime);
            }
            else if (play.Step == Step.Protest)
            {
                protestProgress = Mathf.Min(1f, protestProgress + Time.deltaTime / protestSeconds);
                stage.PoseProtest(protestProgress, Time.time);
            }
        }

        // 득점 뒤에는 홍룡(공격), 휘슬 뒤에는 청해(수비)가 항의한다.
        Call SequenceProtestCall { get { return play.AfterGoal ? Call.PlayOn : Call.Foul; } }

        // 판정이 오가는 동안의 화면: 멈춘 장면 앞에 항의한 선수가 서 있다.
        void ShowSettled()
        {
            ShowPlay(LastShown);
            stage.HoldProtester();
        }

        void Replay(float end, float rate)
        {
            playTime = 0;
            replayEnd = end;
            replayRate = rate;
            replayingPlay = true;
            hands.Show(Gesture.None);
        }

        // 상의·결과 화면은 판정이 내려진 마지막 장면에서 보여 준다.
        float LastShown { get { return play.AfterGoal ? PlaySequence.EndTime : PlaySequence.StopTime; } }

        void DrawSequence()
        {
            DrawSequenceBoard();
            if (replayingPlay) return;

            switch (play.Step)
            {
                case Step.Live:
                    if (play.CanCallFoul(playTime))
                    {
                        Panel(new Rect(490, 580, 300, 70), () =>
                        {
                            if (Button("파울")) { play.CallFoul(playTime); hands.Show(Gesture.PointFoul); }
                        });
                    }
                    break;

                case Step.CardChoice:
                    Panel(new Rect(290, 560, 700, 130), () =>
                    {
                        GUILayout.Label("파울 선언. 카드를 고르세요.", label);
                        GUILayout.BeginHorizontal();
                        if (Button("카드 없음")) GiveCard(Card.None);
                        if (Button("경고")) GiveCard(Card.Yellow);
                        if (Button("퇴장")) GiveCard(Card.Red);
                        GUILayout.EndHorizontal();
                    });
                    break;

                case Step.Protest:
                    if (protestProgress < 1f) return;
                    Panel(new Rect(140, 540, 1000, 160), () =>
                    {
                        GUILayout.Label((play.AfterGoal ? RedTeam : BlueTeam) + " 주장이 다가옵니다.", label);
                        GUILayout.Label(play.AfterGoal ? "\"앞선 태클이 파울이었습니다. 득점은 취소해야 합니다!\""
                            : "\"공을 먼저 건드렸습니다. 다시 확인해 주세요!\"", label);
                        GUILayout.BeginHorizontal();
                        if (Button("부심과 상의한다"))
                        {
                            playOpinions = play.Consult();
                            finalCard = play.Card;
                            hands.Show(Gesture.None);
                            ShowSettled();
                        }
                        if (Button(play.AfterGoal ? "득점 인정, 킥오프" : "판정 유지, 프리킥")) { play.Keep(); ShowSettled(); }
                        GUILayout.EndHorizontal();
                    });
                    break;

                case Step.Review:
                    Panel(new Rect(140, 420, 1000, 286), () =>
                    {
                        GUILayout.Label("무전 — 부심: \"" + TackleOpinion(playOpinions[0]) + "\"", label);
                        GUILayout.Label("무전 — 대기심: \"" + TackleOpinion(playOpinions[1]) + "\"", label);
                        GUILayout.BeginHorizontal();
                        if (Button("접촉 장면 슬로모션")) Replay(PlaySequence.StopTime, 0.3f);
                        if (Button("전체 장면 다시 보기")) Replay(LastShown, 1f);
                        GUILayout.EndHorizontal();
                        GUILayout.BeginHorizontal();
                        GUILayout.Label("파울일 때 카드:", label, GUILayout.Width(170));
                        if (Button(finalCard == Card.None ? "● 없음" : "없음")) finalCard = Card.None;
                        if (Button(finalCard == Card.Yellow ? "● 경고" : "경고")) finalCard = Card.Yellow;
                        if (Button(finalCard == Card.Red ? "● 퇴장" : "퇴장")) finalCard = Card.Red;
                        GUILayout.EndHorizontal();
                        GUILayout.BeginHorizontal();
                        if (Button(play.AfterGoal ? "파울 — 득점 취소" : "파울 유지")) Settle(true);
                        if (Button(play.AfterGoal ? "노파울 — 득점 인정" : "파울 취소")) Settle(false);
                        GUILayout.EndHorizontal();
                    });
                    break;

                case Step.FreeKick:
                    if (setupProgress < 1f) return;
                    Panel(new Rect(390, 560, 500, 130), () =>
                    {
                        GUILayout.Label("홍룡 FC 프리킥. 청해 선수들이 9.15m 밖으로 물러났습니다.", label);
                        if (Button("휘슬"))
                        {
                            play.Whistle();
                            kickTime = 0;
                            hands.Show(Gesture.PointFoul);
                        }
                    });
                    break;

                case Step.Resumed:
                    if (kickTime < HighlightStage.KickDuration) return;
                    Panel(new Rect(390, 560, 500, 130), () =>
                    {
                        GUILayout.Label("프리킥으로 경기가 재개되었습니다.", label);
                        GUILayout.BeginHorizontal();
                        if (Button("다시 하기")) StartSequence();
                        if (Button("메뉴로")) phase = Phase.Menu;
                        GUILayout.EndHorizontal();
                    });
                    break;

                default:
                    Panel(new Rect(190, 490, 900, 210), () =>
                    {
                        string happy = play.CalledFoul ? RedTeam : BlueTeam, upset = play.CalledFoul ? BlueTeam : RedTeam;
                        string result = !play.CalledFoul ? "득점 인정!" : play.AfterGoal ? "득점 취소!" : "파울!";
                        GUILayout.Label(result + "  " + happy + " 응원석은 환호, " + upset + " 응원석은 좌절합니다.", label);
                        GUILayout.Label(MoodText(play.Mood), title);
                        GUILayout.Label("(시범) 실제 상황: " + (play.WasFoul ? "발에 걸린 파울, 경고감" : "공을 먼저 건드린 정상 태클"), label);
                        GUILayout.BeginHorizontal();
                        if (play.CanTakeFreeKick && Button("프리킥 재개")) StartFreeKick();
                        if (Button("다시 하기")) StartSequence();
                        if (Button("메뉴로")) phase = Phase.Menu;
                        GUILayout.EndHorizontal();
                    });
                    break;
            }
        }

        void StartFreeKick()
        {
            play.SetUpFreeKick();
            setupSeconds = stage.BeginFreeKick(play.Card == Card.Red);
            setupProgress = 0;
            hands.Show(Gesture.None);
        }

        void GiveCard(Card chosen)
        {
            play.ChooseCard(chosen);
            if (play.Step == Step.Protest) StartProtest(SequenceProtestCall);
            hands.Show(chosen == Card.Red ? Gesture.RedCard : chosen == Card.Yellow ? Gesture.YellowCard : Gesture.PointFoul);
        }

        void Settle(bool foul)
        {
            play.FinalDecision(foul, finalCard);
            ShowSettled();
            hands.Show(!foul ? Gesture.PlayOn : play.Card == Card.Red ? Gesture.RedCard
                : play.Card == Card.Yellow ? Gesture.YellowCard : Gesture.PointFoul);
        }

        static string TackleOpinion(Call call)
        {
            return call == Call.Foul ? "발이 먼저 걸린 것 같습니다." : "공을 먼저 건드린 것 같습니다.";
        }

        void DrawSequenceBoard()
        {
            float t = Mathf.Min(playTime, PlaySequence.EndTime);
            // 득점 뒤 항의 중에도 판정이 바뀌기 전까지는 득점이 표시된다.
            bool scored = !replayingPlay && t >= PlaySequence.GoalTime && play.GoalCounts;
            GUI.Box(new Rect(340, 14, 600, 80), GUIContent.none, box);
            var centered = new GUIStyle(label) { fontSize = 26, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            Swatch(new Rect(356, 22, 14, 36), new Color(0.85f, 0.12f, 0.12f), Color.white);
            Swatch(new Rect(910, 22, 14, 36), new Color(0.12f, 0.28f, 0.85f), Color.black);
            GUI.Label(new Rect(340, 20, 600, 36), RedTeam + "   0 : " + (scored ? "1" : "0") + "   " + BlueTeam, centered);
            GUI.Label(new Rect(340, 56, 600, 32), "전반 23:" + ((int)t).ToString("00") + (replayingPlay ? "  (다시 보기)" : ""), centered);
        }
    }
}
