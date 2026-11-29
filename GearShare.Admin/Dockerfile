
# Stage 1: Build and publish GearShare Admin
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build

WORKDIR /src

# Copy project files first for Docker layer caching
COPY ["GearShare.Contracts/GearShare.Contracts.csproj", "GearShare.Contracts/"]
COPY ["GearShare.Admin/GearShare.Admin.csproj", "GearShare.Admin/"]

RUN dotnet restore "GearShare.Admin/GearShare.Admin.csproj"

# Copy the complete source code
COPY . .

WORKDIR /src/GearShare.Admin

RUN dotnet publish "GearShare.Admin.csproj" \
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

# Run as a non-root user
USER $APP_UID

ENTRYPOINT ["dotnet", "GearShare.Admin.dll"]
