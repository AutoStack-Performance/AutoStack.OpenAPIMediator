# Changelog

## 1.0.0-rc.7 — 2026-12-29

- Reject repeated single-valued parameters with HTTP 400 before dispatch, including folded scalar headers and repeated matrix values. Preserve valid array encodings.
- Reject duplicate JSON properties in JSON parameters, form parts and request bodies. Generated JSON registration applies this setting to the host's HTTP JSON options.
- Match decoded compact query parameter names case-insensitively.

## 1.0.0-rc.6 — 2026-12-21

- Export operation IDs, security schemes, delegated scopes, roles and anonymous access from registered endpoints through generated ASP.NET Core OpenAPI binding metadata.
- Preserve combined schemes, alternative requirements and optional access in the exported contract.
- Skip unrelated C# files during partial message discovery while preserving escaped identifiers.

## 1.0.0-rc.5 — 2026-12-20

- Hide internal C# discovery inputs in Solution Explorer while preserving design-time generation.

- Generate a required host cache callback for queries annotated with OpenApiCacheForUser. Validate the duration during generation.

- Infer message namespaces from handwritten partial records and allow assembly defaults without tag lists.

- Configure schema prefixes, message namespaces, middleware headers and UUID route tags with C# assembly attributes in OpenApiMediator.cs.

- Apply UUID route constraints by OpenAPI tag and discover typed dispatch implementations in deferred endpoint classes.
- Infer Location for related resource operations and vendor JSON responses.

- Infer missing-resource results, status-specific Problem Details cases, 204 outcomes, collection Location URLs and fixed Retry-After values from response schemas when automatic inference is enabled.
- Export tagged anyOf branches, including recursive cases, through ASP.NET Core binding metadata.

- Generate native C# 15 unions for multi-case responses and media choices. Use pattern matching in place of base-record casts. Opt in to typed HTTP errors with `ErrorOutcomes` and share compatible cases with `ResultNamespace`.
- Support Location templates on HTTP 200 and direct byte-array results for bounded binary responses.

- Infer direct JSON application results from the generated response type with the document setting `InferApplicationResults`. Compatible operations can share one message and use host JSON settings without explicit CLR names.

- Generate boolean 204/404 mappings and support nullable JSON creation and acceptance with Location and a fixed Retry-After delay on 202.
- Reuse named objects under annotation-only response wrappers. Preserve required nullable values even if the host omits nulls.
- Restore explicit nullability for untyped OpenAPI 3.0 component properties wrapping a single reference. Supply missing generated enum array item metadata to ApiExplorer.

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
