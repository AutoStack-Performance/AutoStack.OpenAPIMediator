---
name: oam-package
description: Build or review the analyzer NuGet package, MSBuild integration, CI and clean consumer verification for AutoStack.OpenAPIMediator.
---

# Package verification

Read [Distribution and compatibility](../../../docs/product-requirements.md#distribution-and-compatibility) and [Acceptance and verification](../../../docs/product-requirements.md#acceptance-and-verification).

Use the repository's actual SDK pin, project paths and documented build commands when present. Distinguish foundational work from release readiness. A generator project reference can hide packaging errors.

1. Pack a unique local version into an isolated feed. Inspect the archive for compiler dependency closure, build assets and absence of bundled Roslyn host binaries. Ensure no local paths or secrets appear in the package.
2. Restore clean consumers with a fresh package cache. Confirm the package came from the local feed. Add no project references to implementation code. Cover compact and layered layouts with actual Mediator generation in the host.
3. Inspect the consumer's analyzer inputs and compiler-visible item metadata. Verify multiple documents and semicolon-separated output flags survive MSBuild transport. Build, run a request, edit one contract in the fixture, rebuild and then remove an operation. Check for stale sources.
4. Inspect runtime dependencies separately from compiler assets. A clean build with parser libraries copied into the application is a packaging failure. Check analyzer loading diagnostics and design-time behavior independently.
5. Run tests/Native/verify.ps1 after a locked Release build. Verify the executable serves the native HTTP matrix. Seed downloadDependencies as well as ordinary packages in the clean consumer feed.
6. Record package version, SDK, operating system, consumer layouts, observed failures and verification gaps. Separate local results from remote CI. Keep publication and repository pushes outside this workflow unless explicitly requested.

Verify the MIT license and bundled compiler notices against the resolved dependency graph. Rebuild the managed export with tests/Specification/export-store.ps1 and compare both documents with tests/Specification/compare-store.py. Keep native test execution separate from managed contract export.
