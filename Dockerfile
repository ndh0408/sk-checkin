# Build stage
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

COPY SKCheckin.sln .
COPY src/SKCheckin.Domain/SKCheckin.Domain.csproj src/SKCheckin.Domain/
COPY src/SKCheckin.Application/SKCheckin.Application.csproj src/SKCheckin.Application/
COPY src/SKCheckin.Infrastructure/SKCheckin.Infrastructure.csproj src/SKCheckin.Infrastructure/
COPY src/SKCheckin.Web/SKCheckin.Web.csproj src/SKCheckin.Web/
RUN dotnet restore

COPY src/ src/
RUN dotnet publish src/SKCheckin.Web/SKCheckin.Web.csproj -c Release -o /app/publish --no-restore

# Runtime stage
FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
WORKDIR /app

RUN apt-get update && apt-get install -y --no-install-recommends curl && rm -rf /var/lib/apt/lists/*

COPY --from=build /app/publish .

RUN mkdir -p /app/wwwroot/uploads /app/logs /app/data-protection-keys && \
    chown -R 1000:1000 /app/wwwroot/uploads /app/logs /app/data-protection-keys

ENV ASPNETCORE_URLS=http://+:8080
ENV ASPNETCORE_ENVIRONMENT=Production

EXPOSE 8080

HEALTHCHECK --interval=30s --timeout=5s --retries=3 \
    CMD curl -f http://localhost:8080/health/live || exit 1

USER 1000
ENTRYPOINT ["dotnet", "SKCheckin.Web.dll", "--no-migrate"]
