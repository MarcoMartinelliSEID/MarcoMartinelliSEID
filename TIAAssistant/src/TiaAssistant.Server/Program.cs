using System;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using Newtonsoft.Json.Linq;
using TiaAssistant.Common.Config;
using TiaAssistant.Common.IO;
using TiaAssistant.Common.Json;
using TiaAssistant.Common.Logging;
using TiaAssistant.Openness;
using TiaAssistant.Server.Mcp;
using TiaAssistant.Server.Tools;

namespace TiaAssistant.Server
{
    /// <summary>
    /// TiaAssistant.exe --mcp                      server MCP su stdio (avviato da Claude Code tramite .mcp.json)
    /// TiaAssistant.exe tools                      elenco dei tool
    /// TiaAssistant.exe call &lt;tool&gt; [json]        esegue un tool e stampa l'esito JSON (prove e diagnosi)
    /// </summary>
    public static class Program
    {
        public static int Main(string[] args)
        {
            //PRIMA di qualunque uso di tipi Siemens.Engineering.*
            OpennessResolver.Register(AssistantConfig.Current.OpennessFolder);
            Workspace.EnsureFolders();
            string version = Assembly.GetExecutingAssembly().GetName().Version.ToString(3);

            string mode = args.Length > 0 ? args[0].ToLowerInvariant() : "";
            try
            {
                switch (mode)
                {
                    case "--mcp":
                        return RunMcp(version);
                    case "tools":
                        foreach (Tool t in TiaTools.Build().All)
                            Console.WriteLine(t.Name.PadRight(32) + (t.ReadOnly ? "[lettura] " : t.Destructive ? "[DISTRUTTIVO] " : "[modifica] ") + t.Description);
                        return 0;
                    case "call":
                        return RunCall(args);
                    default:
                        Console.WriteLine("TIA Assistant " + version + " - radice: " + Workspace.Root);
                        Console.WriteLine("Uso:");
                        Console.WriteLine("  TiaAssistant.exe --mcp                 server MCP per Claude Code");
                        Console.WriteLine("  TiaAssistant.exe tools                 elenco dei tool");
                        Console.WriteLine("  TiaAssistant.exe call <tool> [json]    es. call tia_list_program \"{\\\"filter\\\":\\\"FC_*\\\"}\"");
                        return mode.Length == 0 || mode == "--help" || mode == "-h" ? 0 : 2;
                }
            }
            catch (Exception ex)
            {
                Log.Error("Errore non gestito", ex);
                return 1;
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int RunMcp(string version)
        {
            if (!OpennessResolver.DllsAvailable)
                Log.Warn("DLL Openness non trovate in " + OpennessResolver.Folder + ": impostare opennessFolder in config/tia-assistant.json.");
            try
            {
                new McpServer(TiaTools.Build(), version).Run();
            }
            finally
            {
                TiaSession.Instance.Dispose();
            }
            //chiude anche eventuali thread lasciati aperti da Openness
            Environment.Exit(0);
            return 0;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int RunCall(string[] args)
        {
            Log.EchoToStderr = false;
            if (args.Length < 2)
            {
                Console.Error.WriteLine("Indicare il nome del tool.");
                return 2;
            }
            Tool tool = TiaTools.Build().Find(args[1]);
            if (tool == null)
            {
                Console.Error.WriteLine("Tool sconosciuto: " + args[1]);
                return 2;
            }
            string json = args.Length > 2 ? string.Join(" ", args.Skip(2)) : "{}";
            int code;
            try
            {
                object result = tool.Handler(new Args(JObject.Parse(json)));
                Console.WriteLine(JsonUtil.Serialize(result));
                code = result is TiaAssistant.Openness.Model.OperationResult op && !op.Ok ? 1 : 0;
            }
            catch (Exception ex)
            {
                Console.WriteLine(JsonUtil.Serialize(new { ok = false, error = Errors.Text(ex) }));
                code = 1;
            }
            TiaSession.Instance.Dispose();
            Environment.Exit(code);
            return code;
        }
    }
}
