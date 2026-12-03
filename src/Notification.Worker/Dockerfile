FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY ["src/Notification.Worker/Notification.Worker.csproj", "src/Notification.Worker/"]
COPY ["src/Notification.Contracts/Notification.Contracts.csproj", "src/Notification.Contracts/"]
RUN dotnet restore "src/Notification.Worker/Notification.Worker.csproj"

COPY . .
WORKDIR /src/src/Notification.Worker
RUN dotnet publish "Notification.Worker.csproj" -c Release -o /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/runtime:10.0 AS final
WORKDIR /app
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "Notification.Worker.dll"]