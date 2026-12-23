# CLAUDE.md — TIA Assistant

Assistente allo sviluppo software PLC Siemens (TIA Portal V21) per SEID S.r.l.
Claude Code lavora sul progetto aperto in TIA Portal tramite il server MCP `tia`
(`bin/TiaAssistant.exe --mcp`, configurato in `.mcp.json`). Nessuna API key: si usa solo l'abbonamento Claude Code.

## Struttura

| Cartella | Contenuto | Chi scrive |
|---|---|---|
| `src/TiaAssistant.Openness/` | codice Openness: sessione TIA, PLC, import/export/compilazione | sviluppo |
| `src/TiaAssistant.Common/` | utility: JSON, file, percorsi, log, configurazione | sviluppo |
| `src/TiaAssistant.Server/` | server MCP (stdio) e riga di comando; catalogo dei tool in `Tools/TiaTools.cs` | sviluppo |
| `ProjectDocs/` | documentazione di commessa: FA, specifiche, I/O list, P&ID, cause & effect | **utente** (Claude legge, non modifica) |
| `Knowledge/` | regole, convenzioni, note tecniche, decisioni (file .md) | utente e Claude |
| `workspace/src/` | sorgenti generati da Claude prima dell'importazione | Claude |
| `workspace/export/` | blocchi esportati da TIA Portal | server |
| `workspace/backup/` | copia automatica degli oggetti prima di sovrascriverli o cancellarli | server |
| `workspace/archive/` | archivi di progetto .zap21 | server |
| `logs/` | `attivita_<data>.log` (registro per l'utente) e `tia-assistant_<data>.log` (tecnico) | server, hook |
| `telegram-bot/` | bot Telegram: registro, stato di Claude, avvisi sul telefono (exe in `telegram-bot/bin/`) | sviluppo |
| `tools/` | script: avvio bot, registro in tempo reale, AllowList Openness, hook | sviluppo |
| `config/tia-assistant.json` | cartella DLL Openness, PLC predefinito, backup, transazioni | utente |

## Bot Telegram

La prima cosa da fare in ogni sessione è avviare il bot Telegram (`telegram-bot/`). L'hook `SessionStart` lo avvia
in automatico; se non risulta attivo (processo `TiaAssistant.Bot`), eseguire `tools/Start-Bot.ps1`.
Lo stato di Claude (al lavoro / in attesa / finito) è scritto dagli hook in `logs/claude-state.json` e letto dal bot.
Il token è in `config/telegram.json`: non copiarlo in altri file, log o messaggi.

## Prima di sviluppare

1. Verificare che il bot Telegram sia attivo (vedi sopra).
2. Leggere `Knowledge/README.md` e i file di `Knowledge/` pertinenti (convenzioni SEID, regole di commessa).
3. Leggere i documenti di `ProjectDocs/` pertinenti all'attività. Per PDF lunghi leggere solo le sezioni necessarie.
4. `tia_status` per verificare progetto e PLC collegati.
5. Registrare l'inizio dell'attività con `log_event` (action `ATTIVITA`).

## Flusso di lavoro

1. **Analisi**: `tia_list_program` (con filtri), `tia_list_tags`, `tia_export` dei blocchi di riferimento.
   Usare blocchi esistenti simili come modello di stile, struttura e nomi.
2. **Sviluppo**: scrivere i sorgenti in `workspace/src/<attività>/`.
   Formato preferito: SIMATIC SD (`<nome>.s7dcl` + `<nome>.s7res`), stesso stile dei file esportati.
   Alternative: `.scl` (sorgente esterna) per SCL puro; XML Openness per UDT e casi non supportati da SD.
3. **Importazione**: `tia_import` con `files`, `group` per gli oggetti nuovi, `overwrite: true` solo per modificare
   oggetti esistenti. Compila automaticamente e restituisce errori e avvisi.
4. **Correzione**: correggere gli errori di compilazione e reimportare finché `ok` è true.
5. **Chiusura**: riassumere all'utente cosa è stato creato o modificato. Non salvare il progetto senza richiesta.

## Registro attività (logs/attivita_<data>.log)

L'utente segue il lavoro su questo file (`tools/Watch-Log.ps1` o bot Telegram `/log`, `/loglive`). Origini delle righe:
- `STATO`: inizio/fine turno e attese di input, dagli hook di Claude Code. `BOT`: avvio e associazione del bot.
- `TIA`: ogni operazione su TIA Portal, registrata automaticamente dal server (creato, sovrascritto, eliminato, compilato, backup).
- `FILE`: ogni file scritto/modificato in `workspace/src`, `Knowledge`, `ProjectDocs`, registrato dall'hook.
- `CLAUDE`: eventi di sviluppo dichiarati con `log_event`. Usarlo per: inizio attività (`ATTIVITA`), documenti
  analizzati (`ANALISI`), scelte progettuali (`DECISIONE`), sorgenti pronti (`SVILUPPO`), esito verifiche
  (`VERIFICA`), punti da chiarire con l'utente (`DOMANDA`). Una riga breve e significativa, senza duplicare le
  operazioni TIA già registrate.

## Regole

- **Mai** operazioni online, download sul PLC o modifiche hardware: il server non le espone e non vanno simulate.
- `tia_delete` solo su richiesta esplicita dell'utente. `tia_save_project` solo su richiesta.
- Prima di modifiche estese (molti blocchi) proporre `tia_archive_project`.
- Non sovrascrivere blocchi che non fanno parte dell'attività. In caso di dubbio chiedere.
- Gli offset dei DB letti dall'HMI non si cambiano: si rinominano gli spare (vedere `Knowledge/`).
- I documenti in `ProjectDocs/` sono riservati: non inviarli a servizi esterni.
- Non eseguire `git commit` e non proporlo.
- Le nuove regole emerse durante il lavoro (confermate dall'utente) vanno scritte in `Knowledge/`.
- Ogni modifica è annullabile in TIA Portal con un solo "Annulla" per chiamata (transazione), e ha un backup in
  `workspace/backup/`: indicarlo all'utente in caso di errori.

## Note tecniche Openness

Vedere `Knowledge/openness-note.md`. In sintesi:
- Dopo ogni ricompilazione di `TiaAssistant.exe` TIA Portal chiede di nuovo l'autorizzazione Openness
  (o eseguire `build.ps1 -Register` come amministratore).
- Per ricompilare il server: chiudere la sessione Claude Code (l'exe è in uso), poi `.\build.ps1`.
- Prove senza Claude: `bin\TiaAssistant.exe call <tool> "<json>"`, elenco con `bin\TiaAssistant.exe tools`.
