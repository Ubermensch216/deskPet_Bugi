using System;
using System.Collections.Generic;

namespace Bugi
{
    /// <summary>사무직의 하루를 나눈 구간. 시각은 사용자의 출근(초과근무 알림의 기본 근무 시작)·점심·퇴근 설정을 기준으로 잡는다.</summary>
    internal enum DayPhase { Night, Dawn, Arrive, Morning, PreLunch, Lunch, Drowsy, Afternoon, WrapUp, Overtime, Evening, Holiday }

    /// <summary>
    /// 하루 일과 따라 하기: 지금 구간을 계산하고, 구간마다 쉬는 동작의 비중·걷는 속도·쉬는 빈도·한마디를 정한다.
    /// 무작위로 고르던 동작에 비중만 더하는 층이라 배고픔·집중 모드·대화·알림이 언제나 먼저다.
    /// 새 표정·소품은 만들지 않고 이미 있는 가이드북 응용동작(p27~36)·쉬는 자세만 쓴다.
    /// </summary>
    internal static class DailyRoutine
    {
        // 기준 시각(자정부터 분). App 이 설정에서 읽어 맞춘다.
        internal static int StartMin = 9 * 60, LunchMin = 12 * 60, LeaveMin = 18 * 60;
        /// <summary>실제 앱에서만 켠다(화면 없는 점검의 무작위 순서를 흔들지 않도록).</summary>
        internal static bool Live;
        /// <summary>점검용 --clock: 시계를 이만큼(분) 옮겨서 본다.</summary>
        internal static double ClockOffsetMinutes;
        /// <summary>오늘 초과근무 알림을 켰으면 퇴근 뒤는 야근 구간이다.</summary>
        internal static bool OvertimeWatch;
        /// <summary>일정 때문에 조용히 지내야 하는 중(회의·발표·면접·교육). ScheduleDirector 가 맞춘다.</summary>
        internal static bool Quiet;
        /// <summary>퇴근 준비(가방 메기)를 마쳐 크로스백(p20)을 메고 있다.</summary>
        internal static bool BagOn;
        /// <summary>지금 구간(App 이 1초마다 맞춘다).</summary>
        internal static DayPhase Current = DayPhase.Morning;
        private static DateTime awayAfterLeave = DateTime.MinValue;

        internal static DateTime Now { get { return DateTime.Now.AddMinutes(ClockOffsetMinutes); } }
        internal static bool Applies { get { return Live && PlayOptions.Current.Routine; } }

        /// <summary>출근·점심·퇴근 시각을 맞춘다. 앞뒤가 맞지 않으면 09:00 · 12:00 · 18:00 을 쓴다.</summary>
        internal static void Configure(int startMin, TimeSpan? lunch, TimeSpan? leave)
        {
            int s = startMin, l = leave.HasValue ? (int)leave.Value.TotalMinutes : 18 * 60;
            if (s <= 0 || s >= 24 * 60 || l <= s + 60) { s = 9 * 60; if (l <= s + 60) l = 18 * 60; }
            int lu = lunch.HasValue ? (int)lunch.Value.TotalMinutes : 12 * 60;
            if (lu <= s + 30 || lu >= l - 30) lu = Math.Max(s + 60, Math.Min(l - 90, 12 * 60));
            StartMin = s; LunchMin = lu; LeaveMin = l;
        }

        /// <summary>쉬는 날: 주말·공휴일·대체공휴일, 그리고 M-DeskCal 에 하루 종일 연차·휴가가 있는 날.</summary>
        internal static bool DayOff(DateTime d) { return OvertimeState.IsHoliday(d) || ScheduleStore.IsLeaveDay(d); }

        /// <summary>퇴근 뒤 30분 넘게 자리를 비웠으면 그날은 더 이상 야근으로 보지 않는다(집에서 켠 PC 등).</summary>
        internal static void Observe(DateTime now, double idleSeconds)
        {
            if (now.Hour * 60 + now.Minute >= LeaveMin && idleSeconds >= 30 * 60) awayAfterLeave = now.Date;
        }

