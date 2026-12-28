# SCL Instruction Library (Neutral Reference)

This document summarizes common S7-1200 / S7-1500 SCL syntax and instruction templates for use with the `PlcBuildAndImport(kind=fc|fb)` DSL or external `.scl` source files imported via `ImportPlcExternalSource` + `GenerateBlocksFromExternalSource`.

All examples use generic syntax and **are not tied to any specific process or equipment name**. Rename tags and adjust ranges when copying into a real project.

## 1. Basic Expressions and Control Flow

```scl
// Assignment and arithmetic
#Out := #A + #B - #C;
#Pct := 100.0 * #Value / #Range;

// Conditional
IF #Enable AND NOT #Fault THEN
    #Run := TRUE;
ELSIF #Pause THEN
    #Run := FALSE;
ELSE
    #Run := FALSE;
END_IF;

// Multi-branch
CASE #Mode OF
    0:  #SP := 0.0;
    1:  #SP := #SP_Manual;
    2:  #SP := #SP_Auto;
ELSE
    #SP := 0.0;
END_CASE;

// Loop
FOR #i := 0 TO 9 DO
    #Sum := #Sum + #Array[#i];
END_FOR;

// While loop
WHILE #Counter < #Preset DO
    #Counter := #Counter + 1;
END_WHILE;
```

## 2. Type Conversion and Scaling

| Purpose | Instruction |
|---|---|
| Int ↔ Real | `INT_TO_REAL`, `REAL_TO_INT` |
| DInt ↔ Real | `DINT_TO_REAL`, `REAL_TO_DINT` |
| Normalize to 0–1 | `NORM_X(MIN, VALUE, MAX)` |
| Scale to engineering units | `SCALE_X(MIN, NORM, MAX)` |
| Clamp / limit | `LIMIT(MN, IN, MX)` |
| Absolute value | `ABS(...)` |

```scl
// Analog scaling (0..27648 -> 0..100.0)
#Norm        := NORM_X(MIN := 0,    VALUE := #RawAI, MAX := 27648);
#Engineering := SCALE_X(MIN := 0.0, VALUE := #Norm,  MAX := 100.0);
#Limited     := LIMIT(MN := 0.0, IN := #Engineering, MX := 100.0);
```

## 3. Edge Detection

```scl
// Instantiate R_TRIG / F_TRIG (declare in Static so state persists)
#RisingStart(CLK := #Cmd_Start);
IF #RisingStart.Q THEN
    #PulseCount := #PulseCount + 1;
END_IF;
```

## 4. Timers (IEC)

```scl
// TON on-delay (instance in FB Static or standalone DB)
#Ton1(IN := #Cmd_Run, PT := T#3S);
#Delayed := #Ton1.Q;

// TOF off-delay
#Tof1(IN := #Cmd_Run, PT := T#1S);

// TP pulse
#Tp1(IN := #Trigger, PT := T#500MS);
```

> Do not create IEC timer instances inside an FC (especially on F-CPUs); declare instances in the **FB Static section** or a **global DB**.

## 5. Counters (IEC)

```scl
#Ctu1(CU := #Cmd_Inc, R := #Cmd_Clear, PV := #Preset);
#Value := #Ctu1.CV;
#Done  := #Ctu1.Q;
```

## 6. `PID_Compact` Call Pattern (interface overview only)

```scl
"PID_Compact_1"(
    Setpoint     := #SP,
    Input        := #PV,
    Output       => #OUT,
    ManualEnable := #Mode_Manual,
    ManualValue  := #ManOut,
    Reset        := #Cmd_Reset
);
```

Key parameters (excerpt):
- `Setpoint` / `Input` required, type `Real`;
- `Output` is the controller output;
- `ManualEnable=TRUE` switches to manual mode;
- `Reset=TRUE` moves to inactive state;
- Read other fields (`Mode`, `PIDStatus`, `Error`) as needed.

## 7. Safe Comparison and Deadband

```scl
// Deadband comparison
#Diff := ABS(#SP - #PV);
IF #Diff <= #Deadband THEN
    #Reached := TRUE;
ELSE
    #Reached := FALSE;
END_IF;

// Three-state comparison
IF #PV > #HighLimit THEN
    #Level := 2;
ELSIF #PV >= #LowLimit THEN
    #Level := 1;
ELSE
    #Level := 0;
END_IF;
```

## 8. Ramp / Rate Limiter (generic template)

```scl
// Maximum change per scan (scan-time dependent)
IF #Target > #Current + #RampUp THEN
    #Current := #Current + #RampUp;
ELSIF #Target < #Current - #RampDown THEN
    #Current := #Current - #RampDown;
ELSE
    #Current := #Target;
END_IF;
```

## 9. Arrays and FOR Loops

```scl
// Sum
#Sum := 0.0;
FOR #i := 0 TO 9 DO
    #Sum := #Sum + #Buffer[#i];
END_FOR;
#Avg := #Sum / 10.0;

// Maximum
#Max := #Buffer[0];
FOR #i := 1 TO 9 DO
    IF #Buffer[#i] > #Max THEN
        #Max := #Buffer[#i];
    END_IF;
END_FOR;
```

## 10. UDT References

```scl
// Assuming UDT_BasicStatus has Active/Error/Setpoint/Actual
#Item.Active   := #Run;
#Item.Error    := #Fault;
#Item.Setpoint := #SP;
#Item.Actual   := #PV;
```

## 11. String Concatenation (S7-1500 / select S7-1200)

```scl
#Msg := CONCAT(IN1 := 'STEP=', IN2 := DINT_TO_STRING(#Step));
```

## 12. Error Codes and Status Messages (recommended pattern)

```scl
IF #SensorErr THEN
    #ErrorCode := 1001;
    #Status    := 'Sensor lost';
ELSIF #DriveErr THEN
    #ErrorCode := 1002;
    #Status    := 'Drive fault';
ELSE
    #ErrorCode := 0;
    #Status    := 'OK';
END_IF;
```

## 13. DSL Compatibility (`PlcBuildAndImport(kind=fc|fb)`)

The DSL directly supports `assignment`, `if/elsif/else/endif`, `line`, `token`, and `literal`.
For **unsupported** syntax (`FOR`/`WHILE`/`CASE`/`REPEAT`/`EXIT`/`CONTINUE`/`RETURN`), use:

- **External SCL source**: save the complete `.scl` file to disk (UTF-8 + BOM), then call `ImportPlcExternalSource` and `GenerateBlocksFromExternalSource`;
- Or edit in TIA Portal, run `ExportBlock`, and re-import via `ImportBlock`.
