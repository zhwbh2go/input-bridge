using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;

namespace InputBridge
{
    internal sealed class ClipboardSync
    {
        public const int MaxTextBytes = 512 * 1024;
        public const int MaxImageBytes = 16 * 1024 * 1024;

        private readonly Action<byte, byte[]> send;
        private readonly Action<string> log;
        private readonly AutoResetEvent signal = new AutoResetEvent(false);
        private readonly object gate = new object();
        private volatile bool running = true;
        public volatile bool Enabled = true;
        public bool AgentFileMode;
        public Action<byte[]> FilePushAction;
        public Action<byte[]> FilePullAction;
        private Thread worker;
        private ulong seq;
        private ulong lastSentHash;
        private bool hasLastSent;
        private ulong ignoreHash;
        private bool hasIgnore;

        public ClipboardSync(Action<byte, byte[]> send, Action<string> log)
        {
            this.send = send;
            this.log = log;
        }

        public void Start()
        {
            worker = new Thread(WorkerLoop);
            worker.IsBackground = true;
            worker.Priority = ThreadPriority.AboveNormal;
            worker.Start();
        }

        public void Stop()
        {
            running = false;
            signal.Set();
        }

        public void OnLocalClipboardChanged()
        {
            if (!Enabled)
            {
                return;
            }
            signal.Set();
        }

        public void OnRemoteFrame(byte type, byte[] payload)
        {
            if (!Enabled)
            {
                return;
            }
            if (type == Proto.T_CLIP_FILES_NOTIFY)
            {
                if (FilePullAction != null && payload != null)
                {
                    try { FilePullAction(payload); } catch { }
                }
                return;
            }
            if (payload == null || payload.Length <= 8)
            {
                return;
            }
            try
            {
                if (type == Proto.T_CLIP_TEXT)
                {
                    int len = payload.Length - 8;
                    if (len > MaxTextBytes)
                    {
                        return;
                    }
                    byte[] data = new byte[len];
                    Array.Copy(payload, 8, data, 0, len);
                    string text = Encoding.UTF8.GetString(data);
                    if (text.Length == 0)
                    {
                        return;
                    }
                    ulong h = Hash(1, data);
                    bool ok;
                    lock (gate)
                    {
                        ignoreHash = h;
                        hasIgnore = true;
                        ok = ClipboardNative.SetText(text);
                    }
                    log("收到剪贴板文字 " + len + " 字节，" + (ok ? "写入成功" : "写入失败"));
                }
                else if (type == Proto.T_CLIP_IMAGE)
                {
                    int len = payload.Length - 8;
                    if (len <= 0 || len > MaxImageBytes)
                    {
                        return;
                    }
                    byte[] png = new byte[len];
                    Array.Copy(payload, 8, png, 0, len);
                    ulong h = Hash(2, png);
                    bool ok;
                    lock (gate)
                    {
                        ignoreHash = h;
                        hasIgnore = true;
                        ok = ClipboardNative.SetPng(png);
                    }
                    log("收到剪贴板图片 " + len + " 字节，" + (ok ? "写入成功" : "写入失败"));
                }
            }
            catch { }
        }

        private void WorkerLoop()
        {
            while (running)
            {
                signal.WaitOne();
                if (!running)
                {
                    break;
                }
                if (!Enabled)
                {
                    continue;
                }
                Thread.Sleep(40);
                try
                {
                    ProcessLocalClipboard();
                }
                catch { }
            }
        }

