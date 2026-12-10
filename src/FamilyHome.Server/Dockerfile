# Build-Kontext: Repository-Wurzel  →  docker build -f src/FamilyHome.Server/Dockerfile .
# Laufzeit: "chiseled" Ubuntu-Image (ohne Shell/Paketmanager), Nicht-Root (docs/SICHERHEIT.md Kap. 5.2)
FROM mcr.microsoft.com/dotnet/sdk:10.0-noble@sha256:aff8e56307cc2389d1b07d60a2d9512402361d445be6e24630e1edf89ae50bcd AS build
WORKDIR /src
COPY global.json nuget.config Directory.Build.props Directory.Packages.props BannedSymbols.txt .editorconfig ./
COPY src/FamilyHome.Shared/*.csproj src/FamilyHome.Shared/packages.lock.json src/FamilyHome.Shared/
COPY src/FamilyHome.Server/*.csproj src/FamilyHome.Server/packages.lock.json src/FamilyHome.Server/
RUN dotnet restore src/FamilyHome.Server/FamilyHome.Server.csproj --locked-mode
COPY src/FamilyHome.Shared/ src/FamilyHome.Shared/
COPY src/FamilyHome.Server/ src/FamilyHome.Server/
RUN dotnet publish src/FamilyHome.Server/FamilyHome.Server.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled@sha256:9ff147edbb811d8943cef69d05ede5b54f1420e90e3485e2a09150b7ebc0a832
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_URLS=http://+:8080 \
    ASPNETCORE_ENVIRONMENT=Production \
    DOTNET_gcServer=0
EXPOSE 8080
# chiseled-Images laufen standardmäßig als Nicht-Root-Benutzer "app" (UID 1654)
USER app
ENTRYPOINT ["dotnet", "FamilyHome.Server.dll"]
