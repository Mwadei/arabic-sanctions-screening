# Multi-stage build for SanctionScreen.Api. Built and run via
# `docker compose up --build` (see docker-compose.yml and docs/PLAN.md).

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY SanctionScreen.slnx ./
COPY src/SanctionScreen.Domain/SanctionScreen.Domain.csproj src/SanctionScreen.Domain/
COPY src/SanctionScreen.Matching/SanctionScreen.Matching.csproj src/SanctionScreen.Matching/
COPY src/SanctionScreen.Application/SanctionScreen.Application.csproj src/SanctionScreen.Application/
COPY src/SanctionScreen.Infrastructure/SanctionScreen.Infrastructure.csproj src/SanctionScreen.Infrastructure/
COPY src/SanctionScreen.Infrastructure.Postgres/SanctionScreen.Infrastructure.Postgres.csproj src/SanctionScreen.Infrastructure.Postgres/
COPY src/SanctionScreen.Api/SanctionScreen.Api.csproj src/SanctionScreen.Api/
RUN dotnet restore src/SanctionScreen.Api/SanctionScreen.Api.csproj

COPY src/ src/
RUN dotnet publish src/SanctionScreen.Api/SanctionScreen.Api.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app .

# RepoPaths.cs resolves the migrations folder and the synthetic sample CSV
# two directories above the API's content root when neither is overridden by
# configuration — an assumption that holds for `dotnet run` from
# src/SanctionScreen.Api locally, but not for this image's own layout. So
# both are copied in here too, and docker-compose.yml points
# Database__MigrationsDirectory/ListImport__SyntheticCsvPath at them
# explicitly instead of relying on that same-layout assumption.
COPY database/ ./database/
COPY data/sample/ ./data/sample/

EXPOSE 8080
ENTRYPOINT ["dotnet", "SanctionScreen.Api.dll"]
