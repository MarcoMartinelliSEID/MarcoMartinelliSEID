using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Siemens.Engineering;
using Siemens.Engineering.SW;
using Siemens.Engineering.SW.Blocks;
using Siemens.Engineering.SW.TechnologicalObjects;
using Siemens.Engineering.SW.Tags;
using Siemens.Engineering.SW.Types;
using TiaAssistant.Common.Config;
using TiaAssistant.Common.IO;
using TiaAssistant.Common.Logging;
using TiaAssistant.Openness.Model;
using TiaAssistant.Openness.Software;

namespace TiaAssistant.Openness
{
    /// <summary>
    /// Operazioni di alto livello esposte come tool MCP. Ogni metodo: risolve progetto e PLC, esegue backup prima di
    /// sovrascrivere o cancellare, applica le modifiche in accesso esclusivo / transazione, compila e restituisce un
    /// esito strutturato. Nessun metodo esegue download sul PLC o operazioni online.
    /// </summary>
    public static class TiaOperations
    {
        private static TiaSession S => TiaSession.Instance;

        #region Connessione

        public static object Status(bool connect)
        {
            List<object> processes = TiaSession.ListProcesses();
            if (!connect || processes.Count == 0)
                return new { attached = S.IsAttached, processes };
            Project project = S.Project;
            return new
            {
                attached = true,
                processId = S.ProcessId,
                project = project.Name,
                projectPath = project.Path?.FullName,
                plcs = S.Plcs.List(project),
                defaultPlc = AssistantConfig.Current.DefaultPlc,
                processes
            };
        }

        public static object Connect(int? processId, string project)
        {
            Project p = S.Connect(processId, project);
            ActivityLog.Tia("COLLEGATO", null, p.Name, p.Path?.FullName + " (processo " + S.ProcessId + ")");
            return new { attached = true, processId = S.ProcessId, project = p.Name, projectPath = p.Path?.FullName, plcs = S.Plcs.List(p) };
        }

        public static object Disconnect()
        {
            S.Disconnect();
            return new { attached = false };
        }

        public static List<PlcInfo> ListPlcs(bool refresh)
        {
            return S.Plcs.List(S.Project, refresh);
        }

        private static (PlcSoftware Sw, OperationResult Result) Begin(string plc)
        {
            Project project = S.Project;
            var (sw, info) = S.Plcs.Resolve(project, plc);
            return (sw, new OperationResult { Project = project.Name, Plc = info.Name });
        }

        #endregion

        #region Lettura

        public static object ListProgram(string plc, string filter, List<string> kinds, string group)
        {
            var (sw, res) = Begin(plc);
            List<ProgramItem> items = ProgramNavigator.List(sw, filter, kinds, group);
            return new { project = res.Project, plc = res.Plc, count = items.Count, items };
        }

        public static object ListTags(string plc, string table, string filter, bool comments, int max)
        {
            var (sw, res) = Begin(plc);
            List<TagInfo> tags = TagReader.Read(sw, table, filter, comments, max, out bool truncated);
            return new { project = res.Project, plc = res.Plc, count = tags.Count, truncated, tags };
        }

        public static object ListTechnologyObjects(string plc, string filter, bool attributes)
        {
            var (sw, res) = Begin(plc);
            List<object> items = TechnologyObjects.List(sw, filter, attributes);
            return new { project = res.Project, plc = res.Plc, count = items.Count, items };
        }

        /// <summary>Esporta oggetti per nome e/o tutti i blocchi di una cartella TIA (group, "*" = intero programma).</summary>
        public static OperationResult Export(string plc, List<string> names, string group, string folder, string format)
        {
            var (sw, res) = Begin(plc);
            string target = string.IsNullOrWhiteSpace(folder)
                ? Path.Combine(Workspace.ExportDir, FileUtil.SafeFileName(res.Plc))
                : Workspace.Resolve(folder);
            Directory.CreateDirectory(target);
            res.Folder = Workspace.Relative(target);

            List<string> all = new List<string>(names ?? new List<string>());
            if (!string.IsNullOrWhiteSpace(group))
            {
                PlcBlockGroup g = group.Trim() == "*" ? sw.BlockGroup : ProgramNavigator.FindBlockGroup(sw, group);
                if (g == null)
                    throw new InvalidOperationException("Cartella blocchi \"" + group + "\" non trovata.");
                string basePath = group.Trim() == "*" ? "" : string.Join("/", FileUtil.SplitGroupPath(group));
                all.AddRange(ProgramNavigator.BlocksIn(g, basePath).Select(x => x.Block.Name));
            }
            if (all.Count == 0)
                throw new ArgumentException("Indicare \"names\" e/o \"group\".");

            foreach (string name in all.Distinct(StringComparer.OrdinalIgnoreCase))
                res.Items.Add(Safe(name, () => Exporter.Export(sw, name, target, format)));
            res.Finish();
            //esportazione = sola lettura: una riga riassuntiva, piu' una per ogni oggetto non esportato
            ActivityLog.Tia("ESPORTATO", res.Plc, res.Items.Count(i => i.Ok) + " oggetti",
                "in " + res.Folder + (string.IsNullOrWhiteSpace(group) ? "" : " | cartella TIA " + group));
            foreach (ItemResult i in res.Items.Where(i => !i.Ok))
                ActivityLog.Tia("ERRORE EXPORT", res.Plc, i.Name, i.Messages.LastOrDefault());
            return res;
        }

