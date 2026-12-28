# Guía de Seguridad Operacional y Licencias

[English](../safety-and-licensing.md) · [Español](safety-and-licensing.md)

## 1. Seguridad Operacional en Dos Niveles (Seguro por defecto)

Controlar TIA Portal con un asistente IA conlleva un riesgo físico real si un error alcanza maquinaria en producción. Este servidor aplica **solo lectura seguro por defecto** en código (tanto en el envoltorio externo de cada herramienta como en `CallTool`).

| Modo | Opciones / Variables de entorno | Escritura en proyecto offline | Descarga / Escritura online en PLC real |
|---|---|---|---|
| **Por defecto (seguro)** | *(ninguna)* | **Bloqueada** | **Bloqueada** |
| **Bloqueo estricto** | `--read-only` / `TIA_MCP_READ_ONLY=1` | **Bloqueada** (anula otras opciones) | **Bloqueada** (anula otras opciones) |
| **Nivel 1 (offline)** | `--allow-write` / `TIA_MCP_ALLOW_WRITE=1` | Permitida | **Bloqueada** |
| **Nivel 2 (PLC real)** | `--allow-plc-download` / `TIA_MCP_ALLOW_PLC_DOWNLOAD=1` | Requiere Nivel 1 para escritura offline | Permitida (`DownloadToPlc`, `GoOnline`, `SetWatchTableModifyValue`, reflexión `allowWrite=true`) |

### Registro de auditoría (`audit.jsonl`)

Todas las llamadas **rechazadas** y todas las llamadas de **escritura** (Niveles 1 y 2) se registran en formato JSON Lines en:

```text
%LOCALAPPDATA%\TiaPortalMcp\audit.jsonl
```

Puedes cambiar la ruta con `--audit-log <ruta>` (o `TIA_MCP_AUDIT_LOG=<ruta>`), o desactivarlo con `--audit-log off`.

Cada línea contiene:
- `timestampUtc`, `tool`, `tier` (`read-only` / `project-write` / `plc-live`), `decision` (`allowed` / `refused`), `outcome` (`ok` / `error` / `refused`), `durationMs`
- `reason` (en rechazos o errores)
- `args`, redactando automáticamente claves sensibles (`password`, `passwd`, `secret`, `token`, `apiKey`, `api_key`, `credential`, `key`) como `***`

### Lista de comprobación de seguridad en planta

- Prueba siempre sobre una **copia** del proyecto (`Guardar como`).
- Nunca actives `--allow-plc-download` frente a maquinaria en producción.
- Mantén `tia config` en modo solo lectura por defecto en estaciones de ingeniería compartidas.
- Revisa `audit.jsonl` después de cada sesión de puesta en marcha.
- Trata toda lógica PLC generada por IA como **código no confiable** hasta compilarla, revisarla y probarla en PLCSIM o en un banco de pruebas.

## 2. Licencias: MIT por defecto vs LGPL-3.0 opcional

El núcleo del repositorio se distribuye bajo **Licencia MIT** ([../../LICENSE](../../LICENSE)).

| Componente | Compilación por defecto (`IncludeS7CommPlus=false`) | Compilación opcional (`IncludeS7CommPlus=true`) |
|---|---|---|
| `TiaMcpServer.exe` | **MIT** | MIT (referencia dinámica al ensamblado LGPL) |
| `Sharp7` (lectura absoluta S7) | MIT / libre de LGPL (NuGet) | Incluido |
| `Workstation.UaClient` (OPC UA) | MIT (NuGet) | Incluido |
| `S7CommPlusDriver.dll` | **No compilado / no incluido** | **GNU LGPL-3.0** (DLL separada) |
| `Zlib.net` (dentro de `S7CommPlusDriver`) | **No compilado / no incluido** | estilo BSD |
| DLLs OpenSSL 3.x x64 | **No requeridas / no incluidas** | Apache License 2.0 (aportadas por el usuario) |

Si redistribuyes un producto propio que active `IncludeS7CommPlus=true`, debes cumplir la **GNU LGPL-3.0** (mantener `S7CommPlusDriver.dll` enlazada dinámicamente y reemplazable, incluir su código fuente en `tools/tiaportal-mcp/vendor/S7CommPlusDriver/`, incluir `third-party/NOTICE.md` y documentar las modificaciones). Usar la **compilación por defecto** evita completamente LGPL-3.0.
