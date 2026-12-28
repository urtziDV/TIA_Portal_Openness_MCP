#Requires -Version 5.1
<#
.SYNOPSIS
    Unified local verification runner (pure PowerShell, no Python required).
.DESCRIPTION
    Runs all offline quality gates in one command:
      1. Zero-CJK, zero-commercial-promo, and zero-tracked-binaries audit
      2. Case-sensitive dead-tool reference check across all [McpServerTool] registrations + SKILL.md
      3. scripts\Validate-Bundle.ps1 -Strict
      4. Offline .NET regression suite (TiaMcpServer.Tests) compiled and executed against the installed SDK
.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\Run-LocalChecks.ps1
.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\Run-LocalChecks.ps1 -AllowLocalRuntime
#>
param(
    [switch]$AllowLocalRuntime
)

$ErrorActionPreference = "Stop"
$repoRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot "..")).Path
Set-Location -LiteralPath $repoRoot

$failed = 0
function Pass([string]$msg) { Write-Host "[PASS] $msg" -ForegroundColor Green }
function Fail([string]$msg) { $script:failed++; Write-Host "[FAIL] $msg" -ForegroundColor Red }

Write-Host "=== 1/4 Hygiene Audit (CJK, promo, binaries) ===" -ForegroundColor Cyan
$cjk = '[\u3400-\u4dbf\u4e00-\u9fff\uf900-\ufaff\u3000-\u303f\uff00-\uffef]'
$promo = ('aeen' + 'hance\.com') + '|' + ('bulaofen' + '0036@gmail\.com') + '|' + ('TIA ' + 'Assist') + '|TIA \u52a9\u624b'
$oldPaths = ('README\.zh' + '-CN\.md') + '|\u914d\u7f6eMCP|\u9884\u70ed\.bat|\u751f\u6210\u5de5\u7a0b\.bat|HMI_Unified_\u753b\u9762|\u4f7f\u7528\u8bf4\u660e\u4e0e\u4ecb\u7ecd|\u5728\u7ebf\u5b9e\u65f6\u8bfb\u503c|\u624b\u518c/|\u624b\u518c\\'
$binExts = @('.exe', '.dll')
$skipExts = @('.png','.jpg','.jpeg','.gif','.ico','.zip','.pdf','.ap19','.ap20','.ap21','.pdb','.snk')

$cjkHits = 0; $promoHits = 0; $oldHits = 0; $binHits = 0; $pathHits = 0
Get-ChildItem -Recurse -Force | Where-Object {
    $_.FullName -notmatch '\\\.git\\' -and
    $_.FullName -notmatch '\\__pycache__\\' -and
    (-not $AllowLocalRuntime -or ($_.FullName -notmatch '\\runtime(\\|$)' -and $_.FullName -notmatch '\\bin(-v\d+)?\\' -and $_.FullName -notmatch '\\obj(-v\d+)?\\'))
} | ForEach-Object {
    $rel = $_.FullName.Substring($repoRoot.Length + 1)
    if ($rel -match $cjk) { $pathHits++; Write-Host "  CJK path: $rel" -ForegroundColor Red }
    if (-not $_.PSIsContainer) {
        $ext = $_.Extension.ToLowerInvariant()
        if ($binExts -contains $ext) { $binHits++; Write-Host "  Binary: $rel" -ForegroundColor Red; return }
        if ($skipExts -contains $ext) { return }
        $text = [System.IO.File]::ReadAllText($_.FullName, [System.Text.Encoding]::UTF8)
        if ($text -match $cjk) { $cjkHits++; Write-Host "  CJK file: $rel" -ForegroundColor Red }
        if ($text -match $promo) { $promoHits++; Write-Host "  Promo ref: $rel" -ForegroundColor Red }
        if ($text -match $oldPaths) { $oldHits++; Write-Host "  Old path: $rel" -ForegroundColor Red }
    }
}
if ($pathHits -eq 0 -and $cjkHits -eq 0 -and $promoHits -eq 0 -and $oldHits -eq 0 -and $binHits -eq 0) {
    Pass "Hygiene clean (0 CJK paths/files, 0 promo refs, 0 old paths, 0 unexpected binaries)"
} else {
    Fail "Hygiene issues: CJK_PATHS=$pathHits CJK_FILES=$cjkHits PROMO=$promoHits OLD=$oldHits BIN=$binHits"
}

Write-Host "`n=== 2/4 Dead Tool Reference Check ===" -ForegroundColor Cyan
$srcRoot = 'tools\tiaportal-mcp\src\TiaMcpServer'
$csFiles = Get-ChildItem -Path $srcRoot -Recurse -Filter '*.cs' | Where-Object { $_.FullName -notmatch '\\(bin|obj)(-v\d+)?\\' }
$names = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal)
foreach ($f in $csFiles) {
    $text = [System.IO.File]::ReadAllText($f.FullName, [System.Text.Encoding]::UTF8)
    foreach ($m in [regex]::Matches($text, 'McpServerTool\(Name\s*=\s*"([A-Za-z0-9_]+)"')) {
        [void]$names.Add($m.Groups[1].Value)
    }
}
$allowed = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal)
@(
    'GetService','GetAttribute','GetAttributeInfos','GetSupportedFileFormats','ConnectObject',
    'ImportDocumentOptions','DownloadProvider','AddSignalBoard','BuildPlc','CompileError','RunOut',
    'DeleteDb','DeleteGlobalDb','DeleteFunctionBlock','ImportInstanceTexts',
    'GetHardDeniedReflectionReason','DescribeGuardResult','WriteValue','ReadLineAsync','CompileUnit',
    'SetPoint','ApplyConfiguration','GenerateBlocks','GenerateBlocksFromSource','BuildExternalSourceImportArguments'
) | ForEach-Object { [void]$allowed.Add($_) }
$verbRe = [regex]'^(Get|Set|Add|Import|Export|Create|Delete|Compile|Download|Sync|Analyze|Build|Write|Read|Ensure|Find|List|Describe|Invoke|Generate|Apply|Bind|Move|Rename|Save|Open|Close|Connect|Run|Check|Validate|Preflight|Scaffold|Attach)[A-Z]'
$strRe = '"[^"]*"'
$litRe = [regex]('(?s)Description\(\s*((?:@?' + $strRe + '\s*\+?\s*)+)\)')
$pieceRe = [regex]$strRe
$tokRe = [regex]'\b([A-Z][A-Za-z0-9]{3,})\b'
$anyStrRe = [regex]'(?s)@"(?:[^"]|"")*"|"(?:[^"\\\n]|\\.)*"'
$tickRe = [regex]'`([A-Z][A-Za-z0-9]{3,})(?:\(|`)'
$bad = @{}
function FlagTool([string]$tok, [string]$where) {
    if ($names.Contains($tok) -or $allowed.Contains($tok) -or -not $verbRe.IsMatch($tok)) { return }
    if (-not $bad.ContainsKey($tok)) { $bad[$tok] = New-Object 'System.Collections.Generic.List[string]' }
    $bad[$tok].Add($where)
}
foreach ($f in $csFiles) {
    $text = [System.IO.File]::ReadAllText($f.FullName, [System.Text.Encoding]::UTF8)
    foreach ($m in $litRe.Matches($text)) {
        $joined = ($pieceRe.Matches($m.Groups[1].Value) | ForEach-Object { $_.Value.Substring(1, $_.Value.Length - 2) }) -join ' '
        $line = ($text.Substring(0, $m.Index) -split "`n").Count
        foreach ($t in ($tokRe.Matches($joined) | ForEach-Object { $_.Groups[1].Value } | Select-Object -Unique)) {
            FlagTool $t "$($f.Name):$line"
        }
    }
}
foreach ($extra in @("$srcRoot\ModelContextProtocol\McpGuides.cs", "$srcRoot\ModelContextProtocol\McpServer.cs")) {
    $text = [System.IO.File]::ReadAllText($extra, [System.Text.Encoding]::UTF8)
    $fn = Split-Path -Leaf $extra
    foreach ($m in $anyStrRe.Matches($text)) {
        $line = ($text.Substring(0, $m.Index) -split "`n").Count
        foreach ($t in ($tokRe.Matches($m.Value) | ForEach-Object { $_.Groups[1].Value } | Select-Object -Unique)) {
            FlagTool $t "${fn}:$line"
        }
    }
}
$skill = [System.IO.File]::ReadAllText('tools\tiaportal-mcp\skill\SKILL.md', [System.Text.Encoding]::UTF8)
foreach ($m in $tickRe.Matches($skill)) {
    $line = ($skill.Substring(0, $m.Index) -split "`n").Count
    FlagTool $m.Groups[1].Value "SKILL.md:$line"
}
if ($bad.Count -eq 0) {
    Pass "0 dead tool references ($($names.Count) tools registered, $($csFiles.Count) C# files scanned)"
} else {
    $bad.GetEnumerator() | Sort-Object Name | ForEach-Object { Write-Host ("  {0,-36} {1}" -f $_.Key, (($_.Value | Select-Object -Unique | Select-Object -First 3) -join ', ')) -ForegroundColor Red }
    Fail "Dead tool references found: $($bad.Count)"
}

Write-Host "`n=== 3/4 Bundle Validation (Strict) ===" -ForegroundColor Cyan
& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot "Validate-Bundle.ps1") -Strict
if ($LASTEXITCODE -eq 0) { Pass "Validate-Bundle.ps1 -Strict passed" } else { Fail "Validate-Bundle.ps1 -Strict failed" }

Write-Host "`n=== 4/4 Offline .NET Test Suite ===" -ForegroundColor Cyan
$proj = Join-Path $repoRoot "tools\tiaportal-mcp\tests\TiaMcpServer.Tests\TiaMcpServer.Tests.csproj"
$projDir = Split-Path -Parent $proj
$tmpOut = Join-Path $env:TEMP ("tia-local-checks-" + [Guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Force -Path $tmpOut | Out-Null
try {
    $xml = [xml](Get-Content -LiteralPath $proj -Raw -Encoding UTF8)
    $sources = New-Object 'System.Collections.Generic.List[string]'
    foreach ($item in $xml.Project.ItemGroup.Compile) {
        if ($item.Include) { $sources.Add((Resolve-Path -LiteralPath (Join-Path $projDir $item.Include)).Path) }
    }
    Get-ChildItem -LiteralPath $projDir -Filter '*.cs' -File | ForEach-Object { $sources.Add($_.FullName) }
    $sources = $sources | Select-Object -Unique

    $sdkList = @(dotnet --list-sdks)
    $sdk = ($sdkList | Where-Object { $_ -like '10.*' } | Sort-Object -Descending | Select-Object -First 1)
    $major = "10"
    if (-not $sdk) {
        $sdk = ($sdkList | Where-Object { $_ -like '8.*' } | Sort-Object -Descending | Select-Object -First 1)
        $major = "8"
    }
    if (-not $sdk) { throw "No .NET 8 or 10 SDK found." }
    $sdkVer = $sdk -replace '\s+\[.*',''
    $dotnetRoot = Split-Path -Parent (Get-Command dotnet).Source
    $refDir = Get-ChildItem (Join-Path $dotnetRoot "packs\Microsoft.NETCore.App.Ref") -Directory | Where-Object { $_.Name -like "$major.*" } | Sort-Object Name -Descending | Select-Object -First 1
    $rtDir = Get-ChildItem (Join-Path $dotnetRoot "shared\Microsoft.NETCore.App") -Directory | Where-Object { $_.Name -like "$major.*" } | Sort-Object Name -Descending | Select-Object -First 1
    $cscDll = Join-Path $dotnetRoot "sdk\$sdkVer\Roslyn\bincore\csc.dll"
    $refs = Get-ChildItem (Join-Path $refDir.FullName "ref\net$major.0") -Filter '*.dll' | ForEach-Object { "-r:$($_.FullName)" }
    $outDll = Join-Path $tmpOut "TiaMcpServer.Tests.dll"
    & dotnet $cscDll -target:exe -langversion:latest -nullable:enable "-out:$outDll" @refs @sources
    if ($LASTEXITCODE -ne 0) { Fail "Offline test compilation failed" }
    else {
        $rc = @{ runtimeOptions = @{ tfm = "net$major.0"; framework = @{ name = "Microsoft.NETCore.App"; version = $rtDir.Name } } } | ConvertTo-Json -Depth 4
        $repoBin = Join-Path $projDir "bin\Release\net$major.0"
        New-Item -ItemType Directory -Force -Path $repoBin | Out-Null
        Copy-Item -Force $outDll (Join-Path $repoBin "TiaMcpServer.Tests.dll")
        Set-Content -Path (Join-Path $repoBin "TiaMcpServer.Tests.runtimeconfig.json") -Value $rc -Encoding UTF8
        & dotnet (Join-Path $repoBin "TiaMcpServer.Tests.dll")
        if ($LASTEXITCODE -eq 0) { Pass "Offline .NET test suite passed (net$major.0)" } else { Fail "Offline .NET test suite failed" }
    }
} finally {
    Remove-Item -Recurse -Force (Join-Path $projDir "bin") -ErrorAction SilentlyContinue
    Remove-Item -Recurse -Force (Join-Path $projDir "obj") -ErrorAction SilentlyContinue
    Remove-Item -Recurse -Force $tmpOut -ErrorAction SilentlyContinue
}

Write-Host ""
if ($failed -gt 0) {
    Write-Host "RESULT: FAILED ($failed gate(s))" -ForegroundColor Red
    exit 1
}
Write-Host "RESULT: ALL 4 GATES PASSED" -ForegroundColor Green
exit 0
