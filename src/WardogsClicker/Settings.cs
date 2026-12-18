using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace WardogsClicker
{
    internal enum ClickMode
    {
        Click,
        Hold
    }

    internal sealed class Settings
    {
        public const int DefaultToggleKey = 0x76; // F7
        public const int DefaultHideKey = 0x78;   // F9
        public const int DefaultExitKey = 0x77;   // F8
        public const int DefaultActionKey = 0x01; // ЛКМ

        public const int MinInterval = 10;
        public const int MaxInterval = 60000;

        public int ToggleKey = DefaultToggleKey;
        public int HideKey = DefaultHideKey;
        public int ExitKey = DefaultExitKey;
        public int ActionKey = DefaultActionKey;
        public ClickMode Mode = ClickMode.Click;
        public int IntervalMin = 50;
        public int IntervalMax = 100;
        public bool Sound = true;
        public int OverlayX = -1;
        public int OverlayY = -1;
        public bool CheckUpdates = true;
        public string VoiceName = DefaultVoiceName;
        public int VoiceKey = 0; // 0 = не назначен

        public const string DefaultVoiceName = "Игорю";
        public const int MaxVoiceNameLength = 40;

        public static string Dir
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "WardogsClicker");
            }
        }

        public static string FilePath
        {
            get { return Path.Combine(Dir, "settings.ini"); }
        }

        public bool HasCustomPosition
        {
            get { return OverlayX != -1 && OverlayY != -1; }
        }

        public Settings Clone()
        {
            return (Settings)MemberwiseClone();
        }

        /// <summary>Хоткеем может быть любая клавиша и боковые кнопки мыши, но не ЛКМ/ПКМ/СКМ.</summary>
        public static bool IsValidHotkey(int vk)
        {
            return vk > 0 && vk <= 0xFE && !Native.IsMouseButton(vk) && vk != 0x03;
        }

        public static bool IsValidActionKey(int vk)
        {
            return vk > 0 && vk <= 0xFE && vk != 0x03;
        }

        public void ResetKeys()
        {
            ToggleKey = DefaultToggleKey;
            HideKey = DefaultHideKey;
            ExitKey = DefaultExitKey;
            ActionKey = DefaultActionKey;
        }

        public static Settings Load()
        {
            Settings s = new Settings();
            try
            {
                if (File.Exists(FilePath))
                {
                    foreach (string raw in File.ReadAllLines(FilePath, Encoding.UTF8))
                    {
                        string line = raw.Trim();
                        if (line.Length == 0 || line[0] == ';' || line[0] == '#' || line[0] == '[') continue;
                        int eq = line.IndexOf('=');
                        if (eq <= 0) continue;
                        s.Apply(line.Substring(0, eq).Trim(), line.Substring(eq + 1).Trim());
                    }
                }
            }
            catch
            {
                // битый/недоступный файл — работаем на дефолтах
            }
            s.Normalize();
            return s;
        }

        private void Apply(string key, string value)
        {
            int n;
            bool isInt = TryParseInt(value, out n);
            switch (key.ToLowerInvariant())
            {
                case "togglekey": if (isInt && IsValidHotkey(n)) ToggleKey = n; break;
                case "hidekey": if (isInt && IsValidHotkey(n)) HideKey = n; break;
                case "exitkey": if (isInt && IsValidHotkey(n)) ExitKey = n; break;
                case "actionkey": if (isInt && IsValidActionKey(n)) ActionKey = n; break;
                case "mode":
                    if (string.Equals(value, "Hold", StringComparison.OrdinalIgnoreCase)) Mode = ClickMode.Hold;
                    else if (string.Equals(value, "Click", StringComparison.OrdinalIgnoreCase)) Mode = ClickMode.Click;
                    break;
                case "intervalmin": if (isInt) IntervalMin = n; break;
                case "intervalmax": if (isInt) IntervalMax = n; break;
                case "sound": if (isInt && (n == 0 || n == 1)) Sound = n == 1; break;
                case "overlayx": if (isInt) OverlayX = n; break;
                case "overlayy": if (isInt) OverlayY = n; break;
                case "checkupdates": if (isInt && (n == 0 || n == 1)) CheckUpdates = n == 1; break;
                case "voicename": VoiceName = value; break;
                case "voicekey": if (isInt && (n == 0 || IsValidHotkey(n))) VoiceKey = n; break;
            }
        }

        private static bool TryParseInt(string value, out int result)
        {
            result = 0;
            if (string.IsNullOrEmpty(value)) return false;
            if (value.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            {
                return int.TryParse(value.Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out result);
            }
            return int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out result);
        }

        public void Normalize()
        {
            if (IntervalMin < MinInterval) IntervalMin = MinInterval;
            if (IntervalMin > MaxInterval) IntervalMin = MaxInterval;
            if (IntervalMax < IntervalMin) IntervalMax = IntervalMin;
            if (IntervalMax > MaxInterval) IntervalMax = MaxInterval;

            bool keysOk = IsValidHotkey(ToggleKey) && IsValidHotkey(HideKey) && IsValidHotkey(ExitKey)
                && IsValidActionKey(ActionKey);
            int[] all = { ToggleKey, HideKey, ExitKey, ActionKey };
            for (int i = 0; i < all.Length && keysOk; i++)
                for (int j = i + 1; j < all.Length; j++)
                    if (all[i] == all[j]) { keysOk = false; break; }
            if (!keysOk) ResetKeys();

            // необязательный хоткей словесного режима: битый или занятый — просто снимаем
            if (VoiceKey != 0 && (!IsValidHotkey(VoiceKey) || VoiceKey == ToggleKey || VoiceKey == HideKey
                || VoiceKey == ExitKey || VoiceKey == ActionKey))
            {
                VoiceKey = 0;
            }
            VoiceName = CleanVoiceName(VoiceName);

            if (OverlayX == -1 || OverlayY == -1)
            {
                OverlayX = -1;
                OverlayY = -1;
            }
            else
            {
                bool onScreen = false;
                try
                {
                    Rectangle probe = new Rectangle(OverlayX, OverlayY, 40, 20);
                    foreach (Screen screen in Screen.AllScreens)
                    {
                        if (screen.WorkingArea.IntersectsWith(probe)) { onScreen = true; break; }
                    }
                }
                catch
                {
                    onScreen = false;
                }
                if (!onScreen)
                {
                    OverlayX = -1;
                    OverlayY = -1;
                }
            }
        }

        /// <summary>Имя для словесного режима: без фигурных скобок и переводов строк, не длиннее 40 символов.</summary>
        public static string CleanVoiceName(string name)
        {
            if (name == null) return DefaultVoiceName;
            StringBuilder sb = new StringBuilder();
            foreach (char c in name)
            {
                if (c == '{' || c == '}' || c == '\r' || c == '\n' || char.IsControl(c)) continue;
                sb.Append(c);
            }
            string s = sb.ToString().Trim();
            if (s.Length > MaxVoiceNameLength) s = s.Substring(0, MaxVoiceNameLength).Trim();
            return s.Length == 0 ? DefaultVoiceName : s;
        }

        public void Save()
        {
            try
            {
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("; WARDOGS autoclicker. Удали этот файл, чтобы сбросить настройки.");
                sb.AppendLine("ToggleKey=" + ToggleKey.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("HideKey=" + HideKey.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("ExitKey=" + ExitKey.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("ActionKey=" + ActionKey.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("Mode=" + (Mode == ClickMode.Hold ? "Hold" : "Click"));
                sb.AppendLine("IntervalMin=" + IntervalMin.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("IntervalMax=" + IntervalMax.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("Sound=" + (Sound ? "1" : "0"));
                sb.AppendLine("OverlayX=" + OverlayX.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("OverlayY=" + OverlayY.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("CheckUpdates=" + (CheckUpdates ? "1" : "0"));
                sb.AppendLine("VoiceName=" + CleanVoiceName(VoiceName));
                sb.AppendLine("VoiceKey=" + VoiceKey.ToString(CultureInfo.InvariantCulture));

                Directory.CreateDirectory(Dir);
                string path = FilePath;
                string tmp = path + ".tmp";
                File.WriteAllText(tmp, sb.ToString(), new UTF8Encoding(false));
                if (File.Exists(path))
                {
                    try
                    {
                        File.Replace(tmp, path, null);
                    }
                    catch
                    {
                        File.Copy(tmp, path, true);
                        File.Delete(tmp);
                    }
                }
                else
                {
                    File.Move(tmp, path);
                }
            }
            catch
            {
                // не смогли сохранить — не страшно, просто останутся старые настройки
            }
        }
    }
}
