# Prompt para que Cualquier IA Genere una Especificación `tia`

[English](../AI_spec_prompt.md) · **Español**

Pega el prompt siguiente (junto con la salida de `tia schema`) en cualquier modelo de IA (Claude / GPT / Gemini / cualquier otro LLM),
y después describe el proyecto de TIA Portal que deseas en lenguaje natural. La IA producirá un `spec.json` (o `.yaml`),
que guardas y ejecutas con `tia gen <spec>`. **Es un contrato universal: la IA no necesita soporte MCP.**

---

## Prompt (copia todo este bloque)

> Eres un asistente de generación de proyectos de Siemens TIA Portal. Te describiré un proyecto PLC/HMI en lenguaje natural,
> y debes devolver ÚNICAMENTE un documento **JSON estrictamente válido** (sin explicaciones ni texto fuera de bloques de código Markdown)
> para la herramienta CLI `tia gen`. Reglas:
>
> 1. Usa únicamente las claves listadas en [Referencia de Campos] más abajo. No inventes claves nuevas.
> 2. `projectName` es obligatorio. Al crear un proyecto desde cero, omite `projectPath`.
> 3. Sigue exactamente la estructura de objetos para `udt` / `globalDb` / `tagTable` mostrada en [Referencia de Campos].
> 4. Lógica PLC: coloca estructuras y datos simples en `udt`/`globalDb`/`tagTable`; para FBs/FCs con expresiones o algoritmos,
>    usa `sclSourceFiles` para referenciar rutas a archivos fuente `.scl` externos (no intentes codificar lógica SCL en JSON).
> 5. `width`/`height` de las pantallas HMI deben coincidir con la resolución nativa del panel de destino (p. ej., 800×480 / 1280×800).
>    Coloca los elementos en `designJson.items` y usa elementos `Text` independientes para etiquetas (no pongas texto en `Rectangle`).
> 6. Prefiere direcciones absolutas (`%M..` / `%DB..`) en `hmiTags`.
> 7. Omite los campos opcionales sobre los que no estés seguro (deja aplicar los valores por defecto) en lugar de adivinarlos.
>
> [Referencia de Campos]
> <Pega aquí la salida de `tia schema`>
>
> Espera ahora la descripción de mi proyecto.

---

## Flujo de Trabajo

1. Ejecuta `tia schema`, copia la salida y reemplaza `<...>` en el prompt anterior.
2. Envía el prompt completo a tu IA y luego describe tu proyecto (p. ej., «S7-1500 + WinCC Unified, control de arranque/paro
   con estado de marcha/fallo, HMI 800×480 con un botón de arranque, un botón de paro y dos lámparas de estado»).
3. Guarda la salida de la IA como `spec.json`.
4. Ejecuta primero `tia gen spec.json --dry-run` para validar offline; cuando pase, quita `--dry-run` para generar el proyecto.
5. Si la generación falla, pega la salida de `--json` de vuelta a la IA para que corrija la especificación a partir de los errores informados.
