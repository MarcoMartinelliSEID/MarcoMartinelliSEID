# Registra bin\TiaAssistant.exe nella AllowList di TIA Portal Openness, cosi' TIA Portal non chiede
# l'autorizzazione a ogni ricompilazione. Richiede PowerShell come amministratore.
# Da rieseguire dopo ogni ricompilazione (il controllo e' sull'hash del file). build.ps1 lo propone in automatico.
#Requires -RunAsAdministrator
param(
    [string]$Exe = (Join-Path (Split-Path -Parent $PSScriptRoot) 'bin\TiaAssistant.exe')
)

$Exe = [IO.Path]::GetFullPath($Exe)
if (-not (Test-Path $Exe)) { throw "Eseguibile non trovato: $Exe (compilare prima con build.ps1)" }

$file = Get-Item $Exe
$sha = [Security.Cryptography.SHA256]::Create()
$stream = [IO.File]::OpenRead($Exe)
try { $hash = [Convert]::ToBase64String($sha.ComputeHash($stream)) } finally { $stream.Dispose() }
$modified = $file.LastWriteTimeUtc.ToString('yyyy/MM/dd HH:mm:ss.fff')

$key = "HKLM:\SOFTWARE\Siemens\Automation\Openness\AllowList\$($file.Name)\Entry"
New-Item -Path $key -Force | Out-Null
Set-ItemProperty -Path $key -Name Path -Value $Exe
Set-ItemProperty -Path $key -Name DateModified -Value $modified
Set-ItemProperty -Path $key -Name FileHash -Value $hash
Write-Host "Registrato in AllowList Openness: $Exe" -ForegroundColor Green
Write-Host "  DateModified $modified  FileHash $hash"
