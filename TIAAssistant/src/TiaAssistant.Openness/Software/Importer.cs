using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Siemens.Engineering;
using Siemens.Engineering.SW;
using Siemens.Engineering.SW.Blocks;
using Siemens.Engineering.SW.ExternalSources;
using Siemens.Engineering.SW.Tags;
using Siemens.Engineering.SW.Types;
using TiaAssistant.Common.IO;
using TiaAssistant.Openness.Model;

namespace TiaAssistant.Openness.Software
{
    /// <summary>
    /// Importazione di file nel software PLC, con il tipo dedotto dall'estensione e dal contenuto:
    /// .s7dcl (+ .s7res)       SIMATIC SD: blocco o UDT (ImportFromDocuments)
    /// .xml                    XML Openness: blocco, UDT (SW.Types.PlcStruct) o tabella delle variabili (SW.Tags.PlcTagTable)
    /// .scl .db .udt .awl      sorgente esterna: genera i blocchi e rimuove la sorgente dal progetto
    /// L'importazione avviene in due fasi: <see cref="Prepare"/> (lettura, controlli, nessuna modifica) e
    /// <see cref="Execute"/> (modifica del progetto, da eseguire dentro TiaSession.Modify).
    /// </summary>
    public static class Importer
    {
        private static readonly Regex Declaration = new Regex(
            @"^\s*(FUNCTION_BLOCK|FUNCTION|DATA_BLOCK|TYPE|ORGANIZATION_BLOCK)\s+(?:""([^""]+)""|([A-Za-z_][\w]*))",
            RegexOptions.Multiline | RegexOptions.IgnoreCase);

        private static readonly Regex XmlName = new Regex(@"<Name>([^<]+)</Name>");

        private static readonly string[] SourceExtensions = { ".scl", ".db", ".udt", ".awl" };

        public sealed class Plan
        {
            public string File;
            public string Format;        //sd | xml | source
            public string Target;        //block | type | tagtable | source
            public string Group;
            public bool Overwrite;
            public List<ItemResult> Results = new List<ItemResult>();
            public bool Ready;
            internal IEngineeringObject ExistingOwner; //cartella che contiene l'oggetto esistente (sd/xml)
        }

        #region Fase 1: preparazione

        public static Plan Prepare(PlcSoftware sw, string path, string group, bool overwrite)
        {
            string full = Workspace.Resolve(path);
            Plan plan = new Plan { File = full, Group = group, Overwrite = overwrite };
            string ext = Path.GetExtension(full).ToLowerInvariant();
            string fileName = Path.GetFileNameWithoutExtension(full);

            if (!File.Exists(full))
            {
                plan.Results.Add(new ItemResult { Name = fileName }.Fail("File non trovato: " + full));
                return plan;
            }
            string text = File.ReadAllText(full);

            if (ext == ".s7dcl")
            {
                plan.Format = "sd";
                List<(string Keyword, string Name)> decl = Declarations(text);
                plan.Target = decl.Count > 0 && decl[0].Keyword == "TYPE" ? "type" : "block";
                AddSingle(sw, plan, decl.Count > 0 ? decl[0].Name : fileName, decl.Count > 0 ? KindOf(decl[0].Keyword) : null);
            }
            else if (ext == ".xml")
            {
                plan.Format = "xml";
                plan.Target = text.Contains("<SW.Types.PlcStruct") ? "type" : text.Contains("<SW.Tags.PlcTagTable") ? "tagtable" : "block";
                Match m = XmlName.Match(text);
                AddSingle(sw, plan, m.Success ? m.Groups[1].Value.Trim() : fileName, plan.Target == "type" ? "UDT" : plan.Target == "tagtable" ? "TagTable" : null);
            }
            else if (SourceExtensions.Contains(ext))
            {
                plan.Format = "source";
                plan.Target = "source";
                List<(string Keyword, string Name)> decl = Declarations(text);
                if (decl.Count == 0)
                {
                    plan.Results.Add(new ItemResult { Name = fileName }.Fail("Nessuna dichiarazione FUNCTION/FUNCTION_BLOCK/DATA_BLOCK/TYPE/ORGANIZATION_BLOCK trovata nella sorgente."));
                    return plan;
                }
                foreach (var d in decl)
                {
                    ItemResult r = new ItemResult { Name = d.Name, Kind = KindOf(d.Keyword), Action = "GENERATO" };
                    bool exists = d.Keyword == "TYPE"
                        ? ProgramNavigator.FindType(sw, d.Name, out _) != null
                        : ProgramNavigator.FindBlock(sw, d.Name, out _) != null;
                    if (exists)
                    {
                        r.State = "exists";
                        r.Action = "RIGENERATO";
                    }
                    plan.Results.Add(r);
                }
                if (!overwrite && plan.Results.Any(r => r.State == "exists"))
                {
                    foreach (ItemResult r in plan.Results.Where(r => r.State == "exists"))
                    {
                        r.Action = "NON IMPORTATO";
                        r.Fail("Oggetto gia' esistente e overwrite = false: sorgente non importata.");
                    }
                    return plan;
                }
            }
            else
            {
                plan.Results.Add(new ItemResult { Name = fileName }.Fail("Estensione non supportata: " + ext + " (ammesse: .s7dcl, .xml, .scl, .db, .udt, .awl)."));
                return plan;
            }

            //prima dell'esecuzione un messaggio indica sempre un errore (Fail)
            plan.Ready = plan.Results.All(r => r.Messages.Count == 0);
            return plan;
        }

