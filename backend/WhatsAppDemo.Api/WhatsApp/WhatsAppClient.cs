using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using WhatsAppDemo.Api.Data;

namespace WhatsAppDemo.Api.WhatsApp;

/// <summary>Thrown when Meta refuses a call or cannot be reached. The message is safe to show in the app.</summary>
public class WhatsAppException(string message) : Exception(message);

/// <summary>Calls the WhatsApp Cloud API.</summary>
public class WhatsAppClient
{
    private readonly HttpClient _http;
    private readonly WhatsAppOptions _options;
    private readonly IMemoryCache _cache;

    public WhatsAppClient(HttpClient http, IOptions<WhatsAppOptions> options, IMemoryCache cache)
    {
        _http = http;
        _options = options.Value;
        _cache = cache;
        _http.BaseAddress = new Uri($"{_options.GraphBaseUrl.TrimEnd('/')}/{_options.ApiVersion}/");
        _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", _options.AccessToken);
        _http.Timeout = TimeSpan.FromSeconds(30);
    }

    /// <summary>Approved utility templates, cached for a minute.</summary>
    public async Task<IReadOnlyList<MessageTemplate>> GetUtilityTemplatesAsync(CancellationToken ct)
    {
        if (_cache.TryGetValue("templates", out IReadOnlyList<MessageTemplate>? cached)) return cached!;

        var templates = new List<MessageTemplate>();
        string? after = null;
        do
        {
            var url = $"{_options.BusinessAccountId}/message_templates" +
                      "?status=APPROVED&category=UTILITY&fields=name,language,parameter_format,components&limit=100" +
                      (after is null ? "" : $"&after={Uri.EscapeDataString(after)}");
            var page = await SendAsync<GraphTemplatePage>(new HttpRequestMessage(HttpMethod.Get, url), ct);
            templates.AddRange((page.Data ?? []).Select(MessageTemplate.From));
            after = page.Paging?.Next is null ? null : page.Paging.Cursors?.After;
        } while (after is not null);

        return _cache.Set<IReadOnlyList<MessageTemplate>>("templates", templates, TimeSpan.FromMinutes(1));
    }

    public Task<GraphSendResponse> SendTemplateAsync(
        Conversation to, MessageTemplate template, object[] components, int messageId, CancellationToken ct) =>
        SendMessageAsync(to, messageId, new()
        {
            ["type"] = "template",
            ["template"] = new { name = template.Name, language = new { code = template.Language }, components },
        }, ct);

    public Task<GraphSendResponse> SendTextAsync(Conversation to, string text, int messageId, CancellationToken ct) =>
        SendMessageAsync(to, messageId, new()
        {
            ["type"] = "text",
            ["text"] = new { body = text },
        }, ct);

    private Task<GraphSendResponse> SendMessageAsync(
        Conversation to, int messageId, Dictionary<string, object> payload, CancellationToken ct)
    {
        payload["messaging_product"] = "whatsapp";
        payload["recipient_type"] = "individual";
        // People who hide their phone number are addressed by user ID, in a different field.
        if (to.Phone is not null) payload["to"] = to.Phone;
        else payload["recipient"] = to.UserId!;
        // Comes back in status webhooks, which can arrive before we have stored WhatsApp's own ID.
        payload["biz_opaque_callback_data"] = messageId.ToString();

        return SendAsync<GraphSendResponse>(
            new HttpRequestMessage(HttpMethod.Post, $"{_options.PhoneNumberId}/messages")
            {
                Content = JsonContent.Create(payload),
            }, ct);
    }

    private async Task<T> SendAsync<T>(HttpRequestMessage request, CancellationToken ct)
    {
        try
        {
            using var response = await _http.SendAsync(request, ct);
            if (response.IsSuccessStatusCode)
                return await response.Content.ReadFromJsonAsync<T>(ct)
                       ?? throw new WhatsAppException("WhatsApp returned an empty answer.");

            throw new WhatsAppException(await ReadErrorAsync(response, ct));
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new WhatsAppException("WhatsApp did not answer in time, so it is unclear whether this went through.");
        }
        catch (HttpRequestException)
        {
            throw new WhatsAppException("Could not reach WhatsApp. Check the server's internet connection.");
        }
        catch (JsonException)
        {
            throw new WhatsAppException("WhatsApp returned an answer this app could not read.");
        }
    }

    private static async Task<string> ReadErrorAsync(HttpResponseMessage response, CancellationToken ct)
    {
        GraphError? error = null;
        try
        {
            error = (await response.Content.ReadFromJsonAsync<GraphErrorResponse>(ct))?.Error;
        }
        catch (JsonException)
        {
            // Not JSON, for example a proxy's error page. Fall through to the status code.
        }

        return error?.Message is null
            ? $"WhatsApp returned HTTP {(int)response.StatusCode}."
            : string.Join(" ", new[] { error.Message, error.ErrorData?.Details }.Where(s => !string.IsNullOrEmpty(s)));
    }
}
