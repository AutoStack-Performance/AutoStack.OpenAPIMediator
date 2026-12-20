# Configuration

## Assembly conventions

Create `OpenApiMediator.cs` in the consuming project or link the same file into each project that generates part of a contract. The NuGet package automatically passes that C# source to the early generation step. The filename matters. Place unrelated assembly attributes elsewhere.

```csharp
using AutoStack.OpenAPIMediator;

[assembly: OpenApiSchemaNamespace("Common", "Store.Contracts.Shared")]
[assembly: OpenApiMessageNamespace(Commands = "Store.Commands", Queries = "Store.Queries")]
[assembly: OpenApiMiddlewareRequestHeaders("If-None-Match", "Idempotency-Key")]
[assembly: OpenApiMiddlewareResponseHeaders("ETag", "Cache-Control")]
[assembly: OpenApiUuidRouteTags("Orders", Document = "Store")]
```

The schema rule applies to `Common` and dotted descendants such as `Common.Order`. Matching names retain their namespace even when consumed by just one document. Equivalent models share one declaration. Incompatible definitions produce OAM201. Each attribute accepts an optional `Document` property. Existing XML conventions continue to work under the same specificity and conflict rules.

Use positional string literals for names and literal property values. Constants, aliases for attribute names, conditional compilation, commas and pipes in values are unsupported. OAM005 identifies invalid configuration. The early pass reads Roslyn syntax before generated models are exposed to downstream generators. The attributes are internal and conditional, with no runtime package dependency.

### Message namespace discovery

An untagged `OpenApiMessageNamespace` supplies defaults. Omit either property to keep that kind's document convention. A matching handwritten top-level partial record determines the namespace for that message, including references from generated endpoints and status results that follow the message. Use the final command or query name, including any configured rename. Handler namespaces are independent.

```csharp
namespace Store.Sales;

public sealed partial record GetOrderQuery(Guid Id) : ILiveQuery
{
    public Uri QueryUri => new($"/api/v1/orders/{Id:D}", UriKind.Relative);
}
```

With the Store sample's custom constructor hook the partial owns the positional parameters. For ordinary generated constructors, omit the parameter list. A partial record needs a named namespace. Nested types, generic records, file-local types and record structs are ignored. Different namespaces for the same message or a conflicting explicit mapping produce OAM005. Tag and operation mappings remain available for consumers with explicit conventions.

By default the package inspects the project's compile items. When models, messages and endpoints are split across assemblies, include the same message source files in each generating project via a common build file. An explicit source set replaces local discovery. These inputs are read as Roslyn additional files and do not link handler code into other assemblies. Use the same conditional compilation symbols in each project for partial declarations.

```xml
<ItemGroup>
  <OpenApiMediatorMessageSource Include="$(MSBuildThisFileDirectory)Application/Features/**/*.cs" />
</ItemGroup>
```

Only names and namespaces feed the document generation step. Editing a method body leaves this input unchanged. See [Store](../samples/Directory.Build.props) for the split project setup.

## Host conventions

### Automatic response inference

Set `InferApplicationResults="true"` on the document in each generating project. The Warehouse sample enables this in its shared props.

```xml
<OpenApiMediatorDocument Include="warehouse.openapi.json"
                         Name="Warehouse" Namespace="Store.Warehouse"
                         InferApplicationResults="true" />
```

A single direct JSON success supplies the Mediator result. A non-null query success and a declared 404 infer a nullable result. A command with only a status-specific 404 as its application error also returns a nullable DTO. Shared unconstrained problems leave ordinary command results unchanged. A nullable success with a 404 generates separate success and missing cases. For a 204 with an empty or status-specific 404 the handler returns a NoContent or NotFound case.

To declare an application error in the contract, give the application/problem+json response a required status property with a single numeric enum value matching the HTTP status. The generator emits the corresponding typed outcome. Incompatible literal statuses report OAM106.

Related resources can determine Location when automatic inference is enabled. These conventions require a shared OpenAPI tag and the same referenced schema.

- A specialized POST returning 201 can use the collection of a sibling GET returning that resource.
- A POST returning 200 can point to an enclosing GET resource returned directly or as a required property.
- A retry returning 202 can reuse the enclosing collection POST and the identifier in its acknowledgement when the original POST returns the same 202 schema with Location and the resource has a GET.

An explicit template takes precedence. Keep explicit templates for unrelated resources and alternate identifiers. The generator preserves JSON media types with a +json suffix.

