using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

namespace Bugi
{
    [Flags]
    internal enum Decor
    {
        None = 0, Stars = 8, Flower = 16, Notes = 64, Speed = 256, Sleepy = 512, Dots = 2048, Tool = 4096, Prop = 8192
    }

    internal sealed partial class Pet
    {
        /// <summary>한 순간의 모습: 어떤 자세로 그리고, 어떻게 돌리고, 어떤 장식·말풍선을 얹을지.</summary>
        internal struct Look
        {
            public CharacterArt Art; public Pose Pose;
            public bool FaceRight;               // 그림은 왼쪽을 보는 모습이 기준 — 오른쪽이면 좌우 반전
            public bool Upside;                  // 천장에 거꾸로 매달림
            public float Sx, Sy, Angle, Px, Py, HopY;
            public string Bubble;
            public int ZPhase; public float ZTime;
            public Decor Decor; public float DecorPhase;
            public string AffinityLabel; public bool AffinityOnLeft;
            public bool Work;                    // 근무복을 입은 모습(말풍선 테두리를 파랗게)
            public int BubbleReveal;             // AI 대화 말풍선에 지금까지 찍힌 글자 수(-1 이면 전부)
            public bool Ai;                      // AI 가 하는 말(말풍선에 작은 AI 표시)
            public Font BubbleFont;              // 알림 말풍선의 큰 글자(없으면 기본 글자)
            public float BubbleWidth;            // 알림 말풍선 글줄 너비(0 이면 기본)
            public bool CloseMark;               // 말풍선 모서리에 닫기(×) 표시
            public Color Neon; public float NeonPulse;   // 실루엣을 감싸는 네온 빛(Neon.A == 0 이면 없음), 맥박 0~1

            public string Key()
            {
                return string.Format("{0}|{1}|{2}|{3:0.00}|{4:0.00}|{5:0.0}|{6:0}|{7:0}|{8}|{9}|{10}|{11}|{12}|{13}|{14}|{15}|{16}",
                    Pose.Hash(), FaceRight ? 1 : 0, Upside ? 1 : 0, Sx, Sy, Angle, Px, Py, Bubble ?? "", ZPhase, (int)Decor,
                    Decor == Decor.None ? 0 : (int)(DecorPhase * 24), AffinityLabel, AffinityOnLeft, Work, BubbleReveal, Ai);
            }
        }

        /// <summary>근무복을 입고 있는가: 설정을 켰거나, 근무복 동작(안내·배꼽인사·신분증·깃발)을 하는 동안.</summary>
        internal bool WearsOutfit { get { return PlayOptions.Current.Outfit || (State == PetState.Resting && (restPose == RestPose.Guide || restPose == RestPose.Bow || restPose == RestPose.IdCard || restPose == RestPose.Flag)); } }

        private double ClimbPhase { get { return gait * Math.PI * 2; } }

