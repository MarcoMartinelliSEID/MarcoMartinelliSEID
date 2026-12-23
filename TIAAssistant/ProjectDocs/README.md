# ProjectDocs — documentazione di commessa

Inserire qui i documenti di progetto da cui Claude ricava i requisiti:

- Functional Analysis / descrizione funzionale
- Specifiche tecniche e di controllo
- I/O list (FileMaster), lista allarmi, cause & effect
- P&ID, schemi di principio
- Verbali e chiarimenti del cliente

Suggerimenti:
- Una sottocartella per commessa o per argomento (es. `TF26040/FA/`, `TF26040/IO/`).
- Formati più leggibili da Claude: PDF con testo selezionabile, DOCX, XLSX, MD, TXT. Le scansioni sono lette come immagini (più lente, meno affidabili).
- Indicare nel nome la revisione (es. `FA_TF26040_rev03.pdf`); rimuovere o spostare in `_superati/` le revisioni vecchie.

Claude legge questa cartella ma non modifica i documenti. Il contenuto non è versionato (`.gitignore`) ed è riservato.
