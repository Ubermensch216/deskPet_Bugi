using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;

namespace Bugi
{
    /// <summary>사용자가 직접 만드는 알람 한 개: 시각 + 내용. 매일 그 시각에 큰 부기(또는 말풍선)로 알려 준다.</summary>
    internal sealed class UserAlarm
    {
        public bool On = true; public string Time = "09:00"; public string Msg = "";
        public bool Repeat = true;                    // true: 매일 반복 · false: 다음 그 시각에 한 번만 울리고 스스로 꺼진다
        internal DateTime Done = DateTime.MinValue;   // 오늘 이미 울렸는지(저장하지 않음)
        internal bool FiredOff;                       // 한 번만 울리고 꺼졌음을 설정창에 알리는 표시(저장하지 않음)
        internal string Text { get { return string.IsNullOrWhiteSpace(Msg) ? Loc.T("알람 시간이야!") : Msg; } }
    }

    /// <summary>알림·낮잠·정각 알림 설정 (부기_설정.ini).</summary>
    internal sealed class Settings
    {
        internal const int MaxAlarms = 12;
        public List<UserAlarm> Alarms = new List<UserAlarm>();
        internal const string FileName = "부기_설정.ini";
        public bool LunchOn = true; public string LunchTime = "12:00"; public string LunchMsg = Loc.T("점심 먹으러 가자!");
        public bool LeaveOn = true; public string LeaveTime = "18:00"; public string LeaveMsg = Loc.T("퇴근이다! 오늘도 수고했어");
        public bool NapOn = true; public int NapMinutes = 10;
        public bool HourlyOn = true, HourlyWindow = true, AlertPet = true;
        public bool EdgeGlow = true; public int EdgeGlowTheme = 0, EdgeGlowWidth = 1, EdgeGlowStrength = 1;
        public bool QuietWeekdays; public int QuietStart = 9, QuietEnd = 18;
        public string Roster = "";   // 마지막에 불러 둔 친구들(캐릭터 번호, 쉼표 구분)
        public const int DefaultApiPort = 19480;
        public bool ApiOn = true; public int ApiPort = DefaultApiPort;   // 로컬 외부 연동 API (127.0.0.1)

        internal static string FilePath { get { return Path.Combine(Paths.Dir, FileName); } }

