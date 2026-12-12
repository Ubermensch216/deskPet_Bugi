using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace Bugi
{
    /// <summary>
    /// 한 장면: 언제(At~Until) 어떤 동작(Kind)과 말(Line)을 보여 줄지. 규칙이 정한 말·동작이 기본이고,
    /// AI 가 켜져 있으면 미리 만들어 둔 한마디와 감정(Moods 안에서만 고름 → 가이드북 응용동작)으로 바꾼다.
    /// </summary>
    internal sealed class Scene
    {
        internal string Key = "";
        internal DateTime At, Until;
        internal string Kind = "", Line = "";
        /// <summary>AI 에게 알려 줄 상황(제목은 공유가 허락됐을 때만 들어간다).</summary>
        internal string Situation = "";
        internal ChatMood[] Moods = new ChatMood[0];
        /// <summary>일정 장면(2)이 시간대 장면(1)보다 먼저다.</summary>
        internal int Priority = 1;
        internal bool IsDue(DateTime now) { return now >= At && now < Until; }
    }

    /// <summary>하루의 장면을 짠다: 시간대가 바뀔 때 · 아침 일정 브리핑 · 일정 30분 전·시작·끝난 뒤 · 퇴근 전 내일 일정/남은 할 일.</summary>
    internal static class ScenePlanner
    {
        internal static List<Scene> Plan(DateTime day, bool phaseTalk, bool schedule, bool lunchNotice, bool leaveNotice)
        {
            day = day.Date;
            var list = new List<Scene>();
            bool off = DailyRoutine.DayOff(day);
            if (phaseTalk)
            {
                if (off)
                {
                    string k, l; DailyRoutine.Transition(DayPhase.Holiday, day, out k, out l);
                    list.Add(PhaseScene(DayPhase.Holiday, day, day.AddHours(10), day.AddHours(22), k, l));
                }
                else
                {
                    var phases = new[] { DayPhase.Dawn, DayPhase.Arrive, DayPhase.Morning, DayPhase.PreLunch, DayPhase.Lunch, DayPhase.Drowsy, DayPhase.Afternoon, DayPhase.WrapUp, DayPhase.Evening };
                    for (int i = 0; i < phases.Length; i++)
                    {
                        DayPhase p = phases[i];
                        if (p == DayPhase.Lunch && lunchNotice) continue;         // 점심 알림이 따로 나온다
                        int start = DailyRoutine.PhaseStart(p), end = i + 1 < phases.Length ? DailyRoutine.PhaseStart(phases[i + 1]) : 23 * 60;
                        if (p == DayPhase.Evening) { start += leaveNotice ? 20 : 0; end = Math.Min(end, start + 120); }
                        if (end <= start) continue;
                        string k, l; DailyRoutine.Transition(p, day, out k, out l);
                        list.Add(PhaseScene(p, day, day.AddMinutes(start), day.AddMinutes(end), k, l));
                    }
                }
                { string k, l; DailyRoutine.Transition(DayPhase.Night, day, out k, out l); list.Add(PhaseScene(DayPhase.Night, day, day.AddHours(23).AddMinutes(10), day.AddDays(1), k, l)); }
            }
            if (schedule) AddSchedule(list, day, off);
            return list;
        }

        private static Scene PhaseScene(DayPhase p, DateTime day, DateTime at, DateTime until, string kind, string line)
        {
            return new Scene
            {
                Key = "phase:" + p + ":" + day.ToString("yyyyMMdd"), At = at, Until = until, Kind = kind, Line = line, Priority = 1,
                Situation = Loc.TF("{0}이 시작됐어. 지금 시각은 {1}이야", DailyRoutine.Describe(p), at.ToString("HH:mm")), Moods = DailyRoutine.Moods(p),
            };
        }

        private static void AddSchedule(List<Scene> list, DateTime day, bool off)
        {
            var today = ScheduleStore.On(day);
            var tomorrow = ScheduleStore.On(day.AddDays(1));
            string dk = day.ToString("yyyyMMdd");
            int workStart = off ? 9 * 60 + 30 : DailyRoutine.StartMin - 25;
            DateTime briefAt = day.AddMinutes(workStart), briefUntil = day.AddMinutes(Math.Max(workStart + 60, DailyRoutine.LunchMin));

            // 아침 브리핑: 오늘 일정 수와 첫 일정
            var timed = today.Where(e => e.Timed && !e.Done).ToList();
            int todos = today.Count(e => e.Todo && !e.Done);
            var allDay = today.Where(e => e.AllDay && !e.Todo).ToList();
            var special = allDay.FirstOrDefault(e => e.Kind == SchedKind.Leave || e.Kind == SchedKind.Birthday || e.Kind == SchedKind.Deadline);
            if (special != null)
            {
                string kind, line;
                if (special.Kind == SchedKind.Leave) { kind = "skit:Travel"; line = Loc.TF("오늘은 {0}! 일 생각은 접어 두고 푹 쉬자", ScheduleStore.Label(special, false)); }
                else if (special.Kind == SchedKind.Birthday) { kind = "skit:HeartHug"; line = Loc.TF("오늘은 {0}! 축하해!", ScheduleStore.Label(special, false)); }
                else { kind = "skit:Busy"; line = Loc.TF("오늘 {0} 마감이야! 집중해서 끝내 보자", ScheduleStore.Label(special, false)); }
                list.Add(new Scene
                {
                    Key = "allday:" + special.Id + ":" + dk, At = briefAt, Until = briefUntil, Kind = kind, Line = line, Priority = 3,
                    Situation = Loc.TF("오늘은 하루 종일 {0} 일정이 있는 날이야", ScheduleStore.Label(special, true)),
                    Moods = special.Kind == SchedKind.Leave ? new[] { ChatMood.Travel, ChatMood.Joy, ChatMood.Laugh } : special.Kind == SchedKind.Birthday ? new[] { ChatMood.Love, ChatMood.Cheer, ChatMood.Joy } : new[] { ChatMood.Busy, ChatMood.Cheer },
                });
            }
            if (timed.Count > 0 || todos > 0)
            {
                string line;
                var first = timed.FirstOrDefault();
                if (first != null) line = Loc.TF("오늘 일정 {0}개! 첫 번째는 {1} {2}", timed.Count, first.TimeText, ScheduleStore.Label(first, false));
                else line = Loc.TF("오늘 할 일 {0}개! 하나씩 해치우자", todos);
                string sit = first != null
                    ? Loc.TF("아침이야. 사용자의 오늘 시각 일정은 {0}개이고 첫 일정은 {1}의 {2}, 할 일은 {3}개야. 오늘 일정을 짧게 알려 줘", timed.Count, first.TimeText, ScheduleStore.Label(first, true), todos)
                    : Loc.TF("아침이야. 사용자의 오늘 할 일은 {0}개야. 짧게 응원해 줘", todos);
                list.Add(new Scene { Key = "brief:" + dk, At = briefAt.AddMinutes(1), Until = briefUntil, Kind = "skit:Present", Line = line, Priority = 2, Situation = sit, Moods = new[] { ChatMood.Explain, ChatMood.Cheer, ChatMood.Greet } });
            }
            foreach (var c in ScheduleStore.Countdowns)
            {
                int left = c.Days - (int)(day - c.Base.Date).TotalDays;
                if (left < 0 || left > 3 || string.IsNullOrWhiteSpace(c.Title)) continue;
                string t = ScheduleStore.TitlesShared ? "'" + c.Title + "'" : Loc.T("디데이");
                list.Add(new Scene
                {
                    Key = "dday:" + c.Title + ":" + dk, At = briefAt.AddMinutes(3), Until = briefUntil, Kind = left == 0 ? "skit:Proud" : "skit:Cheer", Priority = 2,
                    Line = left == 0 ? Loc.TF("오늘이 바로 {0} 날이야!", t) : Loc.TF("{0}까지 D-{1}! 조금만 더 힘내자", t, left),
                    Situation = left == 0 ? Loc.TF("오늘이 {0} 디데이야", ScheduleStore.TitlesForAi ? t : Loc.T("디데이")) : Loc.TF("{0}까지 {1}일 남았어", ScheduleStore.TitlesForAi ? t : Loc.T("디데이"), left),
                    Moods = new[] { ChatMood.Cheer, ChatMood.Proud, ChatMood.Joy },
                });
            }

            // 시각 일정: 30분 전 · 시작 · 끝난 뒤
            foreach (var e in timed)
            {
                string id = e.Id + ":" + dk + ":" + e.TimeText;
                DateTime s = e.StartAt, end = e.EndAt;
                string kind, line; BeforeRule(e, out kind, out line);
                list.Add(new Scene
                {
                    Key = "before:" + id, At = s.AddMinutes(-30), Until = s.AddMinutes(-2), Kind = kind, Line = line, Priority = 2,
                    Situation = Loc.TF("사용자에게 30분 뒤 {0}에 {1} 일정이 있어. 미리 챙기게 한마디 해 줘", e.TimeText, ScheduleStore.Label(e, true)),
                    Moods = BeforeMoods(e.Kind),
                });
                if (StartRule(e, out kind, out line))
                    list.Add(new Scene
                    {
                        Key = "start:" + id, At = s, Until = s.AddMinutes(5), Kind = kind, Line = line, Priority = 2,
                        Situation = Loc.TF("지금 사용자의 {0} 일정이 막 시작됐어. 짧게 배웅해 줘", ScheduleStore.Label(e, true)),
                        Moods = new[] { ChatMood.Cheer, ChatMood.Greet },
                    });
                if ((end - s).TotalMinutes >= 30 && AfterRule(e, out kind, out line))
                    list.Add(new Scene
                    {
                        Key = "after:" + id, At = end.AddMinutes(1), Until = end.AddMinutes(20), Kind = kind, Line = line, Priority = 2,
                        Situation = Loc.TF("사용자의 {0} 일정이 방금 끝났어. 수고했다고 한마디 해 줘", ScheduleStore.Label(e, true)),
                        Moods = new[] { ChatMood.Comfort, ChatMood.Praise, ChatMood.Proud },
                    });
            }

            // 퇴근 전: 내일 큰 일정 → 남은 할 일
            if (!off)
            {
                DateTime wrap = day.AddMinutes(DailyRoutine.LeaveMin - 30), wrapUntil = day.AddMinutes(DailyRoutine.LeaveMin + 120);
                var big = tomorrow.Where(e => !e.Todo && !e.Done && (e.Kind == SchedKind.Present || e.Kind == SchedKind.Interview || e.Kind == SchedKind.Deadline || e.Kind == SchedKind.Outside || e.Kind == SchedKind.Training))
                    .OrderBy(e => e.AllDay ? 1 : 0).ThenBy(e => e.Start ?? TimeSpan.Zero).FirstOrDefault();
                if (big != null)
                {
                    string when = big.Timed ? big.TimeText + " " : "";
                    list.Add(new Scene
                    {
                        Key = "tomorrow:" + big.Id + ":" + dk, At = wrap.AddMinutes(5), Until = wrapUntil, Kind = "skit:Pat", Priority = 2,
                        Line = Loc.TF("내일 {0}{1} 있어! 오늘은 일찍 쉬자", when, ScheduleStore.Label(big, false)),
                        Situation = Loc.TF("퇴근할 무렵이야. 사용자는 내일 {0}{1} 일정이 있어. 오늘은 푹 쉬라고 해 줘", when, ScheduleStore.Label(big, true)),
                        Moods = new[] { ChatMood.Comfort, ChatMood.Cheer },
                    });
                }
                if (todos > 0)
                    list.Add(new Scene
                    {
                        Key = "todos:" + dk, At = wrap.AddMinutes(10), Until = day.AddMinutes(DailyRoutine.LeaveMin), Kind = "skit:Busy", Priority = 2,
                        Line = Loc.TF("오늘 할 일 {0}개 남았어. 마무리해 볼까?", todos),
                        Situation = Loc.TF("퇴근 30분 전이야. 사용자의 오늘 할 일이 {0}개 남아 있어", todos),
                        Moods = new[] { ChatMood.Busy, ChatMood.Cheer },
                    });
            }
        }

        private static ChatMood[] BeforeMoods(SchedKind k)
        {
            switch (k)
            {
                case SchedKind.Present: return new[] { ChatMood.Explain, ChatMood.Cheer };
                case SchedKind.Interview: return new[] { ChatMood.Cheer, ChatMood.Comfort };
                case SchedKind.Deadline: return new[] { ChatMood.Busy, ChatMood.Cheer };
                case SchedKind.Outside: return new[] { ChatMood.Travel, ChatMood.Greet };
                case SchedKind.Meal: case SchedKind.Dinner: return new[] { ChatMood.Joy, ChatMood.Laugh, ChatMood.Hungry };
                case SchedKind.Birthday: return new[] { ChatMood.Love, ChatMood.Joy };
                case SchedKind.Hospital: return new[] { ChatMood.Comfort, ChatMood.Think };
                default: return new[] { ChatMood.Think, ChatMood.Cheer, ChatMood.Busy };
            }
        }

        /// <summary>30분 전 규칙: 분류마다 어울리는 동작과 말.</summary>
        internal static void BeforeRule(SchedEvent e, out string kind, out string line)
        {
            string t = e.TimeText, n = ScheduleStore.Label(e, false);
            switch (e.Kind)
            {
                case SchedKind.Meeting: kind = "search"; line = Loc.TF("{0} {1} 30분 전이야! 자료 한 번 훑어볼까?", t, n); return;
                case SchedKind.Present: kind = "skit:Present"; line = Loc.TF("{0} {1}! 내가 먼저 연습해 볼게", t, n); return;
                case SchedKind.Interview: kind = "skit:Cheer"; line = Loc.TF("{0} {1}! 긴장하지 마, 넌 잘할 거야", t, n); return;
                case SchedKind.Deadline: kind = "skit:Busy"; line = Loc.TF("{0} 마감 30분 전! 마무리 달려 보자", n); return;
                case SchedKind.Outside: kind = "packup"; line = Loc.TF("{0} {1}! 슬슬 나갈 준비하자", t, n); return;
                case SchedKind.Meal: kind = "skit:Laugh"; line = Loc.TF("{0} {1}! 맛있게 먹고 와", t, n); return;
                case SchedKind.Dinner: kind = "skit:Cheer"; line = Loc.TF("{0} {1}! 오늘은 즐기자", t, n); return;
                case SchedKind.Training: kind = "search"; line = Loc.TF("{0} {1}! 노트 챙겼어?", t, n); return;
                case SchedKind.Hospital: kind = "skit:Pat"; line = Loc.TF("{0} {1}! 잊지 말고 다녀와", t, n); return;
                case SchedKind.Birthday: kind = "skit:HeartHug"; line = Loc.TF("{0} {1}! 축하할 준비 됐어?", t, n); return;
                case SchedKind.Workout: kind = "stretch"; line = Loc.TF("{0} {1}! 미리 몸 풀어 두자", t, n); return;
                default: kind = "search"; line = Loc.TF("{0} {1} 30분 전이야", t, n); return;
            }
        }

        internal static bool StartRule(SchedEvent e, out string kind, out string line)
        {
            switch (e.Kind)
            {
                case SchedKind.Meeting: kind = "skit:Hello"; line = Loc.T("회의 시작! 다녀와, 나는 조용히 있을게"); return true;
                case SchedKind.Present: kind = "skit:Cheer"; line = Loc.T("발표 시작! 파이팅!"); return true;
                case SchedKind.Interview: kind = "skit:Cheer"; line = Loc.T("지금이야! 넌 할 수 있어"); return true;
                case SchedKind.Training: kind = "skit:Hello"; line = Loc.T("교육 시작! 열심히 듣고 와"); return true;
                default: kind = line = null; return false;
            }
        }

        internal static bool AfterRule(SchedEvent e, out string kind, out string line)
        {
            switch (e.Kind)
            {
                case SchedKind.Meeting: kind = "skit:Pat"; line = Loc.T("회의 길었지? 수고했어"); return true;
                case SchedKind.Present: kind = "skit:Good"; line = Loc.T("발표 끝! 정말 잘했어"); return true;
                case SchedKind.Interview: kind = "skit:Proud"; line = Loc.T("면접 끝! 고생 많았어, 좋은 결과 있을 거야"); return true;
                case SchedKind.Training: kind = "stretch"; line = Loc.T("교육 끝! 머리 좀 식히자"); return true;
                case SchedKind.Outside: kind = "skit:Hello"; line = Loc.T("다녀왔어? 고생했어!"); return true;
                case SchedKind.Hospital: kind = "skit:Pat"; line = Loc.T("병원 잘 다녀왔어? 몸 잘 챙겨"); return true;
                case SchedKind.Workout: kind = "skit:Proud"; line = Loc.T("운동 끝! 멋지다"); return true;
                default: kind = line = null; return false;
            }
        }
    }

    /// <summary>
    /// 하루 일과·일정 장면을 실제 친구에게 보여 주는 곳(App 이 1초마다 부른다).
    /// AI 가 켜져 있으면 다가오는 장면의 한마디를 미리(약 90분 앞) 한 장면씩 만들어 두고, 모르는 일정 제목은 AI 에게 분류를 묻는다.
    /// AI 가 꺼져 있거나 실패하면 규칙의 말·동작을 쓴다.
    /// </summary>
    internal sealed class DayDirector
    {
        internal sealed class AiLine { internal ChatMood Mood; internal string Text; }
        private readonly App app;
        private readonly Random rng = new Random();
        private List<Scene> plan = new List<Scene>();
        private DateTime planDay = DateTime.MinValue; private string planSig = "";
        private readonly HashSet<string> fired = new HashSet<string>();
        private DateTime firedDay = DateTime.MinValue;
        private double nextShow, nextIdleLine = -1;
        private DayPhase lastPhase; private bool havePhase;

        // AI 일꾼
        private readonly ConcurrentQueue<Action> inbox = new ConcurrentQueue<Action>();
        private readonly Dictionary<string, AiLine> ready = new Dictionary<string, AiLine>();
        private readonly Dictionary<string, double> asked = new Dictionary<string, double>();
        private readonly HashSet<string> classified = new HashSet<string>();
        private bool working; private double aiBackoffUntil;

        internal DayDirector(App app) { this.app = app; }

        /// <summary>점검용: 지금 짜 둔 장면들.</summary>
        internal List<Scene> Plan { get { return plan; } }
        internal string LastShown;

        internal void Tick(double now)
        {
            Action a; while (inbox.TryDequeue(out a)) { try { a(); } catch (Exception e) { FeatureLog.Write(e); } }
            DateTime dt = DailyRoutine.Now;
            double idle = Native.IdleSeconds();
            DailyRoutine.Live = true;
            DailyRoutine.Configure(app.Overtime != null ? app.Overtime.BasicStartMin : 9 * 60, Settings.ParseTime(app.Settings.LunchTime), Settings.ParseTime(app.Settings.LeaveTime));
            DailyRoutine.OvertimeWatch = app.Overtime != null && app.Overtime.WatchOn(dt);
            DailyRoutine.Observe(dt, idle);
            DayPhase phase = DailyRoutine.Phase(dt, idle);
            DailyRoutine.Current = phase;
            DailyRoutine.Quiet = DailyRoutine.Applies && ScheduleStore.QuietNow(dt);
            if (phase != DayPhase.WrapUp && phase != DayPhase.Overtime) DailyRoutine.BagOn = false;

            var o = PlayOptions.Current;
            bool phaseTalk = o.Routine && o.RoutineTalk, sched = ScheduleStore.Enabled;
            string sig = phaseTalk + "|" + sched + "|" + ScheduleStore.Version + "|" + DailyRoutine.StartMin + "|" + DailyRoutine.LunchMin + "|" + DailyRoutine.LeaveMin + "|" + app.Settings.LunchOn + "|" + app.Settings.LeaveOn + "|" + Loc.Code;
            if (planDay != dt.Date || sig != planSig)
            {
                plan = ScenePlanner.Plan(dt.Date, phaseTalk, sched, app.Settings.LunchOn, app.Settings.LeaveOn);
                planDay = dt.Date; planSig = sig;
            }
            if (firedDay != dt.Date) { fired.Clear(); firedDay = dt.Date; }
            if (!havePhase) { havePhase = true; lastPhase = phase; }
            if (phase == DayPhase.Overtime && lastPhase != DayPhase.Overtime && phaseTalk)
            {
                string k, l; DailyRoutine.Transition(DayPhase.Overtime, dt, out k, out l);
                string key = "phase:Overtime:" + dt.ToString("yyyyMMdd");
                if (!plan.Any(s => s.Key == key))
                    plan.Add(new Scene { Key = key, At = dt, Until = dt.AddMinutes(40), Kind = k, Line = l, Priority = 1, Situation = Loc.TF("{0}이야. 지금 시각은 {1}이야", DailyRoutine.Describe(DayPhase.Overtime), dt.ToString("HH:mm")), Moods = DailyRoutine.Moods(DayPhase.Overtime) });
            }
            lastPhase = phase;

            TickAi(now, dt);
            if (app.Paused || app.AllHidden || app.PetOff) return;
            if (idle > 120) return;                        // 자리를 비웠으면 돌아올 때까지 아껴 둔다

            if (now >= nextShow)
            {
                Scene due = plan.Where(s => !fired.Contains(s.Key) && s.IsDue(dt)).OrderByDescending(s => s.Priority).ThenBy(s => s.At).FirstOrDefault();
                if (due != null)
                {
                    // AI 한마디를 만드는 중이면 잠깐(최대 25초) 기다린다
                    double since; bool waiting = AiOn && !ready.ContainsKey(due.Key) && asked.TryGetValue(due.Key, out since) && now - since < 25 && dt < due.Until.AddSeconds(-30);
                    if (!waiting && Show(due, now)) { fired.Add(due.Key); nextShow = now + 45; nextIdleLine = Math.Max(nextIdleLine, now + 15 * 60); }
                    // 오래 지난 시간대 장면은 버린다(다른 장면에 밀려 한참 뒤에 나오면 어색하다)
                    foreach (var s in plan.Where(s => s.Priority == 1 && !fired.Contains(s.Key) && s.IsDue(dt) && s != due && dt > s.At.AddMinutes(20)).ToList()) fired.Add(s.Key);
                }
            }
            TickIdleLine(now);
        }

        private bool AiOn
        {
            get { var c = ChatOptions.Current; return c.Enabled && c.SceneAi; }
        }

        private Pet PickPet()
        {
            return app.LiveWindows.Select(w => w.Pet).FirstOrDefault(p => !p.Hidden && !p.ChatActive && p.CanReact
                && (p.State == PetState.Walk || p.State == PetState.Pause || p.State == PetState.Resting || p.State == PetState.Squish));
        }

        private bool Show(Scene s, double now)
        {
            Pet p = PickPet();
            if (p == null) return false;
            string kind = s.Kind, line = s.Line;
            AiLine ai;
            if (AiOn && ready.TryGetValue(s.Key, out ai))
            {
                line = ai.Text;
                string k = Array.IndexOf(s.Moods, ai.Mood) >= 0 ? DailyRoutine.KindOfMood(ai.Mood) : null;
                if (k != null) kind = k;
            }
            p.PlayScene(app, DailyRoutine.ForChar(kind, p.Art.Id), line, Math.Max(6, Math.Min(12, 3 + line.Length * .12)));
            LastShown = s.Key + " · " + kind + " · " + line;
            return true;
        }

        private void TickIdleLine(double now)
        {
            var o = PlayOptions.Current;
            if (!DailyRoutine.Applies || !o.RoutineTalk || DailyRoutine.Quiet || PlayOptions.IsFocus(DailyRoutine.Now)) return;
            if (nextIdleLine < 0) { nextIdleLine = now + (8 + rng.NextDouble() * 10) * 60; return; }
            if (now < nextIdleLine) return;
            Pet p = app.LiveWindows.Select(w => w.Pet).FirstOrDefault(x => !x.Hidden && !x.ChatActive && x.Bubble == null && (x.State == PetState.Resting || x.State == PetState.Pause));
            if (p == null) { nextIdleLine = now + 60; return; }
            p.Bubble = DailyRoutine.IdleLine(DailyRoutine.Current, rng); p.BubbleUntil = app.Now + 6;
            nextIdleLine = now + (25 + rng.NextDouble() * 20) * 60;
        }

        // ───────── AI: 장면 한마디 미리 만들기 · 일정 분류 ─────────
        private void TickAi(double now, DateTime dt)
        {
            if (!AiOn || working || now < aiBackoffUntil) return;
            // 사용자가 AI 대화 중일 때는 백그라운드 장면·분류 요청으로 첫 대화 응답이 밀리지 않게 양보한다.
            if (app.Chat != null && app.Chat.Active) return;
            var opts = ChatOptions.Current;
            // 1) 분류를 모르는 일정 제목(제목을 보내도 될 때만)
            if (ScheduleStore.TitlesForAi)
            {
                var unknown = ScheduleStore.On(dt).Concat(ScheduleStore.On(dt.AddDays(1))).Where(e => e.Kind == SchedKind.Other && !string.IsNullOrWhiteSpace(e.Title) && !classified.Contains(e.Title))
                    .Select(e => e.Title).Distinct().Take(8).ToList();
                if (unknown.Count > 0)
                {
                    foreach (string t in unknown) classified.Add(t);
                    working = true;
                    new Thread(delegate ()
                    {
                        string reply = LlmClient.Complete(opts, ChatPersona.ClassifyRequest(unknown), 120, .1);
                        var kinds = ChatPersona.ParseClassify(reply, unknown.Count);
                        inbox.Enqueue(() =>
                        {
                            working = false;
                            if (reply == null) { aiBackoffUntil = app.Now + 600; return; }
                            for (int i = 0; i < unknown.Count; i++) if (kinds[i] != SchedKind.Other) ScheduleStore.SetKind(unknown[i], kinds[i]);
                            ScheduleStore.Save();
                        });
                    }) { IsBackground = true }.Start();
                    return;
                }
            }
            // 2) 앞으로 90분 안에 올 장면(또는 지금 나올 장면)의 한마디
            Scene next = plan.Where(s => !fired.Contains(s.Key) && !asked.ContainsKey(s.Key) && s.Until > dt && s.At <= dt.AddMinutes(90))
                .OrderByDescending(s => s.IsDue(dt)).ThenBy(s => s.At).FirstOrDefault();
            if (next == null) return;
            asked[next.Key] = now; working = true;
            int charId = app.LiveWindows.Count > 0 ? app.LiveWindows[0].Pet.Art.Id : 0;
            var msgs = ChatPersona.ScenePrompt(next.Situation, next.Moods, dt, charId);
            string key = next.Key;
            new Thread(delegate ()
            {
                string reply = LlmClient.Complete(opts, msgs, 90, .85);
                AiLine line = ParseScene(reply);
                inbox.Enqueue(() =>
                {
                    working = false;
                    if (reply == null) { aiBackoffUntil = app.Now + 600; return; }
                    if (line != null) ready[key] = line;
                });
            }) { IsBackground = true }.Start();
        }

        /// <summary>AI 의 "[감정] 대사" 한 줄을 말풍선용으로 다듬는다. 쓸 수 없으면 null.</summary>
        internal static AiLine ParseScene(string reply)
        {
            if (string.IsNullOrWhiteSpace(reply)) return null;
            string raw = reply.Trim();
            // 작은 모델이 괄호를 빼고 "Sleepy Zzz..." 처럼 감정 이름부터 쓰면 그 낱말을 감정으로 읽는다
            ChatMood? bare = null;
            if (!raw.StartsWith("["))
                foreach (ChatMood m in Enum.GetValues(typeof(ChatMood)))
                {
                    if (m == ChatMood.Neutral) continue;
                    foreach (string tag in new[] { ChatPersona.TagOf(m), m.ToString() })
                        if (raw.Length > tag.Length + 1 && raw.StartsWith(tag, StringComparison.OrdinalIgnoreCase) && " :-—".IndexOf(raw[tag.Length]) >= 0)
                        { bare = m; raw = raw.Substring(tag.Length).TrimStart(' ', ':', '-', '—'); break; }
                    if (bare.HasValue) break;
                }
            var p = new ReplyParser(2, Loc.IsEn ? 110 : 60);
            p.Feed(raw);
            string text = (p.Text ?? "").Trim();
            if (text.Length < 2) return null;
            return new AiLine { Mood = bare ?? (p.HasTag ? p.Mood : ChatMood.Neutral), Text = text };
        }
    }
}
