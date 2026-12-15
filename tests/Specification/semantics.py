"""Concrete instance tests for contract semantics outside typed HTTP binding."""
from base64 import b64decode
from copy import deepcopy
from json import loads
from re import sub
from urllib.parse import urlsplit

from jsonschema import Draft202012Validator

from fields import ALT_LINK, ALT, PARTNER, SUCCESS, STORE


def install_semantics(tests, docs, resolve):
    source = docs[STORE]
    partner = resolve(source, PARTNER)
    schema = source["components"]["schemas"]["PartnerManifest"]
    validator = Draft202012Validator(schema)
    valid = {"mode": "pickup", "station": "Main", "labels": ["priority"]}
    positives = {
        "example": schema["examples"][0],
        "if_then": valid,
        "if_else": {"mode": "delivery", "address": "Main Street", "labels": ["priority"]},
        "defs_ref": dict(valid, owner="team"),
        "dynamic_ref": dict(valid, owner="a", child=valid),
        "min_contains": dict(valid, labels=["priority", "standard"]),
        "max_contains": dict(valid, labels=["priority", "priority"]),
        "prefix_items": dict(valid, location=[1.2, 2.4]),
        "pattern_properties": dict(valid, **{"x-rate": 42}),
        "dependent_required": dict(valid, owner="a", attachment="eyJpZCI6MX0="),
        "boolean_true": dict(valid, extra=[None, {}, 1]),
        "deprecated_is_annotation": dict(valid, legacy=True),
    }
    negatives = {
        "then": ({"mode": "pickup", "labels": ["priority"]}, "required"),
        "else": ({"mode": "delivery", "labels": ["priority"]}, "required"),
        "not": (dict(valid, address="X"), "not"),
        "dependentRequired": (dict(valid, attachment="e30="), "dependentRequired"),
        "dependentSchemas": (dict(valid, child=valid), "required"),
        "defs": (dict(valid, owner="BAD"), "pattern"),
        "dynamicRef": (dict(valid, owner="team", child={}), "required"),
        "contains": (dict(valid, labels=["normal"]), "contains"),
        "maxContains": (dict(valid, labels=["priority"] * 3), "maxContains"),
        "prefixItems": (dict(valid, location=[0, "bad"]), "type"),
        "unevaluatedItems": (dict(valid, location=[1, 2, 3]), "unevaluatedItems"),
        "patternProperties": (dict(valid, **{"x-rate": "abc"}), "type"),
        "propertyNames": (dict(valid, **{"x-1": 1}), "pattern"),
        "unevaluatedProperties": (dict(valid, unknown=0), "unevaluatedProperties"),
        "boolean_false": (dict(valid, forbidden=None), None),
    }
    for name, instance in positives.items():
        def positive(self, instance=instance):
            before = deepcopy(instance)
            validator.validate(instance)
            self.assertEqual(instance, before, "default must not insert a value")
        setattr(tests, "test_manifest_accepts_" + name, positive)
    for name, (instance, keyword) in negatives.items():
        def negative(self, instance=instance, keyword=keyword, name=name):
            errors = list(validator.iter_errors(instance))
            self.assertTrue(errors)
            self.assertIn(keyword, [error.validator for error in errors])
            if name in ("then", "else", "dependentSchemas", "prefixItems", "propertyNames"):
                self.assertTrue(any(name in e.absolute_schema_path for e in errors))
        setattr(tests, "test_manifest_rejects_" + name, negative)

    def content(self):
        spec = schema["properties"]["attachment"]
        self.assertEqual("base64", spec["contentEncoding"])
        self.assertEqual("application/json", spec["contentMediaType"])
        decoded = loads(b64decode(positives["dependent_required"]["attachment"], validate=True))
        inner = Draft202012Validator(spec["contentSchema"])
        self.assertTrue(inner.is_valid(decoded))
        self.assertFalse(inner.is_valid({}))
        # These keywords annotate an encoded string. A schema validator does not auto-decode it.
        self.assertTrue(validator.is_valid(dict(valid, owner="a", attachment="e30=")))
    tests.test_content = content

    def server(self):
        server = source["servers"][1]
        for key, obj in server["variables"].items():
            self.assertIn("{" + key + "}", server["url"])
            self.assertIn(obj["default"], obj.get("enum", [obj["default"]]))
        defaults = {k: v["default"] for k, v in server["variables"].items()}
        self.assertEqual("https://east.example.org:443/api/v1", server["url"].format(**defaults))
        self.assertEqual("/api/v1", urlsplit(server["url"].format(region="west", port="443")).path)
    tests.test_server = server

    def security(self):
        schemes = source["components"]["securitySchemes"]
        for requirement in partner["security"]:
            for name, scopes in requirement.items():
                scheme = schemes[name]
                if scheme["type"] == "oauth2":
                    self.assertLessEqual(set(scopes), set(scheme["flows"]["authorizationCode"]["scopes"]))
                elif scheme["type"] != "openIdConnect":
                    self.assertFalse(scopes)
        def matches(credentials):
            return any(set(requirement) <= credentials for requirement in partner["security"])
        for present in (set(), {"Partner"}, {"Certificate"}, {"Session"}, {"PartnerKey"}):
            self.assertFalse(matches(present))
        for present in ({"Partner", "Certificate"}, {"Basic"}, {"Bearer"}, {"Directory"}, {"Session", "PartnerKey"}):
            self.assertTrue(matches(present))
    tests.test_security = security

    values = {
        "$url": "https://example.org/exchange/8", "$method": "POST", "$statusCode": "200",
        "$request.path.id": "8", "$request.query.source": "warehouse",
        "$request.header.X-Trace": "trace-A", "$response.header.X-Receipt": "B",
        "$request.body": {"reference": "A", "notifyUrl": "https://example.org/notify"},
        "$response.body": {"reference": "B"},
    }

    def evaluate(expression):
        if "{" in expression:
            return sub(r"\{([^{}]+)\}", lambda item: str(evaluate(item[1])), expression)
        key, _, fragment = expression.partition("#")
        return resolve(values[key], fragment) if fragment else values[key]

    link = resolve(docs[ALT], ALT_LINK)
    for parameter, expected in dict(source=values["$url"], method="POST", status="200", id="8",
                                    request="trace-A", response="B", origin="original-A", fragment="B",
                                    **{"from": "warehouse"}).items():
        def expression(self, parameter=parameter, expected=expected):
            self.assertEqual(expected, evaluate(link["parameters"][parameter]))
        setattr(tests, "test_expression_" + parameter, expression)

    def callback(self):
        key = next(iter(source["components"]["callbacks"]["OrderNotification"]))
        self.assertEqual("https://example.org/notify", evaluate(key))
        self.assertEqual(values["$response.body"], evaluate(link["requestBody"]))
        self.assertEqual(values["$request.body"], evaluate(resolve(source, SUCCESS + "/links/retry/requestBody")))
        self.assertEqual(8, resolve({"id": 8}, source["components"]["links"]["OrderById"]["parameters"]["orderId"].split("#")[1]))
    tests.test_callback = callback

    def xml(self):
        spec = source["components"]["schemas"]["XmlEnvelope"]
        self.assertEqual({"name": "order", "namespace": "https://example.org/orders", "prefix": "shop"}, spec["xml"])
        self.assertTrue(spec["properties"]["id"]["xml"]["attribute"])
        labels = spec["properties"]["labels"]
        self.assertEqual({"wrapped": True, "name": "labels"}, labels["xml"])
        self.assertEqual("label", labels["items"]["xml"]["name"])
    tests.test_xml = xml

    def examples(self):
        components = source["components"]
        self.assertTrue(Draft202012Validator(components["schemas"]["OrderInput"]).is_valid(
            components["examples"]["OrderExample"]["value"]))
        self.assertNotIn("value", components["examples"]["RemoteOrder"])
        self.assertTrue(components["examples"]["RemoteOrder"]["externalValue"].startswith("https://"))
    tests.test_examples = examples
