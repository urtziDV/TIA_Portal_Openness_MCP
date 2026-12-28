# Lectura Online de Valores en Vivo — Guía de Usuario (Solo Lectura, Segura para PLCs en Marcha)

[English](../online-live-read-guide.md) · **Español**

> Esta guía explica cómo **leer valores en vivo de variables PLC en línea** — por ejemplo, consultar la posición actual de un eje, contadores de latido (heartbeat) o si una parada de emergencia está activa.
> **Estrictamente de solo lectura**: solo lee, nunca escribe, nunca fuerza y nunca cambia el modo operativo de la CPU — seguro para equipos en marcha.
> Audiencia: ingenieros de TIA Portal que desean inspeccionar valores en vivo rápidamente con IA.

---

## 1. El Principio en Una Frase

La API de ingeniería (TIA Openness) sirve para editar proyectos y **no puede leer valores en vivo**. Las lecturas en vivo usan un **canal en tiempo de ejecución directamente contra la CPU**:

```text
                 ┌── S7 protocol (port 102) ──────────┐
                 ├── S7CommPlus + TLS (port 102) ─────┤
 AI / MCP Server ┤── OPC UA (port 4840) ──────────────┼──→ Lectura directa de valores en vivo desde la CPU
                 └── Watch table (addrs) + S7 read ───┘
```

Por esta razón, **leer valores en vivo no depende de si el proyecto está abierto** (ver Sección 5).

---

## 2. Qué Herramienta Hace Qué

| Herramienta | Qué hace | Cuándo usarla |
|---|---|---|
| **ReadPlcLiveValuesS7** | La más rápida. Lee direcciones absolutas directamente desde la CPU | Conoces la dirección y buscas rapidez (decenas a cientos de ms). Opción predeterminada |
| **ReadPlcSymbolsS7Plus** | Lee S7-1200/1500 por nombre simbólico (S7CommPlus + TLS, bandera opcional de compilación `-p:IncludeS7CommPlus=true`) | Leer **DBs optimizados / DBs de instancia** sin habilitar PUT/GET ni cambiar el acceso del bloque |
| **ReadPlcLiveValuesOpcUa** | Lee por NodeId de OPC UA | Leer por nombre simbólico, estructuras o arrays |
| **MonitorWatchTableLiveS7** | Lee todos los puntos definidos en una tabla de observación (watch table) de TIA | Ya tienes una tabla de observación y quieres capturar una instantánea completa |
| **ProbeS7CpuIdentity** | Se conecta brevemente para leer el modelo/número de serie de la CPU | Confirmar que una IP apunta al PLC correcto antes de leer |
| **TraceTagCause** | Análisis offline de por qué una variable tiene un valor dado / qué la escribe | Diagnosticar preguntas causales del tipo «¿por qué el código de fallo = 1?» |

> Nota: `ReadPlcWatchTableCurrentValuesReadOnly` usa Openness para leer las definiciones de las entradas de una tabla de observación (dirección/nombre/formato); **no puede leer valores en vivo en tiempo de ejecución** — usa S7 u OPC UA para valores en vivo.

---

## 3. Sintaxis de Direcciones

### Direcciones Absolutas S7 (`ReadPlcLiveValuesS7`)

| Sintaxis | Significado |
|---|---|
| `M0.0` | Bit de marca M0.0 (`Bool`) |
| `MW12` / `MD14` | Palabra / doble palabra de marca |
| `DB10.DBX8.1` | DB10 byte 8 bit 1 (`Bool`) |
| `DB10.DBD4:DINT` | Doble palabra en desplazamiento 4 de DB10 interpretada como `DInt` **con signo** |
| `DB10.DBD0:REAL` | Doble palabra en desplazamiento 0 de DB10 interpretada como `Real` **de coma flotante** |
| `IW76` / `QW72` | Palabra de entrada / palabra de salida |

El sufijo `:TYPE` es opcional: `REAL` (coma flotante), `DINT`/`INT`/`SINT` (con signo), `DWORD`/`WORD`/`BYTE` (sin signo). Si se omite, se interpreta sin signo según el ancho de la dirección.

### Nombres Simbólicos (`ReadPlcSymbolsS7Plus`)

| Sintaxis | Significado |
|---|---|
| `DB_Motor.Speed` | Miembro de un DB global o DB de instancia, leído por nombre |
| `"DB_Motor".Speed` | Igual, también se acepta entre comillas |
| `DB_Motor.Axis` | Si apunta a una estructura o array, lee todos los miembros hijos |
| `prefix: "DB_Motor."` | Lista y lee todos los símbolos explorados bajo este prefijo (límite por defecto: 200) |

