using System;
using System.IO;
using System.Reflection;
using TiaAssistant.Common.Logging;

namespace TiaAssistant.Openness
{
    /// <summary>
    /// Carica le DLL Siemens.Engineering.* dalla cartella di installazione di TIA Portal. Va registrato PRIMA di eseguire
    /// qualunque metodo che usi tipi Openness: per questo questa classe non deve mai referenziare tipi Siemens.
    /// </summary>
    public static class OpennessResolver
    {
        private static string folder;

        public static void Register(string opennessFolder)
        {
            folder = opennessFolder;
            AppDomain.CurrentDomain.AssemblyResolve += Resolve;
        }

        public static bool DllsAvailable => folder != null && File.Exists(Path.Combine(folder, "Siemens.Engineering.Base.dll"));

        public static string Folder => folder;

        private static Assembly Resolve(object sender, ResolveEventArgs args)
        {
            string name = new AssemblyName(args.Name).Name;
            if (!name.StartsWith("Siemens.Engineering", StringComparison.OrdinalIgnoreCase) || folder == null)
                return null;
            string path = Path.Combine(folder, name + ".dll");
            if (!File.Exists(path))
                return null; //dipendenza interna di TIA Portal: la risolve da se'
            Log.Info("Openness: caricato " + name + " da " + folder);
            return Assembly.LoadFrom(path);
        }
    }
}
