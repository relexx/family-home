# Build context: repository root  →  docker build -f src/FamilyHome.Server/Dockerfile .
# Runtime: "chiseled" Ubuntu image (no shell or package manager), non-root (docs/SECURITY-CONCEPT.md ch. 5.2)
FROM mcr.microsoft.com/dotnet/sdk:10.0-noble@sha256:75e4e163eab3277548a21815b44d3ac4aef3ecfd86150ab7543ba9074555dc2e AS build
WORKDIR /src
COPY global.json nuget.config Directory.Build.props Directory.Packages.props BannedSymbols.txt .editorconfig ./
COPY src/FamilyHome.Shared/*.csproj src/FamilyHome.Shared/packages.lock.json src/FamilyHome.Shared/
COPY src/FamilyHome.Server/*.csproj src/FamilyHome.Server/packages.lock.json src/FamilyHome.Server/
RUN dotnet restore src/FamilyHome.Server/FamilyHome.Server.csproj --locked-mode
COPY src/FamilyHome.Shared/ src/FamilyHome.Shared/
COPY src/FamilyHome.Server/ src/FamilyHome.Server/
RUN dotnet publish src/FamilyHome.Server/FamilyHome.Server.csproj -c Release -o /app --no-restore
# Empty mount points for the named volumes (copied into the runtime image below; it has no shell for mkdir)
RUN install -d -m 700 /volumes/aspnet/DataProtection-Keys && install -d -m 755 /volumes/ca

FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled@sha256:b0d2fb5222beaf8dd6501192a8cafbef42a04fcfcc72602ecd4c4e756aacc2fb
WORKDIR /app
COPY --from=build /app .
# Docker gives a new named volume the owner and mode of its mount point in the image. A mount point the image lacks
# becomes a root-owned volume that "app" cannot write, and the server cannot store its key ring or export the CA.
# Mount points of deploy/docker-compose.yml: key ring (only "app" may read it) and the CA export that Caddy reads.
COPY --from=build --chown=app:app /volumes/aspnet/ /home/app/.aspnet/
COPY --from=build --chown=app:app /volumes/ca/ /ca/
ENV ASPNETCORE_URLS=http://+:8080 \
    ASPNETCORE_ENVIRONMENT=Production \
    DOTNET_gcServer=0
EXPOSE 8080
# Chiseled images run as the non-root user "app" (UID 1654) by default
USER app
ENTRYPOINT ["dotnet", "FamilyHome.Server.dll"]
