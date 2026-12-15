"""Compare the sample contracts with the transformed ASP.NET Core export."""
from collections import Counter
from pathlib import Path
import json
import re
import yaml
from jsonschema import Draft202012Validator
from audit import pinned_schema, URL, SHA
from audit32 import SCHEMA as SCHEMA32

ROOT = Path(__file__).resolve().parents[2]
DOC = ROOT / "docs"
CONTRACTS = ROOT / "samples/contracts"
LEGACY = json.loads((DOC / "store.aspnetcore-3.1.json").read_bytes())
OUTPUT = json.loads((DOC / "store.aspnetcore.json").read_bytes())
SCHEMA31 = pinned_schema("oas.json", URL, SHA)
Draft202012Validator(SCHEMA32).validate(OUTPUT)
Draft202012Validator(SCHEMA31).validate(LEGACY)
Draft202012Validator(SCHEMA31).validate(yaml.safe_load((CONTRACTS / "catalog.openapi.yaml").read_bytes()))
for export in [OUTPUT, LEGACY]:
    for alias in export["components"]["securitySchemes"].values():
        if "$ref" in alias:
            assert alias["$ref"].startswith("#/components/securitySchemes/")
            assert alias["$ref"].split("/")[-1] in export["components"]["securitySchemes"]
METHODS = set("get put patch post delete options head trace query".split())
CHANGES = []
TOTAL = Counter()
ROWS = []
DOCUMENTS = {}
QUOTED = lambda x: json.dumps(x, ensure_ascii=False, sort_keys=True, separators=(",", ":"))


def deref(root, node):
    visited = set()
    while isinstance(node, dict) and "$ref" in node:
        ref = node["$ref"]
        if not ref.startswith("#/") or ref in visited:
            raise ValueError(ref)
        visited.add(ref)
        item = root
        for key in ref[2:].split("/"):
            item = item[key.replace("~1", "/").replace("~0", "~")]
        node = item
    return node if isinstance(node, dict) else ({} if node is True else {"not": {}} if node is False else node)


def operations(doc, prefix=""):
    for path, raw in doc["paths"].items():
        item = deref(doc, raw)
        for verb, op in item.get("additionalOperations", {}).items():
            yield verb + " " + prefix + path, (item, op)
        for verb in sorted(METHODS.intersection(item)):
            yield verb.upper() + " " + prefix + path, (item, item[verb])


def parameters(root, path, operation):
    result = {}
    for layer in (path, operation):
        for item in layer.get("parameters", []):
            p = deref(root, item)
            name = p["name"].lower() if p["in"] == "header" else p["name"]
            result[p["in"] + "." + name] = p
    return result


def shape(root, model):
    node = deref(root, model)
    if not isinstance(node, dict):
        return {}, node is True
    types = node.get("type", [])
    types = [types] if isinstance(types, str) else types
    nullable = node.get("nullable", False) or "null" in types
    for union in ("oneOf", "anyOf"):
        choices = node.get(union, [])
        branches = [b for b in choices if b.get("type") != "null"]
        if len(choices) == 2 and len(branches) == 1:
            return deref(root, branches[0]), True
    return node, nullable


