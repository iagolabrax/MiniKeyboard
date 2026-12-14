using System;
using System.Collections.Generic;

namespace MiniKeyboard
{
    /// <summary>
    /// Traduce una asignación a los paquetes que entiende el teclado.
    ///
    /// Se reproducen byte a byte los paquetes del programa original del fabricante
    /// (FormMain.Download_Click), con estas correcciones:
    ///  - el recuento de pulsaciones del protocolo FE comprobaba dos veces el mismo byte
    ///    (Send_Buff[36] en lugar de [37]) y podía perder la última pulsación;
    ///  - el protocolo antiguo solo admite 5 pulsaciones y el original enviaba basura si había más;
    ///  - el retardo de una tecla se quedaba "pegado" y se colaba en las teclas siguientes;
    ///  - en el protocolo FE se cierra la escritura con AA AA / FD FE FF / AA AA para que se guarde
    ///    en la memoria del teclado (secuencia que usa la herramienta libre ch57x-keyboard-tool).
    /// </summary>
    public static class Protocol
    {
        public static List<byte[]> EncodeBinding(DeviceModel model, byte reportId, int layer, int slot, Binding b)
        {
            if (model == null) throw new InvalidOperationException("No hay teclado conectado.");
            byte keyId = Slots.DeviceKeyId(slot, model);
            byte layerByte = (byte)(layer + 1); // capas 1..3
            byte[] d = FillData(model, reportId, b);

            if (b.Kind == BindingKind.Keys && b.Strokes.Count > model.MaxKeystrokes)
                throw new InvalidOperationException(string.Format(
                    "{0}: tiene {1} pulsaciones y este teclado admite como máximo {2}.",
                    Slots.Name(slot), b.Strokes.Count, model.MaxKeystrokes));

            var packets = new List<byte[]>();
            if (model.Protocol == 1)
            {
                packets.Add(PackFe(keyId, layerByte, d, 0));
                if (b.Kind == BindingKind.Keys && b.DelayMs > 0)
                {
                    // Mensaje aparte de tipo 5 con la pausa en milisegundos (igual que la pestaña "Delay" del original).
                    var delay = new byte[65];
                    delay[1] = 5;
                    packets.Add(PackFe(keyId, layerByte, delay, Math.Min(b.DelayMs, 6000)));
                }
                packets.Add(new byte[] { 0xAA, 0xAA });
                packets.Add(new byte[] { 0xFD, 0xFE, 0xFF });
                packets.Add(new byte[] { 0xAA, 0xAA });
                return packets;
            }

            // ---- Protocolo antiguo (1189:8890) ----
            byte type = d[1];
            byte b1;
            if (reportId == 0)
            {
                b1 = (byte)(type & 0x0F);
            }
            else
            {
                packets.Add(new byte[] { 0xA1, layerByte }); // selecciona la capa
                b1 = (byte)((layerByte << 4) | type);
            }

            if (type == 0 || type == 1)
            {
                int count = Math.Min((int)d[2], 5);
                for (int i = 0; i <= count; i++)
                {
                    byte mod, code;
                    if (i == 0) { mod = d[4]; code = 0; }
                    else { mod = d[2 * i + 2]; code = d[2 * i + 3]; }
                    packets.Add(new byte[] { keyId, b1, (byte)count, (byte)i, mod, code });
                }
            }
            else if (type == 2)
            {
                packets.Add(new byte[] { keyId, b1, d[5], d[6] });
            }
            else if (type == 3)
            {
                packets.Add(new byte[] { keyId, b1, d[5], d[6], d[7], d[8], d[9] });
            }
            packets.Add(new byte[] { 0xAA, 0xAA }); // grabar en memoria
            return packets;
        }

        /// <summary>
        /// Rellena el búfer de datos tal y como lo dejaba la interfaz del original al pulsar sus botones
        /// (Data_Send_Buff): [1]=tipo, [2]=nº de pulsaciones, [4+2i]=modificadores, [5+2i]=tecla.
        /// </summary>
        private static byte[] FillData(DeviceModel model, byte reportId, Binding b)
        {
            var d = new byte[65];
            switch (b.Kind)
            {
                case BindingKind.Keys:
                    d[1] = 1;
                    if (b.Strokes.Count == 1 && b.Strokes[0].Code == 0)
                    {
                        // Solo modificadores (p. ej. "Ctrl" suelto): así lo codificaba el original.
                        d[4] = b.Strokes[0].Modifiers;
                        d[2] = 0;
                    }
                    else
                    {
                        int n = Math.Min(b.Strokes.Count, 18);
                        for (int i = 0; i < n; i++)
                        {
                            d[4 + 2 * i] = b.Strokes[i].Modifiers;
                            d[5 + 2 * i] = b.Strokes[i].Code;
                        }
                        d[2] = (byte)n;
                    }
                    break;

                case BindingKind.Action:
                    // El programa reacciona a esta tecla (F13–F24); el teclado solo la envía.
                    d[1] = 1;
                    d[4] = b.HotMod;
                    d[5] = b.HotCode;
                    d[2] = 1;
                    break;

                case BindingKind.Media:
                    d[1] = 2;
                    int p = model.NewMulMouse ? 4 : 5;
                    SetMedia(d, p, reportId, b.Media);
                    break;

                case BindingKind.Mouse:
                    d[1] = 3;
                    d[5] = b.MouseButtons;
                    d[8] = unchecked((byte)b.MouseWheel);
                    if (model.NewMulMouse) d[4] = b.MouseModifier; else d[9] = b.MouseModifier;
                    break;

                default:
                    d[1] = 0; // "NULL": deja la tecla sin función
                    break;
            }
            return d;
        }

