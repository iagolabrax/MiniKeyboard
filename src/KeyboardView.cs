using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace MiniKeyboard
{
    /// <summary>
    /// Dibujo del teclado visto desde arriba: 12 teclas (4×3) y 2 ruedas.
    /// Se pincha directamente en una tecla, en el centro de una rueda (pulsar)
    /// o en sus flechas (girar a la izquierda / a la derecha).
    ///
    /// Posiciones:
    ///  - Ruedas a la derecha: teclas a la izquierda en 4 columnas, ruedas a la derecha (Rueda 1 arriba).
    ///    Es la misma colocación que usaba el programa original (Tecla 1 arriba a la izquierda).
    ///  - Recto: el mismo teclado girado un cuarto de vuelta, con las ruedas arriba (lejos de ti).
    /// </summary>
    public sealed class KeyboardView : Control
    {
        // Medidas en la posición "ruedas a la derecha" (unidades lógicas).
        private const float BodyW = 704, BodyH = 400;
        private const float KeySize = 108, KeyPitch = 122, KeyX0 = 28, KeyY0 = 24;
        private const float KnobCx = 604, KnobR = 44, ArrowOffset = 72, ArrowW = 36, ArrowH = 56;
        private static readonly float[] KnobCy = { 100, 300 };

        public const int KnobsShown = 2;

        private bool _upright;
        private int _selected;
        private int _hover = -1;
        private readonly ToolTip _tip = new ToolTip { InitialDelay = 300, ReshowDelay = 100 };
        private int _tipSlot = -2;

        public Func<int, string> AssignmentOf = s => "";
        public Func<int, bool> PendingOf = s => false;
        public event Action<int> SlotClicked;

        public KeyboardView()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            BackColor = Theme.Surface;
            Animator.Subscribe(this);   // la luz RGB se mueve
        }

        /// <summary>true = recto (ruedas arriba); false = ruedas a la derecha.</summary>
        public bool Upright { get => _upright; set { if (_upright != value) { _upright = value; Invalidate(); } } }

        public int SelectedSlot { get => _selected; set { if (_selected != value) { _selected = value; Invalidate(); } } }

        private int _flashSlot = -1;
        private DateTime _flashUntil;

        /// <summary>Ilumina un momento una posición (modo prueba).</summary>
        public void Flash(int slot)
        {
            _flashSlot = slot;
            _flashUntil = DateTime.Now.AddMilliseconds(900);
            Invalidate();
        }

        private void DrawFlash(Graphics g)
        {
            if (_flashSlot < 0) return;
            double left = (_flashUntil - DateTime.Now).TotalMilliseconds;
            if (left <= 0) { _flashSlot = -1; return; }
            int strength = (int)(230 * Math.Min(1, left / 600));
            if (Slots.IsKnob(_flashSlot))
            {
                int k = Slots.KnobIndex(_flashSlot), a = Slots.KnobAction(_flashSlot);
                if (k >= KnobsShown) return;
                if (a == 1)
                {
                    var c = KnobCenter(k);
                    HaloEllipse(g, c, KnobR + 4, Color.White, 18, strength);
                    using (var pen = new Pen(Color.FromArgb(strength, Color.White), 3f)) g.DrawEllipse(pen, c.X - KnobR - 6, c.Y - KnobR - 6, (KnobR + 6) * 2, (KnobR + 6) * 2);
                }
                else
                {
                    var r = ArrowRect(k, a);
                    Halo(g, r, 10, Color.White, 14, strength);
                }
            }
            else if (_flashSlot < 12)
            {
                var r = KeyRect(_flashSlot);
                Halo(g, r, 12, Color.White, 18, strength);
                using (var p = Theme.Rounded(Inflate(r, 6), 16))
                using (var pen = new Pen(Color.FromArgb(strength, Color.White), 3f)) g.DrawPath(pen, p);
            }
        }

        /// <summary>Proporción ancho/alto del dibujo en la posición actual.</summary>
        public float Aspect => _upright ? BodyH / BodyW : BodyW / BodyH;

        // =====================================================================
        //  Geometría
        // =====================================================================

        private float ViewW => _upright ? BodyH : BodyW;
        private float ViewH => _upright ? BodyW : BodyH;

        /// <summary>Pasa un punto de la posición "ruedas a la derecha" a la posición que se está mostrando.</summary>
        private PointF Map(float x, float y) => _upright ? new PointF(y, BodyW - x) : new PointF(x, y);

        private RectangleF MapRect(float x, float y, float w, float h)
        {
            var a = Map(x, y);
            var b = Map(x + w, y + h);
            return RectangleF.FromLTRB(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y));
        }

        private RectangleF KeyRect(int key)
        {
            int r = key / 4, c = key % 4;
            return MapRect(KeyX0 + c * KeyPitch, KeyY0 + r * KeyPitch, KeySize, KeySize);
        }

        private PointF KnobCenter(int knob) => Map(KnobCx, KnobCy[knob]);

        /// <summary>Flecha de giro: a = 0 izquierda (↺), a = 2 derecha (↻). Siempre a los lados de la rueda tal como se ve.</summary>
        private RectangleF ArrowRect(int knob, int a)
        {
            var c = KnobCenter(knob);
            float dx = a == 0 ? -ArrowOffset : ArrowOffset;
            return new RectangleF(c.X + dx - ArrowW / 2, c.Y - ArrowH / 2, ArrowW, ArrowH);
        }

        private float _scale = 1, _ox, _oy;

        private void ComputeTransform()
        {
            float pad = 12;
            float sx = (Width - 2 * pad) / ViewW, sy = (Height - 2 * pad) / ViewH;
            _scale = Math.Max(0.05f, Math.Min(sx, sy));
            _ox = (Width - ViewW * _scale) / 2;
            _oy = (Height - ViewH * _scale) / 2;
        }

        private PointF ToLogical(Point p) => new PointF((p.X - _ox) / _scale, (p.Y - _oy) / _scale);

        public int HitTest(Point p)
        {
            ComputeTransform();
            var q = ToLogical(p);
            for (int k = 0; k < KnobsShown; k++)
            {
                if (Inflate(ArrowRect(k, 0), 4).Contains(q)) return Slots.Knob(k, 0);
                if (Inflate(ArrowRect(k, 2), 4).Contains(q)) return Slots.Knob(k, 2);
                var c = KnobCenter(k);
                float dx = q.X - c.X, dy = q.Y - c.Y;
                if (dx * dx + dy * dy <= (KnobR + 4) * (KnobR + 4)) return Slots.Knob(k, 1);
            }
            for (int i = 0; i < 12; i++)
                if (Inflate(KeyRect(i), 3).Contains(q)) return i;
            return -1;
        }

        private static RectangleF Inflate(RectangleF r, float d) { r.Inflate(d, d); return r; }

        // =====================================================================
        //  Ratón
        // =====================================================================

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int h = HitTest(e.Location);
            if (h != _hover) { _hover = h; Cursor = h >= 0 ? Cursors.Hand : Cursors.Default; Invalidate(); }
            if (h != _tipSlot)
            {
                _tipSlot = h;
                if (h < 0) _tip.SetToolTip(this, null);
                else
                {
                    string a = AssignmentOf(h);
                    _tip.SetToolTip(this, Slots.Name(h) + "\n" + (a.Length > 0 ? a : "Sin función"));
                }
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hover = -1; _tipSlot = -2;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            int h = HitTest(e.Location);
            if (h >= 0) SlotClicked?.Invoke(h);
        }

        // =====================================================================
        //  Dibujo (estilo gaming: teclas negras con retroiluminación RGB)
        // =====================================================================

        private Color LightAt(RectangleF r) => Theme.Light((r.X + r.Width / 2) / ViewW, (r.Y + r.Height / 2) / ViewH);
        private Color LightAt(PointF p) => Theme.Light(p.X / ViewW, p.Y / ViewH);

        /// <summary>Halo de luz suave alrededor de una forma (sin desenfoque real: capas translúcidas).</summary>
        private static void Halo(Graphics g, RectangleF r, float radius, Color c, float spread, int strength)
        {
            if (Theme.P.Calm && c != Color.White) strength = strength * 2 / 5;   // tema sobrio: luz más discreta
            const int steps = 6;
            for (int i = steps; i >= 1; i--)
            {
                float d = spread * i / steps;
                int alpha = Math.Min(255, strength * (steps - i + 1) / steps / 2 + 4);
                using (var p = Theme.Rounded(Inflate(r, d), radius + d))
                using (var b = new SolidBrush(Color.FromArgb(alpha, c)))
                    g.FillPath(b, p);
            }
        }

        private static void HaloEllipse(Graphics g, PointF c, float r, Color col, float spread, int strength)
        {
            if (Theme.P.Calm && col != Color.White) strength = strength * 2 / 5;
            const int steps = 6;
            for (int i = steps; i >= 1; i--)
            {
                float rr = r + spread * i / steps;
                int alpha = Math.Min(255, strength * (steps - i + 1) / steps / 2 + 4);
                using (var b = new SolidBrush(Color.FromArgb(alpha, col)))
                    g.FillEllipse(b, c.X - rr, c.Y - rr, rr * 2, rr * 2);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Theme.Surface);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            ComputeTransform();

            var state = g.Save();
            g.TranslateTransform(_ox, _oy);
            g.ScaleTransform(_scale, _scale);

            DrawBody(g);
            for (int i = 0; i < 12; i++) DrawKey(g, i);
            for (int k = 0; k < KnobsShown; k++) DrawKnob(g, k);
            DrawFlash(g);

            g.Restore(state);
        }

        private void DrawBody(Graphics g)
        {
            var body = new RectangleF(0, 0, ViewW, ViewH);

            // Resplandor RGB alrededor de la carcasa
            for (int i = 6; i >= 1; i--)
            {
                float d = i * 2.6f;
                using (var path = Theme.Rounded(Inflate(body, d), 24 + d))
                using (var br = Theme.LightBrush(body))
                {
                    var blend = br.InterpolationColors;
                    for (int j = 0; j < blend.Colors.Length; j++) blend.Colors[j] = Color.FromArgb(10 + (6 - i) * 7, blend.Colors[j]);
                    br.InterpolationColors = blend;
                    using (var pen = new Pen(br, 3f)) g.DrawPath(pen, path);
                }
            }

            using (var path = Theme.Rounded(body, 24))
            {
                using (var br = new LinearGradientBrush(body, Theme.P.BodyTop, Theme.P.BodyBottom, 60f))
                    g.FillPath(br, path);
                using (var br = Theme.LightBrush(body))
                using (var pen = new Pen(br, 2.6f))
                    g.DrawPath(pen, path);
            }
            var inner = new RectangleF(9, 9, ViewW - 18, ViewH - 18);
            using (var path = Theme.Rounded(inner, 17))
            using (var pen = new Pen(Color.FromArgb(22, 255, 255, 255), 1.2f))
                g.DrawPath(pen, path);

            // Tornillos
            foreach (var p in new[] { new PointF(17, 17), new PointF(ViewW - 17, 17), new PointF(17, ViewH - 17), new PointF(ViewW - 17, ViewH - 17) })
            {
                using (var b = new SolidBrush(Color.FromArgb(58, 60, 70))) g.FillEllipse(b, p.X - 5, p.Y - 5, 10, 10);
                using (var pen = new Pen(Color.FromArgb(24, 25, 30), 1.4f)) g.DrawLine(pen, p.X - 3, p.Y, p.X + 3, p.Y);
            }

            // Conector USB-C
            var usb = MapRect(KnobCx - 34, -5, 68, 12);
            using (var path = Theme.Rounded(usb, 5))
            using (var b = new SolidBrush(Color.FromArgb(14, 14, 18)))
            using (var pen = new Pen(Color.FromArgb(90, 92, 104), 1.2f))
            {
                g.FillPath(b, path);
                g.DrawPath(pen, path);
            }
        }

        private void DrawKey(Graphics g, int key)
        {
            var r = KeyRect(key);
            bool sel = _selected == key, hov = _hover == key;
            string a = AssignmentOf(key);
            bool assigned = a.Length > 0;
            Color light = LightAt(r);

            // Retroiluminación bajo la tecla
            Halo(g, r, 12, light, sel ? 16 : (hov ? 12 : 9), sel ? 150 : (hov ? 110 : 80));

            // Tecla negra
            using (var p = Theme.Rounded(r, 12))
            using (var b = new SolidBrush(Theme.P.KeySide))
                g.FillPath(b, p);
            var topRect = new RectangleF(r.X + 6, r.Y + 4, r.Width - 12, r.Height - 13);
            using (var p = Theme.Rounded(topRect, 9))
            using (var b = new LinearGradientBrush(topRect, Theme.Blend(Theme.P.KeyTop, Color.White, sel ? 0.10f : 0.05f), Theme.Blend(Theme.P.KeyTop, Color.Black, 0.25f), 90f))
                g.FillPath(b, p);

            // Filo iluminado
            using (var p = Theme.Rounded(r, 12))
            using (var pen = new Pen(Color.FromArgb(sel || hov ? 255 : 170, light), sel ? 3f : 1.6f))
                g.DrawPath(pen, p);
            if (sel)
                using (var p = Theme.Rounded(Inflate(r, 4.5f), 15))
                using (var pen = new Pen(Color.FromArgb(230, 255, 255, 255), 1.6f))
                    g.DrawPath(pen, p);

            // Textos
            using (var small = new Font("Segoe UI", 11f, GraphicsUnit.Pixel))
            using (var mb = new SolidBrush(Color.FromArgb(230, light)))
                g.DrawString((key + 1).ToString(), small, mb, topRect.X + 6, topRect.Y + 4);

            var textRect = new RectangleF(topRect.X + 5, topRect.Y + 20, topRect.Width - 10, topRect.Height - 24);
            using (var f = new Font("Segoe UI", assigned ? 13f : 12f, assigned ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel))
            using (var tb = new SolidBrush(assigned ? Color.FromArgb(242, 242, 250) : Color.FromArgb(70, 72, 84)))
            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisWord })
                g.DrawString(assigned ? a : "—", f, tb, textRect, sf);

            if (PendingOf(key)) DrawPendingDot(g, new PointF(topRect.Right - 9, topRect.Y + 10));
        }

        private void DrawKnob(Graphics g, int k)
        {
            var c = KnobCenter(k);
            int press = Slots.Knob(k, 1);
            bool selPress = _selected == press, hovPress = _hover == press;
            Color light = LightAt(c);

            using (var f = Theme.Head(9f))
            using (var b = new SolidBrush(Color.FromArgb(200, light)))
            using (var sf = new StringFormat { Alignment = StringAlignment.Center })
                g.DrawString("RUEDA " + (k + 1), f, b, new RectangleF(c.X - 60, c.Y - KnobR - 23, 120, 18), sf);

            // Aro de luz
            HaloEllipse(g, c, KnobR + 2, light, selPress ? 16 : 10, selPress ? 160 : (hovPress ? 120 : 90));
            var outer = new RectangleF(c.X - KnobR, c.Y - KnobR, KnobR * 2, KnobR * 2);
            using (var pen = new Pen(light, selPress ? 4f : 2.5f)) g.DrawEllipse(pen, Inflate(outer, 2.5f));

            // Metal oscuro
            using (var b = new LinearGradientBrush(outer, Color.FromArgb(96, 100, 112), Color.FromArgb(24, 25, 30), 45f))
                g.FillEllipse(b, outer);
            var face = Inflate(outer, -6);
            using (var b = new LinearGradientBrush(face, Color.FromArgb(30, 31, 38), Color.FromArgb(74, 77, 90), 45f))
                g.FillEllipse(b, face);
            using (var pen = new Pen(Color.FromArgb(16, 255, 255, 255), 1f))
                for (float rr = 8; rr < KnobR - 8; rr += 5)
                    g.DrawEllipse(pen, c.X - rr, c.Y - rr, rr * 2, rr * 2);
            // Marca iluminada
            using (var pen = new Pen(light, 3f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                g.DrawLine(pen, c.X, c.Y - KnobR + 9, c.X, c.Y - KnobR + 18);
            if (selPress)
                using (var pen = new Pen(Color.FromArgb(230, 255, 255, 255), 1.6f))
                    g.DrawEllipse(pen, Inflate(outer, 7));

            string pa = AssignmentOf(press);
            using (var f = new Font("Segoe UI", 10f, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var b = new SolidBrush(pa.Length > 0 ? Color.FromArgb(240, 240, 248) : Color.FromArgb(120, 122, 136)))
            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter })
                g.DrawString(pa.Length > 0 ? pa : "pulsar", f, b, new RectangleF(c.X - KnobR + 8, c.Y - 12, KnobR * 2 - 16, 28), sf);
            if (PendingOf(press)) DrawPendingDot(g, new PointF(c.X + KnobR * 0.7f, c.Y - KnobR * 0.7f));

            DrawArrow(g, k, 0);
            DrawArrow(g, k, 2);
        }

        private void DrawArrow(Graphics g, int k, int a)
        {
            int slot = Slots.Knob(k, a);
            var r = ArrowRect(k, a);
            bool sel = _selected == slot, hov = _hover == slot;
            bool assigned = AssignmentOf(slot).Length > 0;
            Color light = LightAt(r);

            if (sel || hov) Halo(g, r, 10, light, sel ? 10 : 6, sel ? 140 : 80);
            Color fill = sel ? light : Color.FromArgb(hov ? 60 : 36, assigned ? light : Color.White);
            using (var p = Theme.Rounded(r, 10))
            {
                using (var b = new SolidBrush(fill)) g.FillPath(b, p);
                using (var pen = new Pen(Color.FromArgb(sel || hov || assigned ? 230 : 90, sel ? Color.White : light), sel ? 1.8f : 1.3f)) g.DrawPath(pen, p);
            }

            var c = new PointF(r.X + r.Width / 2, r.Y + r.Height / 2 - 4);
            float rad = 11;
            Color arrow = sel ? Color.FromArgb(10, 10, 14) : Color.White;
            using (var pen = new Pen(arrow, 3f) { StartCap = LineCap.Round })
            {
                pen.CustomEndCap = new AdjustableArrowCap(3.2f, 3.2f);
                if (a == 0) g.DrawArc(pen, c.X - rad, c.Y - rad, rad * 2, rad * 2, 20, -250);   // antihorario
                else g.DrawArc(pen, c.X - rad, c.Y - rad, rad * 2, rad * 2, 160, 250);          // horario
            }
            using (var f = new Font("Segoe UI", 9f, GraphicsUnit.Pixel))
            using (var b = new SolidBrush(sel ? Color.FromArgb(10, 10, 14) : Color.FromArgb(190, 192, 206)))
            using (var sf = new StringFormat { Alignment = StringAlignment.Center })
                g.DrawString(a == 0 ? "izq." : "der.", f, b, new RectangleF(r.X, r.Bottom - 15, r.Width, 13), sf);

            if (PendingOf(slot)) DrawPendingDot(g, new PointF(r.Right - 5, r.Y + 5));
        }

        private static void DrawPendingDot(Graphics g, PointF p)
        {
            using (var b = new SolidBrush(Color.FromArgb(90, Theme.Pending))) g.FillEllipse(b, p.X - 9, p.Y - 9, 18, 18);
            using (var b = new SolidBrush(Theme.Pending)) g.FillEllipse(b, p.X - 6, p.Y - 6, 12, 12);
            using (var pen = new Pen(Color.FromArgb(10, 10, 14), 1.5f)) g.DrawEllipse(pen, p.X - 6, p.Y - 6, 12, 12);
        }
    }
}
