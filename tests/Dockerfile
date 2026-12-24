# syntax=docker/dockerfile:1
# Tests mit echtem MKVToolNix und ExifTool, ffmpeg erzeugt die Testvideos. Aufruf aus dem Hauptordner:
#   docker build -f tests/Dockerfile .
FROM mcr.microsoft.com/dotnet/sdk:11.0

RUN apt-get update \
    && apt-get install -y --no-install-recommends mkvtoolnix libimage-exiftool-perl ffmpeg \
    && rm -rf /var/lib/apt/lists/*

WORKDIR /repo
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/MediaTaqqer.Core/MediaTaqqer.Core.csproj src/MediaTaqqer.Core/
COPY src/MediaTaqqer.Library/MediaTaqqer.Library.csproj src/MediaTaqqer.Library/
COPY tests/MediaTaqqer.Library.Tests/MediaTaqqer.Library.Tests.csproj tests/MediaTaqqer.Library.Tests/
RUN dotnet restore tests/MediaTaqqer.Library.Tests/MediaTaqqer.Library.Tests.csproj

COPY src/ src/
COPY tests/ tests/
ENV MEDIATAQQER_REAL_TOOLS=1
RUN dotnet test tests/MediaTaqqer.Library.Tests/MediaTaqqer.Library.Tests.csproj --filter Category=RealTools
