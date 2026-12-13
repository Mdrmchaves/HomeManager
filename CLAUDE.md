# HomeManager — Contexto do Projecto

> **Fonte de verdade: o código.** Se este documento divergir do código, o código tem razão.

> **Navegação**: Existe a skill `/find` com o mapa completo do projecto (onde cada domínio vive, padrões de grep, pontos de entrada por feature). Invocar `/find` antes de qualquer pesquisa no código, ao planear uma implementação, ou sempre que precisar de localizar ficheiros sem exploração desnecessária.

---

## Visão Geral

Aplicação de gestão doméstica. Módulos: **Pertences** (bens duráveis), **Despensa** (consumíveis), **Finance** (contas, transações, orçamento, planeamento, câmbio), **Tasks** (CRUD + complete/reopen), Dashboard.

**Clientes:**
- **Primário**: HomeManager.Mobile (repo separado, React Native) — prioridade máxima de compatibilidade
- **Web**: HomeManager.Web (Angular 21, neste repo) — o Mobile é o foco actual; a app web está a ser levada à paridade de funcionalidades (ecrãs de Despensa e Tasks em curso)

---

## Stack

| Camada | Escolha |
|--------|---------|
| Backend | .NET 10, ASP.NET Core, EF Core 9, Npgsql **9.0.4** (pinned), FluentValidation 12, Serilog |
| Database | PostgreSQL via Supabase — schemas: `shared`, `inventory`, `pantry`, `finance`, `tasks` |
| Auth | Supabase JWT validado pelo .NET via OIDC JWKS; chave de API (`X-Api-Key`) só na Despensa |
| Frontend Web | Angular 21 standalone, Tailwind CSS v4, `@supabase/supabase-js` v2.95.3 |

---

## Estado Actual (2026-12-13)

**Funcional end-to-end**: Auth, Households, Pertences CRUD + resolve/restore (só backend), Locations CRUD, Despensa (só backend; ver secção própria), Finance completo (contas, transações, orçamento, câmbio, dashboard calculado), Planning (`finance.planning_items`, `PlanningController` em `/api/planning`; um item pode gerar tarefas recorrentes/parcelas em `tasks`), Tasks CRUD + complete/reopen (`ClearDueDate` no PUT limpa o prazo).

**Infra**: testes em `tests/HomeManager.API.Tests` (xUnit + `WebApplicationFactory` + Testcontainers; `dotnet test src/HomeManager.sln`, exige Docker); CI em `.github/workflows/ci.yml`; IDOR: ids referenciados num pedido são validados contra o household do utilizador via `Services/Authorization/HouseholdScope.cs`; scripts SQL de RLS/storage em `supabase/sql/` (item-photos: 1.º segmento do path = household id); controllers herdam de `ApiControllerBase` (`GetUserId`, `FromError`).

**Bugs/Gaps activos:**

| ID | Descrição | Impacto |
|----|-----------|---------|
| GAP-03 | UI da Despensa (`despensa-tab.html`) mostra "Em breve". O separador ainda chama `/api/pantry/items`, que já não existe; o erro é ignorado e nada muda no ecrã | Alto |
| GAP-05 | A migração `AddPantryModule` (schema `pantry`, `shared.api_keys`, remoção de `inventory.pantry_items`) está criada e testada localmente, mas **ainda não foi aplicada em produção**. Sem ela, `/api/pantry` e as chaves de API falham lá | Alto |
| GAP-04 | Web: `/tasks` e `/budget` são placeholders "Em breve" (budget existe dentro do ecrã Finance) | Médio |

---

## Restrições Críticas

