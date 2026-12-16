using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace MihomoManager.Services
{
    public class OpResult
    {
        public bool Ok { get; set; }
        public string Error { get; set; }

        public static OpResult Success() { return new OpResult { Ok = true, Error = "" }; }
        public static OpResult Fail(string err) { return new OpResult { Ok = false, Error = err }; }
    }

    public class LogEntry
    {
        public string Time { get; set; }
        public string Level { get; set; }
        public string Message { get; set; }
        public string Raw { get; set; }
    }

    public class CoreStatus
    {
        public bool IsRunning { get; set; }
        public int Pid { get; set; }
        public double MemoryMb { get; set; }
        public string Version { get; set; }
        public bool IsAttachedExternal { get; set; }

        public CoreStatus()
        {
            Version = "-";
        }
    }

    public class CoreManager : IDisposable
    {
        private Process _managedProcess;
        private CancellationTokenSource _logStreamCts;
        private string _cachedVersion = "";
        private string _cachedVersionPath = "";
        private bool _isStreamingApiLogs = false;

        public event Action<LogEntry> LogReceived;
        public event Action StatusChanged;

        public static bool IsCurrentProcessElevated()
        {
            using (var identity = WindowsIdentity.GetCurrent())
            {
                var principal = new WindowsPrincipal(identity);
                return principal.IsInRole(WindowsBuiltInRole.Administrator);
            }
        }

        public Process FindRunningProcess(string corePath)
        {
            if (_managedProcess != null)
            {
                try
                {
                    if (!_managedProcess.HasExited)
                        return _managedProcess;
                }
                catch { }
                _managedProcess = null;
            }

            string targetName = string.IsNullOrWhiteSpace(corePath)
                ? "mihomo"
                : Path.GetFileNameWithoutExtension(corePath);

            Process matched = null;
            var allProcs = Process.GetProcesses();
            foreach (var p in allProcs)
            {
                bool isMatch = false;
                try
                {
                    var n = p.ProcessName;
                    if (!n.Equals("MiBox", StringComparison.OrdinalIgnoreCase) &&
                        !n.Equals("MihomoManager", StringComparison.OrdinalIgnoreCase) &&
                        (n.Equals(targetName, StringComparison.OrdinalIgnoreCase) ||
                         n.StartsWith("mihomo", StringComparison.OrdinalIgnoreCase)))
                    {
                        isMatch = true;
                    }
                }
                catch { }

                if (isMatch && matched == null)
                    matched = p;
                else
                    p.Dispose();
            }

            return matched;
        }

        public CoreStatus GetStatus(string corePath)
        {
            var status = new CoreStatus
            {
                Version = GetCoreVersion(corePath)
            };

            var proc = FindRunningProcess(corePath);
            if (proc != null)
            {
                status.Pid = proc.Id;
                status.IsAttachedExternal = (_managedProcess == null || _managedProcess.Id != proc.Id);

                try
                {
                    status.IsRunning = !proc.HasExited;
                }
                catch
                {
                    // Access denied when checking HasExited means the process is alive with higher (admin) privileges
                    status.IsRunning = true;
                }

                try
                {
                    status.MemoryMb = Math.Round(proc.WorkingSet64 / (1024.0 * 1024.0), 1);
                }
                catch
                {
                    status.MemoryMb = 0;
                }
            }

            return status;
        }

        public string GetCoreVersion(string corePath)
        {
            if (string.IsNullOrWhiteSpace(corePath) || !File.Exists(corePath))
                return "未找到内核";

            if (_cachedVersionPath == corePath && !string.IsNullOrEmpty(_cachedVersion))
                return _cachedVersion;

            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = corePath,
                    Arguments = "-v",
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    CreateNoWindow = true
                };
                using (var p = Process.Start(psi))
                {
                    string output = p.StandardOutput.ReadToEnd();
                    p.WaitForExit(2000);
                    var m = Regex.Match(output, @"v?\d+\.\d+\.\d+(-[a-zA-Z0-9\.]+)?");
                    if (m.Success)
                    {
                        _cachedVersion = m.Value.StartsWith("v") ? m.Value : "v" + m.Value;
                        _cachedVersionPath = corePath;
                        return _cachedVersion;
                    }
                }
            }
            catch { }

            return "未知版本";
        }

        public void InvalidateVersionCache()
        {
            _cachedVersion = "";
            _cachedVersionPath = "";
        }

        public async Task<OpResult> StartAsync(string corePath, string configPath, bool elevated = false)
        {
            if (string.IsNullOrWhiteSpace(corePath) || !File.Exists(corePath))
                return OpResult.Fail("未找到 Mihomo 内核文件，请在“配置与路径”中指定 mihomo.exe。");

            if (string.IsNullOrWhiteSpace(configPath) || !File.Exists(configPath))
                return OpResult.Fail("未找到配置文件，请在“配置与路径”中指定 config.yaml。");

            if (FindRunningProcess(corePath) != null)
                return OpResult.Success();

            string workDir = Path.GetDirectoryName(configPath);
            string args = string.Format("-d \"{0}\" -f \"{1}\"", workDir, configPath);

            try
            {
                StopApiLogStream();

                if (elevated && !IsCurrentProcessElevated())
                {
                    var psi = new ProcessStartInfo
                    {
                        FileName = corePath,
                        Arguments = args,
                        WorkingDirectory = workDir,
                        UseShellExecute = true,
                        Verb = "runas",
                        WindowStyle = ProcessWindowStyle.Hidden
                    };
                    Process.Start(psi);
                    EmitLocalLog("INFO", "已请求管理员权限启动 Mihomo 内核。");
                }
                else
                {
                    var psi = new ProcessStartInfo
                    {
                        FileName = corePath,
                        Arguments = args,
                        WorkingDirectory = workDir,
                        UseShellExecute = false,
                        CreateNoWindow = true,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                        StandardOutputEncoding = Encoding.UTF8,
                        StandardErrorEncoding = Encoding.UTF8
                    };

                    var proc = new Process { StartInfo = psi, EnableRaisingEvents = true };
                    proc.OutputDataReceived += (s, e) => { if (e.Data != null) ParseAndEmitLine(e.Data, false); };
                    proc.ErrorDataReceived += (s, e) => { if (e.Data != null) ParseAndEmitLine(e.Data, true); };
                    proc.Exited += (s, e) =>
                    {
                        EmitLocalLog("WARN", "Mihomo 内核进程已退出。");
                        if (StatusChanged != null) StatusChanged();
                    };

                    proc.Start();
                    proc.BeginOutputReadLine();
                    proc.BeginErrorReadLine();
                    _managedProcess = proc;
                }

                await Task.Delay(500);
                if (StatusChanged != null) StatusChanged();
                return OpResult.Success();
            }
            catch (System.ComponentModel.Win32Exception ex)
            {
                if (ex.NativeErrorCode == 1223)
                    return OpResult.Fail("已取消管理员权限授权，内核未启动。");
                return OpResult.Fail("启动内核失败：" + ex.Message);
            }
            catch (Exception ex)
            {
                return OpResult.Fail("启动内核失败：" + ex.Message);
            }
        }

        public async Task<OpResult> StopAsync(string corePath)
        {
            StopApiLogStream();
            var proc = FindRunningProcess(corePath);
            if (proc == null)
            {
                if (StatusChanged != null) StatusChanged();
                return OpResult.Success();
            }

            bool needElevatedKill = false;
            try
            {
                proc.Kill();
                proc.WaitForExit(3000);
                _managedProcess = null;
                EmitLocalLog("INFO", "Mihomo 内核已停止。");
                if (StatusChanged != null) StatusChanged();
                return OpResult.Success();
            }
            catch
            {
                needElevatedKill = true;
            }

            if (needElevatedKill)
            {
                try
                {
                    var psi = new ProcessStartInfo
                    {
                        FileName = "taskkill.exe",
                        Arguments = "/F /PID " + proc.Id,
                        UseShellExecute = true,
                        Verb = "runas",
                        WindowStyle = ProcessWindowStyle.Hidden
                    };
                    var killer = Process.Start(psi);
                    await Task.Run(() => { if (killer != null) killer.WaitForExit(5000); });
                    _managedProcess = null;
                    EmitLocalLog("INFO", "已通过管理员权限停止 Mihomo 内核。");
                    if (StatusChanged != null) StatusChanged();
                    return OpResult.Success();
                }
                catch (Exception ex)
                {
                    return OpResult.Fail("停止内核失败：" + ex.Message);
                }
            }
            return OpResult.Success();
        }

        public async Task<OpResult> RestartAsync(string corePath, string configPath, bool elevated = false)
        {
            var stopRes = await StopAsync(corePath);
            if (!stopRes.Ok) return stopRes;
            await Task.Delay(300);
            return await StartAsync(corePath, configPath, elevated);
        }

        public async Task<OpResult> ReloadConfigAsync(string corePath, string configPath)
        {
            var yamlInfo = YamlHelper.ReadInfo(configPath);
            string controller = NormalizeController(yamlInfo.ExternalController);
            if (string.IsNullOrEmpty(controller))
                return await RestartAsync(corePath, configPath, yamlInfo.TunEnabled);

            try
            {
                using (var client = new HttpClient { Timeout = TimeSpan.FromSeconds(5) })
                {
                    if (!string.IsNullOrEmpty(yamlInfo.Secret))
                        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", yamlInfo.Secret);

                    var payload = new JavaScriptSerializer().Serialize(new { path = configPath });
                    var content = new StringContent(payload, Encoding.UTF8, "application/json");
                    var resp = await client.PutAsync("http://" + controller + "/configs?force=true", content);
                    if (resp.IsSuccessStatusCode)
                    {
                        EmitLocalLog("INFO", "配置热重载成功。");
                        return OpResult.Success();
                    }
                    var errBody = await resp.Content.ReadAsStringAsync();
                    return OpResult.Fail(string.Format("重载返回 {0}: {1}", (int)resp.StatusCode, errBody));
                }
            }
            catch (Exception ex)
            {
                return OpResult.Fail(string.Format("无法连接内核控制接口 ({0})：{1}", controller, ex.Message));
            }
        }

        public void EnsureApiLogStreamIfNeeded(string corePath, string configPath)
        {
            var proc = FindRunningProcess(corePath);
            if (proc == null)
            {
                StopApiLogStream();
                return;
            }

            if (_managedProcess != null && _managedProcess.Id == proc.Id)
                return;

            if (_isStreamingApiLogs)
                return;

            var yamlInfo = YamlHelper.ReadInfo(configPath);
            string controller = NormalizeController(yamlInfo.ExternalController);
            if (string.IsNullOrEmpty(controller))
                return;

            _isStreamingApiLogs = true;
            _logStreamCts = new CancellationTokenSource();
            var token = _logStreamCts.Token;

            Task.Run(async () =>
            {
                try
                {
                    using (var client = new HttpClient { Timeout = Timeout.InfiniteTimeSpan })
                    {
                        if (!string.IsNullOrEmpty(yamlInfo.Secret))
                            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", yamlInfo.Secret);

                        using (var resp = await client.GetAsync("http://" + controller + "/logs?level=info", HttpCompletionOption.ResponseHeadersRead, token))
                        using (var stream = await resp.Content.ReadAsStreamAsync())
                        using (var reader = new StreamReader(stream, Encoding.UTF8))
                        {
                            EmitLocalLog("INFO", string.Format("已连接至后台运行的 Mihomo 日志流 ({0})。", controller));
                            var ser = new JavaScriptSerializer();
                            while (!token.IsCancellationRequested && !reader.EndOfStream)
                            {
                                var line = await reader.ReadLineAsync();
                                if (string.IsNullOrWhiteSpace(line)) continue;
                                try
                                {
                                    var dict = ser.Deserialize<Dictionary<string, object>>(line);
                                    if (dict != null && dict.ContainsKey("payload"))
                                    {
                                        string type = dict.ContainsKey("type") && dict["type"] != null ? dict["type"].ToString() : "info";
                                        string msg = dict["payload"] != null ? dict["payload"].ToString() : "";
                                        EmitLocalLog(MapLevel(type), msg);
                                    }
                                }
                                catch
                                {
                                    ParseAndEmitLine(line, false);
                                }
                            }
                        }
                    }
                }
                catch
                {
                    // Stream ended
                }
                finally
                {
                    _isStreamingApiLogs = false;
                }
            }, token);
        }

        private void StopApiLogStream()
        {
            _isStreamingApiLogs = false;
            try
            {
                if (_logStreamCts != null)
                {
                    _logStreamCts.Cancel();
                    _logStreamCts.Dispose();
                }
            }
            catch { }
            _logStreamCts = null;
        }

        private static string NormalizeController(string ec)
        {
            if (string.IsNullOrWhiteSpace(ec)) return "";
            ec = ec.Trim();
            if (ec.StartsWith(":")) return "127.0.0.1" + ec;
            if (ec.StartsWith("0.0.0.0:")) return "127.0.0.1:" + ec.Substring(8);
            return ec;
        }

        private static string MapLevel(string level)
        {
            if (string.IsNullOrEmpty(level)) return "INFO";
            var l = level.ToUpperInvariant();
            if (l.Contains("ERR") || l.Contains("FATAL")) return "ERROR";
            if (l.Contains("WARN")) return "WARN";
            return "INFO";
        }

        private void EmitLocalLog(string level, string msg)
        {
            if (LogReceived != null)
            {
                string now = DateTime.Now.ToString("HH:mm:ss");
                LogReceived(new LogEntry
                {
                    Time = now,
                    Level = level,
                    Message = msg,
                    Raw = string.Format("[{0}] [{1}] {2}", now, level, msg)
                });
            }
        }

        private void ParseAndEmitLine(string line, bool isStdErr)
        {
            string level = isStdErr ? "ERROR" : "INFO";
            if (line.IndexOf("level=error", StringComparison.OrdinalIgnoreCase) >= 0 ||
                line.IndexOf("level=fatal", StringComparison.OrdinalIgnoreCase) >= 0)
                level = "ERROR";
            else if (line.IndexOf("level=warning", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     line.IndexOf("level=warn", StringComparison.OrdinalIgnoreCase) >= 0)
                level = "WARN";

            string msg = line;
            var m = Regex.Match(line, @"msg=""(.*)""");
            if (m.Success)
                msg = m.Groups[1].Value;

            if (LogReceived != null)
            {
                LogReceived(new LogEntry
                {
                    Time = DateTime.Now.ToString("HH:mm:ss"),
                    Level = level,
                    Message = msg,
                    Raw = line
                });
            }
        }

        public void Dispose()
        {
            StopApiLogStream();
        }
    }
}
