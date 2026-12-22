using Microsoft.EntityFrameworkCore;
using WhatsAppDemo.Api.Data;

namespace WhatsAppDemo.Api.WhatsApp;

/// <summary>Stores an outgoing message, sends it, and records what WhatsApp answered.</summary>
public class MessageSender(AppDbContext db, ConversationStore conversations, WhatsAppClient whatsApp)
{
    public Task<Message> SendTemplateAsync(
        Conversation to, MessageTemplate template,
        IReadOnlyDictionary<string, string> headerValues, IReadOnlyDictionary<string, string> bodyValues) =>
        SendAsync(to, template.Render(headerValues, bodyValues), template.Name, id =>
            whatsApp.SendTemplateAsync(to, template, template.BuildComponents(headerValues, bodyValues), id, CancellationToken.None));

    public Task<Message> SendTextAsync(Conversation to, string text) =>
        SendAsync(to, text, null, id => whatsApp.SendTextAsync(to, text, id, CancellationToken.None));

    // Once a send has started it is not cancelled when the browser disconnects,
    // because the message may already be on its way.
    private async Task<Message> SendAsync(
        Conversation conversation, string text, string? templateName, Func<int, Task<GraphSendResponse>> send)
    {
        var message = new Message
        {
            ConversationId = conversation.Id,
            Text = text,
            TemplateName = templateName,
            CreatedAt = DateTime.UtcNow,
        };
        db.Messages.Add(message);
        conversation.LastMessageAt = message.CreatedAt;
        await db.SaveChangesAsync();

        try
        {
            var response = await send(message.Id);
            var whatsAppId = response.Messages?.FirstOrDefault()?.Id
                             ?? throw new WhatsAppException("WhatsApp did not return a message ID.");

            await db.Messages.Where(m => m.Id == message.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(m => m.WhatsAppId, whatsAppId));
            await RecordStatusAsync(message.Id, MessageStatus.Accepted, null);

            // WhatsApp's own form of the number can differ from what was typed (for example in Brazil
            // or Mexico), and replies arrive under WhatsApp's form.
            var contact = response.Contacts?.FirstOrDefault();
            if (conversation.Phone is not null && !string.IsNullOrEmpty(contact?.WaId) && contact.WaId != conversation.Phone)
                await AdoptPhoneAsync(conversation.Id, contact.WaId);
        }
        catch (WhatsAppException ex)
        {
            await RecordStatusAsync(message.Id, MessageStatus.Failed, ex.Message);
        }

        return await db.Messages.AsNoTracking().SingleAsync(m => m.Id == message.Id);
    }

    // A delivery webhook may already have moved the message further, so never move it back.
    private Task RecordStatusAsync(int id, MessageStatus status, string? error) =>
        db.Messages.Where(m => m.Id == id && m.Status < status)
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.Status, status).SetProperty(m => m.Error, error));

    private async Task AdoptPhoneAsync(int conversationId, string phone)
    {
        db.ChangeTracker.Clear();
        var current = await db.Conversations.SingleOrDefaultAsync(c => c.Id == conversationId);
        if (current is null) return; // A webhook already merged it.

        var existing = await db.Conversations.SingleOrDefaultAsync(c => c.Phone == phone);
        if (existing is not null)
        {
            await conversations.MergeAsync(from: current, into: existing, CancellationToken.None);
            return;
        }

        current.Phone = phone;
        await db.SaveChangesAsync();
    }
}
