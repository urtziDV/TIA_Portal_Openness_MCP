#Requires -Version 5.1
<#
.SYNOPSIS
    Reproducible source build script for TiaMcpServer (V20 / V21) with SHA-256 manifest.
.DESCRIPTION
    Builds from audited C# source without relying on precompiled binaries.
    Default build uses -p:IncludeS7CommPlus=false (100% MIT, no LGPL-3.0 or OpenSSL DLLs).
    Pass -IncludeS7CommPlus only if you explicitly need ReadPlcSymbolsS7Plus over S7CommPlus.
.EXAMPLE
    .\scripts\Build-Server.ps1 -TiaVersion 21
.EXAMPLE
    .\scripts\Build-Server.ps1 -TiaVersion 20 -IncludeS7CommPlus -Lang es
#>
param(
    [ValidateSet("20", "21")]
    [string]$TiaVersion = "21",
    [ValidateSet("Release", "Debug")]
    [string]$Configuration = "Release",
    [switch]$IncludeS7CommPlus,
    [string]$OutputDir = "",
    [string]$TiaPortalLocation = "",
    [ValidateSet("", "en", "es")]
    [string]$Lang = ""
)

$ErrorActionPreference = "Stop"

$isEs = if ($Lang) { $Lang -eq "es" } else { [System.Globalization.CultureInfo]::CurrentUICulture.TwoLetterISOLanguageName -eq "es" }
function Msg([string]$en, [string]$es) { if ($isEs) { $es } else { $en } }

$repoRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot "..")).Path
$srcDir = Join-Path $repoRoot "tools\tiaportal-mcp\src\TiaMcpServer"

if ($TiaVersion -eq "20") {
    $csproj = Join-Path $srcDir "TiaMcpServer.V20.csproj"
    $binSub = "bin-v20"
} else {
    $csproj = Join-Path $srcDir "TiaMcpServer.csproj"
    $binSub = "bin"
}

if (-not (Test-Path -LiteralPath $csproj)) {
    throw (Msg "Project file not found: $csproj" "No se encontro el archivo de proyecto: $csproj")
}

if (-not $OutputDir) {
    $OutputDir = Join-Path $repoRoot "runtime\v$TiaVersion"
}

$includeFlag = if ($IncludeS7CommPlus) { "true" } else { "false" }

if ($IncludeS7CommPlus) {
    $osslDir = Join-Path $repoRoot "tools\tiaportal-mcp\vendor\S7CommPlusDriver\src\S7CommPlusDriver\OpenSSL-dll-x64"
    $crypto = Join-Path $osslDir "libcrypto-3-x64.dll"
    $ssl = Join-Path $osslDir "libssl-3-x64.dll"
    if (-not ((Test-Path -LiteralPath $crypto) -and (Test-Path -LiteralPath $ssl))) {
        Write-Warning (Msg `
            "IncludeS7CommPlus is enabled, but OpenSSL 3.x x64 DLLs were not found in $osslDir. Place libcrypto-3-x64.dll and libssl-3-x64.dll there before running ReadPlcSymbolsS7Plus." `
            "IncludeS7CommPlus esta activado, pero no se encontraron las DLLs OpenSSL 3.x x64 en $osslDir. Coloca libcrypto-3-x64.dll y libssl-3-x64.dll alli antes de usar ReadPlcSymbolsS7Plus.")
    }
}

Write-Host (Msg "=== Building TiaMcpServer (TIA V$TiaVersion, $Configuration) ===" "=== Compilando TiaMcpServer (TIA V$TiaVersion, $Configuration) ===") -ForegroundColor Cyan
Write-Host (Msg `
    ("License mode: " + $(if ($IncludeS7CommPlus) { "MIT + optional LGPL-3.0 (S7CommPlusDriver)" } else { "100% MIT (S7CommPlusDriver excluded)" })) `
    ("Modo de licencia: " + $(if ($IncludeS7CommPlus) { "MIT + LGPL-3.0 opcional (S7CommPlusDriver)" } else { "100% MIT (S7CommPlusDriver excluido)" })))

$buildArgs = @(
    "build", $csproj,
    "-c", $Configuration,
    "-p:IncludeS7CommPlus=$includeFlag",
    "--nologo"
)
if ($TiaPortalLocation) {
    $buildArgs += "-p:TiaPortalLocation=$TiaPortalLocation"
}

& dotnet @buildArgs
if ($LASTEXITCODE -ne 0) {
    throw (Msg "dotnet build failed with exit code $LASTEXITCODE" "dotnet build fallo con codigo de salida $LASTEXITCODE")
}

$builtDir = Join-Path $srcDir "$binSub\$Configuration\net48"
if (-not (Test-Path -LiteralPath (Join-Path $builtDir "TiaMcpServer.exe"))) {
    throw (Msg "Expected output executable not found in $builtDir" "No se encontro TiaMcpServer.exe en $builtDir")
}

if (Test-Path -LiteralPath $OutputDir) {
    Remove-Item -Recurse -Force -LiteralPath $OutputDir
}
New-Item -ItemType Directory -Force -Path $OutputDir | Out-Null
Copy-Item -Path (Join-Path $builtDir "*") -Destination $OutputDir -Recurse -Force

# Generate SHA-256 checksums for every compiled executable and assembly.
$sumLines = New-Object System.Collections.Generic.List[string]
Get-ChildItem -LiteralPath $OutputDir -File | Where-Object { $_.Extension -in @(".exe", ".dll") } | Sort-Object Name | ForEach-Object {
    $hash = (Get-FileHash -Algorithm SHA256 -LiteralPath $_.FullName).Hash.ToLowerInvariant()
    $sumLines.Add("$hash  $($_.Name)")
}
$sumPath = Join-Path $OutputDir "SHA256SUMS.txt"
[System.IO.File]::WriteAllLines($sumPath, $sumLines, (New-Object System.Text.UTF8Encoding($false)))

Write-Host ""
Write-Host (Msg "[ OK ] Build output: $OutputDir" "[ OK ] Salida compilada: $OutputDir") -ForegroundColor Green
Write-Host (Msg "[ OK ] Checksums written: $sumPath ($($sumLines.Count) binaries)" "[ OK ] Hashes SHA-256 generados: $sumPath ($($sumLines.Count) binarios)") -ForegroundColor Green
Write-Host (Msg "Next: run .\tia$(if ($TiaVersion -eq '20') { '-v20' }).cmd doctor" "Siguiente paso: ejecuta .\tia$(if ($TiaVersion -eq '20') { '-v20' }).cmd doctor --lang es")
