# Advanced contract features

## Multiple files

Declare roots and their dependencies in every generating project. Both configured roots and reference-only files can be link targets. A reference-only input generates no registration.

```xml
<OpenApiMediatorDocument Include="contracts/catalog.openapi.yaml" Name="Catalog" Namespace="Store.Catalog" />
<OpenApiMediatorDocument Include="contracts/store.openapi.yaml" Name="Store" Namespace="Store" />
<OpenApiMediatorReference Include="contracts/catalog/**/*.yaml;contracts/catalog/**/*.json" />
```

Relative paths resolve against the file containing each reference. Use exact casing, JSON Pointers and YAML or JSON extensions. Remote URLs, absolute paths and undeclared files fail with OAM004. Schema imports receive a component name from the last pointer token or file stem. Reused targets share a name and recursive schemas remain references. Ordinary reference cycles fail. The generator consumes only Roslyn inputs and never loads a remote schema.

## Binding

See [Catalog](../samples/contracts/catalog.openapi.yaml) for 35 path, header and query style variants and a mixed cookie, query and header operation. The generated endpoint handles matrix, label, simple, form, space-delimited, pipe-delimited and deepObject styles. Use named scalar fields for exploded objects and flat bracket keys such as `item[x]=1&item[y]=2`. For nested deepObject fields use bracket segments such as `filter[items][0][sku]=pen`. Use contiguous zero-based indices for object arrays. Scalar arrays also accept repeated keys. Nested keys have a 64-segment limit. Empty, duplicate scalar, sparse and mixed array encodings fail before dispatch. Duplicate scalar keys and malformed tuples fail before dispatch. Use simple response header objects for flat scalar fields and JSON content for nested values. Header output still rejects control characters.

## Structural validation

Generated endpoints reject repeated single-valued inputs with HTTP 400 before dispatch. Two identical values count as two. Names are scoped to their parameter location. For example, a route id and a query id are independent. Query names follow ASP.NET Core decoding and case matching. Repeated cookies, matrix parameters, form fields and file parts follow the declared shape. Arrays retain the repetition rules of their encoding.

For scalar headers the guard checks both separate header lines and comma-separated lists, including middleware-owned headers. Quote a literal comma in a string header. Object and JSON header values use their own delimiters. Authentication and middleware may reject a request earlier.

The generated Add{Document}Json registration disables duplicate properties in the host's HTTP JSON options. This affects every endpoint using those options. Send one array property with multiple elements instead of repeating its name. JSON-encoded parameters and parts also reject duplicate properties.

The host for advanced JSON request schemas needs an explicit reference to `JsonSchema.Net` (tested with the MIT-licensed 7.3.1). Regular contracts do not need it. Catalog demonstrates its use with `PartnerManifest` and `MatchAlternatives`. A request needing whole-instance validation gets a generated record with the original `JsonElement Raw` and typed members. Overlapping alternatives retain every matching `Case1`, `Case2` and subsequent case. Tuple members use `Item1`, `Item2` and so on. The classifier example returns the numeric matches and selected destination. The generated validator loads the schema once and evaluates each payload before dispatch. This preserves the exact set of properties when several alternatives match. Typed messages and generated validation remain the default for representable records and unions.

The tests cover conditions, dependent schemas, dependent required fields, pattern properties, property names, contains limits, recursive local dynamic anchors, heterogeneous nested tuples, boolean schemas and unevaluated fields and items. Use relative `$dynamicRef` targets in declared inputs. [Tree.json](../samples/contracts/catalog/models/Tree.json) defines the resource and Catalog demonstrates a recursive override. The generator embeds resources without network access. For custom vocabularies declare a dialect under components.schemas with an absolute `$id` and `$vocabulary`, then reference that ID via the request schema’s `$schema`. Register the implementations in the host before serving requests. [CatalogVocabulary.cs](../samples/Store.Api/CatalogVocabulary.cs) shows an AOT-compatible pack size keyword. Required vocabulary registrations are checked before dispatch. Application handlers own business rules.

## Authentication

Call the generated `AuthenticationBuilder` extension for each API key, Basic or client certificate scheme. Pass a validator returning an authenticated principal or null. [Store.Api](../samples/Store.Api/Program.cs) demonstrates callbacks for all three key locations, HTTPS Basic and mutual TLS. Trust, credential verification, TLS negotiation and client certificate chain checks belong to the host. Store uses development-only values. Register a shared scheme once. A local authenticated selector retains inherited roles. Inspect effective alternatives, scopes and roles through `AutoStack.OpenAPIMediator.Generated.SecurityMetadata` on secured endpoints. JWT registration and application-token rules are described in [support](support.md).

## Webhooks and callbacks

Set `x-openapi-mediator: {route: /events/entry}` on a webhook operation to opt into a generated local receiver under the document prefix. The receiver follows the same binding, validation, authorization and Mediator path as ordinary operations. Webhooks without routes remain documentation.

For a JSON callback operation set `x-openapi-mediator: {generate: true}`. The generator emits a typed sender and keeps the runtime expression available to the host. Configure a trusted destination as the full base address of a dedicated HttpClient. The sender uses that address and never follows an incoming callback URL on its own. The host chooses authentication, redirect policy and destination allowlists. Dispose the returned response and handle retries explicitly. The sample sends a valid payload and an invalid payload to the local webhook.

## Binary transfers

Use `application/octet-stream` or a string schema with `format: binary` for raw file content. Handlers consume the request-owned `Stream` asynchronously within the request and return an independently owned response stream. The endpoint transfers response disposal to ASP.NET Core. Seekable GET responses support ranges. Unconstrained raw transfers pass the original stream through. For declared byte lengths, check Content-Length or buffer the necessary prefix of a chunked request and rewind before dispatch. Server limits and cancellation still apply.

For multipart forms use a binary property or array of binary properties and declare accepted media in encoding. The generated form record exposes typed `Fields` alongside files with `FileName`, `ContentType`, `Length` and `OpenReadStream()`. Dispose each opened stream within the handler. Treat file names and declared media types as untrusted. ASP.NET Core form parsing uses its configured buffering and limits. Use raw bodies for incremental processing.

## Alternative request and response representations

See `POST /api/v1/labels` for one command accepting JSON, XML, URL-encoded form data, multipart, plain text or a raw stream. Pattern match the generated Input record in the handler. The endpoint selects the request case by Content-Type and validates it before dispatch.

`GET /api/v1/representations` demonstrates exact status codes alongside `2XX`. The range result takes a status code. Exact mappings take precedence and 204 and 205 cannot carry a body. The generator selects concrete JSON, text or octet-stream media for compatible wildcard ranges. Each result case identifies its representation and an unacceptable selection returns 406.

## Mixed responses

A pure sequence uses Mediator stream dispatch. With headers or alternative successes the handler returns a typed result through ordinary dispatch. A sequence case carries `IAsyncEnumerable<T>` and the endpoint writes the headers before enumeration. See `GetDelivery` in [Exchange](../samples/Store.Application/Exchange.cs).

## Streaming uploads

On an OpenAPI 3.2 operation set `x-openapi-mediator: {upload: stream}` with a required sequence body and `itemSchema`. Store exercises JSON Lines, NDJSON, JSON text sequences, a vendor sequence and SSE. The handler receives an `IAsyncEnumerable<T>` and must enumerate it once through completion before returning an ordinary response. Each item is decoded and validated before delivery. For a streaming response the Mediator stream handler can consume and yield records incrementally as shown by `RelayEntries`. An invalid record returns 400 before response headers are committed. After streaming starts the endpoint aborts the transfer on an invalid record. Defer irreversible work until completion or apply transactional semantics. Request cancellation flows through the iterator.

The opt-in reader has no total record cap. A 4,194,304-character per-record limit and normal server request-size limits still apply. The default buffered mode retains its total limits and rejects the entire invalid batch before dispatch.
