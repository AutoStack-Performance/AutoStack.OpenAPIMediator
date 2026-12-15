using Mediator;
using Store.Exchange.Commands;
using Store.Exchange.Models;

namespace Store.Application;

public sealed class UploadHandler(Orders orders) : ICommandHandler<CountEntriesCommand, long>, ICommandHandler<CountEventsCommand, long>
{
    public ValueTask<long> Handle(CountEntriesCommand request, CancellationToken ct) => request.Input switch
    {
        CountEntriesEntryInput entries => Count(entries.Body, ct),
        CountEntriesCatalogEventInput events => Count(events.Body, ct),
        _ => throw new InvalidOperationException()
    };
    public ValueTask<long> Handle(CountEventsCommand request, CancellationToken ct) => Count(request.Input, ct);

    private async ValueTask<long> Count<T>(IAsyncEnumerable<T> stream, CancellationToken ct)
    {
        orders.Enter(ct);
        long count = 0;
        await foreach (var item in stream.WithCancellation(ct)) count++;
        return count;
    }
}
