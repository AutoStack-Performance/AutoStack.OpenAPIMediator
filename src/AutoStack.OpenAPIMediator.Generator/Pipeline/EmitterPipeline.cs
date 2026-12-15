using System.Collections.Immutable;

namespace AutoStack.OpenAPIMediator.Generator.Pipeline;

/// <summary>Registration order is execution order. Each call owns its initial context.</summary>
internal sealed class EmitterPipeline<TSource, TContext>
{
    private readonly ImmutableArray<IEmitter<TSource, TContext>> emitters;

    public EmitterPipeline(params IEmitter<TSource, TContext>[] emitters)
    {
        this.emitters = ImmutableArray.CreateRange(emitters);
    }

    public TContext Execute(TSource source, TContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        foreach (var emitter in emitters)
        {
            context = emitter.Emit(source, context, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
        }
        return context;
    }
}
