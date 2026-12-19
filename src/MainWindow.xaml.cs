using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using MihomoManager.Models;
using MihomoManager.Services;
using MihomoManager.Views;
using Forms = System.Windows.Forms;

namespace MihomoManager
{
    public class LogViewItem
    {
        public string Time { get; set; }
        public string Level { get; set; }
        public string Message { get; set; }
        public System.Windows.Media.Brush LevelColor { get; set; }
    }

    public partial class MainWindow : Window
    {
        private readonly AppConfig _config;
        private readonly CoreManager _coreManager = new CoreManager();
        private readonly DispatcherTimer _pollTimer = new DispatcherTimer();
        private readonly ObservableCollection<LogViewItem> _allLogs = new ObservableCollection<LogViewItem>();
        private readonly ObservableCollection<LogViewItem> _filteredLogs = new ObservableCollection<LogViewItem>();

        private Forms.NotifyIcon _trayIcon;
        private Icon _trayRunningIcon;
        private Icon _trayStoppedIcon;
        private bool _isExplicitExit = false;
        private bool _isAutoScroll = true;
        private bool _isInitializing = true;
        private string _logFilter = "ALL";
        private AutostartDetectionResult _lastAutostartResult;

        public MainWindow(AppConfig config)
        {
            InitializeComponent();
            _config = config;

            LogListBox.ItemsSource = _filteredLogs;
            _coreManager.LogReceived += OnCoreLogReceived;
            _coreManager.StatusChanged += () => Dispatcher.BeginInvoke(new Action(RefreshStatus));

            InitTrayIcon();
            LoadConfigToUi();

            _isInitializing = false;

            _pollTimer.Interval = TimeSpan.FromSeconds(2);
            _pollTimer.Tick += (s, e) => RefreshStatus();
            _pollTimer.Start();

            RefreshStatus();
            RefreshAutostart();
        }

        private void InitTrayIcon()
        {
            _trayRunningIcon = CreateTrayIcon(true);
            _trayStoppedIcon = CreateTrayIcon(false);

            var menu = new Forms.ContextMenuStrip();
            var openItem = new Forms.ToolStripMenuItem("打开主界面");
            openItem.Click += (s, e) => RestoreFromTray();
            var exitItem = new Forms.ToolStripMenuItem("彻底退出");
            exitItem.Click += (s, e) => ExitApplication();

            menu.Items.Add(openItem);
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add(exitItem);

            _trayIcon = new Forms.NotifyIcon
            {
                Text = "MiBox",
                Icon = _trayStoppedIcon,
                Visible = true,
                ContextMenuStrip = menu
            };
            _trayIcon.DoubleClick += (s, e) => RestoreFromTray();
        }

        private static Icon CreateTrayIcon(bool isRunning)
        {
            using (var bmp = new Bitmap(32, 32))
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                g.Clear(System.Drawing.Color.Transparent);

                try
                {
                    var resInfo = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/app_icon.png"));
                    if (resInfo != null)
                    {
                        using (var stream = resInfo.Stream)
                        using (var catImg = System.Drawing.Image.FromStream(stream))
                        {
                            g.DrawImage(catImg, 0, 0, 32, 32);
                        }
                    }
                }
                catch { }

                if (isRunning)
                {
                    using (var borderBrush = new SolidBrush(System.Drawing.Color.White))
                    using (var greenBrush = new SolidBrush(System.Drawing.Color.FromArgb(16, 185, 129)))
                    {
                        g.FillEllipse(borderBrush, 19, 19, 13, 13);
                        g.FillEllipse(greenBrush, 21, 21, 9, 9);
                    }
                }
                return System.Drawing.Icon.FromHandle(bmp.GetHicon());
            }
        }

        public void RestoreFromTray()
        {
            Show();
            if (WindowState == WindowState.Minimized)
                WindowState = WindowState.Normal;
            Activate();
        }

        private void ExitApplication()
        {
            _isExplicitExit = true;
            _pollTimer.Stop();
            _coreManager.Dispose();
            if (_trayIcon != null)
            {
                _trayIcon.Visible = false;
                _trayIcon.Dispose();
            }
            if (_trayRunningIcon != null) _trayRunningIcon.Dispose();
            if (_trayStoppedIcon != null) _trayStoppedIcon.Dispose();
            Application.Current.Shutdown();
        }

