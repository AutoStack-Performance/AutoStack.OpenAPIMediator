# Run after a Release build on a Windows machine with Visual Studio.
$ErrorActionPreference = 'Stop'
$locator = Join-Path $env:ProgramFiles 'Microsoft Visual Studio/Installer/vswhere.exe'
if (!(Test-Path $locator)) { $locator = Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio/Installer/vswhere.exe' }
$vs = & $locator -prerelease -latest -requires Microsoft.Component.MSBuild -find MSBuild\Current\Bin\MSBuild.exe | Select-Object -First 1
if (!$vs) { throw 'Visual Studio MSBuild was not found.' }
Write-Output $vs
foreach ($name in 'Store.Contracts','Store.Application','Store.Api') {
    $project = "samples/$name/$name.csproj"
    $json = & $vs $project -t:Compile -p:DesignTimeBuild=true -p:BuildingInsideVisualStudio=true -p:SkipCompilerExecution=true -p:ProvideCommandLineArgs=true -p:ShouldUnsetParentConfigurationAndPlatform=false -p:Configuration=Release -getItem:CscCommandLineArgs,None,AdditionalFiles -nologo
    if ($LASTEXITCODE) { throw "Failed design-time build for $name" }
    $items = ($json | ConvertFrom-Json).Items
    $arguments = $items.CscCommandLineArgs.Identity
    foreach ($assembly in 'AutoStack.OpenAPIMediator.Generator','AutoStack.OpenAPIMediator.Analyzers','Microsoft.OpenApi','Microsoft.OpenApi.YamlReader') {
        $paths = @($arguments | Where-Object { $_.StartsWith('/analyzer:') -and $_.EndsWith("\$assembly.dll") })
        if ($paths.Count -ne 1 -or !(Test-Path $paths[0].Substring(10))) { throw "Missing or duplicate $assembly in $name" }
    }
    $sources = @($items.AdditionalFiles | Where-Object { $_.OamMessageSource -eq 'true' })
    if (!$sources.Count -or ($sources | Where-Object { $_.Visible -ne 'false' })) {
        throw "Internal message inputs must be hidden in $name"
    }
    if (!($arguments -match '^/additionalfile:.*[\\/]LiveQuery\.cs"?$')) {
        throw "Hidden message source missing from compiler arguments in $name"
    }
    $contracts = @($arguments | Where-Object { $_ -match '^/additionalfile:.*[\\/]contracts[\\/]' })
    if ($contracts.Count -ne 8) { throw "Unexpected contract inventory in $name ($($contracts.Count))" }
    $links = @($items.None | Where-Object { $_.Link -like 'Generated/*' -or $_.Link -like 'Generated\*' })
    if (!$links.Count -or ($links | Where-Object { !(Test-Path $_.FullPath) })) { throw "Missing generated source links for $name" }
    if ($arguments -match 'generated[\\/]AutoStack.OpenAPIMediator.Generator.*\.g.cs$') { throw "Generated source compiled twice in $name" }
    Write-Output "$name has $($links.Count) generated source links and $($contracts.Count) contract files."
}
