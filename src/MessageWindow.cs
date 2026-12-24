using System;
using System.Runtime.InteropServices;

namespace InputBridge
{
    internal sealed class MessageWindow : IDisposable
    {
        private const uint WM_CLIPBOARDUPDATE = 0x031D;
        private const uint WM_DESTROY = 0x0002;
        private const uint WM_APP_TRAY = 0x8001;
        private const uint WM_APP_REFRESH_HOOK = 0x8002;
        private const uint NIM_ADD = 0;
        private const uint NIM_MODIFY = 1;
        private const uint NIM_DELETE = 2;
        private const uint NIF_MESSAGE = 0x01;
        private const uint NIF_ICON = 0x02;
        private const uint NIF_TIP = 0x04;
        private delegate IntPtr WndProcDelegate(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT
        {
            public int X;
            public int Y;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct NOTIFYICONDATA
        {
            public int cbSize;
            public IntPtr hWnd;
            public uint uID;
            public uint uFlags;
            public uint uCallbackMessage;
            public IntPtr hIcon;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string szTip;
            public uint dwState;
            public uint dwStateMask;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
            public string szInfo;
            public uint uVersion;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
            public string szInfoTitle;
            public uint dwInfoFlags;
            public Guid guidItem;
            public IntPtr hBalloonIcon;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WNDCLASSEX
        {
            public uint cbSize;
            public uint style;
            public WndProcDelegate lpfnWndProc;
            public int cbClsExtra;
            public int cbWndExtra;
            public IntPtr hInstance;
            public IntPtr hIcon;
            public IntPtr hCursor;
            public IntPtr hbrBackground;
            public string lpszMenuName;
            public string lpszClassName;
            public IntPtr hIconSm;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MSG
        {
            public IntPtr hwnd;
            public uint message;
            public IntPtr wParam;
            public IntPtr lParam;
            public uint time;
            public int ptX;
            public int ptY;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern ushort RegisterClassEx(ref WNDCLASSEX lpwcx);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CreateWindowEx(uint dwExStyle, string lpClassName, string lpWindowName, uint dwStyle, int x, int y, int nWidth, int nHeight, IntPtr hWndParent, IntPtr hMenu, IntPtr hInstance, IntPtr lpParam);

        [DllImport("user32.dll")]
        private static extern IntPtr DefWindowProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool DestroyWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool GetMessage(out MSG lpMsg, IntPtr hWnd, uint wMsgFilterMin, uint wMsgFilterMax);

        [DllImport("user32.dll")]
        private static extern bool TranslateMessage(ref MSG lpMsg);

        [DllImport("user32.dll")]
        private static extern IntPtr DispatchMessage(ref MSG lpMsg);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool AddClipboardFormatListener(IntPtr hwnd);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool RemoveClipboardFormatListener(IntPtr hwnd);

        [DllImport("kernel32.dll", CharSet = CharSet.Auto)]
        private static extern IntPtr GetModuleHandle(string lpModuleName);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern bool Shell_NotifyIconW(uint dwMessage, ref NOTIFYICONDATA lpData);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr LoadIconW(IntPtr hInstance, IntPtr lpIconName);

        [DllImport("user32.dll")]
        private static extern IntPtr CreatePopupMenu();

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool AppendMenuW(IntPtr hMenu, uint uFlags, UIntPtr uIDNewItem, string lpNewItem);

        [DllImport("user32.dll")]
        private static extern int TrackPopupMenu(IntPtr hMenu, uint uFlags, int x, int y, int nReserved, IntPtr hWnd, IntPtr prcRect);

        [DllImport("user32.dll")]
        private static extern bool DestroyMenu(IntPtr hMenu);

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool GetCursorPos(out POINT lpPoint);

        [DllImport("user32.dll")]
        private static extern bool PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern void PostQuitMessage(int nExitCode);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int MessageBoxW(IntPtr hWnd, string text, string caption, uint type);

        private readonly Action onClipboardChanged;
        private WndProcDelegate proc;
        private IntPtr hwnd = IntPtr.Zero;
        private string className;
        private bool trayAdded;
        private Func<string> statusProvider;
        private Action hookRefresh;

        public MessageWindow(Action onClipboardChanged, string className)
        {
            this.onClipboardChanged = onClipboardChanged;
            this.className = className;
        }

        public bool Create()
        {
            proc = WndProc;
            WNDCLASSEX wc = new WNDCLASSEX();
            wc.cbSize = (uint)Marshal.SizeOf(typeof(WNDCLASSEX));
            wc.lpfnWndProc = proc;
            wc.hInstance = GetModuleHandle(null);
            wc.lpszClassName = className;
            if (RegisterClassEx(ref wc) == 0)
            {
                return false;
            }
            hwnd = CreateWindowEx(0, className, "InputBridge", 0, 0, 0, 0, 0, IntPtr.Zero, IntPtr.Zero, wc.hInstance, IntPtr.Zero);
            if (hwnd == IntPtr.Zero)
            {
                return false;
            }
            AddClipboardFormatListener(hwnd);
            return true;
        }

        public void RunMessageLoop()
        {
            MSG msg;
            while (GetMessage(out msg, IntPtr.Zero, 0, 0))
            {
                TranslateMessage(ref msg);
                DispatchMessage(ref msg);
            }
        }

        private IntPtr WndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
        {
            if (msg == WM_CLIPBOARDUPDATE)
            {
                try { onClipboardChanged(); } catch { }
                return IntPtr.Zero;
            }
            if (msg == WM_APP_TRAY)
            {
                HandleTray(unchecked((int)lParam.ToInt64()) & 0xFFFF);
                return IntPtr.Zero;
            }
            if (msg == WM_APP_REFRESH_HOOK)
            {
                try
                {
                    if (hookRefresh != null)
                    {
                        hookRefresh();
                    }
                }
                catch { }
                return IntPtr.Zero;
            }
            if (msg == WM_DESTROY)
            {
                RemoveTray();
                PostQuitMessage(0);
                return IntPtr.Zero;
            }
            return DefWindowProc(hWnd, msg, wParam, lParam);
        }

        public void AddTray(string tip, Func<string> status, IntPtr hIcon)
        {
            statusProvider = status;
            NOTIFYICONDATA nid = new NOTIFYICONDATA();
            nid.cbSize = Marshal.SizeOf(typeof(NOTIFYICONDATA));
            nid.hWnd = hwnd;
            nid.uID = 1;
            nid.uFlags = NIF_MESSAGE | NIF_ICON | NIF_TIP;
            nid.uCallbackMessage = WM_APP_TRAY;
            nid.hIcon = hIcon != IntPtr.Zero ? hIcon : LoadIconW(IntPtr.Zero, new IntPtr(32512));
            nid.szTip = Truncate(tip, 120);
            trayAdded = Shell_NotifyIconW(NIM_ADD, ref nid);
        }

        public void SetHookRefresh(Action action)
        {
            hookRefresh = action;
        }

        public void PostHookRefresh()
        {
            if (hwnd != IntPtr.Zero)
            {
                PostMessage(hwnd, WM_APP_REFRESH_HOOK, IntPtr.Zero, IntPtr.Zero);
            }
        }

        public void SetTrayIcon(IntPtr hIcon)
        {
            if (!trayAdded || hIcon == IntPtr.Zero)
            {
                return;
            }
            NOTIFYICONDATA nid = new NOTIFYICONDATA();
            nid.cbSize = Marshal.SizeOf(typeof(NOTIFYICONDATA));
            nid.hWnd = hwnd;
            nid.uID = 1;
            nid.uFlags = NIF_ICON;
            nid.hIcon = hIcon;
            Shell_NotifyIconW(NIM_MODIFY, ref nid);
        }

        public void UpdateTrayTip(string tip)
        {
            if (!trayAdded)
            {
                return;
            }
            NOTIFYICONDATA nid = new NOTIFYICONDATA();
            nid.cbSize = Marshal.SizeOf(typeof(NOTIFYICONDATA));
            nid.hWnd = hwnd;
            nid.uID = 1;
            nid.uFlags = NIF_TIP;
            nid.szTip = Truncate(tip, 120);
            Shell_NotifyIconW(NIM_MODIFY, ref nid);
        }

        public void RemoveTray()
        {
            if (!trayAdded)
            {
                return;
            }
            NOTIFYICONDATA nid = new NOTIFYICONDATA();
            nid.cbSize = Marshal.SizeOf(typeof(NOTIFYICONDATA));
            nid.hWnd = hwnd;
            nid.uID = 1;
            Shell_NotifyIconW(NIM_DELETE, ref nid);
            trayAdded = false;
        }

        private void HandleTray(int mouseMessage)
        {
            if (mouseMessage == 0x0205 || mouseMessage == 0x007B)
            {
                IntPtr menu = CreatePopupMenu();
                AppendMenuW(menu, 0, new UIntPtr(1), "显示状态");
                AppendMenuW(menu, 0, new UIntPtr(2), "退出");
                POINT pt;
                GetCursorPos(out pt);
                SetForegroundWindow(hwnd);
                int cmd = TrackPopupMenu(menu, 0x0102, pt.X, pt.Y, 0, hwnd, IntPtr.Zero);
                DestroyMenu(menu);
                PostMessage(hwnd, 0, IntPtr.Zero, IntPtr.Zero);
                if (cmd == 1)
                {
                    string text = statusProvider != null ? statusProvider() : "";
                    MessageBoxW(IntPtr.Zero, text, "InputBridge 辅机", 0x40);
                }
                else if (cmd == 2)
                {
                    PostMessage(hwnd, 0x0010, IntPtr.Zero, IntPtr.Zero);
                }
            }
            else if (mouseMessage == 0x0203)
            {
                string text = statusProvider != null ? statusProvider() : "";
                MessageBoxW(IntPtr.Zero, text, "InputBridge 辅机", 0x40);
            }
        }

        private static string Truncate(string value, int max)
        {
            if (string.IsNullOrEmpty(value))
            {
                return "";
            }
            return value.Length <= max ? value : value.Substring(0, max);
        }

        public void Dispose()
        {
            RemoveTray();
            if (hwnd != IntPtr.Zero)
            {
                RemoveClipboardFormatListener(hwnd);
                DestroyWindow(hwnd);
                hwnd = IntPtr.Zero;
            }
        }
    }
}
