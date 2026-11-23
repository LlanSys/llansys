using LlanSys.Web.Application.Features.Blog.Public.GetBlog;
using LlanSys.Web.Application.Features.Legal.Public.GetLegal;
using LlanSys.Web.Application.Extensions;
using LlanSys.Web.Infrastructure.Features.Captcha;
using LlanSys.Web.Infrastructure.Features.Email;
using LlanSys.Web.Infrastructure.Features.Identity;
using LlanSys.Web.Infrastructure.Features.Media;
using LlanSys.Web.Infrastructure.Features.Pdf;
using LlanSys.Web.Infrastructure.Features.Retention;
using LlanSys.Web.Infrastructure.Features.Trials;
using LlanSys.Web.Infrastructure.Features.Seo;
using LlanSys.Web.Application.Features.Seo.Common;
using LlanSys.Web.Application.Features.Seo.Public.SiteMap;
using LlanSys.Web.Persistence;
using LlanSys.Web.SharedKernel.Components.Hosting;
using LlanSys.Web.SharedKernel.Security;
using LlanSys.Web.SharedKernel.Web;
using LlanSys.Web.Persistence.DataContext;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

builder.Host.UseSerilog((context, services, configuration) => configuration
    .ReadFrom
    .Configuration(context.Configuration)
    .ReadFrom
    .Services(services)
    .Enrich
    .FromLogContext()
    .WriteTo
    .Console(
        // {RequestReference} is the code shown on the error page, so a visitor's report can be found in the logs.
        outputTemplate: "[{Timestamp:HH:mm:ss} {Level:u3}] {RequestReference} {Message:lj}{NewLine}{Exception}",
        formatProvider: System.Globalization.CultureInfo.InvariantCulture));

builder.Services.AddSingleton(TimeProvider.System);

// Keys that protect sign-in cookies and form tokens must survive restarts and be shared by every instance:
// DataProtection:Store = Database (any host, recommended) or a folder via DataProtection:KeysPath (Docker volume).
var dataProtection = builder.Services.AddDataProtection().SetApplicationName("LlanSys");
if (builder.Configuration["DataProtection:KeysPath"] is { Length: > 0 } keysPath)
{
    dataProtection.PersistKeysToFileSystem(new DirectoryInfo(keysPath));
}
else if (builder.Configuration["DataProtection:Store"] == "Database")
{
    dataProtection.PersistKeysToDbContext<ApplicationDBContext>();
}

// Behind Caddy, Cloudflare or the Azure Container Apps ingress: read the real visitor IP from trusted proxies only.
var reverseProxy = builder.Configuration.GetSection(ReverseProxySettings.SectionName).Get<ReverseProxySettings>() ?? new ReverseProxySettings();
if (reverseProxy.Enabled)
{
    builder.Services.Configure<ForwardedHeadersOptions>(options => ReverseProxySettings.Apply(options, reverseProxy));
}

builder.Services.AddPersistence(builder.Configuration);
builder.Services.AddSecurityHeaders(builder.Configuration);
builder.Services.AddRequestRateLimiting(builder.Configuration);
builder.Services.AddSingleton<FormGuard>();
builder.Services.AddEmail(builder.Configuration, builder.Environment);
builder.Services.AddCaptcha(builder.Configuration, builder.Environment);
builder.Services.AddMedia(builder.Configuration);
builder.Services.AddTrials(builder.Configuration);
builder.Services.AddRetention(builder.Configuration);
builder.Services.AddPdf();
builder.Services.AddSeo();

if (builder.Environment.IsProduction() && string.IsNullOrWhiteSpace(builder.Configuration["Platform:IpHashPepper"]))
{
    throw new InvalidOperationException("Platform:IpHashPepper must be set in Production (a long random secret used to hash visitor IPs).");
}

builder.Services.AddStaffIdentity();
builder.Services.AddApplicationOperations();
builder.Services.AddRazorComponents().AddInteractiveServerComponents();

var app = builder.Build();

await app.InitializeBootstrapAdminAsync();
await app.SeedProductCatalogueAsync();

if (reverseProxy.Enabled)
{
    app.UseForwardedHeaders();
}

// First, so error pages and status-code pages also carry the reference ID and security headers.
app.UseMiddleware<RequestReferenceMiddleware>();
app.UseMiddleware<SecurityHeadersMiddleware>();
app.UseMiddleware<RedirectMiddleware>();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}

app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseHttpsRedirection();
app.UseSerilogRequestLogging();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.UseMiddleware<StaffMfaEnforcementMiddleware>();
app.UseAntiforgery();

app.MapStaticAssets();
app.MapHealthChecks("/health/live", new() { Predicate = _ => false });
app.MapHealthChecks("/health/ready", new() { Predicate = r => r.Tags.Contains("ready") });
app.MapAccountEndpoints();
app.MapCspReportEndpoint();
app.MapMediaEndpoint();
app.MapSeoEndpoints();
app.MapLegalPdfEndpoints();
app.MapBlogFeed();
app.MapShareImageEndpoints();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

await app.RunAsync();

public partial class Program;
