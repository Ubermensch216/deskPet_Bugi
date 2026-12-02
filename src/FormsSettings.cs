using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace Bugi
{
    internal static class FriendUI
    {
        internal static readonly Color Paper = Color.FromArgb(255, 252, 249), Ink = Color.FromArgb(68, 50, 50);
        // 설정창 색: 부산시 상징마크 파랑(LogoArt.Blue)을 바탕으로, 부기의 부리 노랑을 포인트로 쓴다.
        internal static readonly Color Blue = LogoArt.Blue, BlueDark = Color.FromArgb(20, 54, 122), Navy = Color.FromArgb(15, 36, 84), Sheet = Color.FromArgb(248, 250, 255), Gold = Color.FromArgb(255, 214, 10);
        internal static void Setup(Form f, Icon icon)
        {
            f.Font = new Font("Malgun Gothic", 9f); f.BackColor = Paper;
            f.StartPosition = FormStartPosition.CenterScreen; f.AutoScaleMode = AutoScaleMode.Dpi;
            f.MinimizeBox = false; f.MaximizeBox = false; f.FormBorderStyle = FormBorderStyle.FixedDialog;
            if (icon != null) f.Icon = icon;
        }
        internal static Button Button(string text, EventHandler click)
        { var b = new Button { Text = text, AutoSize = true, Padding = new Padding(6, 3, 6, 3), Margin = new Padding(4) }; b.Click += click; return b; }
        internal static Label Label(string text)
        { return new Label { Text = text, AutoSize = true, ForeColor = Ink, Margin = new Padding(4, 8, 4, 8) }; }
    }

    internal static class ControlExtensions
    {
        internal static T With<T>(this T control, Action<T> action) { action(control); return control; }
    }

    /// <summary>
    /// 통합 설정창. 흩어져 있던 설정(알림 / 움직임·반응 / 친구 기록·생활 / 화면)을 한 곳에 분류했다.
    ///   캐릭터 · 움직임 · 반응 · 생활 · 알림 · 화면·시스템
    /// 왼쪽에서 분류를 고르고, 저장 한 번으로 모든 분류가 함께 저장된다.
    /// </summary>
    /// <summary>
    /// 바탕화면 캐릭터 토글 카드. 클릭 시 바탕화면 소환/퇴장 토글 및 도감 선택.
    /// 화면에 나와 있으면 컬러, 없으면 흑백(비활성)으로 표시된다.
    /// </summary>
    internal sealed class HeroToggleCard : Control
    {
        internal readonly int CharId;
        private readonly string heroName;
        private readonly Bitmap colorBmp;
        private readonly Bitmap grayBmp;
        private bool hot, down;
        internal bool IsActive { get; private set; }
        internal int Count { get; private set; }
        internal bool IsSelected { get; private set; }

        internal event EventHandler ToggleClicked;

        internal HeroToggleCard(int charId, ToolTip tips)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable | ControlStyles.StandardClick, true);
            CharId = charId;
            heroName = CharacterArt.Infos[charId].Name;
            colorBmp = CharacterArt.IconBitmap(charId, 56);
            grayBmp = MakeGrayscale(colorBmp);
            Size = new Size(88, 88);
            Margin = new Padding(0, 0, 6, 0);
            Cursor = Cursors.Hand;
            TabStop = true;
            AccessibleName = Loc.TF("{0} 토글", heroName);
            AccessibleRole = AccessibleRole.PushButton;
            UpdateTip(tips);
        }

        private void UpdateTip(ToolTip tips)
        {
            if (tips != null)
            {
                tips.SetToolTip(this, heroName + (IsActive ? Loc.T(" (현재 켜짐)\n클릭하면 화면에서 보내요.") : Loc.T(" (현재 꺼짐)\n클릭하면 화면에 불러와요.")));
            }
        }

        internal void UpdateState(bool active, int count, bool selected, ToolTip tips = null)
        {
            if (IsActive != active || Count != count || IsSelected != selected)
            {
                IsActive = active;
                Count = count;
                IsSelected = selected;
                if (tips != null) UpdateTip(tips);
                Invalidate();
            }
        }

        private static Bitmap MakeGrayscale(Bitmap src)
        {
            var bmp = new Bitmap(src.Width, src.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                var cm = new System.Drawing.Imaging.ColorMatrix(new float[][]
                {
                    new float[] { 0.299f, 0.299f, 0.299f, 0, 0 },
                    new float[] { 0.587f, 0.587f, 0.587f, 0, 0 },
                    new float[] { 0.114f, 0.114f, 0.114f, 0, 0 },
                    new float[] { 0,      0,      0,      0.50f, 0 },
                    new float[] { 0,      0,      0,      0, 1 }
                });
                using (var ia = new System.Drawing.Imaging.ImageAttributes())
                {
                    ia.SetColorMatrix(cm);
                    g.DrawImage(src, new Rectangle(0, 0, src.Width, src.Height),
                        0, 0, src.Width, src.Height, GraphicsUnit.Pixel, ia);
                }
            }
            return bmp;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(Parent != null ? Parent.BackColor : Color.White);

            float s = DeviceDpi / 96f;
            var rect = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var path = ChoiceStrip.RoundRect(rect, (int)Math.Round(7 * s)))
            {
                Color bg;
                if (IsActive) bg = down ? Color.FromArgb(220, 234, 255) : hot ? Color.FromArgb(234, 243, 255) : Color.FromArgb(244, 248, 255);
                else bg = down ? Color.FromArgb(232, 235, 240) : hot ? Color.FromArgb(240, 243, 247) : Color.FromArgb(247, 248, 250);

                using (var br = new SolidBrush(bg)) g.FillPath(br, path);

                Color border;
                float borderW = 1f;
                if (IsActive)
                {
                    border = hot || Focused ? FriendUI.BlueDark : FriendUI.Blue;
                    borderW = 1.5f;
                }
                else
                {
                    border = hot || Focused ? Color.FromArgb(170, 185, 205) : Color.FromArgb(215, 222, 232);
                }
                using (var pen = new Pen(border, borderW)) g.DrawPath(pen, path);

                if (IsSelected)
                {
                    using (var selBar = new SolidBrush(FriendUI.Gold))
                        g.FillRectangle(selBar, (Width - 28) / 2f, 1f, 28f, 2.5f);
                }

                var avatar = IsActive ? colorBmp : grayBmp;
                int imgSize = (int)Math.Round(42 * s);
                int imgX = (Width - imgSize) / 2;
                int imgY = (int)Math.Round(7 * s);
                g.DrawImage(avatar, new Rectangle(imgX, imgY, imgSize, imgSize));

                using (var fName = new Font("Malgun Gothic", 9f, FontStyle.Bold))
                using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                {
                    Color textCol = IsActive ? FriendUI.Ink : Color.FromArgb(135, 140, 150);
                    using (var br = new SolidBrush(textCol))
                        g.DrawString(heroName, fName, br, new RectangleF(0, 51 * s, Width, 18 * s), sf);
                }

                using (var fStatus = new Font("Malgun Gothic", 7.5f, FontStyle.Regular))
                using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                {
                    string statusText = IsActive ? (Count > 1 ? string.Format(Loc.T("● {0}명 켜짐"), Count) : Loc.T("● 켜짐")) : Loc.T("○ 꺼짐");
                    Color statusCol = IsActive ? Color.FromArgb(18, 138, 56) : Color.FromArgb(160, 165, 175);
                    using (var br = new SolidBrush(statusCol))
                        g.DrawString(statusText, fStatus, br, new RectangleF(0, 68 * s, Width, 16 * s), sf);
                }
            }
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hot = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hot = down = false; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left) { Focus(); down = true; Invalidate(); }
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (down)
            {
                down = false;
                Invalidate();
                if (ClientRectangle.Contains(e.Location))
                {
                    ToggleClicked?.Invoke(this, EventArgs.Empty);
                }
            }
        }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter)
            {
                ToggleClicked?.Invoke(this, EventArgs.Empty);
                e.Handled = true;
            }
        }
        protected override bool IsInputKey(Keys keyData) { return (keyData & Keys.KeyCode) == Keys.Space || base.IsInputKey(keyData); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (colorBmp != null) colorBmp.Dispose();
                if (grayBmp != null) grayBmp.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    internal sealed class SettingsForm : Form
    {
        // 움직임 · 반응 · 생활은 "행동" 한 쪽으로 합쳤다.
        internal static string[] PageNames { get { return new[] { Loc.T("캐릭터"), Loc.T("행동"), Loc.T("알림"), Loc.T("화면 · 시스템"), Loc.T("메모"), Loc.T("AI 대화") }; } }
        internal static string[] PageHints { get { return new[] { Loc.T("친구 · 도감 · ★ 기술"), Loc.T("이동 · 반응 · 생활"), Loc.T("정각 · 점심 · 퇴근 · 초과근무"), Loc.T("크기 · 투명도 · 자동 시작"), Loc.T("라이브러리 · 기본값 · 단축키"), Loc.T("Ollama · EXAONE · 기억") }; } }
        private const int AlarmPage = 2, DisplayPage = 3, MemoPage = 4;
        private static int lastPage;

        private readonly App app;
        private readonly ListBox nav;
        private readonly Panel host;
        private readonly Panel[] pages = new Panel[6];
        private readonly Label status;
        private readonly System.Windows.Forms.Timer live;
        private readonly ToolTip tips = new ToolTip { AutoPopDelay = 12000 };

        // 캐릭터
        private readonly HeroToggleCard[] heroCards = new HeroToggleCard[CharacterArt.Count];
        private ComboBox dexChar, sigFreq, outfitStyle; private PictureBox dexPic; private Label dexTitle, dexTraits, rosterTitle, dexStatus; private FlatButton bPower;
        private readonly Label[] sigName = new Label[3]; private readonly Label[] sigDesc = new Label[3];
        private CheckBox cOutfit, cAccBag, cAccVisor, cAccShades;
        private Button bLess, bMore; private Label countLabel;   // 선택한 캐릭터의 마릿수 −/+
        // 행동 (움직임 · 반응 · 생활)
        private ToggleTile cWalls, cCeiling, cWindows, cFull, cIdle, cShortRest, cFocus, cWork, cPinned, cSecrets, cHungerCry, cAffinity, cRoutine, cRoutineTalk, cSchedule;
        private NumericUpDown nSpeed, nFall, nSlide, nDelay, nHunger;
        private ChoiceStrip clickMode, cursorMode;
        private RoundCard lifeCard; private Label lifeSummary, lifeDetail, satietyNum, secretCount; private MeterBar satietyBar; private FlatButton snackButton;
        private readonly SecretBadge[] secretBadge = new SecretBadge[3];
        private string lifeTip = "";
        // 알림
        private CheckBox cLunch, cLeave, cNap, cHourly, cPopup, cAlertPet, cGlow, cQuiet;
        private TextBox tLunch, tLunchMsg, tLeave, tLeaveMsg;
        private NumericUpDown nNap, nStart, nEnd;
        private ChoiceDrop glowTheme, glowWidth, glowStrength;
        // 내 알람 (시각 + 내용)
        private sealed class AlarmRow { internal FlowLayoutPanel Host; internal CheckBox On; internal DateTimePicker Time; internal TextBox Msg; internal CheckBox Repeat; internal UserAlarm Source; }
        private readonly List<AlarmRow> alarmRows = new List<AlarmRow>();
        private FlowLayoutPanel alarmList; private Panel alarmHost; private Button bAlarmAdd;
        // 알림 쪽 위의 탭: 정각 · 점심 · 퇴근 · 알람 / 초과근무 알림
        private SubTabs alarmTabs; private FlowLayoutPanel alarmFlow; private OvertimePanel overtimePanel;
        // 화면·시스템
        private NumericUpDown nOpacity, nPetSize; private CheckBox cStartup; private ComboBox cLang; private bool languageChanged;
        // 메모 (위쪽 탭: 메모 라이브러리 / 메모 설정)
        private SubTabs memoTabs; private FlowLayoutPanel memoFlow; private NoteLibraryView memoLibrary;
        private ChoiceStrip noteColor, noteSize; private Label noteInfo;
        // AI 대화
        private ChoiceStrip cMode; private HotkeyBox hkBox; private CheckBox cChat, cChatKey, cChatSound, cChatProactive, cChatMemory, cChatChips, cChatDiary, cChatScene, cChatSchedCloud; private TextBox tChatModel, tChatUrl, tExaKey; private ComboBox cProvider, cExaEffort; private FlowLayoutPanel rowExa; private Label noteExa; private string[] chatStash = new string[4]; private int providerShown; private NumericUpDown nProactive; private Label chatProbe;
        private FlatButton bChatSetup, bChatSetupCancel; private ProgressBar chatSetupBar; private ChatRequest setupHandle;

        public SettingsForm(App app, int page = -1)
        {
            this.app = app;
            FriendUI.Setup(this, app.TrayIconImage);
            Text = Loc.T("부기 · 설정"); ClientSize = new Size(760, 640); MinimumSize = new Size(700, 560);
            FormBorderStyle = FormBorderStyle.Sizable; MaximizeBox = false; ShowInTaskbar = true; BackColor = SystemColors.Control;

            // 아래 단추줄
            var bar = new Panel { Dock = DockStyle.Bottom, Height = 52, BackColor = Color.FromArgb(232, 239, 250) };
            var bSave = new Button { Text = Loc.T("저장"), Width = 92, Height = 32, Anchor = AnchorStyles.Right | AnchorStyles.Top };
            var bApply = new Button { Text = Loc.T("적용"), Width = 92, Height = 32, Anchor = AnchorStyles.Right | AnchorStyles.Top };
            var bCancel = new Button { Text = Loc.T("닫기"), Width = 92, Height = 32, Anchor = AnchorStyles.Right | AnchorStyles.Top };
            status = new Label { AutoSize = false, Left = 14, Top = 8, Width = 330, Height = 36, ForeColor = Color.DimGray, TextAlign = ContentAlignment.MiddleLeft, Anchor = AnchorStyles.Left | AnchorStyles.Top };
            bar.Controls.AddRange(new Control[] { status, bSave, bApply, bCancel });
            bar.Resize += delegate { bCancel.Left = bar.Width - 14 - bCancel.Width; bApply.Left = bCancel.Left - 8 - bApply.Width; bSave.Left = bApply.Left - 8 - bSave.Width; bSave.Top = bApply.Top = bCancel.Top = 10; status.Width = Math.Max(0, bSave.Left - 8 - status.Left); };
            Controls.Add(bar);
            bSave.Click += delegate { if (Apply()) Close(); };
            bApply.Click += delegate { if (Apply() && languageChanged) { int pg = lastPage; BeginInvoke((Action)delegate { Close(); app.OpenSettingsPage(pg); }); } };   // 언어가 바뀌면 설정창을 새 언어로 다시 연다
            bCancel.Click += delegate { Close(); };
            AcceptButton = bSave; CancelButton = bCancel;

            // 왼쪽 분류 목록
            nav = new ListBox { Dock = DockStyle.Left, Width = 176, DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = 54, BorderStyle = BorderStyle.None, IntegralHeight = false, BackColor = FriendUI.Navy, ForeColor = Color.White };
            nav.Items.AddRange(PageNames);
            nav.DrawItem += DrawNav;
            host = new Panel { Dock = DockStyle.Fill, BackColor = FriendUI.Sheet };
            Controls.Add(host); Controls.Add(nav);
            host.BringToFront();

            pages[0] = BuildCharacterPage(); pages[1] = BuildBehaviorPage(); pages[2] = BuildAlarmPage();
            pages[3] = BuildDisplayPage(); pages[4] = BuildMemoPage(); pages[5] = BuildChatPage();
            foreach (var pg in pages) { pg.Dock = DockStyle.Fill; pg.Visible = false; host.Controls.Add(pg); }
            nav.SelectedIndexChanged += delegate { ShowPage(nav.SelectedIndex); };
            nav.SelectedIndex = Math.Max(0, Math.Min(pages.Length - 1, page >= 0 ? page : lastPage));

            live = new System.Windows.Forms.Timer { Interval = 500 };
            live.Tick += delegate { RefreshLive(); };
            live.Start(); RefreshLive();
            FormClosed += delegate { live.Stop(); live.Dispose(); if (setupHandle != null) setupHandle.Abort(); };
        }

        internal void SelectPage(int i) { if (i >= 0 && i < pages.Length) nav.SelectedIndex = i; }
        internal void SelectAlarmTab(int i) { if (alarmTabs != null) alarmTabs.SelectedIndex = i; }
        internal void SelectMemoTab(int i) { if (memoTabs != null) memoTabs.SelectedIndex = i; }

        // ───────── 분류 목록 그리기 ─────────
        private void DrawNav(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0) return;
            bool sel = (e.State & DrawItemState.Selected) != 0;
            using (var bg = new SolidBrush(sel ? FriendUI.Blue : nav.BackColor)) e.Graphics.FillRectangle(bg, e.Bounds);
            if (sel) using (var bar = new SolidBrush(FriendUI.Gold)) e.Graphics.FillRectangle(bar, e.Bounds.Left, e.Bounds.Top, 5, e.Bounds.Height);
            using (var f1 = new Font("Malgun Gothic", 11f, FontStyle.Bold)) using (var f2 = new Font("Malgun Gothic", 7.8f))
            {
                string[] glyph = { "☺", "▶", "♪", "▣", "✎", "✦" };
                TextRenderer.DrawText(e.Graphics, glyph[e.Index] + "  " + PageNames[e.Index], f1, new Rectangle(e.Bounds.Left + 14, e.Bounds.Top + 7, e.Bounds.Width - 16, 22), Color.White, TextFormatFlags.Left | TextFormatFlags.NoPrefix);
                TextRenderer.DrawText(e.Graphics, PageHints[e.Index], f2, new Rectangle(e.Bounds.Left + 14, e.Bounds.Top + 29, e.Bounds.Width - 16, 20), sel ? Color.FromArgb(214, 228, 250) : Color.FromArgb(150, 176, 220), TextFormatFlags.Left | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            }
        }

        private void ShowPage(int i)
        {
            if (i < 0) return; lastPage = i;
            for (int k = 0; k < pages.Length; k++) pages[k].Visible = k == i;
            RefreshLive();
        }

        // ───────── 쪽 만들기 도구 ─────────
        private Panel NewPage(string title, string subtitle, out FlowLayoutPanel flow)
        {
            var page = new Panel { BackColor = FriendUI.Sheet };
            var head = new Panel { Dock = DockStyle.Top, Height = 62, BackColor = FriendUI.Sheet };
            head.Controls.Add(new Label { Text = title, AutoSize = true, Left = 20, Top = 10, Font = new Font("Malgun Gothic", 15f, FontStyle.Bold), ForeColor = FriendUI.BlueDark });
            head.Controls.Add(new Label { Text = subtitle, AutoSize = true, Left = 22, Top = 40, ForeColor = Color.DimGray });
            head.Paint += (s, e) => { using (var pen = new Pen(Color.FromArgb(190, 208, 238), 2)) e.Graphics.DrawLine(pen, 16, head.Height - 2, head.Width - 16, head.Height - 2); };
            flow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, Padding = new Padding(18, 6, 12, 12) };
            page.Controls.Add(flow); page.Controls.Add(head);
            head.SendToBack(); flow.BringToFront();
            return page;
        }

        private static GroupBox Group(FlowLayoutPanel parent, string title, int width = 500)
        {
            var g = new GroupBox { Text = title, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(10, 6, 10, 8), Margin = new Padding(2, 8, 2, 4), MinimumSize = new Size(width, 0), ForeColor = FriendUI.BlueDark };
            var inner = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Top, ForeColor = FriendUI.Ink };
            g.Controls.Add(inner); parent.Controls.Add(g);
            g.Tag = inner; return g;
        }
        private static FlowLayoutPanel In(GroupBox g) { return (FlowLayoutPanel)g.Tag; }

        private CheckBox Check(FlowLayoutPanel f, string text, bool value, string hint = null)
        {
            var c = new CheckBox { Text = text, Checked = value, AutoSize = true, Margin = new Padding(3, 3, 3, hint == null ? 3 : 0) };
            f.Controls.Add(c);
            if (hint != null) f.Controls.Add(new Label { Text = hint, AutoSize = true, ForeColor = Color.DimGray, Margin = new Padding(24, 0, 3, 5) });
            return c;
        }
        private static Label Note(FlowLayoutPanel f, string text, int maxW = 470)
        { var l = new Label { Text = text, AutoSize = true, ForeColor = Color.DimGray, Margin = new Padding(3, 3, 3, 3), MaximumSize = new Size(maxW, 0) }; f.Controls.Add(l); return l; }
        private static FlowLayoutPanel Row(FlowLayoutPanel f)
        { var r = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 1, 0, 1), FlowDirection = FlowDirection.LeftToRight }; f.Controls.Add(r); return r; }
        // 아이콘 글꼴(Segoe MDL2 Assets)의 글리프 하나를 작은 그림으로 그린다. 글꼴이 없으면 null(글자만 보인다).
        private Bitmap Glyph(char ch, Color col)
        {
            try
            {
                int px = Math.Max(16, (int)Math.Round(16 * DeviceDpi / 96.0));
                var bmp = new Bitmap(px, px);
                using (var g = Graphics.FromImage(bmp))
                using (var fnt = new Font("Segoe MDL2 Assets", px * 0.78f, FontStyle.Regular, GraphicsUnit.Pixel))
                using (var br = new SolidBrush(col))
                using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                {
                    g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                    g.DrawString(ch.ToString(), fnt, br, new RectangleF(0, 0, px, px), sf);
                }
                return bmp;
            }
            catch { return null; }
        }
        private Button IconButton(char glyph, string text, string tip, EventHandler click)
        {
            var b = FriendUI.Button(text, click);
            var img = Glyph(glyph, FriendUI.BlueDark);
            if (img != null) { b.Image = img; b.TextImageRelation = TextImageRelation.ImageBeforeText; b.ImageAlign = ContentAlignment.MiddleLeft; b.TextAlign = ContentAlignment.MiddleRight; }
            else if (text.Length == 0) b.Text = Loc.T("취소");
            if (img != null && text.Length == 0) { b.AutoSize = false; b.Size = new Size(36, b.Height > 0 ? Math.Max(b.Height, 27) : 27); b.ImageAlign = ContentAlignment.MiddleCenter; b.Padding = Padding.Empty; }
            tips.SetToolTip(b, tip); return b;
        }
        private static Label Cap(string text, int width = 0)
        { var l = new Label { Text = text, AutoSize = width == 0, Margin = new Padding(3, 6, 3, 0), ForeColor = FriendUI.Ink }; if (width > 0) { l.Width = width; l.Height = 22; } return l; }
        private static NumericUpDown Num(decimal min, decimal max, decimal value, int dec = 0, decimal inc = 1, int width = 70)
        { return new NumericUpDown { Minimum = min, Maximum = max, DecimalPlaces = dec, Increment = inc, Value = Math.Max(min, Math.Min(max, value)), Width = width, Margin = new Padding(3) }; }
        private static ComboBox Combo(string[] items, int selected, int width)
        { var c = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = width, Margin = new Padding(3) }; c.Items.AddRange(items); c.SelectedIndex = Math.Max(0, Math.Min(items.Length - 1, selected)); return c; }

        // ───────── 1. 캐릭터 ─────────
        // 스크롤 없이 한 화면에: 위에서 아래로 ① 화면의 친구(카드) + 도감 ② ★ 시그니처 기술 세 장을 가로로 ③ 옷차림.
        // 칸막이(그룹 상자) 대신 가는 선 제목으로 나눠 여백을 아낀다. 자세한 설명은 마우스를 올리면 말풍선으로.
        private const int CharW = 520;

        // 제목(왼쪽) + 이어지는 가는 선 + 오른쪽 여백(reserveRight: 그 자리에 단추 · 선택칸을 올린다)
        private Panel SectionHead(FlowLayoutPanel f, Label title, int reserveRight, Color? color = null)
        {
            var p = new Panel { Width = CharW, Height = 32, Margin = new Padding(0, 6, 0, 2) };
            title.AutoSize = true; title.Left = 3; title.Top = 8; title.BackColor = Color.Transparent;
            title.Font = new Font("Malgun Gothic", 9f, FontStyle.Bold); title.ForeColor = color ?? FriendUI.Blue;
            p.Controls.Add(title);
            p.Paint += (o, e) =>
            {
                int x0 = title.Right + 8, x1 = p.Width - reserveRight - 3;
                if (x1 > x0) using (var pen = new Pen(Color.FromArgb(206, 218, 240))) e.Graphics.DrawLine(pen, x0, 16, x1, 16);
            };
            title.TextChanged += delegate { p.Invalidate(); };
            f.Controls.Add(p); return p;
        }

        private Panel BuildCharacterPage()
        {
            FlowLayoutPanel f; var page = NewPage(Loc.T("캐릭터"), Loc.T("함께할 친구를 부르고, 캐릭터별 ★ 시그니처 기술을 구경해요"), out f);
            f.Padding = new Padding(16, 0, 8, 8);

            // ① 화면의 친구: 제목줄(+ 모두 숨기기 · 화면 가운데로) / 왼쪽 카드 · 오른쪽 도감
            rosterTitle = new Label { Text = Loc.T("지금 화면에 있는 친구들") };
            var head1 = SectionHead(f, rosterTitle, 80);
            var bCenter = new FlatButton(FlatIcon.CenterScreen, Loc.T("화면 가운데로"), 34, 28) { Left = CharW - 34, Top = 2 };
            tips.SetToolTip(bCenter, Loc.T("화면 가운데로 모으기\n화면 밖으로 나갔거나 가려진 친구들을 화면 한가운데로 다시 모아요."));
            bCenter.Click += delegate { app.RecoverVisible(); };
            var bHide = new FlatButton(FlatIcon.Eye, Loc.T("모두 숨기기 / 보이기"), 34, 28) { Left = CharW - 34 - 38, Top = 2 };
            tips.SetToolTip(bHide, Loc.T("모두 숨기기 / 보이기\n화면의 모든 친구를 한 번에 숨기거나 다시 보여줘요."));
            bHide.Click += delegate { app.ToggleHidden(); RefreshRoster(); };
            // 펫 전원(그림만): 꺼 두면 펫이 화면에서 사라지고 움직이지 않지만 알람 · 알림은 그대로 온다. 껐다 켜도 기억한다.
            bPower = new FlatButton(FlatIcon.Power, Loc.T("펫 전원"), 34, 28) { Left = CharW - 34 - 38 - 38, Top = 2, Lit = !app.PetOff };
            tips.SetToolTip(bPower, Loc.T("펫 전원 켜기 / 끄기\n켜져 있을 때만 펫이 화면에 나와 움직여요.\n꺼 두면 펫은 안 보이지만 정각 · 점심 · 퇴근 · 초과근무 알림과 내 알람은 계속 와요."));
            bPower.Click += delegate { app.SetPetPower(app.PetOff); RefreshRoster(); };
            head1.Controls.Add(bCenter); head1.Controls.Add(bHide); head1.Controls.Add(bPower);

            var top = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
            top.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 196)); top.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, CharW - 196));
            var left = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, Margin = Padding.Empty };
            var cardsRow = new FlowLayoutPanel { FlowDirection = FlowDirection.LeftToRight, WrapContents = true, AutoSize = true, Margin = new Padding(3, 0, 0, 0), MaximumSize = new Size(190, 0) };
            for (int i = 0; i < CharacterArt.Count; i++)
            {
                int charId = i;
                var card = new HeroToggleCard(charId, tips) { Margin = new Padding(0, 0, 6, 6) };
                heroCards[i] = card;
                card.ToggleClicked += delegate { ToggleHero(charId); };
                cardsRow.Controls.Add(card);
            }
            left.Controls.Add(cardsRow);
            // 마릿수: 오른쪽 도감에서 고른 캐릭터를 하나 더 부르거나(+) 한 마리 줄인다(−). 전체 최대 App.MaxPets.
            var rc = Row(left); rc.Margin = new Padding(0, 2, 0, 2);
            rc.Controls.Add(new Label { Text = Loc.T("마릿수"), AutoSize = false, Width = 46, Height = 26, TextAlign = ContentAlignment.MiddleLeft, ForeColor = FriendUI.BlueDark, Font = new Font("Malgun Gothic", 9f, FontStyle.Bold), Margin = new Padding(3, 2, 0, 2) });
            bLess = new Button { Text = "−", Width = 28, Height = 26, Margin = new Padding(2, 2, 0, 2), Font = new Font("Malgun Gothic", 10f, FontStyle.Bold) };
            countLabel = new Label { Text = "0", AutoSize = false, Width = 42, Height = 26, TextAlign = ContentAlignment.MiddleCenter, ForeColor = FriendUI.Ink, Font = new Font("Malgun Gothic", 10f, FontStyle.Bold), Margin = new Padding(0, 2, 0, 2) };
            bMore = new Button { Text = "+", Width = 28, Height = 26, Margin = new Padding(0, 2, 0, 2), Font = new Font("Malgun Gothic", 10f, FontStyle.Bold) };
            string countTip = Loc.TF("도감에서 고른 캐릭터를 하나 더 부르거나(+) 한 마리 줄여요(−).\n전체 최대 {0}마리까지예요.", App.MaxPets);
            tips.SetToolTip(bLess, countTip); tips.SetToolTip(bMore, countTip); tips.SetToolTip(countLabel, countTip);
            bMore.Click += delegate { if (dexChar.SelectedIndex >= 0 && app.LiveWindows.Count < App.MaxPets) { app.SpawnFromUi(dexChar.SelectedIndex); RefreshRoster(); } };
            bLess.Click += delegate
            {
                var w = app.LiveWindows.LastOrDefault(x => x.Pet.Art.Id == dexChar.SelectedIndex);
                if (w != null) { app.Remove(w); RefreshRoster(); }
            };
            rc.Controls.Add(bLess); rc.Controls.Add(countLabel); rc.Controls.Add(bMore);
            Note(left, Loc.T("카드를 누르면 바로 켜고 꺼요."), 190);
            top.Controls.Add(left, 0, 0);

            int initChar = app.LiveWindows.Count > 0 ? app.LiveWindows[0].Pet.Art.Id : 0;
            var dex = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, Margin = Padding.Empty };
            var pick = Row(dex);
            pick.Controls.Add(new Label { Text = Loc.T("캐릭터 도감"), AutoSize = true, Font = new Font("Malgun Gothic", 9f, FontStyle.Bold), ForeColor = FriendUI.BlueDark, Margin = new Padding(3, 6, 6, 2) });
            dexChar = Combo(CharacterArt.Infos.Select(i => i.Name).ToArray(), initChar, 110);
            pick.Controls.Add(dexChar);
            dexStatus = new Label { AutoSize = true, ForeColor = Color.DimGray, Margin = new Padding(6, 7, 3, 2) };
            pick.Controls.Add(dexStatus);
            var info = Row(dex);
            dexPic = new PictureBox { Width = 64, Height = 64, SizeMode = PictureBoxSizeMode.Zoom, Margin = new Padding(4, 6, 4, 4) };
            info.Controls.Add(dexPic);
            var txt = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false };
            info.Controls.Add(txt);
            dexTitle = new Label { AutoSize = true, Font = new Font("Malgun Gothic", 10f, FontStyle.Bold), ForeColor = FriendUI.Ink, Margin = new Padding(3, 5, 3, 2) };
            txt.Controls.Add(dexTitle);
            dexTraits = new Label { AutoSize = true, ForeColor = Color.DimGray, Font = new Font("Malgun Gothic", 8.5f), MaximumSize = new Size(240, 0), Margin = new Padding(3, 0, 3, 3) };
            txt.Controls.Add(dexTraits);
            top.Controls.Add(dex, 1, 0);
            f.Controls.Add(top);

            // ② ★ 시그니처 기술: 세 장을 가로로. 오른쪽 위에 자동 재생 빈도.
            var sigTitle = new Label { Text = Loc.T("★ 시그니처 기술") };
            var head2 = SectionHead(f, sigTitle, 232, Color.FromArgb(176, 108, 14));
            var freqLabel = new Label { Text = Loc.T("가만히 쉴 때 자동 재생"), AutoSize = true, ForeColor = FriendUI.Ink, Left = CharW - 226, Top = 8 };
            sigFreq = Combo(new[] { Loc.T("끄기"), Loc.T("드물게"), Loc.T("보통"), Loc.T("자주") }, PlayOptions.Current.SigFreq, 80); sigFreq.Left = CharW - 83; sigFreq.Top = 4; sigFreq.Margin = Padding.Empty;
            tips.SetToolTip(sigFreq, Loc.T("가만히 쉴 때 저절로 보여주는 빈도\n얌전 모드에서는 자동으로 나오지 않아요. 손으로 보려면 우클릭 → ★ 시그니처 기술."));
            tips.SetToolTip(freqLabel, tips.GetToolTip(sigFreq));
            head2.Controls.Add(freqLabel); head2.Controls.Add(sigFreq);

            var sigRow = new FlowLayoutPanel { FlowDirection = FlowDirection.LeftToRight, WrapContents = false, AutoSize = true, Margin = Padding.Empty };
            for (int i = 0; i < 3; i++)
            {
                int idx = i;
                var card = new RoundCard(166, 132) { Margin = new Padding(0, 0, i < 2 ? 11 : 0, 0) };
                card.Controls.Add(new Label { Text = "★", AutoSize = true, Left = 8, Top = 5, ForeColor = FriendUI.Gold, Font = new Font("Malgun Gothic", 12f, FontStyle.Bold), BackColor = Color.Transparent });
                sigName[i] = new Label { AutoSize = false, Left = 30, Top = 8, Width = 130, Height = 20, Font = new Font("Malgun Gothic", 9.5f, FontStyle.Bold), ForeColor = FriendUI.Ink, BackColor = Color.Transparent };
                sigDesc[i] = new Label { AutoSize = false, Left = 10, Top = 32, Width = 148, Height = 62, Font = new Font("Malgun Gothic", 8.5f), ForeColor = Color.DimGray, BackColor = Color.Transparent };
                var play = new Button { Text = Loc.T("▶ 미리보기"), Left = 10, Top = 98, Width = 146, Height = 26 };
                play.Click += delegate { app.PreviewSignature(dexChar.SelectedIndex, idx); };
                tips.SetToolTip(play, Loc.T("눌러서 바로 보여줘요"));
                card.Controls.Add(sigName[i]); card.Controls.Add(sigDesc[i]); card.Controls.Add(play);
                sigRow.Controls.Add(card);
            }
            f.Controls.Add(sigRow);

            dexChar.SelectedIndexChanged += delegate
            {
                UpdateDex();
                RefreshRoster();
            };
            UpdateDex();

            // ③ 옷차림: 근무복 + 종류를 한 줄, 아이템 세 개를 한 줄
            var o = PlayOptions.Current;
            SectionHead(f, new Label { Text = Loc.T("부기 옷차림") }, 0);
            var ro = Row(f);
            cOutfit = new CheckBox { Text = Loc.T("근무복 입기"), Checked = o.Outfit, AutoSize = true, Margin = new Padding(3, 6, 12, 3) };
            tips.SetToolTip(cOutfit, Loc.T("근무복을 입으면 가끔 안내하기 · 배꼽인사를 해요."));
            ro.Controls.Add(cOutfit); ro.Controls.Add(Cap(Loc.T("종류"), 34)); outfitStyle = Combo(PlayOptions.OutfitNames, (int)o.OutfitStyle, 270); ro.Controls.Add(outfitStyle);
            var ra = Row(f);
            cAccBag = new CheckBox { Text = Loc.T("크로스백 (노랑 · 동백꽃)"), Checked = o.AccBag, AutoSize = true, Margin = new Padding(3, 3, 14, 3) };
            cAccVisor = new CheckBox { Text = Loc.T("바이저 (노랑)"), Checked = o.AccVisor, AutoSize = true, Margin = new Padding(3, 3, 14, 3) };
            cAccShades = new CheckBox { Text = Loc.T("선글라스 (노랑 테)"), Checked = o.AccSunglasses, AutoSize = true, Margin = new Padding(3, 3, 3, 3) };
            tips.SetToolTip(cAccBag, Loc.T("아이템 · 가이드북 p20")); tips.SetToolTip(cAccVisor, Loc.T("아이템 · 가이드북 p20")); tips.SetToolTip(cAccShades, Loc.T("아이템 · 가이드북 p20"));
            ra.Controls.Add(cAccBag); ra.Controls.Add(cAccVisor); ra.Controls.Add(cAccShades);

            RefreshRoster();
            return page;
        }

        private void ToggleHero(int charId)
        {
            var live = app.LiveWindows.Where(w => w.Pet.Art.Id == charId).ToList();
            if (live.Count > 0)
            {
                foreach (var w in live) app.Remove(w);
            }
            else
            {
                app.SpawnFromUi(charId);
            }
            if (dexChar != null && charId >= 0 && charId < CharacterArt.Count)
            {
                dexChar.SelectedIndex = charId;
            }
            RefreshRoster();
        }

        private void UpdateDex()
        {
            if (dexChar == null || dexChar.SelectedIndex < 0) return;
            int c = Math.Max(0, dexChar.SelectedIndex); var info = CharacterArt.Infos[c];
            if (dexPic.Image != null) { var old = dexPic.Image; dexPic.Image = null; old.Dispose(); }
            dexPic.Image = CharacterArt.IconBitmap(c, 96);
            dexTitle.Text = info.Name + "  ·  " + info.Title;
            dexTraits.Text = "· " + string.Join("\n· ", info.Traits);
            var sigs = Signatures.All[c];
            for (int i = 0; i < 3; i++)
            {
                sigName[i].Text = sigs[i].Label.TrimStart('★', ' ');   // 카드에 금색 ★ 가 따로 있다
                sigDesc[i].Text = sigs[i].Desc;
            }
            UpdateDexStatus();
        }

        private void UpdateDexStatus()
        {
            if (dexStatus == null || dexChar == null || dexChar.SelectedIndex < 0) return;
            int c = Math.Max(0, dexChar.SelectedIndex);
            int count = app.LiveWindows.Count(w => w.Pet.Art.Id == c);
            dexStatus.Text = count > 0 ? string.Format(Loc.T("(화면에 {0}명 활성)"), count) : Loc.T("(화면에 없음)");
            dexStatus.ForeColor = count > 0 ? FriendUI.BlueDark : Color.DimGray;
        }

        private void RefreshRoster()
        {
            var liveIds = app.LiveWindows.Select(w => w.Pet.Art.Id).ToList();
            if (bPower != null) bPower.Lit = !app.PetOff;
            if (rosterTitle != null)
            {
                rosterTitle.Text = app.PetOff ? string.Format(Loc.T("지금 화면에 있는 친구들 ({0}명 · 전원 꺼짐)"), liveIds.Count)
                    : liveIds.Count > 0 ? string.Format(Loc.T("지금 화면에 있는 친구들 ({0}명)"), liveIds.Count) : Loc.T("지금 화면에 있는 친구들 (비어 있음)");
            }
            int curSel = dexChar != null ? dexChar.SelectedIndex : -1;
            for (int i = 0; i < heroCards.Length; i++)
            {
                if (heroCards[i] != null)
                {
                    int count = liveIds.Count(id => id == i);
                    heroCards[i].UpdateState(count > 0, count, curSel == i, tips);
                }
            }
            UpdateDexStatus();
            if (countLabel != null && dexChar != null && dexChar.SelectedIndex >= 0)
            {
                int mine = liveIds.Count(id => id == dexChar.SelectedIndex);
                countLabel.Text = mine.ToString();
                bLess.Enabled = mine > 0; bMore.Enabled = liveIds.Count < App.MaxPets;
            }
        }

        // ───────── 2. 행동 (움직임 · 반응 · 생활) ─────────
        // 글 대신 그림으로: 줄마다 동그란 그림 머리표, 켜고 끄는 값은 그림 카드, 고르는 값은 그림 선택줄, 설명은 마우스를 올리면 말풍선으로.
        // 위에서 아래로: 지금 상태 → 어디서 → 쉬기 · 조용히 → 속도 → 클릭 → 커서 → 생활 → 숨은 반응. 스크롤 없이 한 화면에 들어간다.
        private static readonly FlatIcon.Painter[] ClickArt = { FlatIcon.Cycle, FlatIcon.Dice, FlatIcon.Squash, FlatIcon.Tear, FlatIcon.Hop, FlatIcon.Ban };
        private static readonly FlatIcon.Painter[] CursorArt = { FlatIcon.Escape, FlatIcon.Follow, FlatIcon.Ignore };

        // 그림 머리표가 붙은 한 줄. contentH 는 줄 안 내용의 높이(머리표를 세로 가운데에 맞추는 데 쓴다).
        private FlowLayoutPanel RailRow(FlowLayoutPanel f, FlatIcon.Painter p, string tip, int contentH)
        {
            var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, FlowDirection = FlowDirection.LeftToRight, Margin = new Padding(0, 0, 0, 6) };
            var rail = new RailIcon(p) { Margin = new Padding(0, Math.Max(0, (contentH - 36) / 2), 10, 0) };
            tips.SetToolTip(rail, tip); row.Controls.Add(rail); f.Controls.Add(row);
            return row;
        }

        private ToggleTile Tile(FlowLayoutPanel row, FlatIcon.Painter p, string caption, bool value, string tip)
        { var t = new ToggleTile(p, caption, value); tips.SetToolTip(t, tip); row.Controls.Add(t); return t; }

        // 그림 선택줄 + 카드마다 다른 말풍선
        private ChoiceStrip IconStrip(string[] labels, string[] descs, int selected, int cellW, FlatIcon.Painter[] art)
        {
            var s = new ChoiceStrip(labels, selected, cellW, new Size(24, 24),
                delegate(Graphics g, Rectangle r, int i) { art[Math.Min(i, art.Length - 1)](g, new RectangleF(r.X, r.Y, r.Width, r.Height), FriendUI.BlueDark); });
            s.Margin = new Padding(0, 3, 3, 3);
            s.HotChanged += i =>
            {
                if (i < 0 || i >= descs.Length) tips.Hide(s);
                else tips.Show(descs[i], s, Math.Max(0, Math.Min(s.Width - 150, s.PointToClient(Cursor.Position).X - 20)), s.Height + 2, 6000);
            };
            return s;
        }

        private Panel BuildBehaviorPage()
        {
            FlowLayoutPanel f; var page = NewPage(Loc.T("행동"), Loc.T("움직임 · 반응 · 생활"), out f);
            var o = PlayOptions.Current;

            // ① 지금 상태: 친밀도 · 함께한 시간 | 포만감 막대 · 간식
            lifeCard = new RoundCard(512, 60) { Margin = new Padding(0, 0, 0, 8) };
            lifeCard.Controls.Add(new IconBox(FlatIcon.Heart, 30) { Left = 14, Top = 15 });
            lifeSummary = new Label { AutoSize = true, Left = 52, Top = 6, Font = new Font("Malgun Gothic", 14f, FontStyle.Bold), ForeColor = FriendUI.Ink, BackColor = Color.Transparent };
            lifeDetail = new Label { AutoSize = true, Left = 54, Top = 36, Font = new Font("Malgun Gothic", 8.5f), ForeColor = Color.DimGray, BackColor = Color.Transparent };
            lifeCard.Controls.Add(lifeSummary); lifeCard.Controls.Add(lifeDetail);
            lifeCard.Controls.Add(new Panel { Left = 176, Top = 10, Width = 1, Height = 40, BackColor = Color.FromArgb(222, 230, 242) });
            lifeCard.Controls.Add(new IconBox(FlatIcon.Snack, 30) { Left = 192, Top = 15 });
            satietyBar = new MeterBar { Left = 232, Top = 23, Width = 170, Height = 14 }; lifeCard.Controls.Add(satietyBar);
            satietyNum = new Label { AutoSize = false, Left = 408, Top = 17, Width = 40, Height = 26, TextAlign = ContentAlignment.MiddleLeft, Font = new Font("Malgun Gothic", 10f, FontStyle.Bold), ForeColor = FriendUI.Ink, BackColor = Color.Transparent };
            lifeCard.Controls.Add(satietyNum);
            snackButton = new FlatButton(FlatIcon.Snack, Loc.T("간식 주기"), 40, 36) { Left = 456, Top = 12 };
            snackButton.Click += delegate { app.FeedFirst(); RefreshLive(); };
            tips.SetToolTip(snackButton, Loc.T("간식 주기\n포만감 +25 (최대 100)"));
            lifeCard.Controls.Add(snackButton);
            f.Controls.Add(lifeCard);

            // ② 어디서
            var r1 = RailRow(f, FlatIcon.PlacePin, Loc.T("돌아다니는 곳"), 56);
            cWalls = Tile(r1, FlatIcon.Wall, Loc.T("벽 타기"), o.Walls, Loc.T("화면 양옆 벽을 타고 올라가요."));
            cCeiling = Tile(r1, FlatIcon.Ceiling, Loc.T("천장 타기"), o.Ceiling, Loc.T("화면 천장을 타고 건너가요."));
            cWindows = Tile(r1, FlatIcon.Window, Loc.T("창 타기"), o.Windows, Loc.T("열린 창 옆을 올라가고 창 위에서 걷거나 쉬어요."));
            cFull = Tile(r1, FlatIcon.FullScreen, Loc.T("전체화면 숨김"), o.Fullscreen, Loc.T("전체화면 영상 · 게임을 볼 때 자동으로 숨어요."));

            // ③ 쉬기 · 조용히
            var r2 = RailRow(f, FlatIcon.Cup, Loc.T("쉬는 방법 · 조용히 지내기"), 56);
            cIdle = Tile(r2, FlatIcon.Zzz, Loc.T("혼자 쉬기"), o.Idle, Loc.T("혼자 앉아서 쉬어요.\n(앉기 · 잠자기 · 멍때리기 · 기지개 · 곡괭이질 · 검색 · ★ 시그니처)"));
            cShortRest = Tile(r2, FlatIcon.Hourglass, Loc.T("짧게 앉기"), o.ShortRest, Loc.T("앉아있는 시간을 줄여요. (6~11초)"));
            cFocus = Tile(r2, FlatIcon.Moon, Loc.T("얌전 모드"), o.Focus, Loc.T("바닥에만 머물고 도망가지 않아요.\n벽 · 천장 · 창 타기와 ★ 시그니처 자동 재생이 멈춰요."));
            cWork = Tile(r2, FlatIcon.Briefcase, Loc.T("평일 얌전"), o.WorkFocus, Loc.T("평일 근무시간에는 자동으로 얌전 모드예요.\n(초과근무 알림의 기본 근무 시작 ~ 퇴근 알림 시각)"));
            cPinned = Tile(r2, FlatIcon.Pin, Loc.T("위치 고정"), o.PositionFixed, Loc.T("친구 위치를 고정해요. (마우스로 옮길 수는 있어요)"));

            // ④ 속도
            var r3 = RailRow(f, FlatIcon.Gauge, Loc.T("속도\n숫자가 클수록 빨라져요."), 36);
            Func<FlatIcon.Painter, string, decimal, double, NumericUpDown> speed = (p, tip, max, value) =>
            {
                var ib = new IconBox(p, 26) { Margin = new Padding(8, 5, 2, 3) };
                var x = Cap("×"); x.Margin = new Padding(0, 7, 0, 0);
                var n = Num(.5m, max, (decimal)value, 1, .1m, 62); n.Margin = new Padding(2, 6, 0, 0);
                tips.SetToolTip(ib, tip); tips.SetToolTip(n, tip);
                r3.Controls.Add(ib); r3.Controls.Add(x); r3.Controls.Add(n);
                return n;
            };
            nSpeed = speed(FlatIcon.Feet, Loc.T("걷기 · 기어오르기"), 2m, o.Speed);
            nFall = speed(FlatIcon.Feather, Loc.T("날개 퍼덕 낙하"), 3m, o.FallSpeed);
            nSlide = speed(FlatIcon.Slide, Loc.T("슬라이딩 (커서를 피해 도망)"), 3m, o.SlideSpeed);

            // ⑤ 클릭했을 때
            var r4 = RailRow(f, FlatIcon.Tap, Loc.T("마우스로 클릭했을 때\n살짝 놓으면 날개를 퍼덕이며 천천히, 휙 던지면 날아간 뒤 내려와요."), 62);
            clickMode = IconStrip(new[] { Loc.T("순서"), Loc.T("무작위"), Loc.T("눌림"), Loc.T("울음"), Loc.T("폴짝"), Loc.T("끄기") },
                new[] { Loc.T("순서대로\n눌리기 → 달달 떨며 울기 → 폴짝"), Loc.T("무작위 반응"), Loc.T("눌리기만"), Loc.T("달달 떨며 울기만"), Loc.T("폴짝 뛰기만"), Loc.T("클릭 반응 끄기") },
                (int)o.ClickMode, 76, ClickArt);
            r4.Controls.Add(clickMode);

            // ⑥ 커서가 가까이 왔을 때 (+ 도망 반응 대기)
            var r5 = RailRow(f, FlatIcon.CursorRing, Loc.T("커서가 가까이 왔을 때"), 62);
            cursorMode = IconStrip(new[] { Loc.T("도망"), Loc.T("졸졸"), Loc.T("무시") }, new[] { Loc.T("쌩~ 슬라이딩하며 도망가요."), Loc.T("커서를 졸졸 따라와요."), Loc.T("신경 쓰지 않아요.") },
                o.Escape && !o.Follow ? 0 : o.Follow && !o.Escape ? 1 : 2, 84, CursorArt);
            r5.Controls.Add(cursorMode);
            var dl = new FlowLayoutPanel { AutoSize = true, WrapContents = false, FlowDirection = FlowDirection.LeftToRight, Margin = new Padding(14, 14, 0, 0) };
            var dib = new IconBox(FlatIcon.Clock, 26) { Margin = new Padding(3, 0, 2, 3) };
            nDelay = Num(.05m, 1m, (decimal)o.EscapeDelay, 2, .05m, 66); nDelay.Margin = new Padding(2, 1, 0, 0);
            var sec = Cap(Loc.T("초")); sec.Margin = new Padding(3, 4, 0, 0);
            string delayTip = Loc.T("도망 반응 대기\n커서가 다가온 뒤 도망치기 시작하기까지의 시간이에요.");
            tips.SetToolTip(dib, delayTip); tips.SetToolTip(nDelay, delayTip);
            dl.Controls.Add(dib); dl.Controls.Add(nDelay); dl.Controls.Add(sec); r5.Controls.Add(dl);
            cursorMode.SelectedIndexChanged += delegate { dl.Enabled = cursorMode.SelectedIndex == 0; }; dl.Enabled = cursorMode.SelectedIndex == 0;

            // ⑦ 생활
            var r6 = RailRow(f, FlatIcon.Heart, Loc.T("생활"), 56);
            cHungerCry = Tile(r6, FlatIcon.SadFace, Loc.T("배고프면 울기"), o.HungerCry, Loc.T("배고프면 계속 우는 표정을 지어요."));
            cAffinity = Tile(r6, FlatIcon.HeartNumber, Loc.T("친밀도 표시"), o.ShowAffinity, Loc.T("친구 옆에 친밀도 숫자를 보여 줘요."));
            var hib = new IconBox(FlatIcon.FoodClock, 32) { Margin = new Padding(14, 12, 2, 0) };
            nHunger = Num(0, 360, o.HungerMinutes, 0, 1, 66); nHunger.Margin = new Padding(3, 17, 0, 0);
            var minL = Cap(Loc.T("분")); minL.Margin = new Padding(3, 20, 0, 0);
            string hungerTip = Loc.T("간식 없이 배고파지기까지 (분)\n0분이면 항상 우는 표정이에요.");
            tips.SetToolTip(hib, hungerTip); tips.SetToolTip(nHunger, hungerTip);
            r6.Controls.Add(hib); r6.Controls.Add(nHunger); r6.Controls.Add(minL);

            // ⑦-2 하루 일과 · 일정
            var rDay = RailRow(f, FlatIcon.Clock, Loc.T("하루 일과 · 일정\n출근 · 점심 · 퇴근 시각은 알림 쪽 설정을 따라요."), 56);
            cRoutine = Tile(rDay, FlatIcon.Briefcase, Loc.T("일과 따라 하기"), o.Routine, Loc.T("직장인 하루에 맞춰 움직여요.\n출근 인사 · 오전 분주 · 점심 뒤 꾸벅꾸벅 · 퇴근 전 가방 챙기기 · 야근 토닥토닥"));
            cRoutineTalk = Tile(rDay, FlatIcon.Chat, Loc.T("시간대 한마디"), o.RoutineTalk, Loc.T("시간대가 바뀔 때와 쉬는 동안 가끔 한마디 해요."));
            cSchedule = Tile(rDay, FlatIcon.BellClock, Loc.T("일정 반응"), o.ScheduleReact, Loc.T("M-DeskCal 에 등록한 일정에 맞춰 말하고 움직여요.\n(아침 브리핑 · 30분 전 · 시작 · 끝난 뒤 · 퇴근 전 내일 일정)\nM-DeskCal 설정에서 '부기에게 오늘 일정 알려 주기'를 켜 주세요."));
            cRoutine.CheckedChanged += delegate { cRoutineTalk.Enabled = cRoutine.Checked; }; cRoutineTalk.Enabled = cRoutine.Checked;

            // ⑧ 숨은 반응: 켜기 + 도감 칸 세 개
            var r7 = RailRow(f, FlatIcon.Question, Loc.T("숨은 반응"), 56);
            cSecrets = Tile(r7, FlatIcon.Spark, Loc.T("숨은 반응"), o.Secrets, Loc.T("숨은 반응을 켜요.\n찾으면 오른쪽 도감 칸이 채워져요."));
            string[] secretTip = { Loc.T("몰래 군무\n친구 둘 이상일 때 커서를 떨어뜨리고 4초."), Loc.T("어질어질\n친구 머리 위에서 마우스를 한 바퀴 빙글빙글."), Loc.T("비밀 조종사\n같은 친구를 10초 안에 세 번 휙 던지기.") };
            FlatIcon.Painter[] secretArt = { FlatIcon.Dance, FlatIcon.Dizzy, FlatIcon.Goggles };
            for (int i = 0; i < 3; i++)
            {
                secretBadge[i] = new SecretBadge(secretArt[i]) { Margin = new Padding(i == 0 ? 12 : 6, 8, 0, 0) };
                tips.SetToolTip(secretBadge[i], secretTip[i]); r7.Controls.Add(secretBadge[i]);
            }
            secretCount = new Label { AutoSize = true, Text = "0 / 3", Font = new Font("Malgun Gothic", 10f, FontStyle.Bold), ForeColor = FriendUI.BlueDark, Margin = new Padding(10, 19, 0, 0) };
            tips.SetToolTip(secretCount, Loc.T("발견한 숨은 반응\n우클릭 → 동작 보기 → 숨은 반응에서도 볼 수 있어요."));
            r7.Controls.Add(secretCount);
            return page;
        }

        // ───────── 5. 알림 ─────────
        // 스크롤 없이 한 화면에: 위에서 아래로 ① 정각 알림(켜기 · 방식 · 미리보기 한 줄, 조용한 시간 한 줄)
        // ② 화면 가장자리 빛(드롭다운 세 개 한 줄) ③ 점심 · 퇴근 · 낮잠(한 줄씩) ④ 내 알람 — 남는 높이를 알람 목록이 쓰고, 많아지면 목록 안에서만 스크롤된다.
        private Panel BuildAlarmPage()
        {
            FlowLayoutPanel f; var page = NewPage(Loc.T("알림"), Loc.T("정각 · 점심 · 퇴근 알림, 내 알람, 초과근무 알림"), out f);
            f.Padding = new Padding(16, 0, 8, 8);
            Settings s = app.Settings;

            // ① 정각 알림: 켜기 · 알림 방식 · 미리보기를 한 줄에
            SectionHead(f, new Label { Text = Loc.T("정각 알림") }, 0);
            var top = Row(f);
            cHourly = new CheckBox { Text = Loc.T("정각 알림"), Checked = s.HourlyOn, AutoSize = true, Margin = new Padding(3, 7, 14, 3) };
            cPopup = new CheckBox { Text = Loc.T("별도 알림창으로 보기"), Checked = s.HourlyWindow, AutoSize = true, Margin = new Padding(3, 7, 14, 3) };
            cAlertPet = new CheckBox { Text = Loc.T("큰 부기로 보여주기"), Checked = s.AlertPet, AutoSize = true, Margin = new Padding(3, 7, 14, 3) };
            tips.SetToolTip(cAlertPet, Loc.T("2배 크기 부기가 네온 빛을 두르고 나와요. 눌러서 닫을 때까지 유지돼요.\n끄면 예전 알림창 · 말풍선을 써요. (메모 알림은 늘 큰 부기로 나와요)"));
            var bPreview = IconButton('', Loc.T("미리보기"), Loc.T("정각창 미리보기\n지금 고른 빛 · 폭 · 진하기로 정각 알림창을 미리 봐요"), delegate
            {
                var n = new HourlyNotice(app.TrayIconImage); n.SetMessage(App.HourlyText(DateTime.Now) + Loc.T("\n(미리보기)"));
                n.EnableEdgeGlow(cGlow.Checked, glowTheme.SelectedIndex, glowWidth.SelectedIndex, glowStrength.SelectedIndex); n.Show();
            });
            bPreview.Margin = new Padding(0, 3, 3, 3);
            top.Controls.Add(cHourly); top.Controls.Add(cPopup); top.Controls.Add(cAlertPet); top.Controls.Add(bPreview);
            var rq = Row(f);
            cQuiet = new CheckBox { Text = Loc.T("평일(월~금) 정각 알림 끄기"), Checked = s.QuietWeekdays, AutoSize = true, Margin = new Padding(3, 6, 8, 3) };
            nStart = Num(0, 23, s.QuietStart, 0, 1, 54); nEnd = Num(0, 23, s.QuietEnd, 0, 1, 54);
            rq.Controls.Add(cQuiet); rq.Controls.Add(nStart); rq.Controls.Add(Cap(Loc.T("시 ~"))); rq.Controls.Add(nEnd); rq.Controls.Add(Cap(Loc.T("시 (양 끝 정각 포함)")));
            cQuiet.CheckedChanged += delegate { nStart.Enabled = nEnd.Enabled = cQuiet.Checked; }; nStart.Enabled = nEnd.Enabled = cQuiet.Checked;

            // ② 화면 가장자리 빛: 제목줄 오른쪽에 켜기, 아래에 드롭다운 세 개
            var glowHead = SectionHead(f, new Label { Text = Loc.T("화면 가장자리 빛") }, 196);
            cGlow = new CheckBox { Text = Loc.T("알림창을 닫을 때까지 유지"), Checked = s.EdgeGlow, AutoSize = true, Left = CharW - 192, Top = 6 };
            tips.SetToolTip(cGlow, Loc.T("알림창을 닫을 때까지 화면 가장자리 빛을 유지해요."));
            glowHead.Controls.Add(cGlow);
            var glowBox = Row(f);
            var thumb = new Size(34, 22);
            glowTheme = new ChoiceDrop(new[] { Loc.T("파스텔"), Loc.T("노을"), Loc.T("오로라"), Loc.T("무지개") }, s.EdgeGlowTheme, 132, thumb, delegate(Graphics g, Rectangle r, int i)
            { GlowThumb(g, r, EdgeGlowWindow.Palette(i), 6 * r.Width / 46.0, 255); });
            tips.SetToolTip(glowTheme, Loc.T("빛 색상\n파스텔: 피치 · 핑크 · 보라 · 하늘"));
            glowWidth = new ChoiceDrop(new[] { Loc.T("보통"), Loc.T("넓게"), Loc.T("아주 넓게") }, s.EdgeGlowWidth, 132, thumb, delegate(Graphics g, Rectangle r, int i)
            { GlowThumb(g, r, EdgeGlowWindow.Palette(glowTheme.SelectedIndex), (i == 0 ? 3 : i == 1 ? 6 : 10) * r.Width / 46.0, 255); });
            tips.SetToolTip(glowWidth, Loc.T("빛이 화면 안쪽으로 퍼지는 폭"));
            glowStrength = new ChoiceDrop(new[] { Loc.T("은은하게"), Loc.T("선명하게"), Loc.T("강하게") }, s.EdgeGlowStrength, 132, thumb, delegate(Graphics g, Rectangle r, int i)
            { GlowThumb(g, r, EdgeGlowWindow.Palette(glowTheme.SelectedIndex), 6 * r.Width / 46.0, i == 0 ? 85 : i == 1 ? 170 : 255); });
            tips.SetToolTip(glowStrength, Loc.T("빛의 진하기"));
            glowTheme.SelectedIndexChanged += delegate { glowWidth.Invalidate(); glowStrength.Invalidate(); };
            glowBox.Controls.Add(Cap(Loc.T("색상"))); glowBox.Controls.Add(glowTheme);
            glowBox.Controls.Add(Cap(Loc.T("폭"))); glowBox.Controls.Add(glowWidth);
            glowBox.Controls.Add(Cap(Loc.T("진하기"))); glowBox.Controls.Add(glowStrength);
            cGlow.CheckedChanged += delegate { glowBox.Enabled = cGlow.Checked; }; glowBox.Enabled = cGlow.Checked;

            // ③ 점심 · 퇴근 · 낮잠: 한 줄에 켜기 · 시각 · 문구 · 미리보기
            SectionHead(f, new Label { Text = Loc.T("점심 · 퇴근 · 낮잠") }, 0);
            var rl = Row(f);
            cLunch = new CheckBox { Text = Loc.T("점심 알림"), Checked = s.LunchOn, AutoSize = false, Width = 92, Height = 24, Margin = new Padding(3, 6, 3, 3) }; rl.Controls.Add(cLunch);
            tLunch = new TextBox { Text = s.LunchTime, Width = 56, Margin = new Padding(3, 4, 3, 3) }; rl.Controls.Add(tLunch);
            tLunchMsg = new TextBox { Text = s.LunchMsg, Width = 250, Margin = new Padding(3, 4, 3, 3) }; rl.Controls.Add(tLunchMsg);
            rl.Controls.Add(FriendUI.Button(Loc.T("미리보기"), delegate { app.PreviewLunch(tLunchMsg.Text); }));
            tips.SetToolTip(tLunch, Loc.T("시각 (12:00처럼)")); tips.SetToolTip(tLunchMsg, Loc.T("알림 문구"));
            var rv = Row(f);
            cLeave = new CheckBox { Text = Loc.T("퇴근 알림"), Checked = s.LeaveOn, AutoSize = false, Width = 92, Height = 24, Margin = new Padding(3, 6, 3, 3) }; rv.Controls.Add(cLeave);
            tLeave = new TextBox { Text = s.LeaveTime, Width = 56, Margin = new Padding(3, 4, 3, 3) }; rv.Controls.Add(tLeave);
            tLeaveMsg = new TextBox { Text = s.LeaveMsg, Width = 250, Margin = new Padding(3, 4, 3, 3) }; rv.Controls.Add(tLeaveMsg);
            rv.Controls.Add(FriendUI.Button(Loc.T("미리보기"), delegate { app.PreviewLeave(tLeaveMsg.Text); }));
            tips.SetToolTip(tLeave, Loc.T("시각 (18:00처럼)")); tips.SetToolTip(tLeaveMsg, Loc.T("알림 문구"));
            var rn = Row(f);
            cNap = new CheckBox { Text = Loc.T("자리를 오래 비우면 낮잠 자기"), Checked = s.NapOn, AutoSize = false, Width = 196, Height = 24, Margin = new Padding(3, 6, 3, 3) };
            nNap = Num(1, 600, s.NapMinutes, 0, 1, 62);
            rn.Controls.Add(cNap); rn.Controls.Add(nNap); rn.Controls.Add(Cap(Loc.T("분 동안 입력이 없을 때")));
            cNap.CheckedChanged += delegate { nNap.Enabled = cNap.Checked; }; nNap.Enabled = cNap.Checked;

            // ④ 내 알람: 제목줄 오른쪽에 추가 단추, 남는 높이는 목록이 쓴다(많아지면 목록 안에서만 스크롤)
            var alarmHead = SectionHead(f, new Label { Text = Loc.T("내 알람") }, 110);
            bAlarmAdd = FriendUI.Button(Loc.T("+ 알람 추가"), delegate { AddAlarmRow(null); });
            bAlarmAdd.Margin = Padding.Empty; bAlarmAdd.Location = new Point(CharW - bAlarmAdd.PreferredSize.Width - 2, 2);
            tips.SetToolTip(bAlarmAdd, Loc.TF("새 알람 한 줄을 만들어요. (최대 {0}개)\n반복 단추를 켠 알람만 매일 울리고, 아니면 한 번만 울리고 꺼져요.", Settings.MaxAlarms));
            alarmHead.Controls.Add(bAlarmAdd);
            alarmHost = new Panel { Width = CharW - 4, Height = 150, AutoScroll = true, BackColor = Color.White, BorderStyle = BorderStyle.FixedSingle, Margin = new Padding(2, 0, 0, 0) };
            alarmList = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, Location = new Point(0, 2), Margin = Padding.Empty };
            alarmHost.HorizontalScroll.Enabled = false; alarmHost.HorizontalScroll.Visible = false;   // 세로로만 스크롤
            alarmHost.Paint += (o, e) => { if (alarmRows.Count == 0) TextRenderer.DrawText(e.Graphics, Loc.T("아직 알람이 없어요. 오른쪽 위 '+ 알람 추가'로 만들어 보세요."), Font, new Point(10, 12), Color.DimGray, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix); };   // 컨트롤 대신 직접 그린다
            alarmList.BackColor = Color.White;   // 기본 배경색이면 아래에 깔린 안내 글자를 가린다
            alarmHost.Controls.Add(alarmList);
            f.Controls.Add(alarmHost);
            alarmRows.Clear();
            foreach (var u in s.Alarms) AddAlarmRow(u);
            UpdateAlarmEmpty();
            // 알람 목록 높이 = 페이지의 남는 높이(너무 작아지면 페이지가 스크롤된다)
            EventHandler fit = delegate
            {
                if (!f.IsHandleCreated || alarmHost.Top <= 0) return;
                int h = Math.Max(96, f.ClientSize.Height - alarmHost.Top - 10);
                if (h != alarmHost.Height) alarmHost.Height = h;
            };
            f.SizeChanged += fit; page.VisibleChanged += fit;
            f.HandleCreated += delegate { f.BeginInvoke(fit, f, EventArgs.Empty); };

            // 위쪽 탭: 이 쪽은 이미 한 화면이 가득 차서, 초과근무 알림은 같은 쪽의 두 번째 탭으로 둔다.
            alarmFlow = f;
            overtimePanel = new OvertimePanel(app, tips) { Dock = DockStyle.Fill, Visible = false };
            alarmTabs = new SubTabs(new[] { Loc.T("정각 · 점심 · 퇴근 · 알람"), Loc.T("초과근무 알림") }) { Dock = DockStyle.Top };
            alarmTabs.SelectedIndexChanged += delegate
            {
                bool ot = alarmTabs.SelectedIndex == 1;
                alarmFlow.Visible = !ot; overtimePanel.Visible = ot;
                if (ot) overtimePanel.Refresh();
            };
            page.Controls.Add(alarmTabs); page.Controls.Add(overtimePanel);
            alarmTabs.BringToFront(); alarmFlow.BringToFront(); overtimePanel.BringToFront();
            return page;
        }

        // 내 알람 한 줄: [켜기] [시각] [내용] [미리보기] [삭제]. src 가 null 이면 새 알람(다음 30분 단위 시각).
        private void AddAlarmRow(UserAlarm src)
        {
            if (alarmRows.Count >= Settings.MaxAlarms) { Warn(Loc.TF("알람은 최대 {0}개까지 만들 수 있어요.", Settings.MaxAlarms)); return; }
            DateTime when = DateTime.Today;
            if (src != null) { TimeSpan? p = Settings.ParseTime(src.Time); if (p.HasValue) when = when + p.Value; }
            else { DateTime n = DateTime.Now.AddMinutes(30); when = DateTime.Today.AddHours(n.Hour).AddMinutes(n.Minute / 30 * 30); }
            var row = new AlarmRow { Source = src };
            row.Host = new FlowLayoutPanel { AutoSize = true, WrapContents = false, FlowDirection = FlowDirection.LeftToRight, Margin = new Padding(0, 1, 0, 1) };
            row.On = new CheckBox { Checked = src == null || src.On, AutoSize = false, Width = 22, Height = 24, Margin = new Padding(3, 5, 0, 3) };
            row.Time = new DateTimePicker { Format = DateTimePickerFormat.Custom, CustomFormat = "HH:mm", ShowUpDown = true, Value = when, Width = 64, Margin = new Padding(3, 4, 3, 3) };
            row.Msg = new TextBox { Text = src != null ? src.Msg : "", MaxLength = 60, Width = 224, Margin = new Padding(3, 4, 3, 3) };
            if (src == null) row.Msg.Text = Loc.T("알람 시간이야!");
            // 매일 반복: 글자 없이 반복 아이콘만 있는 켜짐/꺼짐 단추. 꺼 두면 다음 그 시각에 한 번만 울리고 알람이 스스로 꺼진다.
            row.Repeat = new CheckBox { Appearance = Appearance.Button, Checked = src != null && src.Repeat, AutoSize = false, Size = new Size(34, 27), Margin = new Padding(3, 2, 0, 2), FlatStyle = FlatStyle.Standard };   // System 스타일은 이미지를 그리지 않는다
            var repImg = Glyph('', FriendUI.BlueDark);
            if (repImg != null) { row.Repeat.Image = repImg; row.Repeat.ImageAlign = ContentAlignment.MiddleCenter; } else { row.Repeat.Text = "↻"; row.Repeat.TextAlign = ContentAlignment.MiddleCenter; }
            tips.SetToolTip(row.Repeat, Loc.T("매일 반복\n누르면 매일 이 시각에 울려요.\n꺼 두면 다음 그 시각에 한 번만 울리고 알람이 꺼져요."));
            var bTry = IconButton('', "", Loc.T("이 알람을 지금 미리 보기"), delegate { app.PreviewAlarm(row.Msg.Text.Trim()); });
            var bDel = IconButton('', "", Loc.T("이 알람 지우기"), delegate
            {
                alarmRows.Remove(row); alarmList.Controls.Remove(row.Host); row.Host.Dispose(); UpdateAlarmEmpty();
            });
            if (bTry.Image == null) { bTry.AutoSize = true; bTry.Text = Loc.T("미리보기"); }
            if (bDel.Image == null) { bDel.AutoSize = true; bDel.Text = Loc.T("삭제"); }
            bTry.Margin = new Padding(6, 2, 0, 2); bDel.Margin = new Padding(2, 2, 0, 2);
            tips.SetToolTip(row.On, Loc.T("켜기 / 끄기")); tips.SetToolTip(row.Time, Loc.T("알람 시각 (위·아래 화살표로 바꿔요)"));
            row.On.CheckedChanged += delegate { row.Time.Enabled = row.Msg.Enabled = row.Repeat.Enabled = row.On.Checked; };
            row.Time.Enabled = row.Msg.Enabled = row.Repeat.Enabled = row.On.Checked;
            row.Host.Controls.AddRange(new Control[] { row.On, row.Time, row.Msg, row.Repeat, bTry, bDel });
            alarmRows.Add(row); alarmList.Controls.Add(row.Host); UpdateAlarmEmpty();
            if (src == null) { alarmHost.ScrollControlIntoView(row.Host); row.Msg.Focus(); }
        }

        /// <summary>우클릭 메뉴에서 새로 만든 알람을 열려 있는 설정창에도 한 줄로 보여 준다(이미 저장된 알람).</summary>
        internal void AddAlarmFromOutside(UserAlarm a) { if (alarmList != null) AddAlarmRow(a); }

        private void UpdateAlarmEmpty()
        {
            alarmList.Visible = alarmRows.Count > 0; alarmHost.Invalidate();   // 비어 있을 땐 목록 상자가 안내 글자를 가리지 않게 숨긴다
            bAlarmAdd.Enabled = alarmRows.Count < Settings.MaxAlarms;
        }

        // 작은 제목 + 오른쪽으로 이어지는 가는 선
        private static void SubHead(FlowLayoutPanel f, string text)
        {
            var p = new Panel { Width = 468, Height = 24, Margin = new Padding(0, 10, 0, 0) };
            p.Paint += (o, e) =>
            {
                using (var font = new Font("Malgun Gothic", 9f, FontStyle.Bold))
                {
                    Size sz = TextRenderer.MeasureText(e.Graphics, text, font, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
                    TextRenderer.DrawText(e.Graphics, text, font, new Point(3, (p.Height - sz.Height) / 2 + 2), FriendUI.Blue, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
                    using (var pen = new Pen(Color.FromArgb(206, 218, 240))) e.Graphics.DrawLine(pen, sz.Width + 12, p.Height / 2 + 2, p.Width - 3, p.Height / 2 + 2);
                }
            };
            f.Controls.Add(p);
        }
        private static FlowLayoutPanel HalfCell()
        { return new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, Margin = Padding.Empty }; }
        private static Label Tiny(string text, int width = 0)
        { var l = new Label { Text = text, AutoSize = width == 0, ForeColor = Color.DimGray, Margin = new Padding(3, 5, 3, 1), Font = new Font("Malgun Gothic", 8.5f) }; if (width > 0) { l.AutoSize = false; l.Width = width; l.Height = 16; } return l; }

        // 화면 모양 그림: 가장자리에서 안쪽으로 번지는 빛 띠(thick px 폭, alpha 진하기)
        private static void GlowThumb(Graphics g, Rectangle r, Color[] pal, double thick, int alpha)
        {
            r = new Rectangle(r.X, r.Y, r.Width - 1, r.Height - 1);
            using (var path = ChoiceStrip.RoundRect(r, Math.Max(3, r.Height / 8)))
            {
                using (var fill = new SolidBrush(Color.FromArgb(250, 251, 255))) g.FillPath(fill, path);
                g.SetClip(path, CombineMode.Intersect);
                int steps = Math.Max(2, (int)Math.Round(thick));
                var blend = new ColorBlend(pal.Length) { Positions = pal.Select((c, i) => i / (float)(pal.Length - 1)).ToArray() };
                for (int k = 0; k < steps; k++)
                {
                    int al = (int)Math.Round(alpha * Math.Pow(1 - k / (double)steps, 1.35));
                    blend.Colors = pal.Select(c => Color.FromArgb(al, c)).ToArray();
                    using (var br = new LinearGradientBrush(new Rectangle(r.X, r.Y, Math.Max(2, r.Width), r.Height), Color.White, Color.White, LinearGradientMode.Horizontal) { InterpolationColors = blend })
                    using (var pen = new Pen(br, 1.5f)) g.DrawRectangle(pen, r.X + k, r.Y + k, r.Width - 2 * k, r.Height - 2 * k);
                }
                g.ResetClip();
                using (var pen = new Pen(Color.FromArgb(150, 165, 195), 1f)) g.DrawPath(pen, path);
            }
        }

        // ───────── 6. 화면 · 시스템 ─────────
        private Panel BuildDisplayPage()
        {
            FlowLayoutPanel f; var page = NewPage(Loc.T("화면 · 시스템"), Loc.T("크기 · 투명도 · Windows 시작"), out f);
            var o = PlayOptions.Current;
            // 언어: 이름은 늘 그 나라 글자로 적어 둔다(한국어를 못 읽어도 English 를 찾을 수 있게)
            var gl = Group(f, Loc.IsEn ? "Language" : "언어 / Language"); var lg = In(gl);
            var rl = Row(lg); rl.Controls.Add(Cap(Loc.IsEn ? "Display language" : "화면 언어 / Language", 150));
            cLang = Combo(Loc.NativeNames, Array.IndexOf(Loc.Codes, Loc.Code), 140); rl.Controls.Add(cLang);
            Note(lg, Loc.T("저장하거나 적용하면 바로 바뀌어요. 하던 AI 대화는 마무리되고 새 언어로 이어져요. 처음 실행할 때는 Windows 표시 언어를 따라요."));
            var g1 = Group(f, Loc.T("캐릭터 모습")); var a = In(g1);
            var rz = Row(a); rz.Controls.Add(Cap(Loc.T("캐릭터 크기"), 110)); nPetSize = Num(PlayOptions.MinPetSize, PlayOptions.MaxPetSize, Math.Max(PlayOptions.MinPetSize, Math.Min(PlayOptions.MaxPetSize, o.PetSizePercent)), 0, 10, 72); rz.Controls.Add(nPetSize); rz.Controls.Add(Cap(Loc.T("%   (바꾸면 친구들이 다시 등장해요)")));
            var rp = Row(a); rp.Controls.Add(Cap(Loc.T("캐릭터 진하기"), 110)); nOpacity = Num(20, 100, o.PetOpacityPercent, 0, 5, 72); rp.Controls.Add(nOpacity); rp.Controls.Add(Cap(Loc.T("%   낮을수록 투명해요")));
            var g3 = Group(f, "Windows"); var c = In(g3);
            cStartup = Check(c, Loc.T("Windows 로그인 시 자동으로 켜기"), StartupOption.IsEnabled());
            var g4 = Group(f, Loc.T("정리")); var d = In(g4);
            d.Controls.Add(FriendUI.Button(Loc.T("설정을 처음 상태로 되돌리기 (기록은 그대로)"), delegate
            {
                if (MessageBox.Show(this, Loc.T("모든 설정을 처음 값으로 되돌릴까요?\n친밀도 같은 기록은 지워지지 않아요."), Loc.T("부기"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                app.ResetAllSettings(); status.Text = Loc.T("처음 설정으로 되돌렸어요."); Close(); app.OpenSettingsPage(lastPage);
            }));
            return page;
        }

        // ───────── 7. 메모 ─────────
        // 위쪽 탭: ① 메모 라이브러리 ② 메모 설정(새 메모 기본값 · 단축키 · 저장 위치).
        // 글 대신 그림으로: 색 · 크기는 그림 카드로 고르고, 단축키는 아이콘 + 키캡 카드로 보여 준다. 자세한 설명은 마우스를 올리면 말풍선으로.
        private Panel BuildMemoPage()
        {
            FlowLayoutPanel f; var page = NewPage(Loc.T("메모"), Loc.T("메모 라이브러리 · 기본 모습 · 단축키 · 저장 위치"), out f);
            var mgr = app.Notes;

            var g1 = Group(f, Loc.T("새 메모의 기본값"), 520); var a = In(g1);
            var rc = Row(a); rc.Controls.Add(Badge(FlatIcon.Palette, Loc.T("기본 색")));
            noteColor = new ChoiceStrip(NoteColors.All.Select(k => NoteColors.Label(k)).ToArray(), mgr == null ? 0 : Math.Max(0, Array.IndexOf(NoteColors.All, mgr.DefaultColor)), 50, new Size(28, 24),
                delegate(Graphics g, Rectangle r, int i) { FlatIcon.NoteShape(g, r, NoteColors.All[i]); });
            rc.Controls.Add(noteColor);
            var rs = Row(a); rs.Controls.Add(Badge(FlatIcon.Resize, Loc.T("기본 크기")));
            // 크기 카드는 실제 메모 비율로 그리고, 위에서 고른 색으로 칠한다.
            Size[] dims = { new Size(NoteGeometry.SmallW, NoteGeometry.SmallH), new Size(NoteGeometry.MediumW, NoteGeometry.MediumH), new Size(NoteGeometry.LargeW, NoteGeometry.LargeH) };
            noteSize = new ChoiceStrip(new[] { Loc.T("작게  240×180"), Loc.T("보통  320×260"), Loc.T("크게  420×360") }, mgr == null ? 1 : Math.Max(0, Math.Min(2, (int)mgr.DefaultSize)), 112, new Size(48, 40),
                delegate(Graphics g, Rectangle r, int i)
                {
                    float w = r.Width * dims[i].Width / (float)NoteGeometry.LargeW, h = r.Height * dims[i].Height / (float)NoteGeometry.LargeH;
                    FlatIcon.NoteShape(g, new RectangleF(r.X + (r.Width - w) / 2f, r.Y + (r.Height - h) / 2f, w, h), NoteColors.All[Math.Max(0, noteColor.SelectedIndex)]);
                });
            noteColor.SelectedIndexChanged += delegate { noteSize.Invalidate(); };
            rs.Controls.Add(noteSize);
            IconText(Row(a), FlatIcon.Info, Loc.T("저장한 다음에 만드는 메모부터 적용돼요."), Loc.T("이미 있는 메모의 색과 크기는 그대로예요."), Color.DimGray);

            var g2 = Group(f, Loc.T("어디서나 쓰는 단축키"), 520); var b = In(g2);
            var hot = TileGrid(b, 2, 246);
            AddTile(hot, FlatIcon.NewNote, Loc.T("새 메모"), new[] { "Ctrl", "Alt", "N" }, Loc.T("어디서나 새 메모를 만들어요."), true);
            AddTile(hot, FlatIcon.Library, Loc.T("메모 라이브러리"), new[] { "Ctrl", "Shift", "F" }, Loc.T("모든 메모를 한눈에 보고 찾아요."), true);
            AddTile(hot, FlatIcon.Pin, Loc.T("항상 위에 두기"), new[] { "Ctrl", "Shift", "P" }, Loc.T("마지막으로 쓴 메모를 항상 위에 두었다가 풀어요."), true);
            AddTile(hot, FlatIcon.BellClock, Loc.T("1시간 뒤 알림"), new[] { "Ctrl", "Shift", "R" }, Loc.T("마지막으로 쓴 메모에 1시간 뒤 알림을 걸어요."), true);
            IconText(Row(b), FlatIcon.Warning, Loc.T("다른 프로그램이 쓰는 조합이면 등록되지 않아요."), Loc.T("그래도 트레이·우클릭 메뉴의 새 메모와, 메모 위젯 ⋯ 메뉴의 메모 라이브러리는 늘 쓸 수 있어요."), Color.DimGray);

            var g3 = Group(f, Loc.T("메모를 쓰는 중"), 520); var c = In(g3);
            var edit = TileGrid(c, 4, 122);
            AddTile(edit, FlatIcon.Bold, Loc.T("굵게"), new[] { "Ctrl", "B" }, Loc.T("굵게"), false);
            AddTile(edit, FlatIcon.Italic, Loc.T("기울임"), new[] { "Ctrl", "I" }, Loc.T("기울임"), false);
            AddTile(edit, FlatIcon.Underline, Loc.T("밑줄"), new[] { "Ctrl", "U" }, Loc.T("밑줄"), false);
            AddTile(edit, FlatIcon.Strike, Loc.T("취소선"), new[] { "Ctrl", "Shift", "X" }, Loc.T("취소선"), false);
            AddTile(edit, FlatIcon.Link, Loc.T("링크"), new[] { "Ctrl", "K" }, Loc.T("링크"), false);
            AddTile(edit, FlatIcon.Code, Loc.T("코드"), new[] { "Ctrl", "Shift", "K" }, Loc.T("코드"), false);
            AddTile(edit, FlatIcon.Heading, Loc.T("제목"), new[] { "Ctrl", "1–3" }, Loc.T("Ctrl+1 / 2 / 3  제목 1 · 2 · 3"), false);
            AddTile(edit, FlatIcon.Bullets, Loc.T("글머리"), new[] { "Ctrl", "Shift", "L" }, Loc.T("글머리 목록"), false);
            AddTile(edit, FlatIcon.Checklist, Loc.T("할 일"), new[] { "Ctrl", "Shift", "C" }, Loc.T("체크리스트 (할 일 목록)"), false);
            AddTile(edit, FlatIcon.ToggleCheck, Loc.T("체크"), new[] { "Ctrl", "Enter" }, Loc.T("커서가 있는 줄의 체크박스를 켜고 꺼요."), false);
            AddTile(edit, FlatIcon.EnterKey, Loc.T("이어쓰기"), new[] { "Enter" }, Loc.T("목록 이어쓰기. 빈 항목에서 Enter 를 누르면 목록이 끝나요."), false);

            var g4 = Group(f, Loc.T("내 메모는 어디에"), 520); var d = In(g4);
            var rp = Row(d); rp.Controls.Add(new IconBox(FlatIcon.Folder, 28) { Margin = new Padding(3, 3, 6, 3) });
            var path = new Label { AutoSize = true, ForeColor = FriendUI.Ink, Margin = new Padding(0, 6, 3, 3), MaximumSize = new Size(410, 0), Text = mgr == null ? "" : mgr.Store.Root };
            tips.SetToolTip(path, Loc.T("메모가 저장되는 폴더")); rp.Controls.Add(path);
            var rn = Row(d);
            rn.Controls.Add(new IconBox(FlatIcon.NoteGlyph, 22) { Margin = new Padding(3, 6, 4, 3) });
            noteInfo = new Label { AutoSize = true, ForeColor = FriendUI.Ink, Font = new Font("Malgun Gothic", 10f, FontStyle.Bold), Margin = new Padding(0, 6, 14, 3), Text = mgr == null ? "" : Loc.TF("{0}개", mgr.Store.Count.ToString("N0")) };
            tips.SetToolTip(noteInfo, Loc.T("저장된 메모 수")); rn.Controls.Add(noteInfo);
            var bOpen = FriendUI.Button(Loc.T("폴더 열기"), delegate { try { if (mgr != null) System.Diagnostics.Process.Start("explorer.exe", "\"" + mgr.Store.Root + "\""); } catch { } });
            int px = Math.Max(16, (int)Math.Round(16 * DeviceDpi / 96.0));
            bOpen.Image = FlatIcon.Bitmap(FlatIcon.Folder, px, FriendUI.BlueDark); bOpen.TextImageRelation = TextImageRelation.ImageBeforeText; bOpen.ImageAlign = ContentAlignment.MiddleLeft;
            rn.Controls.Add(bOpen);
            var rt = Row(d);
            IconText(rt, FlatIcon.Copy, Loc.T("폴더째 복사 = 백업"), Loc.T("백업은 부기를 끈 뒤 이 폴더를 통째로 복사하면 돼요."), Color.DimGray);
            IconText(rt, FlatIcon.Trash, Loc.T("삭제는 되돌릴 수 없어요"), Loc.T("휴지통이 없어서, 지운 메모는 돌아오지 않아요."), Color.FromArgb(180, 60, 60));

            // 위쪽 탭: 첫 번째는 메모 라이브러리, 두 번째는 메모 설정(현재 화면).
            memoFlow = f; memoFlow.Visible = false;
            memoLibrary = new NoteLibraryView(mgr, compact: true) { Dock = DockStyle.Fill, Visible = true };
            memoTabs = new SubTabs(new[] { Loc.T("메모 라이브러리"), Loc.T("메모 설정") }) { Dock = DockStyle.Top };
            memoTabs.SelectedIndexChanged += delegate
            {
                bool opts = memoTabs.SelectedIndex == 1;
                memoLibrary.Visible = !opts; memoFlow.Visible = opts;
                if (opts && app.Notes != null && app.Notes.Store != null && noteInfo != null)
                    noteInfo.Text = Loc.TF("{0}개", app.Notes.Store.Count.ToString("N0"));
            };
            page.Controls.Add(memoTabs); page.Controls.Add(memoLibrary);
            memoTabs.BringToFront(); memoFlow.BringToFront(); memoLibrary.BringToFront();
            return page;
        }

        // 설정 값 옆에 붙이는 그림 표지
        private IconBox Badge(FlatIcon.Painter p, string tip)
        { var b = new IconBox(p, 26) { Margin = new Padding(3, 14, 6, 3) }; tips.SetToolTip(b, tip); return b; }
        // 그림 + 한 줄 글(자세한 설명은 말풍선)
        private void IconText(FlowLayoutPanel row, FlatIcon.Painter p, string text, string tip, Color color)
        {
            var ib = new IconBox(p, 18) { Margin = new Padding(3, 4, 4, 3) };
            var l = new Label { Text = text, AutoSize = true, ForeColor = color, Margin = new Padding(0, 4, 14, 3), MaximumSize = new Size(440, 0) };
            row.Controls.Add(ib); row.Controls.Add(l);
            if (tip != null) { tips.SetToolTip(ib, tip); tips.SetToolTip(l, tip); }
        }
        private static TableLayoutPanel TileGrid(FlowLayoutPanel parent, int cols, int cellW)
        {
            var t = new TableLayoutPanel { AutoSize = true, ColumnCount = cols, Margin = new Padding(0, 2, 0, 0) };
            for (int i = 0; i < cols; i++) t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, cellW));
            parent.Controls.Add(t); return t;
        }
        private void AddTile(TableLayoutPanel t, FlatIcon.Painter p, string caption, string[] keys, string tip, bool wide)
        { var tile = new HintTile(p, caption, keys, wide); tips.SetToolTip(tile, tip); t.Controls.Add(tile); }

        // ───────── 8. AI 대화 ─────────
        // 글 대신 그림으로: 단추는 그림 단추, 설정마다 작은 아이콘을 붙이고 설명은 마우스를 올리면 말풍선으로. 스크롤 없이 한 화면에 들어간다.
        private static readonly FlatIcon.Painter[] ModeArt = { FlatIcon.Smile, FlatIcon.Heart, FlatIcon.Bulb, FlatIcon.Laugh, FlatIcon.Bolt };

        private IconBox Mark(FlatIcon.Painter p, string tip, int size = 22)
        { var b = new IconBox(p, size) { Margin = new Padding(3, 4, 2, 3) }; tips.SetToolTip(b, tip); return b; }

        private FlatButton IconBtn(FlatIcon.Painter p, string tip, EventHandler click)
        { var b = new FlatButton(p, tip); b.Click += click; tips.SetToolTip(b, tip); return b; }

        // 아이콘 + 켜고 끄는 칸. 아이콘을 눌러도 켜지고 꺼진다.
        private CheckBox IconCheck(FlowLayoutPanel row, FlatIcon.Painter p, string text, bool value, string tip)
        {
            var ib = Mark(p, tip); ib.Cursor = Cursors.Hand;
            var c = new CheckBox { Text = text, Checked = value, AutoSize = true, Margin = new Padding(2, 5, 8, 3) };
            ib.Click += delegate { c.Checked = !c.Checked; };
            tips.SetToolTip(c, tip); row.Controls.Add(ib); row.Controls.Add(c);
            return c;
        }

        private Panel BuildChatPage()
        {
            FlowLayoutPanel f; var page = NewPage(Loc.T("AI 대화"), Loc.T("내 PC의 Ollama 또는 EXAONE API 와 이야기해요"), out f);
            var o = ChatOptions.Current;

            // 연결: 켜기 · 단추 세 개 / 모델 · 서버 / 상태 한 줄
            var g1 = Group(f, Loc.T("연결"), 520); var a = In(g1);
            var ra = Row(a);
            ra.Controls.Add(new IconBox(FlatIcon.Chat, 24) { Margin = new Padding(3, 5, 0, 3) });
            cChat = new CheckBox { Text = Loc.T("AI 대화 사용"), Checked = o.Enabled, AutoSize = false, Width = 309, Height = 24, Margin = new Padding(5, 8, 3, 3) };
            tips.SetToolTip(cChat, Loc.T("켜면 부기를 더블클릭하거나 우클릭 → 말 걸기로 이야기할 수 있어요."));
            ra.Controls.Add(cChat);
            ra.Controls.Add(IconBtn(FlatIcon.PlugCheck, Loc.T("연결 확인\n서버와 모델이 준비됐는지 봐요."), delegate { ProbeChat(); }));
            bChatSetup = IconBtn(FlatIcon.Download, Loc.T("자동 설치\nOllama 와 모델이 없을 때 공식 사이트에서 받아 설치해요.\n서버가 이 PC(localhost)일 때만 되고, 받기 전에 한 번 물어봐요."), delegate { StartChatSetup(); });
            bChatSetupCancel = IconBtn(FlatIcon.Stop, Loc.T("설치 취소"), delegate { if (setupHandle != null) setupHandle.Abort(); }); bChatSetupCancel.Enabled = false;
            ra.Controls.Add(bChatSetup); ra.Controls.Add(bChatSetupCancel);

            // 대화 상대: Ollama(내 PC) 또는 EXAONE(LG AI연구원 API). 두 쪽의 모델·주소는 따로 기억한다.
            var rp = Row(a);
            rp.Controls.Add(Mark(FlatIcon.Chat, Loc.T("대화 상대\nOllama: 내 PC 에서만 이야기해요(기본).\nEXAONE: LG AI연구원 API 로 대화가 인터넷을 거쳐 보내져요(API 키 필요).")));
            rp.Controls.Add(Cap(Loc.T("대화 상대"), 64));
            cProvider = Combo(new[] { Loc.T("Ollama — 내 PC (기본)"), Loc.T("EXAONE — LG AI연구원 API (인터넷)") }, o.IsExaone ? 1 : 0, 280); rp.Controls.Add(cProvider);
            chatStash = new[] { o.Model, o.Endpoint, o.ExaoneModel, o.ExaoneEndpoint }; providerShown = cProvider.SelectedIndex;

            var rb = Row(a);
            rb.Controls.Add(Mark(FlatIcon.Chip, Loc.T("모델 이름\nOllama: 예) gemma4:e2b\nEXAONE: k-exaone_v2.5")));
            tChatModel = new TextBox { Text = chatStash[providerShown * 2], Width = 150, Margin = new Padding(3, 3, 12, 3) }; rb.Controls.Add(tChatModel);
            rb.Controls.Add(Mark(FlatIcon.Globe, Loc.T("서버 주소\n대화는 이 서버로만 보내져요.\nOllama 기본값(localhost)이면 이 PC 밖으로 나가지 않아요.\nEXAONE 기본값: https://api.exaone.ai")));
            tChatUrl = new TextBox { Text = chatStash[providerShown * 2 + 1], Width = 250, Margin = new Padding(3) }; rb.Controls.Add(tChatUrl);

            rowExa = Row(a);
            rowExa.Controls.Add(Mark(FlatIcon.PlugCheck, Loc.T("EXAONE API 키\nLG AI연구원 EXAONE API Platform 에서 발급받아요.\n이 Windows 계정에서만 풀리게 암호화해 저장해요.\n비워 두면 환경 변수 EXAONE_API_KEY 를 써요.")));
            rowExa.Controls.Add(Cap(Loc.T("API 키")));
            tExaKey = new TextBox { Text = o.ExaoneKey, Width = 170, UseSystemPasswordChar = true, Margin = new Padding(3, 3, 10, 3) }; rowExa.Controls.Add(tExaKey);
            rowExa.Controls.Add(Cap(Loc.T("추론")));
            cExaEffort = Combo(new[] { Loc.T("low (빠름)"), "high", Loc.T("max (깊게)") }, Math.Max(0, Array.IndexOf(ExaoneClient.Efforts, o.ExaoneEffort)), 100);
            tips.SetToolTip(cExaEffort, Loc.T("EXAONE 은 대답 전에 늘 생각(추론)해요.\n낮을수록 빨리 대답하고 토큰도 덜 써요. 수다엔 low 를 권해요."));
            rowExa.Controls.Add(cExaEffort);
            rowExa.Controls.Add(IconBtn(FlatIcon.OpenOut, Loc.T("EXAONE API 문서 · 키 발급 페이지 열기\n(docs.exaone.ai)"), delegate { try { System.Diagnostics.Process.Start("https://docs.exaone.ai/ko/docs/overview"); } catch { } }));
            noteExa = Note(a, Loc.T("EXAONE 을 고르면 대화 내용과 부기의 기억 · 일기 요약 요청이 LG AI연구원 서버로 보내지고, 사용량에 따라 요금이 나올 수 있어요."), 480);
            cProvider.SelectedIndexChanged += delegate { ProviderChanged(); };

            var rs = Row(a);
            chatProbe = new Label { Text = Loc.T("○ 아직 확인 안 함"), AutoSize = false, AutoEllipsis = true, Width = 330, Height = 20, TextAlign = ContentAlignment.MiddleLeft, Margin = new Padding(6, 3, 3, 3), ForeColor = Color.DimGray };
            chatSetupBar = new ProgressBar { Width = 140, Height = 8, Margin = new Padding(6, 9, 3, 3), Visible = false };
            rs.Controls.Add(chatProbe); rs.Controls.Add(chatSetupBar);
            ShowProviderRows();

            // 대화 방식: 그림 카드 다섯 장 + 단축키 한 줄
            var g2 = Group(f, Loc.T("대화 방식"), 520); var b = In(g2);
            cMode = new ChoiceStrip(ChatMode.All.Select(x => x.Name).ToArray(), o.Mode, 90, new Size(24, 24),
                delegate(Graphics g, Rectangle r, int i) { ModeArt[Math.Min(i, ModeArt.Length - 1)](g, new RectangleF(r.X, r.Y, r.Width, r.Height), FriendUI.BlueDark); });
            cMode.HotChanged += i =>
            {
                if (i < 0 || i >= ChatMode.All.Length) tips.Hide(cMode);
                else tips.Show(ChatMode.All[i].Desc, cMode, Math.Max(0, Math.Min(cMode.Width - 150, cMode.PointToClient(Cursor.Position).X - 20)), cMode.Height + 2, 6000);
            };
            b.Controls.Add(cMode);

            var rk = Row(b);
            rk.Controls.Add(Mark(FlatIcon.Keyboard, Loc.T("단축키로 말 걸기\n입력란을 클릭한 뒤 키를 하나씩 누르세요.\nCtrl · Alt · Shift 중 2개 이상 + 글쇠 1개.\nEsc 는 취소, Backspace 는 방금 누른 키 취소예요.")));
            cChatKey = new CheckBox { Text = Loc.T("단축키"), Checked = o.Hotkey, AutoSize = false, Width = 76, Height = 24, Margin = new Padding(2, 5, 3, 3) }; rk.Controls.Add(cChatKey);
            hkBox = new HotkeyBox(o.HotkeyMods, o.HotkeyKey) { Width = 190, Margin = new Padding(3, 3, 6, 3) }; rk.Controls.Add(hkBox);
            var bKeyReset = IconBtn(FlatIcon.Reset, Loc.T("기본 단축키로 되돌리기"), delegate { hkBox.SetValue(ChatHotkey.DefaultMods, ChatHotkey.DefaultKey); tips.Hide(hkBox); });
            rk.Controls.Add(bKeyReset);
            hkBox.Hint += t => { if (string.IsNullOrEmpty(t)) tips.Hide(hkBox); else tips.Show(t, hkBox, 0, hkBox.Height + 3, 30000); };
            cChatKey.CheckedChanged += delegate { hkBox.Enabled = bKeyReset.Enabled = cChatKey.Checked; };
            hkBox.Enabled = bKeyReset.Enabled = cChatKey.Checked;

            // 부가 기능: 두 칸 표
            var g3 = Group(f, Loc.T("부가 기능"), 520); var c = In(g3);
            var grid = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, Margin = Padding.Empty };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 250)); grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 250));
            Func<FlowLayoutPanel> cell = () => { var r = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty, FlowDirection = FlowDirection.LeftToRight }; return r; };
            var c00 = cell(); cChatChips = IconCheck(c00, FlatIcon.ReplyChips, Loc.T("답장 추천"), o.Chips, Loc.T("부기의 말 끝에 짧은 답장 칩을 보여 줘요.\n눌러서 바로 보내요 (Ctrl+1~3). 글자를 치면 사라져요."));
            var c10 = cell(); cChatSound = IconCheck(c10, FlatIcon.Sound, Loc.T("글자 소리"), o.Sound, Loc.T("말할 때 글자마다 뽁뽁 소리가 나요."));
            var c01 = cell(); cChatProactive = IconCheck(c01, FlatIcon.Spark, Loc.T("먼저 말 걸기"), o.Proactive, Loc.T("컴퓨터를 쓰는 중에 부기가 가끔 먼저 한마디 건네요.\n켜면 모델이 메모리에 올라가 있어요."));
            var c11 = cell(); c11.Controls.Add(Mark(FlatIcon.Clock, Loc.T("평균 간격 (분)")));
            nProactive = Num(5, 480, o.ProactiveMinutes, 0, 5, 64); c11.Controls.Add(nProactive); c11.Controls.Add(Cap(Loc.T("분마다")));
            cChatProactive.CheckedChanged += delegate { nProactive.Enabled = cChatProactive.Checked; }; nProactive.Enabled = cChatProactive.Checked;
            var c02 = cell(); cChatMemory = IconCheck(c02, FlatIcon.Memory, Loc.T("기억하기"), o.Memory, Loc.T("대화에서 알게 된 사실을 한두 줄로 적어 둬요.\n이 PC 의 파일에만 저장돼요."));
            c02.Controls.Add(IconBtn(FlatIcon.OpenOut, Loc.T("기억 보기 · 지우기"), delegate { new ChatMemoryForm(app.TrayIconImage).ShowDialog(this); }));
            var c12 = cell(); cChatDiary = IconCheck(c12, FlatIcon.Diary, Loc.T("일기 쓰기"), o.Diary, Loc.T("대화가 끝나면 부기가 오늘 이야기를 일기 한두 줄로 적어요.\n이 PC 의 파일(부기_일기.txt)에만 저장돼요."));
            c12.Controls.Add(IconBtn(FlatIcon.OpenOut, Loc.T("일기장 열기"), delegate { new ChatDiaryForm(app.TrayIconImage).ShowDialog(this); }));
            grid.Controls.Add(c00, 0, 0); grid.Controls.Add(c10, 1, 0);
            grid.Controls.Add(c01, 0, 1); grid.Controls.Add(c11, 1, 1);
            var c03 = cell(); cChatScene = IconCheck(c03, FlatIcon.Bulb, Loc.T("일과 · 일정 연출"), o.SceneAi, Loc.T("하루 일과와 M-DeskCal 일정 장면에서 할 말과 몸짓을 AI 가 골라요.\n끄거나 AI 가 대답하지 않으면 정해 둔 말을 해요.\n고를 수 있는 몸짓은 가이드북 응용동작뿐이에요."));
            var c13 = cell(); cChatSchedCloud = IconCheck(c13, FlatIcon.Globe, Loc.T("EXAONE 에 일정 제목 보내기"), o.ScheduleCloud, Loc.T("EXAONE(외부 서비스)을 쓸 때 일정 제목도 보내요.\n끄면 시각과 분류(회의 · 발표 …)만 보내요. 일정 내용은 언제나 보내지 않아요.\n로컬 Ollama 에는 상관없이 제목을 써요."));
            grid.Controls.Add(c02, 0, 2); grid.Controls.Add(c12, 1, 2);
            grid.Controls.Add(c03, 0, 3); grid.Controls.Add(c13, 1, 3);
            c.Controls.Add(grid);
            return page;
        }

        private bool ExaoneSelected { get { return cProvider != null && cProvider.SelectedIndex == 1; } }

        /// <summary>지금 칸에 적힌 모델·주소를 보이고 있던 대화 상대 몫으로 챙겨 둔다.</summary>
        private void StashProviderFields() { chatStash[providerShown * 2] = tChatModel.Text.Trim(); chatStash[providerShown * 2 + 1] = tChatUrl.Text.Trim().TrimEnd('/'); }

        private void ProviderChanged()
        {
            StashProviderFields();
            providerShown = cProvider.SelectedIndex;
            tChatModel.Text = chatStash[providerShown * 2]; tChatUrl.Text = chatStash[providerShown * 2 + 1];
            ShowProviderRows();
            SetChatStatus(Loc.T("○ 아직 확인 안 함"), Color.DimGray);
        }

        private void ShowProviderRows()
        {
            bool exa = ExaoneSelected;
            rowExa.Visible = noteExa.Visible = exa;
            bChatSetup.Visible = bChatSetupCancel.Visible = !exa;   // 자동 설치는 Ollama 몫
        }

        /// <summary>설정 화면에 적힌 값으로 대화 설정을 채운다(연결 확인 · 저장 공용).</summary>
        private void FillChatConnection(ChatOptions c)
        {
            StashProviderFields();
            c.Provider = ExaoneSelected ? "exaone" : "ollama";
            c.Model = chatStash[0].Length > 0 ? chatStash[0] : "gemma4:e2b";
            c.Endpoint = chatStash[1].Length > 0 ? chatStash[1] : "http://localhost:11434";
            c.ExaoneModel = chatStash[2].Length > 0 ? chatStash[2] : ExaoneClient.DefaultModel;
            c.ExaoneEndpoint = chatStash[3].Length > 0 ? chatStash[3] : ExaoneClient.DefaultEndpoint;
            c.ExaoneKey = tExaKey.Text.Trim();
            c.ExaoneEffort = ExaoneClient.Efforts[Math.Max(0, cExaEffort.SelectedIndex)];
        }

        private void SetChatStatus(string text, Color color)
        { chatProbe.ForeColor = color; chatProbe.Text = text; tips.SetToolTip(chatProbe, text); }

        private void ProbeChat()
        {
            var probe = new ChatOptions(); FillChatConnection(probe);
            SetChatStatus(Loc.T("확인하는 중..."), Color.DimGray);
            new System.Threading.Thread(delegate ()
            {
                ProbeResult r = LlmClient.Probe(probe);
                try
                {
                    BeginInvoke(new Action(delegate
                    {
                        string why = r == ProbeResult.Ok ? Loc.T("● 연결됐어요")
                            : r == ProbeResult.ModelMissing ? (probe.IsExaone ? Loc.T("● 모델 이름을 확인해 주세요 (k-exaone_v2.5)") : Loc.T("● 모델이 없어요 — 설치(↓) 단추를 눌러요"))
                            : r == ProbeResult.NoKey ? Loc.T("● API 키를 넣어 주세요")
                            : r == ProbeResult.AuthFailed ? Loc.T("● API 키가 맞지 않아요")
                            : probe.IsExaone ? Loc.T("● 연결 안 됨 — 인터넷 · 서버 주소를 확인해요") : Loc.T("● 연결 안 됨 — Ollama 가 켜져 있나요?");
                        SetChatStatus(why, r == ProbeResult.Ok ? Color.FromArgb(30, 130, 70) : Color.Firebrick);
                    }));
                }
                catch { }
            }) { IsBackground = true }.Start();
        }

        // ───────── AI 자동 설치 (Ollama + 모델) ─────────
        private void StartChatSetup()
        {
            if (setupHandle != null) return;
            string url = tChatUrl.Text.Trim().TrimEnd('/'), model = tChatModel.Text.Trim();
            if (url.Length == 0) url = "http://localhost:11434";
            if (model.Length == 0) model = "gemma4:e2b";
            if (!OllamaSetup.IsLocalEndpoint(url)) { Warn(Loc.T("자동 설치는 서버 주소가 이 PC(localhost)일 때만 쓸 수 있어요.\n다른 PC 의 서버를 쓰는 중이라면 그 PC 에서 직접 설치해 주세요.")); return; }
            var opts = new ChatOptions { Endpoint = url, Model = model };
            var handle = setupHandle = new ChatRequest();
            ShowSetup(Loc.T("시작하는 중..."), -1, true); bChatSetup.Enabled = false; chatSetupBar.Visible = true;
            new System.Threading.Thread(delegate ()
            {
                string err;
                try
                {
                    err = OllamaSetup.Run(opts, handle,
                        (text, pct, cancellable) => PostUi(delegate { ShowSetup(text, pct, cancellable); }),
                        msg =>
                        {
                            bool yes = false;
                            try { Invoke(new Action(delegate { yes = MessageBox.Show(this, msg, Loc.T("부기 · AI 자동 설치"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes; })); } catch { }
                            return yes;
                        });
                }
                catch (Exception e) { err = Loc.T("예상하지 못한 오류가 났어요. (") + e.Message + ")"; }
                PostUi(delegate { FinishSetup(handle, err); });
            }) { IsBackground = true }.Start();
        }

        private void PostUi(Action a) { try { if (!IsDisposed) BeginInvoke(a); } catch { } }

        private void ShowSetup(string text, int pct, bool cancellable)
        {
            SetChatStatus(text, Color.DimGray);
            if (pct < 0) chatSetupBar.Style = ProgressBarStyle.Marquee;
            else { chatSetupBar.Style = ProgressBarStyle.Continuous; chatSetupBar.Value = Math.Min(100, pct); }
            bChatSetupCancel.Enabled = cancellable;
        }

        private void FinishSetup(ChatRequest handle, string err)
        {
            if (setupHandle == handle) setupHandle = null;
            chatSetupBar.Visible = false; bChatSetup.Enabled = true; bChatSetupCancel.Enabled = false;
            if (err == null) SetChatStatus(Loc.T("● 준비 끝 — 'AI 대화 사용'을 켜고 저장하세요"), Color.FromArgb(30, 130, 70));
            else if (err == OllamaSetup.Cancelled) SetChatStatus(Loc.T("취소했어요 — 다시 누르면 이어서 받아요"), Color.DimGray);
            else SetChatStatus(err, Color.Firebrick);
        }

        // ───────── 실시간 표시 ─────────
        private void RefreshLive()
        {
            if (lifeSummary == null) return;
            foreach (var r in alarmRows)   // 한 번만 울리고 스스로 꺼진 알람은 켜기 칸도 함께 끈다
                if (r.Source != null && r.Source.FiredOff) { r.Source.FiredOff = false; r.On.Checked = false; }
            var d = FriendData.Current;
            int sat = Math.Max(0, Math.Min(100, (int)Math.Floor(d.Satiety)));
            lifeSummary.Text = d.Affinity.ToString("N0"); lifeDetail.Text = FriendData.FormatTogether(d.TogetherSeconds);
            satietyBar.Value = sat; satietyNum.Text = sat.ToString();
            snackButton.Enabled = d.CanSnack;
            // 자세한 숫자는 카드 위에 마우스를 올렸을 때의 말풍선으로
            string tip = Loc.TF("친밀도 {0}  ·  함께 {1}", d.Affinity.ToString("N0"), FriendData.FormatTogether(d.TogetherSeconds)) + Loc.TF("\n포만감 {0} / 100  ·  ", sat) + (d.CanSnack ? Loc.T("지금 간식을 줄 수 있어요") : Loc.T("지금은 배가 꽉 찼어요"))
                       + Loc.TF("\n다음 꽃다발: 친밀도 {0}", ((d.Affinity / 100 + 1) * 100).ToString("N0")) + Loc.T("\n(간식 +25씩 · 함께한 시간 1분마다 친밀도 +1)");
            if (tip != lifeTip)
            {
                lifeTip = tip; tips.SetToolTip(lifeCard, tip);
                foreach (Control c in lifeCard.Controls) if (c != snackButton) tips.SetToolTip(c, tip);
            }
            string[] keys = { "dance", "dizzy", "pilot" }; int found = 0;
            for (int i = 0; i < keys.Length; i++) { bool ok = d.Discoveries.Contains(keys[i]); secretBadge[i].Found = ok; if (ok) found++; }
            secretCount.Text = found + " / 3";
            RefreshRoster();
        }

        // ───────── 저장 ─────────
        private static string Norm(string v) { TimeSpan t = Settings.ParseTime(v).Value; return string.Format("{0:00}:{1:00}", t.Hours, t.Minutes); }
        private void Warn(string m) { MessageBox.Show(this, m, Loc.T("부기"), MessageBoxButtons.OK, MessageBoxIcon.Asterisk); }

        private bool Apply()
        {
            languageChanged = false;
            if (!Settings.ParseTime(tLunch.Text).HasValue) { nav.SelectedIndex = AlarmPage; Warn(Loc.T("점심 시간을 12:00처럼 적어 주세요.")); tLunch.Focus(); return false; }
            if (!Settings.ParseTime(tLeave.Text).HasValue) { nav.SelectedIndex = AlarmPage; Warn(Loc.T("퇴근 시간을 18:00처럼 적어 주세요.")); tLeave.Focus(); return false; }
            // EXAONE 으로 처음 바꿀 때: 대화가 PC 밖으로 나간다는 것을 한 번 알리고 동의를 받는다
            if (ExaoneSelected && !ChatOptions.Current.IsExaone && cChat.Checked
                && MessageBox.Show(this, Loc.T("AI 대화 상대를 EXAONE(LG AI연구원 API)으로 바꿀까요?\n\n이제부터 부기와 나눈 대화, 부기가 기억한 내 이야기, 일기 요약 요청이 인터넷을 거쳐 LG AI연구원 서버로 보내져요. 사용량에 따라 요금이 나올 수 있어요."), Loc.T("부기 · AI 대화"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            { cProvider.SelectedIndex = 0; return false; }
            if (ExaoneSelected && cChat.Checked && tExaKey.Text.Trim().Length == 0 && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("EXAONE_API_KEY")))
                Warn(Loc.T("EXAONE API 키가 비어 있어요. 키를 넣기 전까지 부기가 대답하지 못해요."));
            try { StartupOption.SetEnabled(cStartup.Checked); }
            catch (Exception ex) { nav.SelectedIndex = DisplayPage; Warn(Loc.T("자동 시작 설정을 저장하지 못했어요.\n") + ex.Message); return false; }

            // 언어는 저장 파일(Language=)에 같이 적히므로 아래 Save 보다 먼저 바꾼다.
            string newLang = Loc.Codes[Math.Max(0, cLang.SelectedIndex)];
            if (newLang != Loc.Code) { Loc.Set(newLang); languageChanged = true; }

            var o = PlayOptions.Current;
            o.Outfit = cOutfit.Checked; o.OutfitStyle = (OutfitStyle)Math.Max(0, outfitStyle.SelectedIndex); o.AccBag = cAccBag.Checked; o.AccVisor = cAccVisor.Checked; o.AccSunglasses = cAccShades.Checked;
            o.SigFreq = sigFreq.SelectedIndex;
            o.Walls = cWalls.Checked; o.Ceiling = cCeiling.Checked; o.Windows = cWindows.Checked; o.Fullscreen = cFull.Checked;
            o.Idle = cIdle.Checked; o.ShortRest = cShortRest.Checked; o.Focus = cFocus.Checked; o.WorkFocus = cWork.Checked; o.PositionFixed = cPinned.Checked;
            o.Routine = cRoutine.Checked; o.RoutineTalk = cRoutineTalk.Checked; o.ScheduleReact = cSchedule.Checked;
            o.Speed = (double)nSpeed.Value; o.FallSpeed = (double)nFall.Value; o.SlideSpeed = (double)nSlide.Value;
            o.ClickMode = (ClickReaction)Math.Max(0, clickMode.SelectedIndex);
            o.Escape = cursorMode.SelectedIndex == 0; o.Follow = cursorMode.SelectedIndex == 1; o.EscapeDelay = (double)nDelay.Value; o.Secrets = cSecrets.Checked;
            o.HungerMinutes = (int)nHunger.Value; o.HungerCry = cHungerCry.Checked; o.ShowAffinity = cAffinity.Checked;
            o.PetOpacityPercent = (int)nOpacity.Value;
            bool resized = o.PetSizePercent != (int)nPetSize.Value; o.PetSizePercent = (int)nPetSize.Value;
            Settings s = app.Settings;
            s.HourlyOn = cHourly.Checked; s.HourlyWindow = cPopup.Checked; s.AlertPet = cAlertPet.Checked; s.EdgeGlow = cGlow.Checked;
            s.EdgeGlowTheme = glowTheme.SelectedIndex; s.EdgeGlowWidth = glowWidth.SelectedIndex; s.EdgeGlowStrength = glowStrength.SelectedIndex;
            s.QuietWeekdays = cQuiet.Checked; s.QuietStart = (int)nStart.Value; s.QuietEnd = (int)nEnd.Value;
            s.LunchOn = cLunch.Checked; s.LunchTime = Norm(tLunch.Text); s.LunchMsg = tLunchMsg.Text.Trim();
            s.LeaveOn = cLeave.Checked; s.LeaveTime = Norm(tLeave.Text); s.LeaveMsg = tLeaveMsg.Text.Trim();
            s.NapOn = cNap.Checked; s.NapMinutes = (int)nNap.Value;
            // 내 알람: 시각이 그대로인 알람은 오늘 울렸는지(Done)를 이어받는다
            var made = new List<UserAlarm>();
            foreach (var r in alarmRows)
            {
                string t = r.Time.Value.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture);
                var u = new UserAlarm { On = r.On.Checked, Repeat = r.Repeat.Checked, Time = t, Msg = r.Msg.Text.Trim() };
                if (r.Source != null && r.Source.Time == t) u.Done = r.Source.Done;
                r.Source = u; made.Add(u);   // 다음 저장 때 이어받을 수 있게
            }
            s.Alarms = made.OrderBy(u => u.Time, StringComparer.Ordinal).ToList();
            if (s.LunchMsg.Length == 0) s.LunchMsg = Loc.T("점심 먹으러 가자!");
            if (s.LeaveMsg.Length == 0) s.LeaveMsg = Loc.T("퇴근이다! 오늘도 수고했어");
            if (languageChanged) { s.LunchMsg = Loc.Retarget(s.LunchMsg, "점심 먹으러 가자!"); s.LeaveMsg = Loc.Retarget(s.LeaveMsg, "퇴근이다! 오늘도 수고했어"); }   // 기본 문구면 새 언어의 기본 문구로

            var chat = ChatOptions.Current;
            chat.Enabled = cChat.Checked; FillChatConnection(chat);
            chat.Mode = Math.Max(0, cMode.SelectedIndex); chat.Hotkey = cChatKey.Checked; chat.HotkeyMods = hkBox.Mods; chat.HotkeyKey = hkBox.Key; chat.Sound = cChatSound.Checked; chat.Proactive = cChatProactive.Checked; chat.ProactiveMinutes = (int)nProactive.Value; chat.Memory = cChatMemory.Checked; chat.Chips = cChatChips.Checked; chat.Diary = cChatDiary.Checked; chat.SceneAi = cChatScene.Checked; chat.ScheduleCloud = cChatSchedCloud.Checked;

            app.OnSettingsChanged();
            if (resized) app.ApplyCharacterSize();
            app.ApplyCharacterSettings(); app.Chat.ApplyOptions(); app.Chat.ModeChanged();
            if (chat.Enabled && chat.Hotkey && !app.Chat.HotkeyRegistered) Warn(Loc.TF("단축키 {0} 는 다른 프로그램이 이미 쓰고 있어서 등록하지 못했어요. 다른 조합을 골라 주세요.", ChatHotkey.Text(chat.HotkeyMods, chat.HotkeyKey)));
            if (languageChanged) app.OnLanguageChanged();
            if (app.Notes != null) { app.Notes.DefaultColor = NoteColors.All[Math.Max(0, noteColor.SelectedIndex)]; app.Notes.DefaultSize = (NoteSizePreset)Math.Max(0, noteSize.SelectedIndex); }
            bool ok = s.Save() & o.Save() & chat.Save();
            status.Text = ok ? Loc.T("저장했어요.") : Loc.T("설정 파일을 저장하지 못했어요. 이번에 켜 있는 동안만 적용돼요.");
            if (!ok) Warn(status.Text);
            return true;
        }
    }
}
