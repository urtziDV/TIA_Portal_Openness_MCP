# Herramienta TIA Portal Openness — Descripción General y Uso (v2.0)

[English](../overview-and-usage.md) · **Español**

## 1. Qué es esto

Una herramienta de automatización que controla **Siemens TIA Portal**: conectar, crear proyectos, añadir hardware (PLC / HMI WinCC Unified), generar programas PLC (UDTs / DBs globales / tablas de variables / SCL / escalera), generar pantallas y variables HMI, compilar con diagnósticos y guardar — todo controlable mediante un asistente de IA o un solo comando CLI.

Internamente utiliza la API pública oficial de Siemens, **Openness**, compatible con **TIA Portal V20 y V21** (un ejecutable por versión principal).

### ¿Es «solo un servidor MCP»? — No

Desde la versión **v2.0**, el **mismo ejecutable admite dos modos** que comparten el mismo motor:

| Modo | Quién lo usa | Cómo se invoca | Caso de uso típico |
|---|---|---|---|
| **Servidor MCP** | Clientes de IA compatibles con MCP (Cursor / Claude / VS Code...) | Se inicia sin subcomandos; controlado mediante protocolo MCP | Desarrollo conversacional dentro de un IDE |
| **CLI `tia`** | Humanos o **cualquier** IA (no requiere soporte MCP) | Subcomandos como `tia gen spec.yaml` | Creación/parcheo de proyectos en un comando, scripts por lotes, arrastrar y soltar en `.bat`, CI |

> En resumen: **MCP es ideal para conversaciones interactivas; la CLI es ideal para «una especificación, un comando».** Las capacidades son idénticas porque ambos usan el mismo motor.

---

## 2. Inicio Rápido

### Opción A: Usar como servidor MCP (en tu IDE)

Haz doble clic en el **`setup-mcp.bat`** universal en la raíz del repositorio para detectar los motores compilados (V19/V20/V21) y escribir las configuraciones automáticamente. Si tienes varias versiones compiladas en el mismo equipo, ejecuta **`setup-mcp.bat --all`** (o elige `[A]` en el menú) para registrarlas sin conflicto (`tia-portal-v19`, `tia-portal-v20`, `tia-portal-v21`). Ejemplo manual:

```json
{
  "mcpServers": {
    "tia-portal": {
      "command": "C:\\...\\tools\\tiaportal-mcp\\src\\TiaMcpServer\\bin\\Release\\net48\\TiaMcpServer.exe",
      "args": ["--tia-portal-location", "D:\\app\\TIA21\\Portal V21", "--tia-major-version", "21"],
      "env": {}
    }
  }
}
```

Ubicaciones de configuración de clientes:
- **Cursor**: `.cursor/mcp.json` en la raíz del proyecto
- **VS Code** (Copilot / Cline, etc.): `.vscode/mcp.json` en el espacio de trabajo
- **Claude Desktop**: `%APPDATA%\Claude\claude_desktop_config.json`
- **Claude Code**: `claude mcp add` o `~/.claude.json`

Una vez configurado, describe lo que necesitas en el chat (por ejemplo: «Conéctate a TIA Portal y crea un proyecto de arranque/paro con S7-1500 + WinCC Unified»).

### Opción B: Usar como CLI (`tia`)

1. **Habilitar el comando `tia`** (una sola vez): añade el directorio raíz que contiene el `tia.cmd` universal (V19 / V20 / V21) a tu `PATH` (o invoca el ejecutable directamente por su ruta completa).
2. **Ejecutar comandos**:
   ```text
   tia gen   project.yaml              # Construye un proyecto completo desde una especificación
   tia gen   project.yaml --dry-run    # Valida la especificación offline sin conectar a TIA
   tia patch changes.yaml              # Fusiona incrementalmente una especificación en un proyecto existente
   tia compile  D:\proj\X.ap21 --plc PLC_1
   tia describe D:\proj\X.ap21 --plc PLC_1
   tia prewarm                         # Mantiene caliente una instancia sin UI; los comandos siguientes conectan en ~1 s
   tia schema                          # Imprime la documentación de todos los campos de la especificación
   ```
   Códigos de salida: **0 = éxito / 1 = paso(s) fallido(s) / 2 = error**; añade `--json` para salida legible por máquina.

### Opción C: Arrastrar y soltar (`.bat`)

