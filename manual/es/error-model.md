# Modelo de Errores y Metadatos de Excepciones

[English](../error-model.md) · **Español**

Este documento estandariza cómo se lanzan los errores en la capa de portal de Siemens y se mapean a respuestas MCP, y dónde se adjuntan los metadatos de excepción para mantener consistencia y observabilidad.

## Principios

- Categorías claras
  - Validación: entrada no válida, recursos ausentes → `PortalErrorCode.InvalidParams` / MCP `InvalidParams`.
  - Estado inválido: la operación no puede continuar debido al estado del proyecto o del elemento (p. ej., bloque/tipo inconsistente) → `PortalErrorCode.InvalidState` / MCP `InvalidParams` con orientación.
  - Fallo de operación: problemas de entorno/E/S/API subyacente → `PortalErrorCode.ExportFailed` (o similar) / MCP `InternalError` con motivo conciso.

- Punto único de decoración
  - No adjuntes `Exception.Data` en línea en cada punto de lanzamiento.
  - Cada método público de la capa de portal (p. ej., `ExportBlock`, `ExportType`) adjunta las claves de contexto estándar en un único bloque `catch` justo antes de relanzar, garantizando metadatos uniformes en todos los fallos:
    - `softwarePath`
    - `blockPath` / `typePath` (según corresponda)
    - `exportPath` (según corresponda)

- Requisito de consistencia (TIA Portal)
  - TIA Portal no exporta bloques ni tipos inconsistentes (`IsConsistent == false`). Las exportaciones de un solo elemento lanzan `InvalidState` con un mensaje claro indicando compilar primero. Las exportaciones masivas omiten los elementos inconsistentes y los notifican en una lista dedicada.

## Patrón en la Capa de Portal

Dentro de los métodos de `src/TiaMcpServer/Siemens/Portal.cs`:

- Lanza una excepción ligera `PortalException` con el `Code` apropiado desde los puntos que detectan el error (validación, no encontrado, estado inválido).
- Usa un único `catch (Exception ex)` por método y canalízalo hacia el patrón canónico de envoltura (ver `ExportBlock`):

```csharp
catch (Exception ex)
{
    var pex = ex as PortalException ?? new PortalException(PortalErrorCode.ExportFailed, "Export failed", null, ex);

    pex.Data["softwarePath"] = softwarePath;
    pex.Data["blockPath"] = blockPath;
    pex.Data["exportPath"] = exportPath;

    _logger?.LogError(pex, "{MethodName} failed for {SoftwarePath} {BlockPath} -> {ExportPath}", softwarePath, blockPath, exportPath);
    throw pex;
}
```

  - Adjunta siempre los metadatos y registra el log dentro de este único bloque; evita bifurcar según el tipo de `ex` o duplicar asignaciones de metadatos en otros lugares.
  - Mantén los archivos C# de la capa de portal codificados en UTF-8 con BOM («UTF-8 signature» en Windows) y saltos de línea CRLF para que las herramientas de Siemens conserven intactos los metadatos.

Esto mantiene la decoración y el registro en un solo lugar, evita código repetido y garantiza contexto coherente incluso en fallos de validación temprana.

## Mapeo a MCP

- Mapea `PortalErrorCode.InvalidParams` e `InvalidState` a MCP `InvalidParams` con mensajes de orientación para el usuario.
- Mapea `PortalErrorCode.ExportFailed` (y similares) a MCP `InternalError`, incluye un `Reason` conciso desde la excepción interna y registra todos los detalles en el log.
- Para `NotFound`, ofrece sugerencias cuando la entrada sea ambigua (p. ej., rutas de bloque de un solo nombre).

## Informes de Exportación Masiva

- Las respuestas para operaciones masivas incluyen tanto los elementos exportados como una lista de elementos inconsistentes (omitidos):
  - `ResponseExportBlocks`: `Items` (exportados), `Inconsistent` (omitidos)
  - `ResponseExportTypes`: `Items` (exportados), `Inconsistent` (omitidos)
- `Meta` contiene los recuentos totales, exportados e inconsistentes.

## Formato

- Los archivos C# de la capa de portal y sus pruebas unitarias deben conservar saltos de línea CRLF de Windows para evitar fallos de análisis durante scripts de despliegue.
- Los documentos Markdown de este repositorio deberían usar también CRLF y UTF-8 con BOM al commitearse desde Windows para evitar las advertencias de «UTF-8 signature» que marcan las herramientas.
