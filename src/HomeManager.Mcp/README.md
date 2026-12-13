# HomeManager MCP

Servidor [MCP](https://modelcontextprotocol.io) que deixa um agente de IA cuidar da despensa da casa. A pessoa escreve "acabou o leite" ou "Sorvete - 27,90 - Skimo" no Telegram; o agente escolhe a ferramenta e este servidor chama a API do HomeManager.

```
Telegram ── agente ──stdio── homemanager-mcp ──HTTPS── /api/pantry ── PostgreSQL
```

O servidor é fino de propósito: traduz intenção em chamada e resposta em texto curto. As regras (qual lote sai primeiro, o que é duplicado, quanto falta para o mínimo) vivem na API e estão no [contrato da despensa](../../docs/pantry-contract.md).

## Ferramentas

| Ferramenta | Para quê | Tipo |
|---|---|---|
| `pantry_find_products` | Achar produtos e ver o estoque; várias buscas numa chamada | leitura |
| `pantry_get_product` | Lotes, validades e últimas movimentações de um produto | leitura |
| `pantry_get_alerts` | O que acabou, está acabando ou vai vencer | leitura |
| `shopping_list_get` | Pedidos e sugestões de compra | leitura |
| `purchases_get_history` | O que foi comprado, onde e por quanto | leitura |
| `pantry_register_purchase` | Registrar uma compra inteira, ditada ou lida de nota | só acrescenta |
| `pantry_add_stock` | Entrada sem compra: carga inicial, presente | só acrescenta |
| `shopping_list_add` | Pôr um item na lista | só acrescenta |
| `pantry_consume` | Usou ou acabou | altera |
| `pantry_discard` | Estragou ou venceu | altera |
| `pantry_correct_lot` | Corrigir ou completar um lote: quantidade, tamanho da embalagem, validade, local | altera, idempotente |
| `pantry_update_product` | Definir o mínimo, renomear, mudar categoria ou local padrão | altera, idempotente |
| `pantry_undo` | Desfazer uma operação inteira | altera, idempotente |
| `shopping_list_remove` | Tirar um item da lista | altera, idempotente |

O tipo vai também nas anotações MCP (`readOnlyHint`, `destructiveHint`, `idempotentHint`), para o cliente decidir quando pedir aprovação.

Exemplo de resposta de `pantry_find_products`:

```
Resultados para "leite":
- "Leite" (productId 1111…) | estoque: 1,5 embalagens, 1500 ml | ABAIXO DO MÍNIMO | mínimo: 3 embalagens | 2 embalagens de 1000 ml para o mínimo | VENCE LOGO, em 2026-12-20 | unidade: ml | categoria: "Laticínios"
```

## Decisões de design

| Decisão | Porquê | Custo |
|---|---|---|
| **Ferramentas por intenção**, não uma por endpoint | O agente escolhe pela frase da pessoa. "Acabou" e "estragou" são ferramentas diferentes, embora o pedido HTTP seja igual. | Mais ferramentas: as definições somam cerca de 21 KB, que o agente carrega no contexto de cada conversa. |
| **Descrições em inglês, com frases em português** | Cada uma diz quando usar, quando não usar, o que fazer antes e depois. Os exemplos são o que as pessoas escrevem. | Textos longos, que precisam acompanhar as mudanças do contrato. |
| **Categoria e local por nome** | O agente conhece "Geladeira", não um UUID. Nome errado devolve a lista dos válidos, e ele se corrige sozinho. Numa compra ou entrada, o registro é gravado sem o detalhe e o resultado avisa: recusar 27 itens por causa de um local não ajuda ninguém, e há clientes que pausam o servidor após alguns erros seguidos. | Um pedido a mais (`/lookups`) quando há nomes. |
| **Opcionais com um só tipo no schema** | O SDK anuncia `["string","null"]`, que alguns provedores de modelo recusam. O `ToolFactory` publica só `"string"`, fora de `required`. Um `null` explícito continua aceito. | As ferramentas são criadas por código próprio, em vez do `WithTools<T>` do SDK. |
| **Parâmetros planos** | Modelos erram mais com objetos aninhados. A exceção é a lista de itens de uma compra, que vai inteira numa chamada para ser gravada e desfeita de uma vez. | Validação do tipo "um ou outro" fica para a API e para a descrição. |
| **`clear: ["minimum"]` para apagar um campo** | Muitos clientes preenchem com `null` o que não usam. Se `null` apagasse, uma correção de marca poderia apagar a validade. Aqui, `null` significa "não informado". | Um parâmetro a mais em duas ferramentas. |
| **Texto curto em português**, em vez de JSON | Custa menos contexto e já diz o que importa ("VENCIDO", "ABAIXO DO MÍNIMO"). Traz os ids do próximo passo. | Não serve para um programa que queira os dados estruturados. |
| **Erros que dizem o que fazer** | Cada código da API vira uma instrução: perguntar à pessoa, usar outra unidade, buscar de novo. | Código novo na API cai numa mensagem genérica até ganhar a sua. |
| **Detalhes que faltam numa compra são perguntados de uma vez** | O resultado lista validade e tamanho em falta e pede uma só mensagem. O local não é perguntado, só gravado quando a pessoa diz. A resposta completa os lotes com `pantry_correct_lot`. | Preço errado não se corrige: desfaz-se a compra e registra-se de novo. |
| **`force` nunca é automático** | Em possível duplicata ou validade vencida, quem decide é a pessoa. | Uma pergunta a mais na conversa. |
| **Uma `Idempotency-Key` por chamada**, repetida nas retentativas | Se a resposta se perder, a API devolve a original em vez de gravar de novo. | Uma nova chamada do agente tem outra chave; nesse caso vale a proteção de duplicata da API. |
| **Textos guardados vão entre aspas, numa linha só** | Nome, nota e texto de cupom são escritos por terceiros. Assim não se passam por outra linha do resultado, e as instruções do servidor avisam que são dados. | Reduz o risco de prompt injection, não o elimina. A confirmação da pessoa antes de gravar é a outra barreira. |
| **stdio**, sem porta aberta | O agente e o servidor ficam na mesma máquina. Nada a expor nem a autenticar localmente. | Um processo por cliente. |

### Demora e falhas

A API fica num plano gratuito que dorme e pode levar cerca de um minuto para acordar. Cada pedido tem até 2 minutos no total, com 3 novas tentativas (após 3, 10 e 25 segundos) só em falha de conexão e em 502, 503 ou 504. Os outros erros voltam na hora.

**O cliente MCP precisa esperar mais do que isso.** Se ele permitir configurar o tempo limite por ferramenta, use 180 segundos ou mais.

## Configuração

| Variável | Valor |
|---|---|
| `HOMEMANAGER_API_URL` | Endereço base da API, sem `/api/pantry`. Tem de ser `https`, exceto em localhost. |
| `HOMEMANAGER_API_KEY` | Chave do household, começa com `hm_` |

Sem elas, o processo termina com código 1 e diz no stderr o que falta. Os logs vão todos para o stderr, porque o stdout é do protocolo. A chave nunca é escrita em log.

### Criar a chave

Só quem é `owner` do household pode, com o próprio login (JWT do Supabase):

```bash
curl -X POST "$API/api/households/$HOUSEHOLD_ID/api-keys" \
  -H "Authorization: Bearer $JWT" -H "Content-Type: application/json" \
  -d '{"name": "Mordomo", "scopes": ["pantry:read", "pantry:write"]}'
```

- O campo `key` da resposta **só aparece uma vez**.
- O `name` é o autor que aparece no histórico das movimentações.
- Para um agente que só consulta, basta `pantry:read`: as ferramentas de escrita respondem que falta o escopo.
- Para revogar: `DELETE /api/households/{householdId}/api-keys/{id}`.

## Publicar para Linux x64

```bash
dotnet publish src/HomeManager.Mcp -c Release -r linux-x64 --self-contained true -o publish
```

Copie a pasta `publish` para o servidor e dê permissão de execução com `chmod +x homemanager-mcp`. Não é preciso instalar o .NET nem a ICU. São 83 MB em disco; com o runtime do .NET 10 já instalado, `--self-contained false` gera 3,6 MB.

### Memória

Medido no build acima, em contêiner Debian x64, com uma API falsa local:

| Momento | RSS |
|---|---|
| Após listar as ferramentas | 56 MB |
| Após 4 chamadas | 64 MB |
| Após 1000 chamadas seguidas | 85 MB |
| 20 segundos depois, ocioso | 91 MB |

O projeto desliga o GC concorrente, o PGO dinâmico e a globalização para gastar menos. O build com trimming parcial ocupou 28 MB em disco, mas falhou ao iniciar: sem reflexão, o SDK não tem os metadados JSON dos tipos dos parâmetros. Fazer funcionar exigiria gerar os serializadores em compilação, também para `Optional<T>`, e não compensa aqui. AOT não foi tentado, pelo mesmo motivo.

## Ligar a um cliente

Muitos clientes MCP por stdio aceitam um formato parecido com este:

```json
{
  "mcpServers": {
    "homemanager": {
      "command": "/opt/homemanager-mcp/homemanager-mcp",
      "env": {
        "HOMEMANAGER_API_URL": "https://homemanager.example.com",
        "HOMEMANAGER_API_KEY": "hm_..."
      }
    }
  }
}
```

Declare as variáveis na configuração do cliente: vários deles não repassam as do ambiente. O arquivo passa a conter a chave, por isso restrinja a leitura (`chmod 600`).

> **Hermes Agent:** ainda não confirmamos como a instalação do dono está configurada, nem o formato que ela espera. O exemplo acima é genérico. Consulte a documentação da versão instalada para saber onde declarar o comando, as variáveis e o tempo limite.

## Experimentar com o MCP Inspector

```bash
dotnet build src/HomeManager.Mcp

# Interface no navegador
npx @modelcontextprotocol/inspector \
  -e HOMEMANAGER_API_URL=http://localhost:8080 -e HOMEMANAGER_API_KEY=hm_... \
  dotnet src/HomeManager.Mcp/bin/Debug/net10.0/homemanager-mcp.dll

# Linha de comando
npx @modelcontextprotocol/inspector --cli \
  -e HOMEMANAGER_API_URL=http://localhost:8080 -e HOMEMANAGER_API_KEY=hm_... \
  dotnet src/HomeManager.Mcp/bin/Debug/net10.0/homemanager-mcp.dll \
  --method tools/call --tool-name pantry_find_products --tool-arg 'queries=["leite"]'
```

Listar as ferramentas funciona sem a API no ar; chamá-las, não.

## Código e testes

| Onde | O quê |
|---|---|
| `Tools/` | As ferramentas: descrições, parâmetros e montagem do pedido. `ToolFactory` ajusta os schemas. |
| `Api/` | Cliente HTTP, retentativas, erros e tradução de nomes em ids |
| `PtText.cs` | Respostas em português |
| `PantryMcpServer.cs` | Registro do servidor e instruções gerais para o agente |

```bash
dotnet test tests/HomeManager.Mcp.Tests   # não precisa de Docker nem da API
```

Os testes usam o cliente do SDK: entram pelos argumentos JSON da ferramenta e verificam o pedido HTTP que sairia. Um deles inicia o executável de verdade e conversa com ele por stdio.
