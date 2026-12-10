using OpenKoqis.AppHost.Resources;

var builder = DistributedApplication.CreateBuilder(args);

builder.AddProject<Projects.OpenKoqis_Server>("openkoqis-api")
    .WithEnvironment("Humans__Database__MigrateOnStartup", "true")
    .WithMongo(builder)
    .WithPostgres(builder)
    .WithMqtt(builder)
    .WithGarnet(builder)
    .WithKeycloak(builder);

builder.Build().Run();