        public Look GetLook(double now)
        {
            var L = new Look { Art = Art, Pose = new Pose(), Sx = 1, Sy = 1, ZPhase = -1, FaceRight = Dir > 0 };
            Pose P = L.Pose;
            lookJitterX = 0;
            double t = animT;
            float h = Art.H;
            switch (State)
            {
                case PetState.Walk:
                    if (IsWeakHungry) WeakWalkPose(P, t);
                    else { IdleBase(P, t, false); ApplyWalk(P, gait, walkAmp, 13, 11, 20, -3f); }
                    break;
                case PetState.Gather:
                    IdleBase(P, t, false); ApplyWalk(P, gait, walkAmp, 13, 11, 20, -3f);
                    break;
                case PetState.Pause:
                    if (IsWeakHungry) { WeakSighPose(P, StateT); ApplyWalk(P, gait, walkAmp, 8, 4.5f, 4, -6.5f); }
                    else { IdleBase(P, t, true); PauseFidget(P, StateT); ApplyWalk(P, gait, walkAmp, 13, 11, 20, -3f); }
                    break;
                case PetState.WaitHome:
                    WaitPose(P); ApplyWalk(P, gait, walkAmp, 13, 11, 20, -3f);
                    break;
                case PetState.Climb:
                    L.FaceRight = climbDir > 0; IdleBase(P, t, false); ApplyWalk(P, gait, walkAmp, 13, 11, 20, -3f);
                    break;
                case PetState.Falling: case PetState.PilotRise:
                    // 날개를 퍼덕이며 천천히 내려온다: 회전축은 머리 쪽.
                    L.FaceRight = false; L.DecorPhase = (float)StateT;
                    FallingPose(P);
                    L.Angle = (float)(3 * Math.Sin(StateT * 2.4)); L.Px = 0; L.Py = -h * .8f;
                    break;
                case PetState.Squish:
                    SquishPose(P, ref L);
                    break;
                case PetState.Drag:
                    DragPose(P);
                    L.Angle = (float)angle; L.Px = (float)DragPx; L.Py = (float)DragPy; L.FaceRight = false;
                    break;
                case PetState.Thrown:
                    ThrownPose(P);
                    L.FaceRight = throwVx > 0; L.Px = 0; L.Py = -h * .5f;
                    L.Angle = (float)(Math.Max(-32, Math.Min(32, throwVx / (900 * S) * 30)) + Math.Sin(StateT * 13) * 6);
                    break;
                case PetState.Sleep:
                    SleepPose(P, animT); L.ZPhase = (int)(animT * 20) % 100000; L.ZTime = (float)animT; L.Decor |= Decor.Sleepy;
                    break;
                case PetState.Waking:
                    if (StateT < .8) { double q = Math.Sin(Math.PI * StateT / .8); StretchPose(P, q); }
                    else IdleBase(P, t, false);
                    break;
                case PetState.Cheer:
                    CheerPose(P, now);
                    if (now < cheerHopUntil) L.HopY = (float)(-Math.Sin(Math.PI * (StateT % .42 / .42)) * 11 * S);
                    L.FaceRight = false;
                    break;
                case PetState.Resting:
                    RestLook(ref L, now);
                    break;
                case PetState.Eating:
                    EatPose(P); L.FaceRight = false;
                    break;
                case PetState.IdleCry:
                {
                    bool cry = FriendData.Current.Hungry || previewIdleCry;
                    L.FaceRight = false;
                    if (cry) HungryCryPose(P, StateT); else SitIdlePose(P, t);
                    break;
                }
                case PetState.TouchCry:
                    // 달달 떨며 운다: 처음에 움찔 후 흐느낌.
                    TouchCryPose(P); L.FaceRight = false;
                    lookJitterX = Math.Sin(StateT * 52) * .6 * S; L.HopY = (float)(Math.Sin(StateT * 40) * .4 * S);
                    break;
                case PetState.Hop:
                {
                    double q = StateT / extraDuration;
                    HopPose(P);
                    if (q >= .16 && q < .84) L.HopY = (float)(-Math.Sin((q - .16) / .68 * Math.PI) * 22 * S);
                    break;
                }
                case PetState.Sliding:
                    DashPose(P); L.HopY = (float)(Math.Sin(animT * 20) * .5 * S);
                    L.Decor |= Decor.Speed; L.DecorPhase = (float)animT;
                    break;
                case PetState.Wall: case PetState.WindowClimb:
                {
                    // 발을 벽에 대고 몸을 옆으로 눕혀 걷는다(머리는 벽 반대쪽). 오를 땐 위, 내릴 땐 아래를 보며 날개를 번갈아 뻗는다.
                    int wallDir = State == PetState.Wall ? wallSide : -approachSide;
                    bool down = State == PetState.Wall && wallDescending;
                    ClimbBody(P, down);
                    L.FaceRight = down ? wallDir < 0 : wallDir > 0;
                    L.Angle = (float)(-wallDir * (down ? WallDescendDeg : WallAscendDeg) + 3 * Math.Sin(ClimbPhase));
                    break;
                }
                case PetState.Ceiling:
                    // 천장에 발을 붙이고 거꾸로 걷는다: 뒤뚱의 축은 천장에 닿은 발끝.
                    ClimbBody(P, false);
                    L.Upside = true; L.FaceRight = Dir < 0;
                    L.Px = 0; L.Py = -Art.H; L.Angle = (float)(3 * Math.Sin(ClimbPhase));
                    break;
                case PetState.Dizzy:
                    DizzyPose(P); L.FaceRight = false;
                    L.Decor |= Decor.Stars; L.DecorPhase = (float)StateT;
                    break;
                case PetState.Chat:
                    ChatPose(P, ref L, now);
                    break;
                case PetState.SecretDance:
                {
                    double phase = now - danceStarted;
                    L.FaceRight = (int)(phase / .6) % 2 == 0;
                    L.HopY = (float)(-Math.Abs(Math.Sin(phase * Math.PI * 2.5)) * 12 * S);
                    DancePose(P, phase);
                    L.Decor |= Decor.Notes; L.DecorPhase = (float)phase;
                    break;
                }
            }
            L.Bubble = PersistentBubble(hourlyBubble, Bubble);
            CompanionLook(ref L, now);
            if (Art.Id == 0)
            {
                // 소품·글자·하트가 몸 상자 밖으로 나가므로 그림 상자를 넓힌다(응용동작 그림 p27~36)
                Pose q = L.Pose;
                if (q.Prop != PropKind.None || q.Cape || q.Chair || q.Helmet || q.Hat || !string.IsNullOrEmpty(q.Sfx) || q.Hearts >= 0 || q.Stars >= 0 || q.Marks >= 0) L.Decor |= Decor.Prop;
            }
            L.Pose.Outfit = L.Work = WearsOutfit;
            if (Art.Id == 0)
            {
                // 근무복 종류와 아이템(가이드북 p18·p20). 설정을 끄고 동작만 보는 중이면 기본 조끼를 입는다.
                var po = PlayOptions.Current; Pose q = L.Pose;
                q.OutfitKind = po.Outfit ? (int)po.OutfitStyle : 0;
                q.Bag = po.AccBag || ShowsRoutineBag; q.Visor = po.AccVisor && !q.Hat; q.Sunglasses = po.AccSunglasses && !q.Shades;
                if (q.Outfit && q.OutfitKind == (int)OutfitStyle.Safety) { q.Helmet = true; q.GlassDrop = Math.Max(q.GlassDrop, 1f); q.Visor = false; q.Hat = false; }
            }
            if (L.Pose.Outfit) L.Pose.CardSwing += F(-L.Pose.Lean * .8 + Math.Sin(animT * 2.4) * 1.6);   // 명찰은 몸이 기울면 반대로 흔들린다
            L.BubbleReveal = -1;
            if (chatPresence > .005)
            {
                if (Phase != ChatPhase.None && string.IsNullOrEmpty(hourlyBubble) && Bubble == chatText && chatText.Length > 0)
                {
                    L.BubbleReveal = ChatRevealCount; L.Ai = true;
                    if (L.BubbleReveal == 0) L.Bubble = null;
                }
            }
            TalkOverlay(L.Pose, L.Bubble, State);
            return L;
        }

        /// <summary>"거짓말을 못 하는 입": 말풍선이 떠 있는 동안 부리가 말하듯 달싹인다.</summary>
        private void TalkOverlay(Pose P, string bubble, PetState state)
        {
            if (string.IsNullOrEmpty(bubble) || P.Eyes == EyeStyle.Closed || P.Eyes == EyeStyle.Spiral || P.Beak > .2f) return;
            if (state == PetState.Sleep || state == PetState.Dizzy || state == PetState.Drag || state == PetState.Thrown) return;
            double gate = Math.Sin(animT * 2.3) > -.45 ? 1 : 0;       // 말 사이사이 쉬는 틈
            P.Beak = Math.Max(P.Beak, F(gate * (.12 + .4 * Math.Abs(Math.Sin(animT * 7.5)))));
        }

