FROM mcr.microsoft.com/dotnet/sdk:10.0.401-noble AS build
WORKDIR /src

COPY global.json Directory.Build.props Directory.Packages.props MoveStack.slnx .editorconfig ./
COPY apps/api/MoveStack.Domain/MoveStack.Domain.csproj apps/api/MoveStack.Domain/
COPY apps/api/MoveStack.Application/MoveStack.Application.csproj apps/api/MoveStack.Application/
COPY apps/api/MoveStack.Infrastructure/MoveStack.Infrastructure.csproj apps/api/MoveStack.Infrastructure/
COPY apps/api/MoveStack.Api/MoveStack.Api.csproj apps/api/MoveStack.Api/
RUN dotnet restore apps/api/MoveStack.Api/MoveStack.Api.csproj

COPY apps/api/ apps/api/
COPY examples/ examples/
RUN dotnet publish apps/api/MoveStack.Api/MoveStack.Api.csproj -c Release --no-restore -o /app/publish

# The non-chiseled Noble runtime supports a curl healthcheck; the process still runs as app.
FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble AS runtime
USER root
RUN apt-get update \
    && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/*
WORKDIR /app
COPY --from=build --chown=app:app /app/publish .
ENV ASPNETCORE_URLS=http://+:8080 \
    DOTNET_EnableDiagnostics=0
EXPOSE 8080
USER app
ENTRYPOINT ["dotnet", "MoveStack.Api.dll"]