        internal static Dictionary<string, string> ReadIni(string path)
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string raw in File.ReadAllLines(path, Encoding.UTF8))
            {
                string t = raw.Trim();
                if (t.Length == 0 || t[0] == ';' || t[0] == '#' || t[0] == '[') continue;
                int i = t.IndexOf('='); if (i > 0) d[t.Substring(0, i).Trim()] = t.Substring(i + 1).Trim();
            }
            return d;
        }

        public static Settings Load()
        {
            var s = new Settings();
            try
            {
                if (!File.Exists(FilePath)) return s;
                var d = ReadIni(FilePath); string v;
                if (d.TryGetValue("LunchOn", out v)) s.LunchOn = v != "0";
                if (d.TryGetValue("LunchTime", out v) && ParseTime(v).HasValue) s.LunchTime = v;
                if (d.TryGetValue("LunchMsg", out v)) s.LunchMsg = Loc.Retarget(v, "점심 먹으러 가자!");   // 기본 문구면 지금 언어의 기본 문구로
                if (d.TryGetValue("LeaveOn", out v)) s.LeaveOn = v != "0";
                if (d.TryGetValue("LeaveTime", out v) && ParseTime(v).HasValue) s.LeaveTime = v;
                if (d.TryGetValue("LeaveMsg", out v)) s.LeaveMsg = Loc.Retarget(v, "퇴근이다! 오늘도 수고했어");
                if (d.TryGetValue("NapOn", out v)) s.NapOn = v != "0";
                int n;
                if (d.TryGetValue("NapMinutes", out v) && int.TryParse(v, out n)) s.NapMinutes = Math.Max(1, Math.Min(600, n));
                if (d.TryGetValue("HourlyOn", out v)) s.HourlyOn = v != "0";
                if (d.TryGetValue("HourlyWindow", out v)) s.HourlyWindow = v != "0";
                if (d.TryGetValue("AlertPet", out v)) s.AlertPet = v != "0";
                if (d.TryGetValue("EdgeGlow", out v)) s.EdgeGlow = v != "0";
                if (d.TryGetValue("EdgeGlowTheme", out v) && int.TryParse(v, out n)) s.EdgeGlowTheme = Math.Max(0, Math.Min(3, n));
                if (d.TryGetValue("EdgeGlowWidth", out v) && int.TryParse(v, out n)) s.EdgeGlowWidth = Math.Max(0, Math.Min(2, n));
                if (d.TryGetValue("EdgeGlowStrength", out v) && int.TryParse(v, out n)) s.EdgeGlowStrength = Math.Max(0, Math.Min(2, n));
                if (d.TryGetValue("QuietWeekdays", out v)) s.QuietWeekdays = v == "1";
                if (d.TryGetValue("QuietStart", out v) && int.TryParse(v, out n)) s.QuietStart = Math.Max(0, Math.Min(23, n));
                if (d.TryGetValue("QuietEnd", out v) && int.TryParse(v, out n)) s.QuietEnd = Math.Max(0, Math.Min(23, n));
                if (d.TryGetValue("Roster", out v)) s.Roster = v;
                if (d.TryGetValue("ApiOn", out v)) s.ApiOn = v != "0";
                if (d.TryGetValue("ApiPort", out v) && int.TryParse(v, out n) && n >= 1024 && n <= 65535) s.ApiPort = n;
                for (int i = 1; i <= MaxAlarms; i++)   // Alarm1=켜짐(1/0)|HH:mm|내용
                {
                    if (!d.TryGetValue("Alarm" + i, out v)) continue;
                    // 새 형식 켜짐|반복|HH:mm|내용, 이전 형식 켜짐|HH:mm|내용(이전엔 모두 매일 반복)
                    string[] p = v.Split(new[] { '|' }, 4);
                    if (p.Length >= 3 && (p[1].Trim() == "0" || p[1].Trim() == "1") && ParseTime(p[2]).HasValue)
                        s.Alarms.Add(new UserAlarm { On = p[0].Trim() != "0", Repeat = p[1].Trim() == "1", Time = p[2].Trim(), Msg = p.Length > 3 ? p[3].Trim() : "" });
                    else
                    {
                        p = v.Split(new[] { '|' }, 3);
                        if (p.Length < 2 || !ParseTime(p[1]).HasValue) continue;
                        s.Alarms.Add(new UserAlarm { On = p[0].Trim() != "0", Time = p[1].Trim(), Msg = p.Length > 2 ? p[2].Trim() : "" });
                    }
                }
            }
            catch { }
            return s;
        }

        public bool Save()
        {
            var b = new StringBuilder();
            b.AppendLine("; 부기 설정 파일. 지우면 처음 설정으로 돌아가요.");
            b.AppendLine("[알림]");
            b.AppendLine("LunchOn=" + (LunchOn ? "1" : "0")); b.AppendLine("LunchTime=" + LunchTime); b.AppendLine("LunchMsg=" + OneLine(LunchMsg));
            b.AppendLine("LeaveOn=" + (LeaveOn ? "1" : "0")); b.AppendLine("LeaveTime=" + LeaveTime); b.AppendLine("LeaveMsg=" + OneLine(LeaveMsg));
            b.AppendLine("[낮잠]"); b.AppendLine("NapOn=" + (NapOn ? "1" : "0")); b.AppendLine("NapMinutes=" + NapMinutes);
            b.AppendLine("[정각]"); b.AppendLine("HourlyOn=" + (HourlyOn ? "1" : "0")); b.AppendLine("HourlyWindow=" + (HourlyWindow ? "1" : "0")); b.AppendLine("AlertPet=" + (AlertPet ? "1" : "0"));
            b.AppendLine("EdgeGlow=" + (EdgeGlow ? "1" : "0")); b.AppendLine("EdgeGlowTheme=" + EdgeGlowTheme);
            b.AppendLine("EdgeGlowWidth=" + EdgeGlowWidth); b.AppendLine("EdgeGlowStrength=" + EdgeGlowStrength);
            b.AppendLine("QuietWeekdays=" + (QuietWeekdays ? "1" : "0")); b.AppendLine("QuietStart=" + QuietStart); b.AppendLine("QuietEnd=" + QuietEnd);
            b.AppendLine("[내 알람]");
            for (int i = 0; i < Alarms.Count && i < MaxAlarms; i++) b.AppendLine("Alarm" + (i + 1) + "=" + (Alarms[i].On ? "1" : "0") + "|" + (Alarms[i].Repeat ? "1" : "0") + "|" + Alarms[i].Time + "|" + OneLine(Alarms[i].Msg));
            b.AppendLine("[친구]"); b.AppendLine("Roster=" + Roster);
            b.AppendLine("[연동]"); b.AppendLine("ApiOn=" + (ApiOn ? "1" : "0")); b.AppendLine("ApiPort=" + ApiPort);
            b.AppendLine("[언어]"); b.AppendLine("Language=" + Loc.Code);
            try { Directory.CreateDirectory(Paths.Dir); File.WriteAllText(FilePath, b.ToString(), new UTF8Encoding(true)); return true; }
            catch { return false; }
        }

        private static string OneLine(string s) { return (s ?? "").Replace("\r", " ").Replace("\n", " ").Trim(); }

        public static TimeSpan? ParseTime(string v)
        {
            if (string.IsNullOrEmpty(v)) return null;
            string[] p = v.Trim().Split(':'); int h, m;
            if (p.Length != 2 || !int.TryParse(p[0], out h) || !int.TryParse(p[1], out m) || h < 0 || h > 23 || m < 0 || m > 59) return null;
            return new TimeSpan(h, m, 0);
        }

        /// <summary>정각 알림을 지금 보여줘도 되는지 (평일 제외 시간대 반영).</summary>
        internal bool HourAllowed(DateTime now)
        {
            if (!HourlyOn) return false;
            if (!QuietWeekdays || now.DayOfWeek == DayOfWeek.Saturday || now.DayOfWeek == DayOfWeek.Sunday) return true;
            bool quiet = QuietStart <= QuietEnd ? (now.Hour >= QuietStart && now.Hour <= QuietEnd) : (now.Hour >= QuietStart || now.Hour <= QuietEnd);
            return !quiet;
        }
    }

    internal enum ClickReaction { Cycle, Random, Squash, Cry, Hop, None }

    /// <summary>움직임·반응 설정 (부기_움직임.ini).</summary>
    internal sealed class PlayOptions
    {
        internal bool Walls = true, Ceiling = true, Windows = true, Idle = true;
        internal bool Escape = true, Follow = false, Focus = false, WorkFocus = false, Fullscreen = false;
        internal bool HungerCry = true, Secrets = true, ShortRest = false, ShowAffinity = false;
        internal bool PositionFixed = false;
        internal bool Routine = true;        // 하루 일과 따라 하기(시간대마다 동작 비중 · 걸음 · 쉬는 빈도)
        internal bool RoutineTalk = true;    // 시간대 한마디(구간이 바뀔 때 · 가끔 혼잣말)
        internal bool ScheduleReact = true;  // M-DeskCal 일정에 반응하기
        internal bool PetPower = true;       // 펫 전원: 꺼지면 펫이 화면에서 사라지고 움직이지 않는다(알람 · 알림은 그대로 온다)
        internal bool Outfit = false;        // 근무복(기본은 하늘색 조끼 + 명찰)을 입고 지내기
        internal OutfitStyle OutfitStyle = OutfitStyle.Vest;           // 근무복 종류(가이드북 p18)
        internal bool AccBag = false, AccVisor = false, AccSunglasses = false;   // 아이템(가이드북 p20)
        internal static string[] OutfitNames { get { return new[] { Loc.T("하늘색 조끼 · 명찰"), Loc.T("제복 (파란 셔츠 · 남색 바지)"), Loc.T("구조복 (주황 조끼)"), Loc.T("정장 (남색 재킷 · 빨간 넥타이)"), Loc.T("안전복 (안전모 · 노란 반사 조끼)"), Loc.T("구명조끼 (빨강)") }; } }
        internal string OutfitName { get { return OutfitNames[(int)OutfitStyle]; } }
        internal double Speed = 1.0, FallSpeed = 1.2, SlideSpeed = 1.0, EscapeDelay = .12;
        internal int HungerMinutes = 60;
        internal int PetOpacityPercent = 100;
        internal int PetSizePercent = 100;   // 걷는 친구 크기(화면 배율에 곱한다). 바꾸면 친구들이 다시 등장한다
        internal const int MinPetSize = 50, MaxPetSize = 200;
        internal float PetSize { get { return Math.Max(MinPetSize, Math.Min(MaxPetSize, PetSizePercent)) / 100f; } }
        internal ClickReaction ClickMode = ClickReaction.Cycle;
        internal int SigFreq = 2;            // 시그니처(★) 자동 재생 빈도: 0 끔 · 1 드물게 · 2 보통 · 3 자주
        internal static double SigChance(int freq) { return freq <= 0 ? 0 : freq == 1 ? .08 : freq == 2 ? .20 : .38; }
        internal double FixedX = double.NaN, FixedY = double.NaN;

        internal static PlayOptions Current = new PlayOptions();
        internal const string Name = "부기_움직임.ini";
        internal static string FilePath { get { return Path.Combine(Paths.Dir, Name); } }
        internal byte PetAlpha { get { return (byte)Math.Round(Math.Max(20, Math.Min(100, PetOpacityPercent)) * 255.0 / 100); } }

        internal static bool IsFocus(DateTime now)
        {
            var o = Current;
            if (o.Focus || (DailyRoutine.Applies && DailyRoutine.Quiet)) return true;   // 회의·발표 중에도 얌전히
            if (!o.WorkFocus || OvertimeState.IsHoliday(now)) return false;
            int t = now.Hour * 60 + now.Minute;                                         // 평일 근무시간: 출근(기본 근무 시작) ~ 퇴근 알림 시각
            return t >= DailyRoutine.StartMin && t < DailyRoutine.LeaveMin;
        }

        private static double ReadNumber(string text, double fallback, double min, double max)
        {
            double v;
            if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out v) || double.IsNaN(v) || double.IsInfinity(v)) return fallback;
            return Math.Max(min, Math.Min(max, v));
        }

        internal static void Load()
        {
            var o = Current = new PlayOptions();
            try
            {
                if (!File.Exists(FilePath)) return;
                var d = Settings.ReadIni(FilePath); string v; int n;
                Func<string, bool, bool> flag = (k, def) => d.TryGetValue(k, out v) ? v != "0" : def;
                o.Walls = flag("Walls", o.Walls); o.Ceiling = flag("Ceiling", o.Ceiling); o.Windows = flag("Windows", o.Windows); o.Idle = flag("Idle", o.Idle);
                o.Escape = flag("Escape", o.Escape); o.Follow = flag("Follow", o.Follow); o.Focus = flag("Focus", o.Focus); o.WorkFocus = flag("WorkFocus", o.WorkFocus);
                o.Fullscreen = flag("Fullscreen", o.Fullscreen); o.HungerCry = flag("HungerCry", o.HungerCry); o.Secrets = flag("Secrets", o.Secrets);
                o.ShortRest = flag("ShortRest", o.ShortRest); o.ShowAffinity = flag("ShowAffinity", o.ShowAffinity);
                o.Routine = flag("Routine", o.Routine); o.RoutineTalk = flag("RoutineTalk", o.RoutineTalk); o.ScheduleReact = flag("ScheduleReact", o.ScheduleReact);
                o.PositionFixed = flag("PositionFixed", o.PositionFixed); o.PetPower = flag("PetPower", o.PetPower); o.Outfit = flag("Outfit", o.Outfit);
                o.AccBag = flag("AccBag", o.AccBag); o.AccVisor = flag("AccVisor", o.AccVisor); o.AccSunglasses = flag("AccSunglasses", o.AccSunglasses);
                OutfitStyle ostyle;
                if (d.TryGetValue("OutfitStyle", out v) && Enum.TryParse(v, true, out ostyle) && Enum.IsDefined(typeof(OutfitStyle), ostyle)) o.OutfitStyle = ostyle;
                if (d.TryGetValue("Speed", out v)) o.Speed = ReadNumber(v, o.Speed, .5, 2);
                if (d.TryGetValue("FallSpeed", out v)) o.FallSpeed = ReadNumber(v, o.FallSpeed, .5, 3);
                if (d.TryGetValue("SlideSpeed", out v)) o.SlideSpeed = ReadNumber(v, o.SlideSpeed, .5, 3);
                if (d.TryGetValue("EscapeDelay", out v)) o.EscapeDelay = ReadNumber(v, o.EscapeDelay, .05, 1);
                if (d.TryGetValue("HungerMinutes", out v) && int.TryParse(v, out n)) o.HungerMinutes = Math.Max(0, Math.Min(360, n));
                if (d.TryGetValue("PetOpacityPercent", out v) && int.TryParse(v, out n)) o.PetOpacityPercent = Math.Max(20, Math.Min(100, n));
                if (d.TryGetValue("PetSizePercent", out v) && int.TryParse(v, out n)) o.PetSizePercent = Math.Max(MinPetSize, Math.Min(MaxPetSize, n));
                if (d.TryGetValue("SigFreq", out v) && int.TryParse(v, out n)) o.SigFreq = Math.Max(0, Math.Min(3, n));
                ClickReaction mode;
                if (d.TryGetValue("ClickMode", out v) && Enum.TryParse(v, true, out mode) && Enum.IsDefined(typeof(ClickReaction), mode)) o.ClickMode = mode;
                double x;
                if (d.TryGetValue("FixedX", out v) && double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out x) && !double.IsNaN(x) && !double.IsInfinity(x)) o.FixedX = x;
                if (d.TryGetValue("FixedY", out v) && double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out x) && !double.IsNaN(x) && !double.IsInfinity(x)) o.FixedY = x;
            }
            catch { }
        }

        internal bool Save()
        {
            Func<bool, string> b = x => x ? "1" : "0";
            Func<double, string> f = x => x.ToString("0.00", CultureInfo.InvariantCulture);
            var t = new StringBuilder("; 부기 움직임 설정\r\n");
            t.Append("Walls=" + b(Walls) + "\r\nCeiling=" + b(Ceiling) + "\r\nWindows=" + b(Windows) + "\r\nIdle=" + b(Idle) + "\r\n");
            t.Append("Escape=" + b(Escape) + "\r\nFollow=" + b(Follow) + "\r\nFocus=" + b(Focus) + "\r\nWorkFocus=" + b(WorkFocus) + "\r\nFullscreen=" + b(Fullscreen) + "\r\n");
            t.Append("HungerCry=" + b(HungerCry) + "\r\nSecrets=" + b(Secrets) + "\r\nShortRest=" + b(ShortRest) + "\r\nShowAffinity=" + b(ShowAffinity) + "\r\n");
            t.Append("PositionFixed=" + b(PositionFixed) + "\r\nPetPower=" + b(PetPower) + "\r\nOutfit="+ b(Outfit) + "\r\n");
            t.Append("OutfitStyle=" + OutfitStyle + "\r\nAccBag=" + b(AccBag) + "\r\nAccVisor=" + b(AccVisor) + "\r\nAccSunglasses=" + b(AccSunglasses) + "\r\n");
            t.Append("Speed=" + f(Speed) + "\r\nFallSpeed=" + f(FallSpeed) + "\r\nSlideSpeed=" + f(SlideSpeed) + "\r\nClickMode=" + ClickMode + "\r\n");
            t.Append("EscapeDelay=" + f(EscapeDelay) + "\r\nHungerMinutes=" + HungerMinutes + "\r\n");
            t.Append("PetOpacityPercent=" + PetOpacityPercent + "\r\nPetSizePercent=" + PetSizePercent + "\r\n");
            t.Append("SigFreq=" + SigFreq + "\r\n");
            t.Append("Routine=" + b(Routine) + "\r\nRoutineTalk=" + b(RoutineTalk) + "\r\nScheduleReact=" + b(ScheduleReact) + "\r\n");
            t.Append("FixedX=" + FixedX.ToString("R", CultureInfo.InvariantCulture) + "\r\nFixedY=" + FixedY.ToString("R", CultureInfo.InvariantCulture) + "\r\n");
            try { Directory.CreateDirectory(Paths.Dir); File.WriteAllText(FilePath, t.ToString(), new UTF8Encoding(true)); return true; }
            catch { return false; }
        }
    }

    internal sealed class TodoItem
    {
        internal string Text; internal bool Done;
        public override string ToString() { return Text; }
    }

    /// <summary>친구 기록: 친밀도·함께한 시간·포만감·발견한 비밀 (부기_기록.xml). 옛 도우미의 메모·할 일은 새 메모로 옮기기 위해서만 남겨 둔다.</summary>
    internal sealed class FriendData
    {
        internal const double SnackPortion = 25;
        internal static string Name = "부기_기록.xml";
        internal static FriendData Current = new FriendData();
        internal static string DataPath { get { return Path.Combine(Paths.Dir, Name); } }

        internal long Affinity;
        internal double TogetherSeconds, Satiety = 100;
        internal long CelebratedHundreds;
        internal HashSet<string> Discoveries = new HashSet<string>();
        internal List<TodoItem> Todos = new List<TodoItem>();
        internal string Notes = "";
        private DateTime lastSave = DateTime.MinValue;

        internal const double SnackFullThreshold = 80, HungryThreshold = 20, WeakThreshold = 10, StarvingThreshold = 5;
        internal bool CanSnack { get { return Satiety < SnackFullThreshold; } }
        internal bool Hungry { get { return PlayOptions.Current.HungerCry && (PlayOptions.Current.HungerMinutes == 0 || Satiety <= HungryThreshold); } }
        internal bool VeryHungry { get { return Satiety <= WeakThreshold; } }
        internal bool Starving { get { return Satiety <= StarvingThreshold; } }
        /// <summary>포만감 단계별 이동 속도 배율: 20 초과 1.0, 20 이하 0.75, 10 이하 0.42, 5 이하 0(한 곳에 정지).</summary>
        internal double HungerSpeedScale
        {
            get
            {
                if (Satiety <= StarvingThreshold) return 0;
                if (Satiety <= WeakThreshold) return .42;
                if (Satiety <= HungryThreshold) return .75;
                return 1;
            }
        }

        internal static double Number(XmlNode node, string name, double fallback)
        {
            double v; var a = node.Attributes[name];
            return a != null && double.TryParse(a.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out v) && !double.IsNaN(v) && !double.IsInfinity(v) ? v : fallback;
        }

        internal static void Load()
        {
            Current = new FriendData();
            var paths = new List<string>();
            if (File.Exists(DataPath)) paths.Add(DataPath);
            if (File.Exists(DataPath + ".bak")) paths.Add(DataPath + ".bak");
            foreach (string path in paths)
            {
                try
                {
                    var doc = new XmlDocument { XmlResolver = null };
                    using (var reader = XmlReader.Create(path, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null })) doc.Load(reader);
                    XmlElement root = doc.DocumentElement; if (root == null || root.Name != "friend") continue;
                    var d = new FriendData(); long l;
                    if (long.TryParse(root.GetAttribute("affinity"), NumberStyles.Integer, CultureInfo.InvariantCulture, out l)) d.Affinity = Math.Max(0, l);
                    d.TogetherSeconds = Math.Max(0, Number(root, "togetherSeconds", 0));
                    d.Satiety = Math.Max(0, Math.Min(100, Number(root, "satiety", 100)));
                    d.CelebratedHundreds = d.Affinity / 100;
                    if (long.TryParse(root.GetAttribute("celebratedHundreds"), out l)) d.CelebratedHundreds = Math.Max(0, Math.Min(d.Affinity / 100, l));
                    var notes = root.SelectSingleNode("notes"); if (notes != null) d.Notes = notes.InnerText;
                    foreach (XmlNode t in root.SelectNodes("tasks/task"))
                        d.Todos.Add(new TodoItem { Text = t.InnerText, Done = t.Attributes["done"] != null && t.Attributes["done"].Value == "1" });
                    foreach (XmlNode egg in root.SelectNodes("discoveries/egg")) d.Discoveries.Add(egg.InnerText);
                    Current = d; return;
                }
                catch { }
            }
        }

        internal bool Save()
        {
            var doc = new XmlDocument(); var root = doc.CreateElement("friend"); doc.AppendChild(root);
            root.SetAttribute("schema", "1"); root.SetAttribute("affinity", Affinity.ToString(CultureInfo.InvariantCulture));
            root.SetAttribute("togetherSeconds", TogetherSeconds.ToString("R", CultureInfo.InvariantCulture));
            root.SetAttribute("satiety", Satiety.ToString("R", CultureInfo.InvariantCulture));
            root.SetAttribute("celebratedHundreds", CelebratedHundreds.ToString(CultureInfo.InvariantCulture));
            var notes = doc.CreateElement("notes"); notes.InnerText = Notes ?? ""; root.AppendChild(notes);
            var tasks = doc.CreateElement("tasks"); root.AppendChild(tasks);
            foreach (var t in Todos) { var e = doc.CreateElement("task"); e.InnerText = t.Text; e.SetAttribute("done", t.Done ? "1" : "0"); tasks.AppendChild(e); }
            var eggs = doc.CreateElement("discoveries"); root.AppendChild(eggs);
            foreach (string n in Discoveries.OrderBy(x => x)) { var e = doc.CreateElement("egg"); e.InnerText = n; eggs.AppendChild(e); }
            string tmp = null;
            try
            {
                Directory.CreateDirectory(Paths.Dir); string dest = DataPath;
                tmp = dest + "." + Guid.NewGuid().ToString("N") + ".tmp"; doc.Save(tmp);
                if (File.Exists(dest))
                {
                    try { File.Replace(tmp, dest, dest + ".bak"); }
                    catch { File.Copy(dest, dest + ".bak", true); File.Copy(tmp, dest, true); File.Delete(tmp); }
                }
                else File.Move(tmp, dest);
                lastSave = DateTime.UtcNow; return true;
            }
            catch { try { if (tmp != null) File.Delete(tmp); } catch { } return false; }
        }

        internal void Like(int points)
        {
            if (points <= 0) return;
            Affinity = Affinity > long.MaxValue - points ? long.MaxValue : Affinity + points;
            if ((DateTime.UtcNow - lastSave).TotalSeconds > 10) Save();
        }

        /// <summary>실행 중인 시간만큼 함께한 시간·포만감·친밀도를 갱신 (1분마다 친밀도 +1).</summary>
        internal void AdvanceLife(double seconds)
        {
            if (seconds <= 0 || double.IsNaN(seconds) || double.IsInfinity(seconds)) return;
            double oldMinutes = Math.Floor(TogetherSeconds / 60);
            TogetherSeconds += seconds;
            Satiety = Math.Max(0, Satiety - seconds * 80.0 / (Math.Max(1, PlayOptions.Current.HungerMinutes) * 60.0));
            int points = (int)Math.Min(int.MaxValue, Math.Floor(TogetherSeconds / 60) - oldMinutes);
            if (points > 0) Like(points);
        }

        internal bool TrySnack()
        {
            if (!CanSnack) return false;
            Satiety = Math.Min(100, Satiety + SnackPortion); Like(5); Save(); return true;
        }

        internal bool TakeMilestone()
        {
            if (Affinity / 100 <= CelebratedHundreds) return false;
            CelebratedHundreds++; Save(); return true;
        }

        internal void Discover(string name) { if (Discoveries.Add(name)) Save(); }

        internal static string FormatTogether(double seconds)
        {
            long total = Math.Max(0, (long)(seconds / 60));
            return Loc.TF("{0}시간 {1}분", (total / 60).ToString("N0"), total % 60);
        }
    }
}
