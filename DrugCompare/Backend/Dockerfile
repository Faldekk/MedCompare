FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Backend/Core/ClinicDaddy.Backend.Core.csproj Backend/Core/
COPY Backend/Host/ClinicDaddy.Backend.Host.csproj Backend/Host/
COPY Backend/Sqlite/ClinicDaddy.Backend.Sqlite.csproj Backend/Sqlite/
RUN dotnet restore Backend/Host/ClinicDaddy.Backend.Host.csproj
COPY Application/ Application/
COPY Infrastructure/SQLite/ Infrastructure/SQLite/
COPY database/ database/
COPY Features/ChPLNavigator/Models/ Features/ChPLNavigator/Models/
COPY Backend/ Backend/
RUN dotnet publish Backend/Host/ClinicDaddy.Backend.Host.csproj -c Release -o /out --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0
# Apply distro security updates even when the upstream runtime tag has not yet
# been rebuilt. Upgrade installed packages only; keep the base distro release.
RUN apt-get update \
    && apt-get upgrade -y --no-install-recommends \
    && rm -rf /var/lib/apt/lists/*
WORKDIR /app
COPY --from=build /out/ ./
ENV ASPNETCORE_HTTP_PORTS=8080
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "ClinicDaddy.Backend.Host.dll"]
