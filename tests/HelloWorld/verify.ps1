# Run from the repository root after a Release build, or supply the packed release archive.
param([string]$Package)
$ErrorActionPreference = 'Stop'
$root = (Get-Location).Path
$work = Join-Path $root ('artifacts/hello-' + [guid]::NewGuid().ToString('N'))
$feed = New-Item -ItemType Directory "$work/feed" -Force
if ($Package) {
    $archive = Copy-Item -LiteralPath $Package -Destination $feed.FullName -PassThru
} else {
    $id = '1.0.0-hello.' + [guid]::NewGuid().ToString('N')
    dotnet pack src/AutoStack.OpenAPIMediator.Package -c Release --no-build -o $feed.FullName "-p:PackageVersion=$id"
    if ($LASTEXITCODE) { throw 'Cannot pack Hello World dependency' }
    $archive = Get-Item "$feed/*.nupkg"
}
if ($archive.Name -cnotmatch '^AutoStack\.OpenAPIMediator\.(\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?)\.nupkg$') { throw 'Unexpected package name' }
$version = $Matches[1]
# No repository project references, build imports, shared package versions or cached generator.
Copy-Item samples/contracts/hello.yaml -Destination (New-Item -ItemType Directory "$work/contracts").FullName
Set-Content "$work/Directory.Build.props" '<Project />'
Set-Content "$work/Directory.Build.targets" '<Project />'
Set-Content "$work/Directory.Packages.props" '<Project />'
Set-Content "$work/NuGet.Config" @"
<configuration>
  <packageSources><clear/><add key="local" value="./feed"/><add key="nuget" value="https://api.nuget.org/v3/index.json"/></packageSources>
  <packageSourceMapping>
    <packageSource key="local"><package pattern="AutoStack.OpenAPIMediator"/></packageSource>
    <packageSource key="nuget"><package pattern="*"/></packageSource>
  </packageSourceMapping>
</configuration>
"@
foreach ($project in 'HelloWorld.Application','HelloWorld.Api') {
    New-Item -ItemType Directory "$work/$project" | Out-Null
    Copy-Item "samples/$project/*.cs" -Destination "$work/$project"
    $xml = Get-Content "samples/$project/$project.csproj" -Raw
    $xml = $xml.Replace('<PropertyGroup>', '<PropertyGroup><TargetFramework>net11.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable>')
    $xml = $xml.Replace('<ItemGroup>', "<ItemGroup><PackageReference Include='AutoStack.OpenAPIMediator' Version='$version' PrivateAssets='all'/>")
    $xml = $xml.Replace('<PackageReference Include="Mediator.', '<PackageReference Version="3.0.2" Include="Mediator.')
    Set-Content "$work/$project/$project.csproj" $xml
}
dotnet build "$work/HelloWorld.Api" -c Release "-p:RestorePackagesPath=$work/cache" -v:q
if ($LASTEXITCODE) { throw 'Clean consumer build failed' }
$installed = Get-Item "$work/cache/autostack.openapimediator/$version/$($archive.Name.ToLowerInvariant())"
if ((Get-FileHash $installed).Hash -ne (Get-FileHash $archive).Hash) { throw 'Restored package mismatch' }
$start = [Diagnostics.ProcessStartInfo]::new('dotnet')
$start.UseShellExecute = $false
$start.CreateNoWindow = $true
$start.WorkingDirectory = "$work/HelloWorld.Api/bin/Release/net11.0"
$start.RedirectStandardOutput = $true
foreach ($arg in 'HelloWorld.Api.dll','--urls','http://127.0.0.1:0','--Logging:LogLevel:Microsoft.Hosting.Lifetime','Information') {
    $start.ArgumentList.Add($arg)
}
$server = [Diagnostics.Process]::Start($start)
try {
    $deadline = [Threading.CancellationTokenSource]::new([TimeSpan]::FromSeconds(45))
    do {
        $line = $server.StandardOutput.ReadLineAsync($deadline.Token).AsTask().GetAwaiter().GetResult()
        if ($null -eq $line) { throw 'Hello World failed to start' }
    } until ($line -match 'Now listening on: (http://127\.0\.0\.1:\d+)')
    $url = $Matches[1]
    $response = Invoke-WebRequest "$url/hello/Ada" -TimeoutSec 10
    if ($response.StatusCode -ne 200 -or ($response.Content | ConvertFrom-Json) -cne 'Hello, Ada!') { throw 'Unexpected greeting' }
    $invalid = Invoke-WebRequest "$url/hello/$('a' * 41)" -SkipHttpErrorCheck -TimeoutSec 10
    if ($invalid.StatusCode -ne 400) { throw 'Expected contract validation failure' }
    Write-Output "Verified $version from the supplied feed, HTTP 200 and 400"
} finally {
    if (!$server.HasExited) { $server.Kill($true); $server.WaitForExit() }
    $server.Dispose()
    $deadline.Dispose()
}
