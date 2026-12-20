using System;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;

namespace MihomoManager.Models
{
    public class AppConfig
    {
        public string CorePath { get; set; }
        public string ConfigPath { get; set; }
        public string WebUiUrl { get; set; }
        public string ThemeKey { get; set; }
        public bool CloseToTray { get; set; }

        public AppConfig()
        {
            CorePath = "";
            ConfigPath = "";
            WebUiUrl = "http://127.0.0.1:9090/ui";
            ThemeKey = "nyanpasu";
            CloseToTray = true;
        }

        private static readonly string SettingsFile = Path.Combine(
            AppDomain.CurrentDomain.BaseDirectory,
            "MiBox.config.json"
        );

        private static readonly string LegacySettingsFile = Path.Combine(
            AppDomain.CurrentDomain.BaseDirectory,
            "MihomoManager.config.json"
        );

        public static AppConfig Load()
        {
            AppConfig cfg = null;
            try
            {
                string fileToRead = File.Exists(SettingsFile)
                    ? SettingsFile
                    : (File.Exists(LegacySettingsFile) ? LegacySettingsFile : null);

                if (fileToRead != null)
                {
                    var json = File.ReadAllText(fileToRead);
                    var ser = new JavaScriptSerializer();
                    cfg = ser.Deserialize<AppConfig>(json);
                }
            }
            catch
            {
                // Fallback to defaults if config file is corrupted
            }

            if (cfg == null)
                cfg = new AppConfig();

            cfg.AutoDetectPaths();
            return cfg;
        }

        public void Save()
        {
            try
            {
                var ser = new JavaScriptSerializer();
                var json = ser.Serialize(this);
                File.WriteAllText(SettingsFile, json);
            }
            catch
            {
                // Ignore save failure
            }
        }

        public void AutoDetectPaths()
        {
            var baseDir = AppDomain.CurrentDomain.BaseDirectory;

            if (string.IsNullOrWhiteSpace(CorePath) || !File.Exists(CorePath))
            {
                var standard = Path.Combine(baseDir, "mihomo.exe");
                if (File.Exists(standard))
                {
                    CorePath = standard;
                }
                else
                {
                    var match = Directory.GetFiles(baseDir, "mihomo*.exe")
                        .FirstOrDefault(f => !Path.GetFileName(f).Equals("MihomoManager.exe", StringComparison.OrdinalIgnoreCase));
                    if (match != null)
                        CorePath = match;
                }
            }

            if (string.IsNullOrWhiteSpace(ConfigPath) || !File.Exists(ConfigPath))
            {
                var yaml = Path.Combine(baseDir, "config.yaml");
                var yml = Path.Combine(baseDir, "config.yml");
                if (File.Exists(yaml))
                    ConfigPath = yaml;
                else if (File.Exists(yml))
                    ConfigPath = yml;
            }
        }
    }
}
