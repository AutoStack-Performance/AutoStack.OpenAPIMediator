using System.Diagnostics;
using System.Reflection.Metadata;
using System.IO.Compression;
using System.Text.Json;
using Xunit;

namespace AutoStack.OpenAPIMediator.Package.Tests;

public sealed class PackageTests
{
    private const string Id = "AutoStack.OpenAPIMediator";
    private static readonly string Version = "1.0.0-local." + Guid.NewGuid().ToString("N");
#if DEBUG
    private const string Build = "Debug";
#else
    private const string Build = "Release";
#endif

    [Fact]
    public async Task Install_and_exercise_the_sample_with_separate_and_combined_contracts()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(root.FullName, Id + ".slnx"))) root = root.Parent!;
        var workspace = Directory.CreateTempSubdirectory("oam-");
        try
        {
            var feed = workspace.CreateSubdirectory("feed").FullName;
            await Run(root.FullName, null, "pack", $"src/{Id}.Package", "--no-build", "--no-restore",
                "-c", Build, "-o", feed, "-p:PackageVersion=" + Version);
            using (var archive = ZipFile.OpenRead(Directory.GetFiles(feed, "*.nupkg").Single()))
            {
                var names = archive.Entries.Select(e => e.FullName).ToArray();
                Assert.Contains($"build/{Id}.targets", names);
                Assert.Contains("LICENSE", names);
                using var readme = new StreamReader(archive.GetEntry("README.md")!.Open());
                Assert.Contains("dotnet add package AutoStack.OpenAPIMediator", readme.ReadToEnd());
                using var notices = new StreamReader(archive.GetEntry("THIRD-PARTY-NOTICES.txt")!.Open());
                var text = notices.ReadToEnd();
                foreach (var dll in names.Where(n => n.EndsWith(".dll") && !Path.GetFileName(n).StartsWith(Id)))
                    Assert.Contains(Path.GetFileNameWithoutExtension(dll) + "/", text);
                using var nuspec = new StreamReader(archive.GetEntry(Id + ".nuspec")!.Open());
                Assert.Contains("<license type=\"expression\">MIT</license>", nuspec.ReadToEnd());
                foreach (var asset in new[] { Id + ".Generator", Id + ".Analyzers", Id + ".Core", "Microsoft.OpenApi", "Microsoft.OpenApi.YamlReader" })
                    Assert.Contains("analyzers/dotnet/cs/" + asset + ".dll", names);
                Assert.DoesNotContain(names, n => n.StartsWith("lib/") || n.Contains("Microsoft.CodeAnalysis"));
            }

            string Local(string file) => Path.Combine(workspace.FullName, file);
            void Copy(string relative)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Local(relative))!);
                File.Copy(Path.Combine(root.FullName, relative), Local(relative));
            }
            foreach (var file in new[] { "Directory.Build.props", "Directory.Packages.props", "global.json",
                "samples/Directory.Build.props", "samples/OpenApiMediator.cs", "docs/store.aspnetcore.json" }) Copy(file);
            foreach (var file in Directory.EnumerateFiles(Path.Combine(root.FullName, "samples/contracts"), "*", SearchOption.AllDirectories))
                Copy(Path.GetRelativePath(root.FullName, file));
            const string suite = "tests/" + Id + ".IntegrationTests";
            foreach (var folder in new[] { "samples/Store.Api", "samples/Store.Contracts", "samples/Store.Application", suite })
            {
                var source = Path.Combine(root.FullName, folder);
                foreach (var file in Directory.GetFiles(source).Where(f => f.EndsWith(".cs") || f.EndsWith(".csproj")))
                    Copy(Path.GetRelativePath(root.FullName, file));
                // Seed an offline source with the exact archives used in the locked restore.
                using var assets = JsonDocument.Parse(File.ReadAllText(Path.Combine(source, "obj/project.assets.json")));
                var caches = assets.RootElement.GetProperty("packageFolders").EnumerateObject().Select(x => x.Name);
                // The SDK records native runtime packs as downloads, outside "libraries".
                foreach (var target in assets.RootElement.GetProperty("project").GetProperty("frameworks").EnumerateObject())
                {
                    if (!target.Value.TryGetProperty("downloadDependencies", out var packs)) continue;
                    foreach (var pack in packs.EnumerateArray())
                    {
                        var id = pack.GetProperty("name").GetString()!.ToLowerInvariant();
                        var version = pack.GetProperty("version").GetString()!.TrimStart('[').Split(',')[0];
                        var archiveName = $"{id}.{version}.nupkg";
                        var destination = Path.Combine(feed, archiveName);
                        if (!File.Exists(destination))
                            File.Copy(caches.Select(c => Path.Combine(c, id, version, archiveName)).First(File.Exists), destination);
                    }
                }
                foreach (var lib in assets.RootElement.GetProperty("libraries").EnumerateObject())
                {
                    if (lib.Value.GetProperty("type").GetString() != "package") continue;
                    var file = lib.Name.ToLowerInvariant().Replace('/', '.') + ".nupkg";
                    if (File.Exists(Path.Combine(feed, file))) continue;
                    var relative = lib.Value.GetProperty("path").GetString()!;
                    File.Copy(caches.Select(c => Path.Combine(c, relative, file)).First(File.Exists), Path.Combine(feed, file));
                }
            }
            File.WriteAllText(Local("NuGet.Config"), """
                <configuration><packageSources><clear/><add key="offline" value="./feed"/></packageSources></configuration>
                """);
            async Task Exercise()
            {
                await Run(workspace.FullName, Local("cache"), "test", suite, "-c", Build,
                    "-p:OamPackageVersion=" + Version, "-p:NuGetAudit=false", "-v:minimal");
                var runtime = Directory.GetFiles(Local($"samples/Store.Api/bin/{Build}/net11.0"), "*.dll");
                Assert.DoesNotContain(runtime, p => p.Contains("Microsoft.OpenApi") || p.Contains("SharpYaml") || p.Contains(Id));
            }
            await Exercise();
            const string contracts = "samples/Store.Contracts";
            var contractsProject = Local(contracts + "/Store.Contracts.csproj");
            File.WriteAllText(contractsProject, File.ReadAllText(contractsProject).Replace("</Project>", """
                  <ItemGroup>
                    <OpenApiMediatorDocument Include="inventory.json" Name="Inventory" Namespace="Inventory" />
                  </ItemGroup>
                </Project>
                """));
            File.WriteAllText(Local(contracts + "/inventory.json"), """
                {
                  "openapi":"3.0.3", "info":{"title":"Inventory","version":"1"}, "security":[],
                  "paths":{"/stock":{"get":{"operationId":"ReadStock","responses":{
                    "200":{"description":"Result","content":{"application/json":{"schema":{
                      "type":"object","properties":{"quantity":{"type":"integer","nullable":true}}
                    }}}}
                  }}}}
                }
                """);
            var spec = Local("samples/contracts/store.openapi.yaml");
            var original = File.ReadAllText(spec);
            // An additional JWT scheme on a live operation must break the old host call.
            var expanded = original.Replace("  securitySchemes:", """
                  securitySchemes:
                    ExtraIssuer: { type: http, scheme: bearer, bearerFormat: JWT }
                """).Replace("security: [{ Partner: [orders, manage] }]",
                    "security: [{ Partner: [orders, manage] }, { ExtraIssuer: [] }]");
            File.WriteAllText(spec, expanded);
            var failure = await Assert.ThrowsAsync<Xunit.Sdk.TrueException>(() =>
                Run(workspace.FullName, Local("cache"), "build", "samples/Store.Api", "--no-restore",
                    "-c", Build, "-p:OamPackageVersion=" + Version));
            Assert.Contains("CS7036", failure.Message);
            Assert.Contains("extraIssuer", failure.Message);
            File.WriteAllText(spec, original);

            var change = """
                  /audit:
                    get:
                      operationId: ReadAudit
                      responses:
                        '200':
                          description: Audit
                          content:
                            application/json:
                              schema: {type: object, properties: {stamp: {type: string}}}
                """;
            async Task CheckAudit(bool expected)
            {
                await Run(workspace.FullName, Local("cache"), "build", contracts, "--no-restore",
                    "-c", Build, "-p:OamPackageVersion=" + Version);
                var snapshots = Local($"{contracts}/obj/{Build}/net11.0/generated/{Id}.Generator");
                Assert.Equal(expected, Directory.EnumerateFiles(snapshots, "*ReadAudit*.g.cs", SearchOption.AllDirectories).Any());
                using var stream = File.OpenRead(Local($"{contracts}/bin/{Build}/net11.0/Store.Contracts.dll"));
                using var assembly = new System.Reflection.PortableExecutable.PEReader(stream);
                var metadata = assembly.GetMetadataReader();
                Assert.Contains(metadata.TypeDefinitions, t =>
                    metadata.GetString(metadata.GetTypeDefinition(t).Namespace) == "Inventory.Models");
                Assert.Equal(expected, metadata.TypeDefinitions.Any(t =>
                    metadata.GetString(metadata.GetTypeDefinition(t).Name).StartsWith("ReadAudit", StringComparison.Ordinal)));
            }
            File.WriteAllText(spec, original.Replace("components:", change + "\ncomponents:"));
            await CheckAudit(true);
            await CheckAudit(true); // An up-to-date build must retain its inspection files.
            File.WriteAllText(spec, original);
            await CheckAudit(false);

            var project = Local("samples/Store.Application/Store.Application.csproj");
            File.WriteAllLines(project, File.ReadAllLines(project).Where(line => !line.Contains("Store.Contracts")));
            // The combined layout owns the handwritten enum alongside the generated models.
            var revision = Local("samples/Store.Application/OrderRevision.cs");
            File.Copy(Local($"{contracts}/OrderRevision.cs"), revision);
            var props = Local("samples/Directory.Build.props");
            File.WriteAllText(props, File.ReadAllText(props).Replace("Commands;Queries", "Models;Commands;Queries")
                .Replace("</Project>", "<PropertyGroup><OpenApiMediatorFormatGeneratedCode>false</OpenApiMediatorFormatGeneratedCode></PropertyGroup></Project>"));
            // Exercise the full managed HTTP suite with deferred mappings in this layout.
            // Restore the normal Native AOT settings for the other layouts.
            var apiProject = Local("samples/Store.Api/Store.Api.csproj");
            var apiContents = File.ReadAllText(apiProject);
            const string native = "<PublishAot>true</PublishAot>";
            Assert.Contains(native, apiContents);
            File.WriteAllText(apiProject, apiContents.Replace(native,
                "<PublishAot>false</PublishAot><OpenApiMediatorDeferEndpoints>true</OpenApiMediatorDeferEndpoints>"));
            await Exercise();
            File.WriteAllText(apiProject, apiContents);

            // Third layout: compile command and query contracts independently of the handlers.
            File.Delete(revision);
            foreach (var kind in new[] { "Commands", "Queries" })
            {
                workspace.CreateSubdirectory($"samples/Store.{kind}");
                string partial = kind == "Queries" ? "<Compile Include=\"../Store.Application/LiveQuery.cs\" />" : "";
                File.WriteAllText(Local($"samples/Store.{kind}/Store.{kind}.csproj"), $$"""
                    <Project Sdk="Microsoft.NET.Sdk">
                      <PropertyGroup><OpenApiMediatorGenerate>{{kind}}</OpenApiMediatorGenerate></PropertyGroup>
                      <ItemGroup>
                        <ProjectReference Include="../Store.Contracts/Store.Contracts.csproj" />
                        <PackageReference Include="Mediator.Abstractions" />
                        {{partial}}
                      </ItemGroup>
                    </Project>
                    """);
            }
            File.WriteAllText(project, File.ReadAllText(project).Replace("<ItemGroup>", """
                <PropertyGroup><OpenApiMediatorEnabled>false</OpenApiMediatorEnabled></PropertyGroup>
                  <ItemGroup>
                    <Compile Remove="LiveQuery.cs" />
                    <Compile Remove="../OpenApiMediator.cs" />
                    <ProjectReference Include="../Store.Queries/Store.Queries.csproj" />
                    <ProjectReference Include="../Store.Commands/Store.Commands.csproj" />
                """));
            var host = Local("samples/Store.Api/Program.cs");
            File.WriteAllText(host, File.ReadAllText(host).Replace("[typeof(GetOrderQuery)]",
                "[typeof(GetOrderQuery), typeof(Store.Commands.CreateOrderCommand), typeof(Orders)]"));
            await Exercise();
        }
        finally { workspace.Delete(recursive: true); }
    }

    private static async Task Run(string cwd, string? cache, params string[] args)
    {
        var info = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = cwd, UseShellExecute = false,
            RedirectStandardOutput = true, RedirectStandardError = true
        };
        info.Environment["MSBUILDDISABLENODEREUSE"] = "1";
        info.Environment["DOTNET_CLI_USE_MSBUILD_SERVER"] = "0";
        foreach (var arg in args) info.ArgumentList.Add(arg);
        info.ArgumentList.Add("-p:UseSharedCompilation=false");
        info.ArgumentList.Add("-m:1");
        if (cache != null) info.Environment["NUGET_PACKAGES"] = cache;
        using var child = Process.Start(info)!;
        var output = child.StandardOutput.ReadToEndAsync();
        var error = child.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(args[0] == "test" ? 12 : 4));
        try { await child.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException) { child.Kill(true); throw; }
        Assert.True(child.ExitCode == 0, await output.WaitAsync(timeout.Token) + await error.WaitAsync(timeout.Token));
    }
}