| Restrição | Razão |
|-----------|-------|
| **Nunca actualizar Npgsql para v10+** | v10 tem bug com batch commands — `ObjectDisposedException` em `SaveChangesAsync()` |
| **Não partilhar DbContext entre UserSyncMiddleware e controllers** | Causa `ObjectDisposedException`. Middleware cria scope próprio via `IServiceScopeFactory` |
| **Não alterar ordem do middleware pipeline** | UserSync depende de auth já executado; controllers dependem de UserSync |
| **Não remover `ReferenceHandler.IgnoreCycles`** | `Household ↔ HouseholdUser` são bidirecccionais — remove causa loop de serialização |
| **Não fazer queries sem filtro de HouseholdUser** | Row-level security enforced na aplicação, não na DB |
| **`postcss.config.json` deve ser JSON** (nunca `.js`/`.mjs`) | esbuild do Angular ignora silenciosamente configs não-JSON |
| **Não usar Angular Material na UI** | Stack é Tailwind puro — Material está instalado mas não usado |
| **Não usar `ChangeDetectorRef`/`markForCheck()`** | Arquitectura é 100% Angular Signals |
| **Services de Finance/Planning/Tasks/Pantry usam o `TimeProvider` injectado**, nunca `DateTime.UtcNow` | Os testes controlam o relógio |
| **Erros de service levam `ApiErrorCode`; controllers mapeiam via `FromError`** — nunca comparar `Message` | `ErrorCode` é interno (`[JsonIgnore]`), o contrato JSON não muda |
| **Mudanças breaking na API requerem coordenação com Mobile** | Mobile é o cliente primário |
| **Migrações são irreversíveis em produção** | Confirmar com utilizador antes de criar qualquer migração |

---

## Decisões Não Óbvias

- **`ValidAudience = "authenticated"`** — activo. Supabase emite JWTs com este audience exacto.
- **UserSyncMiddleware** usa `IMemoryCache` (TTL 5 min) — evita upsert à DB em cada request.
- **`CalcRefMonth` (Finance)**: CC com `closeDay` definido — se `date.Day > closeDay` → `refMonth = mês seguinte`; senão → `refMonth = mês da data`. Com `closeMonthIsNext = true` (fecho no mês seguinte) a regra inverte-se: `date.Day <= closeDay` → `refMonth = mês anterior`; senão mês da data. Conta normal (ou sem `closeDay`) → `refMonth = mês da data`.
- **`locationId = "null"` (string)** — para filtrar itens sem localização, passar a string literal `"null"`, não null/omitir.
- **`tags`** armazenado como JSONB string (array stringificado `'["a","b"]'`) — não é sistema de FK.
- **Hungarian notation**: campos privados de instância usam prefixo `m_` (ex: `m_householdService`). Services antigos usam `_` — é tech debt, não corrigir em passant.
- **`HouseholdService.GetMyHouseholds(Guid.Empty, userId)`** — primeiro argumento é morto, o serviço ignora-o.
- **`Models.Tasks.Task` vs `System.Threading.Tasks.Task`** — clash de nomes. Resolvido com `using TaskEntity = HomeManager.API.Models.Tasks.Task;` em `ApplicationDbContext`, `TaskService`, e qualquer ficheiro que importe ambos.
- **Tasks GET é por data**, não paginado. `GET /api/tasks?householdId=&date=YYYY-MM-DD` — o Mobile usa carrossel de dias. Para `date == hoje`: vencidas → do dia → sem prazo → concluídas hoje (ordenação em memória pós-fetch).
- **Tasks recorrência** — geração lazy no GET (`EnsureRecurrenceInstancesAsync`). `CompleteTask` nunca gera próxima instância; o GET do dia seguinte faz isso. Soft delete de recorrência via `is_active=false`.
- **`FinanceBudget.Income` e `FinanceBudget.IncomeCurrency` — colunas órfãs** (tech debt): O dashboard calcula as alocações de categoria usando `totalIncome` das transações reais (não `budget.Income`). Os campos existem na DB e no modelo mas não são usados em nenhum cálculo desde 2026-06-21. `UpsertBudgetRequest` aceita-os por backward-compat mas ignora-os. Cleanup futuro: remover as colunas via migration + remover os campos do modelo + simplificar o request.

---

## Nomenclatura

