using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace AntigravityWin7
{
    public class ChatHistoryItem
    {
        public string role { get; set; }
        public string text { get; set; }
    }

    public class ChatRequest
    {
        public string model { get; set; }
        public string apiKey { get; set; }
        public string prompt { get; set; }
        public string fileName { get; set; }
        public string fileContent { get; set; }
        public List<ChatHistoryItem> history { get; set; }
    }

    public class FileEntry
    {
        public string path { get; set; }
        public bool isDir { get; set; }
    }

    static class Program
    {
        private const string APP_VERSION = "1.0.0";
        private static string _workspaceDir = Environment.CurrentDirectory;
        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer();

        static int Main(string[] args)
        {
            Json.MaxJsonLength = int.MaxValue;
            try
            {
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | (SecurityProtocolType)768 | SecurityProtocolType.Tls;
            }
            catch { }

            int port = 7707;
            bool openBrowser = true;
            bool selfTest = false;

            if (args != null)
            {
                for (int i = 0; i < args.Length; i++)
                {
                    if (args[i] == "--self-test")
                    {
                        selfTest = true;
                    }
                    else if (args[i] == "--no-browser")
                    {
                        openBrowser = false;
                    }
                    else if (args[i] == "--port" && i + 1 < args.Length)
                    {
                        int parsed;
                        if (int.TryParse(args[i + 1], out parsed) && parsed > 0 && parsed < 65536)
                        {
                            port = parsed;
                            i++;
                        }
                    }
                    else if (args[i] == "--workspace" && i + 1 < args.Length)
                    {
                        if (Directory.Exists(args[i + 1]))
                        {
                            _workspaceDir = Path.GetFullPath(args[i + 1]);
                            i++;
                        }
                    }
                }
            }

            if (selfTest)
            {
                string html = ReadEmbeddedHtml();
                if (string.IsNullOrEmpty(html) || html.Length < 2000)
                {
                    Console.Error.WriteLine("SELF-TEST FAIL: embedded index.html missing or too small");
                    return 2;
                }
                Console.WriteLine(string.Format("SELF-TEST OK: AntigravityWin7 v{0} embedded UI {1} bytes", APP_VERSION, html.Length));
                return 0;
            }

            string prefix = string.Format("http://127.0.0.1:{0}/", port);
            HttpListener listener = new HttpListener();
            listener.Prefixes.Add(prefix);
            try
            {
                listener.Start();
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("Failed to start server on " + prefix + ": " + ex.Message);
                return 1;
            }

            Console.WriteLine(string.Format("Antigravity для Windows 7 v{0} запущен: {1}", APP_VERSION, prefix));
            Console.WriteLine("Рабочая папка: " + _workspaceDir);
            Console.WriteLine("Закройте это окно для остановки сервера.");

            if (openBrowser)
            {
                try { Process.Start(prefix); } catch { }
            }

            while (listener.IsListening)
            {
                try
                {
                    HttpListenerContext ctx = listener.GetContext();
                    ThreadPool.QueueUserWorkItem(delegate { HandleContext(ctx); });
                }
                catch (HttpListenerException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine("Listener error: " + ex.Message);
                }
            }

            return 0;
        }

        private static string ReadEmbeddedHtml()
        {
            Assembly asm = Assembly.GetExecutingAssembly();
            using (Stream s = asm.GetManifestResourceStream("index.html"))
            {
                if (s == null) return null;
                using (StreamReader sr = new StreamReader(s, Encoding.UTF8))
                {
                    return sr.ReadToEnd();
                }
            }
        }

        private static void HandleContext(HttpListenerContext ctx)
        {
            try
            {
                string path = ctx.Request.Url.AbsolutePath;
                string method = ctx.Request.HttpMethod.ToUpperInvariant();

                if (method == "GET" && path == "/")
                {
                    string html = ReadEmbeddedHtml() ?? "<h1>index.html not found</h1>";
                    WriteBytes(ctx.Response, 200, "text/html; charset=utf-8", Encoding.UTF8.GetBytes(html));
                    return;
                }

                if (method == "GET" && path == "/api/status")
                {
                    Dictionary<string, object> info = new Dictionary<string, object>();
                    info["app"] = "AntigravityWin7";
                    info["version"] = APP_VERSION;
                    info["arch"] = Environment.Is64BitOperatingSystem ? "x64" : "x86";
                    info["osVersion"] = Environment.OSVersion.Version.Major + "." + Environment.OSVersion.Version.Minor;
                    info["workspace"] = _workspaceDir;
                    WriteJson(ctx.Response, 200, info);
                    return;
                }

                if (method == "POST" && path == "/api/workspace")
                {
                    Dictionary<string, object> body = ReadJsonBody(ctx.Request);
                    string reqPath = GetString(body, "path");
                    if (string.IsNullOrEmpty(reqPath) || !Directory.Exists(reqPath))
                    {
                        WriteError(ctx.Response, 400, "Папка не найдена: " + reqPath);
                        return;
                    }
                    _workspaceDir = Path.GetFullPath(reqPath);
                    Dictionary<string, object> res = new Dictionary<string, object>();
                    res["workspace"] = _workspaceDir;
                    WriteJson(ctx.Response, 200, res);
                    return;
                }

                if (method == "GET" && path == "/api/files")
                {
                    List<FileEntry> entries = new List<FileEntry>();
                    CollectFiles(_workspaceDir, "", 0, entries);
                    Dictionary<string, object> res = new Dictionary<string, object>();
                    res["files"] = entries;
                    WriteJson(ctx.Response, 200, res);
                    return;
                }

                if (method == "POST" && path == "/api/read")
                {
                    Dictionary<string, object> body = ReadJsonBody(ctx.Request);
                    string relPath = GetString(body, "path");
                    string fullPath = ResolveSafePath(relPath);
                    if (fullPath == null || !File.Exists(fullPath))
                    {
                        WriteError(ctx.Response, 404, "Файл не найден или недоступен.");
                        return;
                    }
                    string content = File.ReadAllText(fullPath, Encoding.UTF8);
                    Dictionary<string, object> res = new Dictionary<string, object>();
                    res["path"] = relPath;
                    res["content"] = content;
                    WriteJson(ctx.Response, 200, res);
                    return;
                }

                if (method == "POST" && path == "/api/write")
                {
                    Dictionary<string, object> body = ReadJsonBody(ctx.Request);
                    string relPath = GetString(body, "path");
                    string content = body.ContainsKey("content") && body["content"] != null ? body["content"].ToString() : "";
                    string fullPath = ResolveSafePath(relPath);
                    if (fullPath == null)
                    {
                        WriteError(ctx.Response, 400, "Недопустимый путь файла.");
                        return;
                    }
                    string parent = Path.GetDirectoryName(fullPath);
                    if (!string.IsNullOrEmpty(parent) && !Directory.Exists(parent))
                        Directory.CreateDirectory(parent);
                    File.WriteAllText(fullPath, content, new UTF8Encoding(false));
                    Dictionary<string, object> res = new Dictionary<string, object>();
                    res["saved"] = true;
                    WriteJson(ctx.Response, 200, res);
                    return;
                }

                if (method == "POST" && path == "/api/exec")
                {
                    Dictionary<string, object> body = ReadJsonBody(ctx.Request);
                    string command = GetString(body, "command");
                    if (string.IsNullOrEmpty(command))
                    {
                        WriteError(ctx.Response, 400, "Пустая команда.");
                        return;
                    }
                    Dictionary<string, object> execRes = ExecuteCommand(command, _workspaceDir);
                    WriteJson(ctx.Response, 200, execRes);
                    return;
                }

                if (method == "POST" && path == "/api/chat")
                {
                    string rawBody = ReadBodyText(ctx.Request);
                    ChatRequest req = Json.Deserialize<ChatRequest>(rawBody);
                    if (req == null || string.IsNullOrEmpty(req.prompt))
                    {
                        WriteError(ctx.Response, 400, "Пустой запрос.");
                        return;
                    }
                    Dictionary<string, object> chatRes = HandleChat(req);
                    WriteJson(ctx.Response, 200, chatRes);
                    return;
                }

                WriteError(ctx.Response, 404, "Маршрут не найден: " + path);
            }
            catch (Exception ex)
            {
                try { WriteError(ctx.Response, 500, ex.Message); } catch { }
            }
        }

        private static Dictionary<string, object> HandleChat(ChatRequest req)
        {
            Dictionary<string, object> res = new Dictionary<string, object>();
            if (string.IsNullOrEmpty(req.apiKey))
            {
                int fileCount = 0;
                try
                {
                    List<FileEntry> entries = new List<FileEntry>();
                    CollectFiles(_workspaceDir, "", 0, entries);
                    foreach (FileEntry e in entries) if (!e.isDir) fileCount++;
                }
                catch { }

                StringBuilder sb = new StringBuilder();
                sb.AppendLine("API-ключ Gemini не задан, поэтому выполнен локальный анализ.");
                sb.AppendLine(string.Format("Рабочая папка: {0}", _workspaceDir));
                sb.AppendLine(string.Format("Найдено файлов: {0}", fileCount));
                if (!string.IsNullOrEmpty(req.fileName))
                {
                    int len = req.fileContent != null ? req.fileContent.Length : 0;
                    sb.AppendLine(string.Format("Открытый файл: {0} ({1} симв.)", req.fileName, len));
                }
                sb.AppendLine();
                sb.AppendLine("Чтобы включить онлайн-режим Gemini:");
                sb.AppendLine("1. Получите бесплатный ключ на https://aistudio.google.com/app/apikey");
                sb.AppendLine("2. Вставьте его в поле «Gemini API ключ» выше и нажмите «Сохранить ключ».");

                res["offline"] = true;
                res["reply"] = sb.ToString();
                return res;
            }

            string model = string.IsNullOrEmpty(req.model) ? "gemini-2.5-flash" : req.model.Trim();
            string url = string.Format("https://generativelanguage.googleapis.com/v1beta/models/{0}:generateContent?key={1}",
                Uri.EscapeDataString(model),
                Uri.EscapeDataString(req.apiKey.Trim()));

            List<object> contents = new List<object>();
            if (req.history != null)
            {
                foreach (ChatHistoryItem item in req.history)
                {
                    if (item == null || string.IsNullOrEmpty(item.text)) continue;
                    string role = (item.role == "model") ? "model" : "user";
                    Dictionary<string, object> part = new Dictionary<string, object>();
                    part["text"] = item.text;
                    Dictionary<string, object> c = new Dictionary<string, object>();
                    c["role"] = role;
                    c["parts"] = new object[] { part };
                    contents.Add(c);
                }
            }

            StringBuilder userPrompt = new StringBuilder();
            if (!string.IsNullOrEmpty(req.fileName) && req.fileContent != null)
            {
                userPrompt.AppendLine(string.Format("Открытый файл `{0}`:\n```\n{1}\n```\n", req.fileName, req.fileContent));
            }
            userPrompt.Append(req.prompt);

            Dictionary<string, object> lastPart = new Dictionary<string, object>();
            lastPart["text"] = userPrompt.ToString();
            Dictionary<string, object> lastContent = new Dictionary<string, object>();
            lastContent["role"] = "user";
            lastContent["parts"] = new object[] { lastPart };
            contents.Add(lastContent);

            Dictionary<string, object> sysPart = new Dictionary<string, object>();
            sysPart["text"] = "Ты Antigravity — лёгкий ИИ-ассистент для программирования на Windows 7. Отвечай кратко, точно и по делу на языке пользователя.";
            Dictionary<string, object> sysInst = new Dictionary<string, object>();
            sysInst["parts"] = new object[] { sysPart };

            Dictionary<string, object> payload = new Dictionary<string, object>();
            payload["systemInstruction"] = sysInst;
            payload["contents"] = contents;

            string jsonReq = Json.Serialize(payload);
            string jsonResp = PostJson(url, jsonReq, null);

            Dictionary<string, object> parsed = Json.Deserialize<Dictionary<string, object>>(jsonResp);
            string reply = ExtractGeminiText(parsed);
            if (string.IsNullOrEmpty(reply))
                reply = "Пустой ответ от Gemini API.";

            res["offline"] = false;
            res["reply"] = reply;
            return res;
        }

        private static string ExtractGeminiText(Dictionary<string, object> parsed)
        {
            if (parsed == null || !parsed.ContainsKey("candidates")) return null;
            object[] cands = parsed["candidates"] as object[];
            if (cands == null || cands.Length == 0) return null;
            Dictionary<string, object> c0 = cands[0] as Dictionary<string, object>;
            if (c0 == null || !c0.ContainsKey("content")) return null;
            Dictionary<string, object> content = c0["content"] as Dictionary<string, object>;
            if (content == null || !content.ContainsKey("parts")) return null;
            object[] parts = content["parts"] as object[];
            if (parts == null || parts.Length == 0) return null;
            StringBuilder sb = new StringBuilder();
            foreach (object p in parts)
            {
                Dictionary<string, object> pd = p as Dictionary<string, object>;
                if (pd != null && pd.ContainsKey("text") && pd["text"] != null)
                    sb.Append(pd["text"].ToString());
            }
            return sb.ToString();
        }

        private static string PostJson(string url, string jsonBody, string bearerToken)
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "POST";
            req.ContentType = "application/json; charset=utf-8";
            req.UserAgent = "AntigravityWin7/1.0";
            req.Timeout = 45000;
            if (!string.IsNullOrEmpty(bearerToken))
            {
                req.Headers[HttpRequestHeader.Authorization] = "Bearer " + bearerToken;
            }

            byte[] data = Encoding.UTF8.GetBytes(jsonBody);
            req.ContentLength = data.Length;
            using (Stream st = req.GetRequestStream())
            {
                st.Write(data, 0, data.Length);
            }

            try
            {
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                {
                    return sr.ReadToEnd();
                }
            }
            catch (WebException wex)
            {
                if (wex.Response != null)
                {
                    using (StreamReader sr = new StreamReader(wex.Response.GetResponseStream(), Encoding.UTF8))
                    {
                        throw new Exception("API error: " + sr.ReadToEnd());
                    }
                }
                throw;
            }
        }

        private static Dictionary<string, object> ExecuteCommand(string command, string workingDir)
        {
            ProcessStartInfo psi = new ProcessStartInfo();
            psi.FileName = "cmd.exe";
            psi.Arguments = "/c " + command;
            psi.WorkingDirectory = Directory.Exists(workingDir) ? workingDir : Environment.CurrentDirectory;
            psi.UseShellExecute = false;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            psi.CreateNoWindow = true;
            psi.StandardOutputEncoding = Encoding.UTF8;
            psi.StandardErrorEncoding = Encoding.UTF8;

            Dictionary<string, object> result = new Dictionary<string, object>();
            using (Process p = Process.Start(psi))
            {
                StringBuilder outBuf = new StringBuilder();
                StringBuilder errBuf = new StringBuilder();
                p.OutputDataReceived += delegate (object s, DataReceivedEventArgs e)
                {
                    if (e.Data != null) outBuf.AppendLine(e.Data);
                };
                p.ErrorDataReceived += delegate (object s, DataReceivedEventArgs e)
                {
                    if (e.Data != null) errBuf.AppendLine(e.Data);
                };
                p.BeginOutputReadLine();
                p.BeginErrorReadLine();

                bool finished = p.WaitForExit(15000);
                if (!finished)
                {
                    try { p.Kill(); } catch { }
                    errBuf.AppendLine("[Превышен таймаут 15 секунд]");
                    result["exitCode"] = -1;
                }
                else
                {
                    result["exitCode"] = p.ExitCode;
                }
                result["stdout"] = outBuf.ToString();
                result["stderr"] = errBuf.ToString();
            }
            return result;
        }

        private static void CollectFiles(string rootDir, string relPrefix, int depth, List<FileEntry> output)
        {
            if (depth > 3 || output.Count >= 250) return;
            string current = string.IsNullOrEmpty(relPrefix) ? rootDir : Path.Combine(rootDir, relPrefix);
            if (!Directory.Exists(current)) return;

            try
            {
                string[] dirs = Directory.GetDirectories(current);
                Array.Sort(dirs, StringComparer.CurrentCultureIgnoreCase);
                foreach (string d in dirs)
                {
                    if (output.Count >= 250) break;
                    string name = Path.GetFileName(d);
                    if (name == ".git" || name == "node_modules" || name == "bin" || name == "obj") continue;
                    string rel = string.IsNullOrEmpty(relPrefix) ? name : (relPrefix + "\\" + name);
                    output.Add(new FileEntry { path = rel, isDir = true });
                    CollectFiles(rootDir, rel, depth + 1, output);
                }

                string[] files = Directory.GetFiles(current);
                Array.Sort(files, StringComparer.CurrentCultureIgnoreCase);
                foreach (string f in files)
                {
                    if (output.Count >= 250) break;
                    string name = Path.GetFileName(f);
                    string rel = string.IsNullOrEmpty(relPrefix) ? name : (relPrefix + "\\" + name);
                    output.Add(new FileEntry { path = rel, isDir = false });
                }
            }
            catch { }
        }

        private static string ResolveSafePath(string relPath)
        {
            if (string.IsNullOrEmpty(relPath)) return null;
            string root = Path.GetFullPath(_workspaceDir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            string full = Path.GetFullPath(Path.Combine(_workspaceDir, relPath));
            if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                return null;
            return full;
        }

        private static string ReadBodyText(HttpListenerRequest req)
        {
            using (StreamReader sr = new StreamReader(req.InputStream, Encoding.UTF8))
            {
                return sr.ReadToEnd();
            }
        }

        private static Dictionary<string, object> ReadJsonBody(HttpListenerRequest req)
        {
            string raw = ReadBodyText(req);
            if (string.IsNullOrEmpty(raw)) return new Dictionary<string, object>();
            Dictionary<string, object> dict = Json.Deserialize<Dictionary<string, object>>(raw);
            return dict ?? new Dictionary<string, object>();
        }

        private static string GetString(Dictionary<string, object> dict, string key)
        {
            if (dict == null || !dict.ContainsKey(key) || dict[key] == null) return "";
            return dict[key].ToString();
        }

        private static void WriteJson(HttpListenerResponse resp, int status, object data)
        {
            string json = Json.Serialize(data);
            WriteBytes(resp, status, "application/json; charset=utf-8", Encoding.UTF8.GetBytes(json));
        }

        private static void WriteError(HttpListenerResponse resp, int status, string message)
        {
            Dictionary<string, object> err = new Dictionary<string, object>();
            err["error"] = message;
            WriteJson(resp, status, err);
        }

        private static void WriteBytes(HttpListenerResponse resp, int status, string contentType, byte[] data)
        {
            resp.StatusCode = status;
            resp.ContentType = contentType;
            resp.ContentLength64 = data.Length;
            resp.Headers["Cache-Control"] = "no-store";
            using (Stream st = resp.OutputStream)
            {
                st.Write(data, 0, data.Length);
            }
        }
    }
}
