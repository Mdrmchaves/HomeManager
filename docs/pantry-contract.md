# Contrato da Despensa

Contrato entre a API (`src/HomeManager.API`) e os seus clientes, a começar pelo MCP (`src/HomeManager.Mcp`).
Os formatos JSON são os records de [`src/HomeManager.Contracts`](../src/HomeManager.Contracts); este documento define rotas, regras e erros.
Para mudar o contrato, mudam os dois no mesmo PR.

## Conceitos

| Conceito | O que é |
|---|---|
| **Produto** | O que se considera intercambiável na hora de comprar. "Maionese" e "Maionese de alho" são produtos diferentes; Hellmann's e Oderich são marcas do mesmo produto. |
| **Lote** | Embalagens iguais que entraram juntas, com a mesma validade. 2 sachês de 800 g e 1 pote de 475 g são dois lotes. Marca, embalagem e validade vivem aqui. |
| **Movimentação** | Linha append-only do histórico. A quantidade do lote é sempre a soma das suas movimentações. |
| **Operação** | Todas as movimentações de um mesmo pedido. Consumir pode tocar vários lotes; desfaz-se a operação inteira. |
| **Compra** | O que foi pago, onde e quando. Uma linha pode ou não gerar lote. |

## Autenticação

- **Pessoas:** JWT do Supabase, como no resto da API. `householdId` é obrigatório na query string.
- **Agente:** header `X-Api-Key`. A chave pertence a um household, por isso `householdId` é opcional; se vier diferente do da chave, a resposta é 404.
- **Escopos da chave:** `pantry:read` (GET e `POST /products/search`) e `pantry:write` (o resto).
- **A chave só vale em `/api/pantry`.** Em qualquer outro endpoint a resposta é 401.
- A origem (`agent` ou `manual`) e o autor saem da credencial, nunca do pedido. O autor de uma chave é o nome dela, por exemplo "Mordomo".

### Gestão das chaves (só JWT, só `owner` do household)

| Método | Rota | Resultado |
|---|---|---|
| POST | `/api/households/{householdId}/api-keys` | 201. Corpo: `name`, `scopes`, `expiresAt?`. Devolve `id` e `key`; **a chave completa só aparece aqui**. |
| GET | `/api/households/{householdId}/api-keys` | 200. Nome, prefixo, escopos, `lastUsedAt`, `expiresAt`, `revokedAt`. |
| DELETE | `/api/households/{householdId}/api-keys/{id}` | 204. Revoga. |

Formato da chave: `hm_` + 32 bytes aleatórios em base64url. O banco guarda só o SHA-256.

## Endpoints

Todos em `/api/pantry`. Sucesso devolve `PantryResponse<T>`; a coluna Resposta mostra o `T`.

### Produtos

| Método | Rota | Corpo | Resposta |
|---|---|---|---|
| GET | `/products?categoryId&locationId&level` | | `ProductSummary[]` |
| POST | `/products/search` | `SearchProductsRequest` | `ProductSearchResult[]`, na ordem das consultas |
| GET | `/products/{id}` | | `ProductDetail` (lotes ativos e últimas 20 movimentações) |
| POST | `/products` | `CreateProductRequest` | 201 `ProductSummary` |
| PATCH | `/products/{id}` | `UpdateProductRequest` | `ProductSummary` |
| DELETE | `/products/{id}` | | 204. Reversível; recusa se houver estoque. |
| POST | `/products/{id}/restore` | | `ProductSummary` |

### Estoque

| Método | Rota | Corpo | Resposta |
|---|---|---|---|
| POST | `/stock/add` | `AddStockRequest` | 201 `StockOperationResponse` |
| POST | `/stock/consume` | `RemoveStockRequest` | `StockOperationResponse` |
| POST | `/stock/discard` | `RemoveStockRequest` | `StockOperationResponse` |
| PATCH | `/lots/{id}` | `UpdateLotRequest` | `UpdateLotResponse` |
| POST | `/operations/{operationId}/revert` | | `RevertResponse` |
| GET | `/alerts?expiringWithinDays=7` | | `PantryAlerts` |

### Compras

| Método | Rota | Corpo | Resposta |
|---|---|---|---|
| POST | `/purchases` | `RegisterPurchaseRequest` | 201 `PurchaseDetail` |
| GET | `/purchases?from&to&productId&store&page=1&pageSize=20` | | `PagedResult<PurchaseDetail>`, mais recentes primeiro |
| GET | `/purchases/{id}` | | `PurchaseDetail` |

### Lista de compras

| Método | Rota | Corpo | Resposta |
|---|---|---|---|
| GET | `/shopping-list` | | `ShoppingList` |
| POST | `/shopping-list` | `AddShoppingItemRequest` | 201 `ShoppingItemResponse` |
| PATCH | `/shopping-list/{id}` | `UpdateShoppingItemRequest` | `ShoppingItemResponse` |
| DELETE | `/shopping-list/{id}` | | 204. Marca como `removed`. |