A 201 or 202 Location can be built from the collection path and a required scalar id, a unique property ending in Id, or key. For other resource URLs, set the operation extension x-location-template to a service-relative path such as /orders/{route.orderId}/items/{id}. The generator prepends the route prefix. A 202 can declare the nonnegative integer default for Retry-After on its header schema. Generated direct results use host JSON options.

Explicit `ApplicationResult` takes precedence. Response hooks still own their HTTP translation. Handler-owned headers, multiple success cases, JSON null as a successful body, streams and custom media retain their existing behavior. The setting defaults to false, preserving the original serialization and message sharing behavior.

An invalid flag produces OAM005. Compatible inferred messages with a common CLR identity are emitted once. OAM102 indicates different message kinds, result types or constructor signatures sharing that identity.

Implement the optional static partial method `OnValidationError(HttpContext http, Dictionary<string, string[]> errors, ref IResult? result)` on a document's registration class to customize structural errors. Set the result to your host's Problem Details result. Leaving it null preserves the default. This hook covers generated constraint and JSON Schema checks. ASP.NET binding errors and middleware failures retain their own error handlers. See the Store sample's ValidationErrors.cs.

Set `RejectUnexpectedBody="true"` on a document to reject content on operations with no request body before dispatch. This uses ASP.NET Core body detection and the validation error hook. The default leaves unexpected content to the host.

Use `Customize="MessageResponse"` when a response depends on a typed identifier from the dispatched message. This variant of `MapResponseAsync` takes the message before the result, HTTP context and cancellation token. It can be combined with `Construct` or `Dispatch`. Selecting both response signatures is an error.

Use `ConstructAsync` for asynchronous input conversion such as reading a bounded upload or looking up a resource key. Implement `CreateMessageAsync(BoundRequest request, HttpContext http, ISender sender, CancellationToken ct)` returning `ValueTask<TMessage>`. Pass the cancellation token to reads and enforce the upload limit while reading even if the client omits Content-Length.

Share these items across all participating projects so endpoint signatures agree with the compiled messages.

```xml
<ItemGroup>
  <OpenApiMediatorDocument Include="shop.yaml" Name="Shop" Namespace="Example.Shop"
                           EndpointNamePrefix="Shop." RejectUnexpectedBody="true" />
  <OpenApiMediatorNamespace Include="Stock" Document="Shop"
                            Commands="Example.Stock.Writes" Queries="Example.Stock.Reads" />
  <OpenApiMediatorSchemaNamespace Include="Common" Namespace="Example.Shared" />
  <OpenApiMediatorType Include="InventoryPage" Document="Shop" Type="Example.Page&lt;Example.Item&gt;" />
  <OpenApiMediatorRequestHeader Include="If-None-Match" HandledBy="Middleware" />
  <OpenApiMediatorResponseHeader Include="ETag" HandledBy="Middleware" />
  <OpenApiMediatorResponseHeader Include="ETag" Document="Shop" Operation="GetVersion"
                                 HandledBy="Endpoint" />
  <OpenApiMediatorOperation Include="GetItem" Document="Shop" NullableResponse="true" />
  <OpenApiMediatorOperation Include="FindOrder" Document="Shop" ConstrainUuidRoutes="true" />
  <OpenApiMediatorOperation Include="CreateItem" Document="Shop" Location="/items/{id}" />
  <OpenApiMediatorOperation Include="QueueExport" Document="Shop" Location="/exports/{route.exportId}"
      RetryAfterSeconds="2" NullableResponse="true" />
  <OpenApiMediatorOperation Include="RemoveItem" Document="Shop" ApplicationResult="System.Boolean" />
  <OpenApiMediatorOperation Include="ImportOrder" Document="Shop"
      MessageNamespace="Sales.Orders" Customize="Construct+Response"
      ApplicationResult="Sales.Orders.Receipt" />
  <OpenApiMediatorOperation Include="AdjustStock" Document="Shop" Customize="Message+Response" />
</ItemGroup>
```

To apply UUID route constraints by OpenAPI tag, add an item such as the following to the host build.

~~~xml
<ItemGroup>
  <OpenApiMediatorUuidRouteTag Include="Orders;Invoices" Document="Store" />
</ItemGroup>
~~~

The document is optional. Matching is case-sensitive and any matching tag enables the convention. Only simple UUID path parameters change. An explicit operation setting wins, including false.

Use `ConstrainUuidRoutes="true"` to match simple UUID path parameters at routing time. Malformed UUIDs then miss the route. Other parameters retain normal binding.

For independent ApiExplorer exports, add `options.WithShopBindingMetadata()` in `AddOpenApi` when generating `Endpoints;OpenApi`. This supplements existing bound parameters and CLR model members with validation constraints, documents middleware headers and adds response headers to observed statuses. Route registration, media types, body types, statuses and security still come from the host. Use this mode separately from the complete contract export.

