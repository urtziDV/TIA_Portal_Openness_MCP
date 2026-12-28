# Poner Proyectos de TIA Portal en Git — Guía de Version Control Interface (VCI)

[English](../version-control-git.md) · **Español**

> Aplica a: TIA Portal **V21 y posteriores** (VCI se introdujo en V21). V20 y anteriores no exponen esta API.

Los proyectos de TIA Portal son archivos binarios que Git no puede comparar (`diff`), por lo que el «control de versiones» históricamente consistía en guardar montones de carpetas con fecha.
La interfaz Version Control Interface (VCI) de V21 resuelve esto: un **workspace** es un directorio normal que contiene un archivo de texto (`.xml` / SimaticML) por objeto — comparable, commiteable y revisable.

Este MCP envuelve el ciclo completo en unos pocos comandos **sin necesidad de hacer clics en la interfaz de TIA Portal**.

---

## Inicio Rápido en 30 Segundos

Dile a tu IA:

```text
Pon el proyecto actual en Git usando el workspace D:\repos\my-plc
```

La IA llama a:

```text
CreateVersionControlWorkspace(workspaceName="git", folderPath="D:\repos\my-plc")
ConnectProjectToWorkspace(dryRun=false)          ← conecta automáticamente todo el proyecto; sin clics manuales
SyncVersionControlWorkspace(direction="ProjectToWorkspace", dryRun=false)
```

Luego, dentro de esa carpeta:

```bash
git init && git add -A && git commit -m "PLC program baseline"
```

**Listo.** Cada vez que cambien bloques, pregunta cuáles cambiaron:

```text
GetVersionControlStatus(changedOnly=true)
→ A3_4_Hoist | Unequal | ...
```

Exporta y haz commit:

```text
SyncVersionControlWorkspace(direction="ProjectToWorkspace", dryRun=false)
git add -A && git commit -m "Fix hoist speed distribution"
```

---

## Herramientas Disponibles

| Herramienta | Propósito | Nivel |
|---|---|---|
| `CreateVersionControlWorkspace` | Crea un workspace que apunta a una carpeta (**recomendado: tu árbol de trabajo Git**) | Standard |
| `ConnectProjectToWorkspace` | **Inscripción automática de todo el proyecto**: recorre el árbol y conecta todos los objetos compatibles | Standard |
| `GetVersionControlWorkspaces` | Lista los workspaces (nombre, ruta en disco, número de objetos conectados) | Standard |
| `GetVersionControlStatus` | **Comparación por objeto**: qué bloques difieren de los archivos de texto (alimenta el changelog) | Standard |
| `SyncVersionControlWorkspace` `direction=ProjectToWorkspace` | Proyecto → texto (**exportar antes de hacer commit**) | Standard |
| `SyncVersionControlWorkspace` `direction=WorkspaceToProject` | Texto → proyecto (**restaurar; sobrescribe bloques en el proyecto**) | Write-back / Pro |

Las operaciones de escritura usan por defecto `dryRun=true` para previsualizar qué ocurrirá antes de pasar `dryRun=false`.

---

## Cobertura: Qué Gestiona VCI y Qué No Puede

**Compatible:** FC / FB / OB / DB, tablas de variables PLC, tipos de datos PLC (UDTs) — es decir, **toda la parte del programa**.

**No compatible:**
- **Configuración de hardware** (dispositivos, módulos, subredes) — VCI no los soporta (`GetSupportedFileFormats` informa de incompatibilidad). Conserva copias `.ap21` o exportaciones CAx/AML para el hardware.
- **Bloques con protección know-how** — TIA rechaza la exportación:
  `The block is know-how protected. Export is not possible.`
  Estos bloques se listan explícitamente en el resultado y nunca se omiten en silencio.

`ConnectProjectToWorkspace` utiliza una inscripción **de grano grueso primero**: mapea los objetos padre cuando es posible en lugar de dividir más, e informa explícitamente de cada objeto no compatible.

---

## Tres Comportamientos que Debes Conocer

### 1. Compila Después de Editar Antes de Exportar

Los bloques modificados quedan en estado «inconsistente» y TIA rechaza exportarlos:

```text
The block is inconsistent. Compile the block prior to export.
```

- La **detección** no se ve afectada: los cambios aparecen de inmediato incluso antes de guardar.
- La **exportación** requiere compilar primero (en la UI de TIA o vía `CompileSoftware`) y luego sincronizar.

### 2. `Unequal` No Siempre Significa Cambio de Contenido

La comparación no se basa puramente en el contenido. Reescribir un archivo idéntico (p. ej., `git checkout` / `git pull` cambiando marcas de tiempo) puede seguir marcando un objeto como `Unequal`. **Comprueba `git status` para verificar cambios reales antes de hacer commit** y evitar commits vacíos.

### 3. Los Objetos ya Iguales (`Equal`) No Pueden Forzarse a Sincronizar

Llamar a sincronizar sobre un mapeo cuyo estado de comparación es `Equal` es rechazado por TIA:

```text
Synchronize cannot be called on a workspace mapping that has a compare status of equal.
```

Esta herramienta **siempre omite los objetos `Equal`** e informa del recuento de omitidos.

---

## Consejos de Configuración Git para el Workspace

Los archivos exportados están en **UTF-8 con BOM + CRLF** y es habitual tener nombres de bloques no ASCII. Crea `.gitattributes`:

```text
*.xml   text eol=crlf working-tree-encoding=UTF-8
*.s7dcl text eol=crlf working-tree-encoding=UTF-8
*.s7res text eol=crlf working-tree-encoding=UTF-8
```

Ejecuta también `git config core.quotepath false` para que los nombres de bloque no ASCII se muestren con claridad en `git log --stat` en lugar de escapes octales.

---

## ¿Lo Quieres Automatizado? Consulta `tools/vci-watch/`

El repositorio incluye un observador ligero: **cuando un programa cambia y se compila, exporta, actualiza un changelog y ejecuta `git commit` automáticamente.** Usa únicamente herramientas de solo lectura/exportación y ocupa menos de 300 líneas de código.
Consulta [`tools/vci-watch/README.md`](../../tools/vci-watch/README.md).

---

## Cifras de Referencia en un Proyecto Real

Un proyecto de grúa (5 PLCs, proyecto de 159 MB):

| Operación | Recuento / Duración |
|---|---|
| Conexión automática de todo el proyecto | **345 objetos**, ~165 s sin UI (~265 s con GUI de TIA abierta) |
| Comprobación posterior de estado | 3–10 s (~80 s con GUI abierta) |
| Exportación de un solo bloque | ~2 s |
| Tamaño del repositorio de texto | 345 archivos `.xml`, ~22 MB |

2 objetos fallaron al inscribirse y ambos se informaron explícitamente: un bloque inconsistente (necesitaba compilación) y un bloque con protección know-how.
