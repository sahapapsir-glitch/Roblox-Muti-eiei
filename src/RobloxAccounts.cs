// RobloxAccounts.cs - ระบบล็อกอิน Roblox ในแอป (Edge CDP) + จัดเก็บบัญชีแบบเข้ารหัส DPAPI
// Zero-NuGet, C# 5 compatible (.NET Framework 4.x csc.exe). Never logs or writes plaintext cookies.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace RobloxMulti
{
    internal sealed class RobloxAccount
    {
        public long UserId { get; set; }
        public string Username { get; set; }
        public string DisplayName { get; set; }
        public string Cookie { get; set; }
        public bool Checked { get; set; }
        public long AddedUtcTicks { get; set; }
        public long LastValidatedUtcTicks { get; set; }

        public string DisplayLabel()
        {
            string dn = DisplayName ?? "";
            string un = Username ?? "";
            if (string.IsNullOrEmpty(dn) || string.Equals(dn, un, StringComparison.OrdinalIgnoreCase))
                return string.IsNullOrEmpty(un) ? ("ID: " + UserId) : un;
            return dn + " (@" + un + ")";
        }
    }

    internal sealed class AccountStore
    {
        sealed class StoreEnvelope
        {
            public int Version { get; set; }
            public List<RobloxAccount> Accounts { get; set; }
        }

        readonly string filePath;
        readonly JavaScriptSerializer json = new JavaScriptSerializer();

        public AccountStore()
            : this(DefaultStorePath)
        {
        }

        internal AccountStore(string filePath)
        {
            this.filePath = filePath;
            this.json.MaxJsonLength = 8 * 1024 * 1024;
        }

        public static string DefaultStorePath
        {
            get
            {
                string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                return Path.Combine(Path.Combine(local, "RobloxMulti"), "accounts.dat");
            }
        }

        public List<RobloxAccount> Load(out string error)
        {
            error = null;
            List<RobloxAccount> list = new List<RobloxAccount>();
            if (!File.Exists(filePath)) return list;

            try
            {
                byte[] encrypted = File.ReadAllBytes(filePath);
                if (encrypted == null || encrypted.Length == 0) return list;

                byte[] plain = ProtectedData.Unprotect(encrypted, null, DataProtectionScope.CurrentUser);
                string text = Encoding.UTF8.GetString(plain);
                Array.Clear(plain, 0, plain.Length);

                StoreEnvelope env = json.Deserialize<StoreEnvelope>(text);
                if (env != null && env.Accounts != null)
                {
                    foreach (RobloxAccount a in env.Accounts)
                    {
                        if (a != null && a.UserId > 0 && !string.IsNullOrEmpty(a.Cookie))
                            list.Add(a);
                    }
                }
                return list;
            }
            catch (Exception ex)
            {
                error = "โหลดข้อมูลบัญชีที่บันทึกไว้ไม่สำเร็จ: " + ex.Message;
                return new List<RobloxAccount>();
            }
        }

        public bool Save(List<RobloxAccount> accounts, out string error)
        {
            error = null;
            try
            {
                string dir = Path.GetDirectoryName(filePath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    Directory.CreateDirectory(dir);

                StoreEnvelope env = new StoreEnvelope();
                env.Version = 1;
                env.Accounts = accounts ?? new List<RobloxAccount>();
                string text = json.Serialize(env);
                byte[] plain = Encoding.UTF8.GetBytes(text);
                byte[] encrypted = ProtectedData.Protect(plain, null, DataProtectionScope.CurrentUser);
                Array.Clear(plain, 0, plain.Length);

                string tmp = filePath + ".tmp";
                File.WriteAllBytes(tmp, encrypted);
                if (File.Exists(filePath)) File.Delete(filePath);
                File.Move(tmp, filePath);
                return true;
            }
            catch (Exception ex)
            {
                error = "บันทึกข้อมูลบัญชีไม่สำเร็จ: " + ex.Message;
                return false;
            }
        }

        public static void UpsertAccount(List<RobloxAccount> list, RobloxAccount incoming)
        {
            if (list == null || incoming == null) return;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].UserId == incoming.UserId)
                {
                    incoming.Checked = list[i].Checked;
                    incoming.AddedUtcTicks = list[i].AddedUtcTicks > 0 ? list[i].AddedUtcTicks : incoming.AddedUtcTicks;
                    list[i] = incoming;
                    return;
                }
            }
            list.Add(incoming);
        }
    }

    internal sealed class HttpResult
    {
        public int StatusCode;
        public string Body;
        public WebHeaderCollection Headers;
        public string Error;
    }

    internal static class RobloxHttp
    {
        const string BrowserUserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

        static RobloxHttp()
        {
            EnsureTls12();
        }

        public static void EnsureTls12()
        {
            try
            {
                // 3072 = TLS 1.2, 768 = TLS 1.1 (casts avoid .NET 4.0 reference assembly gaps)
                ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072 | (SecurityProtocolType)768 | SecurityProtocolType.Tls;
            }
            catch { }
        }

        public static string CleanCookieValue(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            string s = raw.Trim();
            if (s.StartsWith(".ROBLOSECURITY=", StringComparison.OrdinalIgnoreCase))
                s = s.Substring(".ROBLOSECURITY=".Length).Trim();
            if (s.EndsWith(";")) s = s.Substring(0, s.Length - 1).Trim();
            return s;
        }

        public static HttpResult Send(
            string method,
            string url,
            string robloSecurityCookie,
            string jsonBody,
            Dictionary<string, string> extraHeaders,
            int timeoutMs)
        {
            EnsureTls12();
            HttpResult res = new HttpResult();
            res.Headers = new WebHeaderCollection();
            try
            {
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                req.Method = method;
                req.Timeout = timeoutMs;
                req.ReadWriteTimeout = timeoutMs;
                req.AllowAutoRedirect = true;
                req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
                req.UserAgent = BrowserUserAgent;
                req.Accept = "application/json, text/plain, */*";

                if (!string.IsNullOrEmpty(robloSecurityCookie))
                    req.Headers.Add("Cookie", ".ROBLOSECURITY=" + robloSecurityCookie);

                if (extraHeaders != null)
                {
                    foreach (KeyValuePair<string, string> kv in extraHeaders)
                    {
                        if (string.Equals(kv.Key, "Referer", StringComparison.OrdinalIgnoreCase))
                            req.Referer = kv.Value;
                        else if (string.Equals(kv.Key, "Content-Type", StringComparison.OrdinalIgnoreCase))
                            req.ContentType = kv.Value;
                        else
                            req.Headers[kv.Key] = kv.Value;
                    }
                }

                if (string.Equals(method, "POST", StringComparison.OrdinalIgnoreCase))
                {
                    if (jsonBody == null)
                    {
                        req.ContentLength = 0;
                    }
                    else
                    {
                        if (string.IsNullOrEmpty(req.ContentType))
                            req.ContentType = "application/json";
                        byte[] bytes = Encoding.UTF8.GetBytes(jsonBody);
                        req.ContentLength = bytes.Length;
                        using (Stream s = req.GetRequestStream())
                        {
                            s.Write(bytes, 0, bytes.Length);
                        }
                    }
                }

                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                {
                    res.StatusCode = (int)resp.StatusCode;
                    res.Headers = resp.Headers;
                    res.Body = ReadResponseBody(resp);
                    return res;
                }
            }
            catch (WebException wex)
            {
                HttpWebResponse errResp = wex.Response as HttpWebResponse;
                if (errResp != null)
                {
                    try
                    {
                        res.StatusCode = (int)errResp.StatusCode;
                        res.Headers = errResp.Headers;
                        res.Body = ReadResponseBody(errResp);
                    }
                    finally { errResp.Close(); }
                    return res;
                }
                res.Error = wex.Message;
                return res;
            }
            catch (Exception ex)
            {
                res.Error = ex.Message;
                return res;
            }
        }

        public static HttpResult SendWithCsrf(
            string method,
            string url,
            string robloSecurityCookie,
            string jsonBody,
            Dictionary<string, string> extraHeaders,
            int timeoutMs)
        {
            Dictionary<string, string> headers = extraHeaders != null
                ? new Dictionary<string, string>(extraHeaders, StringComparer.OrdinalIgnoreCase)
                : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            HttpResult first = Send(method, url, robloSecurityCookie, jsonBody, headers, timeoutMs);
            if (first.StatusCode == 403 && first.Headers != null)
            {
                string csrf = first.Headers["x-csrf-token"];
                if (!string.IsNullOrEmpty(csrf))
                {
                    headers["X-CSRF-TOKEN"] = csrf;
                    return Send(method, url, robloSecurityCookie, jsonBody, headers, timeoutMs);
                }
            }
            return first;
        }

        static string ReadResponseBody(HttpWebResponse resp)
        {
            using (Stream s = resp.GetResponseStream())
            {
                if (s == null) return "";
                using (StreamReader sr = new StreamReader(s, Encoding.UTF8))
                {
                    return sr.ReadToEnd();
                }
            }
        }

        public static bool ValidateCookie(string rawCookie, out RobloxAccount account, out string error)
        {
            account = null;
            error = null;
            string clean = CleanCookieValue(rawCookie);
            if (string.IsNullOrEmpty(clean))
            {
                error = "กรุณาใส่ค่า Cookie (.ROBLOSECURITY)";
                return false;
            }

            HttpResult r = Send("GET", "https://users.roblox.com/v1/users/authenticated", clean, null, null, 15000);
            if (!string.IsNullOrEmpty(r.Error))
            {
                error = "เชื่อมต่อ Roblox ไม่สำเร็จ: " + r.Error;
                return false;
            }
            if (r.StatusCode == 401)
            {
                error = "Cookie ไม่ถูกต้องหรือหมดอายุแล้ว (HTTP 401)";
                return false;
            }
            if (r.StatusCode < 200 || r.StatusCode >= 300)
            {
                error = "ตรวจสอบบัญชีไม่สำเร็จ (HTTP " + r.StatusCode + ")";
                return false;
            }

            try
            {
                JavaScriptSerializer js = new JavaScriptSerializer();
                Dictionary<string, object> obj = js.Deserialize<Dictionary<string, object>>(r.Body);
                if (obj == null || !obj.ContainsKey("id") || !obj.ContainsKey("name"))
                {
                    error = "รูปแบบข้อมูลผู้ใช้จาก Roblox ไม่ถูกต้อง";
                    return false;
                }

                RobloxAccount acc = new RobloxAccount();
                acc.UserId = Convert.ToInt64(obj["id"]);
                acc.Username = Convert.ToString(obj["name"]);
                acc.DisplayName = obj.ContainsKey("displayName") ? Convert.ToString(obj["displayName"]) : acc.Username;
                acc.Cookie = clean;
                acc.Checked = true;
                long nowTicks = DateTime.UtcNow.Ticks;
                acc.AddedUtcTicks = nowTicks;
                acc.LastValidatedUtcTicks = nowTicks;
                account = acc;
                return true;
            }
            catch (Exception ex)
            {
                error = "อ่านข้อมูลผู้ใช้ไม่สำเร็จ: " + ex.Message;
                return false;
            }
        }
    }

    internal sealed class EdgeLoginSession
    {
        public static string FindEdgeExecutable()
        {
            string[] regPaths = new string[]
            {
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\msedge.exe"
            };
            foreach (RegistryHive hive in new RegistryHive[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
            {
                try
                {
                    using (RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64))
                    using (RegistryKey k = baseKey.OpenSubKey(regPaths[0]))
                    {
                        if (k != null)
                        {
                            string val = Convert.ToString(k.GetValue(null));
                            if (!string.IsNullOrEmpty(val) && File.Exists(val)) return val;
                        }
                    }
                }
                catch { }
            }

            string pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string[] candidates = new string[]
            {
                Path.Combine(pf86, @"Microsoft\Edge\Application\msedge.exe"),
                Path.Combine(pf, @"Microsoft\Edge\Application\msedge.exe"),
                Path.Combine(local, @"Microsoft\Edge\Application\msedge.exe")
            };
            foreach (string c in candidates)
            {
                if (!string.IsNullOrEmpty(c) && File.Exists(c)) return c;
            }
            return null;
        }

        public static bool RunInteractiveLogin(
            ManualResetEvent cancelEvent,
            Action<string> progressCallback,
            out RobloxAccount account,
            out string error)
        {
            account = null;
            error = null;

            string edgePath = FindEdgeExecutable();
            if (string.IsNullOrEmpty(edgePath))
            {
                error = "ไม่พบ Microsoft Edge (msedge.exe) บนเครื่องนี้\nกรุณาใช้ปุ่ม \"+ ใส่ Cookie\" แทน";
                return false;
            }

            int port = PickFreeLoopbackPort();
            string tempDir = Path.Combine(Path.GetTempPath(), "RobloxMulti_Edge_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);

            Process edgeProc = null;
            ClientWebSocket ws = null;
            try
            {
                if (progressCallback != null) progressCallback("กำลังเปิดหน้าต่างล็อกอิน Edge...");
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = edgePath;
                psi.Arguments = string.Format(
                    "--app=https://www.roblox.com/login --user-data-dir=\"{0}\" --remote-debugging-port={1} --remote-debugging-address=127.0.0.1 --no-first-run --no-default-browser-check",
                    tempDir, port);
                psi.UseShellExecute = false;
                edgeProc = Process.Start(psi);

                string wsUrl = WaitForDebuggerUrl(port, edgeProc, cancelEvent);
                if (cancelEvent != null && cancelEvent.WaitOne(0))
                {
                    error = "ยกเลิกการล็อกอินแล้ว";
                    return false;
                }
                if (string.IsNullOrEmpty(wsUrl))
                {
                    error = "หน้าต่าง Edge ถูกปิดหรือเชื่อมต่อ Debug Port ไม่สำเร็จ\n(ถ้ามีปัญหา กรุณาลองใช้ปุ่ม \"+ ใส่ Cookie\")";
                    return false;
                }

                ws = new ClientWebSocket();
                using (CancellationTokenSource ctsConnect = new CancellationTokenSource(8000))
                {
                    ws.ConnectAsync(new Uri(wsUrl), ctsConnect.Token).GetAwaiter().GetResult();
                }

                if (progressCallback != null) progressCallback("กรุณาล็อกอิน Roblox ในหน้าต่างที่เปิดขึ้นมา (รองรับ CAPTCHA / 2FA / QR)...");

                int cmdId = 1;
                JavaScriptSerializer js = new JavaScriptSerializer();
                js.MaxJsonLength = 8 * 1024 * 1024;

                while (true)
                {
                    if (cancelEvent != null && cancelEvent.WaitOne(700))
                    {
                        error = "ยกเลิกการล็อกอินแล้ว";
                        return false;
                    }
                    if (ws.State != WebSocketState.Open)
                    {
                        error = "หน้าต่าง Edge ถูกปิดก่อนล็อกอินเสร็จ";
                        return false;
                    }

                    string reply;
                    try
                    {
                        reply = SendCdpCommand(ws, cmdId++, "Storage.getCookies", 5000);
                    }
                    catch
                    {
                        error = "หน้าต่าง Edge ถูกปิดก่อนล็อกอินเสร็จ";
                        return false;
                    }

                    string foundCookie = ExtractRoblosecurity(js, reply);
                    if (!string.IsNullOrEmpty(foundCookie))
                    {
                        if (progressCallback != null) progressCallback("พบบัญชีแล้ว กำลังตรวจสอบสิทธิ์...");
                        string valErr;
                        RobloxAccount verified;
                        if (RobloxHttp.ValidateCookie(foundCookie, out verified, out valErr))
                        {
                            account = verified;
                            TryCloseBrowserGracefully(ws);
                            return true;
                        }
                    }

                    // Double-check Edge hasn't closed silently
                    if (!IsDebugPortAlive(port))
                    {
                        error = "หน้าต่าง Edge ถูกปิดก่อนล็อกอินเสร็จ";
                        return false;
                    }
                }
            }
            catch (Exception ex)
            {
                error = "เกิดข้อผิดพลาดขณะล็อกอินผ่าน Edge: " + ex.Message;
                return false;
            }
            finally
            {
                if (ws != null)
                {
                    TryCloseBrowserGracefully(ws);
                    try { ws.Dispose(); } catch { }
                }
                CleanupEdgeProcessAndTempDir(edgeProc, tempDir);
            }
        }

        static int PickFreeLoopbackPort()
        {
            TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            try
            {
                return ((IPEndPoint)listener.LocalEndpoint).Port;
            }
            finally
            {
                listener.Stop();
            }
        }

        static string WaitForDebuggerUrl(int port, Process edgeProc, ManualResetEvent cancelEvent)
        {
            JavaScriptSerializer js = new JavaScriptSerializer();
            string url = "http://127.0.0.1:" + port + "/json/version";
            for (int i = 0; i < 50; i++)
            {
                if (cancelEvent != null && cancelEvent.WaitOne(0)) return null;
                if (edgeProc != null && edgeProc.HasExited && i > 8 && !IsDebugPortAlive(port)) return null;

                HttpResult r = RobloxHttp.Send("GET", url, null, null, null, 1500);
                if (r.StatusCode == 200 && !string.IsNullOrEmpty(r.Body))
                {
                    try
                    {
                        Dictionary<string, object> d = js.Deserialize<Dictionary<string, object>>(r.Body);
                        if (d != null && d.ContainsKey("webSocketDebuggerUrl"))
                            return Convert.ToString(d["webSocketDebuggerUrl"]);
                    }
                    catch { }
                }
                Thread.Sleep(300);
            }
            return null;
        }

        static bool IsDebugPortAlive(int port)
        {
            HttpResult r = RobloxHttp.Send("GET", "http://127.0.0.1:" + port + "/json/version", null, null, null, 1000);
            return r.StatusCode == 200;
        }

        static string SendCdpCommand(ClientWebSocket ws, int id, string method, int timeoutMs)
        {
            string payload = "{\"id\":" + id + ",\"method\":\"" + method + "\"}";
            byte[] outBytes = Encoding.UTF8.GetBytes(payload);
            using (CancellationTokenSource cts = new CancellationTokenSource(timeoutMs))
            {
                ws.SendAsync(new ArraySegment<byte>(outBytes), WebSocketMessageType.Text, true, cts.Token).GetAwaiter().GetResult();

                byte[] buf = new byte[16384];
                while (true)
                {
                    using (MemoryStream ms = new MemoryStream())
                    {
                        WebSocketReceiveResult rec;
                        do
                        {
                            rec = ws.ReceiveAsync(new ArraySegment<byte>(buf), cts.Token).GetAwaiter().GetResult();
                            if (rec.MessageType == WebSocketMessageType.Close)
                                throw new IOException("WebSocket closed");
                            if (rec.Count > 0) ms.Write(buf, 0, rec.Count);
                        }
                        while (!rec.EndOfMessage);

                        string msg = Encoding.UTF8.GetString(ms.ToArray());
                        // Skip async CDP events if any arrive before our command response
                        if (msg.IndexOf("\"id\":" + id, StringComparison.Ordinal) >= 0 ||
                            msg.IndexOf("\"id\": " + id, StringComparison.Ordinal) >= 0)
                        {
                            return msg;
                        }
                    }
                }
            }
        }

        static string ExtractRoblosecurity(JavaScriptSerializer js, string jsonReply)
        {
            if (string.IsNullOrEmpty(jsonReply)) return null;
            try
            {
                Dictionary<string, object> root = js.Deserialize<Dictionary<string, object>>(jsonReply);
                if (root == null || !root.ContainsKey("result")) return null;
                Dictionary<string, object> result = root["result"] as Dictionary<string, object>;
                if (result == null || !result.ContainsKey("cookies")) return null;
                object[] cookies = result["cookies"] as object[];
                if (cookies == null) return null;

                foreach (object item in cookies)
                {
                    Dictionary<string, object> c = item as Dictionary<string, object>;
                    if (c == null) continue;
                    string name = c.ContainsKey("name") ? Convert.ToString(c["name"]) : "";
                    string domain = c.ContainsKey("domain") ? Convert.ToString(c["domain"]) : "";
                    string value = c.ContainsKey("value") ? Convert.ToString(c["value"]) : "";
                    if (name == ".ROBLOSECURITY" &&
                        domain.IndexOf("roblox.com", StringComparison.OrdinalIgnoreCase) >= 0 &&
                        !string.IsNullOrEmpty(value))
                    {
                        return value;
                    }
                }
            }
            catch { }
            return null;
        }

        static void TryCloseBrowserGracefully(ClientWebSocket ws)
        {
            if (ws == null || ws.State != WebSocketState.Open) return;
            try
            {
                byte[] bytes = Encoding.UTF8.GetBytes("{\"id\":99999,\"method\":\"Browser.close\"}");
                using (CancellationTokenSource cts = new CancellationTokenSource(1500))
                {
                    ws.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, cts.Token).GetAwaiter().GetResult();
                }
            }
            catch { }
        }

        static void CleanupEdgeProcessAndTempDir(Process edgeProc, string tempDir)
        {
            if (edgeProc != null)
            {
                try
                {
                    if (!edgeProc.HasExited && !edgeProc.WaitForExit(2500))
                    {
                        edgeProc.Kill();
                        edgeProc.WaitForExit(2000);
                    }
                }
                catch { }
                try { edgeProc.Dispose(); } catch { }
            }

            if (!string.IsNullOrEmpty(tempDir) && Directory.Exists(tempDir))
            {
                for (int i = 0; i < 6; i++)
                {
                    try
                    {
                        Directory.Delete(tempDir, true);
                        break;
                    }
                    catch
                    {
                        Thread.Sleep(250);
                    }
                }
            }
        }
    }
}
