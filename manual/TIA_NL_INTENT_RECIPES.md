# TIA Portal MCP — Natural-Language Intent Recipes

This document maps natural-language user intents to deterministic MCP tool sequences.
Every recipe ends with a readback step and a clear success criterion.

> **Status convention**: `verified` = tested on real hardware, `manual-derived` = derived from API knowledge, `probe-required` = needs live TIA test to confirm.

---

## Table of Contents

1. [Create a new project and add PLC + HMI](#1-create-a-new-project-and-add-plc--hmi)
2. [Open an existing project and browse its structure](#2-open-an-existing-project-and-browse-its-structure)
3. [Add a PROFINET hardware device and configure the network](#3-add-a-profinet-hardware-device-and-configure-the-network)
4. [Create a PLC Function Block (FB) and write SCL logic](#4-create-a-plc-function-block-fb-and-write-scl-logic)
5. [Bulk-export PLC program, modify, and re-import](#5-bulk-export-plc-program-modify-and-re-import)
6. [Create a PLC Global DB and tag table](#6-create-a-plc-global-db-and-tag-table)
7. [Create a WinCC Unified HMI screen (buttons + lamps + IO fields)](#7-create-a-wincc-unified-hmi-screen-buttons--lamps--io-fields)
8. [Bind PLC tags to HMI controls (dynamization)](#8-bind-plc-tags-to-hmi-controls-dynamization)
9. [Online read-only monitoring of PLC tag values](#9-online-read-only-monitoring-of-plc-tag-values)
10. [Compile PLC and diagnose errors](#10-compile-plc-and-diagnose-errors)
11. [Pre-release verification (offline suite)](#11-pre-release-verification-offline-suite)
12. [Seed PLC program from bundle templates into a new project](#12-seed-plc-program-from-bundle-templates-into-a-new-project)
13. [Compile and download program to CPU (full deployment flow)](#13-compile-and-download-program-to-cpu-full-deployment-flow)
14. [Online debugging — force / write tag values](#14-online-debugging--force--write-tag-values)
15. [Bulk-update alarm texts (multilingual Excel import)](#15-bulk-update-alarm-texts-multilingual-excel-import)
16. [Configure an OPC UA server interface](#16-configure-an-opc-ua-server-interface)

---

## 1. Create a new project and add PLC + HMI

**User says**: "Create a new TIA Portal project with an S7-1200 CPU and a KTP700 HMI panel"

**Tool sequence**:
```text
1. Connect
2. CreateProject(directoryPath, projectName)
3. AddDeviceWithFallback(preferredMlfb="", family="S7-1200", deviceName="PLC_1")
4. AddHardwareCatalogDeviceWithProbe(keyword="KTP700 Basic PN", deviceName="HMI_KTP700_1")
5. GetProjectTree                          ← record PLC/HMI paths
6. ConnectDeviceNodesToProfinetSubnet(firstRootPath="PLC_1", secondRootPath=<HMI node from tree>, subnetName="PN_IE_1")
7. SaveProject
```

**Success criterion**: `GetProjectTree` shows `PLC_1` and `HMI_KTP700_1` on the same subnet.

**Failure handling**:
- `AddDeviceWithFallback` fails → call `SearchHardwareCatalog` for the exact MLFB and use `AddDevice`.
- `ConnectDeviceNodesToProfinetSubnet` fails → call `GetDeviceItemTree` to inspect port paths, then try `EnsureSubnet` + `AttachDeviceNodeToSubnet`.

**Status**: `manual-derived`

---

## 2. Open an existing project and browse its structure

**User says**: "Open `D:\Projects\MyPlant.ap21` and show me what is inside"

**Tool sequence**:
```text
1. Connect
2. OpenProject(path="D:\Projects\MyPlant.ap21")
3. GetProjectTree                          ← overview
4. GetSoftwareTree(softwarePath="PLC_1")   ← PLC block list
5. GetHmiProgramInfo(softwarePath="HMI_RT_1")  ← HMI screen list
```

**Success criterion**: `GetProjectTree` returns a non-empty tree and `GetSoftwareTree` lists blocks.

**Note**: `softwarePath` must come from `GetProjectTree`; never guess it.

**Status**: `verified`

---

## 3. Add a PROFINET hardware device and configure the network

**User says**: "Add an AFM60A encoder and connect it to `PLC_1`'s PROFINET network"

**Tool sequence**:
```text
1. SearchInstalledGsdDevices(keyword="AFM60A")   ← verify GSD is installed
2. AddGsdDeviceWithProbe(keyword="AFM60A", deviceName="ENC_AFM60A_1")
3. GetProjectTree                                 ← read device path
4. ConnectDeviceNodesToProfinetSubnet(
     firstRootPath="PLC_1",
     secondRootPath=<IE port path of ENC_AFM60A_1 from tree>
   )
5. SaveProject
```

**Success criterion**: `ConnectDeviceNodesToProfinetSubnet` returns non-empty `subnetName` and `nodePath`.

**Failure handling**: GSD not installed → import the GSDML manually in TIA Portal and retry.

**Status**: `manual-derived`

---

## 4. Create a PLC Function Block (FB) and write SCL logic

**User says**: "Create `FB_MotorControl` with `Start`/`Stop` inputs and a `Motor_On` output"

**Tool sequence**:
```text
1. GetSoftwareTree(softwarePath="PLC_1")   ← confirm target path
2. PlcBuildAndImport(
     kind="fb",
     softwarePath="PLC_1",
     json={
       "blockName": "FB_MotorControl",
       "blockNumber": 10,
       "inputs": [
         {"name": "Start", "datatype": "Bool"},
         {"name": "Stop",  "datatype": "Bool"}
       ],
       "outputs": [
         {"name": "Motor_On", "datatype": "Bool"}
       ],
       "statics": [
         {"name": "State", "datatype": "Bool"}
       ],
       "structuredText": {
         "operations": [
           {"op": "if",         "condition": "Start"},
           {"op": "assignment", "target": "State",    "literalValue": "TRUE"},
           {"op": "endif"},
           {"op": "if",         "condition": "Stop"},
           {"op": "assignment", "target": "State",    "literalValue": "FALSE"},
           {"op": "endif"},
           {"op": "assignment", "target": "Motor_On", "literalValue": "#State"}
         ]
       }
     },
     dryRun=true                           ← validate first
   )
3. PlcBuildAndImport(..., dryRun=false, compileAfter=true)  ← real import
4. CompileAndDiagnosePlc(softwarePath="PLC_1")
5. GetBlockInfo(softwarePath="PLC_1", blockPath="Program blocks/FB_MotorControl")
```

**Success criterion**: `CompileAndDiagnosePlc` returns `errors=0`, and `GetBlockInfo` returns `IsConsistent=true`.

**Failure handling**: Compile errors → `ExportBlock` to a working directory → inspect XML interface → fix and re-run `PlcBuildAndImport`.

**Status**: `manual-derived`

---

## 5. Bulk-export PLC program, modify, and re-import

**User says**: "Export all blocks from `PLC_1` to `D:\Export`, edit them, and import them back"

**Tool sequence (export)**:
```text
1. CompileAndDiagnosePlc(softwarePath="PLC_1")    ← must compile before export
2. ExportBlocks(softwarePath="PLC_1",
                exportPath="D:\Export",
                regexName="",
                preservePath=true)
```

**Tool sequence (re-import after edits)**:
```text
3. ImportPlcProgramFromDirectory(
     softwarePath="PLC_1",
     importDirectory="D:\Export",
     compile=true
   )
4. CompileAndDiagnosePlc(softwarePath="PLC_1")
5. SaveProject
```

**Success criterion**: `ImportPlcProgramFromDirectory` reports `importedBlocks > 0` and compile `errors=0`.

**Note**: Do not change `BlockNumber` when editing XML, or TIA will create duplicate blocks.

**Status**: `manual-derived`

---

## 6. Create a PLC Global DB and tag table

**User says**: "Create `DB_MotorData` with `Start`, `Stop`, and `Speed`, plus a matching I/O tag table"

**Tool sequence**:
```text
1. PlcBuildAndImport(kind="globaldb", softwarePath="PLC_1", json={
     "dbName": "DB_MotorData",
     "dbNumber": 1,
     "staticMembers": [
       {"name": "Start", "datatype": "Bool", "startValue": "false"},
       {"name": "Stop",  "datatype": "Bool", "startValue": "false"},
       {"name": "Speed", "datatype": "Real", "startValue": "0.0"}
     ]
   }, dryRun=false, compileAfter=false)

2. PlcBuildAndImport(kind="tagtable", softwarePath="PLC_1", json={
     "tableName": "IO_Tags",
     "tags": [
       {"name": "StartBtn",  "dataTypeName": "Bool", "logicalAddress": "%I0.0"},
       {"name": "StopBtn",   "dataTypeName": "Bool", "logicalAddress": "%I0.1"},
       {"name": "MotorOut",  "dataTypeName": "Bool", "logicalAddress": "%Q0.0"}
     ]
   }, dryRun=false, compileAfter=false)

3. CompileAndDiagnosePlc(softwarePath="PLC_1")
4. SaveProject
```

**Success criterion**: Both `PlcBuildAndImport` calls succeed and compile `errors=0`.

**Status**: `manual-derived`

---

## 7. Create a WinCC Unified HMI screen (buttons + lamps + IO fields)

**User says**: "Create a `MotorCtrl` screen on `HMI_RT_1` with start/stop buttons and a run indicator lamp"

**Tool sequence**:
```text
1. GetHmiProgramInfo(softwarePath="HMI_RT_1")     ← confirm Unified HMI
2. EnsureUnifiedHmiConnection(
     hmiSoftwarePath="HMI_RT_1",
     connectionName="HMI_Connection_1",
     plcName="PLC_1"
   )
3. EnsureUnifiedHmiScreen(hmiSoftwarePath="HMI_RT_1", screenName="MotorCtrl")
4. EnsureUnifiedHmiTagTable(hmiSoftwarePath="HMI_RT_1", tagTableName="Default tag table")
5. EnsureUnifiedHmiTag(hmiSoftwarePath="HMI_RT_1", tagTableName="Default tag table",
     tagName="StartPB", hmiDataType="Bool", plcName="PLC_1", plcTag="DB_MotorData.Start")
6. EnsureUnifiedHmiTag(... tagName="StopPB",  plcTag="DB_MotorData.Stop")
7. EnsureUnifiedHmiTag(... tagName="RunOut",  plcTag="DB_MotorData.Speed")
8. BuildUnifiedHmiLayoutDesignJson(layoutJson={
     "grid": true, "columns": 3, "cellWidth": 160, "cellHeight": 60, "gap": 12,
     "items": [
       {"name": "BTN_Start", "type": "Button",    "row": 0, "col": 0, "text": "Start"},
       {"name": "BTN_Stop",  "type": "Button",    "row": 0, "col": 1, "text": "Stop"},
       {"name": "LMP_Run",   "type": "Rectangle", "row": 0, "col": 2, "text": "Running"}
     ]
   })
9. ApplyUnifiedHmiLayout(hmiSoftwarePath="HMI_RT_1", screenName="MotorCtrl")
10. SaveProject
```

**Success criterion**: `GetHmiScreens` contains `"MotorCtrl"` and `ApplyUnifiedHmiLayout` returns `success=true`.

**Status**: `manual-derived`

---

## 8. Bind PLC tags to HMI controls (dynamization)

**User says**: "Bind the `LMP_Run` lamp on `MotorCtrl` to `DB_MotorData.Start`"

**Tool sequence**:
```text
1. EnsureUnifiedHmiTag(hmiSoftwarePath="HMI_RT_1", tagTableName="Default tag table",
     tagName="StartPB", hmiDataType="Bool",
     plcName="PLC_1", plcTag="DB_MotorData.Start")
2. EnsureUnifiedHmiDynamization(
     hmiSoftwarePath="HMI_RT_1",
     screenName="MotorCtrl",
     itemName="LMP_Run",
     propertyName="BackgroundColor"     ← or Visible/Text, etc.
   )
3. BindUnifiedHmiTagDynamization(
     hmiSoftwarePath="HMI_RT_1",
     screenName="MotorCtrl",
     itemName="LMP_Run",
     propertyName="BackgroundColor",
     tagName="StartPB"
   )
4. SaveProject
```

**Success criterion**: `DescribeHmiScreenItem` shows the dynamization bound on `LMP_Run`.

**Status**: `probe-required`

---

## 9. Online read-only monitoring of PLC tag values

**User says**: "Read the current value of `DB_MotorData.Speed` on `PLC_1`"

**Tool sequence**:
```text
1. PlanOnlineReadOnlyMonitoring(softwarePath="PLC_1", tags=["DB_MotorData.Speed"])
   ← offline precheck confirming valid paths
2. ProbePlcMonitorOnlineCapabilities(softwarePath="PLC_1")
   ← probe online API shape
3. GetPlcWatchTables(softwarePath="PLC_1")
   ← locate the watch table containing the target tag
4. ReadPlcWatchTableCurrentValuesReadOnly(softwarePath="PLC_1", watchTableName=<tableName>)
```

**Success criterion**: `ReadPlcWatchTableCurrentValuesReadOnly` returns a non-empty `CurrentValue`.

**Important limit**: Read-only monitoring only — does not write PLC tag values. For direct live CPU reads without a project, see `ReadPlcLiveValuesS7` or `ReadPlcLiveValuesOpcUa`.

**Status**: `probe-required`

---

## 10. Compile PLC and diagnose errors

**User says**: "Compile `PLC_1` and check if there are any errors"

**Tool sequence**:
```text
1. CompileAndDiagnosePlc(softwarePath="PLC_1")
2. Evaluate result:
   - errors=0, warnings=0 → done, SaveProject
   - errors=0, warnings>0 → report warnings, ask whether to fix
   - errors>0 →
     a. Read blockName and message for each error
     b. ExportBlock(softwarePath="PLC_1", blockPath=<failing block path>, exportPath=<work dir>)
     c. Inspect XML to locate interface or logic errors
     d. Fix with ComposePlcFbBlockXml / BuildPlcGlobalDbXml
     e. ImportBlock(softwarePath="PLC_1", importPath=<fixed file>)
     f. Repeat CompileAndDiagnosePlc until errors=0
3. SaveProject
```

**Success criterion**: `CompileAndDiagnosePlc` returns `errors=0`.

**Status**: `verified`

---

## 11. Pre-release verification (offline suite)

**User says**: "Run the pre-release validation suite"

**Tool sequence**:
```text
1. RunOfflineReleaseValidationSuite(
     workspaceRoot="<repo root>",
     reportDirectory="<report output dir>"
   )
2. BuildReleaseDiagnosticReport(offlineReleaseSuiteJsonPath=<JSON from step 1>)
3. BuildReleaseRunbook(offlineReleaseSuiteJsonPath=<JSON>)
4. BuildReleaseManifest(offlineReleaseSuiteJsonPath=<JSON>)
5. Review pass/fail items, fix all failures, and re-run
```

**Success criterion**: All checks report `status=pass`.

**Note**: The offline suite does not connect to TIA Portal and runs without TIA installed.

**Status**: `manual-derived`

---

## 12. Seed PLC program from bundle templates into a new project

**User says**: "Import the standard PLC templates into the new project"

**Tool sequence**:
```text
1. GetSoftwareTree(softwarePath="PLC_1")   ← confirm target PLC structure
2. Read templates/plc/plcbuild-json/*.json
3. For each template, run PlcBuildAndImport(
     softwarePath="PLC_1",
     kind="<template kind>",
     json="<serialized template json field>",
     dryRun=true
   )
4. Once all dry runs pass, execute dryRun=false in order: tagtable → udt → globaldb → fc → fb
5. CompileAndDiagnosePlc(softwarePath="PLC_1")
6. SaveProject
```

**LAD call networks**:
```text
Read templates/plc/lad-recipes/lad_call_recipes.json
Generate call-network XML via BuildFlgNetCallXml
Review XML before importing via ImportBlock or composed block import
```

**Success criterion**: Compile `errors=0`, and template block names appear in `GetSoftwareTree`.

**Status**: `manual-derived`

---

## 13. Compile and download program to CPU (full deployment flow)

**User says**: "Download the updated program to `PLC_1`"

**Tool sequence**:
```text
1. Connect
2. OpenProject(projectPath)
3. GetOnlineState(softwarePath="PLC_1")         ← check connection state (optional)
4. CompileSoftware(softwarePath="PLC_1")        ← compile with zero errors
5. CheckDownloadReadiness(softwarePath="PLC_1") ← precheck network/configuration
   └─ If Ready=false, inspect Issues and resolve network first
6. DownloadToPlc(
     softwarePath="PLC_1",
     keepActualValues=true,          ← preserve live DB values (safe default)
     consistentBlocksOnly=true,
     startAfterDownload=true
   )
7. GetOnlineState(softwarePath="PLC_1")         ← confirm online state after download
8. SaveProject
```

**Success criterion**: `DownloadToPlc` returns `State=Success` or `State=Warning` (zero Errors), and `GetOnlineState` returns `State=Online`.

**Safety reminders**:
- Downloading briefly stops the CPU — confirm site safety first.
- `keepActualValues=false` resets all DB actual values irreversibly; use with care.
- Always compile cleanly before downloading.

**Status**: `manual-derived`

---

## 14. Online debugging — force / write tag values

**User says**: "Force `DB1.DBX0.0` to `TRUE` for testing"

**Tool sequence (Force — persistent)**:
```text
1. Connect
2. OpenProject(projectPath)
3. GetOnlineState(softwarePath="PLC_1")      ← verify online
4. SetForceTableEntry(
     softwarePath="PLC_1",
     tableName="Debug_FT",
     address="DB1.DBX0.0",
     forceValue="TRUE"
   )
5. GetPlcForceTables(softwarePath="PLC_1")   ← verify entry updated
   ← Force takes effect when TIA Portal is online
```

**Tool sequence (Modify — one-shot write)**:
```text
4. SetWatchTableModifyValue(
     softwarePath="PLC_1",
     tableName="Debug_WT",
     address="DB1.DBX0.0",
     modifyValue="TRUE",
     trigger="OnceOnlyAtStart"          ← write once at start of scan
   )
```

**Clearing forces**:
```text
─ Clear force-table entries manually in the TIA Portal UI (no public API for runtime unforce)
─ Or: DownloadToPlc clears active forces automatically
```

**Success criterion**: `SetForceTableEntry` returns a message containing `"ForceValue set"`, and TIA shows the forced value online.

**Safety reminders**:
- Forcing overrides PLC logic and can cause unexpected machine motion.
- Only force safety-related tags in a simulated or isolated environment.
- Disconnect or re-download after debugging to clear forces.

**Status**: `manual-derived`

---

## 15. Bulk-update alarm texts (multilingual Excel import)

**User says**: "Import translated bilingual alarm texts into TIA Portal"

**Tool sequence**:
```text
1. Connect
2. OpenProject(projectPath)
3. ExportAlarmTextLists(
     softwarePath="PLC_1",
     exportPath="C:\\Temp\\AlarmTexts_backup.xlsx"
   )                                          ← back up first
4. ImportAlarmTextLists(
     softwarePath="PLC_1",
     importPath="C:\\Work\\AlarmTexts_CN_EN.xlsx"
   )                                          ← import translated workbook
5. CompileSoftware(softwarePath="PLC_1")      ← validate alarm configuration
6. SaveProject
```

**Companion tools**:
- `ExportAlarmClasses` / `ImportAlarmClasses` — alarm class definitions (severity/color)
- `ExportAlarmInstanceTexts` — instance-level alarm texts (including `InfoText` and `AlarmClass`)

**Excel format**: Exported XLSX contains one column per language and ID/address in the first column. Edit the text columns directly and re-import.

**Success criterion**: `ImportAlarmTextLists` returns `State=OK` and compile reports no alarm errors.

**Status**: `manual-derived`

---

## 16. Configure an OPC UA server interface

**User says**: "Enable the OPC UA server on `PLC_1` and export the interface definition"

**Tool sequence**:
```text
1. Connect
2. OpenProject(projectPath)
3. GetOpcUaConfig(softwarePath="PLC_1")       ← inspect existing interfaces
4. SetOpcUaInterfaceEnabled(
     softwarePath="PLC_1",
     interfaceName="<ServerInterface name>",  ← from step 3
     enabled=true,
     interfaceType="ServerInterface"
   )
5. DownloadToPlc(softwarePath="PLC_1")         ← download so change takes effect
6. ExportOpcUaInterface(
     softwarePath="PLC_1",
     interfaceName="<name>",
     exportPath="C:\\Temp\\OpcUa_PLC1.xml"
   )                                           ← export interface XML for clients
7. SaveProject
```

**Import a custom interface**:
```text
4. ImportOpcUaInterface(
     softwarePath="PLC_1",
     importPath="C:\\Work\\MyOpcUaInterface.xml",
     interfaceType="ServerInterface"
   )
5. SetOpcUaInterfaceEnabled(softwarePath="PLC_1", interfaceName="MyOpcUaInterface", enabled=true)
6. DownloadToPlc(softwarePath="PLC_1")
```

**Success criterion**: `GetOpcUaConfig` shows `Enabled=true`, and after download the CPU's OPC UA port (default `4840`) accepts connections.

**Status**: `manual-derived`

---

## Appendix: Common Error Codes and Handling

| Error Code | Meaning | Action |
|---|---|---|
| `NotConnected` | Not connected to TIA Portal | Call `Connect` first |
| `ProjectNotOpen` | No project open | Call `OpenProject` or `CreateProject` |
| `InvalidParams` | Invalid path or arguments | Use `GetSoftwareTree` / `GetProjectTree` for real paths |
| `NotFound` | Block / device / tag missing | Confirm names with `GetBlocks` / `GetDevices` |
| `CompileError` | Compilation failed | Follow Recipe 10 diagnostic workflow |
| `ExportFailed` | Inconsistent block cannot export | Run `CompileAndDiagnosePlc` first |
| `HardwareCatalogNotFound` | Hardware model not found | Confirm MLFB via `SearchHardwareCatalog` |
| `TiaSessionContention` | Session contention | Do not run MCP server and CLI probes simultaneously |
