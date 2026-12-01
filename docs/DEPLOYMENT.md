# MedGraph — Deployment

**Status:** the production configuration has been verified on a local Docker host with a self-signed
certificate (see [QA_REPORT.md](QA_REPORT.md)). MedGraph has **not** been deployed to any real server.

Topology: one Linux host running Docker Compose. Only Nginx is published (80 and 443). The API and PostgreSQL
are reachable only on the internal network.

```
Internet ──▶ web (Nginx: TLS, static files) ──/api──▶ api (ASP.NET Core) ──▶ db (PostgreSQL, volume)
                                                      migrate (runs once per start)
```

## 1. Before the first deployment

- [ ] Linux host with Docker Engine and Compose **2.24 or later** (`!reset` and `!override` are used). 2 vCPU,
      4 GB RAM and 20 GB disk are a reasonable start; this has not been load-tested for concurrent users.
- [ ] A DNS name pointing at the host, and a certificate for it.
- [ ] Ports 80 and 443 open; **nothing else** from outside.
- [ ] A named, qualified **medical reviewer** other than the content authors.
- [ ] Content sources whose licences permit your use ([Project overview](PROJECT_OVERVIEW.md#source-licensing)).
- [ ] Decide how a user who forgets a password is helped: there is no password reset yet (decision D9).

## 2. Certificate

Place `fullchain.pem` and `privkey.pem` in `TLS_CERT_DIR`. The web server runs as user id 101:

```bash
sudo install -d -m 750 -o 101 -g 101 /etc/medgraph/tls
sudo install -m 640 -o 101 -g 101 fullchain.pem privkey.pem /etc/medgraph/tls/
```

With Let's Encrypt, copy the renewed files there from a deploy hook and reload:
`$COMPOSE exec web nginx -s reload`. Automatic issuance is not part of this setup.

## 3. Configuration

```bash
cp .env.production.example .env.production
chmod 600 .env.production
openssl rand -hex 32   # run once for each of the three secrets
```

| Variable | Required | Meaning |
|---|---|---|
| `SERVER_NAME` | yes | Public host name; other host names are dropped |
| `TLS_CERT_DIR` | yes | Folder with the certificate files |
| `DB_OWNER_PASSWORD` | yes | Schema owner, used by migrations |
| `DB_APP_PASSWORD` | yes | Restricted role the API uses; it cannot alter the audit log |
| `JWT_SIGNING_KEY` | yes | At least 32 random characters. Changing it signs everyone out of access tokens |
| `ADMIN_EMAIL`, `ADMIN_PASSWORD` | first run | Bootstrap administrator; remove afterwards and change the password in the profile |
| `API_IMAGE`, `WEB_IMAGE` | recommended | Image tags; give every release a new tag |
| `HTTP_PORT`, `HTTPS_PORT`, `HTTPS_PORT_SUFFIX` | no | For non-standard ports |
| `AUTH_REQUESTS_PER_MINUTE` | no | Sign-in and registration limit per client address (default 20). A class behind one address shares it |
| `DOCKER_SUBNET` | no | Internal network; the API trusts forwarded client addresses only from it |

Database passwords take effect when the volume is first created. To change one later, alter the role in
PostgreSQL and update the file together.

All commands below assume:

```bash
export COMPOSE="docker compose -f docker-compose.yml -f docker-compose.prod.yml --env-file .env.production"
```

## 4. First deployment

```bash
$COMPOSE config --quiet          # fails if a required value is missing
$COMPOSE build
$COMPOSE up -d --wait            # database, then migrations, then API, then web
$COMPOSE ps -a                   # db, api, web healthy; migrate "Exited (0)"
BASE_URL=https://$SERVER_NAME HTTP_URL=http://$SERVER_NAME \
  SMOKE_EMAIL=... SMOKE_PASSWORD=... node deployment/smoke-test.mjs
```

The smoke test needs Node 22 and can run from any machine. It changes no content. Do not put passwords in
shell history on a shared host; read them with `read -rs SMOKE_PASSWORD; export SMOKE_PASSWORD`.

Then sign in, create Teacher accounts, grant **medical reviewer**, change the bootstrap password and delete the
two `ADMIN_` lines.

## 5. Database migrations

- Migrations run in the one-shot `migrate` service with the owner role, before the API starts. The API never
  migrates on its own. If `migrate` fails, the new API does not start: read `$COMPOSE logs migrate`.
- It is safe to run again: applied migrations are skipped and privileges are re-granted.
- Apply by hand: `$COMPOSE run --rm migrate`.
- See what a release will run before applying it, from a development machine:

  ```bash
  dotnet tool restore
  dotnet ef migrations script --idempotent -p backend/MedGraph.Infrastructure -s backend/MedGraph.API -o upgrade.sql
  ```

- **There is no automatic downgrade.** Roll back by restoring the backup taken before the upgrade (section 7).
- New migrations: add with `dotnet ef migrations add`, review the generated SQL for destructive steps, and
  update [DATABASE_DESIGN.md](DATABASE_DESIGN.md).

## 6. Upgrading

1. Read the release's migrations.
2. `sh deployment/scripts/backup.sh` and copy the file off the host.
3. Set new `API_IMAGE` and `WEB_IMAGE` tags in `.env.production`.
4. `git pull` (or copy the release), then `$COMPOSE build`.
5. `$COMPOSE up -d --wait`. Expect a short interruption while the API restarts.
6. Run the smoke test and the checklist in section 10.

## 7. Backup, restore and rollback

**Backup** (verifies that the dump can be read, then keeps it):

```bash
sh deployment/scripts/backup.sh /var/backups/medgraph
```

Schedule it daily, keep several generations, **copy them to another machine** and protect them: they contain
personal data and password hashes. A dump does not include roles, which the first start of a new volume creates.
Keep `.env.production` backed up separately and securely.

**Restore** replaces all data and has downtime:

```bash
CONFIRM_RESTORE=yes sh deployment/scripts/restore.sh /var/backups/medgraph/<file>.dump
```

On a new host: configure sections 2–3, `$COMPOSE up -d --wait`, then restore. Rehearse this periodically.

**Rollback**

| Situation | Action |
|---|---|
| Bad release, no new migration | Set the previous image tags, `$COMPOSE up -d --wait` |
| Bad release with a migration | Set the previous tags **and** restore the pre-upgrade backup. Data written since is lost |
| Certificate problem | Replace the files, `$COMPOSE exec web nginx -s reload` |

Never run `$COMPOSE down -v` on a server: it deletes the database volume.

## 8. Operations

| Task | How |
|---|---|
| Health | `https://host/healthz` (web), `https://host/health/ready` (API and database). Monitor both from outside |
| Logs | `$COMPOSE logs -f api web`; API logs are JSON with a trace id that error pages show. Rotated at 5 × 20 MB per service |
| Database outage | The API answers 503 with `Retry-After` and recovers on its own |
| Restart | `$COMPOSE restart api`; Nginx finds the new container by itself |
| Rotate the signing key | Change it and `$COMPOSE up -d --wait`; users continue after their session renews |
| Compromised account | Deactivate it in **Users**; its access ends within 15 minutes |
| Updates | Rebuild monthly with `$COMPOSE build --pull` for base-image patches |

## 9. Security notes and limits

In place: TLS 1.2+, HSTS, content security policy, unknown hosts dropped, non-root containers, read-only API
filesystem, dropped capabilities, restricted database role, append-only audit log, hashed passwords and refresh
tokens, rate limits and lockout.

Not in place; weigh before real users:

- No password reset or email verification; registration is open to anyone who can reach the site and reveals
  whether an email is already registered.
- Five wrong passwords lock an account for 15 minutes, which someone could do deliberately to a known email.
- Access tokens stay valid up to 15 minutes after deactivation or a role change.
- Secrets are environment variables readable by anyone with Docker access on the host.
- **Keep "unreviewed material" switched off** (the default) on a server with real students: it shows lessons nobody has checked.
- Base images are referenced by moving tags; pin digests if you need reproducible builds. Images have not been
  scanned for operating-system vulnerabilities.
- One host: no redundancy, and no metrics or alerting.
- Personal data is stored; check the privacy law that applies to your users.

## 10. Smoke test checklist

Automated (`deployment/smoke-test.mjs`): health, headers, redirect, caching, hidden API explorer, refused
anonymous and cross-site requests, sign-in, cookie flags, core reads, session renewal and sign-out.

By hand after each release, with test accounts:

- [ ] Certificate shows the right name and is not near expiry.
- [ ] Sign in, reload the page (still signed in), sign out.
- [ ] A student sees the dashboard and library but no management menu.
- [ ] Open a lesson; bookmark it; reload; the bookmark remains.
- [ ] Open the graph from the lesson; select a node; open its lesson.
- [ ] An author saves a draft; a different reviewer sees it in the review queue.
- [ ] Take a quiz and see the result.
- [ ] A phone-width window has no sideways scrolling.
- [ ] `$COMPOSE logs api` shows no new errors.
- [ ] A backup completes after the release.

## 11. Browser tests (disposable environments only)

`frontend/e2e` creates accounts and content, so **never run it against real data**. Against a throwaway stack
with a bootstrap administrator and `AUTH_REQUESTS_PER_MINUTE=500`:

```bash
cd frontend
E2E_BASE_URL=https://localhost:58443 E2E_ADMIN_EMAIL=... E2E_ADMIN_PASSWORD=... E2E_PASSWORD=... npm run e2e
```

It uses the installed Chrome (`E2E_BROWSER=msedge` for Edge).
