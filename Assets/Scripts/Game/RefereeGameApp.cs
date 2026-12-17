using System;
using System.Collections.Generic;
using RefereeGame.Core;
using UnityEngine;
using Position = RefereeGame.Core.Position;
using Side = RefereeGame.Core.Side;

namespace RefereeGame.Game
{
    /// <summary>
    /// 게임 진행과 화면. Play를 누르면 자동 생성되므로 씬 설정이 필요 없다.
    /// 입력은 IMGUI만 사용해 Input System 설정과 무관하게 동작한다.
    /// </summary>
    public sealed partial class RefereeGameApp : MonoBehaviour
    {
        enum Phase { Menu, Positioning, Watching, Deciding, Protest, Reaction, Report, RunCompare, Sequence, Flow }
        // Deciding은 상의 후 재판정(reviewing)에도 쓴다.

        float compareTime, compareSpeed = 4f, compareRate = 1f;

        const string UnlockKey = "referee.unlockedLeague";

        Phase phase = Phase.Menu;
        MatchSession match;
        HighlightStage stage;
        RefereeHands hands;
        Position position;
        Verdict verdict;
        Card card;
        string lastMood;   // 직전에 확정한 판정에 대한 관중 분위기
        Call[] opinions;   // 무전으로 들은 의견
        bool reviewing;
        float clock, speed = 1f, timeLeft, protestProgress, protestSeconds = 1f, arrivalTime;
        bool paused, streamerMode, replaying, usingVar;
        int unlocked, seed;
        int reportTop;
        GUIStyle label, title, button, box, nameStyle, centered;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            new GameObject("RefereeGame").AddComponent<RefereeGameApp>();
        }

        void Start()
        {
            var cam = Camera.main;
            if (cam == null)
            {
                cam = new GameObject("RefereeCamera").AddComponent<Camera>();
                cam.tag = "MainCamera";
            }
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.04f, 0.06f, 0.12f);   // 야간 경기
            cam.nearClipPlane = 0.15f;
            var sun = FindAnyObjectByType<Light>();
            if (sun == null)
            {
                sun = new GameObject("Sun").AddComponent<Light>();
            }
            NightLighting.Apply(cam, sun);

