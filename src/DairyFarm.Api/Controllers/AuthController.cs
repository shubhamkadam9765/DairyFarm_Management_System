using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Mail;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using DairyFarm.Api.Data;
using DairyFarm.Api.Entities;
using DairyFarm.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.IdentityModel.Tokens;

namespace DairyFarm.Api.Controllers;

[ApiController]
[Route("api/auth")]
public partial class AuthController(
    DairyDbContext db,
    IConfiguration config,
    IMemoryCache cache,
    IOtpSender otpSender,
    IEmailOtpSender emailOtpSender) : ControllerBase
{
    public record RegisterRequest(
        string FullName,
        string Email,
        string MobileNumber,
        string Username,
        string Password,
        string CaptchaId,
        string CaptchaCode);

    public record LoginRequest(string Username, string Password, string? CaptchaId = null, string? CaptchaCode = null);
    public record RequestOtpDto(string? Contact, string? MobileNumber, string? Email, string CaptchaId, string CaptchaCode);
    public record VerifyOtpDto(string? Contact, string? MobileNumber, string? Email, string Otp);

    private sealed class OtpState
    {
        public required byte[] Salt { get; init; }
        public required byte[] Hash { get; init; }
        public required string SubjectName { get; init; }
        public string? MobileNumber { get; init; }
        public int AttemptsRemaining { get; set; }
        public DateTimeOffset CooldownUntil { get; init; }
    }

    [HttpGet("captcha")]
    [AllowAnonymous]
    public IActionResult GetCaptcha()
    {
        const string alphabet = "23456789ABCDEFGHJKLMNPQRSTUVWXYZ";
        var chars = new char[6];
        for (var i = 0; i < chars.Length; i++)
            chars[i] = alphabet[RandomNumberGenerator.GetInt32(alphabet.Length)];

        var code = new string(chars);
        var captchaId = Guid.NewGuid().ToString("N");
        cache.Set($"captcha:{captchaId}", code, TimeSpan.FromMinutes(5));

        var svg = BuildCaptchaSvg(code);
        var imageDataUrl = "data:image/svg+xml;base64," + Convert.ToBase64String(Encoding.UTF8.GetBytes(svg));
        return Ok(new { captchaId, imageDataUrl, expiresInSeconds = 300 });
    }

    [HttpPost("register")]
    [AllowAnonymous]
    public async Task<IActionResult> Register(RegisterRequest request, CancellationToken ct)
    {
        if (!ValidateAndConsumeCaptcha(request.CaptchaId, request.CaptchaCode, out var captchaError))
            return BadRequest(new { message = captchaError });

        var fullName = (request.FullName ?? "").Trim();
        var email = NormalizeEmail(request.Email);
        var username = (request.Username ?? "").Trim();
        var mobile = NormalizeIndianMobile(request.MobileNumber);
        var password = request.Password ?? "";

        if (fullName.Length < 2)
            return BadRequest(new { message = "कृपया तुमचे पूर्ण नाव टाका." });
        if (email is null)
            return BadRequest(new { message = "कृपया वैध ईमेल पत्ता टाका (उदा. name@gmail.com)." });
        if (mobile is null)
            return BadRequest(new { message = "कृपया १० अंकी वैध मोबाईल नंबर टाका (उदा. 9876543210)." });
        if (username.Length < 3 || username.Length > 80)
            return BadRequest(new { message = "वापरकर्तानाव किमान ३ अक्षरांचे असावे." });
        if (password.Length < 6)
            return BadRequest(new { message = "पासवर्ड किमान ६ अक्षरांचा असावा." });

        var defaultAdmin = config["Admin:Username"] ?? "admin";
        if (string.Equals(username, defaultAdmin, StringComparison.OrdinalIgnoreCase))
            return Conflict(new { message = $"'{username}' वापरकर्तानाव राखीव आहे. कृपया वेगळे वापरकर्तानाव निवडा." });

        if (await db.AppUsers.AnyAsync(x => x.Username == username, ct))
            return Conflict(new { message = $"वापरकर्तानाव '{username}' आधीच नोंदवलेले आहे." });

        if (await db.AppUsers.AnyAsync(x => x.MobileNumber == mobile, ct))
            return Conflict(new { message = $"मोबाईल नंबर '{mobile}' आधीच नोंदवलेला आहे. कृपया लॉगिन करा." });

        if (await db.AppUsers.AnyAsync(x => x.Email == email, ct))
            return Conflict(new { message = $"ईमेल '{email}' आधीच नोंदवलेला आहे. कृपया लॉगिन करा." });

        var saltBytes = RandomNumberGenerator.GetBytes(16);
        var hashBytes = Rfc2898DeriveBytes.Pbkdf2(password, saltBytes, 210000, HashAlgorithmName.SHA256, 32);

        var user = new AppUser
        {
            FullName = fullName,
            Email = email,
            Username = username,
            MobileNumber = mobile,
            PasswordSalt = Convert.ToBase64String(saltBytes),
            PasswordHash = Convert.ToBase64String(hashBytes),
            Role = "Admin",
            IsActive = true
        };

        db.AppUsers.Add(user);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException sqlEx && (sqlEx.Number == 2627 || sqlEx.Number == 2601))
        {
            return Conflict(new { message = "वापरकर्तानाव, ईमेल किंवा मोबाईल नंबर आधीच नोंदवलेला आहे." });
        }

        return Created("", new
        {
            message = "नोंदणी यशस्वी झाली! कृपया आता लॉगिन करा.",
            user.UserId,
            user.FullName,
            user.Email,
            user.Username,
            user.MobileNumber
        });
    }

    [HttpPost("request-otp")]
    [AllowAnonymous]
    public async Task<IActionResult> RequestOtp(RequestOtpDto request, CancellationToken ct)
    {
        if (!ValidateAndConsumeCaptcha(request.CaptchaId, request.CaptchaCode, out var captchaError))
            return BadRequest(new { message = captchaError });

        var rawContact = (request.Contact ?? request.Email ?? request.MobileNumber ?? "").Trim();
        if (string.IsNullOrWhiteSpace(rawContact))
            return BadRequest(new { message = "कृपया नोंदणीकृत ईमेल पत्ता किंवा १० अंकी मोबाईल नंबर टाका." });

        var isEmail = rawContact.Contains('@');
        string normalizedContact;
        AppUser? registeredUser;

        if (isEmail)
        {
            var email = NormalizeEmail(rawContact);
            if (email is null)
                return BadRequest(new { message = "कृपया वैध ईमेल पत्ता टाका (उदा. name@gmail.com)." });

            registeredUser = await db.AppUsers
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.Email == email && x.IsActive, ct);

            var configuredEmail = NormalizeEmail(config["Admin:Email"]);
            if (registeredUser is null && !string.Equals(configuredEmail, email, StringComparison.Ordinal))
                return NotFound(new { message = "हा ईमेल पत्ता नोंदणीकृत नाही. कृपया आधी नोंदणी (Register) करा." });

            normalizedContact = email;
        }
        else
        {
            var mobile = NormalizeIndianMobile(rawContact);
            if (mobile is null)
                return BadRequest(new { message = "कृपया वैध ईमेल पत्ता किंवा १० अंकी मोबाईल नंबर टाका." });

            registeredUser = await db.AppUsers
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.MobileNumber == mobile && x.IsActive, ct);

            var configuredAllowed = (config["Admin:MobileNumber"] ?? "")
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(NormalizeIndianMobile)
                .Where(x => x is not null)
                .ToHashSet(StringComparer.Ordinal);

            if (registeredUser is null && !configuredAllowed.Contains(mobile))
                return NotFound(new { message = "हा मोबाईल नंबर नोंदणीकृत नाही. कृपया आधी नोंदणी (Register) करा." });

            normalizedContact = mobile;
        }

        var cacheKey = $"otp:{normalizedContact}";
        if (cache.TryGetValue<OtpState>(cacheKey, out var existing) &&
            existing is not null &&
            existing.CooldownUntil > DateTimeOffset.UtcNow)
        {
            var waitSec = Math.Max(1, (int)Math.Ceiling((existing.CooldownUntil - DateTimeOffset.UtcNow).TotalSeconds));
            return StatusCode(429, new { message = $"कृपया नवीन OTP साठी {waitSec} सेकंद थांबा." });
        }

        var otp = RandomNumberGenerator.GetInt32(100000, 1000000).ToString(CultureInfo.InvariantCulture);
        var salt = RandomNumberGenerator.GetBytes(16);
        var hash = HashOtp(otp, salt);

        cache.Set(cacheKey, new OtpState
        {
            Salt = salt,
            Hash = hash,
            SubjectName = registeredUser?.Username ?? normalizedContact,
            MobileNumber = registeredUser?.MobileNumber ?? (!isEmail ? normalizedContact : null),
            AttemptsRemaining = 5,
            CooldownUntil = DateTimeOffset.UtcNow.AddSeconds(20)
        }, TimeSpan.FromMinutes(5));

        string deliveryMessage;
        try
        {
            if (isEmail)
            {
                await emailOtpSender.SendOtpAsync(
                    normalizedContact,
                    registeredUser?.FullName ?? normalizedContact,
                    otp,
                    ct);
                deliveryMessage = $"ईमेल {MaskEmail(normalizedContact)} वर ६ अंकी OTP पाठवला आहे.";
            }
            else if (!string.IsNullOrWhiteSpace(config["Sms:Provider"]))
            {
                await otpSender.SendOtpAsync(normalizedContact, otp, ct);
                deliveryMessage = $"मोबाईल नंबर ******{normalizedContact[^4..]} वर ६ अंकी OTP पाठवला आहे.";
            }
            else if (!string.IsNullOrWhiteSpace(registeredUser?.Email) && emailOtpSender.IsConfigured)
            {
                await emailOtpSender.SendOtpAsync(registeredUser.Email, registeredUser.FullName, otp, ct);
                deliveryMessage = $"तुमच्या नोंदणीकृत ईमेल ({MaskEmail(registeredUser.Email)}) वर ६ अंकी OTP पाठवला आहे.";
            }
            else
            {
                cache.Remove(cacheKey);
                return StatusCode(503, new
                {
                    message = "मोफत ईमेल OTP साठी src/DairyFarm.Api/appsettings.json मधील Email विभागात Gmail आणि App Password सेट करा (किंवा 'पासवर्ड लॉगिन' वापरा)."
                });
            }
        }
        catch (Exception ex) when (ex is EmailNotConfiguredException or SmsNotConfiguredException)
        {
            cache.Remove(cacheKey);
            return StatusCode(503, new { message = ex.Message });
        }
        catch (Exception ex) when (ex is EmailDeliveryException or SmsDeliveryException)
        {
            cache.Remove(cacheKey);
            return StatusCode(502, new { message = ex.Message });
        }

        return Ok(new
        {
            message = deliveryMessage,
            contact = normalizedContact,
            expiresInSeconds = 300
        });
    }

    [HttpPost("verify-otp")]
    [AllowAnonymous]
    public IActionResult VerifyOtp(VerifyOtpDto request)
    {
        var rawContact = (request.Contact ?? request.Email ?? request.MobileNumber ?? "").Trim();
        var normalizedContact = rawContact.Contains('@')
            ? NormalizeEmail(rawContact)
            : NormalizeIndianMobile(rawContact);

        if (normalizedContact is null)
            return BadRequest(new { message = "कृपया वैध ईमेल पत्ता किंवा १० अंकी मोबाईल नंबर टाका." });

        var otp = (request.Otp ?? "").Trim();
        if (!SixDigitOtpRegex().IsMatch(otp))
            return BadRequest(new { message = "कृपया ६ अंकी वैध OTP टाका." });

        var cacheKey = $"otp:{normalizedContact}";
        if (!cache.TryGetValue<OtpState>(cacheKey, out var state) || state is null)
            return Unauthorized(new { message = "OTP कालबाह्य झाला आहे किंवा सापडला नाही. कृपया नवीन OTP मागवा." });

        var actualHash = HashOtp(otp, state.Salt);
        if (!CryptographicOperations.FixedTimeEquals(actualHash, state.Hash))
        {
            state.AttemptsRemaining--;
            if (state.AttemptsRemaining <= 0)
            {
                cache.Remove(cacheKey);
                return Unauthorized(new { message = "चुकीच्या प्रयत्नांमुळे OTP रद्द झाला आहे. कृपया नवीन OTP मागवा." });
            }
            return Unauthorized(new { message = $"OTP चुकीचा आहे. उरलेले प्रयत्न: {state.AttemptsRemaining}" });
        }

        cache.Remove(cacheKey);
        var token = IssueJwtToken(state.SubjectName, state.MobileNumber);
        return Ok(new { token, username = state.SubjectName, mobileNumber = state.MobileNumber });
    }

    [HttpPost("login")]
    [AllowAnonymous]
    public async Task<IActionResult> Login(LoginRequest request, CancellationToken ct)
    {
        if ((request.CaptchaId is not null || request.CaptchaCode is not null) &&
            !ValidateAndConsumeCaptcha(request.CaptchaId, request.CaptchaCode, out var captchaError))
        {
            return BadRequest(new { message = captchaError });
        }

        var inputUser = (request.Username ?? "").Trim();
        var normalizedMobile = NormalizeIndianMobile(inputUser);
        var normalizedEmail = NormalizeEmail(inputUser);

        var dbUser = await db.AppUsers.AsNoTracking().FirstOrDefaultAsync(
            x => x.IsActive &&
                 (x.Username == inputUser ||
                  (normalizedMobile != null && x.MobileNumber == normalizedMobile) ||
                  (normalizedEmail != null && x.Email == normalizedEmail)),
            ct);

        if (dbUser is not null)
        {
            var actualDbHash = Convert.ToBase64String(Rfc2898DeriveBytes.Pbkdf2(
                request.Password,
                Convert.FromBase64String(dbUser.PasswordSalt),
                210000,
                HashAlgorithmName.SHA256,
                32));
            if (!CryptographicOperations.FixedTimeEquals(
                    Encoding.UTF8.GetBytes(actualDbHash),
                    Encoding.UTF8.GetBytes(dbUser.PasswordHash)))
            {
                return Unauthorized(new { message = "वापरकर्तानाव किंवा पासवर्ड चुकीचा आहे." });
            }

            var userToken = IssueJwtToken(dbUser.Username, dbUser.MobileNumber);
            return Ok(new { token = userToken, username = dbUser.Username, mobileNumber = dbUser.MobileNumber });
        }

        var username = config["Admin:Username"] ?? "admin";
        var salt = config["Admin:PasswordSalt"];
        var expected = config["Admin:PasswordHash"];
        if (string.IsNullOrWhiteSpace(salt) || string.IsNullOrWhiteSpace(expected))
            return StatusCode(503, new { message = "प्रशासकाचा पासवर्ड सेट केलेला नाही. README मधील सूचना पहा." });
        var actual = Convert.ToBase64String(Rfc2898DeriveBytes.Pbkdf2(request.Password, Convert.FromBase64String(salt), 210000, HashAlgorithmName.SHA256, 32));
        if (!string.Equals(inputUser, username, StringComparison.Ordinal) || !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(actual), Encoding.UTF8.GetBytes(expected)))
            return Unauthorized(new { message = "वापरकर्तानाव किंवा पासवर्ड चुकीचा आहे." });

        var token = IssueJwtToken(username, null);
        return Ok(new { token, username });
    }

    private string IssueJwtToken(string subjectName, string? mobile)
    {
        var keyText = config["Jwt:SigningKey"] ?? "CHANGE-THIS-KEY-TO-A-LONG-RANDOM-SECRET-AT-LEAST-32-CHARS";
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(keyText));
        var claims = new List<Claim>
        {
            new(ClaimTypes.Name, subjectName),
            new(ClaimTypes.Role, "Admin")
        };
        if (!string.IsNullOrWhiteSpace(mobile))
            claims.Add(new Claim(ClaimTypes.MobilePhone, mobile));

        var token = new JwtSecurityToken(
            claims: claims,
            expires: DateTime.UtcNow.AddHours(10),
            signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));
        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private bool ValidateAndConsumeCaptcha(string? captchaId, string? captchaCode, out string error)
    {
        error = "";
        if (string.IsNullOrWhiteSpace(captchaId) || string.IsNullOrWhiteSpace(captchaCode))
        {
            error = "कृपया कॅप्चा कोड भरा.";
            return false;
        }

        var key = $"captcha:{captchaId.Trim()}";
        if (!cache.TryGetValue<string>(key, out var expected) || string.IsNullOrWhiteSpace(expected))
        {
            error = "कॅप्चा कालबाह्य झाला आहे. कृपया नवीन कॅप्चा लोड करा.";
            return false;
        }

        cache.Remove(key);
        var actual = captchaCode.Trim().ToUpperInvariant();
        if (!CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(actual), Encoding.UTF8.GetBytes(expected)))
        {
            error = "कॅप्चा कोड चुकीचा आहे. कृपया पुन्हा प्रयत्न करा.";
            return false;
        }
        return true;
    }

    private static byte[] HashOtp(string otp, byte[] salt)
    {
        var input = Encoding.UTF8.GetBytes(otp);
        var combined = new byte[salt.Length + input.Length];
        Buffer.BlockCopy(salt, 0, combined, 0, salt.Length);
        Buffer.BlockCopy(input, 0, combined, salt.Length, input.Length);
        return SHA256.HashData(combined);
    }

    private static string? NormalizeIndianMobile(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var digits = new string(raw.Where(char.IsDigit).ToArray());
        if (digits.Length == 12 && digits.StartsWith("91", StringComparison.Ordinal))
            digits = digits[2..];
        else if (digits.Length == 11 && digits.StartsWith('0'))
            digits = digits[1..];
        return IndianMobileRegex().IsMatch(digits) ? digits : null;
    }

    private static string? NormalizeEmail(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var trimmed = raw.Trim().ToLowerInvariant();
        return MailAddress.TryCreate(trimmed, out var addr) && addr.Address.Contains('.') ? addr.Address : null;
    }

    private static string MaskEmail(string email)
    {
        var at = email.IndexOf('@');
        if (at <= 2) return "***" + email[at..];
        return email[..2] + new string('*', Math.Min(5, at - 2)) + email[at..];
    }

    private static string BuildCaptchaSvg(string code)
    {
        var sb = new StringBuilder();
        sb.Append("""<svg xmlns="http://www.w3.org/2000/svg" width="190" height="54" viewBox="0 0 190 54">""");
        sb.Append("""<defs><linearGradient id="bg" x1="0" y1="0" x2="1" y2="1"><stop offset="0%" stop-color="#eaf4ed"/><stop offset="100%" stop-color="#d6e9dc"/></linearGradient></defs>""");
        sb.Append("""<rect width="190" height="54" rx="10" fill="url(#bg)" stroke="#b7d2c0"/>""");

        for (var i = 0; i < 4; i++)
        {
            var x1 = RandomNumberGenerator.GetInt32(0, 60);
            var y1 = RandomNumberGenerator.GetInt32(6, 48);
            var x2 = RandomNumberGenerator.GetInt32(130, 190);
            var y2 = RandomNumberGenerator.GetInt32(6, 48);
            sb.Append($"""<line x1="{x1}" y1="{y1}" x2="{x2}" y2="{y2}" stroke="#8ab59a" stroke-width="1.3" opacity="0.65"/>""");
        }

        for (var i = 0; i < code.Length; i++)
        {
            var x = 22 + i * 26 + RandomNumberGenerator.GetInt32(-2, 3);
            var y = 34 + RandomNumberGenerator.GetInt32(-4, 5);
            var rot = RandomNumberGenerator.GetInt32(-16, 17);
            var safeChar = WebUtility.HtmlEncode(code[i].ToString());
            sb.Append($"""<text x="{x}" y="{y}" font-family="Manrope,Segoe UI,sans-serif" font-size="24" font-weight="800" fill="#174a34" transform="rotate({rot} {x} {y})">{safeChar}</text>""");
        }

        sb.Append("</svg>");
        return sb.ToString();
    }

    [GeneratedRegex(@"^[6-9]\d{9}$")]
    private static partial Regex IndianMobileRegex();

    [GeneratedRegex(@"^\d{6}$")]
    private static partial Regex SixDigitOtpRegex();
}
