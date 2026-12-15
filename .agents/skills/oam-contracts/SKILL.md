---
name: oam-contracts
description: Design or review OpenAPI input, normalization, references, extensions, schema composition and wire-model semantics for AutoStack.OpenAPIMediator.
---

# OpenAPI contracts

Read [Input and extensions](../../../docs/product-requirements.md#input-and-extensions) and [Wire types and serialization](../../../docs/product-requirements.md#wire-types-and-serialization).

Start from the smallest independent Store operation that exercises the change. Describe valid payloads, rejected payloads and the generated public C# shape. For a difference between 3.0, 3.1 and 3.2, give equivalent examples where possible. Keep the Exchange examples and tests linked through tests/Specification/audit32.py. Use Microsoft's native models directly. Keep generator-specific interpretation local to the feature and preserve diagnostic locations where available.

- Follow references from enabled operations. Retain shared components and distinguish recursive named schemas from unresolvable reference cycles. Resolve overrides by parameter location and wire name.
- Check omission, explicit null, zero or false, and a valid value separately. For reused input and output models, check direction-specific required lists and additional properties.
- For composition, write down what proves a case unique. A discriminator selects a branch but does not establish validity. Use overlapping and no-match fixtures. Test late discriminator placement and numeric strings with web serializer defaults.
- For unsupported semantics, choose the matching OAM diagnostic and point to the source keyword. Never silently drop a constraint. Keep parser input bounded, local and inert.

When changing a public mapping, record the consumer-visible difference and the tests needed for old contracts. Update the PRD only for an accepted change.

Use the Catalog root and reference-only fragments for cross-file cases. Keep all reads inside AdditionalFiles, test replacement and removal, and preserve literal data containing reference-like keys. Check whole-instance constraints against the original JSON instance before dispatch.