### Apoio

| Método | Rota | Resposta |
|---|---|---|
| GET | `/lookups` | `PantryLookups`: categorias do tipo `despensa` e locais |

## Regras

### Unidades
- Cada produto tem uma unidade de conteúdo: `g`, `ml` ou `un`. Não muda depois de criado.
- Os pedidos aceitam também `kg`, `l` e `package`. A API converte e responde sempre na unidade do produto.
- Misturar dimensões (ml num produto em g) dá 400 `incompatible_unit`.
- `packageContentUnit` omitido significa a unidade do produto; `package` não é aceito nesse campo.
- Conteúdo da embalagem é opcional. Se faltar num produto em `un`, vale 1. Nos outros fica desconhecido: o lote conta em embalagens, mas não entra em `totalContent`.
- Quantidades são maiores que zero e têm até 3 casas decimais. Só a correção de um lote aceita zero.
- Lotes, linhas de compra e itens da lista trazem `contentUnit`; é `null` nas linhas e itens sem produto.
- As respostas arredondam a 3 casas. Retirar a quantidade mostrada esvazia o lote.
- `contentUnit` e `unit` são obrigatórios: se faltarem, 400.

### Entrada
- Nomes de produto são únicos no household, ignorando maiúsculas e espaços nas pontas. Repetir dá 409 `product_exists` com o `existingId`. Um produto excluído também ocupa o nome: restaurar em vez de recriar; a mensagem do erro diz que ele está excluído.
- Um produto excluído dá 404 em tudo, menos em `/restore`. Excluir também tira da lista os seus itens abertos.
- `newProduct` cria produto e lote na mesma transação. Repetir o mesmo `newProduct` noutra linha da compra reaproveita o produto; com outra `contentUnit`, 400.
- Entrada já vencida (`expiresOn` anterior a hoje) dá 409 `expired_on_entry`, a não ser com `force: true`.
- Linhas da compra sem `productId` nem `newProduct` ficam só no histórico, e `description` é obrigatória.
- `description` guarda o texto original da nota. A busca de produtos também procura nele.
- `enteredOn` é a data da compra ou, em `/stock/add`, hoje.
- Sem `locationId`, vale o local padrão do produto. Sem `currency`, a moeda padrão do household.
- Uma compra fecha os itens da lista dos produtos comprados e os de `closeShoppingItemIds`.
- `missingFields` de uma linha lista o que falta hoje no lote (`expiresOn`, `packageContent`, `locationId`) e encolhe à medida que se preenche. É vazio nas linhas que não geraram lote.
- `packageContent` de uma linha é o registrado na compra; se era desconhecido, é o atual do lote.

### Correção de lote
- `packageContent` e `packageContentUnit` seguem as regras da entrada. `packageContentUnit` sem `packageContent` dá 400.
- `packageContent: null` limpa o valor; num produto em `un`, volta a 1.
- Mudar o conteúdo não mexe nas embalagens que restam nem gera movimentação; só muda `totalContent`.

### Saída
- Por produto, sai primeiro o lote com validade mais próxima. Lotes sem validade vêm depois, por ordem de entrada. Para escolher, usar `lotId`.
- Em unidade de conteúdo, a API converte para fração de embalagem: 300 ml de uma caixa de 1 l são 0,3.
- Consumir em conteúdo exige que os lotes usados tenham conteúdo conhecido; senão, 409 `unknown_package_content`.
- Pedir mais do que há dá 409 `insufficient_stock`, sem consumo parcial. A mensagem diz quanto há.

### Desfazer
- Desfazer cria movimentações contrárias; nada é apagado.
- Desfazer uma compra também a marca como `voided`, libera a `receiptKey` e reabre os itens da lista que ela fechou, exceto se o produto já tiver outro item aberto. Só é possível se os lotes dela não tiverem outras movimentações em vigor.
- Se o resultado deixar um lote negativo ou devolver estoque a um produto excluído, 409 `not_revertible`. Desfazer duas vezes dá 409 `already_reverted`. Uma operação de desfazer não pode ser desfeita.
- Numa correção de lote, só a quantidade é desfeita. Validade, local, marca, embalagem e conteúdo não têm histórico.

### Mínimo e quantidade a comprar
- `low` é estar abaixo do mínimo, mas acima de zero. `out` é zero, com ou sem mínimo.
- Mínimo em `package`: comprar `ceil(mínimo - embalagens)`.
- Mínimo em conteúdo: falta `mínimo - totalContent`, dividida pelo tamanho da última embalagem que entrou e arredondada para cima. Sem tamanho conhecido, só a falta.

