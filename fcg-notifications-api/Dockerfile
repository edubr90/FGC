FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src
COPY fcg-shared-events/ fcg-shared-events/
COPY fcg-notifications-api/ fcg-notifications-api/
WORKDIR /src/fcg-notifications-api
RUN dotnet restore src/NotificationsAPI/NotificationsAPI.csproj
RUN dotnet publish src/NotificationsAPI/NotificationsAPI.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish .
EXPOSE 8080
ENTRYPOINT ["dotnet", "NotificationsAPI.dll"]