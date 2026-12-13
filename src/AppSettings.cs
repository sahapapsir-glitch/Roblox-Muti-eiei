// RobloxMulti - persisted user settings (v1.5)
// C# 5 compatible (builds with .NET Framework csc.exe v4.0.30319).
//
// Stored as JSON at %LocalAppData%\RobloxMulti\settings.json (never contains cookies;
// cookies stay DPAPI-encrypted in accounts.dat). Loading is tolerant: a missing file,
// a corrupt file or a single bad field falls back to the defaults below, which match
// the v1.4 hard-coded UI defaults.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

namespace RobloxMulti
{
    internal sealed class AppSettings
    {
        public const int CurrentVersion = 1;
        const int MaxStringLength = 4096;
        const int SaveDebounceMs = 800;

        // ---------------------------- General ----------------------------
        public int Version { get; set; }
        /// <summary>Last selected sidebar page (0 = Launch, 1 = Anti-AFK, 2 = RAM, 3 = Resource).</summary>
        public int LastPage { get; set; }
        /// <summary>True once a main window position has been saved.</summary>
        public bool HasWindowLocation { get; set; }
        public int WindowX { get; set; }
        public int WindowY { get; set; }
        public bool StartWithWindows { get; set; }
        public bool StartMinimizedToTray { get; set; }

        // ---------------------------- Anti-AFK ----------------------------
        public bool AfkEnabled { get; set; }
        /// <summary>Minutes (one of 10, 14, 15, 17 in the current UI).</summary>
        public int AfkIntervalMinutes { get; set; }
        public bool AfkIncludeMinimized { get; set; }
        public bool AfkPreventSleep { get; set; }

        // ---------------------------- RAM ----------------------------
        /// <summary>(int)RamMode: 0 Unlimited, 1 AutoTrim, 2 Cap512MB, 3 Cap1024MB, 4 Cap1536MB, 5 Cap2048MB.</summary>
        public int RamMode { get; set; }
        public bool RamSkipForeground { get; set; }

        // ---------------------------- Resource Saver ----------------------------
        public bool ResourceSaverEnabled { get; set; }
        /// <summary>(int)CpuPriorityPreset: 0 Normal, 1 BelowNormal, 2 Idle.</summary>
        public int CpuPriority { get; set; }
        public bool EcoQoS { get; set; }
        /// <summary>(int)AffinityPreset: 0 All, 1 LeaveTwo, 2 Half, 3 Economy.</summary>
        public int Affinity { get; set; }
        /// <summary>Seconds (0 = off, 15, 30, 60 in the current UI).</summary>
        public int AutoMinimizeSeconds { get; set; }
        public bool BoostActiveWindow { get; set; }

        // ---------------------------- Launcher ----------------------------
        /// <summary>false = Normal server (rbNormal), true = VIP / private server (rbVip).</summary>
        public bool LaunchVipMode { get; set; }
        /// <summary>Normal mode: Place ID or game link (txtServerInput).</summary>
        public string LastGameInput { get; set; }
        /// <summary>Normal mode: optional Job ID (txtJobId).</summary>
        public string LastJobId { get; set; }
        /// <summary>VIP mode: private server link or Place ID (txtServerInput).</summary>
        public string LastVipLink { get; set; }
        /// <summary>VIP mode: optional LinkCode (txtJobId).</summary>
        public string LastVipLinkCode { get; set; }
        /// <summary>Seconds between launches (one of 5, 7, 10, 15 in the current UI).</summary>
        public int LaunchDelaySeconds { get; set; }
        public bool AutoRejoin { get; set; }
        /// <summary>True once selected account IDs have been explicitly saved (preserves v1.4 accounts.dat checks on first upgrade).</summary>
        public bool HasSelectedAccountIds { get; set; }
        /// <summary>Roblox UserIds that were ticked for launching (never stores cookies).</summary>
        public List<long> SelectedAccountIds { get; set; }

        // ---------------------------- Window arrange ----------------------------
        /// <summary>0 = automatic grid.</summary>
        public int ArrangeColumns { get; set; }
        /// <summary>Index into Screen.AllScreens (clamp at use time).</summary>
        public int ArrangeMonitorIndex { get; set; }
        public bool RenameWindowsToAccount { get; set; }
        public bool AutoArrangeAfterLaunch { get; set; }

