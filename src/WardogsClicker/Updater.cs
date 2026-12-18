using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace WardogsClicker
{
    /// <summary>Последний релиз на GitHub.</summary>
    internal sealed class ReleaseInfo
    {
        public Version Version;
        public string Tag;
    }

    /// <summary>
    /// Проверка и установка обновлений с GitHub Releases.
    /// Проверка — только GET к api.github.com, никаких данных о пользователе не отправляется.
    /// Установка — только по клику пользователя.
    /// </summary>
    internal static class Updater
    {
        public const string Repo = "Botaliy/autoclicker";
        public const string AssetName = "WardogsClicker.exe";
        private const string UserAgent = "WardogsClicker";

        private static readonly Regex TagRegex = new Regex(
            "\"tag_name\"\\s*:\\s*\"(v?([0-9]+(\\.[0-9]+){1,3}))\"",
            RegexOptions.CultureInvariant);

        public static Version CurrentVersion
        {
            get
            {
                Version v = Assembly.GetExecutingAssembly().GetName().Version;
                return Normalize(v);
            }
        }

        public static string CurrentVersionText
        {
            get { return "v" + CurrentVersion.ToString(3); }
        }

        /// <summary>Оставить три компонента (Major.Minor.Build), чтобы сравнение не зависело от Revision.</summary>
        public static Version Normalize(Version v)
        {
            if (v == null) return new Version(0, 0, 0);
            return new Version(v.Major, v.Minor, Math.Max(0, v.Build));
        }

        private static string ExePath
        {
            get { return Application.ExecutablePath; }
        }

        private static string SiblingPath(string suffix)
        {
            string exe = ExePath;
            string dir = Path.GetDirectoryName(exe);
            return Path.Combine(dir, Path.GetFileNameWithoutExtension(exe) + suffix);
        }

        public static string NewPath { get { return SiblingPath(".new.exe"); } }
        public static string OldPath { get { return SiblingPath(".old.exe"); } }

        private static void EnableTls12()
        {
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            }
            catch
            {
            }
        }

        /// <summary>Запросить последний релиз. Бросает исключение при любой проблеме.</summary>
        public static ReleaseInfo FetchLatest()
        {
            EnableTls12();
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(
                "https://api.github.com/repos/" + Repo + "/releases/latest");
            req.Method = "GET";
            req.UserAgent = UserAgent;
            req.Accept = "application/vnd.github+json";
            req.Timeout = 8000;
            req.ReadWriteTimeout = 8000;

            string json;
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (Stream stream = resp.GetResponseStream())
            using (StreamReader reader = new StreamReader(stream, Encoding.UTF8))
            {
                json = reader.ReadToEnd();
            }

            Match m = TagRegex.Match(json);
            if (!m.Success) throw new IOException("tag_name not found");
            ReleaseInfo info = new ReleaseInfo();
            info.Tag = m.Groups[1].Value;
            info.Version = Normalize(new Version(m.Groups[2].Value));
            return info;
        }

        /// <summary>Проверить обновления в фоне. done(release, ok) вызывается в UI-потоке.</summary>
        public static void CheckInBackground(Control ui, Action<ReleaseInfo, bool> done)
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                ReleaseInfo info = null;
                bool ok = false;
                try
                {
                    info = FetchLatest();
                    ok = true;
                }
                catch
                {
                    ok = false;
                }
                PostToUi(ui, delegate { done(info, ok); });
            });
        }

        /// <summary>Скачать exe релиза в фоне. done(path, error) вызывается в UI-потоке.</summary>
        public static void DownloadInBackground(Control ui, ReleaseInfo release, Action<string, Exception> done)
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                string path = null;
                Exception error = null;
                try
                {
                    path = Download(release);
                }
                catch (Exception ex)
                {
                    error = ex;
                }
                PostToUi(ui, delegate { done(path, error); });
            });
        }

        private static void PostToUi(Control ui, Action action)
        {
            try
            {
                if (ui.IsHandleCreated && !ui.IsDisposed) ui.BeginInvoke(action);
            }
            catch (InvalidOperationException)
            {
                // в т.ч. ObjectDisposedException — окно уже закрыли
            }
        }

        private static string Download(ReleaseInfo release)
        {
            EnableTls12();
            string url = "https://github.com/" + Repo + "/releases/download/" + release.Tag + "/" + AssetName;
            string target = NewPath;
            TryDelete(target);

            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "GET";
            req.UserAgent = UserAgent;
            req.AllowAutoRedirect = true;
            req.Timeout = 30000;
            req.ReadWriteTimeout = 30000;

            try
            {
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (Stream stream = resp.GetResponseStream())
                using (FileStream fs = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    stream.CopyTo(fs);
                }

                FileInfo fi = new FileInfo(target);
                if (fi.Length < 10 * 1024) throw new IOException("downloaded file is too small");

                byte[] head = new byte[2];
                using (FileStream fs = new FileStream(target, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    if (fs.Read(head, 0, 2) != 2 || head[0] != (byte)'M' || head[1] != (byte)'Z')
                        throw new IOException("downloaded file is not an exe");
                }
                return target;
            }
            catch
            {
                TryDelete(target);
                throw;
            }
        }

        /// <summary>
        /// Подменить exe скачанным и запустить новый процесс с --updated.
        /// Вызывающий после успеха должен сразу выйти. При ошибке бросает исключение, старый exe остаётся на месте.
        /// </summary>
        public static void InstallAndRestart(string newPath)
        {
            string exe = ExePath;
            string old = OldPath;

            TryDelete(old);
            if (File.Exists(old)) throw new IOException("cannot delete " + old);

            // запущенный exe переименовывать можно, удалять — нельзя
            File.Move(exe, old);
            try
            {
                File.Move(newPath, exe);
            }
            catch
            {
                try { File.Move(old, exe); } catch { }
                throw;
            }

            ProcessStartInfo psi = new ProcessStartInfo(exe, "--updated");
            psi.UseShellExecute = false;
            psi.WorkingDirectory = Path.GetDirectoryName(exe);
            Process.Start(psi);
        }

        /// <summary>Убрать хвосты прошлого обновления (.old.exe, недокачанный .new.exe). В фоне, ошибки игнорируются.</summary>
        public static void CleanupInBackground(bool justUpdated)
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    // после обновления старый процесс может ещё пару секунд держать файл
                    int attempts = justUpdated ? 15 : 1;
                    for (int i = 0; i < attempts; i++)
                    {
                        TryDelete(OldPath);
                        if (!File.Exists(OldPath)) break;
                        Thread.Sleep(200);
                    }
                    TryDelete(NewPath);
                }
                catch
                {
                }
            });
        }

        private static void TryDelete(string path)
        {
            try
            {
                if (File.Exists(path)) File.Delete(path);
            }
            catch
            {
            }
        }
    }
}
