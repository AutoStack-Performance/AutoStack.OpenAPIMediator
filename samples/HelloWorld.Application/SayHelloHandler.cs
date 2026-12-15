using Greetings.Queries;
using Mediator;

namespace Greetings;

public sealed class SayHelloHandler : IQueryHandler<SayHelloQuery, string>
{
    public ValueTask<string> Handle(SayHelloQuery query, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult($"Hello, {query.Name}!");
    }
}
