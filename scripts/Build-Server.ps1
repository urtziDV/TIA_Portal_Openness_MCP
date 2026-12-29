#Requires -Version 5.1
<#
.SYNOPSIS
    Reproducible source build script for TiaMcpServer (auto / all / V19 / V20 / V21) with SHA-256 manifest.
.DESCRIPTION
    Builds from audited C# source without relying on precompiled binaries.
    By default (-TiaVersion auto), detects every installed TIA Portal version (V21, V20, V19)
    and builds each into its own isolated runtime\v<version>\ folder with its own SHA256SUMS.txt.
    Default build uses -p:IncludeS7CommPlus=false (100% MIT, no LGPL-3.0 or OpenSSL DLLs).
    Pass -IncludeS7CommPlus only if you explicitly need ReadPlcSymbolsS7Plus over S7CommPlus.
.EXAMPLE
    .\scripts\Build-Server.ps1
.EXAMPLE
    .\scripts\Build-Server.ps1 -TiaVersion 19 -Lang es
.EXAMPLE
    .\scripts\Build-Server.ps1 -TiaVersion 20 -IncludeS7CommPlus -Lang es
#>
param(
    [ValidateSet("auto", "all", "19", "20", "21")]
    [string]$TiaVersion = "auto",
    [ValidateSet("Release", "Debug")]
    [string]$Configuration = "Release",
    [switch]$IncludeS7CommPlus,
    [string]$OutputDir = "",
    [string]$TiaPortalLocation = "",
    [string]$NuGetSource = "",
    [ValidateSet("", "en", "es")]
    [string]$Lang = ""
)

$ErrorActionPreference = "Stop"

$isEs = if ($Lang) { $Lang -eq "es" } else { [System.Globalization.CultureInfo]::CurrentUICulture.TwoLetterISOLanguageName -eq "es" }
function Msg([string]$en, [string]$es) { if ($isEs) { $es } else { $en } }

$repoRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot "..")).Path
$srcDir = Join-Path $repoRoot "tools\tiaportal-mcp\src\TiaMcpServer"

function Test-OpennessPublicApi([string]$installRoot, [string]$ver) {
    if (-not $installRoot -or -not (Test-Path -LiteralPath $installRoot)) { return $false }
    $apiDirs = @(
        (Join-Path $installRoot "PublicAPI\V$ver"),
        (Join-Path $installRoot "PublicAPI\V$ver\net48"),
        (Join-Path $installRoot "Bin\PublicAPI")
    )
    foreach ($d in $apiDirs) {
        if (-not (Test-Path -LiteralPath $d)) { continue }
        if ((Test-Path -LiteralPath (Join-Path $d "Siemens.Engineering.dll")) -or
            (Test-Path -LiteralPath (Join-Path $d "Siemens.Engineering.Base.dll"))) {
            return $true
        }
    }
    return $false
}

function Get-InstalledTiaVersions([string]$overrideLocation) {
    $found = New-Object System.Collections.Generic.List[string]
    foreach ($ver in @("21", "20", "19")) {
        $detected = $false
        if ($overrideLocation -and (Test-OpennessPublicApi $overrideLocation $ver)) {
            $detected = $true
        }
        if (-not $detected) {
            try {
                $opnsPath = (Get-ItemProperty -LiteralPath "HKLM:\SOFTWARE\Siemens\Automation\_InstalledSW\TIAP$ver\TIA_Opns" -Name "Path" -ErrorAction SilentlyContinue).Path
                if ($opnsPath -and (Test-OpennessPublicApi $opnsPath $ver)) { $detected = $true }
            } catch { }
        }
        if (-not $detected) {
            try {
                $pubKey = "HKLM:\SOFTWARE\Siemens\Automation\Openness\$ver.0\PublicAPI"
                if (Test-Path -LiteralPath $pubKey) {
                    foreach ($sub in (Get-ChildItem -LiteralPath $pubKey -ErrorAction SilentlyContinue)) {
                        $props = Get-ItemProperty -LiteralPath $sub.PSPath -ErrorAction SilentlyContinue
                        if ($props.'Siemens.Engineering.Base' -or $props.'Siemens.Engineering') { $detected = $true; break }
                        foreach ($fw in (Get-ChildItem -LiteralPath $sub.PSPath -ErrorAction SilentlyContinue)) {
                            $fprops = Get-ItemProperty -LiteralPath $fw.PSPath -ErrorAction SilentlyContinue
                            if ($fprops.'Siemens.Engineering.Base' -or $fprops.'Siemens.Engineering') { $detected = $true; break }
                        }
                        if ($detected) { break }
                    }
                }
            } catch { }
        }
        if (-not $detected) {
            $defaultDir = "C:\Program Files\Siemens\Automation\Portal V$ver"
            if (Test-OpennessPublicApi $defaultDir $ver) { $detected = $true }
        }
        if ($detected) { [void]$found.Add($ver) }
    }
    return @($found)
}