        // ---------------------------- Cloud Vault ----------------------------
        /// <summary>Base URL of the Cloudflare Workers Cloud Vault server (no credentials stored here).</summary>
        public string CloudServerUrl { get; set; }
        /// <summary>Automatically sync changes with Cloud Vault when logged in.</summary>
        public bool CloudAutoSync { get; set; }

        // ---------------------------- Freeze Detector & Account Filter (v1.7) ----------------------------
        /// <summary>Detect hung/not-responding Roblox windows and auto-restart them (never stores webhook secrets).</summary>
        public bool FreezeDetectEnabled { get; set; }
        /// <summary>Consecutive hung seconds before restarting a frozen Roblox window (clamped 15..300).</summary>
        public int FreezeThresholdSeconds { get; set; }
        /// <summary>Last selected account group/tag filter on Page 1 (empty = all accounts).</summary>
        public string LastAccountTagFilter { get; set; }

        public AppSettings()
        {
            Version = CurrentVersion;
            LastPage = 0;
            HasWindowLocation = false;
            WindowX = 0;
            WindowY = 0;
            StartWithWindows = false;
            StartMinimizedToTray = false;

            AfkEnabled = true;
            AfkIntervalMinutes = 14;
            AfkIncludeMinimized = true;
            AfkPreventSleep = true;

            RamMode = 4; // Cap1536MB
            RamSkipForeground = true;

            ResourceSaverEnabled = true;
            CpuPriority = 1; // BelowNormal
            EcoQoS = true;
            Affinity = 0; // All
            AutoMinimizeSeconds = 30;
            BoostActiveWindow = true;

            LaunchVipMode = false;
            LastGameInput = "";
            LastJobId = "";
            LastVipLink = "";
            LastVipLinkCode = "";
            LaunchDelaySeconds = 7;
            AutoRejoin = true;
            HasSelectedAccountIds = false;
            SelectedAccountIds = new List<long>();

            ArrangeColumns = 0;
            ArrangeMonitorIndex = 0;
            RenameWindowsToAccount = true;
            AutoArrangeAfterLaunch = false;

            CloudServerUrl = "";
            CloudAutoSync = true;

            FreezeDetectEnabled = true;
            FreezeThresholdSeconds = 45;
            LastAccountTagFilter = "";
        }

        // =====================================================================
        //  Static access: Current / Load / Save / SaveSoon / Flush / Shutdown
        // =====================================================================

        static AppSettings current;
        static System.Windows.Forms.Timer saveTimer;
        static volatile bool savePending;
        static readonly object currentLock = new object();
        static readonly object fileLock = new object();
        static string lastError;

        /// <summary>The loaded settings instance (lazily loaded from disk on first access).</summary>
        public static AppSettings Current
        {
            get
            {
                lock (currentLock)
                {
                    if (current == null) current = Load();
                    return current;
                }
            }
        }

        /// <summary>Last load/save error message (null when the last operation succeeded).</summary>
        public static string LastError
        {
            get { return lastError; }
        }

        public static string SettingsDirectory
        {
            get
            {
                string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                if (string.IsNullOrEmpty(local)) local = AppDomain.CurrentDomain.BaseDirectory;
                return Path.Combine(local, "RobloxMulti");
            }
        }

        public static string SettingsPath
        {
            get { return Path.Combine(SettingsDirectory, "settings.json"); }
        }

        /// <summary>Loads settings from disk, replaces Current and returns it. Never throws.</summary>
        public static AppSettings Load()
        {
            AppSettings s = new AppSettings();
            lastError = null;
            string path = SettingsPath;
            try
            {
                if (File.Exists(path))
                {
                    string text;
                    lock (fileLock) text = File.ReadAllText(path, Encoding.UTF8);
                    if (!string.IsNullOrEmpty(text) && text.Trim().Length > 0)
                    {
                        JavaScriptSerializer json = new JavaScriptSerializer();
                        Dictionary<string, object> dict = json.DeserializeObject(text) as Dictionary<string, object>;
                        if (dict == null) throw new FormatException("settings.json is not a JSON object");
                        ApplyDictionary(s, dict);
                    }
                }
            }
            catch (Exception ex)
            {
                lastError = "โหลดการตั้งค่าไม่สำเร็จ ใช้ค่าเริ่มต้นแทน: " + ex.Message;
                s = new AppSettings();
                BackupCorruptFile(path);
            }
            s.Sanitize();
            lock (currentLock) current = s;
            return s;
        }

