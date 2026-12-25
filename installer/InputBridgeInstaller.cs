using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace InputBridgeSetup
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            bool silent = HasArg(args, "/silent");
            string role = GetArg(args, "/role=", "host").ToLowerInvariant();
            if (role != "agent")
            {
                role = "host";
            }
            bool desktop = !HasArg(args, "/nodesktop");
            bool startMenu = !HasArg(args, "/nostartmenu");
            bool launch = !HasArg(args, "/nolaunch");
            bool cleanup = !HasArg(args, "/nocleanup");
            bool hid = HasArg(args, "/hid=1") || (role == "agent" && !HasArg(args, "/hid=0"));
            string directory = GetArg(args, "/dir=", null);

            if (silent)
            {
                try
                {
                    InstallerEngine.Install(role, desktop, startMenu, launch, cleanup, hid, directory, null);
                    return 0;
                }
                catch
                {
                    return 1;
                }
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new InstallerForm(role, desktop, startMenu, launch, cleanup, directory));
            return 0;
        }

        private static bool HasArg(string[] args, string value)
        {
            foreach (string arg in args)
            {
                if (string.Equals(arg, value, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        private static string GetArg(string[] args, string prefix, string defaultValue)
        {
            foreach (string arg in args)
            {
                if (arg.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    return arg.Substring(prefix.Length).Trim('"');
                }
            }
            return defaultValue;
        }
    }

    internal sealed class InstallerForm : Form
    {
        private readonly string initialDirectory;
        private RadioButton rbHost;
        private RadioButton rbAgent;
        private CheckBox desktopCheck;
        private CheckBox startMenuCheck;
        private CheckBox cleanupCheck;
        private CheckBox hidCheck;
        private CheckBox launchCheck;
        private Label statusLabel;
        private Label roleNote;
        private Button installButton;
        private Button cancelButton;

        public InstallerForm(string role, bool desktop, bool startMenu, bool launch, bool cleanup, string directory)
        {
            initialDirectory = directory;
            BuildUi(role, desktop, startMenu, launch, cleanup);
        }

        private void BuildUi(string role, bool desktop, bool startMenu, bool launch, bool cleanup)
        {
            Text = "InputBridge 安装程序";
            ClientSize = new Size(620, 478);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.FromArgb(245, 247, 251);
            Font = new Font("Microsoft YaHei UI", 9F);

            Panel header = new Panel();
            header.BackColor = Color.FromArgb(17, 24, 39);
            header.Dock = DockStyle.Top;
            header.Height = 76;
            Controls.Add(header);

            Label title = new Label();
            title.Text = "InputBridge";
            title.ForeColor = Color.White;
            title.Font = new Font("Microsoft YaHei UI", 16F, FontStyle.Bold);
            title.AutoSize = true;
            title.Location = new Point(22, 12);
            header.Controls.Add(title);

            Label subtitle = new Label();
            subtitle.Text = "一套键鼠控制两台 Windows · 剪贴板同步 · 开机自启动";
            subtitle.ForeColor = Color.FromArgb(148, 163, 184);
            subtitle.AutoSize = true;
            subtitle.Location = new Point(24, 47);
            header.Controls.Add(subtitle);

            Label destination = new Label();
            destination.Text = "安装位置：" + InstallerEngine.ResolveDestination(initialDirectory);
            destination.AutoEllipsis = true;
            destination.Location = new Point(24, 92);
            destination.Size = new Size(570, 22);
            destination.ForeColor = Color.FromArgb(30, 41, 59);
            Controls.Add(destination);

            Label roleLabel = new Label();
            roleLabel.Text = "选择这台电脑的角色：";
            roleLabel.AutoSize = true;
            roleLabel.Location = new Point(24, 126);
            Controls.Add(roleLabel);

            rbHost = new RadioButton();
            rbHost.Text = "主机（键鼠所在电脑，自动连接辅机）";
            rbHost.AutoSize = true;
            rbHost.Location = new Point(24, 152);
            rbHost.Checked = role != "agent";
            rbHost.CheckedChanged += delegate { UpdateRoleNote(); };
            Controls.Add(rbHost);

            rbAgent = new RadioButton();
            rbAgent.Text = "辅机（被控制的电脑，创建最高权限自启动与防火墙规则）";
            rbAgent.AutoSize = true;
            rbAgent.Location = new Point(24, 178);
            rbAgent.Checked = role == "agent";
            rbAgent.CheckedChanged += delegate { UpdateRoleNote(); };
            Controls.Add(rbAgent);

            roleNote = new Label();
            roleNote.AutoSize = false;
            roleNote.Location = new Point(24, 208);
            roleNote.Size = new Size(570, 40);
            roleNote.ForeColor = Color.FromArgb(100, 116, 139);
            Controls.Add(roleNote);

            desktopCheck = MakeCheck("创建桌面快捷方式", 256, desktop);
            startMenuCheck = MakeCheck("创建开始菜单快捷方式", 282, startMenu);
            cleanupCheck = MakeCheck("清理旧的测试文件（InputBridgeSpike*.exe、InputBridgeAgent*.exe）", 308, cleanup);
            hidCheck = MakeCheck("安装虚拟键鼠驱动（锁屏可用，需重启辅机；LGPL 开源驱动 Interception）", 334, role == "agent");
            launchCheck = MakeCheck("安装完成后立即启动", 360, launch);

            statusLabel = new Label();
            statusLabel.Text = "准备就绪";
            statusLabel.Location = new Point(24, 398);
            statusLabel.Size = new Size(570, 22);
            statusLabel.ForeColor = Color.FromArgb(100, 116, 139);
            Controls.Add(statusLabel);

            installButton = new Button();
            installButton.Text = "安装";
            installButton.Location = new Point(408, 430);
            installButton.Size = new Size(88, 32);
            installButton.Click += delegate { DoInstall(); };
            Controls.Add(installButton);

            cancelButton = new Button();
            cancelButton.Text = "取消";
            cancelButton.Location = new Point(506, 430);
            cancelButton.Size = new Size(88, 32);
            cancelButton.Click += delegate { Close(); };
            Controls.Add(cancelButton);

            AcceptButton = installButton;
            CancelButton = cancelButton;
            UpdateRoleNote();
        }

        private CheckBox MakeCheck(string text, int y, bool value)
        {
            CheckBox check = new CheckBox();
            check.Text = text;
            check.AutoSize = true;
            check.Location = new Point(24, y);
            check.Checked = value;
            Controls.Add(check);
            return check;
        }

        private void UpdateRoleNote()
        {
            if (rbAgent.Checked)
            {
                roleNote.Text = "辅机：创建“登录时触发、最高权限”的计划任务（不弹 UAC），放行 TCP 45321-45322 / UDP 45323，并在托盘常驻。";
            }
            else
            {
                roleNote.Text = "主机：写入当前用户启动项（登录后以托盘方式启动），并负责连接辅机。";
            }
        }

        private void DoInstall()
        {
            string role = rbAgent.Checked ? "agent" : "host";
            installButton.Enabled = false;
            cancelButton.Enabled = false;
            rbHost.Enabled = false;
            rbAgent.Enabled = false;
            desktopCheck.Enabled = false;
            startMenuCheck.Enabled = false;
            cleanupCheck.Enabled = false;
            hidCheck.Enabled = false;
            launchCheck.Enabled = false;
            try
            {
                InstallerEngine.Install(
                    role,
                    desktopCheck.Checked,
                    startMenuCheck.Checked,
                    launchCheck.Checked,
                    cleanupCheck.Checked,
                    hidCheck.Checked,
                    initialDirectory,
                    delegate(string message)
                    {
                        statusLabel.Text = message;
                        statusLabel.Refresh();
                        Application.DoEvents();
                    });
                string done = "安装完成。";
                if (role == "agent" && hidCheck.Checked)
                {
                    done += "\r\n\r\n虚拟键鼠驱动已安装，请重启辅机后生效（重启前仍使用普通注入）。";
                }
                MessageBox.Show(this, done, "InputBridge", MessageBoxButtons.OK, MessageBoxIcon.Information);
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "安装失败：" + ex.Message, "InputBridge", MessageBoxButtons.OK, MessageBoxIcon.Error);
                installButton.Enabled = true;
                cancelButton.Enabled = true;
                rbHost.Enabled = true;
                rbAgent.Enabled = true;
                desktopCheck.Enabled = true;
                startMenuCheck.Enabled = true;
                cleanupCheck.Enabled = true;
                hidCheck.Enabled = true;
                launchCheck.Enabled = true;
            }
        }
    }

    internal static class InstallerEngine
    {
        private const string AppDisplayName = "InputBridge（键鼠桥）";
        private const string AppVersion = "1.3.11";
        private const string TaskName = "InputBridge Agent";
        private const string FirewallRuleName = "InputBridge Agent";
        private const string UninstallKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\InputBridge";
        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";

        public static string ResolveDestination(string overrideDirectory)
        {
            if (!string.IsNullOrEmpty(overrideDirectory))
            {
                return Path.GetFullPath(overrideDirectory);
            }
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Programs",
                "InputBridge");
        }

        public static void Install(
            string role,
            bool createDesktop,
            bool createStartMenu,
            bool launchAfterInstall,
            bool cleanupOldFiles,
            bool installHid,
            string overrideDirectory,
            Action<string> progress)
        {
            string fullDestination = Path.GetFullPath(ResolveDestination(overrideDirectory));
            string prefix = fullDestination.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;

            Report(progress, "正在停止旧进程...");
            KillAppProcesses();
            Thread.Sleep(300);

            Report(progress, "正在清理旧版本文件...");
            if (Directory.Exists(fullDestination))
            {
                DeleteDirectoryContents(fullDestination);
            }
            else
            {
                Directory.CreateDirectory(fullDestination);
            }

            Report(progress, "正在解压程序文件...");
            ExtractBundle(fullDestination, prefix);
            string appExe = Path.Combine(fullDestination, "InputBridge.exe");
            string uninstallExe = Path.Combine(fullDestination, "Uninstall.exe");
            if (!File.Exists(appExe) || !File.Exists(uninstallExe))
            {
                throw new InvalidOperationException("安装文件不完整。");
            }

            Report(progress, "正在清理旧的计划任务、防火墙规则与快捷方式...");
            RunHidden("schtasks.exe", "/Delete /TN \"" + TaskName + "\" /F");
            RunHidden("schtasks.exe", "/Delete /TN \"" + TaskName + " Watchdog\" /F");
            RunHidden("netsh.exe", "advfirewall firewall delete rule name=\"" + FirewallRuleName + "\"");
            RunHidden("netsh.exe", "advfirewall firewall delete rule name=\"InputBridge Discovery\"");
            RunHidden("netsh.exe", "advfirewall firewall delete rule name=\"InputBridge Program\"");
            RunHidden("netsh.exe", "advfirewall firewall delete rule name=\"inputbridge.exe\"");
            try
            {
                using (RegistryKey run = Registry.CurrentUser.OpenSubKey(RunKeyPath, true))
                {
                    if (run != null)
                    {
                        run.DeleteValue("InputBridge", false);
                    }
                }
            }
            catch { }
            DeleteFileSafe(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "InputBridge.lnk"));
            DeleteFileSafe(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "InputBridge.lnk"));
            DeleteFileSafe(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "卸载 InputBridge.lnk"));

            if (cleanupOldFiles)
            {
                int removed = CleanupOldTestFiles(prefix);
                if (removed > 0)
                {
                    Report(progress, "已清理 " + removed + " 个旧测试文件");
                }
            }

            if (role == "agent")
            {
                File.WriteAllText(Path.Combine(fullDestination, "agent.mode"), "agent");
                Report(progress, "正在创建开机自启动计划任务...");
                string tr = "\\\"" + appExe + "\\\" --agent";
                int rc = RunHidden(
                    "schtasks.exe",
                    "/Create /TN \"" + TaskName + "\" /SC ONLOGON /RL HIGHEST /TR \"" + tr + "\" /F");
                if (rc != 0)
                {
                    throw new InvalidOperationException("创建计划任务失败（请确认以管理员身份运行安装程序）。");
                }
                rc = RunHidden(
                    "schtasks.exe",
                    "/Create /TN \"" + TaskName + " Watchdog\" /SC MINUTE /MO 1 /RL HIGHEST /TR \"" + tr + "\" /F");
                if (rc != 0)
                {
                    throw new InvalidOperationException("创建看门狗任务失败（请确认以管理员身份运行安装程序）。");
                }
                TuneTasks();
                Report(progress, "正在添加防火墙规则...");
                rc = RunHidden(
                    "netsh.exe",
                    "advfirewall firewall add rule name=\"" + FirewallRuleName
                    + "\" dir=in action=allow protocol=TCP localport=45321-45322 profile=any");
                if (rc != 0)
                {
                    throw new InvalidOperationException("添加防火墙规则失败（请确认以管理员身份运行安装程序）。");
                }
                RunHidden("netsh.exe", "advfirewall firewall delete rule name=\"InputBridge Discovery\"");
                rc = RunHidden(
                    "netsh.exe",
                    "advfirewall firewall add rule name=\"InputBridge Discovery\" dir=in action=allow protocol=UDP localport=45323 profile=any");
                if (rc != 0)
                {
                    throw new InvalidOperationException("添加局域网发现规则失败（请确认以管理员身份运行安装程序）。");
                }
                RunHidden("netsh.exe", "advfirewall firewall delete rule name=\"InputBridge Program\"");
                RunHidden(
                    "netsh.exe",
                    "advfirewall firewall add rule name=\"InputBridge Program\" dir=in action=allow program=\""
                    + appExe + "\" profile=any enable=yes");
                if (installHid)
                {
                    string hidInstaller = Path.Combine(fullDestination, "install-interception.exe");
                    if (File.Exists(hidInstaller))
                    {
                        Report(progress, "正在安装虚拟键鼠驱动（需重启后生效）...");
                        int hidRc = RunHidden(hidInstaller, "/install");
                        Report(progress, hidRc == 0 ? "虚拟键鼠驱动安装完成（重启后生效）" : "虚拟键鼠驱动安装失败（将回退普通注入）");
                    }
                }
            }
            else
            {
                Report(progress, "正在写入开机自启动...");
                using (RegistryKey run = Registry.CurrentUser.CreateSubKey(RunKeyPath))
                {
                    run.SetValue("InputBridge", "\"" + appExe + "\" --minimized");
                }
            }

            if (createDesktop || createStartMenu)
            {
                Report(progress, "正在创建快捷方式...");
                string arguments = role == "agent" ? "--agent" : "";
                if (createDesktop)
                {
                    CreateShortcut(
                        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "InputBridge.lnk"),
                        appExe,
                        fullDestination,
                        appExe + ",0",
                        arguments);
                }
                if (createStartMenu)
                {
                    CreateShortcut(
                        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "InputBridge.lnk"),
                        appExe,
                        fullDestination,
                        appExe + ",0",
                        arguments);
                    CreateShortcut(
                        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "卸载 InputBridge.lnk"),
                        uninstallExe,
                        fullDestination,
                        uninstallExe + ",0",
                        "");
                }
            }

            Report(progress, "正在写入卸载信息...");
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(UninstallKeyPath))
            {
                key.SetValue("DisplayName", AppDisplayName);
                key.SetValue("DisplayVersion", AppVersion);
                key.SetValue("Publisher", "InputBridge");
                key.SetValue("InstallLocation", fullDestination);
                key.SetValue("DisplayIcon", appExe + ",0");
                key.SetValue("UninstallString", "\"" + uninstallExe + "\"");
                key.SetValue("NoModify", 1, RegistryValueKind.DWord);
                key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                key.SetValue("EstimatedSize", EstimateSizeKb(fullDestination), RegistryValueKind.DWord);
            }

            Report(progress, "安装完成");
            if (launchAfterInstall)
            {
                try
                {
                    Process.Start(new ProcessStartInfo(appExe, role == "agent" ? "--agent" : "--minimized")
                    {
                        WorkingDirectory = fullDestination,
                        UseShellExecute = true
                    });
                }
                catch { }
            }
        }

        private static void ExtractBundle(string fullDestination, string prefix)
        {
            using (Stream resource = Assembly.GetExecutingAssembly().GetManifestResourceStream("inputbridge-bundle.zip"))
            {
                if (resource == null)
                {
                    throw new InvalidOperationException("安装包缺少内嵌文件。");
                }
                using (ZipArchive archive = new ZipArchive(resource, ZipArchiveMode.Read))
                {
                    foreach (ZipArchiveEntry entry in archive.Entries)
                    {
                        string relative = entry.FullName.Replace('/', Path.DirectorySeparatorChar);
                        string target = Path.GetFullPath(Path.Combine(fullDestination, relative));
                        if (!target.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
                            !string.Equals(target, fullDestination, StringComparison.OrdinalIgnoreCase))
                        {
                            throw new InvalidOperationException("安装包包含非法路径。");
                        }
                        if (entry.FullName.EndsWith("/", StringComparison.Ordinal))
                        {
                            Directory.CreateDirectory(target);
                        }
                        else
                        {
                            Directory.CreateDirectory(Path.GetDirectoryName(target));
                            entry.ExtractToFile(target, true);
                        }
                    }
                }
            }
        }

        private static void DeleteDirectoryContents(string directory)
        {
            foreach (string file in Directory.GetFiles(directory))
            {
                try
                {
                    File.SetAttributes(file, FileAttributes.Normal);
                    File.Delete(file);
                }
                catch (Exception ex)
                {
                    throw new InvalidOperationException("无法删除旧文件：" + Path.GetFileName(file) + "（" + ex.Message + "）");
                }
            }
            foreach (string sub in Directory.GetDirectories(directory))
            {
                try
                {
                    Directory.Delete(sub, true);
                }
                catch (Exception ex)
                {
                    throw new InvalidOperationException("无法删除旧目录：" + Path.GetFileName(sub) + "（" + ex.Message + "）");
                }
            }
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
        }

        private static int CleanupOldTestFiles(string installPrefix)
        {
            int removed = 0;
            string[] folders = new string[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads", "Taildrop")
            };
            for (int f = 0; f < folders.Length; f++)
            {
                try
                {
                    if (!Directory.Exists(folders[f]))
                    {
                        continue;
                    }
                    string[] files = Directory.GetFiles(folders[f], "*.exe");
                    for (int i = 0; i < files.Length; i++)
                    {
                        string full = Path.GetFullPath(files[i]);
                        if (full.StartsWith(installPrefix, StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }
                        string name = Path.GetFileName(full);
                        if (name.StartsWith("InputBridgeSpike", StringComparison.OrdinalIgnoreCase)
                            || name.StartsWith("InputBridgeAgent", StringComparison.OrdinalIgnoreCase))
                        {
                            try
                            {
                                File.Delete(full);
                                removed++;
                            }
                            catch { }
                        }
                    }
                }
                catch { }
            }
            return removed;
        }

        private static void CreateShortcut(string shortcutPath, string targetPath, string workingDirectory, string iconLocation, string arguments)
        {
            try
            {
                Type shellType = Type.GetTypeFromProgID("WScript.Shell");
                if (shellType == null)
                {
                    return;
                }
                object shell = Activator.CreateInstance(shellType);
                object shortcut = shellType.InvokeMember(
                    "CreateShortcut",
                    BindingFlags.InvokeMethod,
                    null,
                    shell,
                    new object[] { shortcutPath });
                Type shortcutType = shortcut.GetType();
                shortcutType.InvokeMember("TargetPath", BindingFlags.SetProperty, null, shortcut, new object[] { targetPath });
                shortcutType.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, shortcut, new object[] { workingDirectory });
                shortcutType.InvokeMember("IconLocation", BindingFlags.SetProperty, null, shortcut, new object[] { iconLocation });
                shortcutType.InvokeMember("Description", BindingFlags.SetProperty, null, shortcut, new object[] { "InputBridge" });
                if (!string.IsNullOrEmpty(arguments))
                {
                    shortcutType.InvokeMember("Arguments", BindingFlags.SetProperty, null, shortcut, new object[] { arguments });
                }
                shortcutType.InvokeMember("Save", BindingFlags.InvokeMethod, null, shortcut, null);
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
                    if (p == null)
                    {
                        return -1;
                    }
                    if (!p.WaitForExit(15000))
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

        private static int EstimateSizeKb(string directory)
        {
            try
            {
                long total = 0;
                foreach (string file in Directory.GetFiles(directory, "*", SearchOption.AllDirectories))
                {
                    total += new FileInfo(file).Length;
                }
                return (int)(total / 1024);
            }
            catch
            {
                return 0;
            }
        }

        private static void Report(Action<string> progress, string message)
        {
            if (progress != null)
            {
                progress(message);
            }
        }

        private static void TuneTasks()
        {
            try
            {
                string ps = Path.Combine(Path.GetTempPath(), "ib-task-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".ps1");
                string script =
                    "$names = @('" + TaskName + "','" + TaskName + " Watchdog')\r\n" +
                    "foreach ($n in $names) {\r\n" +
                    "  $t = Get-ScheduledTask -TaskName $n -ErrorAction SilentlyContinue\r\n" +
                    "  if (-not $t) { continue }\r\n" +
                    "  if ($n -eq '" + TaskName + "' -and $t.Triggers.Count -gt 0) {\r\n" +
                    "    $t.Triggers[0].Repetition.Interval = 'PT1M'\r\n" +
                    "    $t.Triggers[0].Repetition.Duration = 'P3650D'\r\n" +
                    "    $t.Triggers[0].Repetition.StopAtDurationEnd = $false\r\n" +
                    "  }\r\n" +
                    "  $t.Settings.DisallowStartIfOnBatteries = $false\r\n" +
                    "  $t.Settings.StopIfGoingOnBatteries = $false\r\n" +
                    "  $t.Settings.ExecutionTimeLimit = 'PT0S'\r\n" +
                    "  $t.Settings.MultipleInstances = 'IgnoreNew'\r\n" +
                    "  $t.Settings.RestartCount = 999\r\n" +
                    "  $t.Settings.RestartInterval = 'PT1M'\r\n" +
                    "  Set-ScheduledTask -InputObject $t | Out-Null\r\n" +
                    "}\r\n";
                File.WriteAllText(ps, script, Encoding.UTF8);
                RunHidden("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -File \"" + ps + "\"");
                try { File.Delete(ps); } catch { }
            }
            catch { }
        }
    }
}
