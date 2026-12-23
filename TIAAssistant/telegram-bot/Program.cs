using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using TiaAssistant.Common.IO;
using TiaAssistant.Common.Logging;

namespace TiaAssistant.Bot
{
    /// <summary>
    /// Bot Telegram di TIA Assistant. Risponde solo alle chat autorizzate (config\telegram.json); la prima chat che
    /// invia /start viene associata. Tre attivita' parallele: ricezione comandi (long polling), invio in tempo reale
    /// del registro (/loglive), avvisi sullo stato di Claude Code (in attesa di input, lavoro terminato).
    /// Una sola istanza per PC (mutex).
    /// </summary>
    public static class Program
    {
        private static BotConfig config;
        private static TelegramClient tg;
        private static readonly ConcurrentDictionary<long, bool> LiveChats = new ConcurrentDictionary<long, bool>();

        private static readonly (string Command, string Description)[] Commands =
        {
            ("stato", "Claude sta lavorando, ha finito o attende input?"),
            ("log", "Registro dell'ultima ora (/log 30 = ultimi 30 minuti)"),
            ("loglive", "Registro in tempo reale"),
            ("stop", "Ferma il registro in tempo reale"),
            ("errori", "Errori di oggi"),
            ("riepilogo", "Riepilogo delle modifiche di oggi"),
            ("file", "Invia il file del registro di oggi"),
            ("notifiche", "Avvisi automatici: /notifiche on | off"),
            ("help", "Elenco dei comandi")
        };

        public static int Main(string[] args)
        {
            Log.EchoToStderr = true;
            using (Mutex mutex = new Mutex(false, @"Global\TiaAssistant.Bot"))
            {
                if (!mutex.WaitOne(0))
                {
                    Console.Error.WriteLine("Il bot e' gia' in esecuzione.");
                    return 0;
                }

                config = BotConfig.Load();
                if (string.IsNullOrWhiteSpace(config.Token))
                {
                    Console.Error.WriteLine("Token mancante in " + BotConfig.FilePath);
                    return 2;
                }
                tg = new TelegramClient(config.Token);
                Log.Info("Bot Telegram avviato (chat autorizzate: " + config.AllowedChatIds.Count + ")");
                ActivityLog.Write("BOT", "AVVIATO", null, "Bot Telegram", "chat autorizzate: " + config.AllowedChatIds.Count);

                using (CancellationTokenSource cts = new CancellationTokenSource())
                {
                    Console.CancelKeyPress += (s, e) => { e.Cancel = true; cts.Cancel(); };
                    try
                    {
                        tg.SetCommands(Commands).Wait();
                    }
                    catch (Exception ex)
                    {
                        Log.Warn("setMyCommands: " + ex.Message);
                    }
                    Task.WaitAll(
                        Task.Run(() => PollLoop(cts.Token)),
                        Task.Run(() => LiveLoop(cts.Token)),
                        Task.Run(() => StateLoop(cts.Token)));
                }
                ActivityLog.Write("BOT", "FERMATO", null, "Bot Telegram", null);
                return 0;
            }
        }

        #region Comandi

