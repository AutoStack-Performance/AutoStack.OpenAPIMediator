# AutoStack.OpenAPIMediator product requirements

## Host integration

For independent ASP.NET Core exports, With{Name}BindingMetadata must use the registered operation ID and effective security metadata. Keep alternative groups separate, preserve each group’s schemes, optional access, roles and delegated scopes, and generate used scheme definitions without parsing the source at runtime. Keep the complete document overlay separate.

Hide additional C# inputs used for message and convention discovery in Solution Explorer. Keep them available to Roslyn and preserve the original project items and generated source links.

Support shared build conventions for tag-based message namespaces, document-specific endpoint names and header ownership. Maintain public operation IDs and middleware header documentation. Hosts can add registration metadata through endpoint partials and reuse an authenticated principal for single-scheme OAuth2 and OpenID Connect. Support strict identity checks and all-role matching while preserving existing defaults. Accept closed objects expressed with `additionalProperties: {not: {}}` and distinguish object unions by unique required string literals.

**Version 1.0 target · Approved direction · December 14, 2026**

This document describes the intended product. The [delivery milestones](#delivery-milestones) define the evidence required before claiming support. The sample demonstrates the development package. Package availability, passing tests and production readiness require separate verification.

Allow UUID routing by document and tag with operation-level exceptions. Managed hosts using deferred endpoints can supply a typed dispatch partial directly in the endpoint class. Preserve early-output hook configuration and stream ownership.

### Response conventions

Infer related Location paths for same-tag operations with matching resource schema references. Keep explicit templates authoritative and preserve vendor JSON response media types.

Allow a document to opt into automatic application result inference. Derive the result from the resolved success schema after applying header ownership, Location and nullable conventions. Use host JSON options for eligible direct results. Allow compatible message sharing across documents, reject conflicting signatures and preserve explicit result overrides, response hooks and specialized result cases.

Allow opt-in boolean outcomes for bodyless 204 and 404. Support JSON 201 and 202 results with validated Location templates, fixed integer Retry-After delays on 202 and nullable missing resources without writing success headers on errors. Preserve required nulls, distinguish omitted fields and reuse referenced response objects when only their annotations change. Keep enum array element metadata available to ASP.NET OpenAPI without replacing existing schemas.

## Product outcome

A developer changes an OpenAPI operation, builds the application and implements a typed Mediator handler. The compiler supplies the HTTP binding, message types, structural checks, dispatch, response translation and endpoint registration. The developer owns business rules and middleware. A change to a property used by a handler should surface at compile time. An unsupported contract should identify the offending location and an actionable remedy.

The audience is .NET library and application developers using ASP.NET Core Minimal APIs and [Mediator by martinothamar](https://github.com/martinothamar/Mediator). They can author contracts directly or use a producer such as TypeSpec. The input boundary is OpenAPI. This public library has no dependency on any AutoStack application. Use independent examples and fixtures throughout.

### How we measure success

- A clean consumer installs a single generator package from a local feed, references the appropriate Mediator packages, configures its document and maps its endpoints. No extra CLI step or checked-in generated implementation is required.
- An ordinary new operation requires a contract, a handler and any application-specific validation. The generated endpoint binds HTTP parameters and constructs a framework-independent Mediator message.
- A valid request reaches exactly one typed sender call with request cancellation. Invalid inputs and unauthorized requests reach no handler.
- Generated source is inspectable, deterministic and incrementally cached. The runtime loads no OpenAPI parser and uses no generator-owned reflection registry.
- The source contract remains authoritative. HTTP tests check actual behavior, including serialization, headers and authorization. Exporting a byte-identical OpenAPI document is outside scope.

## Consumer contract

The package ID, solution and library namespace use `AutoStack.OpenAPIMediator`. Consumers target `net11.0` and C# 15. Pin initial SDK 11.0.101 with stable patch roll-forward. Use central dependency versions, locked restore, deterministic builds, nullable references and warnings as errors. Target `netstandard2.0` for compiler assemblies and prove compiler-host compatibility in milestone 1.

### Project layout

| Project | Generated outputs | Consumer supplies |
|---|---|---|
| Store.Contracts | `Models` including enums, unions, projections and operation results | Serialization customizations only where compatible |
| Store.Application | `Commands;Queries` | Contracts reference, Mediator.Abstractions, handlers, optional partial members and business validators |
| Store.Api | `Endpoints` including HTTP helpers, structural validation and registration | References to compiled contracts and handler assemblies, Mediator.SourceGenerator, DI, policies and middleware |

Support a compact layout by combining the first two rows. Also support separate command and query assemblies. In each layout the host's Mediator generator sees compiled message and handler types through references. Do not assume another generator can consume ordinary generated source in its own compilation. Diagnose unsupported arrangements where detectable.

Example application project configuration for the planned release follows. Repeat document metadata consistently across projects and select the output flags for each.

```xml
<PropertyGroup>
  <TargetFramework>net11.0</TargetFramework>
  <OpenApiMediatorGenerate>Commands;Queries</OpenApiMediatorGenerate>
</PropertyGroup>
<ItemGroup>
  <PackageReference Include="AutoStack.OpenAPIMediator" Version="1.0.0" PrivateAssets="all" />
  <PackageReference Include="Mediator.Abstractions" Version="3.0.2" />
  <OpenApiMediatorDocument Include="../contracts/store.openapi.yaml"
                           Name="Store" Namespace="Store" RoutePrefix="/api/v1" />
</ItemGroup>
```

- Document path, stable registration name and namespace are required. Support multiple documents. Resolve the prefix from explicit item metadata, then root extension, then an unambiguous server path. With no server use an empty prefix. Reject unresolved or conflicting server paths unless overridden. Never include the server authority or double a prefix.
- MSBuild assets publish configured documents as `AdditionalFiles`, expose item metadata and make settings compiler-visible. Preserve multi-value flags across MSBuild and analyzer configuration. Generation flags are required. `OpenApiMediatorEnabled` defaults to true. `OpenApiMediatorValidateHandlers` defaults to true for endpoint projects and may be disabled for deliberate dynamic registration.
- A host registers Mediator with the relevant assemblies and calls `app.MapStoreEndpoints()`. Return a `RouteGroupBuilder` so callers can apply group conventions. Create one mapping extension per document. Sort registrations by route, method and operation ID. Detect duplicate HTTP method and route combinations even when route parameter names differ.
- Place types in the document namespace under `Models`, `Commands`, `Queries`, `Results` and `Endpoints`. Use original operation IDs for endpoint names. Convert identifiers deterministically to valid PascalCase C# names, handle keywords and leading digits, preserve original wire names, and diagnose collisions. Avoid duplicate Command or Query suffixes.

### Reference operation

```yaml
openapi: 3.1.0
info: { title: Store, version: "1.0.0" }
paths:
  /orders/{orderId}:
    get:
      operationId: GetOrder
      x-roles: [reader, manager]
      parameters:
        - name: orderId
          in: path
          required: true
          schema: { type: string, format: uuid }
      responses:
        '200':
          description: Order found
          content:
            application/json:
              schema: { $ref: '#/components/schemas/Order' }
components:
  schemas:
    Order:
      type: object
      required: [id]
      properties:
        id: { type: string, format: uuid }
```

Expected generated surface, with namespaces and imports omitted for clarity.

```csharp
public sealed partial record Order
{
    [JsonPropertyName("id")]
    public required Guid Id { get; init; }
}

public sealed partial record GetOrderQuery(
    Guid OrderId
) : IQuery<Order>;
```

The generated GET binds `[FromRoute(Name = "orderId")] Guid boundOrderId`, constructs `new GetOrderQuery(boundOrderId)`, injects `[FromServices] ISender sender`, accepts `CancellationToken ct`, requires `Orders.Read` and dispatches through `await sender.Send(message, ct)` after any structural checks. The consumer implements `IQueryHandler<GetOrderQuery, Order>`.

## Input and extensions

Support [OpenAPI 3.0.x](https://spec.openapis.org/oas/v3.0.4.html), [3.1.x](https://spec.openapis.org/oas/v3.1.2.html) and [3.2.x](https://spec.openapis.org/oas/v3.2.0.html) in JSON and YAML within the documented subset. Resolve references within one document and across explicitly registered local inputs for schemas, parameters, headers, request bodies and responses. Merge path and operation parameters by OpenAPI identity. Resolve named recursive models without infinite expansion. Reject invalid cycles, duplicate mapping keys, undeclared or remote references, unknown versions and unsupported semantic features. Do not fetch documents over the network.

| Contract option (under `x-openapi-mediator` unless indicated) | Location | Meaning |
|---|---|---|
| `routePrefix` | Root | Explicit base path |
| `name` | Operation or schema | Override generated base name |
| `kind` | Operation | `command` or `query` |
| `generate` | Security scheme | False leaves registration to the host |
| `generate` | Operation | Defaults true. False excludes that operation |
| `x-roles` (outside `x-openapi-mediator`) | Root or operation | Any listed role on an authenticated user |
| `authorization.policy` | Root or operation | Named ASP.NET Core policy |
| `authorization.authenticated` | Root or operation | True selects the default authenticated policy |
| `authorization.anonymous` | Root or operation | True explicitly permits anonymous access |

Unknown keys in this extension are errors. Ignore unrelated vendor extensions. Interpret extension values as data. Never inject raw C# from contract strings.

When the endpoint project references `Microsoft.AspNetCore.Authentication.JwtBearer`, generate `Add{Name}Authentication` for JWT-capable schemes used by enabled operations. Require one named `Action<JwtBearerOptions>` parameter per distinct scheme, sorted by ordinal scheme name. Include OAuth2, OpenID Connect and HTTP bearer with JWT or unspecified format. Leave aliases and custom handlers to the host. A component security scheme with `x-openapi-mediator: { generate: false }` skips registration only. Keep the corresponding endpoint authorization checks. Apply claim defaults before invoking the callbacks and preserve host default scheme selection.

Application tokens are disabled by default. `Add{Name}Authorization` can enable them per document for OAuth2 and OpenID Connect. Only an explicit application identity with no recognized scope claim and a matching nonempty `x-roles` requirement may substitute a role for delegated scopes. A delegated identity must satisfy all declared scopes and any required role on the same authenticated identity. Reject ambiguous or unknown identity types. Preserve independent authentication requirements, additional policies and anonymous alternatives.

Generate ASP.NET Core authorization from effective OpenAPI security requirements. Use component keys as authentication scheme names. An operation security list replaces the document list. An empty list permits anonymous access and an empty requirement permits anonymous fallback. Try nonempty alternatives in document order. All schemes in a single alternative must succeed. Require every OAuth 2.0 or OpenID Connect scope on an authenticated identity of its own scheme. Require declared roles for other schemes. Never pool scopes from unrelated schemes.

Set `x-roles` directly on the document or operation. `x-roles: [writer, manager]` requires an authenticated user with either role. Names are case-sensitive. An operation-level `x-roles` replaces the document-level `x-roles`. OAuth2 and OpenID Connect always keep their required scopes. For HTTP, API key and mutual TLS schemes, `x-roles` replaces each nonempty native role list. Each such scheme must supply one of the replacement roles itself. `x-roles: []` clears those role checks. Omitting `x-roles` preserves the native requirement for all listed roles. Use `x-roles: []` to clear inherited roles while retaining authentication and any required scopes. Use operation `security: []` for anonymous access. With multiple security alternatives, the role must belong to an identity in a single successful alternative. Duplicate names are ignored. Reject non-string, blank or whitespace-padded names, control characters and combinations with anonymous access or a named policy at the same level (OAM108).

Allow one authorization selector per level. An operation selector overrides the root selector. A named or default policy adds a requirement to the selected branch. Explicit operation-level anonymous or optional security clears an inherited selector. Reject contradictory selectors and missing protection. The host registers authentication handlers under the declared names and owns credential validation, policy definitions and resource ownership checks. Preserve policy-only documents when the security field is absent.

For `generate: false` exclude the operation's message, validator, endpoint, registration and handler checks. Exclude schemas only reachable from skipped operations. Preserve shared models required by enabled operations. Do not require an opted-out operation to satisfy generator-specific binding or authorization restrictions. The consumer may map it manually.

## Wire types and serialization

Use public sealed partial records for concrete models, messages and response cases. Use property-based records for JSON with explicit wire names and init-only members. Use positional records for messages when supported by the binder. Support handwritten partial declarations without changing the HTTP shape.

| Schema | C# representation |
|---|---|
| String, email | `string` with applicable constraints |
| UUID, date, date-time, compatible time, URI | `Guid`, `DateOnly`, `DateTimeOffset`, `TimeOnly`, `Uri` |
| Base64 byte string | `byte[]` |
| Integer int32, int64 or unspecified | `int`, `long`, `long` with checked bounds |
| Float, double, decimal, unspecified number | `float`, `double`, `decimal`, `double` |
| Boolean, array, typed dictionary | `bool`, `T[]`, `Dictionary<string,T>` |
| Explicitly unconstrained JSON | `JsonElement` |
| Homogeneous string or integer enum | Native enum and strict wire-value conversion |

Unknown string formats retain string data with an informational diagnostic. Diagnose unrepresentable structures instead of weakening them to `object`. Preserve exact enum wire values in JSON and parameter binding. Reject unknown cases, numeric inputs for string enums and undeclared integers. Consumers should not need global converters.

### Presence

| Required | Nullable | Accepted inputs |
|---|---|---|
| Yes | No | Present non-null value only |
| Yes | Yes | Present value including explicit null |
| No | No | Omitted or present non-null value |
| No | Yes | Omitted or present value including null |

Normalize 3.0 `nullable` and supported 3.1 and 3.2 null alternatives. Use required members, JSON metadata and presence tracking where necessary. Preserve omission independently from explicit null where the contract distinguishes them, including PATCH. Never infer presence from the CLR default. Test false, zero, empty string and empty collections separately.

Support nested arrays, typed and free-form dictionaries and recursive models. Honor the default additional-property behavior, enforce `additionalProperties: false` and validate typed extension values alongside named properties. Generate distinct `Input` and `Output` projections only when read-only or write-only members make reuse incompatible. Apply required lists in the correct direction.

### Composition

- For discriminated `oneOf` generate a C# 15 closed partial record parent and sealed partial cases. Preserve explicit and unambiguous implicit mappings. Use System.Text.Json metadata or a targeted converter. Emit the discriminator exactly once. Support any valid property order and reject missing, unknown or conflicting cases. Prove exactly one valid branch.
- Generate native unions for mutually exclusive transport and request media cases. Include expected handler errors only when explicitly selected. Distinguish a successful JSON null from a missing resource and keep stored outcome tags off the wire.
- For disjoint discriminator-free alternatives generate a native C# 15 union. Test actual ASP.NET web serializer defaults. Distinguish a numeric token from a numeric string when required. Use an explicit classifier when needed. Use structural object classification only for provably distinct shapes.
- Flatten compatible `allOf` objects with the intersection of constraints. Reject conflicts or changes to closed-object semantics. Support nullable, literal and disjoint representable `anyOf` alternatives. Use whole-instance Draft 2020-12 validation for advanced JSON requests including overlapping anyOf, conditions, dependencies, tuples, local dynamic anchors and unevaluated fields.
- Example targets include `public closed partial record PaymentMethod;` with sealed card and bank cases, and `public union SearchValue(long, string);`. Do not generate inheritance solely from `allOf`.

## HTTP generation

### Messages and binding

Infer `IQuery<T>` for GET, HEAD and OPTIONS and `ICommand<T>` for POST, PUT, PATCH and DELETE. Support explicit overrides, including a POST search returning a query. Bind scalar route, query and header parameters with explicit original names. Support optional parameters, declared defaults, repeated form-style query arrays, supported simple header arrays and one required or optional JSON body.

```csharp
public sealed partial record ChangeOrderStatusCommand(
    Guid OrderId,
    string IfMatch,
    ChangeOrderStatusRequest Input
) : ICommand<ChangeOrderStatusResult>;
```

Generate `[FromRoute]`, `[FromQuery]`, `[FromHeader]` and at most one `[FromBody]` on endpoint method parameters. Preserve wire names and descriptions there. Convert enum tokens, apply defaults and handle absent optional arrays before explicitly constructing the typed command or query. Construct parameterless messages directly. Keep command and query projects free of ASP.NET Core references and binding attributes. Generate style-aware endpoint readers for deepObject, exploded objects, matrix, label, cookie and delimited parameters.

A consumer may extend a generated query in the same assembly and namespace.

```csharp
public sealed partial record GetOrderQuery : ILiveQuery
{
    public Uri QueryUri => new($"/api/v1/orders/{OrderId:D}", UriKind.Relative);
}
```

The consumer owns the entire interface, URI and event mapping. Generate no realtime members. Verify read-only computed members and explicit interface implementations do not change binding. Allow additional constructors that do not conflict with the generated constructor. Diagnose conflicting partial members.

### Request pipeline

1. Emit ordinary typed route methods and native endpoint metadata for names, tags, summaries, descriptions, request media, declared responses and authorization. Include supported parameter descriptions and deprecation metadata.
2. Let ASP.NET Core perform middleware, authentication, authorization and binding. Preserve framework behavior for malformed JSON, missing required inputs and unsupported media types. Handle special binding failures explicitly.
3. Validate supported structural constraints before dispatch. Return 400 validation problem details with original wire paths such as `items[0].quantity`. Unsupported media types return 415. Framework short circuits may have different response bodies.
4. Dispatch exactly once via typed `ISender.Send` using the request cancellation token. Leave transactions, retries, business validation, persistence, idempotency and exception translation to the consumer.
5. Translate the typed response into status, headers and body. Generate concrete typed results where practical. Keep handlers independent of `IResult` and `HttpContext`.

### Structural validation

Reject multiple values for a single-valued input with HTTP 400 before Mediator dispatch, including identical values. Apply the declared serialization style and parameter location. Preserve legal collection encodings. Reject duplicate JSON object members at any depth.

Support required members, nullability, string length by Unicode character, compatible bounded patterns, minimum and maximum, exclusive bounds in both specification versions, multipleOf, array size, supported uniqueness, object property counts, additional-property restrictions, known formats, enums and nested composition. Apply only declared constraints. A required string can be empty when no other rule forbids it.

Share validators for reused schemas. Defer allocating error collections until failure. Use invariant parsing and bounded regex evaluation. Default to 64 levels of validation depth and 100 reported errors, coordinating with the JSON reader. Stop safely and reject inputs that exceed safe traversal. Preserve business validation in handwritten handlers or pipeline behaviors. No runtime FluentValidation dependency.

### Success and error responses

| Successful contract | Mediator output and generated translation |
|---|---|
| Single fixed status with JSON, no handler-supplied headers | Return DTO directly and emit that status, including 201 or 202 |
| Single fixed status with no body or headers | `Unit` and the declared empty success status |
| Single status with handler-supplied headers | Sealed partial result containing typed header members and body when present |
| Multiple successful statuses | Closed operation result with sealed cases per status, exhaustively mapped to HTTP |

For a single JSON success and declared 404, allow commands and queries to opt into nullable results. Support an explicit Mediator.Unit for a single bodyless 204 without handler-owned headers. For 201 responses with a configured Location, allow required UUID or integer route parameters and one required scalar result identifier, including a single allOf wrapper. Escape the values as individual path segments. Reject invalid templates during compilation.

For example, `CreateOrderResult(Order Body, Uri Location, string ETag)` carries a 201 response. Preserve exact header names and supplied ETag quoting. Omit absent optional headers. Reject missing required headers and invalid values before writing the response. Format invariantly and leave transport-managed headers to the server. Name status cases from standard HTTP names, using numeric suffixes where necessary.

Emit error metadata for JSON models, problem details, empty, referenced and default error responses. The consumer's exception middleware handles business failures. Do not infer 404 from a nullable success body. Do not require a union of every possible error. Opt out when an operation needs unsupported handler-controlled error translation.

## Compiler and package architecture

Resolve message namespaces from handwritten partial records before falling back to assembly defaults. Every generating project must agree on the same message identity. Report ambiguous namespaces during compilation.

Support C# assembly conventions in a dedicated OpenApiMediator.cs source file. The package must make the file available before JSON and route generation. Schema prefix ownership, message namespaces, middleware headers and UUID tags use the same validation and conflict checks as build items. A configuration edit or removal must invalidate affected output.

| Project suffix under `src/AutoStack.OpenAPIMediator.*` | Responsibility |
|---|---|
| Core | Microsoft.OpenApi reader setup, operation navigation and effective parameter lookup |
| Generator | Roslyn `IIncrementalGenerator`, MSBuild input, C# emission and contract diagnostics |
| Analyzers | Completed-compilation `DiagnosticAnalyzer` checks for handlers, dependencies and partial declarations |
| Package | NuGet analyzer assets, compiler-only dependencies, MSBuild props and targets |

Use Microsoft.OpenApi and Microsoft.OpenApi.YamlReader directly for both formats and supported specification versions. Disable external loading. Keep the compiler host compatible and package compiler dependencies separately. Escape literals and documentation, honor cancellation and keep contract reads within registered inputs.

### Emitter organization

Inside Generator, group only the emitters by feature under `Emitters/<Feature>/`. Header parameter, result and response emitters live together in `Emitters/Headers/` even when they participate in different pipelines. Keep reader setup and navigation in Core, and completed-compilation analysis in Analyzers.

Keep explicit per-artifact execution order in `Pipeline/`. Stateless emitters accept native OpenAPI input or a focused context referencing it, plus an immutable Roslyn context. They return the updated context. Use `Contexts/` for typed artifact state, `Finalizers/` for assembling final syntax in runtime execution order, and `Syntax/` for shared Roslyn helpers.

### Incremental behavior

1. Discover document text and metadata and read each document once per changed input. Treat the resulting Microsoft.OpenApi graph as read-only during emission. Keep standard schema interpretation and reference resolution in the library.
2. Start with document-level invalidation. Measure it before introducing targeted, structurally equatable inputs for expensive artifacts. Never depend on mutable OpenAPI object identity for semantic equality or duplicate the entire OpenAPI graph.
3. Split outputs by type and operation. Include the actual referenced schema facts each output depends on. Aggregate only where necessary for registration and collision checks.
4. Emit one stable, document-qualified `.g.cs` hint name per logical unit. Use an auto-generated header, nullable context, stable ordering, escaped XML docs and identifiers, and qualified symbols. Exclude timestamps and machine paths. Support standard `EmitCompilerGeneratedFiles` inspection.

Track Roslyn steps across repeat builds. The eventual optimization target is reuse of unaffected artifacts after a policy, property or formatting change. A removed operation must leave no obsolete source. Changes to one document should leave unrelated documents cached.

### Diagnostics

Assign stable OAM identifiers. Report the document or symbol, closest source span, failing requirement and concrete remedy. Avoid cascades for excluded or invalid operations. Errors block unsupported generation. OAM113 and OAM209 are informational.

| IDs in order | Meaning in the same order |
|---|---|
| OAM001–003 | Invalid document, unsupported version, unresolved local reference |
| OAM004–006 | External reference, invalid document configuration, unknown generator extension |
| OAM007–009 | Duplicate document identity, incompatible generation configuration, ambiguous route prefix |
| OAM100–103 | Missing operation ID, duplicate operation ID, message name collision, duplicate route |
| OAM104–106 | Unsupported binding, unsupported request media, unsupported response configuration |
| OAM107–109 | Missing authorization, contradictory authorization, missing supported success |
| OAM110–113 | Invalid default, conflicting parameter names, unsupported method, excluded operation |
| OAM200–203 | Unsupported schema, schema name collision, incompatible allOf, ambiguous oneOf |
| OAM204–207 | Invalid discriminator, enum name collision, unsupported constraint, invalid reference cycle |
| OAM208–210 | Incompatible nullability, unknown string format, unsupported JSON Schema keyword |
| OAM300–302 | Missing Mediator, missing ASP.NET Core reference, incompatible framework or language |
| OAM303–306 | Missing command handler, missing query handler, multiple matches, wrong response type |
| OAM307–309 | Conflicting partial declaration, unsupported assembly layout, missing contract type |

Use exact constructed Mediator symbols for handler checks in the host. Account for inherited interfaces, partial types and separate assemblies. Avoid unrelated framework scans. A missing query handler should identify the expected interface, for example `IQueryHandler<GetOrderQuery, Order>`.

### Distribution and compatibility

Ship one package containing generator, analyzer, core and required compiler dependencies under `analyzers/dotnet/cs` plus MSBuild assets under `build`. Exclude host-provided Roslyn assemblies and application runtime parser references. Include package documentation and the selected license. Distribute under MIT. Keep release packages local until publication is authorized.

Use semantic versioning. Generated names, namespaces, constructors, message interfaces, binding and serialization behavior, registration methods, diagnostics, configuration and extensions are public compatibility surfaces. Document breaking changes and plan major releases for intentional incompatibilities.

## Delivery milestones

Work through the following checkpoints. Mark completion only against verified evidence in the repository. The table defines the roadmap and makes no claim that these capabilities have shipped.

| # | Deliverable | Exit evidence |
|---|---|---|
| 1 | Solution, central versions, compiler packaging and a narrow vertical slice | A clean local-feed consumer executes generated GET and POST through real Mediator. Demonstrate partial binding, a discriminated hierarchy, a native union and compiler dependency loading. |
| 2 | Native document reading and navigation | Equivalent 3.0, 3.1 and 3.2 YAML and JSON fixtures expose the expected schema facts. Path and operation parameters merge correctly. Reader diagnostics are available to the generator. |
| 3 | Models and serialization | Compile and round-trip models, projections, enum values, recursive structures, presence cases, additional properties and supported composition. |
| 4 | Commands and queries | Compile inferred and overridden messages, all supported bindings, defaults, parameterless cases, typed returns and partial extensions. |
| 5 | Endpoints | Exercise registration, authorization, binding, cancellation, response headers, status variants and opt-outs over HTTP. |
| 6 | Validation | Prove supported malformed and structurally invalid requests never dispatch. Verify nested wire paths and boundary values. |
| 7 | Analyzers and performance | Verify application diagnostics, precise locations, incremental cache behavior, performance baselines and IDE usability. |
| 8 | Release readiness | Build the package on Windows and Linux. Install into clean consumers, verify runtime isolation, complete docs and license review, and retain CI artifacts. |

## Acceptance and verification

Maintain a [3.2 field and HTTP index](openapi-32-coverage.md) alongside the original sample. Compile QUERY and custom methods, whole-query and cookie bindings, fallback discriminators, reusable content, form data, positional and nested multipart, XML node kinds, sequential JSON and SSE. Keep transport binding in the endpoint. Validate bounded uploads before dispatch. Send response streams through Mediator with per-item flushing and request cancellation. Preserve server, tag, example, device flow and response metadata. Host code remains responsible for authenticating requests.

Maintain a [field-by-field Store index](openapi-31-coverage.md) for OpenAPI 3.1. Include fixed fields, patterned entries, the base vocabulary, JSON Schema 2020-12 keywords and serialization variants. Keep mutually exclusive alternatives in a companion contract. For each example identify HTTP behavior, generated metadata, compiler diagnostics or independent contract validation. A document-level check alone cannot establish support for a runtime feature.

Use separate HTTP cases for valid inputs, invalid inputs, omission, nulls, limits and mixed bindings where applicable. Verify HEAD and OPTIONS explicitly. Check generated metadata against the running host and prove an excluded operation creates no generated route. Exercise the same HTTP suite against an installed package in each supported assembly layout. Require the independently derived field list and links to remain current in CI.

### Native AOT

Store.Api must publish with Native AOT enabled. Use Roslyn pre-compilation output to expose endpoint mappings to the Request Delegate Generator and serialization roots to System.Text.Json. Generate a typed metadata context and registration method per endpoint document. Keep JWT registration conditional on host references. Preserve the supported protocol surface under trimming without reflection fallbacks or suppressing trim and dynamic-code warnings. Exercise the published executable over loopback with dispatch checks, including the security and TLS matrix. Keep managed tests for compiler output, native framework metadata and direct delegate behavior.

### Advanced feature acceptance

Use the [advanced contract guide](advanced.md) for supported shapes. Generate opt-in API key, Basic and mutual TLS readers with host validators. Preserve inherited role requirements and expose effective security metadata. Generate managed ASP.NET Core operation and document transformers only when the OpenApi output is enabled. Verify the [export](store-export.md) against the source contracts. Require explicit receiving routes for webhooks and trusted client destinations for callbacks. Allow opt-in incremental uploads with per-record validation and cancellation. Keep buffered uploads atomic by default.

Support typed projections for overlapping alternatives and tuples, declared cross-file dynamic schema resources, host-registered custom vocabularies, nested deepObject fields and the format catalog. Keep raw binary streams and multipart file contracts independent of ASP.NET Core. Allow successful sequence and ordinary results on the same operation with typed headers. Accept multiple body formats, status ranges and response media ranges. Support concurrent incremental upload and response through Mediator streams, with a 400 before response commitment or a terminated transfer on a late malformed record. Generate opt-in static OpenAPI documents that work under Native AOT. Exercise the Store handlers and verify successful and rejected payloads as well as generated document coverage.

### Store sample

Use independent Store contracts and in-memory data. Demonstrate the following in the sample and automated integration coverage.

| Operation | Behavior |
|---|---|
| GET /orders and GET /orders/{orderId} | Filters, pagination, repeated query values, defaults, UUID route and partial query |
| POST /orders and PUT /orders/{orderId} | JSON body, 201 with Location and ETag, route plus body |
| PATCH /orders/{orderId}/status and DELETE /orders/{orderId} | If-Match, omission versus null and empty 204 |
| POST /orders/search and GET /summary | Query override and parameterless message |
| POST /payments and POST /submissions | Polymorphic input and multiple success outcomes |
| GET /health-information and GET /exports/{id} | Explicit anonymous access and generated binary download |

### Evidence required for v1

- **Core and source.** Use xUnit fixtures for both versions and formats, invalid metadata, escaping, Unicode, recursive definitions, overrides and collisions. Review deterministic snapshots and compile generated code against actual .NET 11, ASP.NET Core and Mediator references. Keep reviewed snapshots separate from generated application output.
- **HTTP.** Run a real test host. Check 401 versus 403 and anonymous access, 400 and 415, original JSON and headers, cancellation, business exceptions and dispatch counts. Exercise unknown and late discriminators, ambiguous branches, strict properties, mixed token types and nested unions.
- **Analyzer and IDE.** Cover absent, duplicate, inherited and wrong-response handlers, conflicts, disabled handler analysis and independent assemblies. Inspect design-time generation and meaningful diagnostic spans in supported IDEs. Record any unverified environment.
- **Package.** Pack and restore into isolated compact and layered applications without implementation project references. Build, execute requests, modify and remove contract entries, rebuild and inspect runtime artifacts. Verify that parser and compiler dependencies stay out of the runtime graph.
- **Performance.** BenchmarkDotNet fixtures with 10, 100, 500 and 1,000 operations. Measure parse and generation time, allocations, regenerated files, source size and build overhead. Compare equivalent handwritten and generated GET, parameterized GET, POST, validated POST, polymorphic and header responses. Record repeatable baselines before imposing thresholds.
- **CI.** GitHub Actions on Windows and Linux performs locked restore, Release build, tests, pack, clean consumer installation, package inspection and artifact upload. Publication requires an explicit release decision.
- **Documentation.** Provide installation, configuration, extension reference, supported subset, examples, generated code, diagnostics, performance and troubleshooting guidance. A new user must be able to build the sample from the published instructions.

## Boundaries

Version 1 excludes application integration or upgrades, alternative dispatchers including MediatR, direct TypeSpec generation, a standalone CLI, Swagger 2.0, undeclared or remote references, unregistered required vocabularies and WebSockets. Use explicit opt-outs for specialized HTTP operations. Same-compilation Mediator discovery requires separate proof before any support claim.

Consumers own persistence, business validators and handlers, authorization policy definitions, exception middleware, realtime infrastructure and deployment. Never generate handler bodies or register endpoints through runtime discovery. Public package publication is separate from implementing or documenting the library.
