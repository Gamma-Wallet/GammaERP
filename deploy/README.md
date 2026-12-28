# Running Gamma ERP with Docker

Two images, published for amd64 and arm64 on the GitHub Container Registry with every release:

- `ghcr.io/gamma-wallet/gamma-erp-api` (`Dockerfile`) holds the API and the database migrations. When the container starts, it brings the database up to the
  image's schema, then starts the API on port 8080.
- `ghcr.io/gamma-wallet/gamma-erp-web` (`web.Dockerfile`) holds the screens (the Angular build) served by Caddy. Caddy also passes the API's paths
  (`/api`, `/account`, `/connect`, `/.well-known`, `/health`, and the MCP server at `/mcp`) to the API, so the screens and the API share one address. Sign-in
  tokens are issued for that address.

`docker-compose.yml` runs both next to PostgreSQL 16. Only the screens' container is published; the API is reached through it.

## Start

```sh
cd deploy
cp .env.example .env      # then set real values; .env is never committed
docker compose up -d      # pulls the images; add --build to build them from this checkout instead
curl http://127.0.0.1:8090/health   # "Healthy"
```

Open http://127.0.0.1:8090 for the screens. Both published ports (the screens and the database) are bound to `127.0.0.1` only.
Put a reverse proxy that ends TLS in front of the screens' container, then set `AUTH_REDIRECT_URI` to `https://<that address>/signed-in`
and `FORWARDED_HEADERS=true`.

## A new customer

Gamma ERP has no public sign-up. A customer's company and its first administrator are made on the server, and that administrator makes every other user:

```sh
docker compose exec erp dotnet /app/Gamma.Erp.Api.dll create-company --username owner --country AL --company "Company name"
```

It prints the first administrator's password and first Claude token once. Give them to the administrator safely: the password must be changed at the first sign-in. To choose the password yourself, pass it as `-e ERP_ADMIN_PASSWORD='at least 12 characters'`.

Optional: `--code`, `--corporate "Group name"`, `--activity`.

A forgotten password's code goes to the address on the user's Sign-in tab, so the administrator enters their own there first, and needs `MAIL_HOST`. A user without an address asks an administrator for a new password.

## Settings (`.env`)

