




FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

COPY web-app/Directory.Build.props web-app/
COPY web-app/Nafas.Domain/Nafas.Domain.csproj web-app/Nafas.Domain/
COPY web-app/Nafas.Application/Nafas.Application.csproj web-app/Nafas.Application/
COPY web-app/Nafas.Infrastructure/Nafas.Infrastructure.csproj web-app/Nafas.Infrastructure/
COPY web-app/Nafas.Web/Nafas.Web.csproj web-app/Nafas.Web/
RUN dotnet restore web-app/Nafas.Web/Nafas.Web.csproj
COPY web-app/ web-app/
RUN dotnet publish web-app/Nafas.Web/Nafas.Web.csproj -c Release -o /app/publish --no-restore /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime

RUN apt-get update && apt-get install -y --no-install-recommends libfontconfig1 curl \
    && rm -rf /var/lib/apt/lists/*
WORKDIR /app
COPY --from=build /app/publish .











ENV ASPNETCORE_ENVIRONMENT=Production \
    DOTNET_RUNNING_IN_CONTAINER=true \
    DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=false \
    AI_SERVICE_URL=http://ai-service.railway.internal:8000 \
    AiService__AttemptTimeoutSeconds=120 \
    AiService__TotalTimeoutSeconds=125 \
    ForwardedHeaders__Enabled=true \
    Upload__MaxFileMb=10

EXPOSE 8080

ENTRYPOINT ["dotnet", "Nafas.Web.dll"]
