using Microsoft.OpenApi.YamlReader;
using SharpYaml.Serialization;
using System.Text.Json.Nodes;
using Xunit;

namespace AutoStack.OpenAPIMediator.Generator.Tests;

public sealed partial class ContractTests
{
    public static IEnumerable<object[]> InvalidSecurityCases()
    {
        var yaml = new YamlStream();
        using var reader = new StringReader(Sample("store32.openapi.yaml"));
        yaml.Load(reader);
        var source = YamlConverter.ToJsonNode(yaml.Documents.Single())!;
        foreach (var (name, item) in source["x-invalid-security-cases"]!.AsObject())
        {
            var probe = JsonNode.Parse(SampleSecurityProbe)!.AsObject();
            probe["components"] = new JsonObject { ["securitySchemes"] = source["components"]!["securitySchemes"]!.DeepClone() };
            void Apply(JsonObject target, JsonNode? data)
            {
                if (data?["x-roles"] is { } roles) target["x-roles"] = roles.DeepClone();
                if (data?["security"] is { } security) target["security"] = security.DeepClone();
                if (data?["authorization"] is { } selector)
                    target["x-openapi-mediator"] = new JsonObject { ["authorization"] = selector.DeepClone() };
            }
            Apply(probe, item!["root"]);
            Apply(probe["paths"]!["/probe"]!["get"]!.AsObject(), item);
            yield return [name, probe.ToJsonString(), item["expected"]!.GetValue<string>()];
        }
    }

    private const string SampleSecurityProbe = """
        {"openapi":"3.2.0","info":{"title":"Invalid access","version":"1"},
         "paths":{"/probe":{"get":{"operationId":"Probe","responses":{"204":{"description":"Access"}}}}}}
        """;

    [Theory]
    [MemberData(nameof(InvalidSecurityCases))]
    public void Invalid_sample_security_never_generates_a_route(string name, string json, string diagnostic)
    {
        var result = Driver("Endpoints", new File(json, name + ".json")).GetRunResult().Results.Single();
        Assert.Null(result.Exception);
        Reject(result, diagnostic);
    }

    [Theory]
    [InlineData("3.0.3")]
    [InlineData("3.1.2")]
    [InlineData("3.2.0")]
    public void Roles_generate_without_named_policies(string version)
    {
        var spec = Spec.Replace("3.1.0", version).Replace("x-openapi-mediator: {authorization: {policy: Readers}}",
            "x-roles: [writer, manager, writer]");
        var run = Generate(spec);
        Assert.Empty(run.Diagnostics);
        var endpoint = Assert.Single(run.GeneratedSources, s => s.HintName.EndsWith("QueryEndpoint.g.cs")).SourceText.ToString();
        Assert.Contains("SchemePolicy.RequireRoles(", endpoint);
        Assert.Contains("[\"manager\", \"writer\"]", endpoint);
        Assert.DoesNotContain("Readers", endpoint);
        Assert.DoesNotContain("AllowAnonymous()", endpoint);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("true")]
    [InlineData("[null]")]
    [InlineData("[[writer]]")]
    [InlineData("[\"one\\ntwo\"]")]
    public void Invalid_roles_cannot_silently_remove_protection(string value)
    {
        Reject(Generate(Secured.Replace("operationId:", $"x-roles: {value}\n      operationId:")), "OAM108");
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("[writer, manager]")]
    public void Roles_replace_inherited_key_roles_but_keep_discovery_scopes(string roles)
    {
        var spec = Secured.Replace("Identity: [catalog.read]", "Identity: [catalog.read], Key: [legacy]")
            .Replace("operationId:", $"x-roles: {roles}\n      operationId:");
        var result = Generate(spec);
        Assert.Empty(result.Diagnostics);
        var endpoint = Assert.Single(result.GeneratedSources, s => s.HintName.EndsWith("QueryEndpoint.g.cs")).SourceText.ToString();
        // WithMetadata retains the original document for inspection.
        var policy = endpoint.Split(".RequireAuthorization(").Last().Split(".WithMetadata(")[0];
        Assert.Contains("new(\"Identity\", true, [\"catalog.read\"])", policy);
        var expected = roles == "[]" ? "[]" : "[\"manager\", \"writer\"]";
        Assert.Contains($"new(\"Key\", false, {expected})", policy);
        Assert.DoesNotContain("\"legacy\"", policy);
    }

