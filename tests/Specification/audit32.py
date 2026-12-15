"""Check the 3.2 feature delta against the pinned OAS schemas."""
from copy import deepcopy
import sys
import unittest
import yaml
from jsonschema import Draft202012Validator
from audit import DOCS, ROOT, SAMPLES, UniqueLoader, official_fields, pinned_schema, resolve

SCHEMA = pinned_schema("schema32.json", "https://spec.openapis.org/oas/3.2/schema/2026-11-12",
    "f1f7ee38d431a7bb1082e4df2288dbe1d4d3f49081b497af249c07b77737fb43")
META = pinned_schema("meta32.json", "https://spec.openapis.org/oas/3.2/meta/2026-02-26",
    "f444d02ef7d36f30293983fad8118c823a3c70a49a8e5aa6f1afe21215e35417")
SOURCE = SAMPLES / "store32.openapi.yaml"
DOCUMENT = yaml.load(SOURCE.read_text(encoding="utf-8"), Loader=UniqueLoader)

# Paths use JSON Pointer. Each row names the HTTP or endpoint metadata test that
# verifies the feature independently of the Microsoft.OpenApi document reader.
CASES = {}


def case(feature, pointer, test="documentation"):
    CASES[feature] = (pointer, "Exchange_" + test)


def group(prefix, pointer, fields, test="documentation"):
    for name in fields.split():
        case(prefix + "." + name, pointer + "/" + name, test)


case("root.$self", "/$self")
case("server.name", "/servers/0/name")
group("tag", "/tags/1", "parent kind summary")
case("components.mediaTypes", "/components/mediaTypes")
case("path-item.query", "/paths/~1catalog/query", "methods")
case("path-item.additionalOperations", "/paths/~1catalog/additionalOperations", "methods")
case("response.summary", "/paths/~1catalog/query/responses/200/summary")
group("example", "/components/examples/Multiple", "dataValue serializedValue")
case("discriminator.defaultMapping", "/components/schemas/Notice/discriminator/defaultMapping", "default_mapping")
case("security-scheme.deprecated", "/components/securitySchemes/Legacy/deprecated")
shop = "/components/securitySchemes/Shop"
case("security-scheme.oauth2MetadataUrl", shop + "/oauth2MetadataUrl")
device = shop + "/flows/deviceAuthorization"
case("oauth-flows.deviceAuthorization", device)
group("flow.deviceAuthorization", device, "deviceAuthorizationUrl tokenUrl refreshUrl scopes")
ticket = "/components/schemas/Ticket"
case("xml.nodeType", ticket + "/xml/nodeType", "xml_round_trip")
parts = "/paths/~1parts/post/requestBody/content/multipart~1mixed"
parcel = "/paths/~1parcel/post/requestBody/content/multipart~1form-data/encoding"
group("media-type", parts, "prefixEncoding itemEncoding", "positional_parts")
case("media-type.itemSchema", "/paths/~1numbers/post/requestBody/content/application~1jsonl/itemSchema",
     "array_and_item_constraints")
group("encoding", parcel + "/recipient", "encoding", "nested_multipart")
group("encoding", parcel + "/labels", "prefixEncoding itemEncoding", "nested_multipart")
FIELDS = set(CASES)
case("streaming relay", "/paths/~1relay/post/responses/200/content", "duplex")
case("distinct sequence models", "/paths/~1delivery/get/responses/200/content/text~1event-stream", "distinct_sequence_models")
case("mixed delivery", "/paths/~1delivery/get/responses/200/content", "mixed_delivery")
case("Streaming upload JSON", "/paths/~1ingest/post/x-openapi-mediator/upload", "Stream_upload_has_no_batch_count_limit")
case("Streaming upload SSE", "/paths/~1ingest-events/post/x-openapi-mediator/upload", "Stream_upload_has_no_batch_count_limit")
case("Application tokens", "/x-application-token-cases", "application_tokens")
case("Role alternatives", "/paths/~1access~1write/get/x-roles", "security")
for kind, path in (("element", ""), ("attribute", "/properties/number"),
                   ("text", "/properties/caption/properties/value"), ("cdata", "/properties/note/properties/value"),
                   ("none", "/properties/labels")):
    case("XML " + kind, ticket + path + "/xml/nodeType", "xml_round_trip")
