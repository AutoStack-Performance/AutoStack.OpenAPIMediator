using Microsoft.CodeAnalysis;
using Xunit;

namespace AutoStack.OpenAPIMediator.Generator.Tests;

public sealed partial class ContractTests
{
    [Theory]
    [InlineData("operationId: ListItems", "operationId: ListItems\n      x-openapi-mediator: {kind: task}", "OAM005")]
    [InlineData("type: integer", "type: integer, minimum: 2, maximum: 1", "OAM206")]
    [InlineData("type: integer", "allOf: [{properties: {x: {type: string, minLength: 5}}}, {properties: {x: {type: string, maxLength: 3}}}]", "OAM202")]
    [InlineData("policy: Readers", "policy: 42", "OAM108")]
    [InlineData("operationId: ListItems", "operationId: ListItems\n      x-openapi-mediator: {generate: 'true'}", "OAM005")]
    [InlineData("policy: Readers", "authenticated: false", "OAM108")]
    [InlineData("policy: Readers", "anonymous: true, authenticated: true", "OAM108")]
    [InlineData("paths:", "servers: [{url: '/a'}, {url: '/b'}]\npaths:", "OAM009")]
    [InlineData("paths:", "servers: [{url: '/{region}'}]\npaths:", "OAM009")]
    [InlineData("/items:", "/items/{id}:", "OAM104")]
    [InlineData("operationId: ListItems", "operationId: ListItems\n      parameters: [{name: item-id, in: query, schema: {type: string}}, {name: itemId, in: header, schema: {type: string}}]", "OAM111")]
    [InlineData("'200'", "'404'", "OAM109")]
    [InlineData("'200'", "'204'", "OAM106")]
    [InlineData("application/json:", "text/xml:", "OAM106")]
    [InlineData("description: Items", "description: Items\n          headers: { Content-Length: { schema: {type: integer} } }", "OAM106")]
    [InlineData("type: integer", "type: string, enum: [foo-bar, fooBar]", "OAM205")]
    [InlineData("type: integer", "type: string, readOnly: true, writeOnly: true", "OAM208")]
    [InlineData("type: integer", "type: object, properties: {a: {type: string}, A: {type: string}}", "OAM201")]
    [InlineData("type: integer", "allOf: [{type: object, properties: {x: {type: string}}}, {type: object, properties: {x: {type: integer}}}]", "OAM202")]
    [InlineData("type: integer", "oneOf: [{type: number}, {type: integer}]", "OAM203")]
    [InlineData("type: integer", "oneOf: [{type: object}, {type: object}], discriminator: {propertyName: kind}", "OAM204")]
    [InlineData("type: integer", "type: object, patternProperties: {x: {type: string}}", "OAM210")]
    [InlineData("type: integer", "type: object, required: [absent], properties: {key: {type: string}}", "OAM206")]
    public void Unsupported_features_report_a_specific_contract_diagnostic(string from, string to, string id)
    {
        var result = Generate(Spec.Replace(from, to));
        Assert.Contains(result.Diagnostics, d => d.Id == id);
        Assert.Empty(result.GeneratedSources);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Records")]
    [InlineData("Models,Endpoints,Invalid")]
    public void Invalid_flags_report_a_configuration_error(string flags)
    {
        var result = Generate(Spec, flags);
        Assert.Equal("OAM008", Assert.Single(result.Diagnostics).Id);
        Assert.Empty(result.GeneratedSources);
    }

    [Fact]
    public void Unrecognized_string_format_remains_typed_and_informational()
    {
        var result = Generate(Spec.Replace("type: integer", "type: string, format: slug"));
        var info = Assert.Single(result.Diagnostics);
        Assert.Equal("OAM209", info.Id);
        Assert.Equal(DiagnosticSeverity.Info, info.Severity);
        Assert.Contains(result.GeneratedSources, s => s.SourceText.ToString().Contains("IQuery<string[]>"));
    }

    [Fact]
    public void Request_diagnostics_include_bad_patterns_and_unsupported_media()
    {
        const string operation = """
            openapi: 3.1.0
            info: {title: Shop, version: '1'}
            security: []
            paths:
              /create:
                post:
                  operationId: Create
                  requestBody:
                    content:
                      application/json:
                        schema: {type: string, pattern: '['}
                  responses:
                    '204': {description: Created}
            """;
        Assert.Contains(Generate(operation).Diagnostics, d => d.Id == "OAM206");
        Assert.Contains(Generate(operation.Replace("application/json", "multipart/form-data")).Diagnostics,
            d => d.Id == "OAM105");
    }

    [Fact]
    public void Equivalent_paths_with_different_parameter_names_collide()
    {
        var source = Spec.Replace("/items:", "/items/{id}:\n    parameters: [{name: id, in: path, required: true, schema: {type: integer}}]");
        var other = source.Substring(source.IndexOf("  /items/", StringComparison.Ordinal))
            .Replace("ListItems", "ListProducts").Replace("{id}", "{key}").Replace("name: id", "name: key");
        var result = Generate(source + "\n" + other);
        Assert.Contains(result.Diagnostics, d => d.Id == "OAM103");
    }
}
