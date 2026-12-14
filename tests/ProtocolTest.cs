using System;
using System.Collections.Generic;
using System.Linq;
using MiniKeyboard;

static class ProtocolTest
{
    static int fails = 0;
    static DeviceModel M(ushort pid) => DeviceModel.Known.First(m => m.ProductId == pid);
    static Binding Keys(params KeyStroke[] k) { var b = new Binding { Kind = BindingKind.Keys }; b.Strokes.AddRange(k); return b; }

    static void Check(string name, List<byte[]> got, params string[] expected)
    {
        var g = Protocol.ToHex(got).Trim().Split('\n').Select(x => x.Trim()).ToArray();
        bool ok = g.Length == expected.Length && g.Zip(expected, (a, b) => a == b).All(x => x);
        Console.WriteLine((ok ? "OK   " : "FAIL ") + name);
        if (!ok) { fails++; Console.WriteLine("  got:      " + string.Join(" | ", g)); Console.WriteLine("  expected: " + string.Join(" | ", expected)); }
    }

    static void Main()
    {
        var p0 = M(0x8890); var p1 = M(0x8830); var p8840 = M(0x8840);
        Check("8890 Ctrl+A tecla1 capa1", Protocol.EncodeBinding(p0, 3, 0, 0, Keys(new KeyStroke(1, 4))),
            "A1 01", "01 11 01 00 01", "01 11 01 01 01 04", "AA AA");
        Check("8890 rueda1 derecha capa2 subir volumen", Protocol.EncodeBinding(p0, 3, 1, Slots.Knob(0, 2), new Binding { Kind = BindingKind.Media, Media = MediaKey.VolumeUp }),
            "A1 02", "0F 22 E9", "AA AA");
        Check("8890 clic izquierdo tecla3", Protocol.EncodeBinding(p0, 3, 0, 2, new Binding { Kind = BindingKind.Mouse, MouseButtons = 1 }),
            "A1 01", "03 13 01", "AA AA");
        Check("8890 Ctrl+rueda abajo", Protocol.EncodeBinding(p0, 3, 0, 2, new Binding { Kind = BindingKind.Mouse, MouseWheel = -1, MouseModifier = 1 }),
            "A1 01", "03 13 00 00 00 FF 01", "AA AA");
        Check("8890 sin función", Protocol.EncodeBinding(p0, 3, 0, 5, Binding.Empty()),
            "A1 01", "06 10", "AA AA");
        Check("8890 reportId 0 (sin capas)", Protocol.EncodeBinding(p0, 0, 0, 0, Keys(new KeyStroke(0, 4))),
            "01 01 01", "01 01 01 01 00 04", "AA AA");
        Check("8890 rueda3 pulsar = id 20", Protocol.EncodeBinding(p0, 3, 0, Slots.Knob(2, 1), Keys(new KeyStroke(0, 4))),
            "A1 01", "14 11 01", "14 11 01 01 00 04", "AA AA");
        try { Protocol.EncodeBinding(p0, 3, 0, 0, Keys(Enumerable.Repeat(new KeyStroke(0, 4), 6).ToArray())); Console.WriteLine("FAIL 8890 6 pulsaciones debería rechazarse"); fails++; }
        catch (InvalidOperationException) { Console.WriteLine("OK   8890 rechaza 6 pulsaciones"); }

        Check("8830 Ctrl+C, Alt+Tab tecla5", Protocol.EncodeBinding(p1, 3, 0, 4, Keys(new KeyStroke(1, 6), new KeyStroke(4, 43))),
            "FE 05 01 01 00 00 00 00 00 02 01 06 04 2B", "AA AA", "FD FE FF", "AA AA");
        var withDelay = Keys(new KeyStroke(0, 4), new KeyStroke(0, 5)); withDelay.DelayMs = 300;
        Check("8830 con pausa 300ms", Protocol.EncodeBinding(p1, 3, 2, 0, withDelay),
            "FE 01 03 01 00 00 00 00 00 02 00 04 00 05", "FE 01 03 05 2C 01", "AA AA", "FD FE FF", "AA AA");
        Check("8830 solo Ctrl", Protocol.EncodeBinding(p1, 3, 0, 0, Keys(new KeyStroke(1, 0))),
            "FE 01 01 01 00 00 00 00 00 00 01", "AA AA", "FD FE FF", "AA AA");
        var many = Keys(Enumerable.Range(0, 14).Select(i => new KeyStroke(0, (byte)(4 + i))).ToArray());
        var pk = Protocol.EncodeBinding(p1, 3, 0, 0, many)[0];
        Console.WriteLine((pk[9] == 14 ? "OK   " : "FAIL ") + "8830 14 pulsaciones -> nº=" + pk[9] + " (el original daba 13)"); if (pk[9] != 14) fails++;
        Check("8830 rueda1 izq = id 13", Protocol.EncodeBinding(p1, 3, 0, Slots.Knob(0, 0), new Binding { Kind = BindingKind.Media, Media = MediaKey.Mute }),
            "FE 0D 01 02 00 00 00 00 00 01 00 E2", "AA AA", "FD FE FF", "AA AA");
        Check("8840 subir volumen rueda1 izq = id 16", Protocol.EncodeBinding(p8840, 3, 0, Slots.Knob(0, 0), new Binding { Kind = BindingKind.Media, Media = MediaKey.VolumeUp }),
            "FE 10 01 02 00 00 00 00 00 00 E9", "AA AA", "FD FE FF", "AA AA");

        Check("8890 luces modo 1", Protocol.EncodeLed(p0, 3, 0, 1, 1), "A1 01", "B0 18 01", "AA A1");
        Check("8830 luces fijo azul capa 2", Protocol.EncodeLed(p1, 3, 1, 1, 6), "FE B0 02 08 00 00 00 00 00 01 02 61", "FD FE FF");

        // Guardar y leer perfiles
        var st = new ProfileStore();
        st.Current.Bindings[3] = withDelay; st.Current.Pending[3] = true;
        st.Current.Bindings[17] = new Binding { Kind = BindingKind.Mouse, MouseWheel = -1, MouseModifier = 2 };
        var musica = st.Current.Clone("Música y vídeo");
        musica.Bindings[0] = new Binding { Kind = BindingKind.Media, Media = MediaKey.Next };
        st.Profiles.Add(musica);
        st.Selected = 1; st.OnKeyboard = 0; st.LastProductId = 0x8890; st.Theme = "neon"; st.View = 1;
        string path = System.IO.Path.GetTempFileName();
        st.Save(path);
        var back = ProfileStore.Load(path);
        bool same = back.Profiles.Count == 2 && back.Profiles[1].Name == "Música y vídeo" && back.Selected == 1 && back.OnKeyboard == 0
                    && back.Profiles[0].Bindings[3].Serialize() == withDelay.Serialize() && back.Profiles[0].Pending[3] && !back.Profiles[0].Pending[17]
                    && back.Profiles[0].Bindings[17].Describe() == "Shift + Rueda abajo" && back.Profiles[1].Bindings[0].Media == MediaKey.Next
                    && back.LastProductId == 0x8890 && back.Theme == "neon" && back.View == 1;
        Console.WriteLine((same ? "OK   " : "FAIL ") + "perfiles guardar/cargar"); if (!same) fails++;

        // Fichero de la versión anterior (capas) -> perfiles
        string old = System.IO.Path.GetTempFileName();
        System.IO.File.WriteAllText(old, "MINIKEYBOARD 1\nMODEL 8890\nLED 1 1\nVIEW 0\nTHEME bosque\nB 0 2 1 KEYS 0 01:06\nB 0 17 0 MEDIA PlayPause\nB 1 0 1 KEYS 0 00:04\n");
        var mig = ProfileStore.Load(old);
        bool okMig = mig.Profiles.Count == 2 && mig.Profiles[0].Name == "Predeterminado" && mig.Profiles[0].Bindings[2].Describe() == "Ctrl + C"
                     && mig.Profiles[0].Pending[2] && mig.Profiles[1].Name == "Capa 2" && mig.OnKeyboard == 0 && mig.Theme == "bosque";
        Console.WriteLine((okMig ? "OK   " : "FAIL ") + "migración desde capas"); if (!okMig) fails++;

        // Eliminar perfiles
        var rm = new ProfileStore(); rm.Profiles.Add(new KeyProfile("B")); rm.Profiles.Add(new KeyProfile("C"));
        rm.OnKeyboard = 2; rm.Selected = 1; rm.Remove(1);
        bool okRm = rm.Profiles.Count == 2 && rm.OnKeyboard == 1 && rm.Selected == 0 && rm.NameExists("c") && !rm.NameExists("B");
        Console.WriteLine((okRm ? "OK   " : "FAIL ") + "eliminar perfil"); if (!okRm) fails++;
        // Acciones: la tecla envía F13… y no se repite
        var ap = new KeyProfile("A");
        ap.Bindings[0] = Keys(new KeyStroke(0, 104)); // alguien ya usa F13 a mano
        bool okPick = ap.PickHotkey(1, out byte hm, out byte hc) && hm == 0 && hc == 105;
        ap.Bindings[1] = new Binding { Kind = BindingKind.Action, Action = ActionType.Web, Target = "youtube.com", HotMod = hm, HotCode = hc };
        bool okKeep = ap.PickHotkey(1, out byte hm2, out byte hc2) && hc2 == 105;
        for (int i = 2; i < 13; i++) { ap.PickHotkey(i, out var m3, out var c3); ap.Bindings[i] = new Binding { Kind = BindingKind.Action, Action = ActionType.Folder, Target = "C:\\x", HotMod = m3, HotCode = c3 }; }
        bool okShift = ap.Bindings[12].HotMod == KeyCodes.LShift && ap.Bindings[12].HotCode == 104;
        Console.WriteLine((okPick && okKeep && okShift ? "OK   " : "FAIL ") + "elegir teclas F13–F24 / Shift+F13–F24"); if (!(okPick && okKeep && okShift)) fails++;
        Check("8840 acción -> envía F14", Protocol.EncodeBinding(p8840, 3, 0, 1, ap.Bindings[1]),
            "FE 02 01 01 00 00 00 00 00 01 00 69", "AA AA", "FD FE FF", "AA AA");
        Console.WriteLine("Acción: " + ap.Bindings[1].Describe() + " | " + ap.Bindings[2].Describe());

        // Exportar / importar
        string ex = System.IO.Path.GetTempFileName();
        ProfileStore.Export(ex, new[] { ap, musica });
        var imp = ProfileStore.Import(ex);
        bool okImp = imp.Count == 2 && imp[0].Name == "A" && imp[0].Bindings[1].Target == "youtube.com" && imp[0].Bindings[1].HotCode == 105
                     && imp[1].Name == "Música y vídeo" && imp[0].Pending.All(x => x);
        Console.WriteLine((okImp ? "OK   " : "FAIL ") + "exportar/importar"); if (!okImp) fails++;
        try { System.IO.File.WriteAllText(ex, "hola"); ProfileStore.Import(ex); Console.WriteLine("FAIL importar basura"); fails++; }
        catch (System.IO.InvalidDataException) { Console.WriteLine("OK   rechaza archivos que no son perfiles"); }

        Console.WriteLine("Describe: " + Keys(new KeyStroke(0x05, 0x14), new KeyStroke(0x40, 31), new KeyStroke(0, 80)).Describe());

        Console.WriteLine(fails == 0 ? "\nTODO OK" : "\nFALLOS: " + fails);
        Environment.Exit(fails);
    }
}