        #endregion

        #region Modifica

        public static OperationResult Import(string plc, List<string> files, string group, bool overwrite, bool compile)
        {
            var (sw, res) = Begin(plc);
            List<Importer.Plan> plans = files.Select(f => Importer.Prepare(sw, f, group, overwrite)).ToList();
            List<Importer.Plan> ready = plans.Where(p => p.Ready).ToList();

            //backup degli oggetti che verranno sovrascritti
            string backup = null;
            foreach (ItemResult r in ready.SelectMany(p => p.Results).Where(r => r.State == "exists"))
            {
                if (!AssistantConfig.Current.BackupBeforeOverwrite)
                    break;
                backup = backup ?? NewBackupFolder(res.Plc);
                r.Backup = BackupOne(sw, r.Name, backup);
            }

            if (ready.Count > 0)
            {
                S.Modify("importazione di " + ready.Count + " file", () =>
                {
                    foreach (Importer.Plan p in ready)
                        Importer.Execute(sw, p);
                    return true;
                });
            }

            res.Items.AddRange(plans.SelectMany(p => p.Results));
            if (compile)
                CompileItems(sw, res.Items.Where(i => i.Ok).ToList());
            if (backup != null)
                res.Messages.Add("Backup degli oggetti sovrascritti: " + Workspace.Relative(backup));
            Record(res, "IMPORTATO");
            Log.Info("Import " + string.Join(", ", files) + " -> " + (res.Finish().Ok ? "OK" : "con errori"));
            return res;
        }

        /// <summary>Compila gli oggetti indicati; senza nomi compila l'intero software del PLC.</summary>
        public static OperationResult Compile(string plc, List<string> names, bool verbose)
        {
            var (sw, res) = Begin(plc);
            if (names == null || names.Count == 0)
            {
                CompileReport report = S.Exclusive("compilazione software " + res.Plc, () => Compiler.Compile(sw, res.Plc, verbose));
                res.Items.Add(new ItemResult { Name = res.Plc, Kind = "PlcSoftware", Action = "COMPILATO", Ok = Compiler.Passed(report), State = report.State, Compile = report });
                Record(res.Finish(), "COMPILATO");
                return res;
            }
            res.Items.AddRange(names.Select(n => new ItemResult { Name = n, Ok = true, Action = "COMPILATO" }));
            CompileItems(sw, res.Items, verbose);
            Record(res.Finish(), "COMPILATO");
            return res;
        }

        /// <summary>Cancella blocchi, UDT, tag table o technology object, dopo averne esportato un backup.</summary>
        public static OperationResult Delete(string plc, List<string> names)
        {
            var (sw, res) = Begin(plc);
            string backup = NewBackupFolder(res.Plc);
            foreach (string name in names)
            {
                ItemResult r = new ItemResult { Name = name, Action = "ELIMINATO" };
                res.Items.Add(r);
                r.Backup = BackupOne(sw, name, backup);
            }
            S.Modify("cancellazione di " + names.Count + " oggetti", () =>
            {
                foreach (ItemResult r in res.Items)
                    DeleteOne(sw, r);
                return true;
            });
            res.Messages.Add("Backup: " + Workspace.Relative(backup));
            Record(res.Finish(), "ELIMINATO");
            return res;
        }

