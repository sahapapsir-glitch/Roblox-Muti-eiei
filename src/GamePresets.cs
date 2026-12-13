// GamePresets.cs - ระบบบันทึกและเปิดเกมโปรด (Game Presets) + หน้าต่างแก้ไข + เมนูถาดระบบ
// Zero-NuGet, C# 5 compatible (.NET Framework 4.x csc.exe). Never stores cookies or secrets.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace RobloxMulti
{
    internal enum PresetServerMode
    {
        Normal = 0,
        Vip = 1
    }

    internal sealed class GamePreset
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public PresetServerMode ServerMode { get; set; }
        public string GameInput { get; set; }
        public string JobId { get; set; }
        public List<long> AccountIds { get; set; }
        public DateTime CreatedUtc { get; set; }
        public DateTime LastUsedUtc { get; set; }

        public GamePreset()
        {
            Id = Guid.NewGuid().ToString("D");
            Name = "";
            ServerMode = PresetServerMode.Normal;
            GameInput = "";
            JobId = "";
            AccountIds = new List<long>();
            CreatedUtc = DateTime.UtcNow;
            LastUsedUtc = DateTime.MinValue;
        }

        public bool IsVip
        {
            get { return ServerMode == PresetServerMode.Vip; }
        }

        public GamePreset Clone()
        {
            GamePreset copy = new GamePreset();
            copy.Id = string.IsNullOrEmpty(Id) ? Guid.NewGuid().ToString("D") : Id;
            copy.Name = Name ?? "";
            copy.ServerMode = ServerMode;
            copy.GameInput = GameInput ?? "";
            copy.JobId = JobId ?? "";
            copy.AccountIds = NormalizeAccountIds(AccountIds);
            copy.CreatedUtc = EnsureUtc(CreatedUtc);
            copy.LastUsedUtc = EnsureUtc(LastUsedUtc);
            return copy;
        }

        public string DisplayLabel()
        {
            string baseName = string.IsNullOrEmpty(Name) ? "(ไม่มีชื่อ)" : Name.Trim();
            if (IsVip) return baseName + " [VIP]";
            return baseName;
        }

        public string TrayLabel()
        {
            string label = DisplayLabel();
            int count = AccountIds != null ? AccountIds.Count : 0;
            if (count > 0)
                return label + " (" + count + " บัญชี)";
            return label;
        }

        public override string ToString()
        {
            return DisplayLabel();
        }

        public bool TryBuildLaunchTarget(out LaunchTargetSpec spec, out string error)
        {
            return RobloxServerResolver.ParseTargetInput(IsVip, GameInput, JobId, out spec, out error);
        }

        internal static List<long> NormalizeAccountIds(IEnumerable<long> raw)
        {
            List<long> result = new List<long>();
            if (raw == null) return result;
            HashSet<long> seen = new HashSet<long>();
            foreach (long id in raw)
            {
                if (id > 0 && seen.Add(id))
                    result.Add(id);
            }
            return result;
        }

        internal static DateTime EnsureUtc(DateTime dt)
        {
            if (dt == DateTime.MinValue) return DateTime.MinValue;
            if (dt.Kind == DateTimeKind.Utc) return dt;
            if (dt.Kind == DateTimeKind.Local) return dt.ToUniversalTime();
            return DateTime.SpecifyKind(dt, DateTimeKind.Utc);
        }
    }

    internal static class GamePresetHelper
    {
        public static bool TryBuildLaunchTarget(GamePreset preset, out LaunchTargetSpec spec, out string error)
        {
            spec = null;
            error = null;
            if (preset == null)
            {
                error = "ไม่พบข้อมูล Preset ที่ต้องการเปิด";
                return false;
            }
            return preset.TryBuildLaunchTarget(out spec, out error);
        }

        public static bool ResolveTargetAccounts(
            GamePreset preset,
            IList<RobloxAccount> allAccounts,
            out List<RobloxAccount> targets,
            out int missingAccountCount,
            out string error)
        {
            targets = new List<RobloxAccount>();
            missingAccountCount = 0;
            error = null;

            if (preset == null)
            {
                error = "ไม่พบข้อมูล Preset ที่ต้องการเปิด";
                return false;
            }

            if (allAccounts == null || allAccounts.Count == 0)
            {
                error = "ยังไม่มีบัญชี Roblox ที่บันทึกไว้ — กรุณาล็อกอินเพิ่มบัญชีก่อน";
                return false;
            }

            List<long> presetIds = GamePreset.NormalizeAccountIds(preset.AccountIds);
            if (presetIds.Count == 0)
            {
                // Empty AccountIds -> launch currently checked accounts
                for (int i = 0; i < allAccounts.Count; i++)
                {
                    RobloxAccount acc = allAccounts[i];
                    if (acc != null && acc.Checked && !string.IsNullOrEmpty(acc.Cookie))
                        targets.Add(acc);
                }
                if (targets.Count == 0)
                {
                    error = "กรุณาติ๊กเลือกบัญชีอย่างน้อย 1 บัญชี (Preset นี้ตั้งค่าให้ใช้บัญชีที่ติ๊กไว้ปัจจุบัน)";
                    return false;
                }
                return true;
            }

            Dictionary<long, RobloxAccount> byId = new Dictionary<long, RobloxAccount>();
            for (int i = 0; i < allAccounts.Count; i++)
            {
                RobloxAccount acc = allAccounts[i];
                if (acc != null && acc.UserId > 0 && !string.IsNullOrEmpty(acc.Cookie) && !byId.ContainsKey(acc.UserId))
                    byId[acc.UserId] = acc;
            }

            for (int i = 0; i < presetIds.Count; i++)
            {
                RobloxAccount found;
                if (byId.TryGetValue(presetIds[i], out found))
                    targets.Add(found);
                else
                    missingAccountCount++;
            }

            if (targets.Count == 0)
            {
                error = "ไม่พบบัญชีที่ระบุไว้ใน Preset นี้ (อาจถูกลบออกไปแล้ว) — กรุณาแก้ไข Preset เพื่อเลือกบัญชีใหม่";
                return false;
            }

            return true;
        }
    }

    internal sealed class GamePresetStore
    {
        sealed class StoreEnvelopeDto
        {
            public int Version { get; set; }
            public List<PresetItemDto> Presets { get; set; }
        }

        sealed class PresetItemDto
        {
            public string Id { get; set; }
            public string Name { get; set; }
            public string ServerMode { get; set; }
            public string GameInput { get; set; }
            public string JobId { get; set; }
            public List<long> AccountIds { get; set; }
            public string CreatedUtc { get; set; }
            public string LastUsedUtc { get; set; }
        }

        readonly object sync = new object();
        readonly string filePath;
        readonly JavaScriptSerializer json = new JavaScriptSerializer();
        readonly List<GamePreset> presets = new List<GamePreset>();

        public GamePresetStore()
            : this(DefaultStorePath)
        {
        }

        public GamePresetStore(string filePath)
        {
            this.filePath = string.IsNullOrEmpty(filePath) ? DefaultStorePath : filePath;
            this.json.MaxJsonLength = 4 * 1024 * 1024;
        }

        public string FilePath
        {
            get { return filePath; }
        }

        public static string DefaultStorePath
        {
            get
            {
                string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                return Path.Combine(Path.Combine(local, "RobloxMulti"), "presets.json");
            }
        }

        public int Count
        {
            get
            {
                lock (sync)
                {
                    return presets.Count;
                }
            }
        }

        public List<GamePreset> Load()
        {
            string ignored;
            return Load(out ignored);
        }

        public List<GamePreset> Load(out string error)
        {
            error = null;
            lock (sync)
            {
                presets.Clear();
                if (!File.Exists(filePath))
                    return new List<GamePreset>();

                try
                {
                    string text = File.ReadAllText(filePath, Encoding.UTF8);
                    if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(text.Trim()))
                        return new List<GamePreset>();

                    object raw = json.DeserializeObject(text);
                    IEnumerable rawItems = ExtractRawPresetArray(raw);
                    if (rawItems != null)
                    {
                        HashSet<string> seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        foreach (object entry in rawItems)
                        {
                            Dictionary<string, object> map = entry as Dictionary<string, object>;
                            if (map == null) continue;
                            GamePreset parsed = ParsePresetMap(map);
                            if (parsed == null) continue;
                            while (string.IsNullOrEmpty(parsed.Id) || !seenIds.Add(parsed.Id))
                                parsed.Id = Guid.NewGuid().ToString("D");
                            presets.Add(parsed);
                        }
                    }

                    presets.Sort(ComparePresets);
                    return CloneListUnsafe();
                }
                catch (Exception ex)
                {
                    presets.Clear();
                    error = "โหลดไฟล์ Preset ไม่สำเร็จ (ไฟล์อาจเสียหาย — เริ่มจากรายการว่าง): " + ex.Message;
                    return new List<GamePreset>();
                }
            }
        }

        public bool Save()
        {
            string ignored;
            return Save(out ignored);
        }

        public bool Save(out string error)
        {
            error = null;
            lock (sync)
            {
                return SaveUnsafe(out error);
            }
        }

        public List<GamePreset> GetAll()
        {
            lock (sync)
            {
                presets.Sort(ComparePresets);
                return CloneListUnsafe();
            }
        }

        public GamePreset Get(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            lock (sync)
            {
                int idx = FindIndexUnsafe(id);
                return idx >= 0 ? presets[idx].Clone() : null;
            }
        }

        public GamePreset Add(GamePreset preset)
        {
            string ignored;
            if (preset == null) return null;
            GamePreset sanitized = SanitizeForAdd(preset);
            lock (sync)
            {
                while (FindIndexUnsafe(sanitized.Id) >= 0)
                    sanitized.Id = Guid.NewGuid().ToString("D");
                presets.Add(sanitized);
                presets.Sort(ComparePresets);
                SaveUnsafe(out ignored);
                return sanitized.Clone();
            }
        }

        public bool Add(GamePreset preset, out string error)
        {
            error = null;
            if (preset == null)
            {
                error = "ไม่พบข้อมูล Preset ที่จะเพิ่ม";
                return false;
            }
            GamePreset sanitized = SanitizeForAdd(preset);
            lock (sync)
            {
                while (FindIndexUnsafe(sanitized.Id) >= 0)
                    sanitized.Id = Guid.NewGuid().ToString("D");
                preset.Id = sanitized.Id;
                preset.CreatedUtc = sanitized.CreatedUtc;
                preset.LastUsedUtc = sanitized.LastUsedUtc;
                presets.Add(sanitized);
                presets.Sort(ComparePresets);
                return SaveUnsafe(out error);
            }
        }

        public bool Update(GamePreset preset)
        {
            string ignored;
            return Update(preset, out ignored);
        }

        public bool Update(GamePreset preset, out string error)
        {
            error = null;
            if (preset == null || string.IsNullOrEmpty(preset.Id))
            {
                error = "ไม่พบข้อมูล Preset ที่ต้องการแก้ไข";
                return false;
            }

            lock (sync)
            {
                int idx = FindIndexUnsafe(preset.Id);
                if (idx < 0)
                {
                    error = "ไม่พบ Preset นี้ในรายการแล้ว";
                    return false;
                }

                GamePreset existing = presets[idx];
                GamePreset updated = preset.Clone();
                updated.Id = existing.Id;
                updated.Name = (updated.Name ?? "").Trim();
                updated.GameInput = (updated.GameInput ?? "").Trim();
                updated.JobId = (updated.JobId ?? "").Trim();
                if (updated.CreatedUtc == DateTime.MinValue)
                    updated.CreatedUtc = existing.CreatedUtc != DateTime.MinValue ? existing.CreatedUtc : DateTime.UtcNow;
                if (updated.LastUsedUtc == DateTime.MinValue && existing.LastUsedUtc != DateTime.MinValue)
                    updated.LastUsedUtc = existing.LastUsedUtc;

                presets[idx] = updated;
                presets.Sort(ComparePresets);
                return SaveUnsafe(out error);
            }
        }

        public bool Delete(string id)
        {
            string ignored;
            return Delete(id, out ignored);
        }

        public bool Delete(string id, out string error)
        {
            error = null;
            if (string.IsNullOrEmpty(id))
            {
                error = "ไม่พบรหัส Preset ที่ต้องการลบ";
                return false;
            }

            lock (sync)
            {
                int idx = FindIndexUnsafe(id);
                if (idx < 0)
                {
                    error = "ไม่พบ Preset ที่ต้องการลบ";
                    return false;
                }
                presets.RemoveAt(idx);
                return SaveUnsafe(out error);
            }
        }

        public bool ReplaceAll(IEnumerable<GamePreset> incoming, out string error)
        {
            error = null;
            lock (sync)
            {
                presets.Clear();
                if (incoming != null)
                {
                    foreach (GamePreset p in incoming)
                    {
                        if (p == null) continue;
                        GamePreset copy = p.Clone();
                        if (string.IsNullOrEmpty(copy.Id)) copy.Id = Guid.NewGuid().ToString("D");
                        copy.Name = (copy.Name ?? "").Trim();
                        copy.GameInput = (copy.GameInput ?? "").Trim();
                        copy.JobId = (copy.JobId ?? "").Trim();
                        if (string.IsNullOrEmpty(copy.Name) || string.IsNullOrEmpty(copy.GameInput)) continue;
                        if (copy.CreatedUtc == DateTime.MinValue) copy.CreatedUtc = DateTime.UtcNow;
                        presets.Add(copy);
                    }
                }
                presets.Sort(ComparePresets);
                return SaveUnsafe(out error);
            }
        }

        public bool MarkUsed(string id)
        {
            string ignored;
            return MarkUsed(id, out ignored);
        }

        public bool MarkUsed(string id, out string error)
        {
            error = null;
            if (string.IsNullOrEmpty(id))
            {
                error = "ไม่พบรหัส Preset";
                return false;
            }

            lock (sync)
            {
                int idx = FindIndexUnsafe(id);
                if (idx < 0)
                {
                    error = "ไม่พบ Preset ในรายการ";
                    return false;
                }
                presets[idx].LastUsedUtc = DateTime.UtcNow;
                presets.Sort(ComparePresets);
                return SaveUnsafe(out error);
            }
        }

        // ------------------------------------------------------------------
        bool SaveUnsafe(out string error)
        {
            error = null;
            string tmpPath = null;
            try
            {
                string dir = Path.GetDirectoryName(filePath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    Directory.CreateDirectory(dir);

                StoreEnvelopeDto env = new StoreEnvelopeDto();
                env.Version = 1;
                env.Presets = new List<PresetItemDto>();
                for (int i = 0; i < presets.Count; i++)
                {
                    GamePreset p = presets[i];
                    if (p == null) continue;
                    PresetItemDto dto = new PresetItemDto();
                    dto.Id = string.IsNullOrEmpty(p.Id) ? Guid.NewGuid().ToString("D") : p.Id;
                    dto.Name = (p.Name ?? "").Trim();
                    dto.ServerMode = p.ServerMode == PresetServerMode.Vip ? "VIP" : "Normal";
                    dto.GameInput = (p.GameInput ?? "").Trim();
                    dto.JobId = (p.JobId ?? "").Trim();
                    dto.AccountIds = GamePreset.NormalizeAccountIds(p.AccountIds);
                    dto.CreatedUtc = FormatUtc(p.CreatedUtc);
                    dto.LastUsedUtc = FormatUtc(p.LastUsedUtc);
                    env.Presets.Add(dto);
                }

                string serialized = json.Serialize(env);
                byte[] bytes = new UTF8Encoding(false).GetBytes(serialized);

                tmpPath = filePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
                using (FileStream fs = new FileStream(tmpPath, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    fs.Write(bytes, 0, bytes.Length);
                    fs.Flush(true);
                }

                if (File.Exists(filePath))
                {
                    try
                    {
                        File.Replace(tmpPath, filePath, null, true);
                    }
                    catch
                    {
                        File.Delete(filePath);
                        File.Move(tmpPath, filePath);
                    }
                }
                else
                {
                    File.Move(tmpPath, filePath);
                }

                tmpPath = null;
                return true;
            }
            catch (Exception ex)
            {
                error = "บันทึกไฟล์ Preset ไม่สำเร็จ: " + ex.Message;
                return false;
            }
            finally
            {
                if (!string.IsNullOrEmpty(tmpPath))
                {
                    try { if (File.Exists(tmpPath)) File.Delete(tmpPath); } catch { }
                }
            }
        }

        List<GamePreset> CloneListUnsafe()
        {
            List<GamePreset> list = new List<GamePreset>(presets.Count);
            for (int i = 0; i < presets.Count; i++)
                list.Add(presets[i].Clone());
            return list;
        }

        int FindIndexUnsafe(string id)
        {
            for (int i = 0; i < presets.Count; i++)
            {
                if (string.Equals(presets[i].Id, id, StringComparison.OrdinalIgnoreCase))
                    return i;
            }
            return -1;
        }

        static GamePreset SanitizeForAdd(GamePreset preset)
        {
            GamePreset copy = preset.Clone();
            if (string.IsNullOrEmpty(copy.Id))
                copy.Id = Guid.NewGuid().ToString("D");
            copy.Name = (copy.Name ?? "").Trim();
            copy.GameInput = (copy.GameInput ?? "").Trim();
            copy.JobId = (copy.JobId ?? "").Trim();
            if (copy.CreatedUtc == DateTime.MinValue)
                copy.CreatedUtc = DateTime.UtcNow;
            return copy;
        }

        static int ComparePresets(GamePreset a, GamePreset b)
        {
            if (ReferenceEquals(a, b)) return 0;
            if (a == null) return 1;
            if (b == null) return -1;

            int cmp = b.LastUsedUtc.CompareTo(a.LastUsedUtc);
            if (cmp != 0) return cmp;

            cmp = b.CreatedUtc.CompareTo(a.CreatedUtc);
            if (cmp != 0) return cmp;

            cmp = StringComparer.OrdinalIgnoreCase.Compare(a.Name ?? "", b.Name ?? "");
            if (cmp != 0) return cmp;

            return StringComparer.OrdinalIgnoreCase.Compare(a.Id ?? "", b.Id ?? "");
        }

        static IEnumerable ExtractRawPresetArray(object raw)
        {
            if (raw == null) return null;
            Dictionary<string, object> root = raw as Dictionary<string, object>;
            if (root != null)
            {
                object val = GetIgnoreCase(root, "Presets");
                if (val is string) return null;
                return val as IEnumerable;
            }
            if (raw is string) return null;
            return raw as IEnumerable;
        }

        static GamePreset ParsePresetMap(Dictionary<string, object> map)
        {
            string name = ReadString(map, "Name").Trim();
            string gameInput = ReadString(map, "GameInput").Trim();
            if (string.IsNullOrEmpty(name) && string.IsNullOrEmpty(gameInput))
                return null;

            GamePreset p = new GamePreset();
            string id = ReadString(map, "Id").Trim();
            p.Id = string.IsNullOrEmpty(id) ? Guid.NewGuid().ToString("D") : id;
            p.Name = string.IsNullOrEmpty(name) ? "(ไม่มีชื่อ)" : name;
            p.ServerMode = ReadServerMode(map, "ServerMode");
            p.GameInput = gameInput;
            p.JobId = ReadString(map, "JobId").Trim();
            p.AccountIds = ReadAccountIds(map, "AccountIds");

            DateTime created = ReadUtcDateTime(map, "CreatedUtc");
            p.CreatedUtc = created != DateTime.MinValue ? created : DateTime.UtcNow;
            p.LastUsedUtc = ReadUtcDateTime(map, "LastUsedUtc");
            return p;
        }

        static object GetIgnoreCase(Dictionary<string, object> map, string key)
        {
            if (map == null || string.IsNullOrEmpty(key)) return null;
            object direct;
            if (map.TryGetValue(key, out direct)) return direct;
            foreach (KeyValuePair<string, object> kv in map)
            {
                if (string.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase))
                    return kv.Value;
            }
            return null;
        }

        static string ReadString(Dictionary<string, object> map, string key)
        {
            object v = GetIgnoreCase(map, key);
            if (v == null) return "";
            return Convert.ToString(v, CultureInfo.InvariantCulture) ?? "";
        }

        static PresetServerMode ReadServerMode(Dictionary<string, object> map, string key)
        {
            object v = GetIgnoreCase(map, key);
            if (v == null) return PresetServerMode.Normal;
            if (v is bool) return ((bool)v) ? PresetServerMode.Vip : PresetServerMode.Normal;
            string s = (Convert.ToString(v, CultureInfo.InvariantCulture) ?? "").Trim();
            if (string.Equals(s, "VIP", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(s, "Private", StringComparison.OrdinalIgnoreCase) ||
                s == "1")
                return PresetServerMode.Vip;
            return PresetServerMode.Normal;
        }

        static List<long> ReadAccountIds(Dictionary<string, object> map, string key)
        {
            List<long> ids = new List<long>();
            object raw = GetIgnoreCase(map, key);
            if (raw == null || raw is string) return ids;
            IEnumerable items = raw as IEnumerable;
            if (items == null) return ids;

            HashSet<long> seen = new HashSet<long>();
            foreach (object item in items)
            {
                if (item == null) continue;
                long v;
                if (long.TryParse(Convert.ToString(item, CultureInfo.InvariantCulture), NumberStyles.Integer, CultureInfo.InvariantCulture, out v) &&
                    v > 0 && seen.Add(v))
                {
                    ids.Add(v);
                }
            }
            return ids;
        }

        static DateTime ReadUtcDateTime(Dictionary<string, object> map, string key)
        {
            object v = GetIgnoreCase(map, key);
            if (v == null) return DateTime.MinValue;
            if (v is DateTime)
                return GamePreset.EnsureUtc((DateTime)v);

            string s = (Convert.ToString(v, CultureInfo.InvariantCulture) ?? "").Trim();
            if (string.IsNullOrEmpty(s)) return DateTime.MinValue;

            DateTime parsed;
            if (DateTime.TryParse(s, CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out parsed))
            {
                return GamePreset.EnsureUtc(parsed);
            }

            long ticks;
            if (long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out ticks) &&
                ticks >= DateTime.MinValue.Ticks && ticks <= DateTime.MaxValue.Ticks)
            {
                return new DateTime(ticks, DateTimeKind.Utc);
            }

            return DateTime.MinValue;
        }

        static string FormatUtc(DateTime dt)
        {
            DateTime utc = GamePreset.EnsureUtc(dt);
            if (utc == DateTime.MinValue) return "";
            return utc.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
        }
    }

    internal static class GamePresetMenuHelper
    {
        public static ToolStripMenuItem[] BuildMenuItems(GamePresetStore store, Action<GamePreset> onLaunch)
        {
            List<GamePreset> list = store != null ? store.GetAll() : new List<GamePreset>();
            if (list == null || list.Count == 0)
            {
                ToolStripMenuItem empty = new ToolStripMenuItem("(ยังไม่มี Preset — เพิ่มได้ในหน้าเปิดเกม)");
                empty.Enabled = false;
                return new ToolStripMenuItem[] { empty };
            }

            ToolStripMenuItem[] items = new ToolStripMenuItem[list.Count];
            for (int i = 0; i < list.Count; i++)
            {
                GamePreset captured = list[i].Clone();
                string safeText = EscapeMenuText(captured.TrayLabel());
                ToolStripMenuItem item = new ToolStripMenuItem(safeText);
                item.Tag = captured;
                item.ToolTipText = BuildToolTip(captured);
                item.Click += delegate
                {
                    if (onLaunch != null)
                        onLaunch(captured.Clone());
                };
                items[i] = item;
            }
            return items;
        }

        public static void PopulateSubMenu(ToolStripMenuItem parentMenu, GamePresetStore store, Action<GamePreset> onLaunch)
        {
            if (parentMenu == null) return;

            List<ToolStripItem> oldItems = new List<ToolStripItem>();
            for (int i = 0; i < parentMenu.DropDownItems.Count; i++)
                oldItems.Add(parentMenu.DropDownItems[i]);

            parentMenu.DropDownItems.Clear();
            for (int i = 0; i < oldItems.Count; i++)
            {
                try { oldItems[i].Dispose(); } catch { }
            }

            ToolStripMenuItem[] fresh = BuildMenuItems(store, onLaunch);
            if (fresh != null && fresh.Length > 0)
                parentMenu.DropDownItems.AddRange(fresh);
        }

        static string EscapeMenuText(string text)
        {
            if (string.IsNullOrEmpty(text)) return "(ไม่มีชื่อ)";
            return text.Replace("&", "&&");
        }

        static string BuildToolTip(GamePreset preset)
        {
            string mode = preset.IsVip ? "เซิฟ VIP" : "เซิฟปกติ";
            int accCount = preset.AccountIds != null ? preset.AccountIds.Count : 0;
            string accText = accCount > 0 ? (accCount + " บัญชี") : "บัญชีที่ติ๊กไว้ปัจจุบัน";
            return mode + " • " + accText + "\n" + (preset.GameInput ?? "");
        }
    }

    internal sealed class PresetEditorDialog : Form
    {
        sealed class AccountChoiceRow
        {
            public long UserId;
            public string DisplayName;
            public bool Checked;
        }

        sealed class DarkPresetAccountListBox : ListBox
        {
            public event Action<int> ItemCheckToggled;

            public DarkPresetAccountListBox()
            {
                DoubleBuffered = true;
                DrawMode = DrawMode.OwnerDrawFixed;
                ItemHeight = 32;
                BorderStyle = BorderStyle.None;
                BackColor = DarkTheme.CardBg;
                ForeColor = DarkTheme.Text;
                IntegralHeight = false;
            }

            protected override void OnDrawItem(DrawItemEventArgs e)
            {
                if (e.Index < 0 || e.Index >= Items.Count)
                {
                    using (SolidBrush bg = new SolidBrush(DarkTheme.CardBg))
                        e.Graphics.FillRectangle(bg, e.Bounds);
                    return;
                }

                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using (SolidBrush bg = new SolidBrush(DarkTheme.CardBg))
                    e.Graphics.FillRectangle(bg, e.Bounds);

                AccountChoiceRow row = Items[e.Index] as AccountChoiceRow;
                if (row == null) return;

                bool isSelected = (e.State & DrawItemState.Selected) != 0;
                Rectangle cardRect = new Rectangle(
                    e.Bounds.X + 2,
                    e.Bounds.Y + 2,
                    Math.Max(10, e.Bounds.Width - 6),
                    Math.Max(10, e.Bounds.Height - 4));

                using (GraphicsPath p = DarkTheme.CreateRoundRect(cardRect, 6))
                using (SolidBrush rowFill = new SolidBrush(isSelected ? DarkTheme.HoverBg : DarkTheme.InputBg))
                using (Pen rowBorder = new Pen(isSelected ? DarkTheme.Accent : DarkTheme.CardBorder, 1f))
                {
                    e.Graphics.FillPath(rowFill, p);
                    e.Graphics.DrawPath(rowBorder, p);
                }

                Rectangle chk = new Rectangle(cardRect.X + 10, cardRect.Y + (cardRect.Height - 16) / 2, 16, 16);
                using (GraphicsPath cp = DarkTheme.CreateRoundRect(chk, 4))
                {
                    if (row.Checked)
                    {
                        using (SolidBrush cb = new SolidBrush(DarkTheme.Accent))
                            e.Graphics.FillPath(cb, cp);
                        using (Pen checkPen = new Pen(Color.White, 2f))
                        {
                            e.Graphics.DrawLine(checkPen, chk.X + 3, chk.Y + 8, chk.X + 6, chk.Y + 12);
                            e.Graphics.DrawLine(checkPen, chk.X + 6, chk.Y + 12, chk.X + 12, chk.Y + 4);
                        }
                    }
                    else
                    {
                        using (Pen border = new Pen(DarkTheme.Muted, 1.4f))
                            e.Graphics.DrawPath(border, cp);
                    }
                }

                int textX = chk.Right + 10;
                int textW = Math.Max(20, cardRect.Right - textX - 10);
                Rectangle textRect = new Rectangle(textX, cardRect.Y, textW, cardRect.Height);
                TextRenderer.DrawText(
                    e.Graphics,
                    row.DisplayName ?? ("ID: " + row.UserId),
                    Font,
                    textRect,
                    DarkTheme.Text,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                base.OnMouseDown(e);
                int idx = IndexFromPoint(e.Location);
                if (idx >= 0 && idx < Items.Count)
                {
                    SelectedIndex = idx;
                    if (e.Button == MouseButtons.Left && ItemCheckToggled != null)
                        ItemCheckToggled(idx);
                }
            }

            protected override void OnKeyDown(KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Space && SelectedIndex >= 0 && SelectedIndex < Items.Count)
                {
                    if (ItemCheckToggled != null) ItemCheckToggled(SelectedIndex);
                    e.Handled = true;
                    return;
                }
                base.OnKeyDown(e);
            }
        }

        readonly bool isEditMode;
        readonly GamePreset initialSnapshot;
        readonly List<AccountChoiceRow> accountRows = new List<AccountChoiceRow>();
        readonly List<Font> ownedFonts = new List<Font>();

        DarkTextBox txtName;
        RadioButton rbNormal;
        RadioButton rbVip;
        Label lblGameInput;
        DarkTextBox txtGameInput;
        Label lblJobId;
        DarkTextBox txtJobId;
        Label lblInputHint;
        DarkPresetAccountListBox lstAccounts;
        Label lblNoAccounts;
        Label lblAccountSummary;
        Label lblError;
        DarkButton btnSave;
        DarkButton btnCancel;

        GamePreset savedResult;

        public PresetEditorDialog(IEnumerable<KeyValuePair<long, string>> availableAccounts)
            : this(availableAccounts, null, false)
        {
        }

        public PresetEditorDialog(IEnumerable<KeyValuePair<long, string>> availableAccounts, GamePreset existingPreset)
            : this(availableAccounts, existingPreset, existingPreset != null && !string.IsNullOrEmpty(existingPreset.Id))
        {
        }

        public PresetEditorDialog(
            IEnumerable<KeyValuePair<long, string>> availableAccounts,
            GamePreset initialPreset,
            bool isEdit)
        {
            isEditMode = isEdit && initialPreset != null;
            initialSnapshot = initialPreset != null ? initialPreset.Clone() : null;

            BuildAccountRows(availableAccounts, initialSnapshot);
            BuildUi();
            PopulateFromInitial();
        }

        public GamePreset Result
        {
            get { return savedResult; }
        }

        Font CreateOwnedFont(string family, float size, FontStyle style)
        {
            Font f = new Font(family, size, style);
            ownedFonts.Add(f);
            return f;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                for (int i = 0; i < ownedFonts.Count; i++)
                {
                    try { ownedFonts[i].Dispose(); } catch { }
                }
                ownedFonts.Clear();
            }
            base.Dispose(disposing);
        }

        void BuildAccountRows(IEnumerable<KeyValuePair<long, string>> availableAccounts, GamePreset preset)
        {
            HashSet<long> preChecked = new HashSet<long>();
            List<long> orderedPresetIds = new List<long>();
            if (preset != null && preset.AccountIds != null)
            {
                for (int i = 0; i < preset.AccountIds.Count; i++)
                {
                    long uid = preset.AccountIds[i];
                    if (uid > 0 && preChecked.Add(uid))
                        orderedPresetIds.Add(uid);
                }
            }

            HashSet<long> seenAvailable = new HashSet<long>();
            if (availableAccounts != null)
            {
                foreach (KeyValuePair<long, string> kv in availableAccounts)
                {
                    if (kv.Key <= 0 || !seenAvailable.Add(kv.Key)) continue;
                    AccountChoiceRow row = new AccountChoiceRow();
                    row.UserId = kv.Key;
                    row.DisplayName = string.IsNullOrEmpty(kv.Value) ? ("ID: " + kv.Key) : kv.Value;
                    row.Checked = preChecked.Contains(kv.Key);
                    accountRows.Add(row);
                }
            }

            // Preserve any previously saved account IDs that were removed from AccountStore so user can see/uncheck them
            for (int i = 0; i < orderedPresetIds.Count; i++)
            {
                long missingId = orderedPresetIds[i];
                if (!seenAvailable.Contains(missingId))
                {
                    AccountChoiceRow row = new AccountChoiceRow();
                    row.UserId = missingId;
                    row.DisplayName = "บัญชีที่ถูกลบแล้ว (ID: " + missingId + ")";
                    row.Checked = true;
                    accountRows.Add(row);
                }
            }
        }

        void BuildUi()
        {
            Text = isEditMode ? "แก้ไข Preset เกมโปรด" : "บันทึก Preset เกมโปรด";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(524, 492);
            BackColor = DarkTheme.Bg;
            ForeColor = DarkTheme.Text;
            Font = CreateOwnedFont("Leelawadee UI", 9.5f, FontStyle.Regular);
            HandleCreated += delegate { DarkTheme.ApplyDarkTitleBar(this); };

            // Card 1: Preset Name & Server Target
            DarkCard cardTarget = new DarkCard();
            cardTarget.Location = new Point(14, 14);
            cardTarget.Size = new Size(496, 198);
            Controls.Add(cardTarget);

            Label lblName = new Label();
            lblName.Text = "ชื่อ Preset:";
            lblName.Location = new Point(14, 16);
            lblName.Size = new Size(132, 22);
            lblName.ForeColor = DarkTheme.Muted;
            cardTarget.Controls.Add(lblName);

            txtName = new DarkTextBox();
            txtName.Location = new Point(150, 12);
            txtName.Size = new Size(332, 28);
            txtName.InnerTextBox.MaxLength = 80;
            txtName.TextChanged += delegate { ClearError(); };
            cardTarget.Controls.Add(txtName);

            Label lblMode = new Label();
            lblMode.Text = "โหมดเซิฟเวอร์:";
            lblMode.Location = new Point(14, 51);
            lblMode.Size = new Size(132, 22);
            lblMode.ForeColor = DarkTheme.Muted;
            cardTarget.Controls.Add(lblMode);

            rbNormal = new RadioButton();
            rbNormal.Text = "เซิฟปกติ (Normal)";
            rbNormal.Location = new Point(150, 50);
            rbNormal.AutoSize = true;
            rbNormal.BackColor = DarkTheme.CardBg;
            rbNormal.ForeColor = DarkTheme.Text;
            rbNormal.Checked = true;
            rbNormal.CheckedChanged += delegate { UpdateModeUi(); };
            cardTarget.Controls.Add(rbNormal);

            rbVip = new RadioButton();
            rbVip.Text = "เซิฟ VIP (Private Server)";
            rbVip.Location = new Point(308, 50);
            rbVip.AutoSize = true;
            rbVip.BackColor = DarkTheme.CardBg;
            rbVip.ForeColor = DarkTheme.Text;
            rbVip.CheckedChanged += delegate { UpdateModeUi(); };
            cardTarget.Controls.Add(rbVip);

            lblGameInput = new Label();
            lblGameInput.Text = "Place ID / ลิงก์เกม:";
            lblGameInput.Location = new Point(14, 86);
            lblGameInput.Size = new Size(132, 22);
            lblGameInput.ForeColor = DarkTheme.Muted;
            cardTarget.Controls.Add(lblGameInput);

            txtGameInput = new DarkTextBox();
            txtGameInput.Location = new Point(150, 82);
            txtGameInput.Size = new Size(332, 28);
            txtGameInput.TextChanged += delegate { ClearError(); };
            cardTarget.Controls.Add(txtGameInput);

            lblJobId = new Label();
            lblJobId.Text = "Job ID (ไม่บังคับ):";
            lblJobId.Location = new Point(14, 122);
            lblJobId.Size = new Size(132, 22);
            lblJobId.ForeColor = DarkTheme.Muted;
            cardTarget.Controls.Add(lblJobId);

            txtJobId = new DarkTextBox();
            txtJobId.Location = new Point(150, 118);
            txtJobId.Size = new Size(332, 28);
            txtJobId.TextChanged += delegate { ClearError(); };
            cardTarget.Controls.Add(txtJobId);

            lblInputHint = new Label();
            lblInputHint.Location = new Point(14, 152);
            lblInputHint.Size = new Size(468, 38);
            lblInputHint.Font = CreateOwnedFont("Leelawadee UI", 8.5f, FontStyle.Regular);
            lblInputHint.ForeColor = DarkTheme.Muted;
            cardTarget.Controls.Add(lblInputHint);

            // Card 2: Target Accounts
            DarkCard cardAccounts = new DarkCard();
            cardAccounts.Location = new Point(14, 222);
            cardAccounts.Size = new Size(496, 208);
            Controls.Add(cardAccounts);

            Label lblAccountsHeader = new Label();
            lblAccountsHeader.Text = "บัญชีที่จะเปิด (ไม่ติ๊กเลย = ใช้บัญชีที่ติ๊กไว้ปัจจุบัน)";
            lblAccountsHeader.Location = new Point(14, 12);
            lblAccountsHeader.Size = new Size(310, 22);
            lblAccountsHeader.Font = CreateOwnedFont("Leelawadee UI", 9f, FontStyle.Bold);
            lblAccountsHeader.ForeColor = DarkTheme.Text;
            cardAccounts.Controls.Add(lblAccountsHeader);

            DarkButton btnSelectAll = new DarkButton();
            btnSelectAll.Kind = DarkButtonKind.Ghost;
            btnSelectAll.Text = "เลือกทั้งหมด";
            btnSelectAll.Font = CreateOwnedFont("Leelawadee UI", 8.2f, FontStyle.Regular);
            btnSelectAll.Location = new Point(330, 9);
            btnSelectAll.Size = new Size(78, 25);
            btnSelectAll.Enabled = accountRows.Count > 0;
            btnSelectAll.Click += delegate { SetAllAccountsChecked(true); };
            cardAccounts.Controls.Add(btnSelectAll);

            DarkButton btnClearAccounts = new DarkButton();
            btnClearAccounts.Kind = DarkButtonKind.Ghost;
            btnClearAccounts.Text = "ล้างทั้งหมด";
            btnClearAccounts.Font = CreateOwnedFont("Leelawadee UI", 8.2f, FontStyle.Regular);
            btnClearAccounts.Location = new Point(414, 9);
            btnClearAccounts.Size = new Size(68, 25);
            btnClearAccounts.Enabled = accountRows.Count > 0;
            btnClearAccounts.Click += delegate { SetAllAccountsChecked(false); };
            cardAccounts.Controls.Add(btnClearAccounts);

            lstAccounts = new DarkPresetAccountListBox();
            lstAccounts.Location = new Point(14, 40);
            lstAccounts.Size = new Size(468, 134);
            lstAccounts.Font = Font;
            lstAccounts.ItemCheckToggled += OnAccountRowToggled;
            for (int i = 0; i < accountRows.Count; i++)
                lstAccounts.Items.Add(accountRows[i]);
            cardAccounts.Controls.Add(lstAccounts);

            lblNoAccounts = new Label();
            lblNoAccounts.Location = new Point(22, 84);
            lblNoAccounts.Size = new Size(452, 42);
            lblNoAccounts.TextAlign = ContentAlignment.MiddleCenter;
            lblNoAccounts.BackColor = DarkTheme.CardBg;
            lblNoAccounts.ForeColor = DarkTheme.Muted;
            lblNoAccounts.Font = CreateOwnedFont("Leelawadee UI", 8.8f, FontStyle.Regular);
            lblNoAccounts.Text = "ยังไม่มีบัญชีที่บันทึกไว้ — เมื่อเปิด Preset จะใช้บัญชีที่ติ๊กไว้บนหน้าหลัก";
            lblNoAccounts.Visible = accountRows.Count == 0;
            cardAccounts.Controls.Add(lblNoAccounts);
            lblNoAccounts.BringToFront();

            lblAccountSummary = new Label();
            lblAccountSummary.Location = new Point(14, 180);
            lblAccountSummary.Size = new Size(468, 20);
            lblAccountSummary.Font = CreateOwnedFont("Leelawadee UI", 8.5f, FontStyle.Regular);
            lblAccountSummary.ForeColor = DarkTheme.Muted;
            cardAccounts.Controls.Add(lblAccountSummary);

            // Bottom bar
            lblError = new Label();
            lblError.Location = new Point(14, 440);
            lblError.Size = new Size(294, 38);
            lblError.Font = CreateOwnedFont("Leelawadee UI", 8.5f, FontStyle.Regular);
            lblError.ForeColor = DarkTheme.Danger;
            lblError.Text = "";
            Controls.Add(lblError);

            btnSave = new DarkButton();
            btnSave.Kind = DarkButtonKind.Primary;
            btnSave.Text = "บันทึก Preset";
            btnSave.Font = CreateOwnedFont("Leelawadee UI", 9.5f, FontStyle.Bold);
            btnSave.Location = new Point(316, 444);
            btnSave.Size = new Size(114, 34);
            btnSave.Click += delegate { OnSaveClick(); };
            Controls.Add(btnSave);

            btnCancel = new DarkButton();
            btnCancel.Kind = DarkButtonKind.Secondary;
            btnCancel.Text = "ยกเลิก";
            btnCancel.Location = new Point(436, 444);
            btnCancel.Size = new Size(74, 34);
            btnCancel.Click += delegate
            {
                DialogResult = DialogResult.Cancel;
                Close();
            };
            Controls.Add(btnCancel);

            AcceptButton = btnSave;
            CancelButton = btnCancel;
        }

        void PopulateFromInitial()
        {
            if (initialSnapshot != null)
            {
                txtName.Text = initialSnapshot.Name ?? "";
                if (initialSnapshot.IsVip)
                    rbVip.Checked = true;
                else
                    rbNormal.Checked = true;
                txtGameInput.Text = initialSnapshot.GameInput ?? "";
                txtJobId.Text = initialSnapshot.JobId ?? "";
            }
            else
            {
                rbNormal.Checked = true;
            }
            UpdateModeUi();
            UpdateAccountSummary();
        }

        void UpdateModeUi()
        {
            if (rbVip.Checked)
            {
                lblGameInput.Text = "ลิงก์ VIP / Place ID:";
                lblJobId.Text = "LinkCode (ไม่บังคับ):";
                lblInputHint.Text = "รองรับลิงก์ roblox.com/share?code=...&type=Server หรือลิงก์เกมที่มี ?privateServerLinkCode=...";
            }
            else
            {
                lblGameInput.Text = "Place ID / ลิงก์เกม:";
                lblJobId.Text = "Job ID (ไม่บังคับ):";
                lblInputHint.Text = "รองรับ Place ID (เช่น 2753915549) หรือลิงก์ roblox.com/games/<PlaceId>/...";
            }
            ClearError();
        }

        void OnAccountRowToggled(int index)
        {
            if (index < 0 || index >= accountRows.Count) return;
            accountRows[index].Checked = !accountRows[index].Checked;
            lstAccounts.Invalidate();
            UpdateAccountSummary();
        }

        void SetAllAccountsChecked(bool value)
        {
            for (int i = 0; i < accountRows.Count; i++)
                accountRows[i].Checked = value;
            lstAccounts.Invalidate();
            UpdateAccountSummary();
        }

        void UpdateAccountSummary()
        {
            int count = 0;
            for (int i = 0; i < accountRows.Count; i++)
            {
                if (accountRows[i].Checked) count++;
            }

            if (count == 0)
            {
                lblAccountSummary.Text = "ไม่ได้เลือกบัญชีเฉพาะ — จะเปิดตามบัญชีที่ติ๊กไว้ในหน้าหลัก";
                lblAccountSummary.ForeColor = DarkTheme.Muted;
            }
            else
            {
                lblAccountSummary.Text = "เลือกไว้ " + count + " บัญชี (จะเปิดเฉพาะบัญชีที่เลือกในรายการนี้)";
                lblAccountSummary.ForeColor = DarkTheme.Accent;
            }
        }

        void ClearError()
        {
            if (lblError != null && !string.IsNullOrEmpty(lblError.Text))
                lblError.Text = "";
        }

        void OnSaveClick()
        {
            string name = (txtName.Text ?? "").Trim();
            if (string.IsNullOrEmpty(name))
            {
                lblError.Text = "กรุณาตั้งชื่อ Preset";
                MessageBox.Show(this, "กรุณาตั้งชื่อ Preset ก่อนบันทึก", "RobloxMulti",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                txtName.InnerTextBox.Focus();
                return;
            }

            string gameInput = (txtGameInput.Text ?? "").Trim();
            string jobId = (txtJobId.Text ?? "").Trim();
            bool isVip = rbVip.Checked;

            LaunchTargetSpec parsedSpec;
            string parseErr;
            if (!RobloxServerResolver.ParseTargetInput(isVip, gameInput, jobId, out parsedSpec, out parseErr))
            {
                string firstLine = parseErr ?? "ลิงก์เกมหรือ Place ID ไม่ถูกต้อง";
                int nl = firstLine.IndexOf('\n');
                lblError.Text = nl > 0 ? firstLine.Substring(0, nl) : firstLine;
                MessageBox.Show(this, parseErr, "RobloxMulti",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                txtGameInput.InnerTextBox.Focus();
                return;
            }

            GamePreset output = isEditMode && initialSnapshot != null
                ? initialSnapshot.Clone()
                : new GamePreset();

            output.Name = name;
            output.ServerMode = isVip ? PresetServerMode.Vip : PresetServerMode.Normal;
            output.GameInput = gameInput;
            output.JobId = jobId;

            List<long> selectedIds = new List<long>();
            for (int i = 0; i < accountRows.Count; i++)
            {
                if (accountRows[i].Checked && accountRows[i].UserId > 0)
                    selectedIds.Add(accountRows[i].UserId);
            }
            output.AccountIds = selectedIds;

            if (!isEditMode)
            {
                output.Id = Guid.NewGuid().ToString("D");
                output.CreatedUtc = DateTime.UtcNow;
                output.LastUsedUtc = DateTime.MinValue;
            }

            savedResult = output;
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
