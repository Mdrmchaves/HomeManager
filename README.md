# HomeManager

![CI](https://github.com/Mdrmchaves/HomeManager/actions/workflows/ci.yml/badge.svg)

A household management app for shared homes: track belongings, finances and tasks
across one or more households with multiple members. This repository contains the
.NET API and the Angular web app.

**Live web app:** https://home-manager-wine.vercel.app (requires sign-up)

<!-- Screenshots (add PNGs to docs/images/ and uncomment):
![Finance dashboard](docs/images/finance-dashboard.png)
![Belongings](docs/images/belongings.png)
![Planning](docs/images/planning.png)
-->

## Features

| Module | API | Web | Mobile* |
|---|---|---|---|
| Households: create, join with an invite code, multiple members | ✅ | ✅ | ✅ |
| Household settings: rename, default currency, delete | ✅ | — | ✅ |
| Belongings: items with locations, categories and photos | ✅ | ✅ | ✅ |
| Belongings: resolve / restore items (history) | ✅ | — | ✅ |
| Pantry: products, stock lots with expiry, purchases, shopping list, undo | ✅ | 🚧 | 🚧 |
| Pantry: household API keys for agents | ✅ | — | — |
| Finance: accounts, credit cards with billing cycles, transactions, transfers, installments, budget, planning, exchange rates | ✅ | ✅ | ✅ |
| Finance: bulk import of transactions and accounts (JSON) | ✅ | ✅ | — |
| Tasks: CRUD, complete / reopen, recurrence, assignees | ✅ | 🚧 | ✅ |

✅ implemented · 🚧 placeholder screen only ("coming soon") · — not available

On the Web, the standalone `/budget` route is also a placeholder; budget is available
inside the Finance screen. The Web dashboard timeline widget still uses mock data.

\*Mobile client (React Native / Expo), kept in a separate repository.

## Tech stack

- **API:** .NET 10, ASP.NET Core, EF Core 9 + Npgsql 9.0.4 (pinned), FluentValidation, Serilog. Hosted on Render.
- **Database:** PostgreSQL on Supabase, split into `shared`, `inventory`, `pantry`, `finance` and `tasks` schemas.
- **Auth:** Supabase Auth. The API validates Supabase JWTs (issuer discovery plus the `authenticated` audience). Agents use a household API key that only works on the pantry endpoints.
- **Storage:** Supabase Storage (`item-photos` bucket, first path segment is the household id).
- **Web:** Angular 21 (standalone components, Signals), Tailwind CSS v4. Deployed on Vercel.
- **Exchange rates:** [Frankfurter API](https://frankfurter.dev), called by the API.
- **Tests:** xUnit, `WebApplicationFactory`, Testcontainers (PostgreSQL).

## Architecture notes

- **Layering:** Controllers call services (one interface per domain), which use the EF Core `DbContext`.
  Requests and responses use DTOs; input is validated with FluentValidation.
- **Tenant isolation:** endpoints check household membership, and IDs referenced in a
  request (account, location, category, planning item, assignee, photo path) are
  verified to belong to the caller's household (`HouseholdScope`). Integration tests
  cover cross-household (IDOR) access.
- **Defense in depth:** the SQL scripts in [`supabase/sql/`](supabase/sql) enable
  row-level security and scope storage policies per household.
- **Pantry ledger:** stock is an append-only list of movements, so any operation can be undone. Writes are
  idempotent and serialized per household. Routes and rules are in [`docs/pantry-contract.md`](docs/pantry-contract.md) (in Portuguese).
- **User sync:** a middleware mirrors the authenticated Supabase user into the local
  `users` table (cached in memory).
- **Frontend state:** finance data lives in a signal-based store (`FinanceStateService`)
  with in-list updates and cache invalidation.

## Getting started

### Prerequisites

.NET 10 SDK, Node.js 22, Docker (for the tests only), and a Supabase project (database and auth).

### API

```bash
cd src/HomeManager.API
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Host=...;Port=5432;Database=postgres;Username=...;Password=..."
dotnet user-secrets set "Supabase:Url" "https://<project>.supabase.co"
dotnet run   # listens on http://localhost:8080 (or $PORT)
```

The environment variables `DATABASE_URL` and `SUPABASE_URL` take precedence over the
settings above. `AllowedOrigins` (`;`-separated) configures CORS and defaults to
`http://localhost:4200`. Swagger UI is available in the Development environment.

### Web

```bash
cd src/HomeManager.Web
npm install
npm start    # http://localhost:4200
```

`npm start` first creates `src/environments/environment.development.ts` from
`environment.ts` if it does not exist. That git-ignored file is where your local
values go: `apiUrl` (for example `http://localhost:8080`), `supabase_url` and
`supabase_anonKey`. For production builds, `npm run build` generates
`environment.prod.ts` from the `API_URL`, `SUPABASE_URL` and `SUPABASE_ANON_KEY`
environment variables.

## Testing

- **API** (`tests/HomeManager.API.Tests`, xUnit): 432 unit and integration tests against a real PostgreSQL 17 container (Testcontainers, refuses non-local database hosts). Covers tenant isolation and IDOR checks, billing cycles, FX conversion, recurrences, planning, and the pantry ledger with its idempotency and concurrency rules.
- **Web** (`ng test`, Vitest): 266 specs for core services, the finance store, finance calculations and key components.
- **Measured line coverage:** API `Services/Finance` 87.6%, `Services/Tasks` 88.1%, `Services/Authorization` 100%, `Services/Pantry` 99.1%, whole API 84.1% (generated migrations excluded); Web `src/app/core` 100%, whole web app 50.6% (feature components are covered selectively; their calculations live in tested pure functions).
- **Run:** `dotnet test src/HomeManager.sln` (Docker must be running) and `cd src/HomeManager.Web && npx ng test --watch=false --coverage`.
- **CI gate:** the pipeline fails if `Services/Finance` drops below 82%, `Services/Tasks` below 83%, `Services/Authorization` below 95%, `Services/Pantry` below 94%, or Web `src/app/core` line coverage below 95%. Limits are the measured value minus 5 points, rounded down.

## Status

Active personal project. Mobile is the current focus; the web app is being brought
to feature parity (Pantry and Tasks screens in progress).

## Development with AI assistants

This repository includes a [`CLAUDE.md`](CLAUDE.md) file that gives coding agents
(such as Claude Code) the project context: stack, constraints and conventions.
Development is AI-assisted, with human review of the changes.

## License

MIT. See [LICENSE](LICENSE).