        /// <summary>앉아 쉬는 일곱 가지 자세: 앉기 · 잠자기 · 멍때리기 · 기지개 · 눕기 · 곡괭이질 · 검색.</summary>
        private void RestLook(ref Look L, double now)
        {
            Pose P = L.Pose; double t = StateT;
            L.FaceRight = false;
            switch (restPose)
            {
                case RestPose.Sleep:
                    SleepPose(P, t); L.ZPhase = (int)(t * 20) % 100000; L.ZTime = (float)t; L.Decor |= Decor.Sleepy;
                    break;
                case RestPose.Daydream:
                    // 멍...(부기는 가이드북 p32 퍼질러 앉기, 부캉이는 턱 괴고 위 쳐다보기)
                    DaydreamPose(P, t);
                    if (Art.Id == 1) { L.Decor |= Decor.Dots; L.DecorPhase = (float)t; }
                    break;
                case RestPose.Skit:
                    // 가이드북 응용동작(p27~36)
                    SkitPose(P, ref L, skit, t, extraDuration);
                    break;
                case RestPose.Doze:
                    // 서서 꾸벅꾸벅(하루 일과: 점심 먹고 졸린 오후 · 새벽)
                    DozePose(P, t);
                    break;
                case RestPose.PackUp:
                    // 퇴근 가방 메기(하루 일과: 퇴근 30분 전) — 크로스백은 가이드북 p20 아이템
                    PackUpPose(P, ref L, t);
                    break;
                case RestPose.Selfie:
                    SelfiePose(P, t); L.Decor |= Decor.Tool;
                    break;
                case RestPose.Cool:
                    CoolPose(P, t);
                    break;
                case RestPose.Stretch:
                {
                    // 기지개: 날개를 쭉 올려 하품하며 몸을 젖혔다가 한 번 털고 내려온다.
                    double u = extraDuration <= 0 ? 1 : t / extraDuration, q;
                    if (u < .05) q = 0;
                    else if (u < .35) q = Ease((u - .05) / .3);
                    else if (u < .65) q = 1;
                    else if (u < .9) q = 1 - Ease((u - .65) / .25);
                    else q = 0;
                    StretchPose(P, q);
                    if (u >= .9) { double sh = Math.Sin((u - .9) * 150) * (1 - (u - .9) / .1); P.Lean += F(sh * 3); P.HeadTilt += F(sh * 5); P.Tuft += F(sh * 14); }
                    break;
                }
                case RestPose.Lie:
                {
                    // 옆으로 눕기: 천천히 90도 가까이 눕고, 쉬다가 다시 일어난다(머리는 오른쪽, 발은 왼쪽).
                    double inK = Ease(t / .9), outK = Ease((extraDuration - t) / .8), k = Math.Min(inK, outK);
                    LiePose(P, t);
                    if (k > .6) { L.Decor |= Decor.Sleepy; L.ZPhase = (int)(t * 20) % 100000; L.ZTime = (float)t; }
                    L.Px = 0; L.Py = 0; L.Angle = F(84 * k);
                    L.HopY = -(float)(Art.H * .21 * k);
                    P.Eyes = k < .5 ? EyeStyle.Dot : EyeStyle.Closed; P.OpenL = P.OpenR = k < .5 ? BlinkOpen(animT) : 0;
                    P.Turn = F(-.45 * k);
                    break;
                }
                case RestPose.Mine:
                    // 곡괭이질: 날개로 곡괭이를 번쩍 들었다가 쾅! 돌가루가 튄다.
                    MinePose(P, t); L.Decor |= Decor.Tool;
                    break;
                case RestPose.Search:
                    // 빨간 스마트 안경을 내려쓰고 궁금한 것을 바로 검색한다.
                    SearchPose(P, t);
                    break;
                case RestPose.WeakClutch:
                    WeakClutchPose(P, t);
                    break;
                case RestPose.WeakSob:
                    WeakSobPose(P, t);
                    break;
                case RestPose.WeakCollapse:
                {
                    double inK = Ease(t / 1.1), outK = Ease((extraDuration - t) / 1.0), k = Math.Min(inK, outK);
                    WeakCollapsePose(P, t);
                    L.Px = 0; L.Py = 0; L.Angle = F(80 * k);
                    L.HopY = -(float)(Art.H * .20 * k);
                    P.Turn = F(-.45 * k);
                    if (k < .45) { P.Eyes = EyeStyle.Half; P.OpenL = P.OpenR = 1; }
                    break;
                }
                case RestPose.WeakGaze:
                    WeakGazePose(P, t);
                    L.Decor |= Decor.Dots; L.DecorPhase = (float)(t * .6);
                    break;
                case RestPose.Guide:
                    // 안내하기(근무복 그림 9): 웃는 눈으로 한쪽 날개를 쭉 뻗고 짠! 반짝임.
                    GuidePose(P, t);
                    break;
                case RestPose.Bow:
                    // 배꼽인사(근무복 그림 10): 날개를 배 앞에 모으고 눈을 감은 채 공손히 숙인다.
                    BowPose(P, t);
                    break;
                case RestPose.IdCard:
                    // 부산 최고! 두 엄지를 번쩍.
                    IdCardPose(P, t);
                    break;
                case RestPose.Flag:
                {
                    // 파도 깃발 흔들기: 부산 파랑 깃발을 높이 들고 폴짝폴짝.
                    FlagPose(P, t); L.Decor |= Decor.Tool;
                    double fe = Window(t, .2, extraDuration - .4, .5);
                    L.HopY = -(float)(Math.Abs(Math.Sin(t * 5.2)) * 6 * S * fe);
                    break;
                }
                default:
                    SitIdlePose(P, animT);
                    break;
            }
        }

        private void SadOverlay(Pose P, double t)
        {
            double sob = Math.Sin(t * 9);
            P.Brow = -.85f; P.Beak = F(.12 + .08 * Math.Abs(sob)); P.Tears = F(t); P.Eyes = EyeStyle.Wide; P.PupilR = .7f; P.EyeScale = 1f;
            P.HeadTilt = F(P.HeadTilt - 3); P.Tuft = F(Math.Min(P.Tuft, 0) + 8); P.TailWag *= .4f;
            P.HeadY += F(2 + Math.Abs(sob)); P.Gx = 0; P.Gy = Math.Max(P.Gy, .3f); P.Look *= .6f;
        }

