using System.Text.Json;
using System.Text.Json.Serialization;

namespace WhatsAppDemo.Api.WhatsApp;

// Shapes of the JSON that Meta posts to /webhook. Only the fields this app uses are listed.

public record WebhookPayload(List<WebhookEntry>? Entry);
public record WebhookEntry(List<WebhookChange>? Changes);
public record WebhookChange(string? Field, WebhookValue? Value);

public record WebhookValue(
    WebhookMetadata? Metadata,
    List<WebhookContact>? Contacts,
    List<WebhookMessage>? Messages,
    List<WebhookStatus>? Statuses);

public record WebhookMetadata([property: JsonPropertyName("phone_number_id")] string? PhoneNumberId);

public record WebhookContact(
    WebhookProfile? Profile,
    [property: JsonPropertyName("wa_id")] string? WaId,
    [property: JsonPropertyName("user_id")] string? UserId);
public record WebhookProfile(string? Name);

public record WebhookMessage(
    string? Id,
    string? From,
    [property: JsonPropertyName("from_user_id")] string? FromUserId,
    [property: JsonPropertyName("group_id")] string? GroupId,
    string? Timestamp,
    string? Type)
{
    /// <summary>The part named after the message type, such as "text" or "image".</summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement> Content { get; init; } = [];
}

public record WebhookStatus(
    string? Id,
    string? Status,
    [property: JsonPropertyName("recipient_id")] string? RecipientId,
    [property: JsonPropertyName("recipient_user_id")] string? RecipientUserId,
    [property: JsonPropertyName("biz_opaque_callback_data")] string? CallbackData,
    List<WebhookError>? Errors);

public record WebhookError(
    int? Code,
    string? Title,
    string? Message,
    [property: JsonPropertyName("error_data")] GraphErrorData? ErrorData);
