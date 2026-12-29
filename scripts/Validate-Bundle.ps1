#Requires -Version 5.1
<#
.SYNOPSIS
    Offline validation: required files, JSON parse, blueprint bundle list, tool roster count, version consistency.
.DESCRIPTION
    Run from any directory. Default bundle root = parent of this script's folder.
    Works on source-only checkouts (no precompiled binaries) as well as locally built outputs.
    Does not start TiaMcpServer or TIA Portal.
.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\Validate-Bundle.ps1
.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\Validate-Bundle.ps1 -Strict
#>
param(
    [Parameter(Mandatory = $false)]
    [string]$BundleRoot = "",
    [switch]$Strict
)

$ErrorActionPreference = "Stop"

function Resolve-BundleRoot {
    if ($BundleRoot -and (Test-Path -LiteralPath $BundleRoot)) {
        return (Resolve-Path -LiteralPath $BundleRoot).Path
    }
    return (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot "..")).Path
}

$root = Resolve-BundleRoot
$failures = New-Object System.Collections.Generic.List[string]

function Fail([string]$msg) {
    [void]$failures.Add($msg)
    Write-Host "[FAIL] $msg" -ForegroundColor Red
}

function Ok([string]$msg) {
    Write-Host "[ OK ] $msg" -ForegroundColor Green
}

Write-Host "Bundle root: $root"

# Source-only checkouts intentionally ship no precompiled binaries. If a local build exists,
# verify its FindTools bridge and version consistency; otherwise confirm the build script exists.
$exeCandidates = @(
    (Join-Path $root "runtime\v21\TiaMcpServer.exe"),
    (Join-Path $root "runtime\v20\TiaMcpServer.exe"),
    (Join-Path $root "runtime\v19\TiaMcpServer.exe"),
    (Join-Path $root "tools\tiaportal-mcp\src\TiaMcpServer\bin\Release\net48\TiaMcpServer.exe"),
    (Join-Path $root "tools\tiaportal-mcp\src\TiaMcpServer\bin-v20\Release\net48\TiaMcpServer.exe"),
    (Join-Path $root "tools\tiaportal-mcp\src\TiaMcpServer\bin-v19\Release\net48\TiaMcpServer.exe")
)
$exe = $exeCandidates | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
if (-not $exe) {
    $buildScript = Join-Path $root "scripts\Build-Server.ps1"
    if (Test-Path -LiteralPath $buildScript) {
        Ok "Source-only checkout (no precompiled binaries; build locally with scripts\Build-Server.ps1)"
    } else {
        Fail "Neither TiaMcpServer.exe nor scripts\Build-Server.ps1 was found."
    }
} else {
    Ok "TiaMcpServer.exe present ($exe)"
}

# Sentinel: every universal launcher must exist and reference TiaMcpServer.exe.
$launchers = @('tia.cmd', 'setup-mcp.bat', 'scripts\prewarm.bat', 'scripts\generate-project.bat')
foreach ($rel in $launchers) {
    $lp = Join-Path $root $rel
    if (-not (Test-Path -LiteralPath $lp)) { Fail ("Missing launcher: " + $rel); continue }
    $ldir = Split-Path -Parent $lp
    $text = Get-Content -LiteralPath $lp -Raw -Encoding UTF8
    $refs = @([regex]::Matches($text, '%~dp0([^"%]*TiaMcpServer\.exe)') |
              ForEach-Object { $_.Groups[1].Value } | Select-Object -Unique)
    if ($refs.Count -eq 0) { Fail ($rel + ': references no TiaMcpServer.exe path'); continue }
    if ($exe) {
        $anyPresent = $false
        foreach ($r in $refs) { if (Test-Path -LiteralPath (Join-Path $ldir $r)) { $anyPresent = $true } }
        if ($anyPresent) { Ok ($rel + ' -> engine present in this checkout') }
        elseif ($rel -match 'v(19|20)') {
            Write-Host ("[WARN] " + $rel + ": no matching V$($Matches[1]) engine built locally (build with scripts\Build-Server.ps1 -TiaVersion $($Matches[1]))") -ForegroundColor Yellow
        } else {
            Fail ($rel + ' points at no engine present here: ' + ($refs -join ' ; '))
        }
    } else {
        Ok ($rel + ' -> references TiaMcpServer.exe (source-only checkout)')
    }
}

