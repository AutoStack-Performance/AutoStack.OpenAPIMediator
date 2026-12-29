---
name: oam-http
description: Implement or review generated Minimal API endpoints, request validation, authorization, partial messages and typed Mediator response translation.
---

# HTTP binding and dispatch

Read [HTTP generation](../../../docs/product-requirements.md#http-generation) and [Input and extensions](../../../docs/product-requirements.md#input-and-extensions).

Trace one operation through authorization, binding, structural validation, typed dispatch and response translation. Use the actual application host and a recording handler or pipeline behavior when verifying HTTP behavior.

- Prefer direct document or operation `x-roles` for role lists. Test any-role matching, empty overrides, scope requirements and isolation across security alternatives. OAuth2 and OpenID Connect always keep their required scopes. For HTTP, API key and mutual TLS schemes, `x-roles` replaces each nonempty native role list. Each such scheme must supply one of the replacement roles itself. `x-roles: []` clears those role checks. Omitting `x-roles` preserves the native requirement for all listed roles. Keep named policies for custom host rules.
- When the endpoint project references `Microsoft.AspNetCore.Authentication.JwtBearer`, generate `Add{Name}Authentication` for JWT-capable schemes used by enabled operations. Require one named `Action<JwtBearerOptions>` parameter per distinct scheme, sorted by ordinal scheme name. Include OAuth2, OpenID Connect and HTTP bearer with JWT or unspecified format. Leave aliases and custom handlers to the host. A component security scheme with `x-openapi-mediator: { generate: false }` skips registration only. Keep the corresponding endpoint authorization checks. Apply claim defaults before invoking the callbacks and preserve host default scheme selection. Verify callback isolation and an omitted callback in an installed consumer.
- Application tokens are disabled by default. `Add{Name}Authorization` can enable them per document for OAuth2 and OpenID Connect. Only an explicit application identity with no recognized scope claim and a matching nonempty `x-roles` requirement may substitute a role for delegated scopes. A delegated identity must satisfy all declared scopes and any required role on the same authenticated identity. Reject ambiguous or unknown identity types. Preserve independent authentication requirements, additional policies and anonymous alternatives.
- Check effective authorization before mapping. Exercise anonymous, unauthenticated, forbidden and authorized calls. Reject unresolved schemes and contradictory selectors at generation time. Verify scheme-specific scopes and roles, alternative and combined requirements, optional identities and additional host policies. Check named policies through the host policy provider. Leave resource ownership and policy definitions to the consumer.
- Bind inputs on generated endpoint method parameters with explicit wire names and at most one JSON body. Construct plain Mediator records in the endpoint. Verify commands and queries build without ASP.NET Core and that partial members do not affect binding. For a wire-value mismatch, isolate a typed adapter and demonstrate why it is needed.
- For Store security changes, add cases to the operation’s x-security-cases list. Invalid contracts belong in x-invalid-security-cases on the Exchange document. Keep the security case inventory in tests/Specification/audit32.py current.
- Exercise repeated single-valued inputs with identical and differing values. Expect HTTP 400 and zero sends. Cover folded and separate header lines, decoded query keys and valid collection encodings.
- Count dispatches. Invalid inputs should produce zero. For valid requests verify exactly one typed send and the original cancellation token. Distinguish framework binding failures from generated structural errors using original property paths.
- Keep the handler return type as small as the response allows. Verify empty bodies, multiple successful statuses, typed headers, ETag quoting, and JSON null independently. Do not derive missing-resource behavior from nullability.
- Keep realtime interfaces, event mapping and URI construction in consumer partial records. No library dependency may be required to express them.

When reporting failures, identify the first layer with the wrong observable behavior. Correct that layer before changing later expectations.

For advanced features, read [the contract guide](../../../docs/advanced.md). For incremental uploads, check the per-record limit and late failures after dispatch. Buffered validation failures still require zero dispatches. Keep credential validation and outbound callback destinations under host control. Exercise both sides of a webhook with the sample's real HTTP host.
