using System;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace MihomoManager.Services
{
    public static class SystemProxyService
    {
        private const string RegPath = @"Software\Microsoft\Windows\CurrentVersion\Internet Settings";
        private const int INTERNET_OPTION_SETTINGS_CHANGED = 39;
        private const int INTERNET_OPTION_REFRESH = 37;

        private const string DefaultBypass =
            "localhost;127.*;10.*;172.16.*;172.17.*;172.18.*;172.19.*;172.20.*;172.21.*;172.22.*;172.23.*;172.24.*;172.25.*;172.26.*;172.27.*;172.28.*;172.29.*;172.30.*;172.31.*;192.168.*;<local>";

        [DllImport("wininet.dll", SetLastError = true)]
        private static extern bool InternetSetOption(IntPtr hInternet, int dwOption, IntPtr lpBuffer, int dwBufferLength);

        public static bool IsEnabled()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(RegPath, false))
                {
                    if (key != null)
                    {
                        var val = key.GetValue("ProxyEnable");
                        return val is int && (int)val == 1;
                    }
                }
            }
            catch { }
            return false;
        }

        public static void SetProxy(bool enable, int port)
        {
            using (var key = Registry.CurrentUser.OpenSubKey(RegPath, true))
            {
                if (key == null) return;

                if (enable)
                {
                    key.SetValue("ProxyEnable", 1, RegistryValueKind.DWord);
                    key.SetValue("ProxyServer", "127.0.0.1:" + port, RegistryValueKind.String);
                    var existingObj = key.GetValue("ProxyOverride");
                    string existingOverride = existingObj != null ? existingObj.ToString() : "";
                    if (string.IsNullOrWhiteSpace(existingOverride))
                        key.SetValue("ProxyOverride", DefaultBypass, RegistryValueKind.String);
                }
                else
                {
                    key.SetValue("ProxyEnable", 0, RegistryValueKind.DWord);
                }
            }

            InternetSetOption(IntPtr.Zero, INTERNET_OPTION_SETTINGS_CHANGED, IntPtr.Zero, 0);
            InternetSetOption(IntPtr.Zero, INTERNET_OPTION_REFRESH, IntPtr.Zero, 0);
        }
    }
}
