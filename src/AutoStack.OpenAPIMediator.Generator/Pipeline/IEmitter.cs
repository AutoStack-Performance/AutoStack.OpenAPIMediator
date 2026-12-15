namespace AutoStack.OpenAPIMediator.Generator.Pipeline;

/// <summary>Contributes syntax to one artifact. Emitters may be shared across concurrent runs.</summary>
internal interface IEmitter<in TSource, TContext>
{
    TContext Emit(TSource source, TContext context, CancellationToken cancellationToken);
}
