using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace DairyFarm.Api.Services;

public sealed class SmsNotConfiguredException(string message) : InvalidOperationException(message);
public sealed class SmsDeliveryException(string message) : InvalidOperationException(message);

public interface IOtpSender
{
    Task SendOtpAsync(string mobileNumber, string otp, CancellationToken ct);
}

public sealed class SmsOtpSender(
    IConfiguration config,
    IHttpClientFactory httpClientFactory,
    ILogger<SmsOtpSender> logger) : IOtpSender
{
    public async Task SendOtpAsync(string mobileNumber, string otp, CancellationToken ct)
    {
        var provider = (config["Sms:Provider"] ?? "").Trim();

        switch (provider.ToLowerInvariant())
        {
            case "fast2sms":
                await SendWithFast2SmsAsync(mobileNumber, otp, ct);
                return;
            case "twilio":
                await SendWithTwilioAsync(mobileNumber, otp, ct);
                return;
            case "msg91":
                await SendWithMsg91Async(mobileNumber, otp, ct);
                return;
            case "textbelt":
                await SendWithTextbeltAsync(mobileNumber, otp, ct);
                return;
            case "customhttp":
                await SendWithCustomHttpAsync(mobileNumber, otp, ct);
                return;
            default:
                throw new SmsNotConfiguredException(
                    "मोबाईलवर SMS OTP पाठवण्यासाठी SMS gateway (Fast2SMS, Twilio किंवा MSG91) src/DairyFarm.Api/appsettings.json मधील Sms विभागात सेट करा. सध्या तुम्ही 'पासवर्ड लॉगिन' वापरू शकता.");
        }
    }

    private async Task SendWithFast2SmsAsync(string mobileNumber, string otp, CancellationToken ct)
    {
        var apiKey = config["Sms:ApiKey"];
        if (string.IsNullOrWhiteSpace(apiKey))
            throw new SmsNotConfiguredException("Sms:ApiKey (Fast2SMS) रिक्त आहे.");

        var route = config["Sms:Fast2SmsRoute"] ?? "otp";
        var client = httpClientFactory.CreateClient("Sms");
        using var req = new HttpRequestMessage(HttpMethod.Post, "https://www.fast2sms.com/dev/bulkV2");
        req.Headers.TryAddWithoutValidation("authorization", apiKey);

        object payload = string.Equals(route, "otp", StringComparison.OrdinalIgnoreCase)
            ? new { route = "otp", variables_values = otp, numbers = mobileNumber }
            : new
            {
                route,
                sender_id = config["Sms:SenderId"] ?? "DAIRY",
                message = $"Your Dairy Farm login OTP is {otp}. Valid for 5 minutes.",
                numbers = mobileNumber
            };

        req.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
        using var res = await client.SendAsync(req, ct);
        if (!res.IsSuccessStatusCode)
        {
            var body = await res.Content.ReadAsStringAsync(ct);
            logger.LogWarning("Fast2SMS failed ({Status}): {Body}", res.StatusCode, body);
            throw new SmsDeliveryException("SMS पाठवताना त्रुटी आली. कृपया Fast2SMS सेटिंग्ज तपासा.");
        }
    }

    private async Task SendWithTwilioAsync(string mobileNumber, string otp, CancellationToken ct)
    {
        var accountSid = config["Sms:TwilioAccountSid"];
        var authToken = config["Sms:TwilioAuthToken"];
        var fromNumber = config["Sms:TwilioFromNumber"];
        if (string.IsNullOrWhiteSpace(accountSid) || string.IsNullOrWhiteSpace(authToken) || string.IsNullOrWhiteSpace(fromNumber))
            throw new SmsNotConfiguredException("Twilio चे AccountSid, AuthToken किंवा FromNumber रिक्त आहे.");

        var client = httpClientFactory.CreateClient("Sms");
        var url = $"https://api.twilio.com/2010-04-01/Accounts/{Uri.EscapeDataString(accountSid)}/Messages.json";
        using var req = new HttpRequestMessage(HttpMethod.Post, url);
        var basic = Convert.ToBase64String(Encoding.ASCII.GetBytes($"{accountSid}:{authToken}"));
        req.Headers.Authorization = new AuthenticationHeaderValue("Basic", basic);
        req.Content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["To"] = $"+91{mobileNumber}",
            ["From"] = fromNumber,
            ["Body"] = $"Your Dairy Farm login OTP is {otp}. Valid for 5 minutes."
        });

        using var res = await client.SendAsync(req, ct);
        if (!res.IsSuccessStatusCode)
        {
            var body = await res.Content.ReadAsStringAsync(ct);
            logger.LogWarning("Twilio SMS failed ({Status}): {Body}", res.StatusCode, body);
            throw new SmsDeliveryException("Twilio द्वारे SMS पाठवताना त्रुटी आली.");
        }
    }

    private async Task SendWithMsg91Async(string mobileNumber, string otp, CancellationToken ct)
    {
        var authKey = config["Sms:ApiKey"];
        var templateId = config["Sms:Msg91TemplateId"];
        if (string.IsNullOrWhiteSpace(authKey) || string.IsNullOrWhiteSpace(templateId))
            throw new SmsNotConfiguredException("MSG91 चे ApiKey किंवा Msg91TemplateId रिक्त आहे.");

        var client = httpClientFactory.CreateClient("Sms");
        var url = $"https://control.msg91.com/api/v5/otp?template_id={Uri.EscapeDataString(templateId)}&mobile=91{mobileNumber}&otp={Uri.EscapeDataString(otp)}";
        using var req = new HttpRequestMessage(HttpMethod.Post, url);
        req.Headers.TryAddWithoutValidation("authkey", authKey);

        using var res = await client.SendAsync(req, ct);
        if (!res.IsSuccessStatusCode)
        {
            var body = await res.Content.ReadAsStringAsync(ct);
            logger.LogWarning("MSG91 SMS failed ({Status}): {Body}", res.StatusCode, body);
            throw new SmsDeliveryException("MSG91 द्वारे SMS पाठवताना त्रुटी आली.");
        }
    }

    private async Task SendWithCustomHttpAsync(string mobileNumber, string otp, CancellationToken ct)
    {
        var urlTemplate = config["Sms:WebhookUrl"];
        if (string.IsNullOrWhiteSpace(urlTemplate))
            throw new SmsNotConfiguredException("Sms:WebhookUrl रिक्त आहे.");

        var url = urlTemplate
            .Replace("{mobile}", Uri.EscapeDataString(mobileNumber), StringComparison.OrdinalIgnoreCase)
            .Replace("{otp}", Uri.EscapeDataString(otp), StringComparison.OrdinalIgnoreCase);

        var client = httpClientFactory.CreateClient("Sms");
        using var req = new HttpRequestMessage(HttpMethod.Post, url);
        var apiKey = config["Sms:ApiKey"];
        if (!string.IsNullOrWhiteSpace(apiKey))
            req.Headers.TryAddWithoutValidation("Authorization", apiKey);

        var payload = new { mobile = mobileNumber, otp, message = $"Your Dairy Farm login OTP is {otp}. Valid for 5 minutes." };
        req.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
        using var res = await client.SendAsync(req, ct);
        if (!res.IsSuccessStatusCode)
        {
            var body = await res.Content.ReadAsStringAsync(ct);
            logger.LogWarning("CustomHttp SMS failed ({Status}): {Body}", res.StatusCode, body);
            throw new SmsDeliveryException("SMS सेवा प्रतिसाद देत नाही. कृपया सेटिंग्ज तपासा.");
        }
    }

    private async Task SendWithTextbeltAsync(string mobileNumber, string otp, CancellationToken ct)
    {
        var key = string.IsNullOrWhiteSpace(config["Sms:ApiKey"]) ? "textbelt" : config["Sms:ApiKey"]!.Trim();
        var client = httpClientFactory.CreateClient("Sms");
        using var req = new HttpRequestMessage(HttpMethod.Post, "https://textbelt.com/text");
        var payload = new
        {
            phone = $"+91{mobileNumber}",
            message = $"Your Dairy Farm login OTP is {otp}. Valid for 5 minutes.",
            key
        };
        req.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
        using var res = await client.SendAsync(req, ct);
        var body = await res.Content.ReadAsStringAsync(ct);
        if (!res.IsSuccessStatusCode)
        {
            logger.LogWarning("Textbelt SMS failed ({Status}): {Body}", res.StatusCode, body);
            throw new SmsDeliveryException("Textbelt द्वारे SMS पाठवताना त्रुटी आली.");
        }

        using var doc = JsonDocument.Parse(body);
        if (doc.RootElement.TryGetProperty("success", out var okProp) && !okProp.GetBoolean())
        {
            var errMsg = doc.RootElement.TryGetProperty("error", out var errProp) ? errProp.GetString() : "Textbelt quota/delivery error.";
            logger.LogWarning("Textbelt returned success=false: {Error}", errMsg);
            throw new SmsDeliveryException($"SMS पाठवता आला नाही: {errMsg}");
        }
    }
}
