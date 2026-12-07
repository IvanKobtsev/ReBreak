# ReBreak API

The API targets .NET 11 and uses ASP.NET Core Identity with PostgreSQL-compatible
storage. The authentication schema has been applied and exercised against
`malisper/pgrust:v0.4-beta`. pgrust is beta software; validate compatibility
again when upgrading it or the EF Core/Npgsql packages.

## Database setup

Set `ConnectionStrings__Auth` in the environment or .NET user secrets. Do not
commit database credentials. For a local pgrust instance, the value should use
the normal Npgsql connection-string format, for example:

```text
Host=localhost;Port=5432;Database=rebreak;Username=postgres;Password=...;Timeout=120;Command Timeout=120
```

The longer timeouts help with pgrust's initial catalog loading. Install the
pinned EF migration tool and apply migrations from this directory:

```powershell
dotnet tool restore
dotnet tool run dotnet-ef database update --project ReBreak.API\ReBreak.API.csproj --startup-project ReBreak.API\ReBreak.API.csproj
```

Run the API test suite with:

```powershell
dotnet test ReBreak.slnx
```

## API documentation

In Development, NSwag serves the OpenAPI document at `/swagger/v1/swagger.json`
and Swagger UI at `/swagger`. The interactive documentation and document are
not exposed outside Development. To exercise protected POST operations in
Swagger UI, first call `/api/auth/csrf`, then enter its `requestToken` in the
operation's `X-CSRF-TOKEN` field. Fetch a new token after signing in or out.

## Authentication

The API uses HTTP-only Identity cookies. Fetch `GET /api/auth/csrf` before
state-changing requests and send its `requestToken` value in the
`X-CSRF-TOKEN` header. The API provides:

- `POST /api/auth/register`, `POST /api/auth/login`, `POST /api/auth/logout`
- `GET /api/auth/me`
- `POST /api/auth/password-reset`
- `GET /api/auth/confirm-email` and `POST /api/auth/confirm-email`
- `GET /api/auth/reset-password` and `POST /api/auth/reset-password/confirm`

Email confirmation is required before sign-in. In Development, generated
confirmation and password-reset links are written to application logs. Email
delivery is intentionally unavailable outside Development; registration and
password-reset requests return `503` until a production provider is configured.
Set `Auth__PublicBaseUrl` to the canonical API origin when testing links locally.
Production deployments must serve the API over HTTPS.
