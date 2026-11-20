using LlanSys.Web.Application.Extensions;
using LlanSys.Web.Infrastructure.Features.Identity;
using LlanSys.Web.Persistence;
using LlanSys.Web.SharedKernel.Components.Hosting;
using Microsoft.AspNetCore.DataProtection;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

builder.Host.UseSerilog((context, services, configuration) => configuration
    .ReadFrom.Configuration(context.Configuration)
    .ReadFrom.Services(services)
    .Enrich.FromLogContext()
    .WriteTo.Console(formatProvider: System.Globalization.CultureInfo.InvariantCulture));

builder.Services.AddSingleton(TimeProvider.System);

// Containers lose in-memory keys on rebuild, which would sign everyone out and break antiforgery tokens.
if (builder.Configuration["DataProtection:KeysPath"] is { Length: > 0 } keysPath)
{
    builder.Services.AddDataProtection()
        .SetApplicationName("LlanSys")
        .PersistKeysToFileSystem(new DirectoryInfo(keysPath));
}
builder.Services.AddPersistence(builder.Configuration);
builder.Services.AddStaffIdentity();
builder.Services.AddApplicationOperations();
builder.Services.AddRazorComponents().AddInteractiveServerComponents();

var app = builder.Build();

await app.InitializeBootstrapAdminAsync();
await app.SeedProductCatalogueAsync();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}

app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseHttpsRedirection();
app.UseSerilogRequestLogging();
app.UseAuthentication();
app.UseAuthorization();
app.UseMiddleware<StaffMfaEnforcementMiddleware>();
app.UseAntiforgery();

app.MapStaticAssets();
app.MapHealthChecks("/health/live", new() { Predicate = _ => false });
app.MapHealthChecks("/health/ready", new() { Predicate = r => r.Tags.Contains("ready") });
app.MapAccountEndpoints();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

await app.RunAsync();

public partial class Program;
