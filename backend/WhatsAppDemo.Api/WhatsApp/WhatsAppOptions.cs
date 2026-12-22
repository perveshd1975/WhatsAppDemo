using System.ComponentModel.DataAnnotations;

namespace WhatsAppDemo.Api.WhatsApp;

/// <summary>
/// Settings from your Meta app. Keep the secret ones in user-secrets or environment variables,
/// never in appsettings.json. See the README for where to find each value.
/// </summary>
public class WhatsAppOptions
{
    public const string Section = "WhatsApp";

    [Required] public string GraphBaseUrl { get; set; } = "https://graph.facebook.com";
    [Required] public string ApiVersion { get; set; } = "v26.0";

    [Required(ErrorMessage = "WhatsApp:PhoneNumberId is missing (Meta app > Use cases > Customize > API Setup, 'Phone number ID').")]
    public string PhoneNumberId { get; set; } = "";

    [Required(ErrorMessage = "WhatsApp:BusinessAccountId is missing (Meta app > Use cases > Customize > API Setup, 'Messaging account ID').")]
    public string BusinessAccountId { get; set; } = "";

    [Required(ErrorMessage = "WhatsApp:AccessToken is missing (a system user token).")]
    public string AccessToken { get; set; } = "";

    [Required(ErrorMessage = "WhatsApp:AppSecret is missing (Meta app > App settings > Basic).")]
    public string AppSecret { get; set; } = "";

    [Required(ErrorMessage = "WhatsApp:WebhookVerifyToken is missing (any random text you choose).")]
    public string WebhookVerifyToken { get; set; } = "";
}

public class AppOptions
{
    public const string Section = "App";

    /// <summary>
    /// Key you type to open the app. The webhook needs a public URL, so without this
    /// anyone who found that URL could send messages from your number.
    /// </summary>
    [Required(ErrorMessage = "App:AccessKey is missing (choose your own, at least 16 characters).")]
    [MinLength(16, ErrorMessage = "App:AccessKey must be at least 16 characters.")]
    public string AccessKey { get; set; } = "";
}
