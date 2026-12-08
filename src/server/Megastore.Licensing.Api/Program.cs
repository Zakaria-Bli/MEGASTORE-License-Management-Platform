using Megastore.Licensing.Api.Registry;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddHealthChecks();
var connection = builder.Configuration.GetConnectionString("Registry");
var staffKey = builder.Configuration["Registry:StaffKey"];
var registryEnabled = builder.Environment.IsDevelopment() && !string.IsNullOrWhiteSpace(connection);
if (registryEnabled)
{
    if (string.IsNullOrWhiteSpace(staffKey) || staffKey.Length < 32)
        throw new InvalidOperationException("Configure a development registry staff key of at least 32 characters.");
    builder.Services.AddDbContext<RegistryStore>(options => options.UseNpgsql(connection));
}

var app = builder.Build();

app.MapHealthChecks("/health");
if (registryEnabled)
{
    app.UseStaticFiles();
    app.MapGet("/staff", () => Results.Redirect("/staff/index.html"));
    app.MapLocalRegistry(staffKey!);
}

app.Run();
