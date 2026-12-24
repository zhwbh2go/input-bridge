using System;
using System.Runtime.InteropServices;

namespace InputBridge
{
    internal static class HidOutput
    {
        private const int Keyboard0 = 1;
        private const int Mouse0 = 11;
        private const ushort KeyUp = 0x01;
        private const ushort KeyE0 = 0x02;
        private const ushort MouseLeftDown = 0x001;
        private const ushort MouseLeftUp = 0x002;
        private const ushort MouseRightDown = 0x004;
        private const ushort MouseRightUp = 0x008;
        private const ushort MouseMiddleDown = 0x010;
        private const ushort MouseMiddleUp = 0x020;
        private const ushort MouseButton4Down = 0x040;
        private const ushort MouseButton4Up = 0x080;
        private const ushort MouseButton5Down = 0x100;
        private const ushort MouseButton5Up = 0x200;
        private const ushort MouseWheel = 0x400;
        private const ushort MouseHWheel = 0x800;
        private const ushort MouseMoveAbsolute = 0x001;

        [StructLayout(LayoutKind.Sequential)]
        private struct KeyStroke
        {
            public ushort code;
            public ushort state;
            public uint information;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MouseStroke
        {
            public ushort state;
            public ushort flags;
            public short rolling;
            public int x;
            public int y;
            public uint information;
        }

        [DllImport("interception.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr interception_create_context();

        [DllImport("interception.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern void interception_destroy_context(IntPtr context);

        [DllImport("interception.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int interception_send(IntPtr context, int device, ref KeyStroke stroke, uint nstroke);

        [DllImport("interception.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int interception_send(IntPtr context, int device, ref MouseStroke stroke, uint nstroke);

        private static readonly object gate = new object();
        private static IntPtr context = IntPtr.Zero;
        private static bool tried;
        private static int lastTryAt;

        public static bool Available
        {
            get
            {
                lock (gate)
                {
                    if (context != IntPtr.Zero)
                    {
                        return true;
                    }
                    int now = Environment.TickCount;
                    if (tried && unchecked(now - lastTryAt) < 10000)
                    {
                        return false;
                    }
                    tried = true;
                    lastTryAt = now;
                    try
                    {
                        IntPtr c = interception_create_context();
                        if (c == IntPtr.Zero || c == new IntPtr(-1))
                        {
                            return false;
                        }
                        context = c;
                        return true;
                    }
                    catch
                    {
                        return false;
                    }
                }
            }
        }

        public static bool SendKey(ushort scan, bool extended, bool up)
        {
            if (!Available)
            {
                return false;
            }
            try
            {
                KeyStroke stroke = new KeyStroke();
                stroke.code = scan;
                stroke.state = (ushort)((up ? KeyUp : 0) | (extended ? KeyE0 : 0));
                stroke.information = 0;
                return interception_send(context, Keyboard0, ref stroke, 1) == 1;
            }
            catch
            {
                return false;
            }
        }

        public static bool SendMouseAbs(int nx, int ny)
        {
            if (!Available)
            {
                return false;
            }
            try
            {
                MouseStroke stroke = new MouseStroke();
                stroke.state = 0;
                stroke.flags = MouseMoveAbsolute;
                stroke.rolling = 0;
                stroke.x = nx;
                stroke.y = ny;
                return interception_send(context, Mouse0, ref stroke, 1) == 1;
            }
            catch
            {
                return false;
            }
        }

        public static bool SendButton(int button, bool down)
        {
            if (!Available)
            {
                return false;
            }
            ushort state;
            switch (button)
            {
                case 1:
                    state = down ? MouseLeftDown : MouseLeftUp;
                    break;
                case 2:
                    state = down ? MouseRightDown : MouseRightUp;
                    break;
                case 3:
                    state = down ? MouseMiddleDown : MouseMiddleUp;
                    break;
                case 4:
                    state = down ? MouseButton4Down : MouseButton4Up;
                    break;
                case 5:
                    state = down ? MouseButton5Down : MouseButton5Up;
                    break;
                default:
                    return false;
            }
            try
            {
                MouseStroke stroke = new MouseStroke();
                stroke.state = state;
                stroke.flags = 0;
                stroke.rolling = 0;
                stroke.x = 0;
                stroke.y = 0;
                return interception_send(context, Mouse0, ref stroke, 1) == 1;
            }
            catch
            {
                return false;
            }
        }

        public static bool SendWheel(short delta, bool horizontal)
        {
            if (!Available)
            {
                return false;
            }
            try
            {
                MouseStroke stroke = new MouseStroke();
                stroke.state = horizontal ? MouseHWheel : MouseWheel;
                stroke.flags = 0;
                stroke.rolling = delta;
                stroke.x = 0;
                stroke.y = 0;
                return interception_send(context, Mouse0, ref stroke, 1) == 1;
            }
            catch
            {
                return false;
            }
        }
    }
}
