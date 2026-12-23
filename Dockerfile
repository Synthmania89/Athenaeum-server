# Athenaeum Server in a container. The image is published at ghcr.io/synthmania89/athenaeum-server; to build it yourself:
#   docker build -t athenaeum .
# /data keeps everything (settings, accounts, covers, plugins); your folders are mounted wherever you like, read-only is fine.

FROM --platform=$BUILDPLATFORM node:22-alpine AS web
WORKDIR /src/web
COPY web/package.json web/package-lock.json ./
RUN npm ci
COPY web/ ./
RUN npm run build

FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:10.0 AS server
ARG TARGETARCH
WORKDIR /src
COPY src/AthenaeumServer/AthenaeumServer.csproj src/AthenaeumServer/
COPY src/Athenaeum.Plugins/Athenaeum.Plugins.csproj src/Athenaeum.Plugins/
RUN dotnet restore src/AthenaeumServer -a "$TARGETARCH"
COPY src/ src/
COPY --from=web /src/src/AthenaeumServer/wwwroot src/AthenaeumServer/wwwroot
RUN dotnet publish src/AthenaeumServer -c Release -a "$TARGETARCH" --no-restore --self-contained false -p:DebugType=none -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0
LABEL org.opencontainers.image.title="Athenaeum Server" org.opencontainers.image.description="Books, comics, audiobooks and podcasts, on your own server." org.opencontainers.image.source="https://github.com/Synthmania89/athenaeum-server" org.opencontainers.image.licenses="GPL-3.0"
WORKDIR /app
COPY --from=server /app ./
COPY deploy/docker/start.sh /usr/local/bin/athenaeum
ENV ATHENAEUM_DATA=/data ATHENAEUM_CONFIG=/data/athenaeum.json ASPNETCORE_HTTP_PORTS=""
VOLUME /data
EXPOSE 8100
HEALTHCHECK --interval=30s --timeout=5s --start-period=60s CMD ["/usr/local/bin/athenaeum", "healthy"]
ENTRYPOINT ["/usr/local/bin/athenaeum"]
