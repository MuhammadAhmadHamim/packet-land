param(
    [string]$ServerHost = "127.0.0.1",   # $Host is a reserved name in PowerShell
    [int]$Port = 5000,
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

$serverArgs = @("--port", "$Port", "--bind", $ServerHost)
if ($NoAutostart) { $serverArgs += "--no-autostart" }
Start-Proj "PacketLand.Server" $serverArgs

if ($ServerOnly) { return }

Start-Proj "PacketLand.Client"      @("--host", $ServerHost, "--port", "$Port", "--roles", "Client,Router,Firewall,Dns")
Start-Proj "PacketLand.AttackerCli" @("--host", $ServerHost, "--port", "$Port")