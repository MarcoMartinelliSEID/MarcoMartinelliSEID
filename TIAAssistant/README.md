# TIA Assistant

Sviluppo software PLC Siemens (TIA Portal V21) con Claude Code.
SEID S.r.l. — uso interno.

Claude Code legge la documentazione di commessa, genera i blocchi e li importa, compila e verifica direttamente nel
progetto aperto in TIA Portal, tramite le API Openness. Non serve una API key: si usa l'abbonamento di Claude Code.

## Come funziona

```
Claude Code (VS Code) ──MCP stdio──> bin\TiaAssistant.exe ──Openness──> TIA Portal V21 (progetto aperto)
        │                                   │
        ├─ legge ProjectDocs\, Knowledge\   ├─ backup automatico in workspace\backup\
        └─ scrive workspace\src\            └─ registro attività in logs\attivita_<data>.log
```

Claude Code avvia da solo il server `tia` quando si apre questa cartella (`.mcp.json`).
Il server resta collegato a TIA Portal per tutta la sessione.

## Requisiti

- TIA Portal V21 con Openness; utente Windows nel gruppo **Siemens TIA Openness**
- .NET SDK (per compilare) — target .NET Framework 4.8, imposto da Openness V21
- Claude Code (estensione VS Code o CLI)

## Avvio

1. Compilare: `.\build.ps1` (oppure `.\build.ps1 -Register` per evitare la richiesta di autorizzazione Openness).
2. Aprire TIA Portal con il progetto.
3. Aprire questa cartella in VS Code e avviare Claude Code; alla prima apertura approvare il server MCP `tia`.
4. Alla prima connessione TIA Portal chiede di autorizzare `TiaAssistant.exe`: rispondere **Yes to all**.

## Cartelle

| Cartella | Uso |
|---|---|
| `ProjectDocs\` | **inserire qui** FA, specifiche, I/O list, P&ID, cause & effect della commessa |
| `Knowledge\` | regole e convenzioni (.md) — scritte da lei o da Claude |
| `workspace\src\` | sorgenti generati da Claude prima dell'importazione |
| `workspace\export\` | blocchi esportati da TIA Portal |
| `workspace\backup\` | copia di ogni oggetto prima che venga sovrascritto o cancellato |
| `workspace\archive\` | archivi di progetto .zap21 |
| `logs\` | registro attività e log tecnico |
| `config\tia-assistant.json` | impostazioni (PLC predefinito, backup, transazioni, cartella DLL Openness) |
| `telegram-bot\` | bot Telegram (registro, stato di Claude, avvisi) |
| `tools\` | script: avvio bot, registro in tempo reale, AllowList Openness, hook di Claude Code |
| `src\` | codice sorgente: `TiaAssistant.Openness` (Openness), `TiaAssistant.Common` (utility), `TiaAssistant.Server` (MCP) |

## Registro attività

Ogni operazione è registrata in `logs\attivita_<data>.log`, una riga per evento:

```
2026-12-23 10:14:02 | CLAUDE | ATTIVITA      | -          | Logica QIC-22116 | da FA cap. 4.2
2026-12-23 10:21:40 | FILE   | FILE SCRITTO  | -          | workspace\src\QIC\QIC_22116.s7dcl
2026-12-23 10:22:05 | TIA    | SOVRASCRITTO  | PLC_1      | FC QIC_22116 | cartella PID | compilazione OK (0 err, 1 avvisi) | backup workspace\backup\...
2026-12-23 10:25:11 | TIA    | ELIMINATO     | PLC_1      | InstanceDB QIC_22116_DB | cartella PID | backup ...
```

Per seguirlo in tempo reale, con colori (verde creato, giallo sovrascritto/eliminato, rosso errori):

```powershell
.\tools\Watch-Log.ps1
```

In alternativa basta aprire il file in VS Code, che lo aggiorna da solo.

## Bot Telegram

Cartella `telegram-bot\`. Si avvia da solo all'apertura di ogni sessione di Claude Code (hook `SessionStart`);
a mano: `.\tools\Start-Bot.ps1` (`-Visible` per vedere la finestra, `-Stop` per fermarlo).

Prima associazione: aprire la chat con il bot in Telegram e inviare `/start`. La prima chat che lo fa viene
registrata in `config\telegram.json`; tutte le altre sono ignorate. Per cambiare telefono svuotare `allowedChatIds`.

| Comando | Risposta |
|---|---|
| `/stato` | Claude sta lavorando, attende un input (con il motivo) o ha finito, e da quanto; TIA Portal e server MCP attivi; ultimo evento |
| `/log` | registro dell'ultima ora (`/log 15` = ultimi 15 minuti) |
| `/loglive` / `/stop` | registro in tempo reale / fermo |
| `/errori` | errori di oggi (operazioni fallite, compilazioni con errori) |
| `/riepilogo` | conteggio di oggetti creati, sovrascritti, eliminati, compilazioni, errori |
| `/file` | invia il file del registro di oggi |
| `/notifiche on\|off` | avvisi automatici quando Claude attende un input o termina il lavoro (default: attivi) |

Quando TIA Portal chiede di autorizzare l'accesso Openness (prima connessione o dopo una ricompilazione), il bot invia
sempre un avviso, anche senza `/loglive` e con le notifiche disattivate: il lavoro resta fermo finché non si conferma
in TIA Portal con **Yes to all**. Segue un secondo messaggio quando l'autorizzazione è concessa.

Lo stato di Claude è scritto dagli hook di Claude Code in `logs\claude-state.json`.
Il token è solo in `config\telegram.json` (escluso dal versionamento).

## Sicurezza delle modifiche

- Gli oggetti esistenti si sovrascrivono solo con conferma esplicita (`overwrite`), dopo un backup automatico.
- Ogni chiamata di importazione è una transazione: in TIA Portal si annulla con un solo **Annulla**.
- Durante le modifiche TIA Portal mostra un avviso di accesso esclusivo.
- Importazioni, cancellazioni, creazioni, salvataggio e archiviazione chiedono conferma in Claude Code
  (`.claude/settings.json`); letture, esportazioni e compilazioni no.
- Nessuna operazione online o download sul PLC.

## Tool disponibili

`bin\TiaAssistant.exe tools` mostra l'elenco aggiornato.

| Tool | Tipo |
|---|---|
| `tia_status`, `tia_connect`, `tia_disconnect`, `tia_list_plcs` | connessione |
| `tia_list_program`, `tia_list_tags`, `tia_list_technology_objects`, `tia_export` | lettura |
| `tia_import`, `tia_compile`, `tia_create_instance_db`, `tia_create_technology_object` | modifica |
| `tia_delete` | modifica distruttiva (con backup) |
| `tia_save_project`, `tia_archive_project` | progetto |
| `log_event` | registro attività |

Prova manuale di un tool: `bin\TiaAssistant.exe call tia_list_program "{\"filter\":\"FC_*\"}"`
