# AutoStack.OpenAPIMediator product requirements

**Version 1.0 target · Approved direction · December 14, 2026**

This document describes the intended product. The [delivery milestones](#delivery-milestones) define the evidence required before claiming support. The repository starts with documentation. Package availability, passing tests and production readiness require separate verification.

## Product outcome

A developer changes an OpenAPI operation, builds the application and implements a typed Mediator handler. The compiler supplies the HTTP binding, message types, structural checks, dispatch, response translation and endpoint registration. The developer owns business rules and middleware. A change to a property used by a handler should surface at compile time. An unsupported contract should identify the offending location and an actionable remedy.

The audience is .NET library and application developers using ASP.NET Core Minimal APIs and [Mediator by martinothamar](https://github.com/martinothamar/Mediator). They can author contracts directly or use a producer such as TypeSpec. The input boundary is OpenAPI. This public library has no dependency on any AutoStack application. Use independent examples and fixtures throughout.

### How we measure success

- A clean consumer installs a single generator package from a local feed, references the appropriate Mediator packages, configures its document and maps its endpoints. No extra CLI step or checked-in generated implementation is required.
- An ordinary new operation requires a contract, a handler and any application-specific validation. Generated code binds a message directly where native binding preserves the wire format.
- A valid request reaches exactly one typed sender call with request cancellation. Invalid inputs and unauthorized requests reach no handler.
- Generated source is inspectable, deterministic and incrementally cached. The runtime loads no OpenAPI parser and uses no generator-owned reflection registry.
- The source contract remains authoritative. HTTP tests check actual behavior, including serialization, headers and authorization. Exporting a byte-identical OpenAPI document is outside scope.

## Consumer contract

The package ID, solution and library namespace use `AutoStack.OpenAPIMediator`. Consumers target `net11.0` and C# 15. Pin initial SDK 11.0.101 with stable patch roll-forward. Use central dependency versions, locked restore, deterministic builds, nullable references and warnings as errors. Target `netstandard2.0` for compiler assemblies and prove compiler-host compatibility in milestone 1.

### Project layout

| Project | Generated outputs | Consumer supplies |
|---|---|---|
| Store.Contracts | `Models` including enums, unions, projections and operation results | Serialization customizations only where compatible |
| Store.Application | `Commands;Queries` | Contracts reference, ASP.NET Core binding attributes, Mediator.Abstractions, handlers, optional partial members and business validators |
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
  <FrameworkReference Include="Microsoft.AspNetCore.App" />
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
      x-openapi-mediator:
        authorization: { policy: Orders.Read }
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
    [FromRoute(Name = "orderId")] Guid OrderId
) : IQuery<Order>;
```

The generated GET binds `[AsParameters] GetOrderQuery query`, injects `[FromServices] ISender sender`, accepts `CancellationToken ct`, requires `Orders.Read` and returns `TypedResults.Ok(await sender.Send(query, ct))` after any structural checks. The consumer implements `IQueryHandler<GetOrderQuery, Order>`.

## Input and extensions

Support [OpenAPI 3.0.x](https://spec.openapis.org/oas/v3.0.4.html) and [3.1.x](https://spec.openapis.org/oas/v3.1.1.html) in JSON and YAML within the documented subset. Resolve local, same-document references for schemas, parameters, headers, request bodies and responses. Merge path and operation parameters by OpenAPI identity. Resolve named recursive models without infinite expansion. Reject invalid cycles, duplicate mapping keys, external references, unknown versions and unsupported semantic features. Do not fetch documents over the network.

| `x-openapi-mediator` key | Location | Meaning |
|---|---|---|
| `routePrefix` | Root | Explicit base path |
| `name` | Operation or schema | Override generated base name |
| `kind` | Operation | `command` or `query` |
| `generate` | Operation | Defaults true. False excludes that operation |
| `authorization.policy` | Root or operation | Named ASP.NET Core policy |
| `authorization.authenticated` | Root or operation | True selects the default authenticated policy |
| `authorization.anonymous` | Root or operation | True explicitly permits anonymous access |

Unknown keys in this extension are errors. Ignore unrelated vendor extensions. Interpret extension values as data. Never inject raw C# from contract strings.

Exactly one authorization selector may apply at a given level. Resolve an operation override first, then explicit operation `security: []`, then root authorization, then explicit root anonymous security. Reject contradictions, unresolved protection and attempts to infer a named policy from a security scheme or scope alone. In particular, an operation that declares security cannot silently inherit anonymous access. Generate `RequireAuthorization(policy)`, `RequireAuthorization()` or `AllowAnonymous()`. The consumer configures policy definitions, authentication and resource ownership checks.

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

Normalize 3.0 `nullable` and supported 3.1 null alternatives. Use required members, JSON metadata and presence tracking where necessary. Preserve omission independently from explicit null where the contract distinguishes them, including PATCH. Never infer presence from the CLR default. Test false, zero, empty string and empty collections separately.

Support nested arrays, typed and free-form dictionaries and recursive models. Honor the default additional-property behavior, enforce `additionalProperties: false` and validate typed extension values alongside named properties. Generate distinct `Input` and `Output` projections only when read-only or write-only members make reuse incompatible. Apply required lists in the correct direction.

### Composition

- For discriminated `oneOf` generate a C# 15 closed partial record parent and sealed partial cases. Preserve explicit and unambiguous implicit mappings. Use System.Text.Json metadata or a targeted converter. Emit the discriminator exactly once. Support any valid property order and reject missing, unknown or conflicting cases. Prove exactly one valid branch.
- For disjoint discriminator-free alternatives generate a native C# 15 union. Test actual ASP.NET web serializer defaults. Distinguish a numeric token from a numeric string when required. Use an explicit classifier when needed. Use structural object classification only for provably distinct shapes.
- Flatten compatible `allOf` objects with the intersection of constraints. Reject conflicts or changes to closed-object semantics. Support nullable, literal and disjoint representable `anyOf` alternatives. Reject general overlapping alternatives, unsupported conditional schemas, dynamic references and unevaluated-property rules.
- Example targets include `public closed partial record PaymentMethod;` with sealed card and bank cases, and `public union SearchValue(long, string);`. Do not generate inheritance solely from `allOf`.

## HTTP generation

### Messages and binding

Infer `IQuery<T>` for GET and `ICommand<T>` for POST, PUT, PATCH and DELETE. Support explicit overrides, including a POST search returning a query. Bind scalar route, query and header parameters with explicit original names. Support optional parameters, declared defaults, repeated form-style query arrays, supported simple header arrays and one required or optional JSON body.

```csharp
public sealed partial record ChangeOrderStatusCommand(
    [FromRoute(Name = "orderId")] Guid OrderId,
    [FromHeader(Name = "If-Match")] string IfMatch,
    [FromBody] ChangeOrderStatusRequest Input
) : ICommand<ChangeOrderStatusResult>;
```

Use native `[AsParameters]` with one complex `[FromBody]` member. Instantiate parameterless messages directly. For supported formats that native binding would misinterpret, emit a narrow typed adapter that constructs the message. Diagnose unsupported parameter serialization such as deepObject, complex exploded parameters, matrix styles and cookie binding.

A consumer may extend a generated query in the same assembly and namespace.

```csharp
public sealed partial record GetOrderQuery : ILiveQuery
{
    public Uri QueryUri => new($"/api/v1/orders/{OrderId:D}", UriKind.Relative);
}
```

The consumer owns the entire interface, URI and event mapping. Generate no realtime members. Verify read-only computed members and explicit interface implementations do not change binding. Diagnose extra constructors or conflicting members that would alter the HTTP signature.

### Request pipeline

1. Emit ordinary typed route methods and native endpoint metadata for names, tags, summaries, descriptions, request media, declared responses and authorization. Include supported parameter descriptions and deprecation metadata.
2. Let ASP.NET Core perform middleware, authentication, authorization and binding. Preserve framework behavior for malformed JSON, missing required inputs and unsupported media types. Handle special binding failures explicitly.
3. Validate supported structural constraints before dispatch. Return 400 validation problem details with original wire paths such as `items[0].quantity`. Unsupported media types return 415. Framework short circuits may have different response bodies.
4. Dispatch exactly once via typed `ISender.Send` using the request cancellation token. Leave transactions, retries, business validation, persistence, idempotency and exception translation to the consumer.
5. Translate the typed response into status, headers and body. Generate concrete typed results where practical. Keep handlers independent of `IResult` and `HttpContext`.

### Structural validation

Support required members, nullability, string length by Unicode character, compatible bounded patterns, minimum and maximum, exclusive bounds in both specification versions, multipleOf, array size, supported uniqueness, object property counts, additional-property restrictions, known formats, enums and nested composition. Apply only declared constraints. A required string can be empty when no other rule forbids it.

Share validators for reused schemas. Defer allocating error collections until failure. Use invariant parsing and bounded regex evaluation. Default to 64 levels of validation depth and 100 reported errors, coordinating with the JSON reader. Stop safely and reject inputs that exceed safe traversal. Preserve business validation in handwritten handlers or pipeline behaviors. No runtime FluentValidation dependency.

### Success and error responses

| Successful contract | Mediator output and generated translation |
|---|---|
| Single fixed status with JSON, no handler-supplied headers | Return DTO directly and emit that status, including 201 or 202 |
| Single fixed status with no body or headers | `Unit` and the declared empty success status |
| Single status with handler-supplied headers | Sealed partial result containing typed header members and body when present |
| Multiple successful statuses | Closed operation result with sealed cases per status, exhaustively mapped to HTTP |

For example, `CreateOrderResult(Order Body, Uri Location, string ETag)` carries a 201 response. Preserve exact header names and supplied ETag quoting. Omit absent optional headers. Reject missing required headers and invalid values before writing the response. Format invariantly and leave transport-managed headers to the server. Name status cases from standard HTTP names, using numeric suffixes where necessary.

Emit error metadata for JSON models, problem details, empty, referenced and default error responses. The consumer's exception middleware handles business failures. Do not infer 404 from a nullable success body. Do not require a union of every possible error. Opt out when an operation needs unsupported handler-controlled error translation.

## Compiler and package architecture

| Project suffix under `src/AutoStack.OpenAPIMediator.*` | Responsibility |
|---|---|
| Core | Compiler-independent reading, references, naming, normalization, immutable semantic definitions and source locations |
| Generator | Roslyn `IIncrementalGenerator`, MSBuild input, C# emission and contract diagnostics |
| Analyzers | Completed-compilation `DiagnosticAnalyzer` checks for handlers, dependencies and partial declarations |
| Package | NuGet analyzer assets, compiler-only dependencies, MSBuild props and targets |

Start with Microsoft.OpenApi and a compatible YAML reader. If the analyzer host cannot load that reader, normalize YAML with YamlDotNet before using the JSON reader. Confirm compatibility in the first vertical slice and lock the chosen versions. Bound parser recursion and alias expansion, escape source literals and documentation, honor cancellation, avoid mutable global caches and keep all contract reads within registered inputs.

### Incremental behavior

1. Discover document text and metadata, parse per document, resolve local references and normalize into immutable definitions for schemas, parameters, validation, operations, authorization, results and headers.
2. Give nested collections structural equality. Keep source locations independent from semantic equality so a whitespace edit can update diagnostic positions without invalidating emitted types.
3. Split outputs by type and operation. Include the actual referenced schema facts each output depends on. Aggregate only where necessary for registration and collision checks.
4. Emit one stable, document-qualified `.g.cs` hint name per logical unit. Use an auto-generated header, nullable context, stable ordering, escaped XML docs and identifiers, and qualified symbols. Exclude timestamps and machine paths. Support standard `EmitCompilerGeneratedFiles` inspection.

Track Roslyn steps across repeat builds. An unrelated C# edit or formatting-only document change should leave semantic outputs unchanged. A policy edit affects its endpoint. A property edit affects dependent models and validators. A removed operation leaves no obsolete source. Changes to one document should leave unrelated outputs cached.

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
| OAM307–310 | Conflicting partial declaration, unsupported assembly layout, missing contract type, changed binding |

Use exact constructed Mediator symbols for handler checks in the host. Account for inherited interfaces, partial types and separate assemblies. Avoid unrelated framework scans. A missing query handler should identify the expected interface, for example `IQueryHandler<GetOrderQuery, Order>`.

### Distribution and compatibility

Ship one package containing generator, analyzer, core and required compiler dependencies under `analyzers/dotnet/cs` plus MSBuild assets under `build`. Exclude host-provided Roslyn assemblies and application runtime parser references. Include package documentation and the selected license. MIT is proposed, pending confirmation before release.

Use semantic versioning. Generated names, namespaces, constructors, message interfaces, binding and serialization behavior, registration methods, diagnostics, configuration and extensions are public compatibility surfaces. Document breaking changes and plan major releases for intentional incompatibilities.

## Delivery milestones

Work through the following checkpoints. Mark completion only against verified evidence in the repository. The table defines the roadmap and makes no claim that these capabilities have shipped.

| # | Deliverable | Exit evidence |
|---|---|---|
| 1 | Solution, central versions, compiler packaging and a narrow vertical slice | A clean local-feed consumer executes generated GET and POST through real Mediator. Demonstrate partial binding, a discriminated hierarchy, a native union and compiler dependency loading. |
| 2 | Parsing and normalization | Equivalent 3.0 and 3.1 YAML and JSON fixtures yield equivalent definitions. Invalid references and configuration report useful locations. |
| 3 | Models and serialization | Compile and round-trip models, projections, enum values, recursive structures, presence cases, additional properties and supported composition. |
| 4 | Commands and queries | Compile inferred and overridden messages, all supported bindings, defaults, parameterless cases, typed returns and partial extensions. |
| 5 | Endpoints | Exercise registration, authorization, binding, cancellation, response headers, status variants and opt-outs over HTTP. |
| 6 | Validation | Prove supported malformed and structurally invalid requests never dispatch. Verify nested wire paths and boundary values. |
| 7 | Analyzers and performance | Verify application diagnostics, precise locations, incremental cache behavior, performance baselines and IDE usability. |
| 8 | Release readiness | Build the package on Windows and Linux. Install into clean consumers, verify runtime isolation, complete docs and license review, and retain CI artifacts. |

## Acceptance and verification

### Store sample

Use independent Store contracts and in-memory data. Demonstrate the following in the sample and automated integration coverage.

| Operation | Behavior |
|---|---|
| GET /orders and GET /orders/{orderId} | Filters, pagination, repeated query values, defaults, UUID route and partial query |
| POST /orders and PUT /orders/{orderId} | JSON body, 201 with Location and ETag, route plus body |
| PATCH /orders/{orderId}/status and DELETE /orders/{orderId} | If-Match, omission versus null and empty 204 |
| POST /orders/search and GET /summary | Query override and parameterless message |
| POST /payments and POST /submissions | Polymorphic input and multiple success outcomes |
| GET /health-information and GET /exports/{id} | Explicit anonymous access and manually mapped opt-out |

### Evidence required for v1

- **Core and source.** Use xUnit fixtures for both versions and formats, invalid metadata, escaping, Unicode, recursive definitions, overrides and collisions. Review deterministic snapshots and compile generated code against actual .NET 11, ASP.NET Core and Mediator references. Keep reviewed snapshots separate from generated application output.
- **HTTP.** Run a real test host. Check 401 versus 403 and anonymous access, 400 and 415, original JSON and headers, cancellation, business exceptions and dispatch counts. Exercise unknown and late discriminators, ambiguous branches, strict properties, mixed token types and nested unions.
- **Analyzer and IDE.** Cover absent, duplicate, inherited and wrong-response handlers, conflicts, disabled handler analysis and independent assemblies. Inspect design-time generation and meaningful diagnostic spans in supported IDEs. Record any unverified environment.
- **Package.** Pack and restore into isolated compact and layered applications without implementation project references. Build, execute requests, modify and remove contract entries, rebuild and inspect runtime artifacts. Verify that parser and compiler dependencies stay out of the runtime graph.
- **Performance.** BenchmarkDotNet fixtures with 10, 100, 500 and 1,000 operations. Measure parse and generation time, allocations, regenerated files, source size and build overhead. Compare equivalent handwritten and generated GET, parameterized GET, POST, validated POST, polymorphic and header responses. Record repeatable baselines before imposing thresholds.
- **CI.** GitHub Actions on Windows and Linux performs locked restore, Release build, tests, pack, clean consumer installation, package inspection and artifact upload. Publication requires an explicit release decision.
- **Documentation.** Provide installation, configuration, extension reference, supported subset, examples, generated code, diagnostics, performance and troubleshooting guidance. A new user must be able to build the sample from the published instructions.

## Boundaries

Version 1 excludes application integration or upgrades, alternative dispatchers including MediatR, direct TypeSpec generation, a standalone CLI, Swagger 2.0, external references, full JSON Schema evaluation, multipart uploads, binary streaming, server-sent events and WebSockets. Use explicit opt-outs for specialized HTTP operations. Native AOT, Request Delegate Generator interoperability and same-compilation Mediator discovery require separate proof before any support claim.

Consumers own persistence, business validators and handlers, authorization policy definitions, exception middleware, realtime infrastructure and deployment. Never generate handler bodies or register endpoints through runtime discovery. Public package publication is separate from implementing or documenting the library.