        internal static DayPhase Phase(DateTime now, double idleSeconds)
        {
            int t = now.Hour * 60 + now.Minute;
            if (now.Hour >= 23 || now.Hour < 5) return DayPhase.Night;
            if (DayOff(now)) return DayPhase.Holiday;
            if (t < StartMin - 30) return DayPhase.Dawn;
            if (t < StartMin + 30) return DayPhase.Arrive;
            if (t < LunchMin - 30) return DayPhase.Morning;
            if (t < LunchMin) return DayPhase.PreLunch;
            if (t < LunchMin + 60) return DayPhase.Lunch;
            if (t < Math.Min(LunchMin + 150, LeaveMin - 30)) return DayPhase.Drowsy;
            if (t < LeaveMin - 30) return DayPhase.Afternoon;
            if (t < LeaveMin) return DayPhase.WrapUp;
            if (OvertimeWatch) return DayPhase.Overtime;
            if (t >= LeaveMin + 30 && idleSeconds < 10 * 60 && awayAfterLeave != now.Date) return DayPhase.Overtime;
            return DayPhase.Evening;
        }

        /// <summary>구간이 시작되는 시각(자정부터 분). 그날 첫 장면을 미리 만들 때 쓴다. 야근·쉬는 날은 -1.</summary>
        internal static int PhaseStart(DayPhase p)
        {
            switch (p)
            {
                case DayPhase.Dawn: return 5 * 60;
                case DayPhase.Arrive: return StartMin - 30;
                case DayPhase.Morning: return StartMin + 30;
                case DayPhase.PreLunch: return LunchMin - 30;
                case DayPhase.Lunch: return LunchMin;
                case DayPhase.Drowsy: return LunchMin + 60;
                case DayPhase.Afternoon: return Math.Min(LunchMin + 150, LeaveMin - 30);
                case DayPhase.WrapUp: return LeaveMin - 30;
                case DayPhase.Evening: return LeaveMin;
                case DayPhase.Night: return 23 * 60;
                default: return -1;
            }
        }

        /// <summary>AI·말풍선이 쓰는 구간 설명.</summary>
        internal static string Describe(DayPhase p)
        {
            switch (p)
            {
                case DayPhase.Night: return Loc.T("한밤중이라 잘 시간");
                case DayPhase.Dawn: return Loc.T("출근 전 이른 아침");
                case DayPhase.Arrive: return Loc.T("막 출근한 아침");
                case DayPhase.Morning: return Loc.T("한창 일하는 오전");
                case DayPhase.PreLunch: return Loc.T("점심 직전이라 배고픈 시간");
                case DayPhase.Lunch: return Loc.T("점심시간");
                case DayPhase.Drowsy: return Loc.T("점심 먹고 졸린 오후 시간");
                case DayPhase.Afternoon: return Loc.T("오후 업무 시간");
                case DayPhase.WrapUp: return Loc.T("퇴근 30분 전이라 들뜬 시간");
                case DayPhase.Overtime: return Loc.T("퇴근 시간이 지났는데 아직 일하는 야근 중");
                case DayPhase.Evening: return Loc.T("퇴근 뒤 쉬는 저녁");
                default: return Loc.T("쉬는 날");
            }
        }

        // ───────── 동작 비중 ─────────
        /// <summary>걷는 속도 배율.</summary>
        internal static double WalkScale
        {
            get
            {
                if (!Applies) return 1;
                if (Quiet) return .8;
                switch (Current)
                {
                    case DayPhase.Night: case DayPhase.Dawn: return .7;
                    case DayPhase.Drowsy: return .72;
                    case DayPhase.Overtime: return .8;
                    case DayPhase.Morning: case DayPhase.Afternoon: return 1.12;
                    case DayPhase.WrapUp: return 1.2;
                    default: return 1;
                }
            }
        }

        /// <summary>다음 쉬기까지의 간격 배율(작을수록 자주 쉰다).</summary>
        internal static double IdleScale
        {
            get
            {
                if (!Applies) return 1;
                if (Quiet) return .6;
                switch (Current)
                {
                    case DayPhase.Night: case DayPhase.Dawn: return .55;
                    case DayPhase.Drowsy: case DayPhase.Lunch: case DayPhase.Evening: case DayPhase.Holiday: return .7;
                    case DayPhase.Morning: case DayPhase.Afternoon: return 1.25;
                    default: return 1;
                }
            }
        }

