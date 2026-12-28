"""Generate a CycloneDX 1.5 JSON SBOM for the default MIT-only builds (V19/V20/V21).

Verifies that IncludeS7CommPlus defaults to false in every project file and fails
if any LGPL/GPL component (such as S7CommPlusDriver) leaks into the default SBOM.

Usage:
    python3 scripts/Generate-Sbom.py --out sbom-mit-default.cdx.json
"""
import argparse
import datetime
import json
import os
import re
import sys
import uuid
import xml.etree.ElementTree as ET

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
SRC_DIR = os.path.join(ROOT, "tools", "tiaportal-mcp", "src", "TiaMcpServer")
CSPROJS = [
    ("V21", os.path.join(SRC_DIR, "TiaMcpServer.csproj")),
    ("V20", os.path.join(SRC_DIR, "TiaMcpServer.V20.csproj")),
    ("V19", os.path.join(SRC_DIR, "TiaMcpServer.V19.csproj")),
]

# Known licenses for direct PackageReference dependencies in the default build.
KNOWN_LICENSES = {
    "Microsoft.NETFramework.ReferenceAssemblies": "MIT",
    "Microsoft.Extensions.Hosting": "MIT",
    "ModelContextProtocol": "MIT",
    "YamlDotNet": "MIT",
    "Sharp7": "MIT",
    "Workstation.UaClient": "MIT",
    "Siemens.Collaboration.Net.OperatingSystem.Windows": "Siemens-NuGet",
    "Siemens.Collaboration.Net.TiaPortal.Openness.Resolver": "Siemens-NuGet",
    "Siemens.Collaboration.Net.TiaPortal.Packages.Openness": "Siemens-NuGet",
}

FORBIDDEN_DEFAULT_MARKERS = ("s7commplus", "lgpl", "gpl")


def read_release_version() -> str:
    cl_path = os.path.join(ROOT, "CHANGELOG.md")
    with open(cl_path, "r", encoding="utf-8") as fh:
        text = fh.read()
    m = re.search(r"(?m)^##\s*\[(\d+\.\d+\.\d+)\]", text)
    if not m:
        raise RuntimeError("No ## [x.y.z] version heading found in CHANGELOG.md")
    return m.group(1)


def parse_default_packages(csproj_path: str, label: str) -> list[dict]:
    with open(csproj_path, "r", encoding="utf-8") as fh:
        raw = fh.read()
    expected = "<IncludeS7CommPlus Condition=\"'$(IncludeS7CommPlus)' == ''\">false</IncludeS7CommPlus>"
    if expected not in raw:
        raise RuntimeError(f"{os.path.basename(csproj_path)} does not default IncludeS7CommPlus to false!")

    root = ET.fromstring(raw)
    pkgs: list[dict] = []
    for ig in root.findall("ItemGroup"):
        cond = ig.attrib.get("Condition", "")
        if "IncludeS7CommPlus" in cond and "== 'true'" in cond:
            # Excluded from default MIT build.
            continue
        for pr in ig.findall("PackageReference"):
            name = pr.attrib.get("Include", "").strip()
            ver = pr.attrib.get("Version", "").strip()
            if not name:
                continue
            low = name.lower()
            if any(m in low for m in FORBIDDEN_DEFAULT_MARKERS):
                raise RuntimeError(f"Forbidden copyleft component in default build ({label}): {name}")
            pkgs.append({"name": name, "version": ver, "target": label})
    return pkgs


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--out", default="sbom-mit-default.cdx.json")
    args = parser.parse_args()

    version = read_release_version()
    merged: dict[tuple[str, str], list[str]] = {}
    for label, path in CSPROJS:
        if not os.path.isfile(path):
            raise RuntimeError(f"Missing project file: {path}")
        for pkg in parse_default_packages(path, label):
            key = (pkg["name"], pkg["version"])
            merged.setdefault(key, []).append(pkg["target"])

    components = []
    for (name, ver), targets in sorted(merged.items()):
        lic = KNOWN_LICENSES.get(name, "UNKNOWN")
        if any(m in lic.lower() for m in FORBIDDEN_DEFAULT_MARKERS):
            raise RuntimeError(f"Copyleft license detected in default build: {name} ({lic})")
        components.append({
            "type": "library",
            "name": name,
            "version": ver,
            "purl": f"pkg:nuget/{name}@{ver}",
            "licenses": [{"license": {"id": lic}}] if lic == "MIT" else [{"license": {"name": lic}}],
            "properties": [{"name": "tia:targets", "value": ",".join(sorted(set(targets)))}],
        })

    sbom = {
        "bomFormat": "CycloneDX",
        "specVersion": "1.5",
        "serialNumber": f"urn:uuid:{uuid.uuid4()}",
        "version": 1,
        "metadata": {
            "timestamp": datetime.datetime.now(datetime.timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"),
            "component": {
                "type": "application",
                "name": "TiaMcpServer",
                "version": version,
                "licenses": [{"license": {"id": "MIT"}}],
                "properties": [
                    {"name": "tia:includeS7CommPlusDefault", "value": "false"},
                    {"name": "tia:lgplIncludedInDefaultBuild", "value": "false"},
                ],
            },
        },
        "components": components,
    }

    out_path = os.path.abspath(args.out)
    with open(out_path, "w", encoding="utf-8") as fh:
        json.dump(sbom, fh, indent=2)
        fh.write("\n")

    print(f"[PASS] CycloneDX 1.5 SBOM written to {args.out} ({len(components)} components, v{version}, 0 LGPL/GPL).")
    return 0


if __name__ == "__main__":
    try:
        sys.exit(main())
    except Exception as exc:
        print(f"[FAIL] {exc}", file=sys.stderr)
        sys.exit(1)
