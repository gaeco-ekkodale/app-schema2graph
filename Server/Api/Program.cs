// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using Gaeco.Schema2Graph.Api.Consumers;
using Gaeco.Schema2Graph.Api.Extensions;
using Gaeco.Schema2Graph.Api.Hubs;
using Gaeco.Schema2Graph.Api.Messaging;
using Gaeco.Schema2Graph.Api.Options;
using Gaeco.Schema2Graph.Api.Services;
using Gaeco.Schema2Graph.Domain.Graph;
using Gaeco.Schema2Graph.Domain.Repositories;
using Gaeco.Schema2Graph.Domain.Schema2Graph;
using Gaeco.Schema2Graph.Infrastructure;
using Gaeco.Schema2Graph.Infrastructure.Repositories;
using FastEndpoints;
using FastEndpoints.Swagger;
using Gaeco.Graph.Projection;
using Gaeco.UseCase.Projection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

builder.Host.UseSerilog((context, logger) => logger
    .ReadFrom.Configuration(context.Configuration)
    .Enrich.FromLogContext()
    .WriteTo.Console(outputTemplate: "[{Timestamp:HH:mm:ss} {Level:u3}] {SourceContext}: {Message:lj}{NewLine}{Exception}"));

builder.Services.AddOptions<PostgresOptions>().Bind(builder.Configuration.GetSection(PostgresOptions.SectionName)).ValidateDataAnnotations().ValidateOnStart();
builder.Services.AddOptions<KeycloakOptions>()
    .Bind(builder.Configuration.GetSection(KeycloakOptions.SectionName))
    .Configure(options => options.ClientId = builder.Configuration[KafkaOptions.ClientIdVariable])
    .ValidateDataAnnotations()
    .ValidateOnStart();
// The broker and the login: the client KEYCLOAK_CLIENT_ID with KEYCLOAK_CLIENT_SECRET; without them the service does not start.
builder.Services.AddOptions<KafkaOptions>()
    .Bind(builder.Configuration.GetSection(KafkaOptions.SectionName))
    .Configure(options => options.WithClient(builder.Configuration))
    .ValidateDataAnnotations()
    .ValidateOnStart();

var vocabulary = new GraphVocabulary();
builder.Configuration.GetSection(GraphVocabulary.SectionName).Bind(vocabulary);
builder.Services.AddSingleton(vocabulary);

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddPostgres();
builder.Services.AddScoped<IProjectionRepository, ProjectionRepository>();
builder.Services.AddScoped<ICheckpointRepository, CheckpointRepository>();
builder.Services.AddScoped<IIfcFileRepository, IfcFileRepository>();
builder.Services.AddScoped<IPlantRepository, PlantRepository>();

// Writing: one snapshot batch per plant into the inbox, one Kafka transaction each. The producer is
// initialized at start, which aborts a transaction a crashed instance left open.
builder.Services.AddSingleton<InboxProducer>();
builder.Services.AddSingleton<IInboxWriter>(provider => provider.GetRequiredService<InboxProducer>());
builder.Services.AddScoped<ProjectionService>();
builder.Services.AddScoped<BuildingReadService>();
builder.Services.AddScoped<PlantService>();

// The pinned 223P (embedded) and the SHACL cache: loaded once.
builder.Services.AddSingleton(_ => S223Ontology.Instance);
builder.Services.AddSingleton(_ => SchematicMapping.LoadEmbedded());
builder.Services.AddSingleton<ShaclCache>();

// Reading: the state topics of the use cases assigned to the app's client, kept by Gaeco.Graph.Projection in
// this database; the names of the use cases by Gaeco.UseCase.Projection.
var kafka = builder.Configuration.GetSection(KafkaOptions.SectionName).Get<KafkaOptions>()?.WithClient(builder.Configuration) ?? new KafkaOptions();
builder.Services.AddGraphProjection<Schema2GraphDbContext>(o =>
{
    o.ConsumerGroup = kafka.ConsumerGroup("graph");
    o.BootstrapServers = kafka.Address;
    o.ConfigureKafka = kafka.ApplyLogin;
});
builder.Services.AddUseCaseProjection<Schema2GraphDbContext>(o =>
{
    o.ConsumerGroup = kafka.ConsumerGroup("usecase");
    o.BootstrapServers = kafka.Address;
    o.ConfigureKafka = kafka.ApplyLogin;
});
builder.Services.AddSingleton<AssignedUseCases>();

if (builder.Configuration.GetValue("Kafka:ConsumerEnabled", true))
{
    builder.Services.AddHostedService<InboxProducerStart>();
    // Registered once as itself, so the status endpoint can read its partition positions.
    builder.Services.AddSingleton<IfcFileConsumer>();
    builder.Services.AddHostedService(provider => provider.GetRequiredService<IfcFileConsumer>());
}

// Progress: how far the graph is read and a plant is sent, for the clients' snackbar.
builder.Services.AddSignalR();
builder.Services.AddSingleton<ConsumptionProgress>();
builder.Services.AddHostedService<ProgressBroadcastWorker>();

builder.Services.AddFastEndpoints();
// drawio and PDF uploads (A3 schematics are a few MB)
builder.WebHost.ConfigureKestrel(o => o.Limits.MaxRequestBodySize = 64 * 1024 * 1024);
// Enums as names in requests and responses (severity, status, kind, ...).
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter()));
if (builder.Environment.IsDevelopment())
    builder.Services.SwaggerDocument(o =>
    {
        o.ShortSchemaNames = true;
        o.DocumentSettings = s => s.Title = "Schema2Graph Service";
    });

builder.Services.AddCors(options => options.AddDefaultPolicy(policy => policy.AllowAnyOrigin().AllowAnyMethod().AllowAnyHeader()));
builder.Services.AddKeycloakAuthentication(builder.Environment);
builder.Services.AddHealthChecks();

var app = builder.Build();

var forwarded = new ForwardedHeadersOptions { ForwardedHeaders = ForwardedHeaders.XForwardedHost | ForwardedHeaders.XForwardedProto };
forwarded.KnownIPNetworks.Clear();
forwarded.KnownProxies.Clear();
app.UseForwardedHeaders(forwarded);

// Every response is served as its declared type only: an uploaded file is never sniffed into HTML.
app.Use((context, next) =>
{
    context.Response.Headers.XContentTypeOptions = "nosniff";
    return next(context);
});

app.UseSerilogRequestLogging();
app.UseCors();
app.UseAuthentication();
app.UseAuthorization();

var requireAuthentication = app.Services.GetRequiredService<IOptions<KeycloakOptions>>().Value.RequireAuthentication;
app.UseFastEndpoints(c =>
{
    c.Endpoints.RoutePrefix = "api";
    c.Endpoints.ShortNames = true;
    c.Errors.UseProblemDetails();
    c.Serializer.Options.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter());
    c.Endpoints.Configurator = ep =>
    {
        if (!requireAuthentication)
            ep.AllowAnonymous();
    };
});

if (app.Environment.IsDevelopment())
    app.UseSwaggerGen();

app.MapHealthChecks("/health").AllowAnonymous();
// Unauthenticated by design, see ProgressHub.
app.MapHub<ProgressHub>("/hubs/progress").AllowAnonymous();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<Schema2GraphDbContext>();
    if (app.Environment.IsEnvironment("Testing"))
        await db.Database.EnsureCreatedAsync();
    else
        await db.Database.MigrateAsync();
}

await app.RunAsync();

public partial class Program;
