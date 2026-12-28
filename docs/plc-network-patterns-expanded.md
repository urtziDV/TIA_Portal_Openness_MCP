# PLC Program Expansion: Network and Instruction Patterns

Expanding on `docs/basic-plc-template-library.md` and `tools/tiaportal-mcp/skill/SKILL.md` (LAD §9–11, SCL §10), this page covers **common network structures** and **expansion patterns** so blocks built with `PlcBuildAndImport` / `ImportBlock` / external SCL stay structured and maintainable instead of repeating boilerplate.

## 1. LAD: Recommended Network Segmentation

| Network Segment | Typical Content | Instruction Hints |
|---|---|---|
| Enable & interlock | E-stop, mode, permissives | Series contacts → `Coil` / `SCoil` / `RCoil` |
| Analog / limiting | Setpoint, hi/lo limits | `Gt`/`Lt`/`Move`/`Add`/`Sub`/`Mul`/`Div` |
| Timers & edges | Debounce, pulses | Place **TON/TOF/TP** only in **FB.Static** or a **global DB** (see SKILL: avoid FC.Temp on F-CPUs) |
| Comparison chains | Multi-stage thresholds | `Eq`/`Ne`/`Ge`/`Le` combinations + OR-box `O` |
| Type conversions | Integer ↔ Real | `Convert` (`SrcType`/`DestType`) |

**Expansion tip**: Starting from `MCPVerify_FC_LAD*.xml`, duplicate-rename-rebind networks into dedicated responsibilities such as "alarm latch", "runtime hour counter", and "interlock matrix" (one responsibility per network).

## 2. SCL: `PlcBuildAndImport` DSL vs. "Beyond DSL"

- DSL supports: `assignment`, `if`/`else`/`endif`, `line` (free tokens), and `elsif` (**single Bool** condition).
- **Not supported**: `FOR`/`WHILE`/`CASE`, etc. → use **external `.scl` + `ImportPlcExternalSource` + Generate**, or edit in TIA and `ExportBlock`.

**Expansion tip**: Split process logic across multiple focused **FCs** (`FC_AlarmLatch`, `FC_ScaleReal`, `FC_Ramp`, ...), 30–80 lines of SCL each, called sequentially from OB/Main — much easier to compile, review, and download than a single monolithic block.

## 3. Working with External Reference Projects (`reference`)

Open reference projects such as `reference\Siemens Standard Template V5_V21\*.ap21` in TIA Portal and inspect:

- Block usage patterns for `TON`, `CTU`, `MOVE`, `SEL`, `LIMIT`, `NORM_X`, `SCALE_X`;
- Multilingual alarms and Technology Object interface DB structures.

Align **interface DB member naming** with `templates/plc/plcbuild-json/db_hmi_interface.json` to reduce symbol ambiguity when binding HMI tags.

## 4. Existing Blueprint Blocks and Recommended Extensions

| Existing (`templates/plc/plcbuild-json`) | Suggested Extension |
|---|---|
| `fb_timer_counter_demo` | Add **cascaded CTU** counters with presets driven by the HMI DB |
| `fb_step_sequence_demo` | Add **interlock**, timeout, and alarm steps |
| `fc_math_compare_demo` | Add a **Real comparison chain** + deadband `ABS` check (in SCL) |

Concrete JSON extensions depend on the target process; this page establishes **structural and instruction-selection** principles to avoid unmaintainable thousand-line single blocks.