        /// <summary>Writes Current to disk immediately (atomic). Returns false on error. Never throws.</summary>
        public static bool Save()
        {
            savePending = false;
            System.Windows.Forms.Timer t = saveTimer;
            if (t != null)
            {
                try { t.Stop(); } catch { }
            }
            return Current.SaveToDisk();
        }

        /// <summary>
        /// Debounced save: call on every UI change; the file is written ~800 ms after the last call.
        /// Uses a WinForms Timer on the UI message loop (falls back to immediate Save if no loop is active).
        /// </summary>
        public static void SaveSoon()
        {
            savePending = true;
            if (!Application.MessageLoop)
            {
                Save();
                return;
            }
            try
            {
                if (saveTimer == null)
                {
                    saveTimer = new System.Windows.Forms.Timer();
                    saveTimer.Interval = SaveDebounceMs;
                    saveTimer.Tick += OnSaveTimerTick;
                }
                saveTimer.Stop();
                saveTimer.Start();
            }
            catch
            {
                Save();
            }
        }

        static void OnSaveTimerTick(object sender, EventArgs e)
        {
            System.Windows.Forms.Timer t = saveTimer;
            if (t != null)
            {
                try { t.Stop(); } catch { }
            }
            if (savePending) Save();
        }

        /// <summary>Writes immediately if a debounced save is pending (safe to call on HideToTray or FormClosing).</summary>
        public static void Flush()
        {
            if (savePending) Save();
            System.Windows.Forms.Timer t = saveTimer;
            if (t != null)
            {
                try { t.Stop(); } catch { }
            }
        }

        /// <summary>Flushes any pending save and disposes the debounce timer (call on FormClosed / app exit).</summary>
        public static void Shutdown()
        {
            Flush();
            System.Windows.Forms.Timer t = saveTimer;
            saveTimer = null;
            if (t != null)
            {
                try { t.Dispose(); } catch { }
            }
        }

        bool SaveToDisk()
        {
            string tmp = null;
            try
            {
                Sanitize();
                Version = CurrentVersion;
                JavaScriptSerializer json = new JavaScriptSerializer();
                string text = json.Serialize(this);

                lock (fileLock)
                {
                    string dir = SettingsDirectory;
                    if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);

                    string path = SettingsPath;
                    tmp = path + ".tmp";
                    byte[] bytes = new UTF8Encoding(false).GetBytes(text);
                    using (FileStream fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                        fs.Write(bytes, 0, bytes.Length);
                        fs.Flush(true);
                    }

                    if (File.Exists(path))
                    {
                        try
                        {
                            File.Replace(tmp, path, null);
                        }
                        catch
                        {
                            File.Copy(tmp, path, true);
                            try { File.Delete(tmp); } catch { }
                        }
                    }
                    else
                    {
                        File.Move(tmp, path);
                    }
                    tmp = null;
                }
                lastError = null;
                return true;
            }
            catch (Exception ex)
            {
                if (tmp != null)
                {
                    try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                }
                lastError = "บันทึกการตั้งค่าไม่สำเร็จ: " + ex.Message;
                return false;
            }
        }

        static void BackupCorruptFile(string path)
        {
            try
            {
                if (File.Exists(path)) File.Copy(path, path + ".corrupt", true);
            }
            catch { }
        }

