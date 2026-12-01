
# Stage 1: Build and publish GearShare Client
FROM node:22-alpine AS browser-assets
RUN npm install --prefix /assets --ignore-scripts --no-audit --no-fund @microsoft/signalr@10.0.0

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Copy project files first for Docker layer caching
COPY ["GearShare.Contracts/GearShare.Contracts.csproj", "GearShare.Contracts/"]
COPY ["GearShare.Client/GearShare.Client.csproj", "GearShare.Client/"]

RUN dotnet restore "GearShare.Client/GearShare.Client.csproj"

# Copy the complete source code
COPY . .
COPY --from=browser-assets /assets/node_modules/@microsoft/signalr/dist/browser/signalr.min.js /src/GearShare.Client/wwwroot/lib/signalr/signalr.min.js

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

# Docker initializes a fresh named volume from this app-owned directory.
RUN install -d -m 0700 -o app -g app /home/app/.aspnet/DataProtection-Keys

# Use the .NET image's non-root application user
USER $APP_UID

ENTRYPOINT ["dotnet", "GearShare.Client.dll"]
