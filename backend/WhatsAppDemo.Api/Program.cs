using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using WhatsAppDemo.Api.Data;
using WhatsAppDemo.Api.WhatsApp;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOptions<WhatsAppOptions>()
    .BindConfiguration(WhatsAppOptions.Section).ValidateDataAnnotations().ValidateOnStart();
builder.Services.AddOptions<AppOptions>()
    .BindConfiguration(AppOptions.Section).ValidateDataAnnotations().ValidateOnStart();

builder.Services.AddControllers().AddJsonOptions(o =>
    o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase)));
builder.Services.AddProblemDetails();
builder.Services.AddMemoryCache();
builder.Services.AddDbContext<AppDbContext>((services, o) =>
    o.UseSqlite(services.GetRequiredService<IConfiguration>().GetConnectionString("Default")));
builder.Services.AddScoped<ConversationStore>();
builder.Services.AddScoped<WebhookProcessor>();
builder.Services.AddScoped<MessageSender>();
builder.Services.AddHttpClient<WhatsAppClient>();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
    scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.EnsureCreated();

app.UseExceptionHandler();

// Everything under /api needs the access key. /webhook does not: Meta's signature protects it.
app.UseWhen(context => context.Request.Path.StartsWithSegments("/api"), api => api.Use(async (context, next) =>
{
    var expected = context.RequestServices.GetRequiredService<IOptions<AppOptions>>().Value.AccessKey;
    var given = context.Request.Headers["X-Access-Key"].ToString();
    if (CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(given)))
        await next();
    else
        await Results.Problem("The access key is wrong.", statusCode: 401).ExecuteAsync(context);
}));

app.MapControllers();
app.Run();

public partial class Program;
