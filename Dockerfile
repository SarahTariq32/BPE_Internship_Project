# syntax=docker/dockerfile:1
FROM node:24-bookworm-slim AS angular
WORKDIR /src/client
RUN npm install --global pnpm@11.25.0
COPY client/package.json client/pnpm-lock.yaml client/pnpm-workspace.yaml ./
RUN pnpm install --frozen-lockfile
COPY client/ ./
RUN pnpm build

FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src/server
COPY server/server.csproj server/packages.lock.json ./
RUN dotnet restore --locked-mode
COPY server/ ./
COPY --from=angular /src/server/wwwroot/ ./wwwroot/
RUN dotnet publish -c Release --no-restore -o /publish

FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS runtime
USER root
RUN apt-get update \
    && apt-get install -y --no-install-recommends ca-certificates curl openssl \
    && rm -rf /var/lib/apt/lists/* \
    && install -d -m 0700 -o app -g app /certs /home/app/.aspnet/DataProtection-Keys
WORKDIR /app
COPY --from=build /publish/ ./
COPY --chmod=0755 docker/entrypoint.sh /usr/local/bin/portal-entrypoint
USER app
EXPOSE 8443
ENTRYPOINT ["/usr/local/bin/portal-entrypoint"]
