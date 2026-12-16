# One PC, everything:          scripts\launch.ps1
# Host PC for a LAN game:      scripts\launch.ps1 -Lan -Roles Client,Router -NoAttacker
# Guest PC with two windows:   scripts\launch.ps1 -Join 192.168.1.20 -Roles Firewall,Dns -NoAttacker
# Guest PC, attacker only:     scripts\launch.ps1 -Join 192.168.1.20 -Roles ""
param(
    [int]$Port = 5000,
    [string]$Join = "",                                   # address of the PC running the server
    [switch]$Lan,                                         # accept connections from other PCs
    [string[]]$Roles = @("Client", "Router", "Firewall", "Dns"),   # GUI windows to open here
    [switch]$NoAttacker,                                  # do not open the attacker terminal here
    [switch]$ServerOnly,
    [switch]$NoAutostart
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot

Write-Host "Building..."
dotnet build "$root\PacketLand.slnx" -c Release --nologo -v quiet
if ($LASTEXITCODE -ne 0) { throw "Build failed." }

function Start-Proj([string]$Project, [string[]]$ProgramArgs) {
    $path = "$root\src\$Project"
    if (-not (Test-Path $path)) {
        Write-Warning "$Project was not found, skipping it."
        return
    }
    # The path is quoted because folders such as "Computer Networks" contain spaces.
    $all = @("run", "--no-build", "-c", "Release", "--project", "`"$path`"", "--") + $ProgramArgs
    Start-Process dotnet -ArgumentList $all
}

$serverAddress = if ($Join) { $Join } else { "127.0.0.1" }
$roleList = ($Roles | Where-Object { $_ -and $_.Trim() }) -join ","

if (-not $Join) {
    $bind = if ($Lan) { "0.0.0.0" } else { "127.0.0.1" }
    $serverArgs = @("--port", "$Port", "--bind", $bind)
    if ($NoAutostart) { $serverArgs += "--no-autostart" }
    Start-Proj "PacketLand.Server" $serverArgs

    if ($Lan) { Write-Host "Server window opened. It prints the addresses other PCs should use." }
    if ($ServerOnly) { return }
}

if ($roleList.Length -gt 0) {
    Start-Proj "PacketLand.Client" @("--host", $serverAddress, "--port", "$Port", "--roles", $roleList)
}

if (-not $NoAttacker) {
    Start-Proj "PacketLand.AttackerCli" @("--host", $serverAddress, "--port", "$Port")
}