def compare(doc, route, path, op, other_path, other):
    start = len(CHANGES)

    def canonical_refs(value):
        if isinstance(value, dict):
            return {k: canonical_refs(v) for k, v in value.items()}
        if isinstance(value, list):
            return [canonical_refs(v) for v in value]
        if isinstance(value, str):
            return re.sub(r"^(#/components/[^/]+/)(Store|Exchange|Warehouse|Catalog)\.", r"\1", value)
        return value

    def record(category, location, expected, actual):
        actual = canonical_refs(actual)
        if expected != actual:
            CHANGES.append(dict(route=route, category=category, location=location, source=expected, exported=actual))

    def schema(before, after, at, direction, seen=frozenset()):
        a, null_a = shape(doc, before)
        b, null_b = shape(OUTPUT, after)
        identity = id(a), id(b)
        if identity in seen:
            return
        seen = seen | {identity}
        if "$defs" in a and "$id" in a:
            doc["$defs"] = a["$defs"]
        if not a:
            return
        if not b:
            record("Unconstrained schema", at, sorted(a), [])
            return
        if doc["openapi"].startswith("3.0"):
            a = dict(a)
            for bound in ("Minimum", "Maximum"):
                if a.get("exclusive" + bound) is True:
                    a["exclusive" + bound] = a.pop(bound.lower())
        record("Nullability", at, null_a, null_b)

        def types(node):
            t = node.get("type", [])
            return sorted(set([t] if isinstance(t, str) else t) - {"null"})

        if "allOf" not in a:
            record("Type", at, types(a), types(b))
        for key in ("format", "enum", "const", "default", "pattern", "minLength", "maxLength", "minimum",
                    "maximum", "exclusiveMinimum", "exclusiveMaximum", "multipleOf", "uniqueItems", "minItems",
                    "maxItems", "minProperties", "maxProperties", "contentEncoding", "discriminator", "xml", "prefixItems", "dependentRequired", "dependentSchemas", "if", "then", "else", "unevaluatedProperties", "unevaluatedItems", "contains", "minContains", "maxContains", "$dynamicRef", "patternProperties", "propertyNames", "not"):
            if key in a or key in b:
                record(key, at, a.get(key), b.get(key))
        for key in ("anyOf", "oneOf", "allOf"):
            if key in a or key in b:
                record(key, at, len(a.get(key, [])), len(b.get(key, [])))
        if "items" in a:
            schema(a["items"], b.get("items", {}), at + "[]", direction, seen)
        extra = a.get("additionalProperties", True)
        out_extra = b.get("additionalProperties", True)
        if isinstance(extra, dict):
            schema(extra, out_extra if isinstance(out_extra, dict) else {}, at + ".*", direction, seen)
        else:
            record("additionalProperties", at, extra, out_extra)
        parts = [a] + [deref(doc, part) for part in a.get("allOf", [])]
        props = {k: v for part in parts for k, v in part.get("properties", {}).items()}
        projected = {k for k, v in props.items() if deref(doc, v).get(
            "readOnly" if direction == "request" else "writeOnly", False)}
        if "allOf" in a and "allOf" in b:
            for i, (before, after) in enumerate(zip(a["allOf"], b["allOf"])):
                schema(before, after, at + ".allOf." + str(i), direction, seen)
            return
        actual = {k: v for k, v in b.get("properties", {}).items() if not deref(OUTPUT, v).get(
            "readOnly" if direction == "request" else "writeOnly", False)}
        record("Properties", at, sorted(props.keys() - projected), sorted(actual))
        required = {k for part in parts for k in part.get("required", [])}
        record("Required fields", at, sorted(required - projected), sorted(set(b.get("required", [])) - projected))
        for key in sorted((props.keys() - projected) & actual.keys()):
            for part in parts:
                if key in part.get("properties", {}):
                    schema(part["properties"][key], actual[key], at + "." + key, direction, seen)

    def content(src, dst, at, direction):
        a, b = src.get("content", {}), dst.get("content", {})
        record("Media types", at, sorted(a), sorted(b))
        for media, data in a.items():
            if media in b:
                data = deref(doc, data)
                b = dict(b)
                b[media] = deref(OUTPUT, b[media])
                for key in ("itemSchema", "encoding", "prefixEncoding", "itemEncoding"):
                    record(key, at + " " + media, data.get(key), b[media].get(key))
                schema(data.get("schema", {}), b[media].get("schema", {}), at + " " + media, direction)
                for field in ("example", "examples"):
                    record("Examples", at + " " + field, data.get(field), b[media].get(field))

    for field in ("operationId", "summary", "description", "tags", "deprecated", "x-roles"):
        expected = op.get(field)
        if field == "x-roles" and field not in op and op.get("security") != []:
            expected = doc.get(field)
        record(field, "operation", expected, other.get(field))
    security = op.get("security", doc.get("security", []))
    record("Security", "effective requirements", security, other.get("security", OUTPUT.get("security", [])))
    if security:
        TOTAL["secured"] += 1
    left = parameters(doc, path, op)
    right = parameters(OUTPUT, other_path, other)
    TOTAL["parameters"] += len(left)
    record("Parameters", "names and locations", sorted(left), sorted(right))
    for key in sorted(left.keys() & right.keys()):
        p, q = left[key], right[key]
        TOTAL["shared_parameters"] += 1
        for field, default in (("required", False), ("deprecated", False), ("description", None), ("example", None),
                               ("style", "form" if p["in"] in ("query", "cookie") else "simple"), ("explode", p.get("style", "form" if p["in"] in ("query", "cookie") else "simple") in ("form", "cookie"))):
            record("Parameter " + field, key, p.get(field, default), q.get(field, default))
        content(p, q, key, "request")
        schema(p.get("schema", {}), q.get("schema", {}), key, "request")

    body = deref(doc, op.get("requestBody", {}))
    exported_body = deref(OUTPUT, other.get("requestBody", {}))
    if body or exported_body:
        TOTAL["bodies"] += bool(body)
        record("Body required", "request", body.get("required", False), exported_body.get("required", False))
        record("Body description", "request", body.get("description"), exported_body.get("description"))
        content(body, exported_body, "request", "request")

    responses, exported = op["responses"], other["responses"]
    TOTAL["responses"] += len(responses)
    record("Response codes", "responses", sorted(responses), sorted(exported))
    for status in sorted(responses.keys() & exported.keys()):
        src, dst = deref(doc, responses[status]), deref(OUTPUT, exported[status])
        at = "response " + status
        TOTAL["headers"] += len(src.get("headers", {}))
        for field in ("headers", "links"):
            record("Response " + field, at, sorted(src.get(field, {})), sorted(dst.get(field, {})))
        record("Response summary", at, src.get("summary"), dst.get("summary"))
        record("Response description", at, src.get("description"), dst.get("description"))
        content(src, dst, at, "response")
    categories = sorted({difference["category"] for difference in CHANGES[start:]})
    ROWS.append((route, op["operationId"], categories))


