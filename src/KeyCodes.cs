using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;

namespace MiniKeyboard
{
    public sealed class KeyInfo
    {
        public byte Code;
        public string Label;   // texto del botón
        public string Name;    // texto para describir la macro
        public string Group;
        public KeyInfo(byte code, string label, string group, string name = null)
        {
            Code = code; Label = label; Group = group; Name = name ?? label;
        }
    }

    /// <summary>Códigos de tecla USB (HID) con nombres en español. Los símbolos siguen la distribución de teclado española.</summary>
    public static class KeyCodes
    {
        public const byte LCtrl = 0x01, LShift = 0x02, LAlt = 0x04, LWin = 0x08;
        public const byte RCtrl = 0x10, RShift = 0x20, RAlt = 0x40, RWin = 0x80;

        public static readonly List<KeyInfo> All = Build();
        private static readonly Dictionary<byte, KeyInfo> ByCode = All.GroupBy(k => k.Code).ToDictionary(g => g.Key, g => g.First());

        private static List<KeyInfo> Build()
        {
            var l = new List<KeyInfo>();
            for (int i = 0; i < 26; i++) l.Add(new KeyInfo((byte)(4 + i), ((char)('A' + i)).ToString(), "Letras"));
            l.Add(new KeyInfo(51, "Ñ", "Letras"));
            string[] digits = { "1", "2", "3", "4", "5", "6", "7", "8", "9", "0" };
            for (int i = 0; i < 10; i++) l.Add(new KeyInfo((byte)(30 + i), digits[i], "Números"));
            for (int i = 0; i < 12; i++) l.Add(new KeyInfo((byte)(58 + i), "F" + (i + 1), "Funciones"));
            for (int i = 0; i < 12; i++) l.Add(new KeyInfo((byte)(104 + i), "F" + (i + 13), "Funciones"));

            string g = "Edición";
            l.Add(new KeyInfo(40, "Intro", g));
            l.Add(new KeyInfo(41, "Esc", g));
            l.Add(new KeyInfo(42, "Retroceso", g, "Retroceso"));
            l.Add(new KeyInfo(43, "Tab", g));
            l.Add(new KeyInfo(44, "Espacio", g));
            l.Add(new KeyInfo(76, "Supr", g));
            l.Add(new KeyInfo(73, "Insert", g));
            l.Add(new KeyInfo(57, "Bloq Mayús", g));

            g = "Navegación";
            l.Add(new KeyInfo(80, "←", g, "Flecha izquierda"));
            l.Add(new KeyInfo(82, "↑", g, "Flecha arriba"));
            l.Add(new KeyInfo(81, "↓", g, "Flecha abajo"));
            l.Add(new KeyInfo(79, "→", g, "Flecha derecha"));
            l.Add(new KeyInfo(74, "Inicio", g));
            l.Add(new KeyInfo(77, "Fin", g));
            l.Add(new KeyInfo(75, "Re Pág", g));
            l.Add(new KeyInfo(78, "Av Pág", g));

            g = "Símbolos (teclado español)";
            l.Add(new KeyInfo(53, "º", g));
            l.Add(new KeyInfo(45, "'", g));
            l.Add(new KeyInfo(46, "¡", g));
            l.Add(new KeyInfo(47, "`", g));
            l.Add(new KeyInfo(48, "+", g));
            l.Add(new KeyInfo(52, "´", g));
            l.Add(new KeyInfo(49, "ç", g));
            l.Add(new KeyInfo(100, "<", g));
            l.Add(new KeyInfo(54, ",", g));
            l.Add(new KeyInfo(55, ".", g));
            l.Add(new KeyInfo(56, "-", g));

            g = "Teclado numérico";
            l.Add(new KeyInfo(83, "Bloq Num", g));
            l.Add(new KeyInfo(84, "/", g, "Num /"));
            l.Add(new KeyInfo(85, "*", g, "Num *"));
            l.Add(new KeyInfo(86, "-", g, "Num -"));
            l.Add(new KeyInfo(87, "+", g, "Num +"));
            l.Add(new KeyInfo(88, "Intro", g, "Num Intro"));
            for (int i = 0; i < 9; i++) l.Add(new KeyInfo((byte)(89 + i), (i + 1).ToString(), g, "Num " + (i + 1)));
            l.Add(new KeyInfo(98, "0", g, "Num 0"));
            l.Add(new KeyInfo(99, ".", g, "Num ."));

            g = "Sistema";
            l.Add(new KeyInfo(70, "Impr Pant", g));
            l.Add(new KeyInfo(71, "Bloq Despl", g));
            l.Add(new KeyInfo(72, "Pausa", g));
            l.Add(new KeyInfo(101, "Menú", g, "Tecla menú"));
            return l;
        }

        public static string KeyName(byte code)
        {
            return ByCode.TryGetValue(code, out var k) ? k.Name : "Código " + code;
        }

