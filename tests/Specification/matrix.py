"""Build and verify a reviewable index. A dangling method or YAML pointer fails CI."""
import argparse
from functools import lru_cache
import re

import yaml

from audit import CASES, Fields, Inventory, Semantics, ROOT, SAMPLES, DOCS, official_fields, resolve
from fields import STORE

GEN = "src/AutoStack.OpenAPIMediator.Generator"
GTEST = "tests/AutoStack.OpenAPIMediator.Generator.Tests"
HTTP = "tests/AutoStack.OpenAPIMediator.IntegrationTests"
INDEX = ROOT / "docs/openapi-31-coverage.md"
TREES = {name: yaml.compose((SAMPLES / name).read_text(encoding="utf-8"), Loader=yaml.SafeLoader)
         for name in DOCS}


def line_for(case):
    node = TREES[case.document]
    for token in case.path.split("/")[1:]:
        name = token.replace("~1", "/").replace("~0", "~")
        if isinstance(node, yaml.MappingNode):
            key, node = next(pair for pair in node.value if pair[0].value == name)
            mark = key.start_mark
        else:
            node = node.value[int(name)]
            mark = node.start_mark
    return mark.line + 1


@lru_cache(None)
def source(file):
    return (ROOT / file).read_text(encoding="utf-8").splitlines()


def link(file, method):
    number = next(i for i, line in enumerate(source(file), 1) if " " + method + "(" in line)
    return f"[{method}](../{file}#L{number})"


def emitter(name):
    file = next((ROOT / GEN).rglob(name + ".cs"))
    return f"[{name}](../{file.relative_to(ROOT).as_posix()})"


def host(file, test, stage):
    return "Host · " + emitter(stage) + " · " + link(f"{HTTP}/{file}Tests.cs", test)


def compiler(test, stage, result):
    return result + " · " + emitter(stage) + " · " + link(GTEST + "/StoreFeatureTests.cs", test)


def semantics(name):
    assert hasattr(Semantics, "test_" + name), name
    return f"Contract · [Semantics.test_{name}](../tests/Specification/semantics.py)"


