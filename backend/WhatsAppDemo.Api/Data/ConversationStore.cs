using Microsoft.EntityFrameworkCore;

namespace WhatsAppDemo.Api.Data;

public class ConversationStore(AppDbContext db)
{
    /// <summary>
    /// Finds the conversation for a phone number and/or WhatsApp user ID, creating it if needed.
    /// If the two identifiers turn out to belong to separate conversations, they are merged.
    /// </summary>
    public async Task<Conversation> ResolveAsync(string? phone, string? userId, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(phone)) phone = null;
        if (string.IsNullOrEmpty(userId)) userId = null;
        if (phone is null && userId is null)
            throw new ArgumentException("A phone number or a WhatsApp user ID is required.");

        var byUser = userId is null ? null
            : await db.Conversations.SingleOrDefaultAsync(c => c.UserId == userId, ct);
        var byPhone = phone is null ? null
            : await db.Conversations.SingleOrDefaultAsync(c => c.Phone == phone, ct);

        if (byUser is not null && byPhone is not null && byUser.Id != byPhone.Id)
            await MergeAsync(from: byPhone, into: byUser, ct);

        var conversation = byUser ?? byPhone;
        if (conversation is null)
        {
            conversation = new Conversation { LastMessageAt = DateTime.UtcNow };
            db.Conversations.Add(conversation);
        }

        conversation.Phone = phone ?? conversation.Phone;
        conversation.UserId = userId ?? conversation.UserId;
        await db.SaveChangesAsync(ct);
        return conversation;
    }

    public async Task MergeAsync(Conversation from, Conversation into, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.Messages.Where(m => m.ConversationId == from.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.ConversationId, into.Id), ct);
        await db.Conversations.Where(c => c.Id == from.Id).ExecuteDeleteAsync(ct);

        // The rows are already changed in the database, so stop tracking the old copies.
        foreach (var entry in db.ChangeTracker.Entries<Message>()
                     .Where(e => e.Entity.ConversationId == from.Id).ToList())
            entry.State = EntityState.Detached;
        db.Entry(from).State = EntityState.Detached;

        into.Name ??= from.Name;
        into.Phone ??= from.Phone;
        into.UserId ??= from.UserId;
        into.UnreadCount += from.UnreadCount;
        if (from.LastMessageAt > into.LastMessageAt) into.LastMessageAt = from.LastMessageAt;
        if (into.LastInboundAt is null || from.LastInboundAt > into.LastInboundAt)
            into.LastInboundAt = from.LastInboundAt;

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }
}
