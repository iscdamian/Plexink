# syntax=docker/dockerfile:1
# Multi-stage build for the PlexInk API and Worker.
#   docker build --target api    -t plexink-api    backend
#   docker build --target worker -t plexink-worker backend
# Behind a package proxy, pass --build-arg NUGET_SOURCE=<v3 index url>; it replaces nuget.org.

ARG DOTNET_VERSION=10.0

FROM mcr.microsoft.com/dotnet/sdk:${DOTNET_VERSION} AS build
ARG NUGET_SOURCE=""
WORKDIR /src

COPY nuget.config Directory.Build.props ./
COPY src/PlexInk.Core/PlexInk.Core.csproj src/PlexInk.Core/
COPY src/PlexInk.Api/PlexInk.Api.csproj src/PlexInk.Api/
COPY src/PlexInk.Worker/PlexInk.Worker.csproj src/PlexInk.Worker/

# <clear/> also drops the SDK image's user-level nuget.org source (used for restore and audit).
RUN if [ -n "$NUGET_SOURCE" ]; then \
      printf '<?xml version="1.0" encoding="utf-8"?>\n<configuration>\n  <packageSources>\n    <clear />\n    <add key="proxy" value="%s" />\n  </packageSources>\n  <auditSources>\n    <clear />\n    <add key="proxy" value="%s" />\n  </auditSources>\n</configuration>\n' "$NUGET_SOURCE" "$NUGET_SOURCE" > nuget.config; \
    fi && \
    dotnet restore src/PlexInk.Api/PlexInk.Api.csproj && \
    dotnet restore src/PlexInk.Worker/PlexInk.Worker.csproj

COPY src/ src/
RUN dotnet publish src/PlexInk.Api/PlexInk.Api.csproj -c Release --no-restore -o /out/api /p:UseAppHost=false && \
    dotnet publish src/PlexInk.Worker/PlexInk.Worker.csproj -c Release --no-restore -o /out/worker /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:${DOTNET_VERSION} AS runtime-base
ENV ASPNETCORE_HTTP_PORTS=8080 \
    DOTNET_RUNNING_IN_CONTAINER=true \
    DOTNET_gcServer=0
# tzdata: IANA zones for artist time zones (America/Chicago, America/Mexico_City, ...).
RUN apt-get update && apt-get install -y --no-install-recommends curl tzdata && rm -rf /var/lib/apt/lists/*
WORKDIR /app
EXPOSE 8080
USER $APP_UID

FROM runtime-base AS api
COPY --from=build --chown=$APP_UID /out/api ./
HEALTHCHECK --interval=15s --timeout=5s --start-period=30s --retries=5 \
  CMD curl -fsS http://localhost:8080/health/live || exit 1
ENTRYPOINT ["dotnet", "PlexInk.Api.dll"]

FROM runtime-base AS worker
COPY --from=build --chown=$APP_UID /out/worker ./
ENTRYPOINT ["dotnet", "PlexInk.Worker.dll"]
