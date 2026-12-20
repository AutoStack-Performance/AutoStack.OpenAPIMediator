using Store.Sales;
using Mediator;
using Store.Models;
using Store.Queries;

namespace Store.Application;

public sealed class GetOrderHandler(Orders orders) : IQueryHandler<GetOrderQuery, Order?>
{
    public ValueTask<Order?> Handle(GetOrderQuery query, CancellationToken ct)
    {
        orders.Enter(ct);
        return new(orders.Find(query.Id));
    }
}

public sealed class ListOrdersHandler(Orders orders) : IQueryHandler<ListOrdersQuery, Order[]>
{
    public ValueTask<Order[]> Handle(ListOrdersQuery query, CancellationToken ct)
    {
        orders.Enter(ct);
        return new(orders.Snapshot()
            .Where(order => query.Status == null || order.Status == query.Status)
            .Where(order => query.Tags == null || query.Tags.All(tag => order.Tags?.Contains(tag) == true))
            .Skip(query.Cursor ?? 0).Take(query.Limit).ToArray());
    }
}

public sealed class SearchOrdersHandler(Orders orders) : IQueryHandler<SearchOrdersQuery, Order[]>
{
    public ValueTask<Order[]> Handle(SearchOrdersQuery query, CancellationToken ct)
    {
        orders.Enter(ct);
        var items = orders.Snapshot();
        if (query.Input?.Term is not { } term) return new(items);
        return new(items.Where(o => term switch
        {
            string value => o.Reference.Contains(value, StringComparison.OrdinalIgnoreCase),
            long count => o.Quantity == count,
            _ => false
        }).ToArray());
    }
}

public sealed class SummaryHandler(Orders orders) : IQueryHandler<GetSummaryQuery, int>
{
    public ValueTask<int> Handle(GetSummaryQuery query, CancellationToken ct)
    {
        orders.Enter(ct);
        return new(orders.Snapshot().Length);
    }
}

public sealed class HealthHandler(Orders orders) : IQueryHandler<GetHealthQuery, string>
{
    public ValueTask<string> Handle(GetHealthQuery query, CancellationToken ct)
    {
        orders.Enter(ct);
        return new("ok");
    }
}
