using Mediator;
using Store.Catalog.Commands;
using Store.Catalog.Queries;
using Store.Catalog.Models;
using Store.Catalog.Results;

namespace Store.Application;

public sealed class CatalogHandler(Orders orders) : ICommandHandler<EchoEntryCommand, Entry>, IQueryHandler<MixedValuesQuery, string>,
    ICommandHandler<EntryChangedCommand, Unit>, ICommandHandler<ValidateManifestCommand, Unit>, ICommandHandler<MatchAlternativesCommand, Unit>,
    ICommandHandler<ClassifyValueCommand, string>,
    ICommandHandler<CheckPacksCommand, Unit>,
    ICommandHandler<ValidateTreeCommand, Unit>,
    IQueryHandler<ReadHeadersQuery, ReadHeadersResult>
{
    public ValueTask<ReadHeadersResult> Handle(ReadHeadersQuery query, CancellationToken ct)
    {
        orders.Enter(ct);
        var cursor = new Cursor { Offset = 2, Total = 8 };
        return ValueTask.FromResult(new ReadHeadersResult(cursor, cursor, cursor));
    }

    public ValueTask<string> Handle(ClassifyValueCommand request, CancellationToken ct)
    {
        orders.Enter(ct);
        var amount = request.Input.Amount!;
        var destination = request.Input.Destination!;
        return ValueTask.FromResult($"{amount.Case1}|{amount.Case2}|{destination.Case1?.Station ?? destination.Case2!.Address}");
    }

    public ValueTask<Unit> Handle(EntryChangedCommand request, CancellationToken ct) => Accept(ct);
    public ValueTask<Unit> Handle(CheckPacksCommand request, CancellationToken ct) => Accept(ct);
    public ValueTask<Unit> Handle(ValidateTreeCommand request, CancellationToken ct) => Accept(ct);
    public ValueTask<Unit> Handle(ValidateManifestCommand request, CancellationToken ct) => Accept(ct);
    public ValueTask<Unit> Handle(MatchAlternativesCommand request, CancellationToken ct) => Accept(ct);

    private ValueTask<Unit> Accept(CancellationToken ct)
    {
        orders.Enter(ct);
        return ValueTask.FromResult(Unit.Value);
    }

    public ValueTask<string> Handle(MixedValuesQuery q, CancellationToken ct)
    {
        orders.Enter(ct);
        return ValueTask.FromResult($"{q.Region}|{q.Terms}|{q.Point.X}|{q.Label}");
    }

    public ValueTask<Entry> Handle(EchoEntryCommand command, CancellationToken ct)
    {
        orders.Enter(ct);
        return ValueTask.FromResult(command.Input);
    }
}
