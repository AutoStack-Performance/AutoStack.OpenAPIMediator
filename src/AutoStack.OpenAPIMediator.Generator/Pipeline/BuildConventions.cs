namespace AutoStack.OpenAPIMediator.Generator.Pipeline;

// Keep the compiler input equatable. Decode the MSBuild item metadata once per changed document.
internal sealed class BuildConventions(Input input)
{
    private readonly string[][] requests = Rows(input.RequestHeaders);
    private readonly string[][] responses = Rows(input.ResponseHeaders);
    private readonly string[][] uuidRouteTags = Rows(input.UuidRouteTags);
    private readonly string[][] namespaces = Rows(input.Namespaces);
    private readonly ILookup<string, string[]> partials = input.Partials.Split(['\n'], StringSplitOptions.RemoveEmptyEntries)
        .Select(row => row.Split('|')).ToLookup(row => row[0], StringComparer.Ordinal);
    private readonly string[][] operations = Rows(input.Operations);
    private readonly string[][] messages = input.Messages.Split(['~'], StringSplitOptions.RemoveEmptyEntries)
        .Select(r => r.Split('|').Select(field => field.Trim()).ToArray()).ToArray();
    private readonly string[][] schemas = Rows(input.Schemas);
    private readonly string[][] types = input.Types.Split(['~'], StringSplitOptions.RemoveEmptyEntries)
        .Select(r => r.Split('|').Select(f => f.Trim()).ToArray()).ToArray();

    private static string[][] Rows(string value) => value.Split([','], StringSplitOptions.RemoveEmptyEntries)
        .Select(row => row.Split('|').Select(field => field.Trim()).ToArray()).ToArray();

    internal bool InferApplicationResults => string.Equals(input.InferApplicationResults, "true", StringComparison.OrdinalIgnoreCase);

    internal void Validate()
    {
        if (input.InferApplicationResults.Length != 0 && !bool.TryParse(input.InferApplicationResults, out _))
            throw new ContractError(5, "InferApplicationResults must be true or false.");
        if (input.RejectUnexpectedBody.Length != 0 && !bool.TryParse(input.RejectUnexpectedBody, out _))
            throw new ContractError(5, "RejectUnexpectedBody must be true or false.");
        foreach (var row in types)
            if (row.Length != 3 || row[0].Length == 0 || !ExternalModel.Valid(row[1]))
                throw new ContractError(5, $"Invalid CLR type mapping for '{row[0]}'. Use fully qualified names.");
        foreach (var row in schemas)
            if (row.Length != 3 || row[0].Length == 0 || row[1].Split('.').Any(part =>
                !SyntaxFacts.IsValidIdentifier(part) || SyntaxFacts.GetKeywordKind(part) != SyntaxKind.None))
                throw new ContractError(5, $"Invalid model namespace mapping for '{row[0]}'.");
        foreach (var row in uuidRouteTags)
            if (row.Length != 2 || row[0].Length == 0)
                throw new ContractError(5, "Expected a UUID route tag and optional document name.");
        foreach (var row in operations)
        {
            if (row.Length is < 5 or > 9 || row[0].Length == 0 || row[2] != "" && !bool.TryParse(row[2], out _) ||
                row.Length >= 6 && row[5] != "" && !bool.TryParse(row[5], out _) ||
                row.Length >= 9 && row[8].Length > 0 && row[8].Split('.').Any(part =>
                    !SyntaxFacts.IsValidIdentifier(part) || SyntaxFacts.GetKeywordKind(part) != SyntaxKind.None) ||
                row[4].Split('+').Any(hook => hook is not ("" or "Construct" or "ConstructAsync" or "Message" or "Response" or "MessageResponse" or "Dispatch")))
                throw new ContractError(5, $"Invalid operation conventions for '{row[0]}'.");
        }
        foreach (var row in messages)
        {
            if (row.Length is not (4 or 5) || row[0].Length == 0 ||
                row.Length == 5 && row[4].Length > 0 && (!SyntaxFacts.IsValidIdentifier(row[4]) || SyntaxFacts.GetKeywordKind(row[4]) != SyntaxKind.None) ||
                row[2].Length > 0 && !ValidResult(row[2]) ||
                row[3].Length > 0 && row[3].Split('.').Any(part =>
                    !SyntaxFacts.IsValidIdentifier(part) || SyntaxFacts.GetKeywordKind(part) != SyntaxKind.None))
                throw new ContractError(5, $"Invalid application result type, message name or namespace for '{row[0]}'.");
        }
        foreach (var row in requests.Concat(responses))
        {
            if (row.Length != 4 || row[0].Length == 0 || row[1] is not ("Middleware" or "Endpoint"))
                throw new ContractError(5, "Specify a header name and HandledBy=Middleware or Endpoint.");
        }
        foreach (var row in namespaces)
        {
            if (row.Length != 4 || row[0].Length == 0 || (row[1].Length == 0 && row[2].Length == 0) ||
                row.Skip(1).Take(2).Any(ns => ns.Length > 0 && ns.Split('.').Any(part =>
                    !SyntaxFacts.IsValidIdentifier(part) || SyntaxFacts.GetKeywordKind(part) != SyntaxKind.None)))
                throw new ContractError(5, "Specify a tag with valid Commands or Queries namespaces.");
        }
    }

