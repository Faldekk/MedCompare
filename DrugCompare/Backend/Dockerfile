FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src
COPY Backend/Core/ClinicDaddy.Backend.Core.csproj Backend/Core/
COPY Backend/Host/ClinicDaddy.Backend.Host.csproj Backend/Host/
COPY Backend/Sqlite/ClinicDaddy.Backend.Sqlite.csproj Backend/Sqlite/
RUN dotnet restore Backend/Host/ClinicDaddy.Backend.Host.csproj
COPY Application/ Application/
COPY Infrastructure/SQLite/ Infrastructure/SQLite/
COPY Features/ChPLNavigator/Models/ Features/ChPLNavigator/Models/
COPY Backend/ Backend/
RUN dotnet publish Backend/Host/ClinicDaddy.Backend.Host.csproj -c Release -o /out --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:8.0
WORKDIR /app
COPY --from=build /out/ ./
ENV ASPNETCORE_HTTP_PORTS=8080
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "ClinicDaddy.Backend.Host.dll"]
