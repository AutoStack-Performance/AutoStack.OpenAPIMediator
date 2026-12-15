namespace AutoStack.OpenAPIMediator.Generator.Emitters.Validation;

internal static class FormatEmitter
{
    private const string Pointer = @"(?:/(?:[^~/]|~[01])*)*";
    private const string Atom = @"(?:[a-zA-Z0-9_]|%[a-fA-F0-9]{2})";
    private const string Variable = Atom + @"+(?:\." + Atom + @"+)*(?:\*|:[1-9][0-9]{0,3})?";
    private const string Template = @"(?:[^\s{}%""<>\\^`|]|%[0-9A-Fa-f]{2}|\{[+#./;?&=,!@|]?" + Variable + "(?:," + Variable + @")*\})*";

    private static string Match(string pattern) =>
        $"return global::System.Text.RegularExpressions.Regex.IsMatch(text, {Quote(@"\A(?:" + pattern + @")\z")}, " +
        "global::System.Text.RegularExpressions.RegexOptions.NonBacktracking, TimeSpan.FromMilliseconds(250));";

    internal static string? Body(string? format) => format switch
    {
        "duration" => Match(@"P(?:[0-9]+W|(?:[0-9]+Y(?:[0-9]+M(?:[0-9]+D)?)?|[0-9]+M(?:[0-9]+D)?|[0-9]+D)(?:T" +
            Time + ")?|T" + Time + ")"),
        "json-pointer" => Match(Pointer),
        "relative-json-pointer" => Match(@"(?:0|[1-9][0-9]*)(?:#|" + Pointer + ")"),
        "uri-template" => Match(Template),
        "regex" => """
            _ = new global::System.Text.RegularExpressions.Regex(text, global::System.Text.RegularExpressions.RegexOptions.ECMAScript, TimeSpan.FromMilliseconds(250));
            return true;
            """,
        "ipv4" => """
            var parts = text.Split('.');
            return parts.Length == 4 && parts.All(p => p.Length is >= 1 and <= 3 &&
                (p.Length == 1 || p[0] != '0') && p.All(char.IsAsciiDigit) && byte.TryParse(p, out _));
            """,
        "ipv6" => """
            return !text.Contains('%') && !text.Contains('[') && !text.Contains(']') &&
                global::System.Net.IPAddress.TryParse(text, out var address) &&
                address.AddressFamily == global::System.Net.Sockets.AddressFamily.InterNetworkV6;
            """,
        "iri" or "iri-reference" =>
            $$"""
            if (text.Any(char.IsWhiteSpace) || text.Any(char.IsControl)) return false;
            if (Uri.IsWellFormedUriString(text, UriKind.Absolute)) return true;
            {{(format == "iri" ? "return false;" : """
            if (text.StartsWith("//", StringComparison.Ordinal))
                return Uri.IsWellFormedUriString("https:" + text, UriKind.Absolute);
            if (text.Split(['/', '?', '#'], 2)[0].Contains(':')) return false;
            return Uri.IsWellFormedUriString("https://reference.invalid/base/" + text, UriKind.Absolute);
            """)}}
            """,
        "idn-email" => """
            if (!global::System.Net.Mail.MailAddress.TryCreate(text, out var mail) || mail.Address != text) return false;
            text = mail.Host;
            """ + "\n" + Idn + Host,
        "idn-hostname" => Idn + Host,
        "hostname" => Host,
        _ => null
    };

    private const string Time = @"(?:[0-9]+H(?:[0-9]+M(?:[0-9]+S)?)?|[0-9]+M(?:[0-9]+S)?|[0-9]+S)";
    private const string Idn = "text = new global::System.Globalization.IdnMapping { UseStd3AsciiRules = true }.GetAscii(text);\n";
    private const string Host = """
        return text.Length <= 253 && text.Split('.').All(label => label.Length is >= 1 and <= 63 &&
            label[0] != '-' && label[^1] != '-' && label.All(c => char.IsAsciiLetterOrDigit(c) || c == '-'));
        """;
}
