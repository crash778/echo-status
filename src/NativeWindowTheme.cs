using System;
using System.Runtime.InteropServices;
using System.Text;

namespace DiscordLyricsStatus
{
    /// <summary>
    /// Habilita cores TrueColor (24-bit ANSI) no console Windows e personaliza
    /// a barra de titulo superior, borda da janela (DWM) e paleta de fundo.
    /// </summary>
    public static class NativeWindowTheme
    {
        private const int STD_INPUT_HANDLE = -10;
        private const int STD_OUTPUT_HANDLE = -11;
        private const uint ENABLE_VIRTUAL_TERMINAL_PROCESSING = 0x0004;
        private const uint ENABLE_QUICK_EDIT_MODE = 0x0040;
        private const uint ENABLE_EXTENDED_FLAGS = 0x0080;

        private const int DWMWA_BORDER_COLOR = 34;
        private const int DWMWA_CAPTION_COLOR = 35;
        private const int DWMWA_TEXT_COLOR = 36;
        private const uint WM_SETICON = 0x0080;
        private const int ICON_SMALL = 0;
        private const int ICON_BIG = 1;
        private const uint SMTO_ABORTIFHUNG = 0x0002;

        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr GetStdHandle(int nStdHandle);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetConsoleMode(IntPtr hConsoleHandle, out uint lpMode);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetConsoleMode(IntPtr hConsoleHandle, uint dwMode);

        [DllImport("kernel32.dll")]
        private static extern IntPtr GetConsoleWindow();

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

        [DllImport("user32.dll")]
        private static extern int GetWindowTextLength(IntPtr hWnd);

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern uint ExtractIconExW(string lpszFile, int nIconIndex, out IntPtr phiconLarge, out IntPtr phiconSmall, uint nIcons);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessageTimeoutW(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam, uint fuFlags, uint uTimeout, out IntPtr lpdwResult);

        private static bool _vtChecked;
        private static bool _vtSupported;
        private static bool _iconsLoaded;
        private static IntPtr _cachedWindow = IntPtr.Zero;
        private static IntPtr _iconAppliedHwnd = IntPtr.Zero;
        private static IntPtr _iconAppliedConsoleHwnd = IntPtr.Zero;
        private static IntPtr _iconLarge = IntPtr.Zero;
        private static IntPtr _iconSmall = IntPtr.Zero;

        public static bool EnableVirtualTerminal()
        {
            if (_vtChecked) return _vtSupported;
            _vtChecked = true;
            try
            {
                if (Console.IsOutputRedirected)
                {
                    _vtSupported = false;
                    return false;
                }
                IntPtr handle = GetStdHandle(STD_OUTPUT_HANDLE);
                if (handle == IntPtr.Zero || handle == new IntPtr(-1))
                {
                    _vtSupported = false;
                    return false;
                }
                uint mode;
                if (!GetConsoleMode(handle, out mode))
                {
                    _vtSupported = false;
                    return false;
                }
                if ((mode & ENABLE_VIRTUAL_TERMINAL_PROCESSING) == 0)
                {
                    if (!SetConsoleMode(handle, mode | ENABLE_VIRTUAL_TERMINAL_PROCESSING))
                    {
                        _vtSupported = false;
                        return false;
                    }
                }
                DisableQuickEditInput();
                _vtSupported = true;
            }
            catch
            {
                _vtSupported = false;
            }
            return _vtSupported;
        }

        private static void DisableQuickEditInput()
        {
            try
            {
                IntPtr inHandle = GetStdHandle(STD_INPUT_HANDLE);
                if (inHandle == IntPtr.Zero || inHandle == new IntPtr(-1)) return;
                uint inMode;
                if (GetConsoleMode(inHandle, out inMode))
                {
                    uint nextMode = (inMode & ~ENABLE_QUICK_EDIT_MODE) | ENABLE_EXTENDED_FLAGS;
                    SetConsoleMode(inHandle, nextMode);
                }
            }
            catch
            {
            }
        }

        public static void ApplyTerminalBackground(RgbColor bg, RgbColor fg)
        {
            if (!_vtSupported || Console.IsOutputRedirected) return;
            try
            {
                // OSC 11/10 atualiza a cor real de fundo/texto no Windows Terminal e consoles VT modernos
                string osc = string.Format(
                    "\x1b]11;{0}\x07\x1b]10;{1}\x07",
                    bg.ToHex(), fg.ToHex());
                Console.Write(osc);
            }
            catch
            {
            }
        }

