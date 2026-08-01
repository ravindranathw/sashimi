#Requires -Version 5.1
<#
.SYNOPSIS
    Points the already-installed `no-estimates` MCP server at a different backlog file, without
    repacking or reinstalling the tool.

.DESCRIPTION
    install.ps1 packs+installs the noestimates-mcp tool AND writes the backlog path into your VS Code
    USER mcp.json. Most of the time you only need the second part. This script:
      1. Copies the new backlog file into the existing data directory (same folder the current backlog
         lives in, read from mcp.json).
      2. Updates NOESTIMATES_BACKLOG_FILE (and NOESTIMATES_TICKET_SOURCE=excel) in mcp.json.
      3. Best-effort stops any running noestimates-mcp.exe process so VS Code relaunches it with the
         new env on the next tool call. If your client doesn't auto-relaunch, use its "Restart Server"
         action or reload the window.

    Requires that install.ps1 has already registered a `no-estimates` server in mcp.json once.

.PARAMETER BacklogFile
    Path to the new backlog export (.csv or .xlsx). Prompted for if omitted.

.EXAMPLE
    ./switch-backlog.ps1 -BacklogFile C:\exports\jira-new.csv
#>
[CmdletBinding()]
param(
    [string]$BacklogFile
)

$ErrorActionPreference = 'Stop'

function Fail($message) { Write-Host "ERROR: $message" -ForegroundColor Red; exit 1 }

# --- 1. Resolve the new backlog file ---------------------------------------------------------------
if (-not $BacklogFile) { $BacklogFile = Read-Host "Path to the new backlog file (.csv or .xlsx)" }
$BacklogFile = $BacklogFile.Trim('"', ' ')
if (-not (Test-Path -LiteralPath $BacklogFile -PathType Leaf)) { Fail "Backlog file not found: '$BacklogFile'." }
$ext = [IO.Path]::GetExtension($BacklogFile)
if ($ext -ne '.csv' -and $ext -ne '.xlsx') {
    Write-Host "WARNING: '$BacklogFile' is neither .csv nor .xlsx. The server reads .csv as text and everything else as Excel." -ForegroundColor Yellow
}

# --- 2. Load the existing VS Code USER mcp.json and find the no-estimates server --------------------
$mcpConfig = Join-Path $env:APPDATA 'Code/User/mcp.json'
if (-not (Test-Path -LiteralPath $mcpConfig)) {
    Fail "No mcp.json found at '$mcpConfig'. Run install.ps1 first to register the server."
}
$json = Get-Content -LiteralPath $mcpConfig -Raw | ConvertFrom-Json
$server = $json.servers.'no-estimates'
if ($null -eq $server) {
    Fail "No 'no-estimates' server entry in '$mcpConfig'. Run install.ps1 first to register it."
}

# --- 3. Copy the new backlog into the existing data directory ---------------------------------------
# NOESTIMATES_STATE_ROOT is <DataDir>\state, so its parent is the data directory install.ps1 created.
$stateRoot = $server.env.NOESTIMATES_STATE_ROOT
$dataDir = if ($stateRoot) { Split-Path $stateRoot -Parent } else { Split-Path $BacklogFile -Parent }
New-Item -ItemType Directory -Force -Path $dataDir | Out-Null

$backlogDest = Join-Path $dataDir ([IO.Path]::GetFileName($BacklogFile))
Copy-Item -LiteralPath $BacklogFile -Destination $backlogDest -Force
Write-Host "Copied backlog to $backlogDest" -ForegroundColor Green

# --- 4. Update mcp.json in place ---------------------------------------------------------------------
$server.env.NOESTIMATES_BACKLOG_FILE = $backlogDest
if (-not $server.env.NOESTIMATES_TICKET_SOURCE) {
    $server.env | Add-Member -NotePropertyName 'NOESTIMATES_TICKET_SOURCE' -NotePropertyValue 'excel' -Force
} else {
    $server.env.NOESTIMATES_TICKET_SOURCE = 'excel'
}
$json | ConvertTo-Json -Depth 100 | Set-Content -LiteralPath $mcpConfig -Encoding UTF8
Write-Host "Updated NOESTIMATES_BACKLOG_FILE in $mcpConfig" -ForegroundColor Green

# --- 5. Best-effort restart: stop the running server process so the host relaunches it --------------
$toolExe = $server.command
$stopped = $false
if ($toolExe) {
    $procName = [IO.Path]::GetFileNameWithoutExtension($toolExe)
    $running = Get-Process -Name $procName -ErrorAction SilentlyContinue |
        Where-Object { $_.Path -eq $toolExe }
    foreach ($proc in $running) {
        Write-Host "Stopping running server process (PID $($proc.Id))..." -ForegroundColor Cyan
        Stop-Process -Id $proc.Id -Force -Confirm:$false
        $stopped = $true
    }
}

Write-Host ""
Write-Host "Done." -ForegroundColor Green
Write-Host "  Backlog:  $backlogDest"
if ($stopped) {
    Write-Host "  Stopped the running server process; your MCP client should relaunch it automatically on the next tool call." -ForegroundColor DarkGray
} else {
    Write-Host "  No running server process found (or it wasn't already running)." -ForegroundColor DarkGray
}
Write-Host "  If tools still show the old backlog, use your client's 'Restart Server' action or reload the window." -ForegroundColor DarkGray
