# Hello World in five minutes

Use the .NET 11 SDK listed in [global.json](../global.json). The quickest way to see the generator in action is to run the example from the repository root. It builds the generator from source, so you can try it before there is a public package.

```sh
dotnet run --project samples/HelloWorld.Api -- --urls http://127.0.0.1:5092
```

In a second terminal, run `curl -i http://127.0.0.1:5092/hello/Ada`. Expect HTTP 200 with the JSON string `"Hello, Ada!"`. Try a name longer than 40 characters to see HTTP 400. On Windows PowerShell, use `curl.exe`.

## 1. Describe the route

The entire [contract](../samples/contracts/hello.yaml) is one public operation. The empty security array explicitly allows anonymous requests.

```yaml
openapi: 3.1.0
info: { title: Hello World, version: '1' }
paths:
  /hello/{name}:
    get:
      operationId: SayHello
      security: []
      parameters:
        - name: name
          in: path
          required: true
          schema: { type: string, maxLength: 40 }
      responses:
        '200':
          description: A greeting
          content:
            application/json:
              schema: { type: string }
```

The operation ID becomes `SayHelloQuery`. The required path value becomes `string Name`, and the JSON response becomes the Mediator result type `string`.

## 2. Handle the query

[HelloWorld.Application](../samples/HelloWorld.Application/HelloWorld.Application.csproj) selects `Models;Queries`. Its only handwritten C# file is [SayHelloHandler.cs](../samples/HelloWorld.Application/SayHelloHandler.cs).

```csharp
using Greetings.Queries;
using Mediator;

namespace Greetings;

public sealed class SayHelloHandler : IQueryHandler<SayHelloQuery, string>
{
    public ValueTask<string> Handle(SayHelloQuery query, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult($"Hello, {query.Name}!");
    }
}
```

The generator supplies `public sealed partial record SayHelloQuery(string Name) : IQuery<string>;`. Keep the handler in the application project. This keeps HTTP types out of the message and makes the compiled query visible to the host's Mediator generator.

## 3. Map the endpoint

[HelloWorld.Api](../samples/HelloWorld.Api/HelloWorld.Api.csproj) selects `Endpoints` and references the application. Its [entry point](../samples/HelloWorld.Api/Program.cs) is

```csharp
using Greetings;
using Greetings.Queries;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddMediator(options => options.Assemblies = [typeof(SayHelloQuery)]);
builder.Services.AddHelloJson();

var app = builder.Build();
app.MapHelloEndpoints();
app.Run();
```

Build and inspect the **Generated** folder in Visual Studio. Change `maxLength` to 2, restart and try Ada again. Revert the change to restore the example.

## Use the package outside this repository

Use two sibling projects and a sibling `contracts/hello.yaml`. Copy the contract, handler and entry point above. For a local prerelease, build the repository and follow [Install a local build](../README.md#install-a-local-build). Put the following properties and items inside both projects, replacing the local version with your exact package version. This example assumes ordinary NuGet versioning.

```xml
<PropertyGroup>
  <TargetFramework>net11.0</TargetFramework>
  <Nullable>enable</Nullable>
  <ImplicitUsings>enable</ImplicitUsings>
</PropertyGroup>
<ItemGroup>
  <PackageReference Include="AutoStack.OpenAPIMediator" Version="1.0.0-local.1" PrivateAssets="all" />
  <OpenApiMediatorDocument Include="../contracts/hello.yaml" Name="Hello" Namespace="Greetings" />
</ItemGroup>
```

| Project | SDK | Set OpenApiMediatorGenerate | Also add |
| --- | --- | --- | --- |
| HelloWorld.Application | Microsoft.NET.Sdk | `Models;Queries` | `Mediator.Abstractions` 3.0.2 |
| HelloWorld.Api | Microsoft.NET.Sdk.Web | `Endpoints` | Project reference to HelloWorld.Application and `Mediator.SourceGenerator` 3.0.2 with `PrivateAssets="all"` |

Set the property inside a `PropertyGroup`, for example `<OpenApiMediatorGenerate>Endpoints</OpenApiMediatorGenerate>`. The repository samples inherit extra settings for source builds. Consumers need only the package and the references above. See [configuration](configuration.md), [diagnostics](diagnostics.md) and [Store examples](store-coverage.md) for the next steps.