        private static void AddSingle(PlcSoftware sw, Plan plan, string name, string kind)
        {
            ItemResult r = new ItemResult { Name = name, Kind = kind, Action = "CREATO" };
            plan.Results.Add(r);
            IEngineeringObject owner = null;
            bool exists = false;
            if (plan.Target == "type")
            {
                exists = ProgramNavigator.FindType(sw, name, out PlcTypeGroup g) != null;
                owner = g;
            }
            else if (plan.Target == "tagtable")
            {
                exists = ProgramNavigator.FindTagTable(sw, name, out PlcTagTableGroup g) != null;
                owner = g;
            }
            else
            {
                PlcBlock b = ProgramNavigator.FindBlock(sw, name, out PlcBlockGroup g);
                exists = b != null;
                owner = g;
                if (exists && r.Kind == null)
                    r.Kind = b.GetType().Name;
            }
            if (exists)
            {
                r.State = "exists";
                r.Action = "SOVRASCRITTO";
                r.Group = ProgramNavigator.GroupPath(owner);
                plan.ExistingOwner = owner;
                if (!plan.Overwrite)
                {
                    r.Action = "NON IMPORTATO";
                    r.Fail("Oggetto gia' esistente e overwrite = false: non importato.");
                }
            }
        }

        private static List<(string Keyword, string Name)> Declarations(string text)
        {
            return Declaration.Matches(text).Cast<Match>()
                .Select(m => (m.Groups[1].Value.ToUpperInvariant(), m.Groups[2].Success ? m.Groups[2].Value : m.Groups[3].Value))
                .ToList();
        }

        private static string KindOf(string keyword)
        {
            switch (keyword)
            {
                case "FUNCTION_BLOCK": return "FB";
                case "FUNCTION": return "FC";
                case "DATA_BLOCK": return "DB";
                case "ORGANIZATION_BLOCK": return "OB";
                case "TYPE": return "UDT";
                default: return null;
            }
        }

        #endregion

        #region Fase 2: esecuzione (dentro TiaSession.Modify)

        public static void Execute(PlcSoftware sw, Plan plan)
        {
            try
            {
                switch (plan.Format)
                {
                    case "sd": ExecuteDocument(sw, plan); break;
                    case "xml": ExecuteXml(sw, plan); break;
                    case "source": ExecuteSource(sw, plan); break;
                }
            }
            catch (Exception ex)
            {
                foreach (ItemResult r in plan.Results)
                    r.Fail("Importazione non riuscita: " + Errors.Text(ex));
            }
        }

        private static void ExecuteDocument(PlcSoftware sw, Plan plan)
        {
            ItemResult r = plan.Results[0];
            bool exists = plan.ExistingOwner != null;
            DirectoryInfo dir = new DirectoryInfo(Path.GetDirectoryName(plan.File));
            string docName = Path.GetFileNameWithoutExtension(plan.File);
            ImportDocumentOptions options = exists ? ImportDocumentOptions.Override : ImportDocumentOptions.None;

            if (plan.Target == "type")
            {
                PlcTypeGroup target = exists ? (PlcTypeGroup)plan.ExistingOwner : ProgramNavigator.GetOrCreateTypeGroup(sw, plan.Group);
                var result = target.Types.ImportFromDocuments(dir, docName, options);
                r.Group = ProgramNavigator.GroupPath(target);
                r.State = result.State.ToString();
                r.Messages.AddRange(result.Messages.Select(m => m.Message));
                r.Ok = result.State == DocumentResultState.Success;
            }
            else
            {
                PlcBlockGroup target = exists ? (PlcBlockGroup)plan.ExistingOwner : ProgramNavigator.GetOrCreateBlockGroup(sw, plan.Group);
                var result = target.Blocks.ImportFromDocuments(dir, docName, options);
                r.Group = ProgramNavigator.GroupPath(target);
                r.State = result.State.ToString();
                r.Messages.AddRange(result.Messages.Select(m => m.Message));
                r.Ok = result.State == DocumentResultState.Success;
            }
        }

