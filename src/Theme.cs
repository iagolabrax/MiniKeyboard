using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Linq;
using System.Windows.Forms;

namespace MiniKeyboard
{
    /// <summary>Colores de un tema. Todos son oscuros, estilo gaming.</summary>
    public sealed class Palette
    {
        public string Id, Name;
        /// <summary>Luz RGB animada (arcoíris) en el teclado y en los detalles.</summary>
        public bool Rainbow;
        /// <summary>Tema sobrio: luz fija, sin movimiento.</summary>
        public bool Calm;
        public bool Dark => true;
        public Color Back, Surface, Surface2, SurfaceHover, Border, Text, TextMuted, TextFaint;
        public Color Accent, Accent2, AccentHover, AccentSoft, AccentText = Color.White;
        public Color Pending = Color.FromArgb(255, 176, 32), Ok = Color.FromArgb(52, 211, 120), Error = Color.FromArgb(255, 84, 112);
        public Color Header;
        public Color BodyTop = H("#1C1D24"), BodyBottom = H("#08080B"), KeyTop = H("#272832"), KeySide = H("#0E0E13");

        private static Color H(string hex) => ColorTranslator.FromHtml(hex);

        public static readonly List<Palette> All = new List<Palette>
        {
            new Palette
            {
                Id = "rgb", Name = "RGB", Rainbow = true,
                Back = H("#09090D"), Surface = H("#111118"), Surface2 = H("#191922"), SurfaceHover = H("#22222F"), Border = H("#25253A"),
                Text = H("#EEEEF8"), TextMuted = H("#9C9CB8"), TextFaint = H("#55556F"),
                Accent = H("#A855F7"), Accent2 = H("#06B6D4"), AccentHover = H("#BB7BFA"), AccentSoft = H("#26173F"), AccentText = H("#0A0A0F"),
                Header = H("#060609"),
            },
            new Palette
            {
                Id = "cyberpunk", Name = "Cyberpunk",
                Back = H("#0A0A0C"), Surface = H("#121215"), Surface2 = H("#1B1B20"), SurfaceHover = H("#25252C"), Border = H("#2C2C33"),
                Text = H("#F2F2EE"), TextMuted = H("#A5A59A"), TextFaint = H("#5C5C55"),
                Accent = H("#FCEE0A"), Accent2 = H("#00F0FF"), AccentHover = H("#FFF45C"), AccentSoft = H("#33300C"), AccentText = H("#0A0A0C"),
                Pending = H("#FF2A6D"),
                Header = H("#060607"),
            },
            new Palette
            {
                Id = "toxico", Name = "Tóxico",
                Back = H("#080B09"), Surface = H("#0F1411"), Surface2 = H("#161D18"), SurfaceHover = H("#1F2922"), Border = H("#223026"),
                Text = H("#E9F7EC"), TextMuted = H("#93B29A"), TextFaint = H("#4F6A56"),
                Accent = H("#44D62C"), Accent2 = H("#00FF9C"), AccentHover = H("#6BE356"), AccentSoft = H("#14301A"), AccentText = H("#031005"),
                Header = H("#050706"),
            },
            new Palette
            {
                Id = "fuego", Name = "Fuego",
                Back = H("#0C0808"), Surface = H("#150E0F"), Surface2 = H("#1E1516"), SurfaceHover = H("#2A1C1E"), Border = H("#33201F"),
                Text = H("#F9ECEC"), TextMuted = H("#BE9D9D"), TextFaint = H("#6E5252"),
                Accent = H("#FF1E3C"), Accent2 = H("#FF8A00"), AccentHover = H("#FF4D64"), AccentSoft = H("#3A1016"),
                Pending = H("#FACC15"),
                Header = H("#080505"),
            },
            new Palette
            {
                Id = "artico", Name = "Ártico",
                Back = H("#070A0F"), Surface = H("#0E131B"), Surface2 = H("#151C27"), SurfaceHover = H("#1E2735"), Border = H("#212C3D"),
                Text = H("#E8F4FC"), TextMuted = H("#91A9BF"), TextFaint = H("#4D6178"),
                Accent = H("#22D3EE"), Accent2 = H("#3B82F6"), AccentHover = H("#5CE0F3"), AccentSoft = H("#0E2C38"), AccentText = H("#03131A"),
                Header = H("#05070B"),
            },
            new Palette
            {
                Id = "synthwave", Name = "Synthwave",
                Back = H("#0B0712"), Surface = H("#130D1D"), Surface2 = H("#1C1429"), SurfaceHover = H("#271C38"), Border = H("#2E2042"),
                Text = H("#F6EEFF"), TextMuted = H("#B19CCB"), TextFaint = H("#63537A"),
                Accent = H("#FF2E97"), Accent2 = H("#7B2FFF"), AccentHover = H("#FF5CAE"), AccentSoft = H("#3A1230"),
                Pending = H("#22D3EE"),
                Header = H("#07040C"),
            },
            new Palette
            {
                Id = "sobrio", Name = "Sobrio", Calm = true,
                Back = H("#111214"), Surface = H("#18191C"), Surface2 = H("#202226"), SurfaceHover = H("#2A2C31"), Border = H("#2C2F35"),
                Text = H("#E6E7EA"), TextMuted = H("#9A9DA5"), TextFaint = H("#5A5D64"),
                Accent = H("#C9CDD4"), Accent2 = H("#8E949E"), AccentHover = H("#E1E4E8"), AccentSoft = H("#2A2D33"), AccentText = H("#111214"),
                Pending = H("#E0A84A"), Ok = H("#7BC59A"), Error = H("#E07A7A"),
                Header = H("#0D0E10"), BodyTop = H("#1E1F23"), BodyBottom = H("#0B0B0D"), KeyTop = H("#2A2B31"), KeySide = H("#101114"),
            },
        };

