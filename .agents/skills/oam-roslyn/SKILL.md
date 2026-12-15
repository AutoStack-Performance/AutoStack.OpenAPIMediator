---
name: oam-roslyn
description: Implement or review Roslyn incremental generation, deterministic C# output, compiler diagnostics and Mediator discovery across assemblies.
---

# Roslyn generation

Read [Compiler and package architecture](../../../docs/product-requirements.md#compiler-and-package-architecture) and [Consumer contract](../../../docs/product-requirements.md#consumer-contract).

Identify the owning compilation before editing an emitter. Models and result cases belong to Models, messages to Commands or Queries, and binding helpers and registration to Endpoints. The host sees compiled messages and handlers. Verify discovery through actual project references rather than a simulated second pass over the same compilation.

- Route text and metadata through Roslyn inputs. Keep mutable parser objects out of incremental outputs. Use immutable values with structural collection equality and explicit dependent facts. Avoid joining the complete compilation to every document.
- Treat source spans as diagnostic data. Track a whitespace-only edit, an unrelated handler edit, one changed operation, a shared schema change and removal. Inspect tracked step reasons as well as emitted source. Identical text alone does not prove caching.
- Scope hint names by document and symbol. Escape literals, XML text and identifiers separately. Compile with real consumer framework references, nullable enabled and warning checks. Snapshots alone cannot verify generated C#.
- Emit input diagnostics during generation. Use a completed-compilation analyzer for handwritten code. Compare exact constructed Mediator symbols, respect inherited and partial implementations, and suppress cascading checks on invalid operations.

For a diagnostic change, include the ID, source location, failing example and smallest correction. Preserve published IDs.
