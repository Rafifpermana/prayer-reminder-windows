using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace PengingatSholat
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.ThreadException += (s, e) => Log.Write("Kesalahan: " + e.Exception);
            AppDomain.CurrentDomain.UnhandledException += (s, e) =>
                Log.Write("Kesalahan, aplikasi berhenti: " + e.ExceptionObject);

            // Ditambahkan pemasang saat pembaruan gagal dan versi lama dibuka lagi
            bool updateFailed = args.Contains("--update-failed");
            string installer = RunApp(updateFailed);

            while (installer != null && !StartInstaller(installer))
            {
                installer = RunApp(true);
            }
        }

        private static string RunApp(bool updateFailed)
        {
            using (Mutex mutex = new Mutex(true, "PengingatSholat", out bool isFirst))
            {
                if (!isFirst)
                {
                    return null;
                }

                Log.Write("Aplikasi dibuka, versi " + UpdateChecker.CurrentVersion);

                using (ReminderApp app = new ReminderApp(updateFailed))
                {
                    Application.Run(app);
                    Log.Write("Aplikasi ditutup");

                    return app.InstallerPath;
                }
            }
        }

        // Dipanggil setelah mutex dilepas, karena pemasang menolak selama aplikasi masih berjalan
        private static bool StartInstaller(string path)
        {
            try
            {
                Log.Write("Memasang versi baru");
                Process.Start(
                    new ProcessStartInfo(path, "/SILENT /SUPPRESSMSGBOXES /NORESTART")
                    {
                        // Tanpa ini, berkas yang ditolak Windows menampilkan kotak pesan dan aplikasi macet
                        UseShellExecute = false,
                    }
                );

                return true;
            }
            catch (Exception e)
            {
                Log.Write("Pemasang tidak bisa dibuka: " + e.Message);

                return false;
            }
        }
    }
}