        private static async Task PollLoop(CancellationToken ct)
        {
            long offset = 0;
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    foreach (JObject update in await tg.GetUpdates(offset, ct))
                    {
                        offset = (long)update["update_id"] + 1;
                        JObject msg = update["message"] as JObject;
                        string text = (string)msg?["text"];
                        if (text == null)
                            continue;
                        long chatId = (long)msg["chat"]["id"];
                        try
                        {
                            await Handle(chatId, text.Trim(), (string)msg["from"]?["username"] ?? (string)msg["from"]?["first_name"]);
                        }
                        catch (Exception ex)
                        {
                            Log.Error("Comando \"" + text + "\" non riuscito", ex);
                            await tg.Send(chatId, "Errore: " + ex.Message);
                        }
                    }
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception ex)
                {
                    //rete assente o Telegram non raggiungibile: si riprova
                    Log.Warn("Telegram non raggiungibile: " + ex.Message);
                    await Task.Delay(10000, ct).ContinueWith(_ => { });
                }
            }
        }

        private static async Task Handle(long chatId, string text, string user)
        {
            string[] parts = text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            string cmd = parts[0].ToLowerInvariant();
            int at = cmd.IndexOf('@');
            if (at > 0)
                cmd = cmd.Substring(0, at); //"/log@NomeBot" nei gruppi
            string arg = parts.Length > 1 ? parts[1] : null;

            if (!config.AllowedChatIds.Contains(chatId))
            {
                if (config.AllowedChatIds.Count == 0 && cmd == "/start")
                {
                    config.AllowedChatIds.Add(chatId);
                    config.Save();
                    ActivityLog.Write("BOT", "ASSOCIATO", null, "chat " + chatId, user);
                    await tg.Send(chatId, "Chat associata a TIA Assistant. Altre chat non saranno accettate.\n\n" + Help());
                }
                else
                {
                    Log.Warn("Messaggio ignorato da chat non autorizzata " + chatId + " (" + user + ")");
                }
                return;
            }

            switch (cmd)
            {
                case "/start":
                case "/help":
                    await tg.Send(chatId, Help());
                    break;
                case "/stato":
                case "/status":
                    await tg.Send(chatId, StatusText());
                    break;
                case "/log":
                    int minutes = int.TryParse(arg, out int m) && m > 0 ? m : config.DefaultLogMinutes;
                    List<string> lines = ActivitySource.Since(DateTime.Now.AddMinutes(-minutes));
                    await tg.Send(chatId, lines.Count == 0
                        ? "Nessun evento negli ultimi " + minutes + " minuti."
                        : "Registro ultimi " + minutes + " minuti (" + lines.Count + " eventi):\n" + string.Join("\n", lines.Select(ActivitySource.Compact)));
                    break;
                case "/loglive":
                    LiveChats[chatId] = true;
                    await tg.Send(chatId, "Registro in tempo reale attivo. /stop per fermarlo.");
                    break;
                case "/stop":
                    LiveChats.TryRemove(chatId, out _);
                    await tg.Send(chatId, "Registro in tempo reale fermato.");
                    break;
                case "/errori":
                    List<string> errors = ActivitySource.Since(DateTime.Today).Where(l => l.Contains("| ERRORE") || l.Contains("CON ERRORI")).ToList();
                    await tg.Send(chatId, errors.Count == 0 ? "Nessun errore oggi." : "Errori di oggi (" + errors.Count + "):\n" + string.Join("\n", errors.Select(ActivitySource.Compact)));
                    break;
                case "/riepilogo":
                    await tg.Send(chatId, Summary());
                    break;
                case "/file":
                    string file = ActivitySource.FileFor(DateTime.Today);
                    if (File.Exists(file))
                        await tg.SendDocument(chatId, file, "Registro attivita' " + DateTime.Today.ToString("dd/MM/yyyy"));
                    else
                        await tg.Send(chatId, "Nessun registro per oggi.");
                    break;
                case "/notifiche":
                    if (arg != null)
                    {
                        config.Notify = arg.Equals("on", StringComparison.OrdinalIgnoreCase);
                        config.Save();
                    }
                    await tg.Send(chatId, "Avvisi automatici: " + (config.Notify ? "ATTIVI" : "disattivati") + ".");
                    break;
                default:
                    await tg.Send(chatId, "Comando non riconosciuto.\n\n" + Help());
                    break;
            }
        }

        private static string Help()
        {
            return "TIA Assistant - comandi:\n" + string.Join("\n", Commands.Select(c => "/" + c.Command + " - " + c.Description));
        }

        private static string StatusText()
        {
            StringBuilder sb = new StringBuilder();
            ActivitySource.ClaudeState s = ActivitySource.ReadState();
            if (s == null)
                sb.AppendLine("Claude: stato sconosciuto (nessuna sessione registrata).");
            else
                sb.AppendLine(StateLine(s));
            sb.AppendLine("TIA Portal: " + (ActivitySource.IsRunning("Siemens.Automation.Portal") ? "aperto" : "chiuso"));
            sb.AppendLine("Server MCP tia: " + (ActivitySource.IsRunning("TiaAssistant") ? "attivo" : "non attivo"));
            string last = ActivitySource.Since(DateTime.Today).LastOrDefault();
            if (last != null)
                sb.AppendLine("Ultimo evento: " + ActivitySource.Compact(last));
            return sb.ToString().TrimEnd();
        }

        private static string StateLine(ActivitySource.ClaudeState s)
        {
            string since = s.Since == DateTime.MinValue ? "" : " da " + Elapsed(DateTime.Now - s.Since) + " (" + s.Since.ToString("HH:mm") + ")";
            string detail = string.IsNullOrWhiteSpace(s.Detail) ? "" : "\n" + s.Detail;
            switch (s.State)
            {
                case "working": return "\u23F3 Claude sta lavorando" + since + detail;
                case "waiting": return "\u270B Claude attende un tuo input" + since + detail;
                case "idle": return "\u2705 Claude ha finito" + since + detail;
                case "ended": return "\u23F9 Sessione Claude Code chiusa" + since;
                default: return "Claude: " + s.State + since + detail;
            }
        }

        private static string Elapsed(TimeSpan t)
        {
            if (t.TotalMinutes < 1) return "pochi secondi";
            if (t.TotalHours < 1) return (int)t.TotalMinutes + " min";
            return (int)t.TotalHours + " h " + t.Minutes + " min";
        }

        private static string Summary()
        {
            List<string> today = ActivitySource.Since(DateTime.Today);
            Func<string, int> count = a => today.Count(l => l.Contains("| " + a));
            int compileErr = today.Count(l => l.Contains("CON ERRORI"));
            return "Riepilogo " + DateTime.Today.ToString("dd/MM/yyyy") + "\n" +
                   "Creati: " + (count("CREATO") + count("GENERATO")) + "\n" +
                   "Sovrascritti: " + (count("SOVRASCRITTO") + count("RIGENERATO")) + "\n" +
                   "Eliminati: " + count("ELIMINATO") + "\n" +
                   "Compilazioni: " + count("COMPILATO") + "\n" +
                   "Errori: " + today.Count(l => l.Contains("| ERRORE")) + " (compilazioni con errori: " + compileErr + ")\n" +
                   "File sorgente scritti/modificati: " + today.Count(l => l.Contains("| FILE ")) + "\n" +
                   "Eventi totali: " + today.Count;
        }

        #endregion

        #region Tempo reale

        //Ogni 2 s invia alle chat in /loglive le righe nuove (un messaggio per gruppo di righe)
        private static async Task LiveLoop(CancellationToken ct)
        {
            string file = ActivitySource.FileFor(DateTime.Today);
            int seen = ActivitySource.ReadLines(file).Count;
            while (!ct.IsCancellationRequested)
            {
                await Task.Delay(2000, ct).ContinueWith(_ => { });
                try
                {
                    string current = ActivitySource.FileFor(DateTime.Today);
                    if (current != file)
                    {
                        file = current; //nuovo giorno: nuovo file
                        seen = 0;
                    }
                    List<string> lines = ActivitySource.ReadLines(file);
                    if (lines.Count <= seen)
                    {
                        seen = Math.Min(seen, lines.Count);
                        continue;
                    }
                    List<string> fresh = lines.Skip(seen).ToList();
                    seen = lines.Count;
                    string text = string.Join("\n", fresh.Select(ActivitySource.Compact));
                    foreach (long chat in LiveChats.Keys)
                        await tg.Send(chat, text);

                    //richiesta di autorizzazione Openness: il lavoro e' bloccato finche' l'utente non conferma in TIA Portal,
                    //quindi si avvisa sempre (anche senza /loglive e con /notifiche off)
                    List<string> auth = fresh.Where(ActivitySource.IsAuthorization).ToList();
                    if (auth.Count > 0)
                    {
                        string alert = string.Join("\n", auth.Select(ActivitySource.Compact));
                        foreach (long chat in config.AllowedChatIds.Where(c => !LiveChats.ContainsKey(c)))
                            await tg.Send(chat, alert);
                    }
                }
                catch (Exception ex)
                {
                    Log.Warn("loglive: " + ex.Message);
                }
            }
        }

        //Avvisi automatici quando Claude passa a "in attesa di input" o "ha finito"
        private static async Task StateLoop(CancellationToken ct)
        {
            ActivitySource.ClaudeState last = ActivitySource.ReadState();
            while (!ct.IsCancellationRequested)
            {
                await Task.Delay(3000, ct).ContinueWith(_ => { });
                try
                {
                    ActivitySource.ClaudeState s = ActivitySource.ReadState();
                    if (s == null)
                        continue;
                    bool changed = last == null || s.State != last.State || s.Since != last.Since;
                    last = s;
                    if (!changed || !config.Notify || (s.State != "waiting" && s.State != "idle"))
                        continue;
                    foreach (long chat in config.AllowedChatIds)
                        await tg.Send(chat, StateLine(s));
                }
                catch (Exception ex)
                {
                    Log.Warn("notifiche stato: " + ex.Message);
                }
            }
        }

        #endregion
    }
}
