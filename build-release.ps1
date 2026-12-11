$ErrorActionPreference = "Stop"

Remove-Item .\publish, .\dist -Recurse -Force -ErrorAction SilentlyContinue

dotnet publish -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -o .\publish

if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed." }

New-Item -ItemType Directory -Path .\dist -Force | Out-Null
Compress-Archive -Path .\publish\Ehh.exe -DestinationPath .\dist\Ehh-win-x64-portable.zip -Force

$isccCmd = Get-Command iscc -ErrorAction SilentlyContinue
$regPaths = @(
    "HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Inno Setup 6_is1",
    "HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\Inno Setup 6_is1",
    "HKCU:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Inno Setup 6_is1"
)
$regDir = $regPaths | ForEach-Object {
    if (Test-Path $_) { (Get-ItemProperty $_ -ErrorAction SilentlyContinue).InstallLocation }
} | Where-Object { $_ } | Select-Object -First 1

$candidates = @(
    if ($isccCmd) { $isccCmd.Source }
    if ($regDir) { Join-Path $regDir "ISCC.exe" }
    "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe"
    "$env:ProgramFiles\Inno Setup 6\ISCC.exe"
    "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"
) | Where-Object { $_ -and (Test-Path $_) }

$iscc = $candidates | Select-Object -First 1
if (-not $iscc) {
    throw "Inno Setup 6 (ISCC.exe) not found. Run: winget install --id JRSoftware.InnoSetup -e --accept-package-agreements --accept-source-agreements"
}

& $iscc .\installer.iss
if ($LASTEXITCODE -ne 0) { throw "ISCC.exe failed to build installer." }

Get-ChildItem .\dist
