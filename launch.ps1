param([string]$Game=(Join-Path $PSScriptRoot '..\New Star GP\release'))
$ErrorActionPreference='Stop'
$exe=(Resolve-Path (Join-Path $Game 'NSGP.exe')).Path
if(Get-Process NSGP -ErrorAction SilentlyContinue) { throw 'An NSGP process is already running.' }
$gameDir=Split-Path $exe
$env:SteamAppId="2217580"
$env:SteamGameId="2217580"
Start-Process -FilePath $exe -WorkingDirectory $gameDir -PassThru | Select-Object Id,Path

