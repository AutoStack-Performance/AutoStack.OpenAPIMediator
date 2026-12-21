using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace AutoStack.OpenAPIMediator.Generator.Tests;

public sealed partial class ContractTests
{
    [Theory]
    [InlineData("integer", "-2, 0, 9", "public enum Status { Current = 9, Legacy = -2, Default = 0 }", true)]
    [InlineData("integer", "-2, 0, 9", "public enum Status { Current = 9, Legacy = 2, Default = 0 }", false)]
    [InlineData("integer", "1, 2", "public enum Status { Current = 1, Previous = 1 }", false)]
    [InlineData("integer", "1, 2", "internal enum Status { Current = 1, Previous = 2 }", false)]
    [InlineData("integer", "1, 2", "public class Status {}", false)]
    [InlineData("string", "New, Ready", "public enum Status { New, Ready }", false)]
    [InlineData("string", "New, Ready", "[JsonConverter(typeof(JsonStringEnumConverter<Status>))] public enum Status { New, Ready }", true)]
    [InlineData("string", "New, Ready", "[JsonConverter(typeof(JsonStringEnumConverter<Status>))] public enum Status { New, Other }", false)]
    public void Mapped_enums_preserve_the_existing_wire_values(string kind, string literals, string declaration, bool valid)
    {
        var spec = Spec.Replace("{type: array, items: {type: integer}}", "{$ref: '#/components/schemas/Status'}") +
            $"\ncomponents:\n  schemas:\n    Status: {{type: {kind}, enum: [{literals}]}}";
        var config = new Config("Models,Queries", new()
        {
            ["build_metadata.AdditionalFiles.OamTypes"] = "Status|Example.Status|Shop"
        });
        var compilation = Compilation.AddReferences(
                MetadataReference.CreateFromFile(typeof(object).Assembly.Location),
                MetadataReference.CreateFromFile(System.Reflection.Assembly.Load("System.Runtime").Location),
                MetadataReference.CreateFromFile(typeof(System.Text.Json.Serialization.JsonConverterAttribute).Assembly.Location))
            .AddSyntaxTrees(CSharpSyntaxTree.ParseText("using System.Text.Json.Serialization; namespace Example; " + declaration));
        Assert.DoesNotContain(compilation.GetDiagnostics(), d => d.Severity == DiagnosticSeverity.Error && d.Id != "CS5001");
        var result = CSharpGeneratorDriver.Create([new OpenApiMediatorGenerator().AsSourceGenerator()],
            [new File(spec)], optionsProvider: config).RunGenerators(compilation).GetRunResult().Results.Single();
        if (!valid) Assert.Contains(result.Diagnostics, d => d.Id == "OAM200");
        else
        {
            Assert.Empty(result.Diagnostics);
            Assert.Contains(result.GeneratedSources, f => f.SourceText.ToString().Contains("global::Example.Status"));
            Assert.DoesNotContain(result.GeneratedSources, f => f.HintName.EndsWith("Models.Status.g.cs"));
        }
    }

    [Theory]
    [InlineData("string", true)]
    [InlineData("int", false)]
    public void External_page_items_are_checked_through_inherited_properties(string memberType, bool valid)
    {
        var spec = Spec.Replace("{type: array, items: {type: integer}}", "{$ref: '#/components/schemas/Page'}") +
            "\ncomponents:\n  schemas:\n    Page:\n      type: object\n      required: [items]\n      properties:\n" +
            "        items: {type: array, items: {$ref: '#/components/schemas/Item'}}\n" +
            "    Item: {type: object, properties: {name: {type: string}}}";
        var config = new Config("Models,Queries", new()
        {
            ["build_metadata.AdditionalFiles.OamTypes"] = "Page|Example.Page<Example.Item>|Shop"
        });
        var compilation = Compilation.AddReferences(MetadataReference.CreateFromFile(typeof(object).Assembly.Location))
            .AddSyntaxTrees(CSharpSyntaxTree.ParseText("namespace Example; public sealed record Page<T>(T[] Items);" +
                $"public class Parent {{ public {memberType} Name {{ get; set; }} }} public sealed class Item : Parent {{}}"));
        var result = CSharpGeneratorDriver.Create([new OpenApiMediatorGenerator().AsSourceGenerator()],
            [new File(spec)], optionsProvider: config).RunGenerators(compilation).GetRunResult().Results.Single();
        if (valid) Assert.Empty(result.Diagnostics);
        else Assert.Contains(result.Diagnostics, d => d.Id == "OAM200" && d.GetMessage().Contains("Name"));
    }

    [Theory]
    [InlineData("Example.Page<System.String>", "string", true)]
    [InlineData("Example.Page<System.Int32>", "string", false)]
    [InlineData("Example.Page<System.String>", "number", false)]
    [InlineData("Example.Unknown", "string", false)]
    [InlineData("Example.Page<Example.Missing>", "string", false)]
    public void External_response_models_require_compatible_visible_members(string type, string item, bool valid)
    {
        var spec = Spec.Replace("{type: array, items: {type: integer}}", "{$ref: '#/components/schemas/Page'}") +
            "\ncomponents:\n  schemas:\n    Page:\n      type: object\n      required: [items]\n      properties:\n" +
            "        items: {type: array, items: {type: " + item + "}}";
        var config = new Config("Models,Queries", new()
        {
            ["build_metadata.AdditionalFiles.OamTypes"] = $"Page|{type}|Shop"
        });
        var compilation = Compilation.AddReferences(MetadataReference.CreateFromFile(typeof(object).Assembly.Location))
            .AddSyntaxTrees(CSharpSyntaxTree.ParseText("namespace Example; public sealed record Page<T>(T[] Items);"));
        var result = CSharpGeneratorDriver.Create([new OpenApiMediatorGenerator().AsSourceGenerator()],
            [new File(spec)], optionsProvider: config).RunGenerators(compilation).GetRunResult().Results.Single();
        if (valid)
        {
            Assert.Empty(result.Diagnostics);
            Assert.Contains(result.GeneratedSources, f => f.SourceText.ToString().Contains("global::Example.Page<System.String>"));
            Assert.DoesNotContain(result.GeneratedSources, f => f.HintName.EndsWith("Models.Page.g.cs"));
        }
        else Assert.Contains(result.Diagnostics, d => d.Id == "OAM200");
    }
    [Theory]
    [InlineData(1, false)]
    [InlineData(2, true)]
    public void Sharing_checks_constraints_on_referenced_scalars(int minimum, bool conflict)
    {
        var first = Spec.Replace("{type: array, items: {type: integer}}", "{$ref: '#/components/schemas/Shared.Item'}") +
            "\ncomponents:\n  schemas:\n    Shared.Item:\n      description: Local\n      type: object\n      properties:\n" +
            "        name: {$ref: '#/components/schemas/Title'}\n    Title: {type: string, minLength: 1}";
        var second = first.Replace("/items:", "/stock:").Replace("ListItems", "GetStock")
            .Replace("Local", "Elsewhere").Replace("minLength: 1", $"minLength: {minimum}");
        var config = new Config("Models,Queries", new()
        {
            ["build_metadata.AdditionalFiles.OamSchemas"] = "Shared|Example.Shared|"
        });
        var result = CSharpGeneratorDriver.Create([new OpenApiMediatorGenerator().AsSourceGenerator()],
            [new File(first), new File(second, "second-store.yaml")], optionsProvider: config)
            .RunGenerators(Compilation).GetRunResult().Results.Single();
        if (conflict)
        {
            var diagnostic = Assert.Single(result.Diagnostics);
            Assert.Equal("OAM201", diagnostic.Id);
            Assert.Contains("Example.Shared.SharedItem", diagnostic.GetMessage());
            Assert.Contains("shop.yaml", diagnostic.GetMessage());
            Assert.Equal("second-store.yaml", diagnostic.Location.GetLineSpan().Path);
        }
        else Assert.Empty(result.Diagnostics);
        Assert.Single(result.GeneratedSources, f => f.HintName == "SharedModel.Example.Shared.SharedItem.g.cs");
    }

    private static Microsoft.CodeAnalysis.GeneratorRunResult Apply(string spec, string settings, string messages = "", string rejectBody = "", string infer = "")
    {
        var config = new Config("Models,Commands,Queries,Endpoints", new()
        {
            ["build_metadata.AdditionalFiles.OamOperations"] = settings,
            ["build_metadata.AdditionalFiles.OamRejectUnexpectedBody"] = rejectBody,
            ["build_metadata.AdditionalFiles.OamInferApplicationResults"] = infer,
            ["build_metadata.AdditionalFiles.OamMessages"] = messages
        });
        return Microsoft.CodeAnalysis.CSharp.CSharpGeneratorDriver.Create(
            [new OpenApiMediatorGenerator().AsSourceGenerator()], [new File(spec)], optionsProvider: config)
            .RunGenerators(Compilation).GetRunResult().Results.Single();
    }

    [Theory]
    [InlineData("true", "{id:guid}")]
    [InlineData("false", "{id}")]
    [InlineData("", "{id}")]
    public void Uuid_route_constraints_are_opt_in(string enabled, string segment)
    {
        var spec = Spec.Replace("/items:", "/items/{id}/{category}:")
            .Replace("operationId: ListItems", """
                operationId: ListItems
                      parameters:
                        - {in: path, name: id, required: true, schema: {type: string, format: uuid}}
                        - {in: path, name: category, required: true, schema: {type: string}}
                """);
        var result = Apply(spec, "ListItems|||||" + enabled);
        Assert.Empty(result.Diagnostics);
        Assert.Contains(result.GeneratedSources, source =>
            source.SourceText.ToString().Contains("MapGet(\"/items/" + segment + "/{category}\""));
    }

    [Fact]
    public void Deferred_endpoints_keep_serialization_and_message_inputs_visible()
    {
        GeneratorDriverRunResult Run(string defer, string aot = "", string rdg = "") => CSharpGeneratorDriver.Create(
            [new OpenApiMediatorGenerator().AsSourceGenerator(), new InputProbe().AsSourceGenerator()], [new File(Spec)],
            optionsProvider: new Config("Models,Queries,Endpoints,OpenApi", new()
            {
                ["build_property.OpenApiMediatorDeferEndpoints"] = defer,
                ["build_property.PublishAot"] = aot,
                ["build_property.EnableRequestDelegateGenerator"] = rdg
            })).RunGenerators(Compilation).GetRunResult();

        var normal = Run("");
        var deferred = Run("true");
        Assert.Empty(normal.Diagnostics);
        Assert.Empty(deferred.Diagnostics);
        Assert.Equal("// True True True", normal.Results[1].GeneratedSources.Single().SourceText.ToString());
        Assert.Equal("// False True True", deferred.Results[1].GeneratedSources.Single().SourceText.ToString());
        Assert.Equal(normal.Results[0].GeneratedSources.Select(s => s.HintName).Order(),
            deferred.Results[0].GeneratedSources.Select(s => s.HintName).Order());
        Assert.Contains(deferred.Results[0].GeneratedSources, s => s.SourceText.ToString().Contains("endpoint = endpoint.WithName"));
        Reject(Run("maybe").Results[0], "OAM005");
        Reject(Run("true", aot: "True").Results[0], "OAM005");
        Reject(Run("true", rdg: "true").Results[0], "OAM005");
    }

    private sealed class InputProbe : IIncrementalGenerator
    {
        public void Initialize(IncrementalGeneratorInitializationContext context) =>
            context.RegisterSourceOutput(context.CompilationProvider, static (output, compilation) =>
            {
                bool Has(string part) => compilation.SyntaxTrees.Any(t => t.FilePath.EndsWith(part, StringComparison.Ordinal));
                output.AddSource("Probe.g.cs", $"// {Has("Endpoint.g.cs")} {Has("JsonContext.g.cs")} {Has("Query.g.cs")}");
            });
    }

    [Fact]
    public void Optional_formatting_preserves_generated_syntax_and_file_identity()
    {
        GeneratorRunResult Run(string format) => CSharpGeneratorDriver.Create(
            [new OpenApiMediatorGenerator().AsSourceGenerator()], [new File(Spec)],
            optionsProvider: new Config("Models,Queries,Endpoints,OpenApi", new()
            {
                ["build_property.OpenApiMediatorFormatGeneratedCode"] = format
            })).RunGenerators(Compilation).GetRunResult().Results.Single();

        var normal = Run("");
        var compact = Run("False");
        Assert.Empty(normal.Diagnostics);
        Assert.Empty(compact.Diagnostics);
        Assert.NotEmpty(normal.GeneratedSources);
        Assert.Equal(normal.GeneratedSources.Select(f => f.HintName), compact.GeneratedSources.Select(f => f.HintName));
        Assert.Equal(normal.GeneratedSources.Select(f => f.SourceText.ToString()),
            Run("true").GeneratedSources.Select(f => f.SourceText.ToString()));
        Assert.Contains(compact.GeneratedSources, f => normal.GeneratedSources.Any(n =>
            n.HintName == f.HintName && !n.SourceText.ContentEquals(f.SourceText)));
        foreach (var file in compact.GeneratedSources)
        {
            var expected = Assert.Single(normal.GeneratedSources, n => n.HintName == file.HintName);
            Assert.DoesNotContain(file.SyntaxTree.GetDiagnostics(), d => d.Severity == DiagnosticSeverity.Error);
            Assert.True(SyntaxFactory.AreEquivalent(expected.SyntaxTree.GetRoot(), file.SyntaxTree.GetRoot()), file.HintName);
        }
        Reject(Run("sometimes"), "OAM005");
    }

