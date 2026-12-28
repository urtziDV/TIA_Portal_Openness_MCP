# Online Live Value Reading — User Guide (Read-Only, Safe for Running PLCs)

> This guide explains how to **read live PLC tag values online** — for example, checking current axis position, heartbeat counters, or whether an E-stop is active.
> **Strictly read-only**: read only, never writes, never forces, and never changes CPU operating mode — safe for running equipment.
> Audience: TIA Portal engineers who want to inspect live values quickly with AI.

---

## 1. The Principle in One Sentence

The engineering API (TIA Openness) is for editing projects and **cannot read live values**. Live reads use a **runtime channel directly to the CPU**:

```text
                 ┌── S7 protocol (port 102) ──────────┐
                 ├── S7CommPlus + TLS (port 102) ─────┤
 AI / MCP Server ┤── OPC UA (port 4840) ──────────────┼──→ Read live values directly from CPU
                 └── Watch table (addrs) + S7 read ───┘
```

Because of this, **reading live values does not depend on whether the project is open** (see Section 5).

---

## 2. Which Tool Does What

| Tool | What it does | When to use |
|---|---|---|
| **ReadPlcLiveValuesS7** | Fastest. Reads absolute addresses straight from the CPU | You know the address and want speed (tens to hundreds of ms). Default choice |
| **ReadPlcSymbolsS7Plus** | Reads S7-1200/1500 by symbol name (S7CommPlus + TLS, optional build flag `-p:IncludeS7CommPlus=true`) | Reading **optimized DBs / instance DBs** without enabling PUT/GET or changing block access |
| **ReadPlcLiveValuesOpcUa** | Reads by OPC UA NodeId | Reading by symbol name, structs, or arrays |
| **MonitorWatchTableLiveS7** | Reads every point defined in a TIA watch table | You already have a watch table and want to snapshot the entire table |
| **ProbeS7CpuIdentity** | Connects briefly to read CPU model/serial number | Confirming an IP points to the intended PLC before reading |
| **TraceTagCause** | Offline analysis of why a tag has a given value / what writes to it | Troubleshooting "why is fault code = 1?" causality questions |

> Note: `ReadPlcWatchTableCurrentValuesReadOnly` uses Openness to read watch-table entry definitions (address/name/format); it **cannot read live runtime values** — use S7 or OPC UA above for live values.

---

## 3. Address Syntax

### S7 Absolute Addresses (`ReadPlcLiveValuesS7`)

| Syntax | Meaning |
|---|---|
| `M0.0` | Memory bit M0.0 (`Bool`) |
| `MW12` / `MD14` | Memory word / double word |
| `DB10.DBX8.1` | DB10 byte 8 bit 1 (`Bool`) |
| `DB10.DBD4:DINT` | DB10 offset 4 double word interpreted as **signed** `DInt` |
| `DB10.DBD0:REAL` | DB10 offset 0 double word interpreted as **floating-point** `Real` |
| `IW76` / `QW72` | Input word / output word |

The `:TYPE` suffix is optional: `REAL` (float), `DINT`/`INT`/`SINT` (signed), `DWORD`/`WORD`/`BYTE` (unsigned). When omitted, reads default to unsigned according to address width.

### Symbol Names (`ReadPlcSymbolsS7Plus`)

| Syntax | Meaning |
|---|---|
| `DB_Motor.Speed` | Member of a global DB or instance DB, read by name |
| `"DB_Motor".Speed` | Same, quoted form also accepted |
| `DB_Motor.Axis` | When pointing to a struct or array, reads all child members |
| `prefix: "DB_Motor."` | Lists and reads all browsed symbols under this prefix (default limit 200) |

Each call connects → browses symbols on the CPU → reads the requested symbols → disconnects. Unknown names are returned in `notFound` with close suggestions.
If some succeed and some fail, `data.result = "partial"` and `ok = false`. Values span multiple packets and are not an atomic single-scan snapshot.

### OPC UA NodeId (`ReadPlcLiveValuesOpcUa`)

See Section 6 for what a NodeId is. Two common forms:
- String (no server interface required): `ns=3;s="Data"."DATA"`
- Numeric (auto-assigned by server interface): `ns=4;i=13`

---

## 4. PLC Prerequisites

### S7 Reads (Port 102)
1. CPU Properties → Protection & Security → Connection Mechanisms → **Enable "Permit access with PUT/GET communication from remote partner"**.
2. Any **DB** you read must use **Standard (non-optimized)** access for absolute offsets; optimized DBs have no fixed offsets.
   - DB Properties → uncheck "Optimized block access".
   - **M / I / Q areas have no such restriction** and can be read directly.

### S7CommPlus Symbolic Reads (Port 102)
1. Requires a build compiled with `-p:IncludeS7CommPlus=true` (disabled by default in the pure MIT build).
2. Supports **S7-1200 / S7-1500** (including PLCSIM Advanced in TCP/IP mode) over TLS.
3. Does **not** require PUT/GET or non-optimized DBs — reads optimized DBs and instance DBs directly by name.
4. If the CPU requires a read password, pass `password` (never logged or echoed).
5. Optional `expectIdentityContains` acts as an identity guard: aborts before reading if the CPU identity string does not match. Note that PLCSIM Advanced reports strings like `6ES7 SIM-01500-APLC` rather than a real CPU order number.

### OPC UA Reads (Port 4840)
1. CPU Properties → **OPC UA → Server → Activate OPC UA server**.
2. S7-1200/1500 requires a **SIMATIC OPC UA runtime license** (otherwise it can be configured but will not run).
3. Exposed variables can come from the standard namespace (default) or a custom Server Interface (see Section 6).

