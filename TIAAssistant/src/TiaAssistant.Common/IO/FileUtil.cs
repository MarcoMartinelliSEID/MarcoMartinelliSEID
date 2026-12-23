using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace TiaAssistant.Common.IO
{
    public static class FileUtil
    {
        private static readonly char[] InvalidFileChars = Path.GetInvalidFileNameChars();

        /// <summary>Scrive su file temporaneo e rinomina: chi legge non trova mai un file a meta'.</summary>
        public static void WriteAtomic(string path, string content)
        {
            EnsureParent(path);
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, content, new UTF8Encoding(false));
            if (File.Exists(path))
                File.Delete(path);
            File.Move(tmp, path);
        }

        public static void EnsureParent(string path)
        {
            string dir = Path.GetDirectoryName(Path.GetFullPath(path));
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);
        }

        /// <summary>Nome utilizzabile come nome di file: i caratteri non ammessi (es. '/', '"') diventano '_'.</summary>
        public static string SafeFileName(string name)
        {
            return string.Concat((name ?? "").Select(c => InvalidFileChars.Contains(c) ? '_' : c));
        }

        public static void DeleteIfExists(string path)
        {
            if (File.Exists(path))
                File.Delete(path);
        }

        /// <summary>File creati o modificati in una cartella a partire da un certo istante (con tolleranza).</summary>
        public static List<string> FilesWrittenSince(string folder, string pattern, DateTime since)
        {
            DirectoryInfo di = new DirectoryInfo(folder);
            if (!di.Exists)
                return new List<string>();
            DateTime limit = since.AddSeconds(-2);
            return di.GetFiles(pattern).Where(f => f.LastWriteTime >= limit).Select(f => f.FullName).ToList();
        }

        /// <summary>Divide un percorso "A/B/C" (o con '\') nelle sue parti, ignorando quelle vuote.</summary>
        public static List<string> SplitGroupPath(string path)
        {
            return (path ?? "").Split(new[] { '/', '\\' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(p => p.Trim()).Where(p => p.Length > 0).ToList();
        }

        public static string Timestamp()
        {
            return DateTime.Now.ToString("yyyyMMdd_HHmmss");
        }
    }
}
