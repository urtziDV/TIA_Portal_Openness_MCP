# Building from Source & Verifying Checksums

[English](build-from-source.md) · [Español](es/build-from-source.md)

This repository **does not commit precompiled executables or DLLs** (`runtime/` and OpenSSL binaries are excluded via `.gitignore`). On corporate engineering workstations, auditing and building from source eliminates third-party binary trust risks.

## Prerequisites

1. **Windows 10/11 (x64)**
2. **.NET Framework 4.8** (runtime + reference assemblies delivered via NuGet `Microsoft.NETFramework.ReferenceAssemblies`)
3. **.NET SDK 8.0 or newer** (check with `dotnet --version`)
4. **Siemens TIA Portal V19, V20, or V21** installed **with the Openness component**
5. Your Windows user added to the local **`Siemens TIA Openness`** group (sign out and back in after adding)

## Build Commands

### Recommended script (builds + generates SHA-256 manifest)

```powershell
# Pure MIT build for TIA Portal V21 (default)
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\Build-Server.ps1 -TiaVersion 21

# Pure MIT build for TIA Portal V20 or V19
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\Build-Server.ps1 -TiaVersion 20
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\Build-Server.ps1 -TiaVersion 19
```

Outputs are copied to `runtime\v21\` (or `runtime\v20\`) along with `SHA256SUMS.txt`.

### Optional LGPL-3.0 module (`S7CommPlusDriver`)

By default, `IncludeS7CommPlus` is `false`, producing a **100% MIT** build with no LGPL-3.0 or OpenSSL dependency.

If you explicitly need symbolic live reads of optimized S7-1200/1500 DBs (`ReadPlcSymbolsS7Plus`):

1. Obtain verified **OpenSSL 3.x x64** binaries (`libcrypto-3-x64.dll` and `libssl-3-x64.dll`, Apache License 2.0) from a trusted source.
2. Place them in `tools\tiaportal-mcp\vendor\S7CommPlusDriver\src\S7CommPlusDriver\OpenSSL-dll-x64\`.
3. Build with:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\Build-Server.ps1 -TiaVersion 21 -IncludeS7CommPlus
```

`S7CommPlusDriver.dll` is compiled as a separate dynamically linked assembly so LGPL-3.0 relinking rights are preserved (see [../third-party/NOTICE.md](../third-party/NOTICE.md)).

### Direct `dotnet build` equivalent

```powershell
# V21 (pure MIT)
dotnet build tools/tiaportal-mcp/src/TiaMcpServer/TiaMcpServer.csproj -c Release -p:IncludeS7CommPlus=false

# V20 (pure MIT)
dotnet build tools/tiaportal-mcp/src/TiaMcpServer/TiaMcpServer.V20.csproj -c Release -p:IncludeS7CommPlus=false

# V19 (pure MIT; requires local Portal V19 PublicAPI)
dotnet build tools/tiaportal-mcp/src/TiaMcpServer/TiaMcpServer.V19.csproj -c Release -p:IncludeS7CommPlus=false
```

## Verifying SHA-256 Checksums

To confirm deployed binaries match your audited build:

```powershell
Get-Content .\runtime\v21\SHA256SUMS.txt | ForEach-Object {
  $hash, $name = $_ -split '\s+', 2
  $actual = (Get-FileHash -Algorithm SHA256 -Path (Join-Path .\runtime\v21 $name)).Hash.ToLower()
  if ($actual -ne $hash.ToLower()) { throw "HASH MISMATCH: $name" }
  Write-Host "[ OK ] $name"
}
```

## Why Hosted CI Is Offline Only & How to Enable Self-Hosted TIA CI

GitHub-hosted runners cannot install licensed Siemens TIA Portal software (`Siemens.Engineering*.dll` and an active TIA instance). Therefore:

- **Hosted CI (`offline-checks.yml`, `validate.yml`)**: validates zero-dependency unit tests, dead-tool references, zero-CJK/zero-binary hygiene, JSON schemas, and version consistency.
- **Self-hosted TIA CI (`self-hosted-tia-e2e.yml`)**: a manual `workflow_dispatch` workflow that targets runners labeled `[self-hosted, windows, tia-portal]`. Register a Windows engineering VM with TIA Portal V20/V21 installed to run end-to-end build, `doctor`, and smoke checks inside your own network.
