using Mediator;
using Store.Commands;
using Store.Models;
using Store.Queries;
using Store.Results;

namespace Store.Application;

public sealed class InspectStockHandler(Orders orders) : IQueryHandler<InspectStockQuery, InspectStockResult>
{
    public ValueTask<InspectStockResult> Handle(InspectStockQuery query, CancellationToken ct)
    {
        orders.Enter(ct);
        var stock = new Stock { Limit = query.Limit, Level = query.Level };
        return new(new InspectStockResult(stock, query.XTags, query.Zone));
    }
}

public sealed class ValidateProductHandler(Orders orders) : ICommandHandler<ValidateProductCommand, ProductOutput>
{
    public ValueTask<ProductOutput> Handle(ValidateProductCommand command, CancellationToken ct)
    {
        orders.Enter(ct);
        var input = command.Input;
        var output = new ProductOutput { Id = Guid.NewGuid(), Sku = input.Sku };
        if (input.NoteSpecified) output = output with { Note = input.Note };
        if (input.Active is { } active) output = output with { Active = active };
        if (input.Revision is { } revision) output = output with { Revision = revision };
        if (input.Discount is { } discount) output = output with { Discount = discount };
        if (input.Price is { } price) output = output with { Price = price };
        if (input.Size is { } size) output = output with { Size = size };
        if (input.Stamp is { } stamp) output = output with { Stamp = stamp };
        if (input.Day is { } day) output = output with { Day = day };
        if (input.Time is { } time) output = output with { Time = time };
        if (input.Url is { } url) output = output with { Url = url };
        if (input.Relative is { } relative) output = output with { Relative = relative };
        if (input.Attachment is { } attachment) output = output with { Attachment = attachment };
        if (input.Categories is { } categories) output = output with { Categories = categories };
        if (input.Levels is { } levels) output = output with { Levels = levels };
        if (input.Metadata is { } metadata) output = output with { Metadata = metadata };
        if (input.Anything is { } anything) output = output with { Anything = anything };
        if (input.Child is { } child) output = output with { Child = child };
        return new(output);
    }
}

public sealed class ReplaceRemarkHandler(Orders orders) : ICommandHandler<ReplaceRemarkCommand, string?>
{
    public ValueTask<string?> Handle(ReplaceRemarkCommand command, CancellationToken ct)
    {
        orders.Enter(ct);
        return ValueTask.FromResult(command.Input);
    }
}

public sealed class CheckContactHandler(Orders orders) : IQueryHandler<CheckContactQuery, ContactChoice>
{
    public ValueTask<ContactChoice> Handle(CheckContactQuery query, CancellationToken ct)
    {
        orders.Enter(ct);
        return ValueTask.FromResult(query.Input);
    }
}
