using System;
using System.Runtime.InteropServices;

namespace DesktopClock.Services
{
    public static class Win32Helper
    {
        public const int GWL_EXSTYLE = -20;
        public const int WS_EX_TRANSPARENT = 0x00000020;
        public const int WS_EX_TOOLWINDOW = 0x00000080;

        public const int WM_HOTKEY = 0x0312;
        public const uint MOD_ALT = 0x0001;
        public const uint MOD_CONTROL = 0x0002;
        public const uint VK_L = 0x4C;
        public const uint VK_N = 0x4E;
        public const int HOTKEY_ID_TOGGLE_LOCK = 9001;
        public const int HOTKEY_ID_QUICK_NOTE = 9002;

        [DllImport("user32.dll")]
        private static extern int GetWindowLong(IntPtr hwnd, int index);

        [DllImport("user32.dll")]
        private static extern int SetWindowLong(IntPtr hwnd, int index, int newStyle);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        public static void SetWindowExStyle(IntPtr hwnd, bool clickThrough, bool hideFromAltTab)
        {
            if (hwnd == IntPtr.Zero) return;
            int exStyle = GetWindowLong(hwnd, GWL_EXSTYLE);
            if (clickThrough)
            {
                exStyle |= WS_EX_TRANSPARENT;
            }
            else
            {
                exStyle &= ~WS_EX_TRANSPARENT;
            }

            if (hideFromAltTab)
            {
                exStyle |= WS_EX_TOOLWINDOW;
            }
            SetWindowLong(hwnd, GWL_EXSTYLE, exStyle);
        }
    }
}
