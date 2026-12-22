using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using WhatsAppDemo.Api.WhatsApp;

namespace WhatsAppDemo.Tests;

/// <summary>Runs the real app with its own database, and a stand-in for Meta's Graph API.</summary>
public sealed class TestApp : WebApplicationFactory<Program>
{
    public const string AccessKey = "test-access-key-123";
    public const string PhoneNumberId = "111";
    private const string AppSecret = "test-app-secret";

    private readonly string _database = Path.Combine(Path.GetTempPath(), $"whatsapp-test-{Guid.NewGuid():N}.db");

    public FakeGraph Graph { get; } = new();
    public HttpClient Api { get; }

    public TestApp()
    {
        Api = CreateClient();
        Api.DefaultRequestHeaders.Add("X-Access-Key", AccessKey);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:Default", $"Data Source={_database};Pooling=False");
        builder.UseSetting("App:AccessKey", AccessKey);
        builder.UseSetting("WhatsApp:PhoneNumberId", PhoneNumberId);
        builder.UseSetting("WhatsApp:BusinessAccountId", "222");
        builder.UseSetting("WhatsApp:AccessToken", "test-token");
        builder.UseSetting("WhatsApp:AppSecret", AppSecret);
        builder.UseSetting("WhatsApp:WebhookVerifyToken", "test-verify");
        builder.ConfigureServices(services =>
            services.AddHttpClient<WhatsAppClient>().ConfigurePrimaryHttpMessageHandler(() => Graph));
    }

    public Task<HttpResponseMessage> PostWebhookAsync(object value, string? signature = null)
    {
        var json = JsonSerializer.Serialize(new
        {
            @object = "whatsapp_business_account",
            entry = new[] { new { id = "222", changes = new[] { new { field = "messages", value } } } },
        });
        signature ??= "sha256=" + Convert.ToHexStringLower(
            HMACSHA256.HashData(Encoding.UTF8.GetBytes(AppSecret), Encoding.UTF8.GetBytes(json)));
        var request = new HttpRequestMessage(HttpMethod.Post, "/webhook")
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };
        request.Headers.Add("X-Hub-Signature-256", signature);
        return Api.SendAsync(request);
    }

    public async Task ReceiveTextAsync(
        string id, string text, string? from = "919876543210", string? userId = null,
        DateTimeOffset? at = null, string phoneNumberId = PhoneNumberId)
    {
        var response = await PostWebhookAsync(new
        {
            messaging_product = "whatsapp",
            metadata = new { phone_number_id = phoneNumberId },
            contacts = new[] { new { profile = new { name = "Asha" }, wa_id = from, user_id = userId } },
            messages = new[]
            {
                new
                {
                    id, from, from_user_id = userId, type = "text", text = new { body = text },
                    timestamp = (at ?? DateTimeOffset.UtcNow).ToUnixTimeSeconds().ToString(),
                },
            },
        });
        response.EnsureSuccessStatusCode();
    }

    public async Task ReceiveStatusAsync(
        string id, string status, string? callbackData = null, string? userId = null, object[]? errors = null)
    {
        var response = await PostWebhookAsync(new
        {
            metadata = new { phone_number_id = PhoneNumberId },
            statuses = new[]
            {
                new { id, status, recipient_user_id = userId, biz_opaque_callback_data = callbackData, errors },
            },
        });
        response.EnsureSuccessStatusCode();
    }

    public async Task<JsonElement> GetAsync(string url) => await Api.GetFromJsonAsync<JsonElement>(url);

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing) File.Delete(_database);
    }
}

public class FakeGraph : HttpMessageHandler
{
    public List<JsonElement> Sent { get; } = [];
    public Func<HttpResponseMessage>? NextSend { get; set; }
    public Func<Task>? BeforeAnswer { get; set; }
    public string WaId { get; set; } = "919876543210";

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        if (request.Method == HttpMethod.Get)
        {
            return Json("""
                {"data":[
                  {"name":"order_update","language":"en","parameter_format":"POSITIONAL","components":[
                    {"type":"HEADER","format":"TEXT","text":"Order {{1}}"},
                    {"type":"BODY","text":"Hi {{1}}, your order arrives {{2}}."},
                    {"type":"FOOTER","text":"Reply for help"},
                    {"type":"BUTTONS","buttons":[{"type":"QUICK_REPLY","text":"Thanks"}]}]},
                  {"name":"named_update","language":"en","parameter_format":"NAMED","components":[
                    {"type":"BODY","text":"Hi {{first_name}}"}]},
                  {"name":"with_image","language":"en","components":[
                    {"type":"HEADER","format":"IMAGE"},{"type":"BODY","text":"Hello"}]}
                ]}
                """);
        }

        Sent.Add(JsonDocument.Parse(await request.Content!.ReadAsStringAsync(ct)).RootElement);
        if (BeforeAnswer is not null) await BeforeAnswer();
        if (NextSend is not null) return NextSend();
        return Json($$"""{"contacts":[{"input":"x","wa_id":"{{WaId}}"}],"messages":[{"id":"wamid.out{{Sent.Count}}"}]}""");
    }

    public static HttpResponseMessage Json(string json, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
}
