from fields import (ALT, ALT_LINK, AUTH, BODY, CASES, CHECKS, COMP, FLOW, GET, MANIFEST, ORDER,
                    ORDERS, PARAM, PARTNER, POST, PRODUCT, PROPS, SCHEMAS, SINGLE, STOCK,
                    SUCCESS, add, fields)

fields("schema", MANIFEST, "$schema $id $anchor $dynamicAnchor $comment $defs title description examples", "manifest")
fields("schema", MANIFEST, "patternProperties propertyNames dependentRequired dependentSchemas if then else not unevaluatedProperties", "manifest")
fields("schema", SCHEMAS + "PartnerVocabulary", "$vocabulary", "manifest")
fields("schema", MANIFEST + "/properties/child", "$dynamicRef", "manifest")
fields("schema", MANIFEST + "/properties/labels", "contains minContains maxContains", "manifest")
fields("schema", MANIFEST + "/properties/location", "prefixItems unevaluatedItems", "manifest")
fields("schema", MANIFEST + "/properties/attachment", "contentEncoding contentMediaType contentSchema", "content")
fields("schema", MANIFEST + "/properties/legacy", "deprecated default", "document")
fields("schema", PRODUCT, "properties type required additionalProperties", "product")
fields("schema", PROPS + "id", "readOnly", "product")
fields("schema", PROPS + "secret", "writeOnly", "product")
fields("schema", PROPS + "sku", "minLength maxLength pattern", "product")
fields("schema", PROPS + "revision", "minimum maximum", "product")
fields("schema", PROPS + "discount", "exclusiveMinimum exclusiveMaximum", "product")
fields("schema", PROPS + "price", "multipleOf", "product")
fields("schema", PROPS + "categories", "items minItems maxItems uniqueItems", "product")
fields("schema", PROPS + "metadata", "minProperties maxProperties", "product")
fields("schema", PROPS + "child", "$ref", "product")
fields("schema", PROPS + "day", "format", "product")
fields("schema", SCHEMAS + "Level", "enum", "stock")
fields("schema", SCHEMAS + "CardPayment/properties/kind", "const", "union")
fields("schema", ORDER + "metadata", "allOf", "composition")
fields("schema", SCHEMAS + "Payment", "oneOf", "union")
fields("schema", "/paths/~1orders~1search/post/requestBody/content/application~1json/schema/properties/channel", "anyOf", "composition")
add("schema.boolean-true", MANIFEST + "/properties/extra", "manifest", True)
add("schema.boolean-false", MANIFEST + "/properties/forbidden", "manifest", False)
add("schema.null-type", PROPS + "note/type/1", "product", "null")
for prop, kind in dict(sku="string", discount="number", active="boolean", revision="integer",
                       categories="array", metadata="object").items():
    add("type." + kind, PROPS + prop + "/type", "product", kind)
for name, fmt in dict(id="uuid", secret="password", revision="int64", discount="float", price="decimal",
                      size="double", stamp="date-time", day="date", time="time", url="uri",
                      relative="uri-reference", attachment="byte").items():
    add("format." + fmt, PROPS + name + "/format", "product", fmt)
add("format.int32", STOCK + "/parameters/0/schema/format", "stock", "int32")
add("format.email", SCHEMAS + "Address/properties/email/format", "body", "email")
add("format.binary", "/paths/~1exports~1{id}/get/responses/200/content/application~1octet-stream/schema/format", "excluded", "binary")
for method, path in [("GET", GET), ("POST", POST), ("PUT", SINGLE + "/put"), ("DELETE", SINGLE + "/delete"),
                     ("PATCH", SINGLE + "~1status/patch"), ("OPTIONS", ORDERS + "/options"),
                     ("HEAD", ORDERS + "/head"), ("TRACE", "/paths/~1examples~1diagnostics/trace")]:
    add("http." + method, path, "excluded" if method == "TRACE" else "methods")
for style, path in {
    "simple": COMP + "/parameters/OrderId",
    "form": GET + "/parameters/1",
    "matrix": PARTNER.removesuffix("/post") + "/parameters/0",
    "label": PARTNER.removesuffix("/post") + "/parameters/1",
    "spaceDelimited": PARAM + "/2",
    "pipeDelimited": PARAM + "/3",
    "deepObject": PARAM + "/4",
}.items():
    add("style." + style, path + "/style", "binding" if style in ("form", "simple") else "excluded", style)
for place, path in {"path": COMP + "/parameters/OrderId", "query": GET + "/parameters/0",
                    "header": STOCK + "/parameters/2", "cookie": PARAM + "/0"}.items():
    add("in." + place, path + "/in", "excluded" if place == "cookie" else "binding", place)
