# Store feature coverage

Build the [sample](../README.md#try-store) before inspecting the Generated folders. The host reads the compiled application through Mediator. Its local demonstration identity is set by the `X-Store-Role` header in Development. A writer can reach the role-protected operations. The security examples also use independent bearer, query and cookie schemes. Each HTTP assertion checks the status code and the change in the handler dispatch counter.

See [schema projections](../tests/AutoStack.OpenAPIMediator.IntegrationTests/SchemaTests.cs), [cross-file scope and custom vocabularies](../tests/AutoStack.OpenAPIMediator.IntegrationTests/DynamicTests.cs), [nested queries](../tests/AutoStack.OpenAPIMediator.IntegrationTests/WireStyleTests.cs), [mixed responses](../tests/AutoStack.OpenAPIMediator.IntegrationTests/ExchangeSequenceTests.cs) and [static document coverage](../tests/AutoStack.OpenAPIMediator.IntegrationTests/StaticOpenApiTests.cs).

## Verification by feature

| Example | Source | HTTP checks |
| --- | --- | --- |
| `GET /api/exchange/delivery` | [Typed response branches](../samples/Store.Application/Exchange.cs) | [JSON, NDJSON, JSON sequences, SSE, custom headers and empty results](../tests/AutoStack.OpenAPIMediator.IntegrationTests/ExchangeSequenceTests.cs) |
| `POST /api/exchange/relay` | [Streaming Mediator command](../samples/Store.Application/Exchange.cs) | [Negotiation, malformed initial record and incomplete transfer](../tests/AutoStack.OpenAPIMediator.IntegrationTests/StreamUploadTests.cs) |
| `GET /api/catalog/wire/nested` | [Bracket notation and arrays](../samples/Store.Application/Wire.cs) | [Nested inputs, index ordering and validation](../tests/AutoStack.OpenAPIMediator.IntegrationTests/WireStyleTests.cs) |
| `POST /api/catalog/classify` | [Typed oneOf and anyOf matches](../samples/Store.Application/Catalog.cs) | [Overlap, no match and unique object arrays](../tests/AutoStack.OpenAPIMediator.IntegrationTests/SchemaTests.cs) |
| `POST /api/catalog/tree` | [Referenced tree](../samples/contracts/catalog/models/Tree.json) | [Recursive dynamic override](../tests/AutoStack.OpenAPIMediator.IntegrationTests/DynamicTests.cs) |
| `POST /api/catalog/packs` | [Registered inventory keyword](../samples/Store.Api/CatalogVocabulary.cs) | [Custom and standard checks](../tests/AutoStack.OpenAPIMediator.IntegrationTests/DynamicTests.cs) |

| Area | Store evidence |
| --- | --- |
| Local YAML and JSON references, recursion, content parameters, response headers, callback delivery and webhook receiver | [Catalog HTTP tests](../tests/AutoStack.OpenAPIMediator.IntegrationTests/CatalogTests.cs) |
| 35 wire examples, escaped separators, missing and invalid values | [Style tests](../tests/AutoStack.OpenAPIMediator.IntegrationTests/WireStyleTests.cs) |
| Conditional validation, dependencies, dynamic scope, tuples and overlapping alternatives | [Schema tests](../tests/AutoStack.OpenAPIMediator.IntegrationTests/SchemaTests.cs) |
| Incremental JSON and event ingestion, malformed records and size limits | [Upload tests](../tests/AutoStack.OpenAPIMediator.IntegrationTests/StreamUploadTests.cs) |
| Local package, native HTTP, design-time generation and benchmarks | [Release checks](release.md) |

## Security cases

Each GET under `/access/` carries an `x-security-cases` list. The [HTTP theory](../tests/AutoStack.OpenAPIMediator.IntegrationTests/ExchangeSecurityTests.cs) reads the actual sample files, builds a request for each row and checks its status and dispatch count. The fixture generates credentials at runtime. A `token` string selects a signed token profile or specifies the scope claim. A `subject` checks which principal reached the endpoint. TLS cases select `registered` or `other`. Both clients complete the TLS handshake. Only the registered client can satisfy the application scheme.

| Contract | Routes | HTTP cases |
| --- | ---: | ---: |
| [3.0 JSON](../samples/contracts/warehouse.openapi.json) | 4 | 13 |
| [3.1 YAML](../samples/contracts/store.openapi.yaml) | 2 | 9 |
| [3.2 YAML](../samples/contracts/store32.openapi.yaml) | 24 | 138 |

The 3.2 document has 31 additional `x-application-token-cases` in the [application token suite](../tests/AutoStack.OpenAPIMediator.IntegrationTests/ExchangeApplicationTokenTests.cs). The suite signs each claim set and checks dispatch counts against an opted-in Exchange host. Separate checks cover the shared Shop scheme in Warehouse, a custom identity marker and invalid configuration.

The 3.2 document also carries 22 `x-invalid-security-cases`. The [compiler tests](../tests/AutoStack.OpenAPIMediator.Generator.Tests/SecurityTests.cs) apply each variant separately to a minimal operation using the sample's schemes. Each must produce its expected diagnostic and no endpoint. The [independent audit](../tests/Specification/audit32.py) checks scenario counts, response codes and scheme references.

Run just these tests from the repository root after a Release build.

```sh
dotnet test tests/AutoStack.OpenAPIMediator.IntegrationTests -c Release --no-build --filter FullyQualifiedName~ExchangeSecurityTests
dotnet test tests/AutoStack.OpenAPIMediator.Generator.Tests -c Release --no-build --filter FullyQualifiedName~Invalid_sample_security
```

## OpenAPI 3.2 YAML

[Exchange contract](../samples/contracts/store32.openapi.yaml) with prefix `/api/exchange`. The [3.2 field index](openapi-32-coverage.md) links each new fixed field to an example and a named integration test.

| Request | Observable behavior |
| --- | --- |
| GET /access/inventory, /access/export | Signed JWT access tokens, one or multiple scopes, invalid issuer, audience, signature and expiry |
| GET /access/combined, /access/either | OAuth and a header role. Combined replaces reader with writer or manager on the key and keeps the inventory scope. Either uses native alternatives. |
| GET /access/public, /access/optional | Anonymous override and optional scoped identity |
| GET /access/write | OAuth scope plus either writer or manager via `x-roles` |
| GET /access/role-alternatives | Check the role against each qualifying security alternative independently |
| GET /access/directory, /access/alternatives | OIDC profile scope with a required role on Directory and scope-only alternatives |
| GET /access/basic, /access/bearer | Basic role replacement and empty Bearer role override, malformed headers, issuer and challenge |
| GET /access/certificate, /access/signed-export | Certificate role replacement and a separate certificate with two token scopes |
| GET /access/nested, /access/policy | Compound alternatives, branch isolation and scheme-specific host policy |
| GET /access/no-scope, /access/alias | Authentication without scope requirements and a locally referenced scheme |
| GET /access/anonymous, /access/inherited | Empty requirement and inherited header authentication |
| GET /access/header, /access/query, /access/cookie | Separate header, query and cookie credentials |
| GET /access/keys | Query and cookie credentials both required |
| QUERY /catalog | JSON body on a query, reusable media, scopes and tag metadata |
| REPORT /catalog, PURGE /catalog | Custom query and protected command, 403 before dispatch |
| TRACE /trace | Explicit TRACE route with empty response |
| GET /selection, /selection-json | Whole form and JSON queries, repeated tags, escaping and validation |
| GET /encoded, /search-path | Pipe-delimited fields, embedded JSON, preserved JSONPath expression |
| GET /preferences, /cookies/{key}, /compact | Scalar defaults, exploded and compact cookies, reserved characters |
| POST /notices | Known, missing, unknown and duplicate discriminator values |
| GET /events, /lines | SSE, JSON Lines, NDJSON and JSON text sequences with Accept negotiation |
| POST /entries | Four sequential request media, streaming command and JSON Lines output |
| POST /event-batch, /numbers | SSE input, combined array and item constraints |
| POST /ticket | XML elements, attributes, text, CDATA, wrapped and unwrapped arrays |
| POST /form | URL-encoded body, typed fields and repeated values |
| POST /parts, /parcel, /manifest | Positional, nested and binary multipart content with required headers |

## OpenAPI 3.1 YAML

[Store contract](../samples/contracts/store.openapi.yaml) with prefix `/api/v1`

| Request | Observable behavior |
| --- | --- |
| GET /access/partner, /access/partner-certificate | Multiple OAuth scopes alone or with client certificate |
| HEAD /orders | Inherited authorization, typed X-Count header before and after creation, empty body |
| OPTIONS /orders | Explicit anonymous access, Allow header array, empty 204 |
| GET /checks/{zone} | Inherited route enum, overridden limit, repeated integer enums, simple header arrays and wire names |
| PUT /checks/remark | Required nullable JSON, omitted versus explicit null, literal null response and exact string limits |
| POST /checks/contact | Discriminated anyOf, POST query override, email and number validation, strict alternatives and duplicate tags |
| POST /checks | Vendor JSON, directional models, recursive validation, typed formats, required input, 202 and default problem metadata |
| GET /orders | Authenticated reads, repeated query parameters, defaults, filtering, pagination, strict string enum |
| GET /orders/{orderId} | Inherited path parameter, UUID binding, handwritten realtime interface, middleware 404 |
| POST /orders | Writer role, nested request validation, typed 201, Location, ETag, problem metadata |
| PUT /orders/{orderId} | Route and JSON in one message, single DTO result |
| PATCH /orders/{orderId}/status | If-Match, stale precondition, omitted and null PATCH members, optional response header |
| DELETE /orders/{orderId} | Unit result, empty 204 |
| POST /orders/search | Query override, operation name override, optional JSON, numeric versus string tokens, UUID versus literal, nullable alternative, implicit discriminator |
| POST /payments | Explicit discriminator mapping, late tags, branch validation, single serialized tag |
| POST /submissions | Closed result alternatives, JSON 201 or header-only 202 |
| GET /summary | Parameterless query and request cancellation |
| GET /health-information | Anonymous override with inherited root protection |
| GET /exports/{id} | Generated binary download, partial and unsatisfiable byte ranges |
| POST /files/hash and /files/form | [Raw and multipart files](../tests/AutoStack.OpenAPIMediator.IntegrationTests/BinaryTests.cs) |
| GET /representations | [Status ranges, headers and wildcard media](../tests/AutoStack.OpenAPIMediator.IntegrationTests/RepresentationTests.cs) |
| POST /labels | [Six content types with typed cases](../tests/AutoStack.OpenAPIMediator.IntegrationTests/BodyChoiceTests.cs) |
| POST /formats | [Twelve format checks](../tests/AutoStack.OpenAPIMediator.IntegrationTests/FormatTests.cs) |

[Lifecycle tests](../tests/AutoStack.OpenAPIMediator.IntegrationTests/StoreTests.cs) lead through the application. [Validation](../tests/AutoStack.OpenAPIMediator.IntegrationTests/ValidationTests.cs) covers nested constraints, closed objects, typed extensions, compatible allOf fragments, structural oneOf, decimals and Unicode lengths. [Composition](../tests/AutoStack.OpenAPIMediator.IntegrationTests/CompositionTests.cs) covers nullable and disjoint choices. [Header tests](../tests/AutoStack.OpenAPIMediator.IntegrationTests/HeaderTests.cs) inject invalid results into the actual endpoint delegate to verify atomic header checks.

## OpenAPI 3.0 JSON

[Warehouse contract](../samples/contracts/warehouse.openapi.json) with prefix `/api/warehouse` and [handlers](../samples/Store.Application/Warehouse.cs)

| Request | Observable behavior |
| --- | --- |
| GET /access/warehouse, /access/guest | OAuth combined with inherited writer role and anonymous override |
| GET /access/any-user, /access/reader | Empty role override for authenticated users and replacement with reader |
| GET /bins/{zone} | Enum route, parameter override, numeric enum query array, simple header array, parameter descriptions, deprecation, typed response headers |
| POST /batches | Vendor JSON, date/time, URI, binary data encoded as base64, numeric formats, free JSON, nested arrays, direction-specific input/output records, generated Location, middleware-owned correlation headers, default response metadata |
| POST /tree | Recursive named schema with name override, validation paths, depth rejection and 100-error limit |
| GET /remark | Root writer role, default parameter and explicit JSON null response |
| POST /remark | Missing body versus present null, empty string and maximum length |
| POST /metrics | Typed dictionary with exclusive numeric minimum and decimal multiple, 202 with count header |
| POST /variant | Disjoint boolean, array and recursive object alternatives |
| PUT /attributes | Free-form dictionary retaining nested JSON values and enforcing property counts |

See [Warehouse](../tests/AutoStack.OpenAPIMediator.IntegrationTests/WarehouseTests.cs), [batch](../tests/AutoStack.OpenAPIMediator.IntegrationTests/BatchTests.cs), [presence](../tests/AutoStack.OpenAPIMediator.IntegrationTests/PresenceTests.cs) and [metadata](../tests/AutoStack.OpenAPIMediator.IntegrationTests/EndpointTests.cs) tests.

## Specification checks

The [field index](openapi-31-coverage.md) points to examples and tests. The [primary YAML](../samples/contracts/store.openapi.yaml) includes the live operations and intentionally excluded examples. The [alternate YAML](../samples/contracts/store.variants.yaml) carries the URL license alternative, a path item reference, link expression combinations and an external reference. The alternate file is an audit fixture. Registering it with the generator is an OAM004 error.

The partner upload, TRACE example and inventoryAdjusted webhook remain unmapped. [Catalog](../samples/contracts/catalog.openapi.yaml) adds a mapped entryChanged webhook, a callback sender, mixed-file recursion, all 35 serialization variants and advanced JSON requests. [Exchange](../samples/contracts/store32.openapi.yaml) exercises five incremental upload media types. See the [advanced guide](advanced.md). The [compiler probes](../tests/AutoStack.OpenAPIMediator.Generator.Tests/StoreFeatureTests.cs) take individual fields from the document and compile them in isolation. The [interaction checks](../tests/AutoStack.OpenAPIMediator.Generator.Tests/StoreInteractionTests.cs) combine security schemes, callbacks and nested constraints. The [HTTP checks](../tests/AutoStack.OpenAPIMediator.IntegrationTests/MethodTests.cs) verify excluded routes stay unreachable. These tests never contact a partner, identity provider or example URL.

See the [ASP.NET Core export comparison](store-export.md) for the two framework-generated documents and the differences from the source contracts.

## Reproduce verification

```sh
dotnet restore --locked-mode
dotnet build -c Release --no-restore
dotnet test -c Release --no-build
```

Run the independent audit from the repository root in a Python 3.14 environment.

```sh
python -m pip install -r tests/Specification/requirements.txt
python -B tests/Specification/audit.py -v
python -B tests/Specification/matrix.py
python -B tests/Specification/audit32.py -v
python -B tests/Specification/static-documents.py
```

The static document check starts the Release sample on loopback and validates each served document against its version. The audits download five official schemas and vocabularies into `artifacts/spec` on first use and verify their SHA-256 hashes on every run. Once those are cached they run offline. For a single field, append a name such as `Fields.test_schema_minLength` to the audit command. For the corresponding negative test use `Inventory.test_wrong_type_schema_minLength`. For the endpoint run `dotnet test tests/AutoStack.OpenAPIMediator.IntegrationTests -c Release --filter FullyQualifiedName~Product_rejects_each_invalid_field`.

The package suite installs a unique local version in a temporary cache, exercises each project layout against the HTTP suite and checks removal of generated types after a contract edit. Unsupported contracts have separate [compiler tests](../tests/AutoStack.OpenAPIMediator.Generator.Tests) because an intentionally invalid document would prevent the sample from starting. See [the consumer guide](support.md) for scope.
