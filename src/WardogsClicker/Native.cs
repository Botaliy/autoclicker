using System;
using System.Runtime.InteropServices;

namespace WardogsClicker
{
    internal static class Native
    {
        public const uint MOUSEEVENTF_LEFTDOWN = 0x0002;
        public const uint MOUSEEVENTF_LEFTUP = 0x0004;
        public const uint MOUSEEVENTF_RIGHTDOWN = 0x0008;
        public const uint MOUSEEVENTF_RIGHTUP = 0x0010;
        public const uint MOUSEEVENTF_MIDDLEDOWN = 0x0020;
        public const uint MOUSEEVENTF_MIDDLEUP = 0x0040;
        public const uint MOUSEEVENTF_XDOWN = 0x0080;
        public const uint MOUSEEVENTF_XUP = 0x0100;

        public const uint KEYEVENTF_EXTENDEDKEY = 0x0001;
        public const uint KEYEVENTF_KEYUP = 0x0002;

        public const int WS_EX_TOPMOST = 0x00000008;
        public const int WS_EX_TOOLWINDOW = 0x00000080;
        public const int WS_EX_NOACTIVATE = 0x08000000;

        public const int WM_NCLBUTTONDOWN = 0xA1;
        public const int HTCAPTION = 2;

        [DllImport("user32.dll")]
        public static extern short GetAsyncKeyState(int vKey);

        [DllImport("user32.dll")]
        public static extern void mouse_event(uint dwFlags, uint dx, uint dy, uint dwData, UIntPtr dwExtraInfo);

        [DllImport("user32.dll")]
        public static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);

        [DllImport("user32.dll")]
        public static extern uint MapVirtualKey(uint uCode, uint uMapType);

        [DllImport("user32.dll")]
        public static extern bool ReleaseCapture();

        [DllImport("user32.dll")]
        public static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        /// <summary>Клавиша (или кнопка мыши) зажата прямо сейчас.</summary>
        public static bool IsDown(int vk)
        {
            if (vk <= 0 || vk > 0xFE) return false;
            return (GetAsyncKeyState(vk) & 0x8000) != 0;
        }

        public static bool IsMouseButton(int vk)
        {
            return vk == 0x01 || vk == 0x02 || vk == 0x04;
        }

        /// <summary>Отправить нажатие (down=true) или отпускание клавиши/кнопки мыши.</summary>
        public static void Send(int vk, bool down)
        {
            switch (vk)
            {
                case 0x01:
                    mouse_event(down ? MOUSEEVENTF_LEFTDOWN : MOUSEEVENTF_LEFTUP, 0, 0, 0, UIntPtr.Zero);
                    return;
                case 0x02:
                    mouse_event(down ? MOUSEEVENTF_RIGHTDOWN : MOUSEEVENTF_RIGHTUP, 0, 0, 0, UIntPtr.Zero);
                    return;
                case 0x04:
                    mouse_event(down ? MOUSEEVENTF_MIDDLEDOWN : MOUSEEVENTF_MIDDLEUP, 0, 0, 0, UIntPtr.Zero);
                    return;
                case 0x05: // боковые кнопки мыши: XBUTTON1 / XBUTTON2
                case 0x06:
                    mouse_event(down ? MOUSEEVENTF_XDOWN : MOUSEEVENTF_XUP, 0, 0, vk == 0x05 ? 1u : 2u, UIntPtr.Zero);
                    return;
            }

            uint flags = down ? 0u : KEYEVENTF_KEYUP;
            if (KeyNames.IsExtended(vk)) flags |= KEYEVENTF_EXTENDEDKEY;
            byte scan = (byte)MapVirtualKey((uint)vk, 0);
            keybd_event((byte)vk, scan, flags, UIntPtr.Zero);
        }
    }
}
