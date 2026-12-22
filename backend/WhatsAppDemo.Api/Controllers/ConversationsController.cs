using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WhatsAppDemo.Api.Data;
using WhatsAppDemo.Api.WhatsApp;

namespace WhatsAppDemo.Api.Controllers;

public record ConversationDto(
    int Id, string? Phone, string? Name, string? LastText, bool LastInbound,
    DateTime LastMessageAt, int UnreadCount, DateTime? ReplyWindowEndsAt);

public record MessageDto(
    int Id, int ConversationId, bool Inbound, string Text, string? TemplateName,
    MessageStatus Status, string? Error, DateTime CreatedAt)
{
    public static MessageDto From(Message m) =>
        new(m.Id, m.ConversationId, m.Inbound, m.Text, m.TemplateName, m.Status, m.Error, m.CreatedAt);
}

public record SendTextRequest([Required, MaxLength(4096)] string Text);

[ApiController]
[Route("api/conversations")]
public class ConversationsController(AppDbContext db, MessageSender sender) : ControllerBase
{
    [HttpGet]
    public async Task<List<ConversationDto>> List(CancellationToken ct)
    {
        var rows = await db.Conversations.AsNoTracking()
            .OrderByDescending(c => c.LastMessageAt)
            .Select(c => new
            {
                Conversation = c,
                Last = c.Messages.OrderByDescending(m => m.Id).FirstOrDefault(),
            })
            .ToListAsync(ct);

        return [.. rows.Select(r => new ConversationDto(
            r.Conversation.Id, r.Conversation.Phone, r.Conversation.Name, r.Last?.Text, r.Last?.Inbound ?? false,
            r.Conversation.LastMessageAt, r.Conversation.UnreadCount, r.Conversation.ReplyWindowEndsAt))];
    }

    /// <summary>
    /// The latest 200 messages, oldest first. They are in the order this app stored them, because
    /// WhatsApp's timestamps are whole seconds and would put a quick reply before its question.
    /// </summary>
    [HttpGet("{id:int}/messages")]
    public async Task<List<MessageDto>> Messages(int id, CancellationToken ct)
    {
        var latest = await db.Messages.AsNoTracking()
            .Where(m => m.ConversationId == id)
            .OrderByDescending(m => m.Id)
            .Take(200)
            .ToListAsync(ct);
        latest.Reverse();
        return [.. latest.Select(MessageDto.From)];
    }

    /// <summary>Clears the unread count in this app. The customer does not see blue ticks.</summary>
    [HttpPost("{id:int}/read")]
    public async Task<IActionResult> MarkRead(int id, CancellationToken ct)
    {
        await db.Conversations.Where(c => c.Id == id)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.UnreadCount, 0), ct);
        return NoContent();
    }

    /// <summary>Sends a free-form reply, which WhatsApp allows for 24 hours after the customer's last message.</summary>
    [HttpPost("{id:int}/messages")]
    public async Task<ActionResult<MessageDto>> Reply(int id, SendTextRequest request, CancellationToken ct)
    {
        var conversation = await db.Conversations.SingleOrDefaultAsync(c => c.Id == id, ct);
        if (conversation is null) return NotFound();
        if (conversation.ReplyWindowEndsAt is not { } endsAt || endsAt <= DateTime.UtcNow)
            return Problem("The 24-hour reply window is closed. Send a template message instead.", statusCode: 409);

        return MessageDto.From(await sender.SendTextAsync(conversation, request.Text.Trim()));
    }
}
