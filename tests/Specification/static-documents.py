"""Validate the four static documents from a running Store build on a private loopback port."""
import json
import re
import subprocess
import time
from pathlib import Path
from tempfile import TemporaryDirectory
from urllib.parse import unquote
from urllib.request import urlopen

from jsonschema import Draft4Validator, Draft202012Validator
from audit import ROOT, SCHEMA, pinned_schema
from audit32 import SCHEMA as SCHEMA32

SCHEMA30 = pinned_schema("schema30.json", "https://spec.openapis.org/oas/3.0/schema/2024-10-18",
                         "2385f5bbb8c37878daae73baeabe7f34b2f022a4a8c049329ee61f71796f039c")
VALIDATORS = {
    "3.0": Draft4Validator(SCHEMA30),
    "3.1": Draft202012Validator(SCHEMA),
    "3.2": Draft202012Validator(SCHEMA32),
}


def check_references(root, node):
    if isinstance(node, list):
        for item in node:
            check_references(root, item)
    if not isinstance(node, dict):
        return
    for keyword in ("$ref", "operationRef"):
        pointer = node.get(keyword)
        if isinstance(pointer, str) and pointer.startswith(("#/components/", "#/paths/")):
            target = root
            for token in unquote(pointer[2:]).split("/"):
                key = token.replace("~1", "/").replace("~0", "~")
                target = target[int(key)] if isinstance(target, list) else target[key]
    for key, value in node.items():
        if key not in {"example", "examples", "const", "default", "enum", "value"}:
            check_references(root, value)


def verify(url):
    for name, version in [("Warehouse", "3.0"), ("Store", "3.1"), ("Catalog", "3.1"), ("Exchange", "3.2")]:
        with urlopen(f"{url}/openapi/{name}.json", timeout=15) as response:
            doc = json.load(response)
        if not doc["openapi"].startswith(version + "."):
            raise ValueError(f"Unexpected dialect for {name}")
        VALIDATORS[version].validate(doc)
        check_references(doc, doc)
        print(f"{name} passed OpenAPI {doc['openapi']} validation with {len(doc['paths'])} paths")


def main():
    api = ROOT / "samples/Store.Api"
    args = ["dotnet", "bin/Release/net11.0/Store.Api.dll", "--environment", "Development",
            "--urls", "http://127.0.0.1:0", "--Logging:LogLevel:Microsoft.Hosting.Lifetime", "Information"]
    with TemporaryDirectory() as directory:
        log = Path(directory) / "startup.log"
        with log.open("wb") as output, subprocess.Popen(args, cwd=api, stdout=output, stderr=subprocess.STDOUT) as host:
            try:
                deadline = time.monotonic() + 60
                while time.monotonic() < deadline and host.poll() is None:
                    match = re.search(r"Now listening on: (http://127\.0\.0\.1:\d+)", log.read_text(errors="replace"))
                    if match:
                        verify(match[1])
                        return
                    time.sleep(0.1)
                raise RuntimeError(log.read_text(errors="replace"))
            finally:
                if host.poll() is None:
                    host.terminate()
                    try:
                        host.wait(timeout=10)
                    except subprocess.TimeoutExpired:
                        host.kill()


if __name__ == "__main__":
    main()
