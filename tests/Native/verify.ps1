# Run from the repository root after locked restore and a Release build.
$ErrorActionPreference = 'Stop'
$previous = $env:OAM_NATIVE_STORE
$previousTrace = $env:OAM_NATIVE_TRACE
$folder = Join-Path (Get-Location) 'artifacts/native'
$binary = if ($IsWindows) { 'Store.Api.exe' } else { 'Store.Api' }
try {
    dotnet publish samples/Store.Api -c Release --no-restore -o $folder
    if ($LASTEXITCODE) { throw 'Native Store publish failed.' }
    $env:OAM_NATIVE_STORE = (Resolve-Path (Join-Path $folder $binary)).Path
    $env:OAM_NATIVE_TRACE = Join-Path $folder 'requests.txt'
    [IO.File]::WriteAllText($env:OAM_NATIVE_TRACE, '')
    dotnet test tests/AutoStack.OpenAPIMediator.IntegrationTests -c Release --no-build --logger trx --results-directory artifacts/native-results
    if ($LASTEXITCODE) { throw 'Native Store integration tests failed.' }

    # Verify actual successful requests, independent of managed metadata tests.
    $routes = (Get-Content docs/store.aspnetcore.json -Raw | ConvertFrom-Json -AsHashtable).paths
    $requests = Get-Content $env:OAM_NATIVE_TRACE
    $covered = 0
    foreach ($path in $routes.Keys) {
        $item = $routes[$path]
        $verbs = @($item.Keys | Where-Object { $_ -match '^(get|post|head|delete|put|patch|options|trace|query)$' })
        if ($item.Contains('additionalOperations')) { $verbs += $item.additionalOperations.Keys }
        $pattern = ($path.Split('/') | ForEach-Object {
            if ($_ -match '^\{[^}]+\}$') { '[^/]+' } else { [regex]::Escape($_) }
        }) -join '/'
        foreach ($verb in $verbs) {
            if (!($requests -match "^$verb $pattern$")) { throw "No successful native request for $verb $path" }
            $covered++
        }
    }
    if ($covered -ne 132) { throw "Unexpected Store route count $covered" }
    Write-Output "Native Store served $covered method and path pairs."
}
finally {
    $env:OAM_NATIVE_STORE = $previous
    $env:OAM_NATIVE_TRACE = $previousTrace
}
