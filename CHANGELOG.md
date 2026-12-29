# Change Log

## [2.8.3] - 2026-12-29 - .NET 8 JSON Serialization Fix in McpConfigInstaller

### Fixed
- Replaced generic `JsonArray.Add<string>(...)` calls with `JsonArray.Add(JsonValue.Create(...))` in `McpConfigInstaller.BuildServerEntry` to prevent `InvalidOperationException` (`JsonValueCustomized<string>` requiring `TypeInfoResolver`) on `.NET 8` when serializing optional args (`--lang`, `--allow-write`, `--allow-plc-download`, `--audit-log`).
- Expanded `MultiVersionConfigTests` (Antigravity case) to exercise every optional arg branch on `.NET 8` CI.

## [2.8.2] - 2026-12-29 - Security Patch (YamlDotNet 18.1.2), Antigravity & DeepSeek Harness Support, One-Click Auto-Build & Zero-Warning Build

### Security
- Upgraded **`YamlDotNet` `13.7.1` → `18.1.2`** across all three `.csproj` files (`TiaMcpServer.csproj`, `TiaMcpServer.V19.csproj`, `TiaMcpServer.V20.csproj`) to fix high-severity advisory **`GHSA-r5w3-c3gf-w53h`** (`NU1903`). Verified YAML spec deserialization end-to-end with `tia.cmd gen --dry-run`.

### Added
- **Antigravity & DeepSeek Harness auto-registration**: `McpConfigInstaller.cs` and `tia doctor` now detect and manage **Antigravity** (`~/.gemini/config/mcp_config.json`, `mcpServers`) and **DeepSeek Harness** (`%DSH_HOME%\profiles\web\cordis.patch.yml` / `~/.dsh\profiles\web\cordis.patch.yml`, Cordis YAML patch with `# BEGIN/END TIA-PORTAL-MCP: <key>` markers for safe side-by-side coexistence). Added `--host agy` and `--host dsh` aliases plus DSH YAML output in `tia config --print`.
- **One-click auto-build in `setup-mcp.bat`**: offers to run `scripts\Build-Server.ps1` automatically when no compiled engine exists yet (plus `--auto-build` for non-interactive setups).
- **`.gitattributes`**: enforces `CRLF` on `.bat`/`.cmd`/`.ps1` and `LF` on C#/docs/JSON/YAML/Python/SVG.
- **Unit tests**: +7 new assertions in `MultiVersionConfigTests.cs` covering Antigravity and side-by-side DeepSeek Harness YAML patches.

### Changed
- **Zero-warning build**: fixed `MSB3539` (moved `BaseIntermediateOutputPath` before `Sdk.props` in V19/V20 `.csproj`), `CS8604` (`Loc.F`), `CS8602` (`OpcUaLiveReader.cs`), `CS0162` (`Portal.Blocks.cs`), and `CS0649` (`Portal.HwHmiConnection.cs`).
- Updated `README.md`, `README.es.md`, `docs/installation-and-usage.md`, `docs/es/installation-and-usage.md`, `manual/quickstart.md`, and `manual/es/quickstart.md`.

### Verification
- `scripts/Build-Server.ps1` (auto-detected TIA Portal V19): **0 warnings, 0 errors** (100% MIT).
- `scripts/Run-LocalChecks.ps1 -AllowLocalRuntime`: **ALL 4 GATES PASSED** (0 CJK, 0 promo, 0 unexpected binaries, 0 dead tool references, `Validate-Bundle.ps1 -Strict` PASSED for `2.8.2`, offline suite **828 passed, 0 failed, 0 skipped**).

## [2.8.1] - 2026-12-29 - Universal Multi-Version Launchers & Side-by-Side MCP Registration

### Added
- **Universal conflict-free launchers**: `tia.cmd` and `setup-mcp.bat` now auto-detect TIA Portal **V19 / V20 / V21** and support explicit version selection via `--tia-major-version`, `TIA_MAJOR_VERSION`, or `.ap19/.ap20/.ap21` project extensions — never silently falling back to a wrong version.
- **Side-by-side multi-version MCP registration**: `setup-mcp.bat --all` and `tia config --versioned-name` / `--name <key>` register `tia-portal-v19`, `tia-portal-v20`, and `tia-portal-v21` side-by-side in JSON (`mcpServers` / VS Code `servers`) and Codex TOML without overwriting each other.
- **Multi-version runtime & diagnostics**: `Engineering.DetectAllTiaMajorVersions()`, safe fallback in `Program.cs` only when the compiled version is actually installed, and multi-entry validation in `tia doctor` across all registered `tia-portal*` host entries.
- **Auto-detecting `scripts/Build-Server.ps1`**: `-TiaVersion auto` (new default) detects every installed TIA Portal (V19/V20/V21) and builds each into its own isolated `runtime\v<ver>\` folder with its own `SHA256SUMS.txt`.
- **Unit tests**: `MultiVersionConfigTests.cs` (+20 assertions covering key validation and side-by-side coexistence across all 3 host config styles).

### Changed
- Updated `scripts/prewarm.bat`, `scripts/generate-project.bat`, `scripts/Validate-Bundle.ps1`, and all bilingual docs (`README*.md`, `docs/`, `CONTRIBUTING.md`, `cursor-mcp.example.json`, issue template) for the universal launchers.

### Removed
- Removed version-suffixed root launchers: `tia-v19.cmd`, `tia-v20.cmd`, `setup-mcp-v19.bat`, and `setup-mcp-v20.bat`.

### Verification
- `scripts/Run-LocalChecks.ps1 -AllowLocalRuntime`: **ALL 4 GATES PASSED** (0 CJK, 0 promo, 0 unexpected binaries, 0 dead tool references, `Validate-Bundle.ps1 -Strict` PASSED for `2.8.1`, offline suite **821 passed, 0 failed, 0 skipped**).

## [2.8.0] - 2026-12-29 - Bilingual EN/ES, TIA Portal V19 Support, Source-Only Builds, Two-Tier Safety & SBOM

### Added
- **Full bilingual English & Spanish support**: `--lang en|es`, `TIA_MCP_LANG`, OS UI culture detection, Spanish/English `FindTools` aliases (accent-insensitive), `es-ES` / `en-US` HMI text defaults, ES/EN/DE cross-reference diagnostic detection, localized `McpHints` and `ConnectFailureText`, and parallel Spanish documentation (`README.es.md`, `SECURITY.es.md`, `docs/es/`, `manual/es/`).
- **Native TIA Portal V19 support**: `TiaMcpServer.V19.csproj`, `Siemens/V19Compat.cs`, `tia-v19.cmd`, `setup-mcp-v19.bat`, and `#if !TIA_V19` guards for V20+ S7DCL / VCI APIs. Verified live compilation and `doctor` against Portal V19.
- **Two-tier safe-by-default operational policy + audit log**: safe read-only by default, Tier 1 (`--allow-write`) for offline project edits, Tier 2 (`--allow-plc-download`) for live PLC writes/downloads, hard lock (`--read-only`), and secret-redacted JSONL audit logging (`audit.jsonl`).
- **Source-only supply chain & reproducible builds**: `scripts/Build-Server.ps1` with `SHA256SUMS.txt` generation and automatic NuGet source fallback, `scripts/Run-LocalChecks.ps1` (pure PowerShell local verifier), `scripts/Check-NoChinese.py`, `scripts/Generate-Sbom.py` (CycloneDX 1.5 with zero-LGPL gate), `.github/workflows/release-sbom.yml`, and `.github/workflows/self-hosted-tia-e2e.yml`.
- **Installation & Usage Guides**: `docs/installation-and-usage.md` and `docs/es/installation-and-usage.md`.

### Changed
- **Optional LGPL-3.0 `S7CommPlusDriver`**: disabled by default (`IncludeS7CommPlus=false` = 100% MIT build); opt in explicitly with `-IncludeS7CommPlus` (`-p:IncludeS7CommPlus=true`).
- **Modernized READMEs**: refreshed `README.md` and `README.es.md` with badges, tech stack, hero banner, screenshots, architecture SVG, and animated terminal GIF demos.
- **Attack surface reduction**: removed 4 unused legacy dev-probe partial files (`Program.CliProbes/HmiTemplates/PlcHmiSyncXml/ReportBuilders.cs`) and trimmed `CliOptions.cs` to the 15 production options.

### Removed
- Removed all precompiled binaries from Git (`runtime/` and bundled OpenSSL DLLs).
- Removed all Chinese text, Chinese filenames/paths, and commercial desktop-app promotional references.

### Verification
- `scripts/Run-LocalChecks.ps1`: **ALL 4 GATES PASSED** (0 CJK, 0 promo, 0 unexpected binaries, 0 dead tool references, `Validate-Bundle.ps1 -Strict` PASSED, offline suite **801 passed, 0 failed, 0 skipped**).
- GitHub Actions `offline-checks` and `validate-bundle`: green.

## [2.7.13] - 2026-12-19 - Tool Search and Unified HMI Fixes

- `FindTools` supports common English and Chinese keywords. Searching for "watch table" prioritizes inspection tools; searching for "export watch table" prioritizes export tools. The default profile lists 65 tools; the full catalog contains 239 tools.
- `ApplyUnifiedHmiScreenDesignJson` matches the project language using each control's `culture` and reads back the text. If the specified language does not exist or is ambiguous, it reports failure to avoid overwriting other languages. When omitted, it prefers `zh-CN`, then falls back to the first available language. Other changes already applied are not automatically rolled back. See #75.
- `DescribeUnifiedHmiButtonEventScript` only queries existing events. When missing, it reports an error instead of creating a handler. The button event parameter hints at valid names such as `Down`, `Up`, and `Tapped`. See #73.
- Reading object properties now clearly distinguishes actual null values, invalid paths, and unsupported indexing syntax. Updated user guides and regression tests.
- Public examples now use generic names and documentation example IPs. The offline example default directory is now `TMP_EXPORT/Source/DemoPLC/Blocks`, and example mappings use `DemoAxis` and `DemoSystem`. Specify your own export directory explicitly when needed.

## [2.7.12] - 2026-12-07 - Read Live Values of Optimized DBs by Symbol (S7CommPlus)

Tool count 238 -> 239. Added `ReadPlcSymbolsS7Plus`; the engine directory now includes `S7CommPlusDriver.dll`, `libcrypto-3-x64.dll`, and `libssl-3-x64.dll`.

### Added

