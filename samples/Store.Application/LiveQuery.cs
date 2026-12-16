namespace Store.Queries;

public interface ILiveQuery
{
    Uri QueryUri { get; }
}

public sealed partial record GetOrderQuery(Guid Id) : ILiveQuery
{
    public Uri QueryUri => new($"/api/v1/orders/{Id:D}", UriKind.Relative);
}
