namespace WardogsClicker
{
    internal static class KeyNames
    {
        /// <summary>Человеческое название клавиши по virtual-key коду.</summary>
        public static string Name(int vk)
        {
            if (vk >= 0x30 && vk <= 0x39) return ((char)vk).ToString();          // 0-9
            if (vk >= 0x41 && vk <= 0x5A) return ((char)vk).ToString();          // A-Z
            if (vk >= 0x60 && vk <= 0x69) return "Num " + (vk - 0x60);           // Num 0-9
            if (vk >= 0x70 && vk <= 0x87) return "F" + (vk - 0x70 + 1);          // F1-F24

            switch (vk)
            {
                case 0x01: return "ЛКМ";
                case 0x02: return "ПКМ";
                case 0x04: return "СКМ";
                case 0x05: return "Мышь 4";
                case 0x06: return "Мышь 5";
                case 0x08: return "Backspace";
                case 0x09: return "Tab";
                case 0x0D: return "Enter";
                case 0x10: return "Shift";
                case 0x11: return "Ctrl";
                case 0x12: return "Alt";
                case 0x13: return "Pause";
                case 0x14: return "Caps Lock";
                case 0x1B: return "Esc";
                case 0x20: return "Пробел";
                case 0x21: return "PgUp";
                case 0x22: return "PgDn";
                case 0x23: return "End";
                case 0x24: return "Home";
                case 0x25: return "←";
                case 0x26: return "↑";
                case 0x27: return "→";
                case 0x28: return "↓";
                case 0x2C: return "PrtScr";
                case 0x2D: return "Insert";
                case 0x2E: return "Delete";
                case 0x5B: return "Win";
                case 0x5C: return "П Win";
                case 0x5D: return "Menu";
                case 0x6A: return "Num *";
                case 0x6B: return "Num +";
                case 0x6D: return "Num -";
                case 0x6E: return "Num .";
                case 0x6F: return "Num /";
                case 0x90: return "Num Lock";
                case 0x91: return "Scroll Lock";
                case 0xA0: return "Л Shift";
                case 0xA1: return "П Shift";
                case 0xA2: return "Л Ctrl";
                case 0xA3: return "П Ctrl";
                case 0xA4: return "Л Alt";
                case 0xA5: return "П Alt";
                case 0xBA: return ";";
                case 0xBB: return "=";
                case 0xBC: return ",";
                case 0xBD: return "-";
                case 0xBE: return ".";
                case 0xBF: return "/";
                case 0xC0: return "`";
                case 0xDB: return "[";
                case 0xDC: return "\\";
                case 0xDD: return "]";
                case 0xDE: return "'";
            }
            return "Клавиша 0x" + vk.ToString("X2");
        }

        /// <summary>Клавиши, которым при отправке через keybd_event нужен флаг KEYEVENTF_EXTENDEDKEY.</summary>
        public static bool IsExtended(int vk)
        {
            switch (vk)
            {
                case 0x21: // PgUp
                case 0x22: // PgDn
                case 0x23: // End
                case 0x24: // Home
                case 0x25: // ←
                case 0x26: // ↑
                case 0x27: // →
                case 0x28: // ↓
                case 0x2C: // PrtScr
                case 0x2D: // Insert
                case 0x2E: // Delete
                case 0x5B: // L Win
                case 0x5C: // R Win
                case 0x5D: // Apps
                case 0x6F: // Num /
                case 0x90: // Num Lock
                case 0xA3: // R Ctrl
                case 0xA5: // R Alt
                    return true;
            }
            return false;
        }
    }
}
