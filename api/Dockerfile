# Build and run the ASP.NET Core API. Used by docker-compose and by hosts such as Render or Railway.
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY SalonBooking.Api/SalonBooking.Api.csproj SalonBooking.Api/
RUN dotnet restore SalonBooking.Api/SalonBooking.Api.csproj
COPY SalonBooking.Api/ SalonBooking.Api/
RUN dotnet publish SalonBooking.Api/SalonBooking.Api.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
# Render and Railway pass the port in $PORT; default to 8080 elsewhere.
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["sh", "-c", "ASPNETCORE_HTTP_PORTS=${PORT:-8080} exec dotnet SalonBooking.Api.dll"]
