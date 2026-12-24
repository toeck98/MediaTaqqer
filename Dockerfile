# syntax=docker/dockerfile:1

# ---- Build stage ----
FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src

# Restore first to leverage layer caching
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/MediaTaqqer.Core/MediaTaqqer.Core.csproj src/MediaTaqqer.Core/
COPY src/MediaTaqqer.Library/MediaTaqqer.Library.csproj src/MediaTaqqer.Library/
COPY src/MediaTaqqer/MediaTaqqer.csproj src/MediaTaqqer/
RUN dotnet restore src/MediaTaqqer/MediaTaqqer.csproj

COPY src/ src/
# No --no-restore: the restore above runs without .razor files and therefore misses the Blazor
# framework assets. Without blazor.web.js the UI is not interactive, so fail the build in that case.
RUN dotnet publish src/MediaTaqqer/MediaTaqqer.csproj \
    -c Release \
    --self-contained false \
    -o /app/publish \
    && test -f /app/publish/wwwroot/_framework/blazor.web.js

# ---- Runtime stage ----
FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS final

RUN apt-get update \
    && apt-get install -y --no-install-recommends mkvtoolnix libimage-exiftool-perl curl \
    && rm -rf /var/lib/apt/lists/*

WORKDIR /app
COPY --from=build /app/publish .

ENV ASPNETCORE_URLS=http://+:8080

# /data: persistent settings, /media: media library mount point
RUN mkdir -p /data /media
# .NET resolves ApplicationData from XDG_CONFIG_HOME: settings and presets end up in /data/MediaTaqqer
ENV XDG_CONFIG_HOME=/data
VOLUME ["/data", "/media"]

EXPOSE 8080

HEALTHCHECK --interval=30s --timeout=10s --start-period=30s --start-interval=2s \
    CMD curl --fail --silent --show-error http://127.0.0.1:8080/health || exit 1

ENTRYPOINT ["dotnet", "MediaTaqqer.dll"]
