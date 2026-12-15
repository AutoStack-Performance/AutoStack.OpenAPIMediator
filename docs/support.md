# Consumer guide

## Native AOT

Use the pinned .NET 11 SDK. The generator targets the Roslyn 5.12 pre-compilation API. Endpoint mappings and JSON contexts must be visible to the ASP.NET Core Request Delegate Generator and System.Text.Json generator in the same compilation. Enable `PublishAot` in the web project. The sample locks the Windows x64 and Linux x64 runtime packs. Publish on the target platform.

Each document with enabled endpoints adds `Add{Name}Json()` in its configured namespace. Register all four sample contexts before `builder.Build()`.

```csharp
builder.Services.AddStoreJson().AddExchangeJson().AddWarehouseJson().AddCatalogJson();
```

The methods add metadata resolvers to ASP.NET Core HTTP JSON options. Generated converters look up typed metadata from their active options. The generated context includes union cases, enum converters, nested inputs, sequences, response bodies and validation problems. Custom application types used outside the contract still need their own JSON metadata. The sample keeps Mediator messages in referenced projects.

[Native verification](../tests/Native/verify.ps1) publishes Store.Api and sets `OAM_NATIVE_STORE` only for the integration run. The managed test runner sends HTTP requests to isolated native child processes on loopback. It checks dispatch counts, verifies dynamic code is disabled and compares successful HTTP requests with the method and path inventory in the checked-in ASP.NET Core export. The Development-only `Store:Diagnostics` switch exposes the dispatch count, dynamic-code flag and encoded subject for this purpose. The TLS fixture creates temporary certificates and supplies ephemeral signing keys. Keep those demonstration settings out of deployed hosts.

Direct delegate tests, cancellation injection, reflection-based endpoint metadata inspections and assembly checks run in the managed test process. The optional ASP.NET Core OpenAPI export runs in a disposable managed copy with request delegate generation enabled. The native host has no runtime OpenAPI reader dependency.

## Documents

Use one `OpenApiMediatorDocument` item per YAML or JSON file. Each needs a unique `Name` and C# `Namespace`. Set `RoutePrefix` to override the root extension or a consistent server path. Explicit prefixes prevent ambiguous server variables or multiple paths. Paths already containing the prefix are mapped once. Declare local dependencies with `OpenApiMediatorReference`. Network loading stays disabled. See [multi-file contracts](advanced.md).

Choose `Models`, `Commands`, `Queries` or `Endpoints` in `OpenApiMediatorGenerate`, separated by semicolons. For a native-compatible per-document export add `StaticOpenApi` alongside `Endpoints` and call `app.MapStoreOpenApi()` for Store. For [managed document export](store-export.md) add `OpenApi` alongside `Endpoints`. Models include response result types. Set `OpenApiMediatorEnabled=false` to stop generation. Set `OpenApiMediatorValidateHandlers=false` to disable the host handler checks. Do not combine host endpoints with message generation in one assembly. The Mediator generator needs compiled message symbols. If you split messages, put each partial extension alongside its generated message and register both message assemblies and the handler assembly in the host.

## Contract options

```yaml
x-openapi-mediator:
  routePrefix: /api/v1
  authorization: { authenticated: true }
paths:
  /orders/search:
    post:
      operationId: Orders_search
      x-openapi-mediator:
        name: SearchOrders
        kind: query
      x-roles: [reader, manager]
      responses:
        '200': { description: Found }
```

- Root options are `routePrefix` and `authorization`. An operation can specify `name`, `kind`, `authorization` and `generate`. A schema can specify `name`. Unknown options under this extension are errors.
- GET generates a query. POST, PUT, PATCH and DELETE generate commands. Override with `kind: query` or `kind: command`. Use `generate: false` for a manually mapped operation.
- Select one of `policy: PolicyName`, `authenticated: true` or `anonymous: true`. An explicit operation selector overrides the root. Operation `security: []` clears inherited protection. Root `security: []` permits anonymous access by default. Native security requirements work without an extension. A named policy can impose additional application rules.
- Individual operations require an `operationId`. Generated names use Pascal case. Resolve collisions with an explicit name. Registration uses `Map{Name}Endpoints()` and the original operation ID remains endpoint metadata.