            stage = new HighlightStage(cam);
            hands = new RefereeHands(cam.transform);
            unlocked = PlayerPrefs.GetInt(UnlockKey, 0);
            stage.Load(new Scenario { Incident = Incident.CleanTackle, InBox = true }, 1);
            stage.Pose(1.2f);
            stage.Look(Position.Far);
        }

        void Update()
        {
            ReactCrowd();
            stage.Stadium.Animate(Time.time);
            // 팔 흔들림은 장면이 흐를 때만 보인다.
            bool moving = (phase == Phase.Flow && flow.Stage == Stage.OpenPlay) || (phase == Phase.Watching && !paused) || (phase == Phase.Sequence && (replayingPlay || play.Step == Step.Live));
            hands.Swing(moving ? stage.RunAmount : 0f, stage.RunPhase);
            hands.Update();
            UpdateCut();

            if (phase == Phase.Sequence) UpdateSequence();
            else if (phase == Phase.Flow) UpdateFlow();
            else if (phase == Phase.RunCompare)
            {
                compareTime += Time.deltaTime * compareRate;
                stage.PoseRunCompare(compareTime, compareSpeed);
            }
            else if (phase == Phase.Watching)
            {
                if (!paused) clock += Time.deltaTime * speed;
                float t = Mathf.Min(clock, HighlightStage.Duration);
                stage.Pose(t);
                if (usingVar) stage.LookFromVar(t);
                else stage.Look(position, t);
                if (clock >= HighlightStage.Duration && !paused) EndPlayback();
            }
            else if (phase == Phase.Positioning)
            {
                // 일반 진행에서 장면 자리로 선수들이 뛰어 들어온다. 화면을 전환할 때는 어두워질 때까지 멈춰 있는다.
                if (!Cutting) arrivalTime += Time.deltaTime;
                stage.PoseArrival(arrivalTime, Position.Far);
            }
            else if (phase == Phase.Deciding && !reviewing && match.League.DecisionSeconds > 0 && !match.StreamerMode)
            {
                timeLeft -= Time.deltaTime;
                if (timeLeft <= 0) Decide(Call.PlayOn, true);
            }
            else if (phase == Phase.Protest)
            {
                protestProgress = Mathf.Min(1f, protestProgress + Time.deltaTime / protestSeconds);
                stage.PoseProtest(protestProgress, Time.time);
            }
        }

        // 판정이나 득점으로 이득을 본 응원석은 일어서고, 손해를 본 응원석은 가라앉는다.
        void ReactCrowd()
        {
            Side? winner = null;
            if (phase == Phase.Flow && Time.time < cheerUntil) winner = cheerSide;
            if (phase == Phase.Protest || phase == Phase.Reaction) winner = verdict.Favoured;
            else if (phase == Phase.Sequence && !replayingPlay && play.Step != Step.FreeKick && play.Step != Step.Resumed)
            {
                bool scored = playTime >= PlaySequence.GoalTime && play.GoalCounts;
                if (play.Step == Step.Done) winner = play.CalledFoul ? Side.Attack : Side.Defence;
                else if (scored) winner = Side.Defence;
                else if (play.CalledFoul && play.Step != Step.Review) winner = Side.Attack;
            }
            // 공격은 홍룡, 수비는 청해다.
            if (winner == null) stage.Stadium.React(0, 0);
            else if (winner == Side.Attack) stage.Stadium.React(1, -1);
            else stage.Stadium.React(-1, 1);
        }

        void StartMatch(int league)
        {
            seed = Environment.TickCount;
            match = new MatchSession(league, streamerMode, seed);
            lastMood = null;
            StartFlow();
        }

        void NextHighlight()
        {
            stage.BeginArrival();
            stage.LoadScene(match.Current, seed + match.Index);
            stage.PrepareArrival();
            arrivalTime = 0;
            stage.PoseArrival(0, Position.Far);
            hands.Show(Gesture.None);
            card = Card.None;
            reviewing = false;
            phase = Phase.Positioning;
            // 멀리 있는 선수가 있으면 지금 화면을 둔 채 어두워졌다가, 장면 자리에서 시작한다.
            if (stage.ArrivalDistance > HighlightStage.FarReturn)
                CutTo(() =>
                {
                    stage.SkipArrival();
                    stage.PoseArrival(0, Position.Far);
                });
        }

        void Play(float playbackSpeed, bool replay)
        {
            clock = usingVar ? 1.1f : 0f;   // VAR은 접촉 직전부터 본다
            speed = playbackSpeed;
            paused = false;
            replaying = replay;
            hands.Show(Gesture.None);
            stage.Pose(clock);
            if (usingVar) stage.LookFromVar(clock);
            else stage.Look(position, clock);
            phase = Phase.Watching;
        }

        void EndPlayback()
        {
            // 제한 시간은 처음 본 뒤에만 새로 시작한다.
            if (!replaying) timeLeft = match.League.DecisionSeconds;
            usingVar = false;
            stage.Look(position);
            if (reviewing) stage.HoldProtester();
            phase = Phase.Deciding;
        }

        void Decide(Call call, bool timedOut)
        {
            // 다이빙이 아닌 '계속 진행'에는 카드를 줄 수 없다.
            var given = call == Call.PlayOn || call == Call.Offside ? Card.None : card;
            if (reviewing)
            {
                match.Revise(call, given);
                Gesturing();
                Finish();
                return;
            }
            verdict = match.Decide(call, given, timedOut);
            Gesturing();
            if (match.RollProtest(verdict))
            {
                StartProtest(verdict.Call);
                phase = Phase.Protest;
            }
            else Finish();
        }

        void StartProtest(Call call)
        {
            protestProgress = 0;
            protestSeconds = stage.BeginProtest(call);
        }

        // 판정에 맞는 손동작
        void Gesturing()
        {
            stage.Pose(HighlightStage.Duration);
            stage.Look(position);
            if (reviewing) stage.HoldProtester();
            hands.Show(verdict.Card == Card.Red ? Gesture.RedCard
                : verdict.Card == Card.Yellow ? Gesture.YellowCard
                : verdict.Call == Call.PlayOn ? Gesture.PlayOn
                : verdict.Call == Call.Offside ? Gesture.ArmUp : Gesture.PointFoul);
        }

        void Finish()
        {
            lastMood = MoodText(match.Confirm().Mood);
            reviewing = false;
            phase = Phase.Reaction;
        }

        void Consult()
        {
            opinions = match.Consult();
            reviewing = true;
            card = verdict.Card;
            hands.Show(Gesture.None);
            stage.Pose(HighlightStage.Duration);
            stage.Look(position);
            stage.HoldProtester();
            phase = Phase.Deciding;
        }

        void OnGUI()
        {
            if (label == null) BuildStyles();
            // 1280x720 기준으로 그리고 화면 크기에 맞춰 늘린다. 16:9가 아닌 화면에서는 가운데에 둔다.
            float scale = Mathf.Min(Screen.width / 1280f, Screen.height / 720f);
            var offset = new Vector3((Screen.width - 1280f * scale) * 0.5f, (Screen.height - 720f * scale) * 0.5f, 0);
            GUI.matrix = Matrix4x4.TRS(offset, Quaternion.identity, new Vector3(scale, scale, 1));

            if (phase != Phase.Menu && phase != Phase.Report && phase != Phase.RunCompare && phase != Phase.Sequence) DrawStatus();
            if (phase == Phase.Sequence) DrawSequence();
            if (phase == Phase.Flow) DrawFlow();
            if (phase == Phase.RunCompare) DrawRunCompare();
            if (phase == Phase.Watching) DrawRefCam();

            switch (phase)
            {
                case Phase.Menu: DrawMenu(); break;
                case Phase.Positioning: if (!Cutting) DrawPositioning(); break;
                case Phase.Watching: DrawWatching(); break;
                case Phase.Deciding: DrawDeciding(); break;
                case Phase.Protest: DrawProtest(); break;
                case Phase.Reaction: DrawReaction(); break;
                case Phase.Report: DrawReport(); break;
            }
            DrawCut();   // 맨 위에 덮는다.
        }

        void BuildStyles()
        {
            var font = Font.CreateDynamicFontFromOSFont(new[] { "Malgun Gothic", "Apple SD Gothic Neo", "Arial" }, 20);
            label = new GUIStyle(GUI.skin.label) { font = font, fontSize = 20, wordWrap = true };
            label.normal.textColor = Color.white;
            title = new GUIStyle(label) { fontSize = 34, fontStyle = FontStyle.Bold };
            button = new GUIStyle(GUI.skin.button) { font = font, fontSize = 19, wordWrap = true };
            nameStyle = new GUIStyle(label) { fontSize = 24, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            centered = new GUIStyle(label) { fontSize = 26, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            box = new GUIStyle(GUI.skin.box);
            var dark = new Texture2D(1, 1);
            dark.SetPixel(0, 0, new Color(0, 0, 0, 0.88f));
            dark.Apply();
            box.normal.background = dark;
        }

        bool Button(string text, bool enabled = true)
        {
            bool before = GUI.enabled;
            GUI.enabled = before && enabled;
            bool clicked = GUILayout.Button(text, button, GUILayout.Height(44));
            GUI.enabled = before;
            return clicked;
        }

        void Panel(Rect rect, Action content)
        {
            GUI.Box(rect, GUIContent.none, box);
            GUILayout.BeginArea(new Rect(rect.x + 16, rect.y + 10, rect.width - 32, rect.height - 20));
            content();
            GUILayout.EndArea();
        }

        // 가상의 팀. 공격은 항상 빨강, 수비는 파랑이다.
        const string RedTeam = "홍룡 FC", BlueTeam = "청해 FC";

        // 팀 이름·유니폼 색·경기 시간
        void DrawScoreboard()
        {
            GUI.Box(new Rect(20, 14, 600, 96), GUIContent.none, box);
            Swatch(new Rect(36, 24, 14, 36), new Color(0.85f, 0.12f, 0.12f), Color.white);
            GUI.Label(new Rect(56, 24, 220, 36), RedTeam + SentOffText(Side.Attack), nameStyle);
            GUI.Label(new Rect(276, 24, 90, 36), flow.Home + " : " + flow.Away, nameStyle);
            GUI.Label(new Rect(366, 24, 220, 36), BlueTeam + SentOffText(Side.Defence), nameStyle);
            Swatch(new Rect(590, 24, 14, 36), new Color(0.12f, 0.28f, 0.85f), Color.black);

            // 장면 안에서 흐른 시간만큼 초가 올라가고, 다시 보기에서는 함께 되감긴다.
            float elapsed = phase == Phase.Positioning ? 0f
                : phase == Phase.Watching ? Mathf.Min(clock, HighlightStage.Duration) : HighlightStage.Duration;
            string time = flow.Clock;
            if (phase != Phase.Flow) time = (flow.Half == 1 ? "전반 " : "후반 ") + match.Current.Minute.ToString("00") + ":" + ((int)elapsed).ToString("00");
            if (phase == Phase.Watching && replaying) time += "  (다시 보기)";
            GUI.Label(new Rect(36, 66, 568, 36), time, nameStyle);
            // 교체를 한 번이라도 했으면 팀별 교체 수를 보여 준다.
            if (flow.HomeSubstitutes + flow.AwaySubstitutes > 0)
            {
                var before = nameStyle.alignment;
                nameStyle.alignment = TextAnchor.MiddleRight;
                GUI.Label(new Rect(300, 66, 300, 36), "교체 " + flow.HomeSubstitutes + " : " + flow.AwaySubstitutes, nameStyle);
                nameStyle.alignment = before;
            }
        }

        string SentOffText(Side side)
        {
            int count = match.SentOff(side);
            return count > 0 ? " (퇴장 " + count + ")" : "";
        }

        // 위는 상의 색, 아래는 하의 색
        static void Swatch(Rect rect, Color shirt, Color shorts)
        {
            var before = GUI.color;
            GUI.color = shirt;
            GUI.DrawTexture(new Rect(rect.x, rect.y, rect.width, rect.height * 0.65f), Texture2D.whiteTexture);
            GUI.color = shorts;
            GUI.DrawTexture(new Rect(rect.x, rect.y + rect.height * 0.65f, rect.width, rect.height * 0.35f), Texture2D.whiteTexture);
            GUI.color = before;
        }

        void DrawStatus()
        {
            DrawScoreboard();
            // 경기 중에는 수치를 보여 주지 않고 분위기만 알려 준다.
            Panel(new Rect(640, 14, 620, 96), () =>
            {
                GUILayout.Label(match.League.Name + "   장면 " + System.Math.Min(match.Index + 1, match.Scenarios.Count) + "/" + match.Scenarios.Count
                    + (match.StreamerMode ? "   [스트리머 모드]" : ""), label);
                GUILayout.Label("다시 보기 " + (match.StreamerMode ? "무제한" : match.ReplaysLeft.ToString()) + "   VAR " + match.VarLeft
                    + (lastMood == null ? "" : "   " + lastMood), label);
            });
        }

        // 중계 심판 카메라 느낌의 표시와 현장 콜 자막. 자막은 정답을 암시하지 않는다.
        void DrawRefCam()
        {
            Panel(new Rect(1090, 122, 170, 48), () => GUILayout.Label((Mathf.Repeat(Time.time, 1f) < 0.6f ? "● " : "   ") + (usingVar ? "VAR" : "REF CAM"), label));
            if (usingVar)
            {
                if (stage.OffsideScene)
                    Panel(new Rect(340, 126, 600, 48), () => GUILayout.Label("파랑: 마지막 수비수   빨강: 공격수 (패스 순간)", label));
                return;
            }

            var incident = match.Current.Incident;
            string call;
            if (clock < 0.8f) call = "「" + RedTeam + " 공격, 따라붙어」";
            else if (clock < HighlightStage.Moment - 0.2f)
                call = incident == Incident.Offside || incident == Incident.Onside ? "「패스 나온다, 라인 봐」"
                    : incident == Incident.Handball || incident == Incident.NaturalArm ? "「슈팅!」" : "「들어간다, 들어간다」";
            else if (clock < HighlightStage.Moment + 0.25f) return;
            else call = "「심판!!」";

            GUI.Box(new Rect(440, 556, 400, 46), GUIContent.none, box);
            GUI.Label(new Rect(440, 556, 400, 46), call, centered);
        }

        void DrawMenu()
        {
            Panel(new Rect(340, 70, 600, 590), () =>
            {
                GUILayout.Label("심판의 눈", title);
                GUILayout.Label("한 경기(약 12분)를 맡아 판정하세요. 평점을 넘기면 상위 리그가 열립니다.", label);
                GUILayout.Space(12);
                for (int i = 0; i < League.All.Length; i++)
                {
                    var league = League.All[i];
                    bool open = i <= unlocked || streamerMode;
                    if (Button((open ? "" : "[잠김] ") + league.Name + "  (통과 평점 " + league.PassRating + ")", open)) StartMatch(i);
                }
                GUILayout.Space(12);
                if (Button(streamerMode ? "스트리머 모드: 켜짐 (일시정지·무제한 다시 보기·전체 리그)" : "스트리머 모드: 꺼짐"))
                    streamerMode = !streamerMode;
                if (Button("연속 장면 (시범): 태클 → 역습 → 득점")) StartSequence();
                if (Button("달리기 유형 비교"))
                {
                    compareTime = 0;
                    phase = Phase.RunCompare;
                }
                // 편집기에서는 종료가 동작하지 않으므로 실행 파일에서만 보인다.
                if (!Application.isEditor && Button("게임 종료")) Application.Quit();
            });
        }

        void DrawRunCompare()
        {
            Panel(new Rect(190, 20, 900, 76), () =>
                GUILayout.Label("앞: " + RunStyle.Patter.Name + " (빨강 9번)      뒤: " + RunStyle.Strider.Name + " (파랑 4번)      속도 " + compareSpeed + "m/s", label));
            Panel(new Rect(190, 626, 900, 70), () =>
            {
                GUILayout.BeginHorizontal();
                if (Button("조깅 4m/s")) compareSpeed = 4f;
                if (Button("전력 질주 7.5m/s")) compareSpeed = RunStyle.SprintSpeed;
                if (Button(compareRate < 1f ? "보통 속도로 보기" : "슬로모션으로 보기")) compareRate = compareRate < 1f ? 1f : 0.25f;
                if (Button("메뉴로"))
                {
                    stage.Load(new Scenario { Incident = Incident.CleanTackle, InBox = true }, 1);
                    stage.Pose(1.2f);
                    stage.Look(Position.Far);
                    phase = Phase.Menu;
                }
                GUILayout.EndHorizontal();
            });
        }

        void DrawPositioning()
        {
            Panel(new Rect(190, 520, 900, 180), () =>
            {
                GUILayout.Label(match.Current.Commentary + CardNote(), label);
                GUILayout.Label("어디에서 지켜보겠습니까?", label);
                GUILayout.BeginHorizontal();
                // 선수들이 자리를 잡은 뒤에 고른다.
                bool ready = arrivalTime >= stage.ArrivalSeconds;
                if (Button("공격수 뒤에서", ready)) Choose(Position.Behind);
                if (Button("측면에서", ready)) Choose(Position.Side);
                if (Button("멀리 대각선에서", ready)) Choose(Position.Far);
                GUILayout.EndHorizontal();
            });
        }

        // 앞서 내가 경고를 준 선수는 기록을 알 수 있다. 정답은 암시하지 않는다.
        string CardNote()
        {
            int yellows = match.YellowsNow;
            if (yellows <= 0) return "";
            var side = match.Current.Offender;
            string who = TeamName(side) + " " + match.NumberOf(side) + "번";
            return "\n(기록: " + who + " 선수는 이미 경고 " + yellows + "회)";
        }

        void Choose(Position chosen)
        {
            position = chosen;
            usingVar = false;
            Play(1f, false);
        }

        void DrawWatching()
        {
            // 일시정지는 스트리머 모드 전용
            if (!match.StreamerMode) return;
            Panel(new Rect(390, 620, 500, 76), () =>
            {
                GUILayout.BeginHorizontal();
                if (Button(paused ? "계속 재생" : "일시정지")) paused = !paused;
                if (Button("속도 x" + speed.ToString("0.##"))) speed = speed > 0.5f ? 0.5f : speed > 0.25f ? 0.25f : 1f;
                GUILayout.EndHorizontal();
            });
        }

        void DrawDeciding()
        {
            Panel(reviewing ? new Rect(140, 390, 1000, 316) : new Rect(140, 470, 1000, 232), () =>
            {
                string inBox = match.Current.InBox ? " — 페널티 지역 안" : "";
                if (reviewing)
                {
                    GUILayout.Label("무전 — 부심: \"" + OpinionText(opinions[0]) + "\"", label);
                    GUILayout.Label("무전 — 대기심: \"" + OpinionText(opinions[1]) + "\"", label);
                    GUILayout.Label("처음 판정: " + CallName(verdict.OriginalCall) + " / " + CardName(verdict.OriginalCard)
                        + "   최종 판정을 내리세요" + inBox, label);
                }
                else
                {
                    string timer = match.League.DecisionSeconds > 0 && !match.StreamerMode ? "  (남은 시간 " + Mathf.CeilToInt(timeLeft) + "초)" : "";
                    GUILayout.Label("판정하세요" + inBox + timer + CardNote().Replace("\n", "  "), label);
                }
                GUILayout.BeginHorizontal();
                GUILayout.Label("카드:", label, GUILayout.Width(60));
                if (Button(card == Card.None ? "● 없음" : "없음")) card = Card.None;
                if (Button(card == Card.Yellow ? "● 경고" : "경고")) card = Card.Yellow;
                if (Button(card == Card.Red ? "● 퇴장" : "퇴장")) card = Card.Red;
                GUILayout.EndHorizontal();
                GUILayout.BeginHorizontal();
                if (Button("계속 진행")) Decide(Call.PlayOn, false);
                if (Button(match.Current.InBox ? "파울 (페널티킥)" : "파울")) Decide(Call.Foul, false);
                if (Button("시뮬레이션 (다이빙)")) Decide(Call.Simulation, false);
                if (Button("오프사이드")) Decide(Call.Offside, false);
                GUILayout.EndHorizontal();
                GUILayout.BeginHorizontal();
                if (reviewing)
                {
                    // 상의 중의 다시 보기는 횟수를 쓰지 않는다.
                    if (Button("슬로모션 다시 보기")) Play(0.35f, true);
                    if (Button("보통 속도 다시 보기")) Play(1f, true);
                }
                else
                {
                    bool canReplay = match.StreamerMode || match.ReplaysLeft > 0;
                    if (Button("슬로모션 다시 보기", canReplay) && match.TryReplay()) Play(0.35f, true);
                }
                if (match.League.VarChecks > 0 && Button("VAR 확인", match.VarLeft > 0) && match.TryVar())
                {
                    usingVar = true;
                    Play(0.35f, true);
                }
                GUILayout.EndHorizontal();
            });
        }

        // 판정으로 이득을 본 쪽과 손해를 본 쪽의 응원석 반응. 정답과는 무관하다.
        string FansText()
        {
            bool attack = verdict.Favoured == Side.Attack;
            string happy = attack ? RedTeam : BlueTeam, upset = attack ? BlueTeam : RedTeam;
            string call = verdict.Call == Call.Foul ? (match.Current.InBox ? "페널티킥!" : "파울!")
                : verdict.Call == Call.Offside ? "오프사이드!"
                : verdict.Call == Call.Simulation ? "시뮬레이션!" : "계속 진행!";
            return call + "  " + happy + " 응원석은 환호, " + upset + " 응원석은 좌절합니다.";
        }

        void DrawProtest()
        {
            Panel(new Rect(140, 122, 930, 48), () => GUILayout.Label(FansText(), label));
            if (protestProgress < 1f) return;
            Panel(new Rect(140, 540, 1000, 160), () =>
            {
                // 항의 선수를 고르는 규칙(HighlightStage.PoseProtest)과 같아야 한다.
                string team = verdict.Favoured == Side.Attack ? BlueTeam : RedTeam;
                GUILayout.Label(team + "의 " + TemperName(match.Current.Protester) + "가 동료들과 다가옵니다.", label);
                GUILayout.Label("\"심판님, 다시 한번 확인해 주세요!\"", label);
                GUILayout.BeginHorizontal();
                if (Button("부심과 무전으로 다시 판단한다")) Consult();
                if (Button("판정을 유지하고 경기 진행")) Finish();
                GUILayout.EndHorizontal();
            });
        }

        void DrawReaction()
        {
            Panel(new Rect(190, 520, 900, 180), () =>
            {
                GUILayout.Label((verdict.Changed ? "판정 번복!  " : verdict.Reviewed ? "판정 유지.  " : "") + FansText(), label);
                GUILayout.Label(lastMood, title);
                if (Button("경기 계속")) Continue();
            });
        }

        void DrawReport()
        {
            Panel(new Rect(190, 40, 900, 640), () =>
            {
                GUILayout.Label("심판 평가 보고서", title);
                GUILayout.Label(RedTeam + " " + flow.Home + " : " + flow.Away + " " + BlueTeam, label);
                GUILayout.Label("판정 정확도 " + match.Accuracy + "   경기 통제 " + match.Control + "   평점 " + match.Rating
                    + " / 통과 " + match.League.PassRating, label);
                GUILayout.Label(match.Promoted ? "통과! 다음 단계에 도전할 수 있습니다." : "통과하지 못했습니다. 다시 도전하세요.", label);
                GUILayout.Label("스로인·코너킥·골킥 판정 " + flow.OutCorrect + " / " + flow.OutCalls + " 정확 (평점에는 넣지 않음)", label);
                if (flow.HomeSubstitutes + flow.AwaySubstitutes > 0)
                    GUILayout.Label("부상 교체 " + RedTeam + " " + flow.HomeSubstitutes + "명, " + BlueTeam + " " + flow.AwaySubstitutes + "명", label);
                GUILayout.Label("경기 중 몸싸움 판정 " + flow.ChallengeCorrect + " / " + flow.ChallengeCalls + " 정확 (평점에는 넣지 않음)", label);
                var items = new List<KeyValuePair<string, GUIStyle>>();
                foreach (var v in match.Verdicts)
                {
                    items.Add(new KeyValuePair<string, GUIStyle>(v.Scenario.Minute + "분  " + (v.Score == 100 ? "[정확]" : v.CallCorrect ? "[카드 오류]" : "[오심]")
                        + "  실제: " + IncidentName(v.Scenario.Incident)
                        + "\n      정답 " + CallName(v.Scenario.CorrectCall) + " / " + CardName(v.CorrectCard) + (v.PriorYellows > 0 && v.CorrectCard != v.Scenario.CorrectCard ? " (경고 누적)" : "")
                        + "    내 판정 " + CallName(v.Call) + " / " + CardName(v.Card) + (v.TimedOut ? " (시간 초과)" : "")
                        + (v.Changed ? "\n      (번복 전 " + CallName(v.OriginalCall) + " / " + CardName(v.OriginalCard) + ")" : ""), label));
                }
                if (flow.ChallengeLog.Count > 0)
                {
                    items.Add(new KeyValuePair<string, GUIStyle>("경기 중 몸싸움 판정", title));
                    foreach (var c in flow.ChallengeLog) items.Add(new KeyValuePair<string, GUIStyle>(ChallengeLine(c), label));
                }
                string position = DrawReportList(items, flow.HomeSubstitutes + flow.AwaySubstitutes > 0 ? 300 : 335);
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("▲", button, GUILayout.Width(70), GUILayout.Height(44))) reportTop--;
                if (GUILayout.Button("▼", button, GUILayout.Width(70), GUILayout.Height(44))) reportTop++;
                GUILayout.Label(position, label, GUILayout.Width(340));
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("메뉴로", button, GUILayout.Width(260), GUILayout.Height(44)))
                {
                    stage.SetSentOff(0, 0);
                    phase = Phase.Menu;
                }
                GUILayout.EndHorizontal();
            });
        }

        // 보고서 목록은 항목 단위로 넘긴다. 항목이 패널 가장자리에서 반쯤 잘려 보이지 않게 한다.
        string DrawReportList(List<KeyValuePair<string, GUIStyle>> items, float height)
        {
            int n = items.Count;
            var heights = new float[n];
            for (int i = 0; i < n; i++)
                heights[i] = Mathf.Ceil(items[i].Value.CalcHeight(new GUIContent(items[i].Key), 850f)) + 2f;

            // 마지막 항목까지 한 화면에 들어오는 가장 앞 위치
            int maxTop = n;
            float used = 0f;
            while (maxTop > 0 && used + heights[maxTop - 1] <= height) { maxTop--; used += heights[maxTop]; }

            var e = Event.current;
            if (e.type == EventType.ScrollWheel)
            {
                reportTop += e.delta.y > 0f ? 1 : -1;
                e.Use();
            }
            reportTop = Mathf.Clamp(reportTop, 0, maxTop);

            GUILayout.BeginVertical(GUILayout.Height(height));
            int first = reportTop, shown = 0;
            used = 0f;
            for (int i = first; i < n; i++)
            {
                if (shown > 0 && used + heights[i] > height) break;
                GUILayout.Label(items[i].Key, items[i].Value, GUILayout.Height(heights[i]));
                used += heights[i];
                shown++;
            }
            GUILayout.EndVertical();
            if (n == 0) return "";
            return (first + 1) + "–" + (first + shown) + " / " + n + (maxTop > 0 ? "  (마우스 휠로 이동)" : "");
        }

        static string MoodText(Mood mood)
        {
            return mood == Mood.Cheer ? "관중이 환호합니다."
                : mood == Mood.Murmur ? "관중이 술렁입니다." : "관중이 흥분하기 시작합니다.";
        }

        string OpinionText(Call call)
        {
            var incident = match.Current.Incident;
            bool arm = incident == Incident.Handball || incident == Incident.NaturalArm;
            switch (call)
            {
                case Call.Foul: return arm ? "핸드볼 반칙으로 보였습니다." : "파울로 보였습니다.";
                case Call.Simulation: return "접촉 없이 넘어진 것 같습니다.";
                case Call.Offside: return "오프사이드로 보였습니다.";
                default: return "반칙은 아닌 것 같습니다.";
            }
        }

        static string TemperName(Temper t)
        {
            switch (t)
            {
                case Temper.Hothead: return "다혈질 선수";
                case Temper.Veteran: return "베테랑 선수";
                case Temper.Actor: return "몸짓이 큰 선수";
                default: return "평소 차분한 선수";
            }
        }

        static string IncidentName(Incident i)
        {
            switch (i)
            {
                case Incident.FoulTackle: return "발에 걸린 태클";
                case Incident.CleanTackle: return "공만 건드린 태클";
                case Incident.Dive: return "접촉 없이 넘어짐";
                case Incident.Handball: return "벌린 팔에 맞음";
                case Incident.NaturalArm: return "몸에 붙인 팔에 맞음";
                case Incident.Offside: return "패스 순간 앞서 있었음";
                default: return "패스 순간 뒤에 있었음";
            }
        }

        static string CallName(Call c)
        {
            switch (c)
            {
                case Call.Foul: return "파울";
                case Call.Simulation: return "시뮬레이션";
                case Call.Offside: return "오프사이드";
                default: return "계속 진행";
            }
        }

        static string ChallengeLine(MatchFlow.ChallengeRecord c)
        {
            string kind = c.Kind == DuelKind.Slide ? "슬라이딩" : c.Kind == DuelKind.Shoulder ? "어깨 싸움" : "몸싸움";
            string team = c.Team == Side.Attack ? "홍룡 FC" : "청해 FC";
            string truth = c.Foul ? "파울 / " + CardName(c.CorrectCard) + (c.Accumulated ? " (경고 누적)" : "") : "정상";
            string mine = c.Call ? "파울 / " + CardName(c.Card) : "정상";
            string result = c.Dismissed ? "  → " + team + " 선수 퇴장" : "";
            return c.Clock + "  " + (c.Right ? "[정확]" : c.Call == c.Foul ? "[카드 오류]" : "[오심]") + "  " + team + " " + kind
                + "\n      정답 " + truth + "    내 판정 " + mine + result;
        }

        static string CardName(Card c)
        {
            return c == Card.Red ? "퇴장" : c == Card.Yellow ? "경고" : "카드 없음";
        }
    }
}
