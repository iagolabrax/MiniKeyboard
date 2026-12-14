using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace MiniKeyboard
{
    public enum BindingKind { None, Keys, Media, Mouse, Action }

    /// <summary>Acciones que hace el programa (no el teclado) al recibir F13–F24.</summary>
    public enum ActionType { Program, Folder, Web, AppVolumeUp, AppVolumeDown, AppMute, Desktop }

    public enum MediaKey { PlayPause, Previous, Next, Mute, VolumeUp, VolumeDown }

    /// <summary>Una pulsación: modificadores (Ctrl, Shift…) más una tecla. Code 0 = solo modificadores.</summary>
    public struct KeyStroke
    {
        public byte Modifiers;
        public byte Code;
        public KeyStroke(byte modifiers, byte code) { Modifiers = modifiers; Code = code; }
        public override string ToString() => KeyCodes.Describe(this);
    }

    /// <summary>Lo que hace una tecla (o un giro/pulsación de rueda) en una capa.</summary>
    public sealed class Binding
    {
        public BindingKind Kind;
        public List<KeyStroke> Strokes = new List<KeyStroke>();
        public int DelayMs;              // solo protocolo FE: pausa entre pulsaciones
        public MediaKey Media;
        public byte MouseButtons;        // 1 izq., 2 der., 4 central
        public sbyte MouseWheel;         // 1 arriba, -1 abajo
        public byte MouseModifier;       // 1 Ctrl, 2 Shift, 4 Alt (con la rueda)
        public ActionType Action;        // acción del programa
        public string Target = "";       // ruta, web o nombre de la aplicación
        public byte HotMod, HotCode;     // tecla que envía el teclado para la acción (F13–F24, con o sin Shift)

        public static Binding Empty() => new Binding { Kind = BindingKind.None };

        public Binding Clone()
        {
            var b = (Binding)MemberwiseClone();
            b.Strokes = new List<KeyStroke>(Strokes);
            return b;
        }

        public string Describe()
        {
            switch (Kind)
            {
                case BindingKind.Keys:
                    if (Strokes.Count == 0) return "";
                    string s = string.Join(", ", Strokes.Select(KeyCodes.Describe).ToArray());
                    if (DelayMs > 0) s += string.Format("  (pausa {0} ms)", DelayMs);
                    return s;
                case BindingKind.Media:
                    return MediaName(Media);
                case BindingKind.Mouse:
                    return MouseName(MouseButtons, MouseWheel, MouseModifier);
                case BindingKind.Action:
                    return ActionName(Action, Target);
                default:
                    return "";
            }
        }

        /// <summary>Lo que el teclado envía al PC para esta asignación (solo teclas y acciones).</summary>
        public List<KeyStroke> SentStrokes()
        {
            if (Kind == BindingKind.Keys) return Strokes;
            if (Kind == BindingKind.Action) return new List<KeyStroke> { new KeyStroke(HotMod, HotCode) };
            return new List<KeyStroke>();
        }

        public static string ActionName(ActionType a, string target)
        {
            if (a == ActionType.Desktop) return "Ir al escritorio";
            string t = ShortTarget(a, target);
            switch (a)
            {
                case ActionType.Program: return "Abrir " + t;
                case ActionType.Folder: return "Carpeta " + t;
                case ActionType.Web: return "Web " + t;
                case ActionType.AppVolumeUp: return "Subir vol. " + t;
                case ActionType.AppVolumeDown: return "Bajar vol. " + t;
                case ActionType.AppMute: return "Silenciar " + t;
            }
            return t;
        }

        public static string ShortTarget(ActionType a, string target)
        {
            target = (target ?? "").Trim();
            try
            {
                switch (a)
                {
                    case ActionType.Program:
                        return Path.GetFileNameWithoutExtension(target);
                    case ActionType.Folder:
                        string trimmed = target.TrimEnd('\\', '/');
                        string name = Path.GetFileName(trimmed);
                        return name.Length > 0 ? name : trimmed;
                    case ActionType.Web:
                        string u = target.Contains("://") ? target : "https://" + target;
                        return new Uri(u).Host.Replace("www.", "");
                    default:
                        return target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? target.Substring(0, target.Length - 4) : target;
                }
            }
            catch { return target; }
        }

        public static string MediaName(MediaKey m)
        {
            switch (m)
            {
                case MediaKey.PlayPause: return "Reproducir/Pausa";
                case MediaKey.Previous: return "Pista anterior";
                case MediaKey.Next: return "Pista siguiente";
                case MediaKey.Mute: return "Silenciar";
                case MediaKey.VolumeUp: return "Subir volumen";
                case MediaKey.VolumeDown: return "Bajar volumen";
            }
            return m.ToString();
        }

        public static string MouseName(byte buttons, sbyte wheel, byte mod)
        {
            string prefix = mod == 1 ? "Ctrl + " : mod == 2 ? "Shift + " : mod == 4 ? "Alt + " : "";
            if (wheel > 0) return prefix + "Rueda arriba";
            if (wheel < 0) return prefix + "Rueda abajo";
            switch (buttons)
            {
                case 1: return prefix + "Clic izquierdo";
                case 2: return prefix + "Clic derecho";
                case 4: return prefix + "Clic central";
            }
            return prefix + "Ratón";
        }

        // ---- Guardado en texto ----
        public string Serialize()
        {
            switch (Kind)
            {
                case BindingKind.Keys:
                    return "KEYS " + DelayMs.ToString(CultureInfo.InvariantCulture) + " " +
                           string.Join(" ", Strokes.Select(k => k.Modifiers.ToString("X2") + ":" + k.Code.ToString("X2")).ToArray());
                case BindingKind.Media:
                    return "MEDIA " + Media;
                case BindingKind.Mouse:
                    return string.Format(CultureInfo.InvariantCulture, "MOUSE {0} {1} {2}", MouseButtons, MouseWheel, MouseModifier);
                case BindingKind.Action:
                    return string.Format(CultureInfo.InvariantCulture, "ACTION {0} {1:X2} {2:X2} {3}", Action, HotMod, HotCode,
                        Convert.ToBase64String(Encoding.UTF8.GetBytes(Target ?? "")));
                default:
                    return "NONE";
            }
        }

        public static Binding Parse(string[] t, int start)
        {
            var b = Empty();
            if (start >= t.Length) return b;
            switch (t[start])
            {
                case "KEYS":
                    b.Kind = BindingKind.Keys;
                    b.DelayMs = int.Parse(t[start + 1], CultureInfo.InvariantCulture);
                    for (int i = start + 2; i < t.Length; i++)
                    {
                        var p = t[i].Split(':');
                        b.Strokes.Add(new KeyStroke(byte.Parse(p[0], NumberStyles.HexNumber), byte.Parse(p[1], NumberStyles.HexNumber)));
                    }
                    if (b.Strokes.Count == 0) b.Kind = BindingKind.None;
                    break;
                case "MEDIA":
                    b.Kind = BindingKind.Media;
                    b.Media = (MediaKey)Enum.Parse(typeof(MediaKey), t[start + 1]);
                    break;
                case "MOUSE":
                    b.Kind = BindingKind.Mouse;
                    b.MouseButtons = byte.Parse(t[start + 1], CultureInfo.InvariantCulture);
                    b.MouseWheel = sbyte.Parse(t[start + 2], CultureInfo.InvariantCulture);
                    b.MouseModifier = byte.Parse(t[start + 3], CultureInfo.InvariantCulture);
                    break;
                case "ACTION":
                    b.Kind = BindingKind.Action;
                    b.Action = (ActionType)Enum.Parse(typeof(ActionType), t[start + 1]);
                    b.HotMod = byte.Parse(t[start + 2], NumberStyles.HexNumber);
                    b.HotCode = byte.Parse(t[start + 3], NumberStyles.HexNumber);
                    b.Target = t.Length > start + 4 ? Encoding.UTF8.GetString(Convert.FromBase64String(t[start + 4])) : "";
                    break;
            }
            return b;
        }
    }

    /// <summary>
    /// Las posiciones configurables: 15 teclas (las 13-15 solo existen en algunos modelos)
    /// y 3 ruedas con 3 acciones cada una (girar izquierda, pulsar, girar derecha).
    /// </summary>
    public static class Slots
    {
        public const int KeyCount = 15;
        public const int KnobCount = 3;
        public const int Count = KeyCount + KnobCount * 3;

        public static bool IsKnob(int slot) => slot >= KeyCount;
        public static int KnobIndex(int slot) => (slot - KeyCount) / 3;
        public static int KnobAction(int slot) => (slot - KeyCount) % 3; // 0 izq., 1 pulsar, 2 der.
        public static int Knob(int knob, int action) => KeyCount + knob * 3 + action;

        public static string Name(int slot)
        {
            if (!IsKnob(slot)) return "Tecla " + (slot + 1);
            string[] a = { "girar a la izquierda", "pulsar", "girar a la derecha" };
            return string.Format("Rueda {0}: {1}", KnobIndex(slot) + 1, a[KnobAction(slot)]);
        }

        /// <summary>Código de tecla que espera el teclado (igual que el programa original).</summary>
        public static byte DeviceKeyId(int slot, DeviceModel model)
        {
            bool newMul = model != null && model.NewMulMouse;
            if (!IsKnob(slot)) return (byte)(slot + 1);
            int baseId = newMul ? 16 : 13;
            return (byte)(baseId + KnobIndex(slot) * 3 + KnobAction(slot));
        }
    }

    /// <summary>
    /// Dónde se guardan los datos. Versión instalada: %APPDATA%\MiniKeyboard.
    /// Versión portable (hay un archivo «portable.txt» junto al .exe): carpeta «Datos» junto al .exe.
    /// </summary>
    public static class AppPaths
    {
        public static string ExeDir => Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().Location);

        public static bool Portable
        {
            get { try { return File.Exists(Path.Combine(ExeDir, "portable.txt")); } catch { return false; } }
        }

        public static string DataDir => Portable
            ? Path.Combine(ExeDir, "Datos")
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MiniKeyboard");
    }

    /// <summary>Un perfil: lo que hace cada tecla y rueda. Se guarda en el PC; el teclado tiene cargado uno.</summary>
    public sealed class KeyProfile
    {
        public string Name;
        public Binding[] Bindings = new Binding[Slots.Count];
        /// <summary>Cambiado desde la última vez que se envió al teclado.</summary>
        public bool[] Pending = new bool[Slots.Count];

        public KeyProfile(string name)
        {
            Name = name;
            for (int s = 0; s < Slots.Count; s++) Bindings[s] = Binding.Empty();
        }

        /// <summary>
        /// Elige la tecla que enviará el teclado para una acción: F13–F24 y luego Shift + F13–F24.
        /// No repite ninguna que ya use otra posición del perfil. Devuelve false si no quedan.
        /// </summary>
        public bool PickHotkey(int slot, out byte mod, out byte code)
        {
            var used = new HashSet<int>();
            for (int s = 0; s < Slots.Count; s++)
            {
                if (s == slot) continue;
                foreach (var k in Bindings[s].SentStrokes()) used.Add(k.Modifiers << 8 | k.Code);
            }
            var cur = Bindings[slot];
            if (cur.Kind == BindingKind.Action && cur.HotCode != 0 && !used.Contains(cur.HotMod << 8 | cur.HotCode))
            {
                mod = cur.HotMod; code = cur.HotCode; return true;
            }
            foreach (byte m in new byte[] { 0, KeyCodes.LShift })
                for (byte c = 104; c <= 115; c++)
                    if (!used.Contains(m << 8 | c)) { mod = m; code = c; return true; }
            mod = 0; code = 0;
            return false;
        }

        public KeyProfile Clone(string name)
        {
            var p = new KeyProfile(name);
            for (int s = 0; s < Slots.Count; s++) { p.Bindings[s] = Bindings[s].Clone(); p.Pending[s] = true; }
            return p;
        }
    }

    /// <summary>
    /// Todo lo que se guarda en el PC: los perfiles, cuál se está editando, cuál está cargado en el teclado
    /// y las preferencias de la ventana.
    /// </summary>
    public sealed class ProfileStore
    {
        public const string DefaultName = "Predeterminado";

        public List<KeyProfile> Profiles = new List<KeyProfile>();
        public int Selected;
        /// <summary>Perfil que está ahora mismo en el teclado (-1 = desconocido).</summary>
        public int OnKeyboard;
        public ushort LastProductId;
        public int LedMode = 1;
        public int LedColor = 1;
        public int View;   // 0 = ruedas a la derecha, 1 = recto (ruedas arriba)
        public string Theme = "rgb";
        /// <summary>Al cerrar la ventana, seguir junto al reloj si hay acciones.</summary>
        public bool Background = true;
        /// <summary>Ya se ha avisado de que el programa sigue junto al reloj.</summary>
        public bool TrayHintShown;

        public ProfileStore()
        {
            Profiles.Add(new KeyProfile(DefaultName));
        }

        public KeyProfile Current => Profiles[Selected];
        public bool CurrentIsOnKeyboard => Selected == OnKeyboard;

        public bool NameExists(string name, KeyProfile except = null) =>
            Profiles.Any(p => p != except && string.Equals(p.Name.Trim(), name.Trim(), StringComparison.CurrentCultureIgnoreCase));

        public void Remove(int index)
        {
            if (Profiles.Count <= 1) return;
            Profiles.RemoveAt(index);
            if (OnKeyboard == index) OnKeyboard = -1;
            else if (OnKeyboard > index) OnKeyboard--;
            if (Selected >= index && Selected > 0) Selected--;
        }

        public static string DefaultPath => Path.Combine(AppPaths.DataDir, "perfil.txt");

        public void Save(string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var sb = new StringBuilder();
            sb.AppendLine("MINIKEYBOARD 2");
            sb.AppendLine("MODEL " + LastProductId.ToString("X4"));
            sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "LED {0} {1}", LedMode, LedColor));
            sb.AppendLine("VIEW " + View.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("THEME " + Theme);
            sb.AppendLine("SELECTED " + Selected.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("ONKEYBOARD " + OnKeyboard.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("BACKGROUND " + (Background ? 1 : 0) + " " + (TrayHintShown ? 1 : 0));
            foreach (var p in Profiles)
            {
                sb.AppendLine("P " + p.Name.Replace("\r", " ").Replace("\n", " "));
                for (int s = 0; s < Slots.Count; s++)
                {
                    var b = p.Bindings[s];
                    if (b.Kind == BindingKind.None && !p.Pending[s]) continue;
                    sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "S {0} {1} {2}", s, p.Pending[s] ? 1 : 0, b.Serialize()));
                }
            }
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, sb.ToString(), Encoding.UTF8);
            if (File.Exists(path)) File.Delete(path);
            File.Move(tmp, path);
        }

        // ---- Exportar / importar (archivo .mkperfil) ----

        public const string ExportExtension = ".mkperfil";

        public static void Export(string path, IEnumerable<KeyProfile> profiles)
        {
            var sb = new StringBuilder();
            sb.AppendLine("MINIKEYBOARD-PERFILES 1");
            foreach (var p in profiles)
            {
                sb.AppendLine("P " + p.Name.Replace("\r", " ").Replace("\n", " "));
                for (int s = 0; s < Slots.Count; s++)
                    if (p.Bindings[s].Kind != BindingKind.None)
                        sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "S {0} 0 {1}", s, p.Bindings[s].Serialize()));
            }
            File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
        }

        /// <summary>Lee perfiles de un archivo exportado. Todos quedan marcados para enviar.</summary>
        public static List<KeyProfile> Import(string path)
        {
            var lines = File.ReadAllLines(path);
            if (lines.Length == 0 || !(lines[0].StartsWith("MINIKEYBOARD-PERFILES") || lines[0].StartsWith("MINIKEYBOARD ")))
                throw new InvalidDataException("El archivo no es un perfil de Mini Keyboard.");
            var list = new List<KeyProfile>();
            KeyProfile cur = null;
            foreach (var raw in lines)
            {
                try
                {
                    if (raw.StartsWith("P ", StringComparison.Ordinal)) { cur = new KeyProfile(raw.Substring(2).Trim()); list.Add(cur); continue; }
                    var t = raw.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                    if (cur == null || t.Length < 4 || t[0] != "S") continue;
                    int s = int.Parse(t[1]);
                    if (s < 0 || s >= Slots.Count) continue;
                    cur.Bindings[s] = Binding.Parse(t, 3);
                }
                catch { }
            }
            foreach (var p in list)
            {
                if (p.Name.Length == 0) p.Name = "Perfil importado";
                for (int s = 0; s < Slots.Count; s++) p.Pending[s] = true;
            }
            if (list.Count == 0) throw new InvalidDataException("El archivo no contiene perfiles.");
            return list;
        }

        public static ProfileStore Load(string path)
        {
            var st = new ProfileStore();
            if (!File.Exists(path)) return st;

            var loaded = new List<KeyProfile>();
            var oldLayers = new KeyProfile[3];   // formato antiguo (versión 1): capas
            KeyProfile cur = null;
            int selected = 0, onKeyboard = 0;

            foreach (var raw in File.ReadAllLines(path))
            {
                try
                {
                    if (raw.StartsWith("P ", StringComparison.Ordinal))
                    {
                        string name = raw.Substring(2).Trim();
                        cur = new KeyProfile(name.Length > 0 ? name : "Perfil " + (loaded.Count + 1));
                        loaded.Add(cur);
                        continue;
                    }
                    var t = raw.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                    if (t.Length == 0) continue;
                    switch (t[0])
                    {
                        case "MODEL": st.LastProductId = ushort.Parse(t[1], NumberStyles.HexNumber); break;
                        case "THEME": st.Theme = t[1]; break;
                        case "VIEW": st.View = int.Parse(t[1]) == 1 ? 1 : 0; break;
                        case "LED": st.LedMode = int.Parse(t[1]); st.LedColor = int.Parse(t[2]); break;
                        case "SELECTED": selected = int.Parse(t[1]); break;
                        case "ONKEYBOARD": onKeyboard = int.Parse(t[1]); break;
                        case "BACKGROUND": st.Background = t[1] == "1"; st.TrayHintShown = t.Length > 2 && t[2] == "1"; break;
                        case "S":
                            if (cur == null) break;
                            int s = int.Parse(t[1]);
                            if (s < 0 || s >= Slots.Count) break;
                            cur.Pending[s] = t[2] == "1";
                            cur.Bindings[s] = Binding.Parse(t, 3);
                            break;
                        case "B": // versión 1: B capa posición pendiente asignación
                            int l = int.Parse(t[1]), sl = int.Parse(t[2]);
                            if (l < 0 || l > 2 || sl < 0 || sl >= Slots.Count) break;
                            if (oldLayers[l] == null) oldLayers[l] = new KeyProfile(l == 0 ? DefaultName : "Capa " + (l + 1));
                            oldLayers[l].Pending[sl] = t[3] == "1";
                            oldLayers[l].Bindings[sl] = Binding.Parse(t, 4);
                            break;
                    }
                }
                catch
                {
                    // Línea dañada: se ignora y se sigue con el resto.
                }
            }

            if (loaded.Count == 0)
            {
                // Pasar las capas del formato antiguo a perfiles (la capa 1 es el perfil predeterminado).
                loaded.Add(oldLayers[0] ?? new KeyProfile(DefaultName));
                for (int l = 1; l < 3; l++)
                    if (oldLayers[l] != null && oldLayers[l].Bindings.Any(b => b.Kind != BindingKind.None))
                    {
                        var p = oldLayers[l];
                        for (int s = 0; s < Slots.Count; s++) p.Pending[s] = true;
                        loaded.Add(p);
                    }
            }
            st.Profiles = loaded;
            st.Selected = Math.Max(0, Math.Min(loaded.Count - 1, selected));
            st.OnKeyboard = onKeyboard >= loaded.Count ? -1 : onKeyboard;
            return st;
        }
    }
}
