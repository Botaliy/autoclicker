using System;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace WardogsClicker
{
    internal static class Program
    {
        private const string MutexName = "Local\\WardogsClicker_SingleInstance";
        private const string AppTitle = "WARDOGS autoclicker";

        private static int crashing;

        [STAThread]
        private static void Main(string[] args)
        {
            bool justUpdated = false;
            foreach (string a in args)
            {
                if (string.Equals(a, "--updated", StringComparison.OrdinalIgnoreCase)) justUpdated = true;
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += delegate (object sender, ThreadExceptionEventArgs e)
            {
                HandleCrash(e.Exception);
                Application.Exit();
            };
            AppDomain.CurrentDomain.UnhandledException += delegate (object sender, UnhandledExceptionEventArgs e)
            {
                HandleCrash(e.ExceptionObject as Exception);
            };
            Application.ApplicationExit += delegate
            {
                Clicker c = Clicker.Current;
                if (c != null) c.Stop(false);
            };

            bool createdNew;
            Mutex mutex = new Mutex(true, MutexName, out createdNew);
            bool owned = createdNew;
            try
            {
                if (!owned)
                {
                    if (justUpdated)
                    {
                        // старая версия ещё закрывается — даём ей до 3 секунд
                        try
                        {
                            owned = mutex.WaitOne(3000);
                        }
                        catch (AbandonedMutexException)
                        {
                            owned = true;
                        }
                    }
                    else
                    {
                        MessageBox.Show(
                            "Автокликер уже запущен — смотри окошко справа сверху или иконку в трее.",
                            AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
                        return;
                    }
                }

                Updater.CleanupInBackground(justUpdated);

                Settings settings = Settings.Load();
                using (OverlayForm form = new OverlayForm(settings))
                {
                    Application.Run(form);
                }
            }
            finally
            {
                if (owned)
                {
                    try { mutex.ReleaseMutex(); } catch { }
                }
                mutex.Dispose();
            }
        }

        private static void HandleCrash(Exception ex)
        {
            // первым делом — отпустить зажатую клавишу, чтобы игра не осталась с «залипшей» кнопкой
            try
            {
                Clicker c = Clicker.Current;
                if (c != null) c.ReleaseHeld();
            }
            catch
            {
            }

            if (Interlocked.Exchange(ref crashing, 1) != 0) return;

            string logPath = Path.Combine(Settings.Dir, "error.log");
            try
            {
                Directory.CreateDirectory(Settings.Dir);
                File.AppendAllText(logPath,
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + Updater.CurrentVersionText + Environment.NewLine
                    + (ex != null ? ex.ToString() : "unknown error") + Environment.NewLine + Environment.NewLine);
            }
            catch
            {
            }

            try
            {
                MessageBox.Show(
                    "Что-то пошло не так, автокликер остановлен.\n\nПодробности: " + logPath,
                    AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            catch
            {
            }
        }
    }
}
