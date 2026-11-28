param(
    [ValidateSet('Import','Check','Build')] [string]$Task='Build',
    [string]$EditorPath=$env:UNITY_EDITOR_PATH
)
$ErrorActionPreference='Stop'
$versionFile = Join-Path $PSScriptRoot 'ProjectSettings/ProjectVersion.txt'
$editorVersion = ((Select-String -Path $versionFile -Pattern '^m_EditorVersion: (.+)$').Matches[0]).Groups[1].Value.Trim()
$sdkManifest = Join-Path $PSScriptRoot 'Packages/LocalPackages/com.bytedance.pico.xr/package.json'
if (-not (Test-Path -LiteralPath $sdkManifest -PathType Leaf)) {
    throw "Restore your licensed PICO XR SDK 6.1.1 at $sdkManifest before opening the project. See README.md."
}
$sdk = Get-Content -LiteralPath $sdkManifest -Raw | ConvertFrom-Json
if ($sdk.name -ne 'com.bytedance.pico.xr' -or $sdk.version -ne '6.1.1') {
    throw 'This project requires com.bytedance.pico.xr 6.1.1. See README.md.'
}
if (-not $EditorPath) {
    $EditorPath = Join-Path $env:ProgramFiles "Unity/Hub/Editor/$editorVersion/Editor/Unity.exe"
}
if (-not (Test-Path -LiteralPath $EditorPath -PathType Leaf)) {
    throw "Unity $editorVersion was not found. Supply -EditorPath or set UNITY_EDITOR_PATH to Unity.exe."
}
if ((Get-Item -LiteralPath $EditorPath).VersionInfo.ProductVersion -notlike "$editorVersion*") {
    throw "Select the Unity $editorVersion editor."
}
if (-not $env:ALLUSERSPROFILE) { $env:ALLUSERSPROFILE=$env:ProgramData }
if (-not $env:ALLUSERSPROFILE) { $env:ALLUSERSPROFILE=[Environment]::GetFolderPath('CommonApplicationData') }
$out=Join-Path $PSScriptRoot 'Builds'
New-Item -ItemType Directory -Force $out | Out-Null
$flags=switch ($Task) {
    'Import' {'-quit'}
    'Check' {'-executeMethod SwanSceneCheck.Run'}
    'Build' {'-quit -executeMethod SwanBuild.Android'}
}
$log=Join-Path $out "$Task.log"
$argsLine='-batchmode -force-d3d11 -accept-apiupdate -projectPath "{0}" -buildTarget Android {1} -logFile "{2}"' -f $PSScriptRoot,$flags,$log
$unityProcess=Start-Process -FilePath $EditorPath -ArgumentList $argsLine -PassThru -WindowStyle Hidden
$unityProcess.WaitForExit()
if ($unityProcess.ExitCode -ne 0) { throw "Unity exited with $($unityProcess.ExitCode). See $log" }
