using System;
using System.IO;

namespace TiaAssistant.Common.IO
{
    /// <summary>
    /// Percorsi del progetto TIA Assistant. La radice e' la cartella che contiene "TiaAssistant.sln" (cercata risalendo
    /// dalla cartella dell'eseguibile), oppure quella indicata dalla variabile d'ambiente TIA_ASSISTANT_ROOT.
    /// I percorsi relativi passati ai tool sono sempre riferiti alla radice.
    /// </summary>
    public static class Workspace
    {
        private static string root;

        public static string Root
        {
            get
            {
                if (root == null)
                    root = FindRoot();
                return root;
            }
        }

        public static string WorkspaceDir => Path.Combine(Root, "workspace");
        public static string SourcesDir => Path.Combine(WorkspaceDir, "src");
        public static string ExportDir => Path.Combine(WorkspaceDir, "export");
        public static string BackupDir => Path.Combine(WorkspaceDir, "backup");
        public static string ArchiveDir => Path.Combine(WorkspaceDir, "archive");
        public static string LogsDir => Path.Combine(Root, "logs");
        public static string ConfigFile => Path.Combine(Root, "config", "tia-assistant.json");

        public static void EnsureFolders()
        {
            foreach (string dir in new[] { SourcesDir, ExportDir, BackupDir, ArchiveDir, LogsDir })
                Directory.CreateDirectory(dir);
        }

        /// <summary>Percorso assoluto: se relativo, e' riferito alla radice del progetto.</summary>
        public static string Resolve(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                throw new ArgumentException("Percorso vuoto.");
            string p = path.Trim().Trim('"');
            return Path.GetFullPath(Path.IsPathRooted(p) ? p : Path.Combine(Root, p));
        }

        /// <summary>Percorso relativo alla radice, per risposte piu' leggibili (assoluto se fuori dalla radice).</summary>
        public static string Relative(string fullPath)
        {
            string r = Root.TrimEnd('\\') + "\\";
            return fullPath.StartsWith(r, StringComparison.OrdinalIgnoreCase) ? fullPath.Substring(r.Length) : fullPath;
        }

        private static string FindRoot()
        {
            string env = Environment.GetEnvironmentVariable("TIA_ASSISTANT_ROOT");
            if (!string.IsNullOrWhiteSpace(env) && Directory.Exists(env))
                return Path.GetFullPath(env);

            DirectoryInfo dir = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
            while (dir != null)
            {
                if (File.Exists(Path.Combine(dir.FullName, "TiaAssistant.sln")))
                    return dir.FullName;
                dir = dir.Parent;
            }
            return AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
        }
    }
}