        public static Palette Find(string id) => All.FirstOrDefault(p => p.Id == id) ?? All[0];
    }

    /// <summary>Acceso al tema actual. Todo el programa pide los colores aquí.</summary>
    internal static class Theme
    {
        public static Palette P = Palette.All[0];

        public static Color Back => P.Back;
        public static Color Surface => P.Surface;
        public static Color Surface2 => P.Surface2;
        public static Color SurfaceHover => P.SurfaceHover;
        public static Color Border => P.Border;
        public static Color Accent => P.Accent;
        public static Color Accent2 => P.Accent2;
        public static Color AccentHover => P.AccentHover;
        public static Color AccentSoft => P.AccentSoft;
        public static Color AccentText => P.AccentText;
        public static Color Text => P.Text;
        public static Color TextMuted => P.TextMuted;
        public static Color TextFaint => P.TextFaint;
        public static Color Pending => P.Pending;
        public static Color Ok => P.Ok;
        public static Color Error => P.Error;
        public static Color Header => P.Header;

        public static Color Blend(Color a, Color b, float t)
        {
            t = Math.Max(0, Math.Min(1, t));
            return Color.FromArgb(
                (int)(a.A + (b.A - a.A) * t),
                (int)(a.R + (b.R - a.R) * t),
                (int)(a.G + (b.G - a.G) * t),
                (int)(a.B + (b.B - a.B) * t));
        }

        public static Color Hsv(double h, double s = 1, double v = 1)
        {
            h = (h % 1 + 1) % 1 * 6;
            int i = (int)Math.Floor(h);
            double f = h - i, p = v * (1 - s), q = v * (1 - s * f), t = v * (1 - s * (1 - f));
            double r, g, b;
            switch (i % 6)
            {
                case 0: r = v; g = t; b = p; break;
                case 1: r = q; g = v; b = p; break;
                case 2: r = p; g = v; b = t; break;
                case 3: r = p; g = q; b = v; break;
                case 4: r = t; g = p; b = v; break;
                default: r = v; g = p; b = q; break;
            }
            return Color.FromArgb((int)(r * 255), (int)(g * 255), (int)(b * 255));
        }

        /// <summary>
        /// Color de luz para una posición (x, y entre 0 y 1). En el tema RGB es un arcoíris que se mueve;
        /// en los demás, un degradado entre los dos colores del tema que "respira" un poco.
        /// </summary>
        public static Color Light(float x, float y)
        {
            if (P.Calm) return Blend(P.Accent2, P.Accent, Math.Max(0, Math.Min(1, 1 - (x + y) / 2)) * 0.6f);
            double t = Animator.Seconds;
            if (P.Rainbow) return Hsv(t * 0.12 + x * 0.35 + y * 0.25, 0.85, 1);
            float k = (float)(0.5 + 0.5 * Math.Sin(t * 0.9 + (x + y) * 2.2));
            return Blend(P.Accent, P.Accent2, k * 0.85f);
        }

        /// <summary>Pincel con el degradado de la luz a lo ancho de un rectángulo.</summary>
        public static LinearGradientBrush LightBrush(RectangleF r, float y = 0.5f)
        {
            var br = new LinearGradientBrush(new RectangleF(r.X - 1, r.Y - 1, r.Width + 2, r.Height + 2), Color.Black, Color.Black, 0f);
            var blend = new ColorBlend(7);
            for (int i = 0; i < 7; i++)
            {
                blend.Positions[i] = i / 6f;
                blend.Colors[i] = Light(i / 6f, y);
            }
            br.InterpolationColors = blend;
            return br;
        }

        public static GraphicsPath Rounded(RectangleF r, float radius)
        {
            float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
            var p = new GraphicsPath();
            if (d <= 0) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        // ---- Tipografía: Bahnschrift (incluida en Windows 10/11) para títulos; si no está, Segoe UI ----
        private static readonly bool HasBahnschrift = new InstalledFontCollection().Families.Any(f => f.Name == "Bahnschrift");

        public static Font Head(float size, bool bold = true)
        {
            if (HasBahnschrift) return new Font(bold ? "Bahnschrift SemiBold" : "Bahnschrift", size);
            return new Font(bold ? "Segoe UI Semibold" : "Segoe UI", size);
        }
    }

    /// <summary>Reloj común para las animaciones de luz (unas 20 imágenes por segundo; se para con la ventana minimizada).</summary>
    internal static class Animator
    {
        private static readonly System.Diagnostics.Stopwatch Clock = System.Diagnostics.Stopwatch.StartNew();
        private static readonly Timer Timer = new Timer { Interval = 50 };
        private static event EventHandler Frame;
        public static bool Paused;

        public static double Seconds => Clock.Elapsed.TotalSeconds;

        static Animator()
        {
            Timer.Tick += (s, e) => { if (!Paused) Frame?.Invoke(null, EventArgs.Empty); };
            Timer.Start();
        }

        public static void Subscribe(Control c)
        {
            EventHandler h = (s, e) => { if (c.Visible && !c.IsDisposed) c.Invalidate(); };
            Frame += h;
            c.Disposed += (s, e) => Frame -= h;
        }
    }
}
