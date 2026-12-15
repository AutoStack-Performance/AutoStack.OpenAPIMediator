# Working on AutoStack.OpenAPIMediator

Read the [product requirements](docs/product-requirements.md) before planning, implementing or reviewing a change. Start with the outcome, the relevant feature section and the [milestone exit evidence](docs/product-requirements.md#delivery-milestones). The PRD records approved intent. Inspect the checkout to establish what actually exists. When a user approves a product change, update the PRD and corresponding guidance together.

## Scope

- Work in this standalone public repository. Use independently authored Store examples. Do not copy private application contracts, code, fixtures, credentials, internal identifiers or workstation paths into public artifacts.
- Keep the public package name `AutoStack.OpenAPIMediator`. Keep `OpenApiMediatorDocument`, `OpenApiMediatorGenerate`, `x-openapi-mediator` and `OAM` stable. Target ASP.NET Core 11 and martinothamar/Mediator. The compiler host and consumer have different framework requirements.
- Prefer typed generated source over runtime interpretation. Preserve application ownership of business rules and partial record extensions. Review changes to generated signatures, wire behavior, diagnostic IDs and configuration as compatibility changes.
- Use the smallest milestone that meets the request. Do not turn a planning, documentation or review request into product implementation. Keep pushes, public releases and NuGet publication within the user's authorization.

## Repository skills

Open the applicable SKILL.md before work in its area. These files also work as plain Markdown for assistants without skill discovery.

| Work | Skill |
|---|---|
| OpenAPI input, schema semantics, extensions and serialization | [oam-contracts](.agents/skills/oam-contracts/SKILL.md) |
| Roslyn caching, emitters, analyzers and cross-assembly discovery | [oam-roslyn](.agents/skills/oam-roslyn/SKILL.md) |
| Minimal APIs, validation, authorization and response translation | [oam-http](.agents/skills/oam-http/SKILL.md) |
| NuGet, MSBuild, CI and clean consumer verification | [oam-package](.agents/skills/oam-package/SKILL.md) |

For changes across layers, trace a single operation from the contract to the consumer and use the relevant skills together. Keep product requirements in the PRD and task-specific techniques in the skills.

## Verification

Match evidence to the change. For documentation check links, examples and consistency. For generator changes compile representative output. For HTTP behavior exercise a real test host. For packaging install the actual archive into clean consumers. Use the [verification matrix](docs/product-requirements.md#acceptance-and-verification) when preparing a release.

Use commands supported by the current checkout. Do not claim planned projects, workflows, tests or releases exist. Report what changed, what was verified, and any remaining gaps. Never edit compiler output as the source of a fix.