        [DllImport("dwmapi.dll", PreserveSig = true)]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            try
            {
                var hwnd = new WindowInteropHelper(this).Handle;
                int preference = 2; // DWMWCP_ROUND
                DwmSetWindowAttribute(hwnd, 33, ref preference, sizeof(int));
            }
            catch { }
        }

        private void Window_StateChanged(object sender, EventArgs e)
        {
            if (WindowState == WindowState.Maximized)
            {
                RootBorder.BorderThickness = new Thickness(7);
                RootBorder.CornerRadius = new CornerRadius(0);
                HeaderBorder.CornerRadius = new CornerRadius(0);
                MaxBtn.Content = "\uE923";
                MaxBtn.ToolTip = "还原";
            }
            else
            {
                RootBorder.BorderThickness = new Thickness(1);
                RootBorder.CornerRadius = new CornerRadius(12);
                HeaderBorder.CornerRadius = new CornerRadius(12, 12, 0, 0);
                MaxBtn.Content = "\uE922";
                MaxBtn.ToolTip = "最大化";
            }
        }

        private void MinBtn_Click(object sender, RoutedEventArgs e)
        {
            WindowState = WindowState.Minimized;
        }

        private void MaxBtn_Click(object sender, RoutedEventArgs e)
        {
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        }

        private void CloseBtn_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private void Window_Closing(object sender, CancelEventArgs e)
        {
            if (!_isExplicitExit && _config.CloseToTray)
            {
                e.Cancel = true;
                Hide();
                return;
            }
            ExitApplication();
        }

        private void LoadConfigToUi()
        {
            CorePathBox.Text = _config.CorePath;
            ConfigPathBox.Text = _config.ConfigPath;
            WebUiUrlBox.Text = _config.WebUiUrl;
            OpenWebUiBtn.ToolTip = _config.WebUiUrl;

            foreach (ComboBoxItem item in ThemeCombo.Items)
            {
                string tagStr = item.Tag != null ? item.Tag.ToString() : "";
                if (string.Equals(tagStr, _config.ThemeKey, StringComparison.OrdinalIgnoreCase))
                {
                    ThemeCombo.SelectedItem = item;
                    break;
                }
            }
            if (ThemeCombo.SelectedItem == null)
                ThemeCombo.SelectedIndex = 0;

            CloseBehaviorCombo.SelectedIndex = _config.CloseToTray ? 0 : 1;
        }

        private void NavTab_Checked(object sender, RoutedEventArgs e)
        {
            if (PanelOverview == null) return;

            PanelOverview.Visibility = TabOverview.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            PanelLogs.Visibility = TabLogs.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            PanelConfig.Visibility = TabConfig.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            PanelSettings.Visibility = TabSettings.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        }

        private void RefreshStatus()
        {
            var status = _coreManager.GetStatus(_config.CorePath);
            var yamlInfo = YamlHelper.ReadInfo(_config.ConfigPath);

            CoreVersionText.Text = status.Version;
            SystemProxySubText.Text = "127.0.0.1:" + yamlInfo.ProxyPort;

            if (status.IsRunning)
            {
                HeaderStatusPill.Background = (System.Windows.Media.Brush)FindResource("SuccessBgBrush");
                HeaderStatusDot.Fill = (System.Windows.Media.Brush)FindResource("SuccessTextBrush");
                HeaderStatusText.Foreground = (System.Windows.Media.Brush)FindResource("SuccessTextBrush");
                HeaderStatusText.Text = "运行中";

                string memText = status.MemoryMb > 0 ? status.MemoryMb + " MB" : "管理员权限运行";
                CoreMetaText.Text = string.Format("PID: {0}  ·  内存: {1}  ·  代理端口: {2}", status.Pid, memText, yamlInfo.ProxyPort);
                ExternalTag.Visibility = status.IsAttachedExternal ? Visibility.Visible : Visibility.Collapsed;

                StartStopBtn.Content = "停止内核";
                RestartBtn.IsEnabled = true;
                ReloadBtn.IsEnabled = true;

                if (_trayIcon != null)
                {
                    _trayIcon.Icon = _trayRunningIcon;
                    _trayIcon.Text = string.Format("MiBox - 运行中 (PID {0})", status.Pid);
                }

                _coreManager.EnsureApiLogStreamIfNeeded(_config.CorePath, _config.ConfigPath);
            }
            else
            {
                HeaderStatusPill.Background = (System.Windows.Media.Brush)FindResource("DangerBgBrush");
                HeaderStatusDot.Fill = (System.Windows.Media.Brush)FindResource("DangerTextBrush");
                HeaderStatusText.Foreground = (System.Windows.Media.Brush)FindResource("DangerTextBrush");
                HeaderStatusText.Text = "已停止";

                CoreMetaText.Text = "PID: -  ·  内存: -  ·  代理端口: " + yamlInfo.ProxyPort;
                ExternalTag.Visibility = Visibility.Collapsed;

                StartStopBtn.Content = "启动内核";
                RestartBtn.IsEnabled = false;
                ReloadBtn.IsEnabled = false;

                if (_trayIcon != null)
                {
                    _trayIcon.Icon = _trayStoppedIcon;
                    _trayIcon.Text = "MiBox - 已停止";
                }
            }

            SystemProxyToggle.IsChecked = SystemProxyService.IsEnabled();
            TunToggle.IsChecked = yamlInfo.TunEnabled;
        }

        private async void StartStopBtn_Click(object sender, RoutedEventArgs e)
        {
            StartStopBtn.IsEnabled = false;
            try
            {
                var status = _coreManager.GetStatus(_config.CorePath);
                if (status.IsRunning)
                {
                    var res = await _coreManager.StopAsync(_config.CorePath);
                    if (!res.Ok) ConfirmDialog.ShowInfo(this, "停止失败", res.Error);
                }
                else
                {
                    var yamlInfo = YamlHelper.ReadInfo(_config.ConfigPath);
                    var res = await _coreManager.StartAsync(_config.CorePath, _config.ConfigPath, yamlInfo.TunEnabled);
                    if (!res.Ok) ConfirmDialog.ShowInfo(this, "启动失败", res.Error);
                }
            }
            finally
            {
                StartStopBtn.IsEnabled = true;
                RefreshStatus();
            }
        }

        private async void RestartBtn_Click(object sender, RoutedEventArgs e)
        {
            RestartBtn.IsEnabled = false;
            try
            {
                var yamlInfo = YamlHelper.ReadInfo(_config.ConfigPath);
                var res = await _coreManager.RestartAsync(_config.CorePath, _config.ConfigPath, yamlInfo.TunEnabled);
                if (!res.Ok) ConfirmDialog.ShowInfo(this, "重启失败", res.Error);
            }
            finally
            {
                RefreshStatus();
            }
        }

        private async void ReloadBtn_Click(object sender, RoutedEventArgs e)
        {
            ReloadBtn.IsEnabled = false;
            try
            {
                var res = await _coreManager.ReloadConfigAsync(_config.CorePath, _config.ConfigPath);
                if (!res.Ok)
                    ConfirmDialog.ShowInfo(this, "重载配置失败", res.Error);
            }
            finally
            {
                RefreshStatus();
            }
        }

        private void SystemProxyToggle_Click(object sender, RoutedEventArgs e)
        {
            bool enable = SystemProxyToggle.IsChecked == true;
            var yamlInfo = YamlHelper.ReadInfo(_config.ConfigPath);
            try
            {
                SystemProxyService.SetProxy(enable, yamlInfo.ProxyPort);
            }
            catch (Exception ex)
            {
                ConfirmDialog.ShowInfo(this, "系统代理设置失败", ex.Message);
            }
            RefreshStatus();
        }

        private async void TunToggle_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(_config.ConfigPath) || !File.Exists(_config.ConfigPath))
            {
                TunToggle.IsChecked = false;
                ConfirmDialog.ShowInfo(this, "未找到配置文件", "请先在“配置与路径”中指定有效的 config.yaml。");
                return;
            }

            bool enable = TunToggle.IsChecked == true;
            TunToggle.IsEnabled = false;
            try
            {
                YamlHelper.SetTunEnabled(_config.ConfigPath, enable);

                var status = _coreManager.GetStatus(_config.CorePath);
                if (status.IsRunning)
                {
                    if (enable && !CoreManager.IsCurrentProcessElevated())
                    {
                        var res = await _coreManager.RestartAsync(_config.CorePath, _config.ConfigPath, true);
                        if (!res.Ok)
                        {
                            YamlHelper.SetTunEnabled(_config.ConfigPath, false);
                            ConfirmDialog.ShowInfo(this, "开启 TUN 模式失败", res.Error);
                        }
                    }
                    else
                    {
                        var res = await _coreManager.ReloadConfigAsync(_config.CorePath, _config.ConfigPath);
                        if (!res.Ok)
                            await _coreManager.RestartAsync(_config.CorePath, _config.ConfigPath, enable);
                    }
                }
            }
            finally
            {
                TunToggle.IsEnabled = true;
                RefreshStatus();
            }
        }

        private void OpenWebUiBtn_Click(object sender, RoutedEventArgs e)
        {
            string url = (_config.WebUiUrl ?? "").Trim();
            if (string.IsNullOrEmpty(url))
            {
                ConfirmDialog.ShowInfo(this, "未填写 WebUI 地址", "请先在“配置与路径”中填写并保存 WebUI 访问地址。");
                return;
            }

            try
            {
                Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true });
            }
            catch (Exception ex)
            {
                ConfirmDialog.ShowInfo(this, "打开 WebUI 失败", ex.Message);
            }
        }

        private void EditConfigBtn_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(_config.ConfigPath) || !File.Exists(_config.ConfigPath))
            {
                ConfirmDialog.ShowInfo(this, "未找到配置文件", "请先在“配置与路径”中选择有效的 config.yaml 文件。");
                return;
            }

            try
            {
                Process.Start(new ProcessStartInfo { FileName = _config.ConfigPath, UseShellExecute = true });
            }
            catch (Exception ex)
            {
                ConfirmDialog.ShowInfo(this, "打开配置文件失败", ex.Message);
            }
        }

        private void GoToSettingsAutostart_Click(object sender, RoutedEventArgs e)
        {
            TabSettings.IsChecked = true;
        }

        #region Logs

        private static readonly System.Windows.Media.Brush LogInfoBrush = CreateFrozenBrush("#10B981");
        private static readonly System.Windows.Media.Brush LogWarnBrush = CreateFrozenBrush("#F59E0B");
        private static readonly System.Windows.Media.Brush LogErrorBrush = CreateFrozenBrush("#EF4444");

        private static System.Windows.Media.Brush CreateFrozenBrush(string hex)
        {
            var b = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex));
            b.Freeze();
            return b;
        }

        private void OnCoreLogReceived(LogEntry entry)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                System.Windows.Media.Brush color = LogInfoBrush;
                if (entry.Level == "ERROR") color = LogErrorBrush;
                else if (entry.Level == "WARN") color = LogWarnBrush;

                var item = new LogViewItem
                {
                    Time = entry.Time,
                    Level = entry.Level,
                    Message = entry.Message,
                    LevelColor = color
                };

                _allLogs.Add(item);
                if (_allLogs.Count > 1000)
                    _allLogs.RemoveAt(0);

                if (MatchesFilter(item))
                {
                    _filteredLogs.Add(item);
                    if (_filteredLogs.Count > 1000)
                        _filteredLogs.RemoveAt(0);

                    if (_isAutoScroll && _filteredLogs.Count > 0)
                        LogListBox.ScrollIntoView(_filteredLogs[_filteredLogs.Count - 1]);
                }
            }));
        }

        private bool MatchesFilter(LogViewItem item)
        {
            if (_logFilter == "ALL") return true;
            return string.Equals(item.Level, _logFilter, StringComparison.OrdinalIgnoreCase);
        }

        private void LogFilter_Checked(object sender, RoutedEventArgs e)
        {
            if (LogListBox == null) return;
            if (LogFilterInfo.IsChecked == true) _logFilter = "INFO";
            else if (LogFilterWarn.IsChecked == true) _logFilter = "WARN";
            else if (LogFilterError.IsChecked == true) _logFilter = "ERROR";
            else _logFilter = "ALL";

            _filteredLogs.Clear();
            foreach (var item in _allLogs.Where(MatchesFilter))
                _filteredLogs.Add(item);

            if (_isAutoScroll && _filteredLogs.Count > 0)
                LogListBox.ScrollIntoView(_filteredLogs[_filteredLogs.Count - 1]);
        }

        private void PauseLogBtn_Click(object sender, RoutedEventArgs e)
        {
            _isAutoScroll = !_isAutoScroll;
            PauseLogBtn.Content = _isAutoScroll ? "暂停滚动" : "恢复滚动";
        }

        private void ClearLogBtn_Click(object sender, RoutedEventArgs e)
        {
            _allLogs.Clear();
            _filteredLogs.Clear();
        }

        #endregion

        #region Config & Update

        private void BrowseCoreBtn_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog
            {
                Title = "选择 Mihomo 内核程序",
                Filter = "可执行文件 (*.exe)|*.exe|所有文件 (*.*)|*.*"
            };
            if (dlg.ShowDialog() == true)
            {
                _config.CorePath = dlg.FileName;
                _config.Save();
                CorePathBox.Text = _config.CorePath;
                _coreManager.InvalidateVersionCache();
                RefreshStatus();
            }
        }

        private void BrowseConfigBtn_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog
            {
                Title = "选择 Mihomo 配置文件",
                Filter = "YAML 配置 (*.yaml;*.yml)|*.yaml;*.yml|所有文件 (*.*)|*.*"
            };
            if (dlg.ShowDialog() == true)
            {
                _config.ConfigPath = dlg.FileName;
                _config.Save();
                ConfigPathBox.Text = _config.ConfigPath;
                RefreshStatus();
            }
        }

        private void SaveWebUiBtn_Click(object sender, RoutedEventArgs e)
        {
            _config.WebUiUrl = WebUiUrlBox.Text.Trim();
            _config.Save();
            OpenWebUiBtn.ToolTip = _config.WebUiUrl;
            ConfirmDialog.ShowInfo(this, "已保存", "WebUI 地址已保存。");
        }

        private async void CheckUpdateBtn_Click(object sender, RoutedEventArgs e)
        {
            CheckUpdateBtn.IsEnabled = false;
            UpdateStatusText.Text = "正在检查 GitHub 正式版...";
            try
            {
                var rel = await UpdateService.CheckLatestStableAsync();
                if (!rel.Ok)
                {
                    UpdateStatusText.Text = "检查失败";
                    ConfirmDialog.ShowInfo(this, "检查更新失败", rel.Error);
                    return;
                }

                string currentVer = _coreManager.GetCoreVersion(_config.CorePath);
                UpdateStatusText.Text = "最新正式版: " + rel.LatestVersion;

                bool proceed = ConfirmDialog.ShowConfirm(
                    this,
                    "发现 Mihomo 官方正式版",
                    string.Format("当前内核版本：{0}\n最新正式版：{1}\n\n确认后将先下载新版到软件目录，随后自动停止内核完成替换并重启：", currentVer, rel.LatestVersion),
                    Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "mihomo.exe"),
                    "立即更新"
                );

                if (!proceed) return;

                UpdateStatusText.Text = "正在下载并更新...";
                var installRes = await UpdateService.DownloadAndInstallToAppDirAsync(
                    rel, _coreManager, _config.CorePath, _config.ConfigPath);

                if (installRes.Ok)
                {
                    _config.CorePath = installRes.NewCorePath;
                    _config.Save();
                    CorePathBox.Text = _config.CorePath;
                    UpdateStatusText.Text = "已更新至 " + rel.LatestVersion;
                    RefreshStatus();
                    ConfirmDialog.ShowInfo(this, "更新成功", string.Format("Mihomo 内核已更新至 {0} 并存放到软件所在目录。", rel.LatestVersion));
                }
                else
                {
                    UpdateStatusText.Text = "更新失败";
                    ConfirmDialog.ShowInfo(this, "更新失败", installRes.Error);
                }
            }
            finally
            {
                CheckUpdateBtn.IsEnabled = true;
            }
        }

        #endregion

        #region Settings & Autostart

        private void ThemeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isInitializing) return;
            var item = ThemeCombo.SelectedItem as ComboBoxItem;
            string key = item != null && item.Tag != null ? item.Tag.ToString() : "nyanpasu";
            _config.ThemeKey = key;
            _config.Save();
            ThemeService.ApplyTheme(key);
            RefreshStatus();
        }

        private void CloseBehaviorCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isInitializing) return;
            var item = CloseBehaviorCombo.SelectedItem as ComboBoxItem;
            string tag = item != null && item.Tag != null ? item.Tag.ToString() : "tray";
            _config.CloseToTray = tag == "tray";
            _config.Save();
        }

        private void RefreshAutostart()
        {
            Task.Run(() =>
            {
                var res = AutostartService.Detect();
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    _lastAutostartResult = res;
                    AutostartOverviewText.Text = res.SummaryText;

                    if (res.Entries.Count == 0)
                    {
                        AutostartDetailText.Text = "未检测到任何与 Mihomo / Clash 相关的开机自启项。";
                        DisableAutostartBtn.IsEnabled = false;
                    }
                    else
                    {
                        var sb = new StringBuilder();
                        foreach (var entry in res.Entries)
                        {
                            string kind = entry.Kind == "TaskScheduler" ? "任务计划程序" : "注册表启动项";
                            string state = entry.Enabled ? "已启用" : "已禁用";
                            sb.AppendLine(string.Format("• [{0}] {1} ({2})", kind, entry.Name, state));
                            if (!string.IsNullOrWhiteSpace(entry.Command))
                                sb.AppendLine("  命令: " + entry.Command);
                        }
                        AutostartDetailText.Text = sb.ToString().TrimEnd();
                        DisableAutostartBtn.IsEnabled = true;
                    }
                }));
            });
        }

        private void RefreshAutostartBtn_Click(object sender, RoutedEventArgs e)
        {
            AutostartDetailText.Text = "正在重新扫描...";
            RefreshAutostart();
        }

        private async void EnableAutostartBtn_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(_config.CorePath) || !File.Exists(_config.CorePath))
            {
                ConfirmDialog.ShowInfo(this, "缺少内核路径", "请先在“配置与路径”中指定有效的 mihomo.exe。");
                return;
            }
            if (string.IsNullOrWhiteSpace(_config.ConfigPath) || !File.Exists(_config.ConfigPath))
            {
                ConfirmDialog.ShowInfo(this, "缺少配置文件", "请先在“配置与路径”中指定有效的 config.yaml。");
                return;
            }

            if (_lastAutostartResult != null && _lastAutostartResult.IsEnabled)
            {
                bool overwrite = ConfirmDialog.ShowConfirm(
                    this,
                    "检测到已有开机自启",
                    "当前系统已经存在启用的开机自启项。是否仍要创建/覆盖为本软件管理的任务计划自启？",
                    _lastAutostartResult.SummaryText,
                    "继续创建"
                );
                if (!overwrite) return;
            }
            else
            {
                bool confirm = ConfirmDialog.ShowConfirm(
                    this,
                    "创建开机自启任务",
                    "将在 Windows 任务计划程序中创建开机登录自动启动 Mihomo 内核的任务（需管理员权限）：",
                    "任务名称：" + AutostartService.ManagedTaskName,
                    "确认创建"
                );
                if (!confirm) return;
            }

            EnableAutostartBtn.IsEnabled = false;
            try
            {
                var res = await AutostartService.EnableTaskSchedulerAsync(_config.CorePath, _config.ConfigPath);
                if (!res.Ok)
                    ConfirmDialog.ShowInfo(this, "创建开机自启失败", res.Error);
                else
                    ConfirmDialog.ShowInfo(this, "已启用开机自启", "已成功在任务计划程序中创建：" + AutostartService.ManagedTaskName);
            }
            finally
            {
                EnableAutostartBtn.IsEnabled = true;
                RefreshAutostart();
            }
        }

        private async void DisableAutostartBtn_Click(object sender, RoutedEventArgs e)
        {
            if (_lastAutostartResult == null || _lastAutostartResult.Entries.Count == 0)
                return;

            bool confirm = ConfirmDialog.ShowConfirm(
                this,
                "移除已检测的开机自启",
                "将删除以下检测到的开机自启项（若包含任务计划程序项，会请求管理员权限）：",
                AutostartDetailText.Text,
                "确认移除"
            );
            if (!confirm) return;

            DisableAutostartBtn.IsEnabled = false;
            try
            {
                var res = await AutostartService.DisableAllAsync(_lastAutostartResult);
                if (!res.Ok)
                    ConfirmDialog.ShowInfo(this, "移除自启项失败", res.Error);
            }
            finally
            {
                RefreshAutostart();
            }
        }

        #endregion
    }
}