Arrastra un `spec.yaml` o `spec.json` sobre **`scripts\generate-project.bat`** para generar un proyecto. Para un arranque más rápido, haz doble clic primero en **`scripts\prewarm.bat`**.

---

## 3. Cómo es una Especificación (Spec)

Un documento YAML (o JSON) describe tu proyecto tanto para `tia gen` / `tia patch` como para `ScaffoldProject` en MCP:

```yaml
projectName: MyLine          # obligatorio
plcName: PLC_1
plcFamily: S7-1500
hmiName: HMI_1               # omitir para saltar HMI
udt:
  - name: UDT_Status
    members:
      - { name: Active, datatype: Bool, commentZhCn: Running }
tagTable:
  - tableName: IO
    tags:
      - { name: Start, dataTypeName: Bool, logicalAddress: "%I0.0" }
sclSourceFiles:              # usa fuentes externas .scl para FBs/FCs con lógica/expresiones
  - D:\blocks\FB_Latch.scl
hmiScreens:
  - { screenName: Main, width: 800, height: 480, designJson: { ... } }
compile: true
save: true
```

- Referencia completa de campos: `tia schema`
- **Plantillas listas para usar**: `templates/project-blueprints/` (arranque/paro y motor; ambas compilan con 0 errores). `tia` resuelve automáticamente las rutas `__BUNDLE__`, así que puedes ejecutar `tia gen scaffold_spec_motor.json` directamente.
- Deja que cualquier IA escriba tu especificación: consulta [`AI_spec_prompt.md`](AI_spec_prompt.md).

---

## 4. Qué Puede Construir

- **Hardware**: PLC (S7-1200 / S7-1500) + HMI WinCC Unified opcional, con configuración automática de la conexión HMI↔PLC
- **Programa PLC**: UDTs, DBs globales, tablas de variables PLC, bloques SCL (fuentes externas), lógica ladder (formato de texto S7DCL)
- **HMI**: pantallas WinCC Unified (dimensionadas a la resolución nativa del panel), variables, enlaces y dinamizaciones
- **Diagnósticos de compilación / guardado**: además de importación/exportación, estado online, textos de alarmas, OPC UA y otras herramientas MCP

---

## 5. Preguntas Frecuentes (FAQ)

- **¿Por qué tarda?** El arranque en frío de TIA sin UI en la primera conexión tarda ~10–28 s; ejecuta `tia prewarm` (o `scripts\prewarm.bat`) para reducir las siguientes conexiones a ~1 s. Las duraciones de `CreateProject / AddDevice / Save` son propias de Openness.
- **¿Varias versiones de TIA (V19 / V20 / V21)?** `scripts\Build-Server.ps1` autodetecta y compila cada versión instalada en su propia carpeta `runtime\v<ver>\`. `tia.cmd` elige el motor correcto mediante `--tia-major-version 19|20|21`, `TIA_MAJOR_VERSION` o la extensión `.ap19`/`.ap20`/`.ap21`; `setup-mcp.bat --all` registra todas las versiones a la vez como `tia-portal-vXX` sin conflicto.
- **¿Quieres ver la interfaz gráfica (GUI)?** Añade `--with-ui` (en `args` de MCP o tras los comandos CLI) para iniciar la UI completa de TIA Portal (más lento).
- **¿Caracteres no ASCII corruptos?** La salida está forzada a UTF-8; guarda los archivos `.scl` en UTF-8 con **BOM**.
- **¿Rutas relativas de proyecto?** La CLI resuelve las rutas de proyecto relativas a tu directorio de trabajo actual.
- **¿Pantalla HMI recortada o mal escalada?** Ajusta `width`/`height` a la resolución nativa del panel (p. ej., 800×480 / 1280×800).
- **¿Falló la verificación de `hmiTags`?** Prefiere direcciones absolutas (`%M..` / `%DB..`) para una lectura fiable.

---

## 6. Lectura Adicional

- [`CLI_quickstart.md`](CLI_quickstart.md) — guía de 5 minutos para la CLI `tia`
- [`AI_spec_prompt.md`](AI_spec_prompt.md) — prompt para que cualquier IA genere especificaciones
- `../../tools/tiaportal-mcp/skill/SKILL.md` — referencia completa de capacidades y recetas para agentes de IA
- [`../../README.es.md`](../../README.es.md) — visión general, requisitos previos y estructura de directorios