        public static void ApplyWindowChrome(RgbColor captionBg, RgbColor borderColor)
        {
            try
            {
                if (Console.IsOutputRedirected) return;
                IntPtr hwnd = ResolveVisibleConsoleWindow();
                ApplyWindowIconOnce(hwnd);
                if (hwnd == IntPtr.Zero) return;

                int capRef = captionBg.ToColorRef();
                int txtRef = captionBg.ContrastText().ToColorRef();
                int brdRef = borderColor.ToColorRef();

                DwmSetWindowAttribute(hwnd, DWMWA_CAPTION_COLOR, ref capRef, sizeof(int));
                DwmSetWindowAttribute(hwnd, DWMWA_TEXT_COLOR, ref txtRef, sizeof(int));
                DwmSetWindowAttribute(hwnd, DWMWA_BORDER_COLOR, ref brdRef, sizeof(int));
            }
            catch
            {
            }
        }

        private static void EnsureExeIconsLoaded()
        {
            if (_iconsLoaded) return;
            _iconsLoaded = true;
            try
            {
                string exePath = BackgroundLauncher.GetExecutablePath();
                if (string.IsNullOrEmpty(exePath)) return;
                IntPtr big, small;
                uint count = ExtractIconExW(exePath, 0, out big, out small, 1);
                if (count > 0)
                {
                    _iconLarge = big;
                    _iconSmall = small != IntPtr.Zero ? small : big;
                }
            }
            catch
            {
            }
        }

        private static void SendIconToHwnd(IntPtr targetHwnd)
        {
            if (targetHwnd == IntPtr.Zero) return;
            IntPtr dummy;
            if (_iconLarge != IntPtr.Zero)
            {
                SendMessageTimeoutW(targetHwnd, WM_SETICON, new IntPtr(ICON_BIG), _iconLarge, SMTO_ABORTIFHUNG, 150, out dummy);
            }
            if (_iconSmall != IntPtr.Zero)
            {
                SendMessageTimeoutW(targetHwnd, WM_SETICON, new IntPtr(ICON_SMALL), _iconSmall, SMTO_ABORTIFHUNG, 150, out dummy);
            }
        }

        private static void ApplyWindowIconOnce(IntPtr visibleHwnd)
        {
            try
            {
                EnsureExeIconsLoaded();
                if (_iconLarge == IntPtr.Zero && _iconSmall == IntPtr.Zero) return;

                IntPtr consoleHwnd = GetConsoleWindow();
                if (consoleHwnd != IntPtr.Zero && _iconAppliedConsoleHwnd != consoleHwnd)
                {
                    _iconAppliedConsoleHwnd = consoleHwnd;
                    SendIconToHwnd(consoleHwnd);
                }

                if (visibleHwnd != IntPtr.Zero && _iconAppliedHwnd != visibleHwnd)
                {
                    _iconAppliedHwnd = visibleHwnd;
                    SendIconToHwnd(visibleHwnd);
                }
            }
            catch
            {
            }
        }

        private static IntPtr ResolveVisibleConsoleWindow()
        {
            if (_cachedWindow != IntPtr.Zero && IsWindowVisible(_cachedWindow))
            {
                return _cachedWindow;
            }

            IntPtr con = GetConsoleWindow();
            if (con != IntPtr.Zero && IsWindowVisible(con))
            {
                _cachedWindow = con;
                return _cachedWindow;
            }

            // No Windows Terminal, GetConsoleWindow() fica oculto; localiza pela tag temporaria no titulo
            string prevTitle = "";
            try { prevTitle = Console.Title; } catch { }
            string marker = "DLS-" + Guid.NewGuid().ToString("N").Substring(0, 8);
            try
            {
                Console.Title = prevTitle + " [" + marker + "]";
                IntPtr found = IntPtr.Zero;
                EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
                {
                    if (!IsWindowVisible(hWnd)) return true;
                    int len = GetWindowTextLength(hWnd);
                    if (len <= 0) return true;
                    var sb = new StringBuilder(len + 1);
                    GetWindowText(hWnd, sb, sb.Capacity);
                    if (sb.ToString().IndexOf(marker, StringComparison.Ordinal) >= 0)
                    {
                        found = hWnd;
                        return false;
                    }
                    return true;
                }, IntPtr.Zero);

                if (found != IntPtr.Zero)
                {
                    _cachedWindow = found;
                }
            }
            catch
            {
            }
            finally
            {
                try { Console.Title = prevTitle; } catch { }
            }

            return _cachedWindow;
        }
    }
}
