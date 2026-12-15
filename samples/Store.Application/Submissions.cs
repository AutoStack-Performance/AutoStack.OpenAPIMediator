using Mediator;
using Store.Commands;
using Store.Models;
using Store.Results;

namespace Store.Application;

public sealed class PaymentHandler(Orders orders) : ICommandHandler<SubmitPaymentCommand, Payment>
{
    public ValueTask<Payment> Handle(SubmitPaymentCommand command, CancellationToken ct)
    {
        orders.Enter(ct);
        return new(command.Input);
    }
}

public sealed class SubmitHandler(Orders orders) : ICommandHandler<SubmitCommand, SubmitResult>
{
    public ValueTask<SubmitResult> Handle(SubmitCommand command, CancellationToken ct)
    {
        orders.Enter(ct);
        return new(command.Queued ? new SubmitAccepted(15) : new SubmitCreated(new Receipt { Id = Guid.NewGuid() }));
    }
}