def read_source(file):
    path = CONTRACTS / file
    doc = yaml.safe_load(path.read_bytes())
    imports = {}

    def resolve(value, owner):
        if isinstance(value, list):
            return [resolve(v, owner) for v in value]
        if not isinstance(value, dict):
            return value
        dynamic = value.get("$dynamicRef", "")
        if dynamic and not dynamic.startswith("#"):
            relative, _, anchor = dynamic.partition("#")
            target = (owner.parent / relative).resolve()
            target.relative_to(CONTRACTS.resolve())
            resource = yaml.safe_load(target.read_bytes())
            published = next(s for s in OUTPUT["components"]["schemas"].values() if s.get("$id") == resource["$id"])
            assert published["$dynamicAnchor"] == anchor
            value = dict(value, **{"$dynamicRef": resource["$id"] + "#" + anchor})
        ref = value.get("$ref")
        if ref and (owner != path or not ref.startswith("#")):
            rel, _, pointer = ref.partition("#")
            target = (owner.parent / rel).resolve() if rel else owner
            target.relative_to(CONTRACTS.resolve())
            if (target, pointer) in imports:
                return {"$ref": imports[target, pointer]}
            data = yaml.safe_load(target.read_bytes())
            for key in pointer.split("/")[1:]:
                data = data[key.replace("~1", "/").replace("~0", "~")]
            if target.suffix == ".json" and "models" in target.parts:
                name = target.stem
                imports[target, pointer] = "#/components/schemas/" + name
                doc.setdefault("components", {}).setdefault("schemas", {})[name] = resolve(data, target)
                return {"$ref": imports[target, pointer]}
            return resolve(data, target)
        return {k: resolve(v, owner) for k, v in value.items()}

    if file == "catalog.openapi.yaml":
        doc["paths"] = resolve(doc["paths"], path)
        for hook in doc.get("webhooks", {}).values():
            for method, operation in hook.items():
                route = operation.get("x-openapi-mediator", {}).get("route")
                if route:
                    doc["paths"].setdefault(route, {})[method] = resolve(operation, path)
    return doc


actual = dict(operations(OUTPUT))
excluded, missing = [], []
for file in ("store.openapi.yaml", "warehouse.openapi.json", "store32.openapi.yaml", "catalog.openapi.yaml"):
    source = read_source(file)
    prefix = source.get("x-openapi-mediator", {}).get("routePrefix")
    if prefix is None:
        prefix = source["servers"][0]["url"]
    DOCUMENTS[file] = {}
    for field in ("$self", "jsonSchemaDialect", "servers", "tags", "security", "webhooks", "x-roles"):
        if field in source and source[field] != OUTPUT.get(field):
            DOCUMENTS[file][field] = dict(source=source[field], exported=OUTPUT.get(field))
    for field in ("securitySchemes", "mediaTypes", "examples"):
        original = source.get("components", {}).get(field, {})
        current = OUTPUT.get("components", {}).get(field, {})
        if original != current:
            DOCUMENTS[file]["components." + field] = dict(source=original, exported=current)
    for route, (path, op) in operations(source, prefix):
        if op.get("x-openapi-mediator", {}).get("generate") is False:
            excluded.append((route, route in actual))
            if route not in actual:
                continue
        if route not in actual:
            missing.append(route)
            continue
        compare(source, route, path, op, *actual.pop(route))

empty = sorted(name for name, model in OUTPUT["components"]["schemas"].items() if model == {})
same = dict(LEGACY, openapi=OUTPUT["openapi"]) == OUTPUT
counts = Counter(row["category"] for row in CHANGES)
summary = dict(exported=len(dict(operations(OUTPUT))), matched=len(ROWS), missing=missing,
               extra=sorted(actual), exclusions=dict(excluded), emptySchemas=empty,
               omittedFrom31=sorted(dict(operations(OUTPUT)).keys() - dict(operations(LEGACY)).keys()),
               versionOnlyDifference=same, counts=TOTAL, differences=counts)
(DOC / "store.openapi-diff.json").write_text(json.dumps(dict(summary=summary, documents=DOCUMENTS, changes=CHANGES),
    indent=2, ensure_ascii=False) + "\n", encoding="utf-8", newline="\n")
print(json.dumps(summary, indent=2))
if CHANGES or empty:
    raise SystemExit("Contract drift in the ASP.NET Core 3.2 export. See docs/store.openapi-diff.json.")
if missing or actual:
    raise SystemExit("Route inventory changed. Review source registrations and generated output.")
