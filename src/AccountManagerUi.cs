// AccountManagerUi.cs - ระบบกลุ่ม/แท็กบัญชี (Tags), ค้นหา/กรอง, เลือกตามกลุ่ม, นำเข้าหลายบัญชี (Bulk Import) และเมนูคลิกขวาบัญชี
// C# 5 compatible (.NET Framework 4.x csc.exe). Zero NuGet, zero CS1690 public primitive fields.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace RobloxMulti
{
    internal static class AccountFilterHelper
    {
        public const string AllTagsOption = "ทุกกลุ่ม (ทั้งหมด)";
        public const string UntaggedOption = "(ไม่มีกลุ่ม)";

        public const int SortByTagThenName = 0;
        public const int SortByDisplayName = 1;
        public const int SortCookieReadyFirst = 2;

        public static List<string> GetDistinctTags(IList<RobloxAccount> accounts)
        {
            List<string> tags = new List<string>();
            if (accounts == null) return tags;

            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < accounts.Count; i++)
            {
                RobloxAccount a = accounts[i];
                if (a == null) continue;
                string tag = (a.Tag ?? "").Trim();
                if (tag.Length == 0) continue;
                if (string.Equals(tag, AllTagsOption, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(tag, UntaggedOption, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (seen.Add(tag))
                    tags.Add(tag);
            }

            tags.Sort(StringComparer.OrdinalIgnoreCase);
            return tags;
        }

        public static List<string> GetTagOptions(IList<RobloxAccount> accounts)
        {
            List<string> options = new List<string>();
            options.Add(AllTagsOption);
            if (accounts == null || accounts.Count == 0) return options;

            List<string> tags = new List<string>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool hasUntagged = false;

            for (int i = 0; i < accounts.Count; i++)
            {
                RobloxAccount a = accounts[i];
                if (a == null) continue;
                string tag = (a.Tag ?? "").Trim();
                if (tag.Length == 0)
                {
                    hasUntagged = true;
                    continue;
                }
                if (string.Equals(tag, AllTagsOption, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(tag, UntaggedOption, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (seen.Add(tag))
                    tags.Add(tag);
            }

            tags.Sort(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < tags.Count; i++)
                options.Add(tags[i]);

            if (hasUntagged)
                options.Add(UntaggedOption);

            return options;
        }

        public static bool MatchesTag(RobloxAccount account, string tagOption)
        {
            if (account == null) return false;
            string opt = (tagOption ?? "").Trim();
            if (opt.Length == 0 || string.Equals(opt, AllTagsOption, StringComparison.OrdinalIgnoreCase))
                return true;

            string accTag = (account.Tag ?? "").Trim();
            if (string.Equals(opt, UntaggedOption, StringComparison.OrdinalIgnoreCase))
                return accTag.Length == 0;

            return string.Equals(accTag, opt, StringComparison.OrdinalIgnoreCase);
        }

        public static bool MatchesSearch(RobloxAccount account, string searchText)
        {
            if (account == null) return false;
            string q = (searchText ?? "").Trim();
            if (q.Length == 0) return true;

            if (ContainsIgnoreCase(account.Username, q)) return true;
            if (ContainsIgnoreCase(account.DisplayName, q)) return true;
            if (ContainsIgnoreCase(account.Tag, q)) return true;
            if (ContainsIgnoreCase(account.Email, q)) return true;
            if (ContainsIgnoreCase(account.Notes, q)) return true;
            if (account.UserId > 0 &&
                ContainsIgnoreCase(account.UserId.ToString(CultureInfo.InvariantCulture), q))
                return true;

            return false;
        }

        public static List<RobloxAccount> Filter(IList<RobloxAccount> accounts, string searchText, string tagOption)
        {
            List<RobloxAccount> result = new List<RobloxAccount>();
            if (accounts == null || accounts.Count == 0) return result;

            for (int i = 0; i < accounts.Count; i++)
            {
                RobloxAccount a = accounts[i];
                if (a == null) continue;
                if (MatchesTag(a, tagOption) && MatchesSearch(a, searchText))
                    result.Add(a);
            }
            return result;
        }

        public static int SetCheckedByFilter(IList<RobloxAccount> accounts, string searchText, string tagOption, bool isChecked)
        {
            if (accounts == null || accounts.Count == 0) return 0;
            int matchedCount = 0;
            for (int i = 0; i < accounts.Count; i++)
            {
                RobloxAccount a = accounts[i];
                if (a == null) continue;
                if (MatchesTag(a, tagOption) && MatchesSearch(a, searchText))
                {
                    a.Checked = isChecked;
                    matchedCount++;
                }
            }
            return matchedCount;
        }

        public static void SortAccounts(List<RobloxAccount> accounts, int mode)
        {
            if (accounts == null || accounts.Count <= 1) return;

            accounts.Sort(delegate(RobloxAccount a, RobloxAccount b)
            {
                if (object.ReferenceEquals(a, b)) return 0;
                if (a == null) return 1;
                if (b == null) return -1;

                int cmp;
                if (mode == SortByDisplayName)
                {
                    cmp = CompareDisplayName(a, b);
                    if (cmp != 0) return cmp;
                    cmp = CompareTag(a, b);
                    if (cmp != 0) return cmp;
                    return a.UserId.CompareTo(b.UserId);
                }

                if (mode == SortCookieReadyFirst)
                {
                    bool aCookie = a.HasCookie();
                    bool bCookie = b.HasCookie();
                    if (aCookie != bCookie) return aCookie ? -1 : 1;
                    cmp = CompareTag(a, b);
                    if (cmp != 0) return cmp;
                    cmp = CompareDisplayName(a, b);
                    if (cmp != 0) return cmp;
                    return a.UserId.CompareTo(b.UserId);
                }

                // Mode 0 (default): by Tag (tagged first, A-Z) then DisplayName
                cmp = CompareTag(a, b);
                if (cmp != 0) return cmp;
                cmp = CompareDisplayName(a, b);
                if (cmp != 0) return cmp;
                return a.UserId.CompareTo(b.UserId);
            });
        }

        static bool ContainsIgnoreCase(string haystack, string needle)
        {
            return !string.IsNullOrEmpty(haystack) &&
                   haystack.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        static int CompareTag(RobloxAccount a, RobloxAccount b)
        {
            string tagA = (a.Tag ?? "").Trim();
            string tagB = (b.Tag ?? "").Trim();
            bool hasA = tagA.Length > 0;
            bool hasB = tagB.Length > 0;
            if (hasA != hasB) return hasA ? -1 : 1;
            return StringComparer.OrdinalIgnoreCase.Compare(tagA, tagB);
        }

        static int CompareDisplayName(RobloxAccount a, RobloxAccount b)
        {
            string nameA = GetSortName(a);
            string nameB = GetSortName(b);
            int cmp = StringComparer.OrdinalIgnoreCase.Compare(nameA, nameB);
            if (cmp != 0) return cmp;
            return StringComparer.OrdinalIgnoreCase.Compare((a.Username ?? "").Trim(), (b.Username ?? "").Trim());
        }

        static string GetSortName(RobloxAccount a)
        {
            string dn = (a.DisplayName ?? "").Trim();
            if (dn.Length > 0) return dn;
            string un = (a.Username ?? "").Trim();
            if (un.Length > 0) return un;
            return a.UserId > 0 ? a.UserId.ToString(CultureInfo.InvariantCulture) : "";
        }
    }

    internal sealed class BulkImportResult
    {
        public List<RobloxAccount> AddedAccounts { get; set; }
        public int ValidatedCount { get; set; }
        public int PasswordOnlyCount { get; set; }
        public int SkippedCount { get; set; }
        public List<string> Errors { get; set; }

        public BulkImportResult()
        {
            AddedAccounts = new List<RobloxAccount>();
            Errors = new List<string>();
        }

        public string FormatSummary()
        {
            List<string> parts = new List<string>();
            parts.Add("นำเข้าสำเร็จ " + AddedAccounts.Count + " บัญชี");
            if (ValidatedCount > 0)
                parts.Add("ตรวจ Cookie ผ่าน " + ValidatedCount);
            if (PasswordOnlyCount > 0)
                parts.Add("เฉพาะรหัสผ่าน " + PasswordOnlyCount);
            int unvalidatedCookies = AddedAccounts.Count - ValidatedCount - PasswordOnlyCount;
            if (unvalidatedCookies > 0)
                parts.Add("Cookie ยังไม่ตรวจ " + unvalidatedCookies);
            if (SkippedCount > 0)
                parts.Add("ข้าม/ผิดพลาด " + SkippedCount);
            return string.Join(" • ", parts.ToArray());
        }
    }

    internal sealed class BulkImportEntry
    {
        public int LineNumber { get; set; }
        public string Username { get; set; }
        public string Password { get; set; }
        public string Cookie { get; set; }
        public string Email { get; set; }
        public string Tag { get; set; }
        public string Notes { get; set; }

        public bool HasCookie
        {
            get { return !string.IsNullOrEmpty(Cookie); }
        }
    }

    internal delegate bool CookieValidatorCallback(string rawCookie, out RobloxAccount account, out string error);

    internal static class BulkImportParser
    {
        const string WarningMarker = "_|WARNING:";
        const string CookiePrefix = ".ROBLOSECURITY=";

        /// <summary>
        /// Parses a single bulk-import line.
        /// Returns true with entry == null for blank/comment lines;
        /// returns true with entry != null for valid entries;
        /// returns false with a Thai error message (never containing secrets) on parse failure.
        /// </summary>
        public static bool ParseLine(string rawLine, int lineNumber, out BulkImportEntry entry, out string error)
        {
            entry = null;
            error = null;

            if (rawLine == null) return true;
            string line = rawLine.TrimStart('\uFEFF');
            string trimmed = line.Trim();
            if (trimmed.Length == 0 || trimmed.StartsWith("#") || trimmed.StartsWith("//"))
                return true;

            int warnIdx = trimmed.IndexOf(WarningMarker, StringComparison.OrdinalIgnoreCase);
            if (warnIdx >= 0)
                return ParseCookieLine(trimmed, warnIdx, lineNumber, out entry, out error);

            if (trimmed.StartsWith(CookiePrefix, StringComparison.OrdinalIgnoreCase))
            {
                string cleanCookie = RobloxHttp.CleanCookieValue(trimmed);
                if (string.IsNullOrEmpty(cleanCookie))
                {
                    error = "บรรทัดที่ " + lineNumber + ": ค่า Cookie ว่างเปล่า";
                    return false;
                }
                entry = new BulkImportEntry();
                entry.LineNumber = lineNumber;
                entry.Cookie = cleanCookie;
                return true;
            }

            char delim = DetectDelimiter(trimmed);
            if (delim == '\0')
            {
                error = "บรรทัดที่ " + lineNumber + ": รูปแบบไม่ถูกต้อง (ใช้ user:pass, user:pass:cookie หรือ Cookie ที่ขึ้นต้นด้วย _|WARNING:)";
                return false;
            }

            string user, pass, email, tag, notes, fieldErr;
            if (!ParseCredentialFields(trimmed, delim, false, lineNumber, out user, out pass, out email, out tag, out notes, out fieldErr))
            {
                error = fieldErr;
                return false;
            }

            if (string.IsNullOrEmpty(pass))
            {
                error = "บรรทัดที่ " + lineNumber + " (" + user + "): ไม่พบรหัสผ่าน";
                return false;
            }

            entry = new BulkImportEntry();
            entry.LineNumber = lineNumber;
            entry.Username = user;
            entry.Password = pass;
            entry.Email = email;
            entry.Tag = tag;
            entry.Notes = notes;
            return true;
        }

        public static int CountNonEmptyLines(string rawText)
        {
            if (string.IsNullOrEmpty(rawText)) return 0;
            string[] lines = rawText.Split(new string[] { "\r\n", "\n", "\r" }, StringSplitOptions.None);
            int count = 0;
            for (int i = 0; i < lines.Length; i++)
            {
                string t = (lines[i] ?? "").TrimStart('\uFEFF').Trim();
                if (t.Length == 0 || t.StartsWith("#") || t.StartsWith("//")) continue;
                count++;
            }
            return count;
        }

        public static BulkImportResult ProcessText(
            string rawText,
            string commonTag,
            bool validateCookies,
            CookieValidatorCallback cookieValidator,
            Func<bool> isCancelled,
            Action<int, int, string> progressCallback)
        {
            BulkImportResult result = new BulkImportResult();
            if (string.IsNullOrEmpty(rawText)) return result;

            string defaultTag = (commonTag ?? "").Trim();
            string[] lines = rawText.Split(new string[] { "\r\n", "\n", "\r" }, StringSplitOptions.None);
            List<BulkImportEntry> entries = new List<BulkImportEntry>();

            for (int i = 0; i < lines.Length; i++)
            {
                BulkImportEntry entry;
                string parseErr;
                if (!ParseLine(lines[i], i + 1, out entry, out parseErr))
                {
                    result.SkippedCount++;
                    if (!string.IsNullOrEmpty(parseErr))
                        result.Errors.Add(parseErr);
                    continue;
                }
                if (entry != null)
                    entries.Add(entry);
            }

            CookieValidatorCallback validator = cookieValidator ?? new CookieValidatorCallback(RobloxHttp.ValidateCookie);
            int total = entries.Count;

            for (int i = 0; i < total; i++)
            {
                if (isCancelled != null && isCancelled())
                    break;

                BulkImportEntry e = entries[i];
                string effectiveTag = !string.IsNullOrEmpty(e.Tag) ? e.Tag : defaultTag;

                if (progressCallback != null)
                {
                    string progressLabel = !string.IsNullOrEmpty(e.Username)
                        ? e.Username
                        : ("Cookie บรรทัดที่ " + e.LineNumber);
                    progressCallback(i + 1, total, progressLabel);
                }

                if (e.HasCookie)
                {
                    if (validateCookies)
                    {
                        RobloxAccount validated;
                        string valErr;
                        bool ok = validator(e.Cookie, out validated, out valErr);
                        if (isCancelled != null && isCancelled())
                            break;

                        if (ok && validated != null)
                        {
                            if (!string.IsNullOrEmpty(e.Password)) validated.LoginPassword = e.Password;
                            if (!string.IsNullOrEmpty(e.Email)) validated.Email = e.Email;
                            if (!string.IsNullOrEmpty(e.Notes)) validated.Notes = e.Notes;
                            if (!string.IsNullOrEmpty(effectiveTag)) validated.Tag = effectiveTag;
                            validated.Checked = true;
                            if (validated.AddedUtcTicks <= 0) validated.AddedUtcTicks = DateTime.UtcNow.Ticks;

                            UpsertBatchAccount(result.AddedAccounts, validated);
                            result.ValidatedCount++;
                        }
                        else
                        {
                            result.SkippedCount++;
                            string who = !string.IsNullOrEmpty(e.Username) ? (" (" + e.Username + ")") : "";
                            result.Errors.Add("บรรทัดที่ " + e.LineNumber + who + ": " +
                                (string.IsNullOrEmpty(valErr) ? "Cookie ไม่ถูกต้องหรือหมดอายุ" : valErr));
                        }
                    }
                    else
                    {
                        if (string.IsNullOrEmpty(e.Username))
                        {
                            result.SkippedCount++;
                            result.Errors.Add("บรรทัดที่ " + e.LineNumber + ": Cookie อย่างเดียวต้องเปิด \"ตรวจสอบ Cookie\" เพื่อดึงชื่อบัญชีจาก Roblox");
                        }
                        else
                        {
                            RobloxAccount acc = new RobloxAccount();
                            acc.UserId = 0;
                            acc.Username = e.Username;
                            acc.DisplayName = e.Username;
                            acc.Cookie = e.Cookie;
                            acc.Checked = true;
                            acc.AddedUtcTicks = DateTime.UtcNow.Ticks;
                            acc.LastValidatedUtcTicks = 0;
                            acc.LoginPassword = e.Password ?? "";
                            acc.Email = e.Email ?? "";
                            acc.TwoFactorBackup = "";
                            acc.Notes = e.Notes ?? "";
                            acc.Tag = effectiveTag ?? "";

                            UpsertBatchAccount(result.AddedAccounts, acc);
                        }
                    }
                }
                else
                {
                    RobloxAccount acc = new RobloxAccount();
                    acc.UserId = 0;
                    acc.Username = e.Username ?? "";
                    acc.DisplayName = e.Username ?? "";
                    acc.Cookie = "";
                    acc.Checked = false;
                    acc.AddedUtcTicks = DateTime.UtcNow.Ticks;
                    acc.LastValidatedUtcTicks = 0;
                    acc.LoginPassword = e.Password ?? "";
                    acc.Email = e.Email ?? "";
                    acc.TwoFactorBackup = "";
                    acc.Notes = e.Notes ?? "";
                    acc.Tag = effectiveTag ?? "";

                    UpsertBatchAccount(result.AddedAccounts, acc);
                    result.PasswordOnlyCount++;
                }
            }

            return result;
        }

        static void UpsertBatchAccount(List<RobloxAccount> list, RobloxAccount incoming)
        {
            bool wantChecked = incoming.Checked;
            AccountStore.UpsertAccount(list, incoming);
            if (wantChecked && incoming.HasCookie())
                incoming.Checked = true;
        }

        static bool ParseCookieLine(string trimmed, int warnIdx, int lineNumber, out BulkImportEntry entry, out string error)
        {
            entry = null;
            error = null;

            string cookiePart = RobloxHttp.CleanCookieValue(trimmed.Substring(warnIdx));
            if (string.IsNullOrEmpty(cookiePart))
            {
                error = "บรรทัดที่ " + lineNumber + ": ค่า Cookie ไม่ถูกต้อง";
                return false;
            }

            string prefix = trimmed.Substring(0, warnIdx).TrimEnd();
            if (prefix.EndsWith(CookiePrefix, StringComparison.OrdinalIgnoreCase))
                prefix = prefix.Substring(0, prefix.Length - CookiePrefix.Length).TrimEnd();

            if (prefix.Length == 0)
            {
                entry = new BulkImportEntry();
                entry.LineNumber = lineNumber;
                entry.Cookie = cookiePart;
                return true;
            }

            char delimHint = '\0';
            char lastChar = prefix[prefix.Length - 1];
            if (lastChar == ':' || lastChar == '|' || lastChar == '\t' || lastChar == ';' || lastChar == ',')
            {
                delimHint = lastChar;
                prefix = prefix.Substring(0, prefix.Length - 1);
            }

            if (prefix.Trim().Length == 0)
            {
                entry = new BulkImportEntry();
                entry.LineNumber = lineNumber;
                entry.Cookie = cookiePart;
                return true;
            }

            char delim = '\0';
            if (delimHint != '\0' && prefix.IndexOf(delimHint) >= 0)
                delim = delimHint;
            else
                delim = DetectDelimiter(prefix);

            string user = "";
            string pass = "";
            string email = "";
            string tag = "";
            string notes = "";

            if (delim == '\0')
            {
                user = prefix.Trim();
            }
            else
            {
                string fieldErr;
                if (!ParseCredentialFields(prefix, delim, true, lineNumber, out user, out pass, out email, out tag, out notes, out fieldErr))
                {
                    error = fieldErr;
                    return false;
                }
            }

            entry = new BulkImportEntry();
            entry.LineNumber = lineNumber;
            entry.Username = user;
            entry.Password = pass;
            entry.Cookie = cookiePart;
            entry.Email = email;
            entry.Tag = tag;
            entry.Notes = notes;
            return true;
        }

        static char DetectDelimiter(string text)
        {
            if (string.IsNullOrEmpty(text)) return '\0';
            if (text.IndexOf('\t') >= 0) return '\t';
            int colon = text.IndexOf(':');
            int pipe = text.IndexOf('|');
            if (colon >= 0 && pipe >= 0) return colon < pipe ? ':' : '|';
            if (colon >= 0) return ':';
            if (pipe >= 0) return '|';
            return '\0';
        }

        static bool ParseCredentialFields(
            string text,
            char delim,
            bool allowUsernameOnly,
            int lineNumber,
            out string user,
            out string pass,
            out string email,
            out string tag,
            out string notes,
            out string error)
        {
            user = "";
            pass = "";
            email = "";
            tag = "";
            notes = "";
            error = null;

            string[] parts = text.Split(delim);
            if (parts.Length < 2)
            {
                if (allowUsernameOnly)
                {
                    user = text.Trim();
                    if (user.Length > 0) return true;
                }
                error = "บรรทัดที่ " + lineNumber + ": รูปแบบข้อมูลบัญชีไม่ครบ (ต้องมี username และ password)";
                return false;
            }

            user = parts[0].Trim();
            if (user.Length == 0)
            {
                error = "บรรทัดที่ " + lineNumber + ": ไม่พบ Username";
                return false;
            }

            int len = parts.Length;
            if (len == 2)
            {
                pass = parts[1];
                return true;
            }

            if (len == 3)
            {
                string p2 = parts[2].Trim();
                if (LooksLikeEmail(p2))
                {
                    pass = parts[1];
                    email = p2;
                }
                else
                {
                    // Password contains the delimiter (e.g. user:pa:ss or user:pass:)
                    pass = JoinRange(parts, 1, 2, delim);
                }
                return true;
            }

            if (len == 4)
            {
                string p2 = parts[2].Trim();
                string p3 = parts[3].Trim();
                if (LooksLikeEmail(p2))
                {
                    pass = parts[1];
                    email = p2;
                    tag = p3;
                }
                else if (p2.Length == 0 && p3.Length > 0)
                {
                    // Explicit empty email + tag: user:pass::Tag
                    pass = parts[1];
                    email = "";
                    tag = p3;
                }
                else if (LooksLikeEmail(p3))
                {
                    // Password contains 1 delimiter + email: user:pa:ss:a@b.com
                    pass = JoinRange(parts, 1, 2, delim);
                    email = p3;
                }
                else
                {
                    pass = JoinRange(parts, 1, 3, delim);
                }
                return true;
            }

            // 5+ parts: look for email in trailing positions (supports password with delimiters AND optional tag/notes)
            string last = parts[len - 1].Trim();
            string prev1 = parts[len - 2].Trim();
            string prev2 = parts[len - 3].Trim();

            if (LooksLikeEmail(last))
            {
                pass = JoinRange(parts, 1, len - 2, delim);
                email = last;
            }
            else if (LooksLikeEmail(prev1))
            {
                pass = JoinRange(parts, 1, len - 3, delim);
                email = prev1;
                tag = last;
            }
            else if (LooksLikeEmail(prev2))
            {
                pass = JoinRange(parts, 1, len - 4, delim);
                email = prev2;
                tag = prev1;
                notes = last;
            }
            else if (len == 5 && parts[2].Trim().Length == 0 && (parts[3].Trim().Length > 0 || parts[4].Trim().Length > 0))
            {
                pass = parts[1];
                email = "";
                tag = parts[3].Trim();
                notes = parts[4].Trim();
            }
            else
            {
                pass = JoinRange(parts, 1, len - 1, delim);
            }
            return true;
        }

        static string JoinRange(string[] parts, int startIndex, int endIndex, char delim)
        {
            StringBuilder sb = new StringBuilder();
            for (int i = startIndex; i <= endIndex; i++)
            {
                if (i > startIndex) sb.Append(delim);
                sb.Append(parts[i]);
            }
            return sb.ToString();
        }

        static bool LooksLikeEmail(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            if (s.IndexOf(' ') >= 0 || s.IndexOf('\t') >= 0) return false;
            int at = s.IndexOf('@');
            if (at <= 0 || at >= s.Length - 3) return false;
            if (s.IndexOf('@', at + 1) >= 0) return false;
            int dot = s.IndexOf('.', at + 2);
            return dot > at + 1 && dot < s.Length - 1;
        }
    }

    internal sealed class BulkImportDialog : Form
    {
        readonly List<Font> ownedFonts = new List<Font>();
        TextBox txtLines;
        Label lblLineCount;
        DarkTextBox txtCommonTag;
        CheckBox chkValidate;
        Label lblProgress;
        DarkButton btnImport;
        DarkButton btnCancel;

        volatile bool running;
        volatile bool cancelRequested;

        public BulkImportResult Result { get; private set; }

        public BulkImportDialog()
            : this("")
        {
        }

        public BulkImportDialog(string initialTag)
        {
            Text = "นำเข้าหลายบัญชี (Bulk Import)";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(560, 488);
            BackColor = DarkTheme.Bg;
            ForeColor = DarkTheme.Text;
            Font = TrackFont(new Font("Leelawadee UI", 9.2f));

            // Top Hint Card (14, 12) -> (546, 104)
            DarkCard cardHint = new DarkCard();
            cardHint.Location = new Point(14, 12);
            cardHint.Size = new Size(532, 92);
            Controls.Add(cardHint);

            Label lblTitle = new Label();
            lblTitle.Text = "นำเข้าหลายบัญชีพร้อมกัน (วาง 1 บัญชีต่อ 1 บรรทัด)";
            lblTitle.Location = new Point(14, 8);
            lblTitle.Size = new Size(504, 20);
            lblTitle.Font = TrackFont(new Font("Leelawadee UI", 9.6f, FontStyle.Bold));
            lblTitle.ForeColor = DarkTheme.Text;
            cardHint.Controls.Add(lblTitle);

            Label lblFormats = new Label();
            lblFormats.Location = new Point(14, 30);
            lblFormats.Size = new Size(504, 56);
            lblFormats.Font = TrackFont(new Font("Leelawadee UI", 8.3f));
            lblFormats.ForeColor = DarkTheme.Muted;
            lblFormats.Text =
                "• Cookie: _|WARNING:-DO-NOT-SHARE-THIS|--...\n" +
                "• รหัสผ่าน/รวม: username:password  หรือ  username:password:cookie (ใช้ | คั่นได้)\n" +
                "• เพิ่มเติม: username:password:email[:tag]  (ข้ามบรรทัดว่างและ # / //)";
            cardHint.Controls.Add(lblFormats);

            // Main Input Card (14, 114) -> (546, 408)
            DarkCard cardInput = new DarkCard();
            cardInput.Location = new Point(14, 114);
            cardInput.Size = new Size(532, 294);
            Controls.Add(cardInput);

            Label lblLines = new Label();
            lblLines.Text = "รายการบัญชี / Cookie:";
            lblLines.Location = new Point(14, 10);
            lblLines.Size = new Size(320, 20);
            lblLines.ForeColor = DarkTheme.Muted;
            cardInput.Controls.Add(lblLines);

            lblLineCount = new Label();
            lblLineCount.Text = "0 รายการ";
            lblLineCount.Location = new Point(340, 10);
            lblLineCount.Size = new Size(178, 20);
            lblLineCount.Font = TrackFont(new Font("Leelawadee UI", 8.4f));
            lblLineCount.ForeColor = DarkTheme.Muted;
            lblLineCount.TextAlign = ContentAlignment.TopRight;
            cardInput.Controls.Add(lblLineCount);

            DarkCard pnlLinesWrap = new DarkCard();
            pnlLinesWrap.Location = new Point(14, 34);
            pnlLinesWrap.Size = new Size(504, 174);
            pnlLinesWrap.CornerRadius = 6;
            pnlLinesWrap.FillColor = DarkTheme.InputBg;
            pnlLinesWrap.BorderColor = DarkTheme.CardBorder;
            pnlLinesWrap.Padding = new Padding(8, 6, 8, 6);
            cardInput.Controls.Add(pnlLinesWrap);

            txtLines = new TextBox();
            txtLines.Multiline = true;
            txtLines.ScrollBars = ScrollBars.Both;
            txtLines.WordWrap = false;
            txtLines.AcceptsReturn = true;
            txtLines.MaxLength = 0;
            txtLines.BorderStyle = BorderStyle.None;
            txtLines.BackColor = DarkTheme.InputBg;
            txtLines.ForeColor = DarkTheme.Text;
            txtLines.Font = TrackFont(new Font("Consolas", 9f));
            txtLines.Dock = DockStyle.Fill;
            txtLines.GotFocus += delegate { pnlLinesWrap.BorderColor = DarkTheme.Accent; };
            txtLines.LostFocus += delegate { pnlLinesWrap.BorderColor = DarkTheme.CardBorder; };
            txtLines.TextChanged += delegate { UpdateLineCount(); };
            txtLines.KeyDown += delegate(object s, KeyEventArgs ke)
            {
                if (ke.Control && ke.KeyCode == Keys.A)
                {
                    txtLines.SelectAll();
                    ke.SuppressKeyPress = true;
                }
            };
            pnlLinesWrap.Controls.Add(txtLines);

            Label lblTag = new Label();
            lblTag.Text = "กลุ่ม / แท็กเริ่มต้น:";
            lblTag.Location = new Point(14, 224);
            lblTag.Size = new Size(118, 22);
            lblTag.ForeColor = DarkTheme.Muted;
            cardInput.Controls.Add(lblTag);

            txtCommonTag = new DarkTextBox();
            txtCommonTag.Location = new Point(136, 220);
            txtCommonTag.Size = new Size(224, 28);
            txtCommonTag.Text = NormalizeInitialTag(initialTag);
            cardInput.Controls.Add(txtCommonTag);

            Label lblTagHint = new Label();
            lblTagHint.Text = "เช่น Farm, Main (ไม่บังคับ)";
            lblTagHint.Location = new Point(368, 224);
            lblTagHint.Size = new Size(150, 22);
            lblTagHint.Font = TrackFont(new Font("Leelawadee UI", 8.2f));
            lblTagHint.ForeColor = DarkTheme.Muted;
            cardInput.Controls.Add(lblTagHint);

            chkValidate = new CheckBox();
            chkValidate.Text = "ตรวจสอบ Cookie กับ Roblox ทันที (Validate)";
            chkValidate.Location = new Point(14, 258);
            chkValidate.Size = new Size(504, 24);
            chkValidate.BackColor = DarkTheme.CardBg;
            chkValidate.ForeColor = DarkTheme.Text;
            chkValidate.Checked = true;
            cardInput.Controls.Add(chkValidate);

            // Bottom Progress & Buttons (y = 414..476)
            lblProgress = new Label();
            lblProgress.Location = new Point(14, 414);
            lblProgress.Size = new Size(532, 22);
            lblProgress.Font = TrackFont(new Font("Leelawadee UI", 8.6f));
            lblProgress.ForeColor = DarkTheme.Muted;
            lblProgress.Text = "พร้อมนำเข้าบัญชี";
            Controls.Add(lblProgress);

            Label lblSecurityNote = new Label();
            lblSecurityNote.Location = new Point(14, 448);
            lblSecurityNote.Size = new Size(300, 24);
            lblSecurityNote.Font = TrackFont(new Font("Leelawadee UI", 8.2f));
            lblSecurityNote.ForeColor = DarkTheme.Muted;
            lblSecurityNote.Text = "เข้ารหัส DPAPI • ไม่บันทึก Cookie แบบข้อความปกติ";
            Controls.Add(lblSecurityNote);

            btnImport = new DarkButton();
            btnImport.Kind = DarkButtonKind.Primary;
            btnImport.Text = "นำเข้าบัญชี";
            btnImport.Location = new Point(318, 444);
            btnImport.Size = new Size(130, 32);
            btnImport.Font = TrackFont(new Font("Leelawadee UI", 9.2f, FontStyle.Bold));
            btnImport.Click += delegate { OnStartImportClick(); };
            Controls.Add(btnImport);

            btnCancel = new DarkButton();
            btnCancel.Kind = DarkButtonKind.Secondary;
            btnCancel.Text = "ยกเลิก";
            btnCancel.Location = new Point(456, 444);
            btnCancel.Size = new Size(90, 32);
            btnCancel.Click += delegate { OnCancelClick(); };
            Controls.Add(btnCancel);

            CancelButton = btnCancel;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            DarkTheme.ApplyDarkTitleBar(this);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            cancelRequested = true;
            base.OnFormClosing(e);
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

        Font TrackFont(Font f)
        {
            if (f != null) ownedFonts.Add(f);
            return f;
        }

        static string NormalizeInitialTag(string tag)
        {
            string t = (tag ?? "").Trim();
            if (string.Equals(t, AccountFilterHelper.AllTagsOption, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(t, AccountFilterHelper.UntaggedOption, StringComparison.OrdinalIgnoreCase))
                return "";
            return t;
        }

        void UpdateLineCount()
        {
            int count = BulkImportParser.CountNonEmptyLines(txtLines.Text);
            lblLineCount.Text = count + " รายการ";
        }

        void SetBusyUi(bool busy)
        {
            txtLines.ReadOnly = busy;
            txtCommonTag.Enabled = !busy;
            chkValidate.Enabled = !busy;
            btnImport.Enabled = !busy;
            btnCancel.Text = busy ? "หยุด" : "ยกเลิก";
        }

        void OnCancelClick()
        {
            if (running)
            {
                cancelRequested = true;
                btnCancel.Enabled = false;
                lblProgress.ForeColor = DarkTheme.Warning;
                lblProgress.Text = "กำลังยกเลิกการตรวจสอบ...";
                return;
            }
            DialogResult = DialogResult.Cancel;
            Close();
        }

        void OnStartImportClick()
        {
            if (running) return;

            string rawText = txtLines.Text ?? "";
            int nonEmpty = BulkImportParser.CountNonEmptyLines(rawText);
            if (nonEmpty == 0)
            {
                MessageBox.Show(this, "กรุณาวางรายการบัญชีหรือ Cookie อย่างน้อย 1 บรรทัด",
                    "RobloxMulti", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            string commonTag = (txtCommonTag.Text ?? "").Trim();
            if (commonTag.Length > 32)
            {
                MessageBox.Show(this, "ชื่อกลุ่มเริ่มต้นต้องไม่เกิน 32 ตัวอักษร",
                    "RobloxMulti", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (string.Equals(commonTag, AccountFilterHelper.AllTagsOption, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(commonTag, AccountFilterHelper.UntaggedOption, StringComparison.OrdinalIgnoreCase))
            {
                commonTag = "";
            }

            bool doValidate = chkValidate.Checked;

            running = true;
            cancelRequested = false;
            SetBusyUi(true);
            lblProgress.ForeColor = DarkTheme.Accent;
            lblProgress.Text = "กำลังเตรียมข้อมูลนำเข้า " + nonEmpty + " รายการ...";

            Thread worker = new Thread(delegate()
            {
                BulkImportResult res = BulkImportParser.ProcessText(
                    rawText,
                    commonTag,
                    doValidate,
                    RobloxHttp.ValidateCookie,
                    delegate { return cancelRequested; },
                    delegate(int current, int total, string label)
                    {
                        SafeUi(delegate
                        {
                            lblProgress.ForeColor = DarkTheme.Accent;
                            lblProgress.Text = "กำลังประมวลผล (" + current + "/" + total + "): " + label;
                        });
                    });

                SafeUi(delegate
                {
                    running = false;
                    btnCancel.Enabled = true;

                    if (cancelRequested)
                    {
                        SetBusyUi(false);
                        lblProgress.ForeColor = DarkTheme.Warning;
                        lblProgress.Text = "ยกเลิกการนำเข้าแล้ว (ยังไม่ได้บันทึกบัญชี)";
                        return;
                    }

                    if (res.AddedAccounts.Count == 0)
                    {
                        SetBusyUi(false);
                        lblProgress.ForeColor = DarkTheme.Danger;
                        lblProgress.Text = "นำเข้าไม่สำเร็จ (" + res.Errors.Count + " ข้อผิดพลาด)";
                        MessageBox.Show(this, BuildErrorReport(res, "ไม่สามารถนำเข้าบัญชีได้:"),
                            "RobloxMulti", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }

                    Result = res;
                    if (res.Errors.Count > 0)
                    {
                        lblProgress.ForeColor = DarkTheme.Warning;
                        lblProgress.Text = res.FormatSummary();
                        MessageBox.Show(this, BuildErrorReport(res, res.FormatSummary() + "\n\nรายการที่ข้าม/ผิดพลาด:"),
                            "RobloxMulti", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }

                    DialogResult = DialogResult.OK;
                    Close();
                });
            });
            worker.IsBackground = true;
            worker.Start();
        }

        static string BuildErrorReport(BulkImportResult res, string header)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine(header);
            int maxShow = Math.Min(8, res.Errors.Count);
            for (int i = 0; i < maxShow; i++)
            {
                sb.Append("• ");
                sb.AppendLine(res.Errors[i]);
            }
            if (res.Errors.Count > maxShow)
            {
                sb.Append("... และอีก ");
                sb.Append(res.Errors.Count - maxShow);
                sb.Append(" รายการ");
            }
            return sb.ToString().TrimEnd();
        }

        void SafeUi(MethodInvoker action)
        {
            if (action == null || IsDisposed || !IsHandleCreated) return;
            try
            {
                BeginInvoke(new MethodInvoker(delegate
                {
                    if (IsDisposed) return;
                    try { action(); } catch { }
                }));
            }
            catch { }
        }
    }

    internal sealed class QuickTagDialog : Form
    {
        readonly List<Font> ownedFonts = new List<Font>();
        DarkTextBox txtTag;

        public string TagName { get; private set; }

        public QuickTagDialog()
            : this("")
        {
        }

        public QuickTagDialog(string currentTag)
        {
            Text = "ตั้งชื่อกลุ่ม / แท็ก (Tag)";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(360, 166);
            BackColor = DarkTheme.Bg;
            ForeColor = DarkTheme.Text;
            Font = TrackFont(new Font("Leelawadee UI", 9.2f));

            DarkCard card = new DarkCard();
            card.Location = new Point(14, 12);
            card.Size = new Size(332, 98);
            Controls.Add(card);

            Label lblPrompt = new Label();
            lblPrompt.Text = "ชื่อกลุ่ม / แท็ก (Tag):";
            lblPrompt.Location = new Point(14, 12);
            lblPrompt.Size = new Size(304, 22);
            lblPrompt.Font = TrackFont(new Font("Leelawadee UI", 9.4f, FontStyle.Bold));
            lblPrompt.ForeColor = DarkTheme.Text;
            card.Controls.Add(lblPrompt);

            txtTag = new DarkTextBox();
            txtTag.Location = new Point(14, 38);
            txtTag.Size = new Size(304, 28);
            txtTag.Text = (currentTag ?? "").Trim();
            card.Controls.Add(txtTag);

            Label lblHint = new Label();
            lblHint.Text = "เช่น Farm, Main, ฟาร์มหลัก, Event (ไม่เกิน 32 ตัวอักษร)";
            lblHint.Location = new Point(14, 72);
            lblHint.Size = new Size(304, 18);
            lblHint.Font = TrackFont(new Font("Leelawadee UI", 8.2f));
            lblHint.ForeColor = DarkTheme.Muted;
            card.Controls.Add(lblHint);

            DarkButton btnCancel = new DarkButton();
            btnCancel.Kind = DarkButtonKind.Secondary;
            btnCancel.Text = "ยกเลิก";
            btnCancel.Location = new Point(160, 122);
            btnCancel.Size = new Size(88, 32);
            btnCancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            Controls.Add(btnCancel);

            DarkButton btnOk = new DarkButton();
            btnOk.Kind = DarkButtonKind.Primary;
            btnOk.Text = "บันทึก";
            btnOk.Location = new Point(256, 122);
            btnOk.Size = new Size(90, 32);
            btnOk.Font = TrackFont(new Font("Leelawadee UI", 9.2f, FontStyle.Bold));
            btnOk.Click += delegate { OnOkClick(); };
            Controls.Add(btnOk);

            AcceptButton = btnOk;
            CancelButton = btnCancel;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            DarkTheme.ApplyDarkTitleBar(this);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            try
            {
                txtTag.InnerTextBox.Focus();
                txtTag.InnerTextBox.SelectAll();
            }
            catch { }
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

        Font TrackFont(Font f)
        {
            if (f != null) ownedFonts.Add(f);
            return f;
        }

        void OnOkClick()
        {
            string val = (txtTag.Text ?? "").Trim();
            if (val.Length == 0)
            {
                MessageBox.Show(this, "กรุณากรอกชื่อกลุ่ม / แท็ก",
                    "RobloxMulti", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (val.Length > 32)
            {
                MessageBox.Show(this, "ชื่อกลุ่มต้องไม่เกิน 32 ตัวอักษร",
                    "RobloxMulti", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (string.Equals(val, AccountFilterHelper.AllTagsOption, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(val, AccountFilterHelper.UntaggedOption, StringComparison.OrdinalIgnoreCase))
            {
                MessageBox.Show(this, "ไม่สามารถใช้ชื่อกลุ่มที่สงวนไว้ของระบบได้",
                    "RobloxMulti", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            TagName = val;
            DialogResult = DialogResult.OK;
            Close();
        }
    }

    internal sealed class AccountContextCallbacks
    {
        public Action<RobloxAccount> OnFocusWindow { get; set; }
        public Action<RobloxAccount> OnRejoinSingle { get; set; }
        public Action<RobloxAccount> OnKillSingle { get; set; }
        public Action<RobloxAccount> OnEditSecrets { get; set; }
        public Action<RobloxAccount, string> OnSetTag { get; set; }
        public Action<RobloxAccount> OnValidateSingle { get; set; }
        public Action<RobloxAccount> OnRemoveSingle { get; set; }
    }

    internal static class AccountContextMenuHelper
    {
        public static ContextMenuStrip CreateMenu(
            Func<RobloxAccount> getSelectedAccount,
            Func<RobloxAccount, bool> isRunning,
            IList<string> knownTags,
            AccountContextCallbacks callbacks)
        {
            return CreateMenu(
                getSelectedAccount,
                isRunning,
                delegate { return knownTags; },
                callbacks);
        }

        public static ContextMenuStrip CreateMenu(
            Func<RobloxAccount> getSelectedAccount,
            Func<RobloxAccount, bool> isRunning,
            Func<IList<string>> getKnownTags,
            AccountContextCallbacks callbacks)
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            DarkToolStripRenderer renderer = new DarkToolStripRenderer();
            Font menuFont = new Font("Leelawadee UI", 9.2f);
            menu.Renderer = renderer;
            menu.ShowImageMargin = true;
            menu.BackColor = DarkTheme.CardBg;
            menu.ForeColor = DarkTheme.Text;
            menu.Font = menuFont;
            menu.Disposed += delegate { try { menuFont.Dispose(); } catch { } };

            RobloxAccount activeAccount = null;
            Control lastHost = null;

            ToolStripMenuItem miHeader = new ToolStripMenuItem("บัญชี");
            miHeader.Enabled = false;
            menu.Items.Add(miHeader);
            menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem miFocus = new ToolStripMenuItem("โฟกัสจอนี้ (Focus)");
            miFocus.Click += delegate
            {
                RobloxAccount target = activeAccount;
                if (target == null || callbacks == null || callbacks.OnFocusWindow == null) return;
                DeferAction(menu, lastHost, delegate { callbacks.OnFocusWindow(target); });
            };
            menu.Items.Add(miFocus);

            ToolStripMenuItem miRejoin = new ToolStripMenuItem("Rejoin เฉพาะบัญชีนี้");
            miRejoin.Click += delegate
            {
                RobloxAccount target = activeAccount;
                if (target == null || callbacks == null || callbacks.OnRejoinSingle == null) return;
                DeferAction(menu, lastHost, delegate { callbacks.OnRejoinSingle(target); });
            };
            menu.Items.Add(miRejoin);

            ToolStripMenuItem miKill = new ToolStripMenuItem("ปิดเฉพาะจอนี้ (Kill)");
            miKill.Click += delegate
            {
                RobloxAccount target = activeAccount;
                if (target == null || callbacks == null || callbacks.OnKillSingle == null) return;
                DeferAction(menu, lastHost, delegate { callbacks.OnKillSingle(target); });
            };
            menu.Items.Add(miKill);

            menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem miSecrets = new ToolStripMenuItem("รหัสผ่าน && โน้ต (Vault)...");
            miSecrets.Click += delegate
            {
                RobloxAccount target = activeAccount;
                if (target == null || callbacks == null || callbacks.OnEditSecrets == null) return;
                DeferAction(menu, lastHost, delegate { callbacks.OnEditSecrets(target); });
            };
            menu.Items.Add(miSecrets);

            ToolStripMenuItem miTag = new ToolStripMenuItem("ตั้งกลุ่ม (Tag)");
            ToolStripDropDownMenu tagDropDown = miTag.DropDown as ToolStripDropDownMenu;
            if (tagDropDown != null)
            {
                tagDropDown.Renderer = renderer;
                tagDropDown.ShowImageMargin = true;
                tagDropDown.BackColor = DarkTheme.CardBg;
                tagDropDown.ForeColor = DarkTheme.Text;
            }
            menu.Items.Add(miTag);

            ToolStripMenuItem miValidate = new ToolStripMenuItem("เช็ก Cookie บัญชีนี้");
            miValidate.Click += delegate
            {
                RobloxAccount target = activeAccount;
                if (target == null || callbacks == null || callbacks.OnValidateSingle == null) return;
                DeferAction(menu, lastHost, delegate { callbacks.OnValidateSingle(target); });
            };
            menu.Items.Add(miValidate);

            menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem miRemove = new ToolStripMenuItem("ลบบัญชีนี้");
            miRemove.Click += delegate
            {
                RobloxAccount target = activeAccount;
                if (target == null || callbacks == null || callbacks.OnRemoveSingle == null) return;
                DeferAction(menu, lastHost, delegate { callbacks.OnRemoveSingle(target); });
            };
            menu.Items.Add(miRemove);

            menu.Opening += delegate(object sender, System.ComponentModel.CancelEventArgs e)
            {
                lastHost = menu.SourceControl;
                activeAccount = getSelectedAccount != null ? getSelectedAccount() : null;
                if (activeAccount == null)
                {
                    e.Cancel = true;
                    return;
                }

                string headerText = activeAccount.DisplayLabel();
                if (headerText.Length > 34) headerText = headerText.Substring(0, 31) + "...";
                miHeader.Text = EscapeMenuText(headerText);

                bool running = isRunning != null && isRunning(activeAccount);
                bool hasCookie = activeAccount.HasCookie();

                miFocus.Enabled = running && callbacks != null && callbacks.OnFocusWindow != null;
                miRejoin.Enabled = hasCookie && callbacks != null && callbacks.OnRejoinSingle != null;
                miKill.Enabled = running && callbacks != null && callbacks.OnKillSingle != null;
                miSecrets.Enabled = callbacks != null && callbacks.OnEditSecrets != null;
                miTag.Enabled = callbacks != null && callbacks.OnSetTag != null;
                miValidate.Enabled = hasCookie && callbacks != null && callbacks.OnValidateSingle != null;
                miRemove.Enabled = callbacks != null && callbacks.OnRemoveSingle != null;

                RebuildTagSubmenu(miTag, menu, lastHost, activeAccount, getKnownTags, callbacks);
            };

            return menu;
        }

        static string EscapeMenuText(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            return text.Replace("&", "&&");
        }

        static void RebuildTagSubmenu(
            ToolStripMenuItem miTag,
            ContextMenuStrip rootMenu,
            Control hostControl,
            RobloxAccount targetAccount,
            Func<IList<string>> getKnownTags,
            AccountContextCallbacks callbacks)
        {
            while (miTag.DropDownItems.Count > 0)
            {
                ToolStripItem old = miTag.DropDownItems[0];
                miTag.DropDownItems.RemoveAt(0);
                try { old.Dispose(); } catch { }
            }

            List<string> tags = new List<string>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            IList<string> sourceTags = getKnownTags != null ? getKnownTags() : null;
            if (sourceTags != null)
            {
                for (int i = 0; i < sourceTags.Count; i++)
                {
                    string t = (sourceTags[i] ?? "").Trim();
                    if (t.Length == 0) continue;
                    if (string.Equals(t, AccountFilterHelper.AllTagsOption, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(t, AccountFilterHelper.UntaggedOption, StringComparison.OrdinalIgnoreCase))
                        continue;
                    if (seen.Add(t))
                        tags.Add(t);
                }
            }

            string currentTag = (targetAccount.Tag ?? "").Trim();
            if (currentTag.Length > 0 &&
                !string.Equals(currentTag, AccountFilterHelper.AllTagsOption, StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(currentTag, AccountFilterHelper.UntaggedOption, StringComparison.OrdinalIgnoreCase) &&
                seen.Add(currentTag))
            {
                tags.Add(currentTag);
            }

            tags.Sort(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < tags.Count; i++)
            {
                string tagVal = tags[i];
                ToolStripMenuItem item = new ToolStripMenuItem(EscapeMenuText(tagVal));
                item.Checked = string.Equals(currentTag, tagVal, StringComparison.OrdinalIgnoreCase);
                item.Click += delegate
                {
                    if (callbacks == null || callbacks.OnSetTag == null) return;
                    DeferAction(rootMenu, hostControl, delegate { callbacks.OnSetTag(targetAccount, tagVal); });
                };
                miTag.DropDownItems.Add(item);
            }

            if (tags.Count > 0)
                miTag.DropDownItems.Add(new ToolStripSeparator());

            ToolStripMenuItem miNewTag = new ToolStripMenuItem("สร้างกลุ่มใหม่...");
            miNewTag.Click += delegate
            {
                if (callbacks == null || callbacks.OnSetTag == null) return;
                DeferAction(rootMenu, hostControl, delegate
                {
                    Form owner = hostControl != null && !hostControl.IsDisposed ? hostControl.FindForm() : null;
                    using (QuickTagDialog dlg = new QuickTagDialog(currentTag))
                    {
                        DialogResult dr = owner != null && !owner.IsDisposed
                            ? dlg.ShowDialog(owner)
                            : dlg.ShowDialog();
                        if (dr == DialogResult.OK && !string.IsNullOrEmpty(dlg.TagName))
                            callbacks.OnSetTag(targetAccount, dlg.TagName);
                    }
                });
            };
            miTag.DropDownItems.Add(miNewTag);

            ToolStripMenuItem miClearTag = new ToolStripMenuItem("ล้างกลุ่ม");
            miClearTag.Enabled = currentTag.Length > 0;
            miClearTag.Click += delegate
            {
                if (callbacks == null || callbacks.OnSetTag == null) return;
                DeferAction(rootMenu, hostControl, delegate { callbacks.OnSetTag(targetAccount, ""); });
            };
            miTag.DropDownItems.Add(miClearTag);
        }

        static void DeferAction(ContextMenuStrip menu, Control fallbackHost, Action action)
        {
            if (action == null) return;
            Control host = (menu != null && menu.SourceControl != null) ? menu.SourceControl : fallbackHost;
            if (host != null && host.IsHandleCreated && !host.IsDisposed)
            {
                try
                {
                    host.BeginInvoke(new MethodInvoker(delegate
                    {
                        if (!host.IsDisposed) action();
                    }));
                    return;
                }
                catch { }
            }
            if (menu != null && menu.IsHandleCreated && !menu.IsDisposed)
            {
                try
                {
                    menu.BeginInvoke(new MethodInvoker(delegate { action(); }));
                    return;
                }
                catch { }
            }
            action();
        }
    }
}
