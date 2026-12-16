using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

namespace MihomoManager.Services
{
    public class YamlConfigInfo
    {
        public int ProxyPort { get; set; }
        public string ExternalController { get; set; }
        public string Secret { get; set; }
        public bool TunEnabled { get; set; }

        public YamlConfigInfo()
        {
            ProxyPort = 7890;
            ExternalController = "127.0.0.1:9090";
            Secret = "";
            TunEnabled = false;
        }
    }

    public static class YamlHelper
    {
        private static string _cachedPath = "";
        private static DateTime _cachedMtime = DateTime.MinValue;
        private static YamlConfigInfo _cachedInfo = null;

        public static YamlConfigInfo ReadInfo(string configPath)
        {
            if (string.IsNullOrWhiteSpace(configPath) || !File.Exists(configPath))
                return new YamlConfigInfo();

            try
            {
                DateTime mtime = File.GetLastWriteTimeUtc(configPath);
                if (_cachedInfo != null &&
                    string.Equals(_cachedPath, configPath, StringComparison.OrdinalIgnoreCase) &&
                    _cachedMtime == mtime)
                {
                    return _cachedInfo;
                }
            }
            catch { }

            var info = new YamlConfigInfo();

            try
            {
                var lines = File.ReadAllLines(configPath);
                int mixedPort = 0;
                int httpPort = 0;
                int socksPort = 0;
                bool inTunSection = false;
                int tunIndent = -1;

                foreach (var rawLine in lines)
                {
                    var trimmed = rawLine.Trim();
                    if (string.IsNullOrEmpty(trimmed) || trimmed.StartsWith("#"))
                        continue;

                    int indent = rawLine.Length - rawLine.TrimStart(' ').Length;

                    if (inTunSection)
                    {
                        if (indent <= tunIndent && !trimmed.StartsWith("-"))
                        {
                            inTunSection = false;
                        }
                        else if (Regex.IsMatch(trimmed, @"^enable\s*:\s*(true|false)", RegexOptions.IgnoreCase))
                        {
                            info.TunEnabled = trimmed.ToLowerInvariant().Contains("true");
                            continue;
                        }
                    }

                    if (indent == 0 && Regex.IsMatch(trimmed, @"^tun\s*:\s*(#.*)?$"))
                    {
                        inTunSection = true;
                        tunIndent = indent;
                        continue;
                    }

                    if (indent == 0)
                    {
                        int mp = MatchInt(trimmed, "mixed-port");
                        if (mp > 0) mixedPort = mp;

                        int hp = MatchInt(trimmed, "port");
                        if (hp > 0) httpPort = hp;

                        int sp = MatchInt(trimmed, "socks-port");
                        if (sp > 0) socksPort = sp;

                        string ec = MatchString(trimmed, "external-controller");
                        if (!string.IsNullOrEmpty(ec))
                            info.ExternalController = ec;

                        string sec = MatchString(trimmed, "secret");
                        if (!string.IsNullOrEmpty(sec))
                            info.Secret = sec;
                    }
                }

                if (mixedPort > 0) info.ProxyPort = mixedPort;
                else if (httpPort > 0) info.ProxyPort = httpPort;
                else if (socksPort > 0) info.ProxyPort = socksPort;

                _cachedPath = configPath;
                _cachedMtime = File.GetLastWriteTimeUtc(configPath);
                _cachedInfo = info;
            }
            catch
            {
                // Ignore parse errors
            }

            return info;
        }

        public static bool SetTunEnabled(string configPath, bool enable)
        {
            if (string.IsNullOrWhiteSpace(configPath) || !File.Exists(configPath))
                return false;

            var lines = new List<string>(File.ReadAllLines(configPath));
            int tunIndex = -1;
            int tunIndent = 0;

            for (int i = 0; i < lines.Count; i++)
            {
                var trimmed = lines[i].Trim();
                int indent = lines[i].Length - lines[i].TrimStart(' ').Length;
                if (indent == 0 && Regex.IsMatch(trimmed, @"^tun\s*:\s*(#.*)?$"))
                {
                    tunIndex = i;
                    tunIndent = indent;
                    break;
                }
            }

            string targetVal = enable ? "true" : "false";

            if (tunIndex >= 0)
            {
                for (int i = tunIndex + 1; i < lines.Count; i++)
                {
                    var raw = lines[i];
                    var trimmed = raw.Trim();
                    if (string.IsNullOrEmpty(trimmed) || trimmed.StartsWith("#"))
                        continue;

                    int indent = raw.Length - raw.TrimStart(' ').Length;
                    if (indent <= tunIndent)
                        break;

                    if (Regex.IsMatch(trimmed, @"^enable\s*:"))
                    {
                        string prefix = new string(' ', indent);
                        lines[i] = prefix + "enable: " + targetVal;
                        File.WriteAllLines(configPath, lines);
                        return true;
                    }
                }

                lines.Insert(tunIndex + 1, "  enable: " + targetVal);
                File.WriteAllLines(configPath, lines);
                return true;
            }
            else
            {
                lines.Add("");
                lines.Add("tun:");
                lines.Add("  enable: " + targetVal);
                lines.Add("  stack: system");
                lines.Add("  auto-route: true");
                lines.Add("  auto-detect-interface: true");
                File.WriteAllLines(configPath, lines);
                return true;
            }
        }

        private static int MatchInt(string line, string key)
        {
            var m = Regex.Match(line, "^" + Regex.Escape(key) + @"\s*:\s*(\d+)");
            int val;
            if (m.Success && int.TryParse(m.Groups[1].Value, out val))
                return val;
            return 0;
        }

        private static string MatchString(string line, string key)
        {
            var m = Regex.Match(line, "^" + Regex.Escape(key) + @"\s*:\s*(['""]?)(.+?)\1\s*(#.*)?$");
            if (m.Success)
                return m.Groups[2].Value.Trim();
            return "";
        }
    }
}