    [Fact]
    public void Metadata_only_keeps_constraints_and_omits_the_full_document()
    {
        var spec = Spec.Replace("{type: array, items: {type: integer}}",
            "{type: object, properties: {first: {type: string, maxLength: 71}, last: {type: string, maxLength: 71}, alias: {type: string, maxLength: 72}}}");
        var config = new Config("Models,Queries,Endpoints,BindingMetadata", new()
        {
            ["build_metadata.AdditionalFiles.OamMessages"] = "ListItems|Shop|Domain.Person|"
        });
        var result = CSharpGeneratorDriver.Create([new OpenApiMediatorGenerator().AsSourceGenerator()],
            [new File(spec)], optionsProvider: config).RunGenerators(Compilation).GetRunResult().Results.Single();
        Assert.Empty(result.Diagnostics);
        var source = Assert.Single(result.GeneratedSources, s => s.HintName.Contains("BindingMetadata")).SourceText.ToString();
        Assert.DoesNotContain(result.GeneratedSources, s => s.HintName.EndsWith("Export.g.cs"));
        Assert.Contains("Shape2(Property(target, \"first\")", source);
        Assert.Contains("Shape2(Property(target, \"last\")", source);
        Assert.Contains("Shape1(Property(target, \"alias\")", source);
        Assert.Contains("MaxLength = 71", source);
        Assert.Contains("MaxLength = 72", source);
        Reject(Generate(Spec, "Models,BindingMetadata"), "OAM008");
    }

    [Fact]
    public void Exported_application_results_follow_the_actual_discriminator_and_enum_converter()
    {
        var spec = Spec.Replace("{type: array, items: {type: integer}}", "{$ref: '#/components/schemas/Bins'}") + "\n" + """
            components:
              schemas:
                Bins:
                  anyOf:
                    - {$ref: '#/components/schemas/CountBins'}
                    - {$ref: '#/components/schemas/WidthBins'}
                CountBins:
                  type: object
                  required: [mode, count]
                  properties:
                    mode: {type: string, enum: [count]}
                    count: {type: integer, maximum: 1000}
                WidthBins:
                  type: object
                  required: [mode, width]
                  properties:
                    mode: {type: string, enum: [width]}
                    width: {type: number, exclusiveMinimum: 0}
                    unit: {type: string, enum: [cm, m]}
            """;
        var config = new Config("Models,Queries,Endpoints,OpenApi", new()
        {
            ["build_metadata.AdditionalFiles.OamMessages"] = "ListItems|Shop|Domain.Bins|"
        });
        var result = CSharpGeneratorDriver.Create([new OpenApiMediatorGenerator().AsSourceGenerator()],
            [new File(spec)], optionsProvider: config).RunGenerators(Compilation).GetRunResult().Results.Single();
        Assert.Empty(result.Diagnostics);
        var source = Assert.Single(result.GeneratedSources, s => s.HintName.Contains("BindingMetadata")).SourceText.ToString();
        Assert.Contains("Branch(target, \"mode\", \"width\")", source);
        Assert.Contains("Branch(target, \"mode\", \"count\")", source);
        Assert.Contains("ExclusiveMinimum = \"0\"", source);
        Assert.Contains("Maximum = \"1000\"", source);
        Assert.Contains("WidthBinsUnit?", source);
    }

    [Fact]
    public void Enum_array_metadata_fills_only_missing_items_on_the_generated_array_type()
    {
        var spec = Spec.Replace("items: {type: integer}", "items: {$ref: '#/components/schemas/Status'}") +
            "\ncomponents:\n  schemas:\n    Status: {type: string, enum: [queued, done]}";
        var result = Generate(spec, "Models,Queries,Endpoints,OpenApi");
        Assert.Empty(result.Diagnostics);
        var source = Assert.Single(result.GeneratedSources, s => s.HintName.Contains("BindingMetadata")).SourceText.ToString();
        Assert.Matches(@"\.Status\[\]\) && schema\.Items == null\)\s+schema\.Items = new OpenApiSchema", source);
    }

    [Fact]
    public void Independent_export_reads_runtime_security_groups_and_emits_typed_scheme_definitions()
    {
        var spec = Spec.Replace("x-openapi-mediator: {authorization: {policy: Readers}}", """
            components:
              securitySchemes:
                Directory: {type: openIdConnect, openIdConnectUrl: 'https://example.org/discovery'}
                Key: {type: apiKey, in: header, name: X-Key}
                Service:
                  type: oauth2
                  flows:
                    clientCredentials:
                      tokenUrl: https://example.org/token
                      scopes: {read: Read}
            security:
              - Directory: [read]
                Key: []
              - Service: [read]
              - {}
            """);
        var result = Generate(spec, "Models,Queries,Endpoints,BindingMetadata");
        Assert.Empty(result.Diagnostics);
        var source = Assert.Single(result.GeneratedSources, s => s.HintName.Contains("BindingMetadata")).SourceText.ToString();
        Assert.Contains("operation.OperationId = metadata.Id", source);
        Assert.Contains("in security.Alternatives", source);
        Assert.Contains("in alternative", source);
        Assert.Contains("security.Optional", source);
        Assert.Contains("security.Roles", source);
        Assert.Contains("https://example.org/discovery", source);
        Assert.Contains("https://example.org/token", source);
        Assert.Contains("ParameterLocation.Header", source);
        Assert.Contains("X-Key", source);
        Assert.DoesNotContain("OpenApiDocument.Parse", source);
    }

    [Fact]
    public void Independent_metadata_augments_only_existing_operations_and_generated_members()
    {
        var spec = Spec.Replace("{type: array, items: {type: integer}}",
            "{type: object, properties: {label: {type: string, maxLength: 42}}}");
        var result = Generate(spec, "Models,Queries,Endpoints,OpenApi");
        Assert.Empty(result.Diagnostics);
        var source = Assert.Single(result.GeneratedSources, s => s.HintName.Contains("BindingMetadata")).SourceText.ToString();
        Assert.Contains("WithShopBindingMetadata", source);
        Assert.Contains("x-is-nullable-property", source);
        Assert.Contains("MaxLength = 42", source);
        Assert.DoesNotContain("OpenApiDocument.Parse", source);
        Assert.DoesNotContain("AddDocumentTransformer", source);
    }

    [Fact]
    public void Annotated_union_reference_keeps_its_discriminator()
    {
        var spec = Spec.Replace("3.1.0", "3.0.0")
            .Replace("{type: array, items: {type: integer}}", "{$ref: '#/components/schemas/Order'}") + """

            components:
              schemas:
                Order:
                  type: object
                  required: [source]
                  properties:
                    source:
                      description: Select the source.
                      allOf: [{$ref: '#/components/schemas/Source'}]
                Source:
                  type: object
                  discriminator: {propertyName: kind}
                  oneOf: [{$ref: '#/components/schemas/Blank'}, {$ref: '#/components/schemas/Saved'}]
                Blank:
                  type: object
                  required: [kind]
                  properties: {kind: {type: string, enum: [Blank]}}
                Saved:
                  type: object
                  required: [kind, id]
                  properties: {kind: {type: string, enum: [Saved]}, id: {type: string}}
            """;
        var result = Apply(spec, "");
        Assert.Empty(result.Diagnostics);
        var text = string.Join("\n", result.GeneratedSources.Select(s => s.SourceText.ToString()));
        Assert.Contains("closed partial record Source", text);
        Assert.DoesNotContain("record OrderSource", text);
    }

