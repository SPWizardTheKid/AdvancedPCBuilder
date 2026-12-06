# API image. Build context = repository root (see docker-compose.yml):
#   docker build -f src/AdvancedPCBuilder.Api/Dockerfile -t advancedpcbuilder-api .
# All configuration comes from environment variables at run time; no secret is baked into the image.

# ---- Stage 1: build with the .NET SDK (version checked against global.json) ----
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Project files first: "dotnet restore" is re-run only when a .csproj changes, not on every code change.
COPY global.json ./
COPY src/AdvancedPCBuilder.Core/AdvancedPCBuilder.Core.csproj src/AdvancedPCBuilder.Core/
COPY src/AdvancedPCBuilder.Infrastructure/AdvancedPCBuilder.Infrastructure.csproj src/AdvancedPCBuilder.Infrastructure/
COPY src/AdvancedPCBuilder.Api/AdvancedPCBuilder.Api.csproj src/AdvancedPCBuilder.Api/
RUN dotnet restore src/AdvancedPCBuilder.Api/AdvancedPCBuilder.Api.csproj

COPY src/ src/
RUN dotnet publish src/AdvancedPCBuilder.Api/AdvancedPCBuilder.Api.csproj -c Release -o /app --no-restore

# ---- Stage 2: run with the smaller ASP.NET Core runtime image (no SDK, no source code) ----
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app .

# Run as the image's built-in non-root user; the API listens on port 8080 (ASPNETCORE_HTTP_PORTS default).
USER $APP_UID
EXPOSE 8080

# "docker run <image>" starts the API; "docker run <image> --migrate" prepares the database and exits.
ENTRYPOINT ["dotnet", "AdvancedPCBuilder.Api.dll"]
