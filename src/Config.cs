using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace InputBridge
{
    internal sealed class HostConfig
    {
        public string Address = "";
        public int Port = Proto.PORT;
        public string Key = "";
        public string Gesture = "x1";
        public double Sensitivity = 1.0;
        public bool SyncClipboard = true;
        public bool AutoStart = true;
        public string LastLan = "";
        public string SwitchMode = "manual";
        public int EdgeDwellMs = 30;
        public string EdgePosition = "left";

        public static string FilePath
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "InputBridge",
                    "host.ini");
            }
        }

        public static HostConfig Load()
        {
            HostConfig c = new HostConfig();
            try
            {
                if (File.Exists(FilePath))
                {
                    string[] lines = File.ReadAllLines(FilePath, Encoding.UTF8);
                    for (int i = 0; i < lines.Length; i++)
                    {
                    string line = lines[i].Trim();
                    if (line.Length == 0 || line.StartsWith("#"))
                    {
                        continue;
                    }
                    int idx = line.IndexOf('=');
                    if (idx <= 0)
                    {
                        continue;
                    }
                    string k = line.Substring(0, idx).Trim().ToLowerInvariant();
                    string v = line.Substring(idx + 1).Trim();
                    if (k == "address")
                    {
                        c.Address = v;
                    }
                    else if (k == "port")
                    {
                        int p;
                        if (int.TryParse(v, out p))
                        {
                            c.Port = p;
                        }
                    }
                    else if (k == "key")
                    {
                        c.Key = v;
                    }
                    else if (k == "gesture")
                    {
                        c.Gesture = v.ToLowerInvariant();
                    }
                    else if (k == "sensitivity")
                    {
                        double d;
                        if (double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out d) && d > 0.1 && d < 5.0)
                        {
                            c.Sensitivity = d;
                        }
                    }
                    else if (k == "syncclipboard")
                    {
                        c.SyncClipboard = (v == "1" || v == "true");
                    }
                    else if (k == "autostart")
                    {
                        c.AutoStart = (v == "1" || v == "true");
                    }
                    else if (k == "lastlan")
                    {
                        c.LastLan = v;
                    }
                    else if (k == "switchmode")
                    {
                        c.SwitchMode = (v == "auto") ? "auto" : "manual";
                    }
                    else if (k == "edgedwell")
                    {
                        int d;
                        if (int.TryParse(v, out d) && d >= 10 && d <= 1000)
                        {
                            c.EdgeDwellMs = d;
                        }
                    }
                    else if (k == "edgeposition")
                    {
                        if (v == "right" || v == "top" || v == "bottom")
                        {
                            c.EdgePosition = v;
                        }
                        else
                        {
                            c.EdgePosition = "left";
                        }
                    }
                    }
                }
            }
            catch { }
            if (string.IsNullOrEmpty(c.Key))
            {
                c.Key = NewKey();
                c.Save();
            }
            if (c.Port == 51234)
            {
                c.Port = Proto.PORT;
            }
            return c;
        }

        public static string NewKey()
        {
            return Guid.NewGuid().ToString("N").Substring(0, 24);
        }

        public void Save()
        {
            try
            {
                string dir = Path.GetDirectoryName(FilePath);
                if (!Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("address=" + Address);
                sb.AppendLine("port=" + Port);
                sb.AppendLine("key=" + Key);
                sb.AppendLine("gesture=" + Gesture);
                sb.AppendLine("sensitivity=" + Sensitivity.ToString(CultureInfo.InvariantCulture));
                sb.AppendLine("syncclipboard=" + (SyncClipboard ? "1" : "0"));
                sb.AppendLine("autostart=" + (AutoStart ? "1" : "0"));
                sb.AppendLine("lastlan=" + LastLan);
                sb.AppendLine("switchmode=" + SwitchMode);
                sb.AppendLine("edgedwell=" + EdgeDwellMs);
                sb.AppendLine("edgeposition=" + EdgePosition);
                File.WriteAllText(FilePath, sb.ToString(), Encoding.UTF8);
            }
            catch { }
        }
    }

    internal sealed class AgentConfig
    {
        public int Port = Proto.PORT;
        public string Key = "";
        public string AllowHost = "";
        public string CaptureTitle = "";
        public bool TouchClick = true;
        public bool HidInput = true;

        public static string FilePath
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                    "InputBridge",
                    "agent.ini");
            }
        }

        public static AgentConfig Load()
        {
            AgentConfig c = new AgentConfig();
            try
            {
                if (File.Exists(FilePath))
                {
                    string[] lines = File.ReadAllLines(FilePath, Encoding.UTF8);
                    for (int i = 0; i < lines.Length; i++)
                    {
                    string line = lines[i].Trim();
                    if (line.Length == 0 || line.StartsWith("#"))
                    {
                        continue;
                    }
                    int idx = line.IndexOf('=');
                    if (idx <= 0)
                    {
                        continue;
                    }
                    string k = line.Substring(0, idx).Trim().ToLowerInvariant();
                    string v = line.Substring(idx + 1).Trim();
                    if (k == "port")
                    {
                        int p;
                        if (int.TryParse(v, out p))
                        {
                            c.Port = p;
                        }
                    }
                    else if (k == "key")
                    {
                        c.Key = v;
                    }
                    else if (k == "allowhost")
                    {
                        c.AllowHost = v;
                    }
                    else if (k == "capturetitle")
                    {
                        c.CaptureTitle = v;
                    }
                    else if (k == "touchclick")
                    {
                        c.TouchClick = (v == "1" || v == "true");
                    }
                    else if (k == "hidinput")
                    {
                        c.HidInput = (v == "1" || v == "true");
                    }
                    }
                }
            }
            catch { }
            if (string.IsNullOrEmpty(c.Key))
            {
                c.Key = HostConfig.NewKey();
                c.Save();
            }
            if (c.Port == 51234)
            {
                c.Port = Proto.PORT;
            }
            return c;
        }

        public void Save()
        {
            try
            {
                string dir = Path.GetDirectoryName(FilePath);
                if (!Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("port=" + Port);
                sb.AppendLine("key=" + Key);
                sb.AppendLine("allowhost=" + AllowHost);
                sb.AppendLine("# capturetitle=采集窗口标题关键词（可选）");
                sb.AppendLine("# touchclick=1（设为 0 关闭触屏小窗点击）");
                sb.AppendLine("# hidinput=1（设为 0 强制使用 SendInput）");
                File.WriteAllText(FilePath, sb.ToString(), Encoding.UTF8);
            }
            catch { }
        }
    }
}
