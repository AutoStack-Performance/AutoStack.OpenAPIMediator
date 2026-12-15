# Local release quality review

December 15, 2026. Windows x64, SDK 11.0.101. This review covers the local changes after RC1. The Windows Release build completed with no warnings or errors. The test run passed 64 Core, 15 analyzer, 285 generator, 887 Store and one package test (1,252 total, no skips). The package test installs the package in three layouts. No remote CI, public tag or publication was performed.

## Compatibility and upgrade

Use the typed request changes below as migration notes before the stable API freeze. Review generated constructor types, property names and nullability together with serialized names, parameter sources, result records, registration methods and matching OAM diagnostics on future releases.

* Installed the archived RC1 Store consumer into a separate cache. Checked SHA-256 on both restored packages against the source archives. Switched only the package version from `1.0.0-rc.1` to `1.0.0-rc.2.quality.1` and rebuilt in place. All 787 original tests passed on each version. The local upgrade archive SHA-256 was `B27981909C440A707C0FA58354068FDF722311DF247781568DD5B63692389E52`.
* Compared emitted C# for the unchanged RC1 contracts. All 335 existing files remained, two model files appeared and 56 files changed. The changes consisted of 52 endpoint implementations, two schema helpers and two command declarations. Existing handlers in this fixture ignored the bodies, so passing their tests alone could miss the source break.
* **Source break for advanced request schemas.** `MatchAlternativesCommand.Input` and `ValidateManifestCommand.Input` previously had type `JsonElement`. They now use `MatchAlternativesRequest` and `ValidateManifestRequest`. A compile probe returning each input as `JsonElement` passed on RC1 and produced two CS0029 diagnostics after the upgrade. Returning `command.Input.Raw` compiled for both. Prefer typed members where possible. Code constructing the commands directly must provide the corresponding request record. Regenerate contracts, messages and endpoints together. This comparison covers Store and does not establish binary compatibility for every consumer.

## Access control

Reviewed the [authorization selector](../src/AutoStack.OpenAPIMediator.Generator/Emitters/Authorization/AuthorizationEmitter.cs), [scheme evaluation](../src/AutoStack.OpenAPIMediator.Generator/Emitters/Authorization/SchemePolicyEmitter.cs), [JWT registration](../src/AutoStack.OpenAPIMediator.Generator/Emitters/Authorization/AuthenticationEmitter.cs) and [credential readers](../src/AutoStack.OpenAPIMediator.Generator/Emitters/Authorization/CredentialEmitter.cs). The run includes 160 Exchange security cases, 31 application-token cases and 22 invalid contracts rejected before route generation.

* Each required scheme authenticates its own identity. A complete alternative must satisfy the selected role checks and any applicable host policy. The principal used by an endpoint comes from a successful alternative. Explicit anonymous and optional access are meaningful contract choices.
* The machine-token exception requires opt-in by document, an explicit application identity, a permitted role and absent scopes. Missing scopes alone never establish an application identity. The tests include cross-document isolation, ambiguous claim configuration, custom claim types, scopes and role overrides.
* Review changes to `security: []` and `x-roles: []` carefully. The former allows anonymous access. The latter clears role checks while retaining authentication and required scopes. See the [security examples](support.md). The host supplies credential validation, TLS trust and issuer configuration. These tests use local identities and keys.

## Dependencies

Matched all 12 third-party compiler DLLs in the upgrade archive byte for byte against restored dependencies. All 12 declare MIT in NuGet metadata. The earlier package omitted third-party notices. The [notice file](../src/AutoStack.OpenAPIMediator.Package/THIRD-PARTY-NOTICES.txt) now includes upstream licenses and the additional notices distributed by the runtime dependency packages. Source links use the commits declared in the packages. [Package tests](../tests/AutoStack.OpenAPIMediator.Package.Tests/PackageTests.cs) require notices for every bundled external DLL. Refresh them on dependency changes.

`dotnet package list --vulnerable --include-transitive --no-restore` reported no known vulnerable packages across the solution using nuget.org during this review. This is a point-in-time dependency check.

## Incremental generation and scale

Roslyn tests tracked reuse after unrelated edits, regeneration after a policy change, stale output removal on rename, and referenced model changes and removal. The package test exercises contract additions, edits and removal in a consumer build. Benchmark setup checks that one rename changes or adds exactly three outputs.

The [scale check](../tests/Quality/scale.ps1) compiled a package consumer with 500, 1,000 and then 500 operations in one directory. Assembly metadata contained the expected number of queries and endpoints at each step. This fixture disables handler validation to isolate generated compilation. The separate Store run includes real handlers.

**Inspection cleanup verified.** The initial run left 2,002 files after shrinking to 500 operations. The updated package now refreshes its own `.g.cs` snapshots before recompilation. The scale check verifies 1,002, 2,002 and 1,002 files in sequence, preservation on a no-op build, and isolation from another generator. A separate run exercised renaming, design-time builds and disabling and re-enabling generation with a custom output directory.

## Visual Studio

In a disposable .NET 11 consumer using the local package, Visual Studio 18 Insiders completed `model.StockAvail` as `model.StockAvailable` for a generated Widget. Editing the reference to a missing property displayed live CS1061. Redeclaring the generated property in a partial record displayed live OAM307 on the handwritten declaration. Restoring the valid buffer cleared all errors. The checks used the Visual Studio editor and visible Error List without rebuilding between edits.

## Performance and streaming

All 28 [benchmarks](performance.md) completed. At 1,000 operations fresh generation took 1.61 s, cached generation 8.83 ms and a single rename 297 ms. Fresh generation allocated about 397 MiB. The original header case had different authorization work on its two paths. See the [matched header measurements](performance.md#header-investigation) before interpreting the original ratio.

The [streaming exercise](../tests/Quality/Streaming.cs) runs Store on loopback Kestrel with an in-process client. Each of six waves starts 16 complete duplex uploads of 2,048 rows and 16 clients that reset their connection after observing the first streamed response. It verifies every returned row, waits for request cancellation and zero active requests, then checks recovery. The load run verified 196,608 rows, 96 cancellations and a final successful request. After forced collections, managed live memory rose from 6,068,320 bytes after warmup to 6,305,648 bytes after wave six. Peak process working set was 137,744,384 bytes including the clients. These measurements describe a short load run. Long-term retention needs a longer soak.

## Reproduction

Run from the repository root with PowerShell 7 after building the Release solution. Choose a new version for new package contents. The scale script writes a disposable project under `artifacts`. The streaming check and benchmarks are separate from the ordinary test run.

```powershell
dotnet restore --locked-mode
dotnet build -c Release --no-restore
dotnet test -c Release --no-build
dotnet package list --vulnerable --include-transitive --no-restore
$version = '1.0.0-qa.' + [guid]::NewGuid().ToString('N')
dotnet pack src/AutoStack.OpenAPIMediator.Package -c Release --no-build -o artifacts/qa "-p:PackageVersion=$version"
./tests/Quality/scale.ps1 -Package "artifacts/qa/AutoStack.OpenAPIMediator.$version.nupkg"
dotnet run --file tests/Quality/Streaming.cs -c Release
```
