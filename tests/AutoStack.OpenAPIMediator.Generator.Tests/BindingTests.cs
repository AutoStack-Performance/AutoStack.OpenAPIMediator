using Microsoft.CodeAnalysis;
using Xunit;

namespace AutoStack.OpenAPIMediator.Generator.Tests;

public sealed partial class ContractTests
{
    [Theory]
    [InlineData("name: page, in: query, schema: {type: integer, minimum: 1, default: 0}", "OAM110")]
    [InlineData("name: page, in: query, schema: {type: integer, default: 1.5}", "OAM110")]
    [InlineData("name: pref, in: query, style: matrix, schema: {type: string}", "OAM104")]
    [InlineData("name: item, in: query, style: deepObject, explode: false, schema: {type: object}", "OAM104")]
    public void Unsupported_bindings_are_flagged(string parameter, string id)
    {
        var run = Generate(Spec.Replace("operationId: ListItems",
            "operationId: ListItems\n      parameters: [{" + parameter + "}]"));
        Assert.Contains(run.Diagnostics, d => d.Id == id);
        Assert.Empty(run.GeneratedSources);
    }

    [Theory]
    [InlineData("type: array, items: { $ref: '#/components/schemas/Alias' }")]
    [InlineData("anyOf: [{ $ref: '#/components/schemas/Alias' }, { type: 'null' }]")]
    [InlineData("allOf: [{ $ref: '#/components/schemas/Alias' }]")]
    public void Cyclic_aliases_do_not_recurse_indefinitely(string alias)
    {
        var source = Spec.Replace("type: integer", "$ref: '#/components/schemas/Alias'") +
            "\ncomponents:\n  schemas:\n    Alias: {" + alias + "}";
        var result = Generate(source);
        Assert.Contains(result.Diagnostics, d => d.Severity == DiagnosticSeverity.Error);
        Assert.Empty(result.GeneratedSources);
    }

    [Fact]
    public void Projections_respect_read_only_and_write_only_properties()
    {
        var result = Generate("""
            openapi: 3.1.0
            info: {title: Profiles, version: '1'}
            security: []
            paths:
              /profile:
                post:
                  operationId: UpdateProfile
                  requestBody:
                    required: true
                    content:
                      application/json: {schema: {$ref: '#/components/schemas/Profile'}}
                  responses:
                    '200':
                      description: Updated
                      content:
                        application/json: {schema: {$ref: '#/components/schemas/Profile'}}
            components:
              schemas:
                Profile:
                  type: object
                  required: [id, token]
                  properties:
                    id: {type: integer, readOnly: true}
                    token: {type: string, writeOnly: true}
            """);
        Assert.Empty(result.Diagnostics);
        var input = Assert.Single(result.GeneratedSources, s => s.HintName.EndsWith("ProfileInput.g.cs")).SourceText.ToString();
        var output = Assert.Single(result.GeneratedSources, s => s.HintName.EndsWith("ProfileOutput.g.cs")).SourceText.ToString();
        Assert.Contains("required string Token", input);
        Assert.DoesNotContain(" Id ", input);
        Assert.Contains("required long Id", output);
        Assert.DoesNotContain(" Token ", output);
    }

    [Fact]
    public void Server_prefix_is_applied_once_and_security_can_be_cleared()
    {
        var result = Generate(Spec.Replace("paths:", "servers: [{ url: 'https://example.org/api' }]\npaths:")
            .Replace("/items:", "/api/items:").Replace("operationId:", "security: []\n      operationId:"));
        Assert.Empty(result.Diagnostics);
        var text = string.Join("\n", result.GeneratedSources.Select(s => s.SourceText.ToString()));
        Assert.Contains("MapGroup(\"/api\")", text);
        Assert.Contains("MapGet(\"/items\"", text);
        Assert.Contains(".AllowAnonymous()", text);
        Assert.DoesNotContain("Readers", text);
    }
}
