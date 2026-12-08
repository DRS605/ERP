# --- Etapa de compilación ---
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

# Restauro primero (aprovecha la caché de capas).
COPY *.sln Directory.Build.props nuget.config ./
COPY src/ src/
RUN dotnet restore src/AlxorCore.Api/AlxorCore.Api.csproj

# Publico la API (sin apphost: el ENTRYPOINT invoca el .dll con «dotnet»).
RUN dotnet publish src/AlxorCore.Api/AlxorCore.Api.csproj -c Release -o /app --no-restore /p:UseAppHost=false

# --- Etapa de ejecución ---
FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS final
WORKDIR /app

LABEL org.opencontainers.image.title="Core Evolution API" \
      org.opencontainers.image.description="ERP modular multi-tenant (.NET 8 + PostgreSQL)" \
      org.opencontainers.image.vendor="Map Technology" \
      org.opencontainers.image.source="https://github.com/DRS605/ERP"

# QuestPDF (SkiaSharp) necesita fontconfig para generar los PDF de las facturas.
# curl se usa solo para el HEALTHCHECK de la imagen.
RUN apt-get update \
    && apt-get install -y --no-install-recommends libfontconfig1 curl \
    && rm -rf /var/lib/apt/lists/*

COPY --from=build /app ./

EXPOSE 8080
ENV ASPNETCORE_URLS=http://+:8080 \
    DOTNET_CLI_TELEMETRY_OPTOUT=1 \
    DOTNET_NOLOGO=1

# Ejecuta como usuario no-root (el usuario «app», UID 1654, que trae la imagen de .NET 8):
# requisito de seguridad en producción (menor superficie si se compromete el contenedor).
USER app

# Comprobación de salud del contenedor: usa la sonda de vivacidad (no toca la base de datos).
HEALTHCHECK --interval=30s --timeout=5s --start-period=20s --retries=3 \
    CMD curl -fsS http://localhost:8080/salud/vivo || exit 1

ENTRYPOINT ["dotnet", "AlxorCore.Api.dll"]
