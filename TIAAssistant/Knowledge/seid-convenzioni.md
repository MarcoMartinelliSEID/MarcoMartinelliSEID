# Convenzioni SEID di sviluppo PLC

> Bozza iniziale: da completare dall'utente con lo standard SEID (nomi blocchi, numerazione, layout network,
> commenti, gestione allarmi, interfaccia HMI).

## Generali
- Nei progetti esistenti prendere come modello blocchi analoghi già presenti (stile, nomi, struttura delle network).
- I valori incerti o non ancora definiti in FA vanno parametrizzati (variabili modificabili), mai costanti,
  e segnalati all'utente.
- Commenti in inglese salvo diversa indicazione della commessa.

## Struttura FC di elemento
- La network dei **permissivi** è la prima della FC, se possibile. (2026-12-23, richiesta utente)

## DB letti dall'HMI
- Struttura e offset dei DB letti dall'HMI non si modificano: l'HMI indirizza per offset assoluto.
- Le nuove variabili si ottengono **rinominando gli spare**, mai accodando campi.
- Prima di importare un DB di questo tipo confrontare la sequenza dei tipi con un DB di riferimento esportato.
- In caso di dubbio chiedere all'utente. (2026-12-23, richiesta utente)

## Regolatori PID
- Le istanze CONT_C sono **technology object** (CONT_C V1.1, cartella Technology objects), mai DB di istanza
  normali. (2026-12-23, richiesta utente)
