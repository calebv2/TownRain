param(
    [Parameter(Mandatory)][ValidateSet('Windows','Quest','Server')][string]$Target,
    [Parameter(Mandatory)][string]$References,
    [string]$UnityEditor,
    [string]$MelonLoaderDirectory,
    [string]$Dotnet = 'dotnet',
    [string]$Python = 'python'
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location -LiteralPath $root
try {
    if ($Target -ne 'Server') {
        if (!$UnityEditor) { throw 'Set UnityEditor to the Unity 2020.3.23f1 Unity.exe path.' }
        & $Python (Join-Path $PSScriptRoot 'generate_audio.py')
        if ($LASTEXITCODE -ne 0) { throw 'Audio generation failed.' }
        $buildMethod = "WeatherAssets.Build$Target"
        $platform = if ($Target -eq 'Quest') { 'Android' } else { 'Win64' }
        $unityProject = (Resolve-Path 'unity').Path
        $buildLog = Join-Path (Resolve-Path 'build').Path "$Target-unity.log"
        $editor = Start-Process -FilePath $UnityEditor -ArgumentList @(
            '-batchmode','-force-d3d11','-quit','-buildTarget',$platform,
            '-projectPath',('"' + $unityProject + '"'),'-executeMethod',$buildMethod,
            '-logFile',('"' + $buildLog + '"')
        ) -Wait -PassThru
        if ($editor.ExitCode -ne 0) { throw "Unity build failed. See $buildLog." }
    }
    if ($Target -eq 'Quest') {
        & $Dotnet build TownRain.Quest.csproj -c Release "-p:QuestReferences=$References"
        if ($LASTEXITCODE -ne 0) { throw 'Quest compilation failed.' }
        exit 0
    }
    if (!$UnityEditor -or !$MelonLoaderDirectory) {
        throw 'Set UnityEditor and MelonLoaderDirectory. MelonLoaderDirectory must contain MelonLoader.dll and 0Harmony.dll.'
    }
    $compiler = Join-Path (Split-Path -Parent $UnityEditor) 'Data/Tools/Roslyn/csc.exe'
    New-Item -ItemType Directory -Path 'build' -Force | Out-Null
    $argsList = @('/nologo','/target:library','/nostdlib+','/langversion:8','/optimize+','/warnaserror+')
    if ($Target -eq 'Server') {
        $argsList += @('/define:SERVER','/out:build/TownRainServer.dll','src/StormChannel.cs')
    } else {
        $argsList += @('/out:build/TownRainTest.dll','/resource:build/Windows/stereo-weather,TownRain.StereoShader')
        foreach ($effect in @('rain-bed','roof-bed','thunder')) {
            $argsList += "/resource:build/audio/$effect.pcm,$effect"
        }
        $argsList += Get-ChildItem 'src' -Filter '*.cs' | ForEach-Object { 'src/' + $_.Name }
    }
    $argsList += Get-ChildItem -LiteralPath $References -Filter '*.dll' | ForEach-Object { '/reference:"' + $_.FullName + '"' }
    foreach ($name in @('MelonLoader.dll','0Harmony.dll')) {
        $argsList += '/reference:"' + (Join-Path $MelonLoaderDirectory $name) + '"'
    }
    $argsList | Set-Content 'build/compiler.rsp'
    & $compiler '@build/compiler.rsp'
    if ($LASTEXITCODE -ne 0) { throw "$Target compilation failed." }
}
finally { Pop-Location }
