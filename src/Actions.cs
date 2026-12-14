using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace MiniKeyboard
{
    /// <summary>
    /// Ejecuta las acciones del perfil cargado en el teclado. El teclado envía F13–F24 (o Shift + F13–F24)
    /// y aquí se registran como atajos globales de Windows: funcionan aunque la ventana esté oculta.
    /// </summary>
    internal sealed class ActionHost : NativeWindow, IDisposable
    {
        private const int WM_HOTKEY = 0x0312;
        private const int MOD_ALT = 0x1, MOD_CONTROL = 0x2, MOD_SHIFT = 0x4, MOD_WIN = 0x8, MOD_NOREPEAT = 0x4000;

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool RegisterHotKey(IntPtr hWnd, int id, int modifiers, int vk);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        private readonly Dictionary<int, Binding> _registered = new Dictionary<int, Binding>();

        /// <summary>En modo prueba no se ejecuta nada.</summary>
        public bool Suspended;

        /// <summary>Mensajes para mostrar al usuario (errores al abrir, etc.).</summary>
        public event Action<string, bool> Message;

        public ActionHost()
        {
            try { CreateHandle(new CreateParams()); } catch { }
        }

        /// <summary>Atajos que no se pudieron registrar (otro programa ya los usa).</summary>
        public List<string> Conflicts { get; } = new List<string>();

        public int Count => _registered.Count;

        public void Update(KeyProfile profile, Func<int, bool> slotAvailable)
        {
            UnregisterAll();
            Conflicts.Clear();
            if (profile == null || Handle == IntPtr.Zero) return;
            int id = 1;
            for (int s = 0; s < Slots.Count; s++)
            {
                var b = profile.Bindings[s];
                if (b.Kind != BindingKind.Action || b.HotCode < 104 || b.HotCode > 115 || !slotAvailable(s)) continue;
                int vk = 0x7C + (b.HotCode - 104); // VK_F13 … VK_F24
                int mods = MOD_NOREPEAT;
                if ((b.HotMod & (KeyCodes.LShift | KeyCodes.RShift)) != 0) mods |= MOD_SHIFT;
                if ((b.HotMod & (KeyCodes.LCtrl | KeyCodes.RCtrl)) != 0) mods |= MOD_CONTROL;
                if ((b.HotMod & (KeyCodes.LAlt | KeyCodes.RAlt)) != 0) mods |= MOD_ALT;
                if ((b.HotMod & (KeyCodes.LWin | KeyCodes.RWin)) != 0) mods |= MOD_WIN;
                try
                {
                    if (RegisterHotKey(Handle, id, mods, vk)) _registered[id] = b.Clone();
                    else Conflicts.Add(Slots.Name(s));
                }
                catch { Conflicts.Add(Slots.Name(s)); }
                id++;
            }
        }

        private void UnregisterAll()
        {
            foreach (var id in _registered.Keys.ToList())
                try { UnregisterHotKey(Handle, id); } catch { }
            _registered.Clear();
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_HOTKEY && _registered.TryGetValue(m.WParam.ToInt32(), out var b))
            {
                if (!Suspended) Run(b);
                return;
            }
            base.WndProc(ref m);
        }

        public void Run(Binding b)
        {
            try
            {
                string target = (b.Target ?? "").Trim();
                switch (b.Action)
                {
                    case ActionType.Program:
                        var psi = new ProcessStartInfo(target) { UseShellExecute = true };
                        try { psi.WorkingDirectory = Path.GetDirectoryName(target); } catch { }
                        Process.Start(psi);
                        break;
                    case ActionType.Folder:
                        Process.Start(new ProcessStartInfo("explorer.exe", "\"" + target + "\"") { UseShellExecute = true });
                        break;
                    case ActionType.Web:
                        Process.Start(new ProcessStartInfo(WebUrl(target)) { UseShellExecute = true });
                        break;
                    case ActionType.Desktop:
                        DesktopToggle.Run();
                        break;
                    case ActionType.AppVolumeUp:
                    case ActionType.AppVolumeDown:
                    case ActionType.AppMute:
                        var r = AppVolume.Apply(target, b.Action);
                        if (r == null) Osd.Show(Binding.ShortTarget(b.Action, target), "No está sonando ahora mismo", -1, false);
                        else Osd.Show(Binding.ShortTarget(b.Action, target), r.Item2 ? "Silenciado" : Math.Round(r.Item1 * 100) + " %", r.Item1, r.Item2);
                        break;
                }
            }
            catch (Exception ex)
            {
                Message?.Invoke("No se pudo hacer «" + b.Describe() + "»: " + ex.Message, true);
            }
        }

        public static string WebUrl(string target)
        {
            target = target.Trim();
            return target.Contains("://") ? target : "https://" + target;
        }

        public void Dispose()
        {
            UnregisterAll();
            try { DestroyHandle(); } catch { }
        }
    }

    // =====================================================================
    //  Ir al escritorio (también desde juegos a pantalla completa)
    // =====================================================================

    /// <summary>
    /// Primera pulsación: minimiza la ventana que está delante (aunque sea un juego a pantalla completa)
    /// y muestra el escritorio. Segunda pulsación: vuelve a esa ventana.
    /// Lo hace el programa, así que no depende de que el juego deje pasar la tecla Windows.
    /// </summary>
    internal static class DesktopToggle
    {
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hWnd, int cmd);
        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hWnd);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hWnd, System.Text.StringBuilder name, int max);

        private const int SW_MINIMIZE = 6, SW_RESTORE = 9;
        private static IntPtr _saved = IntPtr.Zero;

        public static void Run()
        {
            IntPtr fg = GetForegroundWindow();
            bool onDesktop = fg == IntPtr.Zero || IsDesktop(fg);

            // Volver: hay una ventana guardada, sigue existiendo y no estamos ya en ella.
            if (_saved != IntPtr.Zero && IsWindow(_saved) && (onDesktop || IsIconic(_saved)) && fg != _saved)
            {
                ShellCall("ToggleDesktop");
                ShowWindow(_saved, SW_RESTORE);
                SetForegroundWindow(_saved);
                _saved = IntPtr.Zero;
                return;
            }

            // Ir al escritorio
            _saved = onDesktop ? IntPtr.Zero : fg;
            if (_saved != IntPtr.Zero) ShowWindow(_saved, SW_MINIMIZE);
            ShellCall("ToggleDesktop");
        }

        private static bool IsDesktop(IntPtr h)
        {
            var sb = new System.Text.StringBuilder(64);
            GetClassName(h, sb, sb.Capacity);
            string c = sb.ToString();
            return c == "Progman" || c == "WorkerW" || c == "Shell_TrayWnd";
        }

        private static void ShellCall(string method)
        {
            try
            {
                var t = Type.GetTypeFromProgID("Shell.Application");
                if (t == null) return;
                object shell = Activator.CreateInstance(t);
                try { t.InvokeMember(method, System.Reflection.BindingFlags.InvokeMethod, null, shell, null); }
                finally { Marshal.ReleaseComObject(shell); }
            }
            catch { }
        }
    }

    // =====================================================================
    //  Volumen por aplicación (Core Audio de Windows)
    // =====================================================================

    internal static class AppVolume
    {
        public const float Step = 0.05f;

        /// <summary>Aplica la acción a todas las sesiones de sonido de esa aplicación. Devuelve (volumen, silenciado) o null si no hay ninguna.</summary>
        public static Tuple<float, bool> Apply(string processName, ActionType action)
        {
            string want = Normalize(processName);
            Tuple<float, bool> result = null;
            bool? muteTarget = null;
            foreach (var s in Sessions())
            {
                try
                {
                    if (Normalize(s.Item1) != want) continue;
                    var vol = s.Item2;
                    vol.GetMasterVolume(out float v);
                    vol.GetMute(out bool muted);
                    Guid ctx = Guid.Empty;
                    if (action == ActionType.AppMute)
                    {
                        if (muteTarget == null) muteTarget = !muted;
                        vol.SetMute(muteTarget.Value, ref ctx);
                        muted = muteTarget.Value;
                    }
                    else
                    {
                        v = Math.Max(0f, Math.Min(1f, v + (action == ActionType.AppVolumeUp ? Step : -Step)));
                        vol.SetMasterVolume(v, ref ctx);
                        if (muted && action == ActionType.AppVolumeUp) { vol.SetMute(false, ref ctx); muted = false; }
                    }
                    result = Tuple.Create(v, muted);
                }
                finally { Marshal.ReleaseComObject(s.Item2); }
            }
            return result;
        }

        /// <summary>Aplicaciones que tienen sonido abierto ahora mismo.</summary>
        public static List<string> RunningApps()
        {
            var names = new List<string>();
            foreach (var s in Sessions())
            {
                try { if (s.Item1.Length > 0 && !names.Contains(s.Item1, StringComparer.OrdinalIgnoreCase)) names.Add(s.Item1); }
                finally { Marshal.ReleaseComObject(s.Item2); }
            }
            names.Sort(StringComparer.OrdinalIgnoreCase);
            return names;
        }

        private static string Normalize(string n)
        {
            n = (n ?? "").Trim().ToLowerInvariant();
            return n.EndsWith(".exe") ? n.Substring(0, n.Length - 4) : n;
        }

        private static IEnumerable<Tuple<string, ISimpleAudioVolume>> Sessions()
        {
            var list = new List<Tuple<string, ISimpleAudioVolume>>();
            IMMDeviceEnumerator en = null;
            IMMDevice dev = null;
            IAudioSessionManager2 mgr = null;
            IAudioSessionEnumerator sessions = null;
            try
            {
                en = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
                if (en.GetDefaultAudioEndpoint(0 /* eRender */, 1 /* eMultimedia */, out dev) != 0 || dev == null) return list;
                Guid iid = typeof(IAudioSessionManager2).GUID;
                if (dev.Activate(ref iid, 0x17 /* CLSCTX_ALL */, IntPtr.Zero, out object o) != 0) return list;
                mgr = (IAudioSessionManager2)o;
                if (mgr.GetSessionEnumerator(out sessions) != 0 || sessions == null) return list;
                sessions.GetCount(out int count);
                for (int i = 0; i < count; i++)
                {
                    if (sessions.GetSession(i, out IAudioSessionControl2 ctl) != 0 || ctl == null) continue;
                    try
                    {
                        ctl.GetProcessId(out uint pid);
                        if (pid == 0) continue; // sonidos del sistema
                        string name;
                        try { name = Process.GetProcessById((int)pid).ProcessName; } catch { continue; }
                        var vol = ctl as ISimpleAudioVolume;
                        if (vol != null) list.Add(Tuple.Create(name, vol));
                    }
                    catch { }
                }
            }
            catch { }
            finally
            {
                if (sessions != null) Marshal.ReleaseComObject(sessions);
                if (mgr != null) Marshal.ReleaseComObject(mgr);
                if (dev != null) Marshal.ReleaseComObject(dev);
                if (en != null) Marshal.ReleaseComObject(en);
            }
            return list;
        }

        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        private class MMDeviceEnumeratorCom { }

        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceEnumerator
        {
            [PreserveSig] int EnumAudioEndpoints(int dataFlow, int stateMask, out IntPtr devices);
            [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice endpoint);
        }

        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDevice
        {
            [PreserveSig] int Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);
        }

        [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionManager2
        {
            [PreserveSig] int GetAudioSessionControl(IntPtr sessionGuid, int flags, out IntPtr sessionControl);
            [PreserveSig] int GetSimpleAudioVolume(IntPtr sessionGuid, int flags, out IntPtr audioVolume);
            [PreserveSig] int GetSessionEnumerator(out IAudioSessionEnumerator sessionEnum);
        }

        [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionEnumerator
        {
            [PreserveSig] int GetCount(out int sessionCount);
            [PreserveSig] int GetSession(int sessionCount, out IAudioSessionControl2 session);
        }

        [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionControl2
        {
            // IAudioSessionControl
            [PreserveSig] int GetState(out int state);
            [PreserveSig] int GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string name);
            [PreserveSig] int SetDisplayName([MarshalAs(UnmanagedType.LPWStr)] string value, ref Guid eventContext);
            [PreserveSig] int GetIconPath([MarshalAs(UnmanagedType.LPWStr)] out string path);
            [PreserveSig] int SetIconPath([MarshalAs(UnmanagedType.LPWStr)] string value, ref Guid eventContext);
            [PreserveSig] int GetGroupingParam(out Guid groupingParam);
            [PreserveSig] int SetGroupingParam(ref Guid overrideValue, ref Guid eventContext);
            [PreserveSig] int RegisterAudioSessionNotification(IntPtr newNotifications);
            [PreserveSig] int UnregisterAudioSessionNotification(IntPtr newNotifications);
            // IAudioSessionControl2
            [PreserveSig] int GetSessionIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string retVal);
            [PreserveSig] int GetSessionInstanceIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string retVal);
            [PreserveSig] int GetProcessId(out uint retVal);
            [PreserveSig] int IsSystemSoundsSession();
            [PreserveSig] int SetDuckingPreference(bool optOut);
        }

        [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface ISimpleAudioVolume
        {
            [PreserveSig] int SetMasterVolume(float level, ref Guid eventContext);
            [PreserveSig] int GetMasterVolume(out float level);
            [PreserveSig] int SetMute(bool mute, ref Guid eventContext);
            [PreserveSig] int GetMute(out bool mute);
        }
    }

    // =====================================================================
    //  Aviso en pantalla (volumen de una aplicación)
    // =====================================================================

    internal sealed class Osd : Form
    {
        private static Osd _instance;
        private string _title = "", _text = "";
        private float _level = -1;
        private bool _muted;
        private readonly Timer _hide = new Timer { Interval = 1300 };

        private Osd()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            BackColor = Theme.Surface;
            using (var g = CreateGraphics()) Size = new Size((int)(300 * g.DpiX / 96f), (int)(74 * g.DpiX / 96f));
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            _hide.Tick += (s, e) => { _hide.Stop(); Hide(); };
        }

        protected override bool ShowWithoutActivation => true;

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x08000000 /* WS_EX_NOACTIVATE */ | 0x00000080 /* WS_EX_TOOLWINDOW */ | 0x00000008 /* WS_EX_TOPMOST */;
                return cp;
            }
        }

        public static void Show(string title, string text, float level, bool muted)
        {
            if (_instance == null || _instance.IsDisposed) _instance = new Osd();
            var o = _instance;
            o._title = title; o._text = text; o._level = level; o._muted = muted;
            o.BackColor = Theme.Surface;
            var wa = Screen.PrimaryScreen.WorkingArea;
            o.Location = new Point(wa.Left + (wa.Width - o.Width) / 2, wa.Bottom - o.Height - (int)(60 * o.Height / 74f));
            if (!o.Visible) o.Show();
            o.Invalidate();
            o._hide.Stop();
            o._hide.Start();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            float s = g.DpiX / 96f;
            g.Clear(Theme.Back);
            var r = new RectangleF(1, 1, Width - 3, Height - 3);
            using (var p = Theme.Rounded(r, 12 * s))
            {
                using (var b = new SolidBrush(Theme.Surface)) g.FillPath(b, p);
                using (var br = Theme.LightBrush(r))
                using (var pen = new Pen(br, 2 * s)) g.DrawPath(pen, p);
            }
            using (var f = Theme.Head(11f))
                TextRenderer.DrawText(g, _title, f, new Rectangle((int)(16 * s), (int)(10 * s), Width - (int)(120 * s), (int)(24 * s)), Theme.Text, TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
            using (var f = new Font("Segoe UI Semibold", 10f))
                TextRenderer.DrawText(g, _text, f, new Rectangle(Width - (int)(150 * s), (int)(10 * s), (int)(134 * s), (int)(24 * s)), _muted ? Theme.Error : Theme.TextMuted, TextFormatFlags.Right);
            if (_level >= 0)
            {
                var bar = new RectangleF(16 * s, 46 * s, Width - 32 * s, 10 * s);
                using (var p = Theme.Rounded(bar, 5 * s))
                using (var b = new SolidBrush(Theme.Surface2)) g.FillPath(b, p);
                if (_level > 0 && !_muted)
                {
                    var fill = new RectangleF(bar.X, bar.Y, Math.Max(bar.Height, bar.Width * _level), bar.Height);
                    using (var p = Theme.Rounded(fill, 5 * s))
                    using (var b = Theme.LightBrush(bar)) g.FillPath(b, p);
                }
            }
        }
    }

    // =====================================================================
    //  Iniciar con Windows
    // =====================================================================

    internal static class Startup
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "MiniKeyboard";
        public const string BackgroundArg = "--segundo-plano";

        public static bool Enabled
        {
            get
            {
                try
                {
                    using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey))
                        return k?.GetValue(ValueName) is string v && v.IndexOf(Application.ExecutablePath, StringComparison.OrdinalIgnoreCase) >= 0;
                }
                catch { return false; }
            }
            set
            {
                using (var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (value) k.SetValue(ValueName, "\"" + Application.ExecutablePath + "\" " + BackgroundArg);
                    else if (k.GetValue(ValueName) != null) k.DeleteValue(ValueName);
                }
            }
        }
    }
}
