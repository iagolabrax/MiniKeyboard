using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace MiniKeyboard
{
    /// <summary>
    /// Modelo de teclado. Los datos salen del programa original del fabricante
    /// (VID 0x1189 y la lista de PID con su interfaz y protocolo).
    /// </summary>
    public sealed class DeviceModel
    {
        public ushort ProductId;
        /// <summary>0 = protocolo antiguo (varios paquetes por tecla, máx. 5 pulsaciones). 1 = protocolo FE (un paquete, máx. 18).</summary>
        public int Protocol;
        /// <summary>Modelos con 15 teclas: las ruedas empiezan en el código 16 y el multimedia va en otro byte.</summary>
        public bool NewMulMouse;
        public string Interface;

        public int MaxKeystrokes => Protocol == 0 ? 5 : 18;
        public bool SupportsDelay => Protocol == 1;
        public bool HasKeys13To15 => NewMulMouse;

        public const ushort VendorId = 0x1189;

        public static readonly DeviceModel[] Known =
        {
            new DeviceModel { ProductId = 0x8890, Protocol = 0, Interface = "mi_01" },
            new DeviceModel { ProductId = 0x8830, Protocol = 1, Interface = "mi_00" },
            new DeviceModel { ProductId = 0x8831, Protocol = 1, Interface = "mi_00" },
            new DeviceModel { ProductId = 0x8832, Protocol = 1, Interface = "mi_00" },
            new DeviceModel { ProductId = 0x8833, Protocol = 1, Interface = "mi_00" },
            new DeviceModel { ProductId = 0x8834, Protocol = 1, Interface = "mi_00" },
            new DeviceModel { ProductId = 0x8840, Protocol = 1, Interface = "mi_00", NewMulMouse = true },
            new DeviceModel { ProductId = 0x8810, Protocol = 1, Interface = "mi_00" },
        };

        public override string ToString() => string.Format("1189:{0:X4}", ProductId);

        /// <summary>Nombre que se muestra al conectar.</summary>
        public string Name => "Mini Keyboard " + ProductId.ToString("X4");

        /// <summary>Detalles para la ayuda emergente.</summary>
        public string Details
        {
            get
            {
                string layout = ProductId == 0x8840 ? "12 teclas y 2 ruedas" : "teclado de macros";
                return string.Format("{0}\nUSB {1} · protocolo {2}\nHasta {3} pulsaciones por tecla{4}",
                    layout, this, Protocol == 1 ? "FE" : "antiguo", MaxKeystrokes, SupportsDelay ? ", con pausa entre ellas" : "");
            }
        }
    }

    /// <summary>
    /// Conexión con el teclado. Todas las operaciones de E/S van bajo un mismo cerrojo,
    /// así la comprobación de conexión nunca se cruza con un envío (era uno de los fallos del original).
    /// </summary>
    public sealed class KeyboardDevice : IDisposable
    {
        private readonly object _io = new object();
        private SafeFileHandle _handle;
        private IntPtr _event = IntPtr.Zero;
        private int _outputLength;
        private string _path;
        private volatile bool _open;

        public DeviceModel Model { get; private set; }
        public byte ReportId { get; private set; }
        public string LastError { get; private set; }

        /// <summary>Sin cerrojo: la pantalla lo consulta a menudo y no debe esperar a un envío en curso.</summary>
        public bool IsOpen => _open;

        /// <summary>Busca el teclado y lo abre. Devuelve true si queda conectado.</summary>
        public bool TryConnect()
        {
            lock (_io)
            {
                if (_handle != null) return true;
                try
                {
                    var all = FindPaths(DeviceModel.VendorId);
                    if (all.Count == 0) return false;
                    foreach (var model in DeviceModel.Known)
                    {
                        string pid = string.Format("pid_{0:x4}", model.ProductId);
                        var paths = all.FindAll(p => p.ToLowerInvariant().Contains(pid));
                        if (paths.Count == 0) continue;

                        // Primero la interfaz que usa el programa original; si no aparece, cualquier otra del mismo PID.
                        paths.Sort((a, b) => Score(b, model).CompareTo(Score(a, model)));
                        foreach (var path in paths)
                        {
                            if (OpenPath(path, model)) return true;
                        }
                    }
                }
                catch (Exception ex)
                {
                    LastError = ex.Message;
                    CloseInternal();
                }
                return false;
            }
        }

        private static int Score(string path, DeviceModel model)
        {
            return path.ToLowerInvariant().Contains("&" + model.Interface) ? 1 : 0;
        }

        private bool OpenPath(string path, DeviceModel model)
        {
            var h = Native.CreateFile(path, Native.GENERIC_READ | Native.GENERIC_WRITE,
                Native.FILE_SHARE_READ | Native.FILE_SHARE_WRITE, IntPtr.Zero, Native.OPEN_EXISTING, Native.FILE_FLAG_OVERLAPPED, IntPtr.Zero);
            if (h.IsInvalid)
            {
                h.Dispose();
                h = Native.CreateFile(path, Native.GENERIC_WRITE,
                    Native.FILE_SHARE_READ | Native.FILE_SHARE_WRITE, IntPtr.Zero, Native.OPEN_EXISTING, Native.FILE_FLAG_OVERLAPPED, IntPtr.Zero);
            }
            if (h.IsInvalid) { h.Dispose(); return false; }

            int outLen = 0;
            if (Native.HidD_GetPreparsedData(h, out IntPtr pre))
            {
                var caps = new Native.HIDP_CAPS();
                Native.HidP_GetCaps(pre, ref caps);
                Native.HidD_FreePreparsedData(pre);
                outLen = caps.OutputReportByteLength;
            }
            // La interfaz de configuración tiene informes de salida grandes; las de teclado normal no sirven.
            if (outLen < 9) { h.Dispose(); return false; }

            _handle = h;
            _outputLength = outLen;
            _event = Native.CreateEvent(IntPtr.Zero, true, false, null);
            Model = model;

            // Igual que el original: probar ID de informe 3, luego 0 y luego 2.
            foreach (byte id in new byte[] { 3, 0, 2 })
            {
                ReportId = id;
                if (WriteInternal(new byte[8], 500)) { LastError = null; _path = path; _open = true; return true; }
            }
            CloseInternal();
            return false;
        }

        /// <summary>Comprueba si el teclado sigue enchufado. Se llama cada 1,5 s desde un hilo aparte, nunca a la vez que un envío.</summary>
        public bool CheckStillConnected()
        {
            lock (_io)
            {
                if (_handle == null) return false;
                var attr = new Native.HIDD_ATTRIBUTES { Size = Marshal.SizeOf(typeof(Native.HIDD_ATTRIBUTES)) };
                bool present = Native.HidD_GetAttributes(_handle, ref attr);
                if (present)
                {
                    // Comprobación extra: que la ruta del dispositivo siga en la lista de Windows.
                    present = FindPaths(DeviceModel.VendorId)
                        .Exists(p => string.Equals(p, _path, StringComparison.OrdinalIgnoreCase));
                }
                if (present) return true;
                CloseInternal();
                return false;
            }
        }

        /// <summary>Envía una lista de paquetes en orden. Para en el primero que falle.</summary>
        public bool SendAll(IList<byte[]> packets, int pauseMs = 8)
        {
            lock (_io)
            {
                if (_handle == null) { LastError = "El teclado no está conectado."; return false; }
                for (int i = 0; i < packets.Count; i++)
                {
                    if (!WriteInternal(packets[i], 1000))
                    {
                        // Un reintento: algunos teclados baratos rechazan de vez en cuando un paquete.
                        Thread.Sleep(50);
                        if (!WriteInternal(packets[i], 1000)) return false;
                    }
                    if (pauseMs > 0) Thread.Sleep(pauseMs);
                }
                return true;
            }
        }

        private bool WriteInternal(byte[] data, uint timeoutMs)
        {
            var buffer = new byte[_outputLength];
            buffer[0] = ReportId;
            Array.Copy(data, 0, buffer, 1, Math.Min(data.Length, _outputLength - 1));

            // El búfer y la estructura OVERLAPPED tienen que quedarse fijos en memoria hasta que termine la escritura.
            IntPtr ov = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(Native.OVERLAPPED)));
            GCHandle pin = GCHandle.Alloc(buffer, GCHandleType.Pinned);
            try
            {
                Native.ResetEvent(_event);
                var o = new Native.OVERLAPPED { hEvent = _event };
                Marshal.StructureToPtr(o, ov, false);

                if (!Native.WriteFile(_handle, pin.AddrOfPinnedObject(), buffer.Length, IntPtr.Zero, ov))
                {
                    int err = Marshal.GetLastWin32Error();
                    if (err != Native.ERROR_IO_PENDING)
                    {
                        LastError = new Win32Exception(err).Message;
                        return false;
                    }
                    if (Native.WaitForSingleObject(_event, timeoutMs) != Native.WAIT_OBJECT_0)
                    {
                        Native.CancelIo(_handle);
                        Native.GetOverlappedResult(_handle, ov, out _, true);
                        LastError = "El teclado no respondió a tiempo.";
                        return false;
                    }
                }
                if (!Native.GetOverlappedResult(_handle, ov, out int written, false))
                {
                    LastError = new Win32Exception(Marshal.GetLastWin32Error()).Message;
                    return false;
                }
                return true;
            }
            finally
            {
                pin.Free();
                Marshal.FreeHGlobal(ov);
            }
        }

        public void Close()
        {
            lock (_io) CloseInternal();
        }

        private void CloseInternal()
        {
            _open = false;
            if (_handle != null)
            {
                try { Native.CancelIo(_handle); } catch { }
                _handle.Dispose();
                _handle = null;
            }
            if (_event != IntPtr.Zero)
            {
                Native.CloseHandle(_event);
                _event = IntPtr.Zero;
            }
            Model = null;
        }

        public void Dispose() => Close();

        /// <summary>Rutas de todos los dispositivos HID de un fabricante.</summary>
        private static List<string> FindPaths(ushort vid)
        {
            var result = new List<string>();
            string needle = string.Format("vid_{0:x4}&", vid);
            Native.HidD_GetHidGuid(out Guid guid);
            IntPtr set = Native.SetupDiGetClassDevs(ref guid, IntPtr.Zero, IntPtr.Zero, Native.DIGCF_PRESENT | Native.DIGCF_DEVICEINTERFACE);
            if (set == IntPtr.Zero || set == new IntPtr(-1)) return result;
            try
            {
                var data = new Native.SP_DEVICE_INTERFACE_DATA();
                data.cbSize = Marshal.SizeOf(typeof(Native.SP_DEVICE_INTERFACE_DATA));
                for (int i = 0; Native.SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref guid, i, ref data); i++)
                {
                    Native.SetupDiGetDeviceInterfaceDetail(set, ref data, IntPtr.Zero, 0, out int size, IntPtr.Zero);
                    if (size <= 0) continue;
                    IntPtr detail = Marshal.AllocHGlobal(size);
                    try
                    {
                        // cbSize de SP_DEVICE_INTERFACE_DETAIL_DATA: 8 en 64 bits, 6 (Unicode) en 32 bits.
                        Marshal.WriteInt32(detail, IntPtr.Size == 8 ? 8 : 6);
                        if (Native.SetupDiGetDeviceInterfaceDetail(set, ref data, detail, size, out _, IntPtr.Zero))
                        {
                            string path = Marshal.PtrToStringAuto(new IntPtr(detail.ToInt64() + 4));
                            if (path != null && path.ToLowerInvariant().Contains(needle)) result.Add(path);
                        }
                    }
                    finally { Marshal.FreeHGlobal(detail); }
                }
            }
            finally { Native.SetupDiDestroyDeviceInfoList(set); }
            return result;
        }
    }
}
