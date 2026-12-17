// Unity 없이 규칙을 검증하는 콘솔 테스트. Assets 밖에 두어 Unity가 컴파일하지 않는다.
using System;
using RefereeGame.Core;

static class CoreTests
{
    static int failures;

    // 한 팀이 좌우로 벌린 폭
    static float Width(PlayFrame f, int from)
    {
        float min = float.MaxValue, max = float.MinValue;
        for (int i = from; i < from + 10; i++)
        {
            min = Math.Min(min, f.Players[i].X);
            max = Math.Max(max, f.Players[i].X);
        }
        return max - min;
    }

    static void Check(bool ok, string name)
    {
        if (!ok) failures++;
        Console.WriteLine((ok ? "PASS " : "FAIL ") + name);
    }

    static int Main()
    {
        bool counts = true, minutes = true, youth = true, range = true;
        for (int seed = 0; seed < 500; seed++)
        {
            for (int league = 0; league < League.All.Length; league++)
            {
                var m = new MatchSession(league, false, seed);
                counts &= m.Scenarios.Count == League.All[league].Highlights;
                foreach (var s in m.Scenarios)
                {
                    minutes &= s.Minute >= 1 && s.Minute <= 90 && s.Margin > 0;
                    if (league == 0) youth &= s.Incident != Incident.Dive && s.CorrectCard == Card.None;
                }
                while (!m.Finished)
                {
                    var v = m.Decide(Call.Foul, Card.Red);
                    if (m.RollProtest(v)) { m.Consult(); m.Revise(Call.PlayOn, Card.None); }
                    m.Confirm();
                    m.TryReplay();
                    m.TryVar();
                    range &= m.Control >= 0 && m.Control <= 100 && m.Crowd >= 0 && m.Crowd <= 100;
                    m.Next();
                }
            }
        }
        Check(counts, "리그별 하이라이트 수");
        Check(minutes, "경기 시간과 연출 간격 범위");
        Check(youth, "유소년 리그에는 다이빙과 카드 상황이 없음");
        Check(range, "통제·압박 수치가 0~100 유지");

        var perfect = new MatchSession(2, false, 7);
        while (!perfect.Finished) { perfect.Decide(perfect.Current.CorrectCall, perfect.CorrectCardNow); perfect.Confirm(); perfect.Next(); }
        Check(perfect.Accuracy == 100 && perfect.Promoted, "모두 정답이면 승격");

        var wrong = new MatchSession(0, false, 7);
        while (!wrong.Finished)
        {
            wrong.Decide(wrong.Current.CorrectCall == Call.PlayOn ? Call.Foul : Call.PlayOn, Card.None);
            wrong.Confirm();
            wrong.Next();
        }
        Check(wrong.Accuracy == 0 && !wrong.Promoted, "모두 오심이면 승격 실패");

        var limited = new MatchSession(2, false, 1);
        Check(limited.TryReplay() && !limited.TryReplay(), "프로 리그 다시 보기 1회 제한");
        Check(limited.TryVar() && !limited.TryVar(), "프로 리그 VAR 1회 제한");

        var streamer = new MatchSession(2, true, 1);
        Check(streamer.TryReplay() && streamer.TryReplay() && streamer.TryReplay(), "스트리머 모드 다시 보기 무제한");

        var dive = new Scenario { Incident = Incident.Dive };
        Check(dive.CorrectCall == Call.Simulation && dive.CorrectCard == Card.Yellow, "다이빙은 시뮬레이션 경고");
        var violent = new Scenario { Incident = Incident.FoulTackle, Severity = Severity.Excessive };
        Check(violent.CorrectCard == Card.Red, "과도한 힘의 태클은 퇴장");

        // 경고 누적: 같은 선수가 또 경고감이면 두 번째 경고로 퇴장
        var reckless = new Scenario { Incident = Incident.FoulTackle, Severity = Severity.Reckless };
        Check(reckless.CardFor(0) == Card.Yellow && reckless.CardFor(1) == Card.Red, "두 번째 경고는 퇴장");
        var careless = new Scenario { Incident = Incident.FoulTackle, Severity = Severity.Careless };
        Check(careless.CardFor(1) == Card.None && violent.CardFor(1) == Card.Red, "가벼운 파울은 카드 없음, 퇴장감은 그대로");
        Check(dive.Offender == Side.Attack && reckless.Offender == Side.Defence, "다이빙은 공격수, 태클은 수비수가 카드 대상");
        {
            // 레벨 2에는 다이빙·태클이 모두 나온다. 경고를 줄 때마다 같은 선수의 다음 정답이 퇴장으로 바뀌는지 본다.
            bool sawSecond = false, consistent = true;
            for (int seed = 1; seed <= 400 && !sawSecond; seed++)
            {
                var session = new MatchSession(3, false, seed);
                var yellowGiven = new int[2];
                while (!session.Finished)
                {
                    var s = session.Current;
                    int before = s.CardsApply ? yellowGiven[(int)s.Offender] : 0;
                    consistent &= session.YellowsNow == before;
                    var card = session.CorrectCardNow;
                    if (s.CardsApply && s.CorrectCard == Card.Yellow && before > 0) { sawSecond = true; consistent &= card == Card.Red; }
                    session.Decide(s.CorrectCall, card);
                    if (s.CardsApply && card == Card.Yellow) yellowGiven[(int)s.Offender]++;
                    if (s.CardsApply && card == Card.Red) yellowGiven[(int)s.Offender] = 0;   // 다음 선수는 새로 센다
                    session.Confirm();
                    session.Next();
                }
                consistent &= session.Accuracy == 100;
            }
            Check(sawSecond, "경고 누적 상황이 실제로 나옴");
            Check(consistent, "경고 누적을 따라가면 계속 만점");
        }

        // 퇴장: 번호가 바뀌고, 카드는 선언한 내용(파울/시뮬레이션)의 선수에게 간다.
        var off = new MatchSession(2, false, 5);
        Check(off.NumberOf(Side.Defence) == 4 && off.NumberOf(Side.Attack) == 9, "처음 카드 대상 번호");
        Action<Call, Card> give = (call, card) => { off.Decide(call, card); off.Confirm(); off.Next(); };
        give(Call.Foul, Card.Yellow);
        Check(off.SentOff(Side.Defence) == 0, "경고 한 번은 퇴장이 아님");
        give(Call.Foul, Card.Yellow);
        Check(off.SentOff(Side.Defence) == 1 && off.NumberOf(Side.Defence) == 10, "경고 두 번이면 퇴장하고 번호가 바뀜");
        give(Call.Simulation, Card.Red);
        Check(off.SentOff(Side.Attack) == 1 && off.SentOff(Side.Defence) == 1 && off.NumberOf(Side.Attack) == 8, "시뮬레이션 카드는 공격수에게");
        for (int i = 0; i < 5; i++) give(Call.Foul, Card.Red);
        Check(off.SentOff(Side.Defence) == 3, "교체할 선수가 있는 3명까지만 셈");

        {
            // 퇴장 뒤의 일반 진행: 빠진 선수는 멈춰 있고 공을 갖지 않는다.
            var start = new float[OpenPlaySim.Count, 2];
            for (int i = 0; i < OpenPlaySim.Count; i++) { start[i, 0] = i % 10 * 3 - 12; start[i, 1] = i < 10 ? -3 - i % 3 * 4 : 3 + i % 3 * 4; }
            var short10 = new OpenPlaySim(Tactic.Of(Side.Attack), Tactic.Of(Side.Defence), start, 8);
            var early = short10.At(2f);
            short10.SendOff(early.Holder);
            short10.SendOff(19);
            int gone = early.Holder;
            var parked = short10.At(3f);
            bool away = true;
            for (float t = 3f; t < 90f; t += 0.1f)
            {
                var f = short10.At(t);
                away &= f.Holder != gone && f.Holder != 19 && f.Players[gone].Absent && f.Players[19].Absent
                    && f.Players[19].X == parked.Players[19].X && f.Players[19].Speed == 0;
            }
            Check(away, "퇴장 선수는 공을 갖지도 움직이지도 않음");
            Check(short10.At(2f).Players[gone].X == early.Players[gone].X, "퇴장 전 시각의 장면은 그대로");
        }

        {
            // 골키퍼: 자기 골문 앞에 머물며 부드럽게 움직인다.
            var start = new float[OpenPlaySim.Count, 2];
            for (int i = 0; i < OpenPlaySim.Count; i++) { start[i, 0] = i % 10 * 3 - 12; start[i, 1] = i < 10 ? -3 - i % 3 * 4 : 3 + i % 3 * 4; }
            var play = new OpenPlaySim(Tactic.Of(Side.Attack), Tactic.Of(Side.Defence), start, 8);
            bool inGoal = true, gentle = true, stepped = false;
            foreach (var side in new[] { Side.Attack, Side.Defence })
            {
                float sign = side == Side.Attack ? -1f : 1f, lastX = 0, lastZ = 0, firstZ = 0;
                for (int step = 0; step < 1800; step++)
                {
                    float x, z;
                    play.Keeper(side, step * 0.05f, out x, out z);
                    inGoal &= Math.Abs(x) <= 3f && z * sign <= OpenPlaySim.GoalZ - 0.8f + 0.01f && z * sign >= OpenPlaySim.GoalZ - 5.01f;
                    if (step > 0) gentle &= Math.Abs(x - lastX) < 0.4f && Math.Abs(z - lastZ) < 0.4f;
                    else firstZ = z;
                    stepped |= Math.Abs(z - firstZ) > 1f;
                    lastX = x;
                    lastZ = z;
                }
            }
            Check(inGoal, "골키퍼는 자기 골문 앞에 머묾");
            Check(gentle && stepped, "골키퍼는 공에 따라 부드럽게 움직임");
        }

        var review = new MatchSession(0, false, 3);
        var truth = review.Current.CorrectCall;
        var mistake = truth == Call.PlayOn ? Call.Foul : Call.PlayOn;
        review.Decide(mistake, Card.None);
        Check(review.Control == 70 && review.Verdicts.Count == 0, "확정 전에는 수치가 변하지 않음");
        Check(review.Consult().Length == 2, "무전 의견은 두 개");
        review.Revise(truth, review.CorrectCardNow);
        var revised = review.Confirm();
        Check(revised.Changed && revised.OriginalCall == mistake && revised.Score == 100 && revised.Mood == Mood.Cheer, "번복한 최종 판정으로 채점");

        var moods = new MatchSession(0, false, 3);
        moods.Decide(moods.Current.CorrectCall, Card.Red);
        Check(moods.Confirm().Mood == Mood.Murmur, "카드만 틀리면 술렁임");
        moods.Next();
        moods.Decide(moods.Current.CorrectCall == Call.PlayOn ? Call.Foul : Call.PlayOn, Card.None);
        Check(moods.Confirm().Mood == Mood.Angry, "오심이면 흥분");

        var penalty = new Verdict { Scenario = new Scenario { Incident = Incident.CleanTackle, InBox = true }, Call = Call.Foul };
        bool always = true;
        for (int i = 0; i < 100; i++) always &= moods.RollProtest(penalty);
        Check(always && penalty.Favoured == Side.Attack, "페널티킥 선언에는 항상 항의하고 공격 팀이 이득");

        var live = new PlaySequence(1);
        Check(!live.CallFoul(1f) && !live.CallFoul(3.5f), "파울 선택지는 접촉 순간에만");
        live.Advance(PlaySequence.EndTime);
        Check(live.AfterGoal && live.GoalCounts, "누르지 않으면 노파울로 득점까지 진행");

        var called = new PlaySequence(1);
        called.CallFoul(2f);
        called.Advance(PlaySequence.StopTime);
        Check(called.Step == Step.CardChoice && !called.GoalCounts, "파울 선언 뒤에는 카드 선택");

        int protests = 0, whistle = 0;
        bool cancelled = false;
        for (int seed = 0; seed < 200; seed++)
        {
            var s = new PlaySequence(seed);
            s.Advance(PlaySequence.EndTime);
            if (s.Step == Step.Protest)
            {
                protests++;
                s.Consult();
                s.FinalDecision(true, Card.Yellow);
                cancelled |= !s.GoalCounts && s.Card == Card.Yellow;
            }
            var w = new PlaySequence(seed);
            w.CallFoul(2f);
            w.Advance(PlaySequence.StopTime);
            w.ChooseCard(Card.None);
            if (w.Step == Step.Protest) whistle++;
        }
        Check(cancelled, "상의 뒤 득점 취소 가능");
        Check(protests < 200 && whistle > 0 && protests > whistle, "항의는 항상은 아니며 득점 상황에서 더 잦음");

        var kick = new PlaySequence(3);
        Check(!kick.CanTakeFreeKick, "판정 전에는 프리킥 불가");
        kick.CallFoul(2f);
        kick.Advance(PlaySequence.StopTime);
        kick.ChooseCard(Card.Yellow);
        if (kick.Step == Step.Protest) kick.Keep();
        kick.SetUpFreeKick();
        kick.Whistle();
        Check(kick.Step == Step.Resumed && !kick.GoalCounts && kick.Card == Card.Yellow, "파울 확정 뒤 프리킥으로 재개");
        var open = new PlaySequence(3);
        open.Advance(PlaySequence.EndTime);
        if (open.Step == Step.Protest) open.Keep();
        Check(!open.CanTakeFreeKick, "노파울 득점은 프리킥 없음");

        bool order = true, ends = true, length = true, goals = false;
        for (int seed = 0; seed < 300; seed++)
            for (int league = 0; league < League.All.Length; league++)
            {
                var session = new MatchSession(league, false, seed);
                var flow = new MatchFlow(session, seed);
                float last = 0, seconds = 90f;
                int scenes = 0, steps = 0;
                while (flow.Stage != Stage.FullTime && steps++ < 2000)
                {
                    order &= flow.Minute >= last - 0.001f || flow.Stage == Stage.Kickoff;
                    last = flow.Minute;
                    switch (flow.Stage)
                    {
                        case Stage.Intro: flow.CallCaptains(); break;
                        case Stage.CoinToss: flow.TossCoin(); flow.TakePositions(); break;
                        case Stage.Kickoff:
                        case Stage.HalfWhistle: flow.Whistle(); break;
                        case Stage.Goal: flow.ConfirmGoal(); break;
                        case Stage.Penalty: flow.TakePenalty(); break;
                        case Stage.Out: seconds += 8f; flow.JudgeOut(flow.Out.Correct); break;
                        case Stage.OpenPlay: seconds += 1f; flow.Tick(1f); break;
                        case Stage.HalfTime: flow.StartSecondHalf(); last = 0; break;
                        case Stage.Scene:
                            order &= (session.Current.Minute <= 45) == (flow.Half == 1);
                            seconds += MatchFlow.SceneSeconds;
                            scenes++;
                            session.Decide(session.Current.CorrectCall, session.CorrectCardNow);
                            flow.ResolveScene(session.Confirm());
                            break;
                    }
                }
                ends &= flow.Stage == Stage.FullTime && scenes == session.Scenarios.Count && flow.Added >= 1;
                length &= seconds >= 600f && seconds <= 900f;
                goals |= flow.Home > 0 && flow.Away > 0;
            }
        Check(order, "전후반에 맞는 장면과 되돌아가지 않는 시계");
        Check(ends, "모든 장면을 거쳐 경기 종료");
        Check(length, "예상 경기 길이 10~15분");
        Check(goals, "양 팀 득점이 점수에 반영");

        bool toss = true, retake = true, swap = true;
        int encroached = 0;
        for (int seed = 0; seed < 300; seed++)
        {
            var flow = new MatchFlow(new MatchSession(0, false, seed), seed);
            flow.CallCaptains();
            bool early = false;
            try { flow.TakePositions(); } catch (InvalidOperationException) { early = true; }
            flow.TossCoin();
            bool twice = false;
            try { flow.TossCoin(); } catch (InvalidOperationException) { twice = true; }
            toss &= early && twice;
            flow.TakePositions();
            var first = flow.KickoffTeam;
            toss &= first == (flow.WinnerTakesKickoff ? flow.TossWinner : first) && (flow.WinnerTakesKickoff || first != flow.TossWinner);
            if (flow.Encroaching)
            {
                encroached++;
                flow.Whistle();
                retake &= flow.Stage == Stage.Kickoff && !flow.Encroaching;
            }
            flow.Whistle();
            retake &= flow.Stage == Stage.OpenPlay;
            int steps = 0;
            while (flow.Stage != Stage.HalfTime && steps++ < 100)
            {
                if (flow.Stage == Stage.OpenPlay) flow.Tick(flow.BridgeSeconds);
                else if (flow.Stage == Stage.HalfWhistle || flow.Stage == Stage.Kickoff) flow.Whistle();
                else if (flow.Stage == Stage.Goal) flow.ConfirmGoal();
                else if (flow.Stage == Stage.Out) flow.JudgeOut(flow.Out.Correct);
                else if (flow.Stage == Stage.Penalty) flow.TakePenalty();
                else
                {
                    var s = flow.Session;
                    s.Decide(s.Current.CorrectCall, s.CorrectCardNow);
                    flow.ResolveScene(s.Confirm());
                }
            }
            flow.StartSecondHalf();
            swap &= flow.KickoffTeam != first;
        }
        Check(toss, "동전은 한 번 던진 뒤에 배치, 결과대로 킥오프 팀 결정");
        Check(retake && encroached > 0 && encroached < 300, "위치 위반 상태의 휘슬은 킥오프를 다시 함");
        Check(swap, "후반 킥오프는 반대 팀");

        bool restart = true, clockKept = true;
        int homeGoals = 0, awayGoals = 0;
        for (int seed = 0; seed < 300; seed++)
        {
            var flow = new MatchFlow(new MatchSession(0, false, seed), seed);
            int steps = 0;
            while (flow.Stage != Stage.FullTime && steps++ < 2000)
            {
                if (flow.Stage == Stage.Intro) flow.CallCaptains();
                else if (flow.Stage == Stage.CoinToss) { flow.TossCoin(); flow.TakePositions(); }
                else if (flow.Stage == Stage.Kickoff || flow.Stage == Stage.HalfWhistle) flow.Whistle();
                else if (flow.Stage == Stage.OpenPlay) flow.Tick(1f);
                else if (flow.Stage == Stage.HalfTime) flow.StartSecondHalf();
                else if (flow.Stage == Stage.Out) flow.JudgeOut(flow.Out.Correct);
                else if (flow.Stage == Stage.Scene)
                {
                    var s = flow.Session;
                    s.Decide(Call.Foul, Card.None);
                    flow.ResolveScene(s.Confirm());
                }
                else if (flow.Stage == Stage.Penalty) flow.TakePenalty();
                else
                {
                    if (flow.Scorer == Side.Attack) homeGoals++;
                    else awayGoals++;
                    var conceding = flow.Scorer == Side.Attack ? Side.Defence : Side.Attack;
                    float minute = flow.Minute;
                    int scenes = flow.Session.Index;
                    flow.ConfirmGoal();
                    restart &= flow.Stage == Stage.Kickoff && flow.KickoffTeam == conceding;
                    clockKept &= Math.Abs(flow.Minute - minute) < 0.001f;
                    if (flow.Encroaching) flow.Whistle();
                    flow.Whistle();
                    restart &= flow.Stage == Stage.OpenPlay && !flow.AfterGoal && flow.Session.Index == scenes;
                    clockKept &= Math.Abs(flow.Minute - minute) < 0.001f;
                }
            }
            restart &= flow.Stage == Stage.FullTime;
        }
        Check(restart && homeGoals > 0 && awayGoals > 0, "득점 뒤 실점 팀이 재킥오프하고 경기가 이어짐");
        Check(clockKept, "득점과 재킥오프 동안 시계 유지");

        // 페널티킥: 파울 선언 뒤에는 차기 전까지 점수가 그대로이고, 찬 결과가 반영된다.
        bool penaltyRules = true;
        int penaltyIn = 0, penaltyOut = 0;
        for (int seed = 0; seed < 600; seed++)
        {
            var match = new MatchSession(0, false, seed);
            var game = new MatchFlow(match, seed);
            game.CallCaptains(); game.TossCoin(); game.TakePositions();
            if (game.Encroaching) game.Whistle();
            game.Whistle();
            int guard = 0;
            while (game.Stage != Stage.Scene && guard++ < 200)
            {
                if (game.Stage == Stage.OpenPlay) game.Tick(1f);
                else if (game.Stage == Stage.Out) game.JudgeOut(game.Out.Correct);
                else if (game.Stage == Stage.Goal) game.ConfirmGoal();
                else if (game.Stage == Stage.Kickoff) game.Whistle();
                else break;
            }
            if (game.Stage != Stage.Scene || !match.Current.InBox) continue;
            int before = game.Home;
            match.Decide(Call.Foul, Card.None);
            game.ResolveScene(match.Confirm());
            penaltyRules &= game.Stage == Stage.Penalty && game.Home == before;
            game.TakePenalty();
            if (game.PenaltyScored) { penaltyIn++; penaltyRules &= game.Stage == Stage.Goal && game.Home == before + 1; }
            else { penaltyOut++; penaltyRules &= game.Stage == Stage.OpenPlay && game.Home == before; }
        }
        Check(penaltyRules && penaltyIn > penaltyOut && penaltyOut > 0, "페널티킥은 찬 뒤에 결과가 반영됨");

        var touch = new OutOfPlay { Kicker = Side.Attack };
        bool rules = touch.Correct == Restart.AwayThrow;
        touch.Deflected = true;
        rules &= touch.Correct == Restart.HomeThrow;
        var line = new OutOfPlay { GoalLine = true, Defending = Side.Defence, Kicker = Side.Attack };
        rules &= line.Correct == Restart.GoalKick && line.TeamFor(Restart.GoalKick) == Side.Defence;
        line.Deflected = true;
        rules &= line.Correct == Restart.Corner && line.TeamFor(Restart.Corner) == Side.Attack;
        rules &= !line.Allows(Restart.HomeThrow) && !touch.Allows(Restart.Corner);
        Check(rules, "마지막 터치에 따른 스로인·코너킥·골킥");

        int outs = 0, matches = 300;
        bool counted = true, paused = true;
        for (int seed = 0; seed < matches; seed++)
        {
            var flow = new MatchFlow(new MatchSession(0, false, seed), seed);
            int steps = 0, here = 0;
            while (flow.Stage != Stage.FullTime && steps++ < 2000)
            {
                if (flow.Stage == Stage.Intro) flow.CallCaptains();
                else if (flow.Stage == Stage.CoinToss) { flow.TossCoin(); flow.TakePositions(); }
                else if (flow.Stage == Stage.Kickoff || flow.Stage == Stage.HalfWhistle) flow.Whistle();
                else if (flow.Stage == Stage.OpenPlay) flow.Tick(1f);
                else if (flow.Stage == Stage.HalfTime) flow.StartSecondHalf();
                else if (flow.Stage == Stage.Goal) flow.ConfirmGoal();
                else if (flow.Stage == Stage.Penalty) flow.TakePenalty();
                else if (flow.Stage == Stage.Scene)
                {
                    var s = flow.Session;
                    s.Decide(Call.PlayOn, Card.None);
                    flow.ResolveScene(s.Confirm());
                }
                else
                {
                    float minute = flow.Minute;
                    // 홀수 번째는 일부러 틀리게 판정한다.
                    var right = flow.Out.Correct;
                    var other = right == Restart.Corner ? Restart.GoalKick : right == Restart.GoalKick ? Restart.Corner
                        : right == Restart.HomeThrow ? Restart.AwayThrow : Restart.HomeThrow;
                    flow.JudgeOut(here % 2 == 0 ? right : other);
                    here++;
                    paused &= flow.Stage == Stage.OpenPlay && Math.Abs(flow.Minute - minute) < 0.001f;
                }
            }
            counted &= flow.Stage == Stage.FullTime && flow.OutCalls == here && flow.OutCorrect == (here + 1) / 2;
            outs += here;
        }
        Check(counted && paused, "아웃 판정을 따로 세고 경기를 이어 감");
        Check(outs >= matches * 2 && outs <= matches * 10, "한 경기 아웃 상황 평균 2~10번");

        // 부상: 경기를 멈추고 교체한 뒤 시계 그대로 재개한다. 교체는 팀마다 세 명까지다.
        int injuries = 0;
        bool injuryOk = true;
        for (int seed = 0; seed < 200; seed++)
        {
            var flow = new MatchFlow(new MatchSession(0, false, seed), seed, true);
            int steps = 0;
            while (flow.Stage != Stage.FullTime && steps++ < 3000)
            {
                if (flow.Stage == Stage.Intro) flow.CallCaptains();
                else if (flow.Stage == Stage.CoinToss) { flow.TossCoin(); flow.TakePositions(); }
                else if (flow.Stage == Stage.Kickoff || flow.Stage == Stage.HalfWhistle) flow.Whistle();
                else if (flow.Stage == Stage.OpenPlay) flow.Tick(1f);
                else if (flow.Stage == Stage.HalfTime) flow.StartSecondHalf();
                else if (flow.Stage == Stage.Goal) flow.ConfirmGoal();
                else if (flow.Stage == Stage.Penalty) flow.TakePenalty();
                else if (flow.Stage == Stage.Scene)
                {
                    var s = flow.Session;
                    s.Decide(Call.PlayOn, Card.None);
                    flow.ResolveScene(s.Confirm());
                }
                else if (flow.Stage == Stage.Injury)
                {
                    float minute = flow.Minute;
                    int slot = flow.InjuredSlot, subs = flow.Substitutes(flow.InjuredTeam);
                    injuryOk &= slot >= 0 && slot < MatchFlow.InjurySlots && subs < MatchFlow.MaxSubstitutes;
                    flow.ResumeAfterInjury();
                    injuryOk &= flow.Stage == Stage.OpenPlay && Math.Abs(flow.Minute - minute) < 0.001f && flow.Substitutes(flow.InjuredTeam) == subs + 1;
                    injuries++;
                }
                else flow.JudgeOut(flow.Out.Correct);
            }
            injuryOk &= flow.Stage == Stage.FullTime && flow.HomeSubstitutes <= MatchFlow.MaxSubstitutes && flow.AwaySubstitutes <= MatchFlow.MaxSubstitutes;
        }
        Check(injuryOk && injuries > 40 && injuries < 600, "부상으로 멈춘 경기를 같은 시각에 이어 가고 교체는 세 명까지 (" + injuries + "번)");

        // 몸싸움 판정: 일반 진행 중 휘슬을 불 수 있는 몸싸움이 나오고, 파울과 정상이 섞이며, 판정이 경기를 잇는다.
        int offered = 0, fouls = 0, rightCalls = 0, calls = 0, yellowFouls = 0, redFouls = 0, dismissals = 0;
        bool heroless = false;
        bool challengeOk = true;
        int noChallengeMatches = 0;
        for (int seed = 0; seed < 120; seed++)
        {
            var flow = new MatchFlow(new MatchSession(seed % 4, false, seed), seed, true);
            var duelStart = new float[OpenPlaySim.Count, 2];
            for (int i = 0; i < OpenPlaySim.Count; i++) { duelStart[i, 0] = i % 10 * 2.5f - 11f; duelStart[i, 1] = (i < 10 ? -1f : 1f) * (3f + i % 3 * 4f); }
            var duelSim = new OpenPlaySim(Tactic.Possession, Tactic.CounterBlock, duelStart, 8);
            int steps = 0, duelBridge = -1;
            float simTime = 0;
            while (flow.Stage != Stage.FullTime && steps++ < 6000)
            {
                if (flow.Stage == Stage.Intro) flow.CallCaptains();
                else if (flow.Stage == Stage.CoinToss) { flow.TossCoin(); flow.TakePositions(); }
                else if (flow.Stage == Stage.Kickoff || flow.Stage == Stage.HalfWhistle) flow.Whistle();
                else if (flow.Stage == Stage.OpenPlay)
                {
                    flow.Tick(0.5f);
                    // 실제 경기처럼 구간마다 일반 진행을 새로 시작한다.
                    if (flow.Bridge != duelBridge)
                    {
                        duelBridge = flow.Bridge;
                        duelSim = new OpenPlaySim(Tactic.Possession, Tactic.CounterBlock, duelStart, 8) { Variation = seed + flow.Bridge };
                        simTime = 0;
                    }
                    duelSim.Variation = seed + flow.Bridge;
                    DuelEvent ev;
                    if (duelSim.DuelBetween(simTime, simTime + 0.5f, out ev) && flow.OfferChallenge(ev))
                    {
                        offered++;
                        if (ev.Foul) fouls++;
                        challengeOk &= ev.Trigger > ev.Start && flow.Stage == Stage.Challenge;
                        float minute = flow.Minute;
                        bool answer = steps % 2 == 0 ? ev.Foul : !ev.Foul;   // 맞게도 틀리게도 판정한다
                        var shown = answer ? (steps % 4 == 0 ? Card.None : flow.ChallengeCorrectCard) : Card.None;
                        if (ev.Foul && ev.Card == Card.Yellow) yellowFouls++;
                        if (ev.Foul && ev.Card == Card.Red) redFouls++;
                        if (flow.ChallengeCorrectCard == Card.Red && !flow.ChallengeCanDismiss) heroless = true;
                        flow.JudgeChallenge(answer, shown);
                        if (flow.ChallengeApplied == Card.Red) dismissals++;
                        challengeOk &= flow.ChallengeCardRight == (!answer || shown == flow.ChallengeCorrectCard);
                        calls++;
                        if (answer == ev.Foul) rightCalls++;
                        challengeOk &= flow.Stage == Stage.OpenPlay && Math.Abs(flow.Minute - minute) < 0.001f;
                    }
                    simTime += 0.5f;
                }
                else if (flow.Stage == Stage.HalfTime) flow.StartSecondHalf();
                else if (flow.Stage == Stage.Goal) flow.ConfirmGoal();
                else if (flow.Stage == Stage.Penalty) flow.TakePenalty();
                else if (flow.Stage == Stage.Scene)
                {
                    var s = flow.Session;
                    s.Decide(Call.PlayOn, Card.None);
                    flow.ResolveScene(s.Confirm());
                }
                else if (flow.Stage == Stage.Injury) flow.ResumeAfterInjury();
                else flow.JudgeOut(flow.Out.Correct);
            }
            int logged = 0, loggedRight = 0;
            foreach (var rec in flow.ChallengeLog) { logged++; if (rec.Right) loggedRight++; }
            if (logged == 0) noChallengeMatches++;
            challengeOk &= logged == flow.ChallengeCalls && loggedRight == flow.ChallengeCorrect;
            challengeOk &= flow.Stage == Stage.FullTime && flow.Session.SentOff(Side.Attack) <= 3 && flow.Session.SentOff(Side.Defence) <= 3;
        }
        Check(challengeOk && offered > 60 && fouls > offered / 5 && fouls < offered * 9 / 10 && rightCalls > 0 && rightCalls < calls,
            "몸싸움 판정이 나오고 파울과 정상이 섞이며 경기를 잇는다 (" + offered + "번, 파울 " + fouls + ", 정확 " + rightCalls + ")");
        Check(noChallengeMatches == 0, "몸싸움 판정이 한 번도 없는 경기가 없다 (없던 경기 " + noChallengeMatches + " / 120)");
        // 몸싸움이 드문 경기: 네 번째 구간에서 단 한 번만 몸싸움이 나와도 반드시 판정을 묻는다.
        int sparseNone = 0;
        for (int seed = 0; seed < 120; seed++)
        {
            var flow = new MatchFlow(new MatchSession(seed % 4, false, seed), seed, true);
            bool offeredOnce = false;
            int steps = 0;
            while (flow.Stage != Stage.FullTime && steps++ < 6000)
            {
                if (flow.Stage == Stage.Intro) flow.CallCaptains();
                else if (flow.Stage == Stage.CoinToss) { flow.TossCoin(); flow.TakePositions(); }
                else if (flow.Stage == Stage.Kickoff || flow.Stage == Stage.HalfWhistle) flow.Whistle();
                else if (flow.Stage == Stage.OpenPlay)
                {
                    flow.Tick(0.5f);
                    if (!offeredOnce && flow.Bridge >= 4 && flow.Elapsed > 3f)
                    {
                        var ev = new DuelEvent { Start = 0f, Trigger = 1f, Kind = DuelKind.Shoulder, Winner = 0, Loser = 11, Foul = false, Card = Card.None };
                        offeredOnce = true;
                        if (flow.OfferChallenge(ev)) flow.JudgeChallenge(false);
                    }
                }
                else if (flow.Stage == Stage.HalfTime) flow.StartSecondHalf();
                else if (flow.Stage == Stage.Goal) flow.ConfirmGoal();
                else if (flow.Stage == Stage.Penalty) flow.TakePenalty();
                else if (flow.Stage == Stage.Scene)
                {
                    var s = flow.Session;
                    s.Decide(Call.PlayOn, Card.None);
                    flow.ResolveScene(s.Confirm());
                }
                else if (flow.Stage == Stage.Injury) flow.ResumeAfterInjury();
                else flow.JudgeOut(flow.Out.Correct);
            }
            if (flow.ChallengeLog.Count == 0) sparseNone++;
        }
        Check(sparseNone == 0, "몸싸움이 드문 경기에서도 최소 한 번은 판정을 묻는다 (못 물은 경기 " + sparseNone + " / 120)");
        Check(yellowFouls > 5 && !heroless && challengeOk,
            "파울의 심한 정도가 나뉘고 퇴장은 카드 대상 선수에게만 간다 (경고감 " + yellowFouls + ", 퇴장감 " + redFouls + ", 퇴장 " + dismissals + ")");

        // 일반 진행 중 퇴장은 장면 판정의 퇴장 수에 더해지며 3명까지 센다.
        var booking = new MatchSession(0, false, 5);
        booking.DismissOpenPlay(Side.Defence);
        bool bookOk = booking.SentOff(Side.Defence) == 1 && booking.SentOff(Side.Attack) == 0;
        booking.DismissOpenPlay(Side.Attack);
        for (int extra = 0; extra < 6; extra++) booking.DismissOpenPlay(Side.Defence);
        bookOk &= booking.SentOff(Side.Attack) == 1 && booking.SentOff(Side.Defence) == 3;
        Check(bookOk, "일반 진행의 퇴장 기록");

        var kickoff = new float[OpenPlaySim.Count, 2];
        for (int i = 0; i < OpenPlaySim.Count; i++)
        {
            kickoff[i, 0] = i % 10 * 2.5f - 11f;
            kickoff[i, 1] = (i < 10 ? -1f : 1f) * (3f + i % 3 * 4f);
        }
        kickoff[8, 0] = 0; kickoff[8, 1] = -0.5f;
        var sim = new OpenPlaySim(Tactic.Possession, Tactic.CounterBlock, kickoff, 8);
        var top = new float[OpenPlaySim.Count];
        var possession = new int[2];
        float homeDefence = 0, awayDefence = 0, homeWidth = 0, awayWidth = 0, homeAttackWidth = 0;
        int homeSamples = 0, awaySamples = 0, turnovers = 0, lastTeam = 0;
        bool inside = true, smooth = true;
        PlayFrame previous = sim.At(0);
        for (float t = 0.05f; t < 180f; t += 0.05f)
        {
            var f = sim.At(t);
            int team = f.Holder < 10 ? 0 : 1;
            if (team != lastTeam) turnovers++;
            lastTeam = team;
            possession[team]++;
            for (int i = 0; i < OpenPlaySim.Count; i++)
            {
                var p = f.Players[i];
                top[i] = Math.Max(top[i], p.Speed);
                inside &= p.X >= OpenPlaySim.MinX && p.X <= OpenPlaySim.MaxX && Math.Abs(p.Z) <= OpenPlaySim.MaxZ;
                smooth &= Math.Abs(p.X - previous.Players[i].X) < 0.5f && Math.Abs(p.Z - previous.Players[i].Z) < 0.5f;
            }
            // 수비할 때 가장 뒤에 선 위치 (자기 진영 쪽이 음수)
            if (team == 1) { homeDefence += f.Players[1].Z; homeSamples++; homeWidth += Width(f, 0); }
            else { awayDefence += -f.Players[11].Z; awaySamples++; awayWidth += Width(f, 10); homeAttackWidth += Width(f, 0); }
            previous = f;
        }
        bool speeds = true;
        for (int i = 0; i < OpenPlaySim.Count; i++) speeds &= top[i] <= OpenPlaySim.MaxSpeed(i) + 0.01f && top[i] > 3f;
        Check(speeds && top[9] > top[6] + 1f && top[14] > top[15] + 1f, "선수마다 최고 속도가 다름");
        Check(inside && smooth, "일반 진행이 구역 안에서 끊김 없이 움직임");
        Check(turnovers > 10 && possession[0] > possession[1] * 1.3f, "점유 전술이 공을 더 오래 가지며 공수가 바뀜");
        Check(awayDefence / awaySamples < homeDefence / homeSamples - 2f, "블록 전술의 수비 라인이 더 낮음");
        Check(awayWidth / awaySamples < homeAttackWidth / awaySamples - 5f, "블록 수비의 폭이 점유 공격의 폭보다 좁음");
        var again = new OpenPlaySim(Tactic.Possession, Tactic.CounterBlock, kickoff, 8).At(77.7f);
        var cached = sim.At(77.7f);
        Check(again.BallX == cached.BallX && again.Players[5].Z == cached.Players[5].Z, "같은 시각은 항상 같은 장면");

        // 구역 밖(터치라인 쪽)에서 시작한 선수는 끌려 들어오지 않고 걸어 들어온다.
        var edge = (float[,])kickoff.Clone();
        edge[3, 0] = -25f; edge[12, 0] = 25f;
        var wide = new OpenPlaySim(Tactic.Possession, Tactic.CounterBlock, edge, 8);
        bool walked = wide.At(0).Players[3].X == -25f && wide.At(0).Players[12].X == 25f;
        PlayFrame trail = wide.At(0);
        for (float t = 0.05f; t < 10f; t += 0.05f)
        {
            var f = wide.At(t);
            foreach (int i in new[] { 3, 12 }) walked &= Math.Abs(f.Players[i].X - trail.Players[i].X) < 0.5f;
            trail = f;
        }
        walked &= trail.Players[3].X >= OpenPlaySim.MinX && trail.Players[12].X <= OpenPlaySim.MaxX;
        Check(walked, "구역 밖에서 시작한 선수가 걸어 들어옴");

        // 패스: 차는 순간과 받는 순간의 값이 범위 안에 있고, 공은 날아갈 때만 뜨며 세기가 다양하다.
        bool passOk = true;
        float minPower = 1f, maxPower = 0f;
        int receives = 0, kicks = 0, headers = 0, slides = 0, shoulders = 0, stumbles = 0;
        bool lifted = false;
        for (float t = 0f; t < 120f; t += 0.05f)
        {
            var f = sim.At(t);
            passOk &= f.BallLift >= 0f && f.BallLift < 6f;
            foreach (var p in f.Players)
            {
                passOk &= p.Receive >= 0f && p.Receive <= 1f && p.Power >= 0f && p.Power <= 1f;
                if (p.Kick >= 0.45f) { kicks++; minPower = Math.Min(minPower, p.Power); maxPower = Math.Max(maxPower, p.Power); }
                if (p.Receive > 0f) receives++;
                passOk &= p.Header >= 0f && p.Header <= 1f && p.Duel >= 0f && p.Duel <= 1f;
                if (p.Header > 0f) headers++;
                if (p.DuelKind == DuelKind.Slide) slides++;
                if (p.DuelKind == DuelKind.Shoulder) shoulders++;
                if (p.DuelKind == DuelKind.Stumble) stumbles++;
            }
            if (f.BallLift > 0.5f) lifted = true;
        }
        Check(lifted && headers > 5 && slides > 5 && shoulders > 3 && stumbles > 5, "높은 공은 뜨고, 헤딩·슬라이딩·휘청임이 나옴 (헤딩 " + headers + ", 슬라이딩 " + slides + ", 어깨 " + shoulders + ", 휘청 " + stumbles + ", 뜸 " + lifted + ")");
        Check(passOk && kicks > 20 && receives > 20 && maxPower - minPower > 0.2f, "패스의 세기·받기 값이 범위 안이고 세기가 다양함");

        Console.WriteLine(failures == 0 ? "ALL PASSED" : failures + " FAILED");
        return failures;
    }
}
