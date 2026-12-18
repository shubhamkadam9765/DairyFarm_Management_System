using System.Net;
using System.Net.Mail;

namespace DairyFarm.Api.Services;

public sealed class EmailNotConfiguredException(string message) : InvalidOperationException(message);
public sealed class EmailDeliveryException(string message) : InvalidOperationException(message);

public interface IEmailOtpSender
{
    bool IsConfigured { get; }
    Task SendOtpAsync(string toEmail, string fullName, string otp, CancellationToken ct);
}

public sealed class SmtpEmailOtpSender(
    IConfiguration config,
    ILogger<SmtpEmailOtpSender> logger) : IEmailOtpSender
{
    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(config["Email:FromEmail"]) &&
        !string.IsNullOrWhiteSpace(config["Email:AppPassword"]);

    public async Task SendOtpAsync(string toEmail, string fullName, string otp, CancellationToken ct)
    {
        var host = config["Email:SmtpHost"] ?? "smtp.gmail.com";
        var port = int.TryParse(config["Email:SmtpPort"], out var p) ? p : 587;
        var enableSsl = !bool.TryParse(config["Email:EnableSsl"], out var ssl) || ssl;
        var fromEmail = config["Email:FromEmail"]?.Trim();
        var appPassword = config["Email:AppPassword"]?.Trim();
        var fromName = config["Email:FromName"] ?? "Dairy Farm Management";

        if (string.IsNullOrWhiteSpace(fromEmail) || string.IsNullOrWhiteSpace(appPassword))
        {
            throw new EmailNotConfiguredException(
                "ईमेलवर OTP पाठवण्यासाठी src/DairyFarm.Api/appsettings.json मधील Email विभागात तुमचा Gmail पत्ता आणि १६ अंकी Google App Password सेट करा. सध्या तुम्ही 'पासवर्ड लॉगिन' वापरू शकता.");
        }

        using var message = new MailMessage
        {
            From = new MailAddress(fromEmail, fromName),
            Subject = "दुग्ध व्यवसाय प्रणाली - लॉगिन OTP",
            Body = $"""
                   नमस्कार {fullName},

                   तुमचा दुग्ध व्यवसाय व्यवस्थापन प्रणाली लॉगिन OTP: {otp}
                   हा OTP ५ मिनिटांसाठी वैध आहे. कृपया कोणालाही शेअर करू नका.
                   """,
            IsBodyHtml = false
        };
        message.To.Add(toEmail);

        using var client = new SmtpClient(host, port)
        {
            EnableSsl = enableSsl,
            UseDefaultCredentials = false,
            Credentials = new NetworkCredential(fromEmail, appPassword),
            Timeout = 15000
        };

        try
        {
            ct.ThrowIfCancellationRequested();
            await client.SendMailAsync(message, ct);
        }
        catch (SmtpException ex)
        {
            logger.LogWarning(ex, "SMTP email delivery failed for {Email}", toEmail);
            throw new EmailDeliveryException("ईमेलद्वारे OTP पाठवता आला नाही. कृपया Gmail App Password व SMTP सेटिंग्ज तपासा.");
        }
    }
}