Cada llamada se conecta → explora los símbolos en la CPU → lee los símbolos solicitados → se desconecta. Los nombres desconocidos se devuelven en `notFound` con sugerencias cercanas.
Si unos tienen éxito y otros fallan, `data.result = "partial"` y `ok = false`. Los valores abarcan múltiples paquetes y no constituyen una instantánea atómica de un único ciclo de scan.

### NodeId de OPC UA (`ReadPlcLiveValuesOpcUa`)

Consulta la Sección 6 sobre qué es un NodeId. Hay dos formas habituales:
- Cadena (no requiere interfaz de servidor): `ns=3;s="Data"."DATA"`
- Numérico (asignado automáticamente por la interfaz de servidor): `ns=4;i=13`

---

## 4. Requisitos Previos en el PLC

### Lecturas S7 (Puerto 102)
1. Propiedades de CPU → Protección y seguridad → Mecanismos de conexión → **Habilitar «Permitir acceso vía comunicación PUT/GET desde interlocutor remoto»**.
2. Cualquier **DB** que leas debe usar acceso **Estándar (no optimizado)** para tener desplazamientos absolutos; los DBs optimizados no tienen offsets fijos.
   - Propiedades del DB → desmarcar «Acceso optimizado al bloque».
   - **Las áreas M / I / Q no tienen esta restricción** y pueden leerse directamente.

### Lecturas Simbólicas S7CommPlus (Puerto 102)
1. Requiere una compilación con `-p:IncludeS7CommPlus=true` (desactivado por defecto en la compilación MIT pura).
2. Soporta **S7-1200 / S7-1500** (incluido PLCSIM Advanced en modo TCP/IP) sobre TLS.
3. **No** requiere PUT/GET ni DBs no optimizados: lee DBs optimizados y DBs de instancia directamente por nombre.
4. Si la CPU exige contraseña de lectura, pasa `password` (nunca se registra ni se muestra en eco).
5. El parámetro opcional `expectIdentityContains` actúa como guardia de identidad: aborta antes de leer si la cadena de identidad de la CPU no coincide. Ten en cuenta que PLCSIM Advanced informa cadenas como `6ES7 SIM-01500-APLC` en lugar de una referencia de pedido real.

### Lecturas OPC UA (Puerto 4840)
1. Propiedades de CPU → **OPC UA → Servidor → Activar servidor OPC UA**.
2. S7-1200/1500 requiere una **licencia de runtime SIMATIC OPC UA** (de lo contrario se puede configurar, pero no se ejecutará).
3. Las variables expuestas pueden proceder del espacio de nombres estándar (por defecto) o de una interfaz de servidor personalizada (ver Sección 6).

---

## 5. ¿Puedo Leer Valores Sin Abrir el Proyecto?

**Sí — siempre que conozcas la dirección o el NodeId.**

| Método | ¿Funciona sin proyecto? | Notas |
|---|---|---|
| S7 `ReadPlcLiveValuesS7` | Sí | Directo a la CPU usando direcciones absolutas; independiente de TIA |
| S7CommPlus `ReadPlcSymbolsS7Plus` | Sí | Directo a la CPU; explora símbolos desde la propia CPU |
| OPC UA `ReadPlcLiveValuesOpcUa` | Sí | Directo a la CPU usando NodeIds; independiente de TIA |
| Tabla de observación `MonitorWatchTableLiveS7` | Parcial (necesita proyecto para las direcciones) | Usa Openness para obtener las direcciones de la tabla y luego lee en vivo por S7 |
| Causalidad `TraceTagCause` | No (requiere proyecto) | Exporta bloques de código para análisis estático |

**Distinción clave: el protocolo S7 clásico solo ve direcciones y valores, no nombres simbólicos.** (S7CommPlus es la excepción porque S7-1200/1500 expone su tabla de símbolos.)
Nombres como `Status.HeartBeat` viven en el proyecto TIA; S7 clásico solo conoce `%DB10.DBD4`.
- **Leer valores** nunca requiere el proyecto;
- **Traducir nombres simbólicos a direcciones** es el único paso que necesita el proyecto. Una vez anotados, puedes leer directamente sin TIA.

> Consejo: pide a tu IA que exporte una tabla de correspondencia símbolo ↔ dirección ↔ NodeId para las variables más monitorizadas y así poder leerlas en cualquier momento con TIA cerrado.

---

## 6. Qué es un NodeId y Dónde Configurarlo en el PLC

Un NodeId es la **dirección de un valor** en OPC UA, con la misma función que `%DB10.DBD4` en S7:

```text
ns=4 ; i=13
└┬┘   └┬─┘
espacio de nombres  identificador (i=numérico / s=cadena)
```

En los PLCs de Siemens, los NodeIds proceden de dos orígenes:

**1. Espacio de nombres estándar (no requiere configuración)**
Una vez activado el servidor OPC UA, cada variable tiene automáticamente un **NodeId de cadena** igual a su ruta simbólica:
```text
ns=3;s="Data"."DATA"
ns=3;s="DB_Demo"."Status"."HeartBeat"
```