case("Whole form query", "/paths/~1selection/get/parameters/0/in", "querystring")
case("JSONPath", "/paths/~1search-path/get/parameters/0/content/application~1jsonpath", "jsonpath")
case("Query encoding", "/paths/~1encoded/get/parameters/0/content/application~1x-www-form-urlencoded/encoding", "query_encoding")
case("Whole JSON query", "/paths/~1selection-json/get/parameters/0/in", "json_querystring")
case("Cookie style", "/paths/~1preferences/get/parameters/0/style", "cookie")
case("Compact cookie", "/paths/~1compact/get/parameters/0/explode", "compact_cookies")
for index, feature, prop in ((0, "Reserved path", "allowReserved"), (1, "Exploded cookie", "explode"),
                             (3, "Reserved form cookie", "allowReserved")):
    case(feature, f"/paths/~1cookies~1{{key}}/get/parameters/{index}/{prop}", "exploded_cookies")
for media in ("application/jsonl", "application/x-ndjson", "application/json-seq", "application/vnd.store+json-seq"):
    part = media.replace("/", "~1")
    case(media + " upload", "/paths/~1entries/post/requestBody/content/" + part, "upload_command")
    case(media + " download", "/paths/~1lines/get/responses/200/content/" + part, "sequences")
case("SSE upload", "/paths/~1event-batch/post/requestBody/content/text~1event-stream", "receive_events")
case("SSE download", "/paths/~1events/get/responses/200/content/text~1event-stream", "events")
case("Media reference", "/paths/~1catalog/query/requestBody/content/application~1json/$ref", "methods")
case("Positional tuple", "/paths/~1manifest/post/requestBody/content/multipart~1related/schema/prefixItems", "manifest")
ACCESS = {
    "inventory": 17, "export": 10, "combined": 7, "either": 6, "optional": 5, "public": 2,
    "write": 10, "role-alternatives": 6, "directory": 6, "alternatives": 6, "keys": 7, "basic": 7, "bearer": 5,
    "certificate": 4, "signed-export": 6, "nested": 7, "no-scope": 3, "anonymous": 2,
    "policy": 4, "alias": 3, "inherited": 3, "header": 4, "query": 4, "cookie": 4,
}
for route, count in ACCESS.items():
    case(f"Security {route} ({count} cases)", "/paths/~1access~1" + route + "/get/x-security-cases", "security")
case("TRACE", "/paths/~1trace/trace", "trace")
case("URL-encoded body", "/paths/~1form/post/requestBody/content/application~1x-www-form-urlencoded", "form")


def matrix():
    lines = ["# OpenAPI 3.2 coverage", "",
             "Generated by `python -B tests/Specification/audit32.py --write`.",
             "The [3.2 schema](https://spec.openapis.org/oas/3.2/schema/2026-11-12) and its vocabulary add "
             f"{len(FIELDS)} fixed fields over the [3.1 inventory](openapi-31-coverage.md). "
             "Additional rows cover wire formats and enum values. A field example does not imply "
             "support for every combination of JSON Schema keywords. See [support](support.md).", "",
             "| Feature | Contract | Integration check |", "|---|---|---|"]
    tree = yaml.compose(SOURCE.read_text(encoding="utf-8"))
    tests = {}
    for file in (ROOT / "tests/AutoStack.OpenAPIMediator.IntegrationTests").glob("*Tests.cs"):
        for i, text in enumerate(file.read_text(encoding="utf-8").splitlines(), 1):
            if "public " in text and " Exchange_" in text:
                tests[text.split("(")[0].split()[-1]] = f"../{file.relative_to(ROOT).as_posix()}#L{i}"
    for name, (pointer, test) in CASES.items():
        node = tree
        for component in pointer.split("/")[1:]:
            key = component.replace("~1", "/").replace("~0", "~")
            node = (node.value[int(key)] if isinstance(node, yaml.SequenceNode)
                    else next(v for k, v in node.value if k.value == key))
        line = node.start_mark.line + 1
        lines.append(f"| `{name}` | [L{line}](../samples/contracts/{SOURCE.name}#L{line}) | [{test}]({tests[test]}) |")
    return "\n".join(lines) + "\n"


