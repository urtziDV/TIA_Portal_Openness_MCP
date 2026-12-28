# TIA Openness — Límites de Capacidad

[English](../openness-limitations.md) · **Español**

Este documento enumera qué **no puede hacer** la API pública Siemens TIA Openness, basándose en
la inspección estática de `D:\app\TIA21\Portal V21\PublicAPI\V21\net48\*.xml`.

Si una capacidad figura como **NO SOPORTADA**, no intentes añadir una herramienta MCP
que finja realizarla mediante reflexión: no existe una ruta documentada. Estas
operaciones requieren un canal alternativo (servidor OPC UA en la CPU, biblioteca de
comunicación S7 o interacción física con el panel).

> Última verificación: 2026-05-09 contra TIA Portal V21.0 PublicAPI

---

## Operaciones online: qué sí está soportado

| Capacidad | Tipo/Método de API | Herramienta MCP |
|---|---|---|
| Pasar online / offline | `OnlineProvider.GoOnline / GoOffline` | `GoOnline`, `GoOffline` |
| Leer estado de conexión (Offline/Online/Connecting/...) | `OnlineProvider.State` | `GetOnlineState` |
| Descargar proyecto a la CPU (completa) | `DownloadProvider.Download(...)` | `DownloadToPlc` |
| Comprobación previa de disponibilidad para descarga | (sonda personalizada) | `CheckDownloadReadiness` |
| Comparar proyecto offline vs CPU en vivo | `PlcSoftware.CompareToOnline()` | `CompareSoftwareToOnline` |
| Establecer contraseña de acceso a CPU (módulos protegidos) | `OnlinePasswordConfiguration.SetPassword(SecureString)` | parámetro `password` en `GoOnline` y `DownloadToPlc` |
| Leer valores de tabla de observación online | reflexión sobre `PlcWatchTableEntry` | `ReadPlcWatchTableCurrentValuesReadOnly` |
| Editar valores de modificación de tabla de observación (definición offline) | `PlcWatchTableEntry.ModifyValue` | `SetWatchTableModifyValue` |
| Editar valores de tabla de forzado (definición offline) | `PlcForceTableEntry.ForceValue` | `SetForceTableEntry` |

> Nota sobre Observación/Forzado: TIA Openness expone la **definición de la tabla**, pero ningún
> método documentado para «enviar modificación ahora» o «aplicar forzado ahora» como comando
> discreto en tiempo de ejecución. Los valores se hacen efectivos cuando TIA Portal está online y
> se dispara la condición de la tabla. Si necesitas escritura precisa en tiempo de ejecución, usa OPC UA.

---

## Operaciones online: NO soportadas vía Openness

Fueron investigadas y **no están presentes** en los XML de PublicAPI V21:

| Capacidad | Qué se buscó | Alternativa |
|---|---|---|
| **Leer modo operativo de la CPU (RUN/STOP/STARTUP)** | `CpuOperatingState`, `OperatingMode`, `RequestStateChange` — no encontrados | Cliente OPC UA o lectura del panel físico |
| **Cambiar modo operativo de la CPU (Run/Stop)** | `Run()`, `Stop()`, `RequestStateChange()` en proveedores online — no encontrados | Cliente OPC UA; manual en la UI de TIA Portal |
| **Borrar todos los forzados / desforzar** | `ClearForces`, `Unforce`, `RemoveForce` — no encontrados | Eliminar entradas de la tabla de forzado en el proyecto y descargar |
| **Leer búfer de diagnóstico / fallos** | `DiagnosticBuffer`, `FaultBuffer`, `DiagnosticEntry` — no encontrados en ningún XML | Espacio de nombres `Server` de OPC UA o solicitud SZL S7 |
| **Descarga selectiva por bloque** | `DownloadSelectionConfiguration` existe, pero sin API de filtrado documentada | Usar `DownloadToPlc` completo; sondear por reflexión es frágil |

Si el usuario solicita cualquiera de estas operaciones, el servidor MCP debe rechazarla educadamente
apuntando a este documento, **no** fallar en silencio ni devolver un «éxito» engañoso. No implementes
stubs basados en reflexión que aparenten funcionar.

---

## Operaciones de hardware: NO soportadas

| Capacidad | Estado |
|---|---|
| Leer remotamente el estado de LEDs de diagnóstico de la CPU | No expuesto |
| Leer estado de salud de módulos por slot (online) | No expuesto |
| Identificar nodos PROFINET online desde un escaneo de descubrimiento | Limitado; solo lo presente en la config de hardware del proyecto |

---

## Cuándo sugerir OPC UA en su lugar

La API TIA Openness es fundamentalmente una API de **ingeniería / modificación de proyectos**.
Modela «el proyecto que estoy editando en TIA Portal», no «la CPU ejecutándose ahora mismo».
Cuando un usuario pida datos en tiempo de ejecución (valor actual de una variable, estado RUN,
alarmas, historial de diagnóstico), redirígelo a:

1. Activar el servidor OPC UA de la CPU (herramienta MCP `SetOpcUaInterfaceEnabled`)
2. Conectar con un cliente OPC UA (componente separado, no este servidor MCP)

Esta frontera es intencionada: Siemens publica OPC UA como el canal de datos en tiempo de ejecución
y Openness como el canal de ingeniería.

---

## Cómo mantener este documento actualizado

Cuando salga una nueva versión de TIA Portal:

1. Vuelve a ejecutar la inspección estática de la API sobre el nuevo directorio `PublicAPI\V<n>\net48`
2. Compara frente a las listas actuales de «soportado» / «no soportado»
3. Actualiza este archivo antes de anunciar soporte para la nueva versión

Patrones de búsqueda útiles (sobre archivos `*.xml`):

- `OperatingState|OperatingMode|RunStop|RequestStateChange` — modo de CPU
- `ForceValue|ModifyValue|ClearForce|ApplyForce` — forzado/observación
- `CompareToOnline|CompareTo` — APIs de comparación
- `OnlinePassword|SetPassword|OnlineCredentials` — autenticación
- `DiagnosticBuffer|FaultBuffer|DiagnosticEntry` — diagnóstico
- `DownloadSelectionConfiguration|DownloadConfiguration` — configuraciones de descarga