    [Fact]
    public void Inline_enum_inherits_shared_component_namespace()
    {
        var first = Spec.Replace("{type: array, items: {type: integer}}", "{$ref: '#/components/schemas/Mileage'}") +
            "\ncomponents:\n  schemas:\n    Mileage:\n      type: object\n      properties:\n" +
            "        unit: {type: string, enum: [km, mi]}";
        var second = first.Replace("/items:", "/stock:").Replace("ListItems", "GetStock");
        var config = new Config("Models,Queries", new()
        {
            ["build_metadata.AdditionalFiles.OamSchemas"] = "Mileage|Example.Shared|"
        });
        var result = CSharpGeneratorDriver.Create([new OpenApiMediatorGenerator().AsSourceGenerator()],
            [new File(first), new File(second, "second-store.yaml")], optionsProvider: config)
            .RunGenerators(Compilation).GetRunResult().Results.Single();
        Assert.Empty(result.Diagnostics);
        Assert.Single(result.GeneratedSources, f => f.HintName == "SharedModel.Example.Shared.MileageUnit.g.cs");
        Assert.Single(result.GeneratedSources, f => f.HintName == "SharedModel.Example.Shared.Mileage.g.cs");
    }

    [Fact]
    public void Nullable_enum_keeps_literal_null_string_but_excludes_parser_sentinel()
    {
        var spec = Spec.Replace("3.1.0", "3.0.0").Replace("items: {type: integer}",
            "items: {type: string, nullable: true, enum: [datalog, 'null', null]}");
        var result = Apply(spec, "");
        Assert.Empty(result.Diagnostics);
        var text = string.Join("\n", result.GeneratedSources.Select(s => s.SourceText.ToString()));
        Assert.Contains("JsonStringEnumMemberName(\"null\")", text);
        Assert.DoesNotContain("openapi-json-null-sentinel", text);
    }

    [Fact]
    public void Null_only_enum_rejects_every_non_null_value()
    {
        var spec = Spec.Replace("3.1.0", "3.0.0").Replace("items: {type: integer}",
            "items: {type: string, nullable: true, enum: [null]}");
        var result = Apply(spec, "");
        Assert.Empty(result.Diagnostics);
        var text = string.Join("\n", result.GeneratedSources.Select(s => s.SourceText.ToString()));
        Assert.Contains("accepts only null.", text);
        Assert.DoesNotContain("openapi-json-null-sentinel", text);
    }

    [Fact]
    public void Unexpected_body_guard_precedes_dispatch_only_when_enabled()
    {
        const string guard = "This operation does not accept a request body.";
        var result = Apply(Spec, "", rejectBody: "True");
        Assert.Empty(result.Diagnostics);
        var handler = Assert.Single(result.GeneratedSources.Where(s => s.SourceText.ToString().Contains(guard))).SourceText.ToString();
        Assert.True(handler.IndexOf(guard, StringComparison.Ordinal) < handler.IndexOf("sender.Send", StringComparison.Ordinal));
        Assert.DoesNotContain(Apply(Spec, "").GeneratedSources, s => s.SourceText.ToString().Contains(guard));
        Assert.Contains(Apply(Spec, "", rejectBody: "yes").Diagnostics, d => d.Id == "OAM005");
    }

    [Fact]
    public void Only_opted_in_queries_translate_null_to_not_found()
    {
        var spec = Spec.Replace("'200':", "'404': {description: Missing}\n        '200':");
        var result = Apply(spec, "ListItems|Shop|true||");
        Assert.Empty(result.Diagnostics);
        Assert.Contains(result.GeneratedSources, s => s.SourceText.ToString().Contains("IQuery<long[]?>"));
        Assert.Contains(result.GeneratedSources, s => s.SourceText.ToString().Contains("Results.NotFound()"));
        Assert.DoesNotContain(Generate(spec).GeneratedSources, s => s.SourceText.ToString().Contains("Results.NotFound()"));
    }

    [Fact]
    public void Commands_only_map_null_to_a_declared_404_when_opted_in()
    {
        var post = Spec.Replace("get:", "post:");
        var spec = post.Replace("'200':", "'404': {description: Missing}\n        '200':");
        var result = Apply(spec, "ListItems|Shop|true||", "ListItems|Shop|Domain.Item?|");
        Assert.Empty(result.Diagnostics);
        Assert.Contains(result.GeneratedSources, s => s.SourceText.ToString().Contains("ICommand<global::Domain.Item?>"));
        Assert.Contains(result.GeneratedSources, s => s.SourceText.ToString().Contains("Results.NotFound()"));
        Assert.DoesNotContain(Generate(spec).GeneratedSources, s => s.SourceText.ToString().Contains("Results.NotFound()"));
        Reject(Apply(post, "ListItems|Shop|true||", "ListItems|Shop|Domain.Item?|"), "OAM106");
        Reject(Apply(spec, "ListItems|Shop|true||", "ListItems|Shop|Domain.Item|"), "OAM106");
    }

    [Fact]
    public void Explicit_unit_needs_no_response_hook_for_a_bodyless_204()
    {
        var spec = Spec.Substring(0, Spec.IndexOf("'200'", StringComparison.Ordinal)).Replace("get:", "post:") +
            "'204': {description: Done}";
        var result = Apply(spec, "ListItems|Shop|||Construct", "ListItems|Shop|Mediator.Unit|");
        Assert.Empty(result.Diagnostics);
        Assert.Contains(result.GeneratedSources, s => s.SourceText.ToString().Contains("StatusCode(204)"));
        Reject(Apply(Spec, "ListItems|Shop|||", "ListItems|Shop|Mediator.Unit|"), "OAM106");
    }