- **Texto UI**: Português (PT-BR). **Código**: Inglês.
- `inventory.items` → "Pertences"; schema `pantry` → "Despensa"
- `destination` valores na DB: `Keep`, `Sell`, `Donate`, `Trash`, `Undecided` (title-case)
- Labels UI: Keep→Manter, Sell→Vender, Donate→Doar, Trash→Descartar, null/Undecided→Indefinido
- Finance categories: `lf`, `cf`, `co`, `mt`, `pr`, `es`
- Account types: `account` | `cc`; Transaction types: `income` | `expense`
- Novos campos privados C#: prefixo `m_`

---

## Dev Setup

```bash
# Backend (http://localhost:8080 | Swagger: /swagger)
cd src/HomeManager.API
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Host=...;Port=5432;..."
dotnet user-secrets set "Supabase:Url" "https://your-project.supabase.co"
dotnet run

# Frontend Web (http://localhost:4200)
cd src/HomeManager.Web
npm install && npm start   # prestart/prewatch criam environment.development.ts (git-ignored) a partir de environment.ts; preencher apiUrl, supabase_url, supabase_anonKey

# Testes (backend) — exigem Docker (Testcontainers, postgres:17-alpine)
dotnet test src/HomeManager.sln
```

**Env vars produção (backend)**: `DATABASE_URL`, `SUPABASE_URL`, `PORT`
**Env vars produção (frontend/Vercel)**: `SUPABASE_URL`, `SUPABASE_ANON_KEY`, `API_URL` (`npm run build` gera `environment.prod.ts`)

---

## Despensa

Rotas, regras e erros: [`docs/pantry-contract.md`](docs/pantry-contract.md). Formatos JSON: `src/HomeManager.Contracts`, partilhado com o MCP. Mudar o contrato é mudar os dois no mesmo PR.

- **Tabelas** (schema `pantry`, mapeadas em `Data/PantryModelConfiguration.cs`): `products`, `stock_lots`, `stock_movements`, `purchases`, `purchase_lines`, `shopping_list_items`, `idempotency_records`. As chaves ficam em `shared.api_keys`.
- **`stock_lots.quantity` é cache** da soma das movimentações. Só o `PantryLedger` a altera, sempre com a movimentação correspondente. `stock_movements` é append-only: desfazer cria movimentações contrárias.
- **Toda a escrita passa pelo `PantryWriter`**: uma transação que bloqueia a linha do household (`for no key update`), verifica a `Idempotency-Key` e grava a resposta. As verificações de estoque, nomes e recibos dependem desse bloqueio; não escrever fora dele.
- **Erros**: os services lançam `PantryException` e o `PantryControllerBase` converte em `PantryError`. É a excepção ao padrão `ApiResponse`/`FromError` dos outros módulos, porque o erro tem de desfazer a transação.
- **`PantryCaller`** (household, utilizador ou chave, origem) é resolvido uma vez por pedido. Não há utilizador "Mordomo" em `shared.users`: apareceria no Mobile como membro e responsável de tarefas.
- **Chave de API**: o esquema por omissão continua a ser o JWT. Só os controllers da Despensa usam o esquema `Pantry` (`Authentication/PantryAuth.cs`), que escolhe entre chave e JWT. A chave não passa pelo UserSync, porque só é autenticada em `UseAuthorization`; por isso o `UseRateLimiter` vem depois.
- **Endpoint novo da Despensa**: herdar de `PantryControllerBase` e pôr `[Authorize(PantryAuth.ReadPolicy)]` ou `WritePolicy`. O `PantryAccessTests` falha se faltar lá a chamada correspondente.
- **`Extensions/ContractJson.cs`** torna obrigatórios os campos sem valor por omissão dos records do contrato. Sem isso, uma unidade em falta virava `package`.

---

## Schema `tasks`

### `tasks.tasks`

