param(
    [string]$Game = (Join-Path $PSScriptRoot '..\New Star GP\release'),
    [string]$Loader = 'D:\Modding\Tools\BepinEx\5\BepInEx_win_x64_5.4.23.2.zip',
    [switch]$BuildTests,
    [switch]$Deploy
)
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    $cmake = (Get-Command cmake.exe -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1).Source
    if (!$cmake) {
        $cmake = "$env:ProgramFiles\CMake\bin\cmake.exe"
        if (!(Test-Path -LiteralPath $cmake -PathType Leaf)) {
            $vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
            if (Test-Path -LiteralPath $vswhere) {
                $cmake = & $vswhere -products '*' -find 'Common7\IDE\CommonExtensions\Microsoft\CMake\CMake\bin\cmake.exe' | Select-Object -First 1
            }
            if (!$cmake -or !(Test-Path -LiteralPath $cmake -PathType Leaf)) {
                throw 'Install CMake or the Visual Studio C++ CMake tools for Windows, then rerun the build.'
            }
        }
    }
    $Game = (Resolve-Path $Game).Path
    $managed = Join-Path $Game 'NSGP_Data\Managed'
    $out = Join-Path $PSScriptRoot 'build\package'
    $plugin = Join-Path $out 'BepInEx\plugins\NsgpWheel'
    New-Item -ItemType Directory -Force $plugin | Out-Null
    Expand-Archive -LiteralPath $Loader -DestinationPath $out -Force
    Copy-Item -LiteralPath "$PSScriptRoot/README.md" -Destination $plugin -Force
    New-Item -ItemType Directory -Force "$plugin\docs\images" | Out-Null
    Copy-Item -Path "$PSScriptRoot/docs/images/*.png" -Destination "$plugin\docs\images" -Force
    $core = Join-Path $out 'BepInEx\core'
    & $cmake -S native -B build/native -A x64 "-DCMAKE_RUNTIME_OUTPUT_DIRECTORY_RELEASE=$plugin"
    if ($LASTEXITCODE) { throw 'Native configuration failed' }
    & $cmake --build build/native --config Release
    if ($LASTEXITCODE) { throw 'Native compilation failed' }
    $sdk = (dotnet --list-sdks | Select-Object -Last 1)
    if ($sdk -notmatch '^(\S+) \[(.+)\]') { throw 'Install the .NET SDK' }
    $csc = Join-Path $Matches[2] "$($Matches[1])\Roslyn\bincore\csc.dll"
    $refs = @('mscorlib','System','System.Core','System.Xml','netstandard','Assembly-CSharp','Rewired_Core','UnityEngine','UnityEngine.CoreModule','UnityEngine.TextRenderingModule','UnityEngine.ImageConversionModule','UnityEngine.IMGUIModule','UnityEngine.InputLegacyModule','UnityEngine.PhysicsModule','UnityEngine.VehiclesModule','UnityEngine.UIModule','UnityEngine.UI') | ForEach-Object { "/reference:$managed\$_.dll" }
    dotnet $csc /nologo /deterministic+ /target:library /nostdlib+ /optimize+ "/resource:$PSScriptRoot/assets/factory-defaults.cfg,NsgpWheel.factory-defaults.cfg" "/resource:$PSScriptRoot/assets/controller.png,NsgpWheel.controller.png" "/out:$plugin\NsgpWheel.dll" "/reference:$core\BepInEx.dll" "/reference:$core\0Harmony.dll" @refs @(Get-ChildItem src/*.cs | ForEach-Object FullName)
    if ($LASTEXITCODE) { throw 'Plugin compilation failed' }
    if ($BuildTests) {
        $testDir=Join-Path $PSScriptRoot "build\tests"
        New-Item -ItemType Directory -Force $testDir | Out-Null
        dotnet $csc /nologo /deterministic+ /target:library /nostdlib+ "/out:$testDir\WheelBench.dll" "/reference:$managed\Unity.TextMeshPro.dll" "/reference:$plugin\NsgpWheel.dll" "/reference:$core\BepInEx.dll" @refs tests/WheelBench.cs
        if ($LASTEXITCODE) { throw "Test fixture compilation failed" }
    }
    (Get-FileHash "$managed\Assembly-CSharp.dll").Hash | Set-Content "$out\assembly-sha256.txt"
    Set-Content -LiteralPath (Join-Path $out "steam_appid.txt") -Value "2217580" -Encoding ascii
    $version = (Get-Item "$plugin\NsgpWheel.dll").VersionInfo.ProductVersion
    $archive=Join-Path $PSScriptRoot "build\NsgpWheel_${version}.zip"
    $stage = New-Item -ItemType Directory (Join-Path $out "..\release-$([guid]::NewGuid())\NsgpWheel")
    try {
        Copy-Item -LiteralPath "$plugin\NsgpWheel.dll","$plugin\NsgpDirectInput.dll","$plugin\README.md" -Destination $stage.FullName
        Copy-Item -LiteralPath "$plugin\docs" -Destination $stage.FullName -Recurse
        Compress-Archive -LiteralPath $stage.FullName -DestinationPath $archive -Force
    } finally {
        if ($stage.Parent.Parent.FullName -ne (Resolve-Path build).Path) { throw 'Unexpected release staging directory' }
        $stage.Parent.Delete($true)
    }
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










