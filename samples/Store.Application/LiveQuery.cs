namespace Store.Queries;

public interface ILiveQuery
{
    Uri QueryUri { get; }
}

public sealed partial record GetOrderQuery : ILiveQuery
{
    public Uri QueryUri => new($"/api/v1/orders/{OrderId:D}", UriKind.Relative);
}
