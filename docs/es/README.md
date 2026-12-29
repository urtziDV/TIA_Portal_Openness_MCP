# Guía de Documentación (Empieza Aquí)

[English](../README.md) · **Español**

> ¿Solo quieres ponerlo en marcha? Vuelve al [`README.es.md`](../../README.es.md) raíz (o [`README.md`](../../README.md) en inglés) y sigue los pasos de inicio rápido; no necesitas leerlo todo aquí.
> Este índice te dirige al archivo adecuado **según tu rol**.

## Ingeniero — Generación / Parcheo de Proyectos sin Código (Ruta CLI)

1. [`CLI_quickstart.md`](CLI_quickstart.md) — subcomandos `tia gen / patch / compile / doctor` y códigos de salida
2. [`AI_spec_prompt.md`](AI_spec_prompt.md) — prompt para copiar en cualquier IA y generar una especificación lista para `tia gen`
3. Plantillas listas para usar: `../../templates/project-blueprints/` (especificaciones de arranque/paro y motor)

## Conectar un Cliente de IA (Cursor / Claude / VS Code — Ruta MCP)

1. [`installation-and-usage.md`](installation-and-usage.md) — **guía completa paso a paso de instalación, compilación, registro IA y uso (V19/V20/V21)**
2. Pasos de configuración en el `README.es.md` raíz — haz doble clic en `setup-mcp.bat` (`setup-mcp-v20.bat` / `setup-mcp-v19.bat`) para registrar clientes automáticamente
3. [`overview-and-usage.md`](overview-and-usage.md) — rutas de configuración de clientes, configuración manual y preguntas frecuentes
4. [`../mcp-ide-and-tool-visibility.md`](../mcp-ide-and-tool-visibility.md) — por qué un IDE puede mostrar menos herramientas (caché/límites del cliente o modo ligero, no un paquete recortado)

## Agente de IA que Controla Este MCP / Redacción de Especificaciones

1. `../../tools/tiaportal-mcp/skill/SKILL.md` — **especificación principal** (niveles de herramientas, trampas de parámetros, límites LAD/SCL)
2. [`../scl-instruction-library.md`](../scl-instruction-library.md) / [`../lad-instruction-library.md`](../lad-instruction-library.md) — bibliotecas de referencia de instrucciones
3. [`full-project-generation-runbook.md`](full-project-generation-runbook.md) — flujo manual paso a paso (prioriza `ScaffoldProject`; usa esta guía para depurar)
4. [`../hmi-plc-tag-binding-and-addressing.md`](../hmi-plc-tag-binding-and-addressing.md) / [`../hmi-connection-driver-matrix.md`](../hmi-connection-driver-matrix.md) / [`hmi-unified-screen-spec-and-templates.md`](hmi-unified-screen-spec-and-templates.md) — trío de HMI
5. [`online-live-read-guide.md`](online-live-read-guide.md) — monitorización online en vivo de solo lectura

## Control de Versiones, Compilación y Seguridad

- [`version-control-git.md`](version-control-git.md) — integración de proyectos TIA Portal V21+ con Git mediante VCI
- [`build-from-source.md`](build-from-source.md) — compilación desde el código fuente y verificación de checksums SHA-256
- [`safety-and-licensing.md`](safety-and-licensing.md) — seguridad, cumplimiento y licencias

## Resolución de Problemas

1. Ejecuta `tia.cmd doctor` (`--fix` añade el grupo de usuarios de Windows para Openness)
2. [`../../manual/es/error-model.md`](../../manual/es/error-model.md) — modelo de errores y metadatos de excepciones
3. [`../../manual/es/openness-limitations.md`](../../manual/es/openness-limitations.md) — qué **no puede** hacer Openness

## Referencia e Índice (consulta según necesidad)

- [`../tool-capability-matrix.md`](../tool-capability-matrix.md) — matriz completa de capacidades de herramientas (instantánea estática; `tools/list` en tiempo de ejecución es la referencia autoritativa)
- [`../../manifest/tools-list.json`](../../manifest/tools-list.json) — instantánea de la lista de herramientas
- [`../basic-plc-template-library.md`](../basic-plc-template-library.md) / [`../plc-network-patterns-expanded.md`](../plc-network-patterns-expanded.md) / [`../optional-reference-materials.md`](../optional-reference-materials.md)
- [`../../manual/es/TIA_NL_INTENT_RECIPES.md`](../../manual/es/TIA_NL_INTENT_RECIPES.md) — recetas de lenguaje natural → secuencia de herramientas
- [`../server-maturity-roadmap.md`](../server-maturity-roadmap.md) / [`../verify-low-barrier-features.md`](../verify-low-barrier-features.md) — hoja de ruta y notas de verificación

> Nota histórica: [`../../manual/es/quickstart.md`](../../manual/es/quickstart.md) se solapa con el `README.es.md` raíz; considera el **`README.es.md` raíz** como la referencia principal.
