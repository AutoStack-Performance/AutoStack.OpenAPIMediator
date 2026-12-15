# Changelog

## 1.0.0-rc.2 — 2026-12-15

### Added

- OpenAPI 3.0, 3.1 and 3.2 YAML and JSON inputs with declared local references.
- Generated Minimal API endpoints, typed Mediator commands and queries, validation, authorization, file transfer and streaming.
- Static documents for Native AOT, optional managed OpenAPI export and compile-time diagnostics.
- Hello World and Store samples, a [configuration reference](docs/configuration.md) and a [diagnostic catalog](docs/diagnostics.md).

### Changed

- Complex request alternatives and tuples now expose typed projections. Read Input.Raw for the original JSON.
- Generated inspection files refresh when operations are removed. Query checks use a single lookup and response header validation scans a span.

## Versioning

RC2 is the first public release candidate. RC1 was a local development build. Tags use `vMAJOR.MINOR.PATCH` and prereleases use `vMAJOR.MINOR.PATCH-rc.N`, `-beta.N` or `-alpha.N`. The package version omits the leading v.

After 1.0, use a major version for incompatible public changes, minor for compatible features and patch for compatible fixes. Treat generated names, constructor signatures, interfaces, serialization, validation, HTTP behavior, registration methods, diagnostics, MSBuild options and extensions as public surfaces. Document migration steps for breaking changes. Prereleases can change before stability. Never reuse a published version.