        private static void ExecuteXml(PlcSoftware sw, Plan plan)
        {
            ItemResult r = plan.Results[0];
            bool exists = plan.ExistingOwner != null;
            FileInfo fi = new FileInfo(plan.File);
            ImportOptions options = exists ? ImportOptions.Override : ImportOptions.None;

            if (plan.Target == "type")
            {
                PlcTypeGroup target = exists ? (PlcTypeGroup)plan.ExistingOwner : ProgramNavigator.GetOrCreateTypeGroup(sw, plan.Group);
                target.Types.Import(fi, options);
                r.Group = ProgramNavigator.GroupPath(target);
            }
            else if (plan.Target == "tagtable")
            {
                PlcTagTableGroup target = exists ? (PlcTagTableGroup)plan.ExistingOwner : ProgramNavigator.GetOrCreateTagTableGroup(sw, plan.Group);
                target.TagTables.Import(fi, options);
                r.Group = ProgramNavigator.GroupPath(target);
            }
            else
            {
                PlcBlockGroup target = exists ? (PlcBlockGroup)plan.ExistingOwner : ProgramNavigator.GetOrCreateBlockGroup(sw, plan.Group);
                target.Blocks.Import(fi, options, SWImportOptions.IgnoreMissingReferencedObjects);
                r.Group = ProgramNavigator.GroupPath(target);
            }
            r.State = exists ? "Overwritten" : "Imported";
            r.Ok = true;
        }

        //La sorgente esterna e' creata con un nome univoco, usata per generare i blocchi e sempre rimossa dal progetto
        private static void ExecuteSource(PlcSoftware sw, Plan plan)
        {
            string sourceName = "TIA_Assistant_" + Path.GetFileName(plan.File);
            PlcExternalSourceComposition sources = sw.ExternalSourceGroup.ExternalSources;
            sources.Find(sourceName)?.Delete();
            PlcExternalSource source = sources.CreateFromFile(sourceName, plan.File);
            try
            {
                bool onlyTypes = plan.Results.All(r => r.Kind == "UDT");
                bool hasGroup = FileUtil.SplitGroupPath(plan.Group).Count > 0;
                if (hasGroup && onlyTypes)
                    source.GenerateBlocksFromSource((PlcTypeUserGroup)ProgramNavigator.GetOrCreateTypeGroup(sw, plan.Group), GenerateBlockOption.None);
                else if (hasGroup)
                    source.GenerateBlocksFromSource((PlcBlockUserGroup)ProgramNavigator.GetOrCreateBlockGroup(sw, plan.Group), GenerateBlockOption.None);
                else
                    source.GenerateBlocksFromSource(GenerateBlockOption.None);
            }
            finally
            {
                source.Delete();
            }

            foreach (ItemResult r in plan.Results)
            {
                if (r.Kind == "UDT")
                {
                    bool found = ProgramNavigator.FindType(sw, r.Name, out PlcTypeGroup owner) != null;
                    r.Group = found ? ProgramNavigator.GroupPath(owner) : null;
                    r.Ok = found;
                }
                else
                {
                    PlcBlock b = ProgramNavigator.FindBlock(sw, r.Name, out PlcBlockGroup owner);
                    r.Group = b != null ? ProgramNavigator.GroupPath(owner) : null;
                    r.Ok = b != null;
                    if (b != null)
                        r.Kind = b.GetType().Name;
                }
                r.State = r.Ok ? (r.State == "exists" ? "Regenerated" : "Generated") : "NotGenerated";
                if (!r.Ok)
                    r.Messages.Add("Oggetto non generato: verificare il nome dichiarato nella sorgente.");
            }
        }

        #endregion
    }
}
