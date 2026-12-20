# --- Etapa de la interfaz React (SPA) ---
# La imagen de .NET no trae Node, así que la SPA (/app) se construye aquí y se copia a wwwroot
# antes de publicar. Así la nueva interfaz nunca se queda obsoleta respecto al código fuente.
FROM node:22-alpine AS frontend
WORKDIR /fe
COPY frontend/package.json frontend/package-lock.json ./
RUN npm ci --no-audit --no-fund
COPY frontend/ ./
# `build` sincroniza los tokens (prebuild) y compila a /spa/app con base /app/.
RUN npm run build -- --outDir /spa/app

# --- Etapa de compilación ---
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

# Restauro primero (aprovecha la caché de capas).
# .editorconfig es imprescindible: ajusta la severidad de los analizadores (varias reglas CA en
# «none»); sin él, con TreatWarningsAsErrors, el publish falla por avisos que en CI están silenciados.
COPY *.sln Directory.Build.props nuget.config .editorconfig ./
COPY src/ src/

# Incrusto la SPA recién construida, los tokens y la letra sincronizados (sobrescriben lo versionado).
COPY --from=frontend /spa/app/ src/AlxorCore.Api/wwwroot/app/
COPY --from=frontend /src/AlxorCore.Api/wwwroot/tokens.css src/AlxorCore.Api/wwwroot/tokens.css
COPY --from=frontend /src/AlxorCore.Api/wwwroot/fuentes.css src/AlxorCore.Api/wwwroot/fuentes.css
COPY --from=frontend /src/AlxorCore.Api/wwwroot/fonts/ src/AlxorCore.Api/wwwroot/fonts/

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
