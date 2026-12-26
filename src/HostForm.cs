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
        private static readonly object logFileLock = new object();

        private sealed class OutFrame
        {
            public byte Type;
            public byte[] Payload;
            public int Seq;
            public int QueuedAt;
        }

        private readonly HostConfig config;
        private double sensitivity;
        private int switchXButton;
        private string currentKey;

        private TextBox txtIp;
        private TextBox txtPort;
        private TextBox txtKey;
        private Button btnConnect;
        private Button btnToggle;
        private Label lblStatus;
        private Label lblMode;
        private Label lblRtt;
        private Label lblAgent;
        private ListBox lstLog;

        private volatile bool running = true;
        private volatile bool wantConnected;
        private volatile bool connected;
        private volatile NetworkStream stream;
        private volatile TcpClient client;
        private Thread netThread;
        private Thread senderThread;
        private int netEpoch;
        private string targetIp = "";
        private string configuredIp = "";
        private int targetPort = Proto.PORT;
        private int screenW;
        private int screenH;
        private int lastPongAt;
        private int lastFailLogAt;
        private int rttMs = -1;
        private int rttMax;
        private int rttSpikes;
        private int lastSpikeLogAt;
        private int maxSendDelay;
        private uint agentMemKB;
        private uint agentCpuPermille;
        private uint agentKeys;
        private uint agentMice;
        private volatile bool hasStats;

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
        private Point savedCursor;
        private int parkX;
        private int parkY;
        private readonly bool[] keysDown = new bool[256];
        private bool lSwallowed;
        private double remoteX;
        private double remoteY;
        private int togglePending;

        private System.Windows.Forms.Timer pingTimer;
        private ClipboardSync clipboard;
        private Rectangle captureBounds;
        private NotifyIcon trayIcon;
        private ContextMenuStrip trayMenu;
        private ToolStripMenuItem mnuToggle;
        private ToolStripMenuItem mnuClipboard;
        private Icon iconGreen;
        private Icon iconRed;
        private Icon iconGray;
        private bool exiting;
        private bool startMinimized;
        private bool loaded;
        private EventWaitHandle showEvent;
        private readonly AutoResetEvent reconnectSignal = new AutoResetEvent(false);
        private volatile string announcedIp;
        private bool autoSwitch;
        private int edgeDwellMs = 30;
        private string edgePosition = "left";
        private System.Windows.Forms.Timer edgeTimer;
        private int edgeDir;
        private int edgeSince;
        private int returnEdge;
        private int edgeCooldownUntil;
        private double pendingRemoteX = -1;
        private double pendingRemoteY = -1;
        private bool hasPendingHostCursor;
        private Point pendingHostCursor;
        private int remoteEnteredAt;

        public HostForm(HostConfig config, bool startMinimized)
        {
            this.config = config;
            this.startMinimized = startMinimized;
            autoSwitch = config.SwitchMode == "auto";
            edgeDwellMs = config.EdgeDwellMs;
            edgePosition = config.EdgePosition;
            sensitivity = config.Sensitivity;
            switchXButton = (config.Gesture == "x2") ? 2 : 1;
            currentKey = config.Key;

            Text = "InputBridge - 主机";
            ClientSize = new Size(620, 486);
            StartPosition = FormStartPosition.CenterScreen;
            MaximizeBox = false;
            Font = new Font("Microsoft YaHei UI", 9F);
            try
            {
                Icon appIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                if (appIcon != null)
                {
                    Icon = appIcon;
                }
            }
            catch { }

            Label l1 = new Label();
            l1.Text = "辅机地址";
            l1.AutoSize = true;
            l1.Location = new Point(16, 18);

            txtIp = new TextBox();
            txtIp.Text = config.Address;
            txtIp.Location = new Point(88, 14);
            txtIp.Width = 150;

            Label l2 = new Label();
            l2.Text = "端口";
            l2.AutoSize = true;
            l2.Location = new Point(252, 18);

            txtPort = new TextBox();
            txtPort.Text = config.Port.ToString();
            txtPort.Location = new Point(292, 14);
            txtPort.Width = 70;

            btnConnect = new Button();
            btnConnect.Text = "连接";
            btnConnect.Location = new Point(378, 12);
            btnConnect.Size = new Size(90, 26);
            btnConnect.Click += btnConnect_Click;

            Label l3 = new Label();
            l3.Text = "密钥";
            l3.AutoSize = true;
            l3.Location = new Point(16, 50);

            txtKey = new TextBox();
            txtKey.Text = config.Key;
            txtKey.Location = new Point(60, 46);
            txtKey.Width = 240;
            txtKey.UseSystemPasswordChar = true;
            txtKey.ReadOnly = true;
            txtKey.TabStop = false;
            txtKey.BackColor = SystemColors.Control;

            lblStatus = new Label();
            lblStatus.Text = "未连接";
            lblStatus.AutoSize = true;
            lblStatus.Location = new Point(16, 82);
            lblStatus.ForeColor = Color.DimGray;

            lblMode = new Label();
            lblMode.Text = "当前模式：主机模式";
            lblMode.AutoSize = true;
            lblMode.Font = new Font("Microsoft YaHei UI", 11F, FontStyle.Bold);
            lblMode.Location = new Point(16, 108);
            lblMode.ForeColor = Color.DarkGreen;

            lblRtt = new Label();
            lblRtt.Text = "RTT -";
            lblRtt.AutoSize = true;
            lblRtt.Location = new Point(16, 138);

            lblAgent = new Label();
            lblAgent.Text = "辅机：等待统计…";
            lblAgent.AutoSize = true;
            lblAgent.Location = new Point(16, 160);

            btnToggle = new Button();
            btnToggle.Text = "切换控制权（鼠标侧键 / Ctrl+Alt+F9）";
            btnToggle.Location = new Point(16, 188);
            btnToggle.Size = new Size(470, 38);
            btnToggle.Click += delegate { RequestToggle(); };

            Label hint = new Label();
            hint.AutoSize = false;
            hint.Location = new Point(16, 234);
            hint.Size = new Size(588, 40);
            hint.Text = "用法：先连接 → 按鼠标侧键或 Ctrl+Alt+F9 进入辅机模式 → 再按一次切回（可在“设置…”改为鼠标贴边自动切换）。\r\n主机两屏（内置屏 + 采集小窗）在主机模式下保持原生操作。";

            lstLog = new ListBox();
            lstLog.Location = new Point(16, 280);
            lstLog.Size = new Size(588, 190);
            lstLog.HorizontalScrollbar = true;

            Controls.Add(l1);
            Controls.Add(txtIp);
            Controls.Add(l2);
            Controls.Add(txtPort);
            Controls.Add(btnConnect);
            Controls.Add(l3);
            Controls.Add(txtKey);
            Controls.Add(lblStatus);
            Controls.Add(lblMode);
            Controls.Add(lblRtt);
            Controls.Add(lblAgent);
            Controls.Add(btnToggle);
            Controls.Add(hint);
            Controls.Add(lstLog);

            Load += HostForm_Load;
            FormClosing += HostForm_FormClosing;
            Shown += HostForm_Shown;
            InitializeTray();
        }

        private void InitializeTray()
        {
            iconGreen = MakeDotIcon(Color.FromArgb(46, 160, 67));
            iconRed = MakeDotIcon(Color.FromArgb(210, 60, 60));
            iconGray = MakeDotIcon(Color.FromArgb(140, 140, 140));
            trayMenu = new ContextMenuStrip();

            ToolStripMenuItem miShow = new ToolStripMenuItem("显示主窗口");
            miShow.Click += delegate { ShowFromTray(); };
            mnuToggle = new ToolStripMenuItem("切换到辅机");
            mnuToggle.Click += delegate { RequestToggle(); };
            mnuClipboard = new ToolStripMenuItem("同步剪贴板");
            mnuClipboard.Checked = config.SyncClipboard;
            mnuClipboard.Click += delegate { ToggleClipboard(); };
            ToolStripMenuItem miSettings = new ToolStripMenuItem("设置…");
            miSettings.Click += delegate { OpenSettings(); };
            ToolStripMenuItem miExit = new ToolStripMenuItem("退出");
            miExit.Click += delegate { exiting = true; Close(); };

            trayMenu.Items.Add(miShow);
            trayMenu.Items.Add(mnuToggle);
            trayMenu.Items.Add(mnuClipboard);
            trayMenu.Items.Add(new ToolStripSeparator());
            trayMenu.Items.Add(miSettings);
            trayMenu.Items.Add(new ToolStripSeparator());
            trayMenu.Items.Add(miExit);

            trayIcon = new NotifyIcon();
            trayIcon.Icon = iconGray;
            trayIcon.Text = "InputBridge";
            trayIcon.ContextMenuStrip = trayMenu;
            trayIcon.Visible = true;
            trayIcon.DoubleClick += delegate { ShowFromTray(); };
        }

        private static Icon MakeDotIcon(Color color)
        {
            return DotIcon.CreateIcon(color, 16);
        }

        private void HostForm_Shown(object sender, EventArgs e)
        {
            if (startMinimized)
            {
                HideToTray(false);
            }
        }

        private void ShowFromTray()
        {
            if (WindowState == FormWindowState.Minimized)
            {
                WindowState = FormWindowState.Normal;
            }
            Show();
            Activate();
            BringToFront();
        }

        private void HideToTray(bool balloon)
        {
            Hide();
            if (balloon && trayIcon != null)
            {
                try
                {
                    trayIcon.ShowBalloonTip(1500, "InputBridge", "已最小化到托盘，双击托盘图标可重新打开。", ToolTipIcon.None);
                }
                catch { }
            }
        }

        private void ToggleClipboard()
        {
            config.SyncClipboard = !config.SyncClipboard;
            config.Save();
            if (clipboard != null)
            {
                clipboard.Enabled = config.SyncClipboard;
            }
            if (mnuClipboard != null)
            {
                mnuClipboard.Checked = config.SyncClipboard;
            }
            Log("剪贴板同步：" + (config.SyncClipboard ? "开启" : "暂停"));
        }

        private void OpenSettings()
        {
            using (SettingsForm form = new SettingsForm(config))
            {
                if (form.ShowDialog(this) == DialogResult.OK)
                {
                    ApplyConfig();
                }
            }
        }

        private void ApplyConfig()
        {
            bool keyChanged = !string.Equals(currentKey, config.Key, StringComparison.Ordinal);
            currentKey = config.Key;
            txtKey.Text = config.Key;
            sensitivity = config.Sensitivity;
            switchXButton = (config.Gesture == "x2") ? 2 : 1;
            if (clipboard != null)
            {
                clipboard.Enabled = config.SyncClipboard;
            }
            if (mnuClipboard != null)
            {
                mnuClipboard.Checked = config.SyncClipboard;
            }
            StartupManager.SyncHost(config.AutoStart, Application.ExecutablePath);
            bool wasAuto = autoSwitch;
            autoSwitch = config.SwitchMode == "auto";
            edgeDwellMs = config.EdgeDwellMs;
            edgePosition = config.EdgePosition;
            if (edgeTimer != null)
            {
                if (autoSwitch)
                {
                    edgeCooldownUntil = unchecked(Environment.TickCount + 1500);
                    edgeTimer.Start();
                }
                else
                {
                    edgeTimer.Stop();
                }
            }
            if (wasAuto != autoSwitch)
            {
                Log("切换方式：" + (autoSwitch ? "自动（鼠标贴边）" : "手动（侧键 / Ctrl+Alt+F9）"));
            }
            if (keyChanged)
            {
                Log("密钥已更新；如正在连接请点“断开”再“连接”使新密钥生效");
            }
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
            try
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "InputBridge");
                Directory.CreateDirectory(dir);
                string file = Path.Combine(dir, "host.log");
                lock (logFileLock)
                {
                    FileInfo fi = new FileInfo(file);
                    if (fi.Exists && fi.Length > 512 * 1024)
                    {
                        try { File.Delete(file); } catch { }
                    }
                    File.AppendAllText(file, DateTime.Now.ToString("yyyy-MM-dd ") + line + "\r\n", Encoding.UTF8);
                }
            }
            catch { }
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
            msHook = Native.SetWindowsHookEx(Native.WH_MOUSE_LL, msProc, hMod, 0);
            if (msHook == IntPtr.Zero)
            {
                Log("Hook 安装失败: " + Marshal.GetLastWin32Error());
            }
            try
            {
                Native.RAWINPUTDEVICE[] rid = new Native.RAWINPUTDEVICE[1];
                rid[0].usUsagePage = 0x01;
                rid[0].usUsage = 0x02;
                rid[0].dwFlags = 0x00000100;
                rid[0].hwndTarget = Handle;
                bool rawOk = Native.RegisterRawInputDevices(rid, 1, (uint)Marshal.SizeOf(typeof(Native.RAWINPUTDEVICE)));
                if (!rawOk)
                {
                    Log("RawInput 注册失败: " + Marshal.GetLastWin32Error());
                }
            }
            catch { }
            if (!Native.RegisterHotKey(Handle, Native.HOTKEY_ID, Native.MOD_CONTROL | Native.MOD_ALT, Native.VK_F9))
            {
                Log("热键 Ctrl+Alt+F9 注册失败（可能被占用），可用鼠标侧键或按钮切换");
            }

            senderThread = new Thread(SenderLoop);
            senderThread.IsBackground = true;
            senderThread.Start();

            clipboard = new ClipboardSync(
                delegate(byte type, byte[] payload) { Enqueue(type, payload); },
                delegate(string msg) { Log(msg); });
            clipboard.Enabled = config.SyncClipboard;
            clipboard.FilePushAction = delegate(byte[] blob)
            {
                ThreadStart pushThread = delegate { PushFilesToAgent(blob); };
                Thread t = new Thread(pushThread);
                t.IsBackground = true;
                t.Start();
            };
            clipboard.FilePullAction = delegate(byte[] meta)
            {
                ThreadStart pullThread = delegate { PullFilesFromAgent(meta); };
                Thread t = new Thread(pullThread);
                t.IsBackground = true;
                t.Start();
            };
            clipboard.Start();
            Native.AddClipboardFormatListener(Handle);
            StartupManager.SyncHost(config.AutoStart, Application.ExecutablePath);

            captureBounds = Rectangle.Empty;
            Screen[] allScreens = Screen.AllScreens;
            for (int i = 0; i < allScreens.Length; i++)
            {
                if (!allScreens[i].Primary)
                {
                    captureBounds = allScreens[i].Bounds;
                    break;
                }
            }

            try
            {
                showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, "InputBridge_ShowHost");
                ThreadStart showLoop = delegate
                {
                    while (true)
                    {
                        try
                        {
                            showEvent.WaitOne();
                        }
                        catch
                        {
                            break;
                        }
                        Ui(delegate { ShowFromTray(); });
                    }
                };
                Thread showThread = new Thread(showLoop);
                showThread.IsBackground = true;
                showThread.Start();
            }
            catch { }

            pingTimer = new System.Windows.Forms.Timer();
            pingTimer.Interval = 1000;
            pingTimer.Tick += PingTimer_Tick;
            pingTimer.Start();

            edgeTimer = new System.Windows.Forms.Timer();
            edgeTimer.Interval = 10;
            edgeTimer.Tick += EdgeTimer_Tick;
            if (autoSwitch)
            {
                edgeCooldownUntil = unchecked(Environment.TickCount + 1500);
                edgeTimer.Start();
            }

            Thread announce = new Thread(AnnounceLoop);
            announce.IsBackground = true;
            announce.Priority = ThreadPriority.BelowNormal;
            announce.Start();

            loaded = true;
            StartConnect();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (loaded && clipboard != null)
            {
                Native.AddClipboardFormatListener(Handle);
                if (!remoteActive)
                {
                    Native.RegisterHotKey(Handle, Native.HOTKEY_ID, Native.MOD_CONTROL | Native.MOD_ALT, Native.VK_F9);
                }
            }
        }

        private void HostForm_FormClosing(object sender, FormClosingEventArgs e)
        {
            if (!exiting && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                HideToTray(true);
                return;
            }
            running = false;
            wantConnected = false;
            netEpoch++;
            config.Address = txtIp.Text.Trim();
            int port;
            if (int.TryParse(txtPort.Text.Trim(), out port))
            {
                config.Port = port;
            }
            config.Key = txtKey.Text;
            config.Save();

            try { pingTimer.Stop(); } catch { }
            try { if (clipboard != null) clipboard.Stop(); } catch { }
            try { Native.RemoveClipboardFormatListener(Handle); } catch { }
            try { Native.UnregisterHotKey(Handle, Native.HOTKEY_ID); } catch { }
            try { if (kbHook != IntPtr.Zero) Native.UnhookWindowsHookEx(kbHook); } catch { }
            try { if (msHook != IntPtr.Zero) Native.UnhookWindowsHookEx(msHook); } catch { }
            try { if (client != null) client.Close(); } catch { }
            try { if (trayIcon != null) { trayIcon.Visible = false; trayIcon.Dispose(); } } catch { }
            try { if (showEvent != null) showEvent.Close(); } catch { }
            try { if (iconGreen != null) iconGreen.Dispose(); } catch { }
            try { if (iconRed != null) iconRed.Dispose(); } catch { }
            try { if (iconGray != null) iconGray.Dispose(); } catch { }
            try { reconnectSignal.Set(); } catch { }
            sendSignal.Set();
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0312 && m.WParam.ToInt32() == Native.HOTKEY_ID)
            {
                RequestToggle();
                return;
            }
            if (m.Msg == 0x031D && clipboard != null)
            {
                clipboard.OnLocalClipboardChanged();
            }
            if (m.Msg == 0x00FF)
            {
                HandleRawInput(m.LParam);
            }
            base.WndProc(ref m);
        }

        private void btnConnect_Click(object sender, EventArgs e)
        {
            if (wantConnected)
            {
                wantConnected = false;
                netEpoch++;
                btnConnect.Text = "连接";
                try { if (client != null) client.Close(); } catch { }
            }
            else
            {
                StartConnect();
            }
        }

        private bool CollectConfig()
        {
            string ip = txtIp.Text.Trim();
            int port;
            if (ip.Length == 0)
            {
                Log("请先填写辅机地址（在“设置…”中查看辅机密钥）");
                return false;
            }
            if (!int.TryParse(txtPort.Text.Trim(), out port) || port <= 0 || port > 65535)
            {
                Log("端口无效");
                return false;
            }
            config.Address = ip;
            configuredIp = ip;
            config.Port = port;
            config.Key = txtKey.Text;
            config.Save();
            sensitivity = config.Sensitivity;
            switchXButton = (config.Gesture == "x2") ? 2 : 1;
            return true;
        }

        private void StartConnect()
        {
            if (wantConnected)
            {
                return;
            }
            if (!CollectConfig())
            {
                return;
            }
            targetIp = config.Address;
            configuredIp = config.Address;
            targetPort = config.Port;
            currentKey = config.Key;
            wantConnected = true;
            netEpoch++;
            int epoch = netEpoch;
            btnConnect.Text = "断开";
            ThreadStart netStart = delegate { NetLoop(epoch); };
            netThread = new Thread(netStart);
            netThread.IsBackground = true;
            netThread.Start();
            SetStatus("正在连接 " + targetIp + ":" + targetPort + " …");
        }

    }
}
