# Compilación desde Código Fuente y Verificación de Checksums

[English](../build-from-source.md) · [Español](build-from-source.md)

Este repositorio **no incluye ejecutables ni DLLs precompilados** (`runtime/` y los binarios de OpenSSL están excluidos mediante `.gitignore`). En equipos de ingeniería corporativos, auditar y compilar desde el código fuente elimina los riesgos de ejecutar binarios de terceros.

## Requisitos previos

1. **Windows 10/11 (x64)**
2. **.NET Framework 4.8** (runtime + ensamblados de referencia vía NuGet `Microsoft.NETFramework.ReferenceAssemblies`)
3. **.NET SDK 8.0 o superior** (comprobar con `dotnet --version`)
4. **Siemens TIA Portal V19, V20 o V21** instalado **con el componente Openness**
5. Tu usuario de Windows añadido al grupo local **`Siemens TIA Openness`** (cierra sesión y vuelve a entrar después)

## Comandos de compilación

### Script recomendado (compila y genera manifiesto SHA-256)

```powershell
# Compilación 100% MIT para TIA Portal V21 (por defecto)
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\Build-Server.ps1 -TiaVersion 21

# Compilación 100% MIT para TIA Portal V20 o V19
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\Build-Server.ps1 -TiaVersion 20
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\Build-Server.ps1 -TiaVersion 19
```

La salida se copia a `runtime\v21\` (o `runtime\v20\`) junto con `SHA256SUMS.txt`.

### Módulo opcional LGPL-3.0 (`S7CommPlusDriver`)

Por defecto, `IncludeS7CommPlus` vale `false`, generando una compilación **100% MIT** sin dependencias LGPL-3.0 ni OpenSSL.

Si necesitas lectura simbólica de DB optimizados en S7-1200/1500 (`ReadPlcSymbolsS7Plus`):

1. Obtén binarios verificados de **OpenSSL 3.x x64** (`libcrypto-3-x64.dll` y `libssl-3-x64.dll`, Apache License 2.0) de una fuente de confianza.
2. Colócalos en `tools\tiaportal-mcp\vendor\S7CommPlusDriver\src\S7CommPlusDriver\OpenSSL-dll-x64\`.
3. Compila con:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\Build-Server.ps1 -TiaVersion 21 -IncludeS7CommPlus
```

`S7CommPlusDriver.dll` se compila como un ensamblado independiente enlazado dinámicamente para respetar la licencia LGPL-3.0 (consulta [../../third-party/NOTICE.md](../../third-party/NOTICE.md)).

### Equivalente directo con `dotnet build`

```powershell
# V21 (MIT puro)
dotnet build tools/tiaportal-mcp/src/TiaMcpServer/TiaMcpServer.csproj -c Release -p:IncludeS7CommPlus=false

# V20 (MIT puro)
dotnet build tools/tiaportal-mcp/src/TiaMcpServer/TiaMcpServer.V20.csproj -c Release -p:IncludeS7CommPlus=false

# V19 (MIT puro; requiere PublicAPI local de Portal V19)
dotnet build tools/tiaportal-mcp/src/TiaMcpServer/TiaMcpServer.V19.csproj -c Release -p:IncludeS7CommPlus=false
```

## Verificación de checksums SHA-256

```powershell
Get-Content .\runtime\v21\SHA256SUMS.txt | ForEach-Object {
  $hash, $name = $_ -split '\s+', 2
  $actual = (Get-FileHash -Algorithm SHA256 -Path (Join-Path .\runtime\v21 $name)).Hash.ToLower()
  if ($actual -ne $hash.ToLower()) { throw "HASH MISMATCH: $name" }
  Write-Host "[ OK ] $name"
}
```

## Por qué la CI pública es solo offline y cómo usar un runner propio

Los runners de GitHub no pueden instalar TIA Portal con licencia Siemens (`Siemens.Engineering*.dll`). Por ello:

- **CI pública (`offline-checks.yml`, `validate.yml`)**: ejecuta pruebas unitarias sin dependencias, detección de referencias muertas, higiene cero-chino/cero-binarios, validación JSON y coherencia de versiones.
- **CI en runner propio (`self-hosted-tia-e2e.yml`)**: workflow manual (`workflow_dispatch`) dirigido a runners con etiquetas `[self-hosted, windows, tia-portal]` para compilar y probar con TIA Portal real dentro de tu propia red.
