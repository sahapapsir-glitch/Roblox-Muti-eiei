// CloudVault.cs - Zero-Knowledge E2EE Cloud Account, Cross-Device Sync, Portable .rmvault & Account Secrets UI
// C# 5 compatible (.NET Framework 4.x csc.exe). Zero NuGet.
// Crypto matches cloud/src/index.js & cloud/src/webVaultHtml.js byte-for-byte:
//   PBKDF2-HMAC-SHA256 (120000 iter, 64B) -> authKey(32B) + vaultMasterKey(32B)
//   authProof = Base64(HMAC-SHA256(authKey, "robloxmulti-auth-v1:" + usernameLower))
//   encKey    = HMAC-SHA256(vaultMasterKey, "robloxmulti-enc-v1")
//   macKey    = HMAC-SHA256(vaultMasterKey, "robloxmulti-mac-v1")
//   Envelope  = AES-256-CBC (PKCS7) + HMAC-SHA256(macKey, "v1|" + ivB64 + "|" + ctB64)
using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace RobloxMulti
{
    internal sealed class VaultKeySet
    {
        public string AuthProof { get; set; }
        public byte[] EncKey { get; set; }
        public byte[] MacKey { get; set; }
    }

    internal sealed class VaultEnvelope
    {
        public int v { get; set; }
        public string alg { get; set; }
        public string iv { get; set; }
        public string ct { get; set; }
        public string mac { get; set; }
    }

    internal sealed class VaultPayload
    {
        public int SchemaVersion { get; set; }
        public string UpdatedUtc { get; set; }
        public string DeviceName { get; set; }
        public List<RobloxAccount> Accounts { get; set; }
        public List<GamePreset> Presets { get; set; }
        public Dictionary<string, object> Settings { get; set; }

        public VaultPayload()
        {
            SchemaVersion = 1;
            UpdatedUtc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
            DeviceName = Environment.MachineName ?? "Windows PC";
            Accounts = new List<RobloxAccount>();
            Presets = new List<GamePreset>();
        }

        public static VaultPayload FromLocalState(IList<RobloxAccount> accounts, IList<GamePreset> presets, AppSettings settings)
        {
            VaultPayload p = new VaultPayload();
            p.SchemaVersion = 1;
            p.UpdatedUtc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
            p.DeviceName = Environment.MachineName ?? "Windows PC";

            if (accounts != null)
            {
                for (int i = 0; i < accounts.Count; i++)
                {
                    RobloxAccount a = accounts[i];
                    if (a == null) continue;
                    RobloxAccount copy = new RobloxAccount();
                    copy.UserId = a.UserId;
                    copy.Username = a.Username ?? "";
                    copy.DisplayName = a.DisplayName ?? "";
                    copy.Cookie = a.Cookie ?? "";
                    copy.Checked = a.Checked;
                    copy.AddedUtcTicks = a.AddedUtcTicks;
                    copy.LastValidatedUtcTicks = a.LastValidatedUtcTicks;
                    copy.LoginPassword = a.LoginPassword ?? "";
                    copy.Email = a.Email ?? "";
                    copy.TwoFactorBackup = a.TwoFactorBackup ?? "";
                    copy.Notes = a.Notes ?? "";
                    copy.Tag = a.Tag ?? "";
                    p.Accounts.Add(copy);
                }
            }

            if (presets != null)
            {
                for (int i = 0; i < presets.Count; i++)
                {
                    if (presets[i] != null) p.Presets.Add(presets[i].Clone());
                }
            }

            if (settings != null)
            {
                p.Settings = settings.ToCloudDictionary();
            }
            return p;
        }

        public string ToJson()
        {
            Dictionary<string, object> root = new Dictionary<string, object>();
            root["schemaVersion"] = SchemaVersion > 0 ? SchemaVersion : 1;
            root["updatedUtc"] = string.IsNullOrEmpty(UpdatedUtc)
                ? DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture)
                : UpdatedUtc;
            root["deviceName"] = DeviceName ?? "";

            List<Dictionary<string, object>> accList = new List<Dictionary<string, object>>();
            if (Accounts != null)
            {
                for (int i = 0; i < Accounts.Count; i++)
                {
                    RobloxAccount a = Accounts[i];
                    if (a == null) continue;
                    Dictionary<string, object> d = new Dictionary<string, object>();
                    d["userId"] = a.UserId;
                    d["username"] = a.Username ?? "";
                    d["displayName"] = a.DisplayName ?? "";
                    d["cookie"] = a.Cookie ?? "";
                    d["checked"] = a.Checked;
                    d["addedUtcTicks"] = a.AddedUtcTicks;
                    d["lastValidatedUtcTicks"] = a.LastValidatedUtcTicks;
                    d["loginPassword"] = a.LoginPassword ?? "";
                    d["email"] = a.Email ?? "";
                    d["twoFactorBackup"] = a.TwoFactorBackup ?? "";
                    d["notes"] = a.Notes ?? "";
                    d["tag"] = a.Tag ?? "";
                    accList.Add(d);
                }
            }
            root["accounts"] = accList;

            List<Dictionary<string, object>> preList = new List<Dictionary<string, object>>();
            if (Presets != null)
            {
                for (int i = 0; i < Presets.Count; i++)
                {
                    GamePreset pr = Presets[i];
                    if (pr == null) continue;
                    Dictionary<string, object> d = new Dictionary<string, object>();
                    d["id"] = pr.Id ?? "";
                    d["name"] = pr.Name ?? "";
                    d["serverMode"] = (int)pr.ServerMode;
                    d["gameInput"] = pr.GameInput ?? "";
                    d["jobId"] = pr.JobId ?? "";
                    d["accountIds"] = pr.AccountIds != null ? new List<long>(pr.AccountIds) : new List<long>();
                    d["createdUtc"] = pr.CreatedUtc != DateTime.MinValue
                        ? pr.CreatedUtc.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture)
                        : DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
                    d["lastUsedUtc"] = pr.LastUsedUtc != DateTime.MinValue
                        ? pr.LastUsedUtc.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture)
                        : "";
                    preList.Add(d);
                }
            }
            root["presets"] = preList;
            root["settings"] = Settings;

            JavaScriptSerializer ser = new JavaScriptSerializer();
            ser.MaxJsonLength = 8 * 1024 * 1024;
            return ser.Serialize(root);
        }

        public static VaultPayload FromJson(string json)
        {
            VaultPayload p = new VaultPayload();
            if (string.IsNullOrEmpty(json)) return p;

            JavaScriptSerializer ser = new JavaScriptSerializer();
            ser.MaxJsonLength = 8 * 1024 * 1024;
            Dictionary<string, object> root = ser.DeserializeObject(json) as Dictionary<string, object>;
            if (root == null) throw new InvalidDataException("ข้อมูล Vault ไม่ใช่ JSON ที่ถูกต้อง");

            p.SchemaVersion = GetInt(root, "schemaVersion", 1);
            p.UpdatedUtc = GetStr(root, "updatedUtc");
            p.DeviceName = GetStr(root, "deviceName");

            IEnumerable accRaw = GetObj(root, "accounts") as IEnumerable;
            if (accRaw != null && !(accRaw is string))
            {
                foreach (object item in accRaw)
                {
                    Dictionary<string, object> d = item as Dictionary<string, object>;
                    if (d == null) continue;
                    RobloxAccount a = new RobloxAccount();
                    a.UserId = GetLong(d, "userId", 0);
                    a.Username = GetStr(d, "username");
                    a.DisplayName = GetStr(d, "displayName");
                    a.Cookie = GetStr(d, "cookie");
                    a.Checked = GetBool(d, "checked", true);
                    a.AddedUtcTicks = GetLong(d, "addedUtcTicks", 0);
                    a.LastValidatedUtcTicks = GetLong(d, "lastValidatedUtcTicks", 0);
                    a.LoginPassword = GetStr(d, "loginPassword");
                    a.Email = GetStr(d, "email");
                    a.TwoFactorBackup = GetStr(d, "twoFactorBackup");
                    a.Notes = GetStr(d, "notes");
                    a.Tag = GetStr(d, "tag");
                    if ((a.UserId > 0 && !string.IsNullOrEmpty(a.Cookie)) || !string.IsNullOrEmpty(a.Username))
                        p.Accounts.Add(a);
                }
            }

            IEnumerable preRaw = GetObj(root, "presets") as IEnumerable;
            if (preRaw != null && !(preRaw is string))
            {
                foreach (object item in preRaw)
                {
                    Dictionary<string, object> d = item as Dictionary<string, object>;
                    if (d == null) continue;
                    GamePreset pr = new GamePreset();
                    string id = GetStr(d, "id");
                    pr.Id = string.IsNullOrEmpty(id) ? Guid.NewGuid().ToString("D") : id;
                    pr.Name = GetStr(d, "name");
                    int sm = GetInt(d, "serverMode", 0);
                    pr.ServerMode = sm == 1 ? PresetServerMode.Vip : PresetServerMode.Normal;
                    pr.GameInput = GetStr(d, "gameInput");
                    pr.JobId = GetStr(d, "jobId");
                    pr.AccountIds = GetLongList(d, "accountIds");
                    pr.CreatedUtc = ParseIsoUtc(GetStr(d, "createdUtc"), DateTime.UtcNow);
                    pr.LastUsedUtc = ParseIsoUtc(GetStr(d, "lastUsedUtc"), DateTime.MinValue);
                    if (!string.IsNullOrEmpty(pr.Name) && !string.IsNullOrEmpty(pr.GameInput))
                        p.Presets.Add(pr);
                }
            }

            Dictionary<string, object> settingsObj = GetObj(root, "settings") as Dictionary<string, object>;
            if (settingsObj != null) p.Settings = settingsObj;

            return p;
        }

        public static List<RobloxAccount> MergeAccounts(IList<RobloxAccount> localAccounts, IList<RobloxAccount> cloudAccounts)
        {
            List<RobloxAccount> result = new List<RobloxAccount>();
            if (cloudAccounts != null)
            {
                for (int i = 0; i < cloudAccounts.Count; i++)
                {
                    if (cloudAccounts[i] != null) result.Add(CloneAccount(cloudAccounts[i]));
                }
            }
            if (localAccounts != null)
            {
                for (int i = 0; i < localAccounts.Count; i++)
                {
                    if (localAccounts[i] == null) continue;
                    RobloxAccount local = CloneAccount(localAccounts[i]);
                    int match = FindMatchingAccountIndex(result, local);
                    if (match < 0)
                    {
                        result.Add(local);
                    }
                    else
                    {
                        RobloxAccount merged = result[match];
                        if (merged.UserId <= 0 && local.UserId > 0) merged.UserId = local.UserId;
                        if (string.IsNullOrEmpty(merged.Username) && !string.IsNullOrEmpty(local.Username)) merged.Username = local.Username;
                        if (string.IsNullOrEmpty(merged.DisplayName) && !string.IsNullOrEmpty(local.DisplayName)) merged.DisplayName = local.DisplayName;
                        // Prefer newer validated cookie if both exist
                        if (string.IsNullOrEmpty(merged.Cookie) && !string.IsNullOrEmpty(local.Cookie))
                        {
                            merged.Cookie = local.Cookie;
                            merged.LastValidatedUtcTicks = local.LastValidatedUtcTicks;
                        }
                        else if (!string.IsNullOrEmpty(local.Cookie) && local.LastValidatedUtcTicks > merged.LastValidatedUtcTicks)
                        {
                            merged.Cookie = local.Cookie;
                            merged.LastValidatedUtcTicks = local.LastValidatedUtcTicks;
                        }
                        if (string.IsNullOrEmpty(merged.LoginPassword) && !string.IsNullOrEmpty(local.LoginPassword)) merged.LoginPassword = local.LoginPassword;
                        if (string.IsNullOrEmpty(merged.Email) && !string.IsNullOrEmpty(local.Email)) merged.Email = local.Email;
                        if (string.IsNullOrEmpty(merged.TwoFactorBackup) && !string.IsNullOrEmpty(local.TwoFactorBackup)) merged.TwoFactorBackup = local.TwoFactorBackup;
                        if (string.IsNullOrEmpty(merged.Notes) && !string.IsNullOrEmpty(local.Notes)) merged.Notes = local.Notes;
                        if (string.IsNullOrEmpty(merged.Tag) && !string.IsNullOrEmpty(local.Tag)) merged.Tag = local.Tag;
                    }
                }
            }
            return result;
        }

        public static List<GamePreset> MergePresets(IList<GamePreset> localPresets, IList<GamePreset> cloudPresets)
        {
            Dictionary<string, GamePreset> byId = new Dictionary<string, GamePreset>(StringComparer.OrdinalIgnoreCase);
            if (cloudPresets != null)
            {
                for (int i = 0; i < cloudPresets.Count; i++)
                {
                    GamePreset p = cloudPresets[i];
                    if (p != null && !string.IsNullOrEmpty(p.Id)) byId[p.Id] = p.Clone();
                }
            }
            if (localPresets != null)
            {
                for (int i = 0; i < localPresets.Count; i++)
                {
                    GamePreset p = localPresets[i];
                    if (p == null || string.IsNullOrEmpty(p.Id)) continue;
                    GamePreset existing;
                    if (!byId.TryGetValue(p.Id, out existing) || p.LastUsedUtc > existing.LastUsedUtc)
                        byId[p.Id] = p.Clone();
                }
            }
            return new List<GamePreset>(byId.Values);
        }

        static RobloxAccount CloneAccount(RobloxAccount a)
        {
            RobloxAccount c = new RobloxAccount();
            c.UserId = a.UserId;
            c.Username = a.Username ?? "";
            c.DisplayName = a.DisplayName ?? "";
            c.Cookie = a.Cookie ?? "";
            c.Checked = a.Checked;
            c.AddedUtcTicks = a.AddedUtcTicks;
            c.LastValidatedUtcTicks = a.LastValidatedUtcTicks;
            c.LoginPassword = a.LoginPassword ?? "";
            c.Email = a.Email ?? "";
            c.TwoFactorBackup = a.TwoFactorBackup ?? "";
            c.Notes = a.Notes ?? "";
            c.Tag = a.Tag ?? "";
            return c;
        }

        static int FindMatchingAccountIndex(List<RobloxAccount> list, RobloxAccount target)
        {
            for (int i = 0; i < list.Count; i++)
            {
                RobloxAccount cur = list[i];
                if (target.UserId > 0 && cur.UserId == target.UserId) return i;
                if (!string.IsNullOrEmpty(target.Username) &&
                    !string.IsNullOrEmpty(cur.Username) &&
                    string.Equals(cur.Username, target.Username, StringComparison.OrdinalIgnoreCase) &&
                    (cur.UserId <= 0 || target.UserId <= 0))
                    return i;
            }
            return -1;
        }

        static object GetObj(Dictionary<string, object> d, string key)
        {
            object v;
            if (d.TryGetValue(key, out v)) return v;
            foreach (KeyValuePair<string, object> kv in d)
            {
                if (string.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase)) return kv.Value;
            }
            return null;
        }

        static string GetStr(Dictionary<string, object> d, string key)
        {
            object v = GetObj(d, key);
            return v == null ? "" : (Convert.ToString(v, CultureInfo.InvariantCulture) ?? "");
        }

        static int GetInt(Dictionary<string, object> d, string key, int fallback)
        {
            object v = GetObj(d, key);
            if (v == null || v is bool) return fallback;
            try { return Convert.ToInt32(v, CultureInfo.InvariantCulture); }
            catch { return fallback; }
        }

        static long GetLong(Dictionary<string, object> d, string key, long fallback)
        {
            object v = GetObj(d, key);
            if (v == null || v is bool) return fallback;
            try { return Convert.ToInt64(v, CultureInfo.InvariantCulture); }
            catch { return fallback; }
        }

        static bool GetBool(Dictionary<string, object> d, string key, bool fallback)
        {
            object v = GetObj(d, key);
            if (v == null) return fallback;
            if (v is bool) return (bool)v;
            bool parsed;
            if (bool.TryParse(Convert.ToString(v, CultureInfo.InvariantCulture), out parsed)) return parsed;
            return fallback;
        }

        static List<long> GetLongList(Dictionary<string, object> d, string key)
        {
            List<long> list = new List<long>();
            IEnumerable items = GetObj(d, key) as IEnumerable;
            if (items == null || items is string) return list;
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
            return list;
        }

        static DateTime ParseIsoUtc(string s, DateTime fallback)
        {
            if (string.IsNullOrEmpty(s)) return fallback;
            DateTime dt;
            if (DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out dt))
                return dt;
            return fallback;
        }
    }

    internal static class VaultCrypto
    {
        public const int DefaultKdfIterations = 120000;
        public const string EnvelopeAlg = "A256CBC-HS256";
        public const string PortableFormatName = "RobloxMultiVault";

        public static byte[] RandomBytes(int length)
        {
            byte[] buf = new byte[length];
            using (RNGCryptoServiceProvider rng = new RNGCryptoServiceProvider())
            {
                rng.GetBytes(buf);
            }
            return buf;
        }

        /// <summary>Standard RFC 2898 PBKDF2-HMAC-SHA256 (compatible with Web Crypto API and .NET Framework 4.x).</summary>
        public static byte[] Pbkdf2HmacSha256(byte[] password, byte[] salt, int iterations, int outputBytes)
        {
            if (password == null) password = new byte[0];
            if (salt == null) salt = new byte[0];
            if (iterations <= 0) throw new ArgumentOutOfRangeException("iterations");
            if (outputBytes <= 0) throw new ArgumentOutOfRangeException("outputBytes");

            const int hLen = 32; // SHA-256 output size
            int blockCount = (outputBytes + hLen - 1) / hLen;
            byte[] output = new byte[outputBytes];
            int offset = 0;

            using (HMACSHA256 hmac = new HMACSHA256(password))
            {
                byte[] saltBlock = new byte[salt.Length + 4];
                Buffer.BlockCopy(salt, 0, saltBlock, 0, salt.Length);

                for (int blockIndex = 1; blockIndex <= blockCount; blockIndex++)
                {
                    saltBlock[salt.Length] = (byte)(blockIndex >> 24);
                    saltBlock[salt.Length + 1] = (byte)(blockIndex >> 16);
                    saltBlock[salt.Length + 2] = (byte)(blockIndex >> 8);
                    saltBlock[salt.Length + 3] = (byte)(blockIndex);

                    byte[] u = hmac.ComputeHash(saltBlock);
                    byte[] t = new byte[hLen];
                    Buffer.BlockCopy(u, 0, t, 0, hLen);

                    for (int iter = 1; iter < iterations; iter++)
                    {
                        u = hmac.ComputeHash(u);
                        for (int j = 0; j < hLen; j++)
                        {
                            t[j] ^= u[j];
                        }
                    }

                    int toCopy = Math.Min(hLen, outputBytes - offset);
                    Buffer.BlockCopy(t, 0, output, offset, toCopy);
                    offset += toCopy;
                }
            }
            return output;
        }

        public static byte[] HmacSha256(byte[] key, byte[] data)
        {
            using (HMACSHA256 hmac = new HMACSHA256(key))
            {
                return hmac.ComputeHash(data);
            }
        }

        public static bool ConstantTimeEqual(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            int diff = 0;
            for (int i = 0; i < a.Length; i++)
            {
                diff |= a[i] ^ b[i];
            }
            return diff == 0;
        }

        public static VaultKeySet DeriveKeys(string username, string password, string kdfSaltB64, int iterations)
        {
            byte[] salt = Convert.FromBase64String(kdfSaltB64);
            byte[] pwBytes = Encoding.UTF8.GetBytes(password ?? "");
            byte[] master = Pbkdf2HmacSha256(pwBytes, salt, iterations, 64);
            Array.Clear(pwBytes, 0, pwBytes.Length);

            byte[] authKey = new byte[32];
            byte[] vaultMaster = new byte[32];
            Buffer.BlockCopy(master, 0, authKey, 0, 32);
            Buffer.BlockCopy(master, 32, vaultMaster, 0, 32);
            Array.Clear(master, 0, master.Length);

            string userLower = (username ?? "").Trim().ToLowerInvariant();
            byte[] authProofBytes = HmacSha256(authKey, Encoding.UTF8.GetBytes("robloxmulti-auth-v1:" + userLower));
            byte[] encKey = HmacSha256(vaultMaster, Encoding.UTF8.GetBytes("robloxmulti-enc-v1"));
            byte[] macKey = HmacSha256(vaultMaster, Encoding.UTF8.GetBytes("robloxmulti-mac-v1"));

            Array.Clear(authKey, 0, authKey.Length);
            Array.Clear(vaultMaster, 0, vaultMaster.Length);

            VaultKeySet ks = new VaultKeySet();
            ks.AuthProof = Convert.ToBase64String(authProofBytes);
            ks.EncKey = encKey;
            ks.MacKey = macKey;
            return ks;
        }

        public static VaultEnvelope EncryptEnvelope(string plaintextJson, byte[] encKey, byte[] macKey)
        {
            if (encKey == null || encKey.Length != 32) throw new ArgumentException("Invalid encryption key");
            if (macKey == null || macKey.Length != 32) throw new ArgumentException("Invalid MAC key");

            byte[] plain = Encoding.UTF8.GetBytes(plaintextJson ?? "{}");
            byte[] iv = RandomBytes(16);
            byte[] ct;

            using (AesManaged aes = new AesManaged())
            {
                aes.KeySize = 256;
                aes.BlockSize = 128;
                aes.Mode = CipherMode.CBC;
                aes.Padding = PaddingMode.PKCS7;
                aes.Key = encKey;
                aes.IV = iv;

                using (MemoryStream ms = new MemoryStream())
                using (ICryptoTransform enc = aes.CreateEncryptor())
                using (CryptoStream cs = new CryptoStream(ms, enc, CryptoStreamMode.Write))
                {
                    cs.Write(plain, 0, plain.Length);
                    cs.FlushFinalBlock();
                    ct = ms.ToArray();
                }
            }
            Array.Clear(plain, 0, plain.Length);

            string ivB64 = Convert.ToBase64String(iv);
            string ctB64 = Convert.ToBase64String(ct);
            byte[] mac = HmacSha256(macKey, Encoding.UTF8.GetBytes("v1|" + ivB64 + "|" + ctB64));

            VaultEnvelope env = new VaultEnvelope();
            env.v = 1;
            env.alg = EnvelopeAlg;
            env.iv = ivB64;
            env.ct = ctB64;
            env.mac = Convert.ToBase64String(mac);
            return env;
        }

        public static string DecryptEnvelope(VaultEnvelope env, byte[] encKey, byte[] macKey)
        {
            if (env == null || env.v != 1 || !string.Equals(env.alg, EnvelopeAlg, StringComparison.Ordinal))
                throw new CryptographicException("รูปแบบข้อมูลเข้ารหัสไม่รองรับ");
            if (string.IsNullOrEmpty(env.iv) || string.IsNullOrEmpty(env.ct) || string.IsNullOrEmpty(env.mac))
                throw new CryptographicException("ข้อมูลเข้ารหัสไม่สมบูรณ์");

            byte[] expectedMac = HmacSha256(macKey, Encoding.UTF8.GetBytes("v1|" + env.iv + "|" + env.ct));
            byte[] actualMac = Convert.FromBase64String(env.mac);
            if (!ConstantTimeEqual(expectedMac, actualMac))
                throw new CryptographicException("รหัสผ่านหลักไม่ถูกต้อง หรือข้อมูลถูกแก้ไข");

            byte[] iv = Convert.FromBase64String(env.iv);
            byte[] ct = Convert.FromBase64String(env.ct);
            if (iv.Length != 16 || ct.Length < 16 || (ct.Length % 16) != 0)
                throw new CryptographicException("ข้อมูลเข้ารหัสเสียหาย");

            using (AesManaged aes = new AesManaged())
            {
                aes.KeySize = 256;
                aes.BlockSize = 128;
                aes.Mode = CipherMode.CBC;
                aes.Padding = PaddingMode.PKCS7;
                aes.Key = encKey;
                aes.IV = iv;

                using (MemoryStream ms = new MemoryStream())
                using (ICryptoTransform dec = aes.CreateDecryptor())
                using (CryptoStream cs = new CryptoStream(ms, dec, CryptoStreamMode.Write))
                {
                    cs.Write(ct, 0, ct.Length);
                    cs.FlushFinalBlock();
                    byte[] plain = ms.ToArray();
                    string result = Encoding.UTF8.GetString(plain);
                    Array.Clear(plain, 0, plain.Length);
                    return result;
                }
            }
        }

        public static string ExportPortableBundle(VaultPayload payload, string masterPassword, int iterations)
        {
            if (string.IsNullOrEmpty(masterPassword) || masterPassword.Length < 8)
                throw new ArgumentException("รหัสผ่านสำหรับไฟล์สำรองต้องมีอย่างน้อย 8 ตัวอักษร");
            int iter = iterations >= 100000 ? iterations : DefaultKdfIterations;
            string saltB64 = Convert.ToBase64String(RandomBytes(16));
            VaultKeySet keys = DeriveKeys("", masterPassword, saltB64, iter);
            VaultEnvelope env = EncryptEnvelope(payload.ToJson(), keys.EncKey, keys.MacKey);

            Dictionary<string, object> bundle = new Dictionary<string, object>();
            bundle["format"] = PortableFormatName;
            bundle["version"] = 1;
            bundle["exportedUtc"] = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
            bundle["kdf"] = "PBKDF2-HMAC-SHA256";
            bundle["kdfIterations"] = iter;
            bundle["kdfSalt"] = saltB64;

            Dictionary<string, object> envDict = new Dictionary<string, object>();
            envDict["v"] = env.v;
            envDict["alg"] = env.alg;
            envDict["iv"] = env.iv;
            envDict["ct"] = env.ct;
            envDict["mac"] = env.mac;
            bundle["envelope"] = envDict;

            JavaScriptSerializer ser = new JavaScriptSerializer();
            ser.MaxJsonLength = 8 * 1024 * 1024;
            return ser.Serialize(bundle);
        }

        public static VaultPayload ImportPortableBundle(string bundleJson, string masterPassword)
        {
            if (string.IsNullOrEmpty(bundleJson))
                throw new InvalidDataException("ไฟล์สำรองว่างเปล่า");

            JavaScriptSerializer ser = new JavaScriptSerializer();
            ser.MaxJsonLength = 8 * 1024 * 1024;
            Dictionary<string, object> bundle = ser.DeserializeObject(bundleJson) as Dictionary<string, object>;
            if (bundle == null)
                throw new InvalidDataException("ไม่ใช่ไฟล์ .rmvault ที่ถูกต้อง");

            string fmt = bundle.ContainsKey("format") ? Convert.ToString(bundle["format"]) : "";
            if (!string.Equals(fmt, PortableFormatName, StringComparison.Ordinal))
                throw new InvalidDataException("ไม่ใช่ไฟล์ .rmvault ของ RobloxMulti");

            string saltB64 = bundle.ContainsKey("kdfSalt") ? Convert.ToString(bundle["kdfSalt"]) : "";
            int iter = DefaultKdfIterations;
            if (bundle.ContainsKey("kdfIterations") && bundle["kdfIterations"] != null)
            {
                try { iter = Convert.ToInt32(bundle["kdfIterations"], CultureInfo.InvariantCulture); }
                catch { iter = DefaultKdfIterations; }
            }
            if (string.IsNullOrEmpty(saltB64) || iter < 10000 || iter > 1000000)
                throw new InvalidDataException("พารามิเตอร์เข้ารหัสในไฟล์ไม่ถูกต้อง");

            Dictionary<string, object> envDict = bundle.ContainsKey("envelope") ? bundle["envelope"] as Dictionary<string, object> : null;
            if (envDict == null) throw new InvalidDataException("ไม่พบข้อมูลเข้ารหัสในไฟล์");

            VaultEnvelope env = ParseEnvelopeDictionary(envDict);
            VaultKeySet keys = DeriveKeys("", masterPassword, saltB64, iter);
            string plain = DecryptEnvelope(env, keys.EncKey, keys.MacKey);
            return VaultPayload.FromJson(plain);
        }

        public static VaultEnvelope ParseEnvelopeDictionary(Dictionary<string, object> d)
        {
            if (d == null) return null;
            VaultEnvelope env = new VaultEnvelope();
            if (d.ContainsKey("v") && d["v"] != null)
            {
                try { env.v = Convert.ToInt32(d["v"], CultureInfo.InvariantCulture); }
                catch { env.v = 0; }
            }
            env.alg = d.ContainsKey("alg") && d["alg"] != null ? Convert.ToString(d["alg"]) : "";
            env.iv = d.ContainsKey("iv") && d["iv"] != null ? Convert.ToString(d["iv"]) : "";
            env.ct = d.ContainsKey("ct") && d["ct"] != null ? Convert.ToString(d["ct"]) : "";
            env.mac = d.ContainsKey("mac") && d["mac"] != null ? Convert.ToString(d["mac"]) : "";
            return env;
        }
    }

    internal sealed class CloudSession
    {
        public string ServerUrl { get; set; }
        public string Username { get; set; }
        public string Token { get; set; }
        public string KdfSalt { get; set; }
        public int KdfIterations { get; set; }
        public string EncKeyB64 { get; set; }
        public string MacKeyB64 { get; set; }
        public int LastRevision { get; set; }
        public string LastSyncUtc { get; set; }

        public bool IsValid()
        {
            return !string.IsNullOrEmpty(ServerUrl) &&
                   !string.IsNullOrEmpty(Username) &&
                   !string.IsNullOrEmpty(Token) &&
                   !string.IsNullOrEmpty(EncKeyB64) &&
                   !string.IsNullOrEmpty(MacKeyB64);
        }

        public byte[] GetEncKey() { return Convert.FromBase64String(EncKeyB64); }
        public byte[] GetMacKey() { return Convert.FromBase64String(MacKeyB64); }
    }

    internal static class CloudSessionStore
    {
        static readonly object fileLock = new object();

        public static string DefaultSessionPath
        {
            get
            {
                string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                return Path.Combine(Path.Combine(local, "RobloxMulti"), "cloud_session.dat");
            }
        }

        public static CloudSession Load()
        {
            return LoadFrom(DefaultSessionPath);
        }

        internal static CloudSession LoadFrom(string path)
        {
            lock (fileLock)
            {
                if (!File.Exists(path)) return null;
                try
                {
                    byte[] enc = File.ReadAllBytes(path);
                    if (enc == null || enc.Length == 0) return null;
                    byte[] plain = ProtectedData.Unprotect(enc, null, DataProtectionScope.CurrentUser);
                    string json = Encoding.UTF8.GetString(plain);
                    Array.Clear(plain, 0, plain.Length);

                    JavaScriptSerializer ser = new JavaScriptSerializer();
                    CloudSession s = ser.Deserialize<CloudSession>(json);
                    if (s != null && s.IsValid()) return s;
                }
                catch { }
                return null;
            }
        }

        public static bool Save(CloudSession session)
        {
            return SaveTo(DefaultSessionPath, session);
        }

        internal static bool SaveTo(string path, CloudSession session)
        {
            if (session == null || !session.IsValid()) return false;
            lock (fileLock)
            {
                try
                {
                    string dir = Path.GetDirectoryName(path);
                    if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                        Directory.CreateDirectory(dir);

                    JavaScriptSerializer ser = new JavaScriptSerializer();
                    string json = ser.Serialize(session);
                    byte[] plain = Encoding.UTF8.GetBytes(json);
                    byte[] enc = ProtectedData.Protect(plain, null, DataProtectionScope.CurrentUser);
                    Array.Clear(plain, 0, plain.Length);

                    string tmp = path + ".tmp";
                    File.WriteAllBytes(tmp, enc);
                    if (File.Exists(path))
                    {
                        try { File.Replace(tmp, path, null); }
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
                    return true;
                }
                catch
                {
                    return false;
                }
            }
        }

        public static void Clear()
        {
            ClearAt(DefaultSessionPath);
        }

        internal static void ClearAt(string path)
        {
            lock (fileLock)
            {
                try { if (File.Exists(path)) File.Delete(path); }
                catch { }
            }
        }
    }

    internal static class CloudVaultClient
    {
        static readonly Regex UsernameRegex = new Regex("^[a-zA-Z0-9._-]{3,32}$", RegexOptions.Compiled);

        public static string NormalizeServerUrl(string raw, out string error)
        {
            error = null;
            string s = (raw ?? "").Trim();
            if (string.IsNullOrEmpty(s))
            {
                error = "กรุณากรอก URL เซิร์ฟเวอร์ Cloud Vault (เช่น https://robloxmulti-vault.xxxx.workers.dev)";
                return null;
            }
            if (!s.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                !s.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                s = "https://" + s;
            }
            Uri uri;
            if (!Uri.TryCreate(s, UriKind.Absolute, out uri))
            {
                error = "รูปแบบ URL เซิร์ฟเวอร์ไม่ถูกต้อง";
                return null;
            }
            bool isLocal = string.Equals(uri.Host, "localhost", StringComparison.OrdinalIgnoreCase) ||
                           string.Equals(uri.Host, "127.0.0.1", StringComparison.OrdinalIgnoreCase);
            if (!string.Equals(uri.Scheme, "https", StringComparison.OrdinalIgnoreCase) && !isLocal)
            {
                error = "เพื่อความปลอดภัย เซิร์ฟเวอร์คลาวด์ต้องใช้ HTTPS เท่านั้น";
                return null;
            }
            return uri.GetLeftPart(UriPartial.Authority).TrimEnd('/');
        }

        public static bool ValidateCredentialsInput(string username, string password, out string error)
        {
            error = null;
            string u = (username ?? "").Trim();
            if (!UsernameRegex.IsMatch(u))
            {
                error = "ชื่อผู้ใช้ต้องยาว 3–32 ตัวอักษร (ใช้ได้เฉพาะ a-z, A-Z, 0-9, ., _, -)";
                return false;
            }
            if (string.IsNullOrEmpty(password) || password.Length < 8)
            {
                error = "รหัสผ่านหลักต้องมีอย่างน้อย 8 ตัวอักษร";
                return false;
            }
            return true;
        }

        public static bool Register(string rawServerUrl, string username, string password, out CloudSession session, out string error)
        {
            session = null;
            string baseUrl = NormalizeServerUrl(rawServerUrl, out error);
            if (baseUrl == null) return false;
            if (!ValidateCredentialsInput(username, password, out error)) return false;

            string u = username.Trim();
            string saltB64 = Convert.ToBase64String(VaultCrypto.RandomBytes(16));
            int iter = VaultCrypto.DefaultKdfIterations;
            VaultKeySet keys = VaultCrypto.DeriveKeys(u, password, saltB64, iter);

            Dictionary<string, object> req = new Dictionary<string, object>();
            req["username"] = u;
            req["kdfSalt"] = saltB64;
            req["kdfIterations"] = iter;
            req["authProof"] = keys.AuthProof;
            req["deviceName"] = GetDeviceName();

            int status;
            Dictionary<string, object> resp;
            if (!SendJson("POST", baseUrl + "/api/auth/register", null, req, out status, out resp, out error))
                return false;
            if (status < 200 || status >= 300)
            {
                error = ExtractApiError(resp, "สมัครสมาชิกไม่สำเร็จ (HTTP " + status + ")");
                return false;
            }

            session = new CloudSession();
            session.ServerUrl = baseUrl;
            session.Username = GetStr(resp, "username", u);
            session.Token = GetStr(resp, "token", "");
            session.KdfSalt = GetStr(resp, "kdfSalt", saltB64);
            session.KdfIterations = GetInt(resp, "kdfIterations", iter);
            session.EncKeyB64 = Convert.ToBase64String(keys.EncKey);
            session.MacKeyB64 = Convert.ToBase64String(keys.MacKey);
            session.LastRevision = GetInt(resp, "revision", 0);
            session.LastSyncUtc = "";
            if (!session.IsValid())
            {
                session = null;
                error = "เซิร์ฟเวอร์ส่งข้อมูลเซสชันกลับมาไม่สมบูรณ์";
                return false;
            }
            return true;
        }

        public static bool Login(string rawServerUrl, string username, string password, out CloudSession session, out int cloudRevision, out string error)
        {
            session = null;
            cloudRevision = 0;
            string baseUrl = NormalizeServerUrl(rawServerUrl, out error);
            if (baseUrl == null) return false;
            if (!ValidateCredentialsInput(username, password, out error)) return false;

            string u = username.Trim();

            // Step 1: fetch user's KDF parameters (anti-enumeration fake salt if unknown)
            Dictionary<string, object> pReq = new Dictionary<string, object>();
            pReq["username"] = u;
            int pStatus;
            Dictionary<string, object> pResp;
            if (!SendJson("POST", baseUrl + "/api/auth/params", null, pReq, out pStatus, out pResp, out error))
                return false;
            if (pStatus < 200 || pStatus >= 300)
            {
                error = ExtractApiError(pResp, "ไม่สามารถดึงพารามิเตอร์ล็อกอินได้ (HTTP " + pStatus + ")");
                return false;
            }

            string saltB64 = GetStr(pResp, "kdfSalt", "");
            int iter = GetInt(pResp, "kdfIterations", VaultCrypto.DefaultKdfIterations);
            if (string.IsNullOrEmpty(saltB64) || iter < 100000 || iter > 600000)
            {
                error = "พารามิเตอร์ความปลอดภัยจากเซิร์ฟเวอร์ไม่ถูกต้อง";
                return false;
            }

            // Step 2: derive authProof + encryption keys strictly locally
            VaultKeySet keys = VaultCrypto.DeriveKeys(u, password, saltB64, iter);

            Dictionary<string, object> lReq = new Dictionary<string, object>();
            lReq["username"] = u;
            lReq["authProof"] = keys.AuthProof;
            lReq["deviceName"] = GetDeviceName();

            int lStatus;
            Dictionary<string, object> lResp;
            if (!SendJson("POST", baseUrl + "/api/auth/login", null, lReq, out lStatus, out lResp, out error))
                return false;
            if (lStatus < 200 || lStatus >= 300)
            {
                error = ExtractApiError(lResp, "เข้าสู่ระบบไม่สำเร็จ (HTTP " + lStatus + ")");
                return false;
            }

            cloudRevision = GetInt(lResp, "revision", 0);
            session = new CloudSession();
            session.ServerUrl = baseUrl;
            session.Username = GetStr(lResp, "username", u);
            session.Token = GetStr(lResp, "token", "");
            session.KdfSalt = GetStr(lResp, "kdfSalt", saltB64);
            session.KdfIterations = GetInt(lResp, "kdfIterations", iter);
            session.EncKeyB64 = Convert.ToBase64String(keys.EncKey);
            session.MacKeyB64 = Convert.ToBase64String(keys.MacKey);
            session.LastRevision = 0;
            session.LastSyncUtc = "";
            if (!session.IsValid())
            {
                session = null;
                error = "เซิร์ฟเวอร์ส่งข้อมูลเซสชันกลับมาไม่สมบูรณ์";
                return false;
            }
            return true;
        }

        public static void Logout(CloudSession session)
        {
            if (session == null || !session.IsValid()) return;
            try
            {
                int status;
                Dictionary<string, object> resp;
                string err;
                SendJson("POST", session.ServerUrl + "/api/auth/logout", session.Token, new Dictionary<string, object>(), out status, out resp, out err);
            }
            catch { }
        }

        public static bool PullVault(
            CloudSession session,
            out VaultPayload payload,
            out int revision,
            out string updatedAt,
            out bool exists,
            out bool unauthorized,
            out string error)
        {
            payload = null;
            revision = 0;
            updatedAt = "";
            exists = false;
            unauthorized = false;
            error = null;

            if (session == null || !session.IsValid())
            {
                error = "ยังไม่ได้เข้าสู่ระบบบัญชีคลาวด์";
                return false;
            }

            int status;
            Dictionary<string, object> resp;
            if (!SendJson("GET", session.ServerUrl + "/api/vault", session.Token, null, out status, out resp, out error))
                return false;
            if (status == 401)
            {
                unauthorized = true;
                error = "เซสชันหมดอายุ กรุณาเข้าสู่ระบบบัญชีคลาวด์ใหม่";
                return false;
            }
            if (status < 200 || status >= 300)
            {
                error = ExtractApiError(resp, "ดึงข้อมูลจากคลาวด์ไม่สำเร็จ (HTTP " + status + ")");
                return false;
            }

            revision = GetInt(resp, "revision", 0);
            updatedAt = GetStr(resp, "updatedAt", "");
            exists = resp != null && resp.ContainsKey("exists") && resp["exists"] is bool && (bool)resp["exists"];
            if (!exists || !resp.ContainsKey("envelope") || resp["envelope"] == null)
            {
                payload = new VaultPayload();
                return true;
            }

            try
            {
                Dictionary<string, object> envDict = resp["envelope"] as Dictionary<string, object>;
                VaultEnvelope env = VaultCrypto.ParseEnvelopeDictionary(envDict);
                string plainJson = VaultCrypto.DecryptEnvelope(env, session.GetEncKey(), session.GetMacKey());
                payload = VaultPayload.FromJson(plainJson);
                return true;
            }
            catch (Exception ex)
            {
                error = "ถอดรหัสข้อมูลจากคลาวด์ไม่สำเร็จ: " + ex.Message;
                return false;
            }
        }

        public static bool PushVault(
            CloudSession session,
            VaultPayload payload,
            int expectedRevision,
            bool force,
            out int newRevision,
            out string updatedAt,
            out bool conflict,
            out int conflictRevision,
            out bool unauthorized,
            out string error)
        {
            newRevision = expectedRevision;
            updatedAt = "";
            conflict = false;
            conflictRevision = expectedRevision;
            unauthorized = false;
            error = null;

            if (session == null || !session.IsValid())
            {
                error = "ยังไม่ได้เข้าสู่ระบบบัญชีคลาวด์";
                return false;
            }

            VaultEnvelope env = VaultCrypto.EncryptEnvelope(payload.ToJson(), session.GetEncKey(), session.GetMacKey());
            Dictionary<string, object> envDict = new Dictionary<string, object>();
            envDict["v"] = env.v;
            envDict["alg"] = env.alg;
            envDict["iv"] = env.iv;
            envDict["ct"] = env.ct;
            envDict["mac"] = env.mac;

            Dictionary<string, object> body = new Dictionary<string, object>();
            body["expectedRevision"] = expectedRevision;
            body["deviceName"] = GetDeviceName();
            body["force"] = force;
            body["envelope"] = envDict;

            int status;
            Dictionary<string, object> resp;
            if (!SendJson("PUT", session.ServerUrl + "/api/vault", session.Token, body, out status, out resp, out error))
                return false;

            if (status == 401)
            {
                unauthorized = true;
                error = "เซสชันหมดอายุ กรุณาเข้าสู่ระบบบัญชีคลาวด์ใหม่";
                return false;
            }
            if (status == 409)
            {
                conflict = true;
                conflictRevision = GetInt(resp, "revision", expectedRevision);
                error = ExtractApiError(resp, "ข้อมูลบนคลาวด์ถูกอัปเดตจากอุปกรณ์อื่นแล้ว");
                return false;
            }
            if (status < 200 || status >= 300)
            {
                error = ExtractApiError(resp, "บันทึกขึ้นคลาวด์ไม่สำเร็จ (HTTP " + status + ")");
                return false;
            }

            newRevision = GetInt(resp, "revision", expectedRevision + 1);
            updatedAt = GetStr(resp, "updatedAt", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
            return true;
        }

        public static bool ChangeMasterPassword(
            CloudSession session,
            string currentPassword,
            string newPassword,
            VaultPayload currentPayload,
            out string error)
        {
            error = null;
            if (session == null || !session.IsValid())
            {
                error = "ยังไม่ได้เข้าสู่ระบบบัญชีคลาวด์";
                return false;
            }
            if (string.IsNullOrEmpty(newPassword) || newPassword.Length < 8)
            {
                error = "รหัสผ่านหลักใหม่ต้องมีอย่างน้อย 8 ตัวอักษร";
                return false;
            }

            VaultKeySet curKeys = VaultCrypto.DeriveKeys(session.Username, currentPassword, session.KdfSalt, session.KdfIterations);
            string newSalt = Convert.ToBase64String(VaultCrypto.RandomBytes(16));
            int newIter = VaultCrypto.DefaultKdfIterations;
            VaultKeySet newKeys = VaultCrypto.DeriveKeys(session.Username, newPassword, newSalt, newIter);

            VaultEnvelope newEnv = VaultCrypto.EncryptEnvelope(currentPayload.ToJson(), newKeys.EncKey, newKeys.MacKey);
            Dictionary<string, object> envDict = new Dictionary<string, object>();
            envDict["v"] = newEnv.v;
            envDict["alg"] = newEnv.alg;
            envDict["iv"] = newEnv.iv;
            envDict["ct"] = newEnv.ct;
            envDict["mac"] = newEnv.mac;

            Dictionary<string, object> body = new Dictionary<string, object>();
            body["currentAuthProof"] = curKeys.AuthProof;
            body["newKdfSalt"] = newSalt;
            body["newKdfIterations"] = newIter;
            body["newAuthProof"] = newKeys.AuthProof;
            body["expectedRevision"] = session.LastRevision;
            body["deviceName"] = GetDeviceName();
            body["envelope"] = envDict;

            int status;
            Dictionary<string, object> resp;
            if (!SendJson("POST", session.ServerUrl + "/api/auth/change-password", session.Token, body, out status, out resp, out error))
                return false;
            if (status < 200 || status >= 300)
            {
                error = ExtractApiError(resp, "เปลี่ยนรหัสผ่านหลักไม่สำเร็จ (HTTP " + status + ")");
                return false;
            }

            session.KdfSalt = newSalt;
            session.KdfIterations = newIter;
            session.EncKeyB64 = Convert.ToBase64String(newKeys.EncKey);
            session.MacKeyB64 = Convert.ToBase64String(newKeys.MacKey);
            session.LastRevision = GetInt(resp, "revision", session.LastRevision + 1);
            session.LastSyncUtc = GetStr(resp, "updatedAt", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
            return true;
        }

        public static bool RevokeOtherSessions(CloudSession session, out string error)
        {
            error = null;
            if (session == null || !session.IsValid())
            {
                error = "ยังไม่ได้เข้าสู่ระบบบัญชีคลาวด์";
                return false;
            }
            int status;
            Dictionary<string, object> resp;
            if (!SendJson("POST", session.ServerUrl + "/api/auth/revoke-others", session.Token, new Dictionary<string, object>(), out status, out resp, out error))
                return false;
            if (status < 200 || status >= 300)
            {
                error = ExtractApiError(resp, "ดำเนินการไม่สำเร็จ (HTTP " + status + ")");
                return false;
            }
            return true;
        }

        static bool SendJson(
            string method,
            string url,
            string bearerToken,
            Dictionary<string, object> payload,
            out int statusCode,
            out Dictionary<string, object> responseDict,
            out string error)
        {
            statusCode = 0;
            responseDict = null;
            error = null;
            RobloxHttp.EnsureTls12();

            try
            {
                using (HttpClient client = new HttpClient())
                {
                    client.Timeout = TimeSpan.FromSeconds(25);
                    client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "RobloxMulti-CloudVault/1.6.0");
                    client.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "application/json");
                    if (!string.IsNullOrEmpty(bearerToken))
                        client.DefaultRequestHeaders.TryAddWithoutValidation("Authorization", "Bearer " + bearerToken);

                    HttpRequestMessage req = new HttpRequestMessage(new HttpMethod(method), url);
                    if (payload != null)
                    {
                        JavaScriptSerializer ser = new JavaScriptSerializer();
                        ser.MaxJsonLength = 8 * 1024 * 1024;
                        string json = ser.Serialize(payload);
                        req.Content = new StringContent(json, Encoding.UTF8, "application/json");
                    }

                    using (req)
                    using (HttpResponseMessage resp = client.SendAsync(req).Result)
                    {
                        statusCode = (int)resp.StatusCode;
                        string respText = resp.Content != null ? resp.Content.ReadAsStringAsync().Result : "";
                        if (!string.IsNullOrEmpty(respText))
                        {
                            try
                            {
                                JavaScriptSerializer ser = new JavaScriptSerializer();
                                ser.MaxJsonLength = 8 * 1024 * 1024;
                                responseDict = ser.DeserializeObject(respText) as Dictionary<string, object>;
                            }
                            catch { }
                        }
                        return true;
                    }
                }
            }
            catch (Exception ex)
            {
                AggregateException agg = ex as AggregateException;
                if (agg != null && agg.InnerExceptions != null && agg.InnerExceptions.Count > 0)
                    ex = agg.InnerExceptions[0];
                if (ex.InnerException != null) ex = ex.InnerException;
                error = "เชื่อมต่อเซิร์ฟเวอร์คลาวด์ไม่สำเร็จ: " + ex.Message;
                return false;
            }
        }

        static string ExtractApiError(Dictionary<string, object> resp, string fallback)
        {
            if (resp != null && resp.ContainsKey("error") && resp["error"] != null)
            {
                string s = Convert.ToString(resp["error"]);
                if (!string.IsNullOrEmpty(s)) return s;
            }
            return fallback;
        }

        static string GetStr(Dictionary<string, object> d, string key, string fallback)
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return fallback;
            string s = Convert.ToString(d[key], CultureInfo.InvariantCulture);
            return string.IsNullOrEmpty(s) ? fallback : s;
        }

        static int GetInt(Dictionary<string, object> d, string key, int fallback)
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null || d[key] is bool) return fallback;
            try { return Convert.ToInt32(d[key], CultureInfo.InvariantCulture); }
            catch { return fallback; }
        }

        static string GetDeviceName()
        {
            try
            {
                string m = Environment.MachineName;
                if (!string.IsNullOrEmpty(m)) return "Windows (" + m + ")";
            }
            catch { }
            return "RobloxMulti Windows";
        }
    }

    // =========================================================================
    //  Dark-Themed Dialogs: Account Secrets, Change Password, .rmvault Password
    // =========================================================================

    internal sealed class AccountSecretsDialog : Form
    {
        readonly RobloxAccount target;
        readonly bool isNew;
        DarkTextBox txtUsername;
        DarkTextBox txtDisplayName;
        DarkTextBox txtPassword;
        DarkTextBox txtEmail;
        DarkTextBox txt2fa;
        DarkTextBox txtTag;
        DarkTextBox txtCookie;
        TextBox txtNotes;
        Label lblCopyToast;

        public RobloxAccount ResultAccount { get; private set; }

        public AccountSecretsDialog(RobloxAccount account)
        {
            isNew = account == null;
            target = account ?? new RobloxAccount();

            Text = isNew ? "เพิ่มบัญชี / รหัสผ่าน (Vault)" : ("รหัสผ่าน & โน้ต — " + target.DisplayLabel());
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(492, 476);
            BackColor = DarkTheme.Bg;
            ForeColor = DarkTheme.Text;
            Font = new Font("Leelawadee UI", 9.2f);

            DarkCard card = new DarkCard();
            card.Location = new Point(14, 14);
            card.Size = new Size(464, 404);
            Controls.Add(card);

            int y = 14;
            txtUsername = AddRow(card, "Username:", target.Username ?? "", y, false, true); y += 38;
            txtDisplayName = AddRow(card, "ชื่อแสดงผล:", target.DisplayName ?? "", y, false, false); y += 38;
            txtPassword = AddRow(card, "รหัสผ่าน:", target.LoginPassword ?? "", y, true, true); y += 38;
            txtEmail = AddRow(card, "อีเมล:", target.Email ?? "", y, false, true); y += 38;
            txt2fa = AddRow(card, "2FA Backup:", target.TwoFactorBackup ?? "", y, true, true); y += 38;
            txtTag = AddRow(card, "กลุ่ม / แท็ก:", target.Tag ?? "", y, false, false); y += 38;
            txtCookie = AddRow(card, "Cookie:", target.Cookie ?? "", y, true, true); y += 40;

            Label lblNotes = new Label();
            lblNotes.Text = "โน้ตส่วนตัว:";
            lblNotes.Location = new Point(14, y + 4);
            lblNotes.Size = new Size(92, 22);
            lblNotes.ForeColor = DarkTheme.Muted;
            card.Controls.Add(lblNotes);

            txtNotes = new TextBox();
            txtNotes.Multiline = true;
            txtNotes.ScrollBars = ScrollBars.Vertical;
            txtNotes.BorderStyle = BorderStyle.FixedSingle;
            txtNotes.BackColor = DarkTheme.InputBg;
            txtNotes.ForeColor = DarkTheme.Text;
            txtNotes.Location = new Point(110, y);
            txtNotes.Size = new Size(340, 86);
            txtNotes.Text = target.Notes ?? "";
            card.Controls.Add(txtNotes);

            lblCopyToast = new Label();
            lblCopyToast.Location = new Point(14, 434);
            lblCopyToast.Size = new Size(256, 26);
            lblCopyToast.ForeColor = DarkTheme.Success;
            lblCopyToast.Font = new Font("Leelawadee UI", 8.8f);
            lblCopyToast.Text = "เข้ารหัส DPAPI ในเครื่อง + E2EE เมื่อซิงก์คลาวด์";
            Controls.Add(lblCopyToast);

            DarkButton btnCancel = new DarkButton();
            btnCancel.Kind = DarkButtonKind.Secondary;
            btnCancel.Text = "ยกเลิก";
            btnCancel.Location = new Point(282, 430);
            btnCancel.Size = new Size(92, 32);
            btnCancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            Controls.Add(btnCancel);

            DarkButton btnSave = new DarkButton();
            btnSave.Kind = DarkButtonKind.Primary;
            btnSave.Text = "บันทึก";
            btnSave.Location = new Point(382, 430);
            btnSave.Size = new Size(96, 32);
            btnSave.Font = new Font("Leelawadee UI", 9.2f, FontStyle.Bold);
            btnSave.Click += delegate { OnSaveClick(); };
            Controls.Add(btnSave);

            AcceptButton = btnSave;
            CancelButton = btnCancel;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            DarkTheme.ApplyDarkTitleBar(this);
        }

        DarkTextBox AddRow(Control parent, string labelText, string initialValue, int y, bool masked, bool withCopy)
        {
            Label lbl = new Label();
            lbl.Text = labelText;
            lbl.Location = new Point(14, y + 4);
            lbl.Size = new Size(92, 22);
            lbl.ForeColor = DarkTheme.Muted;
            parent.Controls.Add(lbl);

            int width = 340;
            if (withCopy) width -= 62;
            if (masked) width -= 50;

            DarkTextBox tb = new DarkTextBox();
            tb.Location = new Point(110, y);
            tb.Size = new Size(width, 28);
            tb.Text = initialValue ?? "";
            if (masked) tb.UseSystemPasswordChar = true;
            parent.Controls.Add(tb);

            int rightX = 110 + width + 6;
            if (masked)
            {
                DarkButton btnEye = new DarkButton();
                btnEye.Kind = DarkButtonKind.Ghost;
                btnEye.Text = "ดู";
                btnEye.Location = new Point(rightX, y);
                btnEye.Size = new Size(44, 28);
                btnEye.Font = new Font("Leelawadee UI", 8.4f);
                btnEye.Click += delegate
                {
                    tb.UseSystemPasswordChar = !tb.UseSystemPasswordChar;
                    btnEye.Text = tb.UseSystemPasswordChar ? "ดู" : "ซ่อน";
                };
                parent.Controls.Add(btnEye);
                rightX += 50;
            }

            if (withCopy)
            {
                string copyLabel = labelText.TrimEnd(':');
                DarkButton btnCopy = new DarkButton();
                btnCopy.Kind = DarkButtonKind.Secondary;
                btnCopy.Text = "คัดลอก";
                btnCopy.Location = new Point(rightX, y);
                btnCopy.Size = new Size(56, 28);
                btnCopy.Font = new Font("Leelawadee UI", 8.2f);
                btnCopy.Click += delegate
                {
                    if (string.IsNullOrEmpty(tb.Text)) return;
                    try
                    {
                        Clipboard.SetText(tb.Text);
                        lblCopyToast.ForeColor = DarkTheme.Success;
                        lblCopyToast.Text = "คัดลอก " + copyLabel + " เรียบร้อยแล้ว";
                    }
                    catch { }
                };
                parent.Controls.Add(btnCopy);
            }

            return tb;
        }

        void OnSaveClick()
        {
            string un = (txtUsername.Text ?? "").Trim();
            string cookie = RobloxHttp.CleanCookieValue(txtCookie.Text ?? "");
            if (string.IsNullOrEmpty(un) && string.IsNullOrEmpty(cookie))
            {
                MessageBox.Show(this, "กรุณากรอก Username อย่างน้อย 1 ช่อง", "RobloxMulti",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            RobloxAccount updated = new RobloxAccount();
            updated.UserId = target.UserId;
            updated.Username = un;
            updated.DisplayName = string.IsNullOrEmpty((txtDisplayName.Text ?? "").Trim())
                ? un
                : txtDisplayName.Text.Trim();
            updated.Cookie = cookie;
            updated.Checked = isNew ? true : target.Checked;
            updated.AddedUtcTicks = target.AddedUtcTicks > 0 ? target.AddedUtcTicks : DateTime.UtcNow.Ticks;
            updated.LastValidatedUtcTicks = target.LastValidatedUtcTicks;
            updated.LoginPassword = txtPassword.Text ?? "";
            updated.Email = (txtEmail.Text ?? "").Trim();
            updated.TwoFactorBackup = (txt2fa.Text ?? "").Trim();
            updated.Tag = (txtTag.Text ?? "").Trim();
            updated.Notes = (txtNotes.Text ?? "").Trim();

            ResultAccount = updated;
            DialogResult = DialogResult.OK;
            Close();
        }
    }

    internal sealed class CloudChangePasswordDialog : Form
    {
        DarkTextBox txtCurrent;
        DarkTextBox txtNew;
        DarkTextBox txtConfirm;

        public string CurrentPassword { get; private set; }
        public string NewPassword { get; private set; }

        public CloudChangePasswordDialog()
        {
            Text = "เปลี่ยนรหัสผ่านหลัก (Master Password)";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(400, 232);
            BackColor = DarkTheme.Bg;
            ForeColor = DarkTheme.Text;
            Font = new Font("Leelawadee UI", 9.2f);

            DarkCard card = new DarkCard();
            card.Location = new Point(14, 14);
            card.Size = new Size(372, 160);
            Controls.Add(card);

            txtCurrent = AddField(card, "รหัสผ่านหลักเดิม:", 16);
            txtNew = AddField(card, "รหัสผ่านหลักใหม่:", 62);
            txtConfirm = AddField(card, "ยืนยันรหัสผ่านใหม่:", 108);

            DarkButton btnCancel = new DarkButton();
            btnCancel.Kind = DarkButtonKind.Secondary;
            btnCancel.Text = "ยกเลิก";
            btnCancel.Location = new Point(196, 186);
            btnCancel.Size = new Size(90, 32);
            btnCancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            Controls.Add(btnCancel);

            DarkButton btnOk = new DarkButton();
            btnOk.Kind = DarkButtonKind.Primary;
            btnOk.Text = "เปลี่ยนรหัส";
            btnOk.Location = new Point(292, 186);
            btnOk.Size = new Size(94, 32);
            btnOk.Font = new Font("Leelawadee UI", 9.2f, FontStyle.Bold);
            btnOk.Click += delegate
            {
                if (string.IsNullOrEmpty(txtCurrent.Text))
                {
                    MessageBox.Show(this, "กรุณากรอกรหัสผ่านหลักเดิม", "RobloxMulti", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                if (string.IsNullOrEmpty(txtNew.Text) || txtNew.Text.Length < 8)
                {
                    MessageBox.Show(this, "รหัสผ่านหลักใหม่ต้องมีอย่างน้อย 8 ตัวอักษร", "RobloxMulti", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                if (!string.Equals(txtNew.Text, txtConfirm.Text, StringComparison.Ordinal))
                {
                    MessageBox.Show(this, "รหัสผ่านหลักใหม่ทั้งสองช่องไม่ตรงกัน", "RobloxMulti", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                CurrentPassword = txtCurrent.Text;
                NewPassword = txtNew.Text;
                DialogResult = DialogResult.OK;
                Close();
            };
            Controls.Add(btnOk);

            AcceptButton = btnOk;
            CancelButton = btnCancel;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            DarkTheme.ApplyDarkTitleBar(this);
        }

        DarkTextBox AddField(Control parent, string label, int y)
        {
            Label l = new Label();
            l.Text = label;
            l.Location = new Point(14, y + 4);
            l.Size = new Size(124, 22);
            l.ForeColor = DarkTheme.Muted;
            parent.Controls.Add(l);

            DarkTextBox tb = new DarkTextBox();
            tb.Location = new Point(142, y);
            tb.Size = new Size(216, 28);
            tb.UseSystemPasswordChar = true;
            parent.Controls.Add(tb);
            return tb;
        }
    }

    internal sealed class VaultPasswordPromptDialog : Form
    {
        DarkTextBox txtPass;
        DarkTextBox txtConfirm;

        public string Password { get; private set; }

        public VaultPasswordPromptDialog(string title, string promptText, bool requireConfirm)
        {
            Text = title;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(400, requireConfirm ? 214 : 168);
            BackColor = DarkTheme.Bg;
            ForeColor = DarkTheme.Text;
            Font = new Font("Leelawadee UI", 9.2f);

            DarkCard card = new DarkCard();
            card.Location = new Point(14, 14);
            card.Size = new Size(372, requireConfirm ? 142 : 96);
            Controls.Add(card);

            Label lbl = new Label();
            lbl.Text = promptText;
            lbl.Location = new Point(14, 12);
            lbl.Size = new Size(344, 34);
            lbl.ForeColor = DarkTheme.Muted;
            card.Controls.Add(lbl);

            txtPass = new DarkTextBox();
            txtPass.Location = new Point(14, 52);
            txtPass.Size = new Size(344, 28);
            txtPass.UseSystemPasswordChar = true;
            card.Controls.Add(txtPass);

            if (requireConfirm)
            {
                Label l2 = new Label();
                l2.Text = "ยืนยันรหัสผ่าน:";
                l2.Location = new Point(14, 86);
                l2.Size = new Size(120, 18);
                l2.ForeColor = DarkTheme.Muted;
                card.Controls.Add(l2);

                txtConfirm = new DarkTextBox();
                txtConfirm.Location = new Point(14, 104);
                txtConfirm.Size = new Size(344, 28);
                txtConfirm.UseSystemPasswordChar = true;
                card.Controls.Add(txtConfirm);
            }

            int btnY = requireConfirm ? 168 : 122;
            DarkButton btnCancel = new DarkButton();
            btnCancel.Kind = DarkButtonKind.Secondary;
            btnCancel.Text = "ยกเลิก";
            btnCancel.Location = new Point(196, btnY);
            btnCancel.Size = new Size(90, 32);
            btnCancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            Controls.Add(btnCancel);

            DarkButton btnOk = new DarkButton();
            btnOk.Kind = DarkButtonKind.Primary;
            btnOk.Text = "ตกลง";
            btnOk.Location = new Point(292, btnY);
            btnOk.Size = new Size(94, 32);
            btnOk.Font = new Font("Leelawadee UI", 9.2f, FontStyle.Bold);
            btnOk.Click += delegate
            {
                if (string.IsNullOrEmpty(txtPass.Text) || (requireConfirm && txtPass.Text.Length < 8))
                {
                    MessageBox.Show(this,
                        requireConfirm ? "รหัสผ่านต้องมีอย่างน้อย 8 ตัวอักษร" : "กรุณากรอกรหัสผ่าน",
                        "RobloxMulti", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                if (requireConfirm && !string.Equals(txtPass.Text, txtConfirm.Text, StringComparison.Ordinal))
                {
                    MessageBox.Show(this, "รหัสผ่านทั้งสองช่องไม่ตรงกัน", "RobloxMulti", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                Password = txtPass.Text;
                DialogResult = DialogResult.OK;
                Close();
            };
            Controls.Add(btnOk);

            AcceptButton = btnOk;
            CancelButton = btnCancel;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            DarkTheme.ApplyDarkTitleBar(this);
        }
    }
}
