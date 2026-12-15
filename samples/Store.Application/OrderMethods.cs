using Mediator;
using Store.Queries;
using Store.Results;

namespace Store.Application;

public sealed class InspectOrdersHandler(Orders orders) : IQueryHandler<InspectOrdersQuery, InspectOrdersResult>
{
    public ValueTask<InspectOrdersResult> Handle(InspectOrdersQuery query, CancellationToken ct)
    {
        orders.Enter(ct);
        return new(new InspectOrdersResult(orders.Snapshot().Length));
    }
}

public sealed class OrderMethodsHandler(Orders orders) : IQueryHandler<OrderMethodsQuery, OrderMethodsResult>
{
    public ValueTask<OrderMethodsResult> Handle(OrderMethodsQuery query, CancellationToken ct)
    {
        orders.Enter(ct);
        return new(new OrderMethodsResult(["GET", "HEAD", "POST", "OPTIONS"]));
    }
}
