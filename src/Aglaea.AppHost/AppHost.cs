var builder = DistributedApplication.CreateBuilder(args);

builder.AddDockerComposeEnvironment("compose");

var postgres = builder.AddPostgres("postgres")
    .WithDataVolume("aglaea-postgres");
var database = postgres.AddDatabase("aglaea-db");

var server = builder.AddProject<Projects.Aglaea_Server>("server")
    .WithReference(database)
    .WaitFor(database)
    .WithExternalHttpEndpoints();

if (builder.ExecutionContext.IsRunMode)
{
    builder.AddViteApp("web", "../../web/aglaea.client")
        .WithPnpm()
        .WithReference(server)
        .WaitFor(server);
}

builder.Build().Run();
