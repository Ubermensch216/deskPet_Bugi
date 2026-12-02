using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Bugi
{
    /// <summary>일정 분류. 말과 동작을 고르는 데만 쓴다.</summary>
    internal enum SchedKind { Other, Meeting, Present, Deadline, Outside, Meal, Dinner, Training, Interview, Hospital, Leave, Birthday, Workout, Personal }

    /// <summary>M-DeskCal 이 보내 준 일정 하나(반복 일정은 M-DeskCal 이 날짜마다 펼쳐서 보낸다).</summary>
    internal sealed class SchedEvent
    {
        internal string Id = "", Title = "";
        internal DateTime Date;
        internal TimeSpan? Start, End;
        internal bool AllDay, Todo, Done;
        internal List<string> Tags = new List<string>();
        internal SchedKind Kind;
        internal bool KindByAi;

        internal bool Timed { get { return !AllDay && !Todo && Start.HasValue; } }
        internal DateTime StartAt { get { return Date + (Start ?? TimeSpan.Zero); } }
        internal DateTime EndAt
        {
            get
            {
                if (!Start.HasValue) return Date.AddDays(1);
                if (End.HasValue && End.Value > Start.Value) return Date + End.Value;
                return StartAt.AddMinutes(60);
            }
        }
        internal string TimeText { get { return Start.HasValue ? Start.Value.ToString(@"hh\:mm", CultureInfo.InvariantCulture) : ""; } }
    }

    internal sealed class SchedCountdown { internal string Title = ""; internal int Days; internal DateTime Base; }

    /// <summary>
    /// M-DeskCal 에서 받은 오늘·내일 일정(로컬 API PUT /api/schedule). 부기를 다시 켜도 남도록 %AppData%\부기\부기_일정.json 에 둔다.
    /// 일정 본문은 받지 않고, M-DeskCal 이 제목 공유를 끄면(또는 내용 잠금 중이면) 제목 없이 시각·분류만 받는다.
    /// </summary>
    internal static class ScheduleStore
    {
        internal const int MaxEvents = 200, MaxTitle = 100, MaxTags = 10, MaxCountdowns = 20;
        internal static readonly List<SchedEvent> Events = new List<SchedEvent>();
        internal static readonly List<SchedCountdown> Countdowns = new List<SchedCountdown>();
        internal static bool TitlesShared = true;
        internal static DateTime ReceivedAt = DateTime.MinValue;
        internal static string Source = "";
        /// <summary>바뀔 때마다 하나씩 올라간다(장면을 다시 짜는 신호).</summary>
        internal static int Version;
        internal const string Name = "부기_일정.json";
        internal static string FilePath { get { return Path.Combine(Paths.Dir, Name); } }
        internal static bool Enabled { get { return PlayOptions.Current.ScheduleReact; } }
        internal static bool HasData { get { return ReceivedAt != DateTime.MinValue; } }

        // ───────── 받기 · 저장 ─────────
        /// <summary>받은 JSON 을 반영한다. 잘못됐으면 오류 이름을, 됐으면 null 을 돌려준다.</summary>
        internal static string Apply(object payload, DateTime now, out int count)
        {
            count = 0;
            var root = Json.Object(payload);
            if (root == null) return "json_object_required";
            var list = Json.Get(root, "events") as List<object>;
            if (list == null) return "events_required";
            var events = new List<SchedEvent>();
            foreach (object o in list)
            {
                if (events.Count >= MaxEvents) break;
                var e = Parse(o);
                if (e != null) events.Add(e);
            }
            var cds = new List<SchedCountdown>();
            var cl = Json.Get(root, "countdowns") as List<object>;
            DateTime baseDay = ParseDate(Json.Str(root, "today")) ?? now.Date;
            if (cl != null)
                foreach (object o in cl)
                {
                    if (cds.Count >= MaxCountdowns) break;
                    string t = Trim(Json.Str(o, "title"), MaxTitle); object d = Json.Get(o, "days");
                    DateTime cb = ParseDate(Json.Str(o, "base")) ?? baseDay;
                    if (d is double) cds.Add(new SchedCountdown { Title = t, Days = (int)Math.Round((double)d), Base = cb });
                }
            object titles = Json.Get(root, "titles");
            lock (Events)
            {
                Events.Clear(); Events.AddRange(events);
                Countdowns.Clear(); Countdowns.AddRange(cds);
                TitlesShared = !(titles is bool) || (bool)titles;
                Source = Trim(Json.Str(root, "source") ?? "", 40);
                object rv = Json.Get(root, "received"); DateTime ra;
                ReceivedAt = rv is string && DateTime.TryParse((string)rv, CultureInfo.InvariantCulture, DateTimeStyles.None, out ra) ? ra : now;
                Version++;
            }
            count = events.Count;
            return null;
        }

        private static SchedEvent Parse(object o)
        {
            DateTime? date = ParseDate(Json.Str(o, "date"));
            if (!date.HasValue) return null;
            var e = new SchedEvent { Date = date.Value };
            e.Id = Trim(Json.Str(o, "id") ?? "", 80);
            e.Title = Trim(Json.Str(o, "title") ?? "", MaxTitle);
            e.Start = Settings.ParseTime(Json.Str(o, "start"));
            e.End = Settings.ParseTime(Json.Str(o, "end"));
            e.AllDay = Json.Flag(o, "allDay") || !e.Start.HasValue;
            e.Todo = (Json.Str(o, "kind") ?? "") == "todo";
            e.Done = Json.Flag(o, "done");
            var tags = Json.Get(o, "tags") as List<object>;
            if (tags != null) foreach (object t in tags) { string s = t as string; if (!string.IsNullOrWhiteSpace(s) && e.Tags.Count < MaxTags) e.Tags.Add(Trim(s.TrimStart('#'), 30)); }
            SchedKind k;
            string cat = Json.Str(o, "category");
            if (cat != null && Enum.TryParse(cat, true, out k) && Enum.IsDefined(typeof(SchedKind), k)) { e.Kind = k; e.KindByAi = Json.Flag(o, "ai"); }
            else e.Kind = Classify(e.Title, e.Tags);
            return e;
        }

        private static DateTime? ParseDate(string s)
        {
            DateTime d;
            return s != null && DateTime.TryParseExact(s.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d) ? (DateTime?)d.Date : null;
        }

        private static string Trim(string s, int max)
        {
            s = (s ?? "").Replace('\r', ' ').Replace('\n', ' ').Trim();
            return s.Length > max ? s.Substring(0, max) : s;
        }

        internal static void Clear()
        {
            lock (Events) { Events.Clear(); Countdowns.Clear(); ReceivedAt = DateTime.MinValue; Source = ""; Version++; }
            try { if (File.Exists(FilePath)) File.Delete(FilePath); } catch { }
        }

        internal static bool Save()
        {
            var b = new StringBuilder();
            lock (Events)
            {
                b.Append("{\"source\":").Append(Json.Quote(Source)).Append(",\"received\":").Append(Json.Quote(ReceivedAt.ToString("s", CultureInfo.InvariantCulture)));
                b.Append(",\"titles\":").Append(TitlesShared ? "true" : "false").Append(",\"events\":[");
                for (int i = 0; i < Events.Count; i++)
                {
                    var e = Events[i]; if (i > 0) b.Append(',');
                    b.Append("{\"id\":").Append(Json.Quote(e.Id)).Append(",\"date\":").Append(Json.Quote(e.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
                    if (e.Start.HasValue && !e.AllDay) b.Append(",\"start\":").Append(Json.Quote(e.TimeText));
                    if (e.End.HasValue && !e.AllDay) b.Append(",\"end\":").Append(Json.Quote(e.End.Value.ToString(@"hh\:mm", CultureInfo.InvariantCulture)));
                    b.Append(",\"allDay\":").Append(e.AllDay ? "true" : "false").Append(",\"kind\":").Append(e.Todo ? "\"todo\"" : "\"event\"");
                    b.Append(",\"done\":").Append(e.Done ? "true" : "false").Append(",\"title\":").Append(Json.Quote(e.Title));
                    b.Append(",\"tags\":[").Append(string.Join(",", e.Tags.Select(Json.Quote).ToArray())).Append(']');
                    b.Append(",\"category\":").Append(Json.Quote(e.Kind.ToString())).Append(",\"ai\":").Append(e.KindByAi ? "true" : "false").Append('}');
                }
                b.Append("],\"countdowns\":[");
                for (int i = 0; i < Countdowns.Count; i++)
                {
                    var c = Countdowns[i]; if (i > 0) b.Append(',');
                    b.Append("{\"title\":").Append(Json.Quote(c.Title)).Append(",\"days\":").Append(c.Days.ToString(CultureInfo.InvariantCulture))
                        .Append(",\"base\":").Append(Json.Quote(c.Base.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))).Append('}');
                }
                b.Append("]}");
            }
            try { Directory.CreateDirectory(Paths.Dir); File.WriteAllText(FilePath, b.ToString(), new UTF8Encoding(false)); return true; }
            catch { return false; }
        }

        internal static void Load()
        {
            try
            {
                if (!File.Exists(FilePath)) return;
                int n; Apply(Json.Parse(File.ReadAllText(FilePath, Encoding.UTF8)), DateTime.Now, out n);
            }
            catch { }
        }

        /// <summary>AI 가 분류한 결과를 반영한다(같은 제목은 모두).</summary>
        internal static void SetKind(string title, SchedKind kind)
        {
            lock (Events) foreach (var e in Events) if (e.Title == title && e.Kind == SchedKind.Other) { e.Kind = kind; e.KindByAi = true; }
            Version++;
        }

        // ───────── 묻기 ─────────
        internal static List<SchedEvent> On(DateTime date)
        {
            if (!Enabled) return new List<SchedEvent>();
            lock (Events) return Events.Where(e => e.Date == date.Date).OrderBy(e => e.AllDay ? 0 : 1).ThenBy(e => e.Start ?? TimeSpan.Zero).ToList();
        }

        /// <summary>하루 종일 연차·휴가가 잡힌 날(반차는 빼고).</summary>
        internal static bool IsLeaveDay(DateTime d)
        {
            if (!Enabled) return false;
            lock (Events) return Events.Any(e => e.Date == d.Date && e.AllDay && !e.Todo && e.Kind == SchedKind.Leave && !IsHalf(e.Title));
        }

        private static bool IsHalf(string title) { string t = (title ?? "").ToLowerInvariant(); return t.Contains("반차") || t.Contains("반반차") || t.Contains("half"); }

        /// <summary>지금 진행 중인 시각 일정.</summary>
        internal static List<SchedEvent> Ongoing(DateTime now)
        {
            return On(now).Where(e => e.Timed && !e.Done && now >= e.StartAt && now < e.EndAt).ToList();
        }

        /// <summary>조용히 지내야 하는 일정이 진행 중인가(회의·발표·면접·교육).</summary>
        internal static bool QuietNow(DateTime now)
        {
            return Ongoing(now).Any(e => e.Kind == SchedKind.Meeting || e.Kind == SchedKind.Present || e.Kind == SchedKind.Interview || e.Kind == SchedKind.Training);
        }

        /// <summary>앞으로 within 분 안에 시작하는 첫 시각 일정.</summary>
        internal static SchedEvent Next(DateTime now, int withinMinutes)
        {
            return On(now).Where(e => e.Timed && !e.Done && e.StartAt > now && e.StartAt <= now.AddMinutes(withinMinutes)).OrderBy(e => e.StartAt).FirstOrDefault();
        }

        /// <summary>오늘 남은 할 일 수.</summary>
        internal static int OpenTodos(DateTime now) { return On(now).Count(e => e.Todo && !e.Done); }

        /// <summary>AI(대화·선톡)에게 알려 줄 다음 일정 한 줄. 없으면 null.</summary>
        internal static string NextLine(DateTime now, int withinMinutes)
        {
            var e = Next(now, withinMinutes);
            if (e == null) return null;
            int mins = Math.Max(1, (int)Math.Round((e.StartAt - now).TotalMinutes));
            return Loc.TF("{0}분 뒤 {1}에 {2} 일정이 있어", mins, e.TimeText, Label(e, true));
        }

        /// <summary>제목을 써도 되면 제목을, 아니면 분류 이름을 쓴다. forAi: EXAONE(외부 서비스)에는 따로 허락했을 때만 제목을 보낸다.</summary>
        internal static string Label(SchedEvent e, bool forAi)
        {
            bool title = TitlesShared && !string.IsNullOrWhiteSpace(e.Title) && (!forAi || !ChatOptions.Current.IsExaone || ChatOptions.Current.ScheduleCloud);
            return title ? "'" + e.Title + "'" : KindName(e.Kind);
        }

        internal static bool TitlesForAi { get { return TitlesShared && (!ChatOptions.Current.IsExaone || ChatOptions.Current.ScheduleCloud); } }

        internal static string KindName(SchedKind k)
        {
            switch (k)
            {
                case SchedKind.Meeting: return Loc.T("회의");
                case SchedKind.Present: return Loc.T("발표");
                case SchedKind.Deadline: return Loc.T("마감");
                case SchedKind.Outside: return Loc.T("외근");
                case SchedKind.Meal: return Loc.T("식사 약속");
                case SchedKind.Dinner: return Loc.T("회식");
                case SchedKind.Training: return Loc.T("교육");
                case SchedKind.Interview: return Loc.T("면접");
                case SchedKind.Hospital: return Loc.T("병원");
                case SchedKind.Leave: return Loc.T("휴가");
                case SchedKind.Birthday: return Loc.T("기념일");
                case SchedKind.Workout: return Loc.T("운동");
                case SchedKind.Personal: return Loc.T("개인 일정");
                default: return Loc.T("일정");
            }
        }

        // ───────── 분류(규칙) ─────────
        private struct Rule { internal SchedKind Kind; internal string[] Ko; internal string[] En; }
        private static readonly Rule[] Rules =
        {
            new Rule { Kind = SchedKind.Leave, Ko = new[] { "연차", "휴가", "반차", "월차", "휴무", "쉬는 날", "리프레시" }, En = new[] { "day off", "vacation", "pto", "holiday", "leave", "time off" } },
            new Rule { Kind = SchedKind.Interview, Ko = new[] { "면접", "인터뷰" }, En = new[] { "interview" } },
            new Rule { Kind = SchedKind.Birthday, Ko = new[] { "생일", "기념일", "생신", "돌잔치" }, En = new[] { "birthday", "anniversary", "bday" } },
            new Rule { Kind = SchedKind.Present, Ko = new[] { "발표", "보고회", "보고", "프레젠테이션", "시연", "데모", "브리핑", "피티" }, En = new[] { "presentation", "present", "demo", "pitch", "briefing", "keynote" } },
            new Rule { Kind = SchedKind.Deadline, Ko = new[] { "마감", "제출", "데드라인", "기한", "납품", "배포", "릴리즈", "출시", "오픈" }, En = new[] { "deadline", "due", "submit", "submission", "release", "launch", "ship" } },
            new Rule { Kind = SchedKind.Dinner, Ko = new[] { "회식", "송년회", "신년회", "환영회", "환송회", "뒤풀이", "망년회" }, En = new[] { "team dinner", "company dinner", "party", "drinks" } },
            new Rule { Kind = SchedKind.Outside, Ko = new[] { "출장", "외근", "방문", "현장", "고객사" }, En = new[] { "business trip", "trip", "visit", "onsite", "on-site", "field" } },
            new Rule { Kind = SchedKind.Training, Ko = new[] { "교육", "강의", "세미나", "워크숍", "워크샵", "연수", "스터디", "웨비나", "수업", "강좌" }, En = new[] { "training", "seminar", "workshop", "lecture", "webinar", "study", "class", "course" } },
            new Rule { Kind = SchedKind.Hospital, Ko = new[] { "병원", "진료", "치과", "검진", "건강검진", "한의원", "약국", "내과", "안과", "피부과" }, En = new[] { "hospital", "clinic", "dentist", "doctor", "checkup", "check-up" } },
            new Rule { Kind = SchedKind.Meeting, Ko = new[] { "회의", "미팅", "회의실", "스크럼", "스탠드업", "면담", "원온원", "리뷰", "협의", "주간보고", "킥오프", "컨콜", "화상" }, En = new[] { "meeting", "mtg", "sync", "standup", "stand-up", "scrum", "1:1", "1on1", "review", "kickoff", "call", "zoom", "teams" } },
            new Rule { Kind = SchedKind.Meal, Ko = new[] { "점심", "저녁", "식사", "약속", "브런치", "커피", "밥" }, En = new[] { "lunch", "dinner", "brunch", "coffee", "breakfast", "meal" } },
            new Rule { Kind = SchedKind.Workout, Ko = new[] { "운동", "헬스", "요가", "필라테스", "수영", "러닝", "조깅", "골프", "축구", "등산", "크로스핏" }, En = new[] { "gym", "yoga", "workout", "run", "running", "jog", "swim", "pilates", "golf", "hike" } },
            new Rule { Kind = SchedKind.Personal, Ko = new[] { "은행", "이사", "택배", "미용실", "가족", "데이트" }, En = new[] { "bank", "haircut", "family", "date night" } },
        };

        /// <summary>#주제 태그를 먼저, 그다음 제목의 낱말로 나눈다. 모르면 Other(그때 AI 가 켜져 있으면 AI 가 나눈다).</summary>
        internal static SchedKind Classify(string title, IEnumerable<string> tags)
        {
            if (tags != null)
                foreach (string tag in tags)
                {
                    SchedKind k = Match(tag);
                    if (k != SchedKind.Other) return k;
                }
            return Match(title);
        }

        private static SchedKind Match(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return SchedKind.Other;
            string lo = text.ToLowerInvariant();
            foreach (var r in Rules)
            {
                foreach (string k in r.Ko) if (lo.Contains(k)) return r.Kind;
                foreach (string k in r.En) if (Regex.IsMatch(lo, @"(^|[^a-z0-9])" + Regex.Escape(k) + @"($|[^a-z0-9])")) return r.Kind;
            }
            if (Regex.IsMatch(text, @"(^|[^A-Za-z])PT($|[^A-Za-z])") && !lo.Contains("헬스")) return SchedKind.Present;
            return SchedKind.Other;
        }

        /// <summary>AI 가 돌려준 분류 이름(한국어·영어) → 분류.</summary>
        internal static SchedKind KindFromName(string name)
        {
            string n = (name ?? "").Trim().Trim('.', '"', '\'', '[', ']').ToLowerInvariant();
            foreach (SchedKind k in Enum.GetValues(typeof(SchedKind)))
                if (n == k.ToString().ToLowerInvariant()) return k;
            string[][] ko =
            {
                new[] { "기타" }, new[] { "회의" }, new[] { "발표" }, new[] { "마감" }, new[] { "외근", "출장" }, new[] { "식사" }, new[] { "회식" },
                new[] { "교육" }, new[] { "면접" }, new[] { "병원" }, new[] { "휴가", "연차" }, new[] { "생일", "기념일" }, new[] { "운동" }, new[] { "개인" },
            };
            for (int i = 0; i < ko.Length; i++) foreach (string w in ko[i]) if (n.StartsWith(w)) return (SchedKind)i;
            return SchedKind.Other;
        }
    }
}
