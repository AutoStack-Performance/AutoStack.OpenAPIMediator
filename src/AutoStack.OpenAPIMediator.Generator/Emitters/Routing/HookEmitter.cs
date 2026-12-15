using AutoStack.OpenAPIMediator.Generator.Pipeline;

namespace AutoStack.OpenAPIMediator.Generator.Emitters.Routing;

internal static class HookEmitter
{
    internal static IEnumerable<OperationContext> Receivers(OpenApiDocument document)
    {
        if (document.Webhooks == null) yield break;
        foreach (var hook in document.Webhooks.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            if (hook.Value.Operations == null) continue;
            foreach (var operation in hook.Value.Operations.OrderBy(p => p.Key.Method, StringComparer.Ordinal))
            {
                var options = Options(operation.Value, "generate", "route", "name", "authorization", "kind");
                if (options["generate"]?.GetValue<bool>() == false) continue;
                if (options["route"]?.GetValue<string>() is { } route)
                    yield return new(document, route, hook.Value, operation.Key, operation.Value);
                else if (options["generate"]?.GetValue<bool>() == true)
                    throw new ContractError(104, $"Set a local receiver route for webhook '{hook.Key}'.");
            }
        }
    }

    internal static void Callbacks(OperationContext op, ModelPipeline models)
    {
        if (op.Operation.Callbacks == null) return;
        var run = models.Run;
        foreach (var callback in op.Operation.Callbacks.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            if (callback.Value.PathItems == null) continue;
            foreach (var path in callback.Value.PathItems)
            {
                if (path.Value.Operations == null) continue;
                foreach (var method in path.Value.Operations)
                {
                    var operation = method.Value;
                    var options = Options(operation, "generate", "name");
                    if (options["generate"]?.GetValue<bool>() != true) continue;
                    if (operation.RequestBody?.Content is not { Count: 1 } body ||
                        !body.TryGetValue("application/json", out var content) || content.Schema == null ||
                        operation.Parameters?.Count > 0 || path.Value.Parameters?.Count > 0)
                        throw new ContractError(105, $"Expected a JSON callback body for '{callback.Key}'.");
                    var id = operation.OperationId ?? throw new ContractError(100, "Supply a callback operationId.");
                    run.Claim(101, id);
                    var name = Pascal(options["name"]?.GetValue<string>() ?? id);
                    var type = models.TypeOf(content.Schema, name + "Payload", false);
                    if (!run.Wants("Endpoints")) continue;
                    run.Add("Callbacks", name, $$"""
                        public static class {{name}}
                        {
                            public const string Expression = {{Quote(path.Key.ToString())}};

                            public static async Task<HttpResponseMessage> SendAsync(HttpClient destination, {{type}} payload,
                                global::System.Threading.CancellationToken cancellationToken = default)
                            {
                                ArgumentNullException.ThrowIfNull(destination);
                                if (destination.BaseAddress == null)
                                    throw new InvalidOperationException("Configure a trusted callback destination.");
                                using var request = new HttpRequestMessage(new HttpMethod({{Quote(method.Key.Method)}}), destination.BaseAddress);
                                request.Content = global::System.Net.Http.Json.JsonContent.Create(payload,
                                    global::{{run.Namespace}}.{{run.Name}}JsonContext.Info<{{type}}>());
                                return await destination.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
                            }
                        }
                        """, "using global::System.Net.Http; using global::System.Threading.Tasks;");
                }
            }
        }
    }
}