def evidence(key, case):
    group = case.evidence
    suffix = key.split(".", 1)[1]
    reader = "tests/AutoStack.OpenAPIMediator.Core.Tests/StoreReaderTests.cs"
    if group == "extensible":
        return "Contract · inject x-catalog-test · [Semantics.test_extension_" + suffix.replace("-", "_") + "](../tests/Specification/rules.py)"
    if key.startswith("components."):
        return "Reader · " + link(reader, "Component_category")
    if key in {"path-item.$ref", "license.url"}:
        return "Reader · " + link(reader, "Alternate_license_and_path_reference")
    if key in {"union.anyOf-discriminator", "union.anyOf-mapping"}:
        return host("Composition", "Discriminated_anyOf", "UnionEmitter")
    if key in {"request.nullable-required", "response.nullable"}:
        return host("Composition", "Required_nullable_json", "RequestBodyEmitter" if key.startswith("request.") else "JsonResponseEmitter")
    if key in {"header.examples", "header.style", "header.example", "header.explode", "header.deprecated",
               "link.server", "link.requestBody", "link.operationRef", "link.parameters", "parameter.examples",
               "reference.description", "reference.summary", "callback.url", "media-type.example", "example.externalValue"}:
        return "Reader · " + link(reader, "Document_relationship")
    if key.startswith("local."):
        return compiler("No_external_loading_for_any_reference_kind", "ReferenceCheck", "OAM004 on external replacement")
    if key.startswith("flow."):
        return "Reader · " + link(reader, "OAuth_flow") + " · Semantics.test_oauth_" + suffix.replace(".", "_")
    if key in {"scheme.Basic", "scheme.Bearer", "scheme.Certificate", "scheme.Directory", "scheme.Partner",
               "apiKey.cookie", "apiKey.query", "scope.named", "scope.empty", "security.and"}:
        return "Native scheme enforcement · " + emitter("AuthorizationEmitter") + " · " + link(
            GTEST + "/StoreInteractionTests.cs", "Requirements_preserve_conjunctions_and_scopes")
    if key == "operation.callbacks":
        return "Generated name · " + emitter("ContractMetadataEmitter") + " · " + link(
            GTEST + "/StoreInteractionTests.cs", "Callback_metadata_does_not_create_an_inbound_route")
    if key in ("http.TRACE", "path-item.trace"):
        return compiler("Trace", "DocumentPipeline", "Generated TRACE query")
    if key == "reference.external":
        return compiler("External_document", "ReferenceCheck", "OAM004")
    if group == "methods":
        method = key.split(".")[1].lower()
        if method in ("head", "options"):
            test = "Head_inherits_security_and_reports_count_without_a_body" if method == "head" else "Options_announces_methods_and_clears_root_security"
            return host("Method", test, "RouteEmitter")
        return host("ContractSurface", "Registration_matches_contract", "RouteEmitter")
    if key == "extension.generate":
        return compiler("Opt_out_is_local_to_operation", "DocumentPipeline", "OAM113")
    if key in ("webhook.named", "map.webhook", "map.callback"):
        return host("Method", "Excluded_protocols_are_not_inadvertently_mapped", "DocumentPipeline")
    if key.startswith("status."):
        return compiler("Status_range", "ResponseEmitter", "Response range")
    if key in {"media.range", "media.any", "header.content"}:
        return compiler("Response_representation", "HeaderEmitter", "Generated JSON header") if key == "header.content" else compiler("Response_representation", "ResponseEmitter", "Concrete representation")
    if key.startswith(("encoding.", "binary.part")) or key == "media-type.encoding":
        return "Reader · " + link(reader, "Document_relationship") + " · enclosing request " + compiler("Supported_body", "RequestBodyEmitter", "Generated body reader")
    if key in {"media.application/octet-stream", "binary.raw"}:
        return host("Binary", "Binary_upload", "BinaryEmitter")
    if key.startswith("media.application/") or key == "media.multipart/form-data":
        return compiler("Supported_body", "RequestBodyEmitter", "Generated body reader")
    if key == "format.binary":
        return host("Binary", "Binary_download_range", "BinaryEmitter")
    if group == "excluded" and (key.startswith(("style.", "in.")) or suffix in ("allowReserved", "allowEmptyValue", "content")):
        return compiler("Supported_binding", "BindingEmitter", "Generated binding")
    if group == "serialization":
        if key.startswith("undefined."):
            return "Contract · undefined serialization example"
        p = resolve(DOCS[STORE], case.path.rsplit("/", 1)[0])
        kind = p["schema"]["type"]
        supported = p["style"] in ("form", "simple") and (kind == "string" or
            kind == "array" and (p["in"], p["explode"]) in (("query", True), ("header", False)))
        return compiler("Serialization_style", "BindingEmitter", "Generated binding" if supported else "Generated style reader")
    if group == "format":
        return host("Format", "String_format", "FormatEmitter")
    if group == "manifest" and suffix in (
        "patternProperties", "propertyNames", "dependentRequired", "dependentSchemas", "if", "then", "else",
        "not", "unevaluatedProperties", "contains", "minContains", "maxContains", "prefixItems",
        "unevaluatedItems", "$dynamicRef"):
        return compiler("Json_schema_keyword", "JsonSchemaEmitter", "Draft 2020-12 · local anchor required")
    if group == "manifest" and suffix.startswith("boolean-"):
        return "Reader · " + link("tests/AutoStack.OpenAPIMediator.Core.Tests/StoreContractTests.cs",
                                  "Boolean_property_schemas_preserve_their_meaning_without_modifying_examples")
    if key.startswith(("info.", "contact.", "server.", "server-variable.", "tag.")) or key in {
        "license.name", "license.identifier", "root.jsonSchemaDialect", "root.info", "root.servers",
        "root.tags", "root.externalDocs", "root.webhooks"}:
        return host("Documentation", "Generated_contract_metadata", "ContractMetadataEmitter")
    if key in {"path-item.summary", "path-item.description", "operation.externalDocs", "operation.servers",
               "operation.security", "request-body.description", "media-type.examples", "parameter.description",
               "parameter.deprecated", "parameter.explode", "response.links", "link.operationId", "security.clear",
               "security.override", "external-documentation.url", "map.link"}:
        return host("Documentation", "Generated_operation_metadata", "OperationDocumentationEmitter")
    if key in {"operation.description", "operation.deprecated", "responses.default", "request.optional",
               "media.suffix", "map.request-media", "map.response-media"}:
        stage = {"operation.description": "DocumentationEmitter", "operation.deprecated": "OperationMetadataEmitter",
                 "responses.default": "ResponseEmitter"}.get(key, "BodyMetadataEmitter")
        return host("ContractSurface", "Default_problem_and_vendor_media_are_distinct", stage)
    if key in {"operation.summary", "operation.tags", "operation.responses", "response.content", "request-body.content"}:
        return host("Endpoint", "Every_generated_operation_has_a_unique_name_and_expected_metadata",
                    {"operation.summary": "DocumentationEmitter", "operation.tags": "OperationMetadataEmitter",
                     "request-body.content": "BodyMetadataEmitter"}.get(key, "ResponseEmitter"))
    if key in {"operation.operationId", "root.paths", "extension.generator"}:
        return host("ContractSurface", "Registration_matches_contract", "OperationNameEmitter" if suffix == "operationId" else "RouteEmitter")
    if key in {"extension.authenticated", "extension.roles", "root.security", "security.root", "scheme.StoreRole", "apiKey.header"}:
        return host("Store", "Anonymous_authenticated_policy_and_opt_out", "AuthorizationEmitter")
    if group == "stock" or key in {"in.header", "schema.enum"}:
        return host("Stock", "Stock_combines_overrides_with_enum_and_array_styles", "BindingEmitter")
    if key in {"response.multiple", "schema.discriminator", "schema.oneOf", "schema.const"} or group == "union":
        return host("Store", "Status_cases_and_json_discriminators", "ResultEmitter" if key == "response.multiple" else "UnionEmitter")
    if key == "union.structural":
        return host("Validation", "Accepts_identifiable_object_shapes", "UnionEmitter")
    if key in {"schema.allOf", "object.typed", "object.extensions", "format.email"}:
        return host("Validation", "Rejects_invalid_orders_before_dispatch", "ValidationEmitter")
    if key in {"extension.messageName", "extension.kind", "union.tokens", "parameter.default"}:
        return host("Store", "Query_defaults_filtering_pagination_and_union_search",
                    "QueryParameterEmitter" if key == "parameter.default" else "MessageEmitter")
    if group == "composition":
        return host("Composition", "Search_uses_disjoint_literals_and_implicit_discriminators", "UnionEmitter")
    if key in {"schema.required", "schema.additionalProperties", "object.closed", "schema.readOnly"} or (
        group == "product" and suffix in ("maxItems", "minItems", "uniqueItems", "minimum", "maximum", "pattern",
            "minLength", "maxLength", "multipleOf", "exclusiveMinimum", "exclusiveMaximum", "minProperties", "maxProperties")):
        return host("Product", "Product_rejects_each_invalid_field", "ValidationEmitter" if suffix not in
                    ("required", "additionalProperties", "closed", "readOnly") else "RecordEmitter")
    if (group == "product" and key != "media-type.example") or key == "extension.schemaName":
        return host("Product", "Product_round_trips_each_valid_field", "RecordEmitter")
    if key in {"operation.requestBody", "request-body.required"}:
        return host("ContractSurface", "Body_presence_and_shape", "RequestBodyEmitter")
    if key in {"parameter.name", "parameter.in", "parameter.schema", "parameter.required",
               "operation.parameters", "in.query", "style.form", "parameter.style"}:
        return host("ContractSurface", "Query_boundary", "BindingEmitter")
    if key in {"response.headers", "header.optional", "header.schema", "header.required", "map.response-header"}:
        return host("Store", "Lifecycle_handles_headers_partial_query_presence_and_preconditions", "HeaderEmitter")
    if key in {"path-item.parameters", "in.path", "style.simple", "map.path-template", "map.path"}:
        return host("Store", "Lifecycle_handles_headers_partial_query_presence_and_preconditions", "BindingEmitter")
    if key in {"reference.$ref", "media.json", "map.status"}:
        return host("Store", "Lifecycle_handles_headers_partial_query_presence_and_preconditions", "ResponseEmitter")
    if group == "expression":
        return semantics("callback" if suffix.endswith("Body") else "expression_" + suffix)
    if group in ("xml", "content"):
        return semantics(group)
    if key in {"example.value", "example.externalValue"}:
        return semantics("examples")
    if key in {"security.and", "security.or", "scope.named", "scope.empty"}:
        return semantics("security")
    value_test = "test_value_" + key.replace(".", "_").replace("-", "_")
    if hasattr(Semantics, value_test):
        return f"Contract · [Semantics.{value_test}](../tests/Specification/rules.py)"
    if key.startswith("security-scheme.") and suffix != "description":
        return "Reader · " + link(reader, "Security_scheme")
    if group == "security":
        return "Contract · consumer configures authentication"
    if group == "alternate":
        return "Contract · alternate definition"
    if group == "manifest":
        return "Contract · JSON Schema validation"
    return "Contract · document validation"