The prefix applies to endpoint names only. The public operation ID stays unchanged. Message namespace rules match OpenAPI tags. Schema namespace rules match a component name or a dotted component prefix. The longest matching prefix wins. Use the same mapping across documents to emit one declaration for compatible components. A disagreement in generated members or schema constraints, including referenced scalars, produces OAM201. Map nested models too if the parent depends on them.

Header names are case insensitive. Operation rules take precedence over document defaults and document rules take precedence over global defaults. Conflicting matches at equal precedence fail the build.

Use `OpenApiMediatorType` to reuse a public class or closed generic already visible in the compilation. Supply the component key and fully qualified type names. The generator checks public members, required nullability, basic wire types, JSON names and input construction. It rejects extra visible members. Keep application-specific converters and nested serialization covered by round-trip tests.

For an existing public enum, map the schema with `OpenApiMediatorType`. Integer literals must match all distinct CLR values exactly. The member names and declaration order can differ. For strings, use the generated PascalCase identifiers and supply the exact wire labels via `JsonStringEnumMemberName` when they differ. Supply an explicit JSON converter on the enum and test its case and number handling. The generator checks declared labels and cannot inspect arbitrary converter logic. See `OrderRevision` in Store.Contracts for the integer example.

Middleware takes responsibility for reading, validating or writing its headers. They remain documented. Implement the optional static partial method `Configure(RouteHandlerBuilder endpoint)` in the generated endpoint's partial class to attach cache or other host metadata.

Use `NullableResponse` for commands or queries where a documented 404 represents a missing resource. This requires one non-null JSON success with no handler-owned headers after configured Location and Retry-After handling. A declared 404 on its own leaves the response unchanged. An explicit `ApplicationResult="Mediator.Unit"` can supply a single bodyless 204 with no handler-owned headers.

For a bodyless 204 with a declared 404 and no handler-owned headers, choose `ApplicationResult="System.Boolean"` to map true to 204 and false to 404. The convention requires explicit selection.

A 202 JSON response can use a Location path containing only literal segments and required route values, or include a result identifier. Set `RetryAfterSeconds` to a nonnegative integer within the declared integer Retry-After bounds for a 202 response. Both headers are written only after resolving any nullable 404. Leave the delay unset when the handler determines the value and use a custom response for dynamic transport behavior.

For a 201 JSON result with a Location header, use a local path such as `/jobs/{route.jobId}/notes/{id}`. Exactly one placeholder names a required non-null string or integer result property. Optional `route.` placeholders refer to required UUID or integer path parameters by wire name. Literal segments can follow the identifier. The endpoint formats each value using invariant culture and escapes it as one URL segment.

Use `Construct` when an application already owns a positional constructor, for example when serialized commands have durable identities. Declare its parameters on the application partial record. The generator supplies the Mediator interface and validates the wire values in a private endpoint-local `BoundRequest` before calling the required partial `CreateMessage(BoundRequest request, HttpContext http)`. See the Store GetOrder query and OrderMapping endpoint. Choose either this hook or `Message` for a given operation.

An optional fully qualified `ApplicationResult` overrides the Mediator result type. It accepts closed generic types and nullable results. For a single JSON 200 with matching nullability and no handler-owned headers, the application type can supply the body directly. JSON 201 and 202 responses support the configured headers described above. Any result identifier must be a required property on the wire and accessible on the application result. Register the generated JSON context in the host. The ASP.NET endpoint then exposes that type as its actual result metadata. Check its wire compatibility with the contract. For a different shape or status, use the `Response` hook to translate the result.

For shared messages across documents, use the same message namespace, resolved message name, kind, result type and constructor signature. When inputs differ, select `Construct` on both operations and implement the typed mappings. Only a single message declaration is emitted. Each endpoint binds its own wire input. Conflicting signatures produce a diagnostic. The operation-level `MessageNamespace` takes precedence over tag defaults.

When distinct operations dispatch one existing application message, set `MessageName` on each `OpenApiMediatorOperation` to the same complete record name, including the Command or Query suffix. This affects only the Mediator declaration. Endpoint classes, DTO names and OpenAPI operation IDs remain operation-specific. Use this only when both operations map to the same application contract.

Managed hosts with OpenApiMediatorDeferEndpoints enabled can implement a private static partial DispatchAsync method directly on the generated endpoint class. The generator discovers the partial implementation in the exact namespace at compilation time. The signature accepts the message, HttpContext, ISender and CancellationToken and returns ValueTask of the generated result. Removing the implementation restores direct dispatch. Stream operations retain generator-owned lifetime management. Early output for Native AOT and request delegate generation still requires explicit Dispatch configuration.