- **Read live values from S7-1200/1500 by symbol (#77, thanks to @huohuaing)**: `ReadPlcSymbolsS7Plus` uses S7CommPlus + TLS (port 102, the same protocol used by TIA Portal itself) to read **optimized DBs and instance DBs** by name—no need to enable PUT/GET or convert blocks to standard access. Pass `symbolsJson` to specify names (`DB_Motor.Speed` or `"DB_Motor".Speed`; pointing at a struct or array reads all members) or `prefix` to read an entire block. When a name is not found, similar names are suggested. `expectIdentityContains` provides an identity guard, and `password` is accepted for read-protected CPUs (never logged or echoed). Read-only: does not write values, force tags, or change CPU mode, so it is allowed under `--read-only`. `data.result` is `success` / `partial` / `failure`; `ok=true` only when every requested symbol is read. A total call timeout forcibly disconnects and returns failure if the driver hangs, leaving subsequent calls unaffected. This feature was previously commercial-only and is now open-sourced in this release.
- Built on [thomas-v2/S7CommPlusDriver](https://github.com/thomas-v2/S7CommPlusDriver) (LGPL-3.0), with source in `tools/tiaportal-mcp/vendor/S7CommPlusDriver/`, compiled separately into a dynamically loaded `S7CommPlusDriver.dll` so it can be replaced independently; TLS uses OpenSSL 3 (Apache-2.0). See `third-party/NOTICE.md` for our driver modifications and all licenses.
- Docs: `online-live-read-guide.md` now documents symbol syntax and prerequisites.

### Verification

- Offline tests 648/648 (added tests for symbol selection, value conversion, total timeout, and hang protection; fault injection fails as expected).
- PLCSIM Advanced V8 (CPU 1513 FW V4.0, TCP/IP mode, optimized DB): verified on both V21 and V20 engines. Values matched the PLCSIM API; typos, mismatched pairs, identity mismatches, unreachable targets, `--read-only`, and lite profile via `CallTool` all behaved as expected. No driver output leaked into stdout. Across 40 consecutive reads against PLCSIM, an occasional single request timed out, returned failure cleanly, and the next call succeeded—matching the closed-source version under identical conditions.

## [2.7.11] - 2026-11-07 - Server Read-Only Mode, Software Unit Tag Tables & Scoped Export, Cross-Reference Diagnostic Nodes

Tool count unchanged (238). `GetPlcTags`, `ExportBlocks`, and `ExportBlocksAsDocuments` each gain an optional `softwareUnit` parameter; added CLI flag `--read-only`.

### Added

- **Server read-only mode (#67 phase 1, thanks to @BoykaHe)**: Start with `--read-only` (or `TIA_MCP_READ_ONLY=1`). Reads, exports, and connecting/opening/closing projects continue to work; project edits, compiles, saves, downloads, online value writes, reflection invokes, and unknown tools are all rejected without executing anything. Direct calls, `CallTool`, and HTTP share the same allowlist. `closeForeignProject=true` and `Doctor` with its default Windows user-group modification are also rejected (`Doctor(fix=false)` is allowed). Opening older-version projects skips upgrade. Exports encountering an online PLC fail instead of auto-disconnecting. Exports still write to (and overwrite) caller-specified paths. This flag applies only to the MCP server; combining it with `tia` CLI verbs exits with an error. The `lite` / `full` profile only controls tool listing, not write protection.
- **Tag tables and user constants inside software units (#68, thanks to @BoykaHe)**: `GetPlcTagTables` lists unit tag tables (`Software units/<unit>/<table>`), and `ExportPlcTagTable` exports by that path. `GetPlcTags` reads the PLC root plus all units by default, while `softwareUnit` scopes it to one unit. Constant `value` contains the raw definition text (unevaluated); comments include all project languages. If a unit cannot be read, `complete=false` is returned with a warning. Specifying a non-existent unit errors immediately and lists available units.
- **Batch export scoped to a software unit (#66, thanks to @BoykaHe)**: `ExportBlocks` / `ExportBlocksAsDocuments` gain `softwareUnit` to export only that unit's blocks without mixing in the root or other units; with `preservePath`, outputs are placed under `Software units/<unit>/`. When omitted, `meta.scope=plcRoot` and both `excludedSoftwareUnits` and the message list the omitted units.

### Fixed

- **Cross-reference diagnostic nodes reported as "complete, 0 entries" (#60 follow-up, thanks to @BoykaHe for the repro)**: TIA Portal sometimes places a diagnostic notice (e.g., "Please recreate the cross-reference information") where a source object belongs; the node does not throw, has an empty `Path`, and has empty `References` / `Children`. Now, when the name matches such a notice (Chinese / English / German) and `Path` is empty, the node's branch is skipped, the result is marked incomplete, and the branch is named. Both conditions must hold to trigger.
- **Per-block failures in `ExportBlocks` only went to logs**: When a single block failed to export (locked file, license, Openness refusal), the call still reported success and callers could not tell. Now `meta.failures` lists each failure, `meta.failedBlocks` counts them, and `success=false` when any block fails.

## [2.7.10] - 2026-11-07 - Cross-References Into DB Members, Software Units in Block/Type Listings, UDT Field Reading

Tool count unchanged (238). `GetTypeInfo` gains an optional `includeMembers` parameter.

### Fixed

- **Cross-references descend into child branches (#60 part 2, thanks to @BoykaHe)**: `GetCrossReferences` now recursively reads `SourceObject.Children`. On V21, references for global DBs and instance DBs live under member sub-branches, which previously returned 0 at the top level: on a real project, `DB_HMI` jumped from 0 to 29 references, and an instance DB jumped from 2 to 84. Each entry now includes `SourceHierarchy` (e.g., `DB_HMI."DB_HMI".CmdStart`). A failure on one branch stops only that branch while siblings continue, and `UnreadBranches` lists unread branches. Depth and entry limits are enforced; only `Name` / `Path` / `References` / `Children` / `Locations` are read (never `UnderlyingObject`, no retries); if TIA Portal exits, an error is thrown directly. Delete previews also include hierarchical reference paths.
- **`GetBlocksWithHierarchy` missed blocks inside software units (#61, thanks to @BoykaHe)**: Now adds a top-level `Software units` group with one subgroup per unit, with block paths formatted as `Software units/<unit>/<group>/<block>`, accepted directly by `ExportBlock` / `GetBlockInfo`, etc. Paths rooted at `Program blocks/` also resolve. `meta.scope` reports coverage; if a unit cannot be read, `complete=false` and `excludedScopes` lists the omitted scopes.
- **PLC sync check for absolute-addressed HMI tags was a no-op**: `ValidateClassicHmiMinimalPackagePlcSync` previously checked only symbolic `ControllerTag` bindings, so a package with exclusively absolute addresses passed without verifying anything. Now I/Q/M addresses are checked against the PLC tag list (`%E`/`%A` treated as equivalent to `%I`/`%Q`), emitting warnings and counts for missing addresses, address-less lists, truncated lists, and DB addresses that cannot be checked offline (absolute addressing does not require a PLC tag, so it does not block). `GetPlcTags` output can be passed directly.

### Added

- **PLC data types inside software units (#62, thanks to @BoykaHe)**: `GetTypes` lists types from both the PLC root and each software unit, with `TypePath` (e.g., `Software units/U1/UDT_A`) and `Owner`. `GetTypeInfo` / `ExportType` / `ImportType` and related tools resolve unit types via this path. If a unit cannot be read, `meta.complete=false`.
- **`GetTypeInfo(includeMembers=true)` reads UDT fields**: Extracts each field's hierarchical path, data type, explicit start value (including array element start values), and comments from the exported document, supporting both direct nested `Member` and `Member -> Sections -> Section -> Member` shapes. If any field in the document cannot be walked, `complete=false` is returned with details; `ExportType` remains authoritative. If export fails (e.g., uncompiled type), basic info is still returned with `complete=false` and the reason for the fields section.

## [2.7.9] - 2026-11-07 - HTTP UTF-8 Input Decoding, Honest Incomplete Cross-References, Absolute Addressing in Classic HMI Tag XML

Tool count unchanged (238).

### Fixed

- **HTTP transport corrupted Chinese / special-character inputs (thanks to @FalseLeonLai, from PR #59)**: When `Content-Type` omits `charset`, .NET Framework's `HttpListenerRequest.ContentEncoding` returns the system default encoding (GBK on Chinese Windows) instead of null, so the previous fallback to UTF-8 never fired. A non-breaking space U+00A0 in a group name was decoded as a corrupted GBK character, causing every block under that group to fail with `Block not found`; Chinese paths and comments were corrupted the same way. Decoding now defaults to UTF-8 and honors another charset only when explicitly specified by the client. stdio transport is unaffected.
- **`GetCrossReferences` reported success after mid-enumeration errors (#60, thanks to @BoykaHe)**: When Openness threw mid-enumeration, the exception was swallowed and the partial (or empty) list was returned with `success=true`. Now partial results are returned with `Complete=false`, `Truncation` describing the reason, and `success=false`. The same applies when `Sources` is missing, a source's `References` cannot be read, or a source has unexpanded `Children`. If TIA Portal exits during enumeration, an error is thrown instead of returning partial results. Delete previews in `DeletePlcBlock` / `DeletePlcTagTable` / `DeletePlcType` now include `crossReferenceComplete` / `crossReferenceTruncation` and emit warnings when incomplete so "only 4 references found" is not mistaken for the full set. (Recursive reading of `Children` followed in 2.7.10.)
- **`BuildClassicHmiTagTableXml` lacked absolute addressing and silently ignored unknown parameters (#57, from #13 @King618219 testing)**: When a tag provides `LogicalAddress` (or `Address`, e.g., `%M10.0`), it now generates `AddressAccessMode=Absolute` + `LogicalAddress` + `Connection`, matching the structure verified on V21 in #13. Connection name can be set at table level (`ConnectionName`) and overridden per tag (`Connection`); when table-level `Absolute=true`, every tag must have an address. Unknown keys now fail immediately with `InvalidParams` and list supported keys instead of silently generating internal tags. `analysis` adds `absoluteBindingCount`. On V21, Classic / Basic panel tag imports accept only absolute addresses.

### Added

- **Structured error context on refused exports (#63, thanks to @BoykaHe)**: When `ExportBlock` / `ExportType` fails precheck or export, the error text ends with `ERROR_CONTEXT: {json}` containing `code`, `phase` (`precheck` / `export`), object identity, `scope` (`object` for single-object failures; `session` when TIA exited or no project is open), `reason`, `rootCauseKnown`, `retryable` (always false), and `nativeMessage`. Because "not permitted" alone cannot distinguish permissions from capability limits, `reason=notPermitted` sets `rootCauseKnown=false`.

## [2.7.8] - 2026-10-26 - Software Units Reader, Unified Discrete Alarms, Clearer Reflection Denial Messages

Tool count 235 -> 238; lite profile unchanged (new tools discoverable via `FindTools` and callable via `CallTool`).

### Added

- **`GetSoftwareUnits` (#55, thanks to @BoykaHe for the detailed report)**: Lists S7-1500 software units and the blocks inside each unit. Openness exposes units only via `PlcUnitProvider.UnitGroup.Units`, so `GetSoftwareTree` and block tools previously could not see them.
  - Each block exposes a `Software units/<unit>/<group>/<block>` path accepted directly by `ExportBlock`, `GetBlockInfo`, `DescribeBlockLogic`, and other block tools without new parameters.
  - `GetSoftwareTree` now also lists blocks inside software units.
- **`EnsureUnifiedHmiDiscreteAlarm` / `GetUnifiedHmiDiscreteAlarms` (#54)**: Create/update WinCC Unified discrete alarms with field-by-field readback, and list existing alarms along with the project's actual alarm classes. Validates inputs before writing to reject values TIA accepts but fails to compile: missing trigger tag, missing alarm class, duplicate trigger tag + bit, bit index exceeding tag width, and invalid trigger data type—verified on V21 that only `Bool` and bit-string types (`Byte` / `Word` / `DWord` / `LWord`) are valid trigger tags; integers (`Int`, `UInt`, `DInt`, ...), `Real`, and `String` fail HMI compile with `"The data type of the tag is not permitted for this type of alarm"`.

### Fixed

- **Clearer reflection denial message (#55)**: When `InvokeService` / `InvokeObject` with `allowWrite=false` refused a non-allowlisted method, it returned `"Method not allowed (read-only mode)"`, making it look like the entire engine was in read-only mode. It now states that this is a restriction of **this call**, lists methods allowed with `allowWrite=false`, and points to `GetObjectProperty` / `GetSoftwareUnits`.

### Docs

- **`ApplyUnifiedHmiScreenDesignJson` font support (#54)**: Each control accepts `font`, e.g., `{"Size": 28, "Weight": "Bold"}` (`Weight` / `Name` use TIA enum names such as `Bold`, `SiemensSans`), readable back via `GetObjectProperty(propertyPath="Font.Size")`. Already supported; now documented in the tool description.
- **Batch placing controls (#54)**: `ApplyUnifiedHmiScreenDesignJson` places an entire screen in a single call (~9 s for 100 controls on V21, 0.1–0.3 s per control), avoiding one model round-trip per control with `EnsureUnifiedHmiScreenItem`.

## [2.7.7] - 2026-10-22 - Classic Panel HMI Connections & Integrated Unified Connections on V21

Tool count unchanged (235). Affects only how `EnsureUnifiedHmiConnection` creates new connections on TIA V21; V20 behavior unchanged.

### Fixed

- **On V21, `EnsureUnifiedHmiConnection` now uses the hardware-layer connection API (#13, thanks to @King618219 for testing).** V21 Openness provides `CommunicationManagement.Connections.Create<HmiConnection>(HMI network node, PLC CPU, PLC network node)`:
  - **Classic panels** (Basic / Comfort, including 2nd-gen): PLC<->HMI connections can now be created automatically. Imported HMI tag XML uses absolute addressing (`AddressAccessMode=Absolute` + `LogicalAddress`, non-optimized DB); the start screen still must be configured once in the TIA Portal UI.
  - **WinCC Unified panels**: Newly created connections are **integrated connections** (PLC partner configured), so `EnsureUnifiedHmiTag` can bind symbolically by PLC tag name without requiring absolute addressing or non-optimized DBs (related to #50, #53).
  - Prerequisite: both Ethernet interfaces must be on the same subnet (`ConnectDeviceNodesToProfinetSubnet`, passing the interface module on the HMI side, e.g., `HMI_1/HMI_1.IE_CP_1`). If not networked, the call refuses with an explanation and makes no changes.
  - A second connection cannot be created between the same HMI/PLC pair: the error names the existing connection so you can reuse it (if an existing connection is a non-integrated connection created by an older release and you need symbolic binding, delete it in TIA Portal UI and re-run).
  - On Unified panels, if hardware-layer creation fails, it falls back to the previous non-integrated method and records the reason.
- **TIA V20**: Lacks this API; behavior unchanged. Classic panel error message now states "cannot be created on V20; supported on V21".

## [2.7.6] - 2026-10-22 - Everyday Editing Tools: Tags, Tag/Watch Tables, Instance DBs, Delete Device, Rename, Hardware Compile, Archive

Tool count 224 -> 235; lite profile 62 -> 65 (the three delete tools are listed directly by name and not forwarded by `CallTool`).

### Added

- **`GetPlcTags`**: Lists PLC tags directly (name / data type / address / comment / HMI visibility) without exporting XML. Filterable by tag table, name substring, and address prefix (e.g., `%Q` for all outputs) to inspect used or free addresses.
- **`SetPlcTag`**: Creates a tag or updates an existing tag's name / data type / address / comment in place with readback. Rejects duplicate names; warns (without blocking, matching TIA) when an address overlaps another tag; rejects invalid comment languages before modifying anything.
- **`DeletePlcTag`** / **`DeletePlcWatchTable`** / **`DeleteDevice`**: Same contract as `DeletePlcBlock`—`dryRun=true` by default to preview impact, then real delete with readback verification. `DeleteDevice` accepts only a device name or its CPU/head module name; passing a module name is rejected so "delete one module" never wipes out the whole station with its program.
- **`CreatePlcTagTable`** / **`CreatePlcWatchTable`**: Creates empty tag or watch tables, optionally inside an existing group.
- **`CreateInstanceDB`**: Creates an instance DB directly for an FB (default name `<FB>_DB`, auto-numbered) and reads back to confirm it belongs to that FB.
- **`RenamePlcObject`**: Renames blocks / changes block numbers, data types, tag tables, watch tables, and devices. Checks for duplicates first; refuses block renumbering when auto-numbering is enabled (Openness cannot disable auto-number); warns when renaming a DB may break symbolic HMI tag bindings.
- **`CompileHardware`**: Compiles a device's hardware configuration (modules, addresses, networks, firmware) and returns TIA errors/warnings—`CompileSoftware` compiles only program code.
- **`ArchiveProject`**: Archives the open project to a `.zap21` / `.zap20` file (for backup/handoff). Rejects if there are unsaved changes (the engine does not save on the user's behalf) and refuses to overwrite an existing archive.

### Fixed

- **`EnsureUnifiedHmiConnection` on Classic panels only reported `Create(string) not found on ...ConnectionComposition` (#13 testing).** Now explains clearly that this is a Classic WinCC panel (Basic / Comfort), Openness cannot create Classic HMI connections there, and the tool is for WinCC Unified panels only.
- **Importing HMI screens / tag tables / connections / technology object XML on V20 failed on version headers.** These 4 import entry points did not rewrite `<Engineering version="V21" />` to the active TIA version or add a UTF-8 BOM like blocks, types, and PLC tag tables did—even though engine-generated HMI XML carried a V21 header. All 4 now normalize first (spotted in fork GabrielSRR ffebe6e).
- **`Bootstrap` and `RunCapabilitySelfTest` claimed to be read-only but could trigger UAC to add the current user to the Openness group.** Both called a group check that auto-added missing users. They now only check without modifying; use `EnsureOpennessUserGroup` or `Doctor(fix=true)` to add membership (spotted in fork yaorb a0eeb38).

## [2.7.5] - 2026-10-14 - Clearer Connection Errors, CLI Argument Order, No More False-Success Unified Connections

### Fixed

- **Connection failures only reported the final message (#51).** The engine tries attaching to each running TIA Portal instance before launching a new one; previously, if launching also failed, only `Connection to TiaPortal failed` (from `TiaPortal..ctor`) surfaced while per-process attach errors stayed in logs. Now the error lists why each process failed to attach (timeout / exception type and first line) and notes that a confirmation dialog may be open in TIA Portal.
- **Global flags before a CLI verb were silently treated as MCP server mode (#51).** `TiaMcpServer.exe --tia-major-version 21 prewarm` started as an MCP server without error and exited 0 when stdin closed. It now detects and executes the command; server mode is entered only when no verb is present. `gen --tia-major-version 21 x.json` also no longer mistakes `21` for the spec path.
- **`EnsureUnifiedHmiConnection` reported "ensured" while failing to connect at runtime (#50).** Three fields were never read back: `DisabledAtStartup` stayed at Openness's default `True` (so the runtime never connected), `InitialAddress` kept hardcoded `192.168.0.1/.2` PLC/HMI IPs, and `Partner/Station/Node` are read-only in Openness and were never written. Now `DisabledAtStartup` is set to `False` and read back; both IPs are updated from hardware config and read back (preserving other keys); subnet membership is verified; failures return error. The message truthfully labels it a **non-integrated connection**—HMI tags over such a connection must use absolute `address` binding (non-optimized DB); symbolic binding requires creating an integrated connection manually under TIA "Devices & networks -> Connections". Manually created integrated connections are read back without overwriting addresses.
- Updated tool descriptions, Bootstrap limitations, and SKILL docs where they previously contradicted the above by recommending symbolic binding over absolute addressing.

## [2.7.4] - 2026-10-07 - Audit & Hardening: Concurrency, CallTool, HTTP Bridge, Download Safety, False Successes; Batch HMI Properties

Hardening pass verified against the Openness manuals (V18–V21, local RAG) (PR #45, thanks to @zy13027), plus two read-only HMI batch tools from PR #44 (thanks to @DenLucas). Tool count 222 -> 224.

### Fixed

- **Engine failed to start on some V21 machines.** It looked only at `_InstalledSW\TIAP21\TIA_Opns\Path`, which some V21 installs (tested: V21 Upd2 on a non-`C:` drive) do not write, failing at startup with `Could not find DLL 'Siemens.Engineering.Base'` (MCP hosts saw only `"Connection closed"`). Now falls back to the documented assembly registry path `Openness\21.0\PublicAPI\...`, including in version auto-detection.
- **Openness calls were never serialized.** The SDK spawns a task per request, so parallel `tools/call` requests entered the process-wide `Portal` singleton concurrently. All tools requiring a TIA handle now pass through a single gate (honoring cancellation while queued).
- **`CallTool` was broken for 9 tools.** Async tools returned a serialized `Task` object instead of their result; tools with injected `IMcpServer`/`RequestContext` parameters (`ExportBlocks`, `ExportTypes`, `ImportBlocksFromDocuments`, ...) always failed for missing parameters. Now awaits tasks, supplies injected parameters, returns the target tool's response verbatim, rejects unknown/misspelled parameter names before execution, and sets `isError=true` on failure.
- **Parameter name casing was silently ignored.** The SDK binds parameter names case-sensitively (e.g., `FindTools({"Query":...})` did not error and dropped `query`), while diagnostics matched case-insensitively. Diagnostics are now case-sensitive and suggest the right casing. The old offline sentinel assuming case-insensitivity was updated to pin the observed behavior.
- **One HTTP bridge timeout poisoned all subsequent requests.** The timed-out request's reader thread kept reading the shared stream and swallowed the next response. Replaced with a single reader thread + ID routing; default timeout 600 s (`--http-timeout-seconds`); sends `notifications/cancelled` to the engine on timeout; returns 502 immediately if the engine dies instead of waiting for timeout.
- **`GoOffline` swallowed its own thrown exception** and returned a normal message; now returns an error and reads back state to confirm offline.
- **`GoOnline`'s `ipAddress` never worked.** Code looked for a nonexistent `GoOnline(address)` overload and silently fell back to the configured address. Now follows the manual: selects the route via `ConnectionConfiguration.ApplyConfiguration` before `GoOnline()`; errors explicitly when already online (manual: calling while online throws). Exceptions are no longer disguised as `NotReachable`.
- **`CheckDownloadReadiness` hardcoded `IsConsistent = true`.** Now reads `IsConsistent` per block and lists uncompiled blocks/types in `Issues`.
- **CPUs could remain in STOP after download.** The manual handles `StartModules` in the **post**-download delegate, which was empty here. Pre- and post-download delegates now share the same response table.
- **`DataBlockReinitialization` response value was not a member of its enum** (manual: `StopPlcAndReinitialize` / `NoAction`), so it never applied and downloads failed silently. Fixed; unrecognized responses are no longer swallowed and list valid values.
- **Failed `MoveBlockToGroup` could lose the block.** It deleted before importing, and `finally` deleted the only exported copy when import failed. Now restores the block to its original group on failure; if restoration also fails, preserves the export file and prints a recovery command.
- **`ImportBlocksFromDirectory(overwrite=false)` still overwrote when `Find` failed** and counted empty import results as success. Both now report failure. With `overwrite=false`, import uses `ImportOptions.None` because `Find` checked only the current group by filename, which still overwrote blocks whose name differed from their filename or existed in another group.

Additional fixes from maintainer pre-merge review:

- **`localhost` prefix does not restrict to loopback.** `http.sys` binds `http://localhost:<port>/` on all interfaces and routes by `Host` header, allowing LAN clients sending `Host: localhost` through when no key is set. Without a key, each request now checks the TCP peer address and returns 403 for non-loopback peers.
- **HTTP bridge: colliding client IDs crossed responses.** Clients each count from 1; if client A's `id=5` timed out while still running and client B sent `id=5`, A's late response went to B. The bridge now assigns its own IDs and translates back on response. Also fixed a race between `Expect` and `Close` (which caused waiting until timeout instead of immediate 502).
- **Three download prompt responses used the wrong types** (verified via V21 PublicAPI reflection): `AlarmTextLibrariesDownload` is a selection (`ConsistentDownload`/`NoAction`), `UserManagementDownload` is a 3-way choice (uses `KeepOnlineUserManagementData` so CPU users/passwords are not overwritten), and `DownloadCertificate` is informational only. Previously all answered `Checked` and never applied.
- **`DifferentTargetConfiguration` still auto-accepts, but no longer silently**: `Message` and `Warnings` explicitly state the online module differs from configuration and ask to verify the target CPU.
- **Stale "foreign project" flag on `CloseProject`/`OpenProject`.** Opening our own project and then calling `AttachToOpenProject` on the user's project kept the flag marked as "ours", letting `CloseProject` close the user's project. Attaching or `GetState` rebinding to a different project now clears the flag (rebinding to our own preserves it). `OpenProject`'s foreign check moved after auto-connect.
- **`Validate-Bundle.ps1` crashed on Windows PowerShell 5.1**: the new git check wrote to stderr in ZIP bundles (no `.git`) or forks, which `ErrorActionPreference=Stop` promoted to a terminating error. That advisory check is now non-fatal.
- **`OpenProject` closed the current project before validating the path**, losing unsaved edits on typos. Now validates first.
- **`CloseProject` could close the user's own project.** Added the `closeForeignProject` guard matching Open/Create. Projects opened via the `Projects.Open` fallback or `OpenSession` were also previously misclassified as "foreign".
- **`SetWatchTableModifyValue` ignored the write result**, reporting "set" even when nothing was written; all failure paths now return errors.
- **`DownloadToPlc` treated `Ok=false` with no error text as success**; any failure now returns `isError=true`.

### Security

- **Aborting active test/debug functions is now opt-in**: new parameter `abortActiveTests` (default false). Per the manual, `ActiveTestCanBeAborted=AcceptAll` cancels active test and debug functions during download. All download prompts and answers are recorded in `Meta.downloadPrompts`.
- **7 tools that affect the CPU or delete project data** (`DownloadToPlc`, `GoOnline`, `SetWatchTableModifyValue`, `DeletePlc*`) are listed directly by name in the default lite profile and refused via `CallTool` (so host per-tool approval sees the real name). `InvokeObject`/`InvokeService` with `allowWrite=true` are also refused via `CallTool`.
- **All tools carry MCP annotations** (`readOnly` / `destructive` / `idempotent` / `openWorld`) from a central `ToolSafety` table; previously none were set, so spec defaults treated every tool as potentially destructive.
- **HTTP**: Refuses to start on non-loopback prefixes without an API key; rejects browser requests with non-loopback `Origin`; accepts key via `TIA_MCP_HTTP_API_KEY` env var and redacts it from startup logs; uses constant-time comparison.

### Optimizations

- Tool JSON output no longer escapes every quote and CJK character as `\uXXXX` (which models read verbatim), significantly shrinking localized responses; same for large-response spill headers.
- Cached full-AppDomain type-by-name scan results; precompiled block/type traversal name regexes; temporary import XML files no longer accumulate indefinitely.

### Docs / Engineering

- Inlined the plugin MCP config into `.claude-plugin/plugin.json` and deleted root `.mcp.json` (`${CLAUDE_PLUGIN_ROOT}` did not expand in cloned repos, preventing startup); `plugin.json` version had been stuck at 2.2.5 and is now updated per release.
- Replaced retired `ImportBlocksFromScl` references in handshake instructions and authoring guides with `ImportBlocksFromDocuments`; the dead-reference gate now also scans handshake instructions, Bootstrap text, and `SKILL.md`.
- Synchronized tool counts across README / SKILL / setup scripts / manifests (224 including PR #44; lite profile 62). The capability matrix generator no longer truncates descriptions containing `\"`.
- Offline regression tests: 163 -> 355 (tool safety table, CallTool binding & invocation, HTTP routing & security, download prompt answers, HMI batch reads).

### Added (PR #44) — HMI tag and screen-item PROPERTIES are readable in one call

- **`GetHmiTagDetails` / `GetHmiScreenItemDetails`: read the attribute VALUES of HMI tags and screen items, per tag table respectively per screen, in ONE call.** The server could already list their names (`GetHmiTags`, `ListObjectChildren`) and describe their API shape (`DescribeHmiTag`, `DescribeHmiScreenItem`), but a value — datatype, connection, address, PLC binding, position, size — could only be fetched one attribute per object per call through the `InvokeObject` reflection bridge. For a project with 223 tags and 26 screens that is thousands of round trips, over a tool that can also write and therefore cannot be handed to a read-only review agent. Both new tools are read-only by construction: no `allowWrite`, no write path.

  - `GetHmiTagDetails(softwarePath, tagTableName?, attributes?)` — one tag table, or every tag table of the HMI when `tagTableName` is empty, **including tables filed in a `TagTableGroup`** (the tag counterpart of the screen-group walk from PR #41). Default attributes: `Name, DataType, HmiDataType, Connection, Address, PlcTag, PlcName, AcquisitionCycle`.
  - `GetHmiScreenItemDetails(softwarePath, screenName, attributes?)` — every item on one screen with its CLR type (`HmiButton` / `HmiIOField` / `HmiText` / ...) plus **the screen's own size**, without which an item's position cannot be judged. Default attributes: `Name, Left, Top, Width, Height, Visible, Enabled`.

  Three properties they are built to keep, each one a failure that would otherwise stay silent:

  - **An attribute this object type does not have blanks that one value, not the call.** Openness throws for an unsupported attribute name; swallowing that per attribute is what lets one exotic column coexist with seven good ones.
  - **Every value that is not a JSON primitive is flattened to a string.** A `MultilingualText` (`Text`, `ToolTipText`, `DisplayName`) carries `Items[].Language.Culture.Parent.Parent...`; serializing it raises "a possible object cycle was detected" at depth 64 and takes the whole response with it. One exotic attribute must not be able to sink a 200-item inventory.
  - **`success` follows the failure count, and nothing is dropped.** An object that cannot be read is listed in `Failed[]` with a reason; `Meta.success` is false as soon as anything failed. The pattern this avoids is already in this server twice (`ExportHmiProgram` reports "HMI program exported" with all 41 objects in `Failed[]` and `success: true`; `ExportAlarmClasses` reports "not available for this PLC" the same way) — a caller that trusts `success` files an empty inventory as a complete one.

### Fixed

- **`InvokeObject` / `InvokeService` refused `GetAttributes`, the one call that reads several attributes at once.** It was answered with "Method not allowed (read-only mode)" although it provably only reads, which left one call per attribute as the only route. It is now on the read-only allowlist — and, because letting it through alone would not have made it work:

  - a nested JSON array is now ONE argument and becomes a string list (it used to arrive as the literal text `["Address","PlcTag"]`, which no `IEnumerable<string>` parameter accepts), while an array handed to a `string` parameter still arrives as that same JSON text as before;
  - overloads are selected by parameter TYPE, not by parameter count alone — `GetAttributes` has two overloads that each take exactly one parameter, so counting picked whichever the runtime happened to return first;
  - an `enum` parameter is parsed from its name instead of being passed as a string.

  `SetAttribute`/`SetAttributes` stay refused; the allowlist moved into the zero-dependency `ReflectionInvokeSafety.cs` so the offline suite can hold that line.

  This is a cheaper route for every caller, but it does **not** replace the two tools above: `InvokeObject` can still write, so a read-only agent must not be given it.

Additional fixes from maintainer pre-merge review:

- **Passing a PLC path read PLC tags as HMI tags and reported success.** `PlcSoftware` also has `TagTableGroup -> TagTables -> Tags`. Now accepts only `HmiTarget` / `HmiSoftware`; otherwise reports "not HMI software".
- **Misspelled attribute names looked like data.** `Adress` produced a column of nulls with `success=true`. Now distinguishes "value is null" from "object lacks this attribute": attributes unreadable on any object are listed in `Meta.unreadableAttributes` and noted in `Message`.
- **Mid-enumeration tag table errors were swallowed**, returning a partial list; now counted in `Failed`.
- **Classic HMI screens** expose only `Name`/`Parent` (verified in V21 PublicAPI); `GetHmiScreenItemDetails` now clearly explains that WinCC Unified is required instead of throwing an enumeration error.

## [2.7.3] - 2026-09-16 - Writing Unified JS Scripts No Longer Risks the TIA Process; Screens in Groups No Longer Invisible

### Fixed

- **Running `SyntaxCheck()` automatically after writing a Unified HMI JS event script could occasionally crash the entire TIA Portal process on TIA V21** (issue #36, reported by Moy-GH). It throws `NonRecoverableException`—not "this step failed" but "the process is gone": all handles become invalid and the freshly written, unsaved script is lost. Checking syntax was never the goal of the write call. `SetUnifiedHmiButtonEventScriptCode` and `EnsureUnifiedHmiButtonAction` now both add `syntaxCheck` with **default `false`**, skipping the check by default.

  Three companion changes ensure "skipped" never masquerades as "passed":

  - **Never emit `syntaxErrorCount` when skipped.** Emitting `0` falsely reports "check passed". Instead, explicitly emit `syntaxCheckStatus=skipped` and the skip reason; absence of the key means "not checked".
  - **No longer report success if the check kills the process.** Previously the exception was swallowed into `meta["syntaxError"]` and the call returned `"ScriptCode set"` even though the script died with the process. Fatal process-level exceptions are now reported as uncertain with recovery steps (reconnect, rewrite with `syntaxCheck=false`, save).
  - **Moved the `ScriptCode` write-failure check before syntax checking.** Previously it ran a call known to crash V21 against a script that had not even been written.

  Pass `syntaxCheck=true` explicitly when TIA's own syntax verdict is needed (as the forensic CLI flag `--validate-unified-hmi-action-syntaxcheck` does). For offline validation without touching TIA, use `BuildUnifiedHmiButtonActionScript`.

- **Screens inside a Unified HMI screen group (folder) were invisible to every screen tool.** (PR #41, contributed by @DenLucas) `GetHmiScreens`, `GetHmiProgramInfo`, `DescribeHmiScreen`, `ExportHmiScreen`, `ExportHmiProgram`, `EnsureUnifiedHmiScreen` and the button-action bind tool all resolved screens by reading only the HMI software's root `Screens` composition. A screen filed under a `ScreenGroups` folder (the normal way real WinCC Unified projects organize screens, e.g. `00_ScreenLayout/PopUps/LogOff`) was not found by name, not listed, and not exported — with no indication that a folder was the reason, only a plain "not found". Moving a screen to the HMI software's root made it visible again, which was the only symptom that pointed at the real cause.

  `TryListScreens` and every screen-by-name lookup now walk a shared recursive helper (`EnumerateHmiScreensRecursive` / `TryFindScreenByNameRecursive`, mirroring the existing `EnumeratePlcWatchTablesRecursive` pattern used for nested PLC watch/force table groups) that also descends into `ScreenGroups` — and, for Classic HMI, `ScreenFolder`/`Folders`/`Groups` — with cycle protection. Verified against a real TIA Portal V21 project with `LogOff`/`ModeRequests`/`PowerStatus` two levels deep in a screen group: all three now resolve by name and appear in `GetHmiScreens`. Not separately verified against a Classic (Comfort/Basic) HMI project with nested screen folders — that path follows the same existing `ScreenFolder` property names already used elsewhere in this file, but I only had a Unified project to test against.

  Maintainer follow-up on the same PR: two more lookups had the same shallow read — the reflection bridge's `objectKind=HmiScreen` / `HmiScreenItem` (`DescribeObject`, `GetObjectProperty`, `InvokeObject`, ...) — and now go through the same walk. The walk moved into the zero-dependency `HmiScreenWalk.cs` so the offline suite can feed it fake object graphs (Unified two-level groups, Classic nested folders, a self-referencing group, a collection that throws mid-enumeration); a lookup that fails still reads as "not found" instead of throwing, as before. The property names were checked against the V21 Openness assemblies: `HmiSoftware.ScreenGroups` -> `HmiScreenGroup.Groups`/`Screens`, and `HmiTarget.ScreenFolder` -> `Folders`/`Screens`. Classic popup / slide-in / template folders are still not walked, same as before this change.

## [2.7.2] - 2026-09-05 - Unaddressable Modules, Blocked Server Sessions, and Silent Empty Results

All three items come from field feedback in issue #33—"the tool exists, but cannot be used".

### Fixed

- **Device items containing `/` in their name were impossible to address.** `deviceItemPath` splits on `/`, while Siemens module names routinely contain `/`: `DQ 16x24VDC/0.5A ST_1`, `AI 4xI 2-/4-wire ST_1`, `AQ 4xU/I ST_1`, `DI 6/DQ 4_1`. Segment-by-segment matching could never express those names, breaking every hardware tool taking a device item path. Matching now tries joining subsequent segments back into `a/b/c` from longest span to shortest, preferring the most specific match. Child names form a small finite set, so this is deterministic, needs no escaping syntax, and preserves all existing paths.
- **When a device item had no I/O addresses on itself, it only said "no I/O addresses".** On distributed I/O (ET200 series) and rack stations, addresses often live on **child items** rather than the module itself. Now, when the item's own list is empty, it drills down one level and lists children that carry addresses along with an address summary so callers can retry with the child path directly.
- **`GetPlcTagTables` returned an indistinguishable empty list.** Three different causes produced identical output: the PLC genuinely has no tables / `TagTables` has a different name in this version / reading the property threw and was swallowed. Empty results now include traversal evidence (`walkedGroupType` / `tagTablesPropertyFound` / `tagTablesPropertyError` / `groupsVisited` / `notes`) and explicitly warn that an empty list does not prove no tables exist. Non-empty results are unchanged with no diagnostic clutter.

### Added

- **`ConnectIsolated`** — starts a fresh headless TIA Portal instance without attaching to, modifying, or closing any window or project the user already has open.

  This fixes a **lockout interaction**: `Connect` prefers attaching to an instance that already has a project open, while `OpenProject` (rightly) refuses to touch someone else's project—so whenever the user had any project open in TIA Portal UI, the entire server became unusable. `ConnectIsolated` lets the user keep working in the UI while MCP runs its own project in isolation.

  Must be the first connection call in the MCP process (spawning an isolated instance after binding another connection would leave an unmanaged portal process that later attaches could hijack, causing intermittent `"no open project"` errors). Included in the default lite profile so an open TIA UI is never a dead end.

### Verification

Verified live on a real project copy (S7-1200 + S7-1500, V21) **entirely inside an isolated instance without touching the user's open project** (confirmed by portal process check), 22/22 passing: full and shorthand paths to modules containing `/` returned addresses; a CPU with no own addresses listed `PROFINET interface_1` / `HSC_1..3` with their addresses; `ConnectIsolated` started an instance with handle readback and rejected duplicate calls; no regressions on 2.7.1 false-success fixes (7 tools still error on bad paths; 4 valid inputs still succeed). Negative sentinels confirmed fabricated wrong names still error (no greedy mis-matching), regular modules work, `GetDeviceItemTree` is intact, and non-empty tag table lists omit diagnostic fields.

**Also verified on V20** (V20 engine + `--tia-major-version 20` + a V20 project copy, S7-1200 + S7-1500), 8/8. This corrected two assumptions in issue #33:

- **V20 can read module I/O addresses**: on the same S7-1200, `AI 2_1` returned 1 entry and `DI 6/DQ 4_1` returned 2 entries. "V20 Openness does not populate module I/O addresses" is not a general limitation—it is likely specific to distributed I/O (ET200SP) where addresses live on child items, which the new child-hint output locates.
- **V20 `GetPlcTagTables` enumerates normally**: the two PLCs returned 1 and 5 tables respectively. Empty enumeration is not a general V20 issue either; it depends on the specific project/software shape, which the new traversal evidence fields pinpoint.

**Honest gaps not yet verified**: no **ET200SP** distributed I/O station was available in our test projects, so child drill-down was verified on an S7-1200 CPU (same code path, different hardware shape). The **empty-list branch** of tag table enumeration could not be triggered naturally because every PLC had a default table; evidence collection was verified via temporary instrumentation (subsequently removed).

Tool count 221 -> 222, lite 54 -> 55 (well under the 128 cap). Offline suite 126/126, dead-reference gate PASS.

## [2.7.1] - 2026-09-05 - Sweep of "Wrong Path Reported as Success"

No new features—only fixes, all from the same bug class: **reporting "did not succeed" as a definite conclusion**.

This class is far more dangerous than crashes. A crash stops the caller; `"0 found"`, `"now offline"`, or `"0 differences"` lets it **keep going** and carry a false fact into every subsequent step—especially for AI clients without a second source of truth.

### How They Were Found

Added pre-release gate `scripts/Sweep-WrongPathHonesty.py`: feeds a nonexistent path to **every read-only tool** against a real project and flags any that return success. The first pass flagged 10.

Because judging nonexistent-path behavior requires a real project, this check runs as a manual pre-release gate rather than CI. It includes a negative sentinel asserting valid inputs still succeed—otherwise a broken build that errors on everything would score 100%.

### Fixed

- **`CompareSoftwareToOnline`** — the costliest item in the batch. Its entire job is answering "should I download?". On a wrong path it returned a normal response with `Entries=null`, which callers read as "0 differences — online and offline match, skip download". Failures did the same, and one path even hardcoded `IsOnline=true` right alongside `"The operation is not permitted in offline mode"`. All three paths now fail explicitly and warn `"NO comparison result — do not treat as identical"`.
- **Compare states ending in `Identical` were counted as differences**, reporting `"Compare complete: N differences"` for identical objects and risking unnecessary downloads.
- **`GoOffline`** — on a wrong path or when `OnlineProvider` was unavailable (where `provider?.GoOffline()` did nothing), it still returned `"'X' is now offline"`. Callers believed the session was closed while it remained online—blocking subsequent `CompileSoftware` / `Export*` with `"not permitted in online mode"` and holding open a programming connection on the live CPU.
- **`GetSoftwareTree`** — on a missing path it returned `"No PLC software found"` as the **tree body**, and the tool layer treated any non-empty string as success (`"Software tree retrieved from 'XXX'"`). The same `catch` returned exception text as the tree, reporting success even when traversal crashed halfway. When no project was open it returned an empty string, yielding a generic `InternalError` `"Failed retrieving"` instead of telling callers to `Connect`.
- **`GetTechnologyObjects`** — "no project open", "wrong path", and "enumeration threw" all returned an empty list reported as `"0 technology objects found in 'XXX'"`. An empty list has only one valid meaning: the PLC was resolved and genuinely has no TOs.
- **`GetOnlineState` / `GoOnline`** — returned `State="Offline"` for a nonexistent PLC, giving a definite answer to an unmeasured question. When `OnlineProvider` is unavailable, now reports `State="Unknown"` and clarifies "unmeasured != offline".
- **`GetPlcForceTables`** — returned `Items=[]` plus a normal "not found" response.
- **7 reflection-bridge tools** (`DescribeObject` / `DescribeObjectProperty` / `GetObjectProperty` / `ListObjectChildren` / `InvokeObject` / `DescribeService` / `InvokeService`) and **13 HMI Describe tools** — returned `Message="Object not found"` with an empty member list. Because the reflection bridge exists to probe paths, wrong guesses must fail loudly instead of being recorded as "confirmed empty". These paths now return `InvalidParams` instead of an unexpected internal error.
- **`meta.success` on the Describe family** — previously checked "member list non-empty", conflating **empty** with **failed** so valid objects with zero members reported `success=false`. Now returns `success=true` with `memberCount`.
- **`ImportBlock` readback validation used the filename as the block name** — importing OB100 XML saved as `OB100.xml` (whose TIA block name is `Startup`) reported a successful import as `"NOT found after import"`; conversely, if a block were silently downgraded (e.g., to OB1), matching by name alone could miss it while block number catches it. Readback now compares **block name + block number** declared in the XML: confirmed mismatches fail explicitly stating `"project was modified"`, and unreadable readbacks return with a `"warning: unverified"` prefix.
- **FB/FC builder `"StructuredText content cannot be empty"`** — the error cited the internal parameter name `structuredTextInnerXml`, whereas callers supply `$.structuredText.operations`.

The remaining 3 flagged tools (`GetOpcUaConfig` / `GetPutGetAccess` / `ProbePlcMonitorOnlineCapabilities`) explicitly return `ok=false`, which is self-consistent and **intentionally retained**.

### Verification

Verified live on a real project copy (S7-1200 + S7-1500, V21): flagged tools **10 -> 3**; with no project open, `GetSoftwareTree` and `CompareSoftwareToOnline` both instruct to `Connect` first; on wrong paths, `GoOffline` and `Compare` fail and list available PLCs; **on a valid path that is offline, the error points at online state rather than "PLC not found"** (guarding against over-correction). Negative sentinel confirmed 38 read-only tools still succeed on valid paths. Tool count unchanged (221), offline suite 126/126, dead-reference gate PASS.

## [2.7.0] - 2026-09-04 - Delete Family, Hardware I/O Addresses & Plug Locations, and a Silent Path Mis-Resolution Fix

Adds capabilities required to finish real engineering jobs: previously you could create blocks but not delete them, add stations but not change module addresses, and not plug in signal boards. Also fixes a silent hardware path mis-resolution bug more dangerous than a missing feature.

### Added

- **Delete family (#27)**: `DeletePlcBlock` / `DeletePlcTagTable` / `DeletePlcType`. All default to `dryRun=true`, previewing the resolved full path, object type, and **cross-references** before deletion. After a real delete, each **reads back** to confirm the object is gone before reporting success; if unreadable, reports `"unverified"`. Delete paths **reject regex and wildcards**—only one exact path is accepted. Default tag tables (`IsDefault=true`) refuse deletion.
- **Hardware I/O addresses (#33)**: `GetDeviceItemIoAddresses` / `SetDeviceItemIoAddress`. Addresses are raw **engine byte offsets** (`%I2.0` -> `startAddress=2`), stated explicitly with no conversion. Address changes default to `dryRun=true`, and real writes always read back and compare; overlaps, out-of-range values, and locked modules are judged by TIA and returned with the **exact reason**.
- **Rack plug locations (#26)**: `GetDevicePlugLocations` / `PlugDeviceItem`. Slot numbers always come from runtime `GetPlugLocations()`, never hardcoded. `PlugDeviceItem` plugs a submodule into an **existing device** (distinct from `AddDevice`, which creates an entire station), as clarified in its description. `dryRun` runs Openness's real feasibility precheck without modifying the project.

### Fixed

- **A typo in one device-item path segment no longer silently resolves to its parent.** When a segment failed to match, the resolver shifted its window forward by one and retried, eventually matching an intermediate segment globally and returning it verbatim. In testing, `'S7-1200 station_1/PLC_1/nonexistent_module'` resolved to `'PLC_1'` itself: reading addresses returned the parent's empty list ("no I/O addresses on this device item"), and **setting addresses would modify the parent** with no warning. Once a layer claims a segment, it no longer slides the window and must consume all remaining segments; sliding remains enabled only for nested device groups (where it is intentional). Affects all hardware tools taking a device-item path.
- **`SetDeviceItemIoAddress` now rejects negative start addresses during `dryRun`.** Validation previously ran only on real writes, so `dryRun` falsely promised negatives were valid.

### Verification

Verified live on a real crane project copy (S7-1200 + S7-1500, V21), 19/19: included **real block delete + independent readback confirming removal**, **real address edit 64 -> 700 + independent readback + restore**, overlapping address failing without modifying the address, and deleting an already-deleted block returning `NotFound`. Negative sentinels confirmed `dryRun` left the project untouched, valid full paths and shorthand paths without station prefix still resolved, and `GetDeviceItemTree` was unaffected. Offline suite 126/126, dead-reference gate PASS.

## [2.5.4] - 2026-09-04 - Fixes for "Looks Successful, Actually Failed" Defects

No new features—only fixes sharing one pattern: **invisible failures**—treating unreadable results as passing, swallowing exceptions into a wrong specific claim, or pointing models at unregistered tools. Callers (especially AI clients) saw green lights and pressed ahead until failures surfaced far downstream.

### Fixed

- **Wrong PLC path no longer reports "success, 0 blocks".** `GetBlocks` / `GetTypes` returned an empty list when the PLC path failed to resolve, causing the tool layer to report success. AI models concluded the PLC was empty and tried recreating existing blocks. Unresolved paths now fail explicitly and list available PLC paths.
- **Mid-traversal block list errors no longer return partial results as complete.** "Missing a few blocks" is harder to spot than "zero blocks" because it looks completely normal.
- **Invalid regex no longer degrades into "no matching blocks".** Previously each block wrapped regex matching in `try/catch`, swallowing syntax errors and returning an empty list—claiming the project had no matching blocks when the pattern itself was invalid. Now fails immediately with guidance.
- **Block lookup by name no longer returns the wrong block.** Names containing regex metacharacters triggered an unanchored match taking the first hit—and Siemens block names commonly contain `.`: requesting `FB_Motor.V2` matched `X_FB_MotorAV2_Old`, **returning the wrong block labeled with the requested name** and redirecting exports and cross-references to the wrong object. Lookup order is now: literal exact match -> anchored match -> ambiguity error listing candidates.
- **Unreadable compile results no longer count as zero errors.** `ErrorCount` is nullable specifically to represent "could not read". Five call sites wrote `(ErrorCount ?? 0) == 0`, including `tia compile`—which **exited 0**, misleading scripts and CI into thinking compilation passed.
- **HMI template "execution JSON check" was a tautology.** When the check delegate was omitted, it fell back to "no prior errors and has entries", which could never add a new error. Both the pre-release offline gate and the tool promising to check `"execution JSON shape"` hit that no-op path. The delegate is now required at compile time.
- **Batch HMI binding no longer treats "did not throw" as bound.** Readback was called and discarded; the Portal layer swallowed exceptions into `success=false`, hiding them from `try/catch`, while TIA silently ignored unsupported property names. Verification now requires hard evidence, explicitly marking unreadable bindings unverified.
- **Device tree traversal errors are no longer blamed on "wrong path".** Mid-traversal exceptions were swallowed into "not found", telling users to fix a valid path. The real cause is now included alongside the message.
- **Rejected connections no longer spawn orphan TIA processes.** Continuing to scan candidates after an authorization/whitelist rejection was pointless and ended by spawning a headless instance that would also be rejected and left idling.
- **Tool descriptions no longer reference nonexistent tools.** Three names (`SetForceTableEntry`, `GetCpuOnlineState`, `GetAxisParameters`) did not exist among the 209 registered tools. AI clients hit tool-not-found and searched for workarounds—including around the safety-sensitive force-write operation. Descriptions now state the facts and real alternatives.
- **Added physical-safety warning to `SetWatchTableModifyValue`.** It was the only action capable of driving physical hardware whose description lacked a warning.
- **Added `objectPath` guidance to the reflection tool family** (`GetObjectProperty` / `ListObjectChildren` / `InvokeObject` / `DescribeService` / `InvokeService`)—previously only `DescribeObject` documented what to pass per object kind.
- **Removed dead fallback branches that always returned null**, plus two unused/miscomputed return values (subgroup recursion overwrote instead of accumulating, reflecting only the last subgroup).

### Breaking Behavior Changes (Read Before Upgrading)

Conditions that previously **succeeded silently** now **fail explicitly**: wrong PLC path, invalid regex, incomplete block listing, and unreadable compile results. Scripts that assumed `"empty list == none"` should handle errors, because that empty list previously hid failed reads.

### Added: Offline Self-Test Suite & CI

This repository previously had **no test project and no CI** to guard against regressions. It now includes `tools/tiaportal-mcp/tests/TiaMcpServer.Tests` (22 tests, purely offline, no TIA required) and `.github/workflows/offline-checks.yml` (regression suite + tool-description dead-reference check). Each test group carries a negative sentinel; the "execution JSON check" group pins the API shape itself so making the delegate optional again immediately breaks the build.

### Verification

- **Live**: TIA Portal V21, real project copy (101 blocks), read-only throughout. 8/8—including 4 negative sentinels (normal block listing unaffected, valid regex filters 15/101, exact qualified name resolves, real compile returns `errorCount`).
- **Offline**: 22/22, with fault injection (reverting delegate to optional turned 2 tests red -> byte-exact restore -> green).
- **Not reproduced live (covered by code + negative sentinels only)**: unreadable compile result branch (cannot force TIA into that state), device tree traversal exception branch (healthy project won't throw), and authorization rejection branch (reproducing requires intentionally triggering denial). All three happy paths were verified live; error branches are code-verified only.

## [2.5.3] - 2026-08-31 - HMI Screen Compilation (#24): AI Can Read HMI Compile Errors Directly

### Added

- **`CompileAndDiagnoseHmi`** ([#24](https://github.com/bulaofen0036-coder/TIA_Portal_Openness_MCP/issues/24)) — the HMI counterpart to `CompileAndDiagnosePlc`. Compiles after generating screens/tags and returns **structured errors and warnings** (`State` / `Description` / `Path`), allowing models to self-correct without asking an engineer to compile manually in TIA Portal and paste errors back.
  - **WinCC Unified**: `HmiSoftware` itself is not compilable; compilation runs on its **owning device**—matching what happens in the TIA Portal UI. Hardware config diagnostics therefore appear alongside screen diagnostics by design.
  - **Classic panels (Comfort)**: compiles the HMI software itself.

  Tool count 208 -> 209; lite profile (default) 48 -> 49 (part of the golden path).

### Note: How the Compilation Target Was Verified

The first implementation judged the compile target by checking `IEngineeringServiceProvider`. That worked for PLCs and Classic panels but **broke on WinCC Unified**—almost every Openness object implements it, so the code stopped at the immediate parent `DeviceItem`, which does not hold `ICompilable`; `GetService<T>()` returns `null` rather than throwing, failing later with:

    HmiSoftware via DeviceItemImpl.GetService<ICompilable>() returned null

The criterion is now **"does it actually provide `ICompilable`"**, walking up the owner chain (Unified PC stations nest `Device -> DeviceItem -> DeviceItem`, so depth must not be hardcoded). If none is found, the error lists every level walked and its result.

**Pre-release live verification** (TIA Portal V21, MTP700 Unified Basic `6AV2 123-3GB32-0AW0`):

| Case | Result |
|---|---|
| Unified panel (no start screen configured; guaranteed compile failure) | `State=Error`, `errorCount=3`, 3 structured errors returned (missing start screen / two runtime password policy errors) |
| S7-1513 PLC in same project (regression) | `CompileAndDiagnosePlc` -> `State=Success`, 0 errors, 0 warnings |

Previously verified only on a Classic panel with `Success 0/0`, covering only the `HmiTarget` branch. This release verified both branches separately before shipping.

### Fixed

- **Compile diagnostics are no longer silently swallowed.** The shared collector for `CompileAndDiagnosePlc` / `CompileAndDiagnoseHmi` previously wrapped the entire walk in a single `catch { }`. Because compile diagnostics are Openness proxy trees that can invalidate mid-walk (project switch, UI contention), one enumeration exception discarded **every diagnostic already collected** while TIA still reported the real `errorCount`—showing `errorCount: 5` with `errors: []` and no clue whether collection failed. It now catches per entry, returns whatever was read, appends issues to `info` (prefixed `[incomplete diagnostics]`), and adds `meta.diagnosticsComplete`.

## [2.5.2] - 2026-08-25 - Empty Tag Tables (#22) + Watchdog No Longer Spawns TIA Portal

### Fixed

- **`GetPlcTagTables` always returned an empty list** ([#22](https://github.com/bulaofen0036-coder/TIA_Portal_Openness_MCP/issues/22)). The object received was already a `PlcTagTableComposition`, yet the code looked for a `.TagTables` property on it—failing to find one and skipping the "enumerate directly" fallback because the property-hint list was non-empty, which the helper swallowed as an empty list. **Every S7-1200/1500 project returned `{"items":[], "success":true}`**, looking as though the PLC had no tag tables, unrelated to DLL patch level or slot names like `-7A1`. Verified on a real 7-PLC S7-1500 project: every PLC previously returned `[]` and now returns 1–6 tag tables, each exportable as valid XML; requesting a nonexistent table name fails explicitly and lists available tables (negative sentinel). Recursive walking of grouped tag tables mirrors the existing force-table walker, though this test project had no grouped tag tables (**not verified live**).
- **Tag tables inside user groups can now be listed and exported.** Previously only root-level tables were scanned. Grouped tables are returned as `<group>/<table>`; `ExportPlcTagTable` accepts both slash and backslash (for pasting paths printed by `GetCrossReferences`).
- **Enumeration failures no longer masquerade as "no tag tables"**: missing tag-table container fails explicitly. `ExportPlcTagTable` also distinguishes "table not found" (listing available tables) from "found, but export refused".

### vci-watch

- **Watchdog no longer spawns TIA Portal itself.** Detecting "TIA is open" previously counted `Siemens.Automation.Portal.exe` processes, yet **one open GUI session runs 3 processes** (GUI + HMICompiler + SearchReplaceBackgroundProcess), while a machine with zero open projects and one leftover headless Openness process also counted as 1. The latter caused an overnight loop: watchdog sees TIA "open" -> starts engine -> no project to attach -> spawns new headless instance -> killed at 600 s timeout -> leftover keeps the next cycle true (every 72 minutes). Now processes with `-bootstrapper=` are excluded; after starting the engine and before `Connect`, `ListPortalProcessProjects` (probe-only, never spawns) confirms a real project exists, otherwise exits immediately.
- **Leftover headless instances are cleaned up.** The scheduled task's 15-minute cap is shorter than a worst-case cycle, so killing the script skipped `finally` and leaked headless instances (observed one 88 MB instance idling all day). PIDs are now written to `watch.state.json` before killing and reaped on the next run after verifying the **full command line** contains `Openness.Loader.BootStrapper` (never present in engineer GUI sessions).
- The 2.5.1 backoff fix was previously pushed only to the `v21` branch without merging to `master` or tagging, so it never appeared in a public release; it is now included below.

### Version Consistency

- `scripts/Validate-Bundle.ps1` now enforces version consistency across the first `CHANGELOG.md` entry, `AssemblyVersion` in `TiaMcpServer.csproj`, and `bundleVersion` / `packageName` in `manifest/package-manifest.json`; mismatches fail immediately. Previously these drifted out of sync (csproj 2.5.0 / manifest 2.5.1 / vci-watch README 2.5.1).

## [2.5.1] - 2026-08-23 - vci-watch Backoff Fix (Engine Binary Unchanged, Still 2.5.0)

Fixed a polling watchdog defect: **treating a stable bad state as a transient failure and retrying endlessly**.

Symptom: TIA Portal UI flickered continuously as if MCP kept reconnecting. Root cause: 11 modified blocks were uncompiled—every cycle flagged them `Unequal`, every export failed with `The block is inconsistent`, and **they could never become `Equal`**. With backlog, one full cycle took 533 seconds (345 status checks + 11 doomed export retries) on a 2-minute schedule, so cycles ran back-to-back continuously.

(Diagnosis ruled out two suspects: TIA idling for 60 s does not write to the project directory, and completing a cycle does not alter the change signal.)

Fixes:
- **Pending-compile backoff** `pendingCompileCooldownMinutes` (default 30 min): when all failures in a cycle are "uncompiled", skip retries during cooldown. Cleared when the **project directory is touched** (compiling writes `XRef\`), not merely by waiting.
- **Minimum full-check interval** `minFullCheckMinutes` (default 10 min): prevents long cycles from running back-to-back as a permanent connection.
- Raised recommended scheduled task interval from 2 min to **5 min**; idle checks exit in 0.37 s without launching the engine.

Tested all 7 decision-table cases in both directions (including negative sentinel): exits immediately when idle and resumes on cooldown expiry, project directory change, or fallback interval expiry.

## [2.5.0] - 2026-08-20 - TIA Portal Projects in Git: Full Version Control Interface (VCI) Workflow

**Headline feature**: TIA V21 Version Control Interface (VCI). TIA projects are binary so Git cannot diff them; VCI maps a project to a plain folder with one text file per object, making "which block and which line changed" diffable, reviewable, and rollback-ready—**without clicking anything in the TIA Portal UI**.

### Usage (3 Steps)

```
1) CreateVersionControlWorkspace(workspaceName="git", folderPath="D:\repos\my-plc")
2) ConnectProjectToWorkspace(dryRun=false)      <- maps entire project (hundreds of blocks) in one command
3) SyncVersionControlWorkspace(direction="ProjectToWorkspace", dryRun=false)
   Then: git add -A && git commit
```

Whenever you want to see what changed: `GetVersionControlStatus(changedOnly=true)` — block-level accuracy ready for changelogs. Full guide in **`docs/version-control-git.md`**.

### Added

- **All 5 VCI tools included (tool count 203 -> 208)**: `CreateVersionControlWorkspace` / `ConnectProjectToWorkspace` / `GetVersionControlWorkspaces` / `GetVersionControlStatus` / `SyncVersionControlWorkspace`. `ConnectProjectToWorkspace` is brand new: recursively walks the project tree, queries `GetSupportedFileFormats`, and maps supported objects **coarse-grained first** (avoids splitting when a parent can be mapped whole). Unsupported objects are **reported individually** instead of silently skipped. Defaults to `dryRun=true`.
- **`tools/vci-watch/`**: ~300-line watchdog that automatically exports, updates CHANGELOG, and runs `git commit` whenever programs change and compile. Uses free-tier tools only; read-only attach, never opens/writes projects or compiles on your behalf; completely silent with no empty commits when unchanged.

### Tiering Adjusted: Split by Direction, Not by Tool

The free tier now covers the **complete loop**: `CreateVersionControlWorkspace`, `ConnectProjectToWorkspace`, `GetVersionControlWorkspaces`, `GetVersionControlStatus`, and `SyncVersionControlWorkspace(direction='ProjectToWorkspace')` (export). These **only read the project and write text**. Only `direction='WorkspaceToProject'` (importing from Git back into the project, **overwriting project blocks**) remains Pro-only.

Previously Create/Connect/Sync were all Pro-only, leaving free users able to list changes without being able to create a workspace or export text.

### Fixed

- **`GetVersionControlStatus` returned the type name instead of status**: `MappedObject.GetStatus()` returns `IndividualObjectCompareResult`, and calling `ToString()` printed the class name. Now reads `.CompareState` (`Equal` / `Unequal` / `WorkspaceFileMissing` / `Unknown`).
- **Sync errored on already-equal objects**: Openness refuses `Synchronize` on mappings with status `Equal` (`Synchronize cannot be called on a workspace mapping that has a compare status of equal`), causing 345 failures on a 345-object project. `Equal` entries are now skipped and counted in the summary.
- **Proxy object lifetime hardening**: An Openness call **throwing an exception disposes related proxy objects**—asking whether a project supports mapping invalidated the `Workspace` handle, causing `Access to a disposed object` on subsequent calls. Scanning now reacquires handles after each failure, and traversal is typed because the generic reflection bridge's `GetComposition` returns short-lived proxies.

### Known Boundaries (Reported Honestly, Never Faked)

- **Hardware configuration cannot enter VCI** (devices/modules/subnets report "unsupported"); keep `.ap21` backups or CAx exports.
- **Know-how protected blocks cannot export**: `The block is know-how protected. Export is not possible.`
- **Modified blocks must be compiled before export**: `The block is inconsistent. Compile the block prior to export.` Change detection still works even before saving; only export waits for compile.
- **`Unequal` does not guarantee content changed**: `git checkout`/`pull` rewriting unchanged files with new timestamps also shows `Unequal`; automation scripts should check `git status` for real diffs before committing.

### Verification

Real crane project (5 PLCs, 159 MB): **345 objects auto-mapped** (~165 s), producing 345 `.xml` files / 22 MB. Editing and compiling a block in TIA triggered automatic watchdog export and commit showing only that diff; restoring from Git compiled with 0 errors and 0 warnings. MCP regression **287/287**; V20/V21 dual builds 0 errors, 0 warnings.

## [2.4.1] - 2026-08-20 - Security Fix: Stop Silently Closing the User's Open Project

**All users on v2.4.0 and earlier are strongly recommended to upgrade.** This bug could cause real data loss.

**Symptom**: Asking AI to "create a new project" or "open another project" closed the project currently open and being edited in TIA Portal UI, **losing unsaved edits**.

**Root cause** (two reasonable designs interacting badly):
1. When scanning running TIA processes, `Connect` prefers attaching to one that **already has a project open** (correct for `AttachToOpenProject`);
2. The first step of `CreateProject` / `OpenProject` closed the current project.

Combined, "create project" actually executed "close the engineer's open project".

**Fix**: The engine now tracks whether the open project was opened by this session. If it was **opened by the user**, `CreateProject` / `OpenProject` **refuse immediately** and suggest two options: use `AttachToOpenProject`, or pass `closeForeignProject=true` **after getting user consent**.

The guard sits at the top of the tool layer because closing previously happened before delegating to the engine.

**Verification**: Three-phase repro test. Engine A created a project, left it open in TIA, and exited. Engine B connected fresh and inherited a project it did not open. Both `CreateProject` and `OpenProject` were refused; a **control check** confirmed the project stayed open after both refusals; `closeForeignProject=true` worked as intended.

## [2.4.0] - 2026-08-20 - Lite Profile Becomes Default + On-Demand FindTools/CallTool

Measured: the full 203-tool `tools/list` payload is **152 KB / ~38,800 tokens**, re-sent on every turn by the host; VS Code / GitHub Copilot agent mode refuses to load more than **128** tools, and Windsurf caps at **100**—so the old default could not even start in those hosts.

- **Lite profile is now the default**: `tools/list` lists 48 core tools (33 KB / ~8,500 tokens, **saving ~30k tokens per turn**). Previously lite was selected only via an env var written by `config`, while the server defaulted to full.
- **Added `FindTools` + `CallTool`**: The lite profile is not a dead end. Models search in plain language (`FindTools("watch table")`) to get exact names, parameter signatures, and full descriptions, then invoke via `CallTool(name, argumentsJson)`—**zero capability lost** without bloating context. The two bridge tools cost ~700 tokens combined.
- **Zero coaching needed**: Handshake instructions and `Bootstrap` operating rules inform any host/model that the visible tool list is partial and to call `FindTools` when something is missing.
- **Profile switch**: Added `--profile lite|full` CLI flag, taking precedence over `TIA_MCP_PROFILE`. Defaults to `lite`; misspelled values fall back to `lite` instead of blowing up the host. `tia config` no longer hardcodes a profile by default (deferring to the server default); `--full` writes `TIA_MCP_PROFILE=full`.
- Actionable errors: misspelled tool names suggest candidates (including prefix matching for mid-word typos), missing parameters print the full signature, and invalid `argumentsJson` explains the expected shape.

Sentinels & regression:
- Fixed a **vacuous pass** in `scripts/Check-LiteProfile.py`—it previously omitted the env var to fetch the full profile, so switching the default to lite made both probes return the same 48 tools. Both profiles now pass explicit `--profile` flags and assert `full > lite` and `default == lite` (verified with a counter-example).
- `scripts/Validate-Bundle.ps1` adds an engine bridge gate (binary marker scan without starting the engine), scanning for `FindTools` because `CallTool` also appears inside MCP SDK internals.
- Added `scripts/Generate-ToolsList.py`: regenerates `manifest/tools-list.json` from a real `tools/list` call with explicit `--profile full`.
- Smoke-tested every tool individually: zero crashes, zero server disconnects.

## [2.3.2] - 2026-08-19 - Installable, Connectable, Accurate Diagnostics

Focused on the path from fresh install to first successful run; no new tool capabilities.

- **Expanded `doctor` from 3 to 6 checks with localized Chinese output in Chinese environments**. Three new checks catch the most common fresh-machine failures: whether Openness interface DLLs **actually resolve** (having TIA installed != having Openness installed; old checks read only the registry), Windows Mark-of-the-Web (MOTW on files extracted from downloaded zips), and .NET Framework 4.8. Both CLI `tia doctor` and MCP `Doctor` share `Runtime/EnvironmentDoctor`.
- **`doctor` distinguishes "registered" from "working"**: when configs are copied from another machine or a bundle moves, entries exist while the exe is gone; it now reports the stale path and fix command.
- **AI hosts 4 -> 8**: Added Codex (TOML), Gemini CLI, Windsurf, and Cline. Codex merges TOML sections and writes `startup_timeout_sec = 120` (TIA startup far exceeds Codex's 10 s default); JSON writes use atomic temp-file-then-replace.
- **Added 4 golden-path tools to lite profile**: `ImportBlocksFromDocuments` / `ExportBlocksAsDocuments` / `GetPlcTagTables` / `GetCrossReferences` (42 -> 46, well below VS Code's 128 cap). Added `scripts/Check-LiteProfile.py` to assert the golden path fits in lite.
- **`Validate-Bundle` adds launcher sentinel**: parses every `.cmd`/`.bat` to verify the exe it launches actually exists.
- **Added 3 rules to the `lad` guide**, verified against 1,052 real `.s7dcl` files: every `NETWORK` must be preceded by a standalone `{ S7_Language := "LAD" }` pragma (10,147/10,147 without exception); `P_Trig(mem)` takes 1 argument vs `P_Contact(signal, mem)` taking 2; generic instruction template names vary per instruction and errors list `Allowed Template Names`.
- **Branch convention completed**: added official `v21` / `v20` version branches matching `v16`–`v19`. Shared changes go to `master`; only version-specific adaptations go to version branches.

### Merged in the Same Batch: `DownloadToPlc` Multi-NIC Wrong PG/PC Interface Selection (issue #14)

On multi-NIC machines, `DownloadToPlc` failed with "failed to connect to module PLC_1"—WLAN/VPN virtual adapters appeared ahead of PLCSIM, and `ApplyConfiguration` returned success even for physical NICs (it does not check reachability), routing downloads out an interface that cannot see the CPU.

- **IP-ranked route selection (auto-fix)**: `Modes -> PcInterfaces -> TargetInterfaces` now enumerates and scores all routes instead of taking the first that applies—preferring routes where the **PG/PC adapter IP shares the same IPv4 /24 as the target CPU IP**, automatically selecting PLCSIM on multi-NIC test machines.
  - Note: Openness's `ConfigurationAddress` provides an IP without a subnet mask, so **/24 is an assumption** used solely for **ranking**, never for blocking downloads. Ties keep the original enumeration order (first-wins).
- **Explicit override (manual fallback)**: Added two optional parameters to `DownloadToPlc`: `pgPcInterface` (case-insensitive adapter substring, e.g., `PLCSIM` / `Realtek`) and `targetIpAddress` (target CPU IP, e.g., `192.168.0.1`). Unmatched overrides fail explicitly and **list all available routes** instead of falling back to the wrong adapter.
- **Diagnostics**: `CheckDownloadReadiness` lists every `"PG/PC adapter -> CPU interface"` route and both IPs read-only in `meta.downloadRoutes` (`preferred=true` for same subnet). On success, `DownloadToPlc` returns `meta.pgPcRoute`; on failure, the error includes the attempted route, all candidates, and override usage.
- **Verification**: Added `scripts\Test-DownloadRouteSelection.ps1`—offline, no TIA required, driving the real route-selection code over synthetic multi-NIC graphs (auto PLCSIM / explicit IP / explicit adapter / two mismatch errors / tie fallback, plus a **must-fail sentinel**). 7/7 passing. V21 build 0 errors.

## [2.3.1] - 2026-07-25 - Lower Friction: Out-of-the-Box `git clone`, Lite Default for Setup, Complete Golden Path

Converged around low-friction adoption (no new tool capabilities):

- **Out-of-the-box for `git clone` users**: All launchers (`setup-mcp*.bat` / `tia*.cmd` / `scripts\generate-project.bat` / `prewarm.bat`) now fall back across both layouts—trying release-zip layout `tools\...\bin[-v20]\Release\net48` first, then git layout `runtime\v21`. Previously double-clicking any script after cloning failed with "engine exe not found". Updated `cursor-mcp.example.json` to match real paths and document both layouts.
- **`tia config` defaults to lite profile (behavior change)**: One-click setup now writes `TIA_MCP_PROFILE=lite` (~42 core tools) so weaker models are not overwhelmed and VS Code's 128-tool cap is respected. Pass `config --full` for the full surface (`--lite` still accepted for compatibility). Server default remained full at this release (changed to lite in 2.4.0).
- **Fixed missing golden-path tools in lite profile**: Filtering by `[L0]/[L1]` description prefixes excluded 7 L2 tools promoted by `ServerInstructions` (`ImportFromDocuments` / `GenerateBlocksFromExternalSource` / `GetBlocks` / `GetBlocksWithHierarchy` / `GetBlockInfo` / `ExportAsDocuments` / `GoOffline`). Switched to an **explicit tool-name allowlist** (42 tools) that cannot drift when descriptions change.
- **Doc consistency**: Removed hardcoded version from README title; added an exe-path comparison table for both distribution layouts; added role-based navigation in `docs/README.md`; promoted `doctor` to step 1 after install; aligned exe paths in `overview-and-usage.md` and `CLI_quickstart`.

## [2.3.0] - 2026-07-04 - New Tool `DescribeBlockLogic`: Readable Ladder Logic (With Always-Off / Disabled-Rung Annotation)

Addresses slow/error-prone LAD analysis by letting models and humans read LAD like SCL:

- **New tool `DescribeBlockLogic(softwarePath, blockPath)`** `[L1, included in lite]`: Exports a block and reconstructs each LAD network into **readable power-flow expressions**—series contacts with `·`, parallel with `+`, NC contacts as `/operand`; coils `( )/(S)/(R)`, MOVE/compare/timer boxes with pin operands; SCL/STL networks inlined as code. **Key feature**: automatically annotates literal-constant contacts—`⟨always-off · rung disabled⟩` (NO contact wired to `FALSE`, silently disabling the rung) and `⟨always-on⟩` (bypass). Faster and more accurate than manually tracing FlgNet XML.
  - Verified distinction between always-off contacts and active networks in mixed-language blocks.
  - Updated `ServerInstructions` and `GetAuthoringGuide('lad')`: **use `DescribeBlockLogic` to read LAD instead of parsing XML by hand**.
- Pure read-only, Siemens-free renderer (`LadTextRenderer`). Tool count 200 -> 201. V20/V21 dual builds 0 errors; verified offline on real blocks and end-to-end.

## [2.2.9] - 2026-07-04 - Hardened Document Import: Nested Groups No Longer Fail or Lose Block Numbers

Fixed SIMATIC SD document import/export bugs found during live troubleshooting and verified on the original project and test PLC:

- **`ImportFromDocuments` failed on nested groups / moved blocks to root / renumbered blocks**:
  - Previously: when importing into a non-root `groupPath` (e.g., `DemoGroup/FB_Control`), Openness exceptions were **swallowed into `false`**, leaving only a generic `Failed importing X`; when group resolution returned null, it **silently imported into the root group**, moving the block and letting `AutoNumber` rename FB21 to FB4.
  - Now: (1) non-empty unresolved group path fails explicitly (`Group path 'X' not found`, pointing to `GetSoftwareTree`)—**never falls back to root**; (2) import exceptions propagate their real typed cause (`.s7dcl` syntax/type errors, `.s7res` vs `S7_MLC` mismatches, etc.); (3) records original block number before import and **restores it** if `Override` renumbers a symbolic block, keeping project trees and instance DBs stable. Verified live: nested-group override kept both group and FB number.
- **`ExportBlocksAsDocuments` silently returned 0 -> now reports per-block failure reasons**: Previously collected failures internally without returning them, making `totalBlocks>0, exportedBlocks=0` look successful. Now returns `meta.skippedBlocks` / `meta.failures[]` and mentions them in the message. Surfaced the real cause: **blocks containing STL networks cannot export as SIMATIC SD**, suggesting `ExportBlock` (XML) instead.
- **Verification**: V20/V21 dual builds 0 errors; live 4/4 as second Openness client (missing group error / nested-group override keeping block number / visible export failure reasons / 11/11 test PLC blocks exported with 0 false warnings).

## [2.2.8] - 2026-07-03 - Lite Profile Restored, Doctor Check, Dry-Run Default, VS Code Schema Fix

Focused on external deployments, weaker models, and lower error rates (restoring and improving lite profile and `Doctor` lost during repo migration):

- **Lite tool profile (weaker models / capped hosts)**: `TIA_MCP_PROFILE=lite` exposes 42 `[L0]/[L1]` core tools (full=200), keeping VS Code under its 128-tool cap. Enabled via `tia config --lite` and the GUI wizard. Verified via stdio (`full=200 / lite=42`) with all core tools present.
- **`Doctor` tool restored + new CLI `tia doctor`**: Checks TIA installation, Openness user group, and connection/project state with exact fixes (`fix=true` adds Openness group). **CLI `tia doctor [--fix]` works even when the MCP host cannot start the server**, also checking exe vs installed TIA version match and registration across 4 hosts.
- **No more silent startup failures**: Missing TIA install (`FileNotFound`) and missing Openness group membership print English/Chinese remediation pointing to `tia doctor`; the latter now exits with code `2` instead of `0`.
- **Write-action dry-run default**: `ScaffoldProject` `dryRun` default changed from `false` to **`true`**—calls validate offline without touching TIA until `dryRun=false` is passed explicitly. (Behavior change: callers relying on the old default must pass `dryRun=false`.)
- **VS Code tool validation fix shipped in release binaries** (source `38043e9` already on `master`): added `items` to `InvokeObject`/`InvokeService` array schemas so VS Code accepts them.
- **Hardened setup scripts**: `setup-mcp.bat`/`setup-mcp-v20.bat` verify the engine exe exists before running and note `--lite`/`doctor`/`--print` after completion.
- Verification: V20/V21 dual builds 0 errors; stdio handshake (full/lite counts, Doctor diagnostics, instructions); `tia doctor` and `tia config --print --lite`.

## [2.2.7] - 2026-07-02 - Zero-Friction Setup: Version Auto-Routing, 4-Host Config, Model Guidance

Addressed two user pain points: (1) manually entering MCP/TIA paths and versions (issue #9), and (2) lower code quality and higher latency from non-Claude models.

- **Version auto-routing (root fix for issue #8)**: When the detected TIA version differs from the exe's compiled target (V20 <-> V21), the exe locates its sibling (`bin` <-> `bin-v20`, `runtime/v20` <-> `v21`) and re-execs with identical arguments and inherited stdio—transparent to hosts and CLI. Protected against loops via env guard; clear error if sibling exe is missing.
- **Fixed assembly-resolution hijacking on dual-version machines**: Version-agnostic `TiaPortalLocation` env var (often pointing to V21) previously outranked version-specific registry keys, breaking V20 exes on dual-install machines. Priority is now: env var (only if version matches) -> version-specific registry -> env var fallback.
- **`tia config` expanded to 4 hosts (fix for issue #9)**: Claude Desktop, **Claude Code** (`~/.claude.json`), Cursor, and **VS Code** (`%APPDATA%\Code\User\mcp.json`, using `servers` + `type:stdio`). Auto-discovers paths, registry version, and **matching exe**; writes only to detected hosts by default (`--host claude|claude-code|cursor|vscode` for a single host; `--print` outputs both schema snippets). JSON avoids escaping non-ASCII paths as `\uXXXX`, backs up originals to `.bak`, and preserves existing servers.
- **Model guidance**:
  - **MCP `initialize` sends `instructions`**: golden path (`ScaffoldProject` + `dryRun`, `.s7dcl`/SCL imports, never hand-write FlgNet XML), BOM rules, compile/save discipline, and error-recovery discipline—automatically injected into all MCP clients.
  - **New tool `GetAuthoringGuide(topic)`** `[L0]`: verified cheat sheets for `workflow` / `scl` / `lad` / `db` / `hmi` / `errors`.
  - **Added 2 `Bootstrap` operating rules**: call `GetAuthoringGuide` before writing code, and follow BOM encoding rules.
- Updated README to make MCP registration a single `config` command.
- Verification: V20/V21 dual builds 0 errors; V20 exe auto-routed live to V21; `config --print` schemas verified; MCP handshake confirmed instructions + 199 tools including `GetAuthoringGuide`.

## [2.2.6] - 2026-07-02 - Split 3 God-Files Into Domain Partials + CLI `describe` Enhancement

Maintainability refactor and CLI usability; tool surface and behavior unchanged:

- **God-file split**: Split `McpServer.cs` (~7,000 lines), `Program.cs` (~7,784 lines), and `Portal.cs` (~13,221 lines) into 18 domain partial files (`Blocks`/`Devices`/`Documents`/`Groups`/`PlcSoftware`/`ProjectSession`/`Types`, `CliProbes`/`HmiTemplates`/`PlcHmiSyncXml`/`ReportBuilders`, `Alarms`/`Download`/`Helpers`/`OpcUa`/`Software`, etc.).
- **CLI `tia describe` enhanced**: outputs the real project tree and block list (type/name/language) instead of only a status string.
- **Claude Code plugin manifest**: added `.claude-plugin/` + `.mcp.json` + bundled `runtime/v21` for one-line `/plugin marketplace add` installation.
- Version aligned across V20/V21 exes, manifest, and README: 2.2.6.

## [2.2.5] - 2026-06-16 - Configured IP Export, Block Path Fix, `softwarePath` Tolerance, Honest Docs

Continued lowering friction and improving accuracy (verified live or offline):

- **New read-only tool `ExportDeviceAml`**: exports device hardware configuration as AutomationML (CAx) `.aml` containing **configured IP / subnet / gateway / PROFINET device name**, filling the gap where `GetDeviceItemNetworkInfo` cannot read configured IPs. Verified on S7-1200.
- **Fixed block path resolution**: `GetBlockInfo` and related tools automatically skip a leading `Program blocks` root container segment (including localized equivalents), so both bare `FR12E02v2` and `Program blocks/FR12E02v2` resolve. Verified live.
- **Tolerant `softwarePath` resolution**: falls back on exact-match failure—tolerates extra spaces/casing, resolves any token to the sole PLC in single-PLC projects, and accepts unique substrings (e.g., `"PLC"` -> `"PLC_1"`, `"Safety"` -> `"DemoPLC"`). Unresolved paths in list tools (`GetPlcTagTables`/`GetPlcExternalSources`/`GetPlcWatchTables`) append `Available PLC paths: ...`. 16 offline unit tests pass for `Guard.MatchPlcName`.
- **V21 download cast bug fixed and verified live**: `DownloadToPlc` previously failed on V21 with `"cannot convert ConnectionConfiguration to IConfiguration"`. Fixed by navigating to `ConfigurationTargetInterface` (`IConfiguration`) and applying the route, fixing `StopModules` enum value to `StopAll` (previous invalid `"StopModule"` aborted every download), and unwrapping reflection exceptions. **Verified live (S7-1200): `state=Success`, 0 errors.**
- **Honest docs**: caught and aligned earlier uncommitted docs that claimed fixes ahead of code.
- Tool count 189 -> 190 (`ExportDeviceAml` added).
- **Aligned roadmap direction (post-benchmark)**: marked Safety F-blocks / PLCSIM / native Git-VCI in `docs/server-maturity-roadmap.md` and `SKILL` §18 as **intentionally skipped (low ROI + high risk)** at that time; kept OPC UA read-only; standardized tool count wording to ~190 (full) / ~38 (lite). Docs only.

## [2.2.4] - 2026-06-15 - One-Click Setup: Register MCP Into AI Hosts Without Editing JSON

Lowers setup friction with built-in registration—**no third-party tools, no manual JSON edits**:

- **New CLI subcommand `tia config`**: registers `tia-portal` into **Claude Desktop / Cursor** config files automatically with the **correct absolute exe path** (no `REPLACE_ME`) and **auto-detected TIA version**; merges with existing servers and backs up originals to `*.bak`.
  - `tia config`: writes all known hosts; `--host claude|cursor` selects one; `--print` prints a snippet for manual paste (e.g., Claude Code).
- **Double-click scripts**: added `setup-mcp.bat` (V21) / `setup-mcp-v20.bat` (V20) at bundle root.
- Replaces manual editing of `REPLACE_ME` in `cursor-mcp.example.json`.
- Additive only; tool count unchanged (189).

## [2.2.3] - 2026-06-15 - Robustness for Weaker Models: Self-Healing Connect, Recovery Hints, Operating Rules

> Note: v2.2.2 was already used by the existing S7DCL skill docs release, so this code release is numbered 2.2.3.

Reduces errors and stalls when weaker AI models drive the server; **tool count unchanged (189)**:

- **Self-healing connect/bind**: `Portal.IsProjectNull()` (central check across 99 call sites) now attempts self-healing before returning "no project"—attaching to a running TIA process and its open project, or rebinding if already connected. Never spawns TIA when none is running.
- **Recoverable error hints**: added `McpHints.Recovery()` exception translator recognizing 7 common failure categories (not connected / no project / project already open / bad name or path -> check `GetProjectTree`/`GetSoftwareTree` / TIA version mismatch / Openness user group / know-how protection), wired into 185 `catch` blocks (McpServer 175 + Patch 2 + Runtime 8).
- **First-call operating rules**: `Bootstrap` now returns `OperatingRules` (5 rules: call order / compile+save after writes / exact names / follow error hints / use `ScaffoldProject` for big tasks), even in hosts that skip `SKILL.md`.
- **Clearer precondition errors**: replaced 12 misleading `"No project is open in TIA Portal"` messages with actionable instructions (`AttachToOpenProject` / `OpenProject` / `CreateProject`).

## [2.2.1] - 2026-06-09 - Live Verification of v2.2.0 Online Tools + Online-Mode Trace Message Fix

Verified all 3 v2.2.0 online monitoring tools end-to-end on real hardware (CPU 1211C):

- **`GetPlcRunStateS7`** — returned `RUN`; cleanly degraded when SZL diagnostic buffer was unavailable on this 1211C (still reported RUN/STOP).
- **`SamplePlcLiveValuesS7`** — sampled heartbeat/flags, confirming time series and min/max/avg (heartbeat incremented over time).
- **`TraceTagCauseLive`** — traced a test signal offline, matched the writing network and two gating conditions, and correctly identified gating operands as DB members (no absolute address -> suggested OPC UA).

**Fixed (`TraceTagCause` / `TraceTagCauseLive`)**: When TIA is **online** with a PLC, Openness cannot export blocks (`Export ... not supported in online mode`). Previously, when every block failed to export, it reported `No block writes 'X'`. Now adds `analyzedBlockCount` and returns `INCONCLUSIVE` when zero blocks exported, instructing the user to go offline in TIA and retry (S7 live reads remain independent). Updated both tool descriptions. Tool count unchanged (189).

## [2.2.0] - 2026-06-09 - Online Monitoring Extensions (Trend Sampling, Live Cause Tracing, RUN/STOP State)

Extends the v2.1.0 runtime read-only channel with 3 new tools (all `[L2]`, read-only); tool count 186 -> 189:

- **`SamplePlcLiveValuesS7`** — S7 trend sampling: samples a set of absolute addresses over a single connection at `intervalMs` for `durationMs` (capped at 120 s / 5,000 points), returning time series + min/max/avg (ideal for **PID step-response curves**). Blocks for `~durationMs`.
- **`TraceTagCauseLive`** — live root-cause tracing: runs offline `TraceTagCause` to find the writing network and gating conditions, **resolves gating operands to absolute addresses via the PLC tag table**, and reads them live via S7 to show which interlock is driving the tag right now. DB members / optimized / symbolic tags without absolute addresses are marked `unresolved` (use OPC UA symbolic read).
- **`GetPlcRunStateS7`** — reads CPU operating mode `RUN`/`STOP`/`UNKNOWN` (**impossible via Openness**), plus CPU clock and best-effort raw diagnostic buffer entries (hex event ID + raw bytes; full text requires TIA text libraries; degrades cleanly when SZL is unavailable on some S7-1200 CPUs).
- All 3 are strictly read-only (no write / force / mode change) and include a `safety` attestation object.
- Fixed `tool-capability-matrix.md` generator to scan all `McpServer*.cs` partials (including `McpServer.Runtime.cs`); matrix = 189.
- 13 deterministic unit tests covering address resolution (`TiaTagToSpec`) and diagnostic buffer parsing (`ParseSzlDiagRecords`); V20/V21 dual builds 0 errors; live `tools/list` = 189.

## [2.1.0] - 2026-06-09 - Live Read-Only Values (S7 / OPC UA / Watch Table / Offline Cause Trace)

TIA Openness is an engineering API and **cannot read live values from a running CPU**. This release adds a separate **runtime read-only channel** connecting directly to the CPU. Added 5 tools (all `[L2]`, **strictly read-only**: no writes, no forcing, no CPU mode changes); tool count 181 -> 186.

### Added — Runtime Read-Only Live Values

- `ReadPlcLiveValuesS7` / `ProbeS7CpuIdentity` — S7 protocol (ISO-on-TCP, port 102), absolute addresses like `DB10.DBD4:DINT`/`M0.0`/`IW76`, tens to hundreds of ms per read. `expectModuleContains` identity guard (aborts only on positive mismatch). S7-1200/1500 requires PUT/GET enabled and non-optimized DBs (M/I/Q unaffected).
- `ReadPlcLiveValuesOpcUa` — OPC UA (port 4840, anonymous unencrypted), **caches and reuses sessions per endpoint** (~1.7 s first call, ~150–220 ms thereafter, returning `reusedSession`), rebuilds once if stale, and bounds lock wait so unreachable servers do not pile up calls.
- `MonitorWatchTableLiveS7` — reads existing watch table addresses via Openness (read-only) + live S7 values; maps TIA `DEC_signed` display format to signed `INT/DINT/SINT` so signed values are not shown as large positive integers. Symbolic/optimized entries listed as `unresolved` (use OPC UA).
- `TraceTagCause` — **offline static cause tracing**: exports blocks and parses SimaticML (LAD coils S/R/= and ST `:=`) to locate the writing network and gating condition operands, ready to check live with `ReadPlcLiveValuesS7`. Offline, no cross-reference service required.
- Every response includes a `safety` attestation (`readOnly/writesValues/usesForce/changesCpuMode` all safe).
- Verified live (DemoPLC, CPU 1211C): S7 / OPC UA / watch table all matched TIA Portal display byte-for-byte.
- Added user guide `docs/online-live-read-guide.md`.

## [2.0.2] - 2026-06-08

V20 compatibility patch (fixes GitHub issue #2).

### Fixed — V20 Tag Table Import Failed with `engineering version 'V21' not supported`

- `Portal.ImportPlcTagTable` now routes through `PrepareXmlForImport`, rewriting hardcoded `<Engineering version="V21"/>` headers to the connected TIA version and adding a UTF-8 BOM. Blocks and types already did this; tag tables were missed, breaking `PlcBuildAndImport` on V20.

### Added — `WritePlcSclSourceFile` (Offline, Tool #181)

- Writes SCL source text to a local `.scl` external source file (**UTF-8 with BOM** so non-ASCII comments remain intact). Does not connect to TIA or import; returns the path and manual import instructions.
- Reliable fallback for V20 users when FC XML is rejected with `Cannot create SW.Blocks.CompileUnit... token not supported` (V21 SimaticML tokens), letting them generate blocks via TIA Portal "External source files -> Generate blocks from source".

## [2.0.1] - 2026-06-04

Security and privacy patch (`Program.cs` only; no behavior change, no new tools).

### Security — Fixed XML External Entity (XXE)

- Set `XmlResolver = null` before all 6 `XmlDocument.Load(...)` calls importing/parsing XML project artifacts (blocks, screens, tag tables, watch tables), disabling external entity/DTD resolution on .NET Framework 4.8. `XDocument.Load/Parse` paths already default to `DtdProcessing.Prohibit` and were safe.

### Privacy — Removed Personal Developer Paths From Source

- Removed 11 hardcoded author machine paths (`C:\Users\<user>\...`) from `Program.cs`, replacing them with neutral `Directory.GetCurrentDirectory()` / `MyDocuments` fallbacks. These affected only `--run-*` developer self-test defaults.

## [2.0.0] - 2026-06-02

Declarative CLI major release: **the same exe is both an MCP server and a CLI**. Any AI produces a YAML/JSON spec and any engineer runs one command to create or update a TIA Portal project—**no MCP client, no install, lowest friction**. Reuses the existing engine directly.

### Added — `tia` CLI (Thin Layer Over Existing Engine Static Methods)

- **`tia gen <spec.yaml|json>`**: generates a complete project from a spec (= `ScaffoldProject`). Supports `--dry-run` offline validation and `--json` machine-readable output.
- **`tia patch <spec.yaml|json>`**: **incrementally upserts** a spec into an existing project (`projectPath` points to `.apXX`); unmentioned elements remain untouched. `--no-overwrite` protects hand-edited LAD blocks (UDTs/DBs/tag tables always resync from spec).
- **`tia compile / describe / export / import / prewarm / schema / version / help`**: compile diagnostics, project tree, export/import, persistent headless prewarm (native subcommand, dropping Python dependency), spec field reference, and version.
- **Exit-code contract**: `0` = success / `1` = step failures / `2` = error.

### Input — Dual YAML + JSON Parsing

- Added YamlDotNet: `.json` passes straight through (preferred for AI, zero ambiguity); `.yaml/.yml` parses with scalar type inference. Identical specs in YAML and JSON produce equivalent output (verified offline).

### Packaging

- Still dual V20/V21 binaries and still an MCP server (behavior outside `tia` verbs unchanged).
- Offline verification passed: `gen`/`patch` `--dry-run`, YAML/JSON equivalence, exit codes, `schema`/`version`/`help`.

### 2026-06-03 Revision — Live Verification & Zero-Friction Onboarding

- **Live regression passed** (TIA V21, headless): `tia gen` 16/16 steps, compile Success 0 errors; `tia prewarm` subsequent attach ~2 s; `describe`/`compile`/`export`/`import`/`patch` (recompile Success) all `rc=0`.
- **Fixed relative project paths**: `tia describe/compile/export/import` and `tia patch` previously resolved relative paths against the exe directory instead of the working directory (`Path.GetFullPath`).
- **Added `tia` command wrappers**: `tia.cmd` (V21) / `tia-v20.cmd` (V20) at bundle root so adding the root folder to `PATH` enables `tia gen ...` from anywhere.
- **Out-of-the-box spec templates**: `tia` resolves `__BUNDLE__` in specs to the bundle root (walking up to locate `templates/` + `tools/`).
- **`.bat` dual-version fallback**: `generate-project.bat`/`prewarm.bat` automatically fall back to the V20 exe if the V21 exe is missing.

## [1.0.0] - 2026-06-02

First 1.0 major release, focused on speed, usability, and reliability.

### Performance — Startup Reduced From Minutes to Seconds

- **Headless startup by default**: connects to TIA using `WithoutUserInterface` by default, cutting cold start from ~200–340 s to ~10–28 s (full 21/21 regression passed, including WinCC Unified HMI). Pass CLI `--with-ui` when a full GUI is needed.
- **Persistent instance (optional)**: ships `scripts/prewarm_tia.py` to keep a headless TIA alive so subsequent `Connect` calls attach in ~0.8–1 s.

### New Tool — Full Project in One Call

- **`ScaffoldProject`** (L1): builds an entire project from a single JSON spec—connect -> create project -> add PLC (+ optional Unified HMI) hardware -> UDTs/global DBs/PLC tag tables -> import SCL external sources and LAD (S7DCL) -> compile -> HMI connection/screens/tags -> save—returning a step-by-step report. Collapses a ~20-step runbook into one call. Supports `dryRun=true` offline validation without touching TIA.
- **Ready-made spec templates**: `templates/project-blueprints/scaffold_spec_start_stop.json` (start/stop control) and `scaffold_spec_motor.json` (motor control), both compiling with 0 errors. Added `SKILL.md` §0.5 golden path.

### Reliability

- **Automatic HMI software path detection**: `ScaffoldProject` probes runtime naming instead of hardcoding `HMI_RT_1`.
- **More resilient connect**: `ConnectPortal` caps attach at 30 s, skipping hung/orphan TIA instances instead of stalling ~200 s.
- **Import readback verification**: `ImportFromDocuments` and `ImportBlock` read back to confirm the block exists, returning `Meta.verified`.

### Tool Consolidation

- Tool count 184 -> **180**: retired 4 `Export*ToTemp` convenience wrappers (use base export tools with a chosen directory); added disambiguation guidance to confusing Export/Import pairs (XML <-> SCL, single <-> batch <-> whole program).

## [0.0.40] - 2026-06-02

### Example Library Quality — Documented and Enriched SCL/UDT/DB Samples

- **Rewrote 5 `scl-examples/*.scl` files**: block headers, per-variable comments on every `VAR_INPUT/VAR_OUTPUT/VAR`, and logical section comments. `FB_TimerCounterDemo` adds running/remaining/percent-complete outputs and a static accumulator (eliminating uninitialized-output warnings; 0 errors, 0 warnings); `FB_BasicLatch` adds `Healthy`; `FB_StepSequenceDemo` adds progress percentage; `FC_BasicScaleLimit`/`FC_MathCompareDemo` add limit/direction/deviation-percent outputs.
- **`udt_basic_status.json` / `db_basic_status.json`**: added localized comments (`commentZhCn`) to every member.

### Repo Hygiene — Removed Build Outputs From Git

- Stopped tracking exe/DLL/`.config` outputs under `bin/Release` and `bin-v20/Release` (added to `.gitignore`); binaries are distributed via GitHub Release zips instead.

## [0.0.39] - 2026-06-01

### Stability-first public project generation

- `PlcBuildAndImport` response now includes `CapabilityDecision`, `CapabilityWarnings`, and `RecommendedNextActions`. Complex SCL-like expressions are surfaced during dry-run as `external-scl-recommended`, so clients can choose native `.scl/.s7dcl` templates instead of forcing the narrow XML DSL into TIA compile errors.
- `ApplyUnifiedHmiScreenDesignJson` now supports `strict=true` by default. Unsupported property/text writes fail the tool instead of reporting a false successful HMI layout.
- Unified HMI design JSON now has a small stable property guard for generated controls. For example, Rectangle text/foreground/font writes are rejected with guidance to use a separate `HmiText` item; IOField ad-hoc process-value writes are redirected to `BindUnifiedHmiTagDynamization`.
- `EnsureUnifiedHmiTag` now verifies HMI tag binding readback by default. Stable generation requires `SymbolicVerified` or `AbsoluteVerified`; internal-only/unverified tags fail with readback details and guidance. Internal HMI-only validation probes can explicitly set `requireVerifiedBinding=false`.
- Version bumped to `0.0.39` on both V20/V21 builds and the package manifest.

## [0.0.38] - 2026-05-31

### PLC SCL Generation Reliability — Stop Treating Expressions as Single Identifiers

- **Added fail-fast guard to `StructuredTextXmlBuilder`**: validates `{sym}` in `condition` / `assignment.source` / `line` passed through `LocalVariable` as legal SCL identifiers. Expressions containing operators/spaces/parens (`RawMax <> RawMin`, `Setpoint - Actual`, `ABS(x)`, `Disable OR FaultLatch`) or boolean literals `TRUE`/`FALSE` **throw immediately during offline `dryRun`** instead of generating invalid XML that fails later at compile time with `Tag #"..." not defined`. Quoted global symbols are unaffected.
- **Migrated 5 FC/FB templates with expressions/`CASE`/`TON` to external SCL**: `FC_BasicScaleLimit` / `FC_MathCompareDemo` / `FB_BasicLatch` / `FB_TimerCounterDemo` / `FB_StepSequenceDemo` moved from `plcbuild-json` DSL to native `scl-examples/*.scl` sources (`ImportPlcExternalSource` + `GenerateBlocksFromExternalSource`). Updated blueprint `full_plc_hmi_project.json` (`objects`/`templateFiles`/`requiredBundleFiles`/`importOrder`); retained old JSON marked `_deprecated`. New `.scl` files use UTF-8 BOM to avoid GBK mis-decoding of non-ASCII comments.

### Online Safety Red Line — Force-Write Tool No Longer AI-Callable (Breaking)

- **Removed `SetForceTableEntry` MCP tool exposure** (writing forces overrides running PLC logic and should not be AI-callable); underlying `Portal` capability remains for manual TIA debugging. Tool count **184 -> 183** (L2 153 -> 152).
- **Tightened online monitoring safety self-test**: `RunOnlineMonitoringSafetySelfTest` `safety.no-force-tools` and corresponding unit test allow read-only `Get*` (including `GetPlcForceTables`) and flag only force-write/execute tools.

### Docs / Manifest Consistency

- **Fixed `tool-capability-matrix.md` generator**: old output printed unexpanded `$(@{name=...}.name)` on every row. Added `scripts/Generate-ToolCapabilityMatrix.ps1` extracting statically from `[McpServerTool]` (supporting multi-line `Description`), regenerating 183 clean rows.
- `basic-plc-template-library.md` / `templates/plc/README.md` / `SKILL.md` §10 / `basic_plc_instruction_recipes.json`: aligned around "FC/FB use external SCL; DSL accepts single variable names only", fixed 2 stale `plcBuildTemplate` pointers, and added anti-pitfall rules.
- Updated `package-manifest.json` `bundleVersion` from stale `0.0.36` to `0.0.38`.
- Updated HMI `overview` template header `Symbolic` -> `Absolute` to match absolute-address binding policy.

### Tests

- Added SCL guard unit tests (all 4 expression classes assert throw).
- Fixed 6 stale offline unit tests: UDT builder requires `$.name`; tool description tags updated from old conventions (`[Plc/Build]`/`Hardware/Network`/`HmiUnified`) to `[L2][Domain]`.
- Rebuilt V20/V21 exes (0.0.38).

### Live Testing Fixes (Found While Generating Sample Projects)

- `FB_TimerCounterDemo.scl`: `Counter` is a S7-SCL reserved keyword; renamed static variable to `CountAccum`. Multi-instance `TON` on S7-1200 failed compile on `IN`/`PT` parameters after external source import; temporarily removed timer and drove `DelayedDone` from `Enable` with a comment.
- `EnsureUnifiedHmiButtonAction` / `EnsureUnifiedHmiButtonEventHandler` `eventType` parameter description wrongly listed `Pressed`/`Released`/`Click`/`Press`/`Release` (none exist in `HmiButtonEventType`; actual values are `None/Activated/Deactivated/Tapped/KeyDown/KeyUp/Down/Up/ContextTapped`) -> updated examples to `Down`/`Up`/`Tapped`.

### Performance — Cached `softwarePath` Resolution Across HMI/PLC Calls

- `Portal.GetSoftwareContainer` previously walked the entire device tree (`_project.Devices` + groups) and called `GetService<SoftwareContainer>` on every `DeviceItem` (~30 items on `PLC_1`, ~40 COM round-trips per call). Repeated N times during batch HMI tag/screen/button creation (~2 s per call, serialized on single-threaded Openness).
- Added `softwarePath` caching invalidated automatically via `ReferenceEquals(_project)` (open/close/create/attach all replace `_project` with zero COM overhead).

## [0.0.37] - 2026-05-31

### Unified Error Handling (E) — Eliminated `LastXxxError` Side Channels in Favor of `PortalException`

- Migrated 6 error domains (Connect / Hmi / PlcGen / Compile / Import / AddDevice): `Portal.cs` methods throw `PortalException(code, msg)` instead of returning `false`/`null` with mutable `LastXxxError` fields; `McpServer.cs` catches `PortalException` and throws `McpException("...[{Code}]: {msg}")` with structured error codes.
- Deleted 5 side-channel fields: `LastHmiError`/`LastPlcGenError`/`LastCompileError`/`LastImportError`/`LastAddDeviceError`. Retained `LastConnectError` intentionally (supplies diagnostics to `Bootstrap` on success paths and shared failure branches).
- `throw PortalException` 19 -> 90 sites; `catch (PortalException)` 1 -> 28 sites. Changed only `Portal.cs` + `McpServer.cs`, net -94 lines.
- **Preserved and fixed batch semantics**: `*FromDirectory` / `ImportPlcProgramFromDirectory` / category helpers collect `ImportFailure` per item inside `try/catch(PortalException)`—fixing an inconsistency where block/type imports aborted the whole batch on one failure.
- Preserved behavior: `AddDeviceWithFallback` tuple error, `RepairAndReimportBlock` diagnostic return, `CompileSoftware` returning `CompilerResult`. Hard failures on `AddDevice`/search now throw; no-match still returns an empty list.
- Rebuilt V20/V21 exes (0.0.37, 0 errors).

## [0.0.36] - 2026-05-31

### Reduced Tool Surface — Removed 4 Pure Alias Tools (Breaking for Direct Callers of Old Names)

- Removed `ExportBlockAsScl` / `ExportBlocksAsScl` / `ImportBlockFromScl` / `ImportBlocksFromScl`. They were thin one-line forwarding aliases to `ExportAsDocuments` / `ExportBlocksAsDocuments` / `ImportFromDocuments` / `ImportBlocksFromDocuments`, with **100% overlapping functionality**.
- Migrated `"PREFERRED on V21+ / more readable and diff-friendly than SimaticML XML"` guidance and `.s7dcl/SCL` keywords into the `*Documents` tool descriptions.
- Updated `skill/SKILL.md`, both LAD-XML tool descriptions, and README.
- Purpose: eliminate duplicate choices in the Export/Import cluster. Rebuilt V20/V21 exes (0.0.36).

## [0.0.35] - 2026-05-31

### Internal Cleanup (No User-Visible Behavior Change)

- Removed dead code `ModelContextProtocol/LadNetworkBuilder.cs` (unexposed contact/coil/parallel LAD builder; general ladder moved to S7DCL in 0.0.34).
- Fixed all compiler warnings -> **0 warnings, 0 errors**: `PlcBuilderToolJson.cs` (`lastTokenText` -> `string?`, removed unused `tightAfter`); resolved nullable false positives in `Portal.cs`/`McpServer.cs`/`Helper.cs` with `!`/`??=`.
- Rebuilt V20/V21 exes (0.0.35, 0 errors, 0 warnings).

## [0.0.34] - 2026-05-31

### Fixed Garbled Non-ASCII Text + Guided LAD Generation to S7DCL

- **Garbled text fix**: renamed `Portal.NormalizeEngineeringVersion` to `PrepareXmlForImport`, unconditionally **enforcing UTF-8 BOM** on a temp copy during block/type XML import (plus `<Engineering version>` fix). Previously BOM-less XML from models/templates garbled non-ASCII comments and block names on import (original files remain untouched). Wired into `ImportBlock`/`ImportType`/batch imports.
- **LAD generation guidance**: rewrote `SKILL` §9 to prefer S7DCL text and demote FlgNet XML to fallback. Tools generating LAD (`BuildFlgNetCallXml`/`ComposePlcLadFcBlockXml`) support only FC-call networks; added from-scratch `.s7dcl` LAD syntax and verified samples (`skill/lad-cookbook/MCPVerify_FC_LAD.s7dcl/.s7res`, etc.). Updated both LAD-XML tool descriptions with `NARROW SCOPE` notes; added hard rule 6 in §15.
- **Sample project quality**: added a "Build a Complete Sample Project" checklist and standard HMI tag connection/driver rules in `SKILL` §7, plus a full 1024x768 dashboard `designJson` template in §12.
- Rebuilt V20/V21 exes (0.0.34, 0 errors).

## [0.0.33] - 2026-05-28

### Removed Internal "Commercial" Wording (Release Quality Tools)

- Renamed `CommercialReadinessGateBuilder` -> `ReleaseReadinessGateBuilder` (and file); `Commercial(ization) Readiness Gate` -> `Release Readiness Gate`; JSON keys `commercialReadinessGate`/`commercialReady`/`commercialReadinessReason` -> `release*` across `OfflineReleaseValidationSuite`/`ReleaseHandoffArtifactBuilder`/`ReleaseManifestBuilder`/`Program.cs`.
- Removed obsolete "commercial lock" note from README (no licensing code since 0.0.32).
- Kept a few `"commercial"` references in tool descriptions referring to production/commercial usage (not licensing).
- Rebuilt V20/V21 exes (0.0.33, 0 errors).

## [0.0.32] - 2026-05-28

### Removed Commercial Licensing Scaffolding (Fully Open-Source)

- Removed `CommercialLicense.cs` (machine code, RSA license validation, `commercial.lock` startup gate) and its 3 call sites in `Program.cs`.
- Removed CLI flags `--license-machine-code` and `--license-check` and their properties from `CliOptions`.
- The repository was already MIT-licensed with no `commercial.lock`; this removes all remaining licensing code.
- Rebuilt V20/V21 exes (0 errors, `serverVersion=0.0.32`).
- Note: `ReleaseReadinessGateBuilder` (then `CommercialReadinessGateBuilder`, a release-QA report generator, not licensing) remained unchanged.

## [0.0.31] - 2026-05-28

### Capability Layer

- Added `Siemens/Capability.cs`: single source of truth for feature availability on the connected TIA version. `TiaFeature` enum (`HardwareHmiConnection` requires V21+, `DocumentExport` requires V20+) + `IsSupported`/`RequireSupported`/`Describe`/`Snapshot`.
- Added error code `PortalErrorCode.NotSupportedOnVersion`; migrated `ExportAsDocuments`'s manual `<20` guard to `Capability.RequireSupported(DocumentExport)` and `ProbeCreateHardwareHmiConnection`'s V20 fallback text to `Capability.Describe`.
- Added `Capabilities` field to `Bootstrap` response so AI models immediately see what the connected version supports. **Verified on both V20 and V21 exes**: V20 reports `HardwareHmiConnection.supported=false`, `DocumentExport.supported=true`; V21 reports both `true`.

### Consolidated "Did You Mean" Candidate Suggestions

- Extracted inline block-name suggestions from `ExportBlock` into reusable `BuildBlockDidYouMean` and revived `Guard.DidYouMean`.
- Added `BuildTypeDidYouMean` and applied it to `ExportType` `NotFound` errors (previously returned `"Type not found."` without candidates).

### HTTP Transport Fix (POST Was Completely Unusable)

- **Root cause**: request-body reading and internal HTTP<->MCP pipe writing used APM-wrapped async I/O, which hung indefinitely on .NET Framework's `HttpListener` input stream, blocking every `POST /mcp` (only `GET /mcp/health` worked).
- **Fix**: switched request-body reading and pipe writing to synchronous I/O; response reading runs synchronous `ReadLine` in `Task.Run` racing a 30 s timeout (returning `504` on timeout).
- **Verified end-to-end with curl**: `initialize` -> 200 + session, `notifications/initialized` -> 202, `tools/call Bootstrap` -> 200 with `Capabilities`.

### Build

- Rebuilt V20 + V21 exes, 0 errors, `serverVersion=0.0.31`.

## [0.0.30] - 2026-05-28

### Fixed: V20 Import Failed With `engineering version 'V21' is not supported`

- **Symptom**: Calling `PlcBuildAndImport` / `ImportBlock` / `ImportType` on TIA Portal V20 failed with `The engineering version 'V21' in line 3, position 16 is not supported.`, blocking all DB/FC/FB/UDT imports.
- **Root cause**: 21 XML generators in `Program.cs` hardcoded `<Engineering version="V21"/>`. The dual binaries in 0.0.28 fixed DLL/IL assembly binding, not XML version headers.
- **Fix**: centralized normalization at the import boundary. Added `Siemens/Portal.cs` `NormalizeEngineeringVersion(path)` to rewrite `<Engineering version="V\d+"/>` to the runtime-detected `Engineering.TiaMajorVersion` on a temp copy (**preserving original files and BOM**) before calling Openness import. Wired into `ImportBlock`, `ImportType`, and batch imports; `.s7dcl` `ImportFromDocuments` lacks this header and needs no change.
- **Impact**: No caller changes needed on V20 or V21; imports automatically match the connected TIA version. Requires rebuilding `TiaMcpServer.exe`.

## [0.0.29] - 2026-05-26

### Full Delivery Bundle (With Runtime) + GitHub Release

- Tracked compiled `TiaMcpServer.exe` and dependency DLLs under `tools/tiaportal-mcp/src/TiaMcpServer/bin/Release/net48/` (V21) and `bin-v20/Release/net48/` (V20) in git; `.gitignore` excluded only `bin/Debug`, `bin-v20/Debug`, and `obj`.
- [GitHub Releases / v0.0.29](https://github.com/bulaofen0036-coder/TIA_MCP_260514/releases/tag/v0.0.29) shipped the full bundle zip (matching repository root including both exes, excluding `.git` and `TiaMcp_Output/`).
- `manifest/package-manifest.json`: updated `bundleVersion` to **0.0.29** and aligned `refreshedAt` / `validationSnapshot.performedAt`.
- Enhanced compile error reporting: recursively expands `CompilerResult.Messages` to return leaf-level diagnostics (with `Path`/`Description` plus `errorDetailCount`/`warningDetailCount`).

## [0.0.28] - 2026-05-26

### Dual V20 + V21 Support

- **Context**: V21 splits `Siemens.Engineering.dll` into multiple DLLs (`Siemens.Engineering.Base/Step7/WinCC/...`), whereas V20 ships a monolithic `Siemens.Engineering.dll`. One exe cannot bind both assembly identities, so **two exes** are compiled separately.
- Added `TiaMcpServer.V20.csproj`: references `Siemens.Collaboration.Net.TiaPortal.Packages.Openness 20.0.1744190253`, defines `TIA_V20`, outputs to `bin-v20/`.
- `Siemens/Portal.cs`: wrapped V21-only `Siemens.Engineering.HW.CommunicationConnections.*` behind `#if TIA_V20` reflection lookup (`Type.GetType()`), degrading hardware-level HMI connection creation to a no-op when absent while leaving other tools unaffected.
- New CLI flag `--tia-portal-location <path>` (both exes): explicitly specifies the TIA Portal install root when registry/`TiaPortalLocation` env vars are missing on non-default installs (e.g., `D:\app\TIA20\Portal V20`).
- `Engineering.GetTiaPortalInstallPath`: priority is now **CLI override -> `TiaPortalLocation` env -> registry `HKLM\...\TIAP{N}\TIA_Opns\Path`**.
- `Engineering.DetectTiaMajorVersion`: includes CLI override among candidates.

### Dedicated S7DCL/SCL Text-Format MCP Tools

- Added 4 tools: `ExportBlockAsScl`, `ExportBlocksAsScl`, `ImportBlockFromScl`, `ImportBlocksFromScl` as thin aliases to `ExportAsDocuments`/`ExportBlocksAsDocuments`/`ImportFromDocuments`/`ImportBlocksFromDocuments`. Descriptions highlighted `"PREFERRED on V21+"` and `"SIMATIC SD textual format (.s7dcl + .s7res)"`.
- Kept original `*Documents` tools unchanged for backward compatibility.

### End-to-End Verification

- V21: `DemoProjects/MCP_Demo_Rich_20260523`, `ExportBlocksAsScl` exported 8 blocks (LAD/SCL/DB); `ImportBlocksFromScl` round-tripped all 8 blocks (14.7 s).
- V20: `CompileSoftware` -> `ExportBlocksAsScl` exported **51 `.s7dcl` + 33 `.s7res` files**. LAD format verified (`RUNG / I_Contact / Coil / TON{...}`).

### GitHub Bundle Sync

- Refreshed public repo [bulaofen0036-coder/TIA_MCP_260514](https://github.com/bulaofen0036-coder/TIA_MCP_260514) from the `20260512_151308` bundle snapshot to the `20260525_V20S7DCL_184330` snapshot.
- Initial push was source-focused; dual **V21/V20 exe runtimes** were added to the repo and Release zip starting in **v0.0.29**.

## [0.0.27] - 2026-05-09

### Audit Pass — Stability, Tool Surface, Online Operations

**Online operations (T1) — gap analysis + targeted implementation**

- Static API feasibility report against `D:\app\TIA21\Portal V21\PublicAPI\V21\net48\*.xml`. Confirmed: CPU RUN/STOP control, fault buffer read, ClearForces, and selective per-block download are **not** exposed by Openness PublicAPI. Captured in new `docs/openness-limitations.md` so AI agents stop attempting unreachable operations.
- New: `CompareSoftwareToOnline(softwarePath, maxDepth, maxEntries)` — wraps `PlcSoftware.CompareToOnline()` and walks the resulting `CompareResult` tree via reflection. Returns `ResponseCompare { IsOnline, Entries[], Summary, Truncated }` where each entry has `{ Path, LeftName, RightName, Status, Details }`. Validated live against a 1212C: 26 entries returned, real `PLC tags ObjectsDifferent` correctly surfaced.
- New: `password` parameter on `GoOnline` and `DownloadToPlc`. Hooks `ConnectionConfiguration.OnlineLegitimation` with a `SecureString`-backed handler responding to `OnlinePasswordConfiguration` prompts. `IDisposable`-scoped to guarantee handler unsubscription.

**Bug fix: OnlineProvider/DownloadProvider resolution on nested 1200/1500 CPUs**

- 1200/1500 CPUs in nested device groups expose Online/Download providers on the CPU `DeviceItem`, not on `PlcSoftware`. Previous code only queried `plcSoftware.GetService<T>()` and reported "service not available" / "Offline" even when the PLC was online via TIA Portal UI.
- New helper `Portal.ResolvePlcService<T>(softwarePath, plcSoftware)` walks `SoftwareContainer.Parent` DeviceItem chain when the direct lookup fails. Applied to all 6 call sites: `GetOnlineState`, `GoOnline`, `GoOffline`, `DownloadToPlc`, `CheckDownloadReadiness`, `CompareSoftwareToOnline`.
- Verified: `GetOnlineState` now correctly reports `Online` against the live PLC where it previously misreported `Offline`.

**Error handling — silent failures eliminated on critical paths**

- `Portal.cs`: 6 silent `catch (Exception)` sites now log instead of swallowing — `Dispose()` ×2, `CreateProject`, `OpenSession`, `GetBlocks`, `GetUserDefinedTypes`. Inner-loop catch in `ImportBlocksFromDocuments` logs per-file failures rather than silently skipping.
- Reflection-heavy probe-then-skip patterns (regex validation, parent traversal, multi-SDK-version probes) intentionally left silent — adding logs there is noise without signal.

**Tool surface — `[Category]` 100% coverage + vocabulary normalization**

- 53 → 180 tools tagged with canonical `[Category]` prefix (100% coverage).
- 9 inconsistent prefixes normalized: `Hardware/Network` → `Hardware`, `Plc/Build` → `PLC-Builders`, `HmiUnified/Theme|Layout` → `HMI-Unified`, `HmiUnified/GlobalLibrary[Template]` → `HMI-Library`, `Online/ReadOnly` → `Online-Monitoring`, `PLC-Build+Import` and `PLC-Tags` → `PLC-Software`.
- Two coexisting tag formats: simple `[Category]` (~85 tools) and elaborate `[Category:NAME][flags][PreCondition:...]` (~20 tools, primarily `PLC-Online` / `PLC-Alarms` / `PLC-OpcUA` / `PLC-TechnologyObjects`). Elaborate format is the target convention; full migration deferred.

**Typed Response surface (M3, partial)**

- `ResponseJsonReport` enriched with optional well-known fields: `Errors[]`, `Warnings[]`, `OutputPath`, `OutputFiles[]`. AI clients now have a stable contract for the most common builder/validator outputs across ~36 tools that still use the catch-all type.
- `GetTechnologyObjects` migrated off `ResponseJsonReport` to dedicated `ResponseTechnologyObjectList { Ok, SoftwarePath, Count, Items[] }` with `TechnologyObjectInfo { Name, OfSystemLibElement, OfSystemLibVersion, TypeHint }`. Reference pattern for future migrations.
- New `ResponseCompare` + `CompareEntry` types for `CompareSoftwareToOnline`.

**Test infrastructure**

- New `tests/TiaMcpServer.Test/TestCompareToOnlineLive.cs` — live validation against running TIA Portal session.
- `AssemblyHooks.cs`: `[AssemblyInitialize]` now installs Openness resolver AND a manual `AppDomain.AssemblyResolve` fallback for `Siemens.Engineering*` assemblies (probes `TiaPortalLocation` env var). Required because the package-provided resolver doesn't always hook in time under MSTest's test host.
- `App.config`: removed broken `privatePath` probing pointing to a hardcoded V20 path that was never reachable (privatePath only honors AppBase-relative paths).

**Documentation**

- New `docs/openness-limitations.md` enumerates which TIA Openness capabilities are documented vs require OPC UA / are unreachable. Useful for AI agents to redirect users when a request maps to an out-of-scope capability.
- README aligned with current state: tool count 175+ → 180; new Online operations bullet covers Compare and password support; V21 default; link to openness-limitations.

**Repo hygiene**

- Root `.gitignore` covers `dist/`, IDE noise (`.idea/`, `*.user`, `*.suo`), NuGet (`packages/`, `*.nupkg`), OS files (`Thumbs.db`, `.DS_Store`). `bin/`/`obj/` continue to be handled by per-project `.gitignore`.

## [0.0.26] - 2026-05-09

### T2-E: Technology Objects (3 new tools)
- New: `GetTechnologyObjects` — list all TOs with name, type (OfSystemLibElement), firmware version
- New: `ExportTechnologyObject` — export single TO to XML (follows same pattern as ExportBlock)
- New: `ExportTechnologyObjectsToDirectory` — batch export with regex filter
- Portal.cs: `ResolveTechnologyObjectCollection` helper + `GetTechnologyObjects`, `ExportTechnologyObject`, `ExportTechnologyObjectsToDirectory`
- T2-C skipped: Safety program compilation not accessible via public Openness API (AddIn framework only)

### T3-D: Nullable Warning Elimination
- Build now produces **0 warnings, 0 errors** (previously 32 warnings)
- Fixes applied across Portal.cs, McpServer.cs, Program.cs:
  - CS8602: Added `!` null-forgiving after `IsNullOrWhiteSpace`/`IsNullOrEmpty` guards (14 sites)
  - CS8604: Added `!` / `?? ""` at null-argument call sites (8 sites)
  - CS8619: `Array.ConvertAll(args!, a => a!)` for `object?[]` → `object[]` (3 sites)
  - CS8620: `ReferenceEqualityComparer.Instance!` for IEqualityComparer nullability (2 sites)
  - CS8601: `ipAddress!` in reflection Invoke call (1 site)
  - Program.cs: `LogDiag(x.Message ?? "...")` for nullable Message properties (4 sites)

## [0.0.24] - 2026-05-08

### T2-B: OPC UA Server Configuration (4 new tools)
- New: `GetOpcUaConfig` — inventory of all OPC UA server interfaces, SIMATIC interfaces, reference namespaces with Enabled state
- New: `SetOpcUaInterfaceEnabled` — enable/disable any interface type; takes effect after DownloadToPlc
- New: `ExportOpcUaInterface` — export ServerInterface/SimaticInterface/ReferenceNamespace to XML
- New: `ImportOpcUaInterface` — create or update an interface from XML file
- Portal.cs: `#region opcua` with `GetOpcUaConfig`, `SetOpcUaInterfaceEnabled`, `ExportOpcUaInterface`, `ImportOpcUaInterface`; uses `OpcUaProvider` via GetService + reflection chain through CommunicationGroup → ServerInterfaceGroup

## [0.0.23] - 2026-05-08

### T2-A: Alarm Text Management (5 new tools)
- New: `ExportAlarmClasses` / `ImportAlarmClasses` — alarm class definitions export/import
- New: `ExportAlarmTextLists` / `ImportAlarmTextLists` — all text lists as XLSX (multi-language)
- New: `ExportAlarmInstanceTexts` — instance-level alarm texts as XLSX with configurable columns
- Portal.cs: `#region alarms` with 5 methods; uses AlarmClassDataProvider/PlcAlarmTextProvider via GetService + PlcAlarmTextlistGroup via reflection

### T3-C: TIA Version Auto-Detection
- Engineering.cs: `DetectTiaMajorVersion()` — scans env var, registry (TIAP* keys), and filesystem (Portal V* dirs); returns highest installed version
- Program.cs: use auto-detected version when `--tia-major-version` not specified; logs source of version; falls back to 21 with warning

## [0.0.22] - 2026-05-08

### T3-A: Operation.Run — Centralized Exception Handling
- New: `src/TiaMcpServer/Siemens/Operation.cs` — `Operation.Run(logger, name, action)` / `Run<T>(...)` / `RunValue<T>(...)` with PortalException-aware logging
- Applied to `DisconnectPortal()` as the canonical example
- Full rollout across 60+ Portal.cs methods tracked in TODO.md (T3-A)

## [0.0.21] - 2026-05-08

### T1-B: Watch/Force Table Variable Configuration
- New: `GetPlcForceTables` MCP tool — list force tables (previously only watch tables were exposed)
- New: `SetWatchTableModifyValue` MCP tool — configure a watch table entry (address + value + trigger); write applied when online
- New: `SetForceTableEntry` MCP tool — configure a force table entry (address + forced value); force applied continuously while online
- Portal.cs: `GetPlcForceTables()`, `EnsureWatchTableEntry()`, `EnsureForceTableEntry()` + helpers
  - `FindOrCreateWatchTable`, `FindOrCreateForceTable`, `FindOrCreateTableEntry`, `TryInvokeMethodByName`, `SetEnumPropertyByName`
- API note: Watch/Force Table in TIA Portal Openness is declarative config — actual write/force occurs when TIA Portal is online

## [0.0.20] - 2026-05-08

### T1-A: Download to CPU
- New: `DownloadToPlc` MCP tool — downloads compiled PLC program to physical CPU via `DownloadProvider`
- New: `CheckDownloadReadiness` MCP tool — pre-flight check (DownloadProvider available, network config present) without actual download
- New: `ResponseDownload`, `ResponseCheckDownload` response types
- Portal.cs: `DownloadToPlc()`, `CheckDownloadReadiness()` with auto-accepting download configuration delegates (StopModules, StartModules, DataBlockReinitialization, ConsistentBlocksDownload, CheckBeforeDownload, etc.)
- Reflection-based `Download()` invocation to bypass compile-time ConnectionConfiguration→IConfiguration type mismatch

### T1-C: CPU Online State
- New: `GetOnlineState` MCP tool — reads OnlineProvider.State (Offline/Online/Incompatible/NotReachable/Protected)
- New: `GoOnline` MCP tool — establishes online connection, optional custom IP address
- New: `GoOffline` MCP tool — disconnects online session
- New: `ResponseOnlineState` response type
- Note: CPU operating mode (RUN/STOP) is NOT exposed in TIA Portal public API; documented in tool description

## [0.0.19] - 2026-05-08

- New: HTTP transport (`--transport http --http-prefix http://127.0.0.1:8765/ --http-api-key <secret>`)
- Fix: CliOptions `Logging` comment updated to reflect numeric modes (1=stderr, 2=Debug, 3=EventLog)
- Docs: CHANGELOG typo "Narketplace" → "Marketplace"

## [0.0.16] - 2025-09-02

- New: ImportFromDocuments and ImportBlocksFromDocuments (V20+)
- Guard: Version checks for export/import as documents (V20+)
- UX: Pre-check .s7res for missing en-US tags; warnings surfaced in responses
- Docs: README updates, prompts note V20+ and known LAD en-US limitation
- Refactor: Updated all McpException throws to SDK signature with McpErrorCode
- Chore: Added TODOs for tests/docs

## [0.0.15] - 2025-08-30

- prompts improved
- long running tasks as async tasks

## [0.0.14] - 2025-08-18

- better structure/tree format
- new GetSoftwareTree()
- bugfixes

## [0.0.13] - 2025-08-14

- logging integrated
- prompts added

## [0.0.12] - 2025-08-07

- export path fixed

## [0.0.11] - 2025-08-07

- project structure formatted as markdown code

## [0.0.10] - 2025-08-07

- tool responses improved

## [0.0.9] - 2025-08-04

- export of blocks and types with 'preservePath' option
- new tools
- some infos with attributes

## [0.0.8] - 2025-08-01

- improved jsonrpc responses
- updated dependencies

## [0.0.7] - 2025-07-18

- new GetState()
- return values fixed

## [0.0.6] - 2025-07-16

- refactored code to use new TIA Portal API
- only blocks (OB/FB/FC/DB) and types (UDT) are now retrieved from the PLC software
- use regex to filter blocks and types
- import of blocks and types to PLC software

## [0.0.5] - 2025-07-11

- locating of plc software by softwarePath. This makes it possible to access plc software in groups/subgroups
- new tool: retrieving of project structure as text
- new tool: compile plc software

## [0.0.4] - 2025-06-30

- opens local session or projects, depending on project file extension

## [0.0.3] - 2025-06-23

- Release on Visual Studio Code Marketplace
