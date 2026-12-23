using System;
using System.Collections.Generic;
using System.Linq;
using Siemens.Engineering;
using TiaAssistant.Common.Config;
using TiaAssistant.Common.Logging;

namespace TiaAssistant.Openness
{
    /// <summary>
    /// Connessione persistente a un'istanza di TIA Portal. Il collegamento (Attach) avviene alla prima richiesta e resta
    /// attivo per tutta la sessione di Claude Code; se TIA Portal viene chiuso o riaperto ci si ricollega da soli.
    /// Tutte le chiamate Openness avvengono sullo stesso thread (il server elabora una richiesta alla volta).
    /// </summary>
    public sealed class TiaSession : IDisposable
    {
        public static TiaSession Instance { get; } = new TiaSession();

        private TiaPortal portal;
        private int processId;
        private string projectPath;

        public PlcCatalog Plcs { get; } = new PlcCatalog();

        public bool IsAttached => portal != null;
        public int ProcessId => processId;

        /// <summary>Istanze di TIA Portal in esecuzione (non richiede Attach, quindi nessuna richiesta di autorizzazione).</summary>
        public static List<object> ListProcesses()
        {
            List<object> list = new List<object>();
            foreach (TiaPortalProcess p in TiaPortal.GetProcesses())
            {
                string project = null, mode = null;
                try { project = p.ProjectPath?.FullName; } catch { }
                try { mode = p.Mode.ToString(); } catch { }
                list.Add(new { id = p.Id, project, mode });
            }
            return list;
        }

        /// <summary>Si collega a un'istanza: per id di processo, per nome (o parte del percorso) del progetto, oppure all'unica aperta.</summary>
        public Project Connect(int? pid = null, string projectHint = null)
        {
            Disconnect();
            List<TiaPortalProcess> processes = TiaPortal.GetProcesses().ToList();
            if (processes.Count == 0)
                throw new InvalidOperationException("Nessuna istanza di TIA Portal in esecuzione: aprire TIA Portal con il progetto.");

            TiaPortalProcess chosen;
            if (pid.HasValue)
            {
                chosen = processes.FirstOrDefault(p => p.Id == pid.Value)
                         ?? throw new InvalidOperationException("Nessuna istanza di TIA Portal con id " + pid.Value + ".");
            }
            else if (!string.IsNullOrWhiteSpace(projectHint))
            {
                chosen = processes.FirstOrDefault(p => SafeProjectPath(p).IndexOf(projectHint, StringComparison.OrdinalIgnoreCase) >= 0)
                         ?? throw new InvalidOperationException("Nessuna istanza di TIA Portal con un progetto che contenga \"" + projectHint + "\".");
            }
            else
            {
                List<TiaPortalProcess> withProject = processes.Where(p => SafeProjectPath(p).Length > 0).ToList();
                if (withProject.Count > 1)
                    throw new InvalidOperationException("Piu' istanze di TIA Portal con un progetto aperto: indicare processId o project. Istanze: " +
                        string.Join("; ", withProject.Select(p => p.Id + " = " + SafeProjectPath(p))));
                chosen = withProject.FirstOrDefault() ?? processes[0];
            }

            Log.Info("Attach a TIA Portal, processo " + chosen.Id + " (" + SafeProjectPath(chosen) + ")");
            portal = AttachWithAuthorizationNotice(chosen);
            processId = chosen.Id;
            TiaPortal attached = portal;
            portal.Disposed += (s, e) =>
            {
                //anche la nostra Disconnect genera l'evento: si segnala solo una chiusura da parte di TIA Portal
                if (ReferenceEquals(portal, attached))
                {
                    Log.Warn("TIA Portal ha chiuso la connessione.");
                    Reset();
                }
            };
            return Project;
        }

