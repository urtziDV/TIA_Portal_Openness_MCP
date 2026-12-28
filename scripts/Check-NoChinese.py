"""Repository hygiene gate:
1. Fails if any path or text file contains CJK characters.
2. Fails if README.md or README.es.md is missing.
3. Fails if any .exe/.dll binary is present in the repository (unless --allow-local-runtime is passed).

Usage:
    python3 scripts/Check-NoChinese.py
    python3 scripts/Check-NoChinese.py --allow-local-runtime
    python3 scripts/Check-NoChinese.py --selftest
"""
import os
import re
import sys

CJK_RE = re.compile(r"[\u3400-\u4dbf\u4e00-\u9fff\uf900-\ufaff\u3000-\u303f\uff00-\uffef]")
BINARY_EXTS = {".exe", ".dll"}
SKIP_EXTS = {".png", ".jpg", ".jpeg", ".gif", ".ico", ".zip", ".pdf", ".ap20", ".ap21", ".pdb", ".snk"}
SKIP_DIRS = {".git", "__pycache__", "node_modules"}


def scan_text(text: str) -> list[int]:
    return [i + 1 for i, line in enumerate(text.splitlines()) if CJK_RE.search(line)]


def run_selftest() -> int:
    sample = "ok line\n" + chr(0x4E2D) + chr(0x6587) + " line\n"
    hits = scan_text(sample)
    if hits == [2]:
        print("SELFTEST PASS: synthetic CJK line detected at line 2.")
        return 0
    print(f"SELFTEST FAIL: expected [2], got {hits}.")
    return 1


def main() -> int:
    if "--selftest" in sys.argv:
        return run_selftest()

    allow_local_runtime = "--allow-local-runtime" in sys.argv
    root = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
    errors: list[str] = []

    for req in ("README.md", "README.es.md"):
        if not os.path.isfile(os.path.join(root, req)):
            errors.append(f"Missing required bilingual README: {req}")

    for dirpath, dirnames, filenames in os.walk(root):
        dirnames[:] = [d for d in dirnames if d not in SKIP_DIRS]
        rel_dir = os.path.relpath(dirpath, root)
        if allow_local_runtime and (rel_dir == "runtime" or rel_dir.startswith("runtime" + os.sep)):
            continue
        if rel_dir != "." and CJK_RE.search(rel_dir):
            errors.append(f"CJK character in directory path: {rel_dir}")

        for fname in filenames:
            rel_path = os.path.relpath(os.path.join(dirpath, fname), root)
            if rel_path.startswith("runtime" + os.sep) and allow_local_runtime:
                continue
            if CJK_RE.search(fname):
                errors.append(f"CJK character in filename: {rel_path}")
            ext = os.path.splitext(fname)[1].lower()
            if ext in BINARY_EXTS:
                errors.append(f"Unexpected precompiled binary: {rel_path}")
                continue
            if ext in SKIP_EXTS:
                continue
            full_path = os.path.join(dirpath, fname)
            try:
                with open(full_path, "r", encoding="utf-8") as fh:
                    text = fh.read()
            except UnicodeDecodeError:
                continue
            cjk_lines = scan_text(text)
            if cjk_lines:
                sample = ", ".join(str(n) for n in cjk_lines[:5])
                more = f" (+{len(cjk_lines) - 5} more)" if len(cjk_lines) > 5 else ""
                errors.append(f"CJK text in {rel_path}: lines {sample}{more}")

    if errors:
        print(f"[FAIL] Hygiene check found {len(errors)} issue(s):")
        for e in errors:
            print("  - " + e)
        return 1

    print("[PASS] Zero CJK characters, bilingual READMEs present, no precompiled binaries.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