        // Applies each known key independently so one bad value does not discard the rest.
        static void ApplyDictionary(AppSettings s, Dictionary<string, object> dict)
        {
            PropertyInfo[] props = typeof(AppSettings).GetProperties(BindingFlags.Public | BindingFlags.Instance);
            foreach (PropertyInfo p in props)
            {
                if (!p.CanWrite || !p.CanRead) continue;
                object raw;
                if (!dict.TryGetValue(p.Name, out raw) || raw == null) continue;
                try
                {
                    Type t = p.PropertyType;
                    if (t == typeof(List<long>))
                    {
                        IEnumerable items = raw as IEnumerable;
                        if (items != null && !(raw is string) && !(raw is IDictionary))
                        {
                            List<long> list = new List<long>();
                            foreach (object o in items)
                            {
                                if (o == null || o is bool) continue;
                                try
                                {
                                    long v = Convert.ToInt64(o, CultureInfo.InvariantCulture);
                                    if (v > 0 && !list.Contains(v)) list.Add(v);
                                }
                                catch { }
                            }
                            p.SetValue(s, list, null);
                        }
                    }
                    else if (t == typeof(string))
                    {
                        if (raw is string)
                            p.SetValue(s, (string)raw, null);
                        else if (raw is int || raw is long || raw is decimal || raw is double)
                            p.SetValue(s, Convert.ToString(raw, CultureInfo.InvariantCulture), null);
                    }
                    else if (t == typeof(bool))
                    {
                        if (raw is bool)
                            p.SetValue(s, (bool)raw, null);
                        else if (raw is string)
                        {
                            bool parsed;
                            if (bool.TryParse((string)raw, out parsed))
                                p.SetValue(s, parsed, null);
                        }
                    }
                    else if (t == typeof(int))
                    {
                        if (!(raw is bool))
                            p.SetValue(s, Convert.ToInt32(raw, CultureInfo.InvariantCulture), null);
                    }
                    else if (t == typeof(long))
                    {
                        if (!(raw is bool))
                            p.SetValue(s, Convert.ToInt64(raw, CultureInfo.InvariantCulture), null);
                    }
                }
                catch
                {
                    // keep default for this field
                }
            }

            if (dict.ContainsKey("SelectedAccountIds") && !dict.ContainsKey("HasSelectedAccountIds"))
            {
                s.HasSelectedAccountIds = true;
            }
        }

        /// <summary>Clamps values into valid ranges and replaces nulls. Called on load and save.</summary>
        public void Sanitize()
        {
            LastPage = Clamp(LastPage, 0, 15, 0);
            if (HasWindowLocation && (WindowX <= -30000 || WindowY <= -30000))
            {
                HasWindowLocation = false;
                WindowX = 0;
                WindowY = 0;
            }

            AfkIntervalMinutes = Clamp(AfkIntervalMinutes, 1, 18, 14);
            RamMode = Clamp(RamMode, 0, 5, 4);
            CpuPriority = Clamp(CpuPriority, 0, 2, 1);
            Affinity = Clamp(Affinity, 0, 3, 0);
            AutoMinimizeSeconds = Clamp(AutoMinimizeSeconds, 0, 3600, 30);
            LaunchDelaySeconds = Clamp(LaunchDelaySeconds, 3, 30, 7);
            ArrangeColumns = Clamp(ArrangeColumns, 0, 16, 0);
            ArrangeMonitorIndex = Clamp(ArrangeMonitorIndex, 0, 16, 0);
            FreezeThresholdSeconds = Clamp(FreezeThresholdSeconds, 15, 300, 45);

            LastGameInput = CleanString(LastGameInput);
            LastJobId = CleanString(LastJobId);
            LastVipLink = CleanString(LastVipLink);
            LastVipLinkCode = CleanString(LastVipLinkCode);
            CloudServerUrl = CleanString(CloudServerUrl).TrimEnd('/');
            LastAccountTagFilter = CleanString(LastAccountTagFilter);
            if (SelectedAccountIds == null) SelectedAccountIds = new List<long>();
            if (SelectedAccountIds.Count > 0) HasSelectedAccountIds = true;
        }

        /// <summary>Exports portable (non-machine-specific) settings as a camelCase dictionary for Cloud Vault sync.</summary>
        public Dictionary<string, object> ToCloudDictionary()
        {
            Sanitize();
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["version"] = CurrentVersion;
            d["afkEnabled"] = AfkEnabled;
            d["afkIntervalMinutes"] = AfkIntervalMinutes;
            d["afkIncludeMinimized"] = AfkIncludeMinimized;
            d["afkPreventSleep"] = AfkPreventSleep;
            d["ramMode"] = RamMode;
            d["ramSkipForeground"] = RamSkipForeground;
            d["resourceSaverEnabled"] = ResourceSaverEnabled;
            d["cpuPriority"] = CpuPriority;
            d["ecoQoS"] = EcoQoS;
            d["affinity"] = Affinity;
            d["autoMinimizeSeconds"] = AutoMinimizeSeconds;
            d["boostActiveWindow"] = BoostActiveWindow;
            d["launchVipMode"] = LaunchVipMode;
            d["lastGameInput"] = LastGameInput ?? "";
            d["lastJobId"] = LastJobId ?? "";
            d["lastVipLink"] = LastVipLink ?? "";
            d["lastVipLinkCode"] = LastVipLinkCode ?? "";
            d["launchDelaySeconds"] = LaunchDelaySeconds;
            d["autoRejoin"] = AutoRejoin;
            d["hasSelectedAccountIds"] = HasSelectedAccountIds;
            d["selectedAccountIds"] = SelectedAccountIds != null ? new List<long>(SelectedAccountIds) : new List<long>();
            d["arrangeColumns"] = ArrangeColumns;
            d["renameWindowsToAccount"] = RenameWindowsToAccount;
            d["autoArrangeAfterLaunch"] = AutoArrangeAfterLaunch;
            d["startMinimizedToTray"] = StartMinimizedToTray;
            d["freezeDetectEnabled"] = FreezeDetectEnabled;
            d["freezeThresholdSeconds"] = FreezeThresholdSeconds;
            d["lastAccountTagFilter"] = LastAccountTagFilter ?? "";
            return d;
        }