        private static void DeleteOne(PlcSoftware sw, ItemResult r)
        {
            try
            {
                PlcBlock block = ProgramNavigator.FindBlock(sw, r.Name, out PlcBlockGroup bg);
                if (block != null)
                {
                    r.Kind = block.GetType().Name;
                    r.Group = ProgramNavigator.GroupPath(bg);
                    block.Delete();
                    r.Ok = true;
                    return;
                }
                PlcType type = ProgramNavigator.FindType(sw, r.Name, out PlcTypeGroup tg);
                if (type != null)
                {
                    r.Kind = "UDT";
                    r.Group = ProgramNavigator.GroupPath(tg);
                    type.Delete();
                    r.Ok = true;
                    return;
                }
                PlcTagTable table = ProgramNavigator.FindTagTable(sw, r.Name, out PlcTagTableGroup gg);
                if (table != null)
                {
                    r.Kind = "TagTable";
                    r.Group = ProgramNavigator.GroupPath(gg);
                    table.Delete();
                    r.Ok = true;
                    return;
                }
                TechnologicalInstanceDB to = TechnologyObjects.Find(sw, r.Name);
                if (to != null)
                {
                    r.Kind = "TechnologyObject";
                    r.Messages.Add("Attributi prima della cancellazione: " + string.Join("; ", TechnologyObjects.Attributes(to).Select(kv => kv.Key + "=" + kv.Value)));
                    to.Delete();
                    r.Ok = true;
                    return;
                }
                r.Fail("Oggetto non trovato.");
            }
            catch (Exception ex)
            {
                r.Fail(Errors.Text(ex));
            }
        }

        public static OperationResult CreateInstanceDb(string plc, string name, string fb, string group, bool compile)
        {
            var (sw, res) = Begin(plc);
            ItemResult r = new ItemResult { Name = name, Kind = "InstanceDB", Action = "CREATO" };
            res.Items.Add(r);
            if (ProgramNavigator.FindBlock(sw, name, out PlcBlockGroup existingOwner) != null)
                return Fail(res, NotCreated(r).Fail("Esiste gia' un blocco \"" + name + "\" in \"" + ProgramNavigator.GroupPath(existingOwner) + "\": non creato."));
            if (!(ProgramNavigator.FindBlock(sw, fb, out _) is FB))
                return Fail(res, r.Fail("FB \"" + fb + "\" non trovato."));

            InstanceDB db = S.Modify("creazione DB di istanza " + name, () =>
            {
                PlcBlockGroup target = ProgramNavigator.GetOrCreateBlockGroup(sw, group);
                r.Group = ProgramNavigator.GroupPath(target);
                return target.Blocks.CreateInstanceDB(name, true, 1, fb);
            });
            r.State = "Creato DB" + db.Number + ", istanza di " + fb;
            r.Ok = true;
            if (compile)
                CompileItems(sw, res.Items);
            Record(res.Finish(), "CREATO");
            return res;
        }

        public static OperationResult CreateTechnologyObject(string plc, string name, string type, string version, bool compile)
        {
            var (sw, res) = Begin(plc);
            ItemResult r = new ItemResult { Name = name, Kind = "TechnologyObject", Action = "CREATO" };
            res.Items.Add(r);
            if (ProgramNavigator.FindBlock(sw, name, out _) != null || TechnologyObjects.Find(sw, name) != null)
                return Fail(res, NotCreated(r).Fail("Esiste gia' un blocco o technology object \"" + name + "\": non creato."));

            TechnologicalInstanceDB to = S.Modify("creazione technology object " + name, () => TechnologyObjects.Create(sw, name, type, version));
            r.Group = "Technology objects";
            r.State = "Creato " + type + " V" + version + ", DB" + to.Number;
            r.Ok = true;
            if (compile)
            {
                r.Compile = S.Exclusive("compilazione " + name, () => Compiler.Compile(to, name));
                r.Ok = Compiler.Passed(r.Compile);
            }
            Record(res.Finish(), "CREATO");
            return res;
        }

        #endregion

        #region Progetto

        public static object Save()
        {
            Project project = S.Project;
            S.Exclusive("salvataggio progetto", () => { project.Save(); return true; });
            ActivityLog.Tia("SALVATO", null, project.Name, project.Path?.FullName);
            return new { saved = true, project = project.Name, path = project.Path?.FullName };
        }

