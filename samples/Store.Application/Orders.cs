using Mediator;
using Store.Commands;
using Store.Models;
using Store.Queries;
using Store.Results;

namespace Store.Application;

// Keep version checks and writes atomic in the in-memory sample.
public sealed class Orders
{
    private readonly Lock gate = new();
    private readonly Dictionary<Guid, (Order Value, string Version)> records = [];
    private int dispatches;
    public int Dispatches => Volatile.Read(ref dispatches);

    internal void Enter(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        Interlocked.Increment(ref dispatches);
    }

    internal Order[] Snapshot()
    {
        lock (gate) return records.Values.Select(r => r.Value).OrderBy(o => o.Reference, StringComparer.Ordinal).ToArray();
    }

    internal Order? Find(Guid id)
    {
        lock (gate) return records.TryGetValue(id, out var item) ? item.Value : null;
    }

    private static string Version() => $"\"{Guid.NewGuid():N}\"";

    internal (Order Value, string Version) Save(Guid? id, OrderInput input)
    {
        lock (gate)
        {
            var key = id ?? Guid.NewGuid();
            var order = new Order
            {
                Id = key, Reference = input.Reference, Quantity = input.Quantity,
                Status = id == null ? OrderStatus.Pending : records[key].Value.Status
            };
            if (input.Tags != null) order = order with { Tags = input.Tags };
            return records[key] = (order, Version());
        }
    }

    internal ChangeOrderStatusResult Change(ChangeOrderStatusCommand command)
    {
        lock (gate)
        {
            var (order, version) = records[command.OrderId];
            if (version != command.IfMatch) throw new StaleOrderException();
            var updated = order with { Status = command.Input.Status };
            if (command.Input.NoteSpecified) updated = updated with { Note = command.Input.Note };
            var next = Version();
            records[order.Id] = (updated, next);
            return new(updated, next, command.Input.NoteSpecified ? "changed" : null);
        }
    }

    internal void Delete(Guid id)
    {
        lock (gate)
        {
            if (!records.Remove(id)) throw new KeyNotFoundException();
        }
    }
}

public sealed class StaleOrderException : Exception;

public sealed class CreateOrderHandler(Orders orders) : ICommandHandler<CreateOrderCommand, CreateOrderResult>
{
    public ValueTask<CreateOrderResult> Handle(CreateOrderCommand command, CancellationToken ct)
    {
        orders.Enter(ct);
        var (order, version) = orders.Save(null, command.Input);
        return new(new CreateOrderResult(order, version, new Uri($"/api/v1/orders/{order.Id:D}", UriKind.Relative)));
    }
}

public sealed class UpdateOrderHandler(Orders orders) : ICommandHandler<UpdateOrderCommand, Order>
{
    public ValueTask<Order> Handle(UpdateOrderCommand command, CancellationToken ct)
    {
        orders.Enter(ct);
        return new(orders.Save(command.OrderId, command.Input).Value);
    }
}

public sealed class ChangeStatusHandler(Orders orders) : ICommandHandler<ChangeOrderStatusCommand, ChangeOrderStatusResult>
{
    public ValueTask<ChangeOrderStatusResult> Handle(ChangeOrderStatusCommand command, CancellationToken ct)
    {
        orders.Enter(ct);
        return new(orders.Change(command));
    }
}

public sealed class DeleteOrderHandler(Orders orders) : ICommandHandler<DeleteOrderCommand, Unit>
{
    public ValueTask<Unit> Handle(DeleteOrderCommand command, CancellationToken ct)
    {
        orders.Enter(ct);
        orders.Delete(command.OrderId);
        return new(Unit.Value);
    }
}