`Customize` accepts `Message`, `Dispatch` and `Response` separated by plus signs. Implement the selected private static partial methods on the endpoint. The compiler requires their exact signatures. `MapMessage` receives the validated message and HTTP context. `DispatchAsync` receives the message, context, sender and cancellation token and returns a typed ValueTask. `MapResponseAsync` receives the typed result, context and cancellation token and returns a ValueTask of IResult. Leave dispatch to the generator for ordinary requests. Streaming operations retain generated lifetime management.

For a document secured by one OAuth2 or OpenID Connect scheme, the host can supply its already authenticated principal.

```csharp
services.AddShopAuthorization(options =>
{
    options.UseHostAuthentication = true;
    options.StrictIdentityClaims = true;
    options.RoleMatch = AutoStack.OpenAPIMediator.Generated.RoleMatch.All;
});
```

The host must select the correct scheme, validate issuer and audience, and run authentication before authorization. Enriched claims remain available to handlers. Strict mode accepts delegated scopes from a single `scp` claim. Application tokens require separate opt-in. The default role match remains `Any`. Use `All` to require each declared role on the same identity.

Use [Hello World](getting-started.md) for a complete build. Each participating project references the package privately, declares the same roots and referenced files, and chooses its own outputs. The analyzer runs during compilation. The web project references the assembly containing its messages.

```xml
<PropertyGroup>
  <OpenApiMediatorGenerate>Models;Commands;Queries</OpenApiMediatorGenerate>
  <EmitCompilerGeneratedFiles>true</EmitCompilerGeneratedFiles>
</PropertyGroup>
<ItemGroup>
  <OpenApiMediatorDocument Include="../contracts/shop.yaml" Name="Shop"
                           Namespace="Example.Shop" RoutePrefix="/v1" />
  <OpenApiMediatorReference Include="../contracts/models/**/*.yaml" />
</ItemGroup>
```

## MSBuild inputs

| Setting | Default and behavior |
| --- | --- |
| OpenApiMediatorDocument | One item per entry document. Include a local YAML or JSON path. Use unique Name values. |
| Name | Required C# identifier. Shop produces MapShopEndpoints and AddShopJson. |
| Namespace | Required dot-separated C# namespace. Use the same spelling across layers. |
| RoutePrefix | Optional literal path. Overrides document routePrefix, which overrides inference from common server paths. Use `/` for root. Set explicitly with template variables, different base paths or operation-specific servers. |
| OpenApiMediatorReference | Additional local files visible to the reader. Paths in references resolve relative to the referencing file. These items generate no registrations. |
| OpenApiMediatorGenerate | Required semicolon-separated output flags per project. Commas also work. Use the table below. |
| OpenApiMediatorEnabled | Defaults to true. Set false to turn off generation, for example when compiling frozen sources. |
| OpenApiMediatorFormatGeneratedCode | Defaults to true. Set false to skip the final Roslyn whitespace pass for builds where source inspection is unnecessary. The compiler still parses and checks every source file. |
| OpenApiMediatorDeferEndpoints | Defaults to false. Managed hosts that do their own validation can opt into shorter registration statements and emit endpoint classes during regular generation. Other generators will no longer see the route mappings. Keep this off for ASP.NET generated validation, Native AOT, the request delegate generator and other consumers of route syntax. Messages and JSON contexts remain visible during pre-compilation. |
| OpenApiMediatorValidateHandlers | Defaults to true. False skips handler and layout matching for the endpoint host. Dependency, language and partial declaration checks still apply. |
| EmitCompilerGeneratedFiles | Standard SDK switch. Set true to inspect generated source on disk. |
| CompilerGeneratedFilesOutputPath | SDK inspection folder, normally under obj. Keep it out of normal Compile items. Recompilation refreshes this generator's snapshots. |

`OamPackageVersion` switches this repository's samples to installed packages. It is not a public generator option. Leave compiler-visible metadata and internal properties to the [package targets](../src/AutoStack.OpenAPIMediator.Package/build/AutoStack.OpenAPIMediator.targets).

## Output flags

