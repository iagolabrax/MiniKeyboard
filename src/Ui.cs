using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace MiniKeyboard
{
    public enum UiVariant { Secondary, Primary, Ghost, Danger }

    /// <summary>Botón plano con esquinas redondeadas que sigue el tema. Sirve también de interruptor (Checked).</summary>
    public class UiButton : Control
    {
        private bool _hover, _down, _checked;
        private UiVariant _variant;

        public float Radius = 8;
        /// <summary>Si tiene valor, se dibuja una muestra de color redonda (para elegir colores).</summary>
        public Color? Swatch;
        /// <summary>Muestra de color con todos los colores (tema RGB).</summary>
        public bool RainbowSwatch;
        /// <summary>Segundo color de la muestra (degradado del tema).</summary>
        public Color? Swatch2;

        public UiButton(string text = "", UiVariant variant = UiVariant.Secondary)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            SetStyle(ControlStyles.Selectable, false);
            Text = text;
            _variant = variant;
            Cursor = Cursors.Hand;
            if (variant == UiVariant.Primary) Animator.Subscribe(this);
        }

        public UiVariant Variant { get => _variant; set { _variant = value; Invalidate(); } }

        /// <summary>Se dibuja en gris como «no disponible», pero sigue mostrando su ayuda emergente.</summary>
        public bool LooksDisabled;
        public bool Checked { get => _checked; set { if (_checked != value) { _checked = value; Invalidate(); } } }

        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }
        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Cursor = Enabled ? Cursors.Hand : Cursors.Default; Invalidate(); }
        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; _down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { _down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }

        /// <summary>Ajusta el ancho al texto.</summary>
        public UiButton FitWidth(int minWidth, int padding)
        {
            var sz = TextRenderer.MeasureText(Text, Font);
            Width = Math.Max(minWidth, sz.Width + padding * 2 + (Swatch.HasValue ? Height : 0));
            return this;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent?.BackColor ?? Theme.Surface);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float s = g.DpiX / 96f;

            Color fill, border, text;
            bool enabled = Enabled && !LooksDisabled;
            switch (_variant)
            {
                case UiVariant.Primary:
                    fill = !enabled ? Theme.Surface2 : _hover ? Theme.AccentHover : Theme.Accent;
                    if (_down && enabled) fill = Theme.Blend(fill, Color.Black, 0.12f);
                    border = fill;
                    text = enabled ? Theme.AccentText : Theme.TextFaint;
                    break;
                case UiVariant.Ghost:
                    fill = _checked ? Theme.AccentSoft : (_hover && enabled ? Theme.SurfaceHover : (Parent?.BackColor ?? Theme.Surface));
                    border = _checked ? Theme.Accent : fill;
                    text = !enabled ? Theme.TextFaint : _checked ? Theme.Text : (_hover ? Theme.Text : Theme.TextMuted);
                    break;
                case UiVariant.Danger:
                    fill = Theme.Blend(Theme.Surface2, Theme.Error, _hover ? 0.32f : 0.22f);
                    border = Theme.Error;
                    text = Theme.P.Dark ? Color.White : Theme.Error;
                    break;
                default:
                    fill = _checked ? Theme.AccentSoft : (_hover && enabled ? Theme.SurfaceHover : Theme.Surface2);
                    if (_down && enabled) fill = Theme.Blend(fill, Theme.Accent, 0.15f);
                    border = _checked ? Theme.Accent : (_hover && enabled ? Theme.Blend(Theme.Border, Theme.Text, 0.15f) : Theme.Border);
                    text = enabled ? Theme.Text : Theme.TextFaint;
                    break;
            }

            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (var path = Theme.Rounded(r, Radius * s))
            {
                if (_variant == UiVariant.Primary && Enabled && !LooksDisabled)
                {
                    // Degradado de los dos colores del tema (en el tema RGB, arcoíris en movimiento)
                    using (var b = Theme.P.Rainbow ? Theme.LightBrush(r) : new System.Drawing.Drawing2D.LinearGradientBrush(r, Theme.Accent, Theme.Accent2, 0f))
                        g.FillPath(b, path);
                    if (_hover || _down)
                        using (var b = new SolidBrush(_down ? Color.FromArgb(50, 0, 0, 0) : Color.FromArgb(40, 255, 255, 255))) g.FillPath(b, path);
                }
                else
                {
                    using (var b = new SolidBrush(fill)) g.FillPath(b, path);
                    using (var p = new Pen(border, _checked ? 1.6f * s : 1f)) g.DrawPath(p, path);
                }
            }

            var textRect = new Rectangle(0, 0, Width, Height);
            if (Swatch.HasValue)
            {
                float d = Height * 0.46f;
                float x = Text.Length > 0 ? 10 * s : (Width - d) / 2;
                var sr = new RectangleF(x, (Height - d) / 2, d, d);
                if (RainbowSwatch)
                    for (int i = 0; i < 12; i++)
                        using (var b = new SolidBrush(Theme.Hsv(i / 12.0, 0.85, 1))) g.FillPie(b, sr.X, sr.Y, sr.Width, sr.Height, i * 30 - 90, 31);
                else if (Swatch2.HasValue)
                    using (var b = new System.Drawing.Drawing2D.LinearGradientBrush(sr, Swatch.Value, Swatch2.Value, 45f)) g.FillEllipse(b, sr);
                else
                    using (var b = new SolidBrush(Swatch.Value)) g.FillEllipse(b, sr);
                using (var p = new Pen(Color.FromArgb(110, 128, 128, 128), 1f)) g.DrawEllipse(p, x, (Height - d) / 2, d, d);
                textRect = new Rectangle((int)(x + d + 4 * s), 0, Width - (int)(x + d + 4 * s), Height);
            }
            if (Text.Length > 0)
                TextRenderer.DrawText(g, Text, Font, textRect, text,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
        }
    }

    /// <summary>Línea fina con la luz del tema (RGB en movimiento).</summary>
    public class RgbLine : Control
    {
        public RgbLine()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            Animator.Subscribe(this);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var r = new RectangleF(0, 0, Width, Height);
            using (var b = Theme.LightBrush(r)) e.Graphics.FillRectangle(b, r);
        }
    }

    /// <summary>Tarjeta: panel con fondo y borde redondeados.</summary>
    public class Card : Panel
    {
        public float Radius = 12;

        public Card()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            BackColor = Theme.Surface;
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent?.BackColor ?? Theme.Back);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float s = g.DpiX / 96f;
            using (var path = Theme.Rounded(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), Radius * s))
            {
                using (var b = new SolidBrush(Theme.Surface)) g.FillPath(b, path);
                using (var p = new Pen(Theme.Border)) g.DrawPath(p, path);
            }
        }
    }

    /// <summary>Indicador redondeado con un punto de color (estado de la conexión).</summary>
    public class Pill : Control
    {
        public Color Dot = Color.Gray;

        public Pill()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
        }

        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent?.BackColor ?? Theme.Header);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float s = g.DpiX / 96f;
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (var path = Theme.Rounded(r, Height / 2f))
            {
                using (var b = new SolidBrush(Theme.Blend(Theme.Surface2, Dot, 0.14f))) g.FillPath(b, path);
                using (var p = new Pen(Theme.Blend(Theme.Border, Dot, 0.45f))) g.DrawPath(p, path);
            }
            float d = 9 * s;
            float x = 13 * s;
            using (var b = new SolidBrush(Color.FromArgb(60, Dot))) g.FillEllipse(b, x - 3 * s, (Height - d) / 2 - 3 * s, d + 6 * s, d + 6 * s);
            using (var b = new SolidBrush(Dot)) g.FillEllipse(b, x, (Height - d) / 2, d, d);
            TextRenderer.DrawText(g, Text, Font, new Rectangle((int)(x + d + 8 * s), 0, Width - (int)(x + d + 14 * s), Height), Theme.Text,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
        }
    }

    /// <summary>Modo oscuro de Windows para la barra de título y las barras de desplazamiento.</summary>
    internal static class DarkMode
    {
        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        private static extern int SetWindowTheme(IntPtr hwnd, string subAppName, string subIdList);

        public static void TitleBar(Form f, bool dark)
        {
            try
            {
                int v = dark ? 1 : 0;
                if (DwmSetWindowAttribute(f.Handle, 20, ref v, 4) != 0)   // Windows 10 20H1 y posteriores
                    DwmSetWindowAttribute(f.Handle, 19, ref v, 4);        // Windows 10 anteriores
            }
            catch { }
        }

        public static void ScrollBars(Control c, bool dark)
        {
            try { SetWindowTheme(c.Handle, dark ? "DarkMode_Explorer" : "Explorer", null); } catch { }
        }
    }
}

