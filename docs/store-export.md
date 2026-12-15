# Comparing Store with ASP.NET Core OpenAPI

[3.2 export](store.aspnetcore.json) · [3.1 export](store.aspnetcore-3.1.json) · [Comparison](store.openapi-diff.json)

The Store contract set defines 132 generated operations, including a streamed file download. The 3.2 export describes all 132 mapped method and path pairs, including a webhook receiver. The partner upload and TRACE demonstration remain excluded. The smaller 3.1 export cannot express QUERY, PURGE or REPORT. It uses the framework's inferred descriptions for Exchange because Exchange requires 3.2 parameter and media formats.

## Compile-time documents

Set `OpenApiMediatorGenerate` to `Endpoints;StaticOpenApi`. Each root has a generated UTF-8 document and an optional endpoint. In Store, run the Development profile and open `/openapi/Store.json`, `/openapi/Warehouse.json`, `/openapi/Catalog.json` or `/openapi/Exchange.json`. The documents preserve the individual input versions, apply route prefixes, include local receivers and omit opted-out paths. Components and examples remain public in the compiled document. Use `app.MapStoreOpenApi("/spec.json")` to customize the route or read `StoreStaticOpenApi.Document` directly. This path requires no runtime OpenAPI package. The combined ASP.NET Core comparison below remains an independent check.

## Configuration

Reference `Microsoft.AspNetCore.OpenApi` 11.0.1 in a managed host, select `Endpoints;OpenApi` in `OpenApiMediatorGenerate` and register each contract in the host.

```csharp
builder.Services.AddOpenApi(options =>
{
    options.WithStoreContract().WithWarehouseContract()
        .WithCatalogContract().WithExchangeContract();
});
```

The operation transformer reads registration metadata. The document transformer matches generated or manually named operations by ID, applies inherited security and roles, and merges components. Registration names qualify component keys so separate documents can define a type with the same name. Security schemes retain their authentication names. Use a consistent scheme definition across documents. Document-level server addresses, titles and versions belong to the host.

The example removes unreachable framework DTO schemas in a final, sample-specific transformer. This managed path reads generated contract metadata and depends on Microsoft.OpenApi. Leave `OpenApi` off in native hosts. The generator only reads the supplied build inputs. Treat source examples, extensions and components as public when enabling export.

## Reproduction

From the repository root with PowerShell 7 and the Python dependencies in `tests/Specification/requirements.txt` installed, run

```powershell
./tests/Specification/export-store.ps1
python -B tests/Specification/compare-store.py
```

The script builds a disposable managed copy with request delegate generation enabled. It fetches both documents from Kestrel and writes the snapshots. The comparison checks routes, operation descriptions, effective security, role overrides, parameters, request and response content, streaming item schemas, examples, links, headers and selected schema constraints. It resolves aliases and normalizes component prefixes, defaults, 3.0 exclusive bounds, read/write projections and equivalent boolean schemas. Root-level differences are reported separately. This is a semantic check of those fields, not a byte-equivalence test.

The report includes 77 parameters, 38 request bodies, 190 response entries, 19 response headers and 73 secured operations. The comparison fails on operation drift, empty schema components or missing and unexpected routes. Source files remain authoritative for details that have no combined representation.