        public static object Archive(string folder, string name)
        {
            Project project = S.Project;
            string target = string.IsNullOrWhiteSpace(folder) ? Workspace.ArchiveDir : Workspace.Resolve(folder);
            Directory.CreateDirectory(target);
            string file = string.IsNullOrWhiteSpace(name) ? project.Name + "_" + FileUtil.Timestamp() : FileUtil.SafeFileName(name.Trim());
            if (!Path.HasExtension(file))
                file += AssistantConfig.Current.ArchiveExtension;
            S.Exclusive("archiviazione progetto", () =>
            {
                project.Archive(new DirectoryInfo(target), file, ProjectArchivationMode.Compressed);
                return true;
            });
            string full = Path.Combine(target, file);
            ActivityLog.Tia(File.Exists(full) ? "ARCHIVIATO" : "ERRORE ARCHIVIO", null, project.Name, Workspace.Relative(full));
            return new { archived = File.Exists(full), file = Workspace.Relative(full), sizeKb = File.Exists(full) ? new FileInfo(full).Length / 1024 : 0 };
        }

        #endregion

        #region Supporto

        //Compila gli oggetti (prima gli UDT, poi i blocchi): un errore di compilazione rende l'oggetto non ok
        private static void CompileItems(PlcSoftware sw, List<ItemResult> items, bool verbose = false)
        {
            if (items.Count == 0)
                return;
            S.Exclusive("compilazione di " + items.Count + " oggetti", () =>
            {
                foreach (ItemResult r in items.OrderBy(i => i.Kind == "UDT" ? 0 : 1))
                {
                    try
                    {
                        IEngineeringServiceProvider target = (IEngineeringServiceProvider)ProgramNavigator.FindBlock(sw, r.Name, out _)
                            ?? (IEngineeringServiceProvider)ProgramNavigator.FindType(sw, r.Name, out _)
                            ?? TechnologyObjects.Find(sw, r.Name);
                        if (target == null)
                        {
                            if (r.Kind != "TagTable")
                                r.Fail("Oggetto non trovato per la compilazione.");
                            continue;
                        }
                        r.Compile = Compiler.Compile(target, r.Name, verbose);
                        if (!Compiler.Passed(r.Compile))
                            r.Ok = false;
                    }
                    catch (Exception ex)
                    {
                        r.Fail("Compilazione non riuscita: " + Errors.Text(ex));
                    }
                }
                return true;
            });
        }

        private static string NewBackupFolder(string plc)
        {
            string folder = Path.Combine(Workspace.BackupDir, FileUtil.Timestamp() + "_" + FileUtil.SafeFileName(plc));
            Directory.CreateDirectory(folder);
            return folder;
        }

        private static string BackupOne(PlcSoftware sw, string name, string folder)
        {
            try
            {
                ItemResult b = Exporter.Export(sw, name, folder, "auto", mirrorGroups: false);
                return b.Ok ? string.Join(", ", b.Files) : "backup non riuscito: " + string.Join("; ", b.Messages);
            }
            catch (Exception ex)
            {
                return "backup non riuscito: " + Errors.Text(ex);
            }
        }

        private static ItemResult Safe(string name, Func<ItemResult> action)
        {
            try
            {
                return action();
            }
            catch (Exception ex)
            {
                return new ItemResult { Name = name }.Fail(Errors.Text(ex));
            }
        }

        //oggetto gia' esistente: rifiuto voluto, non un errore
        private static ItemResult NotCreated(ItemResult r)
        {
            r.Action = "NON CREATO";
            return r;
        }

        private static OperationResult Fail(OperationResult res, ItemResult r)
        {
            Record(res.Finish(), r.Action);
            return res;
        }

        /// <summary>Una riga di registro per oggetto: azione, cartella, esito compilazione, backup, eventuale errore.</summary>
        private static void Record(OperationResult res, string defaultAction)
        {
            foreach (ItemResult i in res.Items)
            {
                string action = i.Action ?? defaultAction;
                List<string> parts = new List<string>();
                if (!string.IsNullOrEmpty(i.Group))
                    parts.Add("cartella " + i.Group);
                if (i.Compile != null)
                    parts.Add("compilazione " + (i.Compile.Errors == 0 ? "OK" : "CON ERRORI") + " (" + i.Compile.Errors + " err, " + i.Compile.Warnings + " avvisi)");
                if (!string.IsNullOrEmpty(i.Backup))
                    parts.Add("backup " + i.Backup);
                if (!i.Ok && i.Messages.Count > 0)
                    parts.Add(i.Messages.Last());
                ActivityLog.Tia(i.Ok || action.StartsWith("NON ") ? action : "ERRORE " + action, res.Plc, ((i.Kind ?? "") + " " + i.Name).Trim(), string.Join(" | ", parts));
            }
        }

        #endregion
    }
}
