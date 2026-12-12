using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace Bugi
{
    /// <summary>
    /// 부기 ↔ 로컬 LLM 대화를 이끄는 곳. 말 걸기(입력칸) → 부기가 생각 → 스트리밍으로 받은 말을 감정 태그와 함께
    /// 부기의 표정·말풍선으로 옮긴다. 대화 상태는 한 번에 한 마리와만 한다.
    /// 입력칸을 연 대화는 사용자가 Esc 나 X 를 눌러야 끝난다(바깥 클릭·무응답으로는 끝나지 않는다).
    /// </summary>
    internal sealed class ChatController : IDisposable
    {
        private enum Kind { Token, Done, Error, Probe, Facts, Diary, Silent }
        private sealed class Evt { internal int Gen; internal Kind Kind; internal string Text; internal ProbeResult Probe; internal List<string> Facts; internal DateTime When; }

        private readonly App app;
        private readonly ConcurrentQueue<Evt> inbox = new ConcurrentQueue<Evt>();
        private readonly List<ChatMessage> history = new List<ChatMessage>();
        private Pet pet; private ChatInput input; private ReplyParser parser; private ChatRequest request;
        private int gen, extractedUpTo, warming;
        private bool streaming, chipsWanted, prewarmEnabled;
        private double nextProactive = -1, lastWarm = -999999, lastTop;
        private string warmSig = "", exaoneProbedSig = "";
        private HotkeyWindow hotkey;
        private readonly Random rng = new Random();

        /// <summary>단축키가 실제로 등록돼 있는가(다른 프로그램이 이미 쓰는 조합이면 false).</summary>
        internal bool HotkeyRegistered { get { return hotkey != null; } }
        internal Pet Pet { get { return pet; } }
        internal bool Active { get { return pet != null; } }
        internal List<ChatMessage> History { get { return history; } }

        internal ChatController(App app)
        {
            this.app = app;
            ChatOptions.Load();
            ApplyOptions();
        }

        /// <summary>설정이 바뀌면 단축키를 다시 건다.</summary>
        internal void ApplyOptions()
        {
            var o = ChatOptions.Current;
            if (hotkey != null) { hotkey.Dispose(); hotkey = null; }
            if (o.Enabled && o.Hotkey)
            {
                try { hotkey = new HotkeyWindow(); hotkey.Pressed += delegate { app.StartChatFromHotkey(); }; if (!hotkey.Register(o.HotkeyMods, o.HotkeyKey)) { hotkey.Dispose(); hotkey = null; } }
                catch { hotkey = null; }
            }
            if (!o.Enabled && pet != null) End();
            nextProactive = -1;
            if (o.Enabled && !o.IsExaone && WarmSignature(o) != warmSig)
            {
                lastWarm = -999999;
                if (prewarmEnabled) Prewarm();
            }
        }

        /// <summary>앱 시작 직후 백그라운드에서 로컬 Ollama 모델을 미리 메모리에 올려 둔다(첫 대화가 느리지 않게).</summary>
        internal void EnablePrewarm()
        {
            prewarmEnabled = true;
            Prewarm();
        }

        private void Prewarm()
        {
            var opts = ChatOptions.Current;
            if (!opts.Enabled || opts.IsExaone || !NeedsWarmup(opts, app.Now)) return;
            if (Interlocked.CompareExchange(ref warming, 1, 0) != 0) return;
            new Thread(delegate ()
            {
                try
                {
                    if (OllamaClient.Probe(opts) == ProbeResult.Ok && OllamaClient.Warmup(opts))
                    {
                        lastWarm = app.Now;
                        warmSig = WarmSignature(opts);
                    }
                }
                finally { Interlocked.Exchange(ref warming, 0); }
            }) { IsBackground = true }.Start();
        }

        private static string WarmSignature(ChatOptions o) { return (o.Endpoint ?? "") + "|" + (o.Model ?? "") + "|" + (o.KeepAlive ?? ""); }
        private static string ExaoneSignature(ChatOptions o) { return (o.ExaoneEndpoint ?? "") + "|" + (o.ExaoneModel ?? "") + "|" + (o.ExaoneKeyEffective ?? ""); }

        private bool NeedsWarmup(ChatOptions o, double now)
        {
            if (WarmSignature(o) != warmSig) return true;
            double interval = KeepAliveWarmInterval(o.KeepAlive);
            return now - lastWarm > interval;
        }

        /// <summary>KeepAlive 문자열("30m", "1h", "300s", "-1" 등)에서 모델이 내려가기 전에 다시 예열할 간격(초)을 구한다.</summary>
        internal static double KeepAliveWarmInterval(string keepAlive)
        {
            string s = (keepAlive ?? "").Trim().ToLowerInvariant();
            if (s == "-1" || s == "-1s" || s == "-1m") return double.PositiveInfinity;
            if (s == "0" || s == "0s" || s == "0m") return 0;
            double mult = 1;
            if (s.EndsWith("h")) { mult = 3600; s = s.Substring(0, s.Length - 1); }
            else if (s.EndsWith("m")) { mult = 60; s = s.Substring(0, s.Length - 1); }
            else if (s.EndsWith("s")) { mult = 1; s = s.Substring(0, s.Length - 1); }
            double val;
            if (double.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out val) && val > 0)
                return Math.Max(30, val * mult * 0.8);
            return 25 * 60;
        }

        // ───────── 시작·끝 ─────────
        internal void Begin(Pet p, bool skipProbe = false)
        {
            var o = ChatOptions.Current;
            if (p == null) return;
            if (!o.Enabled) { Say(p, Loc.T("AI 대화가 꺼져 있어. 설정 → AI 대화에서 켤 수 있어!")); return; }
            if (pet == p && input != null) { input.Focus(); return; }
            if (pet != null && pet != p) End();
            if (pet == null)
            {
                if (!p.CanChat) { Say(p, Loc.T("잠깐, 땅에 내려가서 얘기하자!")); return; }
                if (!p.BeginChat(app, p.ChatSide)) return;
                pet = p; streaming = false; chipsWanted = true;
                ChatMood mood; string hello = ChatPersona.Greeting(rng, DateTime.Now, out mood);
                p.ChatSayInstant(mood, hello);
                if (!skipProbe) StartProbe();
            }
            pet.OnChatChar = ch => ChatSound.Char(ch, pet != null ? pet.Mood : ChatMood.Neutral);
            OpenInput();
        }

        private void Say(Pet p, string text) { p.Bubble = text; p.BubbleUntil = app.Now + 4; }

        private void OpenInput()
        {
            if (input != null || pet == null) return;
            input = new ChatInput(); input.SetCue(ChatMode.Current.Cue);
            input.Submitted += Send;
            input.Cancelled += End;
            input.Typing += n => { if (pet != null) pet.ChatTyping(n); };
            Point pos = InputPosition();
            input.Show(pos.X, pos.Y);
        }

        /// <summary>입력칸은 부기 발치 옆(공간이 있는 쪽)에 둔다. 부기도 그쪽을 바라본다.</summary>
        private Point InputPosition()
        {
            float s = CharacterArt.DpiScale; Rectangle a = pet.Area; int pw = input.PillWidth;
            double half = pet.Art.W * .5, gap = 6 * s;
            bool rightOk = pet.X + half + gap + pw <= a.Right - 2, leftOk = pet.X - half - gap - pw >= a.Left + 2;
            int side = pet.ChatSide;
            if (side > 0 && !rightOk && leftOk) side = -1; else if (side < 0 && !leftOk && rightOk) side = 1;
            pet.ChatSide = side;
            int left = side > 0 ? (int)(pet.X + half + gap) : (int)(pet.X - half - gap - pw);
            left = Math.Max(a.Left + 2, Math.Min(a.Right - pw - 2, left));
            int bottom = Math.Max(a.Top + input.PillHeight + 2, Math.Min(a.Bottom - 2, (int)(pet.Y - 6 * s)));
            return input.Anchor(left, bottom);
        }

        internal void End()
        {
            if (request != null) request.Abort();
            streaming = false; chipsWanted = false; gen++;
            Pet p = pet; pet = null;
            int charId = p != null ? p.Art.Id : 0;
            if (p != null) { p.OnChatChar = null; p.EndChat(app); }
            if (input != null) { var i = input; input = null; i.Dispose(); }
            Digest(charId);
        }

        // ───────── 말 보내기·받기 ─────────
        private void Send(string text)
        {
            if (pet == null) return;
            pet.WakeUp(app);                                            // 대화 중에 잠들었으면 깨운다
            if (request != null) request.Abort();
            if (input != null) { input.ClearChips(); input.Echo(text); }
            chipsWanted = false;
            history.Add(new ChatMessage("user", text));
            pet.ChatThink();
            StartStream(ChatPersona.Build(history, DateTime.Now, pet.Art.Id), false);
        }

        /// <summary>외부 API 에서 대화창(알약 입력칸)을 열고 바로 말을 보낼 때.</summary>
        internal bool SendFromUiApi(string text, Pet target = null, bool openInput = true)
        {
            Pet p = target ?? pet ?? app.LiveWindows.Select(w => w.Pet).FirstOrDefault(x => !x.Hidden && x.CanChat)
                ?? app.LiveWindows.Select(w => w.Pet).FirstOrDefault();
            if (p == null) return false;
            if (openInput)
            {
                bool immediate = !string.IsNullOrWhiteSpace(text);
                Begin(p, immediate);
                if (pet == null) return false;
                if (immediate) Send(text.Trim());
                return true;
            }
            if (pet != null && pet != p) End();
            if (pet == null)
            {
                if (!p.CanChat || !p.BeginChat(app, p.ChatSide)) return false;
                pet = p;
                p.OnChatChar = ch => ChatSound.Char(ch, pet != null ? pet.Mood : ChatMood.Neutral);
            }
            if (!string.IsNullOrWhiteSpace(text)) Send(text.Trim());
            return true;
        }

        /// <summary>외부 API 가 직접 응답을 기다릴 때: 현재 기억·대화 맥락이 반영된 프롬프트 목록을 만든다.</summary>
        internal List<ChatMessage> BuildPromptForApi(string userText, int charId = 0)
        {
            var temp = new List<ChatMessage>(history);
            temp.Add(new ChatMessage("user", userText));
            return ChatPersona.Build(temp, DateTime.Now, charId);
        }

        /// <summary>외부 API 대화가 끝났을 때 대화 기록에 남기고, 화면 표시가 켜져 있으면 부기가 말풍선과 감정 몸짓으로 말하게 한다.</summary>
        internal void RecordApiTurn(string userText, ChatMood mood, string replyText, bool showOnScreen, Pet target = null)
        {
            history.Add(new ChatMessage("user", userText));
            history.Add(new ChatMessage("assistant", "[" + ChatPersona.TagOf(mood) + "] " + replyText));
            while (history.Count > 40) { history.RemoveAt(0); extractedUpTo = Math.Max(0, extractedUpTo - 1); }
            if (!showOnScreen) return;
            Pet p = target ?? pet ?? app.LiveWindows.Select(w => w.Pet).FirstOrDefault(x => !x.Hidden && x.CanChat)
                ?? app.LiveWindows.Select(w => w.Pet).FirstOrDefault(x => !x.Hidden);
            if (p == null) return;
            Skit sk;
            if (Pet.MoodSkit(mood, out sk) && p.CanChat) p.BeginSkit(app, sk);
            p.Bubble = replyText;
            p.BubbleUntil = app.Now + Math.Max(5.0, Math.Min(12.0, 3.0 + replyText.Length * 0.12));
        }

        private void StartStream(List<ChatMessage> msgs, bool proactive)
        {
            var opts = ChatOptions.Current; int g = ++gen;
            var mode = ChatMode.Current; parser = new ReplyParser(mode.MaxSentences, mode.MaxChars); var req = request = new ChatRequest(); streaming = true;
            var worker = new Thread(delegate ()
            {
                // EXAONE 은 초당 호출 수 제한이 있어 확인 요청 바로 뒤 본 요청이 429 로 밀린다(재시도 1.2초). 실패해도 Silent 로 조용히 끝나니 확인은 Ollama 에서만 한다.
                if (proactive && !opts.IsExaone && LlmClient.Probe(opts) != ProbeResult.Ok) { inbox.Enqueue(new Evt { Gen = g, Kind = Kind.Silent }); return; }
                string err = LlmClient.Stream(opts, msgs, tok => inbox.Enqueue(new Evt { Gen = g, Kind = Kind.Token, Text = tok }), req, mode.NumPredict, mode.Temperature);
                if (err == null)
                {
                    if (opts.IsExaone) exaoneProbedSig = ExaoneSignature(opts);
                    else { lastWarm = app.Now; warmSig = WarmSignature(opts); }
                    inbox.Enqueue(new Evt { Gen = g, Kind = Kind.Done });
                }
                else if (err != "cancelled") inbox.Enqueue(new Evt { Gen = g, Kind = proactive ? Kind.Silent : Kind.Error, Text = err });
            }) { IsBackground = true };
            worker.Start();
        }

        /// <summary>서버가 켜져 있는지, 모델이 있는지 보고 모델을 메모리에 올려 둔다(사용자가 글을 치는 동안 로딩이 끝나도록).</summary>
        private void StartProbe()
        {
            var opts = ChatOptions.Current; int g = gen;
            if (opts.IsExaone)
            {
                if (string.IsNullOrEmpty(opts.ExaoneKeyEffective)) { inbox.Enqueue(new Evt { Gen = g, Kind = Kind.Probe, Probe = ProbeResult.NoKey }); return; }
                string sig = ExaoneSignature(opts);
                // 이미 확인된 EXAONE 설정이면 매번 확인 요청을 보내지 않는다(초당 호출 제한 429 로 첫 대화가 밀리는 것을 방지).
                if (exaoneProbedSig == sig) return;
                new Thread(delegate ()
                {
                    ProbeResult r = ExaoneClient.Probe(opts);
                    if (r == ProbeResult.Ok) exaoneProbedSig = sig;
                    inbox.Enqueue(new Evt { Gen = g, Kind = Kind.Probe, Probe = r });
                }) { IsBackground = true }.Start();
                return;
            }
            new Thread(delegate ()
            {
                ProbeResult r = OllamaClient.Probe(opts);
                inbox.Enqueue(new Evt { Gen = g, Kind = Kind.Probe, Probe = r });
                if (r == ProbeResult.Ok && NeedsWarmup(opts, app.Now) && Interlocked.CompareExchange(ref warming, 1, 0) == 0)
                {
                    try
                    {
                        if (OllamaClient.Warmup(opts)) { lastWarm = app.Now; warmSig = WarmSignature(opts); }
                    }
                    finally { Interlocked.Exchange(ref warming, 0); }
                }
            }) { IsBackground = true }.Start();
        }

        /// <summary>대화 모드를 바꿨을 때: 열려 있는 입력칸의 안내 글을 맞춘다(다음 말부터 새 모드로 대답한다).</summary>
        internal void ModeChanged() { if (input != null) input.SetCue(ChatMode.Current.Cue); }

        // ───────── 틱 ─────────
        internal void Tick(double now)
        {
            Evt e;
            while (inbox.TryDequeue(out e)) Handle(e, now);
            var o = ChatOptions.Current;
            if (pet != null)
            {
                // 부기가 화면에서 사라지면(숨김·전원 끔·내보내기) 대화를 이어 갈 수 없다
                if (pet.Hidden || app.AllHidden || !app.LiveWindows.Any(w => w.Pet == pet)) { End(); return; }
                if (pet.State != PetState.Chat)
                {
                    // 먼저 건넨 한마디는 다른 동작이 시작되면 거둔다. 사용자가 연 대화는 남기고, 끌기·환호 같은 동작이 끝나면 대화 자세로 돌아온다.
                    if (input == null) { End(); return; }
                    if (pet.State == PetState.Walk || pet.State == PetState.Pause) pet.ResumeChat(app);
                }
                if (input != null)
                {
                    Point pos = InputPosition(); input.Place(pos.X, pos.Y);
                    if (now - lastTop > 2) { lastTop = now; input.KeepOnTop(); }
                    // 부기가 말을 끝까지 하고 나면 답장 칩을 내민다(말하는 동안엔 시선을 뺏지 않는다)
                    if (chipsWanted && !streaming && !pet.ChatRevealing && pet.Phase != ChatPhase.Thinking)
                    {
                        chipsWanted = false;
                        if (o.Chips) input.ShowChips(ChatPersona.Chips(pet.Mood, history.Count == 0, rng));
                    }
                }
                else if (pet.Phase == ChatPhase.Listening && !streaming) End();      // 먼저 건넨 말이 끝났다
                return;
            }
            TickProactive(now, o);
        }

        private void Handle(Evt e, double now)
        {
            if (e.Kind == Kind.Facts) { if (e.Facts != null) ChatMemory.Add(e.Facts); return; }
            if (e.Kind == Kind.Diary) { ChatDiary.Add(e.When, e.Text); return; }
            if (pet == null || e.Gen != gen) return;
            switch (e.Kind)
            {
                case Kind.Probe:
                    if (e.Probe == ProbeResult.Offline)
                        pet.ChatSayInstant(ChatMood.Sleepy, ChatOptions.Current.IsExaone ? Loc.T("...zzz EXAONE 서버에 닿지 않아. 인터넷이 연결돼 있는지 봐 줄래?") : Loc.T("...zzz 아직 못 일어나겠어. Ollama가 꺼져 있나 봐!"));
                    else if (e.Probe == ProbeResult.ModelMissing) pet.ChatSayInstant(ChatMood.Think, Loc.TF("내가 쓸 모델({0})이 안 보여. 설정에서 이름을 확인해 줘!", ChatOptions.Current.ActiveModel));
                    else if (e.Probe == ProbeResult.NoKey) pet.ChatSayInstant(ChatMood.Think, Loc.T("EXAONE API 키가 없어. 설정 → AI 대화에 키를 넣어 줘!"));
                    else if (e.Probe == ProbeResult.AuthFailed) pet.ChatSayInstant(ChatMood.Pout, Loc.T("EXAONE이 키가 틀렸대. 설정에서 API 키를 확인해 줘!"));
                    break;
                case Kind.Token:
                    if (parser != null && parser.Feed(e.Text)) pet.ChatSay(parser.Mood, parser.Text, false);
                    break;
                case Kind.Done:
                {
                    streaming = false; chipsWanted = true;
                    ChatMood mood = parser.Mood; string text = parser.Text;
                    if (string.IsNullOrEmpty(text)) { mood = ChatMood.Think; text = Loc.T("음... 뭐라고 해야 할지 모르겠어."); }
                    pet.ChatSay(mood, text, true);
                    history.Add(new ChatMessage("assistant", "[" + ChatPersona.TagOf(mood) + "] " + text));
                    while (history.Count > 40) { history.RemoveAt(0); extractedUpTo = Math.Max(0, extractedUpTo - 1); }
                    break;
                }
                case Kind.Error:
                    streaming = false;
                    if (history.Count > 0 && history[history.Count - 1].Role == "user") history.RemoveAt(history.Count - 1);
                    bool timeout = e.Text != null && (e.Text.Contains("초과") || e.Text.ToLowerInvariant().Contains("timeout"));
                    pet.ChatSayInstant(ChatMood.Sleepy, timeout
                        ? Loc.T("으음... 답변이 너무 늦어졌어. 모델을 불러오는 중일 수 있으니 잠시 뒤에 다시 말해 줄래?")
                        : ChatOptions.Current.IsExaone
                            ? (e.Text != null && e.Text.Contains("429") ? Loc.T("으음... 지금 너무 많이 물어봤대. 조금 있다가 다시 말해 줄래?") : Loc.T("으음... EXAONE 쪽에서 대답이 안 왔어. 인터넷이랑 API 키를 확인해 줄래?"))
                            : Loc.T("으음... 잘 안 들렸어. Ollama가 켜져 있는지 확인해 줄래?"));
                    break;
                case Kind.Silent:
                    streaming = false; nextProactive = now + 600;
                    if (input == null) End(); else pet.ChatSay(ChatMood.Neutral, "", true);   // 그새 사용자가 입력칸을 열었으면 대화는 남긴다
                    break;
            }
        }

        // ───────── 먼저 말 걸기(선톡) ─────────
        private void TickProactive(double now, ChatOptions o)
        {
            if (!o.Enabled || !o.Proactive) { nextProactive = -1; return; }
            if (nextProactive < 0) { nextProactive = now + o.ProactiveMinutes * 60.0 * (.6 + .8 * rng.NextDouble()); return; }
            if (now < nextProactive) return;
            nextProactive = now + 60;                                               // 조건이 안 맞으면 1분 뒤에 다시
            if (app.Paused || app.AllHidden || PlayOptions.IsFocus(DateTime.Now) || Native.IdleSeconds() > 90) return;
            if (StartProactive(now)) nextProactive = now + o.ProactiveMinutes * 60.0 * (.6 + .8 * rng.NextDouble());
        }

        /// <summary>쉬고 있는 친구 한 마리가 먼저 한마디 건넨다(입력칸 없이 말풍선만). 시작했으면 true.</summary>
        internal bool StartProactive(double now)
        {
            if (pet != null) return false;
            Pet p = app.LiveWindows.Select(w => w.Pet).FirstOrDefault(x => !x.Hidden && (x.State == PetState.Walk || x.State == PetState.Pause) && x.CanChat);
            if (p == null || !p.BeginChat(app, rng.Next(2) == 0 ? 1 : -1)) return false;
            pet = p; p.ChatThink();
            p.OnChatChar = ch => ChatSound.Char(ch, pet != null ? pet.Mood : ChatMood.Neutral);
            history.Add(ChatPersona.ProactivePrompt(ProactiveReason()));
            StartStream(ChatPersona.Build(history, DateTime.Now, p.Art.Id), true);
            return true;
        }

        private string ProactiveReason()
        {
            DateTime n = DateTime.Now; bool weekday = n.DayOfWeek != DayOfWeek.Saturday && n.DayOfWeek != DayOfWeek.Sunday;
            if (FriendData.Current.Satiety <= 30) return Loc.T("네가 출출해서 간식이 먹고 싶어");
            // 하루 일과를 따라 하면 시각 대신 일과 구간·다가오는 일정으로 상황을 알려 준다
            if (DailyRoutine.Applies && (ScheduleStore.Next(DailyRoutine.Now, 90) != null || rng.NextDouble() < .7)) return DailyRoutine.ProactiveReason(DailyRoutine.Now);
            if (n.Hour >= 23 || n.Hour < 5) return Loc.T("사용자가 밤늦게까지 안 자고 있어");
            if (n.Hour == 11 || n.Hour == 12) return Loc.T("점심시간 무렵이야");
            if (weekday && n.Hour >= 17 && n.Hour < 19) return Loc.T("퇴근할 시간이 다가와");
            string[] pool = { Loc.T("그냥 심심하고 사용자가 뭘 하는지 궁금해"), Loc.T("사용자에게 잠깐 쉬어 가자고 말하고 싶어"), Loc.T("사용자의 오늘 하루가 어땠는지 궁금해") };
            return pool[rng.Next(pool.Length)];
        }

        // ───────── 기억·일기 ─────────
        /// <summary>
        /// 대화가 끝나면 (1) 알게 된 사실만 한두 줄로 추려 두고(다음에 자연스럽게 꺼내려고) (2) 부기의 일기장에 한 줄을 적는다.
        /// 한 모델에 동시에 두 번 묻지 않도록 한 일꾼이 차례로 한다.
        /// </summary>
        private void Digest(int charId = 0)
        {
            var o = ChatOptions.Current;
            var fresh = history.Skip(extractedUpTo).ToList(); extractedUpTo = history.Count;
            if ((!o.Memory && !o.Diary) || fresh.Count(m => m.Role == "user" && !ChatPersona.IsSituation(m.Content)) < 2) return;
            var sb = new StringBuilder();
            string speaker = charId == 1 ? Loc.T("부캉이: ") : Loc.T("부기: ");
            foreach (var m in fresh)
            {
                if (m.Role == "user" && ChatPersona.IsSituation(m.Content)) continue;
                sb.Append(m.Role == "user" ? Loc.T("사용자: ") : speaker).Append(m.Content).Append('\n');
            }
            string transcript = sb.ToString(); DateTime when = DateTime.Now;
            new Thread(delegate ()
            {
                if (o.Memory)
                {
                    string reply = LlmClient.Complete(o, ChatPersona.MemoryRequest(transcript), 120, .2);
                    if (!string.IsNullOrWhiteSpace(reply)) inbox.Enqueue(new Evt { Kind = Kind.Facts, Facts = ChatPersona.ParseFacts(reply) });
                }
                if (o.Diary)
                {
                    string line = ChatPersona.ParseDiary(LlmClient.Complete(o, ChatPersona.DiaryRequest(transcript, when, charId), 160, .7));
                    if (line != null) inbox.Enqueue(new Evt { Kind = Kind.Diary, Text = line, When = when });
                }
            }) { IsBackground = true }.Start();
        }

        // ───────── 점검용 ─────────
        internal string DebugState { get { return pet == null ? "idle" : pet.Phase + "/" + pet.Mood + (streaming ? "/streaming" : "") + "/" + (pet.ChatText ?? ""); } }
        internal void TestType(string text) { if (input != null) input.Text = text; }
        internal void TestSubmit() { if (input != null) { string t = input.Text.Trim(); if (t.Length > 0) Send(t); } }
        internal string[] TestChips { get { return input != null ? input.Chips : null; } }
        internal bool TestPickChip(int number) { return input != null && input.ChooseChip(number); }
        internal Rectangle? InputBounds { get { return input != null ? (Rectangle?)input.Bounds : null; } }
        internal Rectangle? CloseBounds { get { return input != null ? (Rectangle?)input.CloseBounds : null; } }

        public void Dispose()
        {
            if (request != null) request.Abort();
            if (hotkey != null) { hotkey.Dispose(); hotkey = null; }
            if (input != null) { input.Dispose(); input = null; }
        }

        // ───────── 전역 단축키(설정에서 바꿀 수 있음, 기본 Ctrl + Alt + B) ─────────
        private sealed class HotkeyWindow : NativeWindow, IDisposable
        {
            [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr h, int id, uint mod, uint vk);
            [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr h, int id);
            internal event Action Pressed;
            private bool registered;

            internal HotkeyWindow() { CreateHandle(new CreateParams { Parent = new IntPtr(-3) }); }          // 메시지 전용 창
            internal bool Register(uint mods, uint key) { return registered = RegisterHotKey(Handle, 0x4247, mods | 0x4000, key); }
            protected override void WndProc(ref Message m)
            {
                if (m.Msg == 0x0312) { if (Pressed != null) Pressed(); return; }
                base.WndProc(ref m);
            }
            public void Dispose()
            {
                try { if (registered && Handle != IntPtr.Zero) UnregisterHotKey(Handle, 0x4247); } catch { }
                registered = false;
                if (Handle != IntPtr.Zero) DestroyHandle();
            }
        }
    }
}
