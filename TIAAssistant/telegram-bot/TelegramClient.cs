using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace TiaAssistant.Bot
{
    /// <summary>Client minimo per la Telegram Bot API (long polling, messaggi, documenti).</summary>
    public sealed class TelegramClient
    {
        private const int MaxMessage = 3900; //limite Telegram 4096, con margine per il markup
        private readonly HttpClient http;
        private readonly string baseUrl;

        public TelegramClient(string token)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            http = new HttpClient { Timeout = TimeSpan.FromSeconds(70) };
            baseUrl = "https://api.telegram.org/bot" + token + "/";
        }

        public async Task<JArray> GetUpdates(long offset, CancellationToken ct)
        {
            string url = baseUrl + "getUpdates?timeout=50&offset=" + offset + "&allowed_updates=%5B%22message%22%5D";
            using (HttpResponseMessage resp = await http.GetAsync(url, ct))
            {
                JObject o = JObject.Parse(await resp.Content.ReadAsStringAsync());
                if (!(bool)o["ok"])
                    throw new InvalidOperationException("getUpdates: " + o["description"]);
                return (JArray)o["result"];
            }
        }

        /// <summary>Invia testo semplice; i testi lunghi sono divisi in piu' messaggi (a righe intere).</summary>
        public async Task Send(long chatId, string text, bool monospace = false)
        {
            foreach (string part in Split(string.IsNullOrEmpty(text) ? "(vuoto)" : text))
            {
                string body = monospace ? "<pre>" + Html(part) + "</pre>" : Html(part);
                JObject payload = new JObject
                {
                    ["chat_id"] = chatId,
                    ["text"] = body,
                    ["parse_mode"] = "HTML",
                    ["disable_web_page_preview"] = true
                };
                using (StringContent content = new StringContent(payload.ToString(), Encoding.UTF8, "application/json"))
                using (HttpResponseMessage resp = await http.PostAsync(baseUrl + "sendMessage", content))
                {
                    if (!resp.IsSuccessStatusCode)
                        Console.Error.WriteLine("sendMessage " + (int)resp.StatusCode + ": " + await resp.Content.ReadAsStringAsync());
                }
            }
        }

        public async Task SendDocument(long chatId, string path, string caption)
        {
            using (MultipartFormDataContent form = new MultipartFormDataContent())
            {
                form.Add(new StringContent(chatId.ToString()), "chat_id");
                form.Add(new StringContent(caption ?? ""), "caption");
                ByteArrayContent file = new ByteArrayContent(File.ReadAllBytes(path));
                form.Add(file, "document", Path.GetFileName(path));
                using (HttpResponseMessage resp = await http.PostAsync(baseUrl + "sendDocument", form))
                {
                    if (!resp.IsSuccessStatusCode)
                        Console.Error.WriteLine("sendDocument " + (int)resp.StatusCode + ": " + await resp.Content.ReadAsStringAsync());
                }
            }
        }

        public async Task SetCommands(IEnumerable<(string Command, string Description)> commands)
        {
            JArray list = new JArray();
            foreach (var c in commands)
                list.Add(new JObject { ["command"] = c.Command, ["description"] = c.Description });
            using (StringContent content = new StringContent(new JObject { ["commands"] = list }.ToString(), Encoding.UTF8, "application/json"))
                await http.PostAsync(baseUrl + "setMyCommands", content);
        }

        private static IEnumerable<string> Split(string text)
        {
            StringBuilder sb = new StringBuilder();
            foreach (string line in text.Replace("\r", "").Split('\n'))
            {
                string l = line.Length > MaxMessage ? line.Substring(0, MaxMessage) : line;
                if (sb.Length + l.Length + 1 > MaxMessage)
                {
                    yield return sb.ToString();
                    sb.Clear();
                }
                sb.Append(l).Append('\n');
            }
            if (sb.Length > 0)
                yield return sb.ToString().TrimEnd('\n');
        }

        private static string Html(string s)
        {
            return s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");
        }
    }
}