        private void WeakSadOverlay(Pose P, double t)
        {
            double sob = Math.Sin(t * 5);
            P.Brow = -.85f; P.Tears = F(t);
            P.Beak = Math.Max(P.Beak, F(.07 + .05 * Math.Abs(sob)));
            P.BeakShake = F(Math.Sin(t * 24) * .4);
        }

        private void CompanionLook(ref Look look, double now)
        {
            if (PlayOptions.Current.ShowAffinity)
            {
                look.AffinityLabel = FriendData.Current.Affinity.ToString("N0");
                look.AffinityOnLeft = X + Art.W * .5 + (22 + look.AffinityLabel.Length * 8) * S > Area.Right;
            }
            bool hungry = FriendData.Current.Hungry;
            if (hungry && IsCompanionFloorPose)
            {
                if (State == PetState.Squish) look.Pose.Tears = F(animT);
                else if (State == PetState.Resting && IsWeakRestPose(restPose))
                {
                    if (restPose != RestPose.WeakSob) look.Pose.Tears = F(animT);
                    lookJitterX = Math.Sin(animT * 14) * .25 * S;
                }
                else if (IsWeakHungry && (State == PetState.Walk || State == PetState.Pause))
                {
                    WeakSadOverlay(look.Pose, animT);
                    lookJitterX = Math.Sin(animT * 16) * .28 * S;
                }
                else if (State == PetState.Walk || State == PetState.Pause)
                {
                    SadOverlay(look.Pose, animT);
                    lookJitterX = Math.Sin(animT * 21) * .45 * S;
                }
                else
                {
                    look.Pose = new Pose(); HungryCryPose(look.Pose, animT); look.FaceRight = false;
                    look.Angle = 0; look.Sx = look.Sy = 1; look.HopY = 0;
                    lookJitterX = Math.Sin(animT * 21) * .45 * S;
                }
            }
            if (hungry && (IsCompanionFloorPose || State == PetState.TouchCry) && string.IsNullOrEmpty(look.Bubble) && now >= flowerUntil)
            {
                look.Bubble = IsStarving ? Loc.T("꼬르륵... 한 발짝도 못 움직이겠어...")
                    : IsWeakHungry ? Loc.T("너무 배고파... 걸을 힘도 없어 ㅠㅠ")
                    : Loc.T("배고파! 간식줘 ㅠㅠ");
            }
            if (now < flowerUntil && IsCompanionFloorPose && !previewIdleCry)
            {
                look.Pose = new Pose(); FlowerPose(look.Pose, now);
                look.FaceRight = false; look.Decor |= Decor.Flower; look.DecorPhase = (float)(now - flowerStarted);
                look.Angle = 0; look.Sx = look.Sy = 1; look.HopY = 0; lookJitterX = 0;
            }
        }

        internal static string PersistentBubble(string hourly, string ordinary)
        {
            if (string.IsNullOrEmpty(hourly)) return ordinary;
            if (string.IsNullOrEmpty(ordinary) || hourly == ordinary || hourly.IndexOf(ordinary, StringComparison.Ordinal) >= 0) return hourly;
            return hourly + "\n" + ordinary;
        }

        // ───────────────────────── 그리기 ─────────────────────────
        private static Font bubbleFont, aiBubbleFont, affinityFont;
        private static float fontScale, fontDpiScale;
        private static void EnsureFonts()
        {
            float s = CharacterArt.Scale, d = CharacterArt.DpiScale;
            if (bubbleFont != null && aiBubbleFont != null && fontScale == s && fontDpiScale == d) return;
            fontScale = s; fontDpiScale = d;
            float bubblePx = 13f * d;
            try { bubbleFont = new Font("Malgun Gothic", bubblePx, FontStyle.Bold, GraphicsUnit.Pixel); }
            catch { bubbleFont = new Font(FontFamily.GenericSansSerif, bubblePx, FontStyle.Bold, GraphicsUnit.Pixel); }
            float aiPx = 16f * d;
            try { aiBubbleFont = new Font("Malgun Gothic", aiPx, FontStyle.Bold, GraphicsUnit.Pixel); }
            catch { aiBubbleFont = new Font(FontFamily.GenericSansSerif, aiPx, FontStyle.Bold, GraphicsUnit.Pixel); }
            try { affinityFont = new Font("Segoe UI", 10f * s, FontStyle.Bold, GraphicsUnit.Pixel); }
            catch { affinityFont = new Font(FontFamily.GenericSansSerif, 10f * s, FontStyle.Bold, GraphicsUnit.Pixel); }
        }
        private static Font BubbleFontFor(Look L) { return L.BubbleFont ?? (L.Ai ? aiBubbleFont : bubbleFont); }
        private static float BubbleScaleFor(Look L, float scale) { return L.BubbleFont != null ? scale : CharacterArt.DpiScale; }
        private static int BubbleWidthFor(Look L, float scale)
        {
            if (L.BubbleWidth > 0) return (int)L.BubbleWidth;
            float bScale = BubbleScaleFor(L, scale);
            return (int)((L.Ai ? 245 : 195) * bScale);
        }
        private static FontFamily zFamily;
        private static FontFamily ZFamily
        {
            get
            {
                if (zFamily == null) { try { zFamily = new FontFamily("Segoe UI"); } catch { zFamily = FontFamily.GenericSansSerif; } }
                return zFamily;
            }
        }

