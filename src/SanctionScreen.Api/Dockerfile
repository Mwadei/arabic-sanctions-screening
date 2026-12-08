# Multi-stage build for SanctionScreen.Api. Not built or run as part of this
# repository's current state (no Docker on this development machine yet) —
# kept here so the compose stack in docker-compose.yml is ready to use once
# Docker is available. See docs/PLAN.md.

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY SanctionScreen.sln ./
COPY src/SanctionScreen.Domain/SanctionScreen.Domain.csproj src/SanctionScreen.Domain/
COPY src/SanctionScreen.Matching/SanctionScreen.Matching.csproj src/SanctionScreen.Matching/
COPY src/SanctionScreen.Application/SanctionScreen.Application.csproj src/SanctionScreen.Application/
COPY src/SanctionScreen.Infrastructure/SanctionScreen.Infrastructure.csproj src/SanctionScreen.Infrastructure/
COPY src/SanctionScreen.Api/SanctionScreen.Api.csproj src/SanctionScreen.Api/
RUN dotnet restore src/SanctionScreen.Api/SanctionScreen.Api.csproj

COPY src/ src/
RUN dotnet publish src/SanctionScreen.Api/SanctionScreen.Api.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app .

EXPOSE 8080
ENTRYPOINT ["dotnet", "SanctionScreen.Api.dll"]
