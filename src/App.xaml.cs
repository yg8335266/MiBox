using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using MihomoManager.Models;
using MihomoManager.Services;

namespace MihomoManager
{
    public partial class App : Application
    {
        private Mutex _singleInstanceMutex;
        private EventWaitHandle _showWindowEvent;
        private const string MutexName = "MihomoManager_SingleInstance_Mutex_V1";
        private const string ShowEventName = "MihomoManager_ShowWindow_Event_V1";

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            if (e.Args != null)
            {
                foreach (var arg in e.Args)
                {
                    if (string.Equals(arg, "/start", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(arg, "--start", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(arg, "--start-core", StringComparison.OrdinalIgnoreCase))
                    {
                        RunSilentStartCore();
                        Shutdown();
                        return;
                    }
                }
            }

            bool createdNew;
            _singleInstanceMutex = new Mutex(true, MutexName, out createdNew);

            if (!createdNew)
            {
                try
                {
                    using (var evt = EventWaitHandle.OpenExisting(ShowEventName))
                    {
                        evt.Set();
                    }
                }
                catch { }
                Shutdown();
                return;
            }

            _showWindowEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);

            var config = AppConfig.Load();
            ThemeService.ApplyTheme(config.ThemeKey);

            var mainWindow = new MainWindow(config);
            MainWindow = mainWindow;
            mainWindow.Show();

            // Listen for second instance activation signal
            Task.Run(() =>
            {
                while (_showWindowEvent != null)
                {
                    try
                    {
                        _showWindowEvent.WaitOne();
                        Dispatcher.BeginInvoke(new Action(() => mainWindow.RestoreFromTray()));
                    }
                    catch
                    {
                        break;
                    }
                }
            });
        }

        private static void RunSilentStartCore()
        {
            try
            {
                var cfg = AppConfig.Load();
                if (string.IsNullOrWhiteSpace(cfg.CorePath) || !System.IO.File.Exists(cfg.CorePath))
                    return;
                if (string.IsNullOrWhiteSpace(cfg.ConfigPath) || !System.IO.File.Exists(cfg.ConfigPath))
                    return;

                var mgr = new CoreManager();
                var existing = mgr.FindRunningProcess(cfg.CorePath);
                if (existing != null)
                {
                    existing.Dispose();
                    return;
                }

                var yamlInfo = YamlHelper.ReadInfo(cfg.ConfigPath);
                string workDir = System.IO.Path.GetDirectoryName(cfg.ConfigPath);
                string args = string.Format("-d \"{0}\" -f \"{1}\"", workDir, cfg.ConfigPath);

                System.Diagnostics.ProcessStartInfo psi;
                if (yamlInfo.TunEnabled && !CoreManager.IsCurrentProcessElevated())
                {
                    psi = new System.Diagnostics.ProcessStartInfo
                    {
                        FileName = cfg.CorePath,
                        Arguments = args,
                        WorkingDirectory = workDir,
                        UseShellExecute = true,
                        Verb = "runas",
                        WindowStyle = System.Diagnostics.ProcessWindowStyle.Hidden
                    };
                }
                else
                {
                    psi = new System.Diagnostics.ProcessStartInfo
                    {
                        FileName = cfg.CorePath,
                        Arguments = args,
                        WorkingDirectory = workDir,
                        UseShellExecute = false,
                        CreateNoWindow = true
                    };
                }
                System.Diagnostics.Process.Start(psi);
            }
            catch { }
        }

        protected override void OnExit(ExitEventArgs e)
        {
            try { if (_showWindowEvent != null) _showWindowEvent.Dispose(); } catch { }
            try { if (_singleInstanceMutex != null) { _singleInstanceMutex.ReleaseMutex(); _singleInstanceMutex.Dispose(); } } catch { }
            base.OnExit(e);
        }
    }
}