        private struct W { internal string Kind; internal double Weight; internal W(string k, double w) { Kind = k; Weight = w; } }

        /// <summary>
        /// 구간마다 쉬는 동작의 비중. 종류 글은 Pet.Demonstrate 와 같은 이름("sit", "skit:Busy" …)이다.
        /// 부캉이는 응용동작 대신 자기 자세로 바꿔 쓴다(ForChar).
        /// </summary>
        private static W[] Table(DayPhase p, DateTime now)
        {
            bool monday = now.DayOfWeek == DayOfWeek.Monday, friday = now.DayOfWeek == DayOfWeek.Friday;
            if (Quiet) return new[] { new W("sit", 3), new W("search", 2), new W("cross", 1), new W("daydream", 1) };
            switch (p)
            {
                case DayPhase.Night: return new[] { new W("sleep", 5), new W("lie", 3), new W("doze", 2), new W("stretch", 1) };
                case DayPhase.Dawn: return new[] { new W("doze", 3), new W("stretch", 3), new W("sleep", 2), new W("sit", 1) };
                case DayPhase.Arrive: return new[] { new W("stretch", 3), new W("search", 3), new W("skit:Hello", 2), new W("bow", 1), new W(monday ? "skit:Blank" : "sit", 2) };
                case DayPhase.Morning: return new[] { new W("skit:Busy", 4), new W("search", 3), new W("skit:Present", 2), new W("cross", 1), new W("skit:Okay", 1), new W(monday ? "skit:Blank" : "sit", 1) };
                case DayPhase.PreLunch: return new[] { new W("daydream", 2), new W("scratch", 2), new W("search", 2), new W("sit", 1) };
                case DayPhase.Lunch: return new[] { new W("sit", 2), new W("selfie", 2), new W("skit:Travel", 1), new W("lie", 2), new W("sleep", 2), new W("skit:Laugh", 1) };
                case DayPhase.Drowsy: return new[] { new W("doze", 4), new W("daydream", 3), new W("stretch", 2), new W("sleep", 1) };
                case DayPhase.Afternoon: return new[] { new W("skit:Busy", 3), new W("search", 2), new W("skit:Present", 1), new W("skit:Good", 1), new W("skit:Okay", 1), new W("stretch", 1) };
                case DayPhase.WrapUp: return friday
                    ? new[] { new W("skit:Cheer", 3), new W("skit:Laugh", 2), new W("packup", 2), new W("skit:Hello", 1) }
                    : new[] { new W("packup", 3), new W("skit:Cheer", 2), new W("skit:Hello", 1), new W("stretch", 1) };
                case DayPhase.Overtime: return new[] { new W("skit:Busy", 3), new W("daydream", 2), new W("doze", 2), new W("skit:Pat", 1), new W("skit:Cheer", 1) };
                case DayPhase.Evening: return new[] { new W("lie", 3), new W("sit", 2), new W("skit:Laugh", 1), new W("cool", 1), new W("skit:Travel", 1) };
                default: return new[] { new W("skit:Travel", 3), new W("lie", 2), new W("skit:Laugh", 2), new W("cool", 2), new W("selfie", 1), new W("sleep", 1) };
            }
        }

        /// <summary>쉬는 동작을 일과에 맞춰 고른다(약 60%). 고르지 않았으면 null — 원래 무작위 고르기를 쓴다.</summary>
        internal static string PickRest(int artId, Random rng)
        {
            if (!Applies) return null;
            if (!Quiet && rng.NextDouble() > .6) return null;
            W[] table = Table(Current, Now);
            double sum = 0; foreach (var w in table) sum += w.Weight;
            double r = rng.NextDouble() * sum;
            foreach (var w in table) { r -= w.Weight; if (r <= 0) return ForChar(w.Kind, artId); }
            return ForChar(table[table.Length - 1].Kind, artId);
        }

