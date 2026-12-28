# HMI Connection Driver Matrix

## 0. Prerequisite: Classic Panels vs. WinCC Unified (capability boundary — read before selecting a panel)

**Full end-to-end HMI automation (connection + tag binding + screens) in this MCP server applies only to WinCC Unified panels.**

| Panel Type | Connection Creation | Tag Binding | Screen Generation | Verdict |
|---|---|---|---|---|
| **WinCC Unified** (e.g., MTP700 Unified Basic `6AV2 123-3GB32-0AW0`) | Yes: `EnsureUnifiedHmiConnection` | Yes: `EnsureUnifiedHmiTag` (V21 integrated connections support PLC symbol binding; V20 uses absolute addresses) | Yes: `ApplyUnifiedHmiScreenDesignJson` | **Fully automatable end-to-end** |
| **Classic / Basic / Comfort Panels** (KTP Basic, TP/KTP Comfort) | V21: Yes via `EnsureUnifiedHmiConnection` (hardware-level interface; both devices must share a subnet). V20: No (create manually in TIA UI) | Partial: XML import accepts absolute addresses only (symbolic `ControllerTag` rejected by Openness) | No: screen XML import is fragile (`IOField.set_Visible`, `PropertyComposition.Create`, etc. rejected) | **Not fully automatable**; manual GUI connection / template import required |

> **Hard rule for caller models**: Unless the user explicitly requires a classic panel, **choose a WinCC Unified panel during `AddDevice`** whenever automated HMI generation is requested. Classic panels only support absolute-address tag import and require setting the start screen in the TIA Portal UI.
> When a classic panel is required: on TIA V21, connect both devices to the same subnet first and then call `EnsureUnifiedHmiConnection`; on TIA V20, drag the connection manually in TIA Network View (~15 seconds). Tags can be imported via **absolute-address** XML (see `hmi-plc-tag-binding-and-addressing.md`).

---

This document specifies the **`CommunicationDriver`** values used by `EnsureUnifiedHmiConnection` and manual HMI connections in TIA Portal. A mismatched driver causes an entire column of red HMI tags, missing runtime values, or a "not connected" status.

## Selection Rules

| PLC CPU Family | Typical Order-Number Prefix | CommunicationDriver (contains substring) |
|---|---|---|
| S7-1500 | `6ES7 5xx-...` | `SIMATIC S7 1500` |
| S7-1200 | `6ES7 21x-...` | `SIMATIC S7 1200` |
| S7-300 | `6ES7 31x-...` | `SIMATIC S7 300/400` |
| S7-400 | `6ES7 41x-...` | `SIMATIC S7 300/400` |
| SIMATIC ET 200SP CPU | `6ES7 51x-...` | `SIMATIC S7 1500` |
| SoftPLC / S7-PLCSIM Adv. | (simulated target) | `SIMATIC S7 1500` or `SIMATIC S7 1200` (matching the simulated CPU type) |

Matching logic: the MCP implementation infers the PLC family from the order number inside the device `TypeIdentifier`. **Note**: TIA catalog order numbers often contain spaces (e.g., `6ES7 211-1BE40-0XB0`). Older builds that only matched space-stripped strings like `6ES721...` misclassified the CPU as `UNKNOWN` and left the connection on the default **S7-300/400** driver. `Portal.cs` → `InferUnifiedPlcFamilyFromSoftwarePath` now strips spaces before matching; **rebuild `TiaMcpServer.exe` and replace the binary** if using an older build.

If the driver still defaults to `SIMATIC S7 300/400`, **switch it manually in TIA Portal** and verify with `DescribeObject`.

## Root-Cause Quick Check (S7-1200 showing as 300/400)

| Root Cause | Explanation | Fix |
|---|---|---|
| Spaces in order number | `TypeIdentifier` contains `6ES7 211...` instead of `6ES7211...`, unrecognized by older builds | Upgrade/rebuild MCP executable (see above) |
| Not attached to PN subnet | Affects online reachability and turns tags red (may not change driver display) | Run `ConnectDeviceNodesToProfinetSubnet` or attach manually |
| Locale-specific enum naming | On rare install locales, string write fails | Select driver once manually in TIA |

## Key Parameters

| Field | Rule |
|---|---|
| `Partner` | PLC device name (matching the `Devices` node in `GetProjectTree`, e.g., `PLC_Main`) |
| `Station` | Station containing the CPU (in multi-CPU projects) |
| `Node` | PROFINET interface name, e.g., `PROFINET interface_1` |
| `InitialAddress` | PLC PN port IP, e.g., `192.168.0.1` (for online read) |
| `CommunicationDriver` | See table above |

## Self-Check List

1. `DescribeObject(HmiConnection)` reads back a `CommunicationDriver` name containing the expected substring.
2. HMI and PLC PN ports share the **same subnet** (`ConnectDeviceNodesToProfinetSubnet`).
3. PLC is compiled; the DB referenced by HMI tags exists and is compiled.
4. The HMI interface DB uses **Standard (non-optimized)** access for absolute addressing.

## Common Mismatches

| Symptom | Cause | Action |
|---|---|---|
| All tags red | Driver fell back to `SIMATIC S7 300/400` on a 1200/1500 PLC | Switch `CommunicationDriver` in TIA, save, and re-read |
| Only some tags red | Address out of range / wrong DB number or byte offset | Verify `DBn.DBW/DBD` width and alignment |
| Connection greyed out | `Partner`/`Station`/`Node` incomplete | Re-run `EnsureUnifiedHmiConnection` or complete fields in TIA |
