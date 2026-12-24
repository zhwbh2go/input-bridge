using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace InputBridgeSpike
{
    internal static class Native
    {
        public const int WH_KEYBOARD_LL = 13;
        public const int WH_MOUSE_LL = 14;

        public const int WM_KEYDOWN = 0x0100;
        public const int WM_KEYUP = 0x0101;
        public const int WM_SYSKEYDOWN = 0x0104;
        public const int WM_SYSKEYUP = 0x0105;

        public const int WM_MOUSEMOVE = 0x0200;
        public const int WM_LBUTTONDOWN = 0x0201;
        public const int WM_LBUTTONUP = 0x0202;
        public const int WM_RBUTTONDOWN = 0x0204;
        public const int WM_RBUTTONUP = 0x0205;
        public const int WM_MBUTTONDOWN = 0x0207;
        public const int WM_MBUTTONUP = 0x0208;
        public const int WM_MOUSEWHEEL = 0x020A;
        public const int WM_XBUTTONDOWN = 0x020B;
        public const int WM_XBUTTONUP = 0x020C;
        public const int WM_MOUSEHWHEEL = 0x020E;

        public const int LLKHF_INJECTED = 0x10;
        public const int LLKHF_EXTENDED = 0x01;
        public const int LLMHF_INJECTED = 0x01;

        public const int VK_F9 = 0x78;

        public const int HOTKEY_ID = 0x1001;
        public const uint MOD_ALT = 0x0001;
        public const uint MOD_CONTROL = 0x0002;

        public const uint INPUT_MOUSE = 0;
        public const uint INPUT_KEYBOARD = 1;

        public const uint KEYEVENTF_EXTENDEDKEY = 0x0001;
        public const uint KEYEVENTF_KEYUP = 0x0002;
        public const uint KEYEVENTF_SCANCODE = 0x0008;

        public const uint MOUSEEVENTF_MOVE = 0x0001;
        public const uint MOUSEEVENTF_LEFTDOWN = 0x0002;
        public const uint MOUSEEVENTF_LEFTUP = 0x0004;
        public const uint MOUSEEVENTF_RIGHTDOWN = 0x0008;
        public const uint MOUSEEVENTF_RIGHTUP = 0x0010;
        public const uint MOUSEEVENTF_MIDDLEDOWN = 0x0020;
        public const uint MOUSEEVENTF_MIDDLEUP = 0x0040;
        public const uint MOUSEEVENTF_XDOWN = 0x0080;
        public const uint MOUSEEVENTF_XUP = 0x0100;
        public const uint MOUSEEVENTF_WHEEL = 0x0800;
        public const uint MOUSEEVENTF_HWHEEL = 0x1000;
        public const uint MOUSEEVENTF_ABSOLUTE = 0x8000;

        public delegate IntPtr LowLevelProc(int nCode, IntPtr wParam, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        public struct POINT
        {
            public int X;
            public int Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct MSLLHOOKSTRUCT
        {
            public POINT pt;
            public uint mouseData;
            public uint flags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct KBDLLHOOKSTRUCT
        {
            public uint vkCode;
            public uint scanCode;
            public uint flags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct MOUSEINPUT
        {
            public int dx;
            public int dy;
            public uint mouseData;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct KEYBDINPUT
        {
            public ushort wVk;
            public ushort wScan;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Explicit)]
        public struct INPUTUNION
        {
            [FieldOffset(0)]
            public MOUSEINPUT mi;
            [FieldOffset(0)]
            public KEYBDINPUT ki;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct INPUT
        {
            public uint type;
            public INPUTUNION u;
        }

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr SetWindowsHookEx(int idHook, LowLevelProc lpfn, IntPtr hMod, uint dwThreadId);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool UnhookWindowsHookEx(IntPtr hhk);

        [DllImport("user32.dll")]
        public static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

        [DllImport("user32.dll")]
        public static extern bool SetCursorPos(int x, int y);

        [DllImport("user32.dll")]
        public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll")]
        public static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        [DllImport("user32.dll")]
        public static extern bool SetProcessDPIAware();

        [DllImport("kernel32.dll", CharSet = CharSet.Auto)]
        public static extern IntPtr GetModuleHandle(string lpModuleName);

        public static uint HiWord(uint value)
        {
            return (value >> 16) & 0xFFFF;
        }
    }

    internal static class Bytes
    {
        public static ushort U16(byte[] b, int o)
        {
            return (ushort)(b[o] | (b[o + 1] << 8));
        }

        public static void PutU16(byte[] b, int o, ushort v)
        {
            b[o] = (byte)(v & 0xFF);
            b[o + 1] = (byte)((v >> 8) & 0xFF);
        }

        public static int I32(byte[] b, int o)
        {
            return b[o] | (b[o + 1] << 8) | (b[o + 2] << 16) | (b[o + 3] << 24);
        }

        public static void PutI32(byte[] b, int o, int v)
        {
            b[o] = (byte)(v & 0xFF);
            b[o + 1] = (byte)((v >> 8) & 0xFF);
            b[o + 2] = (byte)((v >> 16) & 0xFF);
            b[o + 3] = (byte)((v >> 24) & 0xFF);
        }
    }

    internal static class Proto
    {
        public const byte T_HELLO = 0x01;
        public const byte T_KEY = 0x10;
        public const byte T_MOUSE_ABS = 0x11;
        public const byte T_MOUSE_BTN = 0x12;
        public const byte T_WHEEL = 0x13;
        public const byte T_RELEASE_ALL = 0x14;
        public const byte T_PING = 0x30;
        public const byte T_PONG = 0x31;
        public const byte T_BYE = 0x40;

        public const int PORT = 51234;
        public const int MAX_PAYLOAD = 1024 * 1024;

        public static void WriteFrame(Stream ns, byte type, byte[] payload)
        {
            if (payload == null)
            {
                payload = new byte[0];
            }
            byte[] head = new byte[5];
            head[0] = type;
            head[1] = (byte)(payload.Length & 0xFF);
            head[2] = (byte)((payload.Length >> 8) & 0xFF);
            head[3] = (byte)((payload.Length >> 16) & 0xFF);
            head[4] = (byte)((payload.Length >> 24) & 0xFF);
            ns.Write(head, 0, 5);
            if (payload.Length > 0)
            {
                ns.Write(payload, 0, payload.Length);
            }
            ns.Flush();
        }

        public static bool ReadFrame(Stream ns, out byte type, out byte[] payload)
        {
            type = 0;
            payload = null;
            byte[] head = new byte[5];
            if (!ReadExact(ns, head, 5))
            {
                return false;
            }
            type = head[0];
            int len = head[1] | (head[2] << 8) | (head[3] << 16) | (head[4] << 24);
            if (len < 0 || len > MAX_PAYLOAD)
            {
                return false;
            }
            payload = new byte[len];
            if (len > 0 && !ReadExact(ns, payload, len))
            {
                return false;
            }
            return true;
        }

        private static bool ReadExact(Stream ns, byte[] buffer, int count)
        {
            int read = 0;
            while (read < count)
            {
                int n = ns.Read(buffer, read, count - read);
                if (n <= 0)
                {
                    return false;
                }
                read += n;
            }
            return true;
        }
    }

    internal sealed class AgentForm : Form
    {
        private readonly Label lblListen;
        private readonly Label lblConn;
        private readonly Label lblStats;
        private readonly System.Windows.Forms.Timer statsTimer;

        private volatile bool running = true;
        private TcpListener listener;
        private volatile TcpClient client;
        private volatile NetworkStream stream;
        private int screenW;
        private int screenH;

        private readonly bool[] keysDown = new bool[256];
        private readonly ushort[] keyScan = new ushort[256];
        private readonly bool[] keyExt = new bool[256];
        private readonly bool[] buttonsDown = new bool[8];
        private long keyCount;
        private long mouseCount;

        private DateTime lastCpuSample = DateTime.UtcNow;
        private TimeSpan lastCpuTime;
        private double cpuMax;
        private double memMax;

        public AgentForm()
        {
            Text = "InputBridge M0 - 辅机 Agent";
            ClientSize = new Size(560, 236);
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            Font = new Font("Microsoft YaHei UI", 9F);

            Label title = new Label();
            title.Text = "InputBridge M0 验证 · 辅机端 Agent";
            title.AutoSize = true;
            title.Font = new Font("Microsoft YaHei UI", 11F, FontStyle.Bold);
            title.Location = new Point(16, 14);

            lblListen = new Label();
            lblListen.AutoSize = true;
            lblListen.Location = new Point(16, 54);

            lblConn = new Label();
            lblConn.AutoSize = true;
            lblConn.Location = new Point(16, 86);
            lblConn.Text = "等待主机连接…";

            lblStats = new Label();
            lblStats.AutoSize = true;
            lblStats.Location = new Point(16, 118);
            lblStats.Text = "内存 - / CPU -";

            Label hint = new Label();
            hint.AutoSize = false;
            hint.Location = new Point(16, 158);
            hint.Size = new Size(528, 60);
            hint.ForeColor = Color.DimGray;
            hint.Text = "本窗口请保持运行。主机通过 Tailscale 连接 100.108.12.2:51234。\r\n首次运行若 Windows 防火墙弹窗，请允许访问（专用网络）。";

            Controls.Add(title);
            Controls.Add(lblListen);
            Controls.Add(lblConn);
            Controls.Add(lblStats);
            Controls.Add(hint);

            Load += delegate
            {
                StartListening();
            };
            FormClosing += delegate
            {
                running = false;
                try { if (listener != null) listener.Stop(); } catch { }
                try { if (client != null) client.Close(); } catch { }
            };

            statsTimer = new System.Windows.Forms.Timer();
            statsTimer.Interval = 1000;
            statsTimer.Tick += delegate { UpdateStats(); };
            statsTimer.Start();

            try
            {
                Process p = Process.GetCurrentProcess();
                lastCpuTime = p.TotalProcessorTime;
                lastCpuSample = DateTime.UtcNow;
            }
            catch { }
        }

        private void Ui(Action action)
        {
            try
            {
                if (!IsDisposed)
                {
                    BeginInvoke(action);
                }
            }
            catch { }
        }

        private void SetLabel(Label label, string text)
        {
            Ui(delegate
            {
                if (!IsDisposed)
                {
                    label.Text = text;
                }
            });
        }

        private void StartListening()
        {
            screenW = Screen.PrimaryScreen.Bounds.Width;
            screenH = Screen.PrimaryScreen.Bounds.Height;
            Thread t = new Thread(AcceptLoop);
            t.IsBackground = true;
            t.Start();
        }

        private void AcceptLoop()
        {
            Thread.CurrentThread.Priority = ThreadPriority.AboveNormal;
            try
            {
                listener = new TcpListener(IPAddress.Any, Proto.PORT);
                listener.Start();
                SetLabel(lblListen, "正在监听端口 " + Proto.PORT + "（辅机屏幕 " + screenW + "×" + screenH + "）");
                while (running)
                {
                    TcpClient c = listener.AcceptTcpClient();
                    c.NoDelay = true;
                    c.ReceiveTimeout = 3000;
                    client = c;
                    ResetState();
                    try
                    {
                        NetworkStream ns = c.GetStream();
                        stream = ns;
                        byte[] hello = new byte[8];
                        Bytes.PutI32(hello, 0, screenW);
                        Bytes.PutI32(hello, 4, screenH);
                        Proto.WriteFrame(ns, Proto.T_HELLO, hello);
                        SetLabel(lblConn, "主机已连接");

                        byte type;
                        byte[] payload;
                        while (running && Proto.ReadFrame(ns, out type, out payload))
                        {
                            HandleFrame(ns, type, payload);
                        }
                    }
                    catch
                    {
                    }
                    finally
                    {
                        stream = null;
                        try { ReleaseAll(); } catch { }
                        try { c.Close(); } catch { }
                        client = null;
                        if (running)
                        {
                            SetLabel(lblConn, "等待主机连接…");
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                if (running)
                {
                    SetLabel(lblListen, "监听失败: " + ex.Message);
                }
            }
        }

        private void ResetState()
        {
            for (int i = 0; i < keysDown.Length; i++)
            {
                keysDown[i] = false;
            }
            for (int i = 0; i < buttonsDown.Length; i++)
            {
                buttonsDown[i] = false;
            }
        }

        private void HandleFrame(NetworkStream ns, byte type, byte[] p)
        {
            switch (type)
            {
                case Proto.T_KEY:
                    if (p.Length >= 5)
                    {
                        int vk = Bytes.U16(p, 0);
                        int scan = Bytes.U16(p, 2);
                        byte flags = p[4];
                        bool up = (flags & 1) != 0;
                        bool ext = (flags & 2) != 0;
                        if (vk > 0 && vk < 256)
                        {
                            if (!up)
                            {
                                keysDown[vk] = true;
                                keyScan[vk] = (ushort)scan;
                                keyExt[vk] = ext;
                            }
                            else
                            {
                                keysDown[vk] = false;
                            }
                        }
                        InjectKey((ushort)scan, ext, up);
                        Interlocked.Increment(ref keyCount);
                    }
                    break;

                case Proto.T_MOUSE_ABS:
                    if (p.Length >= 4)
                    {
                        InjectMouseAbs(Bytes.U16(p, 0), Bytes.U16(p, 2));
                        Interlocked.Increment(ref mouseCount);
                    }
                    break;

                case Proto.T_MOUSE_BTN:
                    if (p.Length >= 2)
                    {
                        int btn = p[0];
                        bool down = p[1] != 0;
                        if (btn > 0 && btn < buttonsDown.Length)
                        {
                            buttonsDown[btn] = down;
                        }
                        InjectButton(btn, down);
                        Interlocked.Increment(ref mouseCount);
                    }
                    break;

                case Proto.T_WHEEL:
                    if (p.Length >= 3)
                    {
                        short delta = unchecked((short)(p[0] | (p[1] << 8)));
                        InjectWheel(delta, p[2] != 0);
                        Interlocked.Increment(ref mouseCount);
                    }
                    break;

                case Proto.T_RELEASE_ALL:
                    ReleaseAll();
                    break;

                case Proto.T_PING:
                    Proto.WriteFrame(ns, Proto.T_PONG, p);
                    break;

                case Proto.T_BYE:
                    try { ns.Close(); } catch { }
                    break;
            }
        }

        private static void InjectKey(ushort scan, bool extended, bool up)
        {
            Native.INPUT input = new Native.INPUT();
            input.type = Native.INPUT_KEYBOARD;
            input.u.ki.wVk = 0;
            input.u.ki.wScan = scan;
            input.u.ki.dwFlags = Native.KEYEVENTF_SCANCODE
                | (extended ? Native.KEYEVENTF_EXTENDEDKEY : 0)
                | (up ? Native.KEYEVENTF_KEYUP : 0);
            Native.SendInput(1, new Native.INPUT[] { input }, Marshal.SizeOf(typeof(Native.INPUT)));
        }

        private static void InjectMouseAbs(int nx, int ny)
        {
            Native.INPUT input = new Native.INPUT();
            input.type = Native.INPUT_MOUSE;
            input.u.mi.dx = nx;
            input.u.mi.dy = ny;
            input.u.mi.dwFlags = Native.MOUSEEVENTF_MOVE | Native.MOUSEEVENTF_ABSOLUTE;
            Native.SendInput(1, new Native.INPUT[] { input }, Marshal.SizeOf(typeof(Native.INPUT)));
        }

        private static void InjectButton(int btn, bool down)
        {
            Native.INPUT input = new Native.INPUT();
            input.type = Native.INPUT_MOUSE;
            switch (btn)
            {
                case 1:
                    input.u.mi.dwFlags = down ? Native.MOUSEEVENTF_LEFTDOWN : Native.MOUSEEVENTF_LEFTUP;
                    break;
                case 2:
                    input.u.mi.dwFlags = down ? Native.MOUSEEVENTF_RIGHTDOWN : Native.MOUSEEVENTF_RIGHTUP;
                    break;
                case 3:
                    input.u.mi.dwFlags = down ? Native.MOUSEEVENTF_MIDDLEDOWN : Native.MOUSEEVENTF_MIDDLEUP;
                    break;
                case 4:
                    input.u.mi.dwFlags = down ? Native.MOUSEEVENTF_XDOWN : Native.MOUSEEVENTF_XUP;
                    input.u.mi.mouseData = 1;
                    break;
                case 5:
                    input.u.mi.dwFlags = down ? Native.MOUSEEVENTF_XDOWN : Native.MOUSEEVENTF_XUP;
                    input.u.mi.mouseData = 2;
                    break;
                default:
                    return;
            }
            Native.SendInput(1, new Native.INPUT[] { input }, Marshal.SizeOf(typeof(Native.INPUT)));
        }

        private static void InjectWheel(short delta, bool horizontal)
        {
            Native.INPUT input = new Native.INPUT();
            input.type = Native.INPUT_MOUSE;
            input.u.mi.mouseData = unchecked((uint)(int)delta);
            input.u.mi.dwFlags = horizontal ? Native.MOUSEEVENTF_HWHEEL : Native.MOUSEEVENTF_WHEEL;
            Native.SendInput(1, new Native.INPUT[] { input }, Marshal.SizeOf(typeof(Native.INPUT)));
        }

        private void ReleaseAll()
        {
            for (int vk = 0; vk < 256; vk++)
            {
                if (keysDown[vk])
                {
                    keysDown[vk] = false;
                    InjectKey(keyScan[vk], keyExt[vk], true);
                }
            }
            for (int btn = 1; btn < buttonsDown.Length; btn++)
            {
                if (buttonsDown[btn])
                {
                    buttonsDown[btn] = false;
                    InjectButton(btn, false);
                }
            }
        }

        private void UpdateStats()
        {
            try
            {
                Process p = Process.GetCurrentProcess();
                p.Refresh();
                DateTime now = DateTime.UtcNow;
                TimeSpan cpu = p.TotalProcessorTime;
                double elapsed = (now - lastCpuSample).TotalMilliseconds;
                double cpuPercent = 0;
                if (elapsed > 0)
                {
                    double delta = (cpu - lastCpuTime).TotalMilliseconds;
                    cpuPercent = delta / (elapsed * Environment.ProcessorCount) * 100.0;
                }
                lastCpuSample = now;
                lastCpuTime = cpu;
                double mb = p.WorkingSet64 / 1048576.0;
                if (cpuPercent > cpuMax)
                {
                    cpuMax = cpuPercent;
                }
                if (mb > memMax)
                {
                    memMax = mb;
                }
                long k = Interlocked.Read(ref keyCount);
                long m = Interlocked.Read(ref mouseCount);
                lblStats.Text = string.Format("内存 {0:0.0} MB（峰值 {1:0.0}）  CPU {2:0.0}%（峰值 {3:0.0}%）  键盘 {4}  鼠标 {5}", mb, memMax, cpuPercent, cpuMax, k, m);
            }
            catch { }
        }
    }

    internal sealed class HostForm : Form
    {
        private sealed class OutFrame
        {
            public byte Type;
            public byte[] Payload;
            public int Seq;
            public int QueuedAt;
        }

        private TextBox txtIp;
        private TextBox txtPort;
        private Button btnConnect;
        private Button btnToggle;
        private Label lblStatus;
        private Label lblMode;
        private Label lblRtt;
        private ListBox lstLog;

        private volatile bool running = true;
        private volatile bool wantConnected;
        private volatile bool connected;
        private volatile NetworkStream stream;
        private volatile TcpClient client;
        private Thread netThread;
        private Thread senderThread;
        private string targetIp = "100.108.12.2";
        private int targetPort = 51234;
        private int screenW;
        private int screenH;
        private int lastPongAt;
        private int lastFailLogAt;
        private int rttMs = -1;
        private int rttMax;
        private int rttSpikes;
        private int lastSpikeLogAt;
        private int maxSendDelay;
        private int pingSentAt;

        private readonly object queueLock = new object();
        private readonly Queue<OutFrame> sendQueue = new Queue<OutFrame>();
        private readonly AutoResetEvent sendSignal = new AutoResetEvent(false);
        private int seqCounter;
        private int pendingX = -1;
        private int pendingY = -1;
        private int pendingMoveSeq;

        private Native.LowLevelProc kbProc;
        private Native.LowLevelProc msProc;
        private IntPtr kbHook = IntPtr.Zero;
        private IntPtr msHook = IntPtr.Zero;

        private volatile bool remoteActive;
        private int parkX;
        private int parkY;
        private Point savedCursor;
        private readonly bool[] keysDown = new bool[256];
        private bool lSwallowed;
        private double remoteX;
        private double remoteY;
        private int togglePending;

        private long keyCount;
        private long mouseCount;

        private System.Windows.Forms.Timer pingTimer;

        public HostForm()
        {
            Text = "InputBridge M0 验证 - 主机";
            ClientSize = new Size(620, 472);
            StartPosition = FormStartPosition.CenterScreen;
            MaximizeBox = false;
            Font = new Font("Microsoft YaHei UI", 9F);

            Label l1 = new Label();
            l1.Text = "辅机地址";
            l1.AutoSize = true;
            l1.Location = new Point(16, 18);

            txtIp = new TextBox();
            txtIp.Text = "100.108.12.2";
            txtIp.Location = new Point(88, 14);
            txtIp.Width = 150;

            Label l2 = new Label();
            l2.Text = "端口";
            l2.AutoSize = true;
            l2.Location = new Point(252, 18);

            txtPort = new TextBox();
            txtPort.Text = "51234";
            txtPort.Location = new Point(292, 14);
            txtPort.Width = 70;

            btnConnect = new Button();
            btnConnect.Text = "连接";
            btnConnect.Location = new Point(378, 12);
            btnConnect.Size = new Size(90, 26);
            btnConnect.Click += btnConnect_Click;

            lblStatus = new Label();
            lblStatus.Text = "未连接";
            lblStatus.AutoSize = true;
            lblStatus.Location = new Point(16, 54);
            lblStatus.ForeColor = Color.DimGray;

            lblMode = new Label();
            lblMode.Text = "当前模式：主机模式";
            lblMode.AutoSize = true;
            lblMode.Font = new Font("Microsoft YaHei UI", 11F, FontStyle.Bold);
            lblMode.Location = new Point(16, 86);
            lblMode.ForeColor = Color.DarkGreen;

            lblRtt = new Label();
            lblRtt.Text = "RTT -";
            lblRtt.AutoSize = true;
            lblRtt.Location = new Point(16, 112);

            btnToggle = new Button();
            btnToggle.Text = "切换控制权（鼠标 X1 后退键 / Ctrl+Alt+F9）";
            btnToggle.Location = new Point(16, 138);
            btnToggle.Size = new Size(470, 38);
            btnToggle.Click += delegate { RequestToggle(); };

            Label hint = new Label();
            hint.AutoSize = false;
            hint.Location = new Point(16, 184);
            hint.Size = new Size(588, 44);
            hint.Text = "用法：先连接 → 按鼠标 X1 或 Ctrl+Alt+F9 进入辅机模式 → 再按一次切回。\r\n主机两屏（内置屏 + 采集小窗）在主机模式下保持原生操作。";

            lstLog = new ListBox();
            lstLog.Location = new Point(16, 232);
            lstLog.Size = new Size(588, 224);
            lstLog.HorizontalScrollbar = true;

            Controls.Add(l1);
            Controls.Add(txtIp);
            Controls.Add(l2);
            Controls.Add(txtPort);
            Controls.Add(btnConnect);
            Controls.Add(lblStatus);
            Controls.Add(lblMode);
            Controls.Add(lblRtt);
            Controls.Add(btnToggle);
            Controls.Add(hint);
            Controls.Add(lstLog);

            Load += HostForm_Load;
            FormClosing += HostForm_FormClosing;
        }

        private void Ui(Action action)
        {
            try
            {
                if (!IsDisposed)
                {
                    BeginInvoke(action);
                }
            }
            catch { }
        }

        private void Log(string message)
        {
            string line = DateTime.Now.ToString("HH:mm:ss") + "  " + message;
            Ui(delegate
            {
                if (IsDisposed)
                {
                    return;
                }
                lstLog.Items.Add(line);
                if (lstLog.Items.Count > 300)
                {
                    lstLog.Items.RemoveAt(0);
                }
                lstLog.TopIndex = lstLog.Items.Count - 1;
            });
        }

        private void SetStatus(string text)
        {
            Ui(delegate
            {
                if (!IsDisposed)
                {
                    lblStatus.Text = text;
                }
            });
        }

        private void HostForm_Load(object sender, EventArgs e)
        {
            kbProc = KbHook;
            msProc = MsHook;
            IntPtr hMod = Native.GetModuleHandle(null);
            kbHook = Native.SetWindowsHookEx(Native.WH_KEYBOARD_LL, kbProc, hMod, 0);
            msHook = Native.SetWindowsHookEx(Native.WH_MOUSE_LL, msProc, hMod, 0);
            if (kbHook == IntPtr.Zero || msHook == IntPtr.Zero)
            {
                Log("Hook 安装失败: " + Marshal.GetLastWin32Error());
            }
            if (!Native.RegisterHotKey(Handle, Native.HOTKEY_ID, Native.MOD_CONTROL | Native.MOD_ALT, Native.VK_F9))
            {
                Log("热键 Ctrl+Alt+F9 注册失败（可能被占用），可用鼠标侧键或按钮切换");
            }

            senderThread = new Thread(SenderLoop);
            senderThread.IsBackground = true;
            senderThread.Start();

            pingTimer = new System.Windows.Forms.Timer();
            pingTimer.Interval = 1000;
            pingTimer.Tick += PingTimer_Tick;
            pingTimer.Start();

            StartConnect();
        }

        private void HostForm_FormClosing(object sender, FormClosingEventArgs e)
        {
            running = false;
            wantConnected = false;
            try { pingTimer.Stop(); } catch { }
            try { Native.UnregisterHotKey(Handle, Native.HOTKEY_ID); } catch { }
            try { if (kbHook != IntPtr.Zero) Native.UnhookWindowsHookEx(kbHook); } catch { }
            try { if (msHook != IntPtr.Zero) Native.UnhookWindowsHookEx(msHook); } catch { }
            try { if (client != null) client.Close(); } catch { }
            sendSignal.Set();
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0312 && m.WParam.ToInt32() == Native.HOTKEY_ID)
            {
                RequestToggle();
                return;
            }
            base.WndProc(ref m);
        }

        private void btnConnect_Click(object sender, EventArgs e)
        {
            if (wantConnected)
            {
                wantConnected = false;
                btnConnect.Text = "连接";
                try { if (client != null) client.Close(); } catch { }
            }
            else
            {
                StartConnect();
            }
        }

        private void StartConnect()
        {
            if (wantConnected)
            {
                return;
            }
            targetIp = txtIp.Text.Trim();
            int port;
            if (!int.TryParse(txtPort.Text.Trim(), out port) || port <= 0 || port > 65535)
            {
                Log("端口无效");
                return;
            }
            targetPort = port;
            wantConnected = true;
            btnConnect.Text = "断开";
            netThread = new Thread(NetLoop);
            netThread.IsBackground = true;
            netThread.Start();
            SetStatus("正在连接 " + targetIp + ":" + targetPort + " …");
        }

        private void NetLoop()
        {
            while (running && wantConnected)
            {
                TcpClient c = null;
                try
                {
                    c = new TcpClient();
                    c.NoDelay = true;
                    IAsyncResult ar = c.BeginConnect(targetIp, targetPort, null, null);
                    if (!ar.AsyncWaitHandle.WaitOne(3000))
                    {
                        c.Close();
                        throw new Exception("连接超时");
                    }
                    c.EndConnect(ar);
                    c.ReceiveTimeout = 3500;
                    NetworkStream ns = c.GetStream();

                    byte type;
                    byte[] payload;
                    if (!Proto.ReadFrame(ns, out type, out payload) || type != Proto.T_HELLO || payload == null || payload.Length < 8)
                    {
                        throw new Exception("未收到 HELLO");
                    }
                    screenW = Bytes.I32(payload, 0);
                    screenH = Bytes.I32(payload, 4);
                    client = c;
                    stream = ns;
                    connected = true;
                    lastPongAt = Environment.TickCount;
                    rttMs = -1;
                    rttMax = 0;
                    rttSpikes = 0;
                    maxSendDelay = 0;
                    SetStatus("已连接 " + targetIp + ":" + targetPort + "    辅机屏幕 " + screenW + "×" + screenH);
                    Log("已连接，辅机屏幕 " + screenW + "×" + screenH);

                    byte t;
                    byte[] p;
                    while (running && wantConnected && Proto.ReadFrame(ns, out t, out p))
                    {
                        if (t == Proto.T_PONG && p != null && p.Length >= 4)
                        {
                            int sent = Bytes.I32(p, 0);
                            int rtt = unchecked(Environment.TickCount - sent);
                            if (rtt < 0)
                            {
                                rtt = 0;
                            }
                            rttMs = rtt;
                            if (rtt > rttMax)
                            {
                                rttMax = rtt;
                            }
                            if (rtt > 100)
                            {
                                rttSpikes++;
                                if (unchecked(Environment.TickCount - lastSpikeLogAt) > 5000)
                                {
                                    lastSpikeLogAt = Environment.TickCount;
                                    Log("RTT 尖峰 " + rtt + " ms");
                                }
                            }
                            lastPongAt = Environment.TickCount;
                        }
                        else if (t == Proto.T_BYE)
                        {
                            break;
                        }
                    }
                }
                catch (Exception ex)
                {
                    if (running && wantConnected && unchecked(Environment.TickCount - lastFailLogAt) > 5000)
                    {
                        lastFailLogAt = Environment.TickCount;
                        Log("连接失败/断开: " + ex.Message);
                    }
                }
                finally
                {
                    connected = false;
                    stream = null;
                    try { if (c != null) c.Close(); } catch { }
                    client = null;
                    SetStatus("未连接");
                    if (remoteActive)
                    {
                        Ui(delegate
                        {
                            if (remoteActive)
                            {
                                ExitRemote("连接断开");
                            }
                        });
                    }
                }
                if (running && wantConnected)
                {
                    Thread.Sleep(2000);
                }
            }
        }

        private void SenderLoop()
        {
            Thread.CurrentThread.Priority = ThreadPriority.AboveNormal;
            while (running)
            {
                sendSignal.WaitOne(100);
                while (running)
                {
                    NetworkStream ns = stream;
                    if (ns == null)
                    {
                        lock (queueLock)
                        {
                            sendQueue.Clear();
                            pendingMoveSeq = 0;
                        }
                        break;
                    }

                    OutFrame frame = null;
                    bool isMove = false;
                    int mx = 0;
                    int my = 0;
                    lock (queueLock)
                    {
                        bool hasMove = pendingMoveSeq > 0;
                        if (hasMove && (sendQueue.Count == 0 || pendingMoveSeq < sendQueue.Peek().Seq))
                        {
                            isMove = true;
                            mx = pendingX;
                            my = pendingY;
                            pendingMoveSeq = 0;
                        }
                        else if (sendQueue.Count > 0)
                        {
                            frame = sendQueue.Dequeue();
                        }
                        else
                        {
                            break;
                        }
                    }

                    try
                    {
                        if (isMove)
                        {
                            byte[] mp = new byte[4];
                            Bytes.PutU16(mp, 0, (ushort)mx);
                            Bytes.PutU16(mp, 2, (ushort)my);
                            Proto.WriteFrame(ns, Proto.T_MOUSE_ABS, mp);
                        }
                        else
                        {
                            int delay = unchecked(Environment.TickCount - frame.QueuedAt);
                            if (delay > maxSendDelay)
                            {
                                maxSendDelay = delay;
                            }
                            Proto.WriteFrame(ns, frame.Type, frame.Payload);
                        }
                    }
                    catch (Exception ex)
                    {
                        Log("发送失败: " + ex.Message);
                        try { if (client != null) client.Close(); } catch { }
                        break;
                    }
                }
            }
        }

        private void Enqueue(byte type, byte[] payload)
        {
            OutFrame frame = new OutFrame();
            frame.Type = type;
            frame.Payload = payload;
            frame.QueuedAt = Environment.TickCount;
            lock (queueLock)
            {
                frame.Seq = ++seqCounter;
                sendQueue.Enqueue(frame);
            }
            sendSignal.Set();
        }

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
            Rectangle bounds = Screen.PrimaryScreen.Bounds;
            parkX = bounds.Left + bounds.Width / 2;
            parkY = bounds.Top + bounds.Height / 2;
            Native.SetCursorPos(parkX, parkY);

            for (int i = 0; i < keysDown.Length; i++)
            {
                keysDown[i] = false;
            }
            lSwallowed = false;
            remoteX = screenW / 2.0;
            remoteY = screenH / 2.0;

            Enqueue(Proto.T_RELEASE_ALL, new byte[0]);
            EnqueueMouseAbs();

            Native.UnregisterHotKey(Handle, Native.HOTKEY_ID);
            remoteActive = true;
            Log("进入辅机模式（鼠标 X1 / Ctrl+Alt+F9 切回）");
        }

        private void ExitRemote(string reason)
        {
            if (!remoteActive)
            {
                return;
            }
            remoteActive = false;
            Enqueue(Proto.T_RELEASE_ALL, new byte[0]);
            if (!Native.RegisterHotKey(Handle, Native.HOTKEY_ID, Native.MOD_CONTROL | Native.MOD_ALT, Native.VK_F9))
            {
                Log("切换热键重新注册失败");
            }
            Native.SetCursorPos(savedCursor.X, savedCursor.Y);
            Log("已切回主机模式（" + reason + "）");
        }

        private void EnqueueMouseAbs()
        {
            int nx = screenW > 1 ? (int)Math.Round(remoteX * 65535.0 / (screenW - 1)) : 0;
            int ny = screenH > 1 ? (int)Math.Round(remoteY * 65535.0 / (screenH - 1)) : 0;
            lock (queueLock)
            {
                pendingX = nx;
                pendingY = ny;
                pendingMoveSeq = ++seqCounter;
            }
            sendSignal.Set();
        }

        private void EnqueueButton(int button, bool down)
        {
            byte[] p = new byte[2];
            p[0] = (byte)button;
            p[1] = (byte)(down ? 1 : 0);
            Enqueue(Proto.T_MOUSE_BTN, p);
            Interlocked.Increment(ref mouseCount);
        }

        private void EnqueueWheel(short delta, bool horizontal)
        {
            byte[] p = new byte[3];
            p[0] = (byte)(delta & 0xFF);
            p[1] = (byte)((delta >> 8) & 0xFF);
            p[2] = (byte)(horizontal ? 1 : 0);
            Enqueue(Proto.T_WHEEL, p);
            Interlocked.Increment(ref mouseCount);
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
                    Interlocked.Increment(ref keyCount);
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
                        if (msg == Native.WM_XBUTTONDOWN && xbtn == 1 && connected)
                        {
                            RequestToggle();
                            return (IntPtr)1;
                        }
                        if (msg == Native.WM_XBUTTONUP && xbtn == 1 && connected)
                        {
                            return (IntPtr)1;
                        }
                    }
                    else
                    {
                        if (msg == Native.WM_XBUTTONDOWN && xbtn == 1)
                        {
                            RequestToggle();
                            return (IntPtr)1;
                        }
                        if (msg == Native.WM_XBUTTONUP && xbtn == 1)
                        {
                            return (IntPtr)1;
                        }

                        switch (msg)
                        {
                            case Native.WM_MOUSEMOVE:
                                {
                                    int dx = m.pt.X - parkX;
                                    int dy = m.pt.Y - parkY;
                                    if (dx != 0 || dy != 0)
                                    {
                                        remoteX += dx;
                                        remoteY += dy;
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
                                        Native.SetCursorPos(parkX, parkY);
                                        Interlocked.Increment(ref mouseCount);
                                    }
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
                                if (xbtn == 2)
                                {
                                    EnqueueButton(5, true);
                                }
                                return (IntPtr)1;
                            case Native.WM_XBUTTONUP:
                                if (xbtn == 2)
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

        private void PingTimer_Tick(object sender, EventArgs e)
        {
            if (connected)
            {
                pingSentAt = Environment.TickCount;
                Enqueue(Proto.T_PING, BitConverter.GetBytes(pingSentAt));
                int silent = unchecked(Environment.TickCount - lastPongAt);
                if (silent > 3000)
                {
                    Log("心跳超时，重连");
                    try { if (client != null) client.Close(); } catch { }
                }
            }
            else
            {
                rttMs = -1;
            }

            lblRtt.Text = rttMs >= 0
                ? string.Format("RTT {0} ms · 最大 {1} ms · 超过 100ms {2} 次 · 发送延迟最大 {3} ms", rttMs, rttMax, rttSpikes, maxSendDelay)
                : "RTT -";
            lblMode.Text = remoteActive ? "当前模式：辅机模式（键鼠已转发）" : "当前模式：主机模式";
            lblMode.ForeColor = remoteActive ? Color.Firebrick : Color.DarkGreen;
        }
    }

    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            bool agent = false;
            string exeName = Path.GetFileNameWithoutExtension(Application.ExecutablePath);
            if (exeName.IndexOf("Agent", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                agent = true;
            }
            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], "--agent", StringComparison.OrdinalIgnoreCase))
                {
                    agent = true;
                }
            }

            bool created;
            using (Mutex mutex = new Mutex(true, "InputBridgeSpike_" + (agent ? "Agent" : "Host"), out created))
            {
                if (!created)
                {
                    MessageBox.Show("InputBridge M0 已在运行。", "InputBridge");
                    return;
                }
                Native.SetProcessDPIAware();
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                if (agent)
                {
                    Application.Run(new AgentForm());
                }
                else
                {
                    Application.Run(new HostForm());
                }
            }
        }
    }
}
