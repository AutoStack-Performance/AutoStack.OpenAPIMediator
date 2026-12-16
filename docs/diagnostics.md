# Diagnostic reference

Start with the first error at the contract or the handwritten symbol. A failed contract can cause missing-type errors in another project. Rebuild the application before the host. All entries are errors except **OAM113** and **OAM209**, which are informational.

## Documents and projects

| Code | Cause or example | Resolution |
| --- | --- | --- |
| OAM001 | The reader cannot load the document, for example malformed YAML. | Fix the reported syntax or required OpenAPI field. Check the file extension and encoding. |
| OAM002 | Unsupported OpenAPI version. | Use an OpenAPI 3.0.x, 3.1.x or 3.2.x document. |
| OAM003 | A local target such as `#/components/schemas/Order` is missing. | Match case and escape JSON Pointer segments correctly. |
| OAM004 | An external reference cannot be bundled, for example an undeclared file or URL. | Use a relative path to an input declared via OpenApiMediatorReference in every generating project. |
| OAM005 | Invalid C# identity or malformed extension value, such as `kind: read`. | Set Name and Namespace to valid identifiers and use the [documented types and options](configuration.md). |
| OAM006 | Unknown option in x-openapi-mediator. | Check spelling and placement. Put x-roles alongside the extension. |
| OAM007 | Two document roots share a generated name. | Give each root a distinct Name and check for duplicate includes. |
| OAM008 | Missing or incompatible output flags. | Specify outputs and include Endpoints with OpenApi or StaticOpenApi. |
| OAM009 | Variable, conflicting or invalid server paths. | Choose one literal RoutePrefix such as `/v1` or `/` for the root. |

## Operations

| Code | Cause or example | Resolution |
| --- | --- | --- |
| OAM100 | An operation lacks operationId. | Add a stable ID such as SayHello. |
| OAM101 | Duplicate operationId. | Give each operation its own ID across the input set. |
| OAM102 | Two IDs produce the same message after normalization. | Give one operation a distinct extension name. |
| OAM103 | Duplicate normalized method and route, such as GET /a/{x} and GET /a/{y}. | Consolidate operations or change the route or prefix. |
| OAM104 | Invalid binding, unsupported parameter style or misplaced webhook route. | Match path placeholders, choose a supported style for the parameter location and reserve route for webhook receivers. |
| OAM105 | Unsupported body or media combination, such as stream upload on ordinary JSON. | Check the content schemas and use stream only with sequence media. |
| OAM106 | Invalid response representation or reserved header, such as Content-Length. | Let the HTTP host set transport headers and declare a supported response shape. |
| OAM107 | Authentication intent is missing or a scheme is undefined. | Define the scheme and requirement, select authorization, or explicitly use `security: []` for an intentionally public operation. |
| OAM108 | Contradictory selectors or invalid roles. | Remove conflicts such as anonymous access with required roles. Supply an array of distinct nonblank names. |
| OAM109 | No usable success response. | Declare a supported 2xx response with a description and the intended content or an empty 204. |
| OAM110 | A default conflicts with its schema or cannot be represented. | Correct the default type, enum value and bounds or remove it. |
| OAM111 | Parameters map to the same member or collide with the body member Input. | Give the parameters unique generated names by changing the colliding wire names. |
| OAM112 | The HTTP method is unsupported for this version. | Use a supported verb or declare custom operations in the 3.2 form. |
| OAM113 | The operation has `generate: false`. | No action for a manual route. Remove the opt-out to generate it. |

## Schemas

| Code | Cause or example | Resolution |
| --- | --- | --- |
| OAM200 | A schema lacks a usable type or array items, or an external CLR type conflicts with its schema. | Describe the complete shape. Check the mapped type's accessibility, constructor, member names, nullability and enum literals. |
| OAM201 | Generated types, files or members collide. | Rename the affected schema with the name option or disambiguate conflicting properties. |
| OAM202 | Incompatible allOf constituents. | Combine compatible object properties and resolve conflicting definitions. |
| OAM203 | A union lacks usable, distinguishable cases. | Supply an explicit discriminator for ambiguous object cases or use distinct supported alternatives. |
| OAM204 | Invalid discriminator or case mapping. | Use one set of alternatives and map each tag to the correct declared type. |
| OAM205 | Enum labels collapse to one C# member or match the type name. | Choose distinct labels or rename the containing type. |
| OAM206 | Contradictory bounds, unsupported numeric range or invalid constraint. | Correct the indicated limit, pattern or precision. |
| OAM207 | Invalid reference cycle, such as a collection alias referring to itself. | Break the alias cycle with a named object and recurse through a property. |
| OAM208 | A property is both readOnly and writeOnly. | Select a single direction or use separate request and response schemas. |
| OAM209 | Unknown string format retained as an annotation. | Use a [supported format](support.md) or enforce the custom rule in application code. |
| OAM210 | Unsupported schema keyword, invalid XML mapping or unresolved dynamic resource. | Check the indicated keyword, node kind, vocabulary URI, declared resources and anchor names. |

## C# analyzer

| Code | Cause or example | Resolution |
| --- | --- | --- |
| OAM300 | Mediator contracts are missing. | Reference Mediator.Abstractions and check the host's project references. |
| OAM301 | The endpoint assembly lacks ASP.NET Core. | Use Microsoft.NET.Sdk.Web or reference Microsoft.AspNetCore.App in the host. |
| OAM302 | Unsupported target framework or language version. | Use net11.0 and C# 15 with a compatible SDK. |
| OAM303 | Command handler missing. | Implement the expected command handler in an assembly visible to the host, including the stream variant when appropriate. |
| OAM304 | Query handler missing. | Implement the matching query or stream query handler and reference its assembly. |
| OAM305 | More than one handler matches a message. | Retain one concrete implementation and move shared behavior into the pipeline. |
| OAM306 | Handler result type differs from the generated contract. | Match the generated result, including Unit, typed response records or stream element type. |
| OAM307 | A partial declaration conflicts with a generated record. | Use a partial record without another primary constructor or repeated generated properties. |
| OAM308 | Messages and endpoints share a compilation. | Generate messages in a referenced class library and endpoints in the web host. |
| OAM309 | The host cannot resolve a generated message. | Check the application reference, selected Commands or Queries flags, document name and namespace. |

For example, OAM304 for SayHelloQuery is resolved by the [sample handler](../samples/HelloWorld.Application/SayHelloHandler.cs). The [host](../samples/HelloWorld.Api/Program.cs) registers the assembly. See the [generator](../src/AutoStack.OpenAPIMediator.Generator/) and [analyzer](../src/AutoStack.OpenAPIMediator.Analyzers/) for the implementation.