        /// <summary>부캉이는 가이드북 응용동작·스마트 안경 검색 대신 자기 동작으로 바꾼다.</summary>
        internal static string ForChar(string kind, int artId)
        {
            if (kind == null) return null;
            if (artId != 1)
            {
                // 셀카·선글라스 두둥은 부캉이 몫이다(부기는 가이드북 응용동작으로)
                if (kind == "selfie") return "skit:Laugh";
                if (kind == "cool") return "lie";
                return kind;
            }
            switch (kind)
            {
                case "search": case "skit:Busy": case "cross": return "sit";
                case "skit:Present": return "guide";
                case "skit:Hello": return "wave";
                case "skit:Cheer": return "flag";
                case "skit:Good": case "skit:Proud": case "skit:Okay": return "idcard";
                case "skit:Laugh": return "cool";
                case "skit:Travel": return "selfie";
                case "skit:Pat": case "skit:HeartHug": case "packup": return "bow";
                case "skit:Blank": return "daydream";
                default: return kind.StartsWith("skit:") ? "sit" : kind;
            }
        }

        // ───────── 시간대 한마디 ─────────
        /// <summary>구간이 바뀔 때 한 번 보여 주는 동작과 말(규칙). AI 가 꺼져 있거나 늦으면 이걸 쓴다.</summary>
        internal static void Transition(DayPhase p, DateTime now, out string kind, out string line)
        {
            bool monday = now.DayOfWeek == DayOfWeek.Monday, friday = now.DayOfWeek == DayOfWeek.Friday;
            switch (p)
            {
                case DayPhase.Dawn: kind = "stretch"; line = Loc.T("으아~ 좋은 아침... 아직 눈이 안 떠져"); return;
                case DayPhase.Arrive:
                    if (monday) { kind = "skit:Blank"; line = Loc.T("월요일이라고...? 네..? 그래도 같이 힘내자"); return; }
                    kind = "skit:Hello"; line = Loc.T("좋은 아침! 오늘도 같이 힘내자"); return;
                case DayPhase.Morning: kind = "search"; line = Loc.T("자, 오전 집중 시간! 나도 옆에서 일할게"); return;
                case DayPhase.PreLunch: kind = "scratch"; line = Loc.T("슬슬 배고파지는데... 점심 뭐 먹지?"); return;
                case DayPhase.Lunch: kind = "skit:Laugh"; line = Loc.T("점심시간이다! 맛있게 먹고 와"); return;
                case DayPhase.Drowsy: kind = "doze"; line = Loc.T("밥 먹었더니 눈꺼풀이 무거워..."); return;
                case DayPhase.Afternoon: kind = "skit:Busy"; line = Loc.T("졸음 끝! 오후도 힘내 보자"); return;
                case DayPhase.WrapUp:
                    if (friday) { kind = "skit:Cheer"; line = Loc.T("불금이다! 조금만 버티면 주말이야"); return; }
                    kind = "packup"; line = Loc.T("퇴근 30분 전! 나는 벌써 가방 챙겼어"); return;
                case DayPhase.Overtime: kind = "skit:Pat"; line = Loc.T("아직 일해? 무리하지 마, 내가 옆에 있을게"); return;
                case DayPhase.Evening: kind = "lie"; line = Loc.T("오늘 하루도 수고했어! 푹 쉬자"); return;
                case DayPhase.Night: kind = "sleep"; line = Loc.T("졸려... 이제 자러 가자"); return;
                default: kind = "skit:Travel"; line = Loc.T("오늘은 쉬는 날! 마음 편히 놀자"); return;
            }
        }

