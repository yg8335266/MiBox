using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace MihomoManager.Services
{
    public class ReleaseCheckResult
    {
        public bool Ok { get; set; }
        public string LatestVersion { get; set; }
        public string DownloadUrl { get; set; }
        public string AssetName { get; set; }
        public string Error { get; set; }
    }

    public class UpdateInstallResult
    {
        public bool Ok { get; set; }
        public string NewCorePath { get; set; }
        public string Error { get; set; }
    }

    public static class UpdateService
    {
        private const string LatestReleaseApi = "https://api.github.com/repos/MetaCubeX/mihomo/releases/latest";

        static UpdateService()
        {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | SecurityProtocolType.Tls11 | SecurityProtocolType.Tls;
        }

        public static async Task<ReleaseCheckResult> CheckLatestStableAsync()
        {
            try
            {
                using (var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) })
                {
                    client.DefaultRequestHeaders.UserAgent.ParseAdd("MihomoManager/1.0");
                    var json = await client.GetStringAsync(LatestReleaseApi);
                    var ser = new JavaScriptSerializer();
                    var root = ser.Deserialize<Dictionary<string, object>>(json);

                    string tag = root.ContainsKey("tag_name") && root["tag_name"] != null ? root["tag_name"].ToString() : "";
                    var assetsObj = root.ContainsKey("assets") ? root["assets"] as object[] : null;

                    if (string.IsNullOrEmpty(tag) || assetsObj == null)
                        return new ReleaseCheckResult { Ok = false, Error = "解析 GitHub Release 信息失败。" };

                    string archKeyword = Environment.Is64BitOperatingSystem ? "windows-amd64" : "windows-386";
                    string bestUrl = null;
                    string bestName = null;

                    foreach (var item in assetsObj)
                    {
                        var asset = item as Dictionary<string, object>;
                        if (asset == null) continue;
                        string name = asset.ContainsKey("name") && asset["name"] != null ? asset["name"].ToString() : "";
                        string url = asset.ContainsKey("browser_download_url") && asset["browser_download_url"] != null ? asset["browser_download_url"].ToString() : "";

                        if (name.StartsWith("mihomo-" + archKeyword + "-v", StringComparison.OrdinalIgnoreCase) &&
                            name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) &&
                            !name.Contains("compatible") &&
                            !name.Contains("go"))
                        {
                            bestUrl = url;
                            bestName = name;
                            break;
                        }
                    }

                    if (string.IsNullOrEmpty(bestUrl))
                    {
                        foreach (var item in assetsObj)
                        {
                            var asset = item as Dictionary<string, object>;
                            if (asset == null) continue;
                            string name = asset.ContainsKey("name") && asset["name"] != null ? asset["name"].ToString() : "";
                            string url = asset.ContainsKey("browser_download_url") && asset["browser_download_url"] != null ? asset["browser_download_url"].ToString() : "";
                            if (name.Contains(archKeyword) && name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                            {
                                bestUrl = url;
                                bestName = name;
                                break;
                            }
                        }
                    }

                    if (string.IsNullOrEmpty(bestUrl))
                        return new ReleaseCheckResult { Ok = false, Error = "未找到适用于 " + archKeyword + " 的正式版压缩包。" };

                    return new ReleaseCheckResult
                    {
                        Ok = true,
                        LatestVersion = tag,
                        DownloadUrl = bestUrl,
                        AssetName = bestName
                    };
                }
            }
            catch (Exception ex)
            {
                return new ReleaseCheckResult { Ok = false, Error = "检查更新失败：" + ex.Message };
            }
        }

        public static async Task<UpdateInstallResult> DownloadAndInstallToAppDirAsync(
            ReleaseCheckResult release, CoreManager coreManager, string currentCorePath, string configPath)
        {
            string appDir = AppDomain.CurrentDomain.BaseDirectory;
            string zipPath = Path.Combine(appDir, release.AssetName);

            string targetExe = Path.Combine(appDir, "mihomo.exe");
            if (!string.IsNullOrWhiteSpace(currentCorePath) && File.Exists(currentCorePath))
            {
                string currentDir = Path.GetDirectoryName(currentCorePath) ?? "";
                if (string.Equals(currentDir.TrimEnd('\\'), appDir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                    targetExe = currentCorePath;
            }
            string backupExe = targetExe + ".bak";

            bool wasRunning = false;
            var runningProc = coreManager.FindRunningProcess(currentCorePath);
            if (runningProc != null)
            {
                wasRunning = true;
                runningProc.Dispose();
            }

            try
            {
                // 1. Download while Mihomo is still running (in case GitHub needs proxy)
                using (var client = new HttpClient { Timeout = TimeSpan.FromMinutes(3) })
                {
                    client.DefaultRequestHeaders.UserAgent.ParseAdd("MihomoManager/1.0");
                    using (var resp = await client.GetAsync(release.DownloadUrl, HttpCompletionOption.ResponseHeadersRead))
                    {
                        resp.EnsureSuccessStatusCode();
                        using (var fs = new FileStream(zipPath, FileMode.Create, FileAccess.Write, FileShare.None))
                        {
                            await resp.Content.CopyToAsync(fs);
                        }
                    }
                }

                // 2. Stop running core right before replacing executable
                if (wasRunning)
                {
                    var stopRes = await coreManager.StopAsync(currentCorePath);
                    if (!stopRes.Ok)
                        return new UpdateInstallResult { Ok = false, NewCorePath = currentCorePath, Error = "无法停止正在运行的内核：" + stopRes.Error };
                    await Task.Delay(400);
                }

                // 3. Extract and replace
                using (var archive = ZipFile.OpenRead(zipPath))
                {
                    var exeEntry = archive.Entries.FirstOrDefault(e =>
                        e.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase));

                    if (exeEntry == null)
                        return new UpdateInstallResult { Ok = false, NewCorePath = currentCorePath, Error = "压缩包内未找到 .exe 文件。" };

                    if (File.Exists(targetExe))
                    {
                        if (File.Exists(backupExe)) File.Delete(backupExe);
                        File.Move(targetExe, backupExe);
                    }

                    exeEntry.ExtractToFile(targetExe, true);
                }

                coreManager.InvalidateVersionCache();

                if (wasRunning && File.Exists(configPath))
                {
                    var yamlInfo = YamlHelper.ReadInfo(configPath);
                    await coreManager.StartAsync(targetExe, configPath, yamlInfo.TunEnabled);
                }

                return new UpdateInstallResult { Ok = true, NewCorePath = targetExe, Error = "" };
            }
            catch (Exception ex)
            {
                try
                {
                    if (!File.Exists(targetExe) && File.Exists(backupExe))
                        File.Move(backupExe, targetExe);
                }
                catch { }
                return new UpdateInstallResult { Ok = false, NewCorePath = currentCorePath, Error = "更新安装失败：" + ex.Message };
            }
            finally
            {
                try { if (File.Exists(zipPath)) File.Delete(zipPath); } catch { }
            }
        }
    }
}
