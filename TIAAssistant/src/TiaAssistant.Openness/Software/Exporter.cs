using System;
using System.Collections.Generic;
using System.IO;
using Siemens.Engineering;
using Siemens.Engineering.SW;
using Siemens.Engineering.SW.Blocks;
using Siemens.Engineering.SW.Tags;
using Siemens.Engineering.SW.Types;
using TiaAssistant.Common.IO;
using TiaAssistant.Openness.Model;

namespace TiaAssistant.Openness.Software
{
    /// <summary>
    /// Esportazione di blocchi, UDT e tabelle delle variabili.
    /// Formato "auto": SIMATIC SD (.s7dcl + .s7res) se supportato, altrimenti XML Openness. Le tag table sono sempre in XML.
    /// I file sono scritti in &lt;cartella&gt;\&lt;percorso della cartella TIA&gt;\ per conservare la struttura del progetto.
    /// </summary>
    public static class Exporter
    {
        public static ItemResult Export(PlcSoftware sw, string name, string baseFolder, string format, bool mirrorGroups = true)
        {
            ItemResult r = new ItemResult { Name = name };
            string fileBase = FileUtil.SafeFileName(name);

            PlcBlock block = ProgramNavigator.FindBlock(sw, name, out PlcBlockGroup blockOwner);
            if (block != null)
            {
                r.Kind = block.GetType().Name;
                r.Group = ProgramNavigator.GroupPath(blockOwner);
                if (!block.IsConsistent)
                    r.Messages.Add("Blocco non consistente: l'esportazione SIMATIC SD potrebbe non riuscire (compilare prima).");
                string folder = TargetFolder(baseFolder, r.Group, mirrorGroups);
                return ExportDocumentOrXml(r, folder, fileBase, format,
                    di => block.ExportAsDocuments(di, fileBase),
                    fi => block.Export(fi, ExportOptions.WithDefaults));
            }

            PlcType type = ProgramNavigator.FindType(sw, name, out PlcTypeGroup typeOwner);
            if (type != null)
            {
                r.Kind = "UDT";
                r.Group = ProgramNavigator.GroupPath(typeOwner);
                string folder = TargetFolder(baseFolder, r.Group, mirrorGroups);
                return ExportDocumentOrXml(r, folder, fileBase, format,
                    di => type.ExportAsDocuments(di, fileBase),
                    fi => type.Export(fi, ExportOptions.WithDefaults));
            }

            PlcTagTable table = ProgramNavigator.FindTagTable(sw, name, out PlcTagTableGroup tableOwner);
            if (table != null)
            {
                r.Kind = "TagTable";
                r.Group = ProgramNavigator.GroupPath(tableOwner);
                string folder = TargetFolder(baseFolder, r.Group, mirrorGroups);
                return ExportDocumentOrXml(r, folder, fileBase, "xml", null, fi => table.Export(fi, ExportOptions.WithDefaults));
            }

            //technology object (TechnologicalInstanceDB): solo XML Openness, con la configurazione del TO
            Siemens.Engineering.SW.TechnologicalObjects.TechnologicalInstanceDB to = TechnologyObjects.Find(sw, name);
            if (to != null)
            {
                r.Kind = "TechnologyObject";
                r.Group = "Technology objects";
                string folder = TargetFolder(baseFolder, r.Group, mirrorGroups);
                return ExportDocumentOrXml(r, folder, fileBase, "xml", null, fi => to.Export(fi, ExportOptions.WithDefaults));
            }

            return r.Fail("Blocco, UDT, tabella delle variabili o technology object non trovato.");
        }

        private static string TargetFolder(string baseFolder, string group, bool mirror)
        {
            string folder = mirror && !string.IsNullOrEmpty(group)
                ? Path.Combine(baseFolder, Path.Combine(FileUtil.SplitGroupPath(group).ConvertAll(FileUtil.SafeFileName).ToArray()))
                : baseFolder;
            Directory.CreateDirectory(folder);
            return folder;
        }

        private static ItemResult ExportDocumentOrXml(ItemResult r, string folder, string fileBase, string format,
            Action<DirectoryInfo> exportSd, Action<FileInfo> exportXml)
        {
            string fmt = (format ?? "auto").Trim().ToLowerInvariant();
            if (fmt != "xml" && exportSd != null)
            {
                try
                {
                    DateTime start = DateTime.Now;
                    FileUtil.DeleteIfExists(Path.Combine(folder, fileBase + ".s7dcl"));
                    FileUtil.DeleteIfExists(Path.Combine(folder, fileBase + ".s7res"));
                    exportSd(new DirectoryInfo(folder));
                    List<string> files = FileUtil.FilesWrittenSince(folder, fileBase + ".s7*", start);
                    if (files.Count > 0)
                    {
                        r.Files = files.ConvertAll(Workspace.Relative);
                        r.State = "SIMATIC SD";
                        r.Ok = true;
                        return r;
                    }
                    r.Messages.Add("L'esportazione SIMATIC SD non ha prodotto file.");
                }
                catch (Exception ex)
                {
                    r.Messages.Add("SIMATIC SD non disponibile: " + ex.Message);
                }
                if (fmt == "sd")
                    return r.Fail("Esportazione SIMATIC SD non riuscita (format = sd).");
            }

            string xml = Path.Combine(folder, fileBase + ".xml");
            FileUtil.DeleteIfExists(xml);
            exportXml(new FileInfo(xml));
            r.Files = new List<string> { Workspace.Relative(xml) };
            r.State = "XML";
            r.Ok = true;
            return r;
        }
    }
}
