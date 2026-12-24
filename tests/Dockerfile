# syntax=docker/dockerfile:1
# Tests mit echtem MKVToolNix und ExifTool. Aufruf aus dem Hauptordner:
#   docker build -f tests/Dockerfile .
FROM mcr.microsoft.com/dotnet/sdk:11.0

RUN apt-get update \
    && apt-get install -y --no-install-recommends mkvtoolnix libimage-exiftool-perl \
    && rm -rf /var/lib/apt/lists/*

WORKDIR /repo
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/MediaTaqqer/MediaTaqqer.csproj src/MediaTaqqer/
COPY tests/MediaTaqqer.Tests/MediaTaqqer.Tests.csproj tests/MediaTaqqer.Tests/
RUN dotnet restore tests/MediaTaqqer.Tests/MediaTaqqer.Tests.csproj

COPY src/ src/
COPY tests/ tests/
ENV MEDIATAQQER_REAL_TOOLS=1
RUN dotnet test tests/MediaTaqqer.Tests/MediaTaqqer.Tests.csproj --filter Category=RealTools
