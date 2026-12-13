using OpenKoqis.AppHost.Resources;

var builder = DistributedApplication.CreateBuilder(args);

builder.AddDotnetProject("openkoqis-api", "../OpenKoqis.Server/OpenKoqis.Server.csproj")
    .WithEnvironment("Humans__Database__MigrateOnStartup", "true")
    .WithMongo(builder)
    .WithPostgres(builder, out var postgres)
    .WithMqtt(builder)
    .WithGarnet(builder)
    .WithKratos(builder, postgres);

builder.Build().Run();
