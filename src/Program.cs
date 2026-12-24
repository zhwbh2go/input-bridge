using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace InputBridge
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            bool agent = false;
            bool minimized = false;
            string exeName = Path.GetFileNameWithoutExtension(Environment.GetCommandLineArgs()[0]);
            if (exeName.IndexOf("Agent", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                agent = true;
            }
            if (!agent)
            {
                try
                {
                    if (File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "agent.mode")))
                    {
                        agent = true;
                    }
                }
                catch { }
            }
            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], "--agent", StringComparison.OrdinalIgnoreCase))
                {
                    agent = true;
                }
                if (string.Equals(args[i], "--minimized", StringComparison.OrdinalIgnoreCase))
                {
                    minimized = true;
                }
            }

            bool created;
            using (Mutex mutex = new Mutex(true, "InputBridge_" + (agent ? "Agent" : "Host"), out created))
            {
                if (!created)
                {
                    if (agent)
                    {
                        return;
                    }
                    bool signaled = false;
                    try
                    {
                        using (EventWaitHandle showEvent = EventWaitHandle.OpenExisting("InputBridge_ShowHost"))
                        {
                            showEvent.Set();
                            signaled = true;
                        }
                    }
                    catch { }
                    if (!signaled)
                    {
                        ShowAlreadyRunning();
                    }
                    return;
                }
                if (agent)
                {
                    CleanupOldAgents();
                }
                Native.SetProcessDPIAware();
                if (agent)
                {
                    RunAgent();
                }
                else
                {
                    RunHost(minimized);
                }
            }
        }

        private static void ShowAlreadyRunning()
        {
            MessageBox.Show("InputBridge 已在运行。", "InputBridge");
        }

        private static void CleanupOldAgents()
        {
            try
            {
                int self = Process.GetCurrentProcess().Id;
                string myDir = "";
                try
                {
                    myDir = Path.GetDirectoryName(Process.GetCurrentProcess().MainModule.FileName);
                }
                catch { }
                Process[] all = Process.GetProcesses();
                for (int i = 0; i < all.Length; i++)
                {
                    Process p = all[i];
                    try
                    {
                        if (p.Id == self)
                        {
                            continue;
                        }
                        string name = p.ProcessName;
                        bool kill = false;
                        if (name.StartsWith("InputBridgeAgent", StringComparison.OrdinalIgnoreCase)
                            || name.StartsWith("InputBridgeSpikeAgent", StringComparison.OrdinalIgnoreCase))
                        {
                            kill = true;
                        }
                        else if (name.Equals("InputBridge", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(myDir))
                        {
                            try
                            {
                                string pth = p.MainModule.FileName;
                                if (!string.IsNullOrEmpty(pth)
                                    && string.Equals(Path.GetDirectoryName(pth), myDir, StringComparison.OrdinalIgnoreCase))
                                {
                                    kill = true;
                                }
                            }
                            catch { }
                        }
                        if (kill)
                        {
                            p.Kill();
                            p.WaitForExit(1500);
                        }
                    }
                    catch { }
                    finally
                    {
                        p.Dispose();
                    }
                }
            }
            catch { }
            Thread.Sleep(300);
        }

        private static void RunAgent()
        {
            AgentConfig cfg = AgentConfig.Load();
            new AgentApp(cfg).Run();
        }

        private static void RunHost(bool minimized)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            HostConfig cfg = HostConfig.Load();
            Application.Run(new HostForm(cfg, minimized));
        }
    }
}
