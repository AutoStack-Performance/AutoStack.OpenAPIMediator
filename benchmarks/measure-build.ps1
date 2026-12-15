# Compare generation with compiling the same C# as ordinary source.
$ErrorActionPreference = 'Stop'
$workspace = Join-Path (Get-Location) ('artifacts/build-' + [guid]::NewGuid().ToString('N').Substring(0,8))
$files = git ls-files --cached --others --exclude-standard -- global.json Directory.Build.props Directory.Packages.props NuGet.Config docs/store.aspnetcore.json samples src README.md LICENSE
if ($LASTEXITCODE) { throw 'Cannot enumerate sources.' }
foreach ($file in $files) {
    if ($file -match '(^|/)(bin|obj|\.\.)(/|$)' -or [IO.Path]::IsPathRooted($file)) {throw "Unexpected file $file"}
    $target = Join-Path $workspace $file
    [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target)) | Out-Null
    Copy-Item -LiteralPath $file -Destination $target
}
Push-Location $workspace
try {
    dotnet restore samples/Store.Api --locked-mode -v:q
    if ($LASTEXITCODE) { throw 'Restore failed.' }
    dotnet build samples/Store.Api --no-restore -c Release -v:q
    if ($LASTEXITCODE) { throw 'Warmup failed.' }
    foreach ($project in 'Store.Contracts','Store.Application','Store.Api') {
        $source = "samples/$project/obj/Release/net11.0/generated/AutoStack.OpenAPIMediator.Generator"
        if (!(Test-Path $source)) {throw "No generated files in $source"}
        $frozen = "snapshots/$project"
        New-Item -ItemType Directory -Path $frozen -Force | Out-Null
        Get-ChildItem $source -Recurse -Filter '*.cs' | Copy-Item -Destination $frozen
        $path = Join-Path $workspace "samples/$project/$project.csproj"
        $content = [IO.File]::ReadAllText($path).Replace('</Project>', '  <ItemGroup Condition="''$(OpenApiMediatorEnabled)'' == ''false''"><Compile Include="../../snapshots/$(MSBuildProjectName)/*.cs" /></ItemGroup></Project>')
        [IO.File]::WriteAllText($path,$content)
    }
    foreach ($mode in 'true','false','false','true','true','false') {
        $timer = [Diagnostics.Stopwatch]::StartNew()
        dotnet build samples/Store.Api -c Release --no-restore -t:Rebuild "-p:OpenApiMediatorEnabled=$mode" -v:q *> "build-$mode.log"
        if ($LASTEXITCODE) { Get-Content "build-$mode.log" -First 6; throw 'Measurement failed.' }
        Write-Output "Generation=$mode $([Math]::Round($timer.Elapsed.TotalSeconds, 3)) seconds"
    }
}
finally { Pop-Location }
