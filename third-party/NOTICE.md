# Third-Party Notices / Avisos de terceros

## English

### Default build vs. optional S7CommPlusDriver

Since our hardening update, the optional **`S7CommPlusDriver`** (GNU LGPL v3) live-symbol driver is **disabled by default** (`-p:IncludeS7CommPlus=false`, pure MIT build). No LGPL binaries and no OpenSSL DLLs are bundled in the default build or committed in git.

When you explicitly opt in with **`-p:IncludeS7CommPlus=true`**, the engine references `S7CommPlusDriver.dll` as a **separate file** (not merged into the engine executable) so it can be replaced by the user, and loads OpenSSL 3.x x64 runtime DLLs supplied by the user.

| Component | Files (only when `-p:IncludeS7CommPlus=true`) | License | Upstream |
|---|---|---|---|
| S7CommPlusDriver | `S7CommPlusDriver.dll` | GNU LGPL v3 (`LGPL-3.0.txt`, referencing GNU GPL v3 in `GPL-3.0.txt`) | https://github.com/thomas-v2/S7CommPlusDriver |
| Zlib.net (bundled in S7CommPlusDriver) | Compiled into `S7CommPlusDriver.dll` | BSD-style (`Zlib.net-BSD.txt`) | ComponentAce |
| OpenSSL 3.x x64 | `libcrypto-3-x64.dll`, `libssl-3-x64.dll` (user-supplied; no longer committed in git) | Apache License 2.0 (`OpenSSL-Apache-2.0.txt`) | https://www.openssl.org/ |

#### Source code (LGPL v3 §4(d) / GPL v3 §6)

The complete corresponding source code for `S7CommPlusDriver` (the exact version built when `-p:IncludeS7CommPlus=true`) is located in this repository under `tools/tiaportal-mcp/vendor/S7CommPlusDriver/`. You may modify that library, rebuild it with `S7CommPlusLib.csproj`, and replace `S7CommPlusDriver.dll`; the engine loads it as an ordinary separately referenced assembly at run time.

#### Modifications (LGPL v3 §2)

`S7CommPlusDriver` differs from upstream in the following places (marked in source with the modification comments referencing `TiaMcpServer`):

- **2026-10-18** `src/S7CommPlusDriver/Net/S7Client.cs`: Added an exception guard to the receive thread `RunThread` so exceptions thrown by malformed or truncated packets on the background thread no longer terminate the host process; instead, an error code is recorded and the receive loop stops.
- **2026-11-02** `src/S7CommPlusDriver/Net/S7Client.cs`: Marked the receive-loop stop flag `volatile`; `Disconnect` waits at most 3 seconds for the receive thread (previously unbounded); added `Abort()` to force-disconnect immediately without waiting for the receive thread or sending packets.
- **2026-11-02** `src/S7CommPlusDriver/S7CommPlusConnection.cs`: Added `Abort()`, forwarding to `S7Client.Abort()`.

---

## Español

### Compilación predeterminada frente a S7CommPlusDriver opcional

Desde nuestra actualización de endurecimiento de seguridad, el controlador opcional de lectura de símbolos en vivo **`S7CommPlusDriver`** (GNU LGPL v3) está **deshabilitado por defecto** (`-p:IncludeS7CommPlus=false`, compilación MIT pura). La compilación predeterminada y el repositorio git no incluyen binarios LGPL ni DLL de OpenSSL.

Cuando se habilita explícitamente con **`-p:IncludeS7CommPlus=true`**, el motor referencia `S7CommPlusDriver.dll` como un **archivo independiente** (no fusionado con el ejecutable principal) para que el usuario pueda sustituirlo, y requiere DLL de OpenSSL 3.x x64 aportadas por el usuario.

| Componente | Archivos (solo con `-p:IncludeS7CommPlus=true`) | Licencia | Origen |
|---|---|---|---|
| S7CommPlusDriver | `S7CommPlusDriver.dll` | GNU LGPL v3 (`LGPL-3.0.txt`, que referencia GNU GPL v3 en `GPL-3.0.txt`) | https://github.com/thomas-v2/S7CommPlusDriver |
| Zlib.net (incluido en S7CommPlusDriver) | Compilado dentro de `S7CommPlusDriver.dll` | Estilo BSD (`Zlib.net-BSD.txt`) | ComponentAce |
| OpenSSL 3.x x64 | `libcrypto-3-x64.dll`, `libssl-3-x64.dll` (aportadas por el usuario; ya no están en git) | Apache License 2.0 (`OpenSSL-Apache-2.0.txt`) | https://www.openssl.org/ |

#### Código fuente (LGPL v3 §4(d) / GPL v3 §6)

El código fuente completo correspondiente de `S7CommPlusDriver` (la versión exacta que se compila con `-p:IncludeS7CommPlus=true`) se encuentra en este repositorio en `tools/tiaportal-mcp/vendor/S7CommPlusDriver/`. Puede modificar la biblioteca, recompilarla con `S7CommPlusLib.csproj` y reemplazar `S7CommPlusDriver.dll`; el motor la carga en tiempo de ejecución como un ensamblado referenciado independiente.

#### Modificaciones (LGPL v3 §2)

`S7CommPlusDriver` presenta las siguientes modificaciones respecto al proyecto original (marcadas en el código con comentarios de modificación que referencian `TiaMcpServer`):

- **2026-10-18** `src/S7CommPlusDriver/Net/S7Client.cs`: Se añadió un control de excepciones en el hilo receptor `RunThread` para que las excepciones lanzadas por tramas malformadas o truncadas no cierren el proceso anfitrión; en su lugar se registra un código de error y se detiene el bucle de recepción.
- **2026-11-02** `src/S7CommPlusDriver/Net/S7Client.cs`: Se declaró `volatile` la bandera de parada del bucle de recepción; `Disconnect` espera un máximo de 3 segundos al hilo receptor (antes sin límite); se añadió `Abort()` para desconectar inmediatamente sin esperar al hilo ni enviar paquetes.
- **2026-11-02** `src/S7CommPlusDriver/S7CommPlusConnection.cs`: Se añadió `Abort()`, que delega en `S7Client.Abort()`.
