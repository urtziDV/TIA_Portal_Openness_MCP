# OpenSSL 3.x x64 DLLs (optional)

Prebuilt OpenSSL DLLs (`libcrypto-3-x64.dll` and `libssl-3-x64.dll`) are intentionally **not committed** to this repository.

They are only needed if you explicitly opt into the optional LGPL-3.0 `S7CommPlusDriver` module by building with:

```powershell
.\scripts\Build-Server.ps1 -TiaVersion 21 -IncludeS7CommPlus
```

In that case, obtain verified OpenSSL 3.x x64 binaries (`libcrypto-3-x64.dll`, `libssl-3-x64.dll`) from a trusted distribution (Apache License 2.0) and place them in this directory before running the build. See `docs/build-from-source.md` and `third-party/NOTICE.md`.

---

# DLLs x64 de OpenSSL 3.x (opcional)

Las DLLs precompiladas de OpenSSL (`libcrypto-3-x64.dll` y `libssl-3-x64.dll`) **no se incluyen** en este repositorio.

Solo son necesarias si activas explícitamente el módulo opcional LGPL-3.0 `S7CommPlusDriver` compilando con:

```powershell
.\scripts\Build-Server.ps1 -TiaVersion 21 -IncludeS7CommPlus
```

En ese caso, obtén binarios verificados de OpenSSL 3.x x64 (`libcrypto-3-x64.dll`, `libssl-3-x64.dll`) de una distribución de confianza (Apache License 2.0) y colócalos en este directorio antes de compilar. Consulta `docs/es/build-from-source.md` y `third-party/NOTICE.md`.
