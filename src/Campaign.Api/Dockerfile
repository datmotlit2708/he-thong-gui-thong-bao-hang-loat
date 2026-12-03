FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY ["src/Campaign.Api/Campaign.Api.csproj", "src/Campaign.Api/"]
COPY ["src/Notification.Contracts/Notification.Contracts.csproj", "src/Notification.Contracts/"]
RUN dotnet restore "src/Campaign.Api/Campaign.Api.csproj"

COPY . .
WORKDIR /src/src/Campaign.Api
RUN dotnet publish "Campaign.Api.csproj" -c Release -o /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=build /app/publish .
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "Campaign.Api.dll"]