| Setting | What it does |
|---|---|
| `POSTGRES_PASSWORD` | The database password (required). |
| `ERP_APP_USER`, `ERP_APP_PASSWORD` | The login the API runs with, apart from the owner of the tables (`POSTGRES_USER`). Recommended. At every start, after the migrations and the schema check, the owner makes this login if it is missing, sets its password and grants it the rows of every table (read, add, change, delete), the sequences and the switch to the tenant role, but no table of its own: it cannot change or drop a table or turn row-level security off. The API then connects with it, and the owner's connection is not passed on (except with `MCP_MIGRATIONS=true`, whose migrations run as the owner). The login reads without a company where the owner did (sign-in, a bank's message before its company is known) through the role `gamma_erp_free`: its policy lets rows through only while no company is set on the connection, so a request with a company never sees another company's rows. The login does not bypass row-level security; a login made before 2026-12-22 has its `BYPASSRLS` taken away at the next start, which needs a superuser owner, as the database container's own user is. Empty: the API runs as the owner, as before. |
| `WEB_PORT` | The screens' port on 127.0.0.1, 8090 by default. |
| `AUTH_REDIRECT_URI` | The address the screens return to after sign-in: the address people open, then `/signed-in`. |
| `AUTH_REQUIRE_HTTPS` | `true` by default. Set `false` only when a proxy in front ends TLS, or for a local test. |
| `MCP_RESOURCE` | The MCP server's public address: the address people open, then `/mcp`. Claude names it when it signs in. |
| `AUTH_SIGN_IN_LIMIT` | Tries per minute from one network address, on signing in and on the forgotten password; 10 by default. Raise it if many people sign in from one office address. |
| `FORWARDED_HEADERS` | `true` by default: the `erp` container publishes no port, so the screens' container is the API's only way in. The API takes `X-Forwarded-*` only from private networks and this machine, one hop; a host whose proxy comes from elsewhere (Google Cloud Run) sets `ForwardedHeaders__KnownNetworks__0=0.0.0.0/0` on `erp`. Set `false` only if the API is reachable some other way. |
| `POSTING_WAIT_SECONDS` | `10` by default (1 to 300): how long a posting waits for another posting of the same products or partners before it is refused as busy, nothing saved. Normally a wait lasts milliseconds; the limit only stops one posting that hangs from holding all the others. |
| `AUTH_SIGNING_CERTIFICATE`, `AUTH_ENCRYPTION_CERTIFICATE`, `AUTH_CERTIFICATE_PASSWORD` | The token keys: PFX files placed in `deploy/certs/`, which is mounted read-only at `/certs`. Without them, the server makes its own once and keeps them in the `erp-data` volume (`/data/keys/auth-*.pfx`), so restarts keep everyone signed in. |
| `DATA_PROTECTION_CERTIFICATE`, `DATA_PROTECTION_CERTIFICATE_PASSWORD` | The certificate (a PFX in `deploy/certs/`) that encrypts the key ring in `/data/keys` on disk. The key ring seals the sign-in cookies and every company's stored bank, card, e-invoicing and fiscal secrets, so without it whoever copies the volume can open them. Keys written before the certificate was set are encrypted in place at the next start (the log says how many). Keep a copy of the certificate and its password outside the server: lost, the secrets must be entered again. To replace it, put the old one in `DATA_PROTECTION_PREVIOUS_CERTIFICATE` (and `_PASSWORD`) for as long as keys it encrypted are kept. Make one with `openssl req -x509 -newkey rsa:2048 -nodes -keyout k.pem -out c.pem -days 3650 -subj "/CN=Gamma ERP key ring"` then `openssl pkcs12 -export -inkey k.pem -in c.pem -out keyring.pfx`, and delete `k.pem`. Empty: the key ring stays unencrypted and the start says so. |
| `FILES_MAX_BYTES` | The largest file accepted, 10 MB by default. |
| `MAIL_HOST`, `MAIL_PORT`, `MAIL_SECURITY`, `MAIL_USER`, `MAIL_PASSWORD`, `MAIL_FROM` | The mail server used to send documents as PDF and forgotten password codes. Leave `MAIL_HOST` empty to keep e-mail off. `MAIL_SECURITY` is `StartTls` (the default) or `SslOnConnect`. |
| `MIGRATE_ON_START` | `true` by default. Set `false` to run the migrations yourself. |
| `SCHEMA_CHECK_ON_START` | `true` by default: after the migrations the start compares the database with the code (see [Updates](#updates)) and stops if something is missing. |
| `SCHEMA_REPAIR` | `false` by default. `true`: when the check finds something missing, back the database up to `/data/backups` (pg_dump) and add only what is missing, then check again. |
| `MCP_MIGRATIONS` | `false` by default. `true` (with `MIGRATE_ON_START=false`): an administrator runs missing migrations from the ERP (MCP `apply_migrations`), after a backup; the container starts even when migrations are missing. See [Running migrations from the ERP](#running-migrations-from-the-erp). |
| `BACKUP_DIR` | Where `apply_migrations` and `/app/backup.sh` write their backups; `/data/backups` by default. |
| `LOG_FORMAT` | Empty by default (plain lines). `json`: one JSON object per log line, with the request's trace id, for a log collector. |
| `OTEL_EXPORTER_OTLP_ENDPOINT` | Empty by default (off). An OpenTelemetry collector's address, such as `http://collector:4317`: traces and metrics of the requests, of every call to easyPos, the tax systems, the banks and the card gateway, and of the database commands are sent there (Prometheus, Grafana, Jaeger and most monitoring services read it). `OTEL_SERVICE_NAME` names this server (`gamma-erp`). No business data is sent. |
| `BACKUP_KEEP` | How many backups `/app/backup.sh` keeps on this server (14 by default). Older ones are removed here only, never from the off-site copy. |
| `BACKUP_REMOTE` | Empty by default. An rclone remote and folder, such as `offsite:my-bucket/gamma-erp`: each backup is also copied there. The remote `offsite` is set by `RCLONE_CONFIG_OFFSITE_TYPE`, `_PROVIDER`, `_ENDPOINT`, `_REGION`, `_ACCESS_KEY_ID`, `_SECRET_ACCESS_KEY` (any S3-compatible store: AWS, Backblaze B2, Wasabi, Cloudflare R2, MinIO). |

## Data

| Volume | Holds |
|---|---|
| `db-data` | The database. |
| `erp-data` (`/data`) | The uploaded files (`/data/files`), the keys of the sign-in cookies (`/data/keys`) and the backups taken before a schema repair (`/data/backups`). |

Back up both. A file row in the database without its bytes in `/data/files` cannot be read back. The API checks every file
against the hash it saved when the file was uploaded.

## Backups

Nothing in the ERP runs by itself, backups included. A person takes one with:

```
docker compose exec erp /app/backup.sh
```

It writes `/data/backups/gamma-erp-<UTC time>.dump` (the database, pg_dump custom format) and `gamma-erp-<UTC time>-files.tar` (the uploaded
files), keeps the newest `BACKUP_KEEP` of each, and, with `BACKUP_REMOTE` set, copies both off this server. Without `BACKUP_REMOTE` the backups sit
on the same disk as the data: they help after a mistake, not after losing the disk. To take them on a timetable, the server's own scheduler can run
the same line (for example a cron entry `0 2 * * * cd /opt/gamma-erp/deploy && docker compose exec -T erp /app/backup.sh`); that is the
operator's choice, not the ERP's.

The key ring (`/data/keys`) is not in these backups: it seals the companies' bank, card and e-invoicing secrets, and without it they cannot be
opened again. Copy it once (and after changing `DATA_PROTECTION_CERTIFICATE`) to a safe place apart from the backups:
`docker compose cp erp:/data/keys ./keys-backup`.

**Restore** (into an empty database of the same name, with the `erp` container stopped):

```
docker compose stop erp
docker compose cp erp:/data/backups/gamma-erp-<time>.dump ./restore.dump      # or download it from the off-site copy
docker compose exec -T db pg_restore --clean --if-exists --no-owner -U "$POSTGRES_USER" -d "$POSTGRES_DB" < restore.dump
docker compose run --rm --entrypoint tar erp -xf /data/backups/gamma-erp-<time>-files.tar -C /data
docker compose start erp
```

Try a restore on a spare machine now and then: a backup that was never restored is a hope, not a backup.

## Health checks

| Address | Answers `Healthy` when |
|---|---|
| `/health/live` | the API process runs (no database check): for a restart policy |
| `/health/ready` | the database answers and matches the code: for sending traffic |
| `/health` | the same as `/health/ready` (kept for existing probes; the image's `HEALTHCHECK` and the compose file use it) |

Every answer carries an `X-Request-Id` header: the trace id its log lines carry, so a problem a user reports can be found in the logs.

## One API container

Run one `erp` container per database. The migrations take a lock, and the runtime login waits its turn, so a second container starting at the
same time does no harm, but the API keeps some things in its own memory and folder (the uploaded files, the key ring, the sign-in rate limit, the
tax system's sign-in token), so two containers side by side would not share them. Running several needs a shared file store, a shared key ring
and a shared rate limiter first.

## Versions

`ERP_TAG` in `.env` picks the image version: `gamma` (the latest Gamma release, the default) or an exact version such as `0.1.0-gamma`.
To update: `docker compose pull && docker compose up -d`. The API brings the database to the new schema when it starts; back up first.

## Updates

Every start of the `erp` container, so every update, runs three steps before the API:

1. **Migrations** (`/app/migrate`), unless `MIGRATE_ON_START=false`.
2. **Schema check** (`schema-check`): compares the database with the code: tables, columns, types, required columns, keys, indexes, foreign keys,
   sequences, and for every company table row-level security, the `tenant_isolation` policy and the `gamma_erp_tenant` role's rights.
   - Something **missing**: the list is printed (`docker compose logs erp`) and the container does not start.
   - A column with **another type**, or one the code may leave empty that the database requires: listed, and the container does not start. A type is never changed automatically.
   - Things only in the database (an old column, an old table): a warning; the start goes on.
3. **ANALYZE**: refreshes the database statistics, so the first screens after an update or a big import are not slow.

With `SCHEMA_REPAIR=true` the check first writes a backup (`/data/backups/schema-repair-<time>.dump`, restore with `pg_restore`), then adds only what is
missing (schemas, tables, columns, keys, indexes, foreign keys, sequences, row-level security, policies, rights) and lets a column the code may leave empty
be empty (`DROP NOT NULL`, which changes no data), in one transaction: if one statement fails, nothing is kept and the container does not start.
A required column added to a table with rows gets the type's zero value (false, 0, empty text), as a migration would give it. Set it back to `false` once the database is repaired. The check compares what the code's model describes; objects a migration adds in hand-written SQL
(a conditional unique index, a check constraint) are not part of the comparison.

`/health` says the same: `Healthy`, or `Unhealthy` with "Schema out of date: …" and the list. To run the check by hand:
`docker compose exec erp dotnet /app/Gamma.Erp.Api.dll schema-check` (add `--repair --backup-dir /data/backups` to repair).

### Running migrations from the ERP

For a server whose operator wants to decide when the database changes: set `MIGRATE_ON_START=false` and `MCP_MIGRATIONS=true`.

- **Starting with migrations missing:** the container starts anyway (the schema check's list is printed, the start goes on). Until the migrations run, the screens' API answers 503 "The database is out of date", and `/health` is Unhealthy. Sign-in and the MCP server still answer.
- **See what is missing:** MCP `database_migrations` (administrators): the migrations applied, those missing, and whether runs are allowed here.
- **Run them:** MCP `apply_migrations` (administrators, after an explicit yes):
  1. It backs up the whole database with pg_dump to `BACKUP_DIR` (`migrations-<time>.dump`; restore with `pg_restore`). If the backup fails, nothing is changed.
  2. It applies the missing migrations.
  3. It runs the schema check and ANALYZE.
  4. The ERP opens again.

  `backup=false` skips the backup, only when the administrator has one of their own. Only one run at a time.

A migration changes the database for every company on the server, so leave `MCP_MIGRATIONS` off on a server shared by companies of different owners.

### Configuration of companies made before an update

The migrations change the tables; they never touch a company's configuration (posting scenarios, accounts, menu items…). When a release changes the
country packs, it ships **configuration updates**. After updating, an administrator opens System settings › Configuration updates in each company,
reads what an update would do and applies it; or from the server:
`docker compose exec erp dotnet /app/Gamma.Erp.Api.dll pack-update --company CODE [--apply]`. See `.md/system-settings/configuration-updates.md`.

## Building only the images

From the repository root:

```sh
docker build -f deploy/Dockerfile -t ghcr.io/gamma-wallet/gamma-erp-api:local .
docker build -f deploy/web.Dockerfile -t ghcr.io/gamma-wallet/gamma-erp-web:local .
```

Pull requests are checked by `.github/workflows/ci.yml` (build, tests, the 23 languages; the browser tests only when started by hand). Releases are built by `.github/workflows/release.yml`: pushing a tag `v<version>` publishes both images (amd64 and arm64) and creates the GitHub release.

## Related

- [Start here](../AGENTS.md): the map of this repository
- [Architecture](../.md/architecture.md)