        private void ProcessLocalClipboard()
        {
            byte sendType = 0;
            byte[] sendPayload = null;
            List<FileClipItem> fileItems = null;
            ulong fileBlobSeq = 0;
            lock (gate)
            {
                string[] filePaths = ClipboardNative.GetFiles();
                if (filePaths != null && filePaths.Length > 0)
                {
                    List<FileClipItem> items;
                    string reason;
                    if (!FileTransfer.TryBuildItems(filePaths, out items, out reason))
                    {
                        log("剪贴板文件已忽略：" + reason);
                        return;
                    }
                    ulong h = FileTransfer.HashItems(items);
                    if (!ShouldSendLocked(h))
                    {
                        return;
                    }
                    seq++;
                    if (AgentFileMode)
                    {
                        sendType = Proto.T_CLIP_FILES_NOTIFY;
                        sendPayload = FileTransfer.BuildMeta(items, seq);
                        fileItems = items;
                    }
                    else if (FilePushAction != null)
                    {
                        fileItems = items;
                        fileBlobSeq = seq;
                    }
                }
                else
                {
                    string text = ClipboardNative.GetText();
                    if (!string.IsNullOrEmpty(text))
                    {
                        byte[] data = Encoding.UTF8.GetBytes(text);
                        if (data.Length > MaxTextBytes)
                        {
                            log("剪贴板文字超过 512 KB，已忽略");
                            return;
                        }
                        ulong h = Hash(1, data);
                        if (!ShouldSendLocked(h))
                        {
                            return;
                        }
                        sendType = Proto.T_CLIP_TEXT;
                        sendPayload = new byte[8 + data.Length];
                        seq++;
                        PutU64(sendPayload, 0, seq);
                        Array.Copy(data, 0, sendPayload, 8, data.Length);
                    }
                    else
                    {
                        byte[] png = ClipboardNative.GetPng();
                        if (png == null || png.Length == 0)
                        {
                            return;
                        }
                        if (png.Length > MaxImageBytes)
                        {
                            log("剪贴板图片超过 16 MB，已忽略");
                            return;
                        }
                        ulong h = Hash(2, png);
                        if (!ShouldSendLocked(h))
                        {
                            return;
                        }
                        sendType = Proto.T_CLIP_IMAGE;
                        sendPayload = new byte[8 + png.Length];
                        seq++;
                        PutU64(sendPayload, 0, seq);
                        Array.Copy(png, 0, sendPayload, 8, png.Length);
                    }
                }
            }
            if (fileItems != null)
            {
                if (sendType == Proto.T_CLIP_FILES_NOTIFY && sendPayload != null)
                {
                    send(sendType, sendPayload);
                    log("发送文件列表（" + fileItems.Count + " 个，等待主机拉取）");
                }
                else if (FilePushAction != null)
                {
                    string error;
                    byte[] blob = FileTransfer.BuildBlob(fileItems, fileBlobSeq, out error);
                    if (blob == null)
                    {
                        log("发送文件失败：" + error);
                        return;
                    }
                    FilePushAction(blob);
                    log("发送剪贴板文件 " + fileItems.Count + " 个");
                }
                return;
            }
            if (sendPayload != null)
            {
                send(sendType, sendPayload);
                if (sendType == Proto.T_CLIP_TEXT)
                {
                    log("发送剪贴板文字 " + (sendPayload.Length - 8) + " 字节");
                }
                else
                {
                    log("发送剪贴板图片 " + (sendPayload.Length - 8) + " 字节");
                }
            }
        }

        public bool ApplyRemoteFiles(byte[] blob, string source, out string message)
        {
            message = "";
            if (!Enabled)
            {
                message = "剪贴板同步已暂停";
                return false;
            }
            try
            {
                int count;
                ulong h = FileTransfer.HashBlob(blob, out count);
                if (h == 0)
                {
                    message = "文件数据无效";
                    return false;
                }
                bool ok;
                string err;
                lock (gate)
                {
                    ignoreHash = h;
                    hasIgnore = true;
                    ok = FileTransfer.ApplyBlob(blob, out count, out err);
                    if (!ok)
                    {
                        hasIgnore = false;
                    }
                }
                if (ok)
                {
                    message = "已接收 " + count + " 个文件";
                    log("收到" + source + "文件 " + count + " 个，已写入剪贴板");
                }
                else
                {
                    message = err ?? "文件写入失败";
                    log("文件接收失败：" + message);
                }
                return ok;
            }
            catch (Exception ex)
            {
                message = ex.Message;
                return false;
            }
        }

        private bool ShouldSendLocked(ulong hash)
        {
            if (hasIgnore)
            {
                if (ignoreHash == hash)
                {
                    hasIgnore = false;
                    return false;
                }
                hasIgnore = false;
            }
            if (hasLastSent && lastSentHash == hash)
            {
                return false;
            }
            lastSentHash = hash;
            hasLastSent = true;
            return true;
        }

        private static ulong Hash(byte kind, byte[] data)
        {
            ulong h = 14695981039346656037UL;
            h ^= kind;
            h *= 1099511628211UL;
            for (int i = 0; i < data.Length; i++)
            {
                h ^= data[i];
                h *= 1099511628211UL;
            }
            return h;
        }

        private static void PutU64(byte[] b, int o, ulong v)
        {
            for (int i = 0; i < 8; i++)
            {
                b[o + i] = (byte)((v >> (8 * i)) & 0xFF);
            }
        }
    }
}
