# MedGraph

Educational medical knowledge platform. It is not a diagnostic or treatment system.
Design and status: [docs/](docs/PROJECT_OVERVIEW.md). Development rules: [AGENTS.md](AGENTS.md).
Production: [deployment guide](docs/DEPLOYMENT.md) · [QA report](docs/QA_REPORT.md).
Starter lessons (drafts awaiting medical review): [content/](content/README.md).

## Run with Docker

Requires Docker. Create your settings file and fill in every empty value (`.env` is ignored by git):

```powershell
Copy-Item .env.example .env
```

```powershell
docker compose up -d --build
```

- Application: <http://localhost:8080>
- API: <http://localhost:5080>, health at `/health/ready`
- Swagger UI (when `ASPNETCORE_ENVIRONMENT=Development`): <http://localhost:5080/swagger>
- PostgreSQL: `localhost:5433`

Sign in to the application with `ADMIN_EMAIL` and `ADMIN_PASSWORD`. In **Users**, make someone a Teacher and
grant **medical reviewer** to a qualified second person: nobody can approve their own writing, so students see
content only after a reviewer publishes it.

The database passwords are applied when the volume is first created. Changing them later does not change the
database; `docker compose down -v` removes the volume **and all data**.

## Develop

Frontend (Node 22.13 or later), with the API running as above. The dev server is at <http://localhost:5173>:

```powershell
npm --prefix frontend install
```

```powershell
npm --prefix frontend run dev
```

Checks: `test`, `lint`, `build`. After an API change, save `/swagger/v1/swagger.json` as
`frontend/openapi.json` and run:

```powershell
npm --prefix frontend run gen:api
```

Backend requires the .NET 10 SDK. Tests start their own PostgreSQL containers, so Docker must be running.

```powershell
dotnet test backend/MedGraph.sln
```

Add a migration after changing the model, and update [docs/DATABASE_DESIGN.md](docs/DATABASE_DESIGN.md):

```powershell
dotnet tool restore
```

```powershell
dotnet ef migrations add <Name> -p backend/MedGraph.Infrastructure -s backend/MedGraph.API -o Persistence/Migrations
```
