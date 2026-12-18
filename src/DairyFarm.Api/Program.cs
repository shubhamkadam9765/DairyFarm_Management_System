using DairyFarm.Api.Data;
using DairyFarm.Api.Services;
using Microsoft.EntityFrameworkCore;
using System.Text.Json.Serialization;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
        options.JsonSerializerOptions.ReferenceHandler = ReferenceHandler.IgnoreCycles;
    });
var signingKey = builder.Configuration["Jwt:SigningKey"] ?? "CHANGE-THIS-KEY-TO-A-LONG-RANDOM-SECRET-AT-LEAST-32-CHARS";
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options =>
{
    options.TokenValidationParameters = new TokenValidationParameters { ValidateIssuer = false, ValidateAudience = false, ValidateLifetime = true, ValidateIssuerSigningKey = true, IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey)), ClockSkew = TimeSpan.FromSeconds(30) };
});
builder.Services.AddAuthorization(options => options.FallbackPolicy = new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
builder.Services.AddMemoryCache();
builder.Services.AddHttpClient("Sms", client => client.Timeout = TimeSpan.FromSeconds(15));
builder.Services.AddSingleton<IOtpSender, SmsOtpSender>();
builder.Services.AddSingleton<IEmailOtpSender, SmtpEmailOtpSender>();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

builder.Services.AddDbContext<DairyDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("DairyDb")));

builder.Services.Configure<FileStorageOptions>(
    builder.Configuration.GetSection("FileStorage"));
builder.Services.AddScoped<IStatementFileStore, LocalStatementFileStore>();
builder.Services.AddScoped<IMilkStatementCalculator, MilkStatementCalculator>();
// OCR is intentionally an adapter interface. Register a real OCR provider before enabling OCR processing.
builder.Services.AddScoped<IStatementOcrService, SmartStatementOcrService>();

builder.Services.AddCors(options =>
{
    options.AddPolicy("AngularDev", policy =>
        policy.WithOrigins("http://localhost:4200", "https://localhost:4200")
              .AllowAnyHeader()
              .AllowAnyMethod());
});

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();
app.UseCors("AngularDev");
app.UseAuthentication();
app.UseAuthorization();
app.UseStaticFiles();
app.MapControllers();

app.MapGet("/health", () => Results.Ok(new { status = "ok" })).AllowAnonymous();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<DairyDbContext>();
    await DairyFarm.Api.Controllers.AnimalsController.EnsureAcquisitionTypeColumnAsync(db);
    await DairyFarm.Api.Controllers.FinanceController.EnsureMonthlyLedgerTableAsync(db);
}

app.Run();
