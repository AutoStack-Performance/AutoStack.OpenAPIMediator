"""Assertions for document relationships which the base meta-schema leaves to tooling."""
from copy import deepcopy
from json import dumps
from features import LOCATIONS
from urllib.parse import urlsplit
from jsonschema import Draft202012Validator
from fields import (STORE, ALT, GET, POST, COMP, PARTNER, PARAM, SUCCESS, CHECKS, AUTH,
                    FLOW, SINGLE, CASES)


def install_rules(tests, docs, resolve, official, base):
    root = docs[STORE]
    verify = Draft202012Validator(official)

    extensible = {key for key, definition in official["$defs"].items()
                  if "#/$defs/specification-extensions" in dumps(definition)}

    def extension_locations(self):
        self.assertLessEqual(extensible, LOCATIONS.keys())
    tests.test_extension_locations = extension_locations

    for category, path in LOCATIONS.items():
        def extension(self, path=path, category=category):
            changed = deepcopy(root)
            container = resolve(changed, path)
            self.assertNotIn("x-catalog-test", container)
            container["x-catalog-test"] = {"owner": root["x-store-owner"], "values": [True, 2, None]}
            if category == "callbacks":
                # The pinned OAS schema applies both specification-extensions and
                # additionalProperties (Path Item) to callback extension values.
                extension_schema = official["$defs"]["specification-extensions"]
                Draft202012Validator(extension_schema).validate(container)
                error = next(verify.iter_errors(changed))
                self.assertEqual("unevaluatedProperties", error.validator)
                self.assertEqual("x-catalog-test", error.absolute_path[-1])
                container["x-catalog-test"] = {"x-details": container["x-catalog-test"]}
                verify.validate(changed)
            elif category in ("xml", "discriminator"):
                Draft202012Validator(base).validate({category: container})
            elif category == "schema":
                Draft202012Validator.check_schema(container)
            else:
                verify.validate(changed)
            self.assertNotIn("x-catalog-test", resolve(root, path))
        setattr(tests, "test_extension_" + category.replace("-", "_"), extension)

    for focus in ("paths", "components", "webhooks"):
        def standalone(self, focus=focus):
            document = {"info": root["info"], "openapi": root["openapi"], focus: root[focus]}
            verify.validate(document)
            del document[focus]
            self.assertFalse(verify.is_valid(document))
        setattr(tests, "test_root_with_only_" + focus, standalone)

    # Each invalid variant changes one relationship in an otherwise valid document.
    conflicts = {
        "license_identifier_and_url": ("/info/license", {"url": "https://example.org/license"}),
        "link_targets": (COMP + "/links/OrderById", {"operationRef": "#/paths/~1orders/get"}),
        "external_example_and_value": (COMP + "/examples/OrderExample", {"externalValue": "https://example.org/order"}),
        "parameter_content_and_schema": (PARAM + "/5", {"schema": {"type": "object"}}),
        "header_content_and_schema": (SUCCESS + "/headers/X-Data", {"schema": {"type": "object"}}),
        "parameter_examples": (GET + "/parameters/2", {"examples": {"one": {"value": 1}}}),
        "media_examples": (CHECKS + "/requestBody/content/application~1vnd.store.product+json",
                           {"examples": {"one": {"value": {}}}}),
        "header_examples": (COMP + "/headers/ETag", {"examples": {"one": {"value": "A"}}}),
        "path_required": (COMP + "/parameters/OrderId", {"required": False}),
        "path_form": (COMP + "/parameters/OrderId", {"style": "form"}),
        "query_label": (GET + "/parameters/1", {"style": "label"}),
        "cookie_simple": (PARAM + "/0", {"style": "simple"}),
        "header_matrix": (SINGLE + "~1status/patch/parameters/1", {"style": "matrix"}),
        "api_key_location": (AUTH + "StoreRole", {"in": "path"}),
        "wrong_status_range": (PARTNER + "/responses", {"2xx": {"description": "Invalid"}}),
        "empty_variable_enum": ("/servers/1/variables/region", {"enum": []}),
        "non_extension": ("/info", {"owner": "team"}),
        "component_key": (COMP + "/schemas", {"bad key": {}}),
        "invalid_path": ("/paths", {"missingSlash": {}}),
    }
    for name, (path, changes) in conflicts.items():
        def check(self, path=path, changes=changes):
            document = deepcopy(root)
            resolve(document, path).update(changes)
            self.assertFalse(verify.is_valid(document), changes)
        setattr(tests, "test_conflict_" + name, check)

    for flow, expected in {
        "implicit": {"authorizationUrl"}, "password": {"tokenUrl"}, "clientCredentials": {"tokenUrl"},
        "authorizationCode": {"authorizationUrl", "tokenUrl"}
    }.items():
        for field in sorted(expected | {"refreshUrl", "scopes"}):
            def check(self, flow=flow, field=field):
                obj = resolve(root, FLOW + flow)
                if field == "scopes":
                    self.assertEqual("Read orders", obj[field]["orders"])
                    self.assertEqual(flow == "authorizationCode", "manage" in obj[field])
                else:
                    parsed = urlsplit(obj[field])
                    self.assertEqual("https", parsed.scheme)
                    self.assertEqual("identity.example.org", parsed.hostname)
                    self.assertEqual({"authorizationUrl": "/authorize", "tokenUrl": "/token", "refreshUrl": "/refresh"}[field],
                                     parsed.path)
                document = deepcopy(root)
                del resolve(document, FLOW + flow)[field]
                self.assertEqual(field == "refreshUrl", verify.is_valid(document))
            setattr(tests, "test_oauth_" + flow + "_" + field, check)

    expected_values = {
        "header.description": "Version of the order", "header.deprecated": False, "header.style": "simple",
        "header.explode": False, "header.example": '"v1"', "header.examples": {"sample": {"value": "TRACK"}},
        "parameter.example": 2, "parameter.examples": {"direct": {"value": "example"}},
        "example.summary": "Small order", "example.description": "A minimal valid write",
        "example.value": {"reference": "EX-001", "quantity": 2},
        "media-type.example": {"sku": "pen", "secret": "shared"},
        "response.description": "Order created", "reference.summary": "An order",
        "reference.description": "Latest order details", "path-item.servers": [{"url": "/api/v1"}],
        "external-documentation.description": "Filtering guide",
        "security-scheme.openIdConnectUrl": "https://identity.example.org/.well-known/openid-configuration",
        "security-scheme.bearerFormat": "JWT", "security-scheme.description": "Development role",
        "security-scheme.name": "X-Store-Role", "security-scheme.in": "header",
        "schema.default": False, "schema.deprecated": True, "schema.example": False,
        "schema.const": "card", "schema.externalDocs": {"url": "https://example.org/manifest"},
        "link.description": "Read the created resource", "link.server": {"url": "https://east.example.org/api/v1"},
        "link.parameters": {"orderId": "$response.body#/id"}, "link.requestBody": "$request.body",
        "encoding.style": "form", "encoding.explode": True, "encoding.allowReserved": True,
        "encoding.contentType": "application/pdf", "encoding.headers": {"X-Part-Id": {"schema": {"type": "integer"}}},
        "license.url": "https://example.org/terms", "root.openapi": "3.1.2",
        "parameter.allowReserved": True, "parameter.allowEmptyValue": True,
    }
    for key, expected in expected_values.items():
        def check(self, key=key, expected=expected):
            case = CASES[key]
            value = resolve(docs[case.document], case.path)
            self.assertIs(type(value), type(expected))
            self.assertEqual(expected, value)
        setattr(tests, "test_value_" + key.replace(".", "_").replace("-", "_"), check)

    def references(self):
        for doc in docs.values():
            names = set()
            for path, item in doc["paths"].items():
                if "$ref" in item:
                    item = resolve(doc, item["$ref"][1:])
                for verb in ("get", "put", "post", "delete", "patch", "head", "options", "trace"):
                    if verb not in item:
                        continue
                    operation = item[verb]
                    self.assertNotIn(operation["operationId"], names)
                    names.add(operation["operationId"])
                    merged = {}
                    for scope in (item, operation):
                        unique = set()
                        for param in scope.get("parameters", []):
                            if "$ref" in param:
                                param = resolve(doc, param["$ref"][1:])
                            identity = (param["in"], param["name"])
                            self.assertNotIn(identity, unique)
                            unique.add(identity)
                            merged[identity] = param
                    self.assertEqual({segment[1:-1] for segment in path.split("/") if segment.startswith("{")},
                                     {key for where, key in merged if where == "path"})
                    for req in operation.get("security", doc.get("security", [])):
                        self.assertLessEqual(req.keys(), doc["components"]["securitySchemes"].keys())
        self.assertEqual("Exchange", resolve(docs[ALT], "/components/pathItems/Exchange/post/operationId"))
        self.assertEqual("InventoryAdjusted", resolve(root, COMP + "/pathItems/InventoryEvent/post/operationId"))
        self.assertEqual("ReceiveNotification", resolve(root, COMP + "/callbacks/OrderNotification/{$request.body#~1notifyUrl}/post/operationId"))
    tests.test_names_and_references = references
