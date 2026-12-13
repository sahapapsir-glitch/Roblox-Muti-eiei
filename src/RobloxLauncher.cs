// RobloxLauncher.cs - ตัวเปิดเกมหลายบัญชี (เซิฟปกติ / เซิฟ VIP) + Auto-Rejoin เมื่อหลุด
// External APIs & official Roblox logs only. C# 5 compatible (.NET Framework 4.x csc.exe).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace RobloxMulti
{
    internal sealed class LaunchTargetSpec
    {
        public bool IsVip;
        public long PlaceId;
        public string JobId;
        public string ShareCode;
        public string ShareLinkType; // "Server" or "ExperienceInvite"
        public string LinkCode;
        public string AccessCode;
        public string RawInput;

        public LaunchTargetSpec Clone()
        {
            LaunchTargetSpec c = new LaunchTargetSpec();
            c.IsVip = IsVip;
            c.PlaceId = PlaceId;
            c.JobId = JobId;
            c.ShareCode = ShareCode;
            c.ShareLinkType = ShareLinkType;
            c.LinkCode = LinkCode;
            c.AccessCode = AccessCode;
            c.RawInput = RawInput;
            return c;
        }
    }

    internal enum DisconnectAction
    {
        None = 0,
        Rejoin = 1,
        StopJoinedElsewhere = 2,
        StopNoAccess = 3,
        StopManualExit = 4
    }

    internal sealed class LogInspectionResult
    {
        public bool Connected;
        public DisconnectAction Action;
        public int ErrorCode;
        public string Reason;
    }

    internal static class RobloxLogAnalyzer
    {
        static readonly Regex RxErrorCode = new Regex(
            @"(?:Error\s*Code\s*[:=]\s*|Sending disconnect with reason:\s*|Disconnect(?:ed)?[^\r\n]*?(?:Code|code|reason|Reason)\s*[:=]\s*)(\d{3})",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);
        static readonly Regex RxBrowserId = new Regex(@"browserid=(\d+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        static readonly Regex RxUserId = new Regex(@"(?:rbxuid=|userid:)(\d+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public static long ExtractBrowserId(string text)
        {
            return ExtractLastId(RxBrowserId, text);
        }

        public static long ExtractUserId(string text)
        {
            return ExtractLastId(RxUserId, text);
        }

        public static bool ContainsBrowserId(string text, long targetBrowserId)
        {
            if (targetBrowserId <= 0 || string.IsNullOrEmpty(text)) return false;
            MatchCollection ms = RxBrowserId.Matches(text);
            for (int i = 0; i < ms.Count; i++)
            {
                long v;
                if (long.TryParse(ms[i].Groups[1].Value, out v) && v == targetBrowserId)
                    return true;
            }
            return false;
        }

        static long ExtractLastId(Regex rx, string text)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            MatchCollection ms = rx.Matches(text);
            for (int i = ms.Count - 1; i >= 0; i--)
            {
                long v;
                if (long.TryParse(ms[i].Groups[1].Value, out v) && v > 0)
                    return v;
            }
            return 0;
        }

        public static LogInspectionResult InspectLogText(string text)
        {
            LogInspectionResult res = new LogInspectionResult();
            res.Action = DisconnectAction.None;
            if (string.IsNullOrEmpty(text)) return res;

            if (text.IndexOf("Connection accepted", StringComparison.OrdinalIgnoreCase) >= 0)
                res.Connected = true;

            if (text.IndexOf("shutDown:", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                res.Action = DisconnectAction.StopManualExit;
                res.Reason = "ปิดเกมตามปกติ (shutDown)";
                return res;
            }

            // Inspect all error codes found; evaluate the latest one.
            MatchCollection matches = RxErrorCode.Matches(text);
            int lastCode = 0;
            if (matches.Count > 0)
            {
                int.TryParse(matches[matches.Count - 1].Groups[1].Value, out lastCode);
            }

            if (lastCode > 0)
            {
                res.ErrorCode = lastCode;
                res.Action = ClassifyErrorCode(lastCode);
                res.Reason = DescribeAction(res.Action, lastCode);
                return res;
            }

            if (text.IndexOf("JoinedElsewhere", StringComparison.OrdinalIgnoreCase) >= 0 ||
                text.IndexOf("Same account launched", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                res.ErrorCode = 273;
                res.Action = DisconnectAction.StopJoinedElsewhere;
                res.Reason = DescribeAction(res.Action, 273);
                return res;
            }

            if (text.IndexOf("kicked for being idle", StringComparison.OrdinalIgnoreCase) >= 0 ||
                text.IndexOf("Idled", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                res.ErrorCode = 278;
                res.Action = DisconnectAction.Rejoin;
                res.Reason = DescribeAction(res.Action, 278);
                return res;
            }

            if (text.IndexOf("Lost connection to the game server", StringComparison.OrdinalIgnoreCase) >= 0 ||
                text.IndexOf("Connection lost", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                res.ErrorCode = 277;
                res.Action = DisconnectAction.Rejoin;
                res.Reason = DescribeAction(res.Action, 277);
                return res;
            }

            return res;
        }

        public static DisconnectAction ClassifyErrorCode(int code)
        {
            switch (code)
            {
                case 273:
                case 264:
                case 276:
                    return DisconnectAction.StopJoinedElsewhere;
                case 524:
                case 268:
                case 286:
                case 600:
                    return DisconnectAction.StopNoAccess;
                case 277:
                case 278:
                case 279:
                case 260:
                case 261:
                case 262:
                case 266:
                    return DisconnectAction.Rejoin;
                default:
                    return DisconnectAction.None;
            }
        }

        static string DescribeAction(DisconnectAction action, int code)
        {
            switch (action)
            {
                case DisconnectAction.StopJoinedElsewhere:
                    return "บัญชีถูกเปิดซ้ำจากที่อื่น (Error " + code + ") — หยุด Rejoin";
                case DisconnectAction.StopNoAccess:
                    return "ไม่มีสิทธิ์เข้าเซิฟ VIP หรือถูกเตะ (Error " + code + ") — หยุด Rejoin";
                case DisconnectAction.Rejoin:
                    return "หลุดจากเกม (Error " + code + ") — เตรียมเข้าใหม่";
                default:
                    return "Error " + code;
            }
        }

        public static string ReadAllShared(string path)
        {
            try
            {
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (StreamReader sr = new StreamReader(fs, Encoding.UTF8, true))
                {
                    return sr.ReadToEnd();
                }
            }
            catch
            {
                return "";
            }
        }
    }

    internal static class RobloxServerResolver
    {
        static readonly Regex RxDigitsOnly = new Regex(@"^\d{1,19}$", RegexOptions.Compiled);
        static readonly Regex RxGamesUrlPlaceId = new Regex(@"/games/(\d+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        static readonly Regex RxQueryParam = new Regex(@"[?&]([^=&#]+)=([^&#]*)", RegexOptions.Compiled);
        static readonly Regex RxJoinPrivateGame = new Regex(
            @"Roblox\.GameLauncher\.joinPrivateGame\(\s*(\d+)\s*,\s*['""]([0-9a-fA-F-]{32,36})['""]",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);
        static readonly Regex RxAccessCodeJson = new Regex(
            @"[""']accessCode[""']\s*:\s*[""']([0-9a-fA-F-]{32,36})[""']",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);
        static readonly Regex RxUuid = new Regex(@"^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$", RegexOptions.Compiled);

        public static bool ParseTargetInput(
            bool isVip,
            string mainInput,
            string extraInput,
            out LaunchTargetSpec spec,
            out string error)
        {
            spec = null;
            error = null;
            string main = (mainInput ?? "").Trim();
            string extra = (extraInput ?? "").Trim();

            if (string.IsNullOrEmpty(main))
            {
                error = isVip
                    ? "กรุณาใส่ลิงก์เซิฟ VIP (share?code=... หรือ ?privateServerLinkCode=...) หรือ Place ID"
                    : "กรุณาใส่ Place ID หรือลิงก์เกม Roblox";
                return false;
            }

            LaunchTargetSpec s = new LaunchTargetSpec();
            s.IsVip = isVip;
            s.RawInput = main;

            if (!isVip)
            {
                if (main.IndexOf("privateServerLinkCode=", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    main.IndexOf("/share?", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    main.IndexOf("/share-links", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    error = "ลิงก์นี้เป็นลิงก์เซิฟ VIP / Share — กรุณาเลือกตัวเลือก \"เซิฟ VIP (Private Server)\"";
                    return false;
                }
                long placeId = ExtractPlaceId(main);
                if (placeId <= 0)
                {
                    error = "ไม่พบ Place ID ในช่องลิงก์เกม (ตัวอย่าง: 127888232241302 หรือ https://www.roblox.com/games/127888232241302/...)";
                    return false;
                }
                s.PlaceId = placeId;
                s.JobId = extra;
                spec = s;
                return true;
            }

            // VIP / Private server parsing
            Dictionary<string, string> query = ParseQuery(main);
            s.PlaceId = ExtractPlaceId(main);

            if (main.IndexOf("/share", StringComparison.OrdinalIgnoreCase) >= 0 && query.ContainsKey("code"))
            {
                s.ShareCode = query["code"];
                s.ShareLinkType = query.ContainsKey("type") && !string.IsNullOrEmpty(query["type"])
                    ? query["type"]
                    : "Server";
                spec = s;
                return true;
            }

            if (query.ContainsKey("privateServerLinkCode"))
                s.LinkCode = query["privateServerLinkCode"];
            if (query.ContainsKey("accessCode"))
                s.AccessCode = query["accessCode"];

            if (string.IsNullOrEmpty(s.LinkCode) && string.IsNullOrEmpty(s.AccessCode) && !string.IsNullOrEmpty(extra))
            {
                Dictionary<string, string> extraQ = ParseQuery(extra);
                if (extraQ.ContainsKey("privateServerLinkCode")) s.LinkCode = extraQ["privateServerLinkCode"];
                else if (RxUuid.IsMatch(extra)) s.AccessCode = extra;
                else s.LinkCode = extra;
            }

            if (s.PlaceId <= 0 && string.IsNullOrEmpty(s.ShareCode))
            {
                error = "ไม่พบ Place ID หรือ Share Code ในลิงก์ VIP\nรองรับลิงก์ roblox.com/share?code=...&type=Server หรือ roblox.com/games/<id>?privateServerLinkCode=...";
                return false;
            }
            if (string.IsNullOrEmpty(s.ShareCode) && string.IsNullOrEmpty(s.LinkCode) && string.IsNullOrEmpty(s.AccessCode))
            {
                error = "ไม่พบรหัสเซิฟ VIP (privateServerLinkCode หรือ accessCode) ในลิงก์ที่ใส่";
                return false;
            }

            spec = s;
            return true;
        }

        public static bool ResolveVipTarget(LaunchTargetSpec spec, string cookie, out string error)
        {
            error = null;
            if (spec == null || !spec.IsVip) return true;
            if (string.IsNullOrEmpty(cookie))
            {
                error = "ต้องมีบัญชีที่ล็อกอินแล้วอย่างน้อย 1 บัญชีเพื่อตรวจสอบลิงก์เซิฟ VIP";
                return false;
            }

            JavaScriptSerializer js = new JavaScriptSerializer();

            // Step 1: Resolve roblox.com/share?code=...&type=Server
            if (!string.IsNullOrEmpty(spec.ShareCode) && string.IsNullOrEmpty(spec.LinkCode) && string.IsNullOrEmpty(spec.AccessCode))
            {
                string linkType = string.IsNullOrEmpty(spec.ShareLinkType) ? "Server" : spec.ShareLinkType;
                string payload = js.Serialize(new Dictionary<string, object>
                {
                    { "linkId", spec.ShareCode },
                    { "linkType", linkType }
                });
                Dictionary<string, string> headers = new Dictionary<string, string>();
                headers["Origin"] = "https://www.roblox.com";
                headers["Referer"] = "https://www.roblox.com/share-links";

                HttpResult r = RobloxHttp.SendWithCsrf(
                    "POST",
                    "https://apis.roblox.com/sharelinks/v1/resolve-link",
                    cookie,
                    payload,
                    headers,
                    15000);

                if (!string.IsNullOrEmpty(r.Error))
                {
                    error = "ตรวจสอบลิงก์แชร์ VIP ไม่สำเร็จ: " + r.Error;
                    return false;
                }
                if (r.StatusCode < 200 || r.StatusCode >= 300)
                {
                    error = "ไม่สามารถเปิดลิงก์ VIP ได้ (HTTP " + r.StatusCode + ") — ตรวจสอบว่าลิงก์ยังไม่หมดอายุและบัญชีล็อกอินอยู่";
                    return false;
                }

                Dictionary<string, object> root = js.Deserialize<Dictionary<string, object>>(r.Body);
                Dictionary<string, object> data = null;
                if (root != null)
                {
                    if (root.ContainsKey("privateServerInviteData"))
                        data = root["privateServerInviteData"] as Dictionary<string, object>;
                    if (data == null && root.ContainsKey("serverData"))
                        data = root["serverData"] as Dictionary<string, object>;
                    if (data == null && root.ContainsKey("experienceInviteData"))
                        data = root["experienceInviteData"] as Dictionary<string, object>;
                }

                if (data == null)
                {
                    error = "ลิงก์แชร์ VIP ไม่ถูกต้องหรือหมดอายุแล้ว (ไม่พบข้อมูลเซิฟเวอร์)";
                    return false;
                }

                string statusStr = data.ContainsKey("status") ? Convert.ToString(data["status"]) : "";
                if (!string.IsNullOrEmpty(statusStr) &&
                    !string.Equals(statusStr, "Valid", StringComparison.OrdinalIgnoreCase))
                {
                    error = "ลิงก์เซิฟ VIP ใช้งานไม่ได้ (สถานะ: " + statusStr + ")";
                    return false;
                }

                if (data.ContainsKey("linkCode"))
                    spec.LinkCode = Convert.ToString(data["linkCode"]);
                if (data.ContainsKey("accessCode") && string.IsNullOrEmpty(spec.AccessCode))
                    spec.AccessCode = Convert.ToString(data["accessCode"]);
                if (data.ContainsKey("instanceId") && string.IsNullOrEmpty(spec.JobId))
                    spec.JobId = Convert.ToString(data["instanceId"]);

                long pid = ReadLong(data, "placeId");
                if (pid > 0) spec.PlaceId = pid;

                if (spec.PlaceId <= 0)
                {
                    long uid = ReadLong(data, "universeId");
                    if (uid > 0)
                    {
                        spec.PlaceId = LookupRootPlaceId(uid, cookie);
                    }
                }

                // ExperienceInvite uses JobId rather than PrivateServer accessCode
                if (string.Equals(linkType, "ExperienceInvite", StringComparison.OrdinalIgnoreCase) &&
                    !string.IsNullOrEmpty(spec.JobId) &&
                    string.IsNullOrEmpty(spec.LinkCode))
                {
                    spec.IsVip = false;
                    return spec.PlaceId > 0;
                }
            }

            if (spec.PlaceId <= 0)
            {
                error = "ไม่พบ Place ID ของเซิฟ VIP";
                return false;
            }

            // Step 2: Fetch accessCode UUID from game page if missing
            if (string.IsNullOrEmpty(spec.AccessCode))
            {
                if (string.IsNullOrEmpty(spec.LinkCode))
                {
                    error = "ไม่พบรหัส linkCode ของเซิฟ VIP";
                    return false;
                }

                string pageUrl = "https://www.roblox.com/games/" + spec.PlaceId +
                                 "?privateServerLinkCode=" + Uri.EscapeDataString(spec.LinkCode);
                Dictionary<string, string> pageHeaders = new Dictionary<string, string>();
                pageHeaders["Referer"] = "https://www.roblox.com/";

                HttpResult pageRes = RobloxHttp.Send("GET", pageUrl, cookie, null, pageHeaders, 15000);
                if (!string.IsNullOrEmpty(pageRes.Error))
                {
                    error = "โหลดหน้าเซิฟ VIP ไม่สำเร็จ: " + pageRes.Error;
                    return false;
                }
                if (pageRes.StatusCode < 200 || pageRes.StatusCode >= 300)
                {
                    error = "เข้าถึงหน้าเซิฟ VIP ไม่ได้ (HTTP " + pageRes.StatusCode + ")";
                    return false;
                }

                string accessCode = ExtractAccessCodeFromHtml(pageRes.Body);
                if (string.IsNullOrEmpty(accessCode))
                {
                    error = "ไม่พบสิทธิ์เข้าเซิฟ VIP (ไม่พบ accessCode) — ลิงก์อาจหมดอายุ หรือบัญชีแรกที่เลือกไม่มีสิทธิ์เข้าเซิฟ VIP นี้";
                    return false;
                }
                spec.AccessCode = accessCode;
            }

            return true;
        }

        internal static string ExtractAccessCodeFromHtml(string html)
        {
            if (string.IsNullOrEmpty(html)) return null;
            Match m1 = RxJoinPrivateGame.Match(html);
            if (m1.Success) return m1.Groups[2].Value;
            Match m2 = RxAccessCodeJson.Match(html);
            if (m2.Success) return m2.Groups[1].Value;
            return null;
        }

        public static string BuildPlaceLauncherUrl(LaunchTargetSpec spec, long browserTrackerId)
        {
            if (spec.IsVip)
            {
                string u = "https://assetgame.roblox.com/game/PlaceLauncher.ashx?request=RequestPrivateGame" +
                           "&placeId=" + spec.PlaceId +
                           "&accessCode=" + Uri.EscapeDataString(spec.AccessCode ?? "");
                if (!string.IsNullOrEmpty(spec.LinkCode))
                    u += "&linkCode=" + Uri.EscapeDataString(spec.LinkCode);
                return u;
            }

            if (!string.IsNullOrEmpty(spec.JobId))
            {
                return "https://assetgame.roblox.com/game/PlaceLauncher.ashx?request=RequestGameJob" +
                       "&browserTrackerId=" + browserTrackerId +
                       "&placeId=" + spec.PlaceId +
                       "&gameId=" + Uri.EscapeDataString(spec.JobId) +
                       "&isPlayTogetherGame=false";
            }

            return "https://assetgame.roblox.com/game/PlaceLauncher.ashx?request=RequestGame" +
                   "&browserTrackerId=" + browserTrackerId +
                   "&placeId=" + spec.PlaceId +
                   "&isPlayTogetherGame=false";
        }

        public static string BuildLaunchUri(string authTicket, long launchTimeMs, string placeLauncherUrl, long browserTrackerId)
        {
            return "roblox-player:1+launchmode:play" +
                   "+gameinfo:" + authTicket +
                   "+launchtime:" + launchTimeMs +
                   "+placelauncherurl:" + Uri.EscapeDataString(placeLauncherUrl) +
                   "+browsertrackerid:" + browserTrackerId +
                   "+robloxLocale:en_us+gameLocale:en_us+channel:+LaunchExp:InApp";
        }

        public static bool FetchAuthTicket(string cookie, long placeId, out string ticket, out string error)
        {
            ticket = null;
            error = null;

            Dictionary<string, string> headers = new Dictionary<string, string>();
            headers["Origin"] = "https://www.roblox.com";
            headers["Referer"] = "https://www.roblox.com/games/" + (placeId > 0 ? placeId.ToString() : "1");
            headers["RBXAuthenticationNegotiation"] = "1";

            // Endpoint is singular /v1/authentication-ticket (plural /v1/authentication-tickets returns 404).
            HttpResult r = RobloxHttp.SendWithCsrf(
                "POST",
                "https://auth.roblox.com/v1/authentication-ticket",
                cookie,
                "{}",
                headers,
                15000);

            if (!string.IsNullOrEmpty(r.Error))
            {
                error = "ขอตั๋วเข้าเกมไม่สำเร็จ: " + r.Error;
                return false;
            }

            if (r.Headers != null && !string.IsNullOrEmpty(r.Headers["rblx-challenge-type"]))
            {
                error = "บัญชีติด Challenge/ยืนยันตัวตน — กรุณาล็อกอินบัญชีนี้ใหม่อีกครั้ง";
                return false;
            }

            if (r.StatusCode == 401)
            {
                error = "Cookie หมดอายุ (401) — กรุณาล็อกอินบัญชีนี้ใหม่อีกครั้ง";
                return false;
            }
            if (r.StatusCode == 403)
            {
                if (!string.IsNullOrEmpty(r.Body) && r.Body.IndexOf("moderated", StringComparison.OrdinalIgnoreCase) >= 0)
                    error = "บัญชีถูกจำกัดสิทธิ์/แบน (User is moderated)";
                else
                    error = "ไม่ได้รับสิทธิ์ออกตั๋วเข้าเกม (HTTP 403) — ลองล็อกอินใหม่";
                return false;
            }
            if (r.StatusCode < 200 || r.StatusCode >= 300)
            {
                error = "ขอตั๋วเข้าเกมไม่สำเร็จ (HTTP " + r.StatusCode + ")";
                return false;
            }

            string t = r.Headers != null ? r.Headers["rbx-authentication-ticket"] : null;
            if (string.IsNullOrEmpty(t))
            {
                error = "Roblox ไม่ได้ส่งค่า rbx-authentication-ticket กลับมา";
                return false;
            }

            ticket = t;
            return true;
        }

        static long LookupRootPlaceId(long universeId, string cookie)
        {
            try
            {
                HttpResult r = RobloxHttp.Send(
                    "GET",
                    "https://games.roblox.com/v1/games?universeIds=" + universeId,
                    cookie,
                    null,
                    null,
                    12000);
                if (r.StatusCode != 200 || string.IsNullOrEmpty(r.Body)) return 0;
                return ParseRootPlaceIdFromGamesJson(r.Body);
            }
            catch { }
            return 0;
        }

        internal static long ParseRootPlaceIdFromGamesJson(string body)
        {
            if (string.IsNullOrEmpty(body)) return 0;
            try
            {
                JavaScriptSerializer js = new JavaScriptSerializer();
                Dictionary<string, object> root = js.Deserialize<Dictionary<string, object>>(body);
                if (root == null || !root.ContainsKey("data")) return 0;
                object rawData = root["data"];
                if (rawData == null || rawData is string) return 0;
                IEnumerable items = rawData as IEnumerable;
                if (items == null) return 0;
                foreach (object first in items)
                {
                    Dictionary<string, object> item = first as Dictionary<string, object>;
                    if (item != null) return ReadLong(item, "rootPlaceId");
                }
            }
            catch { }
            return 0;
        }

        static long ExtractPlaceId(string input)
        {
            long v;
            if (RxDigitsOnly.IsMatch(input) && long.TryParse(input, out v)) return v;
            Match m = RxGamesUrlPlaceId.Match(input);
            if (m.Success && long.TryParse(m.Groups[1].Value, out v)) return v;
            Dictionary<string, string> q = ParseQuery(input);
            if (q.ContainsKey("placeId") && long.TryParse(q["placeId"], out v)) return v;
            return 0;
        }

        static Dictionary<string, string> ParseQuery(string text)
        {
            Dictionary<string, string> dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(text)) return dict;
            string normalized = text.IndexOf('?') >= 0 ? text : ("?" + text);
            foreach (Match m in RxQueryParam.Matches(normalized))
            {
                string key = Uri.UnescapeDataString(m.Groups[1].Value);
                string val = Uri.UnescapeDataString(m.Groups[2].Value);
                dict[key] = val;
            }
            return dict;
        }

        static long ReadLong(Dictionary<string, object> d, string key)
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return 0;
            long v;
            return long.TryParse(Convert.ToString(d[key]), out v) ? v : 0;
        }
    }

    internal sealed class LaunchedAccountInfo
    {
        public int Pid { get; private set; }
        public long UserId { get; private set; }
        public string Username { get; private set; }
        public string DisplayName { get; private set; }
        public string DisplayLabel { get; private set; }
        public string WindowTitle { get; private set; }
        public int LaunchOrder { get; private set; }
        public DateTime LaunchTimeUtc { get; private set; }

        public LaunchedAccountInfo(int pid, RobloxAccount account, int launchOrder, DateTime launchTimeUtc)
        {
            Pid = pid;
            UserId = account != null ? account.UserId : 0;
            Username = account != null ? (account.Username ?? "") : "";
            DisplayName = account != null ? (account.DisplayName ?? "") : "";
            DisplayLabel = account != null ? account.DisplayLabel() : "";
            WindowTitle = FormatWindowTitle(DisplayName, Username, UserId);
            LaunchOrder = launchOrder;
            LaunchTimeUtc = launchTimeUtc;
        }

        static string FormatWindowTitle(string displayName, string username, long userId)
        {
            string dn = (displayName ?? "").Trim();
            string un = (username ?? "").Trim();
            if (!string.IsNullOrEmpty(dn) && !string.IsNullOrEmpty(un))
            {
                if (string.Equals(dn, un, StringComparison.OrdinalIgnoreCase))
                    return "Roblox — " + dn;
                return "Roblox — " + dn + " (@" + un + ")";
            }
            if (!string.IsNullOrEmpty(dn)) return "Roblox — " + dn;
            if (!string.IsNullOrEmpty(un)) return "Roblox — @" + un;
            if (userId > 0) return "Roblox — ID " + userId;
            return "Roblox";
        }
    }

    internal sealed class RobloxLauncherEngine : IDisposable
    {
        sealed class TrackedSession
        {
            public int Generation;
            public RobloxAccount Account;
            public LaunchTargetSpec Target;
            public int Pid;
            public long BrowserTrackerId;
            public DateTime LaunchTimeUtc;
            public string LogFilePath;
            public bool Connected;
            public bool Active;
            public bool LaunchPending;
            public DateTime NextRetryUtc;
            public int ConsecutiveRapidFailures;
            public int RejoinCount;
            public string LastNote;
        }

        readonly Thread worker;
        readonly ManualResetEvent stopEvent = new ManualResetEvent(false);
        readonly AutoResetEvent wakeEvent = new AutoResetEvent(false);
        readonly object sync = new object();

        readonly List<TrackedSession> sessions = new List<TrackedSession>();
        readonly HashSet<string> claimedLogs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<int, LaunchedAccountInfo> pidToAccount = new Dictionary<int, LaunchedAccountInfo>();

        volatile bool autoRejoin = true;
        volatile int staggerSeconds = 7;
        volatile bool queueActive;
        volatile string status = "พร้อมเปิดเกม (เลือกบัญชีและใส่ลิงก์เกม/VIP)";

        long btCounter = 1;
        int currentGeneration = 1;
        DateTime nextLaunchAllowedUtc = DateTime.MinValue;
        int launchSequence;
        bool batchHasPending;
        bool batchLaunchedAny;
        int completedBatchCount;

        public event Action<int, LaunchedAccountInfo> ProcessLaunched;
        public event Action LaunchBatchCompleted;

        public RobloxLauncherEngine()
        {
            worker = new Thread(Run);
            worker.IsBackground = true;
            worker.Name = "RobloxLauncher";
        }

        public bool AutoRejoin { get { return autoRejoin; } set { autoRejoin = value; wakeEvent.Set(); } }
        public int StaggerSeconds
        {
            get { return staggerSeconds; }
            set { staggerSeconds = Math.Max(3, Math.Min(30, value)); }
        }
        public bool QueueActive { get { return queueActive; } }
        public string Status { get { return status; } }
        public int CompletedBatchCount { get { lock (sync) { return completedBatchCount; } } }

        public Dictionary<int, LaunchedAccountInfo> GetPidAccountSnapshot()
        {
            lock (sync)
            {
                return new Dictionary<int, LaunchedAccountInfo>(pidToAccount);
            }
        }

        public Dictionary<int, string> GetPidTitleSnapshot()
        {
            Dictionary<int, string> titles = new Dictionary<int, string>();
            lock (sync)
            {
                foreach (KeyValuePair<int, LaunchedAccountInfo> kv in pidToAccount)
                {
                    if (kv.Value != null && !string.IsNullOrEmpty(kv.Value.WindowTitle))
                        titles[kv.Key] = kv.Value.WindowTitle;
                }
            }
            return titles;
        }

        public List<int> GetOrderedPids(IList<long> accountUserIdOrder)
        {
            List<LaunchedAccountInfo> list = new List<LaunchedAccountInfo>();
            lock (sync)
            {
                foreach (LaunchedAccountInfo info in pidToAccount.Values)
                {
                    if (info != null && info.Pid > 0)
                        list.Add(info);
                }
            }
            if (list.Count == 0) return new List<int>();

            Dictionary<long, int> rankByUserId = new Dictionary<long, int>();
            if (accountUserIdOrder != null)
            {
                for (int i = 0; i < accountUserIdOrder.Count; i++)
                {
                    long uid = accountUserIdOrder[i];
                    if (!rankByUserId.ContainsKey(uid))
                        rankByUserId[uid] = i;
                }
            }

            list.Sort(delegate(LaunchedAccountInfo a, LaunchedAccountInfo b)
            {
                int ra;
                if (!rankByUserId.TryGetValue(a.UserId, out ra)) ra = int.MaxValue;
                int rb;
                if (!rankByUserId.TryGetValue(b.UserId, out rb)) rb = int.MaxValue;
                int cmp = ra.CompareTo(rb);
                if (cmp != 0) return cmp;
                cmp = a.LaunchOrder.CompareTo(b.LaunchOrder);
                if (cmp != 0) return cmp;
                return a.Pid.CompareTo(b.Pid);
            });

            List<int> pids = new List<int>(list.Count);
            for (int i = 0; i < list.Count; i++)
                pids.Add(list[i].Pid);
            return pids;
        }

        public List<int> GetActiveSessionPids()
        {
            List<int> pids = new List<int>();
            lock (sync)
            {
                foreach (TrackedSession s in sessions)
                {
                    if (s.Active && !s.LaunchPending && s.Pid > 0)
                        pids.Add(s.Pid);
                }
            }
            return pids;
        }

        public void PrunePidMap(ICollection<int> alivePids)
        {
            if (alivePids == null) return;
            HashSet<int> alive = new HashSet<int>(alivePids);
            lock (sync)
            {
                List<int> dead = null;
                foreach (int pid in pidToAccount.Keys)
                {
                    if (!alive.Contains(pid))
                    {
                        if (dead == null) dead = new List<int>();
                        dead.Add(pid);
                    }
                }
                if (dead != null)
                {
                    for (int i = 0; i < dead.Count; i++)
                        pidToAccount.Remove(dead[i]);
                }
            }
        }

        public void GetAccountBadge(long userId, out string label, out int kind)
        {
            lock (sync)
            {
                foreach (TrackedSession s in sessions)
                {
                    if (s.Account != null && s.Account.UserId == userId)
                    {
                        if (s.Active && s.LaunchPending)
                        {
                            label = s.RejoinCount > 0 ? ("Rejoin #" + s.RejoinCount) : "รอคิว";
                            kind = 2; // amber
                            return;
                        }
                        if (s.Active)
                        {
                            label = s.Pid > 0 ? ("PID " + s.Pid) : "กำลังเล่น";
                            kind = 1; // green
                            return;
                        }
                        label = "หยุด/หลุด";
                        kind = 3; // red
                        return;
                    }
                }
            }
            label = "พร้อมเปิด";
            kind = 0; // neutral
        }

        public string GetAccountNote(long userId)
        {
            lock (sync)
            {
                foreach (TrackedSession s in sessions)
                {
                    if (s.Account != null && s.Account.UserId == userId)
                        return s.LastNote;
                }
            }
            return null;
        }

        public void Start() { worker.Start(); }

        public void EnqueueLaunch(List<RobloxAccount> accounts, LaunchTargetSpec target)
        {
            if (accounts == null || accounts.Count == 0 || target == null) return;
            lock (sync)
            {
                DateTime now = DateTime.UtcNow;
                int added = 0;
                foreach (RobloxAccount acc in accounts)
                {
                    if (acc == null || string.IsNullOrEmpty(acc.Cookie)) continue;
                    // Replace any old session for the same UserId
                    for (int i = sessions.Count - 1; i >= 0; i--)
                    {
                        if (sessions[i].Account.UserId == acc.UserId) sessions.RemoveAt(i);
                    }
                    TrackedSession ts = new TrackedSession();
                    ts.Generation = currentGeneration;
                    ts.Account = acc;
                    ts.Target = target.Clone();
                    ts.Active = true;
                    ts.LaunchPending = true;
                    ts.NextRetryUtc = now;
                    ts.LastNote = "รอคิวเปิดเกม...";
                    sessions.Add(ts);
                    added++;
                }
                if (added > 0)
                {
                    if (!batchHasPending) batchLaunchedAny = false;
                    batchHasPending = true;
                }
                queueActive = sessions.Count > 0;
                status = "เข้าคิวเปิดเกม " + accounts.Count + " บัญชี...";
            }
            wakeEvent.Set();
        }

        public void StopAllSessions()
        {
            lock (sync)
            {
                currentGeneration++;
                foreach (TrackedSession s in sessions)
                {
                    s.Active = false;
                    s.LaunchPending = false;
                }
                sessions.Clear();
                claimedLogs.Clear();
                batchHasPending = false;
                batchLaunchedAny = false;
                queueActive = false;
                status = "หยุดคิวและ Auto-Rejoin แล้ว";
            }
            wakeEvent.Set();
        }

        public void Dispose()
        {
            StopAllSessions();
            stopEvent.Set();
            bool exited = true;
            try
            {
                if (worker.IsAlive) exited = worker.Join(4000);
            }
            catch { }
            if (exited)
            {
                try { stopEvent.Close(); } catch { }
                try { wakeEvent.Close(); } catch { }
            }
        }

        // ------------------------------------------------------------------
        void Run()
        {
            while (true)
            {
                try { Tick(); }
                catch (Exception ex) { status = "ข้อผิดพลาดตัวเปิดเกม: " + ex.Message; }
                if (WaitHandle.WaitAny(new WaitHandle[] { stopEvent, wakeEvent }, 1500) == 0) break;
            }
        }

        void Tick()
        {
            DateTime now = DateTime.UtcNow;
            TrackedSession nextToLaunch = null;
            List<TrackedSession> activeMonitor = new List<TrackedSession>();

            lock (sync)
            {
                bool anyPending = false;
                foreach (TrackedSession s in sessions)
                {
                    if (!s.Active) continue;
                    if (s.LaunchPending)
                    {
                        anyPending = true;
                        if (nextToLaunch == null && now >= s.NextRetryUtc && now >= nextLaunchAllowedUtc)
                            nextToLaunch = s;
                    }
                    else if (s.Pid > 0)
                    {
                        activeMonitor.Add(s);
                    }
                }
                queueActive = anyPending;
            }

            // 1) Process one pending launch per turn so launches stay cleanly staggered
            if (nextToLaunch != null)
            {
                LaunchOneSession(nextToLaunch);
            }

            // 2) Monitor running tracked sessions for disconnects / Auto-Rejoin
            bool rejoinOn = autoRejoin;
            foreach (TrackedSession s in activeMonitor)
            {
                if (stopEvent.WaitOne(0)) break;
                MonitorSession(s, rejoinOn, now);
            }

            UpdateSummaryStatus();
        }

        void LaunchOneSession(TrackedSession s)
        {
            int gen = s.Generation;
            if (stopEvent.WaitOne(0)) return;
            lock (sync) { if (!s.Active || gen != currentGeneration) return; }
            status = "กำลังเตรียมเปิดเกมให้ " + s.Account.DisplayLabel() + "...";

            LaunchTargetSpec spec = s.Target;
            if (spec.IsVip && string.IsNullOrEmpty(spec.AccessCode))
            {
                string vipErr;
                if (!RobloxServerResolver.ResolveVipTarget(spec, s.Account.Cookie, out vipErr))
                {
                    bool batchDone;
                    lock (sync)
                    {
                        s.LaunchPending = false;
                        s.Active = false;
                        s.LastNote = vipErr;
                        batchDone = CheckBatchCompletedLocked();
                    }
                    status = "เปิด VIP ไม่สำเร็จ (" + s.Account.DisplayLabel() + "): " + vipErr;
                    if (batchDone) RaiseLaunchBatchCompleted();
                    return;
                }
                // Share resolved PlaceId/LinkCode/AccessCode with sibling queued VIP sessions
                lock (sync)
                {
                    foreach (TrackedSession other in sessions)
                    {
                        if (other.Active && other.Target.IsVip && other.Target.RawInput == spec.RawInput)
                        {
                            other.Target.PlaceId = spec.PlaceId;
                            other.Target.LinkCode = spec.LinkCode;
                            other.Target.AccessCode = spec.AccessCode;
                        }
                    }
                }
            }

            string ticket, ticketErr;
            if (!RobloxServerResolver.FetchAuthTicket(s.Account.Cookie, spec.PlaceId, out ticket, out ticketErr))
            {
                bool batchDone;
                lock (sync)
                {
                    s.LaunchPending = false;
                    s.Active = false;
                    s.LastNote = ticketErr;
                    batchDone = CheckBatchCompletedLocked();
                }
                status = s.Account.DisplayLabel() + ": " + ticketErr;
                if (batchDone) RaiseLaunchBatchCompleted();
                return;
            }

            lock (sync)
            {
                if (!s.Active || gen != currentGeneration || stopEvent.WaitOne(0)) return;
            }

            long unixMs = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds;
            long btid = unixMs * 1000L + Interlocked.Increment(ref btCounter) % 1000L;
            string launcherUrl = RobloxServerResolver.BuildPlaceLauncherUrl(spec, btid);
            string uri = RobloxServerResolver.BuildLaunchUri(ticket, unixMs, launcherUrl, btid);

            string exePath = FindRobloxPlayerExecutable();
            int pid = 0;
            try
            {
                Process proc;
                if (!string.IsNullOrEmpty(exePath))
                {
                    ProcessStartInfo psi = new ProcessStartInfo();
                    psi.FileName = exePath;
                    psi.Arguments = uri;
                    psi.UseShellExecute = false;
                    proc = Process.Start(psi);
                }
                else
                {
                    ProcessStartInfo psi = new ProcessStartInfo();
                    psi.FileName = uri;
                    psi.UseShellExecute = true;
                    proc = Process.Start(psi);
                }
                if (proc != null)
                {
                    try { pid = proc.Id; } catch { }
                    proc.Dispose();
                }
            }
            catch (Exception ex)
            {
                bool batchDone;
                lock (sync)
                {
                    s.LaunchPending = false;
                    s.Active = false;
                    s.LastNote = "เปิด RobloxPlayerBeta.exe ไม่สำเร็จ: " + ex.Message;
                    batchDone = CheckBatchCompletedLocked();
                }
                if (batchDone) RaiseLaunchBatchCompleted();
                return;
            }

            DateTime launchedAt = DateTime.UtcNow;
            LaunchedAccountInfo launchedInfo = null;
            bool completedBatch = false;
            lock (sync)
            {
                s.Pid = pid;
                s.BrowserTrackerId = btid;
                s.LaunchTimeUtc = launchedAt;
                s.LogFilePath = null;
                s.Connected = false;
                s.LaunchPending = false;
                s.LastNote = "เปิดแล้ว (PID " + pid + ")";
                nextLaunchAllowedUtc = launchedAt.AddSeconds(staggerSeconds);
                if (pid > 0 && s.Account != null)
                {
                    launchSequence++;
                    launchedInfo = new LaunchedAccountInfo(pid, s.Account, launchSequence, launchedAt);
                    pidToAccount[pid] = launchedInfo;
                    if (batchHasPending) batchLaunchedAny = true;
                }
                completedBatch = CheckBatchCompletedLocked();
            }
            if (launchedInfo != null) RaiseProcessLaunched(pid, launchedInfo);
            if (completedBatch) RaiseLaunchBatchCompleted();
        }

        void MonitorSession(TrackedSession s, bool rejoinOn, DateTime now)
        {
            if (string.IsNullOrEmpty(s.LogFilePath))
                TryMatchLogFile(s);

            bool alive = IsProcessAlive(s.Pid);
            LogInspectionResult logRes = !string.IsNullOrEmpty(s.LogFilePath)
                ? RobloxLogAnalyzer.InspectLogText(RobloxLogAnalyzer.ReadAllShared(s.LogFilePath))
                : new LogInspectionResult();

            if (logRes.Connected)
            {
                s.Connected = true;
                s.ConsecutiveRapidFailures = 0;
            }

            if (logRes.Action == DisconnectAction.StopManualExit ||
                logRes.Action == DisconnectAction.StopJoinedElsewhere ||
                logRes.Action == DisconnectAction.StopNoAccess)
            {
                lock (sync)
                {
                    if (!alive && s.Pid > 0) pidToAccount.Remove(s.Pid);
                    s.Active = false;
                    s.LastNote = logRes.Reason;
                }
                return;
            }

            if (logRes.Action == DisconnectAction.Rejoin)
            {
                if (!rejoinOn)
                {
                    lock (sync)
                    {
                        if (!alive && s.Pid > 0) pidToAccount.Remove(s.Pid);
                        s.Active = false;
                        s.LastNote = logRes.Reason;
                    }
                    return;
                }
                if (alive) TerminateStalePid(s.Pid);
                ScheduleRejoin(s, logRes.Reason, now);
                return;
            }

            if (!alive)
            {
                // Give Roblox a brief moment to flush final log lines before checking shutDown/errors.
                Thread.Sleep(1200);
                if (string.IsNullOrEmpty(s.LogFilePath)) TryMatchLogFile(s);
                if (!string.IsNullOrEmpty(s.LogFilePath))
                    logRes = RobloxLogAnalyzer.InspectLogText(RobloxLogAnalyzer.ReadAllShared(s.LogFilePath));

                if (logRes.Action == DisconnectAction.StopManualExit ||
                    logRes.Action == DisconnectAction.StopJoinedElsewhere ||
                    logRes.Action == DisconnectAction.StopNoAccess)
                {
                    lock (sync)
                    {
                        if (s.Pid > 0) pidToAccount.Remove(s.Pid);
                        s.Active = false;
                        s.LastNote = logRes.Reason;
                    }
                    return;
                }

                if (!rejoinOn)
                {
                    lock (sync)
                    {
                        if (s.Pid > 0) pidToAccount.Remove(s.Pid);
                        s.Active = false;
                        s.LastNote = "เกมปิดตัวลง";
                    }
                    return;
                }
                ScheduleRejoin(s, "เกมปิดตัวกะทันหัน (Rejoin อัตโนมัติ)", now);
            }
        }

        void ScheduleRejoin(TrackedSession s, string reason, DateTime now)
        {
            lock (sync)
            {
                if (s.Pid > 0) pidToAccount.Remove(s.Pid);
                if (!s.Active || s.Generation != currentGeneration) return;
                if (!s.Connected) s.ConsecutiveRapidFailures++;
                else s.ConsecutiveRapidFailures = 0;

                if (s.ConsecutiveRapidFailures >= 3)
                {
                    s.Active = false;
                    s.LaunchPending = false;
                    s.LastNote = "หยุด Auto-Rejoin: เข้าไม่ได้ติดกัน 3 ครั้ง (" + reason + ")";
                    return;
                }

                s.Pid = 0;
                s.LogFilePath = null;
                s.RejoinCount++;
                s.LaunchPending = true;
                s.NextRetryUtc = now.AddSeconds(10);
                s.LastNote = reason + " (ครั้งที่ " + s.RejoinCount + ")";
            }
        }

        bool CheckBatchCompletedLocked()
        {
            if (!batchHasPending) return false;
            foreach (TrackedSession ts in sessions)
            {
                if (ts.Active && ts.LaunchPending) return false;
            }
            batchHasPending = false;
            if (!batchLaunchedAny) return false;
            batchLaunchedAny = false;
            completedBatchCount++;
            return true;
        }

        void RaiseProcessLaunched(int pid, LaunchedAccountInfo info)
        {
            Action<int, LaunchedAccountInfo> handler = ProcessLaunched;
            if (handler != null)
            {
                try { handler(pid, info); } catch { }
            }
        }

        void RaiseLaunchBatchCompleted()
        {
            Action handler = LaunchBatchCompleted;
            if (handler != null)
            {
                try { handler(); } catch { }
            }
        }

        void TryMatchLogFile(TrackedSession s)
        {
            try
            {
                string logDir = Path.Combine(
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Roblox"),
                    "logs");
                if (!Directory.Exists(logDir)) return;

                string[] files = Directory.GetFiles(logDir, "*_Player_*.log");
                Array.Sort(files, delegate(string a, string b)
                {
                    return File.GetLastWriteTimeUtc(b).CompareTo(File.GetLastWriteTimeUtc(a));
                });

                DateTime minTime = s.LaunchTimeUtc.AddSeconds(-2);
                int checkedCount = 0;
                foreach (string f in files)
                {
                    if (f.IndexOf("CrashHandler", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    if (checkedCount++ >= 12) break;
                    if (File.GetLastWriteTimeUtc(f) < minTime) break;
                    lock (sync) { if (claimedLogs.Contains(f)) continue; }

                    string content = RobloxLogAnalyzer.ReadAllShared(f);
                    if (string.IsNullOrEmpty(content)) continue;
                    // Ignore headless TrayMode background logs
                    if (content.IndexOf("AppState/TrayMode", StringComparison.OrdinalIgnoreCase) >= 0) continue;

                    long btid = RobloxLogAnalyzer.ExtractBrowserId(content);
                    long uid = RobloxLogAnalyzer.ExtractUserId(content);
                    bool btidMatch = RobloxLogAnalyzer.ContainsBrowserId(content, s.BrowserTrackerId) ||
                                     (btid > 0 && btid == s.BrowserTrackerId);
                    bool uidMatch = uid > 0 && uid == s.Account.UserId &&
                                    (btid == 0 || btid == s.BrowserTrackerId);
                    if (btidMatch || uidMatch)
                    {
                        lock (sync)
                        {
                            s.LogFilePath = f;
                            claimedLogs.Add(f);
                        }
                        return;
                    }
                }
            }
            catch { }
        }

        void UpdateSummaryStatus()
        {
            lock (sync)
            {
                if (sessions.Count == 0) return;

                int pending = 0, running = 0, stopped = 0, rejoins = 0;
                string latestNote = null;
                foreach (TrackedSession s in sessions)
                {
                    if (s.Active && s.LaunchPending) pending++;
                    else if (s.Active) running++;
                    else stopped++;
                    rejoins += s.RejoinCount;
                    if (!string.IsNullOrEmpty(s.LastNote))
                        latestNote = s.Account.DisplayLabel() + ": " + s.LastNote;
                }

                string head = "สถานะตัวเปิดเกม: กำลังเล่น " + running + " จอ";
                if (pending > 0) head += " • รอคิว " + pending;
                if (stopped > 0) head += " • หยุด " + stopped;
                if (rejoins > 0) head += " • Rejoin แล้ว " + rejoins + " ครั้ง";
                status = latestNote != null ? (head + "\n" + latestNote) : head;
            }
        }

        public static string FindRobloxPlayerExecutable()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\ROBLOX Corporation\Environments\roblox-player"))
                {
                    if (k != null)
                    {
                        string exe = Convert.ToString(k.GetValue("clientExe"));
                        if (!string.IsNullOrEmpty(exe) && File.Exists(exe)) return exe;
                    }
                }
            }
            catch { }

            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Classes\roblox-player\shell\open\command"))
                {
                    if (k != null)
                    {
                        string cmd = Convert.ToString(k.GetValue(null));
                        if (!string.IsNullOrEmpty(cmd))
                        {
                            cmd = cmd.Trim();
                            if (cmd.StartsWith("\""))
                            {
                                int end = cmd.IndexOf('"', 1);
                                if (end > 1)
                                {
                                    string path = cmd.Substring(1, end - 1);
                                    if (File.Exists(path)) return path;
                                }
                            }
                        }
                    }
                }
            }
            catch { }

            return null;
        }

        static bool IsProcessAlive(int pid)
        {
            if (pid <= 0) return false;
            try
            {
                using (Process p = Process.GetProcessById(pid))
                {
                    return !p.HasExited;
                }
            }
            catch
            {
                return false;
            }
        }

        static void TerminateStalePid(int pid)
        {
            if (pid <= 0) return;
            try
            {
                using (Process p = Process.GetProcessById(pid))
                {
                    if (!p.HasExited)
                    {
                        try { p.CloseMainWindow(); } catch { }
                        if (!p.WaitForExit(1500))
                        {
                            p.Kill();
                            p.WaitForExit(2000);
                        }
                    }
                }
            }
            catch { }
        }
    }
}
