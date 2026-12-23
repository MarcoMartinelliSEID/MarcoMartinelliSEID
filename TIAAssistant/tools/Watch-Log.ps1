# Segue in tempo reale il registro attivita' di TIA Assistant, con colori per tipo di evento.
# Uso (da un terminale nella cartella del progetto):
#   .\tools\Watch-Log.ps1              registro di oggi, ultime 30 righe e poi in tempo reale
#   .\tools\Watch-Log.ps1 -Tail 200    piu' righe iniziali
#   .\tools\Watch-Log.ps1 -Date 2026-12-22   registro di un altro giorno
param(
    [int]$Tail = 30,
    [string]$Date = (Get-Date -Format 'yyyy-MM-dd')
)

$root = Split-Path -Parent $PSScriptRoot
$log = Join-Path $root "logs\attivita_$Date.log"
if (-not (Test-Path $log)) {
    New-Item -ItemType Directory -Force (Split-Path $log) | Out-Null
    New-Item -ItemType File $log | Out-Null
}
Write-Host "Registro attivita': $log  (Ctrl+C per uscire)" -ForegroundColor DarkGray

Get-Content $log -Tail $Tail -Wait -Encoding UTF8 | ForEach-Object {
    $color = 'Gray'
    if ($_ -match '\| ERRORE') { $color = 'Red' }
    elseif ($_ -match '\| (ELIMINATO|SOVRASCRITTO|RIGENERATO)') { $color = 'Yellow' }
    elseif ($_ -match '\| (CREATO|GENERATO|IMPORTATO)') { $color = 'Green' }
    elseif ($_ -match '\| (COMPILATO|SALVATO|ARCHIVIATO|COLLEGATO)') { $color = 'Cyan' }
    elseif ($_ -match '\| STATO .*IN ATTESA') { $color = 'Magenta' }
    elseif ($_ -match '\| (STATO|BOT) ') { $color = 'DarkCyan' }
    elseif ($_ -match '\| CLAUDE ') { $color = 'White' }
    elseif ($_ -match '\| FILE ') { $color = 'DarkGray' }
    if ($_ -match 'CON ERRORI') { $color = 'Red' }
    Write-Host $_ -ForegroundColor $color
}
