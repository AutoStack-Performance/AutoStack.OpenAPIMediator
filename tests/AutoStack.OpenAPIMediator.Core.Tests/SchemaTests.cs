using Microsoft.OpenApi;
using Xunit;
using static AutoStack.OpenAPIMediator.Core.Tests.ContractParserTests;

namespace AutoStack.OpenAPIMediator.Core.Tests;

public sealed class SchemaTests
{
    private static string Contract(string schema, string components = "") => $$"""
        openapi: 3.1.0
        info: { title: Store, version: "1" }
        security: []
        paths:
          /example:
            post:
              operationId: createExample
              requestBody:
                content:
                  application/json:
                    schema: {{schema}}
              responses:
                '204': { description: Saved }
        {{components}}
        """;

    [Fact]
    public void Reader_preserves_recursive_references_without_pruning_components()
    {
        var doc = Valid(Contract("{ $ref: '#/components/schemas/Node' }", """
            components:
              schemas:
                Node:
                  type: object
                  x-openapi-mediator: { name: TreeNode }
                  properties:
                    children:
                      type: array
                      items: { $ref: '#/components/schemas/Node' }
                Unused: { type: string }
            """));
        var schemas = doc.Components!.Schemas!;
        var edge = schemas["Node"].Properties!["children"].Items;
        Assert.Equal("Node", Assert.IsType<OpenApiSchemaReference>(edge).Reference.Id);
        Assert.Contains("Unused", schemas.Keys);
    }

    [Fact]
    public void Preserves_presence_nullability_and_direction_independently()
    {
        var doc = Valid(Contract("{ $ref: '#/components/schemas/Order' }", """
            components:
              schemas:
                Order:
                  type: object
                  required: [a, b]
                  properties:
                    a: { type: boolean, default: false, readOnly: true }
                    b: { type: [string, "null"], default: null }
                    c: { type: string, default: "", writeOnly: true }
                    d: { anyOf: [{ type: string }, { type: "null" }] }
                  additionalProperties: { type: integer }
            """));
        var model = doc.Components!.Schemas!["Order"];
        Assert.Equal(JsonSchemaType.Integer, model.AdditionalProperties!.Type);
        Assert.Contains("b", model.Required!);
        Assert.DoesNotContain("c", model.Required!);
        Assert.True(model.Properties!["a"].ReadOnly);
        Assert.True(model.Properties["c"].WriteOnly);
        Assert.Equal(JsonSchemaType.String | JsonSchemaType.Null, model.Properties["b"].Type);
        Assert.Equal(2, model.Properties["d"].AnyOf!.Count);
    }

    [Fact]
    public void Preserves_discriminator_mapping()
    {
        var doc = Valid(Contract("{ $ref: '#/components/schemas/Payment' }", """
            components:
              schemas:
                Payment:
                  oneOf:
                    - { $ref: '#/components/schemas/Card' }
                    - { $ref: '#/components/schemas/Bank' }
                  discriminator:
                    propertyName: kind
                    mapping:
                      card: '#/components/schemas/Card'
                      bank: '#/components/schemas/Bank'
                Card:
                  type: object
                  required: [kind]
                  properties: { kind: { type: string, const: card } }
                Bank:
                  type: object
                  required: [kind]
                  properties: { kind: { type: string, enum: [bank] } }
            """));
        var payment = doc.Components!.Schemas!["Payment"];
        Assert.Equal("kind", payment.Discriminator!.PropertyName);
        Assert.Contains("card", payment.Discriminator.Mapping!.Keys);
        Assert.Equal(2, payment.OneOf!.Count);
    }
}
