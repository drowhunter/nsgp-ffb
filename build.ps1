param(
    [string]$Game = (Join-Path $PSScriptRoot '..\New Star GP\release'),
    [string]$Loader = 'D:\Modding\Tools\BepinEx\5\BepInEx_win_x64_5.4.23.2.zip',
    [switch]$BuildTests,
    [switch]$Deploy
)
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    $Game = (Resolve-Path $Game).Path
    $managed = Join-Path $Game 'NSGP_Data\Managed'
    $out = Join-Path $PSScriptRoot 'build\package'
    $plugin = Join-Path $out 'BepInEx\plugins\NsgpWheel'
    New-Item -ItemType Directory -Force $plugin | Out-Null
    Expand-Archive -LiteralPath $Loader -DestinationPath $out -Force
    $core = Join-Path $out 'BepInEx\core'
    cmake -S native -B build/native -A x64 "-DCMAKE_RUNTIME_OUTPUT_DIRECTORY_RELEASE=$plugin"
    if ($LASTEXITCODE) { throw 'Native configuration failed' }
    cmake --build build/native --config Release
    if ($LASTEXITCODE) { throw 'Native compilation failed' }
    $sdk = (dotnet --list-sdks | Select-Object -Last 1)
    if ($sdk -notmatch '^(\S+) \[(.+)\]') { throw 'Install the .NET SDK' }
    $csc = Join-Path $Matches[2] "$($Matches[1])\Roslyn\bincore\csc.dll"
    $refs = @('mscorlib','System','System.Core','System.Xml','netstandard','Assembly-CSharp','Rewired_Core','UnityEngine','UnityEngine.CoreModule','UnityEngine.TextRenderingModule','UnityEngine.ImageConversionModule','UnityEngine.IMGUIModule','UnityEngine.InputLegacyModule','UnityEngine.PhysicsModule','UnityEngine.VehiclesModule','UnityEngine.UIModule','UnityEngine.UI') | ForEach-Object { "/reference:$managed\$_.dll" }
    dotnet $csc /nologo /deterministic+ /target:library /nostdlib+ /optimize+ "/resource:$PSScriptRoot/assets/controller.png,NsgpWheel.controller.png" "/out:$plugin\NsgpWheel.dll" "/reference:$core\BepInEx.dll" "/reference:$core\0Harmony.dll" @refs @(Get-ChildItem src/*.cs | ForEach-Object FullName)
    if ($LASTEXITCODE) { throw 'Plugin compilation failed' }
    if ($BuildTests) {
        $testDir=Join-Path $PSScriptRoot "build\tests"
        New-Item -ItemType Directory -Force $testDir | Out-Null
        dotnet $csc /nologo /deterministic+ /target:library /nostdlib+ "/out:$testDir\WheelBench.dll" "/reference:$plugin\NsgpWheel.dll" "/reference:$core\BepInEx.dll" @refs tests/WheelBench.cs
        if ($LASTEXITCODE) { throw "Test fixture compilation failed" }
    }
    (Get-FileHash "$managed\Assembly-CSharp.dll").Hash | Set-Content "$out\assembly-sha256.txt"
    Set-Content -LiteralPath (Join-Path $out "steam_appid.txt") -Value "2217580" -Encoding ascii
    $archive=Join-Path $PSScriptRoot "build\NsgpWheel-1.9.1.zip"
    Compress-Archive -LiteralPath @($plugin,(Join-Path $PSScriptRoot "README.md")) -DestinationPath $archive -Force
    if ($Deploy) {
        if (Get-Process NSGP -ErrorAction SilentlyContinue | Where-Object { !$_.Path -or $_.Path -eq (Join-Path $Game "NSGP.exe") }) { throw "Exit the target NSGP copy before deploying" }
        foreach ($file in Get-ChildItem $out -Recurse -File) {
            $target = Join-Path $Game $file.FullName.Substring($out.Length + 1)
            if ((Test-Path -LiteralPath $target) -and !($target.StartsWith((Join-Path $Game 'BepInEx\plugins\NsgpWheel\'),[StringComparison]::OrdinalIgnoreCase)) -and $file.Name -ne 'assembly-sha256.txt') {
                if ((Get-FileHash $target).Hash -ne (Get-FileHash $file.FullName).Hash) { throw "Existing loader file differs: $target" }
            }
        }
        Copy-Item "$out\*" $Game -Recurse -Force
    }
} finally { Pop-Location }










