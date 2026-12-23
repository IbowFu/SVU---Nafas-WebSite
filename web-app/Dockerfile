# Nafas web app (ASP.NET Core 8, Razor Pages) for Railway.
# BUILD CONTEXT = REPOSITORY ROOT (Railway Root Directory "/", config file /web-app/railway.web.json):
#   docker build -f web-app/Dockerfile -t nafas-web .
# The root .dockerignore keeps ai-service/, ml/, docs/, the upgrade pack, bin/obj and secrets out of the context.

FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src
# Restore layer: only the project files, so NuGet packages stay cached until a .csproj changes.
COPY web-app/Directory.Build.props web-app/
COPY web-app/Nafas.Domain/Nafas.Domain.csproj web-app/Nafas.Domain/
COPY web-app/Nafas.Application/Nafas.Application.csproj web-app/Nafas.Application/
COPY web-app/Nafas.Infrastructure/Nafas.Infrastructure.csproj web-app/Nafas.Infrastructure/
COPY web-app/Nafas.Web/Nafas.Web.csproj web-app/Nafas.Web/
RUN dotnet restore web-app/Nafas.Web/Nafas.Web.csproj
COPY web-app/ web-app/
RUN dotnet publish web-app/Nafas.Web/Nafas.Web.csproj -c Release -o /app/publish --no-restore /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
# QuestPDF (PDF reports) needs fontconfig on Debian; curl is for health checks from the Railway shell.
RUN apt-get update && apt-get install -y --no-install-recommends libfontconfig1 curl \
    && rm -rf /var/lib/apt/lists/*
WORKDIR /app
COPY --from=build /app/publish .

# Runtime settings (all overridable from Railway variables):
#  - PORT                        injected by Railway; the app binds http://0.0.0.0:$PORT (see DeploymentDefaults).
#  - DATABASE_URL                optional; a postgres:// URL switches the app to PostgreSQL. Without it: SQLite.
#  - AI_SERVICE_URL              the private-network address of the AI service on Railway.
#                                (Locally the app keeps http://127.0.0.1:8000 from appsettings.json.)
#  - AiService__*TimeoutSeconds  /predict may take up to 120 s while TensorFlow warms up (the browser waits 120 s too).
#  - ForwardedHeaders__Enabled   trust X-Forwarded-For/Proto from Railway's TLS-terminating proxy.
#  - Upload__MaxFileMb           uploads above this are rejected (Kestrel / form limits are 12 MB).
#  - Storage__RootPath, DataProtection__KeysPath, SQLite path: derived automatically from RAILWAY_VOLUME_MOUNT_PATH
#                                when a Volume is attached; set them explicitly to override.
ENV ASPNETCORE_ENVIRONMENT=Production \
    DOTNET_RUNNING_IN_CONTAINER=true \
    DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=false \
    AI_SERVICE_URL=http://ai-service.railway.internal:8000 \
    AiService__AttemptTimeoutSeconds=120 \
    AiService__TotalTimeoutSeconds=125 \
    ForwardedHeaders__Enabled=true \
    Upload__MaxFileMb=10

EXPOSE 8080
# Runs as root on purpose: a Railway Volume is mounted root-owned, and the app must be able to write uploads there.
ENTRYPOINT ["dotnet", "Nafas.Web.dll"]
