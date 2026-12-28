# TIA Portal MCP — Recetas de Intenciones en Lenguaje Natural

[English](../TIA_NL_INTENT_RECIPES.md) · **Español**

Este documento mapea intenciones de usuario en lenguaje natural a secuencias deterministas de herramientas MCP.
Cada receta termina con un paso de lectura de verificación (`readback`) y un criterio de éxito claro.

> **Convención de estado**: `verified` = probado en hardware real, `manual-derived` = derivado del conocimiento de la API, `probe-required` = requiere prueba real contra TIA para confirmar.

---

## Índice

1. [Crear un proyecto nuevo y añadir PLC + HMI](#1-crear-un-proyecto-nuevo-y-añadir-plc--hmi)
2. [Abrir un proyecto existente y explorar su estructura](#2-abrir-un-proyecto-existente-y-explorar-su-estructura)
3. [Añadir un dispositivo hardware PROFINET y configurar la red](#3-añadir-un-dispositivo-hardware-profinet-y-configurar-la-red)
4. [Crear un bloque de función PLC (FB) y escribir lógica SCL](#4-crear-un-bloque-de-función-plc-fb-y-escribir-lógica-scl)
5. [Exportar masivamente el programa PLC, modificarlo y reimportarlo](#5-exportar-masivamente-el-programa-plc-modificarlo-y-reimportarlo)
6. [Crear un DB global PLC y una tabla de variables](#6-crear-un-db-global-plc-y-una-tabla-de-variables)
7. [Crear una pantalla HMI WinCC Unified (botones + lámparas + campos IO)](#7-crear-una-pantalla-hmi-wincc-unified-botones--lámparas--campos-io)
8. [Enlazar variables PLC a controles HMI (dinamización)](#8-enlazar-variables-plc-a-controles-hmi-dinamización)
9. [Monitorización online de solo lectura de valores PLC](#9-monitorización-online-de-solo-lectura-de-valores-plc)
10. [Compilar PLC y diagnosticar errores](#10-compilar-plc-y-diagnosticar-errores)
11. [Verificación previa a la publicación (suite offline)](#11-verificación-previa-a-la-publicación-suite-offline)
12. [Inicializar programa PLC desde plantillas del paquete en un proyecto nuevo](#12-inicializar-programa-plc-desde-plantillas-del-paquete-en-un-proyecto-nuevo)
13. [Compilar y descargar programa a la CPU (flujo completo de despliegue)](#13-compilar-y-descargar-programa-a-la-cpu-flujo-completo-de-despliegue)
14. [Depuración online — forzar / escribir valores de variables](#14-depuración-online--forzar--escribir-valores-de-variables)
15. [Actualizar masivamente textos de alarma (importación Excel multilingüe)](#15-actualizar-masivamente-textos-de-alarma-importación-excel-multilingüe)
16. [Configurar una interfaz de servidor OPC UA](#16-configurar-una-interfaz-de-servidor-opc-ua)

---

## 1. Crear un proyecto nuevo y añadir PLC + HMI

**El usuario dice**: «Crea un nuevo proyecto de TIA Portal con una CPU S7-1200 y un panel HMI KTP700»

**Secuencia de herramientas**:
```text
1. Connect
2. CreateProject(directoryPath, projectName)
3. AddDeviceWithFallback(preferredMlfb="", family="S7-1200", deviceName="PLC_1")
4. AddHardwareCatalogDeviceWithProbe(keyword="KTP700 Basic PN", deviceName="HMI_KTP700_1")
5. GetProjectTree                          ← anotar rutas de PLC/HMI
6. ConnectDeviceNodesToProfinetSubnet(firstRootPath="PLC_1", secondRootPath=<nodo HMI del árbol>, subnetName="PN_IE_1")
7. SaveProject
```

**Criterio de éxito**: `GetProjectTree` muestra `PLC_1` y `HMI_KTP700_1` en la misma subred.

**Gestión de fallos**:
- `AddDeviceWithFallback` falla → llama a `SearchHardwareCatalog` para obtener la MLFB exacta y usa `AddDevice`.
- `ConnectDeviceNodesToProfinetSubnet` falla → llama a `GetDeviceItemTree` para inspeccionar rutas de puertos y prueba `EnsureSubnet` + `AttachDeviceNodeToSubnet`.

**Estado**: `manual-derived`

---

## 2. Abrir un proyecto existente y explorar su estructura

**El usuario dice**: «Abre `D:\Projects\MyPlant.ap21` y muéstrame qué contiene»

**Secuencia de herramientas**:
```text
1. Connect
2. OpenProject(path="D:\Projects\MyPlant.ap21")
3. GetProjectTree                          ← vista general
4. GetSoftwareTree(softwarePath="PLC_1")   ← lista de bloques PLC
5. GetHmiProgramInfo(softwarePath="HMI_RT_1")  ← lista de pantallas HMI
```

**Criterio de éxito**: `GetProjectTree` devuelve un árbol no vacío y `GetSoftwareTree` enumera bloques.

**Nota**: `softwarePath` debe proceder de `GetProjectTree`; nunca lo adivines.

**Estado**: `verified`

---

## 3. Añadir un dispositivo hardware PROFINET y configurar la red

**El usuario dice**: «Añade un encoder AFM60A y conéctalo a la red PROFINET de `PLC_1`»

**Secuencia de herramientas**:
```text
1. SearchInstalledGsdDevices(keyword="AFM60A")   ← comprobar que el GSD está instalado
2. AddGsdDeviceWithProbe(keyword="AFM60A", deviceName="ENC_AFM60A_1")
3. GetProjectTree                                 ← leer ruta del dispositivo
4. ConnectDeviceNodesToProfinetSubnet(
     firstRootPath="PLC_1",
     secondRootPath=<ruta puerto IE de ENC_AFM60A_1 en el árbol>
   )
5. SaveProject
```

**Criterio de éxito**: `ConnectDeviceNodesToProfinetSubnet` devuelve `subnetName` y `nodePath` no vacíos.

**Gestión de fallos**: GSD no instalado → importa el GSDML manualmente en TIA Portal y reintenta.

**Estado**: `manual-derived`

---

## 4. Crear un bloque de función PLC (FB) y escribir lógica SCL

**El usuario dice**: «Crea `FB_MotorControl` con entradas `Start`/`Stop` y salida `Motor_On`»

**Secuencia de herramientas**:
```text
1. GetSoftwareTree(softwarePath="PLC_1")   ← confirmar ruta destino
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
     dryRun=true                           ← validar primero
   )
3. PlcBuildAndImport(..., dryRun=false, compileAfter=true)  ← importación real
4. CompileAndDiagnosePlc(softwarePath="PLC_1")
5. GetBlockInfo(softwarePath="PLC_1", blockPath="Program blocks/FB_MotorControl")
```

**Criterio de éxito**: `CompileAndDiagnosePlc` devuelve `errors=0` y `GetBlockInfo` devuelve `IsConsistent=true`.

**Gestión de fallos**: Errores de compilación → `ExportBlock` a un directorio de trabajo → inspeccionar interfaz XML → corregir y volver a ejecutar `PlcBuildAndImport`.

**Estado**: `manual-derived`

---

## 5. Exportar masivamente el programa PLC, modificarlo y reimportarlo

**El usuario dice**: «Exporta todos los bloques de `PLC_1` a `D:\Export`, edítalos y vuélvelos a importar»

**Secuencia de herramientas (exportación)**:
```text
1. CompileAndDiagnosePlc(softwarePath="PLC_1")    ← obligatorio compilar antes de exportar
2. ExportBlocks(softwarePath="PLC_1",
                exportPath="D:\Export",
                regexName="",
                preservePath=true)
```

**Secuencia de herramientas (reimportación tras ediciones)**:
```text
3. ImportPlcProgramFromDirectory(
     softwarePath="PLC_1",
     importDirectory="D:\Export",
     compile=true
   )
4. CompileAndDiagnosePlc(softwarePath="PLC_1")
5. SaveProject
```

**Criterio de éxito**: `ImportPlcProgramFromDirectory` informa `importedBlocks > 0` y `errors=0` al compilar.

**Nota**: No cambies `BlockNumber` al editar el XML o TIA creará bloques duplicados.

**Estado**: `manual-derived`

---

## 6. Crear un DB global PLC y una tabla de variables

**El usuario dice**: «Crea `DB_MotorData` con `Start`, `Stop` y `Speed`, más la tabla de variables E/S correspondiente»

**Secuencia de herramientas**:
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

**Criterio de éxito**: Ambas llamadas a `PlcBuildAndImport` tienen éxito y la compilación da `errors=0`.

**Estado**: `manual-derived`

---

## 7. Crear una pantalla HMI WinCC Unified (botones + lámparas + campos IO)

**El usuario dice**: «Crea una pantalla `MotorCtrl` en `HMI_RT_1` con botones de arranque/paro y una lámpara de marcha»

**Secuencia de herramientas**:
```text
1. GetHmiProgramInfo(softwarePath="HMI_RT_1")     ← confirmar HMI Unified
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

**Criterio de éxito**: `GetHmiScreens` contiene `"MotorCtrl"` y `ApplyUnifiedHmiLayout` devuelve `success=true`.

**Estado**: `manual-derived`

---

## 8. Enlazar variables PLC a controles HMI (dinamización)

**El usuario dice**: «Enlaza la lámpara `LMP_Run` de `MotorCtrl` a `DB_MotorData.Start`»

**Secuencia de herramientas**:
```text
1. EnsureUnifiedHmiTag(hmiSoftwarePath="HMI_RT_1", tagTableName="Default tag table",
     tagName="StartPB", hmiDataType="Bool",
     plcName="PLC_1", plcTag="DB_MotorData.Start")
2. EnsureUnifiedHmiDynamization(
     hmiSoftwarePath="HMI_RT_1",
     screenName="MotorCtrl",
     itemName="LMP_Run",
     propertyName="BackgroundColor"     ← o Visible/Text, etc.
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

**Criterio de éxito**: `DescribeHmiScreenItem` muestra la dinamización enlazada en `LMP_Run`.

**Estado**: `probe-required`

---

## 9. Monitorización online de solo lectura de valores PLC

**El usuario dice**: «Lee el valor actual de `DB_MotorData.Speed` en `PLC_1`»

**Secuencia de herramientas**:
```text
1. PlanOnlineReadOnlyMonitoring(softwarePath="PLC_1", tags=["DB_MotorData.Speed"])
   ← comprobación offline previa de rutas válidas
2. ProbePlcMonitorOnlineCapabilities(softwarePath="PLC_1")
   ← sondear forma de la API online
3. GetPlcWatchTables(softwarePath="PLC_1")
   ← localizar la tabla de observación que contiene la variable
4. ReadPlcWatchTableCurrentValuesReadOnly(softwarePath="PLC_1", watchTableName=<tableName>)
```

**Criterio de éxito**: `ReadPlcWatchTableCurrentValuesReadOnly` devuelve un `CurrentValue` no vacío.

**Límite importante**: Solo monitorización de lectura — no escribe valores en el PLC. Para lecturas directas en vivo desde la CPU sin proyecto, usa `ReadPlcLiveValuesS7` o `ReadPlcLiveValuesOpcUa`.

**Estado**: `probe-required`

---

## 10. Compilar PLC y diagnosticar errores

**El usuario dice**: «Compila `PLC_1` y comprueba si hay errores»

**Secuencia de herramientas**:
```text
1. CompileAndDiagnosePlc(softwarePath="PLC_1")
2. Evaluar resultado:
   - errors=0, warnings=0 → listo, SaveProject
   - errors=0, warnings>0 → informar advertencias, preguntar si se corrigen
   - errors>0 →
     a. Leer blockName y message de cada error
     b. ExportBlock(softwarePath="PLC_1", blockPath=<ruta del bloque fallido>, exportPath=<dir trabajo>)
     c. Inspeccionar XML para localizar errores de interfaz o lógica
     d. Corregir con ComposePlcFbBlockXml / BuildPlcGlobalDbXml
     e. ImportBlock(softwarePath="PLC_1", importPath=<archivo corregido>)
     f. Repetir CompileAndDiagnosePlc hasta errors=0
3. SaveProject
```

**Criterio de éxito**: `CompileAndDiagnosePlc` devuelve `errors=0`.

**Estado**: `verified`

---

## 11. Verificación previa a la publicación (suite offline)

**El usuario dice**: «Ejecuta la suite de validación previa a la publicación»

**Secuencia de herramientas**:
```text
1. RunOfflineReleaseValidationSuite(
     workspaceRoot="<repo root>",
     reportDirectory="<report output dir>"
   )
2. BuildReleaseDiagnosticReport(offlineReleaseSuiteJsonPath=<JSON del paso 1>)
3. BuildReleaseRunbook(offlineReleaseSuiteJsonPath=<JSON>)
4. BuildReleaseManifest(offlineReleaseSuiteJsonPath=<JSON>)
5. Revisar elementos aprobados/fallidos, corregir fallos y reejecutar
```

**Criterio de éxito**: Todas las comprobaciones informan `status=pass`.

**Nota**: La suite offline no se conecta a TIA Portal y se ejecuta sin TIA instalado.

**Estado**: `manual-derived`

---

## 12. Inicializar programa PLC desde plantillas del paquete en un proyecto nuevo

**El usuario dice**: «Importa las plantillas PLC estándar en el proyecto nuevo»

**Secuencia de herramientas**:
```text
1. GetSoftwareTree(softwarePath="PLC_1")   ← confirmar estructura del PLC destino
2. Leer templates/plc/plcbuild-json/*.json
3. Para cada plantilla, ejecutar PlcBuildAndImport(
     softwarePath="PLC_1",
     kind="<template kind>",
     json="<campo json serializado de la plantilla>",
     dryRun=true
   )
4. Cuando todos los dry-run pasen, ejecutar dryRun=false en orden: tagtable → udt → globaldb → fc → fb
5. CompileAndDiagnosePlc(softwarePath="PLC_1")
6. SaveProject
```

**Segmentos de llamada LAD**:
```text
Leer templates/plc/lad-recipes/lad_call_recipes.json
Generar XML de segmento de llamada con BuildFlgNetCallXml
Revisar el XML antes de importar mediante ImportBlock o importación compuesta de bloques
```

**Criterio de éxito**: Compilación con `errors=0` y los nombres de bloque de las plantillas aparecen en `GetSoftwareTree`.

**Estado**: `manual-derived`

---

## 13. Compilar y descargar programa a la CPU (flujo completo de despliegue)

**El usuario dice**: «Descarga el programa actualizado a `PLC_1`»

**Secuencia de herramientas**:
```text
1. Connect
2. OpenProject(projectPath)
3. GetOnlineState(softwarePath="PLC_1")         ← comprobar estado de conexión (opcional)
4. CompileSoftware(softwarePath="PLC_1")        ← compilar sin errores
5. CheckDownloadReadiness(softwarePath="PLC_1") ← comprobar red/configuración previamente
   └─ Si Ready=false, inspeccionar Issues y resolver la red primero
6. DownloadToPlc(
     softwarePath="PLC_1",
     keepActualValues=true,          ← conservar valores actuales de DB (opción segura por defecto)
     consistentBlocksOnly=true,
     startAfterDownload=true
   )
7. GetOnlineState(softwarePath="PLC_1")         ← confirmar estado online tras la descarga
8. SaveProject
```

**Criterio de éxito**: `DownloadToPlc` devuelve `State=Success` o `State=Warning` (cero errores), y `GetOnlineState` devuelve `State=Online`.

**Recordatorios de seguridad**:
- La descarga detiene brevemente la CPU — confirma primero la seguridad en planta.
- `keepActualValues=false` restablece irreversiblemente todos los valores actuales de DB; úsalo con precaución.
- Compila siempre sin errores antes de descargar.

**Estado**: `manual-derived`

---

## 14. Depuración online — forzar / escribir valores de variables

**El usuario dice**: «Fuerza `DB1.DBX0.0` a `TRUE` para pruebas»

**Secuencia de herramientas (Forzado — persistente)**:
```text
1. Connect
2. OpenProject(projectPath)
3. GetOnlineState(softwarePath="PLC_1")      ← verificar conexión online
4. SetForceTableEntry(
     softwarePath="PLC_1",
     tableName="Debug_FT",
     address="DB1.DBX0.0",
     forceValue="TRUE"
   )
5. GetPlcForceTables(softwarePath="PLC_1")   ← verificar entrada actualizada
   ← El forzado entra en vigor cuando TIA Portal está online
```

**Secuencia de herramientas (Modificación — escritura puntual)**:
```text
4. SetWatchTableModifyValue(
     softwarePath="PLC_1",
     tableName="Debug_WT",
     address="DB1.DBX0.0",
     modifyValue="TRUE",
     trigger="OnceOnlyAtStart"          ← escribir una vez al inicio del ciclo
   )
```

**Borrar forzados**:
```text
─ Elimina manualmente las entradas de la tabla de forzado en la UI de TIA Portal (no hay API pública para desforzar en ejecución)
─ O bien: DownloadToPlc borra automáticamente los forzados activos
```

**Criterio de éxito**: `SetForceTableEntry` devuelve un mensaje que contiene `"ForceValue set"` y TIA muestra el valor forzado online.

**Recordatorios de seguridad**:
- El forzado anula la lógica del PLC y puede provocar movimientos inesperados de la máquina.
- Fuerza variables relacionadas con seguridad únicamente en entornos simulados o aislados.
- Desconecta o vuelve a descargar al terminar la depuración para eliminar los forzados.

**Estado**: `manual-derived`

---

## 15. Actualizar masivamente textos de alarma (importación Excel multilingüe)

**El usuario dice**: «Importa los textos de alarma bilingües traducidos en TIA Portal»

**Secuencia de herramientas**:
```text
1. Connect
2. OpenProject(projectPath)
3. ExportAlarmTextLists(
     softwarePath="PLC_1",
     exportPath="C:\\Temp\\AlarmTexts_backup.xlsx"
   )                                          ← hacer copia de seguridad primero
4. ImportAlarmTextLists(
     softwarePath="PLC_1",
     importPath="C:\\Work\\AlarmTexts_CN_EN.xlsx"
   )                                          ← importar libro traducido
5. CompileSoftware(softwarePath="PLC_1")      ← validar configuración de alarmas
6. SaveProject
```

**Herramientas complementarias**:
- `ExportAlarmClasses` / `ImportAlarmClasses` — definiciones de clases de alarma (severidad/color)
- `ExportAlarmInstanceTexts` — textos de alarma por instancia (incluyendo `InfoText` y `AlarmClass`)

**Formato Excel**: El XLSX exportado contiene una columna por idioma y el ID/dirección en la primera columna. Edita las columnas de texto directamente y vuelve a importar.

**Criterio de éxito**: `ImportAlarmTextLists` devuelve `State=OK` y la compilación no muestra errores de alarmas.

**Estado**: `manual-derived`

---

## 16. Configurar una interfaz de servidor OPC UA

**El usuario dice**: «Activa el servidor OPC UA en `PLC_1` y exporta la definición de la interfaz»

**Secuencia de herramientas**:
```text
1. Connect
2. OpenProject(projectPath)
3. GetOpcUaConfig(softwarePath="PLC_1")       ← inspeccionar interfaces existentes
4. SetOpcUaInterfaceEnabled(
     softwarePath="PLC_1",
     interfaceName="<nombre ServerInterface>",  ← obtenido del paso 3
     enabled=true,
     interfaceType="ServerInterface"
   )
5. DownloadToPlc(softwarePath="PLC_1")         ← descargar para que el cambio surta efecto
6. ExportOpcUaInterface(
     softwarePath="PLC_1",
     interfaceName="<nombre>",
     exportPath="C:\\Temp\\OpcUa_PLC1.xml"
   )                                           ← exportar XML de interfaz para clientes
7. SaveProject
```

**Importar una interfaz personalizada**:
```text
4. ImportOpcUaInterface(
     softwarePath="PLC_1",
     importPath="C:\\Work\\MyOpcUaInterface.xml",
     interfaceType="ServerInterface"
   )
5. SetOpcUaInterfaceEnabled(softwarePath="PLC_1", interfaceName="MyOpcUaInterface", enabled=true)
6. DownloadToPlc(softwarePath="PLC_1")
```

**Criterio de éxito**: `GetOpcUaConfig` muestra `Enabled=true` y tras la descarga el puerto OPC UA de la CPU (por defecto `4840`) acepta conexiones.

**Estado**: `manual-derived`

---

## Apéndice: Códigos de Error Comunes y Gestión

| Código de error | Significado | Acción |
|---|---|---|
| `NotConnected` | No conectado a TIA Portal | Llama primero a `Connect` |
| `ProjectNotOpen` | Ningún proyecto abierto | Llama a `OpenProject` o `CreateProject` |
| `InvalidParams` | Ruta o argumentos inválidos | Usa `GetSoftwareTree` / `GetProjectTree` para rutas reales |
| `NotFound` | Bloque / dispositivo / variable ausente | Confirma nombres con `GetBlocks` / `GetDevices` |
| `CompileError` | Falló la compilación | Sigue el flujo de diagnóstico de la Receta 10 |
| `ExportFailed` | Bloque inconsistente no exportable | Ejecuta `CompileAndDiagnosePlc` primero |
| `HardwareCatalogNotFound` | Modelo de hardware no encontrado | Confirma la MLFB vía `SearchHardwareCatalog` |
| `TiaSessionContention` | Contención de sesión | No ejecutes simultáneamente el servidor MCP y sondas CLI |