    [Fact]
    public void Created_paths_can_mix_typed_route_segments_and_a_result_id()
    {
        var spec = Spec.Replace("/items:", "/groups/{groupId}/items:")
            .Replace("get:", "post:\n      parameters: [{name: groupId, in: path, required: true, schema: {type: string, format: uuid}}]")
            .Replace("'200'", "'201'")
            .Replace("description: Items", "description: Items\n          headers: {Location: {required: true, schema: {type: string}}}")
            .Replace("type: array, items: {type: integer}", "type: object, required: [id], properties: {id: {allOf: [{$ref: '#/components/schemas/Id'}], format: uuid}}") +
            "\ncomponents:\n  schemas:\n    Id: {type: string}";
        const string settings = "ListItems|Shop||/groups/{route.groupId}/items/{id}/details|Construct";
        var result = Apply(spec, settings, "ListItems|Shop|Domain.Item|");
        Assert.Empty(result.Diagnostics);
        var endpoint = Assert.Single(result.GeneratedSources, s => s.HintName.EndsWith("CommandEndpoint.g.cs")).SourceText.ToString();
        Assert.Contains("Convert.ToString(boundGroupId", endpoint);
        Assert.Contains("Convert.ToString(result.Id", endpoint);
        Assert.Contains("/details", endpoint);
        foreach (var path in new[] { "/{route.unknown}/{id}", "/{route.groupId}", "/../{id}", "/{id}//x",
            "/{id}/{id}", "/{id}?q=x", "/{id}/.", "/%2e/{id}", "/{id}/#fragment" })
            Reject(Apply(spec, $"ListItems|Shop||{path}|"), "OAM106");
        Reject(Apply(spec.Replace("type: string, format: uuid", "type: string"), settings, "ListItems|Shop|Domain.Item|"), "OAM106");
    }

    [Fact]
    public void Created_location_requires_a_known_identifier()
    {
        var spec = Spec.Replace("get:", "post:").Replace("'200'", "'201'")
            .Replace("description: Items", "description: Items\n          headers: {Location: {required: true, schema: {type: string}}}")
            .Replace("type: array, items: {type: integer}", "type: object, required: [id], properties: {id: {type: integer}}");
        var result = Apply(spec, "ListItems|Shop||/items/{id}|");
        Assert.Empty(result.Diagnostics);
        Assert.Contains(result.GeneratedSources, s => s.SourceText.ToString().Contains("Convert.ToString(result.Id"));
        var projected = Apply(spec, "ListItems|Shop||/items/{id}|", "ListItems|Shop|Domain.CreatedItem|");
        Assert.Empty(projected.Diagnostics);
        var endpoint = Assert.Single(projected.GeneratedSources, s => s.HintName.EndsWith("CommandEndpoint.g.cs")).SourceText.ToString();
        Assert.Contains("TypedResults.Created<global::Domain.CreatedItem>", endpoint);
        Assert.Contains(".Produces<global::Domain.CreatedItem>(201,", endpoint);
        Assert.Contains("Convert.ToString(result.Id", endpoint);
        Reject(Apply(spec, "ListItems|Shop||/items/{id}|", "ListItems|Shop|Domain.CreatedItem?|"), "OAM106");
        Reject(Apply(spec, "ListItems|Shop|||", "ListItems|Shop|Domain.CreatedItem|"), "OAM106");
        Reject(Apply(spec, "ListItems|Shop||/items/{unknown}|"), "OAM106");
        Reject(Apply(spec, "ListItems|Shop||//external/{id}|"), "OAM106");
    }

    [Theory]
    [InlineData(201, "/items/{id}", "Created")]
    [InlineData(202, "/items/current", "Accepted")]
    public void Nullable_location_results_guard_missing_resources(int status, string path, string factory)
    {
        var spec = Spec.Replace("get:", "post:").Replace("'200'", $"'404': {{description: Missing}}\n        '{status}'")
            .Replace("description: Items", "description: Items\n          headers: {Location: {required: true, schema: {type: string}}}")
            .Replace("type: array, items: {type: integer}", "type: object, required: [id], properties: {id: {type: integer}}");
        var result = Apply(spec, $"ListItems|Shop|true|{path}|", "ListItems|Shop|Domain.Item?|");
        Assert.Empty(result.Diagnostics);
        var endpoint = Assert.Single(result.GeneratedSources, s => s.HintName.EndsWith("CommandEndpoint.g.cs")).SourceText.ToString();
        Assert.Contains("Results.NotFound()", endpoint);
        Assert.Contains($"TypedResults.{factory}<global::Domain.Item>", endpoint);
        Assert.Contains(", found)", endpoint);
        Reject(Apply(spec, "ListItems|Shop|true|//outside|", "ListItems|Shop|Domain.Item?|"), "OAM106");
    }

    [Fact]
    public void Boolean_no_content_requires_an_explicit_not_found_response()
    {
        var spec = Spec.Substring(0, Spec.IndexOf("'200'", StringComparison.Ordinal)) + "'204': {description: Done}";
        const string mapping = "ListItems|Shop|System.Boolean|";
        Reject(Apply(spec, "ListItems|Shop|||", mapping), "OAM106");
        var result = Apply(spec + "\n        '404': {description: Missing}", "ListItems|Shop|||", mapping);
        Assert.Empty(result.Diagnostics);
        var endpoint = Assert.Single(result.GeneratedSources, s => s.HintName.EndsWith("QueryEndpoint.g.cs")).SourceText.ToString();
        Assert.Contains("if (!result)", endpoint);
        Assert.Contains("Results.NotFound()", endpoint);
        Assert.Contains("Results.NoContent()", endpoint);
    }

    [Fact]
    public void Accepted_delay_is_validated_and_only_written_on_success()
    {
        var spec = Spec.Replace("'200'", "'404': {description: Missing}\n        '202'")
            .Replace("description: Items", "description: Items\n          headers: {Location: {schema: {type: string}}, Retry-After: {schema: {type: integer, minimum: 1, maximum: 10}}}");
        const string settings = "ListItems|Shop|true|/items/status|||";
        var result = Apply(spec, settings + "2");
        Assert.Empty(result.Diagnostics);
        var source = Assert.Single(result.GeneratedSources, s => s.HintName.EndsWith("QueryEndpoint.g.cs")).SourceText.ToString();
        Assert.Contains("Headers.RetryAfter = \"2\"", source);
        Assert.True(source.IndexOf("Results.NotFound()", StringComparison.Ordinal) < source.IndexOf("Headers.RetryAfter", StringComparison.Ordinal));
        foreach (var delay in new[] { "-1", "0", "11", "one", "1.5" })
            Reject(Apply(spec, settings + delay), "OAM106");
        Reject(Apply(spec.Replace("Retry-After", "Other"), settings + "2"), "OAM106");
    }

    [Fact]
    public void Required_nullable_response_wrappers_reuse_the_referenced_object_and_keep_nulls()
    {
        var spec = Spec.Replace("3.1.0", "3.0.3").Replace("type: array, items: {type: integer}",
            "type: object, required: [current], properties: {current: {type: object, nullable: true, allOf: [{$ref: '#/components/schemas/Item'}]}}") +
            "\ncomponents:\n  schemas:\n    Item: {type: object, properties: {id: {type: integer}}}";
        var result = Apply(spec, "ListItems|Shop|||");
        Assert.Empty(result.Diagnostics);
        var source = Assert.Single(result.GeneratedSources, s => s.SourceText.ToString().Contains(" Current {")).SourceText.ToString();
        Assert.Contains(".Item? Current", source);
        Assert.Contains("JsonIgnoreCondition.Never", source);
        var annotated = Apply(spec.Replace("type: object, nullable: true, allOf:", "description: Current, allOf:"), "ListItems|Shop|||");
        Assert.Empty(annotated.Diagnostics);
        Assert.Contains(annotated.GeneratedSources, s => s.SourceText.ToString().Contains("public required global::Example.Shop.Models.Item Current"));
    }

