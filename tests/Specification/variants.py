"""Independent expectations for the serialization table and JSON Schema formats."""
from jsonschema import Draft202012Validator, FormatChecker
from fields import COMP, SCHEMAS, STORE, add

FORMATS = {
    "duration": ["P3DT4H","3 days"],
    "idn-email": ["team@bücher.example","example"],
    "hostname": ["shop.example","bad host"],
    "idn-hostname": ["bücher.example","bad host"],
    "ipv4": ["192.0.2.1","256.0.0.1"],
    "ipv6": ["2001:db8::1","2001::db8::1"],
    "iri": ["https://example.org/café","bad url"],
    "iri-reference": ["../café","bad reference"],
    "uri-template": ["/orders/{id}","/orders/{"],
    "json-pointer": ["/foo~1bar/0","foo/bar"],
    "relative-json-pointer": ["1/part","-2/foo"],
    "regex": ["^test+$","["],
}
for name in FORMATS:
    add("format." + name, SCHEMAS + "FormatCatalog/properties/" + name + "/format", "format", name)


def serializations():
    for explode in (False, True):
        for style, location, prefix, sep, repeat, undefined in (
                ("simple", "path", "", ",", "", ""),
                ("simple", "header", "", ",", "", ""),
                ("matrix", "path", ";item=", ";", "item=", ";item"),
                ("label", "path", ".", ".", "", "."),
                ("form", "query", "item=", "&", "item=", "item=")):
            values = {"String": prefix + "red", "Array": prefix + "red,tan", "Object": prefix + "x,1,y,2"}
            if explode:
                values["Array"] = prefix + "red" + sep + repeat + "tan"
                values["Object"] = prefix.removesuffix("item=") + "x=1" + sep + "y=2"
            for kind, value in values.items():
                yield style, location, explode, kind, value, undefined
    for style, separator in (("spaceDelimited", "%20"), ("pipeDelimited", "%7C")):
        yield style, "query", False, "Array", "item=red" + separator + "tan", None
        yield style, "query", False, "Object", "item=" + separator.join("x1y2"), None
    yield "deepObject", "query", True, "Object", "item%5Bx%5D=1&item%5By%5D=2", None


for style, location, explode, kind, wire, undefined in serializations():
    key = style + location + ("Exploded" if explode else "Compact") + kind
    path = COMP + "/parameters/" + key
    add("serialization." + key, path + "/example", "serialization", wire)
    if kind == "String":
        add("undefined." + key, path + "/x-undefined-wire", "serialization", undefined)


def install_variants(tests, docs):
    schemas = docs[STORE]["components"]["schemas"]
    checker = FormatChecker()
    for name, (good, bad) in FORMATS.items():
        def check(self, name=name, good=good, bad=bad):
            schema = schemas["FormatCatalog"]["properties"][name]
            validator = Draft202012Validator(schema, format_checker=checker)
            self.assertEqual([good], schema["examples"])
            validator.validate(good)
            self.assertEqual(["format"], [err.validator for err in validator.iter_errors(bad)])
        setattr(tests, "test_format_" + name.replace("-", "_"), check)
    for style, location, explode, kind, wire, undefined in serializations():
        component = style + location + ("Exploded" if explode else "Compact") + kind
        def check(self, key=component, style=style, location=location, explode=explode, kind=kind):
            parameter = docs[STORE]["components"]["parameters"][key]
            self.assertEqual("item", parameter["name"])
            self.assertEqual(style, parameter["style"])
            self.assertEqual(location, parameter["in"])
            self.assertEqual(explode, parameter["explode"])
            self.assertEqual(location == "path", parameter.get("required", False))
            example = {"String": "red", "Array": ["red", "tan"], "Object": {"x": 1, "y": 2}}[kind]
            Draft202012Validator(parameter["schema"]).validate(example)
        setattr(tests, "test_wire_" + component, check)
