namespace WhatsAppDemo.Api.Data;

public class Conversation
{
    /// <summary>WhatsApp allows free-form replies for 24 hours after the customer's last message.</summary>
    public static readonly TimeSpan ReplyWindow = TimeSpan.FromHours(24);

    public int Id { get; set; }

    /// <summary>Digits only, with country code. Null when WhatsApp hides the number.</summary>
    public string? Phone { get; set; }

    /// <summary>WhatsApp's business-scoped user ID, which identifies people who hide their number.</summary>
    public string? UserId { get; set; }

    public string? Name { get; set; }
    public DateTime? LastInboundAt { get; set; }
    public DateTime LastMessageAt { get; set; }
    public int UnreadCount { get; set; }
    public List<Message> Messages { get; set; } = [];

    public DateTime? ReplyWindowEndsAt => LastInboundAt + ReplyWindow;
}

public class Message
{
    public int Id { get; set; }
    public int ConversationId { get; set; }

    /// <summary>The "wamid" from WhatsApp. Null until WhatsApp accepts an outgoing message.</summary>
    public string? WhatsAppId { get; set; }

    public bool Inbound { get; set; }
    public string Text { get; set; } = "";
    public string? TemplateName { get; set; }
    public MessageStatus Status { get; set; }
    public string? Error { get; set; }
    public DateTime CreatedAt { get; set; }
}

/// <summary>
/// Values are ordered: status updates can arrive late or out of order, so a message only ever
/// moves to a higher value.
/// </summary>
public enum MessageStatus
{
    Pending = 0,
    Accepted = 1,
    Sent = 2,
    Failed = 3,
    Delivered = 4,
    Read = 5,
    Received = 6,
}
