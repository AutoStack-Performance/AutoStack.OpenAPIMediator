# Compile an actual package consumer at both benchmark sizes in the same directory.
param([Parameter(Mandatory)][string]$Package)
$ErrorActionPreference='Stop'
$pkg = Get-Item -LiteralPath $Package
if ($pkg.Name -notmatch '^AutoStack\.OpenAPIMediator\.([0-9A-Za-z.-]+)\.nupkg$') {throw 'Supply a versioned OpenAPIMediator package'}
$version = $Matches[1]
$work = Join-Path (Get-Location) ('artifacts/scale-' + [guid]::NewGuid().ToString('N').Substring(0,8))
New-Item -ItemType Directory $work | Out-Null
Write-Output $work
Push-Location $work
try {
    @"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OpenApiMediatorGenerate>Models;Queries;Endpoints</OpenApiMediatorGenerate>
    <EmitCompilerGeneratedFiles>true</EmitCompilerGeneratedFiles>
    <OpenApiMediatorValidateHandlers>false</OpenApiMediatorValidateHandlers>
  </PropertyGroup>
  <ItemGroup>
    <FrameworkReference Include="Microsoft.AspNetCore.App" />
    <PackageReference Include="Mediator.Abstractions" />
    <PackageReference Include="AutoStack.OpenAPIMediator" PrivateAssets="all" VersionOverride="VERSION" />
    <OpenApiMediatorDocument Include="scale.yaml" Name="Scale" Namespace="Scale" />
  </ItemGroup>
</Project>
"@.Replace('VERSION',$version) | Set-Content Scale.csproj
    dotnet restore "-p:RestoreAdditionalProjectSources=$($pkg.DirectoryName)" -v:q
    if ($LASTEXITCODE) {throw 'Restore failed'}
    foreach ($count in 500,1000,500) {
        $yaml = @('openapi: 3.1.0', "info: { title: Scale, version: '1' }", 'security: []', 'paths:')
        $yaml += foreach ($i in 1..$count) {
            @"
  /items${i}:
    get:
      operationId: List$i
      parameters:
        - { name: count, in: query, schema: { type: integer, minimum: 1 } }
      responses:
        '200':
          description: Example
          content:
            application/json:
              schema: { type: array, items: { type: string } }
"@
        }
        $yaml | Set-Content scale.yaml
        dotnet build -c Release --no-restore -v:q
        if ($LASTEXITCODE) {throw "Build failed at $count"}
        $folder = 'obj/Release/net11.0/generated/AutoStack.OpenAPIMediator.Generator'
        $snapshots = @(Get-ChildItem $folder -Recurse -Filter '*.g.cs')
        if ($snapshots.Count -ne 2 * $count + 2) {throw "Unexpected inspection file count $($snapshots.Count)"}
        if ($count -eq 1000) {
            $other = 'obj/Release/net11.0/generated/Other.Generator'
            New-Item -ItemType Directory -Force $other | Out-Null
            Set-Content "$other/Keep.g.cs" '// other generator'
            $before = $snapshots[0].LastWriteTimeUtc
            dotnet build -c Release --no-restore -v:q
            if ($LASTEXITCODE -or (Get-Item $snapshots[0].FullName).LastWriteTimeUtc -ne $before) {throw 'No-op build modified snapshots'}
        }
        Write-Output "$($snapshots.Count) inspection files"
        $assembly = [IO.File]::ReadAllBytes((Resolve-Path bin/Release/net11.0/Scale.dll))
        $stream = [IO.MemoryStream]::new($assembly)
        $pe = [System.Reflection.PortableExecutable.PEReader]::new($stream)
        try {
            $metadata = [System.Reflection.Metadata.PEReaderExtensions]::GetMetadataReader($pe)
            $types = foreach ($handle in $metadata.TypeDefinitions) {
                $metadata.GetString($metadata.GetTypeDefinition($handle).Name)
            }
            $queries = @($types -match '^List[0-9]+Query$')
            $endpoints = @($types -match '^List[0-9]+QueryEndpoint$')
            Write-Output "$count operations, $($queries.Count) queries, $($endpoints.Count) endpoints"
            if ($queries.Count -ne $count -or $endpoints.Count -ne $count) {throw 'Incorrect assembly inventory'}
        } finally { $pe.Dispose(); $stream.Dispose() }
    }
    if (!(Test-Path "$other/Keep.g.cs")) {throw 'Another generator was affected'}
} finally { Pop-Location }
