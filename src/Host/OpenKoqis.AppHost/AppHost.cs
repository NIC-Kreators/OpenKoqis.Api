using OpenKoqis.AppHost.Resources;

var builder = DistributedApplication.CreateBuilder(args);

builder.AddProject<Projects.OpenKoqis_Host>("openkoqis-api")
    .WithMongo(builder)
    .WithPostgres(builder)
    .WithMqtt(builder)
    .WithGarnet(builder)
    .WithKeycloak(builder);

builder.Build().Run();