## Authentication and authorization

Set `x-roles` directly on the document or operation. `x-roles: [writer, manager]` requires an authenticated user with either role. Names are case-sensitive. An operation-level `x-roles` replaces the document-level `x-roles`. OAuth2 and OpenID Connect always keep their required scopes. For HTTP, API key and mutual TLS schemes, `x-roles` replaces each nonempty native role list. Each such scheme must supply one of the replacement roles itself. `x-roles: []` clears those role checks. Omitting `x-roles` preserves the native requirement for all listed roles. Use `x-roles: []` to clear inherited roles while retaining authentication and any required scopes. Use operation `security: []` for anonymous access. With multiple security alternatives, the role must belong to an identity in a single successful alternative. Duplicate names are ignored. Reject non-string, blank or whitespace-padded names, control characters and combinations with anonymous access or a named policy at the same level (OAM108).

For example, the following operation requires both credentials. The Shop token needs the inventory scope. The Role API key must grant writer or manager. A reader key fails even if the Shop token contains a writer role.

```yaml
security:
  - Shop: [inventory]
    Role: [reader]
x-roles: [writer, manager]
```

OpenAPI security scheme names are ASP.NET Core authentication scheme names. Register a handler for every scheme used by an enabled operation. A missing handler is a host configuration error. Existing applications that previously used one default handler must register the names from their contracts, even if they also set `authorization.authenticated` or a named policy.

```yaml
components:
  securitySchemes:
    Shop:
      type: oauth2
      flows:
        clientCredentials:
          tokenUrl: https://identity.example.org/token
          scopes: { inventory: Read inventory, export: Export inventory }
security:
  - Shop: [inventory, export]
```

### Application tokens

For a provider that distinguishes applications from users, opt in on the document whose routes accept application permissions. The [sample](../samples/Store.Api/Program.cs) uses the configuration switch `Exchange__AllowApplicationTokens=true`. In your own host the equivalent call is

```csharp
builder.Services.AddExchangeAuthorization(options =>
{
    options.AllowApplicationTokens = true;
    options.IdentityTypeClaim = "idtyp";
    options.ApplicationIdentityType = "app";
    options.UserIdentityType = "user";
});
```

The last three assignments show the defaults. Configure the identity marker your trusted issuer sets on validated tokens. The switch applies to all OAuth2 and OpenID Connect requirements in that document, including operations that inherit document roles. Keep user-only operations in a separate document or enforce an additional user-only host policy. Other documents can reuse the same authentication scheme without enabling this behavior.

For `security: [{ Shop: [inventory] }]` and `x-roles: [writer, manager]`, the following rules apply when enabled.

| Identity | Required claims |
| --- | --- |
| Application | Exactly one `idtyp: app`, either role and no scope claim, even an empty one |
| User | Missing `idtyp` or one `idtyp: user`, either role and one scope claim containing the exact word `inventory` |
| Unknown or repeated identity type | Rejected |

Scope claims include `scp`, `scope` and the Microsoft mapped scope URI. Multiple delegated scopes use one space-delimited claim in this mode. A user needs no scope when the contract lists none. An application still requires a matching role even when the scope list is empty. An absent or empty `x-roles` never authorizes an application through an OAuth2 or OpenID Connect requirement.

Roles and scopes must come from the same authenticated identity. Other credentials in an AND group, such as a required API key, must still qualify independently. A different complete OR alternative or an explicitly anonymous route can still grant access. HTTP bearer schemes use the ordinary role rules. The switch does not change token validation, API keys, certificate checks or host business rules.

### Generated JWT registration

