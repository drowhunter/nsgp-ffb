param(
    [string]$Game = (Join-Path $PSScriptRoot '..\New Star GP\release'),
    [string]$Loader = 'D:\Modding\Tools\BepinEx\5\BepInEx_win_x64_5.4.23.2.zip'
)
$ErrorActionPreference = 'Stop'
$compiler = (Get-Command ISCC.exe -ErrorAction Stop).Source
$Loader = (Resolve-Path -LiteralPath $Loader).Path
if ((Get-FileHash -LiteralPath $Loader).Hash -ne '0FFCFABEEACE36CD03FD56E6BAB7FEE4FBB9D27B52C95993920C38F7ABD602D1') {
    throw 'The installer requires the pinned BepInEx 5.4.23.2 Windows x64 ZIP.'
}
& "$PSScriptRoot\build_release.ps1" -Game $Game -Loader $Loader
$plugin = Join-Path $PSScriptRoot 'build\package\BepInEx\plugins\NsgpWheel'
$version = (Get-Item "$plugin\NsgpWheel.dll").VersionInfo.ProductVersion
$stage = New-Item -ItemType Directory (Join-Path $PSScriptRoot "build\installer-$([guid]::NewGuid())")
try {
    Expand-Archive -LiteralPath $Loader -DestinationPath $stage.FullName
    & $compiler /Q "/DModVersion=$version" "/DLoaderDir=$($stage.FullName)" "/DPluginDir=$plugin" "$PSScriptRoot\installer\setup.iss"
    if ($LASTEXITCODE) { throw 'Installer compilation failed' }
} finally {
    if ($stage.Parent.FullName -ne (Resolve-Path "$PSScriptRoot\build").Path) { throw 'Unexpected installer staging directory' }
    $stage.Delete($true)
}
