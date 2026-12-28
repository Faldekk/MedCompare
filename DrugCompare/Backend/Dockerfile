FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY src/MedCompare.Core/MedCompare.Core.csproj src/MedCompare.Core/
COPY src/MedCompare.Host/MedCompare.Host.csproj src/MedCompare.Host/
COPY src/MedCompare.Sqlite/MedCompare.Sqlite.csproj src/MedCompare.Sqlite/
RUN dotnet restore src/MedCompare.Host/MedCompare.Host.csproj
COPY src/MedCompare.Core/ src/MedCompare.Core/
COPY src/MedCompare.Sqlite/ src/MedCompare.Sqlite/
COPY src/MedCompare.Host/ src/MedCompare.Host/
RUN dotnet publish src/MedCompare.Host/MedCompare.Host.csproj -c Release -o /out --no-restore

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
ENTRYPOINT ["dotnet", "MedCompare.Host.dll"]
