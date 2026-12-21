# AutoStack.OpenAPIMediator

Generate ASP.NET Core 11 Minimal APIs, typed models and [Mediator](https://github.com/martinothamar/Mediator) commands and queries from OpenAPI. Implement the handler in C#. Each generated endpoint binds the HTTP inputs, constructs the message, checks structural constraints, forwards request cancellation to `ISender` and maps the result back to HTTP.

[Start with Hello World](docs/getting-started.md) or explore [Store](#try-store). Install [RC5 from NuGet](https://www.nuget.org/packages/AutoStack.OpenAPIMediator/1.0.0-rc.5) in the application and host projects. For development builds, use the [local package instructions](#install-a-local-build).

```sh
dotnet add package AutoStack.OpenAPIMediator --version 1.0.0-rc.5
```

[Configuration and extensions](docs/configuration.md) · [Diagnostics](docs/diagnostics.md) · [Changelog and versioning](CHANGELOG.md) · [Contributing](CONTRIBUTING.md)

The [product requirements](docs/product-requirements.md) describe the release goals. The [support guide](docs/support.md) covers current behavior and limitations.

[Advanced features](docs/advanced.md) covers multi-file contracts, complex parameters, credential callbacks, JSON Schema validation, webhooks and streaming uploads. [ASP.NET export](docs/store-export.md) explains the optional managed transformers. The project is available under the [MIT license](LICENSE).

## Try Store

Use the .NET 11 SDK pinned in [global.json](global.json). From the repository root run

```sh
dotnet restore --locked-mode
dotnet build -c Release --no-restore
dotnet test -c Release --no-build
dotnet run --project samples/Store.Api -c Release --no-build -- --environment Development --urls http://127.0.0.1:5091
```

Open [Scalar](http://127.0.0.1:5091/scalar/) to browse Store and send requests. Visual Studio opens Scalar automatically with the Store.Api launch profile. For protected sample routes, enter `reader` or `writer` for the `X-Store-Role` API key.

For native-compatible [compile-time documents](docs/store-export.md#compile-time-documents), open [Store](http://127.0.0.1:5091/openapi/Store.json), [Warehouse](http://127.0.0.1:5091/openapi/Warehouse.json), [Catalog](http://127.0.0.1:5091/openapi/Catalog.json) or [Exchange](http://127.0.0.1:5091/openapi/Exchange.json). Rebuilding updates each document from its contract.

In Development, `/openapi/v1.json` serves the [3.2 export](docs/store.aspnetcore.json) embedded at build time, using the current origin. After changing contracts, [regenerate the export](docs/store-export.md#reproduction) and rebuild Store.Api.

In a second terminal try

```sh
curl -i http://127.0.0.1:5091/api/v1/health-information
curl -i -X QUERY -H "X-Store-Role: reader" -H "Content-Type: application/json" -d '{"term":"pens"}' http://127.0.0.1:5091/api/exchange/catalog
curl -N -H "X-Store-Role: reader" -H "Accept: text/event-stream" http://127.0.0.1:5091/api/exchange/events
curl -i -H "X-Store-Role: reader" http://127.0.0.1:5091/api/v1/orders
curl -i -H "X-Store-Role: writer" -H "Content-Type: application/json" -d '{"reference":"item-1","quantity":2}' http://127.0.0.1:5091/api/v1/orders
```

Use `curl.exe` if your shell aliases curl. Store keeps orders in memory. Its role header works only in Development and is intended for local demonstrations. Supply your own authentication scheme in a real host.

Follow [the contract](samples/contracts/store.openapi.yaml), [query handlers](samples/Store.Application/Queries.cs), [order commands](samples/Store.Application/Orders.cs) and [host](samples/Store.Api/Program.cs). The [Store coverage guide](docs/store-coverage.md) pairs each route with the behavior it demonstrates. The [Warehouse contract](samples/contracts/warehouse.openapi.json) adds OpenAPI 3.0 JSON to the 3.1 YAML sample. The [Exchange contract](samples/contracts/store32.openapi.yaml) adds OpenAPI 3.2. See the [3.2 index](docs/openapi-32-coverage.md) for the wire examples and the [handlers](samples/Store.Application/Exchange.cs) for ordinary and streaming messages. The integration suite exercises all 132 method and path pairs with loopback HTTP. The package test builds an isolated offline feed from restored archives, installs the generator and exercises the sample again in layered, compact and separate command/query layouts.

Use `x-roles: [writer, manager]` on a document or operation to accept either role without registering a named policy. For HTTP, API key and mutual TLS, this replaces native roles. OAuth2 and OpenID Connect scopes still apply. An operation can clear inherited roles with `x-roles: []` while keeping authentication.

With the JWT bearer package referenced, the endpoint generator exposes `Add{Name}Authentication` with one required `Action<JwtBearerOptions>` per active JWT scheme. See [Store.Api](samples/Store.Api/Program.cs) for the `partner`, `bearer`, `directory` and `shop` callbacks.

To accept role-bearing machine tokens without delegated scopes, opt in per document using [application token authorization](docs/support.md#application-tokens). A missing scope alone never identifies a machine.

The [security guide](docs/support.md#authentication-and-authorization) explains how to configure the Shop and Directory bearer handlers. Store exercises native scheme requirements, OAuth scopes, alternatives, combined credentials and host policies at `/api/exchange/access/*`. The [sample security cases](docs/store-coverage.md#security-cases) exercise JWTs, Basic authentication, API keys and TLS client certificates. The sample accepts demonstration credentials only in Development.

The [OpenAPI 3.1 index](docs/openapi-31-coverage.md) links each field and example to its YAML and test. The [verification guide](docs/store-coverage.md#reproduce-verification) includes the independent Python specification checks. Python is only needed for that audit.

## Native AOT

Store.Api publishes as a native executable by default. Install the [Native AOT prerequisites](https://learn.microsoft.com/dotnet/core/deploying/native-aot/) for the target OS. The repository pins the .NET 11 SDK and Roslyn 5.12. After the locked restore and Release build above, publish and run the native HTTP suite from PowerShell 7.

```powershell
./tests/Native/verify.ps1
```

To publish without running tests, use `dotnet publish samples/Store.Api -c Release --no-restore -o artifacts/native`. Launch `artifacts/native/Store.Api.exe` on Windows or `./artifacts/native/Store.Api` on Linux with the same environment and URL arguments as above. The regular `dotnet run` workflow is managed.

In a consumer web project enable `<PublishAot>true</PublishAot>` and call `builder.Services.AddStoreJson()` before building the host. Substitute the document name for Store and register each document that generates endpoints. The [native guide](docs/support.md#native-aot) describes the generated serializers and the test boundary.

## Install a local build

```sh
dotnet pack src/AutoStack.OpenAPIMediator.Package -c Release --no-build -o artifacts/feed -p:PackageVersion=1.0.0-local.1
```

Add the absolute path of `artifacts/feed` to your consumer's NuGet sources. Use a fresh prerelease version for each changed archive to avoid a cached package. In each generating project, target `net11.0` and C# 15. For a project without central version management the common configuration looks like

```xml
<PropertyGroup>
  <OpenApiMediatorGenerate>Commands;Queries</OpenApiMediatorGenerate>
</PropertyGroup>
<ItemGroup>
  <PackageReference Include="AutoStack.OpenAPIMediator" Version="1.0.0-local.1" PrivateAssets="all" />
  <OpenApiMediatorDocument Include="../contracts/store.openapi.yaml" Name="Store" Namespace="Store" />
</ItemGroup>
```

Use the same document, name and namespace at each layer. Add `OpenApiMediatorReference` for reference-only files. For advanced whole-request Draft 2020-12 validation, reference `JsonSchema.Net` 7.3.1 in the host. This dependency stays out of the compiler package. Set the output flags per project.

| Project | OpenApiMediatorGenerate | Additional references |
| --- | --- | --- |
| Contracts | `Models` | None |
| Application | `Commands;Queries` | Contracts and `Mediator.Abstractions` 3.0.2 |
| Web host | `Endpoints` | Application and `Mediator.SourceGenerator` 3.0.2 as a private asset |

For two projects use `Models;Commands;Queries` in Application and remove the Contracts reference. Keep endpoints in the host so Mediator sees already compiled messages and handlers. [Store's shared settings](samples/Directory.Build.props) illustrate the options. Its [local build targets](samples/Directory.Build.targets) are for developing the generator itself.

For a GET operation named `GetOrder` the generated query looks like

```csharp
public sealed partial record GetOrderQuery(
    Guid OrderId
) : IQuery<Order>;
```

Only the web host needs ASP.NET Core. The generated endpoint binds `[FromRoute(Name = "orderId")] Guid boundOrderId` and constructs `new GetOrderQuery(boundOrderId)`. Commands and queries have plain typed parameters, so callers can construct them without HTTP context.

Implement `IQueryHandler<GetOrderQuery, Order>` in Application. Extend the query with a handwritten partial record in its generated namespace for application-specific features such as realtime subscriptions. Configure your host with the generated namespace and the application assembly in scope.

```csharp
builder.Services.AddMediator(options => options.Assemblies = [typeof(GetOrderQuery)]);
builder.Services.AddStoreJson();
// Configure authentication, authorization policies and application services here.
var app = builder.Build();
app.UseAuthentication();
app.UseAuthorization();
app.MapStoreEndpoints();
app.Run();
```

## Development

- [Release and trusted publishing guide](docs/publishing.md)
- [Reader and emitter design](docs/parsing.md)
- [Configuration, diagnostics and troubleshooting](docs/support.md)
- [Delivery and acceptance criteria](docs/product-requirements.md#acceptance-and-verification)

After building, expand **Generated** in each Store project in Solution Explorer. Reload the project if it was already open before the first build. Store.Contracts contains models and response records, Store.Application contains commands and queries, and Store.Api contains endpoint methods and registrations. These links show the last build and are excluded from compilation. When `EmitCompilerGeneratedFiles` is enabled, a rebuild refreshes this generator’s `.g.cs` files in `CompilerGeneratedFilesOutputPath`. After removing or renaming operations, build the project to refresh the inspection files.

Inspect generated source under `obj/Release/net11.0/generated` after a rebuild with `-p:EmitCompilerGeneratedFiles=true`. Keep this output out of source control. Run a smoke benchmark with

```sh
dotnet run -c Release --project benchmarks/AutoStack.OpenAPIMediator.Benchmarks -- --filter '*GeneratorBenchmarks*' --job Dry --inProcess
```

For short measurements use `--job short --inProcess` with this version of BenchmarkDotNet. Fixtures measure parsing, initial generation, cached reruns and one-operation edits for 10, 100, 500 and 1,000 operations. A dry run is a functional check only.

## Per-user cache convention

Include query partials as OpenApiMediatorMessageSource in each generation project and use OpenApiMediator.cs for conventions. Annotate a query with `[OpenApiCacheForUser(Seconds = 30)]` from AutoStack.OpenAPIMediator. Use a positive integer literal. The early generator reads attribute syntax directly, so use the attribute name without an alias.

Each affected document requires an implementation of `internal static partial void ConfigureUserCache(RouteHandlerBuilder endpoint, int seconds)` on its endpoint registration class. The host owns storage and authenticated identity variation. Never share personalized responses between users. The Store sample attaches metadata for inspection without storing responses.

## Independent security export

When generating `Endpoints;BindingMetadata`, register `options.WithStoreBindingMetadata()` in the ASP.NET Core OpenAPI options for Store. The transformer reads the effective endpoint security groups, scopes, roles and anonymous access and emits typed scheme definitions for referenced schemes. Runtime endpoint names may have a prefix while public operation IDs stay unchanged. Use `WithStoreContract()` only when the complete source document overlay is intended.

For a split solution, supply `OpenApiMediatorMessageSource` from the command and query projects that own each included document. Exclude build outputs. The generator skips parsing files without candidate partial records.
