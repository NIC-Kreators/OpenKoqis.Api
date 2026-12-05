using DotNetEnv.Configuration;
using OpenKoqis.Host.Extensions;
using OpenKoqis.Host.Mqtt;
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

builder.Services.AddControllers();
builder.Services.AddOpenApi();
builder.Services.AddMediator(cfg => cfg.ServiceLifetime = ServiceLifetime.Scoped);
builder.Services.AddScoped<MqttClientService>();

var app = builder.Build();

app.MapDefaultEndpoints();

app.UseSerilogRequestLogging();

app.AddScalar();
app.MapControllers();

app.Run();