        private static void SetMedia(byte[] d, int p, byte reportId, MediaKey m)
        {
            if (reportId == 0)
            {
                switch (m)
                {
                    case MediaKey.PlayPause: d[p] = 64; break;
                    case MediaKey.Previous: d[p] = 128; break;
                    case MediaKey.Next: d[p + 1] = 1; break;
                    case MediaKey.Mute: d[p] = 4; break;
                    case MediaKey.VolumeUp: d[p] = 2; break;
                    case MediaKey.VolumeDown: d[p] = 1; break;
                }
            }
            else if (reportId == 2)
            {
                switch (m)
                {
                    case MediaKey.PlayPause: d[p + 1] = 4; break;
                    case MediaKey.Previous: d[p + 1] = 11; break;
                    case MediaKey.Next: d[p + 1] = 10; break;
                    case MediaKey.Mute: d[p + 1] = 1; break;
                    case MediaKey.VolumeUp: d[p] = 64; break;
                    case MediaKey.VolumeDown: d[p] = 128; break;
                }
            }
            else
            {
                // Códigos estándar de "consumer control" de USB
                switch (m)
                {
                    case MediaKey.PlayPause: d[p] = 0xCD; break;
                    case MediaKey.Previous: d[p] = 0xB6; break;
                    case MediaKey.Next: d[p] = 0xB5; break;
                    case MediaKey.Mute: d[p] = 0xE2; break;
                    case MediaKey.VolumeUp: d[p] = 0xE9; break;
                    case MediaKey.VolumeDown: d[p] = 0xEA; break;
                }
            }
        }

        /// <summary>Paquete del protocolo FE: [FE, tecla, capa, tipo, retardo(2), 0,0,0, nº, pares de datos...].</summary>
        private static byte[] PackFe(byte keyId, byte layer, byte[] d, int delayMs)
        {
            var s = new byte[46];
            s[0] = 0xFE;
            s[1] = keyId;
            s[2] = layer;
            s[3] = d[1];
            s[4] = (byte)(delayMs & 0xFF);
            s[5] = (byte)(delayMs >> 8);
            for (int i = 10; i <= 45; i++) s[i] = d[i - 6];

            // Nº de grupos = el último par con datos (el par 1 solo cuenta si tiene tecla).
            int count = s[11] != 0 ? 1 : 0;
            for (int k = 2; k <= 18; k++)
                if (s[8 + 2 * k] != 0 || s[9 + 2 * k] != 0) count = k;
            s[9] = (byte)count;
            return s;
        }

        // ---- Luces ----

        public static List<byte[]> EncodeLed(DeviceModel model, byte reportId, int layer, int mode, int color)
        {
            byte layerByte = (byte)(layer + 1);
            var packets = new List<byte[]>();
            if (model.Protocol == 1)
            {
                var d = new byte[65];
                d[1] = 8;
                d[4] = layerByte;
                d[5] = (byte)(((color & 0x0F) << 4) | (mode & 0x0F));
                packets.Add(PackFe(0xB0, layerByte, d, 0));
                packets.Add(new byte[] { 0xFD, 0xFE, 0xFF });
                return packets;
            }

            byte b1;
            if (reportId == 0) b1 = 8;
            else
            {
                packets.Add(new byte[] { 0xA1, layerByte });
                b1 = (byte)((layerByte << 4) | 8);
            }
            packets.Add(new byte[] { 0xB0, b1, (byte)mode });
            packets.Add(new byte[] { 0xAA, 0xA1 }); // grabar luces
            return packets;
        }

        public static string ToHex(IEnumerable<byte[]> packets)
        {
            var sb = new System.Text.StringBuilder();
            foreach (var p in packets)
            {
                int len = p.Length;
                while (len > 1 && p[len - 1] == 0) len--;
                for (int i = 0; i < len; i++) sb.Append(p[i].ToString("X2")).Append(' ');
                sb.AppendLine();
            }
            return sb.ToString();
        }
    }
}