        /// <summary>
        /// Attach a TIA Portal. Se dopo 3 s non ha ancora risposto, TIA Portal sta chiedendo all'utente di autorizzare
        /// l'accesso Openness: lo si scrive nel registro attivita' (il bot Telegram lo inoltra subito).
        /// </summary>
        private static TiaPortal AttachWithAuthorizationNotice(TiaPortalProcess process)
        {
            int noticed = 0;
            string project = System.IO.Path.GetFileNameWithoutExtension(SafeProjectPath(process));
            using (new System.Threading.Timer(_ =>
            {
                if (System.Threading.Interlocked.Exchange(ref noticed, 1) == 0)
                    ActivityLog.Write("STATO", "ATTESA AUTORIZZAZIONE", "-", project,
                        "TIA Portal chiede di autorizzare l'accesso Openness di TiaAssistant.exe: confermare (Yes to all)");
            }, null, 3000, System.Threading.Timeout.Infinite))
            {
                try
                {
                    TiaPortal attached = process.Attach();
                    if (System.Threading.Interlocked.Exchange(ref noticed, 1) == 1)
                        ActivityLog.Write("STATO", "AUTORIZZATO", "-", project, "accesso Openness concesso");
                    return attached;
                }
                catch (Exception ex)
                {
                    if (System.Threading.Interlocked.Exchange(ref noticed, 1) == 1)
                        ActivityLog.Write("STATO", "ERRORE AUTORIZZAZIONE", "-", project, Errors.Text(ex));
                    throw;
                }
            }
        }

        public void Disconnect()
        {
            TiaPortal current = portal;
            Reset(); //prima del Dispose: l'evento Disposed non viene scambiato per una chiusura di TIA Portal
            if (current != null)
            {
                try { current.Dispose(); } catch { }
            }
        }

        private void Reset()
        {
            portal = null;
            processId = 0;
            projectPath = null;
            Plcs.Clear();
        }

        /// <summary>Progetto aperto nell'istanza collegata (collegamento automatico se necessario).</summary>
        public Project Project
        {
            get
            {
                EnsureAlive();
                if (portal == null)
                    Connect();
                Project project = portal.Projects.FirstOrDefault();
                if (project == null)
                    throw new InvalidOperationException("TIA Portal e' in esecuzione ma non ha un progetto aperto: aprire il progetto.");
                string path = project.Path?.FullName;
                if (!string.Equals(path, projectPath, StringComparison.OrdinalIgnoreCase))
                {
                    //progetto cambiato (o prima richiesta): l'elenco dei PLC va ricostruito
                    projectPath = path;
                    Plcs.Clear();
                }
                return project;
            }
        }

        public TiaPortal Portal
        {
            get
            {
                Project.ToString(); //garantisce collegamento e progetto
                return portal;
            }
        }

        private void EnsureAlive()
        {
            if (portal == null)
                return;
            try
            {
                int unused = portal.Projects.Count;
            }
            catch (Exception ex)
            {
                Log.Warn("Connessione a TIA Portal non piu' valida, nuovo collegamento: " + ex.Message);
                Reset();
            }
        }

        /// <summary>
        /// Esegue una modifica con accesso esclusivo (TIA Portal mostra un avviso e blocca l'interfaccia) e, se abilitato,
        /// in una transazione: in TIA Portal l'intera operazione si annulla con un solo "Annulla". Se l'operazione non e'
        /// ammessa in transazione, la transazione viene annullata e l'operazione ripetuta senza.
        /// Non usare per compilazione, salvataggio o archiviazione (non ammesse in transazione): vedi <see cref="Exclusive"/>.
        /// </summary>
        public T Modify<T>(string description, Func<T> action)
        {
            Project project = Project;
            string text = "TIA Assistant: " + description;
            using (ExclusiveAccess access = portal.ExclusiveAccess(text))
            {
                if (!AssistantConfig.Current.UseTransactions)
                    return action();
                try
                {
                    using (Transaction transaction = access.Transaction(project, text))
                    {
                        T result = action();
                        transaction.CommitOnDispose();
                        return result;
                    }
                }
                catch (EngineeringNotSupportedException ex)
                {
                    Log.Warn("Operazione non ammessa in transazione, ripetuta senza (" + ex.Message + ")");
                    return action();
                }
            }
        }

        /// <summary>Accesso esclusivo senza transazione (compilazione, salvataggio, archiviazione).</summary>
        public T Exclusive<T>(string description, Func<T> action)
        {
            Project.ToString();
            using (portal.ExclusiveAccess("TIA Assistant: " + description))
                return action();
        }

        private static string SafeProjectPath(TiaPortalProcess p)
        {
            try { return p.ProjectPath?.FullName ?? ""; } catch { return ""; }
        }

        public void Dispose()
        {
            Disconnect();
        }
    }
}
