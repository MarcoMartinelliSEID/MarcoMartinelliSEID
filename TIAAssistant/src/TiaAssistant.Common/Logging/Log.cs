using System;
using System.IO;
using TiaAssistant.Common.IO;

namespace TiaAssistant.Common.Logging
{
    /// <summary>
    /// Log su file (logs\tia-assistant_yyyyMMdd.log) e su stderr. Non scrive MAI su stdout: in modalita' MCP stdout e'
    /// riservato al protocollo JSON-RPC.
    /// </summary>
    public static class Log
    {
        private static readonly object Sync = new object();

        public static bool EchoToStderr { get; set; } = true;

        public static void Info(string message) => Write("INFO ", message);
        public static void Warn(string message) => Write("WARN ", message);

        public static void Error(string message, Exception ex = null)
        {
            Write("ERROR", ex == null ? message : message + " | " + ex.GetType().Name + ": " + ex.Message + Environment.NewLine + ex.StackTrace);
        }

        private static void Write(string level, string message)
        {
            string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + " " + level + " " + message;
            lock (Sync)
            {
                try
                {
                    Directory.CreateDirectory(Workspace.LogsDir);
                    File.AppendAllText(Path.Combine(Workspace.LogsDir, "tia-assistant_" + DateTime.Now.ToString("yyyyMMdd") + ".log"), line + Environment.NewLine);
                }
                catch
                {
                    //il log non deve mai interrompere un'operazione
                }
                if (EchoToStderr)
                    Console.Error.WriteLine(line);
            }
        }
    }
}
