using System.Text.RegularExpressions;

namespace WhatsAppDemo.Api.WhatsApp;

/// <summary>An approved template, reduced to what is needed to fill it in and send it.</summary>
public partial record MessageTemplate(
    string Name,
    string Language,
    bool NamedParameters,
    string? Header,
    string Body,
    string? Footer,
    IReadOnlyList<string> HeaderParameters,
    IReadOnlyList<string> BodyParameters,
    string? UnsupportedReason)
{
    [GeneratedRegex(@"\{\{\s*(\w+)\s*\}\}")]
    private static partial Regex Placeholder();

    public static MessageTemplate From(GraphTemplate source)
    {
        string? header = null, footer = null, unsupported = null;
        var body = "";

        foreach (var part in source.Components ?? [])
        {
            switch (part.Type?.ToUpperInvariant())
            {
                case "HEADER" when part.Format is null or "TEXT":
                    header = part.Text;
                    break;
                case "HEADER":
                    unsupported = $"Its header needs a {part.Format.ToLowerInvariant()}, which this app does not send.";
                    break;
                case "BODY":
                    body = part.Text ?? "";
                    break;
                case "FOOTER":
                    footer = part.Text;
                    break;
                case "BUTTONS":
                    // Quick replies, phone numbers and fixed links need nothing extra when sending.
                    var needsInput = part.Buttons?.Any(b =>
                        b.Type is not ("QUICK_REPLY" or "PHONE_NUMBER" or "URL")
                        || (b.Url?.Contains("{{") ?? false)) ?? false;
                    if (needsInput) unsupported = "One of its buttons needs a value, which this app does not send.";
                    break;
                default:
                    unsupported = $"It uses a {part.Type?.ToLowerInvariant()} section, which this app does not send.";
                    break;
            }
        }

        return new MessageTemplate(
            source.Name, source.Language,
            string.Equals(source.ParameterFormat, "NAMED", StringComparison.OrdinalIgnoreCase),
            header, body, footer, ParametersIn(header), ParametersIn(body), unsupported);
    }

    /// <summary>The message as the customer sees it, for the conversation history.</summary>
    public string Render(IReadOnlyDictionary<string, string> headerValues, IReadOnlyDictionary<string, string> bodyValues) =>
        string.Join("\n\n", new[] { Fill(Header, headerValues), Fill(Body, bodyValues), Footer }
            .Where(s => !string.IsNullOrEmpty(s)));

    /// <summary>The "components" array the messages endpoint expects.</summary>
    public object[] BuildComponents(IReadOnlyDictionary<string, string> headerValues, IReadOnlyDictionary<string, string> bodyValues)
    {
        var components = new List<object>();
        if (HeaderParameters.Count > 0) components.Add(Component("header", HeaderParameters, headerValues));
        if (BodyParameters.Count > 0) components.Add(Component("body", BodyParameters, bodyValues));
        return [.. components];
    }

    private object Component(string type, IReadOnlyList<string> names, IReadOnlyDictionary<string, string> values) => new
    {
        type,
        parameters = names.Select(name => NamedParameters
            ? (object)new { type = "text", parameter_name = name, text = values[name] }
            : new { type = "text", text = values[name] }).ToArray(),
    };

    private static string Fill(string? text, IReadOnlyDictionary<string, string> values) =>
        text is null ? "" : Placeholder().Replace(text, m => values.GetValueOrDefault(m.Groups[1].Value, m.Value));

    // Positional values must be sent in number order, even if {{2}} comes before {{1}} in the text.
    private static string[] ParametersIn(string? text) =>
        text is null ? [] : [.. Placeholder().Matches(text).Select(m => m.Groups[1].Value).Distinct()
            .OrderBy(name => int.TryParse(name, out var number) ? number : 0)];
}
