# Stage 1: Build & Publish
FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src

# Copy solution and project files first for better layer caching
COPY MediTrack.slnx ./
COPY src/MediTrack.Api/MediTrack.Api.csproj src/MediTrack.Api/
COPY tests/MediTrack.Tests/MediTrack.Tests.csproj tests/MediTrack.Tests/

RUN dotnet restore src/MediTrack.Api/MediTrack.Api.csproj

# Copy remaining source and publish
COPY src/ src/
RUN dotnet publish src/MediTrack.Api/MediTrack.Api.csproj \
    -c Release \
    -o /app/publish \
    --no-restore \
    /p:UseAppHost=false

# Stage 2: Minimal Runtime (non-root)
FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS runtime
WORKDIR /app

ENV ASPNETCORE_URLS=http://+:8080 \
    DOTNET_RUNNING_IN_CONTAINER=true \
    ASPNETCORE_ENVIRONMENT=Production

# Patch OS packages (fixes HIGH/CRITICAL CVEs such as glibc CVE-2026-136270)
RUN apt-get update \
    && apt-get upgrade -y --no-install-recommends \
    && rm -rf /var/lib/apt/lists/*

# Run as the built-in non-root app user
RUN mkdir -p /app && chown -R $APP_UID:$APP_UID /app
USER $APP_UID

COPY --from=build --chown=$APP_UID:$APP_UID /app/publish .

EXPOSE 8080

HEALTHCHECK --interval=30s --timeout=5s --start-period=10s --retries=3 \
    CMD ["dotnet", "--info"]

ENTRYPOINT ["dotnet", "MediTrack.Api.dll"]