        private static GraphicsPath RoundRect(RectangleF r, float rad)
        {
            var p = new GraphicsPath(); float d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
            p.AddArc(r.Left, r.Top, d, d, 180, 90); p.AddArc(r.Right - d, r.Top, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure(); return p;
        }

        /// <summary>장식이 몸 상자 바깥으로 얼마나 나가는지 (스프라이트 좌표, 바닥 가운데 원점).</summary>
        private static RectangleF DecorExtent(Look L, float w, float h, float s)
        {
            float l = 0, t = 0, r = 0, b = 0;
            if ((L.Decor & Decor.Dots) != 0) { r = Math.Max(r, w * .6f); t = Math.Min(t, -h - 14 * s); }
            if ((L.Decor & Decor.Stars) != 0) { l = Math.Min(l, -w * .45f); r = Math.Max(r, w * .45f); t = Math.Min(t, -h - 14 * s); }
            if ((L.Decor & Decor.Flower) != 0) { l = Math.Min(l, -w * .3f); r = Math.Max(r, w * .3f); t = Math.Min(t, -h * .6f); }
            if ((L.Decor & Decor.Tool) != 0) { l = Math.Min(l, -w * .8f); r = Math.Max(r, w * .95f); t = Math.Min(t, -h * 1.18f); }
            if ((L.Decor & Decor.Prop) != 0) { l = Math.Min(l, -w * 1.35f); r = Math.Max(r, w * 1.75f); t = Math.Min(t, -h * 1.3f); }
            if ((L.Decor & Decor.Notes) != 0) { l = Math.Min(l, -w * .47f - 20 * s); r = Math.Max(r, w * .47f + 24 * s); t = Math.Min(t, -h * 1.0f - 18 * s); }
            if ((L.Decor & Decor.Speed) != 0) { l = Math.Min(l, -w * .5f - 24 * s); r = Math.Max(r, w * .5f + 24 * s); }
            return new RectangleF(l, t, r - l, b - t);
        }

        public static Bitmap Render(Look L, out PointF origin)
        {
            EnsureFonts();
            CharacterArt art = L.Art;
            float scale = art.Unit;
            float w = art.W, h = art.H;
            var matrix = new Matrix();
            if (L.Angle != 0) { matrix.Translate(L.Px, L.Py); matrix.Rotate(L.Angle); matrix.Translate(-L.Px, -L.Py); }
            matrix.Scale(L.Sx, L.Sy);
            // 팔을 벌리거나 꼬리가 흔들려도 잘리지 않도록 몸 상자보다 넉넉하게 잡는다.
            // 안전모는 키 상자(머리카락 끝)보다 위로 솟는다(꼭지가 기준 그림 약 31칸 위) — 위쪽 여유를 그만큼 더 잡아 잘리지 않게 한다.
            float helmetUp = L.Pose.Helmet ? 34 * art.K : 0;
            float padX = w * .42f, padTop = 3 * scale + helmetUp, padBottom = 3 * scale;
            var corners = new[] { new PointF(-w / 2 - padX, -h - padTop), new PointF(w / 2 + padX, -h - padTop), new PointF(w / 2 + padX, padBottom), new PointF(-w / 2 - padX, padBottom) };
            matrix.TransformPoints(corners);
            float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
            foreach (PointF p in corners) { minX = Math.Min(minX, p.X); minY = Math.Min(minY, p.Y); maxX = Math.Max(maxX, p.X); maxY = Math.Max(maxY, p.Y); }
            // 말풍선·Z 는 몸의 맨 위(귀 끝)를 기준으로 얹는다
            var tops = new[] { new PointF(0, -h), new PointF(-w / 2, -h), new PointF(w / 2, -h) };
            matrix.TransformPoints(tops);
            float spriteTop = Math.Min(tops[0].Y, Math.Min(tops[1].Y, tops[2].Y)) - helmetUp;   // 말풍선·Z 가 안전모를 가리지 않게 모자 위에 얹는다

            RectangleF ext = DecorExtent(L, w, h, scale);
            if (!ext.IsEmpty)
            {
                var ep = new[] { new PointF(ext.Left, ext.Top), new PointF(ext.Right, ext.Top) };
                matrix.TransformPoints(ep);
                foreach (PointF p in ep) { minX = Math.Min(minX, p.X); maxX = Math.Max(maxX, p.X); minY = Math.Min(minY, p.Y); }
                spriteTop = Math.Min(spriteTop, minY);
            }

            SizeF textSize = SizeF.Empty; RectangleF bubble = RectangleF.Empty;
            float tail = 7 * scale;
            if (!string.IsNullOrEmpty(L.Bubble))
            {
                using (var tmp = new Bitmap(1, 1))
                using (var g = Graphics.FromImage(tmp))
                {
                    g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    textSize = g.MeasureString(L.Bubble, BubbleFontFor(L), BubbleWidthFor(L, scale), StringFormat.GenericTypographic);
                }
                float bScale = BubbleScaleFor(L, scale);
                float pad = 7 * bScale;
                float bw = (float)Math.Ceiling(textSize.Width + pad * 2 + 2 * bScale), bh = (float)Math.Ceiling(textSize.Height + pad * 1.4f + 2 * bScale);
                bubble = new RectangleF(-bw / 2, spriteTop - 3 * scale - tail - bh, bw, bh);
                minX = Math.Min(minX, bubble.Left); maxX = Math.Max(maxX, bubble.Right); minY = Math.Min(minY, bubble.Top - (L.Ai ? 6 * bScale : 0));
                if (L.CloseMark) { maxX = Math.Max(maxX, bubble.Right + CloseRadius * scale); minY = Math.Min(minY, bubble.Top - CloseRadius * scale); }
            }
            if (L.Neon.A != 0)
            {
                // 네온 빛이 번질 여백
                float glow = NeonGlow.Margin * scale;
                minX -= glow; maxX += glow; minY -= glow; maxY += glow;
            }
            if (L.ZPhase >= 0) { minY = Math.Min(minY, spriteTop - 44 * scale); maxX = Math.Max(maxX, w / 2 + 22 * scale); minX = Math.Min(minX, -w / 2 - 22 * scale); }
            RectangleF badge = AffinityBadgeBounds(L, w, h, scale);
            if (!badge.IsEmpty) { minX = Math.Min(minX, badge.Left); maxX = Math.Max(maxX, badge.Right); minY = Math.Min(minY, badge.Top); maxY = Math.Max(maxY, badge.Bottom); }

            const int margin = 3;
            int bwid = (int)Math.Ceiling(maxX - minX) + margin * 2, bhei = (int)Math.Ceiling(maxY - minY) + margin * 2;
            origin = new PointF(-minX + margin, -minY + margin);
            var result = new Bitmap(Math.Max(1, bwid), Math.Max(1, bhei), PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(result))
            {
                g.Clear(Color.Transparent);
                CharacterArt.Quality(g);
                var full = new Matrix(); full.Translate(origin.X, origin.Y); full.Multiply(matrix);
                Action<Graphics> paintBody = bg =>
                {
                    bg.Transform = full;
                    if (L.Upside) { bg.TranslateTransform(0, -h / 2); bg.RotateTransform(180); bg.TranslateTransform(0, h / 2); }
                    if (art.Id == 1) BukangyeeRig.Draw(bg, L.Pose, art.K, L.FaceRight);
                    else Rig.Draw(bg, L.Pose, art.K, L.FaceRight);

                    // 몸에 붙어 따라 움직이는 장식
                    bg.Transform = full;
                    DrawDecor(bg, L, art, w, h, scale);
                };
                if (L.Neon.A != 0)
                {
                    // 몸을 따로 그려 그 실루엣을 따라 네온 빛을 깔고, 그 위에 몸을 얹는다.
                    using (var body = new Bitmap(result.Width, result.Height, PixelFormat.Format32bppArgb))
                    {
                        using (var bg = Graphics.FromImage(body)) { bg.Clear(Color.Transparent); CharacterArt.Quality(bg); paintBody(bg); }
                        using (Bitmap lit = NeonGlow.Compose(body, L.Neon, L.NeonPulse, scale))
                        {
                            g.CompositingMode = CompositingMode.SourceCopy; g.InterpolationMode = InterpolationMode.NearestNeighbor; g.PixelOffsetMode = PixelOffsetMode.Half;
                            g.DrawImage(lit, 0, 0, lit.Width, lit.Height);
                            g.CompositingMode = CompositingMode.SourceOver; CharacterArt.Quality(g);
                        }
                    }
                }
                else paintBody(g);
                g.ResetTransform(); g.TranslateTransform(origin.X, origin.Y);
                DrawAffinityBadge(g, L, badge, scale);
                if (L.ZPhase >= 0) DrawZ(g, L, w, h, scale);
                if (!bubble.IsEmpty) DrawBubble(g, L, bubble, textSize, tail, scale);
            }
            return result;
        }

        private static void DrawBubble(Graphics g, Look L, RectangleF r, SizeF textSize, float tail, float scale)
        {
            float bScale = BubbleScaleFor(L, scale);
            using (GraphicsPath path = RoundRect(r, 8 * bScale))
            {
                var tri = new[] { new PointF(-5 * scale, r.Bottom - 1), new PointF(1 * scale, r.Bottom + tail), new PointF(6 * scale, r.Bottom - 1) };
                using (var pen = new Pen(L.Work ? Color.FromArgb(255, 54, 96, 190) : Color.FromArgb(255, 30, 30, 30), 2 * bScale) { LineJoin = LineJoin.Round })
                using (var fill = new SolidBrush(Color.White))
                {
                    g.FillPath(fill, path); g.DrawPath(pen, path);
                    g.FillPolygon(fill, tri); g.DrawLine(pen, tri[0], tri[1]); g.DrawLine(pen, tri[1], tri[2]);
                    using (var cover = new Pen(Color.White, 2.2f * bScale))
                        g.DrawLine(cover, tri[0].X + 2.2f * scale, r.Bottom - .5f * bScale, tri[2].X - 2.2f * scale, r.Bottom - .5f * bScale);
                }
            }
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            using (var text = new SolidBrush(Color.FromArgb(255, 40, 40, 40)))
            using (var fmt = new StringFormat(StringFormat.GenericTypographic) { Alignment = StringAlignment.Center })
            {
                var box = new RectangleF(r.Left + (r.Width - textSize.Width) / 2, r.Top + (r.Height - textSize.Height) / 2, textSize.Width + 2, textSize.Height + 2);
                var saved = g.Save();
                Font bubbleF = BubbleFontFor(L);
                // AI 가 하는 말은 전체 글을 기준으로 자리를 잡고, 찍힌 글자까지만 보여 준다(말풍선 크기가 흔들리지 않게)
                if (L.BubbleReveal >= 0 && L.BubbleReveal < L.Bubble.Length)
                {
                    fmt.SetMeasurableCharacterRanges(new[] { new CharacterRange(0, Math.Max(1, L.BubbleReveal)) });
                    using (Region shown = g.MeasureCharacterRanges(L.Bubble, bubbleF, box, fmt)[0]) g.SetClip(shown, CombineMode.Replace);
                }
                g.DrawString(L.Bubble, bubbleF, text, box, fmt);
                g.Restore(saved);
            }
            if (L.CloseMark) DrawCloseMark(g, r, scale);
            if (L.Ai) DrawAiMark(g, r, bScale);
        }

        private const float CloseRadius = 11f;

        /// <summary>말풍선 오른쪽 위 모서리의 닫기(×) 단추 모양 — 눌러서 닫는다는 표시.</summary>
        private static void DrawCloseMark(Graphics g, RectangleF r, float scale)
        {
            float rad = CloseRadius * scale, cx = r.Right - 2 * scale, cy = r.Top + 2 * scale, a = rad * .36f;
            using (var fill = new SolidBrush(Color.FromArgb(255, 40, 40, 40)))
            using (var cross = new Pen(Color.White, 2.2f * scale) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                g.FillEllipse(fill, cx - rad, cy - rad, rad * 2, rad * 2);
                g.DrawLine(cross, cx - a, cy - a, cx + a, cy + a); g.DrawLine(cross, cx - a, cy + a, cx + a, cy - a);
            }
        }

        /// <summary>AI 가 한 말임을 밝히는 작은 표시(말풍선 왼쪽 위 모서리).</summary>
        private static void DrawAiMark(Graphics g, RectangleF r, float s)
        {
            var tag = new RectangleF(r.Left + 7 * s, r.Top - 5.5f * s, 17 * s, 10 * s);
            using (var path = RoundRect(tag, 5 * s))
            {
                using (var fill = new LinearGradientBrush(new PointF(tag.Left, tag.Top), new PointF(tag.Right, tag.Bottom), Color.FromArgb(70, 140, 255), Color.FromArgb(150, 90, 255))) g.FillPath(fill, path);
                using (var pen = new Pen(Color.FromArgb(30, 30, 30), 1.4f * s)) g.DrawPath(pen, path);
            }
            try
            {
                using (var f = new Font("Segoe UI", 7.2f * s, FontStyle.Bold, GraphicsUnit.Pixel))
                using (var fmt = new StringFormat(StringFormat.GenericTypographic) { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                { g.TextRenderingHint = TextRenderingHint.AntiAlias; g.DrawString("AI", f, Brushes.White, tag, fmt); }
            }
            catch { }
        }

        // 잠: Z 세 개가 시차를 두고(0 / 0.9 / 1.8초) 떠올라 흩어진다.
        private static void DrawZ(Graphics g, Look L, float w, float h, float s)
        {
            float dir = L.FaceRight ? 1 : -1, baseX = dir * w * .30f, baseY = -h * .76f;
            float[] size = { 8f, 11f, 14f }; float[] phase = { 0f, .9f, 1.8f };
            for (int i = 0; i < 3; i++)
            {
                float t = L.ZTime;
                if (t < phase[i]) continue;
                float cycle = (((t - phase[i]) % 2.7f) + 2.7f) % 2.7f, k = cycle / 2.7f;
                int alpha = (int)(255 * Math.Max(0f, Math.Min(1f, Math.Min(cycle * 3f, 1 - k) * (k < .85f ? 1f : (1 - k) / .15f))));
                if (alpha <= 0) continue;
                float sz = size[i] * s, x = baseX + dir * (3 + cycle * 4.5f) * s, y = baseY - cycle * 10.5f * s;
                using (var path = new GraphicsPath())
                {
                    path.AddString(i == 0 ? "z" : "Z", ZFamily, 1, sz, new PointF(x - sz * .3f, y - sz), StringFormat.GenericTypographic);
                    using (var pen = new Pen(Color.FromArgb(alpha, 255, 255, 255), 2.4f * s) { LineJoin = LineJoin.Round })
                    using (var brush = new SolidBrush(Color.FromArgb(alpha, 70, 100, 170))) { g.DrawPath(pen, path); g.FillPath(brush, path); }
                }
            }
        }

        // 멍때리기: 생각 점 세 개가 차례로 (작은 것부터) 떠올랐다 사라진다.
        private static void DrawDots(Graphics g, float w, float h, float s, float t)
        {
            float[] radius = { 1.7f, 2.4f, 3.4f }, phase = { 0f, .75f, 1.5f };
            PointF[] at = { new PointF(w * .26f, -h * .86f), new PointF(w * .36f, -h * .95f), new PointF(w * .5f, -h * 1.06f) };
            for (int i = 0; i < 3; i++)
            {
                if (t < phase[i]) continue;
                float cycle = (((t - phase[i]) % 3.6f) + 3.6f) % 3.6f;
                int alpha = (int)(255 * Math.Max(0, Math.Min(1, Math.Sin(cycle / 3.6f * Math.PI))));
                if (alpha <= 0) continue;
                float r = radius[i] * s;
                using (var fill = new SolidBrush(Color.FromArgb(alpha, 255, 255, 255)))
                using (var edge = new Pen(Color.FromArgb(alpha, 110, 104, 120), 1.3f * s)) { g.FillEllipse(fill, at[i].X - r, at[i].Y - r, r * 2, r * 2); g.DrawEllipse(edge, at[i].X - r, at[i].Y - r, r * 2, r * 2); }
            }
        }

        private static RectangleF AffinityBadgeBounds(Look L, float w, float h, float s)
        {
            if (string.IsNullOrEmpty(L.AffinityLabel)) return RectangleF.Empty;
            float bw;
            using (var img = new Bitmap(1, 1)) using (var g = Graphics.FromImage(img))
                bw = Math.Max(38 * s, g.MeasureString(L.AffinityLabel, affinityFont, PointF.Empty, StringFormat.GenericTypographic).Width + 22 * s);
            return new RectangleF(L.AffinityOnLeft ? -w * .5f - 3 * s - bw : w * .5f + 3 * s, -h * .57f - 9 * s, (float)Math.Ceiling(bw), 20 * s);
        }

        private static void DrawAffinityBadge(Graphics g, Look L, RectangleF b, float s)
        {
            if (b.IsEmpty) return;
            using (var path = RoundRect(b, 8 * s))
            using (var fill = new SolidBrush(Color.FromArgb(245, 255, 248, 246)))
            using (var border = new Pen(Color.FromArgb(225, 237, 196, 207), s)) { g.FillPath(fill, path); g.DrawPath(border, path); }
            using (var outline = new Pen(Color.FromArgb(218, 105, 139), s)) DrawHeart(g, b.Left + 8 * s, b.Top + 10 * s, 4 * s, outline);
            using (var text = new SolidBrush(Color.FromArgb(113, 73, 91)))
            using (var fmt = new StringFormat(StringFormat.GenericTypographic) { LineAlignment = StringAlignment.Center, Alignment = StringAlignment.Center })
            {
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.DrawString(L.AffinityLabel, affinityFont, text, new RectangleF(b.Left + 16 * s, b.Top, b.Width - 17 * s, b.Height), fmt);
            }
        }

        private static void DrawHeart(Graphics g, float x, float y, float size, Pen outline)
        {
            using (var path = new GraphicsPath()) using (var fill = new SolidBrush(Color.FromArgb(235, 126, 154)))
            {
                path.AddBezier(x, y + size * .7f, x - size * 1.25f, y - size * .1f, x - size * .5f, y - size, x, y - size * .32f);
                path.AddBezier(x, y - size * .32f, x + size * .5f, y - size, x + size * 1.25f, y - size * .1f, x, y + size * .7f);
                g.FillPath(fill, path); g.DrawPath(outline, path);
            }
        }

        private static void DrawDecor(Graphics g, Look L, CharacterArt art, float w, float h, float s)
        {
            if (L.Decor == Decor.None) return;
            float t = L.DecorPhase;
            using (var ink = new Pen(Color.FromArgb(43, 36, 42), 2.2f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            {
                if ((L.Decor & Decor.Speed) != 0)
                {
                    float side = L.FaceRight ? -1 : 1;   // 달리는 방향의 반대쪽(뒤)에 그린다
                    for (int k = 0; k < 4; k++)   // 바닥에서 피어오르는 먼지
                    {
                        float p = (float)((t * 3.2 + k * .25) % 1), px = side * (w * .42f + (2 + p * 14 + k * 2) * s), py = -1.5f * s - p * 5 * s;
                        using (var dust = new SolidBrush(Color.FromArgb((int)(150 * (1 - p)), 232, 224, 212)))
                            g.FillEllipse(dust, px - (1.8f + p * 2.4f) * s, py - (1.5f + p * 2f) * s, (3.6f + p * 4.8f) * s, (3f + p * 4f) * s);
                    }
                    using (var line = new Pen(Color.FromArgb(190, 120, 120, 135), 1.8f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                        for (int i = 0; i < 3; i++)
                        {
                            float y = -h * (.22f + i * .26f), off = (float)((t * 70 + i * 9) % 12) * s;
                            float x0 = side * (w * .5f + 3 * s + off);
                            g.DrawLine(line, x0, y, x0 + side * (8 + i * 3) * s, y);
                        }
                    // 참조 그림 5의 의성어 "쌩~"
                    try
                    {
                        using (var f = new Font("Malgun Gothic", 9.5f * s, FontStyle.Bold | FontStyle.Italic, GraphicsUnit.Pixel))
                        using (var tb = new SolidBrush(Color.FromArgb(220, 34, 30, 36)))
                            g.DrawString("쌩~", f, tb, side * (w * .55f + 10 * s) - (side > 0 ? 0 : 20 * s), -h * 1.02f + (float)Math.Sin(t * 30) * .8f * s);
                    }
                    catch { }
                }
                if ((L.Decor & Decor.Dots) != 0) DrawDots(g, w, h, s, t);
                if ((L.Decor & Decor.Stars) != 0)
                    using (var stars = new Pen(Color.FromArgb(222, 172, 71), 2 * s) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                        for (int i = 0; i < 3; i++)
                        {
                            double a = t * 3 + i * Math.PI * 2 / 3;
                            float x = (float)Math.Cos(a) * w * .35f, y = -h - 6 * s + (float)Math.Sin(a) * 6 * s;
                            g.DrawLine(stars, x - 3 * s, y, x + 3 * s, y); g.DrawLine(stars, x, y - 3 * s, x, y + 3 * s);
                        }
                if ((L.Decor & Decor.Flower) != 0) DrawBouquet(g, art, w, h, s, ink);
                if ((L.Decor & Decor.Notes) != 0)
                    using (var note = new SolidBrush(Color.FromArgb(176, 111, 160)))
                    using (var stem = new Pen(Color.FromArgb(176, 111, 160), 2 * s))
                        for (int side = -1; side <= 1; side += 2)
                        {
                            float x = side * (w * .47f + 8 * s), y = -h * .8f + (float)Math.Sin(t * 5 + side) * 4 * s;
                            g.FillEllipse(note, x - 3 * s, y, 6 * s, 4 * s);
                            g.DrawLine(stem, x + 2 * s, y + 2 * s, x + 2 * s, y - 10 * s); g.DrawLine(stem, x + 2 * s, y - 10 * s, x + 7 * s, y - 8 * s);
                        }
            }
        }

        /// <summary>두 손으로 안아 든 꽃다발(손은 Rig 가 배 앞에 모아 쥐고 있다).</summary>
        private static void DrawBouquet(Graphics g, CharacterArt art, float w, float h, float s, Pen ink)
        {
            float handY = ((art.Id == 1 ? 192 : 176) - Rig.RefFootY) * art.K, x = 0, y = handY - 20 * s;
            using (var stem = new Pen(Color.FromArgb(90, 141, 97), 2.4f * s))
                for (int j = -1; j <= 1; j++) g.DrawLine(stem, x - 3 * s, y + 25 * s, x + j * 9 * s, y - (j == 0 ? 7 : 0) * s);
            using (var wrap = new SolidBrush(Color.FromArgb(255, 224, 231)))
            {
                var pts = new[] { new PointF(x - 13 * s, y + 8 * s), new PointF(x + 10 * s, y + 8 * s), new PointF(x - 2 * s, y + 28 * s) };
                g.FillPolygon(wrap, pts); g.DrawPolygon(ink, pts);
            }
            using (var paw = new SolidBrush(Color.FromArgb(38, 36, 42)))
                for (int sd = -1; sd <= 1; sd += 2)
                { float px = x - 2 * s + sd * 7 * s; g.FillEllipse(paw, px - 4.5f * s, y + 18 * s, 9 * s, 7 * s); g.DrawEllipse(ink, px - 4.5f * s, y + 18 * s, 9 * s, 7 * s); }
            for (int j = -1; j <= 1; j++)
            {
                float fx = x + j * 9 * s, fy = y - (j == 0 ? 9 : 0) * s;
                for (int i = 0; i < 5; i++)
                {
                    double a = i * Math.PI * 2 / 5 - Math.PI / 2;
                    float px = fx + (float)Math.Cos(a) * 4 * s, py = fy + (float)Math.Sin(a) * 4 * s;
                    using (var petal = new SolidBrush(j == 0 ? Color.FromArgb(208, 183, 238) : Color.FromArgb(245, 164, 185)))
                    { g.FillEllipse(petal, px - 3.5f * s, py - 3.5f * s, 7 * s, 7 * s); g.DrawEllipse(ink, px - 3.5f * s, py - 3.5f * s, 7 * s, 7 * s); }
                }
                using (var center = new SolidBrush(Color.FromArgb(255, 218, 117))) { g.FillEllipse(center, fx - 3 * s, fy - 3 * s, 6 * s, 6 * s); g.DrawEllipse(ink, fx - 3 * s, fy - 3 * s, 6 * s, 6 * s); }
            }
        }
    }
}
