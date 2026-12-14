using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace MiniKeyboard
{
    /// <summary>
    /// Modo prueba: escucha lo que llega al PC (teclas, multimedia y ratón) y dice con qué tecla
    /// del perfil coincide. Mientras está abierto, las acciones (abrir programas…) no se ejecutan.
    /// </summary>
    internal sealed class TestDialog : Form
    {
        // ---- Ganchos de bajo nivel de Windows ----
        private delegate IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr SetWindowsHookEx(int idHook, HookProc fn, IntPtr hMod, uint threadId);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UnhookWindowsHookEx(IntPtr hhk);

        [DllImport("user32.dll")]
        private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("kernel32.dll", CharSet = CharSet.Auto)]
        private static extern IntPtr GetModuleHandle(string name);

        [StructLayout(LayoutKind.Sequential)]
        private struct KBDLLHOOKSTRUCT { public uint vkCode, scanCode, flags, time; public IntPtr extra; }

        [StructLayout(LayoutKind.Sequential)]
        private struct MSLLHOOKSTRUCT { public int x, y; public int mouseData; public uint flags, time; public IntPtr extra; }

        private const int WH_KEYBOARD_LL = 13, WH_MOUSE_LL = 14;
        private const int WM_KEYDOWN = 0x100, WM_KEYUP = 0x101, WM_SYSKEYDOWN = 0x104, WM_SYSKEYUP = 0x105;
        private const int WM_LBUTTONDOWN = 0x201, WM_RBUTTONDOWN = 0x204, WM_MBUTTONDOWN = 0x207, WM_MOUSEWHEEL = 0x20A;

        private readonly HookProc _kbProc, _msProc;   // referencias vivas para que no las recoja el recolector
        private IntPtr _kbHook, _msHook;

        // ---- Estado ----
        private readonly Func<KeyProfile> _profile;
        private readonly Func<int, bool> _available;
        private readonly Action<int> _flash;
        private readonly float _scale;
        private byte _mods;
        private bool _modUsed;
        private readonly List<KeyStroke> _pending = new List<KeyStroke>();
        private readonly Timer _group = new Timer { Interval = 300 };
        private readonly ListBox _log;
        private readonly Font _fBold = new Font("Segoe UI Semibold", 10f), _fSmall = new Font("Segoe UI", 9f);

        private sealed class Entry { public string Text, Match; public bool Ok; public DateTime Time; }

        public TestDialog(Func<KeyProfile> profile, Func<int, bool> available, Action<int> flash, float scale)
        {
            _profile = profile; _available = available; _flash = flash; _scale = scale;
            _kbProc = KeyboardHook;
            _msProc = MouseHook;

            Text = "Modo prueba";
            Font = new Font("Segoe UI", 9.75f);
            FormBorderStyle = FormBorderStyle.FixedToolWindow;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            KeyPreview = true;
            ClientSize = new Size(S(520), S(470));
            BackColor = Theme.Surface;
            ForeColor = Theme.Text;

            var title = new Label { Text = "MODO PRUEBA", AutoSize = true, Font = Theme.Head(13f), ForeColor = Theme.Text, Location = new Point(S(18), S(14)) };
            var help = new Label
            {
                Text = "Pulsa las teclas y gira las ruedas del mini teclado. Aquí verás lo que llega al PC y con qué tecla del perfil " +
                       "cargado coincide (también se ilumina en el dibujo). Mientras esta ventana esté abierta, las acciones no se ejecutan.",
                Location = new Point(S(18), S(44)), Size = new Size(S(484), S(60)), ForeColor = Theme.TextMuted
            };
            _log = new ListBox
            {
                Location = new Point(S(18), S(108)), Size = new Size(S(484), S(300)), BorderStyle = BorderStyle.None,
                BackColor = Theme.Surface2, ForeColor = Theme.Text, DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = S(40),
                IntegralHeight = false, SelectionMode = SelectionMode.None
            };
            _log.DrawItem += DrawEntry;
            var clear = new UiButton("Limpiar") { Size = new Size(S(110), S(36)), Location = new Point(S(274), S(420)) };
            clear.Click += (s, e) => _log.Items.Clear();
            var close = new UiButton("Cerrar", UiVariant.Primary) { Size = new Size(S(110), S(36)), Location = new Point(S(392), S(420)) };
            close.Click += (s, e) => Close();
            Controls.AddRange(new Control[] { title, help, _log, clear, close });

            _group.Tick += (s, e) => { _group.Stop(); FlushStrokes(); };
            HandleCreated += (s, e) => DarkMode.TitleBar(this, true);
            DarkMode.ScrollBars(_log, true);
        }

        private int S(int v) => (int)Math.Round(v * _scale);

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            try
            {
                IntPtr mod = GetModuleHandle(Process.GetCurrentProcess().MainModule.ModuleName);
                _kbHook = SetWindowsHookEx(WH_KEYBOARD_LL, _kbProc, mod, 0);
                _msHook = SetWindowsHookEx(WH_MOUSE_LL, _msProc, mod, 0);
            }
            catch { }
            if (_kbHook == IntPtr.Zero) Add("No se pudo empezar a escuchar el teclado.", null, false);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (_kbHook != IntPtr.Zero) UnhookWindowsHookEx(_kbHook);
            if (_msHook != IntPtr.Zero) UnhookWindowsHookEx(_msHook);
            _kbHook = _msHook = IntPtr.Zero;
            _group.Dispose();
            base.OnFormClosed(e);
        }

        // Que las teclas no hagan nada en esta ventana (Intro, Esc, Tab…)
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData) => true;

        // ---- Teclado ----

        private static byte ModBit(uint vk)
        {
            switch (vk)
            {
                case 0xA2: return KeyCodes.LCtrl;
                case 0xA3: return KeyCodes.RCtrl;
                case 0xA0: return KeyCodes.LShift;
                case 0xA1: return KeyCodes.RShift;
                case 0xA4: return KeyCodes.LAlt;
                case 0xA5: return KeyCodes.RAlt;
                case 0x5B: return KeyCodes.LWin;
                case 0x5C: return KeyCodes.RWin;
            }
            return 0;
        }

        private IntPtr KeyboardHook(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                try
                {
                    var k = (KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(KBDLLHOOKSTRUCT));
                    int msg = wParam.ToInt32();
                    bool down = msg == WM_KEYDOWN || msg == WM_SYSKEYDOWN;
                    bool up = msg == WM_KEYUP || msg == WM_SYSKEYUP;
                    byte bit = ModBit(k.vkCode);
                    if (bit != 0)
                    {
                        if (down) { if ((_mods & bit) == 0) _modUsed = false; _mods |= bit; }
                        else if (up)
                        {
                            // Modificador pulsado y soltado sin otra tecla: «solo Ctrl», etc.
                            if (!_modUsed && _mods == bit) BeginInvoke(new Action(() => OnStroke(new KeyStroke(bit, 0))));
                            _mods &= (byte)~bit;
                        }
                    }
                    else if (down)
                    {
                        _modUsed = true;
                        byte mods = _mods;
                        string media = MediaName(k.vkCode);
                        if (media != null)
                        {
                            BeginInvoke(new Action(() => OnMedia(k.vkCode, media)));
                        }
                        else
                        {
                            bool ext = (k.flags & 1) != 0;
                            byte code = KeyCodes.FromWindowsKey((Keys)k.vkCode, (int)k.scanCode, ext);
                            if (code != 0) BeginInvoke(new Action(() => OnStroke(new KeyStroke(mods, code))));
                        }
                    }
                }
                catch { }
            }
            return CallNextHookEx(_kbHook, nCode, wParam, lParam);
        }

        private static string MediaName(uint vk)
        {
            switch (vk)
            {
                case 0xAD: return "Silenciar";
                case 0xAE: return "Bajar volumen";
                case 0xAF: return "Subir volumen";
                case 0xB0: return "Pista siguiente";
                case 0xB1: return "Pista anterior";
                case 0xB3: return "Reproducir/Pausa";
            }
            return null;
        }

        private static MediaKey? MediaKeyOf(uint vk)
        {
            switch (vk)
            {
                case 0xAD: return MediaKey.Mute;
                case 0xAE: return MediaKey.VolumeDown;
                case 0xAF: return MediaKey.VolumeUp;
                case 0xB0: return MediaKey.Next;
                case 0xB1: return MediaKey.Previous;
                case 0xB3: return MediaKey.PlayPause;
            }
            return null;
        }

        // ---- Ratón ----

        private IntPtr MouseHook(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                try
                {
                    int msg = wParam.ToInt32();
                    if (msg == WM_LBUTTONDOWN || msg == WM_RBUTTONDOWN || msg == WM_MBUTTONDOWN || msg == WM_MOUSEWHEEL)
                    {
                        var m = (MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(MSLLHOOKSTRUCT));
                        var pt = new Point(m.x, m.y);
                        byte buttons = (byte)(msg == WM_LBUTTONDOWN ? 1 : msg == WM_RBUTTONDOWN ? 2 : msg == WM_MBUTTONDOWN ? 4 : 0);
                        sbyte wheel = 0;
                        if (msg == WM_MOUSEWHEEL) wheel = (short)((m.mouseData >> 16) & 0xFFFF) > 0 ? (sbyte)1 : (sbyte)-1;
                        byte mod = (byte)(((_mods & (KeyCodes.LCtrl | KeyCodes.RCtrl)) != 0 ? 1 : 0) |
                                          ((_mods & (KeyCodes.LShift | KeyCodes.RShift)) != 0 ? 2 : 0) |
                                          ((_mods & (KeyCodes.LAlt | KeyCodes.RAlt)) != 0 ? 4 : 0));
                        BeginInvoke(new Action(() =>
                        {
                            // Los clics sobre esta ventana son del ratón de verdad: no cuentan.
                            if (Bounds.Contains(pt)) return;
                            OnMouse(buttons, wheel, mod);
                        }));
                    }
                }
                catch { }
            }
            return CallNextHookEx(_msHook, nCode, wParam, lParam);
        }

        // ---- Interpretación ----

        private void OnStroke(KeyStroke k)
        {
            _pending.Add(k);
            _group.Stop();
            _group.Start();
        }

        /// <summary>Las pulsaciones que llegan seguidas (una macro) se juntan en una sola línea.</summary>
        private void FlushStrokes()
        {
            if (_pending.Count == 0) return;
            var got = _pending.ToList();
            _pending.Clear();
            string text = string.Join(", ", got.Select(KeyCodes.Describe).ToArray());

            var prof = _profile();
            int match = -1;
            if (prof != null)
                for (int s = 0; s < Slots.Count && match < 0; s++)
                {
                    if (!_available(s)) continue;
                    var sent = prof.Bindings[s].SentStrokes();
                    if (sent.Count == 0) continue;
                    if (sent.Count == got.Count && sent.Zip(got, (a, b) => a.Modifiers == b.Modifiers && a.Code == b.Code).All(x => x)) match = s;
                }
            Report(text, match, prof);
        }

        private void OnMedia(uint vk, string name)
        {
            FlushStrokes();
            var mk = MediaKeyOf(vk);
            var prof = _profile();
            int match = -1;
            if (prof != null && mk.HasValue)
                for (int s = 0; s < Slots.Count && match < 0; s++)
                    if (_available(s) && prof.Bindings[s].Kind == BindingKind.Media && prof.Bindings[s].Media == mk.Value) match = s;
            Report(name, match, prof);
        }

        private void OnMouse(byte buttons, sbyte wheel, byte mod)
        {
            FlushStrokes();
            var prof = _profile();
            int match = -1;
            if (prof != null)
                for (int s = 0; s < Slots.Count && match < 0; s++)
                {
                    var b = prof.Bindings[s];
                    if (_available(s) && b.Kind == BindingKind.Mouse && b.MouseButtons == buttons && Math.Sign(b.MouseWheel) == Math.Sign(wheel) && b.MouseModifier == mod) match = s;
                }
            Report(Binding.MouseName(buttons, wheel, mod), match, prof);
        }

        private void Report(string text, int slot, KeyProfile prof)
        {
            if (slot >= 0)
            {
                var b = prof.Bindings[slot];
                string extra = b.Kind == BindingKind.Action ? "  (" + b.Describe() + ")" : "";
                Add(text, "→ " + Slots.Name(slot) + extra, true);
                _flash(slot);
            }
            else Add(text, "No coincide con ninguna tecla del perfil", false);
        }

        private void Add(string text, string match, bool ok)
        {
            _log.Items.Insert(0, new Entry { Text = text, Match = match, Ok = ok, Time = DateTime.Now });
            while (_log.Items.Count > 200) _log.Items.RemoveAt(_log.Items.Count - 1);
        }

        private void DrawEntry(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0) return;
            var en = (Entry)_log.Items[e.Index];
            var g = e.Graphics;
            using (var b = new SolidBrush(e.Index == 0 ? Theme.Blend(Theme.Surface2, Theme.Accent, 0.12f) : Theme.Surface2)) g.FillRectangle(b, e.Bounds);
            int pad = S(10);
            var top = new Rectangle(e.Bounds.X + pad, e.Bounds.Y + S(3), e.Bounds.Width - 2 * pad - S(70), S(19));
            TextRenderer.DrawText(g, en.Text, _fBold, top, Theme.Text, TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
            TextRenderer.DrawText(g, en.Time.ToString("HH:mm:ss"), Font, new Rectangle(e.Bounds.Right - pad - S(70), e.Bounds.Y + S(3), S(70), S(19)), Theme.TextFaint, TextFormatFlags.Right);
            if (en.Match != null)
                TextRenderer.DrawText(g, en.Match, _fSmall, new Rectangle(e.Bounds.X + pad, e.Bounds.Y + S(21), e.Bounds.Width - 2 * pad, S(17)),
                    en.Ok ? Theme.Ok : Theme.TextMuted, TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
            using (var p = new Pen(Theme.Border)) g.DrawLine(p, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
        }
    }
}
