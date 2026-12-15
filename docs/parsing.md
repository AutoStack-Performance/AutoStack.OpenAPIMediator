# From OpenAPI text to Roslyn syntax

[ContractParser](../src/AutoStack.OpenAPIMediator.Core/ContractParser.cs) reads supplied text using Microsoft.OpenApi and Microsoft.OpenApi.YamlReader. Use a file name ending in `.json`, `.yaml` or `.yml` to select the reader. Core accepts OpenAPI 3.0, 3.1 and 3.2. Reader network loading is disabled. The [reference bundler](../src/AutoStack.OpenAPIMediator.Core/ReferenceBundle.cs) resolves declared inputs from Roslyn before the reader runs. Cancellation is checked before and after the synchronous read.

The native `ReadResult` exposes `Diagnostic.Errors` and `Diagnostic.Warnings`. Core clears the document on reader errors. Use the available native diagnostic pointers. The generator reports OAM diagnostics on the registered file. Locations are best-effort text matches for the relevant operation ID, reference or key. Repeated text can point to the first occurrence.

Microsoft.OpenApi 3.10 can fail while registering boolean property schemas. On that reader failure only, [BooleanSchemaReader](../src/AutoStack.OpenAPIMediator.Core/BooleanSchemaReader.cs) retries the 3.1 or 3.2 document with equivalent empty and negated empty schemas in schema maps. It leaves example payloads and unrelated booleans untouched. The result remains the native document. For 3.2, [reader checks](../src/AutoStack.OpenAPIMediator.Core/OpenApi32ReaderChecks.cs) remove the legacy required-description error for responses and inspect declarations of additional methods before relying on the merged operation dictionary. The compiler checks external references before generation and resolves reachable models at their use sites.

## Input

```csharp
var read = ContractParser.Parse(text, "store.openapi.yaml", cancellationToken);
if (read.Document is { } document)
{
    foreach (var source in OperationContext.Enumerate(document, cancellationToken))
    {
        var operation = source.Operation;
        var parameters = source.GetEffectiveParameters();
    }
}
```

[OperationContext](../src/AutoStack.OpenAPIMediator.Core/OperationContext.cs) carries the original document, path item, path, HTTP method and operation. Enumeration is ordered by path and method. Parameter lookup uses OpenAPI identity (name and location) so an operation declaration overrides the matching inherited parameter. Both input lists remain unchanged.

The Microsoft object graph is shared and mutable. Emitters must treat it as read-only. Use the native schema type flags, reference objects and composition lists. Keep naming, authorization, opt-outs, branch classification and collision checks in focused generator features during generation. The reader does not enforce these product-specific rules. Enumerating an operation does not authorize generating a route.

## Output

[EmitterPipeline](../src/AutoStack.OpenAPIMediator.Generator/Pipeline/EmitterPipeline.cs) snapshots its ordered emitters. Each `IEmitter<TSource, TContext>` receives the same input and the latest immutable context. It returns the context unchanged if its feature is absent. Cancellation interrupts the chain between emitters.

The internal [metadata pipeline](../src/AutoStack.OpenAPIMediator.Generator/Pipeline/EndpointPipeline.cs) takes a validated operation with an ID and an existing mapping expression.

```csharp
var initial = new EndpointContext(mappingExpression);
var updated = EndpointPipeline.Metadata.Execute(source, initial, cancellationToken);
```

For an operation with ID `getOrder` and summary `Get order`, the syntax changes from `mapping` to `mapping.WithName("getOrder").WithSummary("Get order")`. A description adds `WithDescription`. Tags and deprecation metadata follow. The handler pipeline applies policy, message binding, query guards, body metadata, structural validation, dispatch and result translation in order. Each stage returns the updated mapping and immutable statement list. The [endpoint finalizer](../src/AutoStack.OpenAPIMediator.Generator/Finalizers/EndpointFinalizer.cs) writes a single method with the accumulated statements. Contract text enters the tree as a string literal. This stage emits an expression only. The [operation pipeline](../src/AutoStack.OpenAPIMediator.Generator/Pipeline/OperationPipeline.cs) combines this expression with binding, authorization, validation, dispatch and response translation. [Document generation](../src/AutoStack.OpenAPIMediator.Generator/Pipeline/DocumentPipeline.cs) owns claims, diagnostics and registration. The [incremental generator](../src/AutoStack.OpenAPIMediator.Generator/OpenApiMediatorGenerator.cs) compares named source artifacts before parsing and formatting changed compilation units.

For Native AOT, the Roslyn 5.12 pre-compilation phase exposes route calls to the framework Request Delegate Generator. The same phase emits a [JSON context](../src/AutoStack.OpenAPIMediator.Generator/Emitters/Serialization/JsonContextEmitter.cs) for System.Text.Json to complete. This experimental Roslyn API is isolated to one registration. Generating those files from a compilation-dependent provider would make them invisible to the downstream generators. Only the optional JWT registration depends on a symbol check, so its output remains in the later phase.

To add an emitter, put it under `Emitters/<Feature>/` and register it in explicit order in the relevant pipeline. Keep artifact-specific Roslyn state local to one invocation. Begin caching at the document boundary and only introduce narrow immutable projections after measuring invalidation.
