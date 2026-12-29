# CLI `tia` — Inicio Rápido en 5 Minutos

[English](../CLI_quickstart.md) · **Español**

A partir de v2.0, el **mismo ejecutable** del paquete funciona tanto como servidor MCP como herramienta de línea de comandos `tia`.
No necesitas cliente MCP ni programación: **cualquier IA redacta una especificación y tú ejecutas un solo comando.**

## Habilitar el comando `tia` (una sola vez)

Un único wrapper universal se encuentra en la raíz del repositorio:

- **`tia.cmd`** (TIA Portal **V19 / V20 / V21**) — resuelve la versión automáticamente en este orden:
  1. Flag explícito `--tia-major-version 19|20|21` (nunca cambia silenciosamente a otra versión si falta)
  2. Variable de entorno `TIA_MAJOR_VERSION`
  3. Extensión del proyecto (`.ap19` / `.ap20` / `.ap21`) pasada como argumento
  4. Motor compilado más alto disponible en el equipo (`V21` -> `V20` -> `V19`)

Dos formas de usarlo:

1. **Llamada directa**: desde la carpeta raíz, ejecuta `tia gen spec.yaml`.
2. **Añadir la carpeta raíz a `PATH`** (recomendado) para poder ejecutar `tia gen ...` desde cualquier directorio.

> `tia.cmd` simplemente reenvía los argumentos al ejecutable del motor correspondiente
> (`runtime\v21\`, `runtime\v20\`, `runtime\v19\` o `bin*\Release\net48\`) y propaga el código de salida.
> También puedes invocar el ejecutable directamente por su ruta completa con el mismo efecto.

---

## Tres Formas de Usarlo (de menor a mayor esfuerzo)

### 1. La más simple: arrastrar y soltar sobre un `.bat`
- Arrastra un `spec.yaml` o `spec.json` sobre **`scripts\generate-project.bat`** para generar un proyecto automáticamente.
- Para conexiones más rápidas: haz doble clic primero en **`scripts\prewarm.bat`** (déjalo abierto); las siguientes ejecuciones se conectarán en ~1 segundo.

### 2. Un solo comando
```text
tia gen  project.yaml            # Construye un proyecto completo desde una especificación
tia gen  project.yaml --dry-run  # Valida la especificación offline sin conectar a TIA ni crear archivos
tia patch changes.yaml           # Fusiona incrementalmente una especificación en un proyecto existente (define projectPath)
tia compile  D:\proj\X.ap21 --plc PLC_1
tia describe D:\proj\X.ap21 --plc PLC_1
tia prewarm                      # Mantiene caliente una instancia sin UI; los comandos siguientes conectan en ~1 s
tia doctor                       # Comprobación de salud: TIA, versión del exe, grupo Openness, host (--fix añade el grupo)
tia config                       # Registra MCP en Claude Desktop/Claude Code/Cursor/VS Code (--lite = 42 herramientas core)
tia schema                       # Imprime la documentación de todos los campos de la especificación
```
Códigos de salida: **0 = éxito, 1 = paso(s) fallido(s), 2 = error** (útil para scripts/CI).
Añade `--json` para obtener salida legible por máquina y permitir que una IA inspeccione los errores y se autocorrija.

### 3. Dejar que una IA genere la especificación
Pega el prompt de `docs/es/AI_spec_prompt.md` + la salida de `tia schema` en cualquier IA,
describe el proyecto que deseas, deja que la IA produzca `spec.yaml` y luego ejecuta la opción 1 o 2.

---

## Cómo es una Especificación (Spec)

Ejemplo mínimo (YAML):
```yaml
projectName: MyLine
plcName: PLC_1
plcFamily: S7-1500
udt:
  - name: UDT_Status
    members:
      - { name: Active, datatype: Bool, commentZhCn: Running }
tagTable:
  - tableName: IO
    tags:
      - { name: Start, dataTypeName: Bool, logicalAddress: "%I0.0" }
compile: true
save: true
```
Ejecuta `tia schema` para ver la lista completa de campos y consulta `templates/project-blueprints/` para plantillas listas para usar (arranque/paro y motor; ambas compilan con 0 errores).
Esas dos plantillas funcionan **de inmediato**: referencian rutas `.scl`/`.s7dcl` usando `__BUNDLE__\...`,
que `tia` resuelve automáticamente a la raíz del paquete. Solo ejecuta `tia gen scaffold_spec_motor.json` sin editar rutas manualmente.
(Funciona desde cualquier directorio de trabajo siempre que `tia` siga dentro del paquete.)

Consejos:
- `tia gen` crea desde cero; `tia patch` modifica un proyecto existente (añade `projectPath: D:\...\X.ap21` a la especificación).
- Establece `width`/`height` de la pantalla HMI a la resolución nativa del panel para evitar recortes.
- Usa direcciones absolutas (`%M..`) en `hmiTags` para una verificación de lectura fiable.
- Se prefiere JSON (inequívoco y más fiable para salida de IA); YAML es cómodo para edición humana.

---

## Preguntas Frecuentes (FAQ)

- **¿Por qué tarda?** El arranque en frío de TIA sin interfaz gráfica en la primera conexión tarda ~10–28 s; tras ejecutar `tia prewarm`, las conexiones bajan a ~1 s. La duración de `CreateProject`/`AddDevice`/`Save` es propia de Openness.
- **¿Caracteres no ASCII corruptos?** La salida está forzada a UTF-8; guarda los archivos `.scl` en UTF-8 con BOM.
- **¿Varias versiones de TIA (V19 / V20 / V21)?** Ejecuta `scripts\Build-Server.ps1` sin parámetros para compilar cada versión instalada en su propia carpeta `runtime\v<ver>\`. El lanzador universal `tia.cmd` elige el motor correcto según `--tia-major-version 19|20|21`, `TIA_MAJOR_VERSION` o la extensión `.ap19`/`.ap20`/`.ap21`, sin mezclar versiones silenciosamente.
- **¿Quieres ver la interfaz gráfica (GUI)?** Añade `--with-ui` para iniciar la UI completa de TIA Portal (más lento).
- **¿Se admiten rutas relativas de proyecto?** Sí: `tia describe/compile/export/import` y `tia patch` resuelven las rutas relativas respecto a tu directorio de trabajo actual (corregido en v2.0; antes se resolvían respecto al directorio del exe y fallaban con `Projects.Open failed`).
- **¿Cómo detengo `tia prewarm`?** Pulsa `Ctrl+C` en su ventana de consola para un cierre ordenado. Si se inició en segundo plano o con doble clic, `tia prewarm --stop` solo cierra la instancia sin UI de TIA; termina manualmente el proceso anfitrión (`TiaMcpServer.exe`) en el Administrador de tareas.