def build():
    expected = official_fields()
    assert not expected.difference(CASES)
    lines = ["# OpenAPI 3.1 feature index", "",
        f"{len(expected)} fixed fields and vocabulary keywords plus {len(CASES) - len(expected)} variants tested against the Store YAML files.",
        "The [audit](../tests/Specification/audit.py) derives the required fields from the [OpenAPI document schema](https://spec.openapis.org/oas/3.1/schema/2025-11-23), [base vocabulary](https://spec.openapis.org/oas/3.1/meta/base) and JSON Schema 2020-12 meta-schemas.",
        "Each row links to a concrete YAML location and an individual Python check. Extensibility tests inject a custom extension into a copy of the linked object. The pinned schema also applies Path Item validation to callback extensions. The audit checks that interaction separately. A † marks a separate wrong-type test in Inventory. The last column identifies additional evidence where available.",
        "", "Host means a check against the compiled Store application. Generated binding checks emitted C#. OAM identifiers describe compiler diagnostics. Contract rows cover document data or independent specification semantics only. They make no claim of runtime support. See [scope](support.md) and [Store HTTP tests](store-coverage.md).",
        "", "Run `python -B tests/Specification/matrix.py --write` to refresh this file after reviewing changes. CI runs the same command without `--write`.",
        "", "| Feature | YAML | Individual check | Evidence |", "| --- | --- | --- | --- |"]
    for key, case in sorted(CASES.items()):
        normalized = re.sub("[^a-zA-Z0-9_]+", "_", key)
        assert hasattr(Fields, "test_" + normalized)
        negative = " †" if hasattr(Inventory, "test_wrong_type_" + normalized) else ""
        if key.startswith("local."):
            negative += " · Inventory.test_reference_targets"
        if key.startswith("serialization."):
            negative += " · Semantics.test_wire_" + key.split(".")[1]
        if case.evidence == "format":
            negative += " · Semantics.test_" + normalized
        line = line_for(case)
        label = case.document + "#" + case.path
        target = f"[L{line}](../samples/contracts/{case.document}#L{line} \"{label}\")"
        lines.append(f"| `{key}` | {target} | `Fields.test_{normalized}`{negative} | {evidence(key, case)} |")
    return "\n".join(lines) + "\n"


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--write", action="store_true")
    generated = build()
    if parser.parse_args().write:
        INDEX.write_text(generated, encoding="utf-8", newline="\n")
    elif INDEX.read_text(encoding="utf-8") != generated:
        raise SystemExit("Store coverage index needs updating. Run matrix.py --write and review the changes.")
    print(f"Indexed {len(CASES)} examples for {len(official_fields())} required fields and keywords.")
