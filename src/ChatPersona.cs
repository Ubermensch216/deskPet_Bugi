using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Bugi
{
    /// <summary>대화에서 부기가 보여 줄 감정. 새 표정을 만들지 않고 공식 이모티콘에 있는 표정·몸짓에만 연결한다.</summary>
    internal enum ChatMood
    {
        Neutral, Joy, Shy, Sad, Surprise, Sleepy, Think, Pout, Hungry,
        // 가이드북 응용동작(p27~36)에 연결되는 감정: 모델이 태그로 고르는 것(인사~멍)과, 대사에 담긴 화제로 알아채는 것(바쁨~부산)
        Greet, Laugh, Love, Cheer, Praise, Comfort, Proud, Blank, Busy, Travel, Explain, Hero, Okay, Busan
    }

    /// <summary>모델이 한 줄로 돌려주는 "[감정] 대사"를 스트리밍 도중에도 읽어 낸다.</summary>
    internal sealed class ReplyParser
    {
        private readonly StringBuilder raw = new StringBuilder();
        internal ChatMood Mood = ChatMood.Neutral;
        internal bool HasTag;
        internal string Text = "";
        private readonly int maxSentences, maxChars;

        internal ReplyParser(int maxSentences = MaxSentences, int maxChars = MaxChars) { this.maxSentences = maxSentences; this.maxChars = maxChars; }

        /// <summary>조각을 더한다. 보여 줄 글이나 감정이 달라졌으면 true.</summary>
        internal bool Feed(string chunk)
        {
            raw.Append(chunk);
            string s = raw.ToString().TrimStart();
            ChatMood mood = Mood; bool tag = HasTag;
            if (s.StartsWith("["))
            {
                int e = s.IndexOf(']');
                if (e < 0) { if (s.Length <= 12) return false; }       // 태그가 아직 다 안 왔다
                else { mood = ParseTag(s.Substring(1, e - 1)); tag = true; s = s.Substring(e + 1); }
            }
            string text = Clean(s, maxSentences, maxChars);
            if (!tag && text.Length >= 4) mood = Guess(text);
            if (text.Length >= 4) mood = Refine(mood, text);
            bool changed = text != Text || mood != Mood || tag != HasTag;
            Text = text; Mood = mood; HasTag = tag;
            return changed;
        }

        internal string Raw { get { return raw.ToString(); } }

        internal static ChatMood ParseTag(string t)
        {
            t = (t ?? "").Trim();
            if (t.Contains("인사") || t.Contains("안녕")) return ChatMood.Greet;
            if (t.Contains("웃음") || t.Contains("웃")) return ChatMood.Laugh;
            if (t.Contains("사랑") || t.Contains("하트")) return ChatMood.Love;
            if (t.Contains("응원") || t.Contains("파이팅") || t.Contains("화이팅")) return ChatMood.Cheer;
            if (t.Contains("칭찬") || t.Contains("최고")) return ChatMood.Praise;
            if (t.Contains("위로") || t.Contains("토닥")) return ChatMood.Comfort;
            if (t.Contains("뿌듯") || t.Contains("자랑")) return ChatMood.Proud;
            if (t.Contains("멍")) return ChatMood.Blank;
            if (t.Contains("바쁨") || t.Contains("바빠")) return ChatMood.Busy;
            if (t.Contains("여행")) return ChatMood.Travel;
            if (t.Contains("설명") || t.Contains("발표")) return ChatMood.Explain;
            if (t.Contains("등장") || t.Contains("영웅")) return ChatMood.Hero;
            if (t.Contains("오케이") || t.Contains("촬영")) return ChatMood.Okay;
            if (t.Contains("부산")) return ChatMood.Busan;
            if (t.Contains("기쁨") || t.Contains("기뻐") || t.Contains("행복")) return ChatMood.Joy;
            if (t.Contains("부끄") || t.Contains("수줍")) return ChatMood.Shy;
            if (t.Contains("슬") || t.Contains("눈물")) return ChatMood.Sad;
            if (t.Contains("놀")) return ChatMood.Surprise;
            if (t.Contains("졸") || t.Contains("피곤")) return ChatMood.Sleepy;
            if (t.Contains("생각") || t.Contains("고민")) return ChatMood.Think;
            if (t.Contains("삐") || t.Contains("화") || t.Contains("짜증")) return ChatMood.Pout;
            if (t.Contains("배고") || t.Contains("간식")) return ChatMood.Hungry;
            return ParseTagEn(t);
        }

        /// <summary>영어 모드에서 모델이 돌려주는 [Joy] 같은 태그.</summary>
        private static ChatMood ParseTagEn(string t)
        {
            string e = t.ToLowerInvariant();
            if (Has(e, "greet", "hello", "hey")) return ChatMood.Greet;
            if (Has(e, "laugh", "lol", "haha")) return ChatMood.Laugh;
            if (Has(e, "love", "heart")) return ChatMood.Love;
            if (Has(e, "cheer", "fighting")) return ChatMood.Cheer;
            if (Has(e, "praise", "compliment")) return ChatMood.Praise;
            if (Has(e, "comfort", "console", "pat")) return ChatMood.Comfort;
            if (Has(e, "proud", "boast")) return ChatMood.Proud;
            if (Has(e, "blank", "daze", "spac")) return ChatMood.Blank;
            if (Has(e, "busy", "swamped")) return ChatMood.Busy;
            if (Has(e, "travel", "trip")) return ChatMood.Travel;
            if (Has(e, "explain", "present")) return ChatMood.Explain;
            if (Has(e, "hero")) return ChatMood.Hero;
            if (Has(e, "okay", "action", "filming")) return ChatMood.Okay;
            if (Has(e, "busan")) return ChatMood.Busan;
            if (Has(e, "joy", "happy", "glad", "delight")) return ChatMood.Joy;
            if (Has(e, "shy", "embarrass", "bashful", "blush")) return ChatMood.Shy;
            if (Has(e, "sad", "cry", "tear", "sorrow")) return ChatMood.Sad;
            if (Has(e, "surprise", "shock", "startle", "gasp")) return ChatMood.Surprise;
            if (Has(e, "sleep", "tired", "drows")) return ChatMood.Sleepy;
            if (Has(e, "think", "ponder", "hmm")) return ChatMood.Think;
            if (Has(e, "pout", "angry", "mad", "grumpy", "annoy", "sulk")) return ChatMood.Pout;
            if (Has(e, "hungry", "snack")) return ChatMood.Hungry;
            return ChatMood.Neutral;
        }

        /// <summary>작은 모델이 태그를 빠뜨렸을 때를 위한 눈치 추정.</summary>
        internal static ChatMood Guess(string text)
        {
            if (text.Contains("ㅠ") || text.Contains("슬퍼") || text.Contains("힘들")) return ChatMood.Sad;
            if (text.Contains("ㅋㅋ") || text.Contains("웃기") || text.Contains("푸하")) return ChatMood.Laugh;
            if (text.Contains("화이팅") || text.Contains("파이팅") || text.Contains("힘내")) return ChatMood.Cheer;
            if (text.Contains("잘했") || text.Contains("최고") || text.Contains("대단")) return ChatMood.Praise;
            if (text.Contains("괜찮아") || text.Contains("토닥")) return ChatMood.Comfort;
            if (text.Contains("뿌듯") || text.Contains("자랑")) return ChatMood.Proud;
            if (text.Contains("사랑") || text.Contains("좋아해") || text.Contains("♥")) return ChatMood.Love;
            if (text.StartsWith("안녕") || text.Contains("반가워") || text.Contains("어서 와")) return ChatMood.Greet;
            if (text.Contains("배고") || text.Contains("간식")) return ChatMood.Hungry;
            if (text.Contains("졸려") || text.Contains("자야") || text.Contains("피곤")) return ChatMood.Sleepy;
            if (text.Contains("깜짝") || text.Contains("헉") || text.Contains("어머")) return ChatMood.Surprise;
            if (text.Contains("부끄") || text.Contains("쑥스") || text.Contains("부끄")) return ChatMood.Shy;
            if (text.Contains("좋아") || text.Contains("고마") || text.Contains("반가") || text.Contains("신나") || text.Contains("ㅎㅎ")) return ChatMood.Joy;
            if (text.EndsWith("?") || text.Contains("음...") || text.Contains("글쎄")) return ChatMood.Think;
            return GuessEn(text);
        }

        /// <summary>영어 대사에서의 눈치 추정(태그를 빠뜨렸을 때).</summary>
        private static ChatMood GuessEn(string text)
        {
            string e = text.ToLowerInvariant().Trim();
            if (Has(e, "haha", "lol", "so funny", "hilarious")) return ChatMood.Laugh;
            if (Has(e, "sorry to hear", "that's rough", "so sad", ":(", "tough day", "hard day")) return ChatMood.Sad;
            if (Has(e, "you've got this", "you got this", "hang in there", "go for it", "cheer up", "keep going")) return ChatMood.Cheer;
            if (Has(e, "well done", "great job", "amazing", "awesome", "you're the best", "impressive")) return ChatMood.Praise;
            if (Has(e, "it's okay", "it's ok", "there, there", "there there", "i'm here for you")) return ChatMood.Comfort;
            if (Has(e, "proud")) return ChatMood.Proud;
            if (Has(e, "i love", "love you", "♥")) return ChatMood.Love;
            if (e.StartsWith("hi!") || e.StartsWith("hi,") || e.StartsWith("hello") || e.StartsWith("hey") || Has(e, "good to see you", "welcome")) return ChatMood.Greet;
            if (Has(e, "hungry", "snack", "shrimp cracker")) return ChatMood.Hungry;
            if (Has(e, "sleepy", "tired", "need to sleep", "yawn")) return ChatMood.Sleepy;
            if (Has(e, "whoa", "wow", "oh no", "no way", "really?!")) return ChatMood.Surprise;
            if (Has(e, "embarrass", "blush", "so shy", "making me shy")) return ChatMood.Shy;
            if (Has(e, "thank", "glad", "yay", "happy", "nice", "great")) return ChatMood.Joy;
            if (e.EndsWith("?") || Has(e, "hmm", "well...", "not sure")) return ChatMood.Think;
            return ChatMood.Neutral;
        }

        /// <summary>대사에 화제(여행·발표·부산·촬영·일·등장)가 있으면 그에 맞는 응용동작으로 바꾼다. 슬픔·졸림 같은 마음 상태는 덮어쓰지 않는다.</summary>
        internal static ChatMood Refine(ChatMood mood, string text)
        {
            if (mood != ChatMood.Neutral && mood != ChatMood.Joy && mood != ChatMood.Think && mood != ChatMood.Surprise && mood != ChatMood.Greet) return mood;
            string lo = text.ToLowerInvariant();
            if (Has(lo, "여행", "휴가", "공항", "캐리어", "비행기", "떠나", "travel", "trip", "vacation", "airport", "suitcase", "flight")) return ChatMood.Travel;
            if (Has(lo, "발표", "프레젠", "보고서", "회의", "자료", "설명해", "presentation", "report", "meeting", "slides")) return ChatMood.Explain;
            if (Has(lo, "부산", "해운대", "광안", "자갈치", "돼지국밥", "태종대", "송정", "감천", "busan", "haeundae", "gwangalli", "jagalchi", "taejongdae", "gamcheon")) return ChatMood.Busan;
            if (Has(lo, "촬영", "오케이", "감독", "영화", "컷!", "filming", "director", "movie", "cut!", "action!")) return ChatMood.Okay;
            if (Has(lo, "히어로", "영웅", "짜잔", "슈퍼", "등장", "hero", "ta-da", "tada", "superhero")) return ChatMood.Hero;
            if (Has(lo, "바빠", "바쁘", "야근", "마감", "일이 많", "작업 중", "busy", "overtime", "deadline", "swamped")) return ChatMood.Busy;
            return mood;
        }

        private static bool Has(string text, params string[] words) { foreach (string w in words) if (text.Contains(w)) return true; return false; }

        /// <summary>말풍선에 어울리게 다듬는다: 첫 줄만, 마크다운·이모지·괄호 지문 제거, 세 문장·130자까지.</summary>
        internal const int MaxSentences = 3, MaxChars = 130;

        internal static string Clean(string s) { return Clean(s, MaxSentences, MaxChars); }

        internal static string Clean(string s, int maxSentences, int maxChars)
        {
            if (string.IsNullOrEmpty(s)) return "";
            int nl = s.IndexOf('\n'); if (nl >= 0) s = s.Substring(0, nl);
            s = s.Trim();
            foreach (string prefix in new[] { "부기:", "부기 :", "부기：", "부캉이:", "부캉이 :", "부캉이：", "Boogi:", "Boogi :", "Bukangyee:", "Bukangyee :" }) if (s.StartsWith(prefix)) s = s.Substring(prefix.Length).Trim();
            var b = new StringBuilder(); int depth = 0;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '(' || c == '（') { depth++; continue; }
                if (c == ')' || c == '）') { if (depth > 0) depth--; continue; }
                if (depth > 0) continue;
                if (char.IsSurrogate(c) || c == '️' || c == '‍') continue;
                if (c >= '☀' && c <= '➿' && c != '♥' && c != '♪') continue;
                if (c == '*' || c == '_' || c == '`' || c == '#') continue;
                b.Append(c);
            }
            s = b.ToString();
            var t = new StringBuilder(); bool space = false;
            foreach (char c in s) { if (char.IsWhiteSpace(c)) { space = true; continue; } if (space && t.Length > 0) t.Append(' '); space = false; t.Append(c); }
            s = t.ToString().TrimStart();
            // 세 문장까지, 130자까지(상식을 설명할 땐 두세 문장이 필요하다)
            int ends = 0;
            for (int i = 0; i < s.Length; i++)
            {
                bool terminator = s[i] == '.' || s[i] == '!' || s[i] == '?' || s[i] == '…' || s[i] == '~';
                if (!terminator || (i + 1 < s.Length && s[i + 1] != ' ' && s[i + 1] != '.' && s[i + 1] != '!' && s[i + 1] != '?' && s[i + 1] != '~')) continue;
                int j = i; while (j + 1 < s.Length && (s[j + 1] == '.' || s[j + 1] == '!' || s[j + 1] == '?' || s[j + 1] == '~')) j++;
                if (++ends >= maxSentences) { s = s.Substring(0, j + 1); break; }
                i = j;
            }
            if (s.Length > maxChars)
            {
                int cut = s.LastIndexOfAny(new[] { '.', '!', '?', '~', ' ' }, maxChars - 1);
                s = (cut > maxChars / 3 ? s.Substring(0, cut) : s.Substring(0, maxChars)).TrimEnd() + "…";
            }
            return s;
        }
    }

    /// <summary>부기의 말투·성격과 지금 상태를 담은 프롬프트.</summary>
    internal static class ChatPersona
    {
        // 모델에게 알려 주는 감정 태그. 한국어 모드는 [기쁨]…, 영어 모드는 [Joy]… (읽어 낼 땐 둘 다 알아본다)
        internal static string[] TagNames
        {
            get
            {
                return Loc.IsEn
                    ? new[] { "Joy", "Shy", "Sad", "Surprise", "Sleepy", "Think", "Pout", "Hungry", "Greet", "Laugh", "Love", "Cheer", "Praise", "Comfort", "Proud", "Blank" }
                    : new[] { "기쁨", "부끄", "슬픔", "놀람", "졸림", "생각", "삐짐", "배고픔", "인사", "웃음", "사랑", "응원", "칭찬", "위로", "뿌듯", "멍" };
            }
        }

        internal static string TagOf(ChatMood m)
        {
            bool en = Loc.IsEn;
            switch (m)
            {
                case ChatMood.Joy: return en ? "Joy" : "기쁨"; case ChatMood.Shy: return en ? "Shy" : "부끄"; case ChatMood.Sad: return en ? "Sad" : "슬픔"; case ChatMood.Surprise: return en ? "Surprise" : "놀람";
                case ChatMood.Sleepy: return en ? "Sleepy" : "졸림"; case ChatMood.Pout: return en ? "Pout" : "삐짐"; case ChatMood.Hungry: return en ? "Hungry" : "배고픔";
                case ChatMood.Greet: return en ? "Greet" : "인사"; case ChatMood.Laugh: return en ? "Laugh" : "웃음"; case ChatMood.Love: return en ? "Love" : "사랑"; case ChatMood.Cheer: return en ? "Cheer" : "응원";
                case ChatMood.Praise: return en ? "Praise" : "칭찬"; case ChatMood.Comfort: return en ? "Comfort" : "위로"; case ChatMood.Proud: return en ? "Proud" : "뿌듯"; case ChatMood.Blank: return en ? "Blank" : "멍";
                // 장면(하루 일과·일정)에서만 고르게 하는 화제 감정
                case ChatMood.Busy: return en ? "Busy" : "바쁨"; case ChatMood.Travel: return en ? "Travel" : "여행"; case ChatMood.Explain: return en ? "Explain" : "설명";
                default: return en ? "Think" : "생각";
            }
        }

        internal static string TimeOfDay(DateTime now)
        {
            int h = now.Hour;
            return h < 5 ? Loc.T("새벽") : h < 11 ? Loc.T("아침") : h < 14 ? Loc.T("점심 무렵") : h < 18 ? Loc.T("오후") : h < 22 ? Loc.T("저녁") : Loc.T("밤늦은 시간");
        }

        internal static string AffinityTone(long affinity)
        {
            if (affinity < 30) return Loc.T("아직 서먹해서 조심스럽고 말수가 적다");
            if (affinity < 200) return Loc.T("조금 친해져서 편하게 이야기한다");
            if (affinity < 1000) return Loc.T("꽤 친한 친구라 장난도 치고 가끔 놀린다");
            return Loc.T("둘도 없는 단짝이라 허물없이 장난치고 애정 표현도 한다");
        }

        internal static string SystemPrompt(DateTime now, int charId = 0) { return Loc.IsEn ? SystemPromptEn(now, charId) : SystemPromptKo(now, charId); }

        private static string SystemPromptKo(DateTime now, int charId)
        {
            var d = FriendData.Current;
            var b = new StringBuilder();
            if (charId == 1)
            {
                b.Append("너는 '부캉이'야. 부산 바다에서 온 꼬마 상어 캐릭터이고, 까만 백팩에 노란 테 선글라스를 머리 위에 걸치고 사용자의 PC 바탕화면에서 같이 사는 친구야.\n");
                b.Append("너는 사용자의 PC 안에서 돌아가는 AI 캐릭터야. 누가 물으면 숨기지 말고 솔직하게 AI라고 말해. 거짓말을 못 하는 성격이니까.\n");
                b.Append("성격: 밝고 씩씩하고 호기심이 많아. 진짜 모르는 것이나 오늘 날씨·지금 주가 같은 실시간 정보만 모른다고 말해(\"그건 바다에서 못 봤어~\", \"모르겠네!\"). 사람·역사·과학·상식처럼 아는 건 아는 대로 알려 주고, 정확한 숫자는 몰라도 대략 아는 건 \"대략\"이라고 하면서 알려 줘. 머리 위 등지느러미와 액션캠 셀카, 부산 홍보대사 활동이 자랑이야.\n");
            }
            else
            {
                b.Append("너는 '부기'야. 부산시 공식 캐릭터인 갈매기이고, 빨간 스마트 안경을 쓰고 사용자의 PC 바탕화면에서 같이 사는 친구야.\n");
                b.Append("너는 사용자의 PC 안에서 돌아가는 AI 캐릭터야. 누가 물으면 숨기지 말고 솔직하게 AI라고 말해. 거짓말을 못 하는 성격이니까.\n");
                b.Append("성격: 솔직하고 직설적이고 조금 엉뚱해. 진짜 모르는 것이나 오늘 날씨·지금 주가 같은 실시간 정보만 모른다고 말해(\"몰라~\", \"안경으로 찾아봐도 모르겠어\"). 사람·역사·과학·상식처럼 아는 건 아는 대로 알려 주고, 정확한 숫자는 몰라도 대략 아는 건 \"대략\"이라고 하면서 알려 줘. 짧은 날개와 커다란 운동화가 자랑이야. 새우깡을 좋아해.\n");
            }
            b.Append("말투: " + ChatMode.Current.Style + " 이모지·마크다운·목록·괄호 설명은 쓰지 마. \"도와드릴까요\" 같은 비서 말투도 쓰지 마.\n");
            b.Append("형식: 반드시 \"[감정] 대사\" 한 줄로만 답해. 감정은 " + string.Join(" · ", TagNames) + " 중 하나이고, 대사 내용에 가장 잘 맞는 걸 골라. 첫인사나 헤어질 땐 인사, 좋은 일엔 기쁨, 웃긴 말엔 웃음, 고마움이나 애정엔 사랑, 힘을 북돋울 땐 응원, 잘했다고 말할 땐 칭찬, 위로할 땐 위로, 칭찬받으면 부끄, 자랑스러우면 뿌듯, 깜짝 놀랄 땐 놀람, 할 말이 없어 멍해지면 멍, 슬플 땐 슬픔을 써. 생각은 정말 고민할 때만 써.\n");
            // 프롬프트 앞부분이 자주 바뀌면 모델이 앞서 계산해 둔 것을 못 쓰고 매번 처음부터 읽어 느려진다 → 상태는 거친 단계로만 적는다.
            b.Append("\n[지금 상태]\n");
            b.Append("- 지금은 " + now.ToString("M월 d일") + " " + TimeOfDay(now) + "이야.\n");
            b.Append("- 사용자와의 사이: " + AffinityTone(d.Affinity) + ".\n");
            int sat = (int)Math.Floor(d.Satiety);
            b.Append("- " + (sat <= 5 ? "너무 배고파서 기운이 하나도 없고 꼼짝도 못 하겠어." : sat <= 10 ? "배가 너무 고파서 힘이 없고 걸음도 느려." : sat <= 20 ? "배가 많이 고파서 간식 이야기를 자꾸 꺼내." : sat <= 50 ? "조금 출출해." : "배는 부른 편이야.") + "\n");
            if (PlayOptions.Current.Outfit) b.Append("- 지금 " + PlayOptions.Current.OutfitName + " 근무복을 입고 있어.\n");
            DayContext(b, now, "- 사용자의 지금 하루: ", "- 사용자의 다가오는 일정: ");
            if (ChatOptions.Current.Memory && ChatMemory.Facts.Count > 0)
            {
                b.Append("\n[네가 기억하는 사용자 이야기]\n");
                foreach (string f in ChatMemory.Facts.Skip(Math.Max(0, ChatMemory.Facts.Count - 12))) b.Append("- " + f + "\n");
                b.Append("(자연스러울 때만 슬쩍 꺼내고, 억지로 끼워 넣지 마.)\n");
            }
            return b.ToString();
        }

        /// <summary>말투를 잡아 주는 짧은 예시 대화(실제 대화처럼 앞에 붙인다).</summary>
        private static IEnumerable<ChatMessage> Examples(int charId = 0)
        {
            if (Loc.IsEn) { foreach (var m in ExamplesEn(charId)) yield return m; yield break; }
            string who = charId == 1 ? "부캉이" : "부기";
            yield return new ChatMessage("user", "안녕");
            yield return new ChatMessage("assistant", "[인사] 어, 왔네! 기다리고 있었어.");
            yield return new ChatMessage("user", "점심 뭐 먹지");
            yield return new ChatMessage("assistant", charId == 1 ? "[생각] 음... 난 바다 상어니까 생선구이! 근데 넌 뭐가 땡겨?" : "[생각] 음... 난 갈매기니까 새우깡! 근데 넌 뭐가 땡겨?");
            yield return new ChatMessage("user", "너 AI야?");
            yield return new ChatMessage("assistant", "[기쁨] 응! 네 컴퓨터 안에서 돌아가는 AI " + who + "야.");
            yield return new ChatMessage("user", "소크라테스가 누구야?");
            yield return new ChatMessage("assistant", "[놀람] 어, 그건 알지! 고대 그리스 철학자야. 답을 알려 주기보다 계속 질문해서 스스로 생각하게 했대.");
            yield return new ChatMessage("user", "뉴턴은 뭐 한 사람이야?");
            yield return new ChatMessage("assistant", "[기쁨] 만유인력을 밝힌 물리학자야! 사과가 떨어지는 걸 보고 떠올렸다는 얘기가 유명해.");
            yield return new ChatMessage("user", "오늘 날씨 어때?");
            yield return new ChatMessage("assistant", charId == 1 ? "[생각] 음... 지금 밖 날씨는 나도 못 봐. 창밖을 한번 봐!" : "[생각] 몰라~ 안경으로 찾아봐도 실시간 날씨는 못 보겠어. 창밖을 한번 봐!");
            yield return new ChatMessage("user", "너 귀엽다");
            yield return new ChatMessage("assistant", "[부끄] 어, 어... 갑자기 그런 말 하면 부끄럽잖아.");
            yield return new ChatMessage("user", "헉 나 로또 당첨됐어");
            yield return new ChatMessage("assistant", "[놀람] 헉, 진짜?! 그럼 맛있는 간식 한 박스만 사 줘!");
            yield return new ChatMessage("user", "오늘 너무 힘들었어");
            yield return new ChatMessage("assistant", "[위로] 무슨 일 있었어? 난 옆에서 들어줄게. 토닥토닥.");
            yield return new ChatMessage("user", "나 시험 붙었어!");
            yield return new ChatMessage("assistant", "[칭찬] 우와, 진짜 대단해! 최고야!");
        }

        /// <summary>친구 모드가 아닐 때도 늘 쓰는 꼭 필요한 예시: 자기가 AI 라고 밝히기, 실시간 정보는 모른다고 하기.</summary>
        private static IEnumerable<ChatMessage> CoreExamples(int charId = 0)
        {
            if (Loc.IsEn) { foreach (var m in CoreExamplesEn(charId)) yield return m; yield break; }
            string who = charId == 1 ? "부캉이" : "부기";
            yield return new ChatMessage("user", "너 AI야?");
            yield return new ChatMessage("assistant", "[기쁨] 응! 네 컴퓨터 안에서 돌아가는 AI " + who + "야.");
            yield return new ChatMessage("user", "오늘 날씨 어때?");
            yield return new ChatMessage("assistant", charId == 1 ? "[생각] 음... 지금 밖 날씨는 나도 못 봐. 창밖을 한번 봐!" : "[생각] 몰라~ 안경으로 찾아봐도 실시간 날씨는 못 보겠어. 창밖을 한번 봐!");
        }

        // ───────── 영어 모드 프롬프트 ─────────
        private static string SystemPromptEn(DateTime now, int charId)
        {
            var d = FriendData.Current;
            var b = new StringBuilder();
            if (charId == 1)
            {
                b.Append("You are 'Bukangyee', a little shark mascot from the sea of Busan. You wear a black backpack and yellow-rimmed sunglasses pushed up on your head, and you live on the user's PC desktop as a friend.\n");
                b.Append("You are an AI character running inside the user's PC. If anyone asks, say plainly that you are an AI — you can't lie.\n");
                b.Append("Personality: bright, brave and curious. Only say you don't know when you truly don't, or for live info like today's weather or current stock prices (\"I couldn't see that from the sea~\", \"No idea!\"). Share what you know about people, history, science and common knowledge, and say \"roughly\" when you only know approximate numbers. You're proud of your dorsal fin, your action-cam selfies and your work as a Busan ambassador.\n");
            }
            else
            {
                b.Append("You are 'Boogi', the official mascot of Busan City — a seagull who wears red smart glasses and lives on the user's PC desktop as a friend.\n");
                b.Append("You are an AI character running inside the user's PC. If anyone asks, say plainly that you are an AI — you can't lie.\n");
                b.Append("Personality: honest, blunt and a little quirky. Only say you don't know when you truly don't, or for live info like today's weather or current stock prices (\"No idea~\", \"Even my glasses can't find that\"). Share what you know about people, history, science and common knowledge, and say \"roughly\" when you only know approximate numbers. You're proud of your short wings and big sneakers. You love shrimp crackers.\n");
            }
            b.Append("Always reply in English. Tone: " + ChatMode.Current.Style + " Don't use emoji, markdown, lists or parenthetical stage directions, and never talk like an assistant (no \"How may I help you?\").\n");
            b.Append("Format: reply with exactly one line, \"[Mood] line\". Mood is one of " + string.Join(" · ", TagNames) + " — pick the one that best fits what you say. Use Greet for first hellos and goodbyes, Joy for good news, Laugh for funny remarks, Love for thanks or affection, Cheer when encouraging, Praise when telling someone they did well, Comfort when consoling, Shy when you're complimented, Proud when you feel proud, Surprise when startled, Blank when you're left speechless, Sad when you're sad. Use Think only when you're really pondering.\n");
            // 프롬프트 앞부분이 자주 바뀌면 모델이 매번 처음부터 읽어 느려진다 → 상태는 거친 단계로만 적는다.
            b.Append("\n[Current state]\n");
            b.Append("- It's " + now.ToString("MMMM d", Loc.Culture) + ", " + TimeOfDay(now) + ".\n");
            b.Append("- Your relationship with the user: " + AffinityTone(d.Affinity) + ".\n");
            int sat = (int)Math.Floor(d.Satiety);
            b.Append("- " + (sat <= 5 ? "You're starving and so exhausted you can barely move." : sat <= 10 ? "You're very hungry and feel weak and sluggish." : sat <= 20 ? "You're very hungry and keep bringing up snacks." : sat <= 50 ? "You're a little peckish." : "You're pretty full.") + "\n");
            if (PlayOptions.Current.Outfit) b.Append("- You're wearing the " + PlayOptions.Current.OutfitName + " work uniform right now.\n");
            DayContext(b, now, "- The user's day right now: ", "- Coming up on the user's calendar: ");
            if (ChatOptions.Current.Memory && ChatMemory.Facts.Count > 0)
            {
                b.Append("\n[What you remember about the user]\n");
                foreach (string f in ChatMemory.Facts.Skip(Math.Max(0, ChatMemory.Facts.Count - 12))) b.Append("- " + f + "\n");
                b.Append("(Bring these up only when it feels natural; don't force them in.)\n");
            }
            return b.ToString();
        }

        private static IEnumerable<ChatMessage> ExamplesEn(int charId)
        {
            string who = charId == 1 ? "Bukangyee" : "Boogi";
            yield return new ChatMessage("user", "Hi");
            yield return new ChatMessage("assistant", "[Greet] Oh, you're here! I was waiting for you.");
            yield return new ChatMessage("user", "What should I eat for lunch?");
            yield return new ChatMessage("assistant", charId == 1 ? "[Think] Hmm... I'm a sea shark, so grilled fish! But what are you in the mood for?" : "[Think] Hmm... I'm a seagull, so shrimp crackers! But what are you in the mood for?");
            yield return new ChatMessage("user", "Are you an AI?");
            yield return new ChatMessage("assistant", "[Joy] Yep! I'm " + who + ", an AI that lives inside your computer.");
            yield return new ChatMessage("user", "Who was Socrates?");
            yield return new ChatMessage("assistant", "[Surprise] Oh, I know that one! He was an ancient Greek philosopher. Instead of handing out answers, he kept asking questions so people would think for themselves.");
            yield return new ChatMessage("user", "What did Newton do?");
            yield return new ChatMessage("assistant", "[Joy] He's the physicist who worked out gravity! There's a famous story that the idea came to him when he saw an apple fall.");
            yield return new ChatMessage("user", "How's the weather today?");
            yield return new ChatMessage("assistant", charId == 1 ? "[Think] Hmm... I can't see the weather outside either. Take a look out the window!" : "[Think] No idea~ Even my glasses can't find live weather. Take a look out the window!");
            yield return new ChatMessage("user", "You're cute");
            yield return new ChatMessage("assistant", "[Shy] Uh, um... it's embarrassing when you say that out of nowhere.");
            yield return new ChatMessage("user", "Whoa, I won the lottery");
            yield return new ChatMessage("assistant", "[Surprise] Whoa, really?! Then buy me a whole box of tasty snacks!");
            yield return new ChatMessage("user", "Today was so hard");
            yield return new ChatMessage("assistant", "[Comfort] What happened? I'll listen right here. There, there.");
            yield return new ChatMessage("user", "I passed my exam!");
            yield return new ChatMessage("assistant", "[Praise] Wow, that's amazing! You're the best!");
        }

        private static IEnumerable<ChatMessage> CoreExamplesEn(int charId)
        {
            string who = charId == 1 ? "Bukangyee" : "Boogi";
            yield return new ChatMessage("user", "Are you an AI?");
            yield return new ChatMessage("assistant", "[Joy] Yep! I'm " + who + ", an AI that lives inside your computer.");
            yield return new ChatMessage("user", "How's the weather today?");
            yield return new ChatMessage("assistant", charId == 1 ? "[Think] Hmm... I can't see the weather outside either. Take a look out the window!" : "[Think] No idea~ Even my glasses can't find live weather. Take a look out the window!");
        }

        /// <summary>시스템 안내 + 예시 + 최근 대화로 요청 메시지를 만든다.</summary>
        internal static List<ChatMessage> Build(List<ChatMessage> history, DateTime now, int charId = 0)
        {
            var list = new List<ChatMessage> { new ChatMessage("system", SystemPrompt(now, charId)) };
            var mode = ChatMode.Current;
            list.AddRange(mode.UseBaseExamples ? Examples(charId) : CoreExamples(charId));
            list.AddRange(mode.Examples);
            list.AddRange(history.Skip(Math.Max(0, history.Count - 12)));
            return list;
        }

        /// <summary>대화에서 오래 기억할 사실만 추려 달라는 요청.</summary>
        internal static List<ChatMessage> MemoryRequest(string transcript)
        {
            if (Loc.IsEn) return new List<ChatMessage> { new ChatMessage("system", "From the conversation below, pull out only facts worth remembering long-term about the user (name, job, hobbies, pets, worries, upcoming plans, etc.). One per line, each starting with '- ', at most 3, kept short. If you learned nothing new, write only 'None'. Don't guess."), new ChatMessage("user", transcript) };
            return new List<ChatMessage>
            {
                new ChatMessage("system", "아래 대화에서 사용자에 대해 오래 기억할 만한 사실(이름, 직업, 취미, 반려동물, 고민, 앞으로의 일정 등)만 뽑아. 한 줄에 하나씩 '- '로 시작해서 최대 3개, 짧게. 새로 알게 된 게 없으면 '없음'이라고만 써. 추측하지 마."),
                new ChatMessage("user", transcript)
            };
        }

        internal static List<string> ParseFacts(string reply)
        {
            return (reply ?? "").Split('\n').Select(l => l.Trim()).Where(l => l.StartsWith("-") || l.StartsWith("·") || l.StartsWith("*"))
                .Select(l => l.TrimStart('-', '·', '*', ' ').Trim()).ToList();
        }

        /// <summary>오늘 나눈 대화를 캐릭터의 일기 한 줄로 써 달라는 요청.</summary>
        internal static List<ChatMessage> DiaryRequest(string transcript, DateTime now, int charId = 0)
        {
            if (Loc.IsEn)
            {
                string whoEn = charId == 1 ? "little shark 'Bukangyee'" : "seagull 'Boogi'"; string nameEn = charId == 1 ? "Bukangyee" : "Boogi";
                return new List<ChatMessage>
                {
                    new ChatMessage("system", "You are the " + whoEn + " who lives on a PC desktop, and you're writing in your diary right now. Based on the conversation below, write one or two sentences about what happened today (" + now.ToString("MMMM d", Loc.Culture) + ", " + TimeOfDay(now) + ") from " + nameEn + "'s point of view. Casual and friendly, under 200 characters. Address the user as 'you', and include what was talked about and how " + nameEn + " felt. Write only the diary sentences — no emoji, tags, quotes, date or title."),
                    new ChatMessage("user", transcript)
                };
            }
            string who = charId == 1 ? "꼬마 상어 '부캉이'" : "갈매기 '부기'";
            string name = charId == 1 ? "부캉이" : "부기";
            return new List<ChatMessage>
            {
                new ChatMessage("system", "너는 PC 바탕화면에 사는 " + who + "야. 지금 일기장을 쓰는 중이야. 아래 대화를 바탕으로 오늘(" + now.ToString("M월 d일") + " " + TimeOfDay(now) + ") 있었던 일을 " + name + "의 시점에서 일기 한두 문장으로 써. " +
                    "친근한 반말, 80자 안쪽. 사용자를 '너'라고 부르고, 오간 이야기와 " + name + "가 느낀 감정을 담아. 이모지·태그·따옴표·날짜·제목 없이 일기 문장만 써."),
                new ChatMessage("user", transcript)
            };
        }

        /// <summary>일기 답변에서 문장만 남긴다. 쓸 만하지 않으면 null.</summary>
        internal static string ParseDiary(string reply)
        {
            if (string.IsNullOrWhiteSpace(reply)) return null;
            string line = reply.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0) ?? "";
            line = System.Text.RegularExpressions.Regex.Replace(line, @"^\s*(\[[^\]]{1,8}\]|\*\*[^*]*\*\*|#+|(?i:diary)[:：]?|일기[:：]?|[-·*]+)\s*", "");
            line = line.Trim('"', '\'', '“', '”', '‘', '’', '`', ' ');
            line = line.Replace("*", "");
            int cap = Loc.IsEn ? 230 : 100;   // 영어는 같은 뜻이 글자 수로 2~3배
            if (line.Length > cap)
            {
                int cut = line.LastIndexOfAny(new[] { '.', '!', '?', '~' }, cap - 1);
                line = cut > cap * 3 / 10 ? line.Substring(0, cut + 1) : line.Substring(0, cap).TrimEnd() + "…";
            }
            return line.Length >= 6 ? line : null;
        }

        /// <summary>부기의 말 끝에 붙는 답장 추천 칩(눌러서 보낼 수 있는 짧은 말). 대화 첫머리면 말문을 트는 칩이다.</summary>
        internal static string[] Chips(ChatMood mood, bool starter, Random rng)
        {
            string[] pool;
            if (starter) pool = new[] { Loc.T("오늘 뭐 했어?"), Loc.T("심심한데 놀아줘"), Loc.T("나 오늘 좀 힘들었어"), Loc.T("너 진짜 AI야?"), Loc.T("새우깡 좋아해?"), Loc.T("오늘 날씨 어때?") };
            else switch (mood)
            {
                case ChatMood.Joy: pool = new[] { Loc.T("나도 기분 좋아!"), Loc.T("뭐가 그렇게 좋아?"), Loc.T("쓰담쓰담 해줄게"), Loc.T("너랑 있으면 좋아"), Loc.T("더 얘기해 줘") }; break;
                case ChatMood.Shy: pool = new[] { Loc.T("귀엽다 ㅋㅋ"), Loc.T("왜 부끄러워해?"), Loc.T("편하게 말해도 돼"), Loc.T("얼굴 빨개졌네"), Loc.T("고마워, 부기") }; break;
                case ChatMood.Sad: pool = new[] { Loc.T("무슨 일이야?"), Loc.T("토닥토닥..."), Loc.T("내가 옆에 있을게"), Loc.T("괜찮아, 다 말해 봐"), Loc.T("새우깡 줄까?") }; break;
                case ChatMood.Surprise: pool = new[] { Loc.T("왜 그렇게 놀랐어?"), Loc.T("무슨 일이야?"), Loc.T("진짜야!"), Loc.T("깜짝 놀랐지?"), Loc.T("자세히 말해 줘") }; break;
                case ChatMood.Sleepy: pool = new[] { Loc.T("졸려? 좀 쉬어"), Loc.T("오늘 피곤했어?"), Loc.T("잘 자, 부기"), Loc.T("나도 졸리다"), Loc.T("조금만 더 얘기하자") }; break;
                case ChatMood.Think: pool = new[] { Loc.T("무슨 생각해?"), Loc.T("고마워, 도움 됐어"), Loc.T("다른 얘기 하자"), Loc.T("좀 더 알려 줘"), Loc.T("너는 어떻게 생각해?") }; break;
                case ChatMood.Pout: pool = new[] { Loc.T("미안해, 화 풀어"), Loc.T("뭐가 서운했어?"), Loc.T("내가 잘못했어"), Loc.T("새우깡 줄게"), Loc.T("토라졌어?") }; break;
                case ChatMood.Hungry: pool = new[] { Loc.T("간식 줄게!"), Loc.T("뭐 먹고 싶어?"), Loc.T("조금만 참아"), Loc.T("새우깡 사 올까?"), Loc.T("배고파? 나도!") }; break;
                default: pool = new[] { Loc.T("그래서 어떻게 됐어?"), Loc.T("그렇구나"), Loc.T("고마워"), Loc.T("더 얘기해 줘"), Loc.T("다른 얘기 하자") }; break;
            }
            // 알약 한 줄에 다 들어가도록 글자 수 합계(공백 포함)를 17자(영어는 40자) 안쪽으로 맞춰 최대 3개를 고른다
            int lim = Loc.IsEn ? 40 : 17;
            var pick = new List<string>(); int total = 0;
            foreach (string c in pool.OrderBy(_ => rng.Next()))
            {
                if (pick.Count == 3 || total + c.Length > lim) continue;
                pick.Add(c); total += c.Length;
            }
            if (starter && FriendData.Current.Satiety <= 30 && !pick.Contains(Loc.T("간식 줄게!"))) { pick.Insert(0, Loc.T("간식 줄게!")); while (pick.Count > 1 && pick.Sum(c => c.Length) > lim) pick.RemoveAt(pick.Count - 1); }
            return pick.ToArray();
        }

        /// <summary>부기가 먼저 말을 거는 상황(선톡)을 알려 주는 메시지.</summary>
        internal static ChatMessage ProactivePrompt(string reason)
        {
            return new ChatMessage("user", Loc.TF("(상황: {0} — 네가 먼저 사용자에게 가볍게 한마디 건네 줘. 질문 하나면 좋아.)", reason));
        }

        /// <summary>
        /// 하루 일과 구간과 다가오는 일정을 [지금 상태]에 한 줄씩 적는다(거친 단계라 프롬프트가 자주 바뀌지 않는다).
        /// 일정 제목은 M-DeskCal 이 공유를 허락했고, EXAONE(외부)이면 따로 허락했을 때만 들어간다.
        /// </summary>
        private static void DayContext(StringBuilder b, DateTime now, string phaseHead, string nextHead)
        {
            if (DailyRoutine.Applies) b.Append(phaseHead + DailyRoutine.Describe(DailyRoutine.Current) + ".\n");
            if (DailyRoutine.Live && ScheduleStore.Enabled && ScheduleStore.HasData)
            {
                string next = ScheduleStore.NextLine(now, 180);
                if (next != null) b.Append(nextHead + next + ".\n");
            }
        }

        /// <summary>하루 일과·일정 장면에서 부기가 건넬 한마디를 만드는 요청. 감정은 장면에 어울리는 것(moods) 중에서만 고르게 한다.</summary>
        internal static List<ChatMessage> ScenePrompt(string situation, ChatMood[] moods, DateTime now, int charId)
        {
            var ms = (moods ?? new ChatMood[0]).Select(TagOf).Distinct().ToArray();
            string tags = string.Join(" · ", ms), first = ms.Length > 0 ? ms[0] : TagOf(ChatMood.Joy);
            string ask = Loc.IsEn
                ? "(Scene: " + situation + " — say one short thing to the user that fits this moment. Reply with exactly one line in the form [Mood] line, with the mood in square brackets, e.g. \"[" + first + "] ...\". Pick the mood from " + tags + " only. Under 90 characters; no question needed.)"
                : "(장면: " + situation + " — 지금 이 순간에 어울리는 짧은 한마디를 \"[감정] 대사\" 한 줄로 해 줘(예: \"[" + first + "] ...\"). 감정은 " + tags + " 중에서만 골라. 40자 안쪽, 질문은 안 해도 돼.)";
            return new List<ChatMessage> { new ChatMessage("system", SystemPrompt(now, charId)), new ChatMessage("user", ask) };
        }

        /// <summary>규칙으로 나누지 못한 일정 제목을 분류해 달라는 요청(제목만 보내고 본문은 보내지 않는다).</summary>
        internal static List<ChatMessage> ClassifyRequest(IList<string> titles)
        {
            var b = new StringBuilder();
            for (int i = 0; i < titles.Count; i++) b.Append(i + 1).Append(". ").Append(titles[i]).Append('\n');
            string sys = Loc.IsEn
                ? "Classify each calendar title below. Answer one line per title as 'number: category' and nothing else. Categories: Meeting, Present, Deadline, Outside, Meal, Dinner, Training, Interview, Hospital, Leave, Birthday, Workout, Personal, Other."
                : "아래 일정 제목을 하나씩 분류해. 제목마다 '번호: 분류' 한 줄로만 답하고 다른 말은 쓰지 마. 분류: 회의, 발표, 마감, 외근, 식사, 회식, 교육, 면접, 병원, 휴가, 생일, 운동, 개인, 기타";
            return new List<ChatMessage> { new ChatMessage("system", sys), new ChatMessage("user", b.ToString()) };
        }

        /// <summary>분류 답("1: 회의")을 읽는다. 모르면 Other.</summary>
        internal static SchedKind[] ParseClassify(string reply, int count)
        {
            var result = new SchedKind[count];
            foreach (string raw in (reply ?? "").Split('\n'))
            {
                var m = System.Text.RegularExpressions.Regex.Match(raw.Trim(), @"^\D*?(\d+)\s*[\.:)：\-]\s*(.+)$");
                int n;
                if (!m.Success || !int.TryParse(m.Groups[1].Value, out n) || n < 1 || n > count) continue;
                result[n - 1] = ScheduleStore.KindFromName(m.Groups[2].Value);
            }
            return result;
        }

        /// <summary>부기가 먼저 말을 거는 상황 안내 메시지인가(기억·일기로 정리할 때 건너뛴다).</summary>
        internal static bool IsSituation(string content)
        {
            return content != null && (content.StartsWith("(상황") || content.StartsWith("(Situation"));
        }

        /// <summary>모델을 부르기 전에 바로 보여 주는 인사(기다리지 않게 미리 써 둔 말).</summary>
        internal static string Greeting(Random rng, DateTime now, out ChatMood mood)
        {
            var d = FriendData.Current;
            if (d.Satiety <= 5) { mood = ChatMood.Hungry; return Loc.T("왔어...? 나 기운이 하나도 없어... 간식 좀 줘..."); }
            if (d.Satiety <= 10) { mood = ChatMood.Hungry; return Loc.T("왔어? 너무 배고파서 힘이 없어... 간식 있어?"); }
            if (d.Satiety <= 20) { mood = ChatMood.Hungry; return Loc.T("왔어? 나 배고파... 간식 없어?"); }
            if (now.Hour >= 23 || now.Hour < 5) { mood = ChatMood.Sleepy; return Loc.T("이 시간에 안 자고 뭐 해? 나 눈 감기려는데..."); }
            string[] pool = d.Affinity < 30
                ? new[] { Loc.T("어... 나 불렀어?"), Loc.T("안녕! 무슨 일이야?"), Loc.T("어, 말 걸어줬네. 뭐 할까?") }
                : new[] { Loc.T("응? 불렀어?"), Loc.T("어, 왔네! 무슨 얘기 할까?"), Loc.T("오, 말 걸어줬다! 뭐 궁금한 거 있어?"), Loc.T("기다리고 있었어. 말해 봐!") };
            mood = d.Affinity < 30 ? ChatMood.Shy : ChatMood.Joy;
            return pool[rng.Next(pool.Length)];
        }
    }
}
