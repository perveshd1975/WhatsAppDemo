using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace WhatsAppDemo.Tests;

public sealed class AppTests : IDisposable
{
    private readonly TestApp _app = new();

    public void Dispose() => _app.Dispose();

    private static readonly object OrderUpdate = new
    {
        phone = "+91 98765-43210",
        templateName = "order_update",
        language = "en",
        headerValues = new Dictionary<string, string> { ["1"] = "#42" },
        bodyValues = new Dictionary<string, string> { ["1"] = "Asha", ["2"] = "today" },
    };

    private async Task<JsonElement> SendAsync(object request)
    {
        var response = await _app.Api.PostAsJsonAsync("/api/templates/send", request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private async Task<JsonElement> SingleMessageAsync() =>
        Assert.Single((await _app.GetAsync("/api/conversations/1/messages")).EnumerateArray());

    [Fact]
    public async Task Api_requires_the_access_key()
    {
        using var stranger = _app.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await stranger.GetAsync("/api/conversations")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await stranger.GetAsync("/API/conversations")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _app.Api.GetAsync("/api/conversations")).StatusCode);
    }

    [Fact]
    public async Task Webhook_verification_needs_the_right_token()
    {
        Assert.Equal("12345", await _app.Api.GetStringAsync(
            "/webhook?hub.mode=subscribe&hub.verify_token=test-verify&hub.challenge=12345"));
        Assert.Equal(HttpStatusCode.Forbidden, (await _app.Api.GetAsync(
            "/webhook?hub.mode=subscribe&hub.verify_token=wrong&hub.challenge=12345")).StatusCode);
    }

