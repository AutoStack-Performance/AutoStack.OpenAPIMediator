using System.Runtime.CompilerServices;
using Mediator;
using Store.Exchange.Commands;
using Store.Exchange.Results;
using Store.Exchange.Models;
using Store.Exchange.Queries;

namespace Store.Application;

public sealed class ExchangeHandler(Orders orders) :
    ICommandHandler<EchoTicketCommand, Ticket>,
    ICommandHandler<SubmitFiltersCommand, Filter>,
    ICommandHandler<ReadPartsCommand, string[]>,
    ICommandHandler<ReadParcelCommand, Parcel>,
    IQueryHandler<ReadJsonSelectionQuery, Filter>,
    IQueryHandler<ReadCookiesQuery, string[]>,
    IQueryHandler<ReadCompactQuery, string[]>,
    IQueryHandler<TraceCatalogQuery, Unit>,
    IStreamCommandHandler<RelayEntriesCommand, Entry>,
    IStreamCommandHandler<StreamEntriesCommand, Entry>,
    ICommandHandler<ReceiveEventsCommand, CatalogEvent[]>,
    ICommandHandler<ReceiveNumbersCommand, int[]>,
    IQueryHandler<ReadSearchPathQuery, string>,
    IQueryHandler<ReadEncodedQuery, EncodedFilter>,
    ICommandHandler<UploadManifestCommand, string[]>,
    IQueryHandler<ReadInventoryQuery, Unit>,
    IQueryHandler<ExportInventoryQuery, Unit>,
    IQueryHandler<CheckCombinedQuery, Unit>,
    IQueryHandler<CheckEitherQuery, Unit>,
    IQueryHandler<ReadOptionalQuery, Unit>,
    IQueryHandler<ReadPublicQuery, Unit>,
    IQueryHandler<ManageInventoryQuery, Unit>,
    IQueryHandler<ReadDirectoryQuery, Unit>,
    IQueryHandler<SelectAccountQuery, Unit>,
    IQueryHandler<CheckKeysQuery, Unit>,
    IQueryHandler<CheckBasicQuery, Unit>,
    IQueryHandler<CheckBearerQuery, Unit>,
    IQueryHandler<CheckCertificateQuery, Unit>,
    IQueryHandler<CheckSignedExportQuery, Unit>,
    IQueryHandler<CheckNestedQuery, Unit>,
    IQueryHandler<CheckNoScopeQuery, Unit>,
    IQueryHandler<CheckAnonymousQuery, Unit>,
    IQueryHandler<CheckScopedPolicyQuery, Unit>,
    IQueryHandler<CheckAliasQuery, Unit>,
    IQueryHandler<CheckInheritedQuery, Unit>,
    IQueryHandler<CheckHeaderQuery, Unit>,
    IQueryHandler<CheckQueryKeyQuery, Unit>,
    IQueryHandler<CheckSessionKeyQuery, Unit>,
    IQueryHandler<SearchCatalogQuery, Filter>,
    IQueryHandler<ReportCatalogQuery, int>,
    ICommandHandler<PurgeCatalogCommand, Unit>,
    IQueryHandler<ReadSelectionQuery, Filter>,
    IQueryHandler<ReadPreferenceQuery, string>,
    ICommandHandler<EchoNoticeCommand, Notice>,
    IQueryHandler<GetDeliveryQuery, GetDeliveryResult>,
    IStreamQueryHandler<WatchCatalogQuery, CatalogEvent>,
    IStreamQueryHandler<ReadCatalogLinesQuery, Entry>
{
    public async IAsyncEnumerable<Entry> Handle(RelayEntriesCommand command, [EnumeratorCancellation] CancellationToken ct)
    {
        orders.Enter(ct);
        await foreach (var entry in command.Input.WithCancellation(ct)) yield return entry;
    }

    public ValueTask<Ticket> Handle(EchoTicketCommand command, CancellationToken ct) => Echo(command.Input, ct);
    public ValueTask<Filter> Handle(SubmitFiltersCommand command, CancellationToken ct) => Echo(command.Input, ct);

    public ValueTask<string[]> Handle(ReadPartsCommand command, CancellationToken ct) => Echo(command.Input, ct);
    public ValueTask<Parcel> Handle(ReadParcelCommand command, CancellationToken ct) => Echo(command.Input, ct);

    public ValueTask<Filter> Handle(ReadJsonSelectionQuery query, CancellationToken ct) => Echo(query.Filter, ct);
    public ValueTask<string[]> Handle(ReadCookiesQuery query, CancellationToken ct) =>
        Echo<string[]>([query.Key, query.Settings.Greeting, query.Settings.Code.ToString(), query.Decoded ?? "", ..query.Labels ?? []], ct);
    public ValueTask<string[]> Handle(ReadCompactQuery query, CancellationToken ct) =>
        Echo<string[]>([query.Settings.Greeting, query.Settings.Code.ToString(), ..query.Labels ?? []], ct);
    public ValueTask<Unit> Handle(TraceCatalogQuery query, CancellationToken ct) => Echo(Unit.Value, ct);

    public ValueTask<CatalogEvent[]> Handle(ReceiveEventsCommand command, CancellationToken ct) => Echo(command.Input, ct);
    public ValueTask<int[]> Handle(ReceiveNumbersCommand command, CancellationToken ct) => Echo(command.Input, ct);

    public async IAsyncEnumerable<Entry> Handle(StreamEntriesCommand command, [EnumeratorCancellation] CancellationToken ct)
    {
        orders.Enter(ct);
        foreach (var entry in command.Input)
        {
            await Task.Yield();
            ct.ThrowIfCancellationRequested();
            yield return entry;
        }
    }

    public ValueTask<string> Handle(ReadSearchPathQuery query, CancellationToken ct) => Echo(query.Expression, ct);
    public ValueTask<EncodedFilter> Handle(ReadEncodedQuery query, CancellationToken ct) => Echo(query.Filter, ct);

    public ValueTask<string[]> Handle(UploadManifestCommand command, CancellationToken ct) =>
        Echo<string[]>([command.Input.Part1.Term, command.Input.Part2.ToString(), ..command.Input.Remaining], ct);

    public ValueTask<Unit> Handle(ReadInventoryQuery query, CancellationToken ct) => Echo(Unit.Value, ct);
    public ValueTask<Unit> Handle(ExportInventoryQuery query, CancellationToken ct) => Echo(Unit.Value, ct);
    public ValueTask<Unit> Handle(CheckCombinedQuery query, CancellationToken ct) => Echo(Unit.Value, ct);
    public ValueTask<Unit> Handle(CheckEitherQuery query, CancellationToken ct) => Echo(Unit.Value, ct);
    public ValueTask<Unit> Handle(ReadOptionalQuery query, CancellationToken ct) => Echo(Unit.Value, ct);
    public ValueTask<Unit> Handle(ReadPublicQuery query, CancellationToken ct) => Echo(Unit.Value, ct);
    public ValueTask<Unit> Handle(ManageInventoryQuery query, CancellationToken ct) => Echo(Unit.Value, ct);
    public ValueTask<Unit> Handle(ReadDirectoryQuery query, CancellationToken ct) => Echo(Unit.Value, ct);
    public ValueTask<Unit> Handle(SelectAccountQuery query, CancellationToken ct) => Echo(Unit.Value, ct);
    public ValueTask<Unit> Handle(CheckKeysQuery query, CancellationToken ct) => Echo(Unit.Value, ct);

    public ValueTask<Unit> Handle(CheckBasicQuery query, CancellationToken ct) => Echo(Unit.Value, ct);
    public ValueTask<Unit> Handle(CheckBearerQuery query, CancellationToken ct) => Echo(Unit.Value, ct);
    public ValueTask<Unit> Handle(CheckCertificateQuery query, CancellationToken ct) => Echo(Unit.Value, ct);
    public ValueTask<Unit> Handle(CheckSignedExportQuery query, CancellationToken ct) => Echo(Unit.Value, ct);
    public ValueTask<Unit> Handle(CheckNestedQuery query, CancellationToken ct) => Echo(Unit.Value, ct);
    public ValueTask<Unit> Handle(CheckNoScopeQuery query, CancellationToken ct) => Echo(Unit.Value, ct);
    public ValueTask<Unit> Handle(CheckAnonymousQuery query, CancellationToken ct) => Echo(Unit.Value, ct);
    public ValueTask<Unit> Handle(CheckScopedPolicyQuery query, CancellationToken ct) => Echo(Unit.Value, ct);
    public ValueTask<Unit> Handle(CheckAliasQuery query, CancellationToken ct) => Echo(Unit.Value, ct);
    public ValueTask<Unit> Handle(CheckInheritedQuery query, CancellationToken ct) => Echo(Unit.Value, ct);
    public ValueTask<Unit> Handle(CheckHeaderQuery query, CancellationToken ct) => Echo(Unit.Value, ct);
    public ValueTask<Unit> Handle(CheckQueryKeyQuery query, CancellationToken ct) => Echo(Unit.Value, ct);
    public ValueTask<Unit> Handle(CheckSessionKeyQuery query, CancellationToken ct) => Echo(Unit.Value, ct);

    private ValueTask<T> Echo<T>(T value, CancellationToken ct)
    {
        orders.Enter(ct);
        return ValueTask.FromResult(value);
    }

    public ValueTask<Filter> Handle(SearchCatalogQuery query, CancellationToken ct) => Echo(query.Input, ct);
    public ValueTask<int> Handle(ReportCatalogQuery query, CancellationToken ct) => Echo(orders.Dispatches, ct);
    public ValueTask<Unit> Handle(PurgeCatalogCommand command, CancellationToken ct) => Echo(Unit.Value, ct);
    public ValueTask<Filter> Handle(ReadSelectionQuery query, CancellationToken ct) => Echo(query.Filter, ct);
    public ValueTask<string> Handle(ReadPreferenceQuery query, CancellationToken ct) =>
        Echo($"{query.StoreTheme}:{query.Page}", ct);
    public ValueTask<Notice> Handle(EchoNoticeCommand command, CancellationToken ct) => Echo(command.Input, ct);

    public async IAsyncEnumerable<CatalogEvent> Handle(WatchCatalogQuery query, [EnumeratorCancellation] CancellationToken ct)
    {
        orders.Enter(ct);
        await foreach (var item in Events(query.Count, ct)) yield return item;
    }

    private static async IAsyncEnumerable<CatalogEvent> Events(int count, [EnumeratorCancellation] CancellationToken ct)
    {
        for (int i = 1; i <= count; i++)
        {
            await Task.Yield();
            ct.ThrowIfCancellationRequested();
            yield return new CatalogEvent { Id = i.ToString(), Event = "catalog", Retry = 500, Data = $"item {i}\r\nin stock" };
        }
    }

    public ValueTask<GetDeliveryResult> Handle(GetDeliveryQuery query, CancellationToken ct)
    {
        orders.Enter(ct);
        return ValueTask.FromResult<GetDeliveryResult>(query.Mode switch
        {
            0 => new GetDeliveryNoContent(),
            1 => new GetDeliveryOK(new Entry { Id = 1, Title = "One" }, 7),
            2 => new GetDeliveryOKApplicationXNdjson(Lines(ct), 8),
            _ => new GetDeliveryOKTextEventStream(Events(1, ct), 9)
        });
    }

    private static async IAsyncEnumerable<Entry> Lines([EnumeratorCancellation] CancellationToken ct)
    {
        for (int i = 1; i <= 2; i++)
        {
            await Task.Yield();
            ct.ThrowIfCancellationRequested();
            yield return new Entry { Id = i, Title = $"Line\n{i}" };
        }
    }

    public async IAsyncEnumerable<Entry> Handle(ReadCatalogLinesQuery query, [EnumeratorCancellation] CancellationToken ct)
    {
        orders.Enter(ct);
        await foreach (var entry in Lines(ct)) yield return entry;
    }
}
