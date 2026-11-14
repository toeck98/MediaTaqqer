# syntax=docker/dockerfile:1

# ---- Build stage ----
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Restore first to leverage layer caching
COPY src/MediaTaqqer/MediaTaqqer.csproj src/MediaTaqqer/
RUN dotnet restore src/MediaTaqqer/MediaTaqqer.csproj

COPY src/ src/
RUN dotnet publish src/MediaTaqqer/MediaTaqqer.csproj \
    -c Release \
    --no-restore \
    --self-contained false \
    -o /app/publish

# ---- Runtime stage ----
FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS final

RUN apt-get update \
    && apt-get install -y --no-install-recommends mkvtoolnix libimage-exiftool-perl \
    && rm -rf /var/lib/apt/lists/*

WORKDIR /app
COPY --from=build /app/publish .

ENV ASPNETCORE_URLS=http://+:8080

# /data: persistent settings, /media: media library mount point
RUN mkdir -p /data /media
VOLUME ["/data", "/media"]

EXPOSE 8080

ENTRYPOINT ["dotnet", "MediaTaqqer.dll"]
