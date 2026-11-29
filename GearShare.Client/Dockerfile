
# Stage 1: Build and publish GearShare Client
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build

WORKDIR /src

# Copy project files first for Docker layer caching
COPY ["GearShare.Contracts/GearShare.Contracts.csproj", "GearShare.Contracts/"]
COPY ["GearShare.Client/GearShare.Client.csproj", "GearShare.Client/"]

RUN dotnet restore "GearShare.Client/GearShare.Client.csproj"

# Copy the complete source code
COPY . .

WORKDIR /src/GearShare.Client

RUN dotnet publish "GearShare.Client.csproj" \
    -c Release \
    -o /app/publish \
    --no-restore \
    /p:UseAppHost=false

# Stage 2: Runtime image
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final

WORKDIR /app

ENV ASPNETCORE_URLS=http://+:8080

EXPOSE 8080

COPY --from=build /app/publish .

# Use the .NET image's non-root application user
USER $APP_UID

ENTRYPOINT ["dotnet", "GearShare.Client.dll"]
