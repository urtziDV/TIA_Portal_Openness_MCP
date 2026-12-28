# S7CommPlusDriver (Third-party, LGPL-3.0)

- Upstream: `thomas-v2/S7CommPlusDriver` (C#, S7CommPlus + TLS symbolic access for S7-1200/1500; supports reading optimized DBs). License: see `LICENSE` in this directory (LGPL-3.0).
- **Local modifications** (documented per LGPL requirements; public notice in repository root `third-party/NOTICE.md`):
  - Added exception handling to `RunThread` in `src/S7CommPlusDriver/Net/S7Client.cs` so malformed packets no longer crash the host process on the background thread;
  - Made `S7Client.Disconnect` wait on the receive thread with a timeout, and added `Abort` for forced disconnect (delegated from `S7CommPlusConnection.Abort`) so the server can reclaim connections after a timeout.
  Modified sections are marked with `TiaMcpServer modified` / `TiaMcpServer added` comments.
- Includes only the files required to build the driver: `src\S7CommPlusDriver` (excluding `bin`/`obj` and x86 OpenSSL), `src\Zlib.net`, `S7CommPlusLib.csproj`, `LICENSE`, and `README.md`.
- Usage: `S7CommPlusLib.csproj` is compiled separately into `S7CommPlusDriver.dll` and referenced **dynamically** via `ProjectReference` (replaceable per LGPL); its source is not merged into the server assembly.
- TLS depends on OpenSSL 3 (Apache-2.0): `src\S7CommPlusDriver\OpenSSL-dll-x64\libcrypto-3-x64.dll` and `libssl-3-x64.dll`, copied alongside the executable by the server `.csproj`.
- The server uses only read-only APIs: `Connect` / `Browse` / `ReadTags` / `Disconnect` / `Abort` (see `src\TiaMcpServer\Runtime\S7PlusSymbolReader.cs`; offline tests guard against write API usage).
- The driver writes diagnostic lines to `Console`; because the MCP server communicates over stdio, `S7PlusSymbolReader` temporarily redirects `Console.Out` to the log during calls. Direct driver calls would pollute MCP stdout.
- Upstream README notes: "Under development, not recommended for production use."