namespace MiniKeyboard
{
    /// <summary>Colores del menú desplegable según el tema.</summary>
    internal sealed class ThemedMenuColors : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground => Theme.Surface2;
        public override Color ImageMarginGradientBegin => Theme.Surface2;
        public override Color ImageMarginGradientMiddle => Theme.Surface2;
        public override Color ImageMarginGradientEnd => Theme.Surface2;
        public override Color MenuBorder => Theme.Border;
        public override Color MenuItemBorder => Theme.Accent;
        public override Color MenuItemSelected => Theme.AccentSoft;
        public override Color MenuItemSelectedGradientBegin => Theme.AccentSoft;
        public override Color MenuItemSelectedGradientEnd => Theme.AccentSoft;
        public override Color SeparatorDark => Theme.Border;
        public override Color SeparatorLight => Theme.Border;
        public override Color CheckBackground => Theme.AccentSoft;
        public override Color CheckSelectedBackground => Theme.AccentSoft;
        public override Color CheckPressedBackground => Theme.AccentSoft;
    }

    internal sealed class ThemedMenuRenderer : ToolStripProfessionalRenderer
    {
        public ThemedMenuRenderer() : base(new ThemedMenuColors()) { RoundedEdges = false; }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? (e.Item.Tag as string == "muted" ? Theme.TextMuted : Theme.Text) : Theme.TextFaint;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e)
        {
            using (var b = new SolidBrush(Theme.Surface2)) e.Graphics.FillRectangle(b, e.AffectedBounds);
        }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            using (var b = new SolidBrush(Theme.Surface2)) e.Graphics.FillRectangle(b, e.AffectedBounds);
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = e.ImageRectangle;
            float d = Math.Min(r.Width, r.Height) * 0.5f;
            using (var b = new SolidBrush(Theme.Accent))
                g.FillEllipse(b, r.X + (r.Width - d) / 2, r.Y + (r.Height - d) / 2, d, d);
        }
    }

    /// <summary>Ventanita para escribir un nombre (perfil nuevo, renombrar…).</summary>
    internal sealed class NameDialog : Form
    {
        private readonly TextBox _box;
        private readonly Label _error;
        private readonly Func<string, string> _validate;

        public string Value => _box.Text.Trim();

        public NameDialog(string title, string prompt, string initial, Func<string, string> validate, float scale, int maxLength = 40)
        {
            int S(int v) => (int)Math.Round(v * scale);
            _validate = validate;
            Text = title;
            Font = new Font("Segoe UI", 9.75f);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(S(400), S(178));
            BackColor = Theme.Surface;
            ForeColor = Theme.Text;

            var lbl = new Label { Text = prompt, AutoSize = true, Location = new Point(S(20), S(18)), ForeColor = Theme.Text };
            _box = new TextBox
            {
                Text = initial, Location = new Point(S(20), S(46)), Width = S(360), MaxLength = maxLength,
                BackColor = Theme.Surface2, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle, Font = new Font("Segoe UI", 11f)
            };
            _error = new Label { AutoSize = true, Location = new Point(S(20), S(84)), ForeColor = Theme.Error };
            var ok = new UiButton("Aceptar", UiVariant.Primary) { Size = new Size(S(110), S(36)), Location = new Point(S(270), S(124)) };
            var cancel = new UiButton("Cancelar") { Size = new Size(S(110), S(36)), Location = new Point(S(150), S(124)) };
            ok.Click += (s, e) => TryAccept();
            cancel.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };
            _box.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; TryAccept(); }
                else if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; DialogResult = DialogResult.Cancel; Close(); }
            };
            Controls.AddRange(new Control[] { lbl, _box, _error, ok, cancel });
            Shown += (s, e) => { _box.Focus(); _box.SelectAll(); };
            HandleCreated += (s, e) => DarkMode.TitleBar(this, Theme.P.Dark);
        }

        private void TryAccept()
        {
            string err = _validate(Value);
            if (err != null) { _error.Text = err; return; }
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}

