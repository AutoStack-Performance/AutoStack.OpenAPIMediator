# Changelog

## 1.0.0-rc.4 — 2026-12-17

- Allow opt-in nullable command results to map missing resources to HTTP 404 and explicit Mediator.Unit results to return HTTP 204.
- Support required UUID and integer path parameters, literal suffixes and a scalar identifier wrapped by a single allOf in configured 201 Location paths.

## 1.0.0-rc.3 — 2026-12-16

### Added

- Allow managed hosts to defer endpoint classes with `OpenApiMediatorDeferEndpoints`. Diagnose conflicts with Native AOT and generated request delegates.
- Allow builds to skip the final whitespace pass with `OpenApiMediatorFormatGeneratedCode=false`. Formatted output remains the default.
- Select `Endpoints;BindingMetadata` to extend ASP.NET Core discovery without embedding a full contract export. Identical terminal response constraints share one method.
- Validate external enum wire values, inherited members, nested generic arguments and constructor selection at compile time.
- Avoid duplicate JSON metadata for wire models replaced by direct application results. Retain explicit enum names and the types required by union converters.
- Configure endpoint names, message namespaces, shared schemas and external types across documents. The generator diagnoses incompatible shared identities.
- Delegate selected request and response headers to middleware while preserving their OpenAPI metadata.
- Use the host's authenticated principal, opt into strict identity checks and require all declared roles on the same identity.
- Customize endpoint registration, message construction, dispatch and results through typed partial methods. Enable 404 mapping for nullable queries and automatic Location headers for created resources per operation.
- Configure validation error handling, unexpected body rejection and route constraints. Export generated metadata alongside ASP.NET Core's independently discovered endpoints.

### Changed

- Handle closed object schemas emitted by TypeSpec, annotated union references, enum constraints and discriminator metadata. See the [configuration guide](docs/configuration.md) for the opt-in conventions.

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
