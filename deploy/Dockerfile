# Gamma ERP: the API and its database migrations in one image. Built from the repository root:
#   docker build -f deploy/Dockerfile -t gamma-erp .
# At start the container brings the database to the image's schema (the migrations bundle), then runs the API on port 8080.
# The build runs on the builder's own processor; only the migrations bundle is native, so it is built for the target (amd64 or arm64).
# The base images are pinned by digest as well as tag (audit item 30), so a build gives the same image until the pins are moved on purpose.
FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:11.0@sha256:d50f6bd1a60bcc7a16eb0ea542e5663a7ddba5308a35f106c53e5c4465873831 AS build
ARG TARGETARCH
WORKDIR /src
COPY .editorconfig global.json Directory.Build.props Directory.Packages.props dotnet-tools.json ./
# The project files first, so the package restore is its own layer and is reused while no package changes.
COPY src/backend/Gamma.Erp.Api/Gamma.Erp.Api.csproj src/backend/Gamma.Erp.Api/
COPY src/backend/Gamma.Erp.Migrations/Gamma.Erp.Migrations.csproj src/backend/Gamma.Erp.Migrations/
COPY src/backend/Gamma.Erp.Models/Gamma.Erp.Models.csproj src/backend/Gamma.Erp.Models/
COPY src/backend/Gamma.Erp.Persistence/Gamma.Erp.Persistence.csproj src/backend/Gamma.Erp.Persistence/
COPY src/backend/Gamma.Erp.Seed/Gamma.Erp.Seed.csproj src/backend/Gamma.Erp.Seed/
COPY src/backend/Gamma.Erp.Services/Gamma.Erp.Services.csproj src/backend/Gamma.Erp.Services/
RUN dotnet tool restore && dotnet restore src/backend/Gamma.Erp.Api && dotnet restore src/backend/Gamma.Erp.Migrations
COPY src/ src/
# The user guide: the API embeds it, so Claude can read it through the MCP server.
COPY .md/ .md/
RUN dotnet publish src/backend/Gamma.Erp.Api -c Release -o /out/api -p:UseAppHost=false -p:OpenApiGenerateDocuments=false
RUN case "$TARGETARCH" in arm64) RID=linux-arm64 ;; *) RID=linux-x64 ;; esac && \
    dotnet ef migrations bundle --project src/backend/Gamma.Erp.Migrations --startup-project src/backend/Gamma.Erp.Migrations \
      --context ErpDbContext --configuration Release --self-contained -r $RID -o /out/migrate

FROM mcr.microsoft.com/dotnet/aspnet:11.0@sha256:7307feb1b08419ff3d001b9f0280fbc090f5ec31f8de3caddac5b460e9e284a9
WORKDIR /app
COPY --from=build /out/api ./
COPY --from=build /out/migrate ./migrate
COPY deploy/entrypoint.sh deploy/backup.sh ./
RUN chmod 0755 ./entrypoint.sh ./backup.sh ./migrate
# The Kerberos library Npgsql looks for when it connects (not used for sign-in here; without it every start logs an error).
# pg_dump: the backup taken before a schema repair (SCHEMA_REPAIR=true) and by /app/backup.sh; rclone: its copy off the server (BACKUP_REMOTE).
RUN apt-get update && apt-get install -y --no-install-recommends libgssapi-krb5-2 postgresql-client rclone && rm -rf /var/lib/apt/lists/*
# /data: the files and the sign-in keys, a volume of the host.
RUN mkdir -p /data/files /data/keys /data/backups && chown -R $APP_UID /data
ENV ASPNETCORE_HTTP_PORTS=8080 \
    DOTNET_RUNNING_IN_CONTAINER=true \
    Files__Root=/data/files \
    DataProtection__KeysFolder=/data/keys
EXPOSE 8080
VOLUME /data
# Alive and ready: /health answers Healthy once the API runs and the database answers (no curl in the image: bash's own TCP).
HEALTHCHECK --interval=10s --timeout=5s --start-period=60s --retries=6 \
  CMD ["bash", "-c", "exec 3<>/dev/tcp/127.0.0.1/8080 && printf 'GET /health HTTP/1.0\\r\\n\\r\\n' >&3 && grep -qx Healthy <&3"]
# The image's own unprivileged user.
USER $APP_UID
ENTRYPOINT ["/app/entrypoint.sh"]
