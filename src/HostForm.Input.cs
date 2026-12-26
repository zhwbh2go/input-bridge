using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace InputBridge
{
    internal sealed partial class HostForm : Form
    {

        private void RequestToggle()
        {
            if (Interlocked.CompareExchange(ref togglePending, 1, 0) != 0)
            {
                return;
            }
            try
            {
                BeginInvoke(new Action(delegate
                {
                    togglePending = 0;
                    if (remoteActive)
                    {
                        ExitRemote("切换");
                    }
                    else
                    {
                        EnterRemote();
                    }
                }));
            }
            catch
            {
                togglePending = 0;
            }
        }

        private void EnterRemote()
        {
            if (!connected || stream == null || screenW <= 0 || screenH <= 0)
            {
                Log("未连接辅机，无法切换");
                return;
            }
            savedCursor = Cursor.Position;
            parkX = savedCursor.X;
            parkY = savedCursor.Y;

            for (int i = 0; i < keysDown.Length; i++)
            {
                keysDown[i] = false;
            }
            lSwallowed = false;
            if (pendingRemoteX >= 0 && pendingRemoteY >= 0)
            {
                remoteX = pendingRemoteX;
                remoteY = pendingRemoteY;
                pendingRemoteX = -1;
                pendingRemoteY = -1;
            }
            else
            {
                remoteX = screenW / 2.0;
                remoteY = screenH / 2.0;
            }
            edgeCooldownUntil = unchecked(Environment.TickCount + 400);
            remoteEnteredAt = Environment.TickCount;

            Enqueue(Proto.T_RELEASE_ALL, new byte[0]);
            EnqueueMouseAbs();
            if (connected)
            {
                Enqueue(Proto.T_MODE, new byte[] { 1 });
                Enqueue(Proto.T_OSD, Encoding.UTF8.GetBytes("辅机控制中"));
            }

            if (kbHook == IntPtr.Zero)
            {
                kbHook = Native.SetWindowsHookEx(Native.WH_KEYBOARD_LL, kbProc, Native.GetModuleHandle(null), 0);
            }
            Native.UnregisterHotKey(Handle, Native.HOTKEY_ID);
            remoteActive = true;
            edgeDir = 0;
            Log("进入辅机模式（鼠标侧键 / Ctrl+Alt+F9 切回）");
        }

        private void ExitRemote(string reason)
        {
            if (!remoteActive)
            {
                return;
            }
            remoteActive = false;
            edgeDir = 0;
            returnEdge = 0;
            if (kbHook != IntPtr.Zero)
            {
                Native.UnhookWindowsHookEx(kbHook);
                kbHook = IntPtr.Zero;
            }
            Enqueue(Proto.T_RELEASE_ALL, new byte[0]);
            if (connected)
            {
                Enqueue(Proto.T_MODE, new byte[] { 0 });
                Enqueue(Proto.T_OSD, Encoding.UTF8.GetBytes("已切回主机"));
            }
            if (!Native.RegisterHotKey(Handle, Native.HOTKEY_ID, Native.MOD_CONTROL | Native.MOD_ALT, Native.VK_F9))
            {
                Log("切换热键重新注册失败");
            }
            Point target = hasPendingHostCursor ? pendingHostCursor : savedCursor;
            hasPendingHostCursor = false;
            pendingRemoteX = -1;
            pendingRemoteY = -1;
            Rectangle vb = SystemInformation.VirtualScreen;
            if (target.X <= vb.Left)
            {
                target.X = vb.Left + 2;
            }
            else if (target.X >= vb.Right - 1)
            {
                target.X = vb.Right - 3;
            }
            if (target.Y <= vb.Top)
            {
                target.Y = vb.Top + 2;
            }
            else if (target.Y >= vb.Bottom - 1)
            {
                target.Y = vb.Bottom - 3;
            }
            Native.SetCursorPos(target.X, target.Y);
            edgeCooldownUntil = unchecked(Environment.TickCount + 400);
            Log("已切回主机模式（" + reason + "）");
        }

        private bool IsCtrlDown()
        {
            return keysDown[0x11] || keysDown[0xA2] || keysDown[0xA3];
        }

        private bool IsAltDown()
        {
            return keysDown[0x12] || keysDown[0xA4] || keysDown[0xA5];
        }

        private bool IsWinDown()
        {
            return keysDown[0x5B] || keysDown[0x5C];
        }

        private IntPtr KbHook(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0 && remoteActive)
            {
                Native.KBDLLHOOKSTRUCT k = (Native.KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(Native.KBDLLHOOKSTRUCT));
                if ((k.flags & Native.LLKHF_INJECTED) == 0)
                {
                    int vk = (int)k.vkCode;
                    int msg = wParam.ToInt32();
                    bool down = (msg == Native.WM_KEYDOWN || msg == Native.WM_SYSKEYDOWN);
                    bool wasDown = keysDown[vk & 0xFF];
                    keysDown[vk & 0xFF] = down;

                    if (vk == Native.VK_F9 && IsCtrlDown() && IsAltDown())
                    {
                        if (down && !wasDown)
                        {
                            RequestToggle();
                        }
                        return (IntPtr)1;
                    }

                    if (vk == 0x4C && (IsWinDown() || lSwallowed))
                    {
                        lSwallowed = down;
                        return (IntPtr)1;
                    }

                    byte flags = 0;
                    if (!down)
                    {
                        flags |= 1;
                    }
                    if ((k.flags & Native.LLKHF_EXTENDED) != 0)
                    {
                        flags |= 2;
                    }
                    byte[] p = new byte[5];
                    Bytes.PutU16(p, 0, (ushort)vk);
                    Bytes.PutU16(p, 2, (ushort)k.scanCode);
                    p[4] = flags;
                    Enqueue(Proto.T_KEY, p);
                    return (IntPtr)1;
                }
            }
            return Native.CallNextHookEx(kbHook, nCode, wParam, lParam);
        }

        private IntPtr MsHook(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                Native.MSLLHOOKSTRUCT m = (Native.MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(Native.MSLLHOOKSTRUCT));
                if ((m.flags & Native.LLMHF_INJECTED) == 0)
                {
                    int msg = wParam.ToInt32();
                    int xbtn = (int)Native.HiWord(m.mouseData);

                    if (!remoteActive)
                    {
                        if ((msg == Native.WM_XBUTTONDOWN || msg == Native.WM_XBUTTONUP) && xbtn == switchXButton && connected)
                        {
                            if (msg == Native.WM_XBUTTONDOWN)
                            {
                                RequestToggle();
                            }
                            return (IntPtr)1;
                        }
                    }
                    else
                    {
                        if ((msg == Native.WM_XBUTTONDOWN || msg == Native.WM_XBUTTONUP) && xbtn == switchXButton)
                        {
                            if (msg == Native.WM_XBUTTONDOWN)
                            {
                                RequestToggle();
                            }
                            return (IntPtr)1;
                        }

                        switch (msg)
                        {
                            case Native.WM_MOUSEMOVE:
                                {
                                    Native.SetCursorPos(parkX, parkY);
                                    return (IntPtr)1;
                                }

                            case Native.WM_LBUTTONDOWN:
                                EnqueueButton(1, true);
                                return (IntPtr)1;
                            case Native.WM_LBUTTONUP:
                                EnqueueButton(1, false);
                                return (IntPtr)1;
                            case Native.WM_RBUTTONDOWN:
                                EnqueueButton(2, true);
                                return (IntPtr)1;
                            case Native.WM_RBUTTONUP:
                                EnqueueButton(2, false);
                                return (IntPtr)1;
                            case Native.WM_MBUTTONDOWN:
                                EnqueueButton(3, true);
                                return (IntPtr)1;
                            case Native.WM_MBUTTONUP:
                                EnqueueButton(3, false);
                                return (IntPtr)1;
                            case Native.WM_XBUTTONDOWN:
                                if (xbtn == 1)
                                {
                                    EnqueueButton(4, true);
                                }
                                else if (xbtn == 2)
                                {
                                    EnqueueButton(5, true);
                                }
                                return (IntPtr)1;
                            case Native.WM_XBUTTONUP:
                                if (xbtn == 1)
                                {
                                    EnqueueButton(4, false);
                                }
                                else if (xbtn == 2)
                                {
                                    EnqueueButton(5, false);
                                }
                                return (IntPtr)1;
                            case Native.WM_MOUSEWHEEL:
                                {
                                    short delta = unchecked((short)Native.HiWord(m.mouseData));
                                    EnqueueWheel(delta, false);
                                    return (IntPtr)1;
                                }
                            case Native.WM_MOUSEHWHEEL:
                                {
                                    short delta = unchecked((short)Native.HiWord(m.mouseData));
                                    EnqueueWheel(delta, true);
                                    return (IntPtr)1;
                                }
                            default:
                                return (IntPtr)1;
                        }
                    }
                }
            }
            return Native.CallNextHookEx(msHook, nCode, wParam, lParam);
        }

        private void HandleTouchToHost(int nx, int ny)
        {
            if (!remoteActive)
            {
                return;
            }
            ExitRemote("触屏小窗");
            Rectangle b = captureBounds;
            if (b.Width <= 1 || b.Height <= 1)
            {
                b = Screen.PrimaryScreen.Bounds;
            }
            int x = b.Left + (int)Math.Round(nx * (b.Width - 1) / 65535.0);
            int y = b.Top + (int)Math.Round(ny * (b.Height - 1) / 65535.0);
            Native.SetCursorPos(x, y);
            Thread.Sleep(25);
            InjectLeftClick();
            Log("触屏小窗点击 → 已切回主机并点击 (" + x + "," + y + ")");
        }

        private static void InjectLeftClick()
        {
            Native.INPUT down = new Native.INPUT();
            down.type = Native.INPUT_MOUSE;
            down.u.mi.dwFlags = Native.MOUSEEVENTF_LEFTDOWN;
            Native.INPUT up = new Native.INPUT();
            up.type = Native.INPUT_MOUSE;
            up.u.mi.dwFlags = Native.MOUSEEVENTF_LEFTUP;
            Native.SendInput(2, new Native.INPUT[] { down, up }, Marshal.SizeOf(typeof(Native.INPUT)));
        }

        private void EdgeTimer_Tick(object sender, EventArgs e)
        {
            if (!autoSwitch)
            {
                return;
            }
            int now = Environment.TickCount;
            if (unchecked(now - edgeCooldownUntil) < 0)
            {
                edgeDir = 0;
                return;
            }
            bool horiz = edgePosition == "left" || edgePosition == "right";
            if (!remoteActive)
            {
                if (!connected)
                {
                    edgeDir = 0;
                    return;
                }
                Point p = Cursor.Position;
                Rectangle vb = SystemInformation.VirtualScreen;
                int dir = 0;
                if (horiz)
                {
                    if (edgePosition == "left" && p.X <= vb.Left)
                    {
                        dir = -1;
                    }
                    else if (edgePosition == "right" && p.X >= vb.Right - 1)
                    {
                        dir = 1;
                    }
                }
                else
                {
                    if (edgePosition == "top" && p.Y <= vb.Top)
                    {
                        dir = -1;
                    }
                    else if (edgePosition == "bottom" && p.Y >= vb.Bottom - 1)
                    {
                        dir = 1;
                    }
                }
                if (dir == 0 || Control.MouseButtons != MouseButtons.None)
                {
                    edgeDir = 0;
                    return;
                }
                if (edgeDir != dir)
                {
                    edgeDir = dir;
                    edgeSince = now;
                    return;
                }
                if (unchecked(now - edgeSince) >= edgeDwellMs)
                {
                    double rx;
                    double ry;
                    if (horiz)
                    {
                        rx = (edgePosition == "left") ? screenW - 2 : 1;
                        ry = (p.Y - vb.Top) * (double)(screenH - 1) / Math.Max(1, vb.Height - 1);
                    }
                    else
                    {
                        ry = (edgePosition == "top") ? screenH - 2 : 1;
                        rx = (p.X - vb.Left) * (double)(screenW - 1) / Math.Max(1, vb.Width - 1);
                    }
                    pendingRemoteX = Math.Max(0, Math.Min(screenW - 1, rx));
                    pendingRemoteY = Math.Max(0, Math.Min(screenH - 1, ry));
                    returnEdge = -dir;
                    edgeDir = 0;
                    Log("鼠标贴边（" + EdgeName() + "），自动切换到辅机");
                    RequestToggle();
                }
            }
            else
            {
                int dir = 0;
                if (horiz)
                {
                    if (remoteX <= 0)
                    {
                        dir = -1;
                    }
                    else if (remoteX >= screenW - 1)
                    {
                        dir = 1;
                    }
                }
                else
                {
                    if (remoteY <= 0)
                    {
                        dir = -1;
                    }
                    else if (remoteY >= screenH - 1)
                    {
                        dir = 1;
                    }
                }
                if (dir == 0 || (returnEdge != 0 && dir != returnEdge))
                {
                    edgeDir = 0;
                    return;
                }
                if (edgeDir != dir)
                {
                    edgeDir = dir;
                    edgeSince = now;
                    return;
                }
                if (unchecked(now - edgeSince) >= edgeDwellMs)
                {
                    Rectangle vb = SystemInformation.VirtualScreen;
                    int hx;
                    int hy;
                    if (horiz)
                    {
                        hx = (edgePosition == "left") ? vb.Left + 2 : vb.Right - 3;
                        hy = vb.Top + (int)Math.Round(remoteY * (vb.Height - 1) / Math.Max(1, screenH - 1));
                    }
                    else
                    {
                        hy = (edgePosition == "top") ? vb.Top + 2 : vb.Bottom - 3;
                        hx = vb.Left + (int)Math.Round(remoteX * (vb.Width - 1) / Math.Max(1, screenW - 1));
                    }
                    pendingHostCursor = new Point(hx, hy);
                    hasPendingHostCursor = true;
                    returnEdge = 0;
                    edgeDir = 0;
                    Log("辅机鼠标贴边，自动切回主机");
                    RequestToggle();
                }
            }
        }

        private string EdgeName()
        {
            switch (edgePosition)
            {
                case "right":
                    return "右";
                case "top":
                    return "上";
                case "bottom":
                    return "下";
                default:
                    return "左";
            }
        }

        private void HandleRawInput(IntPtr lParam)
        {
            if (!remoteActive)
            {
                return;
            }
            try
            {
                uint headerSize = (uint)(IntPtr.Size == 8 ? 24 : 16);
                uint size = 0;
                Native.GetRawInputData(lParam, 0x10000003, IntPtr.Zero, ref size, headerSize);
                if (size == 0 || size > 1024)
                {
                    return;
                }
                IntPtr buf = Marshal.AllocHGlobal((int)size);
                try
                {
                    if (Native.GetRawInputData(lParam, 0x10000003, buf, ref size, headerSize) != size)
                    {
                        return;
                    }
                    byte[] data = new byte[size];
                    Marshal.Copy(buf, data, 0, (int)size);
                    int type = BitConverter.ToInt32(data, 0);
                    if (type != 0 || size < headerSize + 24)
                    {
                        return;
                    }
                    int o = (int)headerSize;
                    ushort flags = BitConverter.ToUInt16(data, o);
                    if ((flags & 0x01) != 0)
                    {
                        return;
                    }
                    int dx = BitConverter.ToInt32(data, o + 12);
                    int dy = BitConverter.ToInt32(data, o + 16);
                    if (dx == 0 && dy == 0)
                    {
                        return;
                    }
                    if (unchecked(Environment.TickCount - remoteEnteredAt) < 120)
                    {
                        return;
                    }
                    remoteX += dx * sensitivity;
                    remoteY += dy * sensitivity;
                    if (remoteX < 0)
                    {
                        remoteX = 0;
                    }
                    if (remoteY < 0)
                    {
                        remoteY = 0;
                    }
                    if (remoteX > screenW - 1)
                    {
                        remoteX = screenW - 1;
                    }
                    if (remoteY > screenH - 1)
                    {
                        remoteY = screenH - 1;
                    }
                    EnqueueMouseAbs();
                }
                finally
                {
                    Marshal.FreeHGlobal(buf);
                }
            }
            catch { }
        }

    }
}