        /// <summary>Applies portable settings received from Cloud Vault (case-insensitive keys; preserves local window position and server URL).</summary>
        public void ApplyFromCloudDictionary(Dictionary<string, object> cloudDict)
        {
            if (cloudDict == null || cloudDict.Count == 0) return;

            Dictionary<string, object> ci = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, object> kv in cloudDict)
            {
                if (!string.IsNullOrEmpty(kv.Key)) ci[kv.Key] = kv.Value;
            }

            // Build a PascalCase dict limited to portable keys so machine-local settings are never overwritten.
            string[] portable = new string[]
            {
                "AfkEnabled", "AfkIntervalMinutes", "AfkIncludeMinimized", "AfkPreventSleep",
                "RamMode", "RamSkipForeground",
                "ResourceSaverEnabled", "CpuPriority", "EcoQoS", "Affinity", "AutoMinimizeSeconds", "BoostActiveWindow",
                "LaunchVipMode", "LastGameInput", "LastJobId", "LastVipLink", "LastVipLinkCode",
                "LaunchDelaySeconds", "AutoRejoin", "HasSelectedAccountIds", "SelectedAccountIds",
                "ArrangeColumns", "RenameWindowsToAccount", "AutoArrangeAfterLaunch", "StartMinimizedToTray",
                "FreezeDetectEnabled", "FreezeThresholdSeconds", "LastAccountTagFilter"
            };

            Dictionary<string, object> mapped = new Dictionary<string, object>();
            for (int i = 0; i < portable.Length; i++)
            {
                object v;
                if (ci.TryGetValue(portable[i], out v)) mapped[portable[i]] = v;
            }