**2. Interfaz de servidor (seleccionas variables; los NodeIds numéricos se asignan automáticamente)**
Árbol del proyecto → PLC → **Comunicación OPC UA → Interfaces de servidor → Agregar nueva interfaz de servidor** → arrastra las variables a exponer. TIA **asigna automáticamente** NodeIds numéricos (p. ej., `ns=4;i=13`).

**Cómo descubrir los valores reales de NodeId**
- **Explora** la CPU con un cliente OPC UA (**no requiere proyecto**);
- O exporta el XML de la interfaz de servidor desde TIA Portal y lee el NodeId de cada nodo.

---

## 7. Prompts de Ejemplo

**Leer posición / velocidad actual (lo más rápido, S7)**
> Usa `ReadPlcLiveValuesS7` para leer `DB10.DBD4:DINT`, `DB10.DBD12:DINT` y `DB10.DBX8.1` desde `192.0.2.10`.

**Leer una tabla de observación completa (S7)**
> Usa `MonitorWatchTableLiveS7` para leer `WatchTable_1` en `PLC_1` en la IP `192.0.2.10`.

**Leer datos expuestos mediante OPC UA**
> Usa `ReadPlcLiveValuesOpcUa` para leer `ns=4;i=13` desde `opc.tcp://192.0.2.10:4840`.

**Diagnosticar «¿por qué el código de fallo = 1?»**
> Usa `TraceTagCause` sobre `"FaultCode"` en `PLC_1` para encontrar los segmentos que la escriben y sus condiciones de habilitación, y luego llama a `ReadPlcLiveValuesS7` sobre esas condiciones para ver cuál está actualmente en `True`.

---

## 8. Garantías de Seguridad (Por Qué es Seguro en Equipos en Marcha)

- Las herramientas de lectura solo invocan **servicios de solo lectura**: S7 `ReadArea`/`GetCpuInfo` y OPC UA `Read`. **Nunca** llaman a `WriteArea`, escriben, fuerzan ni arrancan/detienen la CPU.
- Las respuestas incluyen `safety: { readOnly: true, writesValues: false, usesForce: false, changesCpuMode: false }`.
- Guardia de identidad `expectModuleContains`: pasa una subcadena del modelo (p. ej., `1211C`) para verificar la identidad de la CPU antes de leer y abortar si no coincide.
- Verificado en hardware real (CPU 1211C): lee áreas M/I/Q, DBs no optimizados y nodos OPC UA con **cero cambios de valor o de modo operativo**.

---

## 9. Notas de Rendimiento

- **S7**: decenas a cientos de ms por ida y vuelta — la opción más rápida para consultas frecuentes.
- **OPC UA**: las sesiones se **almacenan en caché y se reutilizan por endpoint** — la primera conexión tarda ~1,7 s y las siguientes lecturas ~150–220 ms.
- Que los **contadores de heartbeat** cambien entre lecturas es normal (se incrementan en cada ciclo).
- Explorar/leer vía OPC UA no requiere licencia de cliente adicional aparte de la licencia del servidor OPC UA de la CPU.

---

## 10. Resolución de Problemas

| Síntoma | Causa / Solución |
|---|---|
| No conecta S7 (puerto 102) | PUT/GET no habilitado; IP/subred inaccesible; firewall bloqueando puerto 102 |
| La lectura de DB S7 indica «Address out of range» | El DB no existe, el DB está optimizado (cámbialo a Estándar) o el offset está fuera de rango |
| S7 devuelve números corruptos/erróneos | Sufijo de tipo incorrecto: usa `:DINT/:INT` para enteros con signo y `:REAL` para coma flotante |
| No conecta OPC UA (puerto 4840) | Servidor OPC UA no activado o falta licencia runtime de OPC UA |
| El nodo OPC UA devuelve «Bad status» | NodeId incorrecto o variable no expuesta en interfaz/espacio estándar |
| La tabla de observación devuelve 0 filas | La tabla está vacía o el proyecto no está abierto (la búsqueda de direcciones requiere Openness) |
| La guardia de identidad aborta | El modelo de la CPU no coincide con `expectModuleContains` — verifica la IP de destino |

---

## Apéndice: Verificación Cruzada contra Tabla de Observación de TIA

En hardware real se contrastaron tres canales frente a la tabla de observación / vista de DB en vivo de TIA Portal y coincidieron:

- Las lecturas byte a byte del array de prueba coincidieron con TIA Portal en todos los canales. Los contadores que incrementan rápido difieren ligeramente por el instante de muestreo.

> Consulta [`openness-limitations.md`](../../manual/es/openness-limitations.md) para conocer los límites de capacidad de Openness.
