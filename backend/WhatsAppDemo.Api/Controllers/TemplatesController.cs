using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WhatsAppDemo.Api.Data;
using WhatsAppDemo.Api.WhatsApp;

namespace WhatsAppDemo.Api.Controllers;

/// <summary>Give either a phone number, or the conversation to continue.</summary>
public record SendTemplateRequest(
    string? Phone,
    int? ConversationId,
    [Required] string TemplateName,
    [Required] string Language,
    Dictionary<string, string>? HeaderValues,
    Dictionary<string, string>? BodyValues);

[ApiController]
[Route("api/templates")]
public class TemplatesController(
    AppDbContext db, ConversationStore conversations, WhatsAppClient whatsApp, MessageSender sender) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List(CancellationToken ct)
    {
        try
        {
            return Ok(await whatsApp.GetUtilityTemplatesAsync(ct));
        }
        catch (WhatsAppException ex)
        {
            return Problem(ex.Message, statusCode: StatusCodes.Status502BadGateway);
        }
    }

    [HttpPost("send")]
    public async Task<ActionResult<MessageDto>> Send(SendTemplateRequest request, CancellationToken ct)
    {
        MessageTemplate? template;
        try
        {
            template = (await whatsApp.GetUtilityTemplatesAsync(ct))
                .FirstOrDefault(t => t.Name == request.TemplateName && t.Language == request.Language);
        }
        catch (WhatsAppException ex)
        {
            return Problem(ex.Message, statusCode: StatusCodes.Status502BadGateway);
        }

        if (template is null) return Invalid("That template is not an approved utility template.");
        if (template.UnsupportedReason is not null) return Invalid(template.UnsupportedReason);

        var headerValues = Clean(request.HeaderValues);
        var bodyValues = Clean(request.BodyValues);
        if (!HasAll(template.HeaderParameters, headerValues) || !HasAll(template.BodyParameters, bodyValues))
            return Invalid("Fill in every value in the template.");
        // WhatsApp rejects template values that contain line breaks or tabs.
        if (headerValues.Values.Concat(bodyValues.Values).Any(v => v.AsSpan().IndexOfAny('\n', '\r', '\t') >= 0))
            return Invalid("Template values cannot contain line breaks or tabs.");

        Conversation? conversation;
        if (request.ConversationId is { } id)
        {
            conversation = await db.Conversations.SingleOrDefaultAsync(c => c.Id == id, ct);
            if (conversation is null) return NotFound();
        }
        else
        {
            var phone = new string([.. (request.Phone ?? "").Where(char.IsAsciiDigit)]);
            if (phone.Length is < 8 or > 15 || phone[0] == '0')
                return Invalid("Enter the full phone number with its country code, for example +91 98765 43210.");
            conversation = await conversations.ResolveAsync(phone, null, ct);
        }

        return MessageDto.From(await sender.SendTemplateAsync(conversation, template, headerValues, bodyValues));
    }

    private ObjectResult Invalid(string message) => Problem(message, statusCode: StatusCodes.Status400BadRequest);

    private static Dictionary<string, string> Clean(Dictionary<string, string>? values) =>
        (values ?? []).ToDictionary(p => p.Key, p => (p.Value ?? "").Trim());

    private static bool HasAll(IReadOnlyList<string> names, Dictionary<string, string> values) =>
        names.All(name => values.TryGetValue(name, out var value) && value.Length > 0);
}