---

## 5. Can I Read Values Without Opening the Project?

**Yes — as long as you know the address or NodeId.**

| Method | Works without project? | Notes |
|---|---|---|
| S7 `ReadPlcLiveValuesS7` | Yes | Direct to CPU using absolute addresses; independent of TIA |
| S7CommPlus `ReadPlcSymbolsS7Plus` | Yes | Direct to CPU; browses symbols from the CPU itself |
| OPC UA `ReadPlcLiveValuesOpcUa` | Yes | Direct to CPU using NodeIds; independent of TIA |
| Watch table `MonitorWatchTableLiveS7` | Partial (project needed for addresses) | Uses Openness to fetch watch-table addresses, then reads live via S7 |
| Causality `TraceTagCause` | No (project required) | Exports code blocks for static analysis |

**Key distinction: classic S7 protocol only sees addresses and values, not symbol names.** (S7CommPlus is the exception because S7-1200/1500 exposes its symbol table.)
Names like `Status.HeartBeat` live in the TIA project; classic S7 only knows `%DB10.DBD4`.
- **Reading values** never requires the project;
- **Translating symbol names to addresses** is the only step that needs the project. Once recorded, you can read directly without TIA.

> Tip: Ask your AI to export a symbol ↔ address ↔ NodeId lookup table for frequently monitored tags so you can read them anytime with TIA closed.

---

## 6. What a NodeId Is and Where to Configure It on the PLC

A NodeId is the OPC UA **address of a value**, serving the same role as `%DB10.DBD4` in S7:

```text
ns=4 ; i=13
└┬┘   └┬─┘
namespace  identifier (i=numeric / s=string)
```

On Siemens PLCs, NodeIds come from two sources:

**1. Standard Namespace (no configuration needed)**
Once the OPC UA server is active, every variable automatically has a **string NodeId** equal to its symbol path:
```text
ns=3;s="Data"."DATA"
ns=3;s="DB_Demo"."Status"."HeartBeat"
```

**2. Server Interface (pick variables; numeric NodeIds are auto-assigned)**
Project tree → PLC → **OPC UA communication → Server interfaces → Add new server interface** → drag in the variables to expose. TIA **auto-assigns** numeric NodeIds (e.g., `ns=4;i=13`).

**How to discover actual NodeId values**
- **Browse** the CPU with an OPC UA client (**no project required**);
- Or export the server interface XML from TIA Portal and read each node's NodeId.

---

## 7. Example Prompts

**Read current position / speed (fastest, S7)**
> Use `ReadPlcLiveValuesS7` to read `DB10.DBD4:DINT`, `DB10.DBD12:DINT`, and `DB10.DBX8.1` from `192.0.2.10`.

**Read an entire watch table (S7)**
> Use `MonitorWatchTableLiveS7` to read `WatchTable_1` on `PLC_1` at IP `192.0.2.10`.

**Read exposed data over OPC UA**
> Use `ReadPlcLiveValuesOpcUa` to read `ns=4;i=13` from `opc.tcp://192.0.2.10:4840`.

**Troubleshoot "why is fault code = 1?"**
> Use `TraceTagCause` on `"FaultCode"` in `PLC_1` to find the writing networks and gating conditions, then call `ReadPlcLiveValuesS7` on those conditions to see which one is currently `True`.

---

## 8. Safety Guarantees (Why It Is Safe on Running Equipment)

- The read tools call **read-only services only**: S7 `ReadArea`/`GetCpuInfo` and OPC UA `Read`. They **never** call `WriteArea`, write, force, or start/stop the CPU.
- Responses include `safety: { readOnly: true, writesValues: false, usesForce: false, changesCpuMode: false }`.
- `expectModuleContains` identity guard: pass a model substring (e.g., `1211C`) to verify the CPU identity before reading and abort on mismatch.
- Verified on real hardware (CPU 1211C): reads M/I/Q, non-optimized DBs, and OPC UA nodes with **zero value or operating-mode changes**.

---

## 9. Performance Notes

- **S7**: tens to hundreds of ms per round trip — fastest option for frequent checks.
- **OPC UA**: sessions are **cached and reused per endpoint** — first connect takes ~1.7 s, subsequent reads take ~150–220 ms.
- **Heartbeat counters** changing between reads is expected (they increment every scan).
- Browsing/reading via OPC UA needs no extra client license beyond the CPU's OPC UA server license.

---

## 10. Troubleshooting

| Symptom | Cause / Fix |
|---|---|
| Cannot connect S7 (port 102) | PUT/GET not enabled; IP/subnet unreachable; firewall blocking port 102 |
| S7 DB read says "Address out of range" | DB does not exist, DB is optimized (switch to Standard), or offset out of range |
| S7 returns garbled/wrong numbers | Wrong type suffix: use `:DINT/:INT` for signed ints, `:REAL` for floats |
| Cannot connect OPC UA (port 4840) | OPC UA server not activated, or OPC UA runtime license missing |
| OPC UA node returns "Bad status" | Wrong NodeId, or tag not exposed via interface/standard namespace |
| Watch table returns 0 rows | Table is empty, or project is not open (address lookup requires Openness) |
| Identity guard aborts | CPU model does not match `expectModuleContains` — verify target IP |

---

## Appendix: Cross-Check Against TIA Watch Table

On real hardware, three channels were cross-checked against TIA Portal's live watch table/DB view and matched:

- Byte-for-byte test array reads matched TIA Portal across channels. Rapidly incrementing counters differ slightly due to sampling instant.

> See [`openness-limitations.md`](../manual/openness-limitations.md) for Openness capability boundaries.
