using Microsoft.OpenApi;
using Xunit;

namespace AutoStack.OpenAPIMediator.Core.Tests;

public sealed class ContractParserTests
{
    [Fact]
    public void TypeSpec_single_reference_properties_keep_explicit_nullability_local()
    {
        var result = ContractParser.Parse("""
            openapi: 3.0.0
            info: { title: Store, version: "1" }
            paths: {}
            components:
              schemas:
                Platform: { type: string, enum: [first, second] }
                Rule:
                  type: object
                  properties:
                    preferred:
                      allOf:
                        - $ref: '#/components/schemas/Platform'
                      nullable: true
                    fallback:
                      allOf:
                        - $ref: '#/components/schemas/Platform'
                      description: Optional only
            """, "rules.yaml");
        Assert.Empty(result.Diagnostic!.Errors);
        var schemas = result.Document!.Components!.Schemas!;
        var properties = schemas["Rule"].Properties!;
        Assert.Equal(JsonSchemaType.String | JsonSchemaType.Null, properties["preferred"].Type);
        Assert.False(properties["fallback"].Type?.HasFlag(JsonSchemaType.Null) == true);
        Assert.Equal(JsonSchemaType.String, schemas["Platform"].Type);
    }

    private const string Yaml = """
        openapi: 3.0.3
        info: { title: Store, version: "1" }
        security: []
        paths:
          /orders:
            get:
              operationId: listOrders
              parameters:
                - name: offset
                  in: query
                  schema: { type: integer, minimum: -1, exclusiveMinimum: true, default: 0 }
              responses:
                '200':
                  description: Orders
                  content:
                    application/json:
                      schema: { type: string, nullable: true }
        """;

    private const string Json = """
        {
          "openapi": "3.1.0",
          "info": { "title": "Store", "version": "1" },
          "security": [],
          "paths": {
            "/orders": {
              "get": {
                "operationId": "listOrders",
                "parameters": [{
                  "in": "query", "name": "offset",
                  "schema": { "default": 0, "exclusiveMinimum": -1, "type": "integer" }
                }],
                "responses": {
                  "200": {
                    "content": { "application/json": { "schema": { "type": ["null", "string"] } } },
                    "description": "Orders"
                  }
                }
              }
            }
          }
        }
        """;

    internal static OpenApiDocument Valid(string source, string file = "store.yaml")
    {
        var read = ContractParser.Parse(source, file);
        Assert.Empty(read.Diagnostic!.Errors);
        return Assert.IsType<OpenApiDocument>(read.Document);
    }

    [Fact]
    public void Reader_projects_v30_and_v31_into_the_same_schema_flags()
    {
        foreach (var document in new[] { Valid(Yaml), Valid(Json, "store.json"), Valid(Json.Replace("3.1.0", "3.2.0"), "store.json") })
        {
            var source = Assert.Single(OperationContext.Enumerate(document));
            Assert.Equal(HttpMethod.Get, source.Method);
            Assert.Equal("/orders", source.Path);
            Assert.Equal("listOrders", source.Operation.OperationId);
            var offset = Assert.Single(source.GetEffectiveParameters());
            Assert.Equal("-1", offset.Schema!.ExclusiveMinimum);
            var body = source.Operation.Responses!["200"].Content!["application/json"].Schema!;
            Assert.Equal(JsonSchemaType.String | JsonSchemaType.Null, body.Type);
        }
    }

    [Fact]
    public void Operation_overrides_inherited_parameters_without_mutating_the_document()
    {
        var doc = Valid("""
            openapi: 3.1.0
            info: { title: Store, version: "1" }
            servers: [{ url: "https://example.org/api/v1/" }]
            x-openapi-mediator: { authorization: { authenticated: true } }
            paths:
              /api/v1/orders/{id}:
                parameters:
                  - $ref: '#/components/parameters/Id'
                  - { name: count, in: query, schema: { type: integer, default: 1 } }
                post:
                  operationId: Orders_search
                  x-openapi-mediator:
                    name: SearchOrders
                    kind: query
                    authorization: { policy: Orders.Read }
                  parameters:
                    - { name: count, in: query, schema: { type: integer, default: 2 } }
                    - { name: If-Match, in: header, required: true, schema: { type: string } }
                  requestBody: { $ref: '#/components/requestBodies/Search' }
                  responses:
                    '200': { $ref: '#/components/responses/Found' }
                    '202': { description: Deferred }
                    default: { description: Error }
            components:
              parameters:
                Id: { name: id, in: path, required: true, schema: { type: string, format: uuid } }
              requestBodies:
                Search:
                  required: true
                  content:
                    application/json: { schema: { $ref: '#/components/schemas/Filter' } }
              responses:
                Found:
                  description: Found
                  headers:
                    ETag: { $ref: '#/components/headers/Tag' }
              headers:
                Tag: { required: true, schema: { type: string } }
              schemas:
                Filter: { type: object, additionalProperties: false }
            """);
        var source = Assert.Single(OperationContext.Enumerate(doc));
        var effective = source.GetEffectiveParameters().ToArray();
        Assert.Equal(3, effective.Length);
        Assert.Equal("uuid", Assert.Single(effective, p => p.Name == "id").Schema!.Format);
        Assert.Equal("2", Assert.Single(effective, p => p.Name == "count").Schema!.Default!.ToJsonString());
        Assert.Equal("1", Assert.Single(source.PathItem.Parameters!, p => p.Name == "count").Schema!.Default!.ToJsonString());
        Assert.True(source.Operation.RequestBody!.Required);
        Assert.True(source.Operation.Responses!["200"].Headers!["ETag"].Required);
        Assert.Contains("x-openapi-mediator", source.Operation.Extensions!.Keys);
    }

    [Theory]
    [InlineData("3.3.0")]
    [InlineData("4.0.0")]
    public void Unsupported_versions_have_no_usable_document(string version)
    {
        var result = ContractParser.Parse(Yaml.Replace("3.0.3", version), "store.yml");
        Assert.Null(result.Document);
        Assert.NotEmpty(result.Diagnostic!.Errors);
    }

    [Fact]
    public void Honors_cancellation() =>
        Assert.Throws<OperationCanceledException>(() =>
            ContractParser.Parse(Yaml, "store.yaml", new CancellationToken(true)));
}
