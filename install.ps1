#Requires -Version 5.1
<#
.SYNOPSIS
    Installs the no-estimates MCP server as a .NET tool and registers it with VS Code
    (GitHub Copilot) so you can run it from any repo without cloning or context-switching.

.DESCRIPTION
    Run once after cloning the repo. The script:
      1. Packs the `noestimates-mcp` tool from this repo.
      2. Asks for your Jira backlog CSV, a data directory, and a directory to install the tool into
         (so it never has to touch the locked-down default location on C:).
      3. Installs the tool to that directory and copies the CSV into the data directory.
      4. Adds/updates a `no-estimates` server in your VS Code USER mcp.json, pointing at the tool's FULL
         PATH, so every workspace sees it. Your other MCP servers are left untouched.

    Because the tool is installed to a `--tool-path` you choose and the config references its full path,
    nothing is written to %USERPROFILE%\.dotnet\tools and the tool does NOT need to be on your PATH.

.PARAMETER BacklogCsv
    Path to your Jira backlog export (.csv). Prompted for if omitted.

.PARAMETER DataDir
    Directory where the backlog + planning state are stored (NOT your user home). Prompted for if omitted.

.PARAMETER ToolPath
    Directory to install the `noestimates-mcp` tool into (via `dotnet tool install --tool-path`). Use this
    when your org blocks the default global-tool location (%USERPROFILE%\.dotnet\tools on C:). Prompted for
    if omitted, defaulting to <DataDir>\tools.

.EXAMPLE
    ./install.ps1
    ./install.ps1 -BacklogCsv C:\exports\jira.csv -DataDir D:\noestimates-data -ToolPath D:\noestimates-data\tools
#>
[CmdletBinding()]
param(
    [string]$BacklogCsv,
    [string]$DataDir,
    [string]$ToolPath
)

$ErrorActionPreference = 'Stop'
$repoRoot = $PSScriptRoot

function Fail($message) { Write-Host "ERROR: $message" -ForegroundColor Red; exit 1 }

# --- 0. Prerequisite check ------------------------------------------------------------------------
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    Fail "The .NET SDK ('dotnet') was not found on PATH. Install .NET 8 SDK from https://dotnet.microsoft.com/download and re-run."
}

# --- 1. Pack the tool -----------------------------------------------------------------------------
$nupkgDir = Join-Path $repoRoot 'nupkg'
$mcpProject = Join-Path $repoRoot 'src/NoEstimates.Mcp/NoEstimates.Mcp.csproj'

Write-Host "Packing NoEstimates.Mcp (Release)..." -ForegroundColor Cyan
dotnet pack $mcpProject -c Release -o $nupkgDir | Out-Host
if ($LASTEXITCODE -ne 0) { Fail "dotnet pack failed. If a running server is holding a file lock, close it and re-run." }

# --- 2. Resolve the backlog CSV -------------------------------------------------------------------
if (-not $BacklogCsv) { $BacklogCsv = Read-Host "Path to your Jira backlog CSV file" }
$BacklogCsv = $BacklogCsv.Trim('"', ' ')
if (-not (Test-Path -LiteralPath $BacklogCsv -PathType Leaf)) { Fail "Backlog CSV not found: '$BacklogCsv'." }
if ([IO.Path]::GetExtension($BacklogCsv) -ne '.csv') {
    Write-Host "WARNING: '$BacklogCsv' is not a .csv file. The server reads .csv as text and everything else as Excel." -ForegroundColor Yellow
}

# --- 3. Resolve the data directory (NOT user home) ------------------------------------------------
if (-not $DataDir) { $DataDir = Read-Host "Directory to store the backlog and planning state (e.g. D:\noestimates-data)" }
$DataDir = $DataDir.Trim('"', ' ')
if (-not $DataDir) { Fail "A data directory is required." }

$stateDir = Join-Path $DataDir 'state'
New-Item -ItemType Directory -Force -Path $DataDir  | Out-Null
New-Item -ItemType Directory -Force -Path $stateDir | Out-Null

$backlogDest = Join-Path $DataDir ([IO.Path]::GetFileName($BacklogCsv))
Copy-Item -LiteralPath $BacklogCsv -Destination $backlogDest -Force
Write-Host "Copied backlog to $backlogDest" -ForegroundColor Green

