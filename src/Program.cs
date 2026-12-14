using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace MiniKeyboard
{
    internal static class Program
    {
        [STAThread]
        [DllImport("user32.dll")]
        private static extern bool PostMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        private static void Main(string[] args)
        {
            bool background = args.Any(a => string.Equals(a, Startup.BackgroundArg, StringComparison.OrdinalIgnoreCase));
            // Una sola copia abierta a la vez: dos programas escribiendo al mismo teclado se pisarían.
            bool created;
            using (var mutex = new Mutex(true, "MiniKeyboard-Configurador", out created))
            {
                if (!created)
                {
                    // Ya está abierto (quizá junto al reloj): que se muestre la ventana.
                    if (!background && MainForm.ShowMessage != 0)
                        try { PostMessage(new IntPtr(0xFFFF) /* HWND_BROADCAST */, MainForm.ShowMessage, IntPtr.Zero, IntPtr.Zero); } catch { }
                    return;
                }

                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                Application.ThreadException += (s, e) => Report(e.Exception);
                AppDomain.CurrentDomain.UnhandledException += (s, e) => Report(e.ExceptionObject as Exception);
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new MainForm(background));
            }
        }

        public static string LogPath =>
            Path.Combine(AppPaths.DataDir, "errores.txt");

        private static void Report(Exception ex)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(LogPath));
                File.AppendAllText(LogPath, DateTime.Now + "\r\n" + ex + "\r\n\r\n");
            }
            catch { }
            MessageBox.Show("Ha ocurrido un error inesperado. El programa sigue funcionando.\r\n\r\n" +
                            (ex != null ? ex.Message : "") + "\r\n\r\nDetalles guardados en:\r\n" + LogPath,
                            "Mini Keyboard", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }
}