function Build-OneVersion([string]$ver, [string]$targetOutputDir) {
    switch ($ver) {
        "19" {
            $csproj = Join-Path $srcDir "TiaMcpServer.V19.csproj"
            $binSub = "bin-v19"
            $v19ApiDir = if ($TiaPortalLocation) {
                Join-Path $TiaPortalLocation "PublicAPI\V19"
            } else {
                "C:\Program Files\Siemens\Automation\Portal V19\PublicAPI\V19"
            }
            $v19Dll = Join-Path $v19ApiDir "Siemens.Engineering.dll"
            if (-not (Test-Path -LiteralPath $v19Dll)) {
                throw (Msg `
                    "TIA Portal V19 Openness DLL not found at $v19Dll. Install TIA Portal V19 Openness or pass -TiaPortalLocation." `
                    "No se encontro la DLL de Openness V19 en $v19Dll. Instala TIA Portal V19 Openness o pasa -TiaPortalLocation.")
            }
        }
        "20" {
            $csproj = Join-Path $srcDir "TiaMcpServer.V20.csproj"
            $binSub = "bin-v20"
        }
        default {
            $csproj = Join-Path $srcDir "TiaMcpServer.csproj"
            $binSub = "bin"
        }
    }

    if (-not (Test-Path -LiteralPath $csproj)) {
        throw (Msg "Project file not found: $csproj" "No se encontro el archivo de proyecto: $csproj")
    }

    if (-not $targetOutputDir) {
        $targetOutputDir = Join-Path $repoRoot "runtime\v$ver"
    }

    $includeFlag = if ($IncludeS7CommPlus) { "true" } else { "false" }

    Write-Host (Msg "=== Building TiaMcpServer (TIA V$ver, $Configuration) ===" "=== Compilando TiaMcpServer (TIA V$ver, $Configuration) ===") -ForegroundColor Cyan
    Write-Host (Msg `
        ("License mode: " + $(if ($IncludeS7CommPlus) { "MIT + optional LGPL-3.0 (S7CommPlusDriver)" } else { "100% MIT (S7CommPlusDriver excluded)" })) `
        ("Modo de licencia: " + $(if ($IncludeS7CommPlus) { "MIT + LGPL-3.0 opcional (S7CommPlusDriver)" } else { "100% MIT (S7CommPlusDriver excluido)" })))

    # Ensure NuGet can restore even on workstations with an empty NuGet.Config.
    $restoreArgs = @("restore", $csproj, "--nologo")
    if ($NuGetSource) {
        $restoreArgs += @("--source", $NuGetSource)
    } else {
        $existingSources = (& dotnet nuget list source 2>$null | Out-String)
        if ($existingSources -notmatch 'https?://') {
            $restoreArgs += @("--source", "https://api.nuget.org/v3/index.json")
        }
    }
    & dotnet @restoreArgs
    if ($LASTEXITCODE -ne 0) {
        throw (Msg "dotnet restore failed with exit code $LASTEXITCODE" "dotnet restore fallo con codigo de salida $LASTEXITCODE")
    }

    $buildArgs = @(
        "build", $csproj,
        "-c", $Configuration,
        "-p:IncludeS7CommPlus=$includeFlag",
        "--no-restore",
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

    if (Test-Path -LiteralPath $targetOutputDir) {
        Remove-Item -Recurse -Force -LiteralPath $targetOutputDir
    }
    New-Item -ItemType Directory -Force -Path $targetOutputDir | Out-Null
    Copy-Item -Path (Join-Path $builtDir "*") -Destination $targetOutputDir -Recurse -Force

    # Generate SHA-256 checksums for every compiled executable and assembly.
    $sumLines = New-Object System.Collections.Generic.List[string]
    Get-ChildItem -LiteralPath $targetOutputDir -File | Where-Object { $_.Extension -in @(".exe", ".dll") } | Sort-Object Name | ForEach-Object {
        $hash = (Get-FileHash -Algorithm SHA256 -LiteralPath $_.FullName).Hash.ToLowerInvariant()
        $sumLines.Add("$hash  $($_.Name)")
    }
    $sumPath = Join-Path $targetOutputDir "SHA256SUMS.txt"
    [System.IO.File]::WriteAllLines($sumPath, $sumLines, (New-Object System.Text.UTF8Encoding($false)))

    Write-Host (Msg "[ OK ] Build output: $targetOutputDir" "[ OK ] Salida compilada: $targetOutputDir") -ForegroundColor Green
    Write-Host (Msg "[ OK ] Checksums written: $sumPath ($($sumLines.Count) binaries)" "[ OK ] Hashes SHA-256 generados: $sumPath ($($sumLines.Count) binarios)") -ForegroundColor Green
}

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

$targets = @()
if ($TiaVersion -in @("auto", "all")) {
    $targets = @(Get-InstalledTiaVersions $TiaPortalLocation)
    if ($targets.Count -eq 0) {
        throw (Msg `
            "Could not auto-detect any installed TIA Portal (V19/V20/V21) with Openness. Pass -TiaVersion 19|20|21 (and -TiaPortalLocation if installed in a custom path)." `
            "No se pudo autodetectar ninguna instalacion de TIA Portal (V19/V20/V21) con Openness. Pasa -TiaVersion 19|20|21 (y -TiaPortalLocation si esta en otra ruta).")
    }
    if ($OutputDir -and $targets.Count -gt 1) {
        throw (Msg `
            "Cannot use a single -OutputDir when building multiple versions ($($targets -join ', ')). Pass -TiaVersion <ver> or omit -OutputDir." `
            "No se puede usar un unico -OutputDir al compilar varias versiones ($($targets -join ', ')). Pasa -TiaVersion <ver> u omite -OutputDir.")
    }
    if ($targets.Count -gt 1) {
        $label = ($targets | ForEach-Object { "V$_" }) -join ", "
        Write-Host (Msg "Detected multiple TIA Portal installations: $label. Building each into its own runtime\v<ver>\ folder." "Detectadas varias instalaciones de TIA Portal: $label. Se compilara cada una en su propia carpeta runtime\v<ver>\.") -ForegroundColor Yellow
        Write-Host (Msg "(To build only one version, pass -TiaVersion 19|20|21.)" "(Para compilar solo una version, pasa -TiaVersion 19|20|21.)") -ForegroundColor DarkGray
    } else {
        Write-Host (Msg "Auto-detected TIA Portal V$($targets[0])." "TIA Portal V$($targets[0]) autodetectado.") -ForegroundColor Cyan
    }
} else {
    $targets = @($TiaVersion)
}

foreach ($ver in $targets) {
    Build-OneVersion $ver $OutputDir
}

Write-Host ""
if ($targets.Count -gt 1) {
    Write-Host (Msg "Next: run .\tia.cmd doctor  and  .\setup-mcp.bat --all  (registers side-by-side without conflict)" "Siguiente paso: ejecuta .\tia.cmd doctor --lang es  y  .\setup-mcp.bat --all  (registra todas sin conflicto)")
} else {
    Write-Host (Msg "Next: run .\tia.cmd doctor  and  .\setup-mcp.bat" "Siguiente paso: ejecuta .\tia.cmd doctor --lang es  y  .\setup-mcp.bat")
}