    [Fact]
    public void Typed_hooks_are_required_when_selected()
    {
        var result = Apply(Spec, "ListItems|Shop|||Message+Response+Dispatch");
        Assert.Empty(result.Diagnostics);
        var source = Assert.Single(result.GeneratedSources, s => s.HintName.EndsWith("QueryEndpoint.g.cs")).SourceText.ToString();
        Assert.Contains("message = MapMessage(message, http)", source);
        Assert.Contains("await DispatchAsync(message, http, sender, ct)", source);
        Assert.Contains("await MapResponseAsync(result, http, ct)", source);
        Assert.DoesNotContain("sender.Send(", source);
    }
    [Fact]
    public void Application_construction_separates_binding_and_dispatch()
    {
        var result = Apply(Spec, "ListItems|Shop|||Construct+Response", "ListItems|Shop|Domain.Page?|Application.Inventory");
        Assert.Empty(result.Diagnostics);
        var text = string.Join("\n", result.GeneratedSources.Select(s => s.SourceText.ToString()));
        Assert.Contains("namespace Application.Inventory", text);
        Assert.Contains("record ListItemsQuery : global::Mediator.IQuery<global::Domain.Page?>", text);
        Assert.Contains("record struct BoundRequest", text);
        Assert.Contains("CreateMessage(message, http)", text);
        Assert.Contains("sender.Send(applicationMessage, ct)", text);
        Assert.Contains("MapResponseAsync(global::Domain.Page? result", text);
        var mapped = Apply(Spec, "ListItems|Shop|||Construct+MessageResponse", "ListItems|Shop|Domain.Page?|Application.Inventory");
        Assert.Empty(mapped.Diagnostics);
        var handler = string.Join("\n", mapped.GeneratedSources.Select(s => s.SourceText.ToString()));
        Assert.Contains("MapResponseAsync(global::Application.Inventory.ListItemsQuery message, global::Domain.Page? result", handler);
        Assert.Contains("MapResponseAsync(applicationMessage, result, http, ct)", handler);
        Reject(Apply(Spec, "ListItems|Shop|||Response+MessageResponse"), "OAM106");
        var asynchronous = Apply(Spec, "ListItems|Shop|||ConstructAsync+Response", "ListItems|Shop|Domain.Page?|Application.Inventory");
        Assert.Empty(asynchronous.Diagnostics);
        var code = string.Join("\n", asynchronous.GeneratedSources.Select(s => s.SourceText.ToString()));
        Assert.Contains("await CreateMessageAsync(message, http, sender, ct)", code);
        Assert.Contains("sender.Send(applicationMessage, ct)", code);
        Assert.Contains("CreateMessageAsync(BoundRequest request, HttpContext http, global::Mediator.ISender sender, CancellationToken ct)", code);
        Reject(Apply(Spec, "ListItems|Shop|||Construct+ConstructAsync"), "OAM106");
        Reject(Apply(Spec, "ListItems|Shop|||Construct+Message"), "OAM106");
        Reject(Apply(Spec, "ListItems|Shop|||Construct", "ListItems|Shop|Domain.Page?|"), "OAM106");
        var direct = Apply(Spec, "ListItems|Shop|||Construct", "ListItems|Shop|Domain.Page<Domain.Item>|");
        Assert.Empty(direct.Diagnostics);
        var endpoint = Assert.Single(direct.GeneratedSources, s => s.HintName.EndsWith("QueryEndpoint.g.cs")).SourceText.ToString();
        Assert.Contains("TypedResults.Ok<global::Domain.Page<Domain.Item>>(result)", endpoint);
        Assert.Contains("OpenApiMediator.Endpoint.", endpoint);
        Assert.Contains("ListItems\", \"", endpoint);
        Assert.Contains("Produces<global::Domain.Page<Domain.Item>>", endpoint);
        Assert.Contains(direct.GeneratedSources, source => source.SourceText.ToString()
            .Contains("TypeInfoPropertyName = \"OamDomain_002EPage_003CDomain_002EItem_003E\""));
        Assert.DoesNotContain("MapResponseAsync", endpoint);
        Reject(Apply(Spec, "", "ListItems|Shop|Domain.Page()|"), "OAM005");
    }

    [Fact]
    public void Direct_result_only_registers_json_roots_that_reach_the_serializer()
    {
        const string mapping = "ListItems|Shop|Domain.Page|";
        const string root = "JsonSerializable(typeof(long[]))";
        var direct = Apply(Spec, "", mapping);
        Assert.Empty(direct.Diagnostics);
        Assert.DoesNotContain(direct.GeneratedSources, file => file.SourceText.ToString().Contains(root));
        var both = Spec + Spec.Substring(Spec.IndexOf("\n  /items:", StringComparison.Ordinal))
            .Replace("/items:", "/recent:").Replace("ListItems", "RecentItems");
        var shared = Apply(both, "", mapping);
        Assert.Empty(shared.Diagnostics);
        Assert.Contains(shared.GeneratedSources, file => file.SourceText.ToString().Contains(root));
        var custom = Apply(Spec, "ListItems|Shop|||Response", mapping);
        Assert.Empty(custom.Diagnostics);
        Assert.Contains(custom.GeneratedSources, file => file.SourceText.ToString().Contains(root));
    }

    [Fact]
    public void Mapped_graph_keeps_converter_cases_and_explicit_enum_names()
    {
        var spec = Spec.Replace("{type: array, items: {type: integer}}", "{$ref: '#/components/schemas/Envelope'}") +
            "\ncomponents:\n  schemas:\n    Envelope:\n      type: object\n      properties:\n" +
            "        status: {$ref: '#/components/schemas/Status'}\n" +
            "        item: {oneOf: [{type: integer}, {type: string}]}\n" +
            "    Status: {type: string, enum: [New, Ready]}";
        var result = Apply(spec, "", "ListItems|Shop|Domain.Page|");
        Assert.Empty(result.Diagnostics);
        var context = Assert.Single(result.GeneratedSources, f => f.HintName.EndsWith("JsonContext.g.cs")).SourceText.ToString();
        Assert.Contains("JsonSerializable(typeof(long))", context);
        Assert.Contains("JsonSerializable(typeof(string))", context);
        Assert.Contains(".Status), TypeInfoPropertyName", context);
        Assert.DoesNotContain(".Envelope),", context);
        Assert.Contains(result.GeneratedSources, f => f.HintName.EndsWith(".Envelope.g.cs"));
    }

