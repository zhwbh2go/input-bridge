using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace InputBridge
{
    internal sealed class AgentApp
    {
        private sealed class Frame
        {
            public byte Type;
            public byte[] Payload;
        }

        private readonly AgentConfig cfg;
        private readonly bool[] keysDown = new bool[256];
        private readonly ushort[] keyScan = new ushort[256];
        private readonly bool[] keyExt = new bool[256];
        private readonly bool[] buttonsDown = new bool[8];
        private readonly List<Frame> batch = new List<Frame>(256);
        private long keyCount;
        private long mouseCount;
        private readonly int screenW;
        private readonly int screenH;
        private DateTime lastCpuSample = DateTime.UtcNow;
        private TimeSpan lastCpuTime;
        private volatile NetworkStream stream;
        private readonly object sendLock = new object();
        private readonly ClipboardSync clipboard;
        private MessageWindow window;
        private OsdWindow osd;
        private volatile bool connected;
        private double lastMemMB;
        private double lastCpuPercent;
        private volatile bool remoteMode;
        private Native.LowLevelProc mouseHookProc;
        private IntPtr mouseHook = IntPtr.Zero;
        private int lastUnknownLogAt;
        private volatile bool tcpListening;
        private volatile bool fileListening;
        private volatile int tcpListenError;
        private volatile bool firewallOk;
        private static volatile bool isAdmin;
        private static volatile bool useHid;
        private static volatile int lastHidInputAt;
        private IntPtr iconGray;
        private IntPtr iconGreen;
        private IntPtr iconRed;
        private static readonly object logFileLock = new object();

        public AgentApp(AgentConfig cfg)
        {
            this.cfg = cfg;
            screenW = Native.GetSystemMetrics(Native.SM_CXSCREEN);
            screenH = Native.GetSystemMetrics(Native.SM_CYSCREEN);
            try
            {
                lastCpuTime = Process.GetCurrentProcess().TotalProcessorTime;
            }
            catch { }
            clipboard = new ClipboardSync(
                delegate(byte type, byte[] payload) { SendFrame(type, payload); },
                delegate(string msg) { SendLog(msg); });
            clipboard.AgentFileMode = true;
        }

        public void Run()
        {
            AgentLog("agent 启动 pid=" + Process.GetCurrentProcess().Id + " port=" + cfg.Port);
            try
            {
                using (WindowsIdentity id = WindowsIdentity.GetCurrent())
                {
                    isAdmin = new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
                }
            }
            catch { }
            Thread fw = new Thread(EnsureFirewall);
            fw.IsBackground = true;
            fw.Priority = ThreadPriority.BelowNormal;
            fw.Start();
            useHid = cfg.HidInput && HidOutput.Available;
            if (useHid)
            {
                AgentLog("输入后端：Interception 虚拟键鼠（锁屏可用）");
            }
            else
            {
                AgentLog(cfg.HidInput
                    ? "输入后端：SendInput（未检测到虚拟键鼠驱动，锁屏不可用）"
                    : "输入后端：SendInput（hidinput=0）");
            }
            try
            {
                Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.AboveNormal;
            }
            catch { }

            window = new MessageWindow(delegate { clipboard.OnLocalClipboardChanged(); }, "InputBridgeAgentWindow");
            window.Create();
            osd = new OsdWindow("InputBridgeOsdWindow");
            osd.Create();
            iconGray = DotIcon.CreateHIcon(Color.FromArgb(140, 140, 140), 16);
            iconGreen = DotIcon.CreateHIcon(Color.FromArgb(46, 160, 67), 16);
            iconRed = DotIcon.CreateHIcon(Color.FromArgb(210, 60, 60), 16);
            window.AddTray("InputBridge 辅机 · 等待主机连接", delegate { return GetStatusText(); }, iconGray);
            if (cfg.TouchClick)
            {
                mouseHookProc = MouseHookProc;
                window.SetHookRefresh(delegate { UpdateTouchHook(); });
            }
            clipboard.Start();

            Thread accept = new Thread(AcceptLoop);
            accept.IsBackground = true;
            accept.Priority = ThreadPriority.Highest;
            accept.Start();
            Thread fileAccept = new Thread(FileAcceptLoop);
            fileAccept.IsBackground = true;
            fileAccept.Priority = ThreadPriority.AboveNormal;
            fileAccept.Start();
            Thread discovery = new Thread(DiscoveryLoop);
            discovery.IsBackground = true;
            discovery.Priority = ThreadPriority.BelowNormal;
            discovery.Start();
            window.RunMessageLoop();
        }

        private void AcceptLoop()
        {
            while (true)
            {
                TcpListener listener = null;
                try
                {
                    listener = new TcpListener(IPAddress.Any, cfg.Port);
                    listener.Start();
                    tcpListening = true;
                    tcpListenError = 0;
                    AgentLog("输入端口已监听 " + cfg.Port);
                }
                catch (Exception ex)
                {
                    tcpListening = false;
                    tcpListenError = (ex is SocketException) ? ((SocketException)ex).ErrorCode : ex.HResult;
                    AgentLog("输入端口监听失败 " + cfg.Port + "：" + ex.Message + "，2 秒后重试");
                    Thread.Sleep(2000);
                    continue;
                }
                try
                {
                    while (true)
                    {
                        TcpClient c;
                        try
                        {
                            c = listener.AcceptTcpClient();
                        }
                        catch
                        {
                            break;
                        }
                        try
                        {
                            HandleClient(c);
                        }
                        catch { }
                        finally
                        {
                            stream = null;
                            connected = false;
                            remoteMode = false;
                            UpdateTrayIcon();
                            if (window != null)
                            {
                                window.PostHookRefresh();
                            }
                            ReleaseAll();
                            try { c.Close(); } catch { }
                            if (window != null)
                            {
                                window.UpdateTrayTip("InputBridge 辅机 · 等待主机连接");
                            }
                        }
                    }
                }
                catch { }
                finally
                {
                    tcpListening = false;
                    try { if (listener != null) listener.Stop(); } catch { }
                    Thread.Sleep(500);
                }
            }
        }

        private void HandleClient(TcpClient c)
        {
            c.NoDelay = true;
            c.ReceiveTimeout = 3000;
            NetworkStream ns = c.GetStream();

            if (!IsAllowedClient(c))
            {
                AgentLog("拒绝来源：" + SafeRemote(c));
                return;
            }

            byte[] nonce = new byte[16];
            using (RNGCryptoServiceProvider rng = new RNGCryptoServiceProvider())
            {
                rng.GetBytes(nonce);
            }
            byte[] hello = new byte[28];
            Bytes.PutI32(hello, 0, Proto.VERSION);
            Bytes.PutI32(hello, 4, screenW);
            Bytes.PutI32(hello, 8, screenH);
            Array.Copy(nonce, 0, hello, 12, 16);
            Proto.WriteFrame(ns, Proto.T_HELLO, hello);

            byte type;
            byte[] payload;
            if (!Proto.ReadFrame(ns, out type, out payload) || type != Proto.T_AUTH || payload == null)
            {
                return;
            }
            byte[] expected = Proto.ComputeAuth(cfg.Key, nonce);
            if (!Proto.FixedEquals(expected, payload))
            {
                AgentLog("鉴权失败：" + SafeRemote(c));
                return;
            }
            Proto.WriteFrame(ns, Proto.T_AUTH_OK, new byte[0]);
            stream = ns;
            connected = true;
            ResetState();
            UpdateTrayIcon();
            AgentLog("主机已连接：" + SafeRemote(c));
            SendLog("辅机端已就绪（协议 v" + Proto.VERSION + "）");

            int lastStatsAt = Environment.TickCount;
            int lastFrameAt = Environment.TickCount;
            SendStats();

            bool connOk = true;
            while (connOk)
            {
                if (c.Client.Poll(200000, SelectMode.SelectRead))
                {
                    if (c.Client.Available == 0)
                    {
                        break;
                    }
                    batch.Clear();
                    int guard = 0;
                    while (c.Client.Available > 0 && guard < 256)
                    {
                        if (!Proto.ReadFrame(ns, out type, out payload))
                        {
                            connOk = false;
                            break;
                        }
                        Frame f = new Frame();
                        f.Type = type;
                        f.Payload = payload;
                        batch.Add(f);
                        guard++;
                    }
                    if (!connOk)
                    {
                        break;
                    }
                    lastFrameAt = Environment.TickCount;
                    ProcessBatch();
                }

                int now = Environment.TickCount;
                if (unchecked(now - lastStatsAt) >= 2000)
                {
                    lastStatsAt = now;
                    SendStats();
                }
                if (unchecked(now - lastFrameAt) >= 3500)
                {
                    break;
                }
            }
        }

        private void ProcessBatch()
        {
            bool hasMove = false;
            int mx = 0;
            int my = 0;
            for (int i = 0; i < batch.Count; i++)
            {
                Frame f = batch[i];
                if (f.Type == Proto.T_MOUSE_ABS)
                {
                    if (f.Payload != null && f.Payload.Length >= 4)
                    {
                        mx = Bytes.U16(f.Payload, 0);
                        my = Bytes.U16(f.Payload, 2);
                        hasMove = true;
                    }
                }
                else
                {
                    if (hasMove)
                    {
                        InjectMouseAbs(mx, my);
                        hasMove = false;
                        Interlocked.Increment(ref mouseCount);
                    }
                    HandleFrame(f.Type, f.Payload);
                }
            }
            if (hasMove)
            {
                InjectMouseAbs(mx, my);
                Interlocked.Increment(ref mouseCount);
            }
        }

        private void HandleFrame(byte type, byte[] p)
        {
            switch (type)
            {
                case Proto.T_KEY:
                    if (p != null && p.Length >= 5)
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

                case Proto.T_MOUSE_BTN:
                    if (p != null && p.Length >= 2)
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
                    if (p != null && p.Length >= 3)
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
                    SendFrame(Proto.T_PONG, p);
                    break;

                case Proto.T_OSD:
                    if (p != null && p.Length > 0 && osd != null)
                    {
                        osd.Show(Encoding.UTF8.GetString(p), 1500);
                    }
                    break;

                case Proto.T_MODE:
                    if (p != null && p.Length >= 1)
                    {
                        remoteMode = p[0] != 0;
                        UpdateTrayIcon();
                        if (window != null)
                        {
                            window.PostHookRefresh();
                        }
                    }
                    break;

                case Proto.T_CLIP_TEXT:
                case Proto.T_CLIP_IMAGE:
                    clipboard.OnRemoteFrame(type, p);
                    break;

                case Proto.T_BYE:
                    throw new SocketException((int)SocketError.ConnectionReset);
            }
        }

        private bool IsAllowedClient(TcpClient c)
        {
            IPEndPoint ep = c.Client.RemoteEndPoint as IPEndPoint;
            if (ep == null)
            {
                return true;
            }
            IPAddress addr = ep.Address;
            if (IPAddress.IsLoopback(addr))
            {
                return true;
            }
            if (!string.IsNullOrEmpty(cfg.AllowHost))
            {
                string ip = addr.ToString();
                string[] parts = cfg.AllowHost.Split(new char[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i < parts.Length; i++)
                {
                    if (string.Equals(parts[i].Trim(), ip, StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }
            }
            return IsPrivateAddress(addr);
        }

        private static bool IsPrivateAddress(IPAddress addr)
        {
            if (addr.AddressFamily == AddressFamily.InterNetwork)
            {
                byte[] b = addr.GetAddressBytes();
                if (b[0] == 10)
                {
                    return true;
                }
                if (b[0] == 172 && b[1] >= 16 && b[1] <= 31)
                {
                    return true;
                }
                if (b[0] == 192 && b[1] == 168)
                {
                    return true;
                }
                if (b[0] == 169 && b[1] == 254)
                {
                    return true;
                }
                if (b[0] == 100 && b[1] >= 64 && b[1] <= 127)
                {
                    return true;
                }
                return false;
            }
            if (addr.AddressFamily == AddressFamily.InterNetworkV6)
            {
                byte[] b = addr.GetAddressBytes();
                if (addr.IsIPv6LinkLocal)
                {
                    return true;
                }
                if ((b[0] & 0xFE) == 0xFC)
                {
                    return true;
                }
                return false;
            }
            return false;
        }

        private void SendFrame(byte type, byte[] payload)
        {
            lock (sendLock)
            {
                NetworkStream ns = stream;
                if (ns == null)
                {
                    return;
                }
                try
                {
                    Proto.WriteFrame(ns, type, payload);
                }
                catch { }
            }
        }

        private void SendLog(string message)
        {
            AgentLog(message);
            try
            {
                SendFrame(Proto.T_AGENT_LOG, Encoding.UTF8.GetBytes(message));
            }
            catch { }
        }

        private void EnsureFirewall()
        {
            try
            {
                if (isAdmin)
                {
                    RunHidden("netsh.exe", "advfirewall firewall delete rule name=\"inputbridge.exe\"");
                }
                if (RunHidden("netsh.exe", "advfirewall firewall show rule name=\"InputBridge Agent\"") == 0)
                {
                    firewallOk = true;
                    return;
                }
                if (!isAdmin)
                {
                    AgentLog("防火墙规则缺失且当前非管理员，无法自动修复");
                    return;
                }
                AgentLog("防火墙规则缺失，正在自动修复");
                RunHidden("netsh.exe", "advfirewall firewall delete rule name=\"InputBridge Agent\"");
                RunHidden("netsh.exe", "advfirewall firewall delete rule name=\"InputBridge Discovery\"");
                RunHidden("netsh.exe", "advfirewall firewall delete rule name=\"InputBridge Program\"");
                RunHidden("netsh.exe", "advfirewall firewall add rule name=\"InputBridge Agent\" dir=in action=allow protocol=TCP localport="
                    + cfg.Port + "-" + (cfg.Port + 1) + " profile=any");
                RunHidden("netsh.exe", "advfirewall firewall add rule name=\"InputBridge Discovery\" dir=in action=allow protocol=UDP localport="
                    + (cfg.Port + 2) + " profile=any");
                string exe = Process.GetCurrentProcess().MainModule.FileName;
                RunHidden("netsh.exe", "advfirewall firewall add rule name=\"InputBridge Program\" dir=in action=allow program=\"" + exe + "\" profile=any enable=yes");
                firewallOk = RunHidden("netsh.exe", "advfirewall firewall show rule name=\"InputBridge Agent\"") == 0;
                AgentLog(firewallOk ? "防火墙规则已修复" : "防火墙规则修复失败");
            }
            catch { }
        }

        private static int RunHidden(string fileName, string arguments)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(fileName, arguments);
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.WindowStyle = ProcessWindowStyle.Hidden;
                using (Process p = Process.Start(psi))
                {
                    if (p == null || !p.WaitForExit(15000))
                    {
                        return -1;
                    }
                    return p.ExitCode;
                }
            }
            catch
            {
                return -1;
            }
        }

        private void AgentLog(string message)
        {
            try
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "InputBridge");
                Directory.CreateDirectory(dir);
                string file = Path.Combine(dir, "agent.log");
                lock (logFileLock)
                {
                    FileInfo fi = new FileInfo(file);
                    if (fi.Exists && fi.Length > 512 * 1024)
                    {
                        try { File.Delete(file); } catch { }
                    }
                    File.AppendAllText(file, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + message + "\r\n", Encoding.UTF8);
                }
            }
            catch { }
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

        private void SendStats()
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
                    cpuPercent = (cpu - lastCpuTime).TotalMilliseconds / (elapsed * Environment.ProcessorCount) * 100.0;
                }
                lastCpuSample = now;
                lastCpuTime = cpu;

                byte[] s = new byte[16];
                double memMB = p.WorkingSet64 / 1048576.0;
                lastMemMB = memMB;
                lastCpuPercent = Math.Max(0, cpuPercent);
                Bytes.PutU32(s, 0, (uint)(p.WorkingSet64 / 1024));
                int permille = (int)Math.Round(Math.Max(0, cpuPercent) * 10.0);
                Bytes.PutU32(s, 4, (uint)permille);
                Bytes.PutU32(s, 8, (uint)Interlocked.Read(ref keyCount));
                Bytes.PutU32(s, 12, (uint)Interlocked.Read(ref mouseCount));
                SendFrame(Proto.T_STATS, s);
                if (window != null)
                {
                    window.UpdateTrayTip(string.Format("InputBridge 辅机 · 已连接 · 内存 {0:0.0} MB · CPU {1:0.0}%", memMB, lastCpuPercent));
                }
            }
            catch { }
        }

        private void FileAcceptLoop()
        {
            while (true)
            {
                TcpListener listener = null;
                try
                {
                    listener = new TcpListener(IPAddress.Any, cfg.Port + 1);
                    listener.Start();
                    fileListening = true;
                    AgentLog("文件端口已监听 " + (cfg.Port + 1));
                }
                catch (Exception ex)
                {
                    fileListening = false;
                    AgentLog("文件端口监听失败 " + (cfg.Port + 1) + "：" + ex.Message + "，2 秒后重试");
                    Thread.Sleep(2000);
                    continue;
                }
                try
                {
                    while (true)
                    {
                        TcpClient c;
                        try
                        {
                            c = listener.AcceptTcpClient();
                        }
                        catch
                        {
                            break;
                        }
                        try
                        {
                            HandleFileClient(c);
                        }
                        catch { }
                        finally
                        {
                            try { c.Close(); } catch { }
                        }
                    }
                }
                catch { }
                finally
                {
                    fileListening = false;
                    try { if (listener != null) listener.Stop(); } catch { }
                    Thread.Sleep(500);
                }
            }
        }

        private void DiscoveryLoop()
        {
            UdpClient udp = null;
            try
            {
                udp = new UdpClient(new IPEndPoint(IPAddress.Any, cfg.Port + 2));
                udp.Client.ReceiveTimeout = 400;
            }
            catch
            {
                return;
            }
            int lastAnnounce = 0;
            try
            {
                while (true)
                {
                    int now = Environment.TickCount;
                    if (unchecked(now - lastAnnounce) >= 5000)
                    {
                        lastAnnounce = now;
                        try
                        {
                            byte[] announce = Encoding.ASCII.GetBytes("IBHERE " + Proto.VERSION);
                            List<IPAddress> targets = GetBroadcastAddresses();
                            for (int i = 0; i < targets.Count; i++)
                            {
                                try { udp.Send(announce, announce.Length, new IPEndPoint(targets[i], cfg.Port + 2)); } catch { }
                            }
                        }
                        catch { }
                    }
                    IPEndPoint remote = new IPEndPoint(IPAddress.Any, 0);
                    byte[] data;
                    try
                    {
                        data = udp.Receive(ref remote);
                    }
                    catch (SocketException ex)
                    {
                        if (ex.SocketErrorCode == SocketError.TimedOut || ex.SocketErrorCode == SocketError.WouldBlock)
                        {
                            continue;
                        }
                        break;
                    }
                    catch
                    {
                        break;
                    }
                    if (data == null || data.Length < 7)
                    {
                        continue;
                    }
                    string text = Encoding.ASCII.GetString(data);
                    if (!text.StartsWith("IBPROBE", StringComparison.Ordinal))
                    {
                        continue;
                    }
                    string replyText = "IBAGENT " + Proto.VERSION + " TCP=" + (tcpListening ? "1" : "0") + " PORT=" + cfg.Port
                        + " FW=" + (firewallOk ? "1" : "0") + " ADM=" + (isAdmin ? "1" : "0");
                    if (!tcpListening)
                    {
                        replyText += " ERR=" + tcpListenError;
                    }
                    byte[] reply = Encoding.ASCII.GetBytes(replyText);
                    try
                    {
                        udp.Send(reply, reply.Length, remote);
                    }
                    catch { }
                }
            }
            finally
            {
                try { udp.Close(); } catch { }
            }
        }

        private static List<IPAddress> GetBroadcastAddresses()
        {
            List<IPAddress> list = new List<IPAddress>();
            try
            {
                System.Net.NetworkInformation.NetworkInterface[] nics = System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces();
                for (int i = 0; i < nics.Length; i++)
                {
                    System.Net.NetworkInformation.NetworkInterface nic = nics[i];
                    if (nic.OperationalStatus != System.Net.NetworkInformation.OperationalStatus.Up)
                    {
                        continue;
                    }
                    if (nic.NetworkInterfaceType == System.Net.NetworkInformation.NetworkInterfaceType.Loopback)
                    {
                        continue;
                    }
                    System.Net.NetworkInformation.UnicastIPAddressInformationCollection addrs = nic.GetIPProperties().UnicastAddresses;
                    for (int j = 0; j < addrs.Count; j++)
                    {
                        System.Net.NetworkInformation.UnicastIPAddressInformation ua = addrs[j];
                        if (ua.Address.AddressFamily != AddressFamily.InterNetwork || ua.IPv4Mask == null)
                        {
                            continue;
                        }
                        byte[] ip = ua.Address.GetAddressBytes();
                        byte[] mask = ua.IPv4Mask.GetAddressBytes();
                        if (ip[0] == 127)
                        {
                            continue;
                        }
                        bool hasHost = false;
                        byte[] bcast = new byte[4];
                        for (int k = 0; k < 4; k++)
                        {
                            bcast[k] = (byte)(ip[k] | (byte)~mask[k]);
                            if (mask[k] != 255)
                            {
                                hasHost = true;
                            }
                        }
                        if (!hasHost)
                        {
                            continue;
                        }
                        IPAddress b = new IPAddress(bcast);
                        if (!list.Contains(b))
                        {
                            list.Add(b);
                        }
                    }
                }
            }
            catch { }
            if (!list.Contains(IPAddress.Broadcast))
            {
                list.Add(IPAddress.Broadcast);
            }
            return list;
        }

        private void HandleFileClient(TcpClient c)
        {
            c.NoDelay = true;
            c.ReceiveTimeout = 30000;
            if (!IsAllowedClient(c))
            {
                return;
            }
            NetworkStream ns = c.GetStream();
            byte[] nonce = new byte[16];
            using (RNGCryptoServiceProvider rng = new RNGCryptoServiceProvider())
            {
                rng.GetBytes(nonce);
            }
            byte[] hello = new byte[28];
            Bytes.PutI32(hello, 0, Proto.VERSION);
            Bytes.PutI32(hello, 4, screenW);
            Bytes.PutI32(hello, 8, screenH);
            Array.Copy(nonce, 0, hello, 12, 16);
            Proto.WriteFrame(ns, Proto.T_HELLO, hello);

            byte type;
            byte[] payload;
            if (!Proto.ReadFrame(ns, out type, out payload) || type != Proto.T_AUTH || payload == null)
            {
                return;
            }
            if (!Proto.FixedEquals(Proto.ComputeAuth(cfg.Key, nonce), payload))
            {
                return;
            }
            Proto.WriteFrame(ns, Proto.T_AUTH_OK, new byte[0]);
            if (!Proto.ReadFrame(ns, out type, out payload))
            {
                return;
            }
            if (type == Proto.T_FILE_PUSH && payload != null)
            {
                string message;
                bool ok = clipboard.ApplyRemoteFiles(payload, "主机", out message);
                SendFileResult(ns, ok, message);
            }
            else if (type == Proto.T_FILE_PULL)
            {
                string error;
                byte[] blob = FileTransfer.BuildBlobFromClipboard(0, out error);
                if (blob != null)
                {
                    Proto.WriteFrame(ns, Proto.T_FILE_DATA, blob);
                }
                else
                {
                    SendFileResult(ns, false, error ?? "剪贴板中没有文件");
                }
            }
        }

        private static void SendFileResult(NetworkStream ns, bool ok, string message)
        {
            byte[] text = Encoding.UTF8.GetBytes(message ?? "");
            byte[] payload = new byte[1 + text.Length];
            payload[0] = (byte)(ok ? 1 : 0);
            Array.Copy(text, 0, payload, 1, text.Length);
            Proto.WriteFrame(ns, Proto.T_FILE_RESULT, payload);
        }

        private void UpdateTouchHook()
        {
            bool need = cfg.TouchClick && remoteMode && mouseHookProc != null;
            if (need && mouseHook == IntPtr.Zero)
            {
                mouseHook = Native.SetWindowsHookEx(
                    Native.WH_MOUSE_LL,
                    mouseHookProc,
                    Native.GetModuleHandle(null),
                    0);
                if (mouseHook != IntPtr.Zero)
                {
                    AgentLog("触屏点击钩子已安装");
                }
            }
            else if (!need && mouseHook != IntPtr.Zero)
            {
                Native.UnhookWindowsHookEx(mouseHook);
                mouseHook = IntPtr.Zero;
                AgentLog("触屏点击钩子已卸载");
            }
        }

        private IntPtr MouseHookProc(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0 && remoteMode && wParam.ToInt32() == Native.WM_LBUTTONDOWN)
            {
                if (unchecked(Environment.TickCount - lastHidInputAt) < 150)
                {
                    return Native.CallNextHookEx(mouseHook, nCode, wParam, lParam);
                }
                Native.MSLLHOOKSTRUCT m = (Native.MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(Native.MSLLHOOKSTRUCT));
                if ((m.flags & Native.LLMHF_INJECTED) == 0)
                {
                    IntPtr hit = Native.WindowFromPoint(m.pt);
                    if (hit != IntPtr.Zero)
                    {
                        IntPtr root = Native.GetAncestor(hit, 2);
                        if (root == IntPtr.Zero)
                        {
                            root = hit;
                        }
                        if (IsCaptureWindow(root))
                        {
                            int nx;
                            int ny;
                            if (TryMapToClient(root, m.pt, out nx, out ny))
                            {
                                byte[] p = new byte[4];
                                Bytes.PutU16(p, 0, (ushort)nx);
                                Bytes.PutU16(p, 2, (ushort)ny);
                                SendFrame(Proto.T_TOUCH_HOST, p);
                                remoteMode = false;
                                return (IntPtr)1;
                            }
                        }
                        else if (unchecked(Environment.TickCount - lastUnknownLogAt) > 5000)
                        {
                            Native.RECT cr;
                            if (Native.GetClientRect(root, out cr))
                            {
                                int w = cr.Right - cr.Left;
                                int h = cr.Bottom - cr.Top;
                                if (w >= 480 && h >= 270)
                                {
                                    double ar = w / (double)h;
                                    if (ar >= 1.6 && ar <= 1.85)
                                    {
                                        string title;
                                        string cls;
                                        GetWindowTexts(root, out title, out cls);
                                        lastUnknownLogAt = Environment.TickCount;
                                        SendLog("触屏点击了未识别的 16:9 窗口：“" + title + "”" + (cls.Length > 0 ? " [" + cls + "]" : "") + "，若需点击回传请在 agent.ini 设置 capturetitle=");
                                    }
                                }
                            }
                        }
                    }
                }
            }
            return Native.CallNextHookEx(mouseHook, nCode, wParam, lParam);
        }

        private bool IsCaptureWindow(IntPtr hwnd)
        {
            string title;
            string cls;
            GetWindowTexts(hwnd, out title, out cls);
            string text = (title + " " + cls).ToLowerInvariant();
            if (!string.IsNullOrEmpty(cfg.CaptureTitle))
            {
                return text.IndexOf(cfg.CaptureTitle.ToLowerInvariant(), StringComparison.Ordinal) >= 0;
            }
            string[] keys = new string[]
            {
                "capture", "camera", "相机", "采集", "hdmi", "amcap", "uvc",
                "usb video", "usb2.0", "pc camera", "usb camera", "视频设备"
            };
            for (int i = 0; i < keys.Length; i++)
            {
                if (text.IndexOf(keys[i], StringComparison.Ordinal) >= 0)
                {
                    return true;
                }
            }
            return false;
        }

        private static void GetWindowTexts(IntPtr hwnd, out string title, out string cls)
        {
            StringBuilder t = new StringBuilder(512);
            Native.GetWindowTextW(hwnd, t, t.Capacity);
            StringBuilder c = new StringBuilder(256);
            Native.GetClassNameW(hwnd, c, c.Capacity);
            title = t.ToString();
            cls = c.ToString();
        }

        private static bool TryMapToClient(IntPtr hwnd, Native.POINT pt, out int nx, out int ny)
        {
            nx = 0;
            ny = 0;
            Native.RECT rc;
            if (!Native.GetClientRect(hwnd, out rc))
            {
                return false;
            }
            Native.POINT origin = new Native.POINT();
            if (!Native.ClientToScreen(hwnd, ref origin))
            {
                return false;
            }
            int cw = rc.Right - rc.Left;
            int ch = rc.Bottom - rc.Top;
            if (cw < 80 || ch < 60)
            {
                return false;
            }
            int rx = pt.X - origin.X;
            int ry = pt.Y - origin.Y;
            if (rx < 0 || ry < 0 || rx >= cw || ry >= ch)
            {
                return false;
            }
            const double aspect = 16.0 / 9.0;
            double vw;
            double vh;
            if (cw / (double)ch > aspect)
            {
                vh = ch;
                vw = vh * aspect;
            }
            else
            {
                vw = cw;
                vh = vw / aspect;
            }
            double ox = (cw - vw) / 2.0;
            double oy = (ch - vh) / 2.0;
            double px = rx - ox;
            double py = ry - oy;
            if (px < 0 || py < 0 || px > vw || py > vh)
            {
                return false;
            }
            nx = (int)Math.Round(px / vw * 65535.0);
            ny = (int)Math.Round(py / vh * 65535.0);
            if (nx < 0) nx = 0;
            if (nx > 65535) nx = 65535;
            if (ny < 0) ny = 0;
            if (ny > 65535) ny = 65535;
            return true;
        }

        private string GetStatusText()
        {
            string state = connected ? "已连接主机" : "等待主机连接";
            string listen = "输入端口 " + (tcpListening ? "监听中" : "未监听") + "，文件端口 " + (fileListening ? "监听中" : "未监听");
            return string.Format(
                "状态：{0}\r\n{3}\r\n内存：{1:0.0} MB\r\nCPU：{2:0.0}%\r\n密钥：{4}\r\n\r\n切换控制：主机鼠标侧键单击或 Ctrl+Alt+F9\r\n右键托盘图标可退出。",
                state,
                lastMemMB,
                lastCpuPercent,
                listen,
                cfg.Key);
        }

        private void UpdateTrayIcon()
        {
            if (window == null)
            {
                return;
            }
            if (!connected)
            {
                window.SetTrayIcon(iconGray);
            }
            else if (remoteMode)
            {
                window.SetTrayIcon(iconRed);
            }
            else
            {
                window.SetTrayIcon(iconGreen);
            }
        }

        private static string SafeRemote(TcpClient c)
        {
            try
            {
                return c.Client.RemoteEndPoint != null ? c.Client.RemoteEndPoint.ToString() : "";
            }
            catch
            {
                return "";
            }
        }

        private static void InjectKey(ushort scan, bool extended, bool up)
        {
            if (useHid && HidOutput.SendKey(scan, extended, up))
            {
                lastHidInputAt = Environment.TickCount;
                return;
            }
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
            if (useHid && HidOutput.SendMouseAbs(nx, ny))
            {
                lastHidInputAt = Environment.TickCount;
                return;
            }
            Native.INPUT input = new Native.INPUT();
            input.type = Native.INPUT_MOUSE;
            input.u.mi.dx = nx;
            input.u.mi.dy = ny;
            input.u.mi.dwFlags = Native.MOUSEEVENTF_MOVE | Native.MOUSEEVENTF_ABSOLUTE;
            Native.SendInput(1, new Native.INPUT[] { input }, Marshal.SizeOf(typeof(Native.INPUT)));
        }

        private static void InjectButton(int btn, bool down)
        {
            if (useHid && HidOutput.SendButton(btn, down))
            {
                lastHidInputAt = Environment.TickCount;
                return;
            }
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
            if (useHid && HidOutput.SendWheel(delta, horizontal))
            {
                lastHidInputAt = Environment.TickCount;
                return;
            }
            Native.INPUT input = new Native.INPUT();
            input.type = Native.INPUT_MOUSE;
            input.u.mi.mouseData = unchecked((uint)(int)delta);
            input.u.mi.dwFlags = horizontal ? Native.MOUSEEVENTF_HWHEEL : Native.MOUSEEVENTF_WHEEL;
            Native.SendInput(1, new Native.INPUT[] { input }, Marshal.SizeOf(typeof(Native.INPUT)));
        }
    }
}
