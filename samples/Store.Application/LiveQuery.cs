namespace Store.Sales;

public interface ILiveQuery
{
    Uri QueryUri { get; }
}

[AutoStack.OpenAPIMediator.OpenApiCacheForUser(Seconds = 30)]
public sealed partial record GetOrderQuery(Guid Id) : ILiveQuery
{
    public Uri QueryUri => new($"/api/v1/orders/{Id:D}", UriKind.Relative);
}
