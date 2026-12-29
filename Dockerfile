FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /source
COPY . .
RUN dotnet publish Offichat.Api -c Release -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
ENV Urls=http://+:9000
EXPOSE 9000
USER $APP_UID
ENTRYPOINT ["dotnet", "Offichat.Api.dll"]
