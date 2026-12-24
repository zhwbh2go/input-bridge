using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace InputBridgeUninstall
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            string installDirectory = AppDomain.CurrentDomain.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar);
            bool silent = false;
            bool removeConfig = false;
            foreach (string arg in args)
            {
                if (string.Equals(arg, "/silent", StringComparison.OrdinalIgnoreCase))
                {
                    silent = true;
                }
                if (string.Equals(arg, "/removeconfig", StringComparison.OrdinalIgnoreCase))
                {
                    removeConfig = true;
                }
            }

            if (!silent)
            {
                DialogResult answer = MessageBox.Show(
                    "确定要卸载 InputBridge 吗？",
                    "卸载 InputBridge",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question,
                    MessageBoxDefaultButton.Button2);
                if (answer != DialogResult.Yes)
                {
                    return;
                }
            }

            KillAppProcesses();

            RunHidden("schtasks.exe", "/Delete /TN \"InputBridge Agent\" /F");
            RunHidden("schtasks.exe", "/Delete /TN \"InputBridge Agent Watchdog\" /F");
            RunHidden("netsh.exe", "advfirewall firewall delete rule name=\"InputBridge Agent\"");
            RunHidden("netsh.exe", "advfirewall firewall delete rule name=\"InputBridge Discovery\"");
            RunHidden("netsh.exe", "advfirewall firewall delete rule name=\"InputBridge Program\"");
            string hidInstaller = Path.Combine(installDirectory, "install-interception.exe");
            if (File.Exists(hidInstaller))
            {
                RunHidden(hidInstaller, "/uninstall");
            }
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Run", true))
                {
                    if (key != null)
                    {
                        key.DeleteValue("InputBridge", false);
                    }
                }
            }
            catch { }

            DeleteFileSafe(Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                "InputBridge.lnk"));
            DeleteFileSafe(Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                "InputBridge.lnk"));
            DeleteFileSafe(Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                "卸载 InputBridge.lnk"));

            try
            {
                Registry.CurrentUser.DeleteSubKeyTree(
                    @"Software\Microsoft\Windows\CurrentVersion\Uninstall\InputBridge",
                    false);
            }
            catch { }

            if (!silent)
            {
                DialogResult keep = MessageBox.Show(
                    "是否保留配置文件？\r\n\r\n是：保留 host.ini / agent.ini\r\n否：一并删除",
                    "卸载 InputBridge",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question);
                removeConfig = (keep == DialogResult.No);
            }

            if (removeConfig)
            {
                DeleteDirectorySafe(Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "InputBridge"));
                DeleteDirectorySafe(Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                    "InputBridge"));
                DeleteDirectorySafe(Path.Combine(Path.GetTempPath(), "InputBridge"));
            }

            if (!silent)
            {
                MessageBox.Show(
                    "点击确定后，程序文件将自动清理。",
                    "卸载 InputBridge",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }

            try
            {
                ProcessStartInfo cleanup = new ProcessStartInfo();
                cleanup.FileName = "cmd.exe";
                cleanup.Arguments =
                    "/c ping 127.0.0.1 -n 3 > nul & rmdir /s /q \"" + installDirectory + "\"";
                cleanup.UseShellExecute = false;
                cleanup.CreateNoWindow = true;
                cleanup.WindowStyle = ProcessWindowStyle.Hidden;
                Process.Start(cleanup);
            }
            catch { }
        }

        private static void KillAppProcesses()
        {
            try
            {
                Process[] all = Process.GetProcesses();
                for (int i = 0; i < all.Length; i++)
                {
                    Process p = all[i];
                    try
                    {
                        string name = p.ProcessName;
                        if (name.Equals("InputBridge", StringComparison.OrdinalIgnoreCase)
                            || name.StartsWith("InputBridgeAgent", StringComparison.OrdinalIgnoreCase)
                            || name.StartsWith("InputBridgeSpikeAgent", StringComparison.OrdinalIgnoreCase))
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

        private static void RunHidden(string fileName, string arguments)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(fileName, arguments);
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.WindowStyle = ProcessWindowStyle.Hidden;
                using (Process p = Process.Start(psi))
                {
                    if (p != null)
                    {
                        p.WaitForExit(10000);
                    }
                }
            }
            catch { }
        }

        private static void DeleteFileSafe(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch { }
        }

        private static void DeleteDirectorySafe(string path)
        {
            try
            {
                if (Directory.Exists(path))
                {
                    Directory.Delete(path, true);
                }
            }
            catch { }
        }
    }
}
