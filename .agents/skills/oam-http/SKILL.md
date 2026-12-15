---
name: oam-http
description: Implement or review generated Minimal API endpoints, request validation, authorization, partial messages and typed Mediator response translation.
---

# HTTP binding and dispatch

Read [HTTP generation](../../../docs/product-requirements.md#http-generation) and [Input and extensions](../../../docs/product-requirements.md#input-and-extensions).

Trace one operation through authorization, binding, structural validation, typed dispatch and response translation. Use the actual application host and a recording handler or pipeline behavior when verifying HTTP behavior.

- Check effective authorization before mapping. Exercise anonymous, unauthenticated, forbidden and authorized calls. Reject unresolved policies at generation time. Leave resource ownership and policy definitions to the consumer.
- Prefer one AsParameters message with explicit original names and at most one JSON body. Test native binding with computed partial members. For a wire-value mismatch, isolate a typed adapter and demonstrate why it is needed.
- Count dispatches. Invalid inputs should produce zero. For valid requests verify exactly one typed send and the original cancellation token. Distinguish framework binding failures from generated structural errors using original property paths.
- Keep the handler return type as small as the response allows. Verify empty bodies, multiple successful statuses, typed headers, ETag quoting, and JSON null independently. Do not derive missing-resource behavior from nullability.
- Keep realtime interfaces, event mapping and URI construction in consumer partial records. No library dependency may be required to express them.

When reporting failures, identify the first layer with the wrong observable behavior. Correct that layer before changing later expectations.
