# Security Policy

[English](SECURITY.md) · [Español](SECURITY.es.md)

## Supported versions

Security fixes land on `master` (TIA Portal V20 / V21) and are shipped in the next
release. Older version branches (`v16`–`v19`) receive fixes only if a maintainer
for that branch picks them up.

## Reporting a vulnerability

**Please do not open a public Issue for a security problem.**

Use GitHub's private reporting instead:
**Security → Advisories → Report a vulnerability** on this repository
(<https://github.com/urtziDV/TIA_Portal_Openness_MCP/security/advisories/new>).

Please include:

- What the issue is and what an attacker gains
- Affected version / commit and TIA Portal version
- Reproduction steps with the smallest possible test project
- Any relevant log output — with machine names, IP addresses, and customer identifiers removed

## Operational Safety Model (Two-Tier Safe-by-Default)

This tool can modify TIA Portal projects and — when explicitly unlocked — download
to a real PLC. To prevent accidental changes on engineering or plant machines:

1. **Default (read-only):** Project writes, compile, save, delete, and live PLC writes are refused by default.
2. **Tier 1 (`--allow-write` / `TIA_MCP_ALLOW_WRITE=1`):** Enables offline project modifications only. Live PLC downloads and online modifications remain blocked.
3. **Tier 2 (`--allow-plc-download` / `TIA_MCP_ALLOW_PLC_DOWNLOAD=1`):** Explicitly enables `DownloadToPlc`, `GoOnline`, `SetWatchTableModifyValue`, and reflective `allowWrite=true`. Use only on verified test or commissioning setups.
4. **Hard lock (`--read-only` / `TIA_MCP_READ_ONLY=1`):** Overrides all opt-in flags and forces strict read-only operation.
5. **Audit log:** Every refused call and every non-read-only call is recorded in `%LOCALAPPDATA%\TiaPortalMcp\audit.jsonl` (customizable via `--audit-log <path|off>`), with passwords, tokens, and API keys redacted.

Never run an AI agent with `--allow-plc-download` against live production machinery without hardware interlocks and a verified backup.

## What is in scope

This is an engineering tool that runs **locally** on a Windows machine and drives
TIA Portal through the Siemens Openness API. Relevant security issues include:

- Arbitrary code or command execution triggered by a crafted spec file, block source, or MCP tool argument
- Path traversal or writes outside the intended workspace during import/export
- The HTTP transport exposing tools beyond its intended local scope or missing isolation between clients
- A read-only / "dry run" path or default safe-mode lock that writes to a project or a live PLC
- Leaking credentials, passwords, or API keys into logs or `audit.jsonl`

## What is out of scope

- Anything requiring an attacker to already have interactive administrator access to the machine
- Vulnerabilities in TIA Portal, Siemens Openness, or Windows itself — report those to Siemens ProductCERT
- Deliberate misuse after explicitly passing `--allow-plc-download` against production equipment

## Licensing & Supply Chain

- This repository ships **no precompiled executables** and **no license-enforcement code**. Build from source with `scripts\Build-Server.ps1` and verify `SHA256SUMS.txt`.
- The default build is **100% MIT**. The optional `S7CommPlusDriver` module (LGPL-3.0) is excluded unless built with `-p:IncludeS7CommPlus=true`. See [third-party/NOTICE.md](third-party/NOTICE.md).
