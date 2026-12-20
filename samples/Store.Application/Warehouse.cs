using System.Text.Json;
using Mediator;
using Store.Warehouse.Commands;
using Store.Warehouse.Models;
using Store.Warehouse.Queries;
using Store.Warehouse.Results;

namespace Store.Application;

public sealed class InspectBinHandler(Orders orders) : IQueryHandler<InspectBinQuery, InspectBinResult>
{
    public ValueTask<InspectBinResult> Handle(InspectBinQuery query, CancellationToken ct)
    {
        orders.Enter(ct);
        var bin = new Bin
        {
            Zone = query.Zone, Limit = query.Limit, States = query.StockState, Weights = query.XWeights
        };
        if (query.XState is { } state) bin = bin with { State = state };
        if (query.Labels != null) bin = bin with { Labels = query.Labels };
        return new(new InspectBinResult(bin, query.XWeights, query.XState.HasValue ? 1.5m : null, true, query.Zone));
    }
}

public sealed class RegisterBatchHandler(Orders orders) : ICommandHandler<RegisterBatchCommand, BatchOutput>
{
    public ValueTask<BatchOutput> Handle(RegisterBatchCommand message, CancellationToken ct)
    {
        orders.Enter(ct);
        var input = message.Input;
        var output = new BatchOutput
        {
            Id = Guid.NewGuid(), Issued = input.Issued, Day = input.Day, Time = input.Time,
            Link = input.Link, Data = input.Data, Ratio = input.Ratio, Total = input.Total,
            Price = input.Price, Sequence = input.Sequence, Memo = input.Memo
        };
        if (input.Raw is { } json) output = output with { Raw = json };
        if (input.Matrix is { } matrix) output = output with { Matrix = matrix };
        return new(output);
    }
}

public sealed class CheckTreeHandler(Orders orders) : ICommandHandler<CheckTreeCommand, BinNode>
{
    public ValueTask<BinNode> Handle(CheckTreeCommand command, CancellationToken ct)
    {
        orders.Enter(ct);
        return new(command.Input);
    }
}

public sealed class ReadRemarkHandler(Orders orders) : IQueryHandler<ReadRemarkQuery, string?>
{
    public ValueTask<string?> Handle(ReadRemarkQuery query, CancellationToken ct)
    {
        orders.Enter(ct);
        return new(query.Empty ? null : "in stock");
    }
}

public sealed class SaveMetricsHandler(Orders orders) : ICommandHandler<SaveMetricsCommand, SaveMetricsResult>
{
    public ValueTask<SaveMetricsResult> Handle(SaveMetricsCommand command, CancellationToken ct)
    {
        orders.Enter(ct);
        return new(new SaveMetricsResult(command.Input.Count));
    }
}

public sealed class EchoVariantHandler(Orders orders) : ICommandHandler<EchoVariantCommand, Variant>
{
    public ValueTask<Variant> Handle(EchoVariantCommand command, CancellationToken ct)
    {
        orders.Enter(ct);
        return new(command.Input);
    }
}

public sealed class WriteRemarkHandler(Orders orders) : ICommandHandler<WriteRemarkCommand, WriteRemarkResult>
{
    public ValueTask<WriteRemarkResult> Handle(WriteRemarkCommand command, CancellationToken ct)
    {
        orders.Enter(ct);
        return ValueTask.FromResult<WriteRemarkResult>(command.Input == "reserved"
            ? new WriteRemarkConflict("reserved_remark", "The remark is reserved.")
            : new WriteRemarkSuccess(command.Input));
    }
}

public sealed class ReplaceAttributesHandler(Orders orders)
    : ICommandHandler<ReplaceAttributesCommand, Dictionary<string, JsonElement>>
{
    public ValueTask<Dictionary<string, JsonElement>> Handle(ReplaceAttributesCommand command, CancellationToken ct)
    {
        orders.Enter(ct);
        return ValueTask.FromResult(command.Input);
    }
}
