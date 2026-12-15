# Local release candidate 1.0.0-rc.1

For new versions use the [publishing guide](publishing.md).

This page records the archived RC1 package. See the [post-RC1 quality review](quality-review.md) for current measurements, the typed request migration, third-party notices and the Visual Studio checks.

Verified on December 15, 2026 with SDK 11.0.101 on Windows x64 and in the Microsoft Linux x64 SDK AOT container. This is a local MIT-licensed candidate. No branch, CI run, release or package was published.

## Recorded checks

| Check | Windows | Linux |
| --- | ---: | ---: |
| Core | 64 passed | 64 passed |
| Analyzers | 15 passed | 15 passed |
| Generator | 270 passed | 270 passed |
| Store integration | 787 passed | 787 passed |
| Package and three consumer layouts | 1 passed | 1 passed |
| Native verification suite | 787 passed | 787 passed |
| Successful native HTTP method and path pairs | 121 | 121 |

Each managed run had 1,137 passing tests. The native harness uses the published binary for HTTP traffic and keeps metadata and direct delegate checks in the managed test process. The [package test](../tests/AutoStack.OpenAPIMediator.Package.Tests/PackageTests.cs) uses a unique prerelease version and a new cache, checks the package contents and installs the sample in three layouts. The final Windows RC archive also passed the Store suite in a separate clean cache with its hash verified after restore.

The [specification audits](store-coverage.md#reproduce-verification) passed 847 checks for 3.1 and 120 for 3.2. Both managed exports and the Catalog source passed their pinned document schemas. The [comparison](store-export.md) matched all 121 operations in 3.2. Three methods are absent from the older export.

[Visual Studio design-time verification](../tests/DesignTime/verify.ps1) used Visual Studio 18 Insiders MSBuild on Windows. It checked compiler inputs, dependencies, seven contract files and links to 79 generated files in Store.Contracts, 120 in Store.Application and 136 in Store.Api. This verifies design-time build data. Interactive editor behavior remains unverified.

See the [28 benchmark results and build measurements](performance.md) and [advanced feature boundaries](advanced.md).

## Reproduce locally

Run the [verification workflow](../.github/workflows/verify.yml) commands on each target OS. The Windows design-time check requires Visual Studio. Use the managed transformer script in a checkout where Git lists the sources. The release command after a successful locked Release build is

```sh
dotnet pack src/AutoStack.OpenAPIMediator.Package -c Release --no-build -o artifacts/feed -p:PackageVersion=1.0.0-rc.1
```

The local archive is `artifacts/feed/AutoStack.OpenAPIMediator.1.0.0-rc.1.nupkg`. The adjacent `.sha256` file records the specific archive tested. Repacking may change archive metadata. Keep local build products out of Git and choose a fresh version for a changed artifact.
