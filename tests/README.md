# Testes do backend

Projeto: `tests/HomeManager.API.Tests` (xUnit). Integração exige Docker (Testcontainers, `postgres:17-alpine`).

## Pastas
- `Unit/`: funções puras, sem `ApiFactory` (helpers `internal static` dos services).
- `Finance/`, `Planning/`, `Tasks/`, `Household/`, `Inventory/`, `Pantry/`: testes de integração por área.
- `Infrastructure/`: `ApiFactory`, `Seed`, `FakeRatesHandler`, `TestClock`, `TestAuthHandler`.

## Regras
1. Classes de integração usam `[Collection(ApiCollection.Name)]` (um container; os testes rodam em série).
2. **Todo teste começa com `await api.ResetAsync();`** (relógio volta a 2026-06-15T15:00Z UTC, taxas limpas) e cria **o próprio household** com `Seed.CreateHouseholdAsync(api, ...)`. Nunca dependa de dados de outra classe nem dos households A/B (reservados aos testes de IDOR).
3. Relógio: `api.Clock.SetUtcNow(...)` (aceita voltar no tempo) / `Advance`. Câmbio: `api.Rates.SetRate("EUR","BRL",6m[, date])`, `api.Rates.Fail = true`, `api.Rates.Calls`. Requisição não configurada devolve 404; nada sai para a internet.
4. **Nunca edite `Infrastructure/` fora da Onda 0.** Falta um helper? Reporte.
5. Testes descrevem o comportamento atual. Achou bug? Não corrija: escreva o teste com o comportamento atual e marque `// BUG?: descrição`.
6. Em `Pantry/`, um endpoint novo tem de entrar no `PantryAccessTests` (acesso entre households e escopos); o próprio teste falha se faltar.

## Como rodar
```
dotnet test src/HomeManager.sln
dotnet test src/HomeManager.sln --collect:"XPlat Code Coverage"   # gera coverage.cobertura.xml
```

## Cobertura e gate
O CI mede a cobertura de linhas e falha se `Services/Finance`, `Services/Tasks`, `Services/Authorization` ou `Services/Pantry` ficarem abaixo do mínimo (medido − 5 pontos, arredondado para baixo; os limites estão no topo do passo "Coverage gate" em `.github/workflows/ci.yml`). No Web, o `thresholds` do `angular.json` exige o mesmo para `src/app/core` (sem `mock` e `models`). Ao escrever testes novos, não baixe esses números: se a cobertura cair, o PR quebra.

**Convenção `// BUG?`**: quando um teste revela um comportamento que parece errado, ele descreve o comportamento atual e recebe o comentário `// BUG?: descrição`. Não corrija o código dentro do PR de testes. Os `// BUG?` são listados no relatório da etapa, com a decisão de corrigir em PR separado ou aceitar.
