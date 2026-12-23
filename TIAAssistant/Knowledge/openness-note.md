# Note tecniche Openness / TIA Portal V21

## Autorizzazione
- Alla prima connessione TIA Portal chiede di autorizzare `TiaAssistant.exe` ("Yes to all").
- La richiesta si ripete dopo ogni ricompilazione (controllo sull'hash). Per evitarla: `.\build.ps1 -Register`
  (scrive la AllowList in `HKLM\SOFTWARE\Siemens\Automation\Openness\AllowList`, serve l'amministratore).
- Senza conferma l'operazione termina con "Security error - The operation has timed out".
- Se l'Attach non risponde entro 3 s il server scrive nel registro `STATO | ATTESA AUTORIZZAZIONE` (e poi
  `AUTORIZZATO`): il bot Telegram la inoltra subito all'utente, anche senza /loglive. (verificato 2026-12-23)
- L'utente Windows deve appartenere al gruppo "Siemens TIA Openness".

## Formati
- **SIMATIC SD** (`.s7dcl` dichiarazioni + `.s7res` testi multilingua): formato preferito per blocchi LAD/FBD/SCL/DB
  e UDT. Import con `ImportFromDocuments`, il nome del documento è il nome del file.
- STL, GRAPH e alcuni blocchi non sono supportati da SD: l'esportazione ripiega su XML Openness.
- Le tabelle delle variabili si esportano/importano solo in XML.
- Technology object (`TechnologicalInstanceDB`, deriva da InstanceDB): esportazione solo XML (ca. 25 KB per un
  CONT_C, con la configurazione). Creazione con `TechnologicalInstanceDBComposition.Create(nome, tipo, versione)`;
  il CONT_C del progetto è V1.1. Il backup prima della cancellazione è l'XML. (verificato 2026-12-23)
- Sorgente esterna (`.scl`, `.db`, `.udt`): genera i blocchi dichiarati; la sorgente viene rimossa dal progetto.

## Comportamenti da ricordare
- Se una FC chiama un DB di istanza cancellato, la compilazione lo ricrea automaticamente. Per sostituire un DB di
  istanza con un technology object: prima rimuovere la chiamata (es. importare la FC senza la chiamata), poi
  cancellare il DB, creare il TO e reimportare la FC.
- Un blocco esistente sovrascritto resta nella sua cartella; `group` vale solo per gli oggetti nuovi.
- Compilazione, salvataggio e archiviazione non sono ammessi in transazione: il server li esegue fuori.
- Blocchi protetti da know-how (es. libreria SEID `SEID_DigitalAlarm`): l'esportazione SIMATIC SD non è ammessa,
  si ottiene solo l'XML senza il codice. Non vanno modificati. (verificato 2026-12-23)
- Sorgente SCL con TYPE e blocchi insieme: i blocchi vanno nella cartella `group`, l'UDT nella radice dei
  PLC data types. Per mettere un UDT in una cartella usare una sorgente con soli TYPE. (verificato 2026-12-23)
- Una sorgente SCL con errori semantici (es. variabile non dichiarata) genera comunque il blocco: l'errore emerge
  in compilazione, che il tool riporta con network/riga e causa. (verificato 2026-12-23)
- La transazione (un solo Annulla) è accettata da TIA per importazione SD, XML e sorgente esterna. (verificato 2026-12-23)
- `tia_delete` non rimuove le cartelle rimaste vuote: vanno cancellate a mano in TIA Portal.
- Blocchi F (safety): l'importazione/compilazione può richiedere la password safety in TIA Portal. Da gestire
  manualmente.
