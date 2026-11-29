# Stage 1: Build React 19 + TypeScript SPA
FROM node:22-alpine AS web-build
WORKDIR /src/web
COPY web/package.json web/package-lock.json web/.npmrc ./
RUN npm ci
COPY web/ ./
RUN npm run build

# Stage 2: Publish .NET 10 API
FROM mcr.microsoft.com/dotnet/sdk:10.0-alpine AS api-build
WORKDIR /src
COPY Inkarr.slnx Directory.Build.props Directory.Packages.props global.json nuget.config .editorconfig ./
COPY src/Inkarr.Domain/Inkarr.Domain.csproj src/Inkarr.Domain/packages.lock.json src/Inkarr.Domain/
COPY src/Inkarr.Infrastructure/Inkarr.Infrastructure.csproj src/Inkarr.Infrastructure/packages.lock.json src/Inkarr.Infrastructure/
COPY src/Inkarr.Features/Inkarr.Features.csproj src/Inkarr.Features/packages.lock.json src/Inkarr.Features/
COPY src/Inkarr.ServiceDefaults/Inkarr.ServiceDefaults.csproj src/Inkarr.ServiceDefaults/packages.lock.json src/Inkarr.ServiceDefaults/
COPY src/Inkarr.Api/Inkarr.Api.csproj src/Inkarr.Api/packages.lock.json src/Inkarr.Api/
RUN dotnet restore src/Inkarr.Api/Inkarr.Api.csproj --locked-mode
COPY src/ ./src/
COPY --from=web-build /src/web/dist ./src/Inkarr.Api/wwwroot
RUN dotnet publish src/Inkarr.Api/Inkarr.Api.csproj -c Release --no-restore -p:OpenApiGenerateDocumentsOnBuild=false -o /app

# Stage 3: Minimal runtime image
FROM mcr.microsoft.com/dotnet/aspnet:10.0-alpine AS runtime
WORKDIR /app
RUN apk add --no-cache sqlite \
    && addgroup -S inkarr && adduser -S -G inkarr inkarr \
    && mkdir -p /data /ebooks \
    && chown -R inkarr:inkarr /app /data /ebooks
COPY --from=api-build --chown=inkarr:inkarr /app ./
USER inkarr
ENV ASPNETCORE_URLS=http://+:5058 \
    Inkarr__DataDir=/data \
    Inkarr__LibraryDir=/ebooks
EXPOSE 5058
VOLUME ["/data", "/ebooks"]
HEALTHCHECK --interval=30s --timeout=5s --start-period=10s --retries=3 \
  CMD wget -qO- http://127.0.0.1:5058/alive || exit 1
ENTRYPOINT ["dotnet", "Inkarr.Api.dll"]
