using System;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using TiaAssistant.Common.Json;
using TiaAssistant.Common.Logging;
using TiaAssistant.Openness;

namespace TiaAssistant.Server.Mcp
{
    /// <summary>
    /// Server MCP (Model Context Protocol) su stdio: un messaggio JSON-RPC 2.0 per riga. Claude Code avvia questo processo
    /// (vedi .mcp.json) e lo usa per tutta la sessione. Le richieste sono elaborate una alla volta sullo stesso thread,
    /// come richiesto da Openness. stdout e' riservato al protocollo: i log vanno su stderr e su file.
    /// </summary>
    public sealed class McpServer
    {
        private static readonly string[] SupportedVersions = { "2025-06-18", "2025-03-26", "2024-11-05" };

        private readonly ToolRegistry tools;
        private readonly string version;
        private TextWriter output;

        public McpServer(ToolRegistry tools, string version)
        {
            this.tools = tools;
            this.version = version;
        }

        public void Run()
        {
            UTF8Encoding utf8 = new UTF8Encoding(false);
            TextReader input = new StreamReader(Console.OpenStandardInput(), utf8);
            output = new StreamWriter(Console.OpenStandardOutput(), utf8) { AutoFlush = true, NewLine = "\n" };
            //qualunque scrittura accidentale su Console.Out (anche da librerie) finisce su stderr, non nel protocollo
            Console.SetOut(Console.Error);

            Log.Info("Server MCP avviato (" + tools.All.Count() + " tool)");
            string line;
            while ((line = input.ReadLine()) != null)
            {
                if (string.IsNullOrWhiteSpace(line))
                    continue;
                JToken message;
                try
                {
                    message = JToken.Parse(line);
                }
                catch (JsonException ex)
                {
                    Send(Error(null, -32700, "Parse error: " + ex.Message));
                    continue;
                }

                if (message is JArray batch)
                {
                    JArray responses = new JArray(batch.OfType<JObject>().Select(Handle).Where(r => r != null));
                    if (responses.Count > 0)
                        Send(responses);
                }
                else if (message is JObject obj)
                {
                    JObject response = Handle(obj);
                    if (response != null)
                        Send(response);
                }
            }
            Log.Info("Server MCP terminato (stdin chiuso)");
        }

        private void Send(JToken response)
        {
            output.WriteLine(response.ToString(Formatting.None));
        }

        /// <summary>Elabora un messaggio; restituisce null per le notifiche (nessuna risposta).</summary>
        private JObject Handle(JObject msg)
        {
            JToken id = msg["id"];
            string method = (string)msg["method"];
            bool isNotification = id == null;
            try
            {
                switch (method)
                {
                    case "initialize":
                        return Result(id, Initialize(msg["params"] as JObject));
                    case "ping":
                        return Result(id, new JObject());
                    case "tools/list":
                        return Result(id, new JObject { ["tools"] = tools.ToJson() });
                    case "tools/call":
                        return Result(id, CallTool(msg["params"] as JObject));
                    default:
                        if (isNotification)
                            return null; //notifications/initialized, notifications/cancelled, ...
                        return Error(id, -32601, "Method not found: " + method);
                }
            }
            catch (Exception ex)
            {
                Log.Error("Errore nella gestione di " + method, ex);
                return isNotification ? null : Error(id, -32603, ex.Message);
            }
        }

        private JObject Initialize(JObject p)
        {
            string requested = (string)p?["protocolVersion"];
            string negotiated = SupportedVersions.Contains(requested) ? requested : SupportedVersions[0];
            Log.Info("initialize: client " + p?["clientInfo"]?["name"] + ", protocollo " + negotiated);
            return new JObject
            {
                ["protocolVersion"] = negotiated,
                ["capabilities"] = new JObject { ["tools"] = new JObject { ["listChanged"] = false } },
                ["serverInfo"] = new JObject { ["name"] = "tia-assistant", ["title"] = "TIA Assistant", ["version"] = version },
                ["instructions"] =
                    "Strumenti per TIA Portal V21 tramite Openness sul progetto aperto in questo PC. " +
                    "Iniziare con tia_status. I percorsi relativi sono riferiti alla radice del progetto TIA Assistant. " +
                    "Le modifiche fanno backup automatico in workspace/backup e si annullano in TIA Portal con un solo Undo. " +
                    "Nessuna operazione online o download sul PLC."
            };
        }

        /// <summary>Esegue un tool. Gli errori del tool sono restituiti come risultato con isError = true (non come errore JSON-RPC).</summary>
        private JObject CallTool(JObject p)
        {
            string name = (string)p?["name"];
            Tool tool = tools.Find(name);
            if (tool == null)
                return ToolResult("Tool sconosciuto: " + name, true);

            DateTime start = DateTime.Now;
            try
            {
                object result = tool.Handler(new Args(p["arguments"] as JObject));
                bool failed = result is TiaAssistant.Openness.Model.OperationResult op && !op.Ok;
                Log.Info("tool " + name + " completato in " + (DateTime.Now - start).TotalSeconds.ToString("0.0") + " s" + (failed ? " (con errori)" : ""));
                return ToolResult(JsonUtil.Serialize(result, indented: false), failed);
            }
            catch (Exception ex)
            {
                Log.Error("tool " + name + " fallito", ex);
                if (!tool.ReadOnly && !(ex is ArgumentException))
                    ActivityLog.Write("TIA", "ERRORE", null, name, Errors.Text(ex));
                return ToolResult("Errore: " + Errors.Text(ex), true);
            }
        }

        private static JObject ToolResult(string text, bool isError)
        {
            return new JObject
            {
                ["content"] = new JArray(new JObject { ["type"] = "text", ["text"] = text }),
                ["isError"] = isError
            };
        }

        private static JObject Result(JToken id, JToken result)
        {
            return new JObject { ["jsonrpc"] = "2.0", ["id"] = id, ["result"] = result };
        }

        private static JObject Error(JToken id, int code, string message)
        {
            return new JObject { ["jsonrpc"] = "2.0", ["id"] = id ?? JValue.CreateNull(), ["error"] = new JObject { ["code"] = code, ["message"] = message } };
        }
    }
}