REPORT = ROOT / "docs/openapi-32-coverage.md"


class Inventory(unittest.TestCase):
    def test_official_delta(self):
        self.assertEqual(official_fields(SCHEMA, META) - official_fields(), FIELDS)

    def test_matrix(self):
        self.assertEqual(REPORT.read_text(encoding="utf-8"), matrix())

    def test_all_documents(self):
        for document in [DOCUMENT] + [dict(doc, openapi="3.2.0") for doc in DOCS.values()]:
            with self.subTest(title=document["info"]["title"]):
                Draft202012Validator(SCHEMA).validate(document)
                for schema in document["components"]["schemas"].values():
                    Draft202012Validator.check_schema(schema)
                    Draft202012Validator(META).validate(schema)

    def test_all_exchange_schemas(self):
        def visit(value):
            if isinstance(value, list):
                for entry in value:
                    visit(entry)
            elif isinstance(value, dict):
                if "xml" in value or "discriminator" in value:
                    Draft202012Validator(META).validate(value)
                for key, entry in value.items():
                    if key in ("schema", "itemSchema"):
                        Draft202012Validator.check_schema(entry)
                    visit(entry)
        visit(DOCUMENT)

    def test_invalid_xml_and_discriminators(self):
        for invalid_model in (
            {"xml": {"nodeType": "bad"}},
            {"xml": {"nodeType": "element", "wrapped": True}},
            {"xml": {"nodeType": "none", "attribute": False}},
            {"discriminator": {"propertyName": "tag", "defaultMapping": False}},
            {"discriminator": {"defaultMapping": "Other"}},
        ):
            with self.subTest(schema=invalid_model):
                self.assertFalse(Draft202012Validator(META).is_valid(invalid_model))

    def test_live_security_scenarios(self):
        warehouse = yaml.load((SAMPLES / "warehouse.openapi.json").read_text(encoding="utf-8"), Loader=UniqueLoader)
        for source, counts in ((DOCUMENT, ACCESS), (DOCS["store.openapi.yaml"], {"partner": 4, "partner-certificate": 5}),
                               (warehouse, {"warehouse": 5, "guest": 2, "any-user": 3, "reader": 3})):
            operations = {path.removeprefix("/access/"): item["get"] for path, item in source["paths"].items()
                          if path.startswith("/access/")}
            self.assertEqual(set(operations), set(counts))
            used = set()
            for route, op in operations.items():
                with self.subTest(route=route):
                    cases = op["x-security-cases"]
                    self.assertEqual(len(cases), counts[route])
                    self.assertEqual(len({tuple(sorted(row.items())) for row in cases}), len(cases))
                    statuses = {row["status"] for row in cases}
                    if source is DOCUMENT:
                        statuses.update(row["status"] for row in source["x-application-token-cases"]
                                        if row["path"] == route)
                    self.assertEqual(statuses, {int(code) for code in op["responses"]})
                    self.assertIn(204, statuses)
                    groups = op.get("security", source.get("security"))
                    if groups is None:
                        self.assertIn("x-roles", op)
                        self.assertIn(401, statuses)
                        groups = []
                    if groups and {} not in groups:
                        self.assertIn(401, statuses)
                        # These sample handlers each issue one fixed identity. Check its
                        # effective role directly, including the empty bearer override.
                        fixed = {"basic": ("Legacy", ["basic", "admin"]),
                                 "certificate": ("Certificate", ["certificate", "admin"]),
                                 "bearer": ("Bearer", [])}
                        if route in fixed:
                            scheme, roles = fixed[route]
                            self.assertEqual(groups, [{scheme: ["operator"]}])
                            self.assertEqual(op["x-roles"], roles)
                            self.assertEqual(statuses, {401, 204})
                        elif any(len(group) > 1 or any(group.values()) for group in groups):
                            self.assertIn(403, statuses)
                    for group in groups:
                        used.update(group)
                        self.assertLessEqual(set(group), source["components"]["securitySchemes"].keys())
                    for row in cases:
                        self.assertLessEqual(set(row), {"status", "role", "key", "token", "subject", "session",
                                                        "basic", "certificate", "transport"})
            if source is DOCUMENT:
                self.assertEqual(used, source["components"]["securitySchemes"].keys())

    def test_application_tokens(self):
        cases = DOCUMENT["x-application-token-cases"]
        self.assertEqual(len(cases), 31)
        self.assertEqual({row["status"] for row in cases}, {204, 401, 403})
        for row in cases:
            self.assertIn(row["path"], ACCESS)
            self.assertIsInstance(row["claims"], dict)
            if row["status"] == 204 and row["claims"].get("idtyp") == "app":
                operation = DOCUMENT["paths"]["/access/" + row["path"]]["get"]
                self.assertTrue(operation["x-roles"])
                self.assertFalse({"scope", "scp"} & row["claims"].keys())

    def test_invalid_security_inventory(self):
        cases = DOCUMENT["x-invalid-security-cases"]
        self.assertEqual(len(cases), 22)
        self.assertEqual({item["expected"] for item in cases.values()}, {"OAM003", "OAM107", "OAM108"})

    def test_all_operations(self):
        paths = DOCUMENT["paths"]
        operations = [op["operationId"] for item in paths.values()
                      for op in [v for k, v in item.items() if k != "additionalOperations"]
                      + list(item.get("additionalOperations", {}).values())]
        self.assertEqual(len(operations), len(set(operations)))
        self.assertEqual(set(paths), {p.split("/")[2].replace("~1", "/") for p, t in CASES.values()
                                      if p.startswith("/paths/")} | {"/ticket", "/notices"})


