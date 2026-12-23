# TF26040 — VERTEX Bioenergy (Teixeiro), liquefazione CO2

Progetto TIA: `C:\Users\Win10\Desktop\TIAProj\ref\TF26040SW01\TF26040SW01.ap21`
Documenti di origine: `C:\Users\Win10\Desktop\TIAProj\TF26040 (VERTEX)\` (da copiare in `ProjectDocs/TF26040/`).

## Regole (2026-12-23, richiesta utente)
- PID CONT_C come technology object V1.1; permissivi nella prima network; DB elementi a offset fissi
  (vedi `../seid-convenzioni.md`).
- DB elementi: layout MAN/spare/DY/.../RESERVED_REMOTE_ACK/MAN_VAL/OUT/OUT_NEG/TRACK/MUL_FACT/spare_9..12/RAMP/PIC,
  166 byte, non ottimizzati. Riferimento: `ZIC_2206_A`. Nuove variabili rinominando spare_x / PIC.Static_x.

## Stato del progetto TIA (2026-12-23)
La compilazione completa di CPUA riporta 23 errori preesistenti, in blocchi non toccati da TIA Assistant:
FC12005, FC12021, FC12051, FC12061 (02_CMP_CO2) e FC13002, FC13005, FC13021, FC13051 (NH3).
Cause principali: `"NH3_ProgramUtils".FakeCmnFO` non definita (15), `PDI_2244.Alm_Hi` non definita, network LAD
incomplete. Archivio di riferimento: `workspace/archive/TF26040SW01_pre_test_TIAAssistant.zap21`.

## Punti aperti FA (Clauger 41103057-A-00A0-JI-E0019 rev 02 draft 2, 16/10/2026)
Da chiarire con Clauger prima del codice definitivo; nel frattempo parametri modificabili.
1. Setpoint mancanti ("?" pag. 119): LXL-2221, TXH/TXL-2202-B (Continental), IXH-2255, IXHH-2255, IXH-2258;
   TXL-2208-B "> 35 °C" da chiarire con Mycom. Verificare pagg. 120-122.
2. Regolazione Vi compressore NH3 CP-2241, step 7: "to be confirm with Mycom".
3. Sigle incoerenti: CP-2226/CP-2206; P-2223/P-2233; PIC-22335 per PV-22246; pompa olio NH3 P-2242/P-2246/P-9209;
   E-224/E-2204; PIC-2204/PIC-2244.
4. Segnali di scambio Clauger <-> Vertex (cap. 6.4) tutti "to confirm"; Thermal Oxidizer "ready (to be confirm)".
5. Qualità gas autocisterna (pag. 42): soglie "< …" non valorizzate.
6. Fan blower "F … & F …" non identificati, step 9 Grafcet blower.
