"""Run from the repository root with python -B tests/Specification/audit.py."""
from copy import deepcopy
from jsonschema.exceptions import SchemaError
import hashlib
import json
from pathlib import Path
import re
import unittest
from urllib.parse import unquote
from urllib.request import urlopen

import yaml
from jsonschema import Draft202012Validator
from jsonschema_specifications import REGISTRY

from features import CASES
from rules import install_rules
from variants import install_variants
from semantics import install_semantics
from fields import STORE, ALT

ROOT = Path(__file__).resolve().parents[2]
SAMPLES = ROOT / "samples/contracts"
URL = "https://spec.openapis.org/oas/3.1/schema/2025-11-23"
SHA = "1b8ccc6e34234b17536f2dd0eb3597142a32bd108438cd42471a5fca4c1a07ef"


def pinned_schema(filename, url, digest):
    path = ROOT / "artifacts/spec" / filename
    data = path.read_bytes() if path.exists() else urlopen(url, timeout=30).read()
    if hashlib.sha256(data).hexdigest() != digest:
        raise ValueError("Review the OpenAPI schema version and digest before updating the pin")
    if not path.exists():
        path.parent.mkdir(exist_ok=True, parents=True)
        path.write_bytes(data)
    return json.loads(data)


class UniqueLoader(yaml.SafeLoader):
    def construct_mapping(self, node, deep=False):
        result = super().construct_mapping(node, deep)
        if len(result) != len(node.value):
            raise ValueError(f"Duplicate YAML key at {node.start_mark}")
        return result


DOCS = {name: yaml.load((SAMPLES / name).read_text(encoding="utf-8"), Loader=UniqueLoader)
        for name in (STORE, ALT)}
SCHEMA = pinned_schema("oas.json", URL, SHA)
BASE = pinned_schema("meta.json", "https://spec.openapis.org/oas/3.1/meta/base",
                     "267a88226e64e96dfc8c89dbd7e863160c84715e0fb893ca1d9fbf9f830f1f54")
SCHEMAS = DOCS[STORE]["components"]["schemas"]


def resolve(document, path):
    for part in path.split("/")[1:]:
        name = part.replace("~1", "/").replace("~0", "~")
        document = document[int(name)] if isinstance(document, list) else document[name]
    return document


def official_fields(schema_document=SCHEMA, vocabulary=BASE):
    definitions = schema_document["$defs"]
    expected = set()
    def include(group, schema):
        expected.update(group + "." + key for key in schema.get("properties", {}))
    include("root", schema_document)
    for group, schema in definitions.items():
        if group in ("examples", "explode-for-form"):
            continue
        include(group, schema)
        include(group, schema.get("then", {}))
        condition = schema.get("dependentSchemas", {}).get("schema", {})
        include(group, condition)
        for branch in condition.get("$defs", {}).values():
            include(group, branch["then"])
    for obj in definitions["security-scheme"]["$defs"].values():
        include("security-scheme", obj["then"])
    flows = definitions["oauth-flows"]
    for flow, selector in flows["properties"].items():
        include("flow." + flow, resolve(schema_document, selector["$ref"][1:]))
    for group in ("parameter", "media-type", "header"):
        include(group, definitions["examples"])
    for uri in REGISTRY:
        if uri.startswith("https://json-schema.org/draft/2020-12/meta/"):
            include("schema", REGISTRY.contents(uri))
    include("schema", vocabulary)
    for group in ("xml", "discriminator"):
        include(group, vocabulary["$defs"][group])
    return expected


