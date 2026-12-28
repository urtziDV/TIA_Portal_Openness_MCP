# Política de Seguridad

[English](SECURITY.md) · [Español](SECURITY.es.md)

## Versiones soportadas

Las correcciones de seguridad se aplican en `master` (TIA Portal V20 / V21) y se publican en la siguiente versión. Las ramas antiguas (`v16`–`v19`) solo reciben correcciones si un mantenedor las adopta.

## Notificación de vulnerabilidades

**No abras un Issue público para problemas de seguridad.**

Utiliza la notificación privada de GitHub:
**Security → Advisories → Report a vulnerability** en este repositorio
(<https://github.com/urtziDV/TIA_Portal_Openness_MCP/security/advisories/new>).

Incluye:

- Descripción del fallo e impacto potencial
- Versión / commit afectado y versión de TIA Portal
- Pasos para reproducirlo con el proyecto de prueba más pequeño posible
- Registros relevantes (sin nombres de equipo, IPs ni identificadores de cliente)

## Modelo de Seguridad Operacional (Dos niveles, seguro por defecto)

Esta herramienta puede modificar proyectos de TIA Portal y — solo si se desbloquea explícitamente — descargar a un PLC real. Para evitar errores accidentales en equipos de ingeniería o en planta:

1. **Por defecto (solo lectura):** se rechazan escrituras de proyecto, compilación, guardado, borrado y operaciones en PLC real.
2. **Nivel 1 (`--allow-write` / `TIA_MCP_ALLOW_WRITE=1`):** habilita únicamente modificaciones en proyectos offline. Las descargas y escrituras online en PLC real siguen bloqueadas.
3. **Nivel 2 (`--allow-plc-download` / `TIA_MCP_ALLOW_PLC_DOWNLOAD=1`):** habilita explícitamente `DownloadToPlc`, `GoOnline`, `SetWatchTableModifyValue` y llamadas reflexivas con `allowWrite=true`. Úsalo solo en bancos de prueba verificados.
4. **Bloqueo estricto (`--read-only` / `TIA_MCP_READ_ONLY=1`):** invalida las opciones anteriores y fuerza solo lectura estricta.
5. **Registro de auditoría:** toda llamada rechazada y toda llamada de escritura queda registrada en `%LOCALAPPDATA%\TiaPortalMcp\audit.jsonl` (configurable con `--audit-log <ruta|off>`), ocultando contraseñas, tokens y claves API.

Nunca ejecutes un agente IA con `--allow-plc-download` sobre maquinaria en producción sin enclavamientos físicos y copia de seguridad verificada.

## Qué está dentro del alcance

- Ejecución arbitraria de código o comandos mediante archivos de especificación, código fuente de bloques o argumentos MCP
- Salto de ruta (*path traversal*) o escritura fuera del directorio previsto en importaciones/exportaciones
- Exposición del transporte HTTP fuera del ámbito local previsto
- Cualquier ruta de solo lectura, `dryRun` o bloqueo por defecto que escriba en un proyecto o en un PLC real
- Filtración de credenciales, contraseñas o claves API en logs o `audit.jsonl`

## Qué está fuera del alcance

- Ataques que requieran acceso previo de administrador interactivo en la máquina
- Vulnerabilidades propias de TIA Portal, Siemens Openness o Windows (notificar a Siemens ProductCERT)
- Uso indebido intencionado tras activar explícitamente `--allow-plc-download` en producción

## Licencias y cadena de suministro

- Este repositorio **no distribuye ejecutables precompilados** ni código de control de licencias. Compila desde fuente con `scripts\Build-Server.ps1` y verifica `SHA256SUMS.txt`.
- La compilación predeterminada es **100% MIT**. El módulo opcional `S7CommPlusDriver` (LGPL-3.0) está excluido salvo que se compile con `-p:IncludeS7CommPlus=true`. Consulta [third-party/NOTICE.md](third-party/NOTICE.md).
