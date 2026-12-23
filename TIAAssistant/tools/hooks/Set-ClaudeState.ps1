# Hook di Claude Code: scrive lo stato della sessione in logs\claude-state.json (letto dal bot Telegram) e,
# per gli eventi significativi, una riga nel registro attivita'.
#   UserPromptSubmit -> working   (Claude sta lavorando)
#   Notification     -> waiting   (permesso richiesto o input atteso; il messaggio e' nel dettaglio)
#   Stop             -> idle      (turno terminato)
#   SessionEnd       -> ended
# Non deve mai bloccare Claude: qualunque errore viene ignorato.
param([Parameter(Mandatory)][ValidateSet('working', 'waiting', 'idle', 'ended')][string]$State)
try {
    $root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
    $logs = Join-Path $root 'logs'
    New-Item -ItemType Directory -Force $logs | Out-Null
    $evt = $null
    try { $evt = [Console]::In.ReadToEnd() | ConvertFrom-Json } catch { }

    $detail = ''
    switch ($State) {
        'working' {
            $p = [string]$evt.prompt
            $p = ($p -replace '\s+', ' ').Trim()
            if ($p.Length -gt 120) { $p = $p.Substring(0, 120) + '...' }
            $detail = "Richiesta: $p"
        }
        'waiting' { $detail = [string]$evt.message }
        'idle'    { $detail = 'Turno completato' }
        'ended'   { $detail = 'Sessione chiusa' }
    }

    $now = Get-Date -Format 'yyyy-MM-ddTHH:mm:ss'
    $json = @{ state = $State; since = $now; detail = $detail; session = [string]$evt.session_id } | ConvertTo-Json -Compress
    $file = Join-Path $logs 'claude-state.json'
    [IO.File]::WriteAllText("$file.tmp", $json, (New-Object Text.UTF8Encoding($false)))
    Move-Item -Force "$file.tmp" $file

    $action = @{ working = 'AL LAVORO'; waiting = 'IN ATTESA'; idle = 'FINITO'; ended = 'SESSIONE CHIUSA' }[$State]
    $line = '{0} | {1} | {2} | {3} | {4} | {5}' -f (Get-Date -Format 'yyyy-MM-dd HH:mm:ss'), 'STATO '.PadRight(6), $action.PadRight(13), '-'.PadRight(10), 'Claude Code', ($detail -replace '[\r\n]+', ' ')
    $log = Join-Path $logs ('attivita_{0}.log' -f (Get-Date -Format 'yyyy-MM-dd'))
    for ($i = 0; $i -lt 5; $i++) {
        try { [IO.File]::AppendAllText($log, $line + [Environment]::NewLine, (New-Object Text.UTF8Encoding($false))); break }
        catch { Start-Sleep -Milliseconds 50 }
    }
} catch { }
exit 0