# If a compiled engine is present, confirm it carries the FindTools/CallTool bridge.
if ($exe) {
    $bytes = [System.IO.File]::ReadAllBytes($exe)
    if ([System.Text.Encoding]::ASCII.GetString($bytes).Contains('FindTools') -or
        [System.Text.Encoding]::Unicode.GetString($bytes).Contains('FindTools')) {
        Ok 'Engine carries the FindTools/CallTool bridge'
    } else {
        Fail 'Engine has NO FindTools bridge — rebuild from source.'
    }
}

# Required bilingual documentation and manual files.
foreach ($docRel in @("README.md", "README.es.md", "manual\quickstart.md", "tools\tiaportal-mcp\skill\SKILL.md")) {
    if (-not (Test-Path -LiteralPath (Join-Path $root $docRel))) { Fail "Missing required file: $docRel" }
    else { Ok "$docRel present" }
}

$blueprintPath = Join-Path $root "templates\project-blueprints\full_plc_hmi_project.json"
if (-not (Test-Path -LiteralPath $blueprintPath)) {
    Fail "Missing blueprint JSON"
} else {
    try {
        $blueprint = Get-Content -LiteralPath $blueprintPath -Raw -Encoding UTF8 | ConvertFrom-Json
        Ok "Blueprint JSON parses"
        if ($blueprint.requiredBundleFiles) {
            foreach ($rel in $blueprint.requiredBundleFiles) {
                $p = Join-Path $root ($rel -replace "/", [IO.Path]::DirectorySeparatorChar)
                if (-not (Test-Path -LiteralPath $p)) {
                    Fail "Blueprint requiredBundleFiles missing: $rel"
                }
            }
            Ok ("Blueprint requiredBundleFiles all exist ({0} paths)" -f $blueprint.requiredBundleFiles.Count)
        }
    } catch {
        Fail ("Blueprint JSON invalid: " + $_.Exception.Message)
    }
}

$manifestPath = Join-Path $root "manifest\package-manifest.json"
if (Test-Path -LiteralPath $manifestPath) {
    try {
        $manifest = Get-Content -LiteralPath $manifestPath -Raw -Encoding UTF8 | ConvertFrom-Json
        Ok "package-manifest.json parses"
        $expectedTools = $manifest.capabilities.mcpToolCount
        $toolsPath = Join-Path $root "manifest\tools-list.json"
        if (Test-Path -LiteralPath $toolsPath) {
            $toolsDoc = Get-Content -LiteralPath $toolsPath -Raw -Encoding UTF8 | ConvertFrom-Json
            $n = @($toolsDoc.tools).Count
            if ($expectedTools -and ($n -ne $expectedTools)) {
                $msg = "tools-list tool count ($n) != manifest mcpToolCount ($expectedTools)"
                if ($Strict) { Fail $msg } else { Write-Host "[WARN] $msg" -ForegroundColor Yellow }
            } else {
                Ok ("tools-list count matches manifest ({0})" -f $n)
            }
        }
    } catch {
        Fail ("manifest JSON invalid: " + $_.Exception.Message)
    }
} else {
    Fail "Missing manifest\package-manifest.json"
}

$plcJsonDir = Join-Path $root "templates\plc\plcbuild-json"
if (Test-Path -LiteralPath $plcJsonDir) {
    Get-ChildItem -LiteralPath $plcJsonDir -Filter "*.json" -File | ForEach-Object {
        try {
            $null = Get-Content -LiteralPath $_.FullName -Raw -Encoding UTF8 | ConvertFrom-Json
        } catch {
            Fail ("plcbuild-json invalid: $($_.Name) — " + $_.Exception.Message)
        }
    }
    Ok ("All plcbuild-json files parse ({0} files)" -f @((Get-ChildItem -LiteralPath $plcJsonDir -Filter "*.json" -File)).Count)
}

$hmiDir = Join-Path $root "templates\hmi"
if (Test-Path -LiteralPath $hmiDir) {
    Get-ChildItem -LiteralPath $hmiDir -Filter "*.json" -File | ForEach-Object {
        try {
            $null = Get-Content -LiteralPath $_.FullName -Raw -Encoding UTF8 | ConvertFrom-Json
        } catch {
            Fail ("HMI template JSON invalid: $($_.Name) — " + $_.Exception.Message)
        }
    }
    Ok ("All templates/hmi JSON files parse ({0} files)" -f @((Get-ChildItem -LiteralPath $hmiDir -Filter "*.json" -File)).Count)
}

