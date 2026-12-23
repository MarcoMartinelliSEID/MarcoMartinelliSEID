using TiaAssistant.Common.Logging;
using TiaAssistant.Openness;
using TiaAssistant.Server.Mcp;

namespace TiaAssistant.Server.Tools
{
    /// <summary>
    /// Catalogo dei tool esposti a Claude Code. Le descrizioni sono le istruzioni che Claude legge: devono dire quando
    /// usare il tool e cosa aspettarsi. La logica sta in TiaAssistant.Openness.TiaOperations.
    /// </summary>
    public static class TiaTools
    {
        private const string PlcArg = "Nome del PLC (software, dispositivo o modulo). Omettere se il progetto ha un solo PLC o se e' impostato defaultPlc.";

        public static ToolRegistry Build()
        {
            ToolRegistry r = new ToolRegistry();

            // ---------------- Connessione ----------------
            r.Add("tia_status",
                "Stato: istanze di TIA Portal in esecuzione, progetto collegato, elenco dei PLC. Primo tool da usare in ogni sessione.",
                new Schema().Bool("connect", "Collegarsi al progetto se non ancora collegati (default true).", true),
                a => TiaOperations.Status(a.Bool("connect", true)), readOnly: true);

            r.Add("tia_connect",
                "Collega (o ricollega) a un'istanza di TIA Portal. Necessario solo con piu' istanze aperte; altrimenti il collegamento e' automatico.",
                new Schema().Int("processId", "Id del processo TIA Portal (da tia_status).")
                            .Str("project", "Nome o parte del percorso del progetto."),
                a => TiaOperations.Connect(a.Int("processId"), a.Str("project")), readOnly: true);

            r.Add("tia_disconnect",
                "Rilascia la connessione a TIA Portal (TIA Portal resta aperto).",
                Schema.Empty, a => TiaOperations.Disconnect(), readOnly: true);

            r.Add("tia_list_plcs",
                "Elenco dei PLC del progetto (nome, dispositivo, modulo, cartella dispositivi, tipo).",
                new Schema().Bool("refresh", "Rileggere la configurazione hardware (dopo modifiche fatte in TIA Portal).", false),
                a => TiaOperations.ListPlcs(a.Bool("refresh", false)), readOnly: true);

            // ---------------- Lettura ----------------
            r.Add("tia_list_program",
                "Elenco compatto di blocchi (OB/FB/FC/DB), UDT e tabelle delle variabili con numero, linguaggio, cartella e consistenza. " +
                "Usare i filtri sui progetti grandi.",
                new Schema().Str("plc", PlcArg)
                            .Str("filter", "Filtro sul nome: sottostringa, oppure caratteri jolly * e ? (es. \"FC_*\").")
                            .List("kinds", "Tipi da includere: FB, FC, OB, DB, GlobalDB, InstanceDB, UDT, TagTable.")
                            .Str("group", "Solo oggetti in questa cartella TIA e sottocartelle (es. \"Valvole/SOV\")."),
                a => TiaOperations.ListProgram(a.Str("plc"), a.Str("filter"), a.List("kinds"), a.Str("group")), readOnly: true);

            r.Add("tia_list_tags",
                "Variabili PLC (tabella, nome, tipo, indirizzo, commento) in forma compatta. Il filtro vale su nome e indirizzo (es. \"%I10.*\").",
                new Schema().Str("plc", PlcArg)
                            .Str("table", "Filtro sul nome della tabella.")
                            .Str("filter", "Filtro su nome o indirizzo della variabile.")
                            .Bool("comments", "Includere i commenti (piu' lento).", true)
                            .Int("max", "Numero massimo di variabili (default 2000)."),
                a => TiaOperations.ListTags(a.Str("plc"), a.Str("table"), a.Str("filter"), a.Bool("comments", true), a.Int("max") ?? 2000), readOnly: true);

            r.Add("tia_list_technology_objects",
                "Technology object del PLC (es. CONT_C, PID_Compact), con tutti gli attributi se richiesti (tipo, versione, ...).",
                new Schema().Str("plc", PlcArg)
                            .Str("filter", "Filtro sul nome.")
                            .Bool("attributes", "Includere gli attributi.", false),
                a => TiaOperations.ListTechnologyObjects(a.Str("plc"), a.Str("filter"), a.Bool("attributes", false)), readOnly: true);

            r.Add("tia_export",
                "Esporta blocchi, UDT, tabelle delle variabili e technology object su file per leggerli o modificarli. Formato auto = SIMATIC SD (.s7dcl/.s7res), " +
                "con ripiego su XML se non supportato (es. STL, GRAPH, blocchi protetti); tag table e technology object sempre XML. I file conservano la struttura delle cartelle TIA. " +
                "Default: workspace/export/<PLC>/.",
                new Schema().Str("plc", PlcArg)
                            .List("names", "Nomi degli oggetti da esportare.")
                            .Str("group", "Esporta tutti i blocchi di questa cartella TIA (con sottocartelle); \"*\" = intero programma.")
                            .Str("folder", "Cartella di destinazione (relativa alla radice del progetto o assoluta).")
                            .Str("format", "auto (default), sd, xml.", false, "auto", "sd", "xml"),
                a => TiaOperations.Export(a.Str("plc"), a.List("names"), a.Str("group"), a.Str("folder"), a.Str("format", "auto")), readOnly: true);

            // ---------------- Modifica ----------------
            r.Add("tia_import",
                "Importa file nel PLC e (di default) compila gli oggetti importati riportando errori e avvisi. Tipo dedotto dal file: " +
                ".s7dcl (+ .s7res con lo stesso nome) = SIMATIC SD blocco/UDT; .xml = XML Openness blocco/UDT/tag table; " +
                ".scl/.db/.udt/.awl = sorgente esterna (genera i blocchi dichiarati). Un oggetto esistente e' sovrascritto solo con " +
                "overwrite = true, resta nella sua cartella e viene prima salvato in workspace/backup. Tutte le modifiche della chiamata " +
                "sono una sola transazione (un solo Annulla in TIA Portal).",
                new Schema().Str("plc", PlcArg)
                            .List("files", "Percorsi dei file (relativi alla radice del progetto o assoluti), es. workspace/src/QIC/QIC_22116.s7dcl.", true)
                            .Str("group", "Cartella TIA per gli oggetti nuovi (creata se manca), es. \"Claude/Test\". Vuoto = radice.")
                            .Bool("overwrite", "Sovrascrivere oggetti esistenti.", false)
                            .Bool("compile", "Compilare dopo l'importazione.", true),
                a => TiaOperations.Import(a.Str("plc"), a.RequiredList("files"), a.Str("group"), a.Bool("overwrite", false), a.Bool("compile", true)));

            r.Add("tia_compile",
                "Compila gli oggetti indicati oppure, senza nomi, l'intero software del PLC. Riporta errori e avvisi (verbose: anche le informazioni).",
                new Schema().Str("plc", PlcArg)
                            .List("names", "Blocchi, UDT o technology object; vuoto = intero software PLC.")
                            .Bool("verbose", "Includere i messaggi informativi.", false),
                a => TiaOperations.Compile(a.Str("plc"), a.List("names"), a.Bool("verbose", false)));

            r.Add("tia_delete",
                "Cancella blocchi, UDT, tabelle delle variabili o technology object (prima ne esporta un backup in workspace/backup). " +
                "Usare solo su richiesta esplicita dell'utente.",
                new Schema().Str("plc", PlcArg).List("names", "Nomi degli oggetti da cancellare.", true),
                a => TiaOperations.Delete(a.Str("plc"), a.RequiredList("names")), destructive: true);

            r.Add("tia_create_instance_db",
                "Crea un DB di istanza (numero automatico) per un FB. Non sovrascrive blocchi esistenti.",
                new Schema().Str("plc", PlcArg)
                            .Str("name", "Nome del DB di istanza.", true)
                            .Str("fb", "Nome dell'FB.", true)
                            .Str("group", "Cartella TIA di destinazione (creata se manca).")
                            .Bool("compile", "Compilare dopo la creazione.", true),
                a => TiaOperations.CreateInstanceDb(a.Str("plc"), a.RequiredStr("name"), a.RequiredStr("fb"), a.Str("group"), a.Bool("compile", true)));

            r.Add("tia_create_technology_object",
                "Crea un technology object (es. type CONT_C, version 1.1; vedere tia_list_technology_objects per tipi e versioni in uso). " +
                "Non sovrascrive oggetti esistenti.",
                new Schema().Str("plc", PlcArg)
                            .Str("name", "Nome del technology object.", true)
                            .Str("type", "Tipo, es. CONT_C, PID_Compact.", true)
                            .Str("version", "Versione, es. 1.1.", true)
                            .Bool("compile", "Compilare dopo la creazione.", true),
                a => TiaOperations.CreateTechnologyObject(a.Str("plc"), a.RequiredStr("name"), a.RequiredStr("type"), a.RequiredStr("version"), a.Bool("compile", true)));

            // ---------------- Progetto ----------------
            r.Add("tia_save_project",
                "Salva il progetto TIA Portal. Solo su richiesta dell'utente.",
                Schema.Empty, a => TiaOperations.Save());

            r.Add("tia_archive_project",
                "Crea un archivio compresso del progetto (.zap21). Consigliato prima di modifiche estese. Default: workspace/archive/.",
                new Schema().Str("folder", "Cartella di destinazione.").Str("name", "Nome dell'archivio (default <progetto>_<data>)."),
                a => TiaOperations.Archive(a.Str("folder"), a.Str("name")));

            // ---------------- Registro attivita' ----------------
            r.Add("log_event",
                "Scrive un evento di sviluppo nel registro attivita' dell'utente (logs/attivita_<data>.log), PRIMA o indipendentemente " +
                "dalle operazioni su TIA Portal: inizio attivita', documenti analizzati, decisioni, sorgenti generate, dubbi aperti. " +
                "Le operazioni su TIA Portal sono registrate automaticamente: non duplicarle.",
                new Schema().Str("action", "Categoria dell'evento.", true, "ATTIVITA", "ANALISI", "DECISIONE", "SVILUPPO", "VERIFICA", "DOMANDA", "NOTA")
                            .Str("subject", "Oggetto (blocco, documento, funzione), es. \"FC QIC_22116\".", true)
                            .Str("details", "Descrizione breve (una riga)."),
                a =>
                {
                    ActivityLog.Dev(a.RequiredStr("action"), a.RequiredStr("subject"), a.Str("details"));
                    return new { logged = true, file = ActivityLog.CurrentFile };
                }, readOnly: true);

            return r;
        }
    }
}
