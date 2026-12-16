using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace MihomoManager.Services
{
    public class AutostartEntry
    {
        public string Kind { get; set; }
        public string Name { get; set; }
        public string Command { get; set; }
        public bool Enabled { get; set; }
    }

    public class AutostartDetectionResult
    {
        public List<AutostartEntry> Entries { get; set; }

        public AutostartDetectionResult()
        {
            Entries = new List<AutostartEntry>();
        }

        public bool IsEnabled
        {
            get { return Entries.Any(e => e.Enabled); }
        }

        public string SummaryText
        {
            get
            {
                var active = Entries.Where(e => e.Enabled).ToList();
                if (active.Count == 0)
                {
                    if (Entries.Count > 0)
                        return string.Format("已检测到 {0}（当前已禁用）", Entries[0].Name);
                    return "未检测到开机自启";
                }
                var first = active[0];
                string kindLabel = first.Kind == "TaskScheduler" ? "任务计划程序" : "注册表启动项";
                return active.Count == 1
                    ? string.Format("{0}（已启用：{1}）", kindLabel, first.Name)
                    : string.Format("{0}等 {1} 项（已启用）", kindLabel, active.Count);
            }
        }
    }

    public static class AutostartService
    {
        public const string ManagedTaskName = "MihomoCoreAutostart";

        public static AutostartDetectionResult Detect()
        {
            var result = new AutostartDetectionResult();

            try
            {
                var type = Type.GetTypeFromProgID("Schedule.Service");
                if (type != null)
                {
                    dynamic service = Activator.CreateInstance(type);
                    service.Connect();
                    dynamic rootFolder = service.GetFolder("\\");
                    ScanFolder(rootFolder, result.Entries);
                }
            }
            catch { }

            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", false))
                {
                    if (key != null)
                    {
                        foreach (var valName in key.GetValueNames())
                        {
                            var valObj = key.GetValue(valName);
                            var cmd = valObj != null ? valObj.ToString() : "";
                            if (IsMihomoRelated(valName, cmd))
                            {
                                result.Entries.Add(new AutostartEntry
                                {
                                    Kind = "Registry",
                                    Name = valName,
                                    Command = cmd,
                                    Enabled = true
                                });
                            }
                        }
                    }
                }
            }
            catch { }

            return result;
        }

        private static void ScanFolder(dynamic folder, List<AutostartEntry> list)
        {
            try
            {
                dynamic tasks = folder.GetTasks(1);
                foreach (dynamic task in tasks)
                {
                    try
                    {
                        string name = task.Name;
                        string path = task.Path;
                        bool enabled = task.Enabled;
                        dynamic def = task.Definition;
                        string cmd = "";
                        foreach (dynamic action in def.Actions)
                        {
                            if (action.Type == 0)
                            {
                                cmd = string.Format("{0} {1}", action.Path, action.Arguments).Trim();
                                break;
                            }
                        }

                        if (IsMihomoRelated(name, cmd) || IsMihomoRelated(path, cmd))
                        {
                            list.Add(new AutostartEntry
                            {
                                Kind = "TaskScheduler",
                                Name = path.TrimStart('\\'),
                                Command = cmd,
                                Enabled = enabled
                            });
                        }
                    }
                    catch { }
                }

                dynamic subFolders = folder.GetFolders(0);
                foreach (dynamic sub in subFolders)
                {
                    ScanFolder(sub, list);
                }
            }
            catch { }
        }

        private static bool IsMihomoRelated(string name, string cmd)
        {
            string combined = (name + " " + cmd).ToLowerInvariant();
            return combined.Contains("mihomo") || combined.Contains("clash");
        }

        public static async Task<OpResult> EnableTaskSchedulerAsync(string corePath, string configPath)
        {
            if (string.IsNullOrWhiteSpace(corePath) || !File.Exists(corePath))
                return OpResult.Fail("请先指定有效的 mihomo.exe 路径。");
            if (string.IsNullOrWhiteSpace(configPath) || !File.Exists(configPath))
                return OpResult.Fail("请先指定有效的 config.yaml 路径。");

            string workDir = Path.GetDirectoryName(configPath);
            string taskRun = string.Format("\\\"{0}\\\" -d \\\"{1}\\\" -f \\\"{2}\\\"", corePath, workDir, configPath);
            string args = string.Format("/Create /TN \"{0}\" /TR \"{1}\" /SC ONLOGON /RL HIGHEST /F", ManagedTaskName, taskRun);

            return await RunSchtasksElevatedAsync(args);
        }

        public static async Task<OpResult> DisableAllAsync(AutostartDetectionResult current)
        {
            foreach (var entry in current.Entries)
            {
                if (entry.Kind == "Registry")
                {
                    try
                    {
                        using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true))
                        {
                            if (key != null) key.DeleteValue(entry.Name, false);
                        }
                    }
                    catch (Exception ex)
                    {
                        return OpResult.Fail("移除注册表启动项失败：" + ex.Message);
                    }
                }
                else if (entry.Kind == "TaskScheduler")
                {
                    var res = await RunSchtasksElevatedAsync(string.Format("/Delete /TN \"{0}\" /F", entry.Name));
                    if (!res.Ok) return res;
                }
            }

            return OpResult.Success();
        }

        private static async Task<OpResult> RunSchtasksElevatedAsync(string args)
        {
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = "schtasks.exe",
                    Arguments = args,
                    UseShellExecute = true,
                    Verb = CoreManager.IsCurrentProcessElevated() ? "" : "runas",
                    WindowStyle = ProcessWindowStyle.Hidden
                };
                var proc = Process.Start(psi);
                if (proc == null)
                    return OpResult.Fail("无法启动任务计划程序配置命令。");

                await Task.Run(() => proc.WaitForExit(10000));
                if (proc.ExitCode == 0)
                    return OpResult.Success();

                return OpResult.Fail("schtasks 返回错误码 " + proc.ExitCode);
            }
            catch (System.ComponentModel.Win32Exception ex)
            {
                if (ex.NativeErrorCode == 1223)
                    return OpResult.Fail("已取消管理员权限授权。");
                return OpResult.Fail(ex.Message);
            }
            catch (Exception ex)
            {
                return OpResult.Fail(ex.Message);
            }
        }
    }
}
