// AppUpdater.cs - GitHub version check and one-click self-updater for RobloxMulti
// C# 5 compatible (.NET Framework 4.x csc.exe). Zero NuGet, zero cookies stored.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace RobloxMulti
{
    internal sealed class UpdateCheckResult
    {
        bool success;
        string error;
        Version currentVersion;
        Version latestVersion;
        bool hasUpdate;
        string sourceKind;
        string tagOrCommit;
        string summary;
        string exeDownloadUrl;
        string zipDownloadUrl;
        string pageUrl;

        public UpdateCheckResult()
        {
            error = "";
            sourceKind = "";
            tagOrCommit = "";
            summary = "";
            exeDownloadUrl = "";
            zipDownloadUrl = "";
            pageUrl = AppUpdater.RepoWebUrl;
        }

        public bool Success { get { return success; } set { success = value; } }
        public string Error { get { return error; } set { error = value ?? ""; } }
        public Version CurrentVersion { get { return currentVersion; } set { currentVersion = value; } }
        public Version LatestVersion { get { return latestVersion; } set { latestVersion = value; } }
        public bool HasUpdate { get { return hasUpdate; } set { hasUpdate = value; } }
        public string SourceKind { get { return sourceKind; } set { sourceKind = value ?? ""; } }
        public string TagOrCommit { get { return tagOrCommit; } set { tagOrCommit = value ?? ""; } }
        public string Summary { get { return summary; } set { summary = value ?? ""; } }
        public string ExeDownloadUrl { get { return exeDownloadUrl; } set { exeDownloadUrl = value ?? ""; } }
        public string ZipDownloadUrl { get { return zipDownloadUrl; } set { zipDownloadUrl = value ?? ""; } }
        public string PageUrl { get { return pageUrl; } set { pageUrl = string.IsNullOrEmpty(value) ? AppUpdater.RepoWebUrl : value; } }
    }

    internal static class AppUpdater
    {
        public const string RepoOwner = "sahapapsir-glitch";
        public const string RepoName = "Roblox-Muti-eiei";
        public const string RepoBranch = "main";
        public const string RepoWebUrl = "https://github.com/" + RepoOwner + "/" + RepoName;

        const string LatestReleaseApiUrl = "https://api.github.com/repos/" + RepoOwner + "/" + RepoName + "/releases/latest";
        const string MainCommitApiUrl = "https://api.github.com/repos/" + RepoOwner + "/" + RepoName + "/commits/" + RepoBranch;
        const string RawMainSourceUrl = "https://raw.githubusercontent.com/" + RepoOwner + "/" + RepoName + "/" + RepoBranch + "/src/RobloxMulti.cs";
        const string RawMainExeUrl = "https://raw.githubusercontent.com/" + RepoOwner + "/" + RepoName + "/" + RepoBranch + "/dist/RobloxMulti.exe";
        const string MainZipUrl = "https://codeload.github.com/" + RepoOwner + "/" + RepoName + "/zip/refs/heads/" + RepoBranch;

        const int MinExeBytes = 32 * 1024;
        const int MinZipBytes = 10 * 1024;

        static readonly Regex AssemblyVersionRegex = new Regex(
            @"AssemblyVersion\s*\(\s*""([0-9]+(?:\.[0-9]+){1,3})""\s*\)",
            RegexOptions.Compiled);

        static readonly Regex VersionExtractRegex = new Regex(
            @"([0-9]+(?:\.[0-9]+){1,3})",
            RegexOptions.Compiled);

        public static Version GetCurrentVersion()
        {
            try
            {
                Version v = Assembly.GetExecutingAssembly().GetName().Version;
                if (v != null) return NormalizeVersion(v);
            }
            catch { }
            return new Version(1, 7, 0, 0);
        }

        public static Version NormalizeVersion(Version v)
        {
            if (v == null) return new Version(0, 0, 0, 0);
            int major = v.Major < 0 ? 0 : v.Major;
            int minor = v.Minor < 0 ? 0 : v.Minor;
            int build = v.Build < 0 ? 0 : v.Build;
            int rev = v.Revision < 0 ? 0 : v.Revision;
            return new Version(major, minor, build, rev);
        }

        public static string FormatVersion(Version v)
        {
            if (v == null) return "v0.0.0";
            Version n = NormalizeVersion(v);
            if (n.Revision > 0)
                return "v" + n.Major + "." + n.Minor + "." + n.Build + "." + n.Revision;
            return "v" + n.Major + "." + n.Minor + "." + n.Build;
        }

        public static Version ParseVersion(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            string s = text.Trim();
            if (s.StartsWith("v", StringComparison.OrdinalIgnoreCase))
                s = s.Substring(1).Trim();
            Match m = VersionExtractRegex.Match(s);
            if (!m.Success) return null;

            Version parsed;
            if (!Version.TryParse(m.Groups[1].Value, out parsed))
                return null;
            return NormalizeVersion(parsed);
        }

        public static Version ParseAssemblyVersionFromSource(string sourceCode)
        {
            if (string.IsNullOrEmpty(sourceCode)) return null;
            Match m = AssemblyVersionRegex.Match(sourceCode);
            if (!m.Success) return null;
            return ParseVersion(m.Groups[1].Value);
        }

        public static int CompareVersions(Version a, Version b)
        {
            return NormalizeVersion(a).CompareTo(NormalizeVersion(b));
        }

        public static string DetectRepoRoot(string exePath)
        {
            if (string.IsNullOrEmpty(exePath)) return null;
            try
            {
                string fullExe = Path.GetFullPath(exePath);
                string exeDir = Path.GetDirectoryName(fullExe);
                if (string.IsNullOrEmpty(exeDir)) return null;

                string dirName = Path.GetFileName(exeDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                if (!string.Equals(dirName, "dist", StringComparison.OrdinalIgnoreCase))
                    return null;

                string parent = Path.GetDirectoryName(exeDir);
                if (string.IsNullOrEmpty(parent)) return null;

                bool hasBuild = File.Exists(Path.Combine(parent, "build.bat"));
                bool hasSrc = Directory.Exists(Path.Combine(parent, "src"));
                if (hasBuild || hasSrc) return parent;
            }
            catch { }
            return null;
        }

        public static string GetInstallTargetDescription()
        {
            string exePath = GetCurrentExePath();
            string repoRoot = DetectRepoRoot(exePath);
            if (!string.IsNullOrEmpty(repoRoot))
                return "โฟลเดอร์โปรเจกต์: " + repoRoot;
            return "ไฟล์โปรแกรม: " + exePath;
        }

        public static string GetCurrentExePath()
        {
            try
            {
                string p = Application.ExecutablePath;
                if (!string.IsNullOrEmpty(p)) return Path.GetFullPath(p);
            }
            catch { }
            try
            {
                string loc = Assembly.GetExecutingAssembly().Location;
                if (!string.IsNullOrEmpty(loc)) return Path.GetFullPath(loc);
            }
            catch { }
            return "RobloxMulti.exe";
        }

        public static bool IsAllowedDownloadUrl(string url)
        {
            if (string.IsNullOrEmpty(url)) return false;
            Uri uri;
            if (!Uri.TryCreate(url, UriKind.Absolute, out uri)) return false;
            if (!string.Equals(uri.Scheme, "https", StringComparison.OrdinalIgnoreCase)) return false;

            string host = (uri.Host ?? "").ToLowerInvariant();
            if (host == "github.com" ||
                host == "api.github.com" ||
                host == "codeload.github.com" ||
                host == "raw.githubusercontent.com" ||
                host == "objects.githubusercontent.com" ||
                host == "release-assets.githubusercontent.com")
            {
                return true;
            }
            return false;
        }

        public static bool IsValidPeHeader(byte[] bytes)
        {
            if (bytes == null || bytes.Length < MinExeBytes) return false;
            return bytes[0] == 0x4D && bytes[1] == 0x5A; // "MZ"
        }

        public static bool IsValidPeFile(string filePath)
        {
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath)) return false;
            try
            {
                FileInfo fi = new FileInfo(filePath);
                if (fi.Length < MinExeBytes) return false;
                byte[] header = new byte[2];
                using (FileStream fs = File.OpenRead(filePath))
                {
                    if (fs.Read(header, 0, 2) < 2) return false;
                }
                return header[0] == 0x4D && header[1] == 0x5A;
            }
            catch
            {
                return false;
            }
        }

        public static bool IsValidZipHeader(byte[] bytes)
        {
            if (bytes == null || bytes.Length < MinZipBytes) return false;
            return bytes[0] == 0x50 && bytes[1] == 0x4B && bytes[2] == 0x03 && bytes[3] == 0x04;
        }

        public static string EscapePsSingleQuoted(string value)
        {
            if (value == null) return "";
            return value.Replace("'", "''");
        }

        public static UpdateCheckResult CheckForUpdate()
        {
            RobloxHttp.EnsureTls12();
            Version current = GetCurrentVersion();
            UpdateCheckResult finalResult = new UpdateCheckResult();
            finalResult.CurrentVersion = current;
            finalResult.LatestVersion = current;

            using (HttpClient client = CreateHttpClient(15))
            {
                string releaseErr;
                UpdateCheckResult releaseCand = TryCheckLatestRelease(client, current, out releaseErr);

                string mainErr;
                UpdateCheckResult mainCand = TryCheckMainBranch(client, current, out mainErr);

                UpdateCheckResult chosen = PickBestCandidate(releaseCand, mainCand);
                if (chosen == null)
                {
                    finalResult.Success = false;
                    string reason = !string.IsNullOrEmpty(mainErr) ? mainErr : releaseErr;
                    if (string.IsNullOrEmpty(reason)) reason = "ไม่สามารถติดต่อ GitHub ได้";
                    finalResult.Error = "ตรวจสอบอัปเดตไม่สำเร็จ: " + reason;
                    return finalResult;
                }

                chosen.CurrentVersion = current;
                chosen.HasUpdate = CompareVersions(chosen.LatestVersion, current) > 0;
                chosen.Success = true;
                return chosen;
            }
        }

        static UpdateCheckResult PickBestCandidate(UpdateCheckResult releaseCand, UpdateCheckResult mainCand)
        {
            if (releaseCand == null) return mainCand;
            if (mainCand == null) return releaseCand;

            int cmp = CompareVersions(releaseCand.LatestVersion, mainCand.LatestVersion);
            if (cmp > 0) return releaseCand;
            if (cmp < 0) return mainCand;

            // Tie: prefer release if it has a dedicated exe URL, otherwise main branch
            if (!string.IsNullOrEmpty(releaseCand.ExeDownloadUrl) &&
                releaseCand.ExeDownloadUrl.IndexOf("/releases/download/", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return releaseCand;
            }
            return mainCand;
        }

        static HttpClient CreateHttpClient(int timeoutSeconds)
        {
            HttpClientHandler handler = new HttpClientHandler();
            handler.AllowAutoRedirect = true;
            HttpClient client = new HttpClient(handler);
            client.Timeout = TimeSpan.FromSeconds(timeoutSeconds);
            client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "RobloxMulti/" + FormatVersion(GetCurrentVersion()));
            client.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "application/vnd.github+json");
            client.DefaultRequestHeaders.TryAddWithoutValidation("Cache-Control", "no-cache");
            return client;
        }

        static UpdateCheckResult TryCheckLatestRelease(HttpClient client, Version current, out string error)
        {
            error = null;
            try
            {
                HttpResponseMessage resp = client.GetAsync(LatestReleaseApiUrl).Result;
                using (resp)
                {
                    if (resp.StatusCode == HttpStatusCode.NotFound)
                        return null; // Repo has no GitHub Releases yet
                    if (!resp.IsSuccessStatusCode)
                    {
                        error = "GitHub Releases HTTP " + (int)resp.StatusCode;
                        return null;
                    }
                    string json = resp.Content.ReadAsStringAsync().Result;
                    return ParseReleaseJson(json, current);
                }
            }
            catch (Exception ex)
            {
                error = UnwrapError(ex);
                return null;
            }
        }

        public static UpdateCheckResult ParseReleaseJson(string json, Version current)
        {
            if (string.IsNullOrEmpty(json)) return null;
            try
            {
                JavaScriptSerializer ser = new JavaScriptSerializer();
                ser.MaxJsonLength = 4 * 1024 * 1024;
                Dictionary<string, object> obj = ser.DeserializeObject(json) as Dictionary<string, object>;
                if (obj == null) return null;

                string tag = GetStr(obj, "tag_name");
                string name = GetStr(obj, "name");
                string body = GetStr(obj, "body");
                string htmlUrl = GetStr(obj, "html_url");

                Version ver = ParseVersion(tag);
                if (ver == null) ver = ParseVersion(name);
                if (ver == null) return null;

                string exeUrl = "";
                object[] assets = obj.ContainsKey("assets") ? obj["assets"] as object[] : null;
                if (assets != null)
                {
                    for (int i = 0; i < assets.Length; i++)
                    {
                        Dictionary<string, object> a = assets[i] as Dictionary<string, object>;
                        if (a == null) continue;
                        string aName = GetStr(a, "name");
                        string dlUrl = GetStr(a, "browser_download_url");
                        if (string.Equals(aName, "RobloxMulti.exe", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(dlUrl))
                        {
                            exeUrl = dlUrl;
                            break;
                        }
                        if (string.IsNullOrEmpty(exeUrl) &&
                            aName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) &&
                            !string.IsNullOrEmpty(dlUrl))
                        {
                            exeUrl = dlUrl;
                        }
                    }
                }

                string encodedTag = Uri.EscapeDataString(tag);
                if (string.IsNullOrEmpty(exeUrl) && !string.IsNullOrEmpty(tag))
                {
                    exeUrl = "https://raw.githubusercontent.com/" + RepoOwner + "/" + RepoName + "/" + encodedTag + "/dist/RobloxMulti.exe";
                }

                string zipUrl = !string.IsNullOrEmpty(tag)
                    ? ("https://codeload.github.com/" + RepoOwner + "/" + RepoName + "/zip/refs/tags/" + encodedTag)
                    : MainZipUrl;

                UpdateCheckResult res = new UpdateCheckResult();
                res.Success = true;
                res.CurrentVersion = current;
                res.LatestVersion = ver;
                res.HasUpdate = CompareVersions(ver, current) > 0;
                res.SourceKind = "GitHub Release";
                res.TagOrCommit = string.IsNullOrEmpty(tag) ? FormatVersion(ver) : tag;
                res.Summary = FirstLine(!string.IsNullOrEmpty(name) ? name : body, 140);
                res.ExeDownloadUrl = exeUrl;
                res.ZipDownloadUrl = zipUrl;
                res.PageUrl = string.IsNullOrEmpty(htmlUrl) ? RepoWebUrl : htmlUrl;
                return res;
            }
            catch
            {
                return null;
            }
        }

        static UpdateCheckResult TryCheckMainBranch(HttpClient client, Version current, out string error)
        {
            error = null;
            try
            {
                string cacheBust = DateTime.UtcNow.Ticks.ToString();
                string srcUrl = RawMainSourceUrl + "?t=" + cacheBust;
                HttpResponseMessage srcResp = client.GetAsync(srcUrl).Result;
                string srcText;
                using (srcResp)
                {
                    if (!srcResp.IsSuccessStatusCode)
                    {
                        error = "GitHub HTTP " + (int)srcResp.StatusCode;
                        return null;
                    }
                    srcText = srcResp.Content.ReadAsStringAsync().Result;
                }

                Version ver = ParseAssemblyVersionFromSource(srcText);
                if (ver == null)
                {
                    error = "ไม่พบเลขเวอร์ชันในซอร์สโค้ดบน GitHub";
                    return null;
                }

                string shortSha = "";
                string commitMsg = "";
                string commitUrl = RepoWebUrl;

                // Best-effort commit metadata (gracefully skipped if API rate-limited)
                try
                {
                    HttpResponseMessage cResp = client.GetAsync(MainCommitApiUrl).Result;
                    using (cResp)
                    {
                        if (cResp.IsSuccessStatusCode)
                        {
                            string cJson = cResp.Content.ReadAsStringAsync().Result;
                            ParseCommitMetadata(cJson, out shortSha, out commitMsg, out commitUrl);
                        }
                    }
                }
                catch { }

                UpdateCheckResult res = new UpdateCheckResult();
                res.Success = true;
                res.CurrentVersion = current;
                res.LatestVersion = ver;
                res.HasUpdate = CompareVersions(ver, current) > 0;
                res.SourceKind = "GitHub main";
                res.TagOrCommit = string.IsNullOrEmpty(shortSha) ? RepoBranch : (RepoBranch + " (" + shortSha + ")");
                res.Summary = FirstLine(commitMsg, 140);
                res.ExeDownloadUrl = RawMainExeUrl + "?t=" + cacheBust;
                res.ZipDownloadUrl = MainZipUrl;
                res.PageUrl = string.IsNullOrEmpty(commitUrl) ? RepoWebUrl : commitUrl;
                return res;
            }
            catch (Exception ex)
            {
                error = UnwrapError(ex);
                return null;
            }
        }

        public static void ParseCommitMetadata(string json, out string shortSha, out string message, out string htmlUrl)
        {
            shortSha = "";
            message = "";
            htmlUrl = RepoWebUrl;
            if (string.IsNullOrEmpty(json)) return;
            try
            {
                JavaScriptSerializer ser = new JavaScriptSerializer();
                Dictionary<string, object> obj = ser.DeserializeObject(json) as Dictionary<string, object>;
                if (obj == null) return;

                string sha = GetStr(obj, "sha");
                if (sha.Length >= 7) shortSha = sha.Substring(0, 7);
                else shortSha = sha;

                string url = GetStr(obj, "html_url");
                if (!string.IsNullOrEmpty(url)) htmlUrl = url;

                Dictionary<string, object> commit = obj.ContainsKey("commit") ? obj["commit"] as Dictionary<string, object> : null;
                if (commit != null)
                {
                    message = FirstLine(GetStr(commit, "message"), 140);
                }
            }
            catch { }
        }

        public static bool DownloadAndLaunchUpdater(UpdateCheckResult info, Action<string> onProgress, out string error)
        {
            error = null;
            if (info == null)
            {
                error = "ไม่มีข้อมูลเวอร์ชันสำหรับอัปเดต";
                return false;
            }

            RobloxHttp.EnsureTls12();
            string exePath = GetCurrentExePath();
            string exeDir = Path.GetDirectoryName(exePath);
            if (string.IsNullOrEmpty(exeDir))
            {
                error = "ไม่สามารถระบุโฟลเดอร์ของโปรแกรมปัจจุบันได้";
                return false;
            }

            string repoRoot = DetectRepoRoot(exePath);
            string writeTestDir = !string.IsNullOrEmpty(repoRoot) ? repoRoot : exeDir;
            if (!CanWriteToDirectory(writeTestDir))
            {
                error = "ไม่มีสิทธิ์เขียนไฟล์ในโฟลเดอร์:\n" + writeTestDir + "\n\nลองปิดโปรแกรมแล้วเปิดแบบ Run as administrator";
                return false;
            }

            string stagingRoot = Path.Combine(Path.GetTempPath(), "RobloxMulti_Update_" + Guid.NewGuid().ToString("N").Substring(0, 10));
            try
            {
                Directory.CreateDirectory(stagingRoot);

                bool repoUpdateReady = false;
                string extractedRepoRoot = null;
                string stagedExePath = null;

                // Mode 1: Running inside a repo folder (e.g. D:\Roblox-Muti-eiei-main\dist\RobloxMulti.exe)
                // Download and extract the full ZIP so src/, build.bat, README.md, and dist/RobloxMulti.exe all update together.
                if (!string.IsNullOrEmpty(repoRoot) && IsAllowedDownloadUrl(info.ZipDownloadUrl))
                {
                    ReportProgress(onProgress, "กำลังดาวน์โหลดชุดอัปเดตล่าสุดจาก GitHub...");
                    string zipPath = Path.Combine(stagingRoot, "update.zip");
                    string dlErr;
                    byte[] zipBytes = DownloadBytes(info.ZipDownloadUrl, 60, out dlErr);
                    if (zipBytes != null && IsValidZipHeader(zipBytes))
                    {
                        File.WriteAllBytes(zipPath, zipBytes);
                        ReportProgress(onProgress, "กำลังแตกไฟล์และตรวจสอบความสมบูรณ์...");
                        string extractDir = Path.Combine(stagingRoot, "extracted");
                        Directory.CreateDirectory(extractDir);
                        string extractErr;
                        if (ExtractZipWithPowerShell(zipPath, extractDir, out extractErr))
                        {
                            string candidateRoot = FindExtractedRepoRoot(extractDir);
                            if (!string.IsNullOrEmpty(candidateRoot) &&
                                IsValidPeFile(Path.Combine(Path.Combine(candidateRoot, "dist"), "RobloxMulti.exe")))
                            {
                                extractedRepoRoot = candidateRoot;
                                repoUpdateReady = true;
                            }
                        }
                    }
                }

                // Mode 2: Standalone exe (or fallback if ZIP download/extract failed)
                if (!repoUpdateReady)
                {
                    if (!IsAllowedDownloadUrl(info.ExeDownloadUrl))
                    {
                        error = "ลิงก์ดาวน์โหลดอัปเดตไม่ถูกต้องหรือไม่ปลอดภัย";
                        TryDeleteDirectory(stagingRoot);
                        return false;
                    }

                    ReportProgress(onProgress, "กำลังดาวน์โหลด RobloxMulti.exe เวอร์ชันล่าสุด...");
                    string dlErr;
                    byte[] exeBytes = DownloadBytes(info.ExeDownloadUrl, 60, out dlErr);
                    if (exeBytes == null)
                    {
                        error = "ดาวน์โหลดไฟล์อัปเดตไม่สำเร็จ: " + (dlErr ?? "ไม่ทราบสาเหตุ");
                        TryDeleteDirectory(stagingRoot);
                        return false;
                    }
                    if (!IsValidPeHeader(exeBytes))
                    {
                        error = "ไฟล์ที่ดาวน์โหลดไม่ใช่ไฟล์โปรแกรม Windows (.exe) ที่สมบูรณ์";
                        TryDeleteDirectory(stagingRoot);
                        return false;
                    }

                    stagedExePath = Path.Combine(stagingRoot, "RobloxMulti.exe");
                    File.WriteAllBytes(stagedExePath, exeBytes);
                }

                ReportProgress(onProgress, "กำลังเตรียมติดตั้งและเปิดโปรแกรมใหม่...");
                int currentPid = Process.GetCurrentProcess().Id;
                string scriptContent = BuildUpdaterScript(
                    currentPid,
                    exePath,
                    repoUpdateReady ? repoRoot : null,
                    extractedRepoRoot,
                    stagedExePath,
                    stagingRoot);

                string scriptPath = Path.Combine(stagingRoot, "apply_update.ps1");
                File.WriteAllText(scriptPath, scriptContent, new UTF8Encoding(true));

                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = GetPowerShellPath();
                psi.Arguments = "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"" + scriptPath + "\"";
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.WorkingDirectory = Path.GetTempPath();
                Process.Start(psi);
                return true;
            }
            catch (Exception ex)
            {
                TryDeleteDirectory(stagingRoot);
                error = "เริ่มการอัปเดตไม่สำเร็จ: " + UnwrapError(ex);
                return false;
            }
        }

        public static string BuildUpdaterScript(
            int oldPid,
            string targetExePath,
            string repoRoot,
            string extractedRepoRoot,
            string stagedExePath,
            string stagingRoot)
        {
            bool isRepoMode = !string.IsNullOrEmpty(repoRoot) && !string.IsNullOrEmpty(extractedRepoRoot);
            string targetDir = Path.GetDirectoryName(targetExePath) ?? "";

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("$ErrorActionPreference = 'Stop'");
            sb.AppendLine("$oldPid = " + oldPid);
            sb.AppendLine("$targetExe = '" + EscapePsSingleQuoted(targetExePath) + "'");
            sb.AppendLine("$targetDir = '" + EscapePsSingleQuoted(targetDir) + "'");
            sb.AppendLine("$backupExe = $targetExe + '.old'");
            sb.AppendLine("$stagingRoot = '" + EscapePsSingleQuoted(stagingRoot) + "'");
            if (isRepoMode)
            {
                sb.AppendLine("$repoRoot = '" + EscapePsSingleQuoted(repoRoot) + "'");
                sb.AppendLine("$srcRoot = '" + EscapePsSingleQuoted(extractedRepoRoot) + "'");
            }
            else
            {
                sb.AppendLine("$stagedExe = '" + EscapePsSingleQuoted(stagedExePath ?? "") + "'");
            }

            sb.AppendLine("try { Wait-Process -Id $oldPid -Timeout 15 -ErrorAction SilentlyContinue } catch {}");
            sb.AppendLine("Start-Sleep -Milliseconds 500");

            sb.AppendLine("function Copy-WithRetry([string]$from, [string]$to) {");
            sb.AppendLine("    for ($i = 0; $i -lt 12; $i++) {");
            sb.AppendLine("        try {");
            sb.AppendLine("            Copy-Item -LiteralPath $from -Destination $to -Force");
            sb.AppendLine("            return $true");
            sb.AppendLine("        } catch {");
            sb.AppendLine("            Start-Sleep -Milliseconds 500");
            sb.AppendLine("        }");
            sb.AppendLine("    }");
            sb.AppendLine("    return $false");
            sb.AppendLine("}");

            sb.AppendLine("try {");
            sb.AppendLine("    if (Test-Path -LiteralPath $targetExe) {");
            sb.AppendLine("        Copy-Item -LiteralPath $targetExe -Destination $backupExe -Force -ErrorAction SilentlyContinue");
            sb.AppendLine("    }");

            if (isRepoMode)
            {
                sb.AppendLine("    $srcCodeFrom = Join-Path $srcRoot 'src'");
                sb.AppendLine("    $srcCodeTo = Join-Path $repoRoot 'src'");
                sb.AppendLine("    if (Test-Path -LiteralPath $srcCodeFrom) {");
                sb.AppendLine("        if (!(Test-Path -LiteralPath $srcCodeTo)) { New-Item -ItemType Directory -Path $srcCodeTo -Force | Out-Null }");
                sb.AppendLine("        Get-ChildItem -LiteralPath $srcCodeFrom -File | ForEach-Object {");
                sb.AppendLine("            Copy-Item -LiteralPath $_.FullName -Destination (Join-Path $srcCodeTo $_.Name) -Force");
                sb.AppendLine("        }");
                sb.AppendLine("    }");
                sb.AppendLine("    foreach ($fname in @('build.bat', 'README.md', '.gitignore')) {");
                sb.AppendLine("        $fFrom = Join-Path $srcRoot $fname");
                sb.AppendLine("        if (Test-Path -LiteralPath $fFrom) {");
                sb.AppendLine("            Copy-Item -LiteralPath $fFrom -Destination (Join-Path $repoRoot $fname) -Force");
                sb.AppendLine("        }");
                sb.AppendLine("    }");
                sb.AppendLine("    if (!(Test-Path -LiteralPath $targetDir)) { New-Item -ItemType Directory -Path $targetDir -Force | Out-Null }");
                sb.AppendLine("    $newExeFrom = Join-Path (Join-Path $srcRoot 'dist') 'RobloxMulti.exe'");
                sb.AppendLine("    $copied = Copy-WithRetry $newExeFrom $targetExe");
                sb.AppendLine("    if (-not $copied) { throw 'Failed to replace RobloxMulti.exe' }");

                // Bonus: natively rebuild dist\RobloxMulti.exe with Windows .NET Framework 4.x csc.exe if available
                sb.AppendLine("    $buildBat = Join-Path $repoRoot 'build.bat'");
                sb.AppendLine("    $csc64 = Join-Path $env:WINDIR 'Microsoft.NET\\Framework64\\v4.0.30319\\csc.exe'");
                sb.AppendLine("    $csc32 = Join-Path $env:WINDIR 'Microsoft.NET\\Framework\\v4.0.30319\\csc.exe'");
                sb.AppendLine("    if ((Test-Path -LiteralPath $buildBat) -and ((Test-Path -LiteralPath $csc64) -or (Test-Path -LiteralPath $csc32))) {");
                sb.AppendLine("        try {");
                sb.AppendLine("            $bp = Start-Process -FilePath 'cmd.exe' -ArgumentList '/c build.bat' -WorkingDirectory $repoRoot -WindowStyle Hidden -PassThru");
                sb.AppendLine("            if ($bp -ne $null) {");
                sb.AppendLine("                $null = $bp.Handle");
                sb.AppendLine("                $null = $bp.WaitForExit(25000)");
                sb.AppendLine("                if (-not $bp.HasExited) { try { $bp.Kill() } catch {} }");
                sb.AppendLine("                if ($bp.ExitCode -ne 0 -or !(Test-Path -LiteralPath $targetExe) -or ((Get-Item -LiteralPath $targetExe).Length -lt 32768)) {");
                sb.AppendLine("                    $null = Copy-WithRetry $newExeFrom $targetExe");
                sb.AppendLine("                }");
                sb.AppendLine("            }");
                sb.AppendLine("        } catch {");
                sb.AppendLine("            $null = Copy-WithRetry $newExeFrom $targetExe");
                sb.AppendLine("        }");
                sb.AppendLine("    }");
            }
            else
            {
                sb.AppendLine("    $copied = Copy-WithRetry $stagedExe $targetExe");
                sb.AppendLine("    if (-not $copied) { throw 'Failed to replace RobloxMulti.exe' }");
            }

            sb.AppendLine("    if (Test-Path -LiteralPath $backupExe) { Remove-Item -LiteralPath $backupExe -Force -ErrorAction SilentlyContinue }");
            sb.AppendLine("} catch {");
            sb.AppendLine("    if ((!(Test-Path -LiteralPath $targetExe) -or ((Get-Item -LiteralPath $targetExe).Length -lt 32768)) -and (Test-Path -LiteralPath $backupExe)) {");
            sb.AppendLine("        Copy-Item -LiteralPath $backupExe -Destination $targetExe -Force -ErrorAction SilentlyContinue");
            sb.AppendLine("    }");
            sb.AppendLine("}");

            sb.AppendLine("if (Test-Path -LiteralPath $targetExe) {");
            sb.AppendLine("    try { Start-Process -FilePath $targetExe -WorkingDirectory $targetDir } catch {}");
            sb.AppendLine("}");
            sb.AppendLine("Start-Sleep -Milliseconds 300");
            sb.AppendLine("try { Remove-Item -LiteralPath $stagingRoot -Recurse -Force -ErrorAction SilentlyContinue } catch {}");
            return sb.ToString();
        }

        static byte[] DownloadBytes(string url, int timeoutSeconds, out string error)
        {
            error = null;
            try
            {
                using (HttpClient client = CreateHttpClient(timeoutSeconds))
                {
                    HttpResponseMessage resp = client.GetAsync(url).Result;
                    using (resp)
                    {
                        if (!resp.IsSuccessStatusCode)
                        {
                            error = "HTTP " + (int)resp.StatusCode;
                            return null;
                        }
                        return resp.Content.ReadAsByteArrayAsync().Result;
                    }
                }
            }
            catch (Exception ex)
            {
                error = UnwrapError(ex);
                return null;
            }
        }

        static bool ExtractZipWithPowerShell(string zipPath, string destinationDir, out string error)
        {
            error = null;
            try
            {
                string ps = "$ErrorActionPreference='Stop'\r\n" +
                            "$z='" + EscapePsSingleQuoted(zipPath) + "'\r\n" +
                            "$d='" + EscapePsSingleQuoted(destinationDir) + "'\r\n" +
                            "if (Get-Command Expand-Archive -ErrorAction SilentlyContinue) {\r\n" +
                            "    Expand-Archive -LiteralPath $z -DestinationPath $d -Force\r\n" +
                            "} else {\r\n" +
                            "    Add-Type -AssemblyName System.IO.Compression.FileSystem\r\n" +
                            "    [System.IO.Compression.ZipFile]::ExtractToDirectory($z, $d)\r\n" +
                            "}";

                string encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(ps));
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = GetPowerShellPath();
                psi.Arguments = "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -EncodedCommand " + encoded;
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                using (Process p = Process.Start(psi))
                {
                    if (p == null)
                    {
                        error = "ไม่สามารถเรียก PowerShell เพื่อแตกไฟล์ได้";
                        return false;
                    }
                    if (!p.WaitForExit(30000))
                    {
                        try { p.Kill(); } catch { }
                        error = "แตกไฟล์อัปเดตเกินเวลาที่กำหนด";
                        return false;
                    }
                    if (p.ExitCode != 0)
                    {
                        error = "PowerShell แตกไฟล์ไม่สำเร็จ (exit " + p.ExitCode + ")";
                        return false;
                    }
                    return true;
                }
            }
            catch (Exception ex)
            {
                error = UnwrapError(ex);
                return false;
            }
        }

        static string FindExtractedRepoRoot(string extractDir)
        {
            try
            {
                if (File.Exists(Path.Combine(Path.Combine(extractDir, "dist"), "RobloxMulti.exe")))
                    return extractDir;
                string[] dirs = Directory.GetDirectories(extractDir);
                for (int i = 0; i < dirs.Length; i++)
                {
                    if (File.Exists(Path.Combine(Path.Combine(dirs[i], "dist"), "RobloxMulti.exe")))
                        return dirs[i];
                }
            }
            catch { }
            return null;
        }

        static string GetPowerShellPath()
        {
            try
            {
                string sysDir = Environment.GetFolderPath(Environment.SpecialFolder.System);
                if (!string.IsNullOrEmpty(sysDir))
                {
                    string full = Path.Combine(sysDir, @"WindowsPowerShell\v1.0\powershell.exe");
                    if (File.Exists(full)) return full;
                }
            }
            catch { }
            return "powershell.exe";
        }

        static bool CanWriteToDirectory(string dir)
        {
            try
            {
                if (!Directory.Exists(dir)) return false;
                string probe = Path.Combine(dir, ".robloxmulti_write_" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp");
                File.WriteAllText(probe, "ok");
                File.Delete(probe);
                return true;
            }
            catch
            {
                return false;
            }
        }

        static void TryDeleteDirectory(string dir)
        {
            if (string.IsNullOrEmpty(dir)) return;
            try
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
            catch { }
        }

        static void ReportProgress(Action<string> onProgress, string text)
        {
            if (onProgress == null) return;
            try { onProgress(text); } catch { }
        }

        static string GetStr(Dictionary<string, object> dict, string key)
        {
            if (dict == null || !dict.ContainsKey(key) || dict[key] == null) return "";
            return Convert.ToString(dict[key]) ?? "";
        }

        static string FirstLine(string text, int maxLen)
        {
            if (string.IsNullOrEmpty(text)) return "";
            string s = text.Replace("\r\n", "\n").Trim();
            int idx = s.IndexOf('\n');
            if (idx >= 0) s = s.Substring(0, idx).Trim();
            if (s.Length > maxLen) s = s.Substring(0, maxLen - 1) + "…";
            return s;
        }

        static string UnwrapError(Exception ex)
        {
            if (ex == null) return "ไม่ทราบสาเหตุ";
            AggregateException agg = ex as AggregateException;
            if (agg != null && agg.InnerExceptions != null && agg.InnerExceptions.Count > 0)
                return UnwrapError(agg.InnerExceptions[0]);
            if (ex.InnerException != null)
                return ex.InnerException.Message;
            return ex.Message;
        }
    }
}