        public static string ModifierNames(byte m)
        {
            var parts = new List<string>();
            if ((m & LCtrl) != 0) parts.Add("Ctrl");
            if ((m & RCtrl) != 0) parts.Add("Ctrl dcha");
            if ((m & LShift) != 0) parts.Add("Shift");
            if ((m & RShift) != 0) parts.Add("Shift dcha");
            if ((m & LAlt) != 0) parts.Add("Alt");
            if ((m & RAlt) != 0) parts.Add("AltGr");
            if ((m & LWin) != 0) parts.Add("Win");
            if ((m & RWin) != 0) parts.Add("Win dcha");
            return string.Join(" + ", parts.ToArray());
        }

        public static string Describe(KeyStroke k)
        {
            string mods = ModifierNames(k.Modifiers);
            if (k.Code == 0) return mods.Length > 0 ? mods : "(nada)";
            return mods.Length > 0 ? mods + " + " + KeyName(k.Code) : KeyName(k.Code);
        }

        // ---- Grabar desde el teclado del PC ----
        // Se usa el código de exploración (scan code), que no depende de la distribución de teclado:
        // así la tecla que pulsas es exactamente la que se graba.
        private static readonly Dictionary<int, byte> Scan = new Dictionary<int, byte>
        {
            {0x01,41},{0x02,30},{0x03,31},{0x04,32},{0x05,33},{0x06,34},{0x07,35},{0x08,36},{0x09,37},{0x0A,38},{0x0B,39},
            {0x0C,45},{0x0D,46},{0x0E,42},{0x0F,43},{0x10,20},{0x11,26},{0x12,8},{0x13,21},{0x14,23},{0x15,28},{0x16,24},
            {0x17,12},{0x18,18},{0x19,19},{0x1A,47},{0x1B,48},{0x1C,40},{0x1E,4},{0x1F,22},{0x20,7},{0x21,9},{0x22,10},
            {0x23,11},{0x24,13},{0x25,14},{0x26,15},{0x27,51},{0x28,52},{0x29,53},{0x2B,49},{0x2C,29},{0x2D,27},{0x2E,6},
            {0x2F,25},{0x30,5},{0x31,17},{0x32,16},{0x33,54},{0x34,55},{0x35,56},{0x37,85},{0x39,44},{0x3A,57},
            {0x3B,58},{0x3C,59},{0x3D,60},{0x3E,61},{0x3F,62},{0x40,63},{0x41,64},{0x42,65},{0x43,66},{0x44,67},
            {0x46,71},{0x47,95},{0x48,96},{0x49,97},{0x4A,86},{0x4B,92},{0x4C,93},{0x4D,94},{0x4E,87},{0x4F,89},
            {0x50,90},{0x51,91},{0x52,98},{0x53,99},{0x56,100},{0x57,68},{0x58,69},
            {0x64,104},{0x65,105},{0x66,106},{0x67,107},{0x68,108},{0x69,109},{0x6A,110},{0x6B,111},{0x6C,112},{0x6D,113},{0x6E,114},{0x76,115},
            // Teclas extendidas (prefijo E0): se guardan como 0x100 + código
            {0x11C,88},{0x135,84},{0x137,70},{0x147,74},{0x148,82},{0x149,75},{0x14B,80},{0x14D,79},{0x14F,77},
            {0x150,81},{0x151,78},{0x152,73},{0x153,76},{0x15D,101},
        };

        /// <summary>Convierte una pulsación de Windows en código USB. Devuelve 0 si es un modificador suelto o no se conoce.</summary>
        public static byte FromWindowsKey(Keys vk, int scanCode, bool extended)
        {
            switch (vk)
            {
                case Keys.ControlKey: case Keys.LControlKey: case Keys.RControlKey:
                case Keys.ShiftKey: case Keys.LShiftKey: case Keys.RShiftKey:
                case Keys.Menu: case Keys.LMenu: case Keys.RMenu:
                case Keys.LWin: case Keys.RWin:
                    return 0;
                case Keys.Pause: return 72;
                case Keys.NumLock: return 83;
                case Keys.PrintScreen: return 70;
            }
            if (Scan.TryGetValue((extended ? 0x100 : 0) + scanCode, out byte c)) return c;

            // Respaldo por código virtual
            if (vk >= Keys.A && vk <= Keys.Z) return (byte)(4 + (vk - Keys.A));
            if (vk >= Keys.D1 && vk <= Keys.D9) return (byte)(30 + (vk - Keys.D1));
            if (vk == Keys.D0) return 39;
            if (vk >= Keys.F1 && vk <= Keys.F12) return (byte)(58 + (vk - Keys.F1));
            if (vk >= Keys.F13 && vk <= Keys.F24) return (byte)(104 + (vk - Keys.F13));
            switch (vk)
            {
                case Keys.Enter: return 40;
                case Keys.Escape: return 41;
                case Keys.Back: return 42;
                case Keys.Tab: return 43;
                case Keys.Space: return 44;
                case Keys.Left: return 80;
                case Keys.Right: return 79;
                case Keys.Up: return 82;
                case Keys.Down: return 81;
                case Keys.Home: return 74;
                case Keys.End: return 77;
                case Keys.PageUp: return 75;
                case Keys.PageDown: return 78;
                case Keys.Insert: return 73;
                case Keys.Delete: return 76;
            }
            return 0;
        }
    }
}
