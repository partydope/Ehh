$ErrorActionPreference = "Stop"

Remove-Item .\publish, .\dist -Recurse -Force -ErrorAction SilentlyContinue

$publishArgs = @(
    "publish", "-c", "Release", "-r", "win-x64",
    "--self-contained", "true",
    "-p:PublishSingleFile=true",
    "-p:IncludeNativeLibrariesForSelfExtract=true",
    "-o", ".\publish"
)
& dotnet @publishArgs

New-Item -ItemType Directory -Path .\dist -Force | Out-Null
Compress-Archive -Path .\publish\Ehh.exe -DestinationPath .\dist\Ehh-win-x64-portable.zip -Force

$iscc = @(
    "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
    "$env:ProgramFiles\Inno Setup 6\ISCC.exe",
    "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"
) | Where-Object { Test-Path $_ } | Select-Object -First 1

if ($iscc) {
    & $iscc .\installer.iss
    Write-Host "Built dist\Ehh-Setup.exe and dist\Ehh-win-x64-portable.zip"
} else {
    Write-Host "Built dist\Ehh-win-x64-portable.zip (install Inno Setup 6 via 'winget install JRSoftware.InnoSetup' to compile dist\Ehh-Setup.exe)"
}
