# Build and run the ASP.NET Core API. Used by docker-compose and by hosts such as Render or Railway.
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY SalonSaas.Api/SalonSaas.Api.csproj SalonSaas.Api/
RUN dotnet restore SalonSaas.Api/SalonSaas.Api.csproj
COPY SalonSaas.Api/ SalonSaas.Api/
RUN dotnet publish SalonSaas.Api/SalonSaas.Api.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
# Render and Railway pass the port in $PORT; default to 8080 elsewhere.
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["sh", "-c", "ASPNETCORE_HTTP_PORTS=${PORT:-8080} exec dotnet SalonSaas.Api.dll"]
