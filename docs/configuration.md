# Configuration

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
