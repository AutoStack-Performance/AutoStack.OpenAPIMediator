# Run from the repository root with PowerShell 7. Only the disposable copy takes a runtime OpenAPI dependency.
$ErrorActionPreference = 'Stop'
$root = (Get-Location).Path
if (!(Test-Path 'samples/Store.Api/Program.cs')) { throw 'Run from the repository root.' }
$dest = Join-Path $root ('artifacts/openapi-' + [Guid]::NewGuid().ToString('N').Substring(0,8))
$paths = git ls-files --cached --others --exclude-standard -- global.json Directory.Build.props Directory.Packages.props NuGet.Config README.md docs/store.aspnetcore.json samples src
if ($LASTEXITCODE) { throw 'Could not enumerate sources.' }
foreach ($path in $paths) {
    if ($path -match '(^|/)(bin|obj|\.\.)/' -or [IO.Path]::IsPathRooted($path)) { throw "Unexpected path $path" }
    $target = Join-Path $dest $path
    [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target)) | Out-Null
    Copy-Item -LiteralPath $path -Destination $target
}
Write-Output "Generating from $dest"
function Replace-StoreSource([string]$file, [string]$before, [string]$after) {
    $path = Join-Path $dest $file
    $content = [IO.File]::ReadAllText($path)
    if (!$content.Contains($before)) { throw "Missing $before in $file" }
    [IO.File]::WriteAllText($path, $content.Replace($before, $after))
}
Replace-StoreSource 'samples/Store.Api/Store.Api.csproj' '</Project>' @"
  <ItemGroup>
    <PackageReference Include="Microsoft.AspNetCore.OpenApi" VersionOverride="11.0.1" />
  </ItemGroup>
</Project>
"@
# The optional reflection-based exporter only runs in the disposable managed copy.
Replace-StoreSource 'samples/Store.Api/Store.Api.csproj' '<PublishAot>true</PublishAot>' '<EnableRequestDelegateGenerator>true</EnableRequestDelegateGenerator><DefineConstants>$(DefineConstants);STORE_EXPORT</DefineConstants>'
Replace-StoreSource 'samples/Directory.Build.props' '>Endpoints;StaticOpenApi</OpenApiMediatorGenerate>' '>Endpoints;OpenApi</OpenApiMediatorGenerate>'
$program = 'samples/Store.Api/Program.cs'
Replace-StoreSource $program 'builder.Services.AddSingleton<Orders>();' @"
builder.Services.AddOpenApi(options =>
        {
            if (builder.Configuration["Export31"] == "true")
                options.OpenApiVersion = Microsoft.OpenApi.OpenApiSpecVersion.OpenApi3_1;
            options.WithStoreContract().WithWarehouseContract().WithCatalogContract();
            if (options.OpenApiVersion == Microsoft.OpenApi.OpenApiSpecVersion.OpenApi3_2) options.WithExchangeContract();
            options.AddDocumentTransformer((document, context, token) =>
            {
                StoreExport.RemoveUnusedSchemas(document);
                return Task.CompletedTask;
            });
        });
        builder.Services.AddSingleton<Orders>();
"@
Replace-StoreSource $program 'app.Run();' @"
app.MapOpenApi().ExcludeFromDescription();
app.Urls.Clear();
app.Urls.Add("http://127.0.0.1:0");
await app.StartAsync();
try
{
    using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
    using var request = new HttpRequestMessage(HttpMethod.Get, "/openapi/v1.json");
    request.Headers.Host = "localhost";
    using var response = await client.SendAsync(request);
    response.EnsureSuccessStatusCode();
    var bytes = await response.Content.ReadAsByteArrayAsync();
    using var json = System.Text.Json.JsonDocument.Parse(bytes);
    Console.WriteLine($"OpenAPI {json.RootElement.GetProperty("openapi")} from ASP.NET Core");
    await File.WriteAllBytesAsync("store.aspnetcore.json", bytes);
}
finally
{
    await app.StopAsync();
    await app.DisposeAsync();
}
"@
Push-Location (Join-Path $dest 'samples/Store.Api')
try {
    dotnet run -c Release --no-launch-profile -- --environment Development --Logging:LogLevel:Default Warning
    if ($LASTEXITCODE) { throw 'Store export failed.' }
    Copy-Item -LiteralPath 'store.aspnetcore.json' -Destination (Join-Path $root 'docs/store.aspnetcore.json')
    dotnet run -c Release --no-build --no-launch-profile -- --environment Development --Logging:LogLevel:Default Warning --Export31 true
    if ($LASTEXITCODE) { throw 'Store 3.1 export failed.' }
    Copy-Item -LiteralPath 'store.aspnetcore.json' -Destination (Join-Path $root 'docs/store.aspnetcore-3.1.json')
} finally { Pop-Location }
