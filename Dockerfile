# Etapa 1: Build
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY ["JobMatcherAI.sln", "./"]
COPY ["src/JobMatcherAI.Domain/JobMatcherAI.Domain.csproj", "src/JobMatcherAI.Domain/"]
COPY ["src/JobMatcherAI.Application/JobMatcherAI.Application.csproj", "src/JobMatcherAI.Application/"]
COPY ["src/JobMatcherAI.Infrastructure/JobMatcherAI.Infrastructure.csproj", "src/JobMatcherAI.Infrastructure/"]
COPY ["src/JobMatcherAI.Web/JobMatcherAI.Web.csproj", "src/JobMatcherAI.Web/"]

RUN dotnet restore "src/JobMatcherAI.Web/JobMatcherAI.Web.csproj"

COPY src/ src/
RUN dotnet publish "src/JobMatcherAI.Web/JobMatcherAI.Web.csproj" -c Release -o /app/publish /p:UseAppHost=false

# Etapa 2: Runtime + Playwright Chromium
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app

COPY --from=build /app/publish .

ENV PLAYWRIGHT_BROWSERS_PATH=/ms-playwright
ENV ASPNETCORE_ENVIRONMENT=Production
ENV ASPNETCORE_URLS=http://+:8080

# Instala libatomic1 (requerida por el binario Node de Playwright) y luego Chromium + sus dependencias del sistema
RUN apt-get update && apt-get install -y --no-install-recommends libatomic1 ca-certificates \
    && /app/.playwright/node/linux-x64/node /app/.playwright/package/cli.js install --with-deps chromium \
    && rm -rf /var/lib/apt/lists/*

EXPOSE 8080
ENTRYPOINT ["dotnet", "JobMatcherAI.Web.dll"]
