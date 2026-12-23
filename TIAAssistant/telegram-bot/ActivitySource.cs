using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json.Linq;
using TiaAssistant.Common.IO;

namespace TiaAssistant.Bot
{
    /// <summary>Lettura del registro attivita' (logs\attivita_*.log) e dello stato di Claude Code (logs\claude-state.json).</summary>
    public static class ActivitySource
    {
        public static string StateFile => Path.Combine(Workspace.LogsDir, "claude-state.json");

        public static string FileFor(DateTime day) => Path.Combine(Workspace.LogsDir, "attivita_" + day.ToString("yyyy-MM-dd") + ".log");

        /// <summary>Righe del registro a partire da un istante (anche a cavallo della mezzanotte).</summary>
        public static List<string> Since(DateTime from)
        {
            List<string> lines = new List<string>();
            for (DateTime day = from.Date; day <= DateTime.Today; day = day.AddDays(1))
                foreach (string line in ReadLines(FileFor(day)))
                    if (Time(line) is DateTime t && t >= from)
                        lines.Add(line);
            return lines;
        }

        public static List<string> ReadLines(string path)
        {
            if (!File.Exists(path))
                return new List<string>();
            //lettura condivisa: il file e' scritto in contemporanea dal server e dagli hook
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (StreamReader sr = new StreamReader(fs, Encoding.UTF8))
                return sr.ReadToEnd().Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries).Select(l => l.TrimEnd('\r')).ToList();
        }

        public static DateTime? Time(string line)
        {
            if (line.Length >= 19 && DateTime.TryParseExact(line.Substring(0, 19), "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime t))
                return t;
            return null;
        }

        /// <summary>Forma compatta per il telefono: ora al posto di data e ora, spazi di allineamento ridotti.</summary>
        public static string Compact(string line)
        {
            string[] parts = line.Split('|').Select(p => p.Trim()).Where(p => p.Length > 0).ToArray();
            if (parts.Length < 3 || Time(line) == null)
                return line;
            string time = parts[0].Substring(11, 5);
            string plc = parts.Length > 3 && parts[3] != "-" ? " [" + parts[3] + "]" : "";
            string rest = string.Join(" | ", parts.Skip(4));
            return time + " " + Icon(parts[1], parts[2]) + parts[2] + plc + " " + rest;
        }

        /// <summary>Righe scritte dal server durante la richiesta di autorizzazione Openness in TIA Portal.</summary>
        public static bool IsAuthorization(string line)
        {
            string[] parts = line.Split('|').Select(p => p.Trim()).ToArray();
            return parts.Length > 2 && parts[1] == "STATO" && parts[2].Contains("AUTORIZZ");
        }

        private static string Icon(string origin, string action)
        {
            if (action.Contains("AUTORIZZ") && !action.StartsWith("ERRORE")) return "\U0001F511 ";
            if (action.StartsWith("ERRORE")) return "\u274C ";
            if (action.StartsWith("NON ")) return "\u26D4 ";
            if (action.Contains("ELIMINATO")) return "\U0001F5D1 ";
            if (action.Contains("SOVRASCRITTO") || action.Contains("RIGENERATO")) return "\u270F\uFE0F ";
            if (action.Contains("CREATO") || action.Contains("GENERATO") || action.Contains("IMPORTATO")) return "\u2795 ";
            if (action.Contains("COMPILATO")) return "\u2699\uFE0F ";
            if (origin == "STATO") return "\U0001F514 ";
            if (origin == "FILE") return "\U0001F4C4 ";
            if (origin == "CLAUDE") return "\U0001F4AC ";
            return "";
        }

        public sealed class ClaudeState
        {
            public string State;   //working | waiting | idle
            public DateTime Since;
            public string Detail;
        }

        public static ClaudeState ReadState()
        {
            try
            {
                if (!File.Exists(StateFile))
                    return null;
                string json;
                using (FileStream fs = new FileStream(StateFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (StreamReader sr = new StreamReader(fs, Encoding.UTF8))
                    json = sr.ReadToEnd();
                JObject o = JObject.Parse(json);
                return new ClaudeState
                {
                    State = (string)o["state"],
                    Since = DateTime.TryParse((string)o["since"], CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime s) ? s : DateTime.MinValue,
                    Detail = (string)o["detail"]
                };
            }
            catch
            {
                return null; //file in scrittura: si riprova al giro successivo
            }
        }

        public static bool IsRunning(string processName) => Process.GetProcessesByName(processName).Length > 0;
    }
}