# ── Version consistency ───────────────────────────────────────────────────────
$changelog = Join-Path $root "CHANGELOG.md"
$csproj    = Join-Path $root "tools\tiaportal-mcp\src\TiaMcpServer\TiaMcpServer.csproj"
$csprojV19 = Join-Path $root "tools\tiaportal-mcp\src\TiaMcpServer\TiaMcpServer.V19.csproj"
$csprojV20 = Join-Path $root "tools\tiaportal-mcp\src\TiaMcpServer\TiaMcpServer.V20.csproj"
$manifest  = Join-Path $root "manifest\package-manifest.json"

if ((Test-Path -LiteralPath $changelog) -and (Test-Path -LiteralPath $csproj) -and (Test-Path -LiteralPath $manifest)) {
    $clText = Get-Content -LiteralPath $changelog -Raw -Encoding UTF8
    $clMatch = [regex]::Match($clText, '(?m)^##\s*\[(?<v>\d+\.\d+\.\d+)\]')
    if (-not $clMatch.Success) {
        Fail "CHANGELOG.md: no '## [x.y.z]' entry found — cannot determine the release version"
    } else {
        $version = $clMatch.Groups['v'].Value
        $versionFailures = $failures.Count

        $csText = Get-Content -LiteralPath $csproj -Raw -Encoding UTF8
        $csMatch = [regex]::Match($csText, '<AssemblyVersion>(?<v>[^<]+)</AssemblyVersion>')
        if (-not $csMatch.Success) {
            Fail "TiaMcpServer.csproj: no <AssemblyVersion> element"
        } elseif ($csMatch.Groups['v'].Value -ne $version) {
            Fail ("Version mismatch: CHANGELOG says {0}, TiaMcpServer.csproj AssemblyVersion says {1}" -f $version, $csMatch.Groups['v'].Value)
        }

        foreach ($extraCsproj in @($csprojV19, $csprojV20)) {
            if (Test-Path -LiteralPath $extraCsproj) {
                $exText = Get-Content -LiteralPath $extraCsproj -Raw -Encoding UTF8
                $exMatch = [regex]::Match($exText, '<AssemblyVersion>(?<v>[^<]+)</AssemblyVersion>')
                if ($exMatch.Success -and $exMatch.Groups['v'].Value -ne $version) {
                    Fail ("Version mismatch: CHANGELOG says {0}, {1} AssemblyVersion says {2}" -f $version, (Split-Path -Leaf $extraCsproj), $exMatch.Groups['v'].Value)
                }
            }
        }

        $mf = Get-Content -LiteralPath $manifest -Raw -Encoding UTF8 | ConvertFrom-Json
        if ($mf.bundleVersion -ne $version) {
            Fail ("Version mismatch: CHANGELOG says {0}, manifest bundleVersion says {1}" -f $version, $mf.bundleVersion)
        }
        if ($mf.packageName -notlike ("*v{0}_*" -f $version)) {
            Fail ("Version mismatch: manifest packageName '{0}' does not carry v{1}" -f $mf.packageName, $version)
        }

        $pluginJson = Join-Path $root ".claude-plugin\plugin.json"
        if (Test-Path -LiteralPath $pluginJson) {
            $pj = Get-Content -LiteralPath $pluginJson -Raw -Encoding UTF8 | ConvertFrom-Json
            if ($pj.version -ne $version) {
                Fail ("Version mismatch: CHANGELOG says {0}, .claude-plugin\plugin.json says {1}" -f $version, $pj.version)
            }
        }

        foreach ($rtVer in @("v21", "v20", "v19")) {
            $localExe = Join-Path $root "runtime\$rtVer\TiaMcpServer.exe"
            if (Test-Path -LiteralPath $localExe) {
                $fileVersion = (Get-Item -LiteralPath $localExe).VersionInfo.FileVersion
                if ($fileVersion -notlike ("{0}*" -f $version)) {
                    Fail ("Version mismatch: CHANGELOG says {0}, runtime\$rtVer\TiaMcpServer.exe reports {1} — rebuild with scripts\Build-Server.ps1" -f $version, $fileVersion)
                }
            }
        }

        if ($failures.Count -eq $versionFailures) {
            Ok ("Version is consistent across CHANGELOG / csproj / manifest / plugin.json ({0})" -f $version)
        }
    }
}

if ($failures.Count -gt 0) {
    Write-Host ""
    Write-Host "Validation FAILED ($($failures.Count) issue(s))." -ForegroundColor Red
    exit 1
}

Write-Host ""
Write-Host "Validation PASSED." -ForegroundColor Green
exit 0