for name, scheme in {"StoreRole": "apiKey", "Basic": "http", "Bearer": "http", "Certificate": "mutualTLS",
                     "Directory": "openIdConnect", "Partner": "oauth2"}.items():
    add("scheme." + name, AUTH + name + "/type", "security", scheme)
for name, location in {"StoreRole": "header", "PartnerKey": "query", "Session": "cookie"}.items():
    add("apiKey." + location, AUTH + name + "/in", "security", location)
add("security.and", PARTNER + "/security/0", "security", {"Partner": ["orders", "manage"], "Certificate": []})
add("security.or", PARTNER + "/security/1", "security", {"Directory": ["orders"]})
add("security.optional", "/paths/~1examples~1diagnostics/trace/security/0", "security", {})
add("security.clear", "/paths/~1health-information/get/security", "operation", [])
add("security.root", "/security/0", "operation", {"StoreRole": []})
add("security.override", GET + "/security/0", "operation", {"StoreRole": []})
add("webhook.named", "/webhooks/inventoryAdjusted", "callback")
add("callback.url", COMP + "/callbacks/OrderNotification/{$request.body#~1notifyUrl}", "callback")
add("extension.custom", "/x-store-owner", "document", "Store team")
add("extension.generator", "/x-openapi-mediator/routePrefix", "server", "/api/v1")
add("reference.external", "/components/schemas/Linked/$ref", "alternate", "./store.openapi.yaml#/components/schemas/Order", ALT)
for code in range(1, 6):
    add(f"status.{code}XX", PARTNER + f"/responses/{code}XX", "excluded")
for key, expr in dict(source="$url", method="$method", status="$statusCode", id="$request.path.id",
                      request="$request.header.X-Trace", response="$response.header.X-Receipt",
                      origin="original-{$request.body#/reference}", fragment="$response.body#/reference",
                      **{"from": "$request.query.source"}).items():
    add("expression." + key, ALT_LINK + "/parameters/" + key, "expression", expr, ALT)
add("expression.requestBody", SUCCESS + "/links/retry/requestBody", "expression", "$request.body")
add("expression.responseBody", ALT_LINK + "/requestBody", "expression", "$response.body", ALT)
for media in ("application/xml", "multipart/form-data", "application/x-www-form-urlencoded", "application/octet-stream"):
    add("media." + media, BODY + "/" + media.replace("/", "~1"), "excluded", {} if media == "application/octet-stream" else ...)
add("media.any", SUCCESS + "/content/*~1*", "excluded", {})
add("media.range", SUCCESS + "/content/application~1*", "excluded")
add("media.json", POST + "/responses/201/content/application~1json", "response")
add("media.suffix", CHECKS + "/requestBody/content/application~1vnd.store.product+json", "product")
add("discriminator.implicit", SCHEMAS + "Shipment/discriminator/propertyName", "composition", "mode")
add("discriminator.explicit", SCHEMAS + "Payment/discriminator/mapping/card", "union", "#/components/schemas/CardPayment")

# Patterned fields, mutually exclusive variants, reference locations and interactions.
for section, path in {
    "path": GET, "path-template": SINGLE, "webhook": "/webhooks/inventoryAdjusted",
    "status": POST + "/responses/201", "response-header": POST + "/responses/201/headers/Location",
    "encoding-header": BODY + "/multipart~1form-data/encoding/document/headers/X-Part-Id",
    "request-media": CHECKS + "/requestBody/content/application~1vnd.store.product+json",
    "response-media": CHECKS + "/responses/202/content/application~1vnd.store.product+json",
    "callback": PARTNER + "/callbacks/onStatus", "callback-expression": COMP + "/callbacks/OrderNotification",
    "variable": "/servers/1/variables/port", "example": COMP + "/examples/OrderExample",
    "link": POST + "/responses/201/links/follow", "security": "/security/0/StoreRole",
    "scope": FLOW + "authorizationCode/scopes/manage",
}.items():
    add("map." + section, path, "components", [] if section == "security" else ...)
for section, path, target in (
    ("securityScheme", AUTH + "AlternateStoreRole", "securitySchemes/StoreRole"),
    ("pathItem", "/webhooks/inventoryAdjusted", "pathItems/InventoryEvent"),
    ("callback", PARTNER + "/callbacks/onStatus", "callbacks/OrderNotification"),
    ("example", COMP + "/requestBodies/OrderInput/content/application~1json/examples/small", "examples/OrderExample"),
    ("link", POST + "/responses/201/links/follow", "links/OrderById"),
    ("response", GET + "/responses/200", "responses/Orders"),
    ("requestBody", POST + "/requestBody", "requestBodies/OrderInput"),
    ("parameter", SINGLE + "/parameters/0", "parameters/OrderId"),
    ("header", POST + "/responses/201/headers/ETag", "headers/ETag"),
    ("schema", ORDER + "address", "schemas/Address"),
):
    add("local." + section, path + "/$ref", "components", "#/components/" + target)
