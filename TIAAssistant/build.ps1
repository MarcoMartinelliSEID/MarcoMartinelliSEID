# Compila TIA Assistant in bin\ (percorso usato da .mcp.json).
# Uso:  .\build.ps1            compila in Release
#       .\build.ps1 -Register  compila e registra l'eseguibile nella AllowList Openness (chiede i diritti di amministratore)
# Nota: chiudere prima Claude Code (o il server MCP "tia") se e' in esecuzione, altrimenti bin\TiaAssistant.exe e' bloccato.
param([switch]$Register)

$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

$running = Get-Process TiaAssistant -ErrorAction SilentlyContinue
if ($running) {
    Write-Host "TiaAssistant.exe e' in esecuzione (PID $($running.Id -join ', ')): chiudere la sessione di Claude Code o usare /mcp per fermare il server." -ForegroundColor Yellow
    exit 1
}

dotnet build TiaAssistant.sln -c Release -nologo
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
Write-Host "Compilato: $PSScriptRoot\bin\TiaAssistant.exe" -ForegroundColor Green

if ($Register) {
    Start-Process powershell -Verb RunAs -Wait -ArgumentList "-NoProfile -ExecutionPolicy Bypass -File `"$PSScriptRoot\tools\Register-OpennessAllowList.ps1`""
} else {
    Write-Host "Alla prima connessione TIA Portal chiedera' l'autorizzazione Openness (oppure: .\build.ps1 -Register)." -ForegroundColor DarkGray
}
