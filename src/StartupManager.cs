using System;
using Microsoft.Win32;

namespace InputBridge
{
    internal static class StartupManager
    {
        private const string RunKeyPath = "Software\\Microsoft\\Windows\\CurrentVersion\\Run";
        private const string ValueName = "InputBridge";

        public static void SyncHost(bool enabled, string exePath)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, true))
                {
                    if (key == null)
                    {
                        return;
                    }
                    if (enabled)
                    {
                        key.SetValue(ValueName, "\"" + exePath + "\" --minimized");
                    }
                    else
                    {
                        key.DeleteValue(ValueName, false);
                    }
                }
            }
            catch { }
        }
    }
}
