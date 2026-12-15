# Contributing

Start with the [five-minute sample](docs/getting-started.md). Use the SDK in [global.json](global.json). Keep pull requests focused and include a minimal synthetic contract. Remove tokens, customer data, machine paths and private URLs from examples and logs.

## Verify a change

```sh
dotnet restore --locked-mode
dotnet build -c Release --no-restore
dotnet test -c Release --no-build
pwsh -File tests/HelloWorld/verify.ps1
```

For a generator change, test a successful contract and the failure mode. Check the resulting public signatures and diagnostics. HTTP changes should exercise Store, including rejected input and dispatch counts. Update [coverage](docs/store-coverage.md), [configuration](docs/configuration.md), [diagnostics](docs/diagnostics.md) and the [changelog](CHANGELOG.md) where relevant. Use the [verification workflow](.github/workflows/verify.yml) for platform-specific gates.

For dependency changes, update lock files and verify the bundled compiler notices. Never commit build output, local feeds or credentials. Include the checks run and any gaps in the pull request. Report suspected security issues privately to the maintainers. Keep exploit details out of public issue reports.