| Flag | Where and why |
| --- | --- |
| Models | Generate data contracts and typed results in a contracts or application library. |
| Commands | Generate write messages in a library with Mediator.Abstractions and the models. |
| Queries | Generate read messages in a library with Mediator.Abstractions and the models. |
| Endpoints | Generate HTTP binding, validation, dispatch, JSON registration and route mappings in the ASP.NET Core host. Include Mediator.SourceGenerator. |
| BindingMetadata | Add to Endpoints for the ASP.NET Core binding metadata transformer alone. OpenApi already includes it. |
| StaticOpenApi | Add to Endpoints for build-time documents. Explicitly map the document using the generated MapShopOpenApi method. |
| OpenApi | Add to Endpoints for managed ASP.NET Core document transformers. See [export dependencies and registration](store-export.md). |

Use `Models;Commands;Queries` in one class library or split the outputs across referenced libraries. Generate each type once. Use `Endpoints;StaticOpenApi` for the native-friendly host example. Advanced schema validation can require JsonSchema.Net in the host. See [supported features](support.md).

## OpenAPI extensions

Use the exact keys below in an `x-openapi-mediator` object. Unknown keys inside the object are errors. Use `x-roles` separately at the document or operation level.

| Location | Key | Behavior |
| --- | --- | --- |
| Root | routePrefix | Set a literal local base path. |
| Root or operation | authorization | Choose exactly one of `{authenticated: true}`, `{anonymous: true}` or `{policy: Orders.Read}`. The host registers named policies. Keep selectors consistent with security. |
| Path operation | generate | Defaults to true. False excludes this operation and reports OAM113. |
| Operation | name | Override the generated C# base name. Keep a unique operationId even with an override. |
| Operation | kind | Set `query` or `command`. GET, HEAD, OPTIONS, TRACE and QUERY default to query. Other methods default to command. |
| Path operation | upload | Set `stream` for incremental sequence media. Without this opt-in the sequence is buffered for validation. |
| Schema | name | Override the generated model name, for example to resolve a collision. |
| Webhook operation | route | Supply a local receiver path such as `/events/entry`. Omitted routes stay unmapped. Explicit generate true requires a route. Supports name, kind, authorization and generate. |
| Callback operation | generate, name | Set generate true to emit the outbound JSON callback helper. Optionally override its name. The caller controls the destination. |
| Security scheme | generate | False suppresses the generated registration helper for this scheme. The host must still provide authentication for secured operations. |

```yaml
operationId: SearchOrders
security:
  - Shop: [orders.read]
x-roles: [reader, manager]
x-openapi-mediator:
  kind: query
  name: FindOrders
```

For an OAuth2 scheme named Shop this selects FindOrdersQuery, requires the orders.read scope and accepts either role. A security array lists alternatives. Multiple schemes within one alternative must all succeed. Operation security overrides document security. Use `security: []` for intentional anonymous access.

Operation x-roles replaces inherited roles. For non-OAuth and non-OpenID Connect schemes it replaces nonempty native role lists. An empty array clears those roles while retaining authentication and required scopes. Do not combine x-roles with anonymous access or a named policy at the same level. The [application-token exception](support.md#application-tokens) requires explicit host opt-in. Store's x-security-cases and x-application-token-cases are test data.

See [advanced contracts](advanced.md) for additional examples and [diagnostics](diagnostics.md) for troubleshooting.

## Native C# 15 outcomes

Multiple successful transport cases and distinct request media produce unions of named cases. Return a case directly and use pattern matching when consuming it. A single plain response still returns its DTO. Discriminated object hierarchies retain shared members, and overlapping anyOf values can represent multiple matches.

To expose an expected handler failure, opt in per operation.

```xml
<OpenApiMediatorOperation Include="WriteRemark" Document="Warehouse" ErrorOutcomes="409" />
```

The Store handler returns a `WriteRemarkSuccess` carrying a nullable string or a `WriteRemarkConflict`. A success with null writes JSON null. For a non-nullable success return the payload itself. A Problem Details case accepts optional Code, Title and Detail. Without values the endpoint returns the status for host status-code handling. An empty documented error has a parameterless case. Other documented errors remain available to middleware.

Separate selected statuses with `+`, for example `404+503`. Use `ResultNamespace` to share identical outcomes across documents with the same operation name. The default is the document Results namespace. Use one direct application/json success on 200 or on 201/202 with Location. Select distinct declared 4xx or 5xx responses with empty content or application/problem+json and no application-owned headers. OAM106 rejects incompatible combinations including custom response mapping, explicit application results and nullable missing-resource conventions.

The union converter persists a numeric status and a body so replay can distinguish cases with identical properties. The endpoint unwraps the case before writing HTTP. Version existing persisted results before adopting this representation.

A declared Location can also be supplied by a template on HTTP 200. For a single bounded binary 200, an explicit `ApplicationResult="System.Byte[]"` writes bytes using the declared media type. Keep the stream convention for large transfers.
