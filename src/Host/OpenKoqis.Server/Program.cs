using DotNetEnv.Configuration;
using Microsoft.AspNetCore.HttpOverrides;
using OpenKoqis.Demo;
using OpenKoqis.Humans.HttpApi;
using OpenKoqis.Server.Extensions;
using OpenKoqis.Server.Mqtt;
using OpenKoqis.Shared.HttpApi;
using OpenKoqis.Shared.HttpApi.OpenApi;
using OpenKoqis.Shared.HttpApi.Versioning;
using OpenKoqis.Shared.Infrastructure;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

builder.WebHost.CaptureStartupErrors(true);
builder.WebHost.UseSetting("detailedErrors", "true");

builder.Configuration
    .AddEnvironmentVariables()
    .AddDotNetEnv();

builder.Host.UseSerilog((context, configuration) =>
                            configuration.ReadFrom.Configuration(context.Configuration));

builder.Services.AddDbContext(builder.Configuration);

builder.Services.AddSharedInfrastructure(builder.Configuration);
builder.Services.AddSharedHttpApiSettings();
builder.Services.AddHumans(builder.Configuration);
builder.Services.AddDemo(builder.Configuration);

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    if (builder.Environment.IsDevelopment())
    {
        options.KnownIPNetworks.Clear();
        options.KnownProxies.Clear();
    }
});

builder.Services.AddOpenKoqisCors(builder.Configuration);
builder.Services.AddControllers();
builder.Services.AddOpenKoqisOpenApi();
builder.Services.AddMediator(cfg => cfg.ServiceLifetime = ServiceLifetime.Scoped);
builder.Services.AddScoped<MqttClientService>();

var app = builder.Build();

app.MapDefaultEndpoints();

app.UseForwardedHeaders();
app.UseSerilogRequestLogging();
app.UseExceptionHandler();
app.UseCors();

app.UseRequestLocalization();
app.UseAuthentication();
app.UseAuthorization();

app.AddScalar();
app.MapApiVersionDiscovery();
app.MapControllers();
app.MapHumans();
app.MapDemo();

app.Run();
