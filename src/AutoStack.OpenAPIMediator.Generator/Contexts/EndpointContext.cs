using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace AutoStack.OpenAPIMediator.Generator.Contexts;

/// <summary>One endpoint under construction. Mapping starts at the MapGet/MapPost/etc. invocation.</summary>
internal sealed record EndpointContext(ExpressionSyntax Mapping, string NamePrefix = "");
