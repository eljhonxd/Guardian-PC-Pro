"""Create a CycloneDX inventory of the actual Windows publish and its resolved dependencies."""

import argparse
import base64
import hashlib
import json
import re
import subprocess
import uuid
from datetime import datetime, timezone
from pathlib import Path
from urllib.parse import quote
from xml.etree import ElementTree


def run(*args):
    return subprocess.check_output(args, text=True, encoding="utf-8").strip()


def hash_file(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def license_for(spec):
    if not spec.is_file():
        return None
    entry = ElementTree.parse(spec).find(".//{*}metadata/{*}license")
    if entry is None or not entry.text:
        return None
    if entry.get("type") == "expression":
        return {"expression": entry.text}
    return {"license": {"name": entry.text}}


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--publish", type=Path, required=True)
    parser.add_argument("--assets", type=Path, required=True)
    parser.add_argument("--output", type=Path, required=True)
    parser.add_argument("--nuget-signatures", type=Path, required=True)
    args = parser.parse_args()
    packages = json.loads(args.assets.read_text(encoding="utf-8-sig"))
    engine = args.publish / "GuardianVaultEngine.exe"
    exe = args.publish / "GuardianPCPro.exe"
    components = {}
    relations = {}

    def component(name, version, kind="library", purl=None, path=None, classification=None, license_info=None):
        ref = purl or f"urn:guardian:{name}:{version}"
        info = {"type": kind, "bom-ref": ref, "name": name, "version": version}
        if purl:
            info["purl"] = purl
        if path:
            info["hashes"] = [{"alg": "SHA-256", "content": hash_file(path)}]
        if classification:
            info["properties"] = [{"name": "guardian:scope", "value": classification}]
        if license_info:
            info["licenses"] = [license_info]
        components[ref] = info
        relations[ref] = set()
        return ref

    app_ref = component("GuardianPCPro", "0.6.0", "application", path=exe)
    engine_ref = component("GuardianVaultEngine", "0.6.0", "application", path=engine)
    toolset = run("dotnet", "--version")
    sdk_ref = component("Microsoft .NET SDK", toolset, "framework", classification="build-only")
    relations[app_ref].update([engine_ref, sdk_ref])
    target = next(items for name, items in packages["targets"].items() if name.endswith("/win-x64"))
    package_roots = [Path(root) for root in packages["packageFolders"]]
    signed_archives = set()

    def nuget_archive(name, version, relative):
        file = f"{name.lower()}.{version.lower()}.nupkg"
        path = next((root / relative / file for root in package_roots if (root / relative / file).is_file()), None)
        if path is None:
            raise FileNotFoundError(f"No se encontró el paquete restaurado {name}/{version}.")
        with path.open("rb") as stream:
            digest = hashlib.file_digest(stream, "sha512").digest()
        expected = path.with_suffix(".nupkg.sha512").read_text(encoding="utf-8-sig").strip()
        if base64.b64encode(digest).decode("ascii") != expected:
            raise ValueError(f"El SHA-512 del paquete {name}/{version} no coincide con el registro de NuGet.")
        signed_archives.add(path)
        return {"alg": "SHA-512", "content": digest.hex()}

    by_name = {}
    for fullname, item in target.items():
        name, version = fullname.rsplit("/", 1)
        if item["type"] not in ("package", "runtimepack"):
            continue
        manifest = packages["libraries"].get(fullname, {})
        relative = manifest.get("path", f"{name.lower()}/{version}")
        spec = next((root / relative / f"{name.lower()}.nuspec" for root in package_roots
                     if (root / relative / f"{name.lower()}.nuspec").exists()), Path("_absent"))
        reference = component(name, version, "framework" if item["type"] == "runtimepack" else "library",
                              purl=f"pkg:nuget/{quote(name)}@{quote(version)}",
                              classification=f".NET {item['type']} in resolved win-x64 target", license_info=license_for(spec))
        components[reference]["hashes"] = [nuget_archive(name, version, relative)]
        by_name[name] = (reference, item)
        relations[app_ref].add(reference)
    for reference, item in by_name.values():
        relations[reference].update(by_name[name][0] for name in item.get("dependencies", {}) if name in by_name)
    runtime = json.loads((args.publish / "GuardianPCPro.runtimeconfig.json").read_text(encoding="utf-8-sig"))
    for framework in runtime["runtimeOptions"]["includedFrameworks"]:
        name, version = framework["name"], framework["version"]
        reference = component(name, version, "framework", classification="framework included in the self-contained publish")
        runtime_package = f"{name}.Runtime.win-x64"
        if runtime_package not in by_name:
            pack_ref = component(runtime_package, version, "framework",
                                 purl=f"pkg:nuget/{quote(runtime_package)}@{quote(version)}",
                                 classification=".NET runtime package for the self-contained win-x64 publish")
            components[pack_ref]["hashes"] = [nuget_archive(runtime_package, version, f"{runtime_package.lower()}/{version}")]
        else:
            pack_ref = by_name[runtime_package][0]
        relations[reference].add(pack_ref)
        relations[app_ref].add(reference)
    for name in ("coreclr.dll", "PresentationFramework.dll"):
        path = args.publish / name
        reference = component(name, "published", "file", path=path)
        relations[app_ref].add(reference)

    version_info = run("go", "version", "-m", str(engine))
    go_version = re.search(r":\s+go([^\s]+)", version_info).group(1)
    go_ref = component("Go standard library", go_version, "framework",
                       classification="compiled into GuardianVaultEngine", license_info={"license": {"id": "BSD-3-Clause"}})
    relations[engine_ref].add(go_ref)
    for match in re.finditer(r"^\s+dep\s+(\S+)\s+(v\S+)\s+(h1:\S+)", version_info, re.MULTILINE):
        name, version, sum_value = match.groups()
        reference = component(name, version, purl=f"pkg:golang/{quote(name, safe='/')}@{quote(version)}",
                              classification="compiled into GuardianVaultEngine",
                              license_info={"license": {"id": "BSD-3-Clause"}})
        components[reference]["properties"].append({"name": "go:moduleChecksum", "value": sum_value})
        relations[engine_ref].add(reference)
    assert any(x["name"] == "filippo.io/age" for x in components.values())
    document = {"bomFormat": "CycloneDX", "specVersion": "1.6", "serialNumber": f"urn:uuid:{uuid.uuid4()}",
                "version": 1,
                "metadata": {"timestamp": datetime.now(timezone.utc).isoformat(), "component": components.pop(app_ref)},
                "components": list(components.values()),
                "dependencies": [{"ref": ref, "dependsOn": sorted(depends_on)} for ref, depends_on in relations.items()]}
    args.output.write_text(json.dumps(document, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    result = subprocess.run(["dotnet", "nuget", "verify", "--all", *map(str, sorted(signed_archives))],
                            stdout=subprocess.PIPE, stderr=subprocess.STDOUT, check=False)
    with args.nuget_signatures.open("wb") as output:
        output.write(f"Paquetes verificados: {len(signed_archives)}\nCódigo de salida: {result.returncode}\n".encode("utf-8"))
        output.write(result.stdout)


if __name__ == "__main__":
    main()
