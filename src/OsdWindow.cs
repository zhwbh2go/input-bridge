using System;
using System.Runtime.InteropServices;

namespace InputBridge
{
    internal sealed class OsdWindow : IDisposable
    {
        private delegate IntPtr WndProcDelegate(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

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
        private struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct PAINTSTRUCT
        {
            public IntPtr hdc;
            public int fErase;
            public RECT rcPaint;
            public int fRestore;
            public int fIncUpdate;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)]
            public byte[] rgbReserved;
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
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        private static extern bool SetLayeredWindowAttributes(IntPtr hwnd, uint crKey, byte bAlpha, uint dwFlags);

        [DllImport("user32.dll")]
        private static extern IntPtr SetTimer(IntPtr hWnd, IntPtr nIDEvent, uint uElapse, IntPtr lpTimerFunc);

        [DllImport("user32.dll")]
        private static extern bool KillTimer(IntPtr hWnd, IntPtr uIDEvent);

        [DllImport("user32.dll")]
        private static extern bool InvalidateRect(IntPtr hWnd, IntPtr lpRect, bool bErase);

        [DllImport("user32.dll")]
        private static extern IntPtr BeginPaint(IntPtr hWnd, out PAINTSTRUCT lpPaint);

        [DllImport("user32.dll")]
        private static extern bool EndPaint(IntPtr hWnd, ref PAINTSTRUCT lpPaint);

        [DllImport("user32.dll")]
        private static extern int FillRect(IntPtr hDC, ref RECT lprc, IntPtr hbr);

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateSolidBrush(uint crColor);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr hObject);

        [DllImport("gdi32.dll")]
        private static extern int SetBkMode(IntPtr hdc, int iBkMode);

        [DllImport("gdi32.dll")]
        private static extern uint SetTextColor(IntPtr hdc, uint crColor);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int DrawTextW(IntPtr hdc, string lpchText, int cchText, ref RECT lprc, uint format);

        [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr CreateFontW(int cHeight, int cWidth, int cEscapement, int cOrientation, int cWeight, uint bItalic, uint bUnderline, uint bStrikeOut, uint iCharSet, uint iOutPrecision, uint iClipPrecision, uint iQuality, uint iPitchAndFamily, string pszFaceName);

        [DllImport("gdi32.dll")]
        private static extern IntPtr SelectObject(IntPtr hdc, IntPtr hgdiobj);

        [DllImport("kernel32.dll", CharSet = CharSet.Auto)]
        private static extern IntPtr GetModuleHandle(string lpModuleName);

        private const uint WM_PAINT = 0x000F;
        private const uint WM_TIMER = 0x0113;
        private const int OsdWidth = 300;
        private const int OsdHeight = 64;

        private readonly string className;
        private readonly WndProcDelegate proc;
        private IntPtr hwnd = IntPtr.Zero;
        private IntPtr hBrush = IntPtr.Zero;
        private IntPtr hFont = IntPtr.Zero;
        private string text = "";

        public OsdWindow(string className)
        {
            this.className = className;
            proc = WndProc;
        }

        public bool Create()
        {
            WNDCLASSEX wc = new WNDCLASSEX();
            wc.cbSize = (uint)Marshal.SizeOf(typeof(WNDCLASSEX));
            wc.lpfnWndProc = proc;
            wc.hInstance = GetModuleHandle(null);
            wc.lpszClassName = className;
            if (RegisterClassEx(ref wc) == 0)
            {
                return false;
            }
            int sw = Native.GetSystemMetrics(Native.SM_CXSCREEN);
            int sh = Native.GetSystemMetrics(Native.SM_CYSCREEN);
            int x = (sw - OsdWidth) / 2;
            int y = sh - 120;
            hwnd = CreateWindowEx(
                0x080800A8,
                className,
                "InputBridge OSD",
                0x80000000,
                x,
                y,
                OsdWidth,
                OsdHeight,
                IntPtr.Zero,
                IntPtr.Zero,
                wc.hInstance,
                IntPtr.Zero);
            if (hwnd == IntPtr.Zero)
            {
                return false;
            }
            SetLayeredWindowAttributes(hwnd, 0, 215, 0x02);
            hBrush = CreateSolidBrush(0x00222222);
            hFont = CreateFontW(-22, 0, 0, 0, 600, 0, 0, 0, 1, 0, 0, 5, 0, "Microsoft YaHei UI");
            return true;
        }

        public void Show(string message, int milliseconds)
        {
            if (hwnd == IntPtr.Zero)
            {
                return;
            }
            text = message ?? "";
            ShowWindow(hwnd, 4);
            InvalidateRect(hwnd, IntPtr.Zero, true);
            SetTimer(hwnd, new IntPtr(1), (uint)milliseconds, IntPtr.Zero);
        }

        private IntPtr WndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
        {
            if (msg == WM_PAINT)
            {
                PAINTSTRUCT ps;
                IntPtr hdc = BeginPaint(hWnd, out ps);
                RECT rc;
                rc.Left = 0;
                rc.Top = 0;
                rc.Right = OsdWidth;
                rc.Bottom = OsdHeight;
                FillRect(hdc, ref rc, hBrush);
                IntPtr oldFont = SelectObject(hdc, hFont);
                SetBkMode(hdc, 1);
                SetTextColor(hdc, 0x00FFFFFF);
                DrawTextW(hdc, text, -1, ref rc, 0x25);
                SelectObject(hdc, oldFont);
                EndPaint(hWnd, ref ps);
                return IntPtr.Zero;
            }
            if (msg == WM_TIMER)
            {
                KillTimer(hWnd, new IntPtr(1));
                ShowWindow(hWnd, 0);
                return IntPtr.Zero;
            }
            return DefWindowProc(hWnd, msg, wParam, lParam);
        }

        public void Dispose()
        {
            if (hwnd != IntPtr.Zero)
            {
                DestroyWindow(hwnd);
                hwnd = IntPtr.Zero;
            }
            if (hBrush != IntPtr.Zero)
            {
                DeleteObject(hBrush);
                hBrush = IntPtr.Zero;
            }
            if (hFont != IntPtr.Zero)
            {
                DeleteObject(hFont);
                hFont = IntPtr.Zero;
            }
        }
    }
}