    [Fact]
    public void Status_specific_problems_infer_outcomes_without_operation_settings()
    {
        var spec = OutcomeSpec.Replace("schema: {type: object}",
            "schema: {type: object, required: [status], properties: {status: {type: integer, enum: [409]}}}");
        var result = Apply(spec, "", infer: "true");
        Assert.Empty(result.Diagnostics);
        var source = string.Join("\n", result.GeneratedSources.Select(f => f.SourceText.ToString()));
        Assert.Contains("public union ListItemsResult(", source);
        Assert.Contains("ListItemsConflict", source);
        Assert.DoesNotContain("ListItemsNotFound", source);
        Reject(Apply(spec.Replace("[409]", "[410]"), "", infer: "true"), "OAM106");
    }

    [Fact]
    public void Missing_resource_distinguishes_direct_query_and_bodyless_outcomes()
    {
        var query = Apply(OutcomeSpec, "", infer: "true");
        Assert.Empty(query.Diagnostics);
        Assert.Contains(query.GeneratedSources, f => f.SourceText.ToString().Contains("IQuery<long[]?>"));
        var spec = Spec.Substring(0, Spec.IndexOf("'200'", StringComparison.Ordinal)).Replace("get:", "delete:") +
            "'204': {description: Deleted}\n        '404': {description: Missing}";
        var result = Apply(spec, "", infer: "true");
        Assert.Empty(result.Diagnostics);
        var source = string.Join("\n", result.GeneratedSources.Select(f => f.SourceText.ToString()));
        Assert.Contains("public sealed record ListItemsNoContent;", source);
        Assert.Contains("public sealed record ListItemsNotFound;", source);
        Assert.Contains("Results.NoContent()", source);
    }

    [Theory]
    [InlineData("201", "Created")]
    [InlineData("202", "Accepted")]
    public void Resource_location_and_delay_follow_the_response_contract(string status, string factory)
    {
        var retry = status == "202" ? ", Retry-After: {schema: {type: integer, default: 2}}" : "";
        var spec = Spec.Replace("get:", "post:").Replace("'200'", "'404': {description: Missing, content: {application/problem+json: {schema: {type: object, required: [status], properties: {status: {type: number, enum: [404]}}}}}}\n        '" + status + "'")
            .Replace("description: Items", "description: Items\n          headers: {Location: {schema: {type: string}}" + retry + "}")
            .Replace("{type: array, items: {type: integer}}", "{type: object, required: [id], properties: {id: {type: integer}}}");
        var result = Apply(spec, "", infer: "true");
        Assert.Empty(result.Diagnostics);
        var source = Assert.Single(result.GeneratedSources, f => f.HintName.EndsWith("CommandEndpoint.g.cs")).SourceText.ToString();
        Assert.Contains("TypedResults." + factory, source);
        Assert.Contains("result.Id", source);
        Assert.Contains("Results.NotFound()", source);
        if (status == "202") Assert.Contains("Headers.RetryAfter = \"2\"", source);
    }

    private static readonly string OutcomeSpec = Spec.Replace("'200'",
        "'404': {description: Missing}\n        '409': {description: Conflict, content: {application/problem+json: {schema: {type: object}}}}\n        '200'");

    [Fact]
    public void Only_selected_errors_join_the_success_type()
    {
        var result = Apply(OutcomeSpec, "ListItems|Shop||||||409|Example.Shared", infer: "true");
        Assert.Empty(result.Diagnostics);
        var source = string.Join("\n", result.GeneratedSources.Select(f => f.SourceText.ToString()));
        Assert.Contains("public union ListItemsResult(", source);
        Assert.Contains("global::Example.Shared.ListItemsConflict", source);
        Assert.DoesNotContain("ListItemsNotFound", source);
        Assert.Contains("TypedResults.Ok<long[]>(success)", source);
        var both = Apply(OutcomeSpec, "ListItems|Shop||||||409+404|");
        Assert.Empty(both.Diagnostics);
        Assert.Contains(both.GeneratedSources, f => f.SourceText.ToString().Contains("ListItemsNotFound"));
        var ordinary = Apply(OutcomeSpec, "");
        Assert.Empty(ordinary.Diagnostics);
        Assert.DoesNotContain(ordinary.GeneratedSources, f => f.SourceText.ToString().Contains("ListItemsResult"));
    }

    [Theory]
    [InlineData("400")]
    [InlineData("404+404")]
    [InlineData("404+")]
    [InlineData("200")]
    [InlineData("4XX")]
    public void Outcome_status_must_be_a_distinct_documented_error(string value) =>
        Reject(Apply(OutcomeSpec, "ListItems|Shop||||||" + value + "|"), "OAM106");

    [Fact]
    public void Outcomes_cannot_erase_other_response_requirements()
    {
        const string selected = "ListItems|Shop||||||409|";
        Reject(Apply(OutcomeSpec.Replace("application/problem+json", "application/json"), selected), "OAM106");
        Reject(Apply(OutcomeSpec.Replace("description: Conflict", "description: Conflict, headers: {X-Foo: {schema: {type: string}}}"), selected), "OAM106");
        Reject(Apply(OutcomeSpec, "ListItems|Shop|true|||||409|"), "OAM106");
        Reject(Apply(OutcomeSpec, "ListItems|Shop|||||||Example.Shared"), "OAM106");
        Reject(Apply(OutcomeSpec, selected, "ListItems|Shop|Domain.Page|"), "OAM106");
    }

    [Fact]
    public void Location_on_ok_preserves_the_success_status()
    {
        var spec = Spec.Replace("description: Items", "description: Items\n          headers: {Location: {schema: {type: string}}}");
        var result = Apply(spec, "ListItems|Shop||/items/status|", infer: "true");
        Assert.Empty(result.Diagnostics);
        var endpoint = Assert.Single(result.GeneratedSources, f => f.HintName.EndsWith("QueryEndpoint.g.cs")).SourceText.ToString();
        Assert.Contains("Headers.Location", endpoint);
        Assert.Contains("TypedResults.Ok<long[]>", endpoint);
    }

    [Fact]
    public void Inferred_results_keep_host_json_and_explicit_application_overrides()
    {
        var spec = Spec.Replace("'200'", "'404': {description: Missing}\n        '200'");
        const string settings = "ListItems|Shop|true||";
        var inferred = Apply(spec, settings, infer: "True");
        Assert.Empty(inferred.Diagnostics);
        var query = Assert.Single(inferred.GeneratedSources, f => f.HintName.EndsWith(".ListItemsQuery.g.cs"));
        Assert.Contains("IQuery<long[]?>", query.SourceText.ToString());
        var endpoint = Assert.Single(inferred.GeneratedSources, f => f.HintName.EndsWith("QueryEndpoint.g.cs")).SourceText.ToString();
        Assert.Contains("TypedResults.Ok<long[]>(found)", endpoint);
        Assert.Contains("Results.NotFound()", endpoint);
        var overridden = Apply(spec, settings, "ListItems|Shop|Domain.Page?|", infer: "true");
        Assert.Empty(overridden.Diagnostics);
        Assert.Contains(overridden.GeneratedSources, f => f.SourceText.ToString().Contains("TypedResults.Ok<global::Domain.Page>(found)"));
        var original = Apply(spec, settings);
        Assert.Contains(original.GeneratedSources, f => f.SourceText.ToString().Contains("WireJson.Info<long[]>()"));
        Reject(Apply(spec, settings, infer: "yes"), "OAM005");
    }

