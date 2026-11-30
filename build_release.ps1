param(
    [string]$Game,
    [string]$Loader
)
$ErrorActionPreference = 'Stop'
& "$PSScriptRoot\build.ps1" @PSBoundParameters