            ApplyDictionary(this, mapped);
            Sanitize();
        }

        static int Clamp(int value, int min, int max, int fallback)
        {
            if (value < min || value > max) return fallback;
            return value;
        }

        static string CleanString(string value)
        {
            if (value == null) return "";
            value = value.Trim();
            if (value.Length > MaxStringLength) value = value.Substring(0, MaxStringLength);
            return value;
        }

        // =====================================================================
        //  Helpers for wiring the UI
        // =====================================================================

        /// <summary>Replaces SelectedAccountIds with a deduplicated positive-ID snapshot and marks HasSelectedAccountIds.</summary>
        public void SetSelectedAccountIds(IEnumerable<long> userIds)
        {
            List<long> copy = new List<long>();
            if (userIds != null)
            {
                foreach (long id in userIds)
                {
                    if (id > 0 && !copy.Contains(id)) copy.Add(id);
                }
            }
            SelectedAccountIds = copy;
            HasSelectedAccountIds = true;
        }

        /// <summary>
        /// Index of value in choices (e.g. IntervalChoices / AutoMinChoices / StaggerChoices),
        /// or fallbackIndex if it is not one of them.
        /// </summary>
        public static int IndexOfChoice(int[] choices, int value, int fallbackIndex)
        {
            if (choices != null)
            {
                for (int i = 0; i < choices.Length; i++)
                    if (choices[i] == value) return i;
            }
            return fallbackIndex;
        }

        /// <summary>Clamps a saved enum/combobox index into [0, itemCount-1]; fallbackIndex if out of range.</summary>
        public static int SafeIndex(int index, int itemCount, int fallbackIndex)
        {
            if (index >= 0 && index < itemCount) return index;
            if (fallbackIndex >= 0 && fallbackIndex < itemCount) return fallbackIndex;
            return itemCount > 0 ? 0 : -1;
        }

        /// <summary>
        /// Saved window location if it is still visible on a connected monitor
        /// (at least 120x20 px of the title area), otherwise false.
        /// </summary>
        public bool TryGetWindowLocation(Size windowSize, out Point location)
        {
            location = Point.Empty;
            if (!HasWindowLocation) return false;
            Point p = new Point(WindowX, WindowY);
            if (!IsTitleAreaVisible(p, windowSize)) return false;
            location = p;
            return true;
        }

        /// <summary>Stores the window location (ignored when minimized to the off-screen -32000 position).</summary>
        public void SetWindowLocation(Point location)
        {
            if (location.X <= -30000 || location.Y <= -30000) return;
            WindowX = location.X;
            WindowY = location.Y;
            HasWindowLocation = true;
        }

        public static bool IsTitleAreaVisible(Point location, Size windowSize)
        {
            try
            {
                int w = Math.Max(120, Math.Min(windowSize.Width, 400));
                Rectangle title = new Rectangle(location.X, location.Y, w, 40);
                foreach (Screen sc in Screen.AllScreens)
                {
                    Rectangle inter = Rectangle.Intersect(sc.WorkingArea, title);
                    if (inter.Width >= 120 && inter.Height >= 20) return true;
                }
            }
            catch { }
            return false;
        }
    }

    /// <summary>"Start with Windows" via HKCU\Software\Microsoft\Windows\CurrentVersion\Run.</summary>
    internal static class StartupManager
    {
        const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        public const string ValueName = "RobloxMulti";
        public const string TrayArgument = "--tray";

        static string lastError;

        public static string LastError
        {
            get { return lastError; }
        }

        /// <summary>The Run value this exe would register: "\"&lt;exe path&gt;\" --tray".</summary>
        public static string ExpectedCommand
        {
            get { return "\"" + Application.ExecutablePath + "\" " + TrayArgument; }
        }

        /// <summary>True if a non-empty "RobloxMulti" Run value exists in HKCU.</summary>
        public static bool IsEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, false))
                {
                    if (key == null) return false;
                    string v = key.GetValue(ValueName) as string;
                    return !string.IsNullOrEmpty(v) && v.Trim().Length > 0;
                }
            }
            catch
            {
                return false;
            }
        }

        public static bool Enable()
        {
            try
            {
                string exe = Application.ExecutablePath;
                if (string.IsNullOrEmpty(exe))
                    throw new InvalidOperationException("ไม่พบพาธไฟล์โปรแกรม (ExecutablePath)");

                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKeyPath))
                {
                    if (key == null) throw new InvalidOperationException("ไม่สามารถเปิด Registry Run key");
                    key.SetValue(ValueName, ExpectedCommand, RegistryValueKind.String);
                }
                lastError = null;
                return true;
            }
            catch (Exception ex)
            {
                lastError = "เปิดให้เริ่มพร้อม Windows ไม่สำเร็จ: " + ex.Message;
                return false;
            }
        }

        public static bool Disable()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, true))
                {
                    if (key != null && key.GetValue(ValueName) != null)
                        key.DeleteValue(ValueName, false);
                }
                lastError = null;
                return true;
            }
            catch (Exception ex)
            {
                lastError = "ปิดการเริ่มพร้อม Windows ไม่สำเร็จ: " + ex.Message;
                return false;
            }
        }

        public static bool SetEnabled(bool enabled)
        {
            return enabled ? Enable() : Disable();
        }

        /// <summary>If enabled but pointing at an old exe path (app moved), rewrite it to this exe.</summary>
        public static void RefreshPathIfEnabled()
        {
            try
            {
                string v = null;
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, false))
                {
                    if (key != null) v = key.GetValue(ValueName) as string;
                }
                if (!string.IsNullOrEmpty(v) && v.Trim().Length > 0 &&
                    !string.Equals(v, ExpectedCommand, StringComparison.OrdinalIgnoreCase))
                {
                    Enable();
                }
            }
            catch { }
        }

        /// <summary>True when this process was started with --tray (e.g. by the Run key).</summary>
        public static bool LaunchedWithTrayArgument()
        {
            try
            {
                string[] args = Environment.GetCommandLineArgs();
                for (int i = 1; i < args.Length; i++)
                {
                    if (string.Equals(args[i], TrayArgument, StringComparison.OrdinalIgnoreCase)) return true;
                }
            }
            catch { }
            return false;
        }
    }
}
