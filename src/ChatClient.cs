using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;

namespace Bugi
{
    internal sealed class ChatMessage
    {
        internal string Role, Content;
        internal ChatMessage(string role, string content) { Role = role; Content = content; }
    }

    internal enum ProbeResult { Ok, ModelMissing, Offline, NoKey, AuthFailed }

    /// <summary>진행 중인 요청을 다른 스레드에서 끊을 수 있게 붙잡아 둔다(말 도중에 새 말을 걸 때).</summary>
    internal sealed class ChatRequest
    {
        private HttpWebRequest request;
        internal volatile bool Cancelled;
        internal void Attach(HttpWebRequest r) { request = r; if (Cancelled) Abort(); }
        internal void Abort() { Cancelled = true; try { if (request != null) request.Abort(); } catch { } }
    }

    /// <summary>Ollama(http://localhost:11434) 와의 통신. 모두 호출한 스레드에서 막혀 기다리므로 일꾼 스레드에서 부른다.</summary>
    internal static class OllamaClient
    {
        // Windows 에서 Ollama 는 기본으로 IPv4(127.0.0.1) 만 열어 둔다. "localhost" 로 요청하면 .NET 이 IPv6(::1) 부터 시도했다가
        // 약 2초 시간 초과 뒤에야 127.0.0.1 로 넘어가 첫 대화가 크게 느려진다. 호스트가 localhost 면 127.0.0.1 로 바로 붙고,
        // 혹시 IPv6 전용 환경이라 127.0.0.1 이 거부될 때만 원래 localhost 로 되돌아간다.
        private static volatile bool preferIpv4Loopback = true;

        internal static string ResolveEndpoint(string endpoint)
        {
            string trimmed = (endpoint ?? "").TrimEnd('/');
            if (!preferIpv4Loopback || trimmed.Length == 0) return trimmed;
            Uri u;
            if (Uri.TryCreate(trimmed, UriKind.Absolute, out u) && u.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase))
            {
                var ub = new UriBuilder(u) { Host = "127.0.0.1" };
                return ub.Uri.GetLeftPart(UriPartial.Authority);
            }
            return trimmed;
        }

        private static HttpWebRequest Make(ChatOptions o, string path, string method, int timeoutMs, bool rawEndpoint = false)
        {
            string baseUrl = rawEndpoint ? o.Endpoint.TrimEnd('/') : ResolveEndpoint(o.Endpoint);
            var r = (HttpWebRequest)WebRequest.Create(baseUrl + path);
            r.Method = method; r.Timeout = timeoutMs; r.ReadWriteTimeout = 45000; r.Proxy = null; r.UserAgent = "Bugi-DeskPet";
            // 지연 줄이기: .NET 은 POST 마다 "100-continue" 답을 최대 350ms 기다리고, Nagle 로 작은 패킷을 묶어 늦게 보낸다.
            // 연결 수 기본값(2)이면 예열·장면 AI·기억 요청이 첫 대화 요청을 줄 세울 수 있어 넉넉히 연다.
            var sp = r.ServicePoint;
            sp.Expect100Continue = false; sp.UseNagleAlgorithm = false;
            if (sp.ConnectionLimit < 6) sp.ConnectionLimit = 6;
            return r;
        }

        private static void WriteBody(HttpWebRequest r, string json)
        {
            byte[] bytes = new UTF8Encoding(false).GetBytes(json);
            r.ContentType = "application/json"; r.ContentLength = bytes.Length;
            using (Stream s = r.GetRequestStream()) s.Write(bytes, 0, bytes.Length);
        }

        /// <summary>서버가 켜져 있는지, 모델이 설치돼 있는지 본다.</summary>
        internal static ProbeResult Probe(ChatOptions o)
        {
            ProbeResult r = ProbeOnce(o, false);
            if (r == ProbeResult.Offline && preferIpv4Loopback && ResolveEndpoint(o.Endpoint) != o.Endpoint.TrimEnd('/'))
            {
                // IPv6(::1) 전용 환경일 수 있으므로 원래 localhost 로 한 번 더 확인한다.
                ProbeResult fallback = ProbeOnce(o, true);
                if (fallback != ProbeResult.Offline) { preferIpv4Loopback = false; return fallback; }
            }
            return r;
        }

