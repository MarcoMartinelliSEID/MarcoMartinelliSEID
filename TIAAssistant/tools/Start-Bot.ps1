# Avvia il bot Telegram in background, se non e' gia' in esecuzione.
# Chiamato in automatico dall'hook SessionStart di Claude Code; si puo' lanciare anche a mano.
#   .\tools\Start-Bot.ps1          avvio nascosto
#   .\tools\Start-Bot.ps1 -Visible avvio in una finestra (per vedere i messaggi di diagnosi)
#   .\tools\Start-Bot.ps1 -Stop    ferma il bot
param([switch]$Visible, [switch]$Stop)
try {
    $root = Split-Path -Parent $PSScriptRoot
    $exe = Join-Path $root 'telegram-bot\bin\TiaAssistant.Bot.exe'
    $running = Get-Process 'TiaAssistant.Bot' -ErrorAction SilentlyContinue

    if ($Stop) {
        if ($running) { $running | Stop-Process -Force; Write-Output 'Bot Telegram fermato.' } else { Write-Output 'Bot Telegram non in esecuzione.' }
        exit 0
    }
    if ($running) { Write-Output "Bot Telegram gia' in esecuzione (PID $($running.Id))."; exit 0 }
    if (-not (Test-Path $exe)) { Write-Output 'Bot Telegram non compilato: eseguire .\build.ps1'; exit 0 }
    if (-not (Test-Path (Join-Path $root 'config\telegram.json'))) { Write-Output 'Bot Telegram non configurato: manca config\telegram.json'; exit 0 }

    $style = if ($Visible) { 'Normal' } else { 'Hidden' }
    $p = Start-Process -FilePath $exe -WorkingDirectory (Split-Path $exe) -WindowStyle $style -PassThru
    Write-Output "Bot Telegram avviato (PID $($p.Id))."
} catch { Write-Output "Avvio bot non riuscito: $($_.Exception.Message)" }
exit 0