Install `Microsoft.AspNetCore.Authentication.JwtBearer` in the endpoint project when your providers issue JWT access tokens. Import your document namespace. The [Exchange sample](../samples/Store.Api/Program.cs) calls the generated method with a required callback per scheme. For example, given three trusted providers, the host can pass values directly.

```csharp
builder.Services.AddExchangeAuthentication(
    bearer: jwt =>
    {
        jwt.Authority = bearerAuthority;
        jwt.Audience = bearerAudience;
    },
    directory: jwt =>
    {
        jwt.Authority = directoryAuthority;
        jwt.Audience = directoryAudience;
    },
    shop: jwt =>
    {
        jwt.Authority = shopAuthority;
        jwt.Audience = shopAudience;
    });
```

The method calls `AddAuthentication()`, registers each handler once under its contract name and calls `AddAuthorization()`. Each callback receives native `JwtBearerOptions` with `MapInboundClaims = false` and `TokenValidationParameters.RoleClaimType = "roles"`. Override either setting in the callback. Configure your own default scheme if required. Always supply trusted validation settings. The generator never infers an authority or audience from authorization or discovery URLs.

`Add{Name}Authentication` appears only when there is at least one eligible scheme used by an enabled route. Eligible types are OAuth2, OpenID Connect and HTTP bearer with JWT or unspecified format. Use named arguments because callbacks share a type. Adding another eligible scheme to a route requires updating the call. Without the JWT package, continue registering handlers manually.

