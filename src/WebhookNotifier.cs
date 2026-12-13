// WebhookNotifier.cs - Discord & Telegram Webhook Alerts + DPAPI encrypted webhooks.dat + Settings Dialog
// C# 5 compatible (.NET Framework 4.x csc.exe), zero NuGet, zero CS1690 public primitive fields on Controls.
// Secrets (Discord Webhook URL & Telegram Bot Token) are stored ONLY in DPAPI-encrypted webhooks.dat, NEVER settings.json.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace RobloxMulti
{
    internal enum AlertSeverity
    {
        Info = 0,
        Success = 1,
        Warning = 2,
        Error = 3
    }

    internal sealed class WebhookConfig
    {
        public bool Enabled { get; set; }
        public string DiscordWebhookUrl { get; set; }
        public string TelegramBotToken { get; set; }
        public string TelegramChatId { get; set; }
        public bool NotifyDisconnect { get; set; }
        public bool NotifyFreeze { get; set; }
        public bool NotifyRejoin { get; set; }
        public bool NotifyCookieExpired { get; set; }
        public bool HourlySummary { get; set; }

        public WebhookConfig()
        {
            Enabled = false;
            DiscordWebhookUrl = "";
            TelegramBotToken = "";
            TelegramChatId = "";
            NotifyDisconnect = true;
            NotifyFreeze = true;
            NotifyRejoin = true;
            NotifyCookieExpired = true;
            HourlySummary = false;
        }

        public void Sanitize()
        {
            DiscordWebhookUrl = CleanTrim(DiscordWebhookUrl, 1024);
            TelegramBotToken = CleanTrim(TelegramBotToken, 256);
            TelegramChatId = CleanTrim(TelegramChatId, 128);
        }

        public WebhookConfig Clone()
        {
            WebhookConfig c = new WebhookConfig();
            c.Enabled = Enabled;
            c.DiscordWebhookUrl = DiscordWebhookUrl ?? "";
            c.TelegramBotToken = TelegramBotToken ?? "";
            c.TelegramChatId = TelegramChatId ?? "";
            c.NotifyDisconnect = NotifyDisconnect;
            c.NotifyFreeze = NotifyFreeze;
            c.NotifyRejoin = NotifyRejoin;
            c.NotifyCookieExpired = NotifyCookieExpired;
            c.HourlySummary = HourlySummary;
            c.Sanitize();
            return c;
        }

        public bool HasValidDiscord()
        {
            return WebhookValidator.IsValidDiscordWebhookUrl(DiscordWebhookUrl);
        }

        public bool HasValidTelegram()
        {
            return WebhookValidator.IsValidTelegramConfig(TelegramBotToken, TelegramChatId);
        }

        public bool IsConfigured()
        {
            return HasValidDiscord() || HasValidTelegram();
        }

        public string GetConfiguredChannelsSummary()
        {
            bool d = HasValidDiscord();
            bool t = HasValidTelegram();
            if (d && t) return "Discord + Telegram";
            if (d) return "Discord";
            if (t) return "Telegram";
            return "ยังไม่ได้ตั้งค่า";
        }

        static string CleanTrim(string value, int maxLen)
        {
            if (value == null) return "";
            string s = value.Trim();
            if (s.Length > maxLen) s = s.Substring(0, maxLen);
            return s;
        }
    }

    internal static class WebhookValidator
    {
        static readonly string[] AllowedDiscordHosts = new string[]
        {
            "discord.com",
            "discordapp.com",
            "ptb.discord.com",
            "canary.discord.com",
            "ptb.discordapp.com",
            "canary.discordapp.com"
        };

        static readonly Regex RxRedactDiscord = new Regex(
            @"(/api/webhooks/\d+/)[^\s""'&?#/]+",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        static readonly Regex RxRedactTelegram = new Regex(
            @"(/bot\d+:)[A-Za-z0-9_\-]+",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public static bool IsValidDiscordWebhookUrl(string rawUrl)
        {
            string normalized;
            string error;
            return TryValidateDiscordWebhookUrl(rawUrl, out normalized, out error);
        }

        public static bool TryValidateDiscordWebhookUrl(string rawUrl, out string normalizedUrl, out string error)
        {
            normalizedUrl = null;
            error = null;

            string trimmed = (rawUrl ?? "").Trim();
            if (string.IsNullOrEmpty(trimmed))
            {
                error = "Discord Webhook URL ว่างเปล่า";
                return false;
            }
            if (trimmed.Length > 1024 || ContainsWhitespaceOrControl(trimmed))
            {
                error = "Discord Webhook URL มีอักขระไม่ถูกต้องหรือยาวเกินไป";
                return false;
            }

            Uri uri;
            if (!Uri.TryCreate(trimmed, UriKind.Absolute, out uri) || uri == null)
            {
                error = "รูปแบบ Discord Webhook URL ไม่ถูกต้อง";
                return false;
            }
            if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            {
                error = "Discord Webhook URL ต้องใช้ HTTPS เท่านั้น";
                return false;
            }
            if (!string.IsNullOrEmpty(uri.UserInfo) || !uri.IsDefaultPort || !string.IsNullOrEmpty(uri.Fragment))
            {
                error = "Discord Webhook URL ห้ามมีข้อมูลผู้ใช้ พอร์ต หรือ fragment";
                return false;
            }

            string host = (uri.Host ?? "").ToLowerInvariant();
            if (!IsAllowedDiscordHost(host))
            {
                error = "Discord Webhook URL ต้องเป็นโดเมน discord.com หรือ discordapp.com เท่านั้น";
                return false;
            }

            string rawPath = uri.AbsolutePath ?? "";
            if (rawPath.IndexOf("..", StringComparison.Ordinal) >= 0 ||
                rawPath.IndexOf("\\", StringComparison.Ordinal) >= 0 ||
                rawPath.IndexOf("%2e", StringComparison.OrdinalIgnoreCase) >= 0 ||
                rawPath.IndexOf("%2f", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                error = "พาธของ Discord Webhook URL ไม่ถูกต้อง";
                return false;
            }

            string[] segments = rawPath.Trim('/').Split('/');
            if (segments.Length != 4 ||
                !string.Equals(segments[0], "api", StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(segments[1], "webhooks", StringComparison.OrdinalIgnoreCase))
            {
                error = "Discord Webhook URL ต้องมีรูปแบบ https://discord.com/api/webhooks/<id>/<token>";
                return false;
            }

            string webhookId = segments[2];
            string webhookToken = segments[3];
            if (webhookId.Length < 1 || webhookId.Length > 30 || !IsAllAsciiDigits(webhookId))
            {
                error = "รหัส Webhook ID ของ Discord ไม่ถูกต้อง";
                return false;
            }
            if (webhookToken.Length < 1 || webhookToken.Length > 256 || !IsSafeDiscordToken(webhookToken))
            {
                error = "Token ของ Discord Webhook ไม่ถูกต้อง";
                return false;
            }

            string safeQuery = "";
            if (!string.IsNullOrEmpty(uri.Query))
            {
                if (!TryValidateDiscordQuery(uri.Query, out safeQuery))
                {
                    error = "พารามิเตอร์ Query ของ Discord Webhook ไม่รองรับ (รองรับเฉพาะ thread_id และ wait)";
                    return false;
                }
            }

            normalizedUrl = "https://" + host + "/api/webhooks/" + webhookId + "/" + webhookToken + safeQuery;
            return true;
        }

        public static bool IsValidTelegramConfig(string rawToken, string rawChatId)
        {
            string cleanToken;
            string cleanChatId;
            string error;
            return TryValidateTelegramConfig(rawToken, rawChatId, out cleanToken, out cleanChatId, out error);
        }

        public static bool TryValidateTelegramConfig(
            string rawToken,
            string rawChatId,
            out string cleanToken,
            out string cleanChatId,
            out string error)
        {
            cleanToken = null;
            cleanChatId = null;
            error = null;

            string tok = (rawToken ?? "").Trim();
            string cid = (rawChatId ?? "").Trim();

            if (string.IsNullOrEmpty(tok) && string.IsNullOrEmpty(cid))
            {
                error = "ยังไม่ได้กรอก Telegram Bot Token และ Chat ID";
                return false;
            }
            if (string.IsNullOrEmpty(tok))
            {
                error = "กรุณากรอก Telegram Bot Token";
                return false;
            }
            if (string.IsNullOrEmpty(cid))
            {
                error = "กรุณากรอก Telegram Chat ID";
                return false;
            }
            if (!IsValidTelegramBotToken(tok))
            {
                error = "รูปแบบ Telegram Bot Token ไม่ถูกต้อง (ต้องเป็นรูปแบบ 123456789:ABCdef...)";
                return false;
            }
            if (!IsValidTelegramChatId(cid))
            {
                error = "รูปแบบ Telegram Chat ID ไม่ถูกต้อง (ต้องเป็นตัวเลข เช่น -1001234567890 หรือ @channel)";
                return false;
            }

            cleanToken = tok;
            cleanChatId = cid;
            return true;
        }

        public static bool IsValidTelegramBotToken(string token)
        {
            if (string.IsNullOrEmpty(token) || token.Length > 200 || ContainsWhitespaceOrControl(token))
                return false;

            int colon = token.IndexOf(':');
            if (colon <= 0 || colon >= token.Length - 1) return false;
            if (token.IndexOf(':', colon + 1) >= 0) return false;

            string botId = token.Substring(0, colon);
            string secret = token.Substring(colon + 1);
            if (botId.Length < 1 || botId.Length > 20 || !IsAllAsciiDigits(botId)) return false;
            if (secret.Length < 6 || secret.Length > 160) return false;

            for (int i = 0; i < secret.Length; i++)
            {
                char ch = secret[i];
                bool ok = (ch >= 'A' && ch <= 'Z') ||
                          (ch >= 'a' && ch <= 'z') ||
                          (ch >= '0' && ch <= '9') ||
                          ch == '_' || ch == '-';
                if (!ok) return false;
            }
            return true;
        }

        public static bool IsValidTelegramChatId(string chatId)
        {
            if (string.IsNullOrEmpty(chatId) || chatId.Length > 100 || ContainsWhitespaceOrControl(chatId))
                return false;

            if (chatId[0] == '@')
            {
                if (chatId.Length < 6 || chatId.Length > 64) return false;
                for (int i = 1; i < chatId.Length; i++)
                {
                    char ch = chatId[i];
                    bool ok = (ch >= 'A' && ch <= 'Z') ||
                              (ch >= 'a' && ch <= 'z') ||
                              (ch >= '0' && ch <= '9') ||
                              ch == '_';
                    if (!ok) return false;
                }
                return true;
            }

            int start = chatId[0] == '-' ? 1 : 0;
            int digits = chatId.Length - start;
            if (digits < 1 || digits > 25) return false;
            for (int i = start; i < chatId.Length; i++)
            {
                if (chatId[i] < '0' || chatId[i] > '9') return false;
            }
            return true;
        }

        public static string BuildTelegramSendMessageUrl(string cleanToken)
        {
            if (!IsValidTelegramBotToken(cleanToken))
                throw new ArgumentException("Invalid Telegram bot token.");
            return "https://api.telegram.org/bot" + cleanToken + "/sendMessage";
        }

        public static string RedactSecrets(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            string s = RxRedactDiscord.Replace(text, "$1***");
            s = RxRedactTelegram.Replace(s, "$1***");
            return s;
        }

        static bool IsAllowedDiscordHost(string host)
        {
            for (int i = 0; i < AllowedDiscordHosts.Length; i++)
            {
                if (string.Equals(host, AllowedDiscordHosts[i], StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        static bool ContainsWhitespaceOrControl(string s)
        {
            for (int i = 0; i < s.Length; i++)
            {
                char ch = s[i];
                if (char.IsWhiteSpace(ch) || char.IsControl(ch)) return true;
            }
            return false;
        }

        static bool IsAllAsciiDigits(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] < '0' || s[i] > '9') return false;
            }
            return true;
        }

        static bool IsSafeDiscordToken(string s)
        {
            for (int i = 0; i < s.Length; i++)
            {
                char ch = s[i];
                bool ok = (ch >= 'A' && ch <= 'Z') ||
                          (ch >= 'a' && ch <= 'z') ||
                          (ch >= '0' && ch <= '9') ||
                          ch == '-' || ch == '_' || ch == '.';
                if (!ok) return false;
            }
            return true;
        }

        static bool TryValidateDiscordQuery(string query, out string safeQuery)
        {
            safeQuery = "";
            string q = query.TrimStart('?');
            if (string.IsNullOrEmpty(q)) return true;

            string[] pairs = q.Split('&');
            List<string> kept = new List<string>();
            for (int i = 0; i < pairs.Length; i++)
            {
                string p = pairs[i];
                if (string.IsNullOrEmpty(p)) continue;
                int eq = p.IndexOf('=');
                if (eq <= 0 || eq >= p.Length - 1) return false;
                string k = p.Substring(0, eq);
                string v = p.Substring(eq + 1);

                if (string.Equals(k, "thread_id", StringComparison.OrdinalIgnoreCase))
                {
                    if (v.Length < 1 || v.Length > 30 || !IsAllAsciiDigits(v)) return false;
                    kept.Add("thread_id=" + v);
                }
                else if (string.Equals(k, "wait", StringComparison.OrdinalIgnoreCase))
                {
                    if (!string.Equals(v, "true", StringComparison.OrdinalIgnoreCase) &&
                        !string.Equals(v, "false", StringComparison.OrdinalIgnoreCase))
                        return false;
                    kept.Add("wait=" + v.ToLowerInvariant());
                }
                else
                {
                    return false;
                }
            }

            if (kept.Count > 0)
                safeQuery = "?" + string.Join("&", kept.ToArray());
            return true;
        }
    }

    internal static class WebhookConfigStore
    {
        static readonly object fileLock = new object();
        static readonly byte[] DpapiEntropy = Encoding.UTF8.GetBytes("RobloxMulti.WebhookConfig.v1");

        public static string DefaultPath
        {
            get
            {
                string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                if (string.IsNullOrEmpty(local)) local = AppDomain.CurrentDomain.BaseDirectory;
                return Path.Combine(Path.Combine(local, "RobloxMulti"), "webhooks.dat");
            }
        }

        public static WebhookConfig Load()
        {
            string ignored;
            return LoadFrom(DefaultPath, out ignored);
        }

        public static WebhookConfig Load(out string error)
        {
            return LoadFrom(DefaultPath, out error);
        }

        internal static WebhookConfig LoadFrom(string path)
        {
            string ignored;
            return LoadFrom(path, out ignored);
        }

        internal static WebhookConfig LoadFrom(string path, out string error)
        {
            error = null;
            WebhookConfig cfg = new WebhookConfig();
            if (string.IsNullOrEmpty(path)) return cfg;

            lock (fileLock)
            {
                if (!File.Exists(path)) return cfg;
                byte[] plain = null;
                try
                {
                    byte[] encrypted = File.ReadAllBytes(path);
                    if (encrypted == null || encrypted.Length == 0) return cfg;

                    plain = ProtectedData.Unprotect(encrypted, DpapiEntropy, DataProtectionScope.CurrentUser);
                    string jsonText = Encoding.UTF8.GetString(plain);
                    if (string.IsNullOrEmpty(jsonText) || jsonText.Trim().Length == 0) return cfg;

                    JavaScriptSerializer ser = new JavaScriptSerializer();
                    Dictionary<string, object> dict = ser.DeserializeObject(jsonText) as Dictionary<string, object>;
                    if (dict == null)
                    {
                        error = "ไฟล์ webhooks.dat เสียหาย ใช้ค่าเริ่มต้นแทน";
                        return new WebhookConfig();
                    }

                    ApplyDictionary(cfg, dict);
                    cfg.Sanitize();
                    return cfg;
                }
                catch (Exception ex)
                {
                    error = "โหลดการตั้งค่า Webhook ไม่สำเร็จ ใช้ค่าเริ่มต้นแทน: " + ex.Message;
                    return new WebhookConfig();
                }
                finally
                {
                    if (plain != null) Array.Clear(plain, 0, plain.Length);
                }
            }
        }

        public static bool Save(WebhookConfig config, out string error)
        {
            return SaveTo(DefaultPath, config, out error);
        }

        internal static bool SaveTo(string path, WebhookConfig config, out string error)
        {
            error = null;
            if (string.IsNullOrEmpty(path))
            {
                error = "พาธไฟล์บันทึก Webhook ไม่ถูกต้อง";
                return false;
            }

            WebhookConfig safe = config != null ? config.Clone() : new WebhookConfig();
            byte[] plain = null;
            string tmp = null;

            lock (fileLock)
            {
                try
                {
                    string dir = Path.GetDirectoryName(path);
                    if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                        Directory.CreateDirectory(dir);

                    Dictionary<string, object> data = new Dictionary<string, object>();
                    data["Version"] = 1;
                    data["Enabled"] = safe.Enabled;
                    data["DiscordWebhookUrl"] = safe.DiscordWebhookUrl ?? "";
                    data["TelegramBotToken"] = safe.TelegramBotToken ?? "";
                    data["TelegramChatId"] = safe.TelegramChatId ?? "";
                    data["NotifyDisconnect"] = safe.NotifyDisconnect;
                    data["NotifyFreeze"] = safe.NotifyFreeze;
                    data["NotifyRejoin"] = safe.NotifyRejoin;
                    data["NotifyCookieExpired"] = safe.NotifyCookieExpired;
                    data["HourlySummary"] = safe.HourlySummary;

                    JavaScriptSerializer ser = new JavaScriptSerializer();
                    string jsonText = ser.Serialize(data);
                    plain = new UTF8Encoding(false).GetBytes(jsonText);
                    byte[] encrypted = ProtectedData.Protect(plain, DpapiEntropy, DataProtectionScope.CurrentUser);

                    tmp = path + ".tmp";
                    using (FileStream fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                        fs.Write(encrypted, 0, encrypted.Length);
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
                    return true;
                }
                catch (Exception ex)
                {
                    if (tmp != null)
                    {
                        try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                    }
                    error = "บันทึกการตั้งค่า Webhook ไม่สำเร็จ: " + ex.Message;
                    return false;
                }
                finally
                {
                    if (plain != null) Array.Clear(plain, 0, plain.Length);
                }
            }
        }

        static void ApplyDictionary(WebhookConfig cfg, Dictionary<string, object> dict)
        {
            cfg.Enabled = ReadBool(dict, "Enabled", cfg.Enabled);
            cfg.DiscordWebhookUrl = ReadString(dict, "DiscordWebhookUrl", cfg.DiscordWebhookUrl);
            cfg.TelegramBotToken = ReadString(dict, "TelegramBotToken", cfg.TelegramBotToken);
            cfg.TelegramChatId = ReadString(dict, "TelegramChatId", cfg.TelegramChatId);
            cfg.NotifyDisconnect = ReadBool(dict, "NotifyDisconnect", cfg.NotifyDisconnect);
            cfg.NotifyFreeze = ReadBool(dict, "NotifyFreeze", cfg.NotifyFreeze);
            cfg.NotifyRejoin = ReadBool(dict, "NotifyRejoin", cfg.NotifyRejoin);
            cfg.NotifyCookieExpired = ReadBool(dict, "NotifyCookieExpired", cfg.NotifyCookieExpired);
            cfg.HourlySummary = ReadBool(dict, "HourlySummary", cfg.HourlySummary);
        }

        static bool ReadBool(Dictionary<string, object> dict, string key, bool fallback)
        {
            object raw;
            if (!dict.TryGetValue(key, out raw) || raw == null) return fallback;
            if (raw is bool) return (bool)raw;
            string s = raw as string;
            if (s != null)
            {
                bool parsed;
                if (bool.TryParse(s, out parsed)) return parsed;
            }
            return fallback;
        }

        static string ReadString(Dictionary<string, object> dict, string key, string fallback)
        {
            object raw;
            if (!dict.TryGetValue(key, out raw) || raw == null) return fallback;
            string s = raw as string;
            return s != null ? s : fallback;
        }
    }

    internal static class WebhookPayloadBuilder
    {
        public const int ColorSuccess = 0x22C55E;
        public const int ColorInfo = 0x3B82F6;
        public const int ColorWarning = 0xF59E0B;
        public const int ColorError = 0xEF4444;

        public static int GetDiscordColor(AlertSeverity severity)
        {
            switch (severity)
            {
                case AlertSeverity.Success: return ColorSuccess;
                case AlertSeverity.Warning: return ColorWarning;
                case AlertSeverity.Error: return ColorError;
                default: return ColorInfo;
            }
        }

        public static string GetSeverityPrefix(AlertSeverity severity)
        {
            switch (severity)
            {
                case AlertSeverity.Success: return "\u2705";
                case AlertSeverity.Warning: return "\u26A0\uFE0F";
                case AlertSeverity.Error: return "\uD83D\uDEA8";
                default: return "\u2139\uFE0F";
            }
        }

        public static string BuildDiscordEmbedJson(
            AlertSeverity severity,
            string title,
            string description,
            string footer,
            DateTime utcNow)
        {
            string safeTitle = Truncate(string.IsNullOrEmpty(title) ? "แจ้งเตือน RobloxMulti" : title.Trim(), 240);
            string safeDesc = Truncate(description ?? "", 3800);
            string safeFooter = Truncate(string.IsNullOrEmpty(footer) ? "RobloxMulti v1.7.0" : footer.Trim(), 512);

            Dictionary<string, object> footerObj = new Dictionary<string, object>();
            footerObj["text"] = safeFooter;

            Dictionary<string, object> embed = new Dictionary<string, object>();
            embed["title"] = GetSeverityPrefix(severity) + " " + safeTitle;
            embed["description"] = safeDesc;
            embed["color"] = GetDiscordColor(severity);
            embed["timestamp"] = utcNow.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture);
            embed["footer"] = footerObj;

            Dictionary<string, object> root = new Dictionary<string, object>();
            root["username"] = "RobloxMulti";
            root["embeds"] = new object[] { embed };

            JavaScriptSerializer ser = new JavaScriptSerializer();
            return ser.Serialize(root);
        }

        public static string EscapeTelegramHtml(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            StringBuilder sb = new StringBuilder(text.Length + 16);
            for (int i = 0; i < text.Length; i++)
            {
                char ch = text[i];
                switch (ch)
                {
                    case '&': sb.Append("&amp;"); break;
                    case '<': sb.Append("&lt;"); break;
                    case '>': sb.Append("&gt;"); break;
                    case '"': sb.Append("&quot;"); break;
                    default: sb.Append(ch); break;
                }
            }
            return sb.ToString();
        }

        public static string BuildTelegramMessageJson(
            string chatId,
            AlertSeverity severity,
            string title,
            string description,
            string footer,
            DateTime utcNow)
        {
            string safeTitle = Truncate(string.IsNullOrEmpty(title) ? "แจ้งเตือน RobloxMulti" : title.Trim(), 220);
            string safeFooter = Truncate(string.IsNullOrEmpty(footer) ? "RobloxMulti v1.7.0" : footer.Trim(), 180);
            string timeText = utcNow.ToLocalTime().ToString("HH:mm:ss", CultureInfo.InvariantCulture);

            string headerHtml = "<b>" + GetSeverityPrefix(severity) + " " + EscapeTelegramHtml(safeTitle) + "</b>";
            string footerHtml = "\n\n<i>" + EscapeTelegramHtml(safeFooter) + " \u2022 " + timeText + "</i>";

            string desc = description ?? "";
            string htmlText = AssembleTelegramHtml(headerHtml, desc, footerHtml);
            if (htmlText.Length > 4096)
            {
                int maxDescChars = 2800;
                while (maxDescChars > 64)
                {
                    htmlText = AssembleTelegramHtml(headerHtml, Truncate(desc, maxDescChars), footerHtml);
                    if (htmlText.Length <= 4096) break;
                    maxDescChars = maxDescChars / 2;
                }
                if (htmlText.Length > 4096)
                    htmlText = headerHtml + footerHtml;
            }

            Dictionary<string, object> root = new Dictionary<string, object>();
            root["chat_id"] = chatId ?? "";
            root["text"] = htmlText;
            root["parse_mode"] = "HTML";
            root["disable_web_page_preview"] = true;

            JavaScriptSerializer ser = new JavaScriptSerializer();
            return ser.Serialize(root);
        }

        static string AssembleTelegramHtml(string headerHtml, string rawDesc, string footerHtml)
        {
            if (string.IsNullOrEmpty(rawDesc))
                return headerHtml + footerHtml;
            return headerHtml + "\n" + EscapeTelegramHtml(rawDesc) + footerHtml;
        }

        static string Truncate(string text, int maxLen)
        {
            if (string.IsNullOrEmpty(text) || text.Length <= maxLen) return text ?? "";
            if (maxLen <= 3) return text.Substring(0, maxLen);
            return text.Substring(0, maxLen - 3) + "...";
        }
    }

    internal sealed class WebhookPostResult
    {
        public int StatusCode;
        public string Body;
        public string Error;
        public int RetryAfterSeconds;
    }

    internal delegate WebhookPostResult WebhookPostFunc(string url, string jsonBody, int timeoutMs);
    internal delegate DateTime WebhookUtcNowFunc();

    internal sealed class WebhookNotifier : IDisposable
    {
        public const int DefaultDedupeCooldownSeconds = 30;
        const int MaxQueueSize = 64;
        const int HttpTimeoutMs = 10000;
        const int DefaultPacingDelayMs = 350;
        const int MaxResponseBodyChars = 65536;

        sealed class QueuedAlert
        {
            public AlertSeverity Severity;
            public string Title;
            public string Description;
            public string Footer;
            public DateTime CreatedUtc;
        }

        readonly object syncLock = new object();
        readonly object requestLock = new object();
        readonly Queue<QueuedAlert> queue = new Queue<QueuedAlert>();
        readonly Dictionary<string, DateTime> dedupeMap = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        readonly List<HttpWebRequest> activeRequests = new List<HttpWebRequest>();
        readonly WebhookPostFunc postFunc;
        readonly WebhookUtcNowFunc utcNowFunc;
        readonly int dedupeCooldownSeconds;
        readonly int pacingDelayMs;
        readonly AutoResetEvent wakeEvent = new AutoResetEvent(false);
        readonly ManualResetEvent stopEvent = new ManualResetEvent(false);
        readonly ManualResetEvent idleEvent = new ManualResetEvent(true);

        WebhookConfig config;
        Thread workerThread;
        volatile bool disposed;
        string lastStatus = "ยังไม่มีการส่งแจ้งเตือน";
        bool lastSendSucceeded;
        DateTime lastSentUtc;

        public WebhookNotifier()
            : this(null)
        {
        }

        public WebhookNotifier(WebhookConfig initialConfig)
            : this(initialConfig, null, null, DefaultDedupeCooldownSeconds, DefaultPacingDelayMs)
        {
        }

        internal WebhookNotifier(
            WebhookConfig initialConfig,
            WebhookPostFunc customPostFunc,
            WebhookUtcNowFunc customUtcNow,
            int dedupeSeconds,
            int pacingMs)
        {
            this.config = initialConfig != null ? initialConfig.Clone() : new WebhookConfig();
            this.postFunc = customPostFunc ?? SendHttpJsonPost;
            this.utcNowFunc = customUtcNow ?? DefaultUtcNow;
            this.dedupeCooldownSeconds = dedupeSeconds < 0 ? 0 : dedupeSeconds;
            this.pacingDelayMs = pacingMs < 0 ? 0 : pacingMs;
        }

        static DateTime DefaultUtcNow()
        {
            return DateTime.UtcNow;
        }

        public string LastStatus
        {
            get
            {
                lock (syncLock)
                {
                    return lastStatus;
                }
            }
        }

        public bool LastSendSucceeded
        {
            get
            {
                lock (syncLock)
                {
                    return lastSendSucceeded;
                }
            }
        }

        public DateTime LastSentUtc
        {
            get
            {
                lock (syncLock)
                {
                    return lastSentUtc;
                }
            }
        }

        public bool IsActive
        {
            get
            {
                lock (syncLock)
                {
                    return !disposed && config != null && config.Enabled && config.IsConfigured();
                }
            }
        }

        public void UpdateConfig(WebhookConfig newConfig)
        {
            lock (syncLock)
            {
                config = newConfig != null ? newConfig.Clone() : new WebhookConfig();
            }
        }

        public WebhookConfig GetConfigSnapshot()
        {
            lock (syncLock)
            {
                return config != null ? config.Clone() : new WebhookConfig();
            }
        }

        public void NotifyEvent(
            string dedupeKey,
            AlertSeverity severity,
            string title,
            string description,
            string footer)
        {
            if (disposed) return;

            lock (syncLock)
            {
                if (disposed || config == null || !config.Enabled || !config.IsConfigured())
                    return;

                DateTime now = utcNowFunc();
                if (!string.IsNullOrEmpty(dedupeKey) && dedupeCooldownSeconds > 0)
                {
                    DateTime lastAt;
                    if (dedupeMap.TryGetValue(dedupeKey, out lastAt))
                    {
                        double elapsed = (now - lastAt).TotalSeconds;
                        if (elapsed >= 0.0 && elapsed < dedupeCooldownSeconds)
                            return;
                    }
                    dedupeMap[dedupeKey] = now;
                    PruneDedupeMapLocked(now);
                }

                if (queue.Count >= MaxQueueSize)
                    queue.Dequeue();

                QueuedAlert item = new QueuedAlert();
                item.Severity = severity;
                item.Title = title ?? "";
                item.Description = description ?? "";
                item.Footer = footer ?? "";
                item.CreatedUtc = now;
                queue.Enqueue(item);
                idleEvent.Reset();

                if (workerThread == null)
                {
                    workerThread = new Thread(WorkerLoop);
                    workerThread.IsBackground = true;
                    workerThread.Name = "RobloxMulti.WebhookWorker";
                    workerThread.Start();
                }

                try { wakeEvent.Set(); } catch { }
            }
        }

        public void NotifyHourlySummary(
            int activeWindows,
            double totalRamMb,
            int savedAccounts,
            bool afkEnabled,
            bool resourceEnabled)
        {
            if (disposed) return;

            lock (syncLock)
            {
                if (disposed || config == null || !config.Enabled || !config.HourlySummary || !config.IsConfigured())
                    return;
            }

            int safeWindows = activeWindows < 0 ? 0 : activeWindows;
            double safeRam = (double.IsNaN(totalRamMb) || double.IsInfinity(totalRamMb) || totalRamMb < 0.0) ? 0.0 : totalRamMb;
            int safeAccounts = savedAccounts < 0 ? 0 : savedAccounts;

            StringBuilder desc = new StringBuilder();
            desc.Append("\u2022 หน้าต่าง Roblox ที่เปิดอยู่: ").Append(safeWindows).Append(" จอ\n");
            desc.Append("\u2022 การใช้ RAM รวม: ").Append(safeRam.ToString("N0", CultureInfo.InvariantCulture)).Append(" MB\n");
            desc.Append("\u2022 บัญชีที่บันทึกไว้: ").Append(safeAccounts).Append(" บัญชี\n");
            desc.Append("\u2022 กันหลุด Anti-AFK: ").Append(afkEnabled ? "เปิดอยู่" : "ปิด").Append("\n");
            desc.Append("\u2022 โหมดประหยัด PC: ").Append(resourceEnabled ? "เปิดอยู่" : "ปิด");

            NotifyEvent(
                "hourly_summary",
                AlertSeverity.Info,
                "สรุปรายชั่วโมง \u2014 RobloxMulti",
                desc.ToString(),
                "RobloxMulti v1.7.0 \u2022 รายงานอัตโนมัติรายชั่วโมง");
        }

        public bool SendTest(WebhookConfig cfg, out string statusMessage)
        {
            statusMessage = "";
            if (cfg == null)
            {
                statusMessage = "ไม่มีข้อมูลการตั้งค่า Webhook";
                return false;
            }

            WebhookConfig snap = cfg.Clone();
            DateTime now = utcNowFunc();
            bool ok = DispatchToChannels(
                snap,
                AlertSeverity.Success,
                "ทดสอบการแจ้งเตือนจาก RobloxMulti",
                "เชื่อมต่อระบบแจ้งเตือนสำเร็จ! คุณจะได้รับแจ้งเตือนเมื่อเกิดเหตุการณ์สำคัญกับบัญชี Roblox ที่นี่",
                "RobloxMulti v1.7.0 \u2022 ทดสอบการเชื่อมต่อ",
                now,
                true,
                out statusMessage);

            RecordLastStatus(ok, statusMessage, now);
            return ok;
        }

        internal void RecordExternalStatus(bool ok, string summary)
        {
            RecordLastStatus(ok, summary, utcNowFunc());
        }

        internal bool WaitForIdle(int timeoutMs)
        {
            if (disposed) return true;
            try
            {
                return idleEvent.WaitOne(timeoutMs);
            }
            catch
            {
                return true;
            }
        }

        void PruneDedupeMapLocked(DateTime nowUtc)
        {
            if (dedupeMap.Count <= 128) return;
            List<string> stale = new List<string>();
            double cutoff = Math.Max(60.0, dedupeCooldownSeconds * 2.0);
            foreach (KeyValuePair<string, DateTime> kv in dedupeMap)
            {
                if ((nowUtc - kv.Value).TotalSeconds > cutoff)
                    stale.Add(kv.Key);
            }
            for (int i = 0; i < stale.Count; i++)
                dedupeMap.Remove(stale[i]);
        }

        void WorkerLoop()
        {
            WaitHandle[] handles = new WaitHandle[] { stopEvent, wakeEvent };
            while (!disposed)
            {
                QueuedAlert next = null;
                WebhookConfig cfgSnap = null;
                lock (syncLock)
                {
                    if (disposed) break;
                    if (queue.Count > 0)
                    {
                        next = queue.Dequeue();
                        cfgSnap = config != null ? config.Clone() : null;
                    }
                    else
                    {
                        try { idleEvent.Set(); } catch { }
                    }
                }

                if (next == null)
                {
                    int idx;
                    try { idx = WaitHandle.WaitAny(handles); }
                    catch { break; }
                    if (idx == 0 || disposed) break;
                    continue;
                }

                try
                {
                    if (cfgSnap != null && cfgSnap.Enabled && cfgSnap.IsConfigured())
                    {
                        string summary;
                        bool ok = DispatchToChannels(
                            cfgSnap,
                            next.Severity,
                            next.Title,
                            next.Description,
                            next.Footer,
                            next.CreatedUtc,
                            false,
                            out summary);
                        RecordLastStatus(ok, summary, utcNowFunc());
                    }
                }
                catch (Exception ex)
                {
                    RecordLastStatus(false, "ข้อผิดพลาด: " + WebhookValidator.RedactSecrets(ex.Message), utcNowFunc());
                }
                finally
                {
                    lock (syncLock)
                    {
                        if (queue.Count == 0)
                        {
                            try { idleEvent.Set(); } catch { }
                        }
                    }
                }

                if (pacingDelayMs > 0 && !disposed)
                {
                    try
                    {
                        if (stopEvent.WaitOne(pacingDelayMs)) break;
                    }
                    catch
                    {
                        break;
                    }
                }
            }

            try { idleEvent.Set(); } catch { }
        }

        bool DispatchToChannels(
            WebhookConfig cfg,
            AlertSeverity severity,
            string title,
            string description,
            string footer,
            DateTime utcNow,
            bool strictValidationForTest,
            out string statusMessage)
        {
            List<string> results = new List<string>();
            bool anyAttempted = false;
            bool allOk = true;

            string rawDiscord = (cfg.DiscordWebhookUrl ?? "").Trim();
            if (!string.IsNullOrEmpty(rawDiscord))
            {
                string normDiscord;
                string valErr;
                if (WebhookValidator.TryValidateDiscordWebhookUrl(rawDiscord, out normDiscord, out valErr))
                {
                    anyAttempted = true;
                    string payload = WebhookPayloadBuilder.BuildDiscordEmbedJson(severity, title, description, footer, utcNow);
                    WebhookPostResult res = postFunc(normDiscord, payload, HttpTimeoutMs);
                    if (res != null && res.StatusCode == 429 && !strictValidationForTest && !disposed &&
                        res.RetryAfterSeconds > 0 && res.RetryAfterSeconds <= 5)
                    {
                        try
                        {
                            if (!stopEvent.WaitOne(res.RetryAfterSeconds * 1000) && !disposed)
                                res = postFunc(normDiscord, payload, HttpTimeoutMs);
                        }
                        catch { }
                    }

                    if (res != null && string.IsNullOrEmpty(res.Error) && res.StatusCode >= 200 && res.StatusCode < 300)
                    {
                        results.Add("Discord: สำเร็จ");
                    }
                    else
                    {
                        allOk = false;
                        results.Add("Discord: " + DescribeDiscordFailure(res));
                    }
                }
                else if (strictValidationForTest)
                {
                    allOk = false;
                    results.Add("Discord: " + valErr);
                }
            }

            string rawToken = (cfg.TelegramBotToken ?? "").Trim();
            string rawChatId = (cfg.TelegramChatId ?? "").Trim();
            if (!string.IsNullOrEmpty(rawToken) || !string.IsNullOrEmpty(rawChatId))
            {
                string cleanToken;
                string cleanChatId;
                string tgValErr;
                if (WebhookValidator.TryValidateTelegramConfig(rawToken, rawChatId, out cleanToken, out cleanChatId, out tgValErr))
                {
                    anyAttempted = true;
                    string tgUrl = WebhookValidator.BuildTelegramSendMessageUrl(cleanToken);
                    string payload = WebhookPayloadBuilder.BuildTelegramMessageJson(cleanChatId, severity, title, description, footer, utcNow);
                    WebhookPostResult res = postFunc(tgUrl, payload, HttpTimeoutMs);

                    string tgFailReason;
                    if (IsTelegramSuccess(res, out tgFailReason))
                    {
                        results.Add("Telegram: สำเร็จ");
                    }
                    else
                    {
                        allOk = false;
                        results.Add("Telegram: " + tgFailReason);
                    }
                }
                else if (strictValidationForTest)
                {
                    allOk = false;
                    results.Add("Telegram: " + tgValErr);
                }
            }

            if (results.Count == 0)
            {
                statusMessage = "กรุณากรอก Discord Webhook URL หรือ Telegram Bot Token + Chat ID อย่างน้อย 1 ช่องทาง";
                return false;
            }

            statusMessage = string.Join(" | ", results.ToArray());
            return anyAttempted && allOk;
        }

        static string DescribeDiscordFailure(WebhookPostResult res)
        {
            if (res == null) return "ไม่ได้รับการตอบกลับ";
            if (!string.IsNullOrEmpty(res.Error))
                return "เชื่อมต่อไม่สำเร็จ (" + WebhookValidator.RedactSecrets(res.Error) + ")";
            if (res.StatusCode == 429)
                return res.RetryAfterSeconds > 0
                    ? ("ถูกจำกัดความถี่ HTTP 429 (รอ " + res.RetryAfterSeconds + " วิ)")
                    : "ถูกจำกัดความถี่ (HTTP 429)";
            if (res.StatusCode == 401 || res.StatusCode == 403)
                return "Webhook Token ไม่ถูกต้องหรือไม่มีสิทธิ์ (HTTP " + res.StatusCode + ")";
            if (res.StatusCode == 404)
                return "ไม่พบ Webhook นี้บน Discord (HTTP 404)";

            string apiMsg = ExtractJsonStringField(res.Body, "message");
            if (!string.IsNullOrEmpty(apiMsg))
                return "HTTP " + res.StatusCode + " (" + WebhookValidator.RedactSecrets(apiMsg) + ")";
            return "ล้มเหลว (HTTP " + res.StatusCode + ")";
        }

        static bool IsTelegramSuccess(WebhookPostResult res, out string failReason)
        {
            failReason = null;
            if (res == null)
            {
                failReason = "ไม่ได้รับการตอบกลับ";
                return false;
            }
            if (!string.IsNullOrEmpty(res.Error))
            {
                failReason = "เชื่อมต่อไม่สำเร็จ (" + WebhookValidator.RedactSecrets(res.Error) + ")";
                return false;
            }

            bool hasOkField = false;
            bool okValue = false;
            string apiDesc = null;
            if (!string.IsNullOrEmpty(res.Body))
            {
                try
                {
                    JavaScriptSerializer ser = new JavaScriptSerializer();
                    Dictionary<string, object> dict = ser.DeserializeObject(res.Body) as Dictionary<string, object>;
                    if (dict != null)
                    {
                        object rawOk;
                        if (dict.TryGetValue("ok", out rawOk) && rawOk is bool)
                        {
                            hasOkField = true;
                            okValue = (bool)rawOk;
                        }
                        object rawDesc;
                        if (dict.TryGetValue("description", out rawDesc) && rawDesc != null)
                            apiDesc = Convert.ToString(rawDesc);
                    }
                }
                catch { }
            }

            if (res.StatusCode >= 200 && res.StatusCode < 300 && (!hasOkField || okValue))
                return true;

            if (!string.IsNullOrEmpty(apiDesc))
            {
                failReason = "HTTP " + res.StatusCode + " (" + WebhookValidator.RedactSecrets(apiDesc) + ")";
                return false;
            }
            if (res.StatusCode == 401)
            {
                failReason = "Bot Token ไม่ถูกต้อง (HTTP 401)";
                return false;
            }
            if (res.StatusCode == 400 || res.StatusCode == 403)
            {
                failReason = "Chat ID ไม่ถูกต้องหรือบอทยังไม่ได้เริ่มแชท (HTTP " + res.StatusCode + ")";
                return false;
            }
            failReason = "ล้มเหลว (HTTP " + res.StatusCode + ")";
            return false;
        }

        static string ExtractJsonStringField(string body, string key)
        {
            if (string.IsNullOrEmpty(body) || string.IsNullOrEmpty(key)) return null;
            try
            {
                JavaScriptSerializer ser = new JavaScriptSerializer();
                Dictionary<string, object> d = ser.DeserializeObject(body) as Dictionary<string, object>;
                object val;
                if (d != null && d.TryGetValue(key, out val) && val != null)
                    return Convert.ToString(val);
            }
            catch { }
            return null;
        }

        void RecordLastStatus(bool ok, string summary, DateTime utcNow)
        {
            string localTime = utcNow.ToLocalTime().ToString("HH:mm:ss", CultureInfo.InvariantCulture);
            string cleanSummary = WebhookValidator.RedactSecrets(summary ?? "");
            string formatted = "[" + localTime + "] " + (string.IsNullOrEmpty(cleanSummary) ? (ok ? "ส่งสำเร็จ" : "ส่งล้มเหลว") : cleanSummary);
            lock (syncLock)
            {
                lastSendSucceeded = ok;
                lastSentUtc = utcNow;
                lastStatus = formatted;
            }
        }

        WebhookPostResult SendHttpJsonPost(string url, string jsonBody, int timeoutMs)
        {
            RobloxHttp.EnsureTls12();
            WebhookPostResult result = new WebhookPostResult();
            HttpWebRequest req = null;
            try
            {
                req = (HttpWebRequest)WebRequest.Create(url);
                req.Method = "POST";
                req.Timeout = timeoutMs;
                req.ReadWriteTimeout = timeoutMs;
                req.AllowAutoRedirect = false;
                req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
                req.UserAgent = "RobloxMulti/1.7.0";
                req.Accept = "application/json";
                req.ContentType = "application/json; charset=utf-8";

                lock (requestLock)
                {
                    if (disposed)
                    {
                        result.Error = "ระบบแจ้งเตือนถูกปิดแล้ว";
                        return result;
                    }
                    activeRequests.Add(req);
                }

                byte[] bytes = new UTF8Encoding(false).GetBytes(jsonBody ?? "{}");
                req.ContentLength = bytes.Length;
                using (Stream reqStream = req.GetRequestStream())
                {
                    reqStream.Write(bytes, 0, bytes.Length);
                }

                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                {
                    result.StatusCode = (int)resp.StatusCode;
                    result.Body = ReadCappedBody(resp);
                    return result;
                }
            }
            catch (WebException wex)
            {
                HttpWebResponse errResp = wex.Response as HttpWebResponse;
                if (errResp != null)
                {
                    try
                    {
                        result.StatusCode = (int)errResp.StatusCode;
                        result.Body = ReadCappedBody(errResp);
                        if (result.StatusCode == 429)
                            result.RetryAfterSeconds = ParseRetryAfterSeconds(errResp.Headers, result.Body);
                    }
                    finally
                    {
                        errResp.Close();
                    }
                    return result;
                }
                result.Error = WebhookValidator.RedactSecrets(wex.Message);
                return result;
            }
            catch (Exception ex)
            {
                result.Error = WebhookValidator.RedactSecrets(ex.Message);
                return result;
            }
            finally
            {
                if (req != null)
                {
                    lock (requestLock)
                    {
                        activeRequests.Remove(req);
                    }
                }
            }
        }

        static string ReadCappedBody(HttpWebResponse resp)
        {
            if (resp == null) return "";
            using (Stream s = resp.GetResponseStream())
            {
                if (s == null) return "";
                using (StreamReader sr = new StreamReader(s, Encoding.UTF8))
                {
                    char[] buf = new char[4096];
                    StringBuilder sb = new StringBuilder();
                    int read;
                    while ((read = sr.Read(buf, 0, buf.Length)) > 0)
                    {
                        int allow = Math.Min(read, MaxResponseBodyChars - sb.Length);
                        if (allow > 0) sb.Append(buf, 0, allow);
                        if (sb.Length >= MaxResponseBodyChars) break;
                    }
                    return sb.ToString();
                }
            }
        }

        static int ParseRetryAfterSeconds(WebHeaderCollection headers, string body)
        {
            if (headers != null)
            {
                string hdr = headers["Retry-After"];
                double sec;
                if (!string.IsNullOrEmpty(hdr) &&
                    double.TryParse(hdr.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out sec) &&
                    sec > 0.0)
                {
                    return (int)Math.Ceiling(sec);
                }
            }

            if (!string.IsNullOrEmpty(body))
            {
                try
                {
                    JavaScriptSerializer ser = new JavaScriptSerializer();
                    Dictionary<string, object> d = ser.DeserializeObject(body) as Dictionary<string, object>;
                    object raw;
                    if (d != null && d.TryGetValue("retry_after", out raw) && raw != null)
                    {
                        double sec = Convert.ToDouble(raw, CultureInfo.InvariantCulture);
                        if (sec > 0.0) return (int)Math.Ceiling(sec);
                    }
                }
                catch { }
            }
            return 0;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;

            Thread toJoin;
            lock (syncLock)
            {
                queue.Clear();
                toJoin = workerThread;
                try { stopEvent.Set(); } catch { }
                try { wakeEvent.Set(); } catch { }
            }

            HttpWebRequest[] inflight;
            lock (requestLock)
            {
                inflight = activeRequests.ToArray();
            }
            for (int i = 0; i < inflight.Length; i++)
            {
                try { inflight[i].Abort(); } catch { }
            }

            bool exited = true;
            if (toJoin != null && toJoin.IsAlive && toJoin != Thread.CurrentThread)
            {
                try { exited = toJoin.Join(1500); } catch { exited = false; }
            }

            if (exited)
            {
                try { wakeEvent.Close(); } catch { }
                try { stopEvent.Close(); } catch { }
                try { idleEvent.Close(); } catch { }
            }
        }
    }

    internal sealed class WebhookSettingsDialog : Form
    {
        readonly WebhookNotifier parentNotifier;
        readonly Font headerFont;
        readonly Font subFont;
        readonly Font boldFont;
        readonly Font smallBtnFont;
        readonly ToolTip tip;

        CheckBox chkEnabled;
        DarkTextBox txtDiscordUrl;
        DarkButton btnToggleDiscord;
        DarkTextBox txtTelegramToken;
        DarkButton btnToggleTgToken;
        DarkTextBox txtTelegramChatId;

        CheckBox chkNotifyDisconnect;
        CheckBox chkNotifyFreeze;
        CheckBox chkNotifyRejoin;
        CheckBox chkNotifyCookieExpired;
        CheckBox chkHourlySummary;

        Label lblStatus;
        DarkButton btnTest;
        DarkButton btnCancel;
        DarkButton btnSave;

        readonly object testLock = new object();
        WebhookNotifier activeTestNotifier;
        volatile bool dialogClosing;
        volatile bool testBusy;

        public WebhookConfig ResultConfig { get; private set; }

        public WebhookSettingsDialog(WebhookConfig currentConfig)
            : this(currentConfig, null)
        {
        }

        public WebhookSettingsDialog(WebhookConfig currentConfig, WebhookNotifier notifier)
        {
            parentNotifier = notifier;
            WebhookConfig initial = currentConfig != null ? currentConfig.Clone() : new WebhookConfig();

            headerFont = new Font("Leelawadee UI", 11f, FontStyle.Bold);
            subFont = new Font("Leelawadee UI", 8.3f);
            boldFont = new Font("Leelawadee UI", 9.3f, FontStyle.Bold);
            smallBtnFont = new Font("Leelawadee UI", 8.4f);

            tip = new ToolTip();
            tip.AutoPopDelay = 12000;
            tip.InitialDelay = 300;
            tip.ReshowDelay = 150;
            tip.ShowAlways = true;

            Text = "ตั้งค่าการแจ้งเตือน Discord / Telegram";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(520, 516);
            BackColor = DarkTheme.Bg;
            ForeColor = DarkTheme.Text;
            Font = new Font("Leelawadee UI", 9.2f);
            DoubleBuffered = true;

            BuildLayout(initial);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            DarkTheme.ApplyDarkTitleBar(this);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            dialogClosing = true;
            WebhookNotifier testRef;
            lock (testLock)
            {
                testRef = activeTestNotifier;
                activeTestNotifier = null;
            }
            if (testRef != null)
            {
                try { testRef.Dispose(); } catch { }
            }
            base.OnFormClosing(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (tip != null) tip.Dispose();
                if (headerFont != null) headerFont.Dispose();
                if (subFont != null) subFont.Dispose();
                if (boldFont != null) boldFont.Dispose();
                if (smallBtnFont != null) smallBtnFont.Dispose();
            }
            base.Dispose(disposing);
        }

        void BuildLayout(WebhookConfig initial)
        {
            Label lblHeader = new Label();
            lblHeader.Text = "แจ้งเตือนผ่าน Discord & Telegram Webhook";
            lblHeader.Location = new Point(16, 12);
            lblHeader.Size = new Size(488, 24);
            lblHeader.Font = headerFont;
            lblHeader.ForeColor = DarkTheme.Text;
            Controls.Add(lblHeader);

            Label lblSub = new Label();
            lblSub.Text = "เข้ารหัส URL และ Token ด้วย Windows DPAPI (webhooks.dat) \u2014 ไม่บันทึกใน settings.json";
            lblSub.Location = new Point(16, 36);
            lblSub.Size = new Size(488, 18);
            lblSub.Font = subFont;
            lblSub.ForeColor = DarkTheme.Muted;
            Controls.Add(lblSub);

            // Card 1: Channels (y = 60..246)
            DarkCard cardChannels = new DarkCard();
            cardChannels.Location = new Point(14, 60);
            cardChannels.Size = new Size(492, 186);
            Controls.Add(cardChannels);

            chkEnabled = new CheckBox();
            chkEnabled.Text = "เปิดใช้งานการแจ้งเตือน Webhook (Master Enable)";
            chkEnabled.Location = new Point(14, 12);
            chkEnabled.Size = new Size(464, 24);
            chkEnabled.Font = boldFont;
            chkEnabled.BackColor = DarkTheme.CardBg;
            chkEnabled.ForeColor = DarkTheme.Text;
            chkEnabled.Checked = initial.Enabled;
            cardChannels.Controls.Add(chkEnabled);

            Label lblDiscord = new Label();
            lblDiscord.Text = "Discord Webhook:";
            lblDiscord.Location = new Point(14, 48);
            lblDiscord.Size = new Size(116, 22);
            lblDiscord.BackColor = DarkTheme.CardBg;
            lblDiscord.ForeColor = DarkTheme.Muted;
            cardChannels.Controls.Add(lblDiscord);

            txtDiscordUrl = new DarkTextBox();
            txtDiscordUrl.Location = new Point(134, 44);
            txtDiscordUrl.Size = new Size(288, 28);
            txtDiscordUrl.UseSystemPasswordChar = true;
            txtDiscordUrl.Text = initial.DiscordWebhookUrl ?? "";
            tip.SetToolTip(txtDiscordUrl, "วางลิงก์จาก Discord > การตั้งค่าเซิร์ฟเวอร์ > การเชื่อมต่อ > Webhooks (ต้องเป็น HTTPS)");
            cardChannels.Controls.Add(txtDiscordUrl);

            btnToggleDiscord = new DarkButton();
            btnToggleDiscord.Kind = DarkButtonKind.Ghost;
            btnToggleDiscord.Text = "ดู";
            btnToggleDiscord.Font = smallBtnFont;
            btnToggleDiscord.Location = new Point(428, 44);
            btnToggleDiscord.Size = new Size(50, 28);
            btnToggleDiscord.Click += delegate
            {
                txtDiscordUrl.UseSystemPasswordChar = !txtDiscordUrl.UseSystemPasswordChar;
                btnToggleDiscord.Text = txtDiscordUrl.UseSystemPasswordChar ? "ดู" : "ซ่อน";
            };
            cardChannels.Controls.Add(btnToggleDiscord);

            Label lblTgToken = new Label();
            lblTgToken.Text = "Telegram Token:";
            lblTgToken.Location = new Point(14, 86);
            lblTgToken.Size = new Size(116, 22);
            lblTgToken.BackColor = DarkTheme.CardBg;
            lblTgToken.ForeColor = DarkTheme.Muted;
            cardChannels.Controls.Add(lblTgToken);

            txtTelegramToken = new DarkTextBox();
            txtTelegramToken.Location = new Point(134, 82);
            txtTelegramToken.Size = new Size(288, 28);
            txtTelegramToken.UseSystemPasswordChar = true;
            txtTelegramToken.Text = initial.TelegramBotToken ?? "";
            tip.SetToolTip(txtTelegramToken, "Bot Token จาก @BotFather ใน Telegram (เช่น 123456789:AAH...)");
            cardChannels.Controls.Add(txtTelegramToken);

            btnToggleTgToken = new DarkButton();
            btnToggleTgToken.Kind = DarkButtonKind.Ghost;
            btnToggleTgToken.Text = "ดู";
            btnToggleTgToken.Font = smallBtnFont;
            btnToggleTgToken.Location = new Point(428, 82);
            btnToggleTgToken.Size = new Size(50, 28);
            btnToggleTgToken.Click += delegate
            {
                txtTelegramToken.UseSystemPasswordChar = !txtTelegramToken.UseSystemPasswordChar;
                btnToggleTgToken.Text = txtTelegramToken.UseSystemPasswordChar ? "ดู" : "ซ่อน";
            };
            cardChannels.Controls.Add(btnToggleTgToken);

            Label lblTgChat = new Label();
            lblTgChat.Text = "Telegram Chat ID:";
            lblTgChat.Location = new Point(14, 124);
            lblTgChat.Size = new Size(116, 22);
            lblTgChat.BackColor = DarkTheme.CardBg;
            lblTgChat.ForeColor = DarkTheme.Muted;
            cardChannels.Controls.Add(lblTgChat);

            txtTelegramChatId = new DarkTextBox();
            txtTelegramChatId.Location = new Point(134, 120);
            txtTelegramChatId.Size = new Size(344, 28);
            txtTelegramChatId.Text = initial.TelegramChatId ?? "";
            tip.SetToolTip(txtTelegramChatId, "รหัสแชทตัวเลข (เช่น 123456789 หรือ -1001234567890) หรือ @channel");
            cardChannels.Controls.Add(txtTelegramChatId);

            Label lblChannelHint = new Label();
            lblChannelHint.Text = "รองรับ HTTPS discord.com/api/webhooks/... และ Telegram Bot API (api.telegram.org)";
            lblChannelHint.Location = new Point(14, 154);
            lblChannelHint.Size = new Size(464, 22);
            lblChannelHint.Font = subFont;
            lblChannelHint.BackColor = DarkTheme.CardBg;
            lblChannelHint.ForeColor = DarkTheme.Muted;
            cardChannels.Controls.Add(lblChannelHint);

            // Card 2: Events (y = 256..418)
            DarkCard cardEvents = new DarkCard();
            cardEvents.Location = new Point(14, 256);
            cardEvents.Size = new Size(492, 162);
            Controls.Add(cardEvents);

            Label lblEventsTitle = new Label();
            lblEventsTitle.Text = "เหตุการณ์ที่ต้องการส่งแจ้งเตือน";
            lblEventsTitle.Location = new Point(14, 10);
            lblEventsTitle.Size = new Size(464, 22);
            lblEventsTitle.Font = boldFont;
            lblEventsTitle.BackColor = DarkTheme.CardBg;
            lblEventsTitle.ForeColor = DarkTheme.Text;
            cardEvents.Controls.Add(lblEventsTitle);

            chkNotifyDisconnect = AddEventCheck(cardEvents, "แจ้งเตือนเมื่อบัญชีหลุด / เกมปิด (Disconnect)", 36, initial.NotifyDisconnect);
            chkNotifyFreeze = AddEventCheck(cardEvents, "แจ้งเตือนเมื่อหน้าต่างค้าง (Freeze / Not Responding)", 60, initial.NotifyFreeze);
            chkNotifyRejoin = AddEventCheck(cardEvents, "แจ้งเตือนเมื่อ Auto-Rejoin ทำงาน", 84, initial.NotifyRejoin);
            chkNotifyCookieExpired = AddEventCheck(cardEvents, "แจ้งเตือนเมื่อ Cookie หมดอายุ", 108, initial.NotifyCookieExpired);
            chkHourlySummary = AddEventCheck(cardEvents, "ส่งรายงานสรุปสถานะทุกชั่วโมง (Hourly Summary)", 132, initial.HourlySummary);

            // Status strip (y = 426..464)
            lblStatus = new Label();
            lblStatus.Location = new Point(16, 426);
            lblStatus.Size = new Size(488, 38);
            lblStatus.Font = subFont;
            lblStatus.ForeColor = DarkTheme.Muted;
            string initialStatus = parentNotifier != null ? parentNotifier.LastStatus : "";
            lblStatus.Text = string.IsNullOrEmpty(initialStatus)
                ? "กด \"ทดสอบส่งแจ้งเตือน\" เพื่อตรวจสอบการเชื่อมต่อก่อนบันทึก"
                : ("สถานะล่าสุด: " + initialStatus);
            Controls.Add(lblStatus);

            // Bottom action buttons (y = 472..504)
            btnTest = new DarkButton();
            btnTest.Kind = DarkButtonKind.Secondary;
            btnTest.Text = "ทดสอบส่งแจ้งเตือน";
            btnTest.Font = boldFont;
            btnTest.Location = new Point(14, 472);
            btnTest.Size = new Size(164, 32);
            btnTest.Click += delegate { OnTestClick(); };
            Controls.Add(btnTest);

            btnCancel = new DarkButton();
            btnCancel.Kind = DarkButtonKind.Secondary;
            btnCancel.Text = "ยกเลิก";
            btnCancel.Location = new Point(318, 472);
            btnCancel.Size = new Size(88, 32);
            btnCancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            Controls.Add(btnCancel);

            btnSave = new DarkButton();
            btnSave.Kind = DarkButtonKind.Primary;
            btnSave.Text = "บันทึก";
            btnSave.Font = boldFont;
            btnSave.Location = new Point(412, 472);
            btnSave.Size = new Size(94, 32);
            btnSave.Click += delegate { OnSaveClick(); };
            Controls.Add(btnSave);

            AcceptButton = btnSave;
            CancelButton = btnCancel;
        }

        CheckBox AddEventCheck(Control parent, string text, int y, bool checkedVal)
        {
            CheckBox cb = new CheckBox();
            cb.Text = text;
            cb.Location = new Point(16, y);
            cb.Size = new Size(460, 22);
            cb.BackColor = DarkTheme.CardBg;
            cb.ForeColor = DarkTheme.Text;
            cb.Checked = checkedVal;
            parent.Controls.Add(cb);
            return cb;
        }

        WebhookConfig BuildConfigFromInputs()
        {
            WebhookConfig cfg = new WebhookConfig();
            cfg.Enabled = chkEnabled.Checked;
            cfg.DiscordWebhookUrl = (txtDiscordUrl.Text ?? "").Trim();
            cfg.TelegramBotToken = (txtTelegramToken.Text ?? "").Trim();
            cfg.TelegramChatId = (txtTelegramChatId.Text ?? "").Trim();
            cfg.NotifyDisconnect = chkNotifyDisconnect.Checked;
            cfg.NotifyFreeze = chkNotifyFreeze.Checked;
            cfg.NotifyRejoin = chkNotifyRejoin.Checked;
            cfg.NotifyCookieExpired = chkNotifyCookieExpired.Checked;
            cfg.HourlySummary = chkHourlySummary.Checked;
            cfg.Sanitize();
            return cfg;
        }

        void OnTestClick()
        {
            if (testBusy || dialogClosing) return;

            WebhookConfig testCfg = BuildConfigFromInputs();
            testBusy = true;
            btnTest.Enabled = false;
            btnSave.Enabled = false;
            lblStatus.ForeColor = DarkTheme.Accent;
            lblStatus.Text = "กำลังส่งข้อความทดสอบไปยัง Discord / Telegram...";

            ThreadPool.QueueUserWorkItem(delegate
            {
                bool ok = false;
                string msg = "";
                WebhookNotifier local = new WebhookNotifier(testCfg);
                lock (testLock)
                {
                    if (dialogClosing)
                    {
                        try { local.Dispose(); } catch { }
                        return;
                    }
                    activeTestNotifier = local;
                }
                try
                {
                    ok = local.SendTest(testCfg, out msg);
                    if (parentNotifier != null && !dialogClosing)
                        parentNotifier.RecordExternalStatus(ok, msg);
                }
                catch (Exception ex)
                {
                    ok = false;
                    msg = "ทดสอบล้มเหลว: " + WebhookValidator.RedactSecrets(ex.Message);
                }
                finally
                {
                    lock (testLock)
                    {
                        if (activeTestNotifier == local) activeTestNotifier = null;
                    }
                    try { local.Dispose(); } catch { }
                }

                if (dialogClosing || IsDisposed || !IsHandleCreated) return;
                try
                {
                    BeginInvoke(new MethodInvoker(delegate
                    {
                        if (dialogClosing || IsDisposed) return;
                        testBusy = false;
                        btnTest.Enabled = true;
                        btnSave.Enabled = true;
                        lblStatus.ForeColor = ok ? DarkTheme.Success : DarkTheme.Danger;
                        lblStatus.Text = (ok ? "ทดสอบสำเร็จ \u2014 " : "ทดสอบไม่สำเร็จ \u2014 ") + msg;
                    }));
                }
                catch { }
            });
        }

        void OnSaveClick()
        {
            if (testBusy) return;

            WebhookConfig cfg = BuildConfigFromInputs();
            if (!string.IsNullOrEmpty(cfg.DiscordWebhookUrl))
            {
                string normUrl;
                string err;
                if (!WebhookValidator.TryValidateDiscordWebhookUrl(cfg.DiscordWebhookUrl, out normUrl, out err))
                {
                    MessageBox.Show(this, err, "RobloxMulti", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                cfg.DiscordWebhookUrl = normUrl;
            }

            if (!string.IsNullOrEmpty(cfg.TelegramBotToken) || !string.IsNullOrEmpty(cfg.TelegramChatId))
            {
                string cleanToken;
                string cleanChatId;
                string err;
                if (!WebhookValidator.TryValidateTelegramConfig(cfg.TelegramBotToken, cfg.TelegramChatId, out cleanToken, out cleanChatId, out err))
                {
                    MessageBox.Show(this, err, "RobloxMulti", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                cfg.TelegramBotToken = cleanToken;
                cfg.TelegramChatId = cleanChatId;
            }

            if (cfg.Enabled && !cfg.IsConfigured())
            {
                MessageBox.Show(
                    this,
                    "คุณเปิดใช้งานการแจ้งเตือนไว้ กรุณากรอก Discord Webhook URL หรือ Telegram Bot Token + Chat ID อย่างน้อย 1 ช่องทาง",
                    "RobloxMulti",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                return;
            }

            ResultConfig = cfg;
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