def check_case(pointer, name):
    def check(self):
        actual = resolve(DOCUMENT, pointer)
        self.assertIsNotNone(actual)
        if name.startswith("XML "):
            self.assertEqual(name[4:], actual)
    return check


def invalid(pointer, key, value):
    def check(self):
        changed = deepcopy(DOCUMENT)
        resolve(changed, pointer)[key] = value
        self.assertTrue(list(Draft202012Validator(SCHEMA).iter_errors(changed)))
    return check


for name, (path, _) in CASES.items():
    setattr(Inventory, "test_" + name, check_case(path, name))

for index, mutation in enumerate([
    ("", "$self", 10), ("/tags/1", "parent", []), ("/tags/1", "summary", False),
    ("/components", "mediaTypes", True), ("/paths/~1catalog", "query", 5),
    ("/paths/~1catalog/additionalOperations", "QUERY", {"responses": {"204": {}}}),
    (parts, "itemSchema", "text"), (parts, "prefixEncoding", {}), (parts, "itemEncoding", []),
    (parcel + "/recipient", "encoding", []), (parcel + "/labels", "prefixEncoding", {}),
    (parcel + "/labels", "itemEncoding", 2), (shop, "oauth2MetadataUrl", True),
    (shop + "/flows", "deviceAuthorization", []), (device, "tokenUrl", 1),
    (device, "refreshUrl", True), (device, "scopes", []),
    ("/components/examples/Multiple", "serializedValue", {}),
    (parts, "encoding", {}), (parcel + "/labels", "encoding", {}),
    ("/components/examples/Multiple", "value", "invalid"),
    ("/components/examples/Multiple", "externalValue", "https://example.org"),
    ("/tags/1", "kind", False), ("/servers/0", "name", 1),
    (device, "deviceAuthorizationUrl", []), (shop, "deprecated", 1),
    ("/paths/~1selection/get/parameters/0", "schema", {}),
    ("/paths/~1catalog/additionalOperations", "BAD METHOD", {}),
    ("/paths/~1catalog/query/responses/200", "summary", 1),
]):
    setattr(Inventory, f"test_rejected_{index}_{mutation[1]}", invalid(*mutation))

if __name__ == "__main__":
    if "--write" in sys.argv:
        sys.argv.remove("--write")
        REPORT.write_text(matrix(), encoding="utf-8", newline="\n")
    unittest.main()
