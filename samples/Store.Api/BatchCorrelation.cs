namespace Store.Warehouse.Endpoints;

internal static partial class RegisterBatchCommandEndpoint
{
    static partial void Configure(RouteHandlerBuilder endpoint) => endpoint.WithMetadata(new BatchCorrelation());
}

internal sealed class BatchCorrelation
{
    internal static Task Invoke(HttpContext context, RequestDelegate next)
    {
        const string header = "X-Correlation-Id";
        if (context.GetEndpoint()?.Metadata.GetMetadata<BatchCorrelation>() != null)
        {
            Guid id;
            if (!context.Request.Headers.TryGetValue(header, out var values)) id = Guid.NewGuid();
            else if (values.Count != 1 || !Guid.TryParseExact(values[0], "D", out id))
            {
                context.Response.StatusCode = StatusCodes.Status400BadRequest;
                return Task.CompletedTask;
            }
            context.Response.Headers[header] = id.ToString("D");
        }
        return next(context);
    }
}
