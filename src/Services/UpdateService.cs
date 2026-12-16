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
            string archKeyword = Environment.Is64BitOperatingSystem ? "windows-amd64" : "windows-386";

            // 1. Try GitHub API first
            try
            {
                using (var client = new HttpClient { Timeout = TimeSpan.FromSeconds(12) })
                {
                    client.DefaultRequestHeaders.UserAgent.ParseAdd("MiBox/1.0");
                    var resp = await client.GetAsync(LatestReleaseApi);
                    if (resp.IsSuccessStatusCode)
                    {
                        var json = await resp.Content.ReadAsStringAsync();
                        var ser = new JavaScriptSerializer();
                        var root = ser.Deserialize<Dictionary<string, object>>(json);

                        string tag = root.ContainsKey("tag_name") && root["tag_name"] != null ? root["tag_name"].ToString() : "";
                        var assetsObj = root.ContainsKey("assets") ? root["assets"] as object[] : null;

                        if (!string.IsNullOrEmpty(tag) && assetsObj != null)
                        {
                            var pairs = new List<KeyValuePair<string, string>>();
                            foreach (var item in assetsObj)
                            {
                                var asset = item as Dictionary<string, object>;
                                if (asset == null) continue;
                                string name = asset.ContainsKey("name") && asset["name"] != null ? asset["name"].ToString() : "";
                                string url = asset.ContainsKey("browser_download_url") && asset["browser_download_url"] != null ? asset["browser_download_url"].ToString() : "";
                                if (!string.IsNullOrEmpty(name) && !string.IsNullOrEmpty(url))
                                    pairs.Add(new KeyValuePair<string, string>(name, url));
                            }
                            var picked = PickBestAsset(tag, archKeyword, pairs);
                            if (picked.Ok) return picked;
                        }
                    }
                }
            }
            catch { }

            // 2. Fallback to GitHub web release redirect + expanded_assets (zero API rate limit)
            try
            {
                var handler = new HttpClientHandler { AllowAutoRedirect = true };
                using (var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(15) })
                {
                    client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) MiBox/1.0");
                    var resp = await client.GetAsync("https://github.com/MetaCubeX/mihomo/releases/latest");
                    resp.EnsureSuccessStatusCode();

                    string finalUrl = resp.RequestMessage.RequestUri.ToString();
                    int tagIdx = finalUrl.LastIndexOf("/tag/", StringComparison.OrdinalIgnoreCase);
                    if (tagIdx < 0)
                        return new ReleaseCheckResult { Ok = false, Error = "无法从 GitHub 发布页解析最新版本号。" };

                    string tag = finalUrl.Substring(tagIdx + 5).TrimEnd('/');
                    string assetsHtml = await client.GetStringAsync("https://github.com/MetaCubeX/mihomo/releases/expanded_assets/" + tag);

                    var pairs = new List<KeyValuePair<string, string>>();
                    var matches = System.Text.RegularExpressions.Regex.Matches(
                        assetsHtml,
                        @"href=""(/MetaCubeX/mihomo/releases/download/[^""]+/([^""/]+\.zip))""",
                        System.Text.RegularExpressions.RegexOptions.IgnoreCase);

                    foreach (System.Text.RegularExpressions.Match m in matches)
                    {
                        string relPath = m.Groups[1].Value;
                        string fileName = m.Groups[2].Value;
                        pairs.Add(new KeyValuePair<string, string>(fileName, "https://github.com" + relPath));
                    }

                    return PickBestAsset(tag, archKeyword, pairs);
                }
            }
            catch (Exception ex)
            {
                return new ReleaseCheckResult { Ok = false, Error = "检查更新失败：" + ex.Message };
            }
        }

        private static ReleaseCheckResult PickBestAsset(string tag, string archKeyword, List<KeyValuePair<string, string>> assets)
        {
            string bestUrl = null;
            string bestName = null;

            foreach (var kv in assets)
            {
                string name = kv.Key;
                if (name.StartsWith("mihomo-" + archKeyword + "-v", StringComparison.OrdinalIgnoreCase) &&
                    name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) &&
                    !name.Contains("compatible") &&
                    !name.Contains("go"))
                {
                    bestUrl = kv.Value;
                    bestName = name;
                    break;
                }
            }

            if (string.IsNullOrEmpty(bestUrl))
            {
                foreach (var kv in assets)
                {
                    string name = kv.Key;
                    if (name.Contains(archKeyword) && name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                    {
                        bestUrl = kv.Value;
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
