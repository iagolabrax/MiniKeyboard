using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace MiniKeyboard
{
    public sealed class MainForm : Form
    {
        // ---- Estado ----
        private readonly ProfileStore _profile;
        private readonly KeyboardDevice _dev = new KeyboardDevice();
        private int _slot;
        private bool _busy;          // enviando al teclado
        private bool _checking;      // comprobando conexión en segundo plano
        private bool _recording;
        private bool _refreshing;    // evita bucles al actualizar controles
        private int _page;           // pestaña de la paleta
        private readonly float _scale;

        private static readonly int[] DelaySteps = { 0, 10, 20, 30, 50, 75, 100, 150, 200, 300, 500, 750, 1000, 1500, 2000, 3000, 4000, 5000, 6000 };

        // ---- Controles (se crean de nuevo al cambiar de tema) ----
        private UiButton _profileButton;
        private Label _lblProfileState;
        private readonly List<UiButton> _themeButtons = new List<UiButton>();
        private Pill _conn;
        private KeyboardView _view;
        private UiButton _viewRight, _viewUpright;
        private Label _lblKnobs;
        private ColumnStyle _leftCol;
        private Label _lblSlot, _lblLayerTag, _lblAssign, _lblPendingNote, _lblHint, _lblDelayValue;
        private FlowLayoutPanel _delayRow;
        private UiButton _btnUndo, _btnClear, _btnRecord;
        private readonly UiButton[] _modToggles = new UiButton[8];
        private readonly UiButton[] _tabButtons = new UiButton[4];
        private readonly Panel[] _pages = new Panel[4];
        private Label _lblStatus;
        private UiButton _btnSave, _btnResend;
        private TableLayoutPanel _content;
        private readonly System.Windows.Forms.Timer _connTimer = new System.Windows.Forms.Timer();
        private ToolTip _tips = new ToolTip();

        // Acciones (F13–F24), segundo plano y modo prueba
        private readonly ActionHost _actions = new ActionHost();
        private string _hotkeySignature;
        private NotifyIcon _tray;
        private bool _exiting;
        private bool _startHidden;
        private TestDialog _test;
        private UiButton _btnStartup, _btnBackground;
        public static readonly int ShowMessage = SafeRegisterMessage();

        private static int SafeRegisterMessage()
        {
            try { return RegisterWindowMessage("MiniKeyboard.Mostrar"); } catch { return 0; }
        }

        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        private static extern int RegisterWindowMessage(string name);

        private static readonly byte[] ModBits = { KeyCodes.LCtrl, KeyCodes.LShift, KeyCodes.LAlt, KeyCodes.LWin, KeyCodes.RCtrl, KeyCodes.RShift, KeyCodes.RAlt, KeyCodes.RWin };
        private static readonly string[] ModLabels = { "Ctrl", "Shift", "Alt", "Win", "Ctrl dcha", "Shift dcha", "AltGr", "Win dcha" };

        public MainForm(bool startHidden = false)
        {
            _startHidden = startHidden;
            using (var g = CreateGraphics()) _scale = g.DpiX / 96f;
            _profile = ProfileStore.Load(ProfileStore.DefaultPath);
            Theme.P = Palette.Find(_profile.Theme);

            Text = "Mini Keyboard";
            Font = new Font("Segoe UI", 9.75f);
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(S(1290), S(820));
            MinimumSize = new Size(S(1170), S(760));
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            _refreshing = true;
            BuildUi();
            _refreshing = false;
            SelectSlot(0);

            _connTimer.Interval = 1500;
            _connTimer.Tick += (s, e) => CheckConnection();
            _connTimer.Start();
            Shown += (s, e) => CheckConnection();

            _actions.Message += (text, error) => ShowNotice(text, error);
            BuildTray();
            UpdateHotkeys();
            if (_startHidden) CheckConnection();
        }

        // ---- Arranque oculto (junto al reloj) ----

        protected override void SetVisibleCore(bool value)
        {
            if (_startHidden && !IsHandleCreated)
            {
                _startHidden = false;
                CreateHandle();
                value = false;
            }
            base.SetVisibleCore(value);
            UpdateAnimation();
            UpdateTrayVisibility();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            UpdateAnimation();
        }

        private void UpdateAnimation()
        {
            Animator.Paused = !Visible || WindowState == FormWindowState.Minimized;   // no gastar CPU si no se ve
        }

        private void BuildTray()
        {
            _tray = new NotifyIcon { Text = "Mini Keyboard", Icon = Icon ?? SystemIcons.Application };
            var menu = new ContextMenuStrip { Renderer = new ThemedMenuRenderer(), Font = new Font("Segoe UI", 10f) };
            menu.Items.Add(MenuAction("Abrir Mini Keyboard", ShowFromTray));
            menu.Items.Add(MenuAction("Modo prueba…", () => { ShowFromTray(); OpenTestMode(); }));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(MenuAction("Salir", ExitApp));
            menu.Opening += (s, e) => menu.Renderer = new ThemedMenuRenderer();
            _tray.ContextMenuStrip = menu;
            _tray.DoubleClick += (s, e) => ShowFromTray();
            _tray.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) ShowFromTray(); };
            UpdateTrayVisibility();
        }

        private void UpdateTrayVisibility()
        {
            if (_tray == null) return;
            _tray.Visible = !Visible || _actions.Count > 0;
            var on = _profile.OnKeyboard >= 0 && _profile.OnKeyboard < _profile.Profiles.Count ? _profile.Profiles[_profile.OnKeyboard].Name : "—";
            string t = "Mini Keyboard · " + on;
            _tray.Text = t.Length > 63 ? t.Substring(0, 63) : t;
        }

        private void ShowFromTray()
        {
            Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
            BringToFront();
            UpdateTrayVisibility();
            RefreshAll();
        }

        private void HideToTray()
        {
            StopRecording();
            Hide();
            UpdateTrayVisibility();
            if (!_profile.TrayHintShown)
            {
                _profile.TrayHintShown = true;
                SaveProfile();
                _tray.ShowBalloonTip(5000, "Mini Keyboard sigue aquí",
                    "Se queda junto al reloj para que funcionen tus acciones (abrir programas, volumen…). Para cerrarlo del todo: clic derecho → Salir.", ToolTipIcon.Info);
            }
        }

        private void ExitApp()
        {
            if (_busy) { ShowFromTray(); Status("Espera a que termine de guardar en el teclado.", Theme.Accent); return; }
            _exiting = true;
            Close();
        }

        private void ShowNotice(string text, bool error)
        {
            if (Visible) Status(text, error ? Theme.Error : Theme.TextMuted);
            else if (_tray != null && _tray.Visible) _tray.ShowBalloonTip(4000, "Mini Keyboard", text, error ? ToolTipIcon.Warning : ToolTipIcon.Info);
        }

        // ---- Atajos globales de las acciones ----

        /// <summary>El perfil que tiene el teclado es el que manda (si no se sabe, el que se está editando).</summary>
        private KeyProfile HotkeyProfile =>
            _profile.OnKeyboard >= 0 && _profile.OnKeyboard < _profile.Profiles.Count ? _profile.Profiles[_profile.OnKeyboard] : Prof;

        private void UpdateHotkeys()
        {
            var p = HotkeyProfile;
            var sig = string.Join("|", Enumerable.Range(0, Slots.Count).Where(SlotAvailable)
                .Select(i => p.Bindings[i]).Where(b => b.Kind == BindingKind.Action).Select(b => b.Serialize()).ToArray());
            if (sig == _hotkeySignature) return;
            _hotkeySignature = sig;
            _actions.Update(p, SlotAvailable);
            if (_actions.Conflicts.Count > 0)
                ShowNotice("Otro programa ya usa la tecla de: " + string.Join(", ", _actions.Conflicts.ToArray()) + ". Esas acciones no funcionarán.", true);
            UpdateTrayVisibility();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            DarkMode.TitleBar(this, Theme.P.Dark);
        }

        private static readonly Image Logo = LoadLogo();

        private static Image LoadLogo()
        {
            try
            {
                using (var st = typeof(MainForm).Assembly.GetManifestResourceStream("MiniKeyboard.logo.png"))
                    return st == null ? null : new Bitmap(st);
            }
            catch { return null; }
        }

        private int S(int v) => (int)Math.Round(v * _scale);
        private float S(float v) => v * _scale;

        private DeviceModel CurrentModel =>
            _dev.Model ?? DeviceModel.Known.FirstOrDefault(m => m.ProductId == _profile.LastProductId);

        private int MaxStrokes => CurrentModel?.MaxKeystrokes ?? 5;

        private KeyProfile Prof => _profile.Current;
        private Binding Current => Prof.Bindings[_slot];

        // =====================================================================
        //  Temas
        // =====================================================================

        private void ApplyTheme(Palette p)
        {
            if (_busy || p == Theme.P) return;
            StopRecording();
            Theme.P = p;
            _profile.Theme = p.Id;
            SaveProfile();

            string status = _lblStatus?.Text;
            SuspendLayout();
            var old = Controls.Cast<Control>().ToList();
            Controls.Clear();
            foreach (var c in old) c.Dispose();
            _tips.Dispose();
            _tips = new ToolTip();
            _themeButtons.Clear();

            _refreshing = true;
            BuildUi();
            _refreshing = false;
            ResumeLayout(true);

            DarkMode.TitleBar(this, p.Dark);
            RefreshAll();
            Status("Tema: " + p.Name, Theme.TextMuted);
            Invalidate(true);
        }

        // =====================================================================
        //  Construcción de la ventana
        // =====================================================================

        private void BuildUi()
        {
            SuspendLayout();
            BackColor = Theme.Back;
            ForeColor = Theme.Text;

            var top = BuildTopBar();
            var bottom = BuildBottomBar();

            _content = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Padding = new Padding(S(16), S(16), S(16), S(14)),
                BackColor = Theme.Back
            };
            _leftCol = new ColumnStyle(SizeType.Absolute, LeftColumnWidth);
            _content.ColumnStyles.Add(_leftCol);
            _content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            _content.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            _content.Controls.Add(BuildKeyboardCard(), 0, 0);

            var right = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = new Padding(S(14), 0, 0, 0), Padding = new Padding(0), BackColor = Theme.Back };
            right.RowStyles.Add(new RowStyle(SizeType.Absolute, S(236)));
            right.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            right.Controls.Add(BuildInfoCard(), 0, 0);
            right.Controls.Add(BuildPaletteCard(), 0, 1);
            _content.Controls.Add(right, 1, 0);

            Controls.Add(_content);
            Controls.Add(bottom);
            Controls.Add(top);
            ResumeLayout(true);
        }

        private Label MakeLabel(string text, float size = 9.75f, bool bold = false, Color? color = null)
        {
            return new Label
            {
                Text = text, AutoSize = true, BackColor = Color.Transparent,
                Font = new Font(bold ? "Segoe UI Semibold" : "Segoe UI", size),
                ForeColor = color ?? Theme.Text
            };
        }

        private Control BuildTopBar()
        {
            var top = new Panel { Dock = DockStyle.Top, Height = S(64), Width = ClientSize.Width, BackColor = Theme.Header };
            top.Controls.Add(new RgbLine { Dock = DockStyle.Bottom, Height = Math.Max(2, S(2)) });
            top.Paint += (s, e) =>
            {
                var g = e.Graphics;
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                using (var p = new Pen(Theme.Border)) g.DrawLine(p, 0, top.Height - 1, top.Width, top.Height - 1);
                // Logotipo: el mismo dibujo que el icono del programa
                if (Logo != null)
                {
                    g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    g.DrawImage(Logo, new Rectangle(S(18), S(12), S(40), S(40)));
                }
            };
            var title = new Label { Text = "MINI KEYBOARD", AutoSize = true, BackColor = Color.Transparent, Font = Theme.Head(14f), ForeColor = Theme.Text };
            title.Location = new Point(S(62), S(18));
            top.Controls.Add(title);

            var lblProfile = MakeLabel("Perfil", 9.75f, false, Theme.TextMuted);
            lblProfile.Location = new Point(S(262), S(22));
            top.Controls.Add(lblProfile);
            _profileButton = new UiButton("", UiVariant.Secondary) { Size = new Size(S(230), S(34)), Location = new Point(S(312), S(15)), Font = new Font("Segoe UI Semibold", 9.75f) };
            _profileButton.Click += (s, e) => { if (_profileButton.Enabled) ShowProfileMenu(); };
            _tips.SetToolTip(_profileButton, "Cambiar de perfil, crear uno nuevo, renombrarlo o borrarlo");
            top.Controls.Add(_profileButton);
            _lblProfileState = MakeLabel("", 9f, false, Theme.TextMuted);
            _lblProfileState.Location = new Point(S(552), S(23));
            top.Controls.Add(_lblProfileState);

            _conn = new Pill { Size = new Size(S(300), S(34)), Anchor = AnchorStyles.Top | AnchorStyles.Right, Font = new Font("Segoe UI Semibold", 9.25f) };
            _conn.Location = new Point(top.Width - _conn.Width - S(18), S(15));
            top.Controls.Add(_conn);

            // Temas: una muestra de color por tema
            var settings = new UiButton("⚙", UiVariant.Ghost) { Size = new Size(S(36), S(34)), Anchor = AnchorStyles.Top | AnchorStyles.Right, Font = new Font("Segoe UI Symbol", 12f) };
            settings.Location = new Point(_conn.Left - settings.Width - S(10), S(15));
            settings.Click += (s, e) => ShowSettingsMenu(settings);
            _tips.SetToolTip(settings, "Exportar e importar perfiles, modo prueba, iniciar con Windows…");
            top.Controls.Add(settings);

            int x = settings.Left - S(16);
            for (int i = Palette.All.Count - 1; i >= 0; i--)
            {
                var p = Palette.All[i];
                var b = new UiButton("", UiVariant.Ghost)
                {
                    Size = new Size(S(30), S(30)), Swatch = p.Accent, Swatch2 = p.Accent2, RainbowSwatch = p.Rainbow, Radius = 15,
                    Anchor = AnchorStyles.Top | AnchorStyles.Right, Checked = p == Theme.P
                };
                x -= b.Width + S(4);
                b.Location = new Point(x, S(17));
                b.Click += (s, e) => ApplyTheme(p);
                _tips.SetToolTip(b, "Tema " + p.Name);
                _themeButtons.Add(b);
                top.Controls.Add(b);
            }
            // (sin rótulo «Tema»: cada muestra de color tiene su ayuda emergente)
            return top;
        }

        private Control BuildBottomBar()
        {
            var bottom = new Panel { Dock = DockStyle.Bottom, Height = S(74), Width = ClientSize.Width, BackColor = Theme.Header };
            bottom.Paint += (s, e) => { using (var p = new Pen(Theme.Border)) e.Graphics.DrawLine(p, 0, 0, bottom.Width, 0); };

            _btnSave = new UiButton("Guardar en el teclado", UiVariant.Primary)
            {
                Size = new Size(S(300), S(46)), Anchor = AnchorStyles.Top | AnchorStyles.Right, Radius = 10,
                Font = Theme.Head(11.5f)
            };
            _btnSave.Location = new Point(bottom.Width - _btnSave.Width - S(18), S(14));
            _btnSave.Click += (s, e) => { if (_btnSave.Enabled) SaveToKeyboard(false); };
            bottom.Controls.Add(_btnSave);

            _btnResend = new UiButton("Volver a enviar todo", UiVariant.Ghost) { Size = new Size(S(170), S(40)), Anchor = AnchorStyles.Top | AnchorStyles.Right };
            _btnResend.Location = new Point(_btnSave.Left - _btnResend.Width - S(10), S(17));
            _btnResend.Click += (s, e) => { if (_btnResend.Enabled) SaveToKeyboard(true); };
            bottom.Controls.Add(_btnResend);

            _lblStatus = new Label
            {
                AutoSize = false, Location = new Point(S(22), S(12)), Size = new Size(_btnResend.Left - S(40), S(50)),
                TextAlign = ContentAlignment.MiddleLeft, Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                ForeColor = Theme.TextMuted, BackColor = Color.Transparent
            };
            bottom.Controls.Add(_lblStatus);
            return bottom;
        }

        private int LeftColumnWidth => _profile.View == 1 ? S(440) : S(630);

        private Control BuildKeyboardCard()
        {
            var card = new Card { Dock = DockStyle.Fill, Margin = new Padding(0), Padding = new Padding(S(18), S(14), S(18), S(12)) };

            var head = new FlowLayoutPanel { Dock = DockStyle.Top, Height = S(44), WrapContents = false, BackColor = Theme.Surface };
            var t = MakeLabel("TU TECLADO", 12f, true);
            t.Font = Theme.Head(12.5f);
            t.Margin = new Padding(0, S(6), S(16), 0);
            head.Controls.Add(t);
            _viewRight = new UiButton("Ruedas a la derecha") { Size = new Size(S(156), S(32)), Margin = new Padding(0, S(2), S(6), 0) };
            _viewUpright = new UiButton("Recto") { Size = new Size(S(84), S(32)), Margin = new Padding(0, S(2), 0, 0) };
            _tips.SetToolTip(_viewUpright, "Ruedas arriba, lejos de ti");
            _viewRight.Click += (s, e) => SetView(0);
            _viewUpright.Click += (s, e) => SetView(1);
            head.Controls.Add(_viewRight);
            head.Controls.Add(_viewUpright);

            _view = new KeyboardView { Dock = DockStyle.Fill, Upright = _profile.View == 1 };
            _view.AssignmentOf = slot => Prof.Bindings[slot].Describe();
            _view.PendingOf = slot => _profile.CurrentIsOnKeyboard && Prof.Pending[slot];
            _view.SlotClicked += SelectSlot;

            _lblKnobs = new Label { Dock = DockStyle.Bottom, Height = S(48), ForeColor = Theme.TextMuted, BackColor = Theme.Surface, Font = new Font("Segoe UI", 9f), Padding = new Padding(S(2), S(6), 0, 0) };
            var legend = new Label
            {
                Dock = DockStyle.Bottom, Height = S(22), ForeColor = Theme.Pending, BackColor = Theme.Surface, Font = new Font("Segoe UI", 9f),
                Text = "● = cambiado, falta guardarlo en el teclado"
            };

            card.Controls.Add(_view);
            card.Controls.Add(_lblKnobs);
            card.Controls.Add(legend);
            card.Controls.Add(head);
            return card;
        }

        private void SetView(int view)
        {
            if (_profile.View == view) return;
            _profile.View = view;
            SaveProfile();
            _view.Upright = view == 1;
            _leftCol.Width = LeftColumnWidth;
            RefreshAll();
        }

        private Control BuildInfoCard()
        {
            var card = new Card { Dock = DockStyle.Fill, Margin = new Padding(0), Padding = new Padding(S(20), S(16), S(18), S(12)) };
            var flow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = Theme.Surface };
            card.Controls.Add(flow);

            var titleRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 0, 0, S(4)), BackColor = Theme.Surface };
            _lblSlot = MakeLabel("", 13f, true);
            _lblSlot.Font = Theme.Head(14f);
            _lblSlot.Margin = new Padding(0, 0, S(8), 0);
            _lblLayerTag = MakeLabel("", 9.5f, false, Theme.Accent);
            _lblLayerTag.Margin = new Padding(0, S(5), 0, 0);
            titleRow.Controls.Add(_lblSlot);
            titleRow.Controls.Add(_lblLayerTag);

            _lblAssign = MakeLabel("", 13.5f);
            _lblAssign.Margin = new Padding(0, 0, 0, S(2));
            _lblPendingNote = MakeLabel("Cambiado. Falta pulsar «Guardar en el teclado».", 9f, false, Theme.Pending);
            _lblPendingNote.Margin = new Padding(0, 0, 0, S(6));

            var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, S(6), 0, S(6)), BackColor = Theme.Surface };
            _btnUndo = new UiButton("Quitar la última") { Size = new Size(S(132), S(34)), Margin = new Padding(0, 0, S(6), 0) };
            _btnUndo.Click += (s, e) => { if (_btnUndo.Enabled) UndoStroke(); };
            _btnClear = new UiButton("Dejar sin función") { Size = new Size(S(138), S(34)), Margin = new Padding(0, 0, S(6), 0) };
            _btnClear.Click += (s, e) => { StopRecording(); SetBinding(Binding.Empty()); };
            _btnRecord = new UiButton("● Grabar desde mi teclado") { Size = new Size(S(214), S(34)), Margin = new Padding(0) };
            _btnRecord.Click += (s, e) => { if (_recording) StopRecording(); else StartRecording(); };
            row.Controls.Add(_btnUndo);
            row.Controls.Add(_btnClear);
            row.Controls.Add(_btnRecord);

            _delayRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, S(4), 0, 0), BackColor = Theme.Surface };
            var lblDelay = MakeLabel("Pausa entre pulsaciones", 9.5f, false, Theme.TextMuted);
            lblDelay.Margin = new Padding(0, S(7), S(10), 0);
            var minus = new UiButton("−") { Size = new Size(S(32), S(30)), Margin = new Padding(0) };
            _lblDelayValue = new Label { AutoSize = false, Size = new Size(S(78), S(30)), TextAlign = ContentAlignment.MiddleCenter, ForeColor = Theme.Text, BackColor = Theme.Surface, Margin = new Padding(0) };
            var plus = new UiButton("+") { Size = new Size(S(32), S(30)), Margin = new Padding(0) };
            minus.Click += (s, e) => StepDelay(-1);
            plus.Click += (s, e) => StepDelay(+1);
            _delayRow.Controls.AddRange(new Control[] { lblDelay, minus, _lblDelayValue, plus });

            _lblHint = MakeLabel("", 9f, false, Theme.TextMuted);
            _lblHint.Margin = new Padding(0, S(8), 0, 0);

            flow.Controls.AddRange(new Control[] { titleRow, _lblAssign, _lblPendingNote, row, _delayRow, _lblHint });
            flow.SizeChanged += (s, e) =>
            {
                int w = Math.Max(S(150), flow.ClientSize.Width - S(4));
                _lblAssign.MaximumSize = new Size(w, S(56));
                _lblHint.MaximumSize = new Size(w, 0);
            };
            return card;
        }

        private void StepDelay(int dir)
        {
            if (_busy || Current.Kind != BindingKind.Keys) return;
            int cur = Current.DelayMs;
            int idx = Array.FindIndex(DelaySteps, v => v >= cur);
            if (idx < 0) idx = DelaySteps.Length - 1;
            if (dir > 0) idx = DelaySteps[idx] > cur ? idx : Math.Min(DelaySteps.Length - 1, idx + 1);
            else idx = Math.Max(0, idx - 1);
            var b = Current.Clone();
            b.DelayMs = DelaySteps[idx];
            SetBinding(b);
        }

        // ---- Paleta: pestañas propias (las de Windows no se pueden poner oscuras) ----

        private Control BuildPaletteCard()
        {
            var card = new Card { Dock = DockStyle.Fill, Margin = new Padding(0, S(14), 0, 0), Padding = new Padding(S(16), S(12), S(10), S(10)) };

            var tabs = new FlowLayoutPanel { Dock = DockStyle.Top, Height = S(46), WrapContents = false, BackColor = Theme.Surface };
            string[] names = { "Teclado", "Multimedia", "Ratón", "Acciones" };
            for (int i = 0; i < names.Length; i++)
            {
                int idx = i;
                var b = new UiButton(names[i].ToUpperInvariant(), UiVariant.Ghost) { Size = new Size(S(108), S(34)), Margin = new Padding(0, 0, S(6), 0), Font = Theme.Head(10f) };
                b.Click += (s, e) => ShowPage(idx);
                _tabButtons[i] = b;
                tabs.Controls.Add(b);
            }

            // Luces: este teclado no tiene, así que la pestaña sale en gris como no disponible.
            var leds = new UiButton("LUCES", UiVariant.Ghost) { Size = new Size(S(92), S(34)), Margin = new Padding(0), Font = Theme.Head(10f), LooksDisabled = true, Cursor = Cursors.Default };
            _tips.SetToolTip(leds, "No disponible: tu teclado no tiene luces");
            leds.Click += (s, e) => Status("Las luces no están disponibles: tu teclado no tiene LED montados.", Theme.TextMuted);
            tabs.Controls.Add(leds);

            var host = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Surface, Padding = new Padding(0, S(6), 0, 0) };
            _pages[0] = BuildKeysPage();
            _pages[1] = BuildMediaPage();
            _pages[2] = BuildMousePage();
            _pages[3] = BuildActionsPage();
            foreach (var p in _pages) { p.Dock = DockStyle.Fill; p.BackColor = Theme.Surface; host.Controls.Add(p); }

            card.Controls.Add(host);
            card.Controls.Add(tabs);
            ShowPage(_page);
            return card;
        }

        private void ShowPage(int idx)
        {
            _page = idx;
            for (int i = 0; i < _pages.Length; i++)
            {
                if (_pages[i] != null) _pages[i].Visible = i == idx;
                if (_tabButtons[i] != null) _tabButtons[i].Checked = i == idx;
            }
        }

        private Panel BuildKeysPage()
        {
            var page = new Panel();

            var keys = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoScroll = true, WrapContents = true, BackColor = Theme.Surface, Padding = new Padding(0, S(2), 0, 0) };
            var mods = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true, BackColor = Theme.Surface, Padding = new Padding(0, 0, 0, S(2)) };

            var lm = MakeLabel("Mantener", 9.5f, false, Theme.TextMuted);
            lm.Margin = new Padding(0, S(8), S(8), 0);
            mods.Controls.Add(lm);
            for (int i = 0; i < ModBits.Length; i++)
            {
                var b = new UiButton(ModLabels[i]) { Height = S(32), Margin = new Padding(0, S(2), S(5), S(4)) };
                b.FitWidth(S(52), S(10));
                if (i == 4) b.Margin = new Padding(S(10), S(2), S(5), S(4));
                b.Click += (s, e) => b.Checked = !b.Checked;
                _modToggles[i] = b;
                mods.Controls.Add(b);
            }
            var btnModOnly = new UiButton("+ solo modificador", UiVariant.Ghost) { Height = S(32), Margin = new Padding(S(8), S(2), 0, S(4)) };
            btnModOnly.FitWidth(S(100), S(10));
            _tips.SetToolTip(btnModOnly, "Añade una pulsación de solo Ctrl, Shift, Alt o Win");
            btnModOnly.Click += (s, e) =>
            {
                byte m = ToggledModifiers();
                if (m == 0) { Status("Marca primero Ctrl, Shift, Alt o Win.", Theme.TextMuted); return; }
                AddStroke(0, m);
            };
            mods.Controls.Add(btnModOnly);

            var help = new Label
            {
                Dock = DockStyle.Top, Height = S(28), ForeColor = Theme.TextMuted, BackColor = Theme.Surface, Font = new Font("Segoe UI", 9f), AutoEllipsis = true,
                Text = "Marca los modificadores y luego la tecla (p. ej. Ctrl + C). Cada clic añade una pulsación."
            };

            string lastGroup = null;
            foreach (var k in KeyCodes.All)
            {
                if (k.Group != lastGroup)
                {
                    var head = MakeLabel(k.Group.ToUpperInvariant(), 8.25f, true, Theme.TextMuted);
                    head.Font = Theme.Head(8.5f);
                    head.Margin = new Padding(S(2), lastGroup == null ? S(2) : S(12), 0, S(5));
                    if (lastGroup != null) keys.SetFlowBreak(keys.Controls[keys.Controls.Count - 1], true);
                    keys.Controls.Add(head);
                    keys.SetFlowBreak(head, true);
                    lastGroup = k.Group;
                }
                var info = k;
                var b = new UiButton(k.Label) { Height = S(36), Margin = new Padding(0, 0, S(5), S(5)), Font = new Font("Segoe UI", 9.75f) };
                b.FitWidth(S(44), S(9));
                b.Click += (s, e) => AddStroke(info.Code, ToggledModifiers());
                if (k.Name != k.Label) _tips.SetToolTip(b, k.Name);
                keys.Controls.Add(b);
            }
            DarkMode.ScrollBars(keys, Theme.P.Dark);

            page.Controls.Add(keys);
            page.Controls.Add(help);
            page.Controls.Add(mods);
            return page;
        }

        private Panel BuildMediaPage()
        {
            var page = new Panel();
            var flow = new FlowLayoutPanel { Dock = DockStyle.Fill, BackColor = Theme.Surface, AutoScroll = true };
            foreach (MediaKey m in Enum.GetValues(typeof(MediaKey)))
            {
                var mk = m;
                var b = new UiButton(Binding.MediaName(m)) { Size = new Size(S(178), S(50)), Margin = new Padding(0, 0, S(8), S(8)), Radius = 10 };
                b.Click += (s, e) => { StopRecording(); SetBinding(new Binding { Kind = BindingKind.Media, Media = mk }); };
                flow.Controls.Add(b);
            }
            page.Controls.Add(flow);
            return page;
        }

        private Panel BuildMousePage()
        {
            var page = new Panel();
            var flow = new FlowLayoutPanel { Dock = DockStyle.Fill, BackColor = Theme.Surface, AutoScroll = true };
            // Las mismas opciones que el programa original.
            var options = new List<Tuple<byte, sbyte, byte>>
            {
                Tuple.Create((byte)1, (sbyte)0, (byte)0), Tuple.Create((byte)4, (sbyte)0, (byte)0), Tuple.Create((byte)2, (sbyte)0, (byte)0),
                Tuple.Create((byte)0, (sbyte)1, (byte)0), Tuple.Create((byte)0, (sbyte)-1, (byte)0),
                Tuple.Create((byte)0, (sbyte)1, (byte)1), Tuple.Create((byte)0, (sbyte)-1, (byte)1),
                Tuple.Create((byte)0, (sbyte)1, (byte)2), Tuple.Create((byte)0, (sbyte)-1, (byte)2),
                Tuple.Create((byte)0, (sbyte)1, (byte)4), Tuple.Create((byte)0, (sbyte)-1, (byte)4),
            };
            foreach (var o in options)
            {
                var opt = o;
                var b = new UiButton(Binding.MouseName(o.Item1, o.Item2, o.Item3)) { Size = new Size(S(178), S(40)), Margin = new Padding(0, 0, S(8), S(8)) };
                b.Click += (s, e) =>
                {
                    StopRecording();
                    SetBinding(new Binding { Kind = BindingKind.Mouse, MouseButtons = opt.Item1, MouseWheel = opt.Item2, MouseModifier = opt.Item3 });
                };
                flow.Controls.Add(b);
                if (o.Item2 == 0 && o.Item1 == 2) flow.SetFlowBreak(b, true);
                if (o.Item2 == -1) flow.SetFlowBreak(b, true);
            }
            page.Controls.Add(flow);
            return page;
        }

        // =====================================================================
        //  Acciones (abrir programas, carpetas, webs y volumen por aplicación)
        // =====================================================================

        private Panel BuildActionsPage()
        {
            var page = new Panel();
            var flow = new FlowLayoutPanel { Dock = DockStyle.Fill, BackColor = Theme.Surface, AutoScroll = true, FlowDirection = FlowDirection.LeftToRight };

            Label Head(string text, bool first = false)
            {
                var h = MakeLabel(text.ToUpperInvariant(), 8.5f, true, Theme.TextMuted);
                h.Font = Theme.Head(8.5f);
                h.Margin = new Padding(S(2), first ? S(2) : S(12), 0, S(5));
                return h;
            }
            void Break(Control c) => flow.SetFlowBreak(c, true);
            UiButton Btn(string text, int w, Action click)
            {
                var b = new UiButton(text) { Size = new Size(S(w), S(40)), Margin = new Padding(0, 0, S(8), S(8)), Radius = 9 };
                b.Click += (s, e) => click();
                flow.Controls.Add(b);
                return b;
            }

            var intro = MakeLabel("Lo hace el programa, no el teclado: la tecla envía F13–F24 y Mini Keyboard, que se queda junto al reloj, abre lo que elijas.", 9f, false, Theme.TextMuted);
            intro.MaximumSize = new Size(S(540), 0);
            intro.Margin = new Padding(S(2), 0, 0, S(4));
            flow.Controls.Add(intro); Break(intro);

            var h1 = Head("Abrir"); flow.Controls.Add(h1); Break(h1);
            Btn("Programa…", 150, PickProgram);
            Btn("Carpeta…", 150, PickFolder);
            Break(Btn("Página web…", 150, PickWeb));

            var hw = Head("Ventanas"); flow.Controls.Add(hw); Break(hw);
            var desk = Btn("Ir al escritorio", 150, () => AssignAction(ActionType.Desktop, "escritorio"));
            _tips.SetToolTip(desk, "Minimiza lo que tengas delante (también juegos a pantalla completa) y muestra el escritorio. Vuelve a pulsar para regresar.");
            var deskNote = MakeLabel("Como Win + D, pero funciona aunque el juego bloquee la tecla Windows. Pulsa otra vez para volver.", 9f, false, Theme.TextFaint);
            deskNote.Margin = new Padding(S(4), S(12), 0, S(4));
            deskNote.MaximumSize = new Size(S(380), 0);
            flow.Controls.Add(deskNote); Break(deskNote);

            var h2 = Head("Volumen de una aplicación"); flow.Controls.Add(h2); Break(h2);
            Btn("Subir volumen…", 150, () => PickApp(ActionType.AppVolumeUp));
            Btn("Bajar volumen…", 150, () => PickApp(ActionType.AppVolumeDown));
            Break(Btn("Silenciar…", 150, () => PickApp(ActionType.AppMute)));
            var tip = MakeLabel("Truco: pon «Bajar» en el giro a la izquierda de una rueda y «Subir» en el giro a la derecha.", 9f, false, Theme.TextFaint);
            tip.Margin = new Padding(S(2), 0, 0, S(4));
            flow.Controls.Add(tip); Break(tip);

            var h3 = Head("Segundo plano"); flow.Controls.Add(h3); Break(h3);
            _btnStartup = new UiButton("Iniciar con Windows") { Size = new Size(S(200), S(36)), Margin = new Padding(0, 0, S(8), S(8)) };
            _btnStartup.Click += (s, e) => ToggleStartup();
            _btnBackground = new UiButton("Seguir junto al reloj al cerrar") { Size = new Size(S(250), S(36)), Margin = new Padding(0, 0, S(8), S(8)) };
            _btnBackground.Click += (s, e) => ToggleBackground();
            flow.Controls.Add(_btnStartup);
            flow.Controls.Add(_btnBackground);

            page.Controls.Add(flow);
            return page;
        }

        private void AssignAction(ActionType type, string target)
        {
            if (string.IsNullOrWhiteSpace(target)) return;
            if (!Prof.PickHotkey(_slot, out byte mod, out byte code))
            {
                Status("No quedan teclas F13–F24 libres en este perfil (máximo 24 acciones).", Theme.Error);
                return;
            }
            StopRecording();
            SetBinding(new Binding { Kind = BindingKind.Action, Action = type, Target = target.Trim(), HotMod = mod, HotCode = code });
        }

        private void PickProgram()
        {
            using (var d = new OpenFileDialog
            {
                Title = "Elige el programa (o un acceso directo)",
                Filter = "Programas y accesos directos (*.exe;*.lnk;*.bat;*.cmd)|*.exe;*.lnk;*.bat;*.cmd|Cualquier archivo (*.*)|*.*",
                DereferenceLinks = false
            })
            {
                try { d.InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu) + "\\Programs"; } catch { }
                if (d.ShowDialog(this) == DialogResult.OK) AssignAction(ActionType.Program, d.FileName);
            }
        }

        private void PickFolder()
        {
            using (var d = new FolderBrowserDialog { Description = "Elige la carpeta que se abrirá con esta tecla", ShowNewFolderButton = true })
                if (d.ShowDialog(this) == DialogResult.OK) AssignAction(ActionType.Folder, d.SelectedPath);
        }

        private void PickWeb()
        {
            string initial = Current.Kind == BindingKind.Action && Current.Action == ActionType.Web ? Current.Target : "https://";
            using (var dlg = new NameDialog("Abrir página web", "Dirección de la página (p. ej. youtube.com):", initial, v =>
            {
                if (v.Length == 0 || v == "https://") return "Escribe una dirección.";
                return Uri.TryCreate(ActionHost.WebUrl(v), UriKind.Absolute, out var u) && u.Host.Contains(".") ? null : "Esa dirección no parece válida.";
            }, _scale, 300))
                if (dlg.ShowDialog(this) == DialogResult.OK) AssignAction(ActionType.Web, dlg.Value);
        }

        private void PickApp(ActionType type)
        {
            List<string> apps;
            try { apps = AppVolume.RunningApps(); } catch { apps = new List<string>(); }
            string initial = Current.Kind == BindingKind.Action && Current.Target.Length > 0 &&
                             (Current.Action == ActionType.AppVolumeUp || Current.Action == ActionType.AppVolumeDown || Current.Action == ActionType.AppMute)
                ? Current.Target : (apps.FirstOrDefault() ?? "");
            string title = type == ActionType.AppVolumeUp ? "Subir volumen de…" : type == ActionType.AppVolumeDown ? "Bajar volumen de…" : "Silenciar…";
            using (var dlg = new AppPickerDialog(title, apps, initial, _scale))
                if (dlg.ShowDialog(this) == DialogResult.OK) AssignAction(type, dlg.Value);
        }

        private void ToggleStartup()
        {
            try
            {
                Startup.Enabled = !Startup.Enabled;
                Status(Startup.Enabled ? "Mini Keyboard se abrirá al encender el PC (junto al reloj)." : "Ya no se abrirá al encender el PC.", Theme.TextMuted);
            }
            catch (Exception ex) { Status("No se pudo cambiar: " + ex.Message, Theme.Error); }
            RefreshSettings();
        }

        private void ToggleBackground()
        {
            _profile.Background = !_profile.Background;
            SaveProfile();
            RefreshSettings();
        }

        private void RefreshSettings()
        {
            if (_btnStartup == null) return;
            bool startup = Startup.Enabled;
            _btnStartup.Checked = startup;
            _btnStartup.Text = (startup ? "✓ " : "") + "Iniciar con Windows";
            _btnBackground.Checked = _profile.Background;
            _btnBackground.Text = (_profile.Background ? "✓ " : "") + "Seguir junto al reloj al cerrar";
        }

        // =====================================================================
        //  Ajustes: exportar / importar, modo prueba…
        // =====================================================================

        private void ShowSettingsMenu(Control anchor)
        {
            StopRecording();
            var menu = new ContextMenuStrip { Renderer = new ThemedMenuRenderer(), Font = new Font("Segoe UI", 10f) };
            menu.Items.Add(MenuAction("Modo prueba…", OpenTestMode));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(MenuAction("Exportar «" + Prof.Name + "»…", () => ExportProfiles(new[] { Prof })));
            menu.Items.Add(MenuAction("Exportar todos los perfiles…", () => ExportProfiles(_profile.Profiles)));
            menu.Items.Add(MenuAction("Importar perfiles…", ImportProfiles));
            menu.Items.Add(new ToolStripSeparator());
            var startup = MenuAction("Iniciar con Windows", ToggleStartup);
            startup.Checked = Startup.Enabled;
            var bg = MenuAction("Seguir junto al reloj al cerrar", ToggleBackground);
            bg.Checked = _profile.Background;
            menu.Items.Add(startup);
            menu.Items.Add(bg);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(MenuAction("Abrir la carpeta de datos", () =>
            {
                try { System.IO.Directory.CreateDirectory(AppPaths.DataDir); System.Diagnostics.Process.Start("explorer.exe", "\"" + AppPaths.DataDir + "\""); }
                catch (Exception ex) { Status(ex.Message, Theme.Error); }
            }));
            menu.Items.Add(new ToolStripMenuItem("Versión 2.1.2" + (AppPaths.Portable ? " portable" : "")) { Enabled = false });
            menu.Items.Add(MenuAction("Salir del todo", ExitApp));
            menu.Closed += (s, e) => BeginInvoke(new Action(menu.Dispose));
            menu.Show(anchor, new Point(anchor.Width - menu.PreferredSize.Width, anchor.Height + S(4)));
        }

        private static string SafeFileName(string name)
        {
            foreach (char c in System.IO.Path.GetInvalidFileNameChars()) name = name.Replace(c, ' ');
            return name.Trim().Length > 0 ? name.Trim() : "perfil";
        }

        private void ExportProfiles(IList<KeyProfile> list)
        {
            using (var d = new SaveFileDialog
            {
                Title = list.Count == 1 ? "Exportar perfil" : "Exportar todos los perfiles",
                Filter = "Perfil de Mini Keyboard (*.mkperfil)|*.mkperfil",
                FileName = SafeFileName(list.Count == 1 ? list[0].Name : "Perfiles Mini Keyboard") + ProfileStore.ExportExtension,
                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
            })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    ProfileStore.Export(d.FileName, list);
                    Status("✓ Exportado a " + d.FileName, Theme.Ok);
                }
                catch (Exception ex) { Status("No se pudo exportar: " + ex.Message, Theme.Error); }
            }
        }

        private void ImportProfiles()
        {
            using (var d = new OpenFileDialog { Title = "Importar perfiles", Filter = "Perfil de Mini Keyboard (*.mkperfil)|*.mkperfil|Todos los archivos (*.*)|*.*" })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    var list = ProfileStore.Import(d.FileName);
                    int first = _profile.Profiles.Count;
                    foreach (var p in list)
                    {
                        p.Name = FreeName(p.Name);
                        _profile.Profiles.Add(p);
                    }
                    _profile.Selected = first;
                    SaveProfile();
                    ClearModifiers();
                    RefreshAll();
                    Status(string.Format("✓ {0} importado{1}: {2}. Pulsa «Cargar en el teclado» para usarlo.",
                        list.Count == 1 ? "Perfil" : list.Count + " perfiles", list.Count == 1 ? "" : "s",
                        string.Join(", ", list.Select(p => "«" + p.Name + "»").ToArray())), Theme.Ok);
                }
                catch (Exception ex) { Status("No se pudo importar: " + ex.Message, Theme.Error); }
            }
        }

        private void OpenTestMode()
        {
            if (_test != null && !_test.IsDisposed) { _test.Activate(); return; }
            StopRecording();
            _actions.Suspended = true;
            _test = new TestDialog(() => HotkeyProfile, SlotAvailable, slot => _view?.Flash(slot), _scale);
            _test.FormClosed += (s, e) => { _actions.Suspended = false; _test = null; };
            _test.StartPosition = FormStartPosition.Manual;
            var b = Bounds;
            _test.Location = new Point(Math.Max(0, b.Right - _test.Width - S(30)), b.Top + S(90));
            _test.Show(this);
        }

        // =====================================================================
        //  Perfiles
        // =====================================================================

        private void ShowProfileMenu()
        {
            StopRecording();
            var menu = new ContextMenuStrip { Renderer = new ThemedMenuRenderer(), ShowImageMargin = true, Font = new Font("Segoe UI", 10f) };
            for (int i = 0; i < _profile.Profiles.Count; i++)
            {
                int idx = i;
                var p = _profile.Profiles[i];
                var item = new ToolStripMenuItem(p.Name + (i == _profile.OnKeyboard ? "      (en el teclado)" : "")) { Checked = i == _profile.Selected };
                item.Click += (s, e) => SelectProfile(idx);
                menu.Items.Add(item);
            }
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(MenuAction("Nuevo perfil vacío…", NewProfile));
            menu.Items.Add(MenuAction("Duplicar «" + Prof.Name + "»…", DuplicateProfile));
            menu.Items.Add(MenuAction("Renombrar «" + Prof.Name + "»…", RenameProfile));
            var del = MenuAction("Eliminar «" + Prof.Name + "»", DeleteProfile);
            del.Enabled = _profile.Profiles.Count > 1;
            menu.Items.Add(del);
            menu.Closed += (s, e) => BeginInvoke(new Action(menu.Dispose));
            menu.Show(_profileButton, new Point(0, _profileButton.Height + S(4)));
        }

        private static ToolStripMenuItem MenuAction(string text, Action action)
        {
            var item = new ToolStripMenuItem(text);
            item.Click += (s, e) => action();
            return item;
        }

        private void SelectProfile(int index)
        {
            if (_busy || index == _profile.Selected) return;
            _profile.Selected = index;
            SaveProfile();
            ClearModifiers();
            RefreshAll();
            if (_profile.CurrentIsOnKeyboard) Status("Perfil «" + Prof.Name + "»: es el que tiene el teclado.", Theme.TextMuted);
            else Status("Perfil «" + Prof.Name + "». Pulsa «Cargar en el teclado» para usarlo.", Theme.TextMuted);
        }

        private string AskName(string title, string prompt, string initial, KeyProfile renaming = null)
        {
            using (var dlg = new NameDialog(title, prompt, initial, name =>
            {
                if (name.Length == 0) return "Escribe un nombre.";
                if (_profile.NameExists(name, renaming)) return "Ya hay un perfil con ese nombre.";
                return null;
            }, _scale))
            {
                return dlg.ShowDialog(this) == DialogResult.OK ? dlg.Value : null;
            }
        }

        private string FreeName(string baseName)
        {
            if (!_profile.NameExists(baseName)) return baseName;
            for (int i = 2; ; i++) if (!_profile.NameExists(baseName + " " + i)) return baseName + " " + i;
        }

        private void NewProfile()
        {
            string name = AskName("Nuevo perfil", "Nombre del perfil nuevo:", FreeName("Perfil " + (_profile.Profiles.Count + 1)));
            if (name == null) return;
            _profile.Profiles.Add(new KeyProfile(name));
            SelectProfile(_profile.Profiles.Count - 1);
            Status("Perfil «" + name + "» creado. Asigna las teclas y pulsa «Cargar en el teclado».", Theme.TextMuted);
        }

        private void DuplicateProfile()
        {
            string name = AskName("Duplicar perfil", "Nombre de la copia de «" + Prof.Name + "»:", FreeName(Prof.Name + " (copia)"));
            if (name == null) return;
            _profile.Profiles.Add(Prof.Clone(name));
            SelectProfile(_profile.Profiles.Count - 1);
            Status("Copia «" + name + "» creada.", Theme.TextMuted);
        }

        private void RenameProfile()
        {
            string name = AskName("Renombrar perfil", "Nuevo nombre para «" + Prof.Name + "»:", Prof.Name, Prof);
            if (name == null) return;
            Prof.Name = name;
            SaveProfile();
            RefreshAll();
        }

        private void DeleteProfile()
        {
            if (_profile.Profiles.Count <= 1) return;
            string extra = _profile.CurrentIsOnKeyboard ? "\r\n\r\nEl teclado seguirá funcionando con estas teclas hasta que cargues otro perfil." : "";
            var r = MessageBox.Show(this, "¿Eliminar el perfil «" + Prof.Name + "»? No se puede deshacer." + extra,
                "Eliminar perfil", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
            if (r != DialogResult.Yes) return;
            string name = Prof.Name;
            _profile.Remove(_profile.Selected);
            SaveProfile();
            ClearModifiers();
            RefreshAll();
            Status("Perfil «" + name + "» eliminado.", Theme.TextMuted);
        }

        // =====================================================================
        //  Edición
        // =====================================================================

        private void SelectSlot(int slot)
        {
            if (slot != _slot) StopRecording();
            _slot = slot;
            ClearModifiers();
            RefreshAll();
        }

        private byte ToggledModifiers()
        {
            byte m = 0;
            for (int i = 0; i < ModBits.Length; i++) if (_modToggles[i].Checked) m |= ModBits[i];
            return m;
        }

        private void ClearModifiers()
        {
            foreach (var cb in _modToggles) if (cb != null) cb.Checked = false;
        }

        private void AddStroke(byte code, byte mods)
        {
            if (_busy) return;
            var b = Current.Kind == BindingKind.Keys ? Current.Clone() : new Binding { Kind = BindingKind.Keys };
            if (b.Strokes.Count >= MaxStrokes)
            {
                Status(string.Format("Este teclado admite como máximo {0} pulsaciones por tecla. Usa «Quitar la última» o «Dejar sin función».", MaxStrokes), Theme.Error);
                if (_recording) StopRecording();
                return;
            }
            b.Strokes.Add(new KeyStroke(mods, code));
            ClearModifiers();
            SetBinding(b);
            if (_recording && b.Strokes.Count >= MaxStrokes)
            {
                StopRecording();
                Status("Grabación terminada: has llegado al máximo de pulsaciones.", Theme.TextMuted);
            }
        }

        private void UndoStroke()
        {
            if (Current.Kind != BindingKind.Keys || Current.Strokes.Count == 0)
            {
                StopRecording();
                SetBinding(Binding.Empty());
                return;
            }
            var b = Current.Clone();
            b.Strokes.RemoveAt(b.Strokes.Count - 1);
            if (b.Strokes.Count == 0) b = Binding.Empty();
            SetBinding(b);
        }

        private void SetBinding(Binding b)
        {
            if (_busy) return;
            Prof.Bindings[_slot] = b;
            Prof.Pending[_slot] = true;
            SaveProfile();
            RefreshAll();
            if (!_profile.CurrentIsOnKeyboard) Status("Cambio apuntado en «" + Prof.Name + "». El perfil se enviará entero al cargarlo en el teclado.", Theme.TextMuted);
            else if (!_dev.IsOpen) Status("Cambio apuntado. Conecta el teclado y pulsa «Guardar en el teclado».", Theme.TextMuted);
            else Status("Cambio apuntado. Pulsa «Guardar en el teclado» para enviarlo.", Theme.TextMuted);
        }

        private void SaveProfile()
        {
            try { _profile.Save(ProfileStore.DefaultPath); }
            catch (Exception ex) { Status("No se pudo guardar el perfil en el PC: " + ex.Message, Theme.Error); }
        }

        // ---- Grabar desde el teclado del PC ----

        private void StartRecording()
        {
            if (_busy) return;
            _recording = true;
            _btnRecord.Text = "■ Parar grabación";
            _btnRecord.Variant = UiVariant.Danger;
            ActiveControl = null;
            Status("Grabando: pulsa en tu teclado la combinación (p. ej. Ctrl + C). Cada pulsación se añade. Para Win usa los botones.", Theme.Error);
        }

        private void StopRecording()
        {
            if (!_recording) return;
            _recording = false;
            _btnRecord.Text = "● Grabar desde mi teclado";
            _btnRecord.Variant = UiVariant.Secondary;
            Status("Grabación parada.", Theme.TextMuted);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            const int WM_KEYDOWN = 0x100, WM_SYSKEYDOWN = 0x104;
            if (_recording && (msg.Msg == WM_KEYDOWN || msg.Msg == WM_SYSKEYDOWN))
            {
                long lp = msg.LParam.ToInt64();
                if (((lp >> 30) & 1) != 0) return true; // repetición automática al mantener pulsado
                int scan = (int)((lp >> 16) & 0xFF);
                bool ext = ((lp >> 24) & 1) != 0;
                byte code = KeyCodes.FromWindowsKey(keyData & Keys.KeyCode, scan, ext);
                if (code != 0) AddStroke(code, ReadPhysicalModifiers(keyData));
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private static byte ReadPhysicalModifiers(Keys keyData)
        {
            try
            {
                byte m = 0;
                if (Down(0xA2)) m |= KeyCodes.LCtrl;
                if (Down(0xA3)) m |= KeyCodes.RCtrl;
                if (Down(0xA0)) m |= KeyCodes.LShift;
                if (Down(0xA1)) m |= KeyCodes.RShift;
                if (Down(0xA4)) m |= KeyCodes.LAlt;
                if (Down(0xA5)) m |= KeyCodes.RAlt;
                if (Down(0x5B)) m |= KeyCodes.LWin;
                if (Down(0x5C)) m |= KeyCodes.RWin;
                return m;
            }
            catch
            {
                byte m = 0;
                if ((keyData & Keys.Control) != 0) m |= KeyCodes.LCtrl;
                if ((keyData & Keys.Shift) != 0) m |= KeyCodes.LShift;
                if ((keyData & Keys.Alt) != 0) m |= KeyCodes.LAlt;
                return m;
            }
        }

        private static bool Down(int vk) => (Native.GetAsyncKeyState(vk) & 0x8000) != 0;

        // =====================================================================
        //  Envío al teclado
        // =====================================================================

        private void SaveToKeyboard(bool everything)
        {
            if (_busy) return;
            StopRecording();
            if (!_dev.IsOpen) { Status("El teclado no está conectado.", Theme.Error); return; }

            var prof = Prof;
            // Si el perfil no es el que tiene el teclado, se envía entero (también las teclas vacías,
            // para borrar lo que hubiera del perfil anterior).
            bool full = everything || !_profile.CurrentIsOnKeyboard;
            if (everything)
            {
                var r = MessageBox.Show(this, "Se enviarán al teclado todas las teclas y ruedas del perfil «" + prof.Name + "».\r\n¿Continuar?",
                    "Volver a enviar todo", MessageBoxButtons.OKCancel, MessageBoxIcon.Question);
                if (r != DialogResult.OK) return;
            }

            var model = _dev.Model;
            byte reportId = _dev.ReportId;
            var jobs = new List<Tuple<int, string, List<byte[]>>>();
            try
            {
                for (int s = 0; s < Slots.Count; s++)
                {
                    if (!SlotAvailable(s)) { prof.Pending[s] = false; continue; }
                    if (!full && !prof.Pending[s]) continue;
                    var b = prof.Bindings[s];
                    jobs.Add(Tuple.Create(s, b.Serialize(), Protocol.EncodeBinding(model, reportId, 0, s, b)));
                }
            }
            catch (InvalidOperationException ex)
            {
                Status(ex.Message, Theme.Error);
                return;
            }

            if (jobs.Count == 0) { Status("No hay cambios pendientes.", Theme.TextMuted); RefreshAll(); return; }

            SetBusy(true);
            Status(string.Format("Guardando en el teclado… 0 de {0}", jobs.Count), Theme.Accent);
            var thread = new Thread(() =>
            {
                int done = 0;
                string error = null;
                try
                {
                    foreach (var job in jobs)
                    {
                        if (!_dev.SendAll(job.Item3))
                        {
                            error = string.Format("No se pudo guardar «{0}»: {1}", Slots.Name(job.Item1), _dev.LastError ?? "error desconocido");
                            break;
                        }
                        done++;
                        var j = job;
                        int n = done;
                        BeginInvoke(new Action(() =>
                        {
                            // Solo se marca como guardada si no ha cambiado mientras tanto.
                            if (prof.Bindings[j.Item1].Serialize() == j.Item2) prof.Pending[j.Item1] = false;
                            Status(string.Format("Guardando en el teclado… {0} de {1}", n, jobs.Count), Theme.Accent);
                        }));
                    }
                }
                catch (Exception ex) { error = ex.Message; }

                BeginInvoke(new Action(() =>
                {
                    int idx = _profile.Profiles.IndexOf(prof);
                    if (full) _profile.OnKeyboard = error == null ? idx : -1;
                    SaveProfile();
                    SetBusy(false);
                    RefreshAll();
                    if (error == null)
                        Status(full
                            ? "✓ Perfil «" + prof.Name + "» cargado en el teclado. Ya puedes probarlo."
                            : string.Format("✓ Guardado en el teclado ({0} {1}). Ya puedes probarlo.", done, done == 1 ? "cambio" : "cambios"), Theme.Ok);
                    else Status(error + "  Vuelve a pulsar el botón para reintentar.", Theme.Error);
                }));
            }) { IsBackground = true, Name = "Envio" };
            thread.Start();
        }

        private void SetBusy(bool busy)
        {
            _busy = busy;
            _content.Enabled = !busy;
            _profileButton.Enabled = !busy;
            foreach (var tb in _themeButtons) tb.Enabled = !busy;
            UseWaitCursor = busy;
            RefreshSaveBar();
        }

        // =====================================================================
        //  Conexión
        // =====================================================================

        /// <summary>Posiciones que existen en este teclado: 12 teclas y 2 ruedas.</summary>
        private static bool SlotAvailable(int slot)
        {
            if (Slots.IsKnob(slot)) return Slots.KnobIndex(slot) < KeyboardView.KnobsShown;
            return slot < 12;
        }

        private void CheckConnection()
        {
            if (_busy || _checking || IsDisposed) return;
            _checking = true;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    if (_dev.IsOpen) _dev.CheckStillConnected();
                    else _dev.TryConnect();
                }
                catch { }
                try
                {
                    BeginInvoke(new Action(() =>
                    {
                        _checking = false;
                        if (_dev.Model != null && _profile.LastProductId != _dev.Model.ProductId)
                        {
                            _profile.LastProductId = _dev.Model.ProductId;
                            SaveProfile();
                        }
                        RefreshAll();
                    }));
                }
                catch { _checking = false; }
            });
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == ShowMessage && ShowMessage != 0)
            {
                ShowFromTray();
                return;
            }
            base.WndProc(ref m);
            if (m.Msg == Native.WM_DEVICECHANGE && _connTimer != null)
            {
                // Se ha enchufado o desenchufado algo: comprobar enseguida.
                _connTimer.Stop();
                _connTimer.Interval = 400;
                _connTimer.Start();
                _connTimer.Tick -= ResetInterval;
                _connTimer.Tick += ResetInterval;
            }
        }

        private void ResetInterval(object sender, EventArgs e)
        {
            _connTimer.Tick -= ResetInterval;
            _connTimer.Interval = 1500;
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!_exiting && e.CloseReason == CloseReason.UserClosing && _profile.Background && _actions.Count > 0)
            {
                // Hay acciones: el programa sigue junto al reloj para que funcionen.
                e.Cancel = true;
                HideToTray();
                return;
            }
            if (_busy)
            {
                MessageBox.Show(this, "Espera a que termine de guardar en el teclado.", "Mini Keyboard", MessageBoxButtons.OK, MessageBoxIcon.Information);
                e.Cancel = true;
                return;
            }
            if (e.CloseReason == CloseReason.UserClosing && _dev.IsOpen && _profile.CurrentIsOnKeyboard && Prof.Pending.Where((p, i) => p && SlotAvailable(i)).Any())
            {
                var r = MessageBox.Show(this, "Hay cambios sin guardar en el teclado. Quedarán apuntados en el PC para la próxima vez.\r\n\r\n¿Cerrar de todos modos?",
                    "Mini Keyboard", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (r != DialogResult.Yes) { e.Cancel = true; _exiting = false; return; }
            }
            _connTimer.Stop();
            base.OnFormClosing(e);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (_tray != null) { _tray.Visible = false; _tray.Dispose(); }
            _actions.Dispose();
            _dev.Dispose();
            base.OnFormClosed(e);
        }

        // =====================================================================
        //  Refresco de la pantalla
        // =====================================================================

        private void RefreshAll()
        {
            _refreshing = true;
            try
            {
                RefreshConnection();
                RefreshKeyboard();
                RefreshInfo();
                RefreshSaveBar();
                UpdateHotkeys();
                RefreshSettings();
            }
            finally { _refreshing = false; }
        }

        private void RefreshConnection()
        {
            if (_dev.IsOpen)
            {
                _conn.Text = "Conectado  ·  " + _dev.Model.Name;
                _conn.Dot = Theme.Ok;
                _tips.SetToolTip(_conn, _dev.Model.Name + "\n" + _dev.Model.Details);
            }
            else
            {
                _conn.Text = "Teclado no conectado";
                _conn.Dot = Theme.TextFaint;
                _tips.SetToolTip(_conn, "Conecta el mini teclado por USB");
            }
            _conn.Invalidate();

            _profileButton.Text = Prof.Name + "   ▾";
            bool onKb = _profile.CurrentIsOnKeyboard;
            _lblProfileState.Text = onKb ? "● en el teclado" : "○ no cargado";
            _lblProfileState.ForeColor = onKb ? Theme.Ok : Theme.TextMuted;
        }

        private void RefreshKeyboard()
        {
            if (!SlotAvailable(_slot)) _slot = 0;
            _view.SelectedSlot = _slot;
            _view.Upright = _profile.View == 1;
            _viewRight.Checked = _profile.View != 1;
            _viewUpright.Checked = _profile.View == 1;
            _view.Invalidate();

            var sb = new System.Text.StringBuilder();
            for (int k = 0; k < KeyboardView.KnobsShown; k++)
            {
                string Get(int a) { var d = Prof.Bindings[Slots.Knob(k, a)].Describe(); return d.Length > 0 ? d : "—"; }
                sb.AppendFormat("Rueda {0}:   ↺ {1}   ·   pulsar: {2}   ·   ↻ {3}\r\n", k + 1, Get(0), Get(1), Get(2));
            }
            _lblKnobs.Text = sb.ToString();
        }

        private void RefreshInfo()
        {
            var b = Current;
            _lblSlot.Text = Slots.Name(_slot);
            _lblLayerTag.Text = Prof.Name;
            string desc = b.Describe();
            _lblAssign.Text = desc.Length > 0 ? desc : "Sin función asignada";
            _lblAssign.ForeColor = desc.Length > 0 ? Theme.Text : Theme.TextMuted;
            if (!_profile.CurrentIsOnKeyboard)
            {
                _lblPendingNote.Text = "Este perfil no está cargado en el teclado. «Cargar en el teclado» lo envía entero.";
                _lblPendingNote.Visible = true;
            }
            else
            {
                _lblPendingNote.Text = "Cambiado. Falta pulsar «Guardar en el teclado».";
                _lblPendingNote.Visible = Prof.Pending[_slot];
            }

            _btnUndo.Enabled = b.Kind != BindingKind.None;
            _btnClear.Enabled = true;

            var model = CurrentModel;
            bool delay = model != null && model.SupportsDelay;
            _delayRow.Visible = delay;
            foreach (Control c in _delayRow.Controls) c.Enabled = b.Kind == BindingKind.Keys;
            _lblDelayValue.Text = b.Kind == BindingKind.Keys ? b.DelayMs + " ms" : "—";

            string count = b.Kind == BindingKind.Keys ? string.Format("Pulsaciones: {0} de {1}. ", b.Strokes.Count, MaxStrokes) : "";
            _lblHint.Text = count + (model == null
                ? "Conecta el teclado para detectar el modelo."
                : string.Format("Este teclado admite hasta {0} pulsaciones por tecla{1}.", model.MaxKeystrokes, model.SupportsDelay ? " y una pausa entre ellas" : ""));
            if (b.Kind == BindingKind.Action)
                _lblHint.Text = "La tecla envía " + KeyCodes.Describe(new KeyStroke(b.HotMod, b.HotCode)) + " y Mini Keyboard hace la acción. " +
                                "Tiene que estar abierto (vale con que esté junto al reloj)." + (b.Action == ActionType.Desktop ? "" : "\n" + b.Target);
        }

        private void RefreshSaveBar()
        {
            if (!_profile.CurrentIsOnKeyboard)
            {
                _btnSave.Text = "Cargar «" + Prof.Name + "» en el teclado";
                _btnSave.Enabled = !_busy && _dev.IsOpen;
            }
            else
            {
                int pending = 0;
                for (int s = 0; s < Slots.Count; s++) if (Prof.Pending[s] && SlotAvailable(s)) pending++;
                _btnSave.Text = pending > 0 ? string.Format("Guardar en el teclado ({0})", pending) : "Guardar en el teclado";
                _btnSave.Enabled = !_busy && _dev.IsOpen && pending > 0;
            }
            _btnResend.Enabled = !_busy && _dev.IsOpen;
        }

        private void Status(string text, Color color)
        {
            _lblStatus.Text = text;
            _lblStatus.ForeColor = color;
        }
    }
}
