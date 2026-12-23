# Hook PostToolUse di Claude Code: registra nel registro attivita' ogni file scritto o modificato da Claude
# nelle cartelle di lavoro (workspace\src, Knowledge, ProjectDocs). Riceve su stdin il JSON dell'evento.
# Non deve mai bloccare Claude: qualunque errore viene ignorato.
try {
    $root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
    $evt = [Console]::In.ReadToEnd() | ConvertFrom-Json
    $path = $evt.tool_input.file_path
    if (-not $path) { exit 0 }

    $full = [IO.Path]::GetFullPath($path)
    if (-not $full.StartsWith($root, [StringComparison]::OrdinalIgnoreCase)) { exit 0 }
    $rel = $full.Substring($root.Length).TrimStart('\', '/')
    if ($rel -notmatch '^(workspace\\src|Knowledge|ProjectDocs)\\') { exit 0 }

    $action = if ($evt.tool_name -eq 'Write') { 'FILE SCRITTO' } else { 'FILE MODIFICATO' }
    $line = '{0} | {1} | {2} | {3} | {4}' -f (Get-Date -Format 'yyyy-MM-dd HH:mm:ss'), 'FILE  ', $action.PadRight(13), '-'.PadRight(10), $rel
    $log = Join-Path $root ('logs\attivita_{0}.log' -f (Get-Date -Format 'yyyy-MM-dd'))
    New-Item -ItemType Directory -Force (Split-Path $log) | Out-Null

    for ($i = 0; $i -lt 5; $i++) {
        try { [IO.File]::AppendAllText($log, $line + [Environment]::NewLine, (New-Object Text.UTF8Encoding($false))); break }
        catch { Start-Sleep -Milliseconds 50 }
    }
} catch { }
exit 0