namespace MiniKeyboard
{
    /// <summary>Elegir una aplicación con sonido (o escribir su nombre).</summary>
    internal sealed class AppPickerDialog : Form
    {
        private readonly ListBox _list;
        private readonly TextBox _box;
        private readonly Label _error;

        public string Value => _box.Text.Trim();

        public AppPickerDialog(string title, List<string> apps, string initial, float scale)
        {
            int S(int v) => (int)Math.Round(v * scale);
            Text = title;
            Font = new Font("Segoe UI", 9.75f);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(S(420), S(400));
            BackColor = Theme.Surface;
            ForeColor = Theme.Text;

            var lbl = new Label { Text = "Aplicaciones con sonido ahora mismo:", AutoSize = true, Location = new Point(S(20), S(16)) };
            _list = new ListBox
            {
                Location = new Point(S(20), S(42)), Size = new Size(S(380), S(190)), BorderStyle = BorderStyle.FixedSingle,
                BackColor = Theme.Surface2, ForeColor = Theme.Text, Font = new Font("Segoe UI", 10.5f), IntegralHeight = false
            };
            foreach (var a in apps) _list.Items.Add(a);
            if (apps.Count == 0) _list.Items.Add("(ninguna: pon algo a sonar o escribe el nombre)");
            var lbl2 = new Label { Text = "O escribe el nombre del programa (p. ej. spotify, chrome, discord):", AutoSize = true, Location = new Point(S(20), S(244)), ForeColor = Theme.TextMuted };
            _box = new TextBox
            {
                Text = initial, Location = new Point(S(20), S(270)), Width = S(380), MaxLength = 80,
                BackColor = Theme.Surface2, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle, Font = new Font("Segoe UI", 11f)
            };
            _error = new Label { AutoSize = true, Location = new Point(S(20), S(306)), ForeColor = Theme.Error };
            _list.SelectedIndexChanged += (s, e) => { if (apps.Count > 0 && _list.SelectedItem != null) _box.Text = _list.SelectedItem.ToString(); };
            _list.DoubleClick += (s, e) => TryAccept();
            var ok = new UiButton("Aceptar", UiVariant.Primary) { Size = new Size(S(110), S(36)), Location = new Point(S(290), S(346)) };
            var cancel = new UiButton("Cancelar") { Size = new Size(S(110), S(36)), Location = new Point(S(170), S(346)) };
            ok.Click += (s, e) => TryAccept();
            cancel.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };
            _box.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; TryAccept(); }
                else if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; DialogResult = DialogResult.Cancel; Close(); }
            };
            Controls.AddRange(new Control[] { lbl, _list, lbl2, _box, _error, ok, cancel });
            HandleCreated += (s, e) => { DarkMode.TitleBar(this, true); DarkMode.ScrollBars(_list, true); };
        }

        private void TryAccept()
        {
            if (Value.Length == 0) { _error.Text = "Elige una aplicación o escribe su nombre."; return; }
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
