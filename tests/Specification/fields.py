"""Bindings between normative fields and independently selected sample examples."""
from dataclasses import dataclass

STORE = "store.openapi.yaml"
ALT = "store.variants.yaml"
ORDERS = "/paths/~1orders"
GET = ORDERS + "/get"
POST = ORDERS + "/post"
SINGLE = ORDERS + "~1{orderId}"
PARTNER = "/paths/~1partners~1{segment}~1{area}/post"
PARAM = PARTNER + "/parameters"
BODY = PARTNER + "/requestBody/content"
SUCCESS = PARTNER + "/responses/2XX"
COMP = "/components"
SCHEMAS = COMP + "/schemas/"
AUTH = COMP + "/securitySchemes/"
FLOW = AUTH + "Partner/flows/"
CHECKS = "/paths/~1checks/post"
STOCK = "/paths/~1checks~1{zone}/get"
MANIFEST = SCHEMAS + "PartnerManifest"
PRODUCT = SCHEMAS + "Product"
PROPS = PRODUCT + "/properties/"
ORDER = SCHEMAS + "OrderInput/properties/"
ALT_LINK = "/components/pathItems/Exchange/post/responses/200/links/follow"


@dataclass(frozen=True)
class Case:
    path: str
    evidence: str
    document: str = STORE
    expected: object = ...


CASES = {}


def add(key, path, evidence, expected=..., doc=STORE):
    if key in CASES:
        raise ValueError(f"Repeated feature {key}")
    CASES[key] = Case(path, evidence, doc, expected)


def fields(group, base, names, evidence, doc=STORE):
    for name in names.split():
        add(group + "." + name, base + "/" + name, evidence, doc=doc)


fields("root", "", "openapi info jsonSchemaDialect servers paths webhooks components security tags externalDocs", "document")
fields("info", "/info", "title summary description termsOfService contact license version", "document")
fields("contact", "/info/contact", "name url email", "document")
fields("license", "/info/license", "name identifier", "document")
fields("license", "/info/license", "url", "alternate", ALT)
fields("server", "/servers/1", "url description variables", "server")
fields("server-variable", "/servers/1/variables/region", "enum default description", "server")
fields("components", COMP, "schemas responses parameters examples requestBodies headers securitySchemes links callbacks pathItems", "components")
fields("tag", "/tags/0", "name description externalDocs", "document")
fields("external-documentation", GET + "/externalDocs", "description url", "document")
fields("path-item", ORDERS, "summary description servers", "server")
fields("path-item", SINGLE, "parameters", "binding")
fields("path-item", "/paths/~1exchange~1{id}", "$ref", "alternate", ALT)
fields("path-item", ORDERS, "get post head options", "methods")
fields("path-item", SINGLE, "put delete", "methods")
fields("path-item", SINGLE + "~1status", "patch", "methods")
fields("path-item", "/paths/~1examples~1diagnostics", "trace", "excluded")
fields("operation", GET, "summary description externalDocs tags operationId parameters responses servers security", "operation")
fields("operation", POST, "requestBody", "body")
fields("operation", STOCK, "deprecated", "stock")
fields("operation", PARTNER, "callbacks", "callback")
fields("parameter", GET + "/parameters/2", "name in description required deprecated example schema", "binding")
fields("parameter", GET + "/parameters/1", "style explode", "binding")
fields("parameter", PARAM + "/1", "allowReserved allowEmptyValue", "excluded")
fields("parameter", PARAM + "/0", "examples", "excluded")
fields("parameter", PARAM + "/5", "content", "excluded")
fields("request-body", COMP + "/requestBodies/OrderInput", "description content required", "body")
fields("media-type", CHECKS + "/requestBody/content/application~1vnd.store.product+json", "schema example", "product")
fields("media-type", COMP + "/requestBodies/OrderInput/content/application~1json", "examples", "examples")
fields("media-type", BODY + "/multipart~1form-data", "encoding", "excluded")
fields("encoding", BODY + "/multipart~1form-data/encoding/document", "contentType headers", "excluded")
fields("encoding", BODY + "/application~1x-www-form-urlencoded/encoding/codes", "style explode allowReserved", "excluded")
fields("responses", CHECKS + "/responses", "default", "product")
fields("response", POST + "/responses/201", "description headers content", "response")
fields("response", POST + "/responses/201", "links", "link")
fields("example", COMP + "/examples/OrderExample", "summary description value", "examples")
fields("example", COMP + "/examples/RemoteOrder", "externalValue", "examples")
fields("link", COMP + "/links/OrderById", "operationId parameters description server", "link")
fields("link", SUCCESS + "/links/retry", "operationRef requestBody", "link")
fields("header", COMP + "/headers/ETag", "description required deprecated style explode schema example", "headers")
fields("header", SUCCESS + "/headers/X-Data", "content", "excluded")
fields("header", SUCCESS + "/headers/X-Tracking", "examples", "excluded")
fields("reference", SINGLE + "/get/responses/200", "$ref summary description", "components")
fields("security-scheme", AUTH + "StoreRole", "type description name in", "security")
fields("security-scheme", AUTH + "Bearer", "scheme bearerFormat", "security")
fields("security-scheme", AUTH + "Directory", "openIdConnectUrl", "security")
fields("security-scheme", AUTH + "Partner", "flows", "security")
fields("oauth-flows", AUTH + "Partner/flows", "implicit password clientCredentials authorizationCode", "security")
for flow in ("implicit", "password", "clientCredentials", "authorizationCode"):
    names = "refreshUrl scopes"
    if flow in ("implicit", "authorizationCode"):
        names += " authorizationUrl"
    if flow != "implicit":
        names += " tokenUrl"
    fields("flow." + flow, FLOW + flow, names, "security")
fields("xml", SCHEMAS + "XmlEnvelope/xml", "name namespace prefix", "xml")
fields("xml", SCHEMAS + "XmlEnvelope/properties/id/xml", "attribute", "xml")
fields("xml", SCHEMAS + "XmlEnvelope/properties/labels/xml", "wrapped", "xml")
fields("discriminator", SCHEMAS + "Payment/discriminator", "propertyName mapping", "union")
fields("schema", SCHEMAS + "Payment", "discriminator", "union")
fields("schema", SCHEMAS + "XmlEnvelope", "xml", "xml")
fields("schema", MANIFEST, "externalDocs", "document")
fields("schema", MANIFEST + "/properties/legacy", "example", "examples")
