"""Release checks shared by GitHub Actions and local rehearsals. No network operations."""
import argparse
import hashlib
import json
import re
from pathlib import Path
from xml.etree import ElementTree as ET
from zipfile import ZipFile

PACKAGE = "AutoStack.OpenAPIMediator"
NUMBER = r"(?:0|[1-9][0-9]*)"
TAG = re.compile(rf"v({NUMBER}\.{NUMBER}\.{NUMBER}(?:-(?:alpha|beta|rc)\.{NUMBER})?)")


def version(tag):
    match = TAG.fullmatch(tag)
    if not match:
        raise ValueError("Expected vX.Y.Z or vX.Y.Z-{alpha,beta,rc}.N")
    return match[1]


def check_approval(environment):
    if environment.get("name") != "nuget" or not any(
        rule.get("type") == "required_reviewers" and rule.get("reviewers")
        for rule in environment.get("protection_rules", [])
    ):
        raise ValueError("Configure required reviewers on the nuget environment before releasing")


def check_archive(path, tag, commit):
    expected = version(tag)
    if path.name != f"{PACKAGE}.{expected}.nupkg":
        raise ValueError("Archive name does not match the tag")
    with ZipFile(path) as archive:
        if archive.testzip() is not None:
            raise ValueError("Corrupt archive")
        names = archive.namelist()
        if len(set(names)) != len(names):
            raise ValueError("Duplicate archive entries")
        metadata = ET.fromstring(archive.read(PACKAGE + ".nuspec")).find("{*}metadata")
        if metadata.findtext("{*}id") != PACKAGE or metadata.findtext("{*}version") != expected:
            raise ValueError("Package identity differs from tag")
        if metadata.find("{*}repository").get("commit") != commit:
            raise ValueError("Package source commit differs from tag")
        if metadata.findtext("{*}license") != "MIT" or metadata.findtext("{*}readme") != "README.md":
            raise ValueError("Unexpected package metadata")
        required = ["README.md", "LICENSE", "THIRD-PARTY-NOTICES.txt", f"build/{PACKAGE}.targets"]
        required += [f"analyzers/dotnet/cs/{PACKAGE}.{part}.dll" for part in ("Core", "Generator", "Analyzers")]
        for name in required:
            if not archive.read(name):
                raise ValueError(f"Empty file {name}")
        if any(n.startswith(("lib/", "ref/")) or "Microsoft.CodeAnalysis" in n for n in names):
            raise ValueError("Unexpected runtime or Roslyn assets")
    return hashlib.sha256(path.read_bytes()).hexdigest()


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("tag")
    parser.add_argument("--environment", type=Path)
    parser.add_argument("--archive", type=Path)
    parser.add_argument("--commit")
    args = parser.parse_args()
    release = version(args.tag)
    if args.environment:
        check_approval(json.loads(args.environment.read_text(encoding="utf-8")))
    if args.archive:
        if not args.commit:
            parser.error("--archive requires --commit")
        digest = check_archive(args.archive, args.tag, args.commit)
        args.archive.with_suffix(".nupkg.sha256").write_text(
            f"{digest}  {args.archive.name}\n", encoding="ascii", newline="\n")
        print(digest)
    else:
        print(release)
