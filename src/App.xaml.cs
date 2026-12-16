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

        protected override void OnExit(ExitEventArgs e)
        {
            try { if (_showWindowEvent != null) _showWindowEvent.Dispose(); } catch { }
            try { if (_singleInstanceMutex != null) { _singleInstanceMutex.ReleaseMutex(); _singleInstanceMutex.Dispose(); } } catch { }
            base.OnExit(e);
        }
    }
}
