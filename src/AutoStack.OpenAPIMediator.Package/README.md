# AutoStack.OpenAPIMediator

Generate ASP.NET Core 11 Minimal APIs and [Mediator](https://github.com/martinothamar/Mediator) messages from OpenAPI 3.0, 3.1 or 3.2 YAML and JSON. You implement the handler. Generated endpoints bind inputs, check contract constraints and dispatch the message with request cancellation.

## Install

Use .NET 11 and C# 15. From each project directory run the following command, substituting the exact version shown on this package page. Include the prerelease suffix if present.

```sh
dotnet add package AutoStack.OpenAPIMediator --version VERSION
```

Set `PrivateAssets="all"` on the package reference. Declare the same contract in both projects.

```xml
<ItemGroup>
  <OpenApiMediatorDocument Include="../contracts/hello.yaml" Name="Hello" Namespace="Greetings" />
</ItemGroup>
```

1. In the application project reference `Mediator.Abstractions` 3.0.2 and set `<OpenApiMediatorGenerate>Models;Commands;Queries</OpenApiMediatorGenerate>` in a property group.
2. In the web project reference the application and `Mediator.SourceGenerator` 3.0.2. Set `<OpenApiMediatorGenerate>Endpoints</OpenApiMediatorGenerate>`.
3. Implement the generated message's handler. Register Mediator with the application assembly and call `builder.Services.AddHelloJson()` and `app.MapHelloEndpoints()`.

The [five-minute example](https://github.com/AutoStack-Performance/AutoStack.OpenAPIMediator/blob/main/docs/getting-started.md) includes the complete contract, handler and host. The [Store sample](https://github.com/AutoStack-Performance/AutoStack.OpenAPIMediator/blob/main/docs/store-coverage.md) demonstrates authentication, validation, file transfers, streaming and Native AOT.

[Configuration](https://github.com/AutoStack-Performance/AutoStack.OpenAPIMediator/blob/main/docs/configuration.md) · [Diagnostics](https://github.com/AutoStack-Performance/AutoStack.OpenAPIMediator/blob/main/docs/diagnostics.md) · [Feature boundaries](https://github.com/AutoStack-Performance/AutoStack.OpenAPIMediator/blob/main/docs/support.md) · [Changelog](https://github.com/AutoStack-Performance/AutoStack.OpenAPIMediator/blob/main/CHANGELOG.md) · [MIT license](https://github.com/AutoStack-Performance/AutoStack.OpenAPIMediator/blob/main/LICENSE)