for name, path, expected in (
    ("authenticated", "/x-openapi-mediator/authorization/authenticated", True),
    ("roles", POST + "/x-roles", ["writer"]),
    ("kind", "/paths/~1orders~1search/post/x-openapi-mediator/kind", "query"),
    ("messageName", "/paths/~1orders~1search/post/x-openapi-mediator/name", "SearchOrders"),
    ("schemaName", SCHEMAS + "ProductNode/x-openapi-mediator/name", "ProductTree"),
    ("generate", PARTNER + "/x-openapi-mediator/generate", False),
):
    add("extension." + name, path, "operation", expected)
add("object.free", PROPS + "anything", "product", {})
add("object.map", PROPS + "metadata/additionalProperties", "product", True)
add("object.typed", ORDER + "weights/additionalProperties", "body")
add("object.extensions", ORDER + "labels/additionalProperties", "body")
add("object.closed", PRODUCT + "/additionalProperties", "product", False)
add("object.recursive", SCHEMAS + "ProductNode/properties/children/items/$ref", "product", "#/components/schemas/ProductNode")
add("parameter.override", STOCK + "/parameters/0/schema/default", "stock", 2)
add("parameter.inherited", STOCK.removesuffix("/get") + "/parameters/1/schema/default", "stock", 10)
add("parameter.default", GET + "/parameters/0/schema/default", "binding", 10)
add("request.optional", "/paths/~1orders~1search/post/requestBody/required", "body", False)
add("header.optional", SINGLE + "~1status/patch/responses/200/headers/X-Note", "headers")
add("response.multiple", "/paths/~1submissions/post/responses", "response")
add("union.anyOf-discriminator", SCHEMAS + "ContactChoice/anyOf", "composition")
add("union.anyOf-mapping", SCHEMAS + "ContactChoice/discriminator/mapping/desk", "composition", "#/components/schemas/DeskContact")
add("request.nullable-required", "/paths/~1checks~1remark/put/requestBody/required", "body", True)
add("response.nullable", "/paths/~1checks~1remark/put/responses/200/content/application~1json/schema/type/1", "response", "null")
add("union.structural", ORDER + "delivery/oneOf", "composition")
add("union.tokens", SCHEMAS + "SearchValue/oneOf", "composition")
add("union.literal", "/paths/~1orders~1search/post/requestBody/content/application~1json/schema/properties/selector/anyOf", "composition")
add("union.null", "/paths/~1orders~1search/post/requestBody/content/application~1json/schema/properties/channel/anyOf/1/type", "composition", "null")
add("scope.empty", PARTNER + "/security/2/Basic", "security", [])
add("scope.named", PARTNER + "/security/0/Partner", "security", ["orders", "manage"])
add("http.basic", AUTH + "Basic/scheme", "security", "basic")
add("http.bearer", AUTH + "Bearer/scheme", "security", "bearer")
add("binary.raw", BODY + "/application~1octet-stream", "excluded", {})
add("binary.encoded", PROPS + "attachment/contentEncoding", "product", "base64")
add("binary.part", BODY + "/multipart~1form-data/schema/properties/document/contentMediaType", "excluded", "application/pdf")
add("schema.extension", SCHEMAS + "ProductNode/x-openapi-mediator/name", "product", "ProductTree")

# Exercise the same user extension in every extensible object category.
# Paths point at the actual object. The test injects the extension into a private copy.
LOCATIONS = {
    "info": "/info", "contact": "/info/contact", "license": "/info/license",
    "server": "/servers/1", "server-variable": "/servers/1/variables/port", "components": COMP,
    "paths": "/paths", "path-item": ORDERS, "operation": GET, "external-documentation": "/externalDocs",
    "parameter": GET + "/parameters/0", "request-body": CHECKS + "/requestBody",
    "media-type": CHECKS + "/requestBody/content/application~1vnd.store.product+json",
    "encoding": BODY + "/multipart~1form-data/encoding/document", "responses": GET + "/responses",
    "response": POST + "/responses/201", "callbacks": COMP + "/callbacks/OrderNotification",
    "example": COMP + "/examples/OrderExample", "link": COMP + "/links/OrderById",
    "header": COMP + "/headers/ETag", "tag": "/tags/0", "security-scheme": AUTH + "Basic",
    "oauth-flows": AUTH + "Partner/flows", "schema": PRODUCT, "xml": SCHEMAS + "XmlEnvelope/xml",
    "discriminator": SCHEMAS + "Payment/discriminator",
}
for category, path in LOCATIONS.items():
    add("extensible." + category, path, "extensible")

add("xml.item", SCHEMAS + "XmlEnvelope/properties/labels/items/xml/name", "xml", "label")
