using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using WhatsAppDemo.Api.Data;

namespace WhatsAppDemo.Api.WhatsApp;

/// <summary>
/// Stores customer replies and delivery updates. Meta may send the same event more than once,
/// so every step here is safe to repeat.
/// </summary>
public class WebhookProcessor(
    AppDbContext db,
    ConversationStore conversations,
    IOptions<WhatsAppOptions> options,
    ILogger<WebhookProcessor> logger)
{
    public async Task ProcessAsync(WebhookPayload payload, CancellationToken ct)
    {
        var values = (payload.Entry ?? [])
            .SelectMany(e => e.Changes ?? [])
            .Where(c => c.Field == "messages" && c.Value is not null)
            .Select(c => c.Value!)
            // A business account can have several phone numbers. Only handle the one this app uses.
            .Where(v => v.Metadata?.PhoneNumberId == options.Value.PhoneNumberId);

        foreach (var value in values)
        {
            foreach (var message in value.Messages ?? []) await SaveReplyAsync(message, value.Contacts ?? [], ct);
            foreach (var status in value.Statuses ?? []) await UpdateStatusAsync(status, ct);
        }
    }

    private async Task SaveReplyAsync(WebhookMessage message, List<WebhookContact> contacts, CancellationToken ct)
    {
        var hasSender = !string.IsNullOrEmpty(message.From) || !string.IsNullOrEmpty(message.FromUserId);
        // "system" events (such as a changed number) are not something the customer wrote.
        if (message.Id is null || !hasSender || message.GroupId is not null || message.Type == "system") return;
        if (await db.Messages.AnyAsync(m => m.WhatsAppId == message.Id, ct)) return;

        var conversation = await conversations.ResolveAsync(message.From, message.FromUserId, ct);
        var sentAt = long.TryParse(message.Timestamp, out var seconds)
            ? DateTimeOffset.FromUnixTimeSeconds(seconds).UtcDateTime
            : DateTime.UtcNow;

        var contact = contacts.FirstOrDefault(c =>
            (c.UserId is not null && c.UserId == message.FromUserId) || (c.WaId is not null && c.WaId == message.From));
        conversation.Name = contact?.Profile?.Name ?? conversation.Name;
        conversation.UnreadCount++;
        if (conversation.LastInboundAt is null || sentAt > conversation.LastInboundAt) conversation.LastInboundAt = sentAt;
        if (sentAt > conversation.LastMessageAt) conversation.LastMessageAt = sentAt;

        db.Messages.Add(new Message
        {
            ConversationId = conversation.Id,
            WhatsAppId = message.Id,
            Inbound = true,
            Text = Describe(message),
            Status = MessageStatus.Received,
            CreatedAt = sentAt,
        });
        await db.SaveChangesAsync(ct);
    }

    private async Task UpdateStatusAsync(WebhookStatus update, CancellationToken ct)
    {
        MessageStatus? status = update.Status switch
        {
            "sent" => MessageStatus.Sent,
            "delivered" => MessageStatus.Delivered,
            "read" or "played" => MessageStatus.Read,
            "failed" => MessageStatus.Failed,
            _ => null,
        };
        if (status is null || update.Id is null) return;

        var ourId = int.TryParse(update.CallbackData, out var id) ? id : -1;
        var message = await db.Messages.AsNoTracking().FirstOrDefaultAsync(m =>
            !m.Inbound && (m.WhatsAppId == update.Id || (m.Id == ourId && m.WhatsAppId == null)), ct);
        if (message is null) return; // Sent from another tool, so there is nothing to update.

        var failure = update.Errors?.FirstOrDefault();
        var error = status == MessageStatus.Failed
            ? failure?.ErrorData?.Details ?? failure?.Message ?? failure?.Title ?? "WhatsApp could not deliver this message."
            : null;
        if (error is not null) logger.LogWarning("Message {Id} failed with code {Code}: {Error}", message.Id, failure?.Code, error);

        await db.Messages.Where(m => m.Id == message.Id && m.Status < status)
            .ExecuteUpdateAsync(s => s
                .SetProperty(m => m.Status, status)
                .SetProperty(m => m.Error, error)
                .SetProperty(m => m.WhatsAppId, update.Id), ct);

        // Remember the user ID, so a reply from someone who hides their number lands in this conversation.
        if (!string.IsNullOrEmpty(update.RecipientUserId))
        {
            var conversation = await db.Conversations.SingleAsync(c => c.Id == message.ConversationId, ct);
            if (conversation.UserId is null)
                await conversations.ResolveAsync(conversation.Phone, update.RecipientUserId, ct);
        }
    }

    /// <summary>Turns any kind of message into text for the conversation view.</summary>
    private static string Describe(WebhookMessage message)
    {
        var type = message.Type ?? "unknown";
        var content = message.Content.GetValueOrDefault(type);
        return type switch
        {
            "text" => Read(content, "body") ?? "",
            "button" => Read(content, "text") ?? "[button]",
            "interactive" => Read(content, "button_reply", "title") ?? Read(content, "list_reply", "title") ?? "[interactive reply]",
            "reaction" => Read(content, "emoji") is { Length: > 0 } emoji ? $"Reacted {emoji}" : "Removed a reaction",
            "location" => "[location]",
            "unsupported" => "[message type not supported by WhatsApp's API]",
            _ => string.Join(" ", new[] { $"[{type}]", Read(content, "filename"), Read(content, "caption") }
                .Where(s => !string.IsNullOrEmpty(s))),
        };
    }

    private static string? Read(JsonElement element, params string[] path)
    {
        foreach (var name in path)
            if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(name, out element)) return null;
        return element.ValueKind == JsonValueKind.String ? element.GetString() : null;
    }
}
