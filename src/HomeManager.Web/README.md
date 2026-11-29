# HomeManager Web

Angular 21 client for the HomeManager API (standalone components, Signals, Tailwind CSS v4).
See the [root README](../../README.md) for the full project overview.

## Run

```bash
npm install
npm start    # http://localhost:4200
```

`npm start` creates `src/environments/environment.development.ts` from `environment.ts`
if it is missing. This git-ignored file holds your local values:

| Key | Meaning |
|---|---|
| `apiUrl` | Base URL of the API, for example `http://localhost:8080` |
| `supabase_url` | Supabase project URL |
| `supabase_anonKey` | Supabase anon (publishable) key |

`environment.ts` is committed with empty values and must stay that way.

## Build

`npm run build` first runs `scripts/inject-env.js`, which writes the git-ignored
`src/environments/environment.prod.ts` from the `API_URL`, `SUPABASE_URL` and
`SUPABASE_ANON_KEY` environment variables, then runs `ng build`.