    internal bool MiddlewareHeader(string name, string? operation, bool response)
    {
        var matches = (response ? responses : requests).Where(r =>
            string.Equals(name, r[0], StringComparison.OrdinalIgnoreCase) &&
            (r[2].Length == 0 || r[2] == input.Name) && (r[3].Length == 0 || r[3] == operation));
        return Select(matches, r => (r[3].Length == 0 ? 0 : 2) + (r[2].Length == 0 ? 0 : 1), 1, name) == "Middleware";
    }

    internal string? Operation(string id, int field)
    {
        var matches = operations.Where(r => (r[0] == id || r[0] == "*") &&
            (r[1].Length == 0 || r[1] == input.Name) && r.Length > field && r[field].Length > 0);
        return Select(matches, r => (r[0] == id ? 2 : 0) + (r[1].Length == 0 ? 0 : 1), field, id);
    }

    internal bool ConstrainUuidRoutes(OpenApiOperation operation)
    {
        if (bool.TryParse(Operation(operation.OperationId!, 5), out var enabled)) return enabled;
        return uuidRouteTags.Any(row => (row[1].Length == 0 || row[1] == input.Name) &&
            operation.Tags?.Any(tag => tag.Name == row[0]) == true);
    }

    internal bool Customize(string id, string hook) => Operation(id, 4)?.Split('+').Contains(hook) == true;

    private static bool ValidResult(string type)
    {
        if (type.EndsWith("?", StringComparison.Ordinal)) type = type.Substring(0, type.Length - 1);
        if (type.EndsWith("[]", StringComparison.Ordinal)) type = type.Substring(0, type.Length - 2);
        return ExternalModel.Valid(type);
    }

    private string? MessageSetting(string id, int field) => Select(messages.Where(r =>
        (r[0] == id || r[0] == "*") && (r[1].Length == 0 || r[1] == input.Name) && r.Length > field && r[field].Length > 0),
        r => (r[0] == id ? 2 : 0) + (r[1].Length == 0 ? 0 : 1), field, id);

    internal string? ApplicationResult(string id) => MessageSetting(id, 2);
    internal string? MessageName(string id) => MessageSetting(id, 4);

    internal string? SchemaNamespace(string id) => Select(schemas.Where(r =>
        (r[2].Length == 0 || r[2] == input.Name) && (id == r[0] || id.StartsWith(r[0] + ".", StringComparison.Ordinal))),
        r => r[0].Length * 2 + (r[2].Length == 0 ? 0 : 1), 1, id);

    internal string? External(string id) => Select(types.Where(r => r[0] == id &&
        (r[2].Length == 0 || r[2] == input.Name)), r => r[2].Length == 0 ? 0 : 1, 1, id);

    internal int UserCacheSeconds(string declaration)
    {
        var values = partials[declaration].Where(row => row.Length > 2 && row[2] != "0")
            .Select(row => int.Parse(row[2], System.Globalization.CultureInfo.InvariantCulture)).Distinct().ToArray();
        if (values.Length == 0) return 0;
        if (values.Length > 1 || values[0] < 1 || !declaration.EndsWith("Query", StringComparison.Ordinal))
            throw new ContractError(5, $"OpenApiCacheForUser on '{declaration}' requires a query and one positive integer literal for Seconds.");
        return values[0];
    }

    internal string MessageNamespace(OpenApiOperation operation, string folder, string declaration)
    {
        var candidates = partials[declaration].Select(row => row[1]).Distinct(StringComparer.Ordinal).ToArray();
        if (candidates.Length > 1)
            throw new ContractError(5, $"Ambiguous partial record '{declaration}' in namespaces {string.Join(", ", candidates)}.");
        if (candidates.Length == 1 && candidates[0].Length == 0)
            throw new ContractError(5, $"Declare partial record '{declaration}' in a named namespace.");
        var exact = MessageSetting(operation.OperationId!, 3);
        var index = folder == "Commands" ? 1 : 2;
        var matches = namespaces.Where(r => r[index].Length > 0 && (r[3].Length == 0 || r[3] == input.Name) &&
            operation.Tags?.Any(tag => tag.Name == r[0]) == true);
        var configured = exact ?? Select(matches.Where(r => r[0] != "*"), r => r[3].Length == 0 ? 0 : 1,
            index, operation.OperationId ?? folder);
        if (candidates.Length == 1)
        {
            if (configured != null && configured != candidates[0])
                throw new ContractError(5, $"Namespace '{configured}' conflicts with partial record '{candidates[0]}.{declaration}'.");
            return candidates[0];
        }
        var defaults = namespaces.Where(r => r[0] == "*" && r[index].Length > 0 && (r[3].Length == 0 || r[3] == input.Name));
        return configured ?? Select(defaults, r => r[3].Length == 0 ? 0 : 1, index, operation.OperationId ?? folder)
            ?? input.Namespace + "." + folder;
    }

    private static string? Select(IEnumerable<string[]> matches, Func<string[], int> rank, int index, string name)
    {
        var best = matches.GroupBy(rank).OrderByDescending(g => g.Key).FirstOrDefault();
        if (best == null) return null;
        var values = best.Select(r => r[index]).Distinct(StringComparer.Ordinal).ToArray();
        if (values.Length != 1) throw new ContractError(5, $"Conflicting build conventions for '{name}'.");
        return values[0];
    }
}
