using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Unicode;
using BulguPortal.Options;
using BulguPortal.Security;
using BulguPortal.Services.Mail;
using BulguPortal.Services.RichText;
using BulguPortal.Services.Settings;
using BulguPortal.Services.Storage;
using BulguPortal.Services.Users;
using BulguPortal.Services.Workflow;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.Negotiate;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Localization;
using Microsoft.Extensions.Hosting.WindowsServices;

// Windows servisi olarak çalışırken çalışma klasörü System32 olur; ayar dosyaları ve göreli
// veri yolları (App_Data) uygulamanın kendi klasöründen okunsun diye içerik kökü sabitlenir.
var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,
    ContentRootPath = WindowsServiceHelpers.IsWindowsService() ? AppContext.BaseDirectory : default
});

// Windows servisi desteği: servis olarak başlatılınca Servis Denetim Yöneticisi'ne bağlanır,
// hataları Olay Görüntüleyicisi'ne (Uygulama günlüğü, kaynak: BulguPortal) yazar.
// IIS altında veya komut satırından (dotnet run) çalışırken hiçbir etkisi yoktur.
builder.Services.AddWindowsService(o => o.ServiceName = "BulguPortal");

// ---------- Yapılandırma ----------
builder.Services.Configure<PortalOptions>(builder.Configuration.GetSection(PortalOptions.Section));
builder.Services.Configure<StorageOptions>(builder.Configuration.GetSection(StorageOptions.Section));
builder.Services.Configure<SmtpOptions>(builder.Configuration.GetSection(SmtpOptions.Section));
builder.Services.Configure<RoleOptions>(builder.Configuration.GetSection(RoleOptions.Section));
builder.Services.Configure<DirectoryOptions>(builder.Configuration.GetSection(DirectoryOptions.Section));
builder.Services.Configure<LookupOptions>(builder.Configuration.GetSection(LookupOptions.Section));

// Görsel yükleme boyut sınırları (Kestrel, IIS ve form okuyucu için aynı değer)
var storage = builder.Configuration.GetSection(StorageOptions.Section).Get<StorageOptions>() ?? new StorageOptions();
var maxRequestBytes = storage.MaxRequestSizeMb * 1024L * 1024L;
builder.WebHost.ConfigureKestrel(k => k.Limits.MaxRequestBodySize = maxRequestBytes);
builder.Services.Configure<IISServerOptions>(o => o.MaxRequestBodySize = maxRequestBytes);
builder.Services.Configure<FormOptions>(o =>
{
    o.MultipartBodyLengthLimit = maxRequestBytes;
    // Açıklama alanı editöre yapıştırılan görselleri (base64) taşıdığı için büyük olabilir.
    o.ValueLengthLimit = (int)Math.Min(maxRequestBytes, int.MaxValue);
});

// ---------- Kimlik doğrulama ----------
// Oturum çerezle tutulur. Giriş sayfasında iki yol var:
//   1) Kullanıcı adı + şifre → Active Directory'ye doğrulatılır (AdAuthenticator)
//   2) "Windows oturumumla giriş yap" → Negotiate (Kerberos/NTLM). IIS'te IIS'in Windows Authentication'ı kullanılır.
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(o =>
    {
        o.LoginPath = "/Account/Login";
        o.LogoutPath = "/Account/Logout";
        o.AccessDeniedPath = "/Account/AccessDenied";
        o.Cookie.Name = "BulguPortal.Auth";
        o.Cookie.HttpOnly = true;
        o.Cookie.SameSite = SameSiteMode.Lax;
        o.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        o.ExpireTimeSpan = TimeSpan.FromHours(8);
        o.SlidingExpiration = true;
    })
    .AddNegotiate();
builder.Services.AddAuthorization(o =>
{
    // Tüm sayfalar oturum ister.
    o.FallbackPolicy = o.DefaultPolicy;
    o.AddPolicy(Policies.Denetci, p => p.RequireAssertion(c => c.User.IsDenetci()));
    o.AddPolicy(Policies.Admin, p => p.RequireAssertion(c => c.User.IsAdmin()));
});
builder.Services.AddSingleton<RoleResolver>();
builder.Services.AddSingleton<AdAuthenticator>();
builder.Services.AddSingleton<LoginThrottle>();
builder.Services.AddSingleton<SignInService>();

// ---------- Uygulama servisleri ----------
builder.Services.AddMemoryCache();
builder.Services.AddSingleton<IFindingRepository, JsonFindingRepository>();
builder.Services.AddSingleton<IAttachmentStore, LocalAttachmentStore>();
builder.Services.AddSingleton<IUserDirectory, UserDirectory>();
builder.Services.AddSingleton<FindingWorkflow>();
builder.Services.AddSingleton<RichTextService>();
builder.Services.AddSingleton<LookupStore>();
builder.Services.AddSingleton<BulguPortal.Pages.Findings.AssigneeHelper>();

builder.Services.AddSingleton<MailQueue>();
builder.Services.AddSingleton<MailLog>();
builder.Services.AddSingleton<IMailSender, SmtpMailSender>();
builder.Services.AddSingleton<NotificationService>();
builder.Services.AddHostedService<MailQueueWorker>();

// Türkçe karakterler sayfa kaynağında &#x131; gibi kodlanmasın.
builder.Services.AddSingleton(HtmlEncoder.Create(UnicodeRanges.All));

builder.Services.AddRazorPages();

var app = builder.Build();

// ---------- Türkçe kültür (tarih biçimi, sıralama) ----------
var tr = new CultureInfo("tr-TR");
CultureInfo.DefaultThreadCurrentCulture = tr;
CultureInfo.DefaultThreadCurrentUICulture = tr;
app.UseRequestLocalization(new RequestLocalizationOptions
{
    DefaultRequestCulture = new RequestCulture(tr),
    SupportedCultures = [tr],
    SupportedUICultures = [tr]
});

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
}

app.Use(async (ctx, next) =>
{
    ctx.Response.Headers["X-Content-Type-Options"] = "nosniff";
    ctx.Response.Headers["X-Frame-Options"] = "SAMEORIGIN";
    ctx.Response.Headers["Referrer-Policy"] = "same-origin";
    await next();
});

app.UseStaticFiles();
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();

app.MapRazorPages();

// Görseller wwwroot'ta değil, oturum kontrolüyle buradan servis edilir.
app.MapGet("/files/{findingId}/{attachmentId}", async (
    string findingId, string attachmentId, IFindingRepository repo, IAttachmentStore store) =>
{
    var finding = await repo.GetAsync(findingId);
    var attachment = finding?.Attachments.FirstOrDefault(a => a.Id == attachmentId);
    if (finding is null || attachment is null) return Results.NotFound();

    var path = store.GetPhysicalPath(finding.Id, attachment);
    return path is null ? Results.NotFound() : Results.File(path, attachment.ContentType);
});

// Sorumlu seçerken AD'de isimle arama (form içindeki otomatik tamamlama kullanır).
app.MapGet("/api/users", (string? q, HttpContext ctx, IUserDirectory directory) =>
    Results.Ok(directory.Search(q ?? "", ctx.User.GetDomain())
        .Select(u => new { u.UserName, u.DisplayName, u.Email })));

app.Run();
