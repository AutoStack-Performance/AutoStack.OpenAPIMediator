namespace Store.Endpoints;

internal static partial class GetOrderQueryEndpoint
{
    private static partial ValueTask<Queries.GetOrderQuery> CreateMessageAsync(
        BoundRequest request, HttpContext http, global::Mediator.ISender sender, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return ValueTask.FromResult(new Queries.GetOrderQuery(request.OrderId));
    }

    private static partial ValueTask<IResult> MapResponseAsync(
        Queries.GetOrderQuery message, Models.Order? result, HttpContext http, CancellationToken ct)
    {
        if (result is null) return ValueTask.FromResult(Microsoft.AspNetCore.Http.Results.NotFound());
        http.Response.Headers.ContentLocation = message.QueryUri.OriginalString;
        return ValueTask.FromResult(Microsoft.AspNetCore.Http.Results.Ok(result));
    }
}