class Inventory(unittest.TestCase):
    def test_all_official_fields_have_cases(self):
        self.assertEqual(official_fields() - CASES.keys(), set())

    def test_every_example_document_has_an_independent_schema_check(self):
        for name, document in DOCS.items():
            with self.subTest(name=name):
                self.assertEqual("3.1.2", document["openapi"])
                Draft202012Validator(SCHEMA).validate(document)
                def schemas(model):
                    Draft202012Validator.check_schema(model)
                    Draft202012Validator(BASE).validate(model)
                    if isinstance(model, dict):
                        for field in ("properties", "patternProperties", "$defs", "dependentSchemas"):
                            for child in model.get(field, {}).values():
                                schemas(child)
                        for field in ("prefixItems", "oneOf", "anyOf", "allOf"):
                            for child in model.get(field, []):
                                schemas(child)
                        for field in ("contains", "not", "if", "then", "else", "items", "additionalProperties",
                                      "unevaluatedItems", "unevaluatedProperties", "propertyNames", "contentSchema"):
                            if field in model:
                                schemas(model[field])

                def visit(node):
                    if isinstance(node, list):
                        for entry in node:
                            visit(entry)
                    if isinstance(node, dict):
                        for field, child in node.items():
                            if field == "schema":
                                schemas(child)
                            elif field not in ("examples", "example", "value", "schemas"):
                                visit(child)

                for model in document["components"]["schemas"].values():
                    schemas(model)
                visit(document)

    def test_reference_targets(self):
        def visit(node, root):
            if isinstance(node, list):
                for child in node:
                    visit(child, root)
            if not isinstance(node, dict):
                return
            if "$id" in node:
                root = node
            for key, value in node.items():
                if key in ("$ref", "operationRef"):
                    file, fragment = value.split("#")
                    target = DOCS[Path(file).name] if file else root
                    self.assertIsNotNone(resolve(target, unquote(fragment)))
                else:
                    visit(value, root)
        for document in DOCS.values():
            visit(document, document)


class Semantics(unittest.TestCase):
    pass


install_semantics(Semantics, DOCS, resolve)
install_variants(Semantics, DOCS)
install_rules(Semantics, DOCS, resolve, SCHEMA, BASE)


class Fields(unittest.TestCase):
    pass


def install(key, case):
    def test(self):
        value = resolve(DOCS[case.document], case.path)
        if case.expected is not ...:
            self.assertEqual(type(case.expected), type(value))
            self.assertEqual(case.expected, value)
        else:
            self.assertIsNotNone(value)
            if isinstance(value, (str, dict, list)):
                self.assertTrue(value)
    test.__doc__ = f"{key} at {case.document}#{case.path}"
    name = "test_" + re.sub("[^a-zA-Z0-9_]+", "_", key)
    if hasattr(Fields, name):
        raise ValueError(f"Duplicate test name {name}")
    setattr(Fields, name, test)


for feature, case in CASES.items():
    install(feature, case)



# Wrong-type mutations use the official OAS validator for document fields and
# the JSON Schema meta-schema for Schema Objects (the OAS schema leaves them open).
def install_mutation(key, case):
    if key in {"parameter.example", "header.example", "media-type.example", "example.value",
               "schema.default", "schema.const", "schema.example", "link.requestBody"}:
        return

    def wrong_type(self):
        original = DOCS[case.document]
        parent, _, field = case.path.rpartition("/")
        if key.startswith(("discriminator.", "xml.")):
            model = dict(resolve(original, parent))
            model[field] = None
            self.assertFalse(Draft202012Validator(BASE).is_valid({key.split(".")[0]: model}))
        elif key in {"schema.discriminator", "schema.xml", "schema.externalDocs"}:
            self.assertFalse(Draft202012Validator(BASE).is_valid({field: None}))
        elif key.startswith("schema."):
            model = dict(resolve(original, parent))
            model[field] = None
            with self.assertRaises(SchemaError):
                Draft202012Validator.check_schema(model)
        else:
            changed = deepcopy(original)
            resolve(changed, parent)[field] = None
            self.assertFalse(Draft202012Validator(SCHEMA).is_valid(changed), key)

    setattr(Inventory, "test_wrong_type_" + re.sub("[^a-zA-Z0-9_]+", "_", key), wrong_type)


for key in sorted(official_fields()):
    if key in CASES:
        install_mutation(key, CASES[key])


if __name__ == "__main__":
    unittest.main()
