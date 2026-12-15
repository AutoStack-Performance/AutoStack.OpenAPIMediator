# AutoStack.OpenAPIMediator

A planned Roslyn source generator for .NET 11 Minimal APIs and [Mediator](https://github.com/martinothamar/Mediator). Define an operation in OpenAPI, implement the handler and let the compiler generate the HTTP endpoint, message types, structural validation and registration.

**Project status — design approved.** This repository currently contains the design and contributor guidance. There is no installable release yet.

## Start here

- [Product requirements](docs/product-requirements.md) define the supported OpenAPI subset, public configuration, generated C# and acceptance criteria.
- [Delivery milestones](docs/product-requirements.md#delivery-milestones) describe the implementation sequence. The first deliverable is a locally packed generator that serves one GET and one POST in a clean consumer.
- [Contributor and AI instructions](AGENTS.md) explain the project boundaries and how to select a repository skill.

The sample domain is an independent Store API. All example contracts and test data should be safe to distribute publicly.