# --- 4. Install the tool to a writable path (NOT the locked-down default profile) -----------------
# The default `--global` location is %USERPROFILE%\.dotnet\tools on C:, which many orgs block. Install
# to a `--tool-path` directory you can write to instead, and point the MCP config at its full path so
# the tool never needs to be on PATH.
if (-not $ToolPath) {
    $default = Join-Path $DataDir 'tools'
    $answer  = Read-Host "Directory to install the noestimates-mcp tool [$default]"
    $ToolPath = if ([string]::IsNullOrWhiteSpace($answer)) { $default } else { $answer }
}
$ToolPath = $ToolPath.Trim('"', ' ')
New-Item -ItemType Directory -Force -Path $ToolPath | Out-Null

$toolExe = Join-Path $ToolPath 'noestimates-mcp.exe'
Write-Host "Installing the 'noestimates-mcp' tool to $ToolPath ..." -ForegroundColor Cyan
# A tool-path install is idempotent only via the right verb: `update` if already present, else `install`.
if (Test-Path -LiteralPath $toolExe) {
    dotnet tool update  NoEstimates.Mcp --tool-path $ToolPath --add-source $nupkgDir | Out-Host
} else {
    dotnet tool install NoEstimates.Mcp --tool-path $ToolPath --add-source $nupkgDir | Out-Host
}
if ($LASTEXITCODE -ne 0) { Fail "Installing the tool to '$ToolPath' failed. See the dotnet output above." }
if (-not (Test-Path -LiteralPath $toolExe)) { Fail "Expected tool executable not found at '$toolExe'." }

# --- 5. Register the server in the VS Code USER mcp.json -------------------------------------------
$mcpConfigDir = Join-Path $env:APPDATA 'Code/User'
$mcpConfig    = Join-Path $mcpConfigDir 'mcp.json'
New-Item -ItemType Directory -Force -Path $mcpConfigDir | Out-Null

if (Test-Path -LiteralPath $mcpConfig) {
    $json = Get-Content -LiteralPath $mcpConfig -Raw | ConvertFrom-Json
} else {
    $json = [pscustomobject]@{ servers = [pscustomobject]@{} }
}
# Accessing a missing property returns $null in PowerShell, so this covers both "no servers key" and "null".
if ($null -eq $json.servers) {
    $json | Add-Member -NotePropertyName 'servers' -NotePropertyValue ([pscustomobject]@{}) -Force
}

$entry = [pscustomobject]@{
    type    = 'stdio'
    command = $toolExe   # full path — the tool need not be on PATH
    args    = @()
    env     = [pscustomobject]@{
        NOESTIMATES_STATE_ROOT    = $stateDir
        NOESTIMATES_TICKET_SOURCE = 'excel'
        NOESTIMATES_BACKLOG_FILE  = $backlogDest
    }
}
$json.servers | Add-Member -NotePropertyName 'no-estimates' -NotePropertyValue $entry -Force

$json | ConvertTo-Json -Depth 100 | Set-Content -LiteralPath $mcpConfig -Encoding UTF8
Write-Host "Registered 'no-estimates' in $mcpConfig" -ForegroundColor Green

# --- 6. Done --------------------------------------------------------------------------------------
Write-Host ""
Write-Host "Setup complete." -ForegroundColor Green
Write-Host "  Backlog:  $backlogDest"
Write-Host "  State:    $stateDir"
Write-Host "  Tool:     $toolExe"
Write-Host ""
Write-Host "Next steps:" -ForegroundColor Cyan
Write-Host "  1. Restart VS Code, open ANY repo, switch Copilot to Agent mode,"
Write-Host "     and confirm the 'no-estimates' tools are toggled on."
Write-Host "  2. Ask Copilot to slice a Jira key, e.g. 'slice PROJ-123'."
Write-Host ""
Write-Host "The MCP config points at the tool's full path, so it does NOT need to be on your PATH." -ForegroundColor DarkGray
Write-Host "To point at a different backlog later, just re-run this script." -ForegroundColor DarkGray
