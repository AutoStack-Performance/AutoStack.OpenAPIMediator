using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace AutoStack.OpenAPIMediator.Generator.Tests;

public sealed partial class ContractTests
{
    private static GeneratorRunResult WithJwt(string spec, string flags = "Endpoints")
    {
        var reference = CSharpSyntaxTree.ParseText("""
            namespace Microsoft.AspNetCore.Authentication.JwtBearer;
            public class JwtBearerOptions {}
            """);
        return CSharpGeneratorDriver.Create([new OpenApiMediatorGenerator().AsSourceGenerator()],
            [new File(spec)], optionsProvider: new Config(flags))
            .RunGenerators(Compilation.AddSyntaxTrees(reference)).GetRunResult().Results.Single();
    }

    [Fact]
    public void Jwt_registration_is_host_only_and_uses_enabled_schemes()
    {
        static bool Registration(GeneratedSourceResult file) => file.HintName.EndsWith("Authentication.g.cs");
        Assert.DoesNotContain(Generate(Secured).GeneratedSources, Registration);
        Assert.DoesNotContain(WithJwt(Secured, "Queries").GeneratedSources, Registration);
        var spec = Secured.Replace("Key: { type: apiKey, in: header, name: X-Key }", """
            Key: { type: apiKey, in: header, name: X-Key }
                Unused: { type: http, scheme: bearer }
                Opaque: { type: http, scheme: bearer, bearerFormat: opaque }
                Shared: { type: http, scheme: bearer, x-openapi-mediator: { generate: false } }
                class: { type: http, scheme: bearer }
                options: { type: http, scheme: bearer }
                my-id: { type: http, scheme: bearer }
                my_id: { type: http, scheme: bearer }
            """).Replace("Identity: [catalog.read]", "Identity: [catalog.read], Key: [], Opaque: [], Shared: [], class: [], options: [], my-id: [], my_id: []");
        var result = WithJwt(spec);
        Assert.Empty(result.Diagnostics);
        var source = Assert.Single(result.GeneratedSources, Registration).SourceText.ToString();
        Assert.Contains("AddShopAuthentication(", source);
        Assert.Contains("> @class", source);
        Assert.Contains("> options2", source);
        Assert.Contains("> myId,", source);
        Assert.Contains("> myId2,", source);
        Assert.Contains("> identity,", source);
        Assert.Equal(5, source.Split("builder.AddJwtBearer(").Length - 1);
        Assert.DoesNotContain("IConfiguration", source);
    }
}