    [Fact]
    public void Inference_keeps_accepted_location_and_retry_after()
    {
        var spec = Spec.Replace("'200'", "'202'")
            .Replace("description: Items", "description: Items\n          headers: {Location: {schema: {type: string}}, Retry-After: {schema: {type: integer}}}");
        var result = Apply(spec, "ListItems|Shop||/items/status|||2", infer: "true");
        Assert.Empty(result.Diagnostics);
        var source = Assert.Single(result.GeneratedSources, f => f.HintName.EndsWith("QueryEndpoint.g.cs")).SourceText.ToString();
        Assert.Contains("Headers.RetryAfter = \"2\"", source);
        Assert.Contains("TypedResults.Accepted<long[]>", source);
        Assert.Contains("\"/items\" + \"/status\"", source);
    }

    [Theory]
    [InlineData("        '204': {description: Empty}\n", "")]
    [InlineData("", "          headers: {ETag: {required: true, schema: {type: string}}}\n")]
    public void Inference_does_not_flatten_transport_cases(string status, string header)
    {
        var spec = Spec.Replace("        '200'", status + "        '200'").Replace("          content:", header + "          content:");
        var result = Apply(spec, "", infer: "true");
        Assert.Empty(result.Diagnostics);
        Assert.Contains(result.GeneratedSources, f => f.HintName.EndsWith("Result.g.cs"));
        Assert.DoesNotContain(result.GeneratedSources, f => f.SourceText.ToString().Contains("TypedResults.Ok<"));
    }

    [Theory]
    [InlineData("integer", false)]
    [InlineData("string", true)]
    public void Matching_inferred_message_signatures_coalesce_across_documents(string item, bool conflict)
    {
        var other = Spec.Replace("/items:", "/other:").Replace("ListItems", "ListOther").Replace("type: integer", $"type: {item}");
        var config = new Config("Queries", new()
        {
            ["build_metadata.AdditionalFiles.OamInferApplicationResults"] = "true",
            ["build_metadata.AdditionalFiles.OamMessages"] = "ListItems|||Example.Reads|SharedQuery~ListOther|||Example.Reads|SharedQuery"
        });
        var result = CSharpGeneratorDriver.Create([new OpenApiMediatorGenerator().AsSourceGenerator()],
            [new File(Spec), new File(other, "second-store.yaml")], optionsProvider: config)
            .RunGenerators(Compilation).GetRunResult().Results.Single();
        if (conflict) Assert.Equal("OAM102", Assert.Single(result.Diagnostics).Id);
        else Assert.Empty(result.Diagnostics);
        Assert.Single(result.GeneratedSources, f => f.HintName == "SharedMessage.Example.Reads.SharedQuery.g.cs");
    }

    [Fact]
    public void Shared_application_query_keeps_independent_endpoint_identities()
    {
        var spec = Spec + "\n  /recent:\n    get:\n      operationId: RecentItems\n      responses:\n        '200': {description: Recent}\n";
        const string hooks = "*|Shop|||Construct+Response";
        const string first = "ListItems|Shop|Domain.Item[]|Application.Reads|ReadItemsQuery";
        const string second = "RecentItems|Shop|Domain.Item[]|Application.Reads|ReadItemsQuery";
        var result = Apply(spec, hooks, first + "~" + second);
        Assert.Empty(result.Diagnostics);
        Assert.Single(result.GeneratedSources, file => file.HintName.EndsWith(".ReadItemsQuery.g.cs"));
        var endpoints = result.GeneratedSources.Where(file => file.HintName.EndsWith("QueryEndpoint.g.cs")).ToArray();
        Assert.Equal(2, endpoints.Length);
        Assert.All(endpoints, file => Assert.Contains("global::Application.Reads.ReadItemsQuery CreateMessage", file.SourceText.ToString()));
        Reject(Apply(spec, hooks, first + "~" + second.Replace("Item[]", "Item")), "OAM102");
        Reject(Apply(spec, hooks, first.Replace("ReadItemsQuery", "ReadItemsCommand")), "OAM005");
        var common = Apply(spec, "*|Shop|||Response", first + "~" + second);
        Assert.Empty(common.Diagnostics);
        Assert.Single(common.GeneratedSources, file => file.HintName.EndsWith(".ReadItemsQuery.g.cs"));
        var incompatible = spec.Replace("operationId: RecentItems",
            "operationId: RecentItems\n      parameters: [{in: query, name: skip, schema: {type: integer}}]");
        Reject(Apply(incompatible, "*|Shop|||Response", first + "~" + second), "OAM102");
    }

    private const string Tagged = """
        openapi: 3.0.0
        info: {title: Shop, version: '1'}
        paths:
          /orders:
            post:
              operationId: PlaceOrder
              security: [{}]
              parameters:
                - in: query
                  name: days
                  schema: {type: number, enum: [7, 30], default: 7}
              requestBody:
                required: true
                content:
                  application/json:
                    schema:
                      anyOf:
                        - $ref: '#/components/schemas/Pickup'
                        - $ref: '#/components/schemas/Delivery'
              responses:
                '204': {description: Accepted}
        components:
          schemas:
            Order.Code: {type: string, minLength: 2}
            Pickup:
              type: object
              required: [mode, code]
              properties:
                mode: {type: string, enum: [pickup]}
                code: {allOf: [{$ref: '#/components/schemas/Order.Code'}]}
              additionalProperties: {not: {}}
            Delivery:
              type: object
              required: [mode]
              properties:
                mode: {type: string, enum: [delivery]}
              additionalProperties: {not: {}}
        """;

    [Fact]
    public void Distinct_required_literals_select_closed_cases()
    {
        var result = Generate(Tagged);
        Assert.Empty(result.Diagnostics);
        var text = string.Join("\n", result.GeneratedSources.Select(s => s.SourceText.ToString()));
        Assert.Contains("TryGetProperty(\"mode\"", text);
        Assert.Contains("JsonUnmappedMemberHandling.Disallow", text);
        Assert.Contains("Value7", text);
        Assert.Contains("AllowAnonymous()", text);
        Assert.Contains("Too short.", text);
    }

    [Fact]
    public void Overlapping_required_literals_keep_json_schema_validation()
    {
        var result = Generate(Tagged.Replace("[delivery]", "[pickup]"));
        Assert.Empty(result.Diagnostics);
        Assert.Contains(result.GeneratedSources, s => s.SourceText.ToString().Contains("Json.Schema"));
        Assert.DoesNotContain(result.GeneratedSources, s => s.SourceText.ToString().Contains("public union"));
    }
}