### Filtros e lista
- Ids de outro household nos filtros dos GET dão 404.
- `locationId` em `/products` procura lotes ativos nesse local; sem estoque, vale o local padrão do produto.
- Pôr na lista um produto que já tem item aberto, ou o mesmo texto ignorando maiúsculas, dá 409 `already_on_list`.
- Sugestões da lista são produtos **com mínimo** abaixo dele e que não estejam já na lista.

### Datas
- `expiresOn` e `purchasedOn` são datas sem hora. "Hoje" é o dia em UTC-3, como no módulo de Tasks.

### PATCH
- Campo ausente não muda. Campo com `null` é limpo. Campos obrigatórios não aceitam `null`.

### Repetições
1. **`Idempotency-Key`** em todo POST, PATCH e DELETE de escrita. Obrigatória com `X-Api-Key`, opcional com JWT.
   - Mesma chave e mesmo pedido: devolve a resposta original, com `Idempotency-Replayed: true`.
   - Mesma chave e pedido diferente: 409 `idempotency_key_reused`.
   - Só sucessos são guardados; depois de um erro, a mesma chave pode ser reenviada.
2. **Repetição suspeita.** Um pedido idêntico a outro bem-sucedido nos últimos 2 minutos, com outra chave, dá 409 `possible_duplicate` em `/stock/add`, `/stock/consume`, `/stock/discard` e `/purchases`. Com `force: true` passa. Pedidos sem `Idempotency-Key` também contam, e o campo `force` é ignorado na comparação.
3. **`receiptKey`** é única entre as compras em vigor do household. Repetir dá 409 `receipt_already_imported`, e `force` não contorna.

## Erros

| Status | Corpo | Quando |
|---|---|---|
| 400 | `PantryError`, ou o `ValidationProblemDetails` do ASP.NET com `errors` | Pedido inválido. O cliente tem de aceitar os dois formatos. |
| 401 | vazio | Sem credencial, ou chave inválida, expirada ou revogada |
| 403 | vazio | Chave sem o escopo necessário |
| 404 | `PantryError` | Não existe ou é de outro household, sem distinguir |
| 409 | `PantryError` | Conflito com o estado atual; `code` diz qual |
| 429 | vazio, com `Retry-After` | Mais de 60 pedidos por minuto na mesma chave |

Os códigos estão em `PantryErrorCodes`.

## Ferramentas do MCP

O MCP não tem regras de negócio: traduz intenção em chamada e resposta em texto curto.

| Ferramenta | Endpoint | Para quê |
|---|---|---|
| `pantry_find_products` | `/products/search`, ou `/products` sem consultas | Achar produtos e ver o estoque. Aceita várias consultas. Usada antes de qualquer escrita. |
| `pantry_get_product` | `/products/{id}` | Lotes, validades e últimas movimentações |
| `pantry_get_alerts` | `/alerts` | O que acabou, está acabando ou vai vencer |
| `shopping_list_get` | `/shopping-list` | Pedidos e sugestões, com "X para o mínimo" |
| `purchases_get_history` | `/purchases` | O que foi comprado, onde e por quanto |
| `pantry_register_purchase` | `POST /purchases` | Registrar compra, ditada ou vinda de nota |
| `pantry_add_stock` | `POST /stock/add` | Entrada sem compra: carga inicial, presente |
| `pantry_consume` | `POST /stock/consume` | Usou ou acabou |
| `pantry_discard` | `POST /stock/discard` | Estragou ou venceu |
| `pantry_correct_lot` | `PATCH /lots/{id}` | Corrigir quantidade, validade ou local |
| `pantry_update_product` | `PATCH /products/{id}` | Definir o mínimo, renomear, mudar categoria |
| `pantry_undo` | `POST /operations/{id}/revert` | Desfazer uma operação |
| `shopping_list_add` | `POST /shopping-list` | Pôr na lista |
| `shopping_list_remove` | `DELETE /shopping-list/{id}` | Tirar da lista |

- As ferramentas recebem categoria e local **por nome** e resolvem com `/lookups`. Nome desconhecido devolve erro com a lista dos válidos, exceto em `pantry_register_purchase` e `pantry_add_stock`: ali o registro é gravado sem esse detalhe, e o resultado avisa.
- As de escrita avisam na descrição que o agente deve confirmar com a pessoa antes de chamar.
- O MCP gera uma `Idempotency-Key` por chamada de ferramenta e a reutiliza nas próprias retentativas.
- Em `possible_duplicate` e `expired_on_entry`, o MCP não repete com `force` sozinho: devolve o aviso, e o agente pergunta.

## Dados que não entram

CPF, dados de cartão e a imagem ou o XML da nota. `receiptKey` guarda só a chave de acesso.
