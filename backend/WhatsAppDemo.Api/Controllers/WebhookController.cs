using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using WhatsAppDemo.Api.WhatsApp;

namespace WhatsAppDemo.Api.Controllers;

/// <summary>The public address that Meta calls with customer replies and delivery updates.</summary>
[ApiController]
[Route("webhook")]
public class WebhookController(
    WebhookProcessor processor, IOptions<WhatsAppOptions> options, ILogger<WebhookController> logger) : ControllerBase
{
    /// <summary>Meta calls this once, when you save the webhook address in the app dashboard.</summary>
    [HttpGet]
    public IActionResult Verify(
        [FromQuery(Name = "hub.mode")] string? mode,
        [FromQuery(Name = "hub.verify_token")] string? token,
        [FromQuery(Name = "hub.challenge")] string? challenge) =>
        mode == "subscribe" && token == options.Value.WebhookVerifyToken
            ? Content(challenge ?? "", "text/plain")
            : StatusCode(StatusCodes.Status403Forbidden);

    [HttpPost]
    [RequestSizeLimit(4 * 1024 * 1024)] // Meta sends up to 3 MB.
    public async Task<IActionResult> Receive(CancellationToken ct)
    {
        using var buffer = new MemoryStream();
        await Request.Body.CopyToAsync(buffer, ct);
        var body = buffer.ToArray();

        if (!HasValidSignature(body))
        {
            logger.LogWarning("Rejected a webhook call with a wrong signature. If it came from Meta, check WhatsApp:AppSecret.");
            return Unauthorized();
        }

        WebhookPayload? payload;
        try
        {
            payload = JsonSerializer.Deserialize<WebhookPayload>(body, JsonSerializerOptions.Web);
        }
        catch (JsonException ex)
        {
            logger.LogError(ex, "Could not read a webhook call from Meta");
            return BadRequest();
        }

        // If this throws, Meta gets a 500 and sends the same event again later.
        if (payload is not null) await processor.ProcessAsync(payload, ct);
        return Ok();
    }

    /// <summary>Meta signs each call with your app secret, which proves the call is really from Meta.</summary>
    private bool HasValidSignature(byte[] body)
    {
        var expected = "sha256=" + Convert.ToHexStringLower(
            HMACSHA256.HashData(Encoding.UTF8.GetBytes(options.Value.AppSecret), body));
        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(expected),
            Encoding.UTF8.GetBytes(Request.Headers["X-Hub-Signature-256"].ToString()));
    }
}
