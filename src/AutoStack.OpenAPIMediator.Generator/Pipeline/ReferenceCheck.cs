namespace AutoStack.OpenAPIMediator.Generator.Pipeline;

// Check the reference objects themselves before reading proxy properties on them.
internal sealed class ReferenceCheck(CancellationToken ct) : OpenApiVisitorBase
{
    public override void Visit(IOpenApiReferenceHolder holder)
    {
        ct.ThrowIfCancellationRequested();
        BaseOpenApiReference? reference = holder switch
        {
            OpenApiSchemaReference schema => schema.Reference,
            OpenApiParameterReference parameter => parameter.Reference,
            OpenApiMediaTypeReference media => media.Reference,
            OpenApiHeaderReference header => header.Reference,
            OpenApiResponseReference response => response.Reference,
            OpenApiRequestBodyReference body => body.Reference,
            OpenApiPathItemReference path => path.Reference,
            OpenApiLinkReference link => link.Reference,
            OpenApiCallbackReference callback => callback.Reference,
            OpenApiExampleReference example => example.Reference,
            OpenApiSecuritySchemeReference scheme => scheme.Reference,
            _ => null
        };
        if (reference == null) return;
        // Dynamic targets are resolved against the bundled resource IDs by JsonSchemaEmitter.
        if (holder is OpenApiSchemaReference { Reference.DynamicRef: not null }) return;
        if (!string.IsNullOrEmpty(reference.ExternalResource))
            throw new ContractError(4, $"Only local references are supported. Found '{reference.ExternalResource}' ({holder.GetType().Name}).", reference.ExternalResource);
        // Schema references below a schema resource's $id may point into its own $defs.
        // ModelPipeline checks the actual target of every reachable schema at its use site.
        if (holder.UnresolvedReference && holder is not OpenApiSchemaReference)
            throw new ContractError(3, $"Unresolved local reference '{reference.Id}'.", reference.Id);
    }
}
