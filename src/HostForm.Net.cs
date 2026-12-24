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

        private void AnnounceLoop()
        {
            UdpClient udp = null;
            try
            {
                udp = new UdpClient();
                udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                udp.Client.Bind(new IPEndPoint(IPAddress.Any, Proto.PORT + 2));
                while (running)
                {
                    IPEndPoint remote = new IPEndPoint(IPAddress.Any, 0);
                    byte[] data;
                    try
                    {
                        data = udp.Receive(ref remote);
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
                    if (text.StartsWith("IBHERE", StringComparison.Ordinal) && IsPrivateAddress(remote.Address))
                    {
                        announcedIp = remote.Address.ToString();
                        reconnectSignal.Set();
                    }
                }
            }
            catch { }
            finally
            {
                try { if (udp != null) udp.Close(); } catch { }
            }
        }

        private static bool IsPrivateAddress(IPAddress addr)
        {
            if (addr == null)
            {
                return false;
            }
            if (IPAddress.IsLoopback(addr))
            {
                return true;
            }
            if (addr.AddressFamily != AddressFamily.InterNetwork)
            {
                return addr.AddressFamily == AddressFamily.InterNetworkV6;
            }
            byte[] b = addr.GetAddressBytes();
            return b[0] == 10
                || (b[0] == 172 && b[1] >= 16 && b[1] <= 31)
                || (b[0] == 192 && b[1] == 168)
                || (b[0] == 169 && b[1] == 254)
                || (b[0] == 100 && b[1] >= 64 && b[1] <= 127);
        }

        private void NetLoop(int epoch)
        {
            int attempt = 0;
            while (running && wantConnected && epoch == netEpoch)
            {
                TcpClient c = null;
                NetworkStream ns = null;
                try
                {
                    string discovered = announcedIp;
                    announcedIp = null;
                    if (string.IsNullOrEmpty(discovered))
                    {
                        discovered = DiscoverAgent(150);
                    }
                    List<string> candidates = new List<string>();
                    AddCandidate(candidates, discovered);
                    AddCandidate(candidates, config.LastLan);
                    AddCandidate(candidates, configuredIp);
                    string lastError = null;
                    string connectedIp = null;
                    int w;
                    int h;
                    if (!RaceConnect(candidates, epoch, out c, out ns, out w, out h, out connectedIp, out lastError))
                    {
                        throw new Exception(lastError ?? "无法连接");
                    }
                    screenW = w;
                    screenH = h;
                    targetIp = connectedIp;
                    attempt = 0;
                    if (connectedIp != configuredIp)
                    {
                        config.LastLan = connectedIp;
                        config.Save();
                    }

                    if (epoch != netEpoch)
                    {
                        c.Close();
                        return;
                    }
                    client = c;
                    stream = ns;
                    connected = true;
                    lastPongAt = Environment.TickCount;
                    rttMs = -1;
                    rttMax = 0;
                    rttSpikes = 0;
                    maxSendDelay = 0;
                    hasStats = false;
                    string via = connectedIp == configuredIp ? "" : "（局域网）";
                    SetStatus("已连接 " + connectedIp + ":" + targetPort + via + "    辅机屏幕 " + screenW + "×" + screenH);
                    Log("已连接 " + connectedIp + ":" + targetPort + via + "，辅机屏幕 " + screenW + "×" + screenH);

                    byte t;
                    byte[] p;
                    while (running && wantConnected && epoch == netEpoch && Proto.ReadFrame(ns, out t, out p))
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
                        else if (t == Proto.T_STATS && p != null && p.Length >= 16)
                        {
                            agentMemKB = Bytes.U32(p, 0);
                            agentCpuPermille = Bytes.U32(p, 4);
                            agentKeys = Bytes.U32(p, 8);
                            agentMice = Bytes.U32(p, 12);
                            hasStats = true;
                        }
                        else if (t == Proto.T_AGENT_LOG && p != null)
                        {
                            Log("辅机: " + Encoding.UTF8.GetString(p));
                        }
                        else if ((t == Proto.T_CLIP_TEXT || t == Proto.T_CLIP_IMAGE) && p != null)
                        {
                            if (clipboard != null)
                            {
                                clipboard.OnRemoteFrame(t, p);
                            }
                        }
                        else if (t == Proto.T_CLIP_FILES_NOTIFY && p != null)
                        {
                            if (clipboard != null)
                            {
                                clipboard.OnRemoteFrame(t, p);
                            }
                        }
                        else if (t == Proto.T_TOUCH_HOST && p != null && p.Length >= 4)
                        {
                            int tx = Bytes.U16(p, 0);
                            int ty = Bytes.U16(p, 2);
                            Ui(delegate { HandleTouchToHost(tx, ty); });
                        }
                        else if (t == Proto.T_BYE)
                        {
                            break;
                        }
                    }
                }
                catch (Exception ex)
                {
                    if (running && wantConnected && epoch == netEpoch && unchecked(Environment.TickCount - lastFailLogAt) > 5000)
                    {
                        lastFailLogAt = Environment.TickCount;
                        Log("连接失败/断开: " + ex.Message);
                    }
                }
                finally
                {
                    if (epoch == netEpoch)
                    {
                        connected = false;
                        stream = null;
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
                    try { if (c != null) c.Close(); } catch { }
                }
                if (running && wantConnected && epoch == netEpoch)
                {
                    int delay = attempt == 0 ? 300 : (attempt == 1 ? 500 : (attempt == 2 ? 1000 : 2000));
                    attempt++;
                    reconnectSignal.WaitOne(delay);
                }
            }
        }

        private bool RaceConnect(
            List<string> candidates,
            int epoch,
            out TcpClient c,
            out NetworkStream ns,
            out int w,
            out int h,
            out string winnerIp,
            out string lastError)
        {
            c = null;
            ns = null;
            w = 0;
            h = 0;
            winnerIp = null;
            lastError = null;
            TcpClient winC = null;
            NetworkStream winNs = null;
            int winW = 0;
            int winH = 0;
            string winIp = null;
            string firstError = null;
            object gate = new object();
            int remaining = candidates.Count;
            for (int i = 0; i < candidates.Count; i++)
            {
                string ip = candidates[i];
                ThreadStart worker = delegate
                {
                    TcpClient cc;
                    NetworkStream ss;
                    int ww;
                    int hh;
                    string err;
                    bool ok = TryOpenMainConnection(ip, epoch, 900, out cc, out ss, out ww, out hh, out err);
                    bool winner = false;
                    lock (gate)
                    {
                        if (ok && winC == null)
                        {
                            winC = cc;
                            winNs = ss;
                            winW = ww;
                            winH = hh;
                            winIp = ip;
                            winner = true;
                        }
                        else if (!ok && firstError == null)
                        {
                            firstError = err;
                        }
                        remaining--;
                        if (winC != null || remaining == 0)
                        {
                            Monitor.PulseAll(gate);
                        }
                    }
                    if (ok && !winner)
                    {
                        try { cc.Close(); } catch { }
                    }
                };
                Thread t = new Thread(worker);
                t.IsBackground = true;
                t.Start();
            }
            lock (gate)
            {
                int deadline = Environment.TickCount + 1300;
                while (winC == null && remaining > 0)
                {
                    int remain = deadline - Environment.TickCount;
                    if (remain <= 0 || !Monitor.Wait(gate, remain))
                    {
                        break;
                    }
                }
            }
            c = winC;
            ns = winNs;
            w = winW;
            h = winH;
            winnerIp = winIp;
            lastError = firstError;
            return winC != null;
        }

        private bool TryOpenMainConnection(string ip, int epoch, int timeoutMs, out TcpClient c, out NetworkStream ns, out int w, out int h, out string error)
        {
            c = null;
            ns = null;
            w = 0;
            h = 0;
            error = null;
            TcpClient client = null;
            try
            {
                client = new TcpClient();
                client.NoDelay = true;
                IAsyncResult ar = client.BeginConnect(ip, targetPort, null, null);
                if (!ar.AsyncWaitHandle.WaitOne(timeoutMs))
                {
                    client.Close();
                    error = "连接超时（" + ip + "）";
                    return false;
                }
                client.EndConnect(ar);
                client.ReceiveTimeout = 3500;
                NetworkStream s = client.GetStream();
                byte type;
                byte[] payload;
                if (!Proto.ReadFrame(s, out type, out payload) || type != Proto.T_HELLO || payload == null || payload.Length < 28)
                {
                    client.Close();
                    error = "未收到 HELLO（" + ip + "）";
                    return false;
                }
                int ver = Bytes.I32(payload, 0);
                if (ver != Proto.VERSION)
                {
                    client.Close();
                    error = "协议版本不一致（辅机 agent 版本过旧）";
                    return false;
                }
                w = Bytes.I32(payload, 4);
                h = Bytes.I32(payload, 8);
                byte[] nonce = new byte[16];
                Array.Copy(payload, 12, nonce, 0, 16);
                Proto.WriteFrame(s, Proto.T_AUTH, Proto.ComputeAuth(currentKey, nonce));
                if (!Proto.ReadFrame(s, out type, out payload) || type != Proto.T_AUTH_OK)
                {
                    client.Close();
                    error = "鉴权失败（主机与辅机密钥不一致）：请在辅机托盘右键“显示状态”查看密钥，再填入主机“设置…”";
                    return false;
                }
                if (epoch != netEpoch)
                {
                    client.Close();
                    error = "已取消";
                    return false;
                }
                c = client;
                ns = s;
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                try { if (client != null) client.Close(); } catch { }
                return false;
            }
        }

        private static void AddCandidate(List<string> list, string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return;
            }
            for (int i = 0; i < list.Count; i++)
            {
                if (string.Equals(list[i], value, StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }
            }
            list.Add(value);
        }

        private static List<IPAddress> GetBroadcastAddresses()
        {
            List<IPAddress> list = new List<IPAddress>();
            try
            {
                NetworkInterface[] nics = NetworkInterface.GetAllNetworkInterfaces();
                for (int i = 0; i < nics.Length; i++)
                {
                    NetworkInterface nic = nics[i];
                    if (nic.OperationalStatus != OperationalStatus.Up)
                    {
                        continue;
                    }
                    if (nic.NetworkInterfaceType == NetworkInterfaceType.Loopback)
                    {
                        continue;
                    }
                    UnicastIPAddressInformationCollection addrs = nic.GetIPProperties().UnicastAddresses;
                    for (int j = 0; j < addrs.Count; j++)
                    {
                        UnicastIPAddressInformation ua = addrs[j];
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

        private string DiscoverAgent(int timeoutMs)
        {
            UdpClient udp = null;
            try
            {
                udp = new UdpClient();
                udp.EnableBroadcast = true;
                byte[] probe = Encoding.ASCII.GetBytes("IBPROBE " + Proto.VERSION);
                int port = targetPort + 2;
                List<IPAddress> targets = GetBroadcastAddresses();
                for (int i = 0; i < targets.Count; i++)
                {
                    try
                    {
                        udp.Send(probe, probe.Length, new IPEndPoint(targets[i], port));
                    }
                    catch { }
                }
                int deadline = Environment.TickCount + timeoutMs;
                while (true)
                {
                    int remain = deadline - Environment.TickCount;
                    if (remain <= 0)
                    {
                        break;
                    }
                    udp.Client.ReceiveTimeout = remain;
                    IPEndPoint remote = new IPEndPoint(IPAddress.Any, 0);
                    byte[] data;
                    try
                    {
                        data = udp.Receive(ref remote);
                    }
                    catch
                    {
                        break;
                    }
                    if (data == null || data.Length < 8)
                    {
                        continue;
                    }
                    string text = Encoding.ASCII.GetString(data);
                    if (text.StartsWith("IBAGENT", StringComparison.Ordinal))
                    {
                        return remote.Address.ToString();
                    }
                }
            }
            catch { }
            finally
            {
                try { if (udp != null) udp.Close(); } catch { }
            }
            return null;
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
        }

        private void EnqueueWheel(short delta, bool horizontal)
        {
            byte[] p = new byte[3];
            p[0] = (byte)(delta & 0xFF);
            p[1] = (byte)((delta >> 8) & 0xFF);
            p[2] = (byte)(horizontal ? 1 : 0);
            Enqueue(Proto.T_WHEEL, p);
        }

        private bool OpenFileConnection(out TcpClient c, out NetworkStream ns)
        {
            c = null;
            ns = null;
            try
            {
                TcpClient client = new TcpClient();
                client.NoDelay = true;
                IAsyncResult ar = client.BeginConnect(targetIp, targetPort + 1, null, null);
                if (!ar.AsyncWaitHandle.WaitOne(3000))
                {
                    client.Close();
                    Log("文件通道连接超时");
                    return false;
                }
                client.EndConnect(ar);
                client.ReceiveTimeout = 30000;
                NetworkStream nsLocal = client.GetStream();
                byte type;
                byte[] p;
                if (!Proto.ReadFrame(nsLocal, out type, out p) || type != Proto.T_HELLO || p == null || p.Length < 28)
                {
                    client.Close();
                    Log("文件通道握手失败");
                    return false;
                }
                if (Bytes.I32(p, 0) != Proto.VERSION)
                {
                    client.Close();
                    Log("文件通道协议版本不一致");
                    return false;
                }
                byte[] nonce = new byte[16];
                Array.Copy(p, 12, nonce, 0, 16);
                Proto.WriteFrame(nsLocal, Proto.T_AUTH, Proto.ComputeAuth(currentKey, nonce));
                if (!Proto.ReadFrame(nsLocal, out type, out p) || type != Proto.T_AUTH_OK)
                {
                    client.Close();
                    Log("文件通道鉴权失败");
                    return false;
                }
                c = client;
                ns = nsLocal;
                return true;
            }
            catch (Exception ex)
            {
                Log("文件通道连接失败: " + ex.Message);
                try { if (c != null) c.Close(); } catch { }
                c = null;
                ns = null;
                return false;
            }
        }

        private void PushFilesToAgent(byte[] blob)
        {
            TcpClient c;
            NetworkStream ns;
            if (!OpenFileConnection(out c, out ns))
            {
                return;
            }
            using (c)
            {
                try
                {
                    Proto.WriteFrame(ns, Proto.T_FILE_PUSH, blob);
                    byte type;
                    byte[] p;
                    bool ok = false;
                    string message = "";
                    if (Proto.ReadFrame(ns, out type, out p) && type == Proto.T_FILE_RESULT && p != null && p.Length >= 1)
                    {
                        ok = p[0] != 0;
                        if (p.Length > 1)
                        {
                            message = Encoding.UTF8.GetString(p, 1, p.Length - 1);
                        }
                    }
                    Log("文件发送到辅机：" + (ok ? "成功" : "失败") + (message.Length > 0 ? "（" + message + "）" : ""));
                }
                catch (Exception ex)
                {
                    Log("文件发送到辅机失败: " + ex.Message);
                }
            }
        }

        private void PullFilesFromAgent(byte[] meta)
        {
            string summary = DescribeFileMeta(meta);
            if (summary.Length > 0)
            {
                Log("辅机复制了文件：" + summary + "，正在拉取…");
            }
            TcpClient c;
            NetworkStream ns;
            if (!OpenFileConnection(out c, out ns))
            {
                return;
            }
            using (c)
            {
                try
                {
                    Proto.WriteFrame(ns, Proto.T_FILE_PULL, new byte[0]);
                    byte type;
                    byte[] p;
                    bool got = Proto.ReadFrame(ns, out type, out p) && p != null;
                    if (got && type == Proto.T_FILE_DATA)
                    {
                        string message;
                        bool ok = clipboard.ApplyRemoteFiles(p, "辅机", out message);
                        Log("接收辅机文件：" + (ok ? "成功" : "失败") + "（" + message + "）");
                    }
                    else if (got && type == Proto.T_FILE_RESULT && p.Length >= 1)
                    {
                        string message = p.Length > 1 ? Encoding.UTF8.GetString(p, 1, p.Length - 1) : "";
                        Log("辅机未能提供文件：" + message);
                    }
                    else
                    {
                        Log("拉取辅机文件失败");
                    }
                }
                catch (Exception ex)
                {
                    Log("拉取辅机文件失败: " + ex.Message);
                }
            }
        }

        private static string DescribeFileMeta(byte[] meta)
        {
            List<FileClipItem> items;
            ulong seq;
            if (!FileTransfer.TryParseMeta(meta, out items, out seq))
            {
                return "";
            }
            long total = 0;
            for (int i = 0; i < items.Count; i++)
            {
                total += items[i].Size;
            }
            return string.Format("{0} 个，共 {1:0.0} MB", items.Count, total / 1048576.0);
        }

        private void PingTimer_Tick(object sender, EventArgs e)
        {
            if (connected)
            {
                int pingSentAt = Environment.TickCount;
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
            lblAgent.Text = hasStats
                ? string.Format("辅机：内存 {0:0.0} MB · CPU {1:0.0}% · 键盘 {2} · 鼠标 {3}", agentMemKB / 1024.0, agentCpuPermille / 10.0, agentKeys, agentMice)
                : "辅机：等待统计…";
            lblMode.Text = remoteActive ? "当前模式：辅机模式（键鼠已转发）" : "当前模式：主机模式";
            lblMode.ForeColor = remoteActive ? Color.Firebrick : Color.DarkGreen;

            if (trayIcon != null)
            {
                trayIcon.Icon = remoteActive ? iconRed : (connected ? iconGreen : iconGray);
                string tip = remoteActive ? "InputBridge · 辅机模式" : (connected ? "InputBridge · 已连接" : "InputBridge · 未连接");
                if (trayIcon.Text != tip)
                {
                    trayIcon.Text = tip;
                }
            }
            if (mnuToggle != null)
            {
                string toggleText = remoteActive ? "切回主机" : "切换到辅机";
                if (mnuToggle.Text != toggleText)
                {
                    mnuToggle.Text = toggleText;
                }
            }
        }

    }
}