For opaque tokens or a scheme shared by multiple documents, place `x-openapi-mediator: { generate: false }` on the scheme in documents where registration should be skipped. Authorization still uses the scheme. For example, [Warehouse](../samples/contracts/warehouse.openapi.json) reuses Shop from Exchange. Register reference aliases manually. Use [generated credential callbacks](advanced.md#authentication) for API keys, Basic and certificates.

Call `UseAuthentication()` before `UseAuthorization()`. The host validates credentials. The generated endpoint enforces the requirements. The application never needs a reference to ASP.NET Core to declare its messages.

- An operation's security list replaces the document list. `security: []` clears inherited requirements. With no security declaration or extension, OAM107 requires an explicit decision.
- Each object is one alternative. All schemes in that object must authenticate. The first fully successful alternative supplies the endpoint principal. An empty object allows anonymous fallback when no named alternative qualifies. A token with insufficient scope on an optional operation yields an anonymous principal.
- By default, all listed OAuth 2.0 or OpenID Connect scopes must be present on one authenticated identity returned by that scheme. Matching uses exact, case-sensitive values from space-delimited or repeated `scope`, `scp` or mapped Microsoft scope claims. Empty scope lists still require authentication. Other schemes use the identity's role claim type for nonempty role lists.
- A named policy or the default authenticated selector is checked in addition to the contract against the qualifying branch. A policy restricted to particular schemes receives only matching identities. An explicit empty or optional operation security list clears an inherited selector. Contradictory selectors produce OAM108.
- With the sample handlers, no successful scheme yields 401. A successful scheme with insufficient scopes, roles or a missing AND partner yields 403. Both prevent dispatch. Challenge and forbid behavior belongs to the configured handlers.

In [Store](../samples/Store.Api/Program.cs), set `Shop__Authority` and `Shop__Audience` for Shop, or `Directory__Authority` and `Directory__Audience` for Directory. Partner and Bearer use the same configuration pattern with their own scheme names. Each accepts its provider's JWT access tokens. Authentication flows, signing keys and credentials stay with the provider and host. The [integration tests](../tests/AutoStack.OpenAPIMediator.IntegrationTests/ExchangeSecurityTests.cs) use ephemeral local signing keys and no network identity service. API key fixtures accept reader or writer only in Development. Never use those fixtures as production authentication.

The Development-only Legacy scheme requires HTTPS and a `Legacy__Credential` value formatted as username, colon and password. The Certificate scheme requires HTTPS with a client certificate trusted at the TLS layer and a matching SHA-256 fingerprint in `Certificate__ClientSha256`. The [loopback fixture](../tests/AutoStack.OpenAPIMediator.IntegrationTests/SecurityHost.cs) creates temporary keys, pins its server certificate, and trusts two specific client certificates at the transport layer. Only one of those clients has a registered application identity. Real deployments must supply their own handlers. The sample validates access at the resource server and does not run a third-party authorization or token endpoint.

## Wire behavior

| Area | Supported use |
| --- | --- |
| Methods | GET, HEAD and OPTIONS default to queries. POST, PUT, PATCH and DELETE default to commands. HEAD accepts no request or response body. TRACE and the 3.2 QUERY method also default to queries. Additional methods default to commands. |
| Parameters | Path, query, cookie and header values, style-specific scalar, array and object binding, nested deepObject queries, JSON content, scalar defaults and exact enum tokens |
| Body | JSON, vendor JSON, form data, multipart, XML, plain text, binary streams and 3.2 sequences. Alternative media can map to different input record cases. |
| Models | Sealed partial records, required members, nullable types, optional member presence flags, arrays, dictionaries, nested objects, recursive object references and directional input/output projections |
| Composition | Compatible object allOf, disjoint token alternatives, UUID or a distinct string literal, closed objects distinguished by required keys, discriminator mappings with required string constants or single-value enums. Advanced requests retain all matching alternatives and typed tuple entries. |
| Validation | String lengths in Unicode scalars, bounded regex, email, numeric bounds, decimal multiples, array limits, structural uniqueness, property counts, typed extension values and host-registered schema vocabularies |
| Responses | Explicit 2xx codes and 2XX ranges, JSON, XML, text, files, sequential and empty bodies. Typed records represent headers, status choices and alternative media. |
| Extensions in C# | Add computed members or interfaces in a partial record in the message project. The endpoint constructs the generated record explicitly. Additional constructors do not participate in HTTP binding. |

Only the endpoint host needs `Microsoft.AspNetCore.App`. When upgrading, remove that framework reference from message projects if nothing else uses it. HTTP parameter attributes and descriptions are now on `HandleAsync`. Generated constructor names, parameter order and defaults are preserved.

The sample uses `NoteSpecified` to distinguish an omitted PATCH property from an explicit null. An optional non-nullable property may be omitted. Assigning null explicitly to it throws a JSON exception. A nullable property with no value can serialize as null. Use a named wrapper when the body itself needs omission tracking.

Handlers receive cancellation and own business validation and persistence. ASP.NET Core handles malformed input, access checks and unsupported content types. Generated validation returns a 400 problem with original wire paths and up to 100 entries. The host owns exception mapping. See [Store](../samples/Store.Api/Program.cs) for the 404 and 412 example.

## OpenAPI 3.2

Use [Exchange](../samples/contracts/store32.openapi.yaml) for the complete set of 3.2 additions exercised by Store. The [index](openapi-32-coverage.md) connects contract locations to executable examples. The wire table above describes the shared JSON features.

- Declare QUERY directly under a path. A QUERY may carry a body. Put other HTTP method tokens in `additionalOperations`. Configure access just as for the other verbs.
- Use one `in: querystring` parameter with one content type. It consumes the complete URL query. Form objects support repeated fields, delimited arrays and embedded JSON. JSON bodies in the query are URL-decoded once. Plain text and JSONPath are delivered as strings. The server never evaluates arbitrary JSONPath expressions.
- Cookie style preserves percent escapes. Form style decodes them. Arrays and object fields may be exploded or compact. Reserved characters remain subject to HTTP and URL syntax.
- A discriminator may identify a default case by local reference. Missing or unknown tags reach that case. Its own required fields and constraints still apply. Declare a string property on that case to retain an unknown tag.
- Reuse media definitions via `components.mediaTypes`. Responses can use a summary without a description. Contract metadata exposes the self URI, named servers, tag hierarchy and kind, deprecated schemes, OAuth metadata URL, device flow endpoints and scopes. Operation metadata includes example data, serialized examples and response summaries. Device authorization describes the identity provider. Configure actual authentication and authorization in the host.
- Form and multipart inputs bind to application records and arrays. Use named parts for objects and positional encodings for arrays. A heterogeneous multipart root can use `prefixItems` for the initial typed positions and `items` for the remaining parts. The handler receives `Part1`, `Part2` and so on plus `Remaining` when a tail is allowed. Nested parts can supply their own encodings. Use `format: byte` for a binary part. The reader limits a request to 128 parts, each at most 4 MiB, and boundaries to 70 characters.
- XML record bodies support elements, attributes, text, CDATA and unwrapped arrays. Name and namespace determine identity. The input reader prohibits DTDs and limits the document to 4,194,304 characters. A wrapped array uses an element with child item names.
- Buffered sequence uploads validate before dispatch. For opt-in incremental uploads see [streaming uploads](advanced.md#streaming-uploads). The endpoint buffers at most 4,194,304 UTF-16 code units and 10,000 records. Use an array schema for batch constraints and `itemSchema` for each value. When upload formats use different item types, the command exposes typed cases by named item schema. JSON text sequence records require an RS prefix and LF terminator.
- Stream responses use Mediator's `IStreamQuery<T>` or `IStreamCommand<T>` and `ISender.CreateStream`. When a stream has result headers or ordinary alternatives, use the generated [mixed result records](advanced.md#mixed-responses). Alternative formats with the same item type share a stream. Different item types generate distinct cases. JSON Lines, NDJSON, JSON text sequences, structured +json-seq suffixes and SSE are demonstrated. For a pure stream the endpoint negotiates Accept before dispatch, flushes each item and observes request cancellation. For SSE, use string data with optional id, event and decimal retry delay in milliseconds.

## Documentation metadata

Inspect the generated registration class for the nested `Contract` and `Operation` records. The route group shares contact, license, tags, server variables, dialect, documentation and webhook names. Individual endpoints include method, template, effective servers, parameter details, request example names, response links, callback names and grouped security requirements. ASP.NET Core also receives operation names, summaries, descriptions, tags, accepted content and response types. The host owns authentication, policy definitions, delivery of callbacks and any resource discovered through a link.

Use the [feature index](openapi-31-coverage.md) to distinguish generated behavior from documentation examples. Generated checks cover duration, hostnames, IDNs, IPv4 and IPv6, IRI references, URI templates, JSON pointers and regular expressions. OAM209 reports unrecognized formats retained as annotations. OAM210 rejects unsupported validation keywords on reachable models. The Store partner examples use an explicit opt-out so those constraints stay with their owning service.

## Boundaries and troubleshooting

- See [advanced features](advanced.md) for multiple files, structured parameters, overlapping request alternatives, nested tuples, local dynamic references, callback generation and incremental uploads. Opt out of unsupported transports or specialized response behavior. Keep application-specific realtime logic in partial records.
- The reader and ASP.NET Core serializer determine several edge cases, including property-name casing and date conversions. String constraints apply to string values. Numeric multiples use decimal arithmetic. Keep discriminator cases dedicated to one parent. Use simple string or numeric response headers. Boolean and enum response headers use their wire values. Use JSON content for nested response headers. ETag and Location are checked before headers are written.
- `OAM001–009` cover inputs, references and configuration. `OAM100–113` cover operations, bindings and authorization. `OAM200–210` cover model mappings and constraints. `OAM300–309` cover dependencies, host layout and handlers. See the [diagnostic catalog](diagnostics.md) for causes and fixes. Some C# declaration conflicts and incompatible target versions surface as compiler errors directly.
- If no endpoints appear, verify all item metadata in the generated editorconfig under `obj`, confirm `Endpoints` is selected in the host, and call its registration method. If a handler is missing, check project references, the exact response type and Mediator's assembly configuration.
- Benchmark runtime behavior with the README command and the filter `'*HttpBenchmarks*'`. It compares the two implementations over loopback for fixed inputs. The handwritten routes are comparison fixtures only.
