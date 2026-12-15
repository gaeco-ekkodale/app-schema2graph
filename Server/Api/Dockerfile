# Build context: the repository root (docker build -f Server/Api/Dockerfile .): the domain embeds
# ontology/vendor/223p.ttl, the pinned ASHRAE 223P (class check and SHACL shapes).
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS base
WORKDIR /app
ENV ASPNETCORE_URLS=http://+:80
EXPOSE 80

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY ["Directory.Build.props", "./"]
COPY ["Server/Directory.Build.props", "Server/"]
COPY ["Server/Api/Api.csproj", "Server/Api/"]
COPY ["Server/Events/Events.csproj", "Server/Events/"]
COPY ["Server/Domain/Domain.csproj", "Server/Domain/"]
COPY ["Server/Infrastructure/Infrastructure.csproj", "Server/Infrastructure/"]

# The gaeco packages need a NuGet config with their feed, mounted as build secret "nugetconfig"
# (_docker/nuget.config.example); without it the config of the repository is not in the context.
RUN --mount=type=secret,id=nugetconfig \
    if [ -f /run/secrets/nugetconfig ] && [ -s /run/secrets/nugetconfig ]; then \
      dotnet restore "Server/Api/Api.csproj" --configfile /run/secrets/nugetconfig; \
    else \
      dotnet restore "Server/Api/Api.csproj"; \
    fi

COPY Server/ Server/
COPY ontology/vendor/223p.ttl ontology/vendor/
COPY ontology/schema-mapping.json ontology/
COPY ontology/symbols/ ontology/symbols/

WORKDIR "/src/Server/Api"
RUN dotnet publish "Api.csproj" -c Release -o /app/publish --no-restore

FROM base AS final
WORKDIR /app
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "Gaeco.Schema2Graph.Api.dll"]