    [Fact]
    public async Task Webhook_rejects_a_wrong_signature()
    {
        var response = await _app.PostWebhookAsync(new { }, signature: "sha256=00");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Template_is_sent_in_the_format_WhatsApp_expects()
    {
        var message = await SendAsync(OrderUpdate);

        Assert.Equal("accepted", message.GetProperty("status").GetString());
        Assert.Equal("Order #42\n\nHi Asha, your order arrives today.\n\nReply for help", message.GetProperty("text").GetString());

        var sent = Assert.Single(_app.Graph.Sent);
        Assert.Equal("919876543210", sent.GetProperty("to").GetString());
        Assert.Equal(
            """{"name":"order_update","language":{"code":"en"},"components":[{"type":"header","parameters":[{"type":"text","text":"#42"}]},{"type":"body","parameters":[{"type":"text","text":"Asha"},{"type":"text","text":"today"}]}]}""",
            sent.GetProperty("template").GetRawText());
    }

    [Fact]
    public async Task Named_parameters_are_sent_with_their_names()
    {
        await SendAsync(new
        {
            phone = "919876543210", templateName = "named_update", language = "en",
            bodyValues = new Dictionary<string, string> { ["first_name"] = "Asha" },
        });
        Assert.Equal(
            """[{"type":"body","parameters":[{"type":"text","parameter_name":"first_name","text":"Asha"}]}]""",
            _app.Graph.Sent[0].GetProperty("template").GetProperty("components").GetRawText());
    }

    [Theory]
    [InlineData("919876543210", "order_update")] // values missing
    [InlineData("919876543210", "with_image")] // needs an image
    [InlineData("919876543210", "unknown")]
    [InlineData("098765", "named_update")] // no country code
    public async Task Invalid_template_requests_are_not_sent(string phone, string templateName)
    {
        var response = await _app.Api.PostAsJsonAsync("/api/templates/send", new { phone, templateName, language = "en" });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(_app.Graph.Sent);
    }

    [Fact]
    public async Task Refusal_from_WhatsApp_is_shown_on_the_message()
    {
        _app.Graph.NextSend = () => FakeGraph.Json(
            """{"error":{"message":"(#131030) Recipient not allowed","code":131030,"error_data":{"details":"Add the number first."}}}""",
            HttpStatusCode.BadRequest);
        var message = await SendAsync(OrderUpdate);
        Assert.Equal("failed", message.GetProperty("status").GetString());
        Assert.Equal("(#131030) Recipient not allowed Add the number first.", message.GetProperty("error").GetString());
    }

    [Fact]
    public async Task Customer_reply_joins_the_conversation_and_can_be_answered()
    {
        await SendAsync(OrderUpdate);
        await _app.ReceiveTextAsync("wamid.in1", "Where is it?");
        await _app.ReceiveTextAsync("wamid.in1", "Where is it?"); // Meta delivers twice

        var conversation = Assert.Single((await _app.GetAsync("/api/conversations")).EnumerateArray());
        Assert.Equal("Asha", conversation.GetProperty("name").GetString());
        Assert.Equal("Where is it?", conversation.GetProperty("lastText").GetString());
        Assert.Equal(1, conversation.GetProperty("unreadCount").GetInt32());

        var reply = await _app.Api.PostAsJsonAsync("/api/conversations/1/messages", new { text = "On its way" });
        Assert.Equal(HttpStatusCode.OK, reply.StatusCode);
        Assert.Equal("On its way", _app.Graph.Sent[1].GetProperty("text").GetProperty("body").GetString());
        Assert.Equal(3, (await _app.GetAsync("/api/conversations/1/messages")).GetArrayLength());

        await _app.Api.PostAsync("/api/conversations/1/read", null);
        Assert.Equal(0, (await _app.GetAsync("/api/conversations"))[0].GetProperty("unreadCount").GetInt32());
    }

    [Fact]
    public async Task Free_form_reply_is_blocked_when_the_window_is_closed()
    {
        await _app.ReceiveTextAsync("wamid.in1", "Hello", at: DateTimeOffset.UtcNow.AddHours(-25));
        var reply = await _app.Api.PostAsJsonAsync("/api/conversations/1/messages", new { text = "Hi" });
        Assert.Equal(HttpStatusCode.Conflict, reply.StatusCode);
        Assert.Empty(_app.Graph.Sent);
    }

    [Fact]
    public async Task Status_only_moves_forward()
    {
        await SendAsync(OrderUpdate);
        await _app.ReceiveStatusAsync("wamid.out1", "read");
        await _app.ReceiveStatusAsync("wamid.out1", "delivered");
        Assert.Equal("read", (await SingleMessageAsync()).GetProperty("status").GetString());
    }

    [Fact]
    public async Task Status_that_arrives_before_the_send_call_returns_is_kept()
    {
        _app.Graph.BeforeAnswer = () => _app.ReceiveStatusAsync("wamid.out1", "delivered", callbackData: "1");
        var message = await SendAsync(OrderUpdate);
        Assert.Equal("delivered", message.GetProperty("status").GetString());
    }

    [Fact]
    public async Task Delivery_failure_shows_the_reason()
    {
        await SendAsync(OrderUpdate);
        await _app.ReceiveStatusAsync("wamid.out1", "failed",
            errors: [new { code = 131026, title = "Undeliverable", error_data = new { details = "Not on WhatsApp." } }]);
        var message = await SingleMessageAsync();
        Assert.Equal("failed", message.GetProperty("status").GetString());
        Assert.Equal("Not on WhatsApp.", message.GetProperty("error").GetString());
    }

    [Fact]
    public async Task Customer_who_hides_their_number_can_be_answered()
    {
        await _app.ReceiveTextAsync("wamid.in1", "Hi", from: null, userId: "IN.abc");
        await _app.Api.PostAsJsonAsync("/api/conversations/1/messages", new { text = "Hello" });
        Assert.Equal("IN.abc", _app.Graph.Sent[0].GetProperty("recipient").GetString());
        Assert.False(_app.Graph.Sent[0].TryGetProperty("to", out _));
    }

    [Fact]
    public async Task User_id_from_a_status_links_a_later_reply_without_a_number()
    {
        await SendAsync(OrderUpdate);
        await _app.ReceiveStatusAsync("wamid.out1", "delivered", userId: "IN.abc");
        await _app.ReceiveTextAsync("wamid.in1", "Hi", from: null, userId: "IN.abc");
        Assert.Single((await _app.GetAsync("/api/conversations")).EnumerateArray());
    }

    [Fact]
    public async Task Conversations_merge_when_a_number_and_user_id_prove_to_be_one_person()
    {
        await SendAsync(OrderUpdate);
        await _app.ReceiveTextAsync("wamid.in1", "One", from: null, userId: "IN.abc");
        Assert.Equal(2, (await _app.GetAsync("/api/conversations")).GetArrayLength());

        await _app.ReceiveTextAsync("wamid.in2", "Two", userId: "IN.abc");
        var conversation = Assert.Single((await _app.GetAsync("/api/conversations")).EnumerateArray());
        var id = conversation.GetProperty("id").GetInt32();
        Assert.Equal(3, (await _app.GetAsync($"/api/conversations/{id}/messages")).GetArrayLength());
    }

    [Fact]
    public async Task Reply_matches_when_WhatsApp_uses_another_form_of_the_number()
    {
        _app.Graph.WaId = "5215512345678";
        var request = new
        {
            phone = "525512345678", templateName = "named_update", language = "en",
            bodyValues = new Dictionary<string, string> { ["first_name"] = "Ana" },
        };
        var first = await SendAsync(request);
        await _app.ReceiveTextAsync("wamid.in1", "Hola", from: "5215512345678");
        var second = await SendAsync(request); // typed the same way again

        Assert.Single((await _app.GetAsync("/api/conversations")).EnumerateArray());
        Assert.Equal(first.GetProperty("conversationId").GetInt32(), second.GetProperty("conversationId").GetInt32());
    }

    [Fact]
    public async Task Messages_for_another_business_number_are_ignored()
    {
        await _app.ReceiveTextAsync("wamid.in1", "Hi", phoneNumberId: "999");
        Assert.Empty((await _app.GetAsync("/api/conversations")).EnumerateArray());
    }
}
