using System;
using System.Collections.Generic;
using System.Linq;

namespace Bugi
{
    /// <summary>하루 일과 · M-DeskCal 일정 · AI 장면 점검(--selftest 의 일부).</summary>
    internal static partial class DevTools
    {
        /// <summary>
        /// --scene-live: 실제 AI(Ollama/EXAONE)로 하루 일과·일정 장면 한마디와 일정 제목 분류를 만들어 본다(화면 없음).
        /// 감정이 장면에서 허락한 것인지, 말이 비지 않는지 보고, 모든 답을 scenelive_result.txt 에 남긴다.
        /// </summary>
        internal static int SceneLive(string dir, string model)
        {
            System.IO.Directory.CreateDirectory(dir);
            Paths.StorageOverride = System.IO.Path.Combine(dir, "data");
            var log = new System.Text.StringBuilder(); int failures = 0;
            PlayOptions.Load(); FriendData.Load(); ChatOptions.Load();
            var opts = ChatOptions.Current;
            if (!string.IsNullOrWhiteSpace(model)) { if (opts.IsExaone) opts.ExaoneModel = model; else opts.Model = model; }
            log.AppendLine("Model: " + opts.ActiveModel + " · Probe: " + LlmClient.Probe(opts) + " · Lang: " + Loc.Code);
            DateTime day = DateTime.Today;
            string payload = "{\"source\":\"m-deskcal\",\"titles\":true,\"today\":\"" + day.ToString("yyyy-MM-dd") + "\",\"events\":["
                + "{\"id\":\"a\",\"date\":\"" + day.ToString("yyyy-MM-dd") + "\",\"start\":\"10:00\",\"end\":\"11:00\",\"title\":\"주간 회의\"},"
                + "{\"id\":\"b\",\"date\":\"" + day.ToString("yyyy-MM-dd") + "\",\"start\":\"15:00\",\"end\":\"16:00\",\"title\":\"신제품 발표\"},"
                + "{\"id\":\"c\",\"date\":\"" + day.ToString("yyyy-MM-dd") + "\",\"kind\":\"todo\",\"title\":\"보고서 마무리\"},"
                + "{\"id\":\"d\",\"date\":\"" + day.AddDays(1).ToString("yyyy-MM-dd") + "\",\"start\":\"09:00\",\"end\":\"10:00\",\"title\":\"1차 면접\"}],"
                + "\"countdowns\":[{\"title\":\"프로젝트 오픈\",\"days\":2}]}";
            int n; ScheduleStore.Apply(Json.Parse(payload), day, out n);
            DailyRoutine.Configure(9 * 60, new TimeSpan(12, 0, 0), new TimeSpan(18, 0, 0));
            var plan = ScenePlanner.Plan(day, true, true, false, true);
            foreach (var s in plan)
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                string reply = LlmClient.Complete(opts, ChatPersona.ScenePrompt(s.Situation, s.Moods, s.At, 0), 90, .85);
                var line = DayDirector.ParseScene(reply);
                bool allowed = line != null && Array.IndexOf(s.Moods, line.Mood) >= 0;
                string kind = allowed ? DailyRoutine.KindOfMood(line.Mood) ?? s.Kind : s.Kind;
                log.AppendLine(string.Format("{0} {1}\n   상황: {2}\n   -> [{3}] {4}  (감정 {5}, 동작 {6}, {7}ms)\n   규칙: {8} / {9}\n   raw: {10}",
                    s.At.ToString("HH:mm"), s.Key, s.Situation, line != null ? line.Mood.ToString() : "-", line != null ? line.Text : "(없음)",
                    allowed ? "허용" : "범위 밖→규칙 동작", kind, sw.ElapsedMilliseconds, s.Kind, s.Line, (reply ?? "null").Replace("\n", "\\n")));
                if (line == null) failures++;
            }
            var titles = new List<string> { "분기 실적 리뷰", "치과 스케일링", "팀 점심", "요가 클래스", "엄마 생신", "보고서 제출", "고객사 방문", "온보딩 교육" };
            string cr = LlmClient.Complete(opts, ChatPersona.ClassifyRequest(titles), 120, .1);
            var kinds = ChatPersona.ParseClassify(cr, titles.Count);
            log.AppendLine("분류: " + string.Join(", ", titles.Select((t, i) => t + "=" + kinds[i]).ToArray()) + "\n   raw: " + (cr ?? "null").Replace("\n", "\\n"));
            if (kinds.Count(k => k != SchedKind.Other) < titles.Count / 2) failures++;
            log.AppendLine(failures == 0 ? "ALL OK" : failures + " FAILED");
            System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "scenelive_result.txt"), log.ToString(), new System.Text.UTF8Encoding(true));
            ScheduleStore.Clear();
            return failures == 0 ? 0 : 1;
        }

        private static void RoutineSelfTests(Action<bool, string> check)
        {
            var keepOpts = PlayOptions.Current; var keepChat = ChatOptions.Current; bool keepLive = DailyRoutine.Live;
            try
            {
                PlayOptions.Current = new PlayOptions(); ChatOptions.Current = new ChatOptions();
                DailyRoutine.Live = false; DailyRoutine.OvertimeWatch = false; DailyRoutine.Quiet = false;
                DailyRoutine.Configure(9 * 60, new TimeSpan(12, 0, 0), new TimeSpan(18, 0, 0));
                ScheduleStore.Clear();

                // 1) 일과 구간
                DateTime wd = new DateTime(2026, 12, 2);   // 수요일
                Func<int, int, DayPhase> ph = (h, m) => DailyRoutine.Phase(wd.AddHours(h).AddMinutes(m), 0);
                check(ph(4, 0) == DayPhase.Night && ph(7, 0) == DayPhase.Dawn && ph(8, 40) == DayPhase.Arrive && ph(9, 29) == DayPhase.Arrive && ph(10, 0) == DayPhase.Morning
                    && ph(11, 40) == DayPhase.PreLunch && ph(12, 30) == DayPhase.Lunch && ph(13, 30) == DayPhase.Drowsy && ph(15, 0) == DayPhase.Afternoon
                    && ph(17, 40) == DayPhase.WrapUp && ph(18, 10) == DayPhase.Evening && ph(23, 30) == DayPhase.Night, "하루 일과: 09·12·18시 기준 구간 경계");
                check(DailyRoutine.Phase(wd.AddHours(19), 0) == DayPhase.Overtime && DailyRoutine.Phase(wd.AddHours(19), 900) == DayPhase.Evening, "하루 일과: 퇴근 30분 뒤에도 PC 를 쓰면 야근, 15분 넘게 비우면 저녁");
                DailyRoutine.OvertimeWatch = true; bool watch = ph(18, 10) == DayPhase.Overtime; DailyRoutine.OvertimeWatch = false;
                DailyRoutine.Observe(wd.AddHours(20), 1900);
                check(watch && ph(21, 0) == DayPhase.Evening, "하루 일과: 초과근무 알림을 켜면 퇴근 뒤는 야근, 퇴근 뒤 30분 넘게 비웠으면 그날은 저녁");
                check(DailyRoutine.Phase(new DateTime(2026, 12, 5, 10, 0, 0), 0) == DayPhase.Holiday && DailyRoutine.Phase(new DateTime(2026, 12, 25, 10, 0, 0), 0) == DayPhase.Holiday
                    && DailyRoutine.Phase(new DateTime(2026, 12, 5, 23, 30, 0), 0) == DayPhase.Night, "하루 일과: 주말·공휴일은 쉬는 날(밤은 잘 시간)");
                DailyRoutine.Configure(0, null, null); bool cfg1 = DailyRoutine.StartMin == 540 && DailyRoutine.LeaveMin == 1080 && DailyRoutine.LunchMin == 720;
                DailyRoutine.Configure(600, new TimeSpan(13, 0, 0), new TimeSpan(19, 0, 0)); bool cfg2 = DailyRoutine.StartMin == 600 && DailyRoutine.LunchMin == 780 && DailyRoutine.LeaveMin == 1140 && ph(14, 30) == DayPhase.Drowsy;
                DailyRoutine.Configure(540, new TimeSpan(8, 0, 0), new TimeSpan(18, 0, 0)); bool cfg3 = DailyRoutine.LunchMin == 720;
                DailyRoutine.Configure(540, new TimeSpan(12, 0, 0), new TimeSpan(18, 0, 0));
                check(cfg1 && cfg2 && cfg3, "하루 일과: 출근·점심·퇴근 설정 반영, 앞뒤가 안 맞으면 09·12·18시");

                // 2) 비중 고르기 · 부캉이 바꿔 쓰기
                var rng = new Random(3);
                check(DailyRoutine.PickRest(0, rng) == null, "하루 일과: 실제 앱이 아니면(점검) 비중을 주지 않음");
                DailyRoutine.Live = true; DailyRoutine.Current = DayPhase.Drowsy;
                var picks = Enumerable.Range(0, 300).Select(_ => DailyRoutine.PickRest(0, rng)).ToList();
                int nul = picks.Count(x => x == null);
                check(nul > 70 && nul < 170 && picks.Where(x => x != null).All(x => x == "doze" || x == "daydream" || x == "stretch" || x == "sleep"), "하루 일과: 식곤증엔 졸기·멍·기지개·잠 중에서(약 60%) — 나머지는 원래 무작위 (" + nul + "/300)");
                DailyRoutine.Quiet = true; bool quietPick = Enumerable.Range(0, 50).Select(_ => DailyRoutine.PickRest(0, rng)).All(x => x == "sit" || x == "search" || x == "cross" || x == "daydream"); DailyRoutine.Quiet = false;
                check(quietPick, "일정: 회의 중엔 늘 조용한 동작만");
                check(DailyRoutine.ForChar("search", 1) == "sit" && DailyRoutine.ForChar("packup", 1) == "bow" && DailyRoutine.ForChar("skit:Cheer", 1) == "flag" && DailyRoutine.ForChar("selfie", 0) == "skit:Laugh" && DailyRoutine.ForChar("skit:Busy", 0) == "skit:Busy", "하루 일과: 부캉이는 자기 동작, 부기는 가이드북 응용동작");
                DailyRoutine.Current = DayPhase.Morning; double ws = DailyRoutine.WalkScale; DailyRoutine.Current = DayPhase.Drowsy; double wsd = DailyRoutine.WalkScale;
                check(ws > 1 && wsd < 1 && DailyRoutine.IdleScale < 1, "하루 일과: 오전엔 빠르게, 식곤증엔 느리게·자주 쉼");
                DailyRoutine.Live = false;

                // 3) 일정 분류(규칙)
                Func<string, SchedKind> cl = t => ScheduleStore.Classify(t, null);
                check(cl("주간 회의") == SchedKind.Meeting && cl("신제품 발표") == SchedKind.Present && cl("연차") == SchedKind.Leave && cl("치과 진료") == SchedKind.Hospital
                    && cl("brunch with Amy") == SchedKind.Meal && cl("Q4 report due") == SchedKind.Deadline && cl("Run 5k") == SchedKind.Workout && cl("팀 회식") == SchedKind.Dinner
                    && cl("1차 면접") == SchedKind.Interview && cl("오프라인 킥오프") == SchedKind.Meeting && cl("엄마 생신") == SchedKind.Birthday && cl("뭔가 새로운 일") == SchedKind.Other
                    && ScheduleStore.Classify("아무 제목", new[] { "#회의" }) == SchedKind.Meeting, "일정 분류: 태그 먼저, 한국어·영어 낱말(영어는 낱말 단위)");
                check(ScheduleStore.KindFromName("회의") == SchedKind.Meeting && ScheduleStore.KindFromName(" Workout.") == SchedKind.Workout && ScheduleStore.KindFromName("몰라") == SchedKind.Other, "일정 분류: AI 답의 분류 이름 읽기");

                // 4) 받기 · 저장 · 묻기
                int n;
                check(ScheduleStore.Apply(null, wd, out n) == "json_object_required" && ScheduleStore.Apply(Json.Parse("{}"), wd, out n) == "events_required", "일정 받기: 잘못된 요청 거절");
                string payload = "{\"source\":\"m-deskcal\",\"titles\":true,\"today\":\"2026-12-02\",\"events\":["
                    + "{\"id\":\"a\",\"date\":\"2026-12-02\",\"start\":\"10:00\",\"end\":\"11:00\",\"title\":\"주간 회의\",\"tags\":[]},"
                    + "{\"id\":\"b\",\"date\":\"2026-12-02\",\"start\":\"15:00\",\"end\":\"16:00\",\"title\":\"신제품 발표\"},"
                    + "{\"id\":\"c\",\"date\":\"2026-12-02\",\"kind\":\"todo\",\"title\":\"자료 정리\",\"done\":false},"
                    + "{\"id\":\"d\",\"date\":\"2026-12-03\",\"allDay\":true,\"title\":\"연차\"},"
                    + "{\"id\":\"e\",\"date\":\"2026-12-02\",\"start\":\"12:30\",\"title\":\"뭔가 새로운 일\"},"
                    + "{\"id\":\"f\",\"date\":\"2026-12-03\",\"start\":\"09:30\",\"end\":\"10:30\",\"title\":\"고객 시연\"},"
                    + "{\"id\":\"x\",\"title\":\"날짜 없음\"}],"
                    + "\"countdowns\":[{\"title\":\"프로젝트 마감\",\"days\":2}]}";
                check(ScheduleStore.Apply(Json.Parse(payload), wd, out n) == null && n == 6, "일정 받기: 날짜 없는 일정은 건너뜀 (" + n + ")");
                var today = ScheduleStore.On(wd);
                SchedEvent ea = today.First(e => e.Id == "a"), ee = today.First(e => e.Id == "e");
                check(ea.Kind == SchedKind.Meeting && today.First(e => e.Id == "b").Kind == SchedKind.Present && ee.Kind == SchedKind.Other && today.First(e => e.Id == "c").Todo, "일정 받기: 분류·할 일 구분");
                check(ScheduleStore.IsLeaveDay(wd.AddDays(1)) && !ScheduleStore.IsLeaveDay(wd) && DailyRoutine.Phase(wd.AddDays(1).AddHours(10), 0) == DayPhase.Holiday, "일정: 하루 종일 연차인 날은 쉬는 날");
                check(ScheduleStore.QuietNow(wd.AddHours(10.5)) && !ScheduleStore.QuietNow(wd.AddHours(11.5)) && ScheduleStore.Next(wd.AddHours(9).AddMinutes(40), 30) == ea && ScheduleStore.OpenTodos(wd) == 1, "일정: 회의 중엔 조용히 · 다음 일정 · 남은 할 일");
                PlayOptions.Current.ScheduleReact = false; bool off = ScheduleStore.On(wd).Count == 0 && !ScheduleStore.IsLeaveDay(wd.AddDays(1)); PlayOptions.Current.ScheduleReact = true;
                check(off, "일정: '일정 반응'을 끄면 일정을 쓰지 않음");
                ScheduleStore.SetKind("뭔가 새로운 일", SchedKind.Workout);
                check(ee.Kind == SchedKind.Workout && ee.KindByAi, "일정: AI 분류 반영");
                check(ScheduleStore.Save(), "일정 저장");
                lock (ScheduleStore.Events) ScheduleStore.Events.Clear();
                ScheduleStore.Load();
                var back = ScheduleStore.On(wd);
                check(back.Count == 4 && back.First(e => e.Id == "e").Kind == SchedKind.Workout && back.First(e => e.Id == "e").KindByAi && back.First(e => e.Id == "a").End == new TimeSpan(11, 0, 0)
                    && ScheduleStore.Countdowns.Count == 1 && ScheduleStore.Countdowns[0].Base == wd, "일정 불러오기 일치(분류·끝 시각·디데이)");

                // 5) 제목 공유 규칙
                check(ScheduleStore.Label(ea, true) == "'주간 회의'" && ScheduleStore.Label(ea, false) == "'주간 회의'", "일정 제목: 로컬 Ollama 에는 제목을 씀");
                ChatOptions.Current.Provider = "exaone";
                bool cloudOff = ScheduleStore.Label(ea, true) == ScheduleStore.KindName(SchedKind.Meeting) && ScheduleStore.Label(ea, false) == "'주간 회의'" && !ScheduleStore.TitlesForAi;
                ChatOptions.Current.ScheduleCloud = true; bool cloudOn = ScheduleStore.Label(ea, true) == "'주간 회의'";
                ChatOptions.Current = new ChatOptions();
                check(cloudOff && cloudOn, "일정 제목: EXAONE(외부)에는 따로 허락했을 때만 제목을 보냄");
                ScheduleStore.Apply(Json.Parse(payload.Replace("\"titles\":true", "\"titles\":false")), wd, out n);
                bool noTitle = ScheduleStore.Label(ScheduleStore.On(wd).First(e => e.Id == "a"), false) == ScheduleStore.KindName(SchedKind.Meeting);
                ScheduleStore.Apply(Json.Parse(payload), wd, out n);
                check(noTitle, "일정 제목: M-DeskCal 이 제목 공유를 끄면 분류 이름만");

                // 6) 장면 짜기
                var plan = ScenePlanner.Plan(wd, true, true, true, true);
                Func<string, Scene> sc = k => plan.FirstOrDefault(s => s.Key == k);
                Scene before = sc("before:a:20261202:10:00"), start = sc("start:a:20261202:10:00"), after = sc("after:a:20261202:10:00");
                check(before != null && before.At == wd.AddHours(9.5) && before.Kind == "search" && start != null && start.At == wd.AddHours(10) && after != null && after.At == wd.AddHours(11).AddMinutes(1) && after.Kind == "skit:Pat",
                    "장면: 회의 30분 전(자료 확인) · 시작 · 끝난 뒤(토닥토닥)");
                check(sc("before:b:20261202:15:00") != null && sc("before:b:20261202:15:00").Kind == "skit:Present" && sc("after:b:20261202:15:00").Kind == "skit:Good", "장면: 발표 전 연습 · 끝나면 Good!");
                check(sc("brief:20261202") != null && sc("todos:20261202") != null && sc("dday:프로젝트 마감:20261202") != null && sc("tomorrow:f:20261202") != null, "장면: 아침 브리핑 · 디데이 · 퇴근 전 내일 시연 · 남은 할 일");
                check(sc("phase:Drowsy:20261202") != null && sc("phase:Drowsy:20261202").Kind == "doze" && sc("phase:Lunch:20261202") == null && sc("phase:WrapUp:20261202").Kind == "packup", "장면: 시간대(식곤증 꾸벅 · 퇴근 전 가방), 점심 알림이 켜져 있으면 점심 장면은 빼기");
                check(plan.All(s => s.Until > s.At && !string.IsNullOrWhiteSpace(s.Line) && !string.IsNullOrWhiteSpace(s.Kind) && s.Moods.Length > 0 && !string.IsNullOrWhiteSpace(s.Situation)), "장면: 모두 말·동작·감정·상황이 있음 (" + plan.Count + "개)");
                var leavePlan = ScenePlanner.Plan(wd.AddDays(1), true, true, true, true);
                check(leavePlan.Any(s => s.Key == "allday:d:20261203" && s.Kind == "skit:Travel") && leavePlan.Any(s => s.Key == "phase:Holiday:20261203") && !leavePlan.Any(s => s.Key.StartsWith("phase:Morning")), "장면: 연차인 날은 쉬는 날 장면");
                check(!ScenePlanner.Plan(wd, false, false, true, true).Any(), "장면: 한마디·일정 반응을 끄면 장면 없음");
                bool rules = true;
                foreach (SchedKind k in Enum.GetValues(typeof(SchedKind)))
                {
                    var e = new SchedEvent { Id = "t", Title = "", Date = wd, Start = new TimeSpan(10, 0, 0), Kind = k }; string kind, line;
                    ScenePlanner.BeforeRule(e, out kind, out line); rules &= !string.IsNullOrEmpty(kind) && !string.IsNullOrEmpty(line) && !line.Contains("{");
                }
                check(rules, "장면: 모든 분류에 30분 전 말·동작이 있음");

                // 7) AI 장면 답 읽기 · 분류 답 읽기 · 프롬프트
                var ai = DayDirector.ParseScene("[응원] 발표 잘할 수 있어! 파이팅");
                check(ai != null && ai.Mood == ChatMood.Cheer && ai.Text == "발표 잘할 수 있어! 파이팅" && DayDirector.ParseScene("  ") == null, "AI 장면: [감정] 대사 읽기");
                var bare = DayDirector.ParseScene("Sleepy Zzz... another morning");
                check(bare != null && bare.Mood == ChatMood.Sleepy && bare.Text == "Zzz... another morning" && DayDirector.ParseScene("Sleepyhead, wake up").Mood == ChatMood.Neutral, "AI 장면: 괄호 없이 감정 이름부터 쓴 답도 읽기");
                check(DailyRoutine.KindOfMood(ChatMood.Cheer) == "skit:Cheer" && DailyRoutine.KindOfMood(ChatMood.Sleepy) == "doze" && DailyRoutine.KindOfMood(ChatMood.Busy) == "skit:Busy" && DailyRoutine.KindOfMood(ChatMood.Shy) == null, "AI 장면: 감정 → 가이드북 응용동작");
                var cls = ChatPersona.ParseClassify("1: 회의\n2. 운동\n3: 몰라\n9: 회의", 3);
                check(cls[0] == SchedKind.Meeting && cls[1] == SchedKind.Workout && cls[2] == SchedKind.Other, "AI 분류: '번호: 분류' 읽기");
                var sp = ChatPersona.ScenePrompt("테스트 상황", new[] { ChatMood.Cheer, ChatMood.Busy }, wd.AddHours(10), 0);
                check(sp.Count == 2 && sp[1].Content.Contains("테스트 상황") && sp[1].Content.Contains("응원") && sp[1].Content.Contains("바쁨") && !sp[1].Content.Contains("슬픔"), "AI 장면: 고를 수 있는 감정만 알려 줌");

                // 8) 친구 몸짓
                var w = new FakeWorld(); var pet = new Pet(w, 0, 640, 720) { Area = w.Areas[0] }; pet.SetState(PetState.Pause, w); pet.X = 640; pet.Y = 720;
                check(pet.PlayScene(w, "doze", "꾸벅...", 6) && pet.State == PetState.Resting && pet.restPose == Pet.RestPose.Doze && pet.Bubble == "꾸벅...", "장면 보여 주기: 꾸벅꾸벅 + 말풍선");
                for (int i = 0; i < 600; i++) { w.Now += .02; pet.Update(w, .02, null, 0); }
                check(pet.State != PetState.Resting && pet.Bubble == null, "장면이 끝나면 다시 돌아다님");
                pet.SetState(PetState.Pause, w); pet.PlayScene(w, "packup", "퇴근 준비!", 6);
                bool noBagYet = !pet.GetLook(w.Now).Pose.Bag;
                for (int i = 0; i < 60; i++) { w.Now += .02; pet.Update(w, .02, null, 0); }
                check(noBagYet && pet.GetLook(w.Now).Pose.Bag && pet.restPose == Pet.RestPose.PackUp, "가방 메기: 끈을 건 뒤에 크로스백(p20)이 나타남");
                for (int i = 0; i < 300; i++) { w.Now += .02; pet.Update(w, .02, null, 0); }
                pet.SetState(PetState.Pause, w);
                check(pet.PlayScene(w, "skit:Busy", "분주!", 6) && pet.restPose == Pet.RestPose.Skit && pet.skit == Skit.Busy && !pet.GetLook(w.Now).Pose.Bag, "장면 보여 주기: 응용동작(분주분주), 일과 밖에선 가방을 벗음");
                pet.SetState(PetState.Pause, w);
                check(pet.StartKind(w, "scratch", 5) && pet.State == PetState.Pause && !pet.StartKind(w, "nonsense", 5) && !pet.StartKind(w, "skit:Nope", 5), "장면 보여 주기: 멈춤 몸짓 · 모르는 이름은 거절");
                pet.BeginDrag(w, 640, 700);
                check(!pet.PlayScene(w, "doze", "x", 5), "장면 보여 주기: 끌고 있을 땐 미룸");
                pet.EndDrag(w);

                // 9) 평일 얌전: 근무시간·공휴일
                PlayOptions.Current.WorkFocus = true;
                check(PlayOptions.IsFocus(wd.AddHours(10)) && !PlayOptions.IsFocus(wd.AddHours(19)) && !PlayOptions.IsFocus(new DateTime(2026, 12, 5, 10, 0, 0)) && !PlayOptions.IsFocus(new DateTime(2026, 12, 25, 10, 0, 0)), "평일 얌전: 근무시간에만(주말·공휴일 제외)");
                PlayOptions.Current.WorkFocus = false;
            }
            finally
            {
                PlayOptions.Current = keepOpts; ChatOptions.Current = keepChat; DailyRoutine.Live = keepLive; DailyRoutine.Quiet = false;
                DailyRoutine.Configure(9 * 60, new TimeSpan(12, 0, 0), new TimeSpan(18, 0, 0));
                ScheduleStore.Clear();
            }
        }
    }
}
