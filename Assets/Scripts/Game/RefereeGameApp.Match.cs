using RefereeGame.Core;
using UnityEngine;

namespace RefereeGame.Game
{
    /// <summary>경기 뼈대의 진행과 화면: 킥오프, 일반 진행, 하프타임, 종료.</summary>
    public sealed partial class RefereeGameApp
    {
        MatchFlow flow;
        float openTime;
        float cheerUntil;
        Side cheerSide;

        void StartFlow()
        {
            flow = new MatchFlow(match, seed);
            openTime = 0;
            cheerUntil = 0;
            ShowField();
        }

        // 판정 장면이 아닌 화면으로 돌아간다.
        void ShowField()
        {
            stage.LoadOpenPlay();
            stage.PoseOpenPlay(openTime);
            hands.Show(Gesture.None);
            phase = Phase.Flow;
        }

        void UpdateFlow()
        {
            int home = flow.Home, away = flow.Away;
            if (flow.Stage == Stage.OpenPlay)
            {
                openTime += Time.deltaTime;
                flow.Tick(Time.deltaTime);
                stage.PoseOpenPlay(openTime);
            }
            if (flow.Away != away) Cheer(Side.Defence);
            if (flow.Home != home) Cheer(Side.Attack);
            if (flow.Stage == Stage.Scene) NextHighlight();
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
            ShowField();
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
            switch (flow.Stage)
            {
                case Stage.Kickoff:
                    FlowPanel((flow.Half == 1 ? "선수들이 자리를 잡았습니다." : "후반 준비가 끝났습니다.") + " 휘슬로 시작을 알리세요.",
                        flow.Half == 1 ? "킥오프 휘슬" : "후반 킥오프 휘슬", () =>
                        {
                            flow.Whistle();
                            hands.Show(Gesture.PointFoul);
                        });
                    break;

                case Stage.OpenPlay:
                    Panel(new Rect(390, 640, 500, 52), () => GUILayout.Label(flow.Event ?? "경기 진행 중", label));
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
                        + "\n전반에 " + match.Verdicts.Count + "번 판정했습니다.", "후반 시작 준비", () => flow.StartSecondHalf());
                    break;

                case Stage.FullTime:
                    FlowPanel("경기 종료  " + RedTeam + " " + flow.Home + " : " + flow.Away + " " + BlueTeam, "심판 평가 보고서 보기", FinishMatch);
                    break;
            }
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