        private static ProbeResult ProbeOnce(ChatOptions o, bool rawEndpoint)
        {
            try
            {
                var r = Make(o, "/api/tags", "GET", 6000, rawEndpoint);
                using (var resp = (HttpWebResponse)r.GetResponse())
                using (var sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                {
                    var models = Json.Get(Json.Parse(sr.ReadToEnd()), "models") as List<object>;
                    if (models == null) return ProbeResult.Ok;
                    string want = o.Model.ToLowerInvariant(); string wantBase = want.Contains(":") ? want : want + ":latest";
                    foreach (object m in models)
                    {
                        string name = (Json.Str(m, "name") ?? Json.Str(m, "model") ?? "").ToLowerInvariant();
                        if (name == want || name == wantBase) return ProbeResult.Ok;
                    }
                    return ProbeResult.ModelMissing;
                }
            }
            catch { return ProbeResult.Offline; }
        }

        /// <summary>모델을 메모리에 미리 올려 둔다(첫 말이 느리지 않게). 성공하면 true.</summary>
        internal static bool Warmup(ChatOptions o)
        {
            try
            {
                var r = Make(o, "/api/generate", "POST", 60000);
                WriteBody(r, "{\"model\":" + Json.Quote(o.Model) + ",\"keep_alive\":" + Json.Quote(o.KeepAlive) + ",\"options\":{\"num_ctx\":3072}}");
                using (r.GetResponse()) { }
                return true;
            }
            catch { return false; }
        }

        /// <summary>모델이 사용자 역할까지 이어 쓰지 않게 하는 멈춤 말(대화 기록의 화자 이름과 같다).</summary>
        private static string StopJson { get { return Loc.IsEn ? ",\"stop\":[\"\\n\",\"User:\",\"Boogi:\"]" : ",\"stop\":[\"\\n\",\"사용자:\",\"부기:\"]"; } }

        private static string Body(ChatOptions o, List<ChatMessage> msgs, bool stream, int numPredict, double temperature)
        {
            var b = new StringBuilder("{\"model\":" + Json.Quote(o.Model) + ",\"stream\":" + (stream ? "true" : "false") + ",\"think\":false,\"keep_alive\":" + Json.Quote(o.KeepAlive));
            b.Append(",\"options\":{\"num_predict\":" + numPredict + ",\"temperature\":" + temperature.ToString("0.0#", System.Globalization.CultureInfo.InvariantCulture)
                + ",\"top_p\":0.9,\"repeat_penalty\":1.12,\"num_ctx\":3072" + StopJson + "}");
            b.Append(",\"messages\":[");
            for (int i = 0; i < msgs.Count; i++)
            { if (i > 0) b.Append(','); b.Append("{\"role\":" + Json.Quote(msgs[i].Role) + ",\"content\":" + Json.Quote(msgs[i].Content) + "}"); }
            return b.Append("]}").ToString();
        }

        /// <summary>토큰이 올 때마다 onToken 을 부른다(일꾼 스레드). 성공하면 null, 실패하면 이유를 돌려준다.</summary>
        internal static string Stream(ChatOptions o, List<ChatMessage> msgs, Action<string> onToken, ChatRequest handle, int numPredict = 170, double temperature = .85)
        {
            try
            {
                var r = Make(o, "/api/chat", "POST", 60000);
                handle.Attach(r);
                WriteBody(r, Body(o, msgs, true, numPredict, temperature));
                using (var resp = (HttpWebResponse)r.GetResponse())
                using (var sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                {
                    string line;
                    while ((line = sr.ReadLine()) != null)
                    {
                        if (handle.Cancelled) return "cancelled";
                        if (line.Length == 0) continue;
                        object j = Json.Parse(line);
                        string err = Json.Str(j, "error"); if (err != null) return err;
                        string piece = Json.Str(Json.Get(j, "message"), "content");
                        if (!string.IsNullOrEmpty(piece)) onToken(piece);
                        if (Json.Flag(j, "done")) break;
                    }
                }
                return null;
            }
            catch (Exception e) { return handle.Cancelled ? "cancelled" : e.Message; }
        }

        /// <summary>스트리밍 없이 한 번에 받는다(기억 추려내기 같은 보조 호출). 실패하면 null.</summary>
        internal static string Complete(ChatOptions o, List<ChatMessage> msgs, int numPredict, double temperature)
        {
            try
            {
                var r = Make(o, "/api/chat", "POST", 60000);
                WriteBody(r, Body(o, msgs, false, numPredict, temperature).Replace(StopJson, ""));
                using (var resp = (HttpWebResponse)r.GetResponse())
                using (var sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                    return Json.Str(Json.Get(Json.Parse(sr.ReadToEnd()), "message"), "content");
            }
            catch { return null; }
        }
    }
}
