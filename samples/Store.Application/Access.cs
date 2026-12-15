using Mediator;
using Store.Queries;
using Store.Exchange.Queries;
using Store.Warehouse.Queries;

namespace Store.Application;

public sealed class AccessHandler(Orders orders) :
    IQueryHandler<CheckPartnerQuery, Unit>,
    IQueryHandler<CheckPartnerCertificateQuery, Unit>,
    IQueryHandler<CheckWarehouseQuery, Unit>,
    IQueryHandler<CheckAnyUserQuery, Unit>,
    IQueryHandler<CheckReaderQuery, Unit>,
    IQueryHandler<CheckRoleAlternativesQuery, Unit>,
    IQueryHandler<CheckGuestQuery, Unit>
{
    public ValueTask<Unit> Handle(CheckPartnerQuery query, CancellationToken ct) => Granted(ct);
    public ValueTask<Unit> Handle(CheckPartnerCertificateQuery query, CancellationToken ct) => Granted(ct);
    public ValueTask<Unit> Handle(CheckWarehouseQuery query, CancellationToken ct) => Granted(ct);
    public ValueTask<Unit> Handle(CheckGuestQuery query, CancellationToken ct) => Granted(ct);

    public ValueTask<Unit> Handle(CheckAnyUserQuery query, CancellationToken ct) => Granted(ct);
    public ValueTask<Unit> Handle(CheckReaderQuery query, CancellationToken ct) => Granted(ct);
    public ValueTask<Unit> Handle(CheckRoleAlternativesQuery query, CancellationToken ct) => Granted(ct);

    private ValueTask<Unit> Granted(CancellationToken ct)
    {
        orders.Enter(ct);
        return ValueTask.FromResult(Unit.Value);
    }
}
