using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace CodexWin7
{
    public class MsgItem
    {
        public string role { get; set; }
        public string content { get; set; }
    }

    public class ChatRequest
    {
        public string apiUrl { get; set; }
        public string model { get; set; }
        public string apiKey { get; set; }
        public string prompt { get; set; }
        public string fileName { get; set; }
        public string fileContent { get; set; }
        public List<MsgItem> history { get; set; }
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

            int port = 7708;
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
                Console.WriteLine(string.Format("SELF-TEST OK: CodexWin7 v{0} embedded UI {1} bytes", APP_VERSION, html.Length));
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

            Console.WriteLine(string.Format("Codex для Windows 7 v{0} запущен: {1}", APP_VERSION, prefix));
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
                    info["app"] = "CodexWin7";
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
                    Dictionary<string, object> res = new Dictionary<string, object>();
                    res["path"] = relPath;
                    res["content"] = File.ReadAllText(fullPath, Encoding.UTF8);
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
                    WriteJson(ctx.Response, 200, ExecuteCommand(command, _workspaceDir));
                    return;
                }

                if (method == "POST" && path == "/api/chat")
                {
                    string rawBody = ReadBodyText(ctx.Request);
                    ChatRequest req = Json.Deserialize<ChatRequest>(rawBody);
                    if (req == null || string.IsNullOrEmpty(req.prompt))
                    {
                        WriteError(ctx.Response, 400, "Пустая задача.");
                        return;
                    }
                    WriteJson(ctx.Response, 200, HandleChat(req));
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
            string apiUrl = string.IsNullOrEmpty(req.apiUrl) ? "https://api.openai.com/v1/chat/completions" : req.apiUrl.Trim();
            bool isLocalOllama = apiUrl.IndexOf("127.0.0.1", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                 apiUrl.IndexOf("localhost", StringComparison.OrdinalIgnoreCase) >= 0;

            if (string.IsNullOrEmpty(req.apiKey) && !isLocalOllama)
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
                sb.AppendLine("API-ключ не задан — показан локальный статус проекта.");
                sb.AppendLine(string.Format("Рабочая папка: {0}", _workspaceDir));
                sb.AppendLine(string.Format("Файлов в проекте: {0}", fileCount));
                if (!string.IsNullOrEmpty(req.fileName))
                {
                    sb.AppendLine(string.Format("Активный файл: {0}", req.fileName));
                }
                sb.AppendLine();
                sb.AppendLine("Укажите ключ OpenAI / OpenRouter в верхней панели (или выберите Ollama для локальной модели) и нажмите «Сохранить».");

                res["offline"] = true;
                res["reply"] = sb.ToString();
                return res;
            }

            List<object> messages = new List<object>();
            messages.Add(MakeMsg("system", "Ты Codex — компактный терминальный агент для программирования на Windows 7. Отвечай кратко, давай точные правки и команды."));
            if (req.history != null)
            {
                foreach (MsgItem m in req.history)
                {
                    if (m == null || string.IsNullOrEmpty(m.content)) continue;
                    string role = (m.role == "assistant") ? "assistant" : "user";
                    messages.Add(MakeMsg(role, m.content));
                }
            }

            StringBuilder userText = new StringBuilder();
            if (!string.IsNullOrEmpty(req.fileName) && req.fileContent != null)
            {
                userText.AppendLine(string.Format("Файл `{0}`:\n```\n{1}\n```\n", req.fileName, req.fileContent));
            }
            userText.Append(req.prompt);
            messages.Add(MakeMsg("user", userText.ToString()));

            Dictionary<string, object> payload = new Dictionary<string, object>();
            payload["model"] = string.IsNullOrEmpty(req.model) ? "gpt-4o-mini" : req.model.Trim();
            payload["messages"] = messages;

            string jsonResp = PostJson(apiUrl, Json.Serialize(payload), req.apiKey);
            Dictionary<string, object> parsed = Json.Deserialize<Dictionary<string, object>>(jsonResp);
            string reply = ExtractOpenAiText(parsed);
            if (string.IsNullOrEmpty(reply))
                reply = "Пустой ответ от API.";

            res["offline"] = false;
            res["reply"] = reply;
            return res;
        }

        private static Dictionary<string, object> MakeMsg(string role, string content)
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["role"] = role;
            d["content"] = content;
            return d;
        }

        private static string ExtractOpenAiText(Dictionary<string, object> parsed)
        {
            if (parsed == null || !parsed.ContainsKey("choices")) return null;
            object[] choices = parsed["choices"] as object[];
            if (choices == null || choices.Length == 0) return null;
            Dictionary<string, object> c0 = choices[0] as Dictionary<string, object>;
            if (c0 == null || !c0.ContainsKey("message")) return null;
            Dictionary<string, object> msg = c0["message"] as Dictionary<string, object>;
            if (msg == null || !msg.ContainsKey("content") || msg["content"] == null) return null;
            return msg["content"].ToString();
        }

        private static string PostJson(string url, string jsonBody, string bearerToken)
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "POST";
            req.ContentType = "application/json; charset=utf-8";
            req.UserAgent = "CodexWin7/1.0";
            req.Timeout = 45000;
            if (!string.IsNullOrEmpty(bearerToken))
            {
                req.Headers[HttpRequestHeader.Authorization] = "Bearer " + bearerToken.Trim();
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