        /// <summary>쉬다가 가끔 하는 혼잣말(규칙).</summary>
        internal static string IdleLine(DayPhase p, Random rng)
        {
            string[] pool;
            switch (p)
            {
                case DayPhase.Night: pool = new[] { Loc.T("이 시간까지 깨어 있어도 괜찮아?"), Loc.T("하암... 눈이 감겨"), Loc.T("내일을 위해 이제 쉬자") }; break;
                case DayPhase.Dawn: pool = new[] { Loc.T("하암... 아침은 언제나 졸려"), Loc.T("물 한 잔 마시고 시작하자") }; break;
                case DayPhase.Arrive: pool = new[] { Loc.T("오늘 할 일부터 같이 볼까?"), Loc.T("출근길 고생했어!"), Loc.T("기지개 한 번 켜고 시작!") }; break;
                case DayPhase.Morning: pool = new[] { Loc.T("집중 모드! 쓱쓱 싹싹"), Loc.T("오전엔 머리가 잘 돌아가지"), Loc.T("물 마시는 것도 잊지 마!") }; break;
                case DayPhase.PreLunch: pool = new[] { Loc.T("배에서 꼬르륵 소리 들렸어?"), Loc.T("오늘 점심 메뉴 정했어?") }; break;
                case DayPhase.Lunch: pool = new[] { Loc.T("밥 먹고 잠깐 산책 어때?"), Loc.T("점심은 든든하게!"), Loc.T("쉬는 시간엔 푹 쉬자") }; break;
                case DayPhase.Drowsy: pool = new[] { Loc.T("꾸벅... 아, 안 졸았어!"), Loc.T("잠깐 일어나서 스트레칭 하자"), Loc.T("커피 한 잔이 필요한 시간...") }; break;
                case DayPhase.Afternoon: pool = new[] { Loc.T("오후도 절반 지났어!"), Loc.T("어깨 한 번 돌려 봐"), Loc.T("조금만 더 힘내자") }; break;
                case DayPhase.WrapUp: pool = new[] { Loc.T("곧 퇴근이다! 마무리하자"), Loc.T("오늘 한 일 정리해 둘까?") }; break;
                case DayPhase.Overtime: pool = new[] { Loc.T("야근은 몸에 안 좋아..."), Loc.T("저녁은 먹었어?"), Loc.T("너무 늦기 전에 마무리하자") }; break;
                case DayPhase.Evening: pool = new[] { Loc.T("오늘 하루 어땠어?"), Loc.T("저녁엔 나도 쉬는 시간!") }; break;
                default: pool = new[] { Loc.T("쉬는 날엔 늦잠이 최고야"), Loc.T("오늘은 일 생각 하지 말자"), Loc.T("어디 놀러 가고 싶다~") }; break;
            }
            return pool[rng.Next(pool.Length)];
        }

        /// <summary>AI 에게 장면으로 알려 줄 때 고를 수 있는 감정(구간에 어울리는 것만).</summary>
        internal static ChatMood[] Moods(DayPhase p)
        {
            switch (p)
            {
                case DayPhase.Night: case DayPhase.Dawn: case DayPhase.Drowsy: return new[] { ChatMood.Sleepy, ChatMood.Blank, ChatMood.Greet };
                case DayPhase.Arrive: return new[] { ChatMood.Greet, ChatMood.Cheer, ChatMood.Blank };
                case DayPhase.Morning: case DayPhase.Afternoon: return new[] { ChatMood.Busy, ChatMood.Cheer, ChatMood.Explain };
                case DayPhase.PreLunch: return new[] { ChatMood.Hungry, ChatMood.Think, ChatMood.Joy };
                case DayPhase.Lunch: return new[] { ChatMood.Joy, ChatMood.Laugh, ChatMood.Hungry };
                case DayPhase.WrapUp: return new[] { ChatMood.Cheer, ChatMood.Joy, ChatMood.Laugh };
                case DayPhase.Overtime: return new[] { ChatMood.Comfort, ChatMood.Cheer, ChatMood.Sleepy };
                case DayPhase.Evening: return new[] { ChatMood.Comfort, ChatMood.Joy, ChatMood.Praise };
                default: return new[] { ChatMood.Joy, ChatMood.Travel, ChatMood.Laugh };
            }
        }

        /// <summary>AI 가 고른 감정 → 동작 종류(가이드북 응용동작 · 쉬는 자세만). 없으면 null.</summary>
        internal static string KindOfMood(ChatMood m)
        {
            if (m == ChatMood.Sleepy) return "doze";
            if (m == ChatMood.Hungry) return "scratch";
            if (m == ChatMood.Think) return "search";
            Skit s; return Pet.MoodSkit(m, out s) ? "skit:" + s : null;
        }

        /// <summary>먼저 말 걸기(선톡)에 쓰는 상황.</summary>
        internal static string ProactiveReason(DateTime now)
        {
            string ev = ScheduleStore.NextLine(now, 90);
            if (ev != null) return ev;
            return Loc.TF("지금은 {0}이야", Describe(Current));
        }
    }
}
