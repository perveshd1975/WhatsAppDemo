using System.Text.Json.Serialization;

namespace WhatsAppDemo.Api.WhatsApp;

// Shapes of the JSON that Meta's Graph API returns. Only the fields this app uses are listed.

public record GraphTemplatePage(List<GraphTemplate>? Data, GraphPaging? Paging);
public record GraphPaging(GraphCursors? Cursors, string? Next);
public record GraphCursors(string? After);

public record GraphTemplate(
    string Name,
    string Language,
    [property: JsonPropertyName("parameter_format")] string? ParameterFormat,
    List<GraphTemplateComponent>? Components);

public record GraphTemplateComponent(string? Type, string? Format, string? Text, List<GraphTemplateButton>? Buttons);
public record GraphTemplateButton(string? Type, string? Url);

public record GraphSendResponse(List<GraphSendContact>? Contacts, List<GraphSentMessage>? Messages);
public record GraphSendContact(
    [property: JsonPropertyName("wa_id")] string? WaId,
    [property: JsonPropertyName("user_id")] string? UserId);
public record GraphSentMessage(string Id);

public record GraphErrorResponse(GraphError? Error);
public record GraphError(
    string? Message,
    int? Code,
    [property: JsonPropertyName("error_data")] GraphErrorData? ErrorData);
public record GraphErrorData(string? Details);