    [Theory]
    [InlineData("apiKey, in: query, name: key", "Request.Query")]
    [InlineData("apiKey, in: header, name: test", "Request.Headers")]
    [InlineData("apiKey, in: cookie, name: session", "Request.Cookies")]
    [InlineData("http, scheme: basic", "FromBase64String")]
    [InlineData("mutualTLS", "GetClientCertificateAsync")]
    public void Generates_credential_readers_only_for_enabled_host_schemes(string scheme, string reader)
    {
        var spec = Secured.Replace("Identity: [catalog.read]", "Key: []")
            .Replace("apiKey, in: header, name: X-Key", scheme);
        var result = Generate(spec);
        Assert.Empty(result.Diagnostics);
        var file = Assert.Single(result.GeneratedSources, s => s.HintName.EndsWith("Credentials.g.cs"));
        Assert.Contains(reader, file.SourceText.ToString());
        Assert.DoesNotContain(Generate(spec, "Queries").GeneratedSources, s => s.HintName.EndsWith("Credentials.g.cs"));
        Assert.DoesNotContain(Generate(spec.Replace("Key: { type:", "Key: { x-openapi-mediator: {generate: false}, type:"))
            .GeneratedSources, s => s.HintName.EndsWith("Credentials.g.cs"));
    }

    private const string Secured = """
        openapi: 3.2.0
        info: { title: Security, version: '1' }
        security: [{ Identity: [catalog.read] }]
        components:
          securitySchemes:
            Identity: { type: openIdConnect, openIdConnectUrl: 'https://example.org/discovery' }
            Key: { type: apiKey, in: header, name: X-Key }
        paths:
          /catalog:
            get:
              operationId: Catalog
              responses: { '204': { description: Authorized } }
        """;

    [Theory]
    [InlineData("3.0.3")]
    [InlineData("3.1.2")]
    [InlineData("3.2.0")]
    public void Native_security_needs_no_extension(string version)
    {
        var result = Generate(Secured.Replace("3.2.0", version));
        Assert.Empty(result.Diagnostics);
        var endpoint = Assert.Single(result.GeneratedSources, s => s.HintName.EndsWith("QueryEndpoint.g.cs")).SourceText.ToString();
        Assert.Contains("AddAuthenticationSchemes(\"Identity\")", endpoint);
        Assert.Contains("RequireAuthenticatedUser()", endpoint);
        Assert.Contains("RequireScope(", endpoint);
        Assert.Contains("\"catalog.read\"", endpoint);
        Assert.DoesNotContain("AllowAnonymous", endpoint);
        Assert.Single(result.GeneratedSources, f => f.HintName.EndsWith("SchemePolicy.g.cs"));
        Assert.DoesNotContain(Generate(Secured, "Queries").GeneratedSources, f => f.HintName.EndsWith("SchemePolicy.g.cs"));
    }

    [Theory]
    [InlineData("[{ Key: [] }]", "AddAuthenticationSchemes(\"Key\")")]
    [InlineData("[{}]", "AllowAnonymous()")]
    [InlineData("[]", "AllowAnonymous()")]
    [InlineData("[{}, { Key: [] }]", "RequireOpenApiSecurity(")]
    public void Operation_replaces_root_security(string local, string expected)
    {
        var result = Generate(Secured.Replace("operationId:", $"security: {local}\n      operationId:"));
        Assert.Empty(result.Diagnostics);
        var endpoint = Assert.Single(result.GeneratedSources, s => s.HintName.EndsWith("QueryEndpoint.g.cs")).SourceText.ToString();
        Assert.Contains(expected, endpoint);
        Assert.DoesNotContain("catalog.read", endpoint);
    }

    [Theory]
    [InlineData("security: [{ Identity: [catalog.read] }]", "security: [{}, { Key: [] }]\nx-openapi-mediator: { authorization: { authenticated: true } }")]
    [InlineData("catalog.read", "''")]
    [InlineData("catalog.read", "'catalog.read admin'")]
    [InlineData("operationId:", "x-openapi-mediator: { authorization: { anonymous: true } }\n      operationId:")]
    [InlineData("operationId:", "security: []\n      x-openapi-mediator: { authorization: { authenticated: true } }\n      operationId:")]
    [InlineData("operationId:", "security: [{}, { Key: [] }]\n      x-openapi-mediator: { authorization: { policy: Readers } }\n      operationId:")]
    public void Security_contradictions_fail_closed(string before, string after) =>
        Reject(Generate(Secured.Replace(before, after)), "OAM108");

    [Fact]
    public void An_unknown_scheme_cannot_fall_back_to_anonymous()
    {
        var result = Generate(Secured.Replace("Identity: [catalog.read]", "Missing: []"));
        Assert.NotEmpty(result.Diagnostics);
        Assert.Empty(result.GeneratedSources);
    }
}