| Column | Type | Notes |
|--------|------|-------|
| id | UUID PK | |
| household_id | UUID FK | → shared.households.id ON DELETE CASCADE |
| recurrence_id | UUID FK | → tasks.task_recurrences.id ON DELETE SET NULL, nullable |
| title | varchar(255) | Required |
| description | text | Nullable |
| assignee_id | UUID FK | → shared.users.id ON DELETE SET NULL, nullable |
| due_date | timestamptz | Nullable — gravado como meio-dia UTC (12:00Z) do dia alvo |
| status | varchar(20) | `'active'` (default) \| `'completed'` |
| completed_at | timestamptz | Set ao completar |
| completed_by | UUID FK | → shared.users.id ON DELETE SET NULL, nullable |
| created_by | UUID FK | → shared.users.id ON DELETE CASCADE |
| created_at | timestamptz | |
| updated_at | timestamptz | |

Índice principal: `(household_id, due_date, status)`

### `tasks.task_recurrences`

| Column | Type | Notes |
|--------|------|-------|
| id | UUID PK | |
| household_id | UUID FK | → shared.households.id ON DELETE CASCADE |
| assignee_id | UUID FK | → shared.users.id ON DELETE SET NULL, nullable |
| pattern | varchar(20) | `'daily'` \| `'weekly'` \| `'monthly'` |
| recurrence_day | int | null=daily \| 1-7=weekly (Dom=1, Sab=7) \| 1-31=monthly |
| is_active | boolean | default true; soft delete via `is_active=false` |
| created_by | UUID FK | → shared.users.id ON DELETE CASCADE |
| created_at | timestamptz | |

### Tasks — /api/tasks e /api/task-recurrences [Authorize]

| Method | Route | Retorno |
|--------|-------|---------|
| GET | `/api/tasks?householdId=&date=YYYY-MM-DD` | `ApiResponse<List<TaskResponse>>` |
| GET | `/api/tasks/{id}` | `ApiResponse<TaskResponse>` |
| POST | `/api/tasks` | 201 + `ApiResponse<TaskResponse>` |
| PUT | `/api/tasks/{id}` | `ApiResponse<TaskResponse>` |
| DELETE | `/api/tasks/{id}` | 204 No Content |
| POST | `/api/tasks/{id}/complete` | `ApiResponse<TaskResponse>` |
| POST | `/api/tasks/{id}/reopen` | `ApiResponse<TaskResponse>` |
| PUT | `/api/task-recurrences/{id}` | `ApiResponse<TaskRecurrenceResponse>` |
| DELETE | `/api/task-recurrences/{id}` | 204 No Content (soft delete: `is_active=false`) |

**Lógica do GET por data** (`TodayInHouseholdTz` usa UTC-3 fixo):
- `date < hoje` → só `completed_at` nesse dia, status = `'completed'`
- `date = hoje` → active (due=hoje + vencidas + sem prazo) + completed hoje + gera recorrências
- `date > hoje` → active due=date + gera recorrências

**Ordenação para `date == hoje`**: vencidas (rank 0) → do dia (rank 1) → sem prazo (rank 2) → concluídas (rank 3)

**Geração lazy de recorrências**: `EnsureRecurrenceInstancesAsync` — só cria instância se não existir nesse dia. Nunca gera para `date < hoje`. Dívida técnica conhecida: sem locking, dois GETs simultâneos podem gerar duplicados (desprezível para 1-2 utilizadores).

**`due_date` gravado como meio-dia UTC** (`12:00:00Z`) para evitar drift de fuso em conversões ±12h. Comparações por dia usam range `[dayStart, dayEnd)` nunca igualdade exacta.

**Domingo = 1, Sábado = 7** para `recurrence_day` weekly.

---

## Ficheiros Sensíveis

| Ficheiro | Porquê |
|---------|--------|
| `Data/Migrations/` | Irreversíveis em produção |
| `Extensions/ServiceCollectionExtensions.cs` | Todo o pipeline de DI |
| `Program.cs` | Ordem do middleware |
| `Web/src/environments/environment.ts` | Placeholders injectados pelo Vercel |
