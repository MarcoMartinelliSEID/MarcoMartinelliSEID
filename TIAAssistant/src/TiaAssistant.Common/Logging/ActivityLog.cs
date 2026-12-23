using System;
using System.IO;
using System.Text;
using System.Threading;
using TiaAssistant.Common.IO;

namespace TiaAssistant.Common.Logging
{
    /// <summary>
    /// Registro attivita' per l'utente: logs\attivita_yyyy-MM-dd.log, una riga per evento, leggibile e filtrabile.
    ///   data ora | ORIGINE | AZIONE | PLC | oggetto | dettagli
    /// ORIGINE: TIA (modifiche/letture eseguite su TIA Portal), CLAUDE (eventi di sviluppo dichiarati da Claude),
    ///          FILE (sorgenti scritte o modificate, registrate dall'hook di Claude Code).
    /// Da seguire in tempo reale con tools\Watch-Log.ps1. Separato dal log tecnico (logs\tia-assistant_*.log).
    /// </summary>
    public static class ActivityLog
    {
        private static readonly object Sync = new object();

        public static string CurrentFile => Path.Combine(Workspace.LogsDir, "attivita_" + DateTime.Now.ToString("yyyy-MM-dd") + ".log");

        /// <summary>Evento su TIA Portal, es. Tia("SOVRASCRITTO", "PLC_1", "FC QIC_22116", "cartella Claude/Test | backup ...").</summary>
        public static void Tia(string action, string plc, string obj, string details = null)
        {
            Write("TIA", action, plc, obj, details);
        }

        /// <summary>Evento di sviluppo dichiarato da Claude (analisi, decisione, sorgente generata, ...).</summary>
        public static void Dev(string action, string obj, string details = null)
        {
            Write("CLAUDE", action, null, obj, details);
        }

        public static void Write(string origin, string action, string plc, string obj, string details)
        {
            string line = string.Join(" | ",
                DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                Pad(origin, 6),
                Pad((action ?? "").ToUpperInvariant(), 13),
                Pad(plc ?? "-", 10),
                Clean(obj ?? "-"),
                Clean(details ?? ""));
            lock (Sync)
            {
                //il file puo' essere scritto anche dall'hook PowerShell: pochi tentativi in caso di file occupato
                for (int attempt = 0; attempt < 5; attempt++)
                {
                    try
                    {
                        Directory.CreateDirectory(Workspace.LogsDir);
                        File.AppendAllText(CurrentFile, line.TrimEnd(' ', '|') + Environment.NewLine, new UTF8Encoding(false));
                        return;
                    }
                    catch (IOException)
                    {
                        Thread.Sleep(50);
                    }
                    catch
                    {
                        return; //il registro non deve mai interrompere un'operazione
                    }
                }
            }
        }

        private static string Pad(string s, int width) => (s ?? "").PadRight(width);

        private static string Clean(string s) => s.Replace("\r", " ").Replace("\n", " ").Trim();
    }
}
