# Ledger API

API REST simulada de livro-razão financeiro (ledger) desenvolvida em **C# / ASP.NET Core 8**, **Entity Framework Core** e **PostgreSQL**, focada em **consistência transacional (ACID)**, **controle de concorrência otimista**, **idempotência**, **estornos auditáveis** e **relatórios por período com SQL JOINs**.

> **Aviso:** Este é um sistema educacional e simulado de portfólio. Não movimenta dinheiro real e não se integra a instituições financeiras.

---

## 1. Problema que Resolve

Sistemas financeiros exigem garantias estritas contra condições de corrida, cobranças duplicadas por retries de rede, saldos negativos indevidos e perda de trilha de auditoria. A **Ledger API** demonstra como modelar contas, transações e lançamentos (`ledger_entries`) de forma imutável e auditável, mantendo integridade mesmo diante de falhas ou requisições repetidas.

---

## 2. Funcionalidades

- Cadastro e consulta de contas (`POST /api/accounts`, `GET /api/accounts/{id}`).
- Consulta de saldo atualizado (`GET /api/accounts/{id}/balance`).
- Depósitos (`POST /api/transactions/deposit`).
- Saques com validação de saldo insuficiente (`POST /api/transactions/withdraw`).
- Transferências atômicas entre contas com validação de moeda e saldo (`POST /api/transactions/transfer`).
- Estorno de transações (`POST /api/transactions/{id}/reverse`) com bloqueio contra estorno duplicado.
- Identificação de transações duplicadas via `IdempotencyKey` (replay seguro sem aplicar duas vezes).
- Histórico de movimentações por conta (`GET /api/accounts/{id}/transactions`).
- Relatório de extrato por período com totais de créditos, débitos e saldo líquido (`GET /api/accounts/{id}/statement?fromUtc=...&toUtc=...`).

---

## 3. Regras Financeiras Documentadas

1. **Valores positivos e precisão decimal:** todas as operações exigem `Amount > 0` e utilizam `decimal(18,2)` (`MidpointRounding.ToEven`), evitando imprecisões de ponto flutuante (`double`/`float`).
2. **Proibição de saldo negativo:** saques, transferências e estornos que debitem uma conta validam `Balance >= Amount` dentro da transação ACID; caso contrário, retornam `422 Unprocessable Entity`.
3. **Atomicidade em transferências:** uma transferência grava **1 transação** e **2 lançamentos** (`Debit` na origem + `Credit` no destino) dentro de uma única transação `Serializable`. Se qualquer etapa falhar, ocorre rollback integral.
4. **Idempotência obrigatória:** toda operação de escrita exige `IdempotencyKey` (índice único no banco). Requisições repetidas com a mesma chave retornam `200 OK` com `isIdempotentReplay: true` e o registro original, sem alterar saldos novamente.
5. **Controle de concorrência otimista:** cada conta possui `Version` (`[ConcurrencyCheck]`), incrementada a cada alteração de saldo. Conflitos concorrentes geram `DbUpdateConcurrencyException`, convertida em `409 Conflict`.
6. **Imutabilidade e estornos:** lançamentos nunca são deletados ou editados. Um estorno gera uma nova transação do tipo `Reversal` com lançamentos inversos, marca `IsReversed = true` na transação original e aplica índice único em `ReversedTransactionId`. Uma transação de estorno não pode ser estornada novamente.
7. **Ordenação determinística em transferências:** contas envolvidas são carregadas ordenadas por `Id` para reduzir risco de deadlock.

---

## 4. Tecnologias Utilizadas

| Categoria | Tecnologia |
| :--- | :--- |
| Linguagem & Runtime | C# 12 / .NET 8 (LTS) |
| Framework Web | ASP.NET Core Web API |
| Banco de Dados & ORM | PostgreSQL 16 + Entity Framework Core 8 (`Npgsql`) |
| Documentação | Swagger / OpenAPI (`Swashbuckle.AspNetCore`) |
| Testes | xUnit + `WebApplicationFactory` + EF Core SQLite (in-memory) |
| Containers & CI | Docker, Docker Compose, GitHub Actions |

---

## 5. Arquitetura

```mermaid
flowchart LR
    Client["Cliente HTTP"] --> MW["GlobalExceptionMiddleware"]
    MW --> Ctrl["Controllers (Accounts, Transactions)"]
    Ctrl --> Svc["LedgerService (ACID + Idempotência + Concorrência)"]
    Svc --> Db["LedgerDbContext (EF Core + Índices)"]
    Db --> PG[("PostgreSQL (accounts, transactions, ledger_entries)")]
```

---

## 6. Estrutura de Diretórios

```text
02-ledger-api/
├── .config/dotnet-tools.json
├── .github/workflows/ci.yml
├── src/Ledger.Api/
│   ├── Controllers/          # AccountsController, TransactionsController
│   ├── Data/                 # LedgerDbContext e Migrations EF Core
│   ├── Domain/               # Account, LedgerTransaction, LedgerEntry, Enums
│   ├── DTOs/                 # Contratos de entrada/saída e PeriodStatementResponse
│   ├── Exceptions/           # LedgerException, NotFound, Conflict, InsufficientBalance
│   ├── Middleware/           # GlobalExceptionMiddleware
│   ├── Services/             # ILedgerService, LedgerService
│   ├── Program.cs
│   └── appsettings.json
├── tests/
│   ├── Ledger.UnitTests/
│   └── Ledger.IntegrationTests/
├── .env.example
├── Dockerfile
├── docker-compose.yml
├── LICENSE
└── Ledger.sln
```

---

## 7. Pré-requisitos

- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- PostgreSQL 16+ ou Docker + Docker Compose

---

## 8. Instalação e Configuração do Ambiente

```bash
git clone https://github.com/luansoyer-png/ledger-api.git
cd ledger-api
cp .env.example .env
dotnet restore Ledger.sln
```

Configure `ConnectionStrings__DefaultConnection` no `.env` ou em variáveis de ambiente (nunca versionar credenciais reais).

---

## 9. Como Executar

### Via .NET CLI

```bash
dotnet tool restore
dotnet tool run dotnet-ef database update --project src/Ledger.Api
dotnet run --project src/Ledger.Api
```

### Via Docker Compose

```bash
docker compose up --build
```

Swagger disponível em `http://localhost:8081/swagger`.

---

## 10. Como Executar os Testes

```bash
dotnet test Ledger.sln --configuration Release --verbosity normal
```

### Evidências de Testes Executados

| Suíte | Projeto | Testes Executados | Aprovados |
| :--- | :--- | :---: | :---: |
| Testes Unitários | `Ledger.UnitTests` | 5 | 5 |
| Testes de Integração | `Ledger.IntegrationTests` | 5 | 5 |
| **Total** | **Ledger.sln** | **10** | **10** |

---

## 11. Exemplos de Endpoints

### Criar conta

```bash
curl -X POST http://localhost:8081/api/accounts \
  -H "Content-Type: application/json" \
  -d '{"ownerName":"Luan Matos","accountNumber":"ACC-1001","currency":"BRL"}'
```

### Realizar depósito idempotente

```bash
curl -X POST http://localhost:8081/api/transactions/deposit \
  -H "Content-Type: application/json" \
  -d '{"accountId":"ACCOUNT_ID","amount":500.00,"description":"Aporte inicial","idempotencyKey":"dep-0001"}'
```

### Transferência entre contas

```bash
curl -X POST http://localhost:8081/api/transactions/transfer \
  -H "Content-Type: application/json" \
  -d '{"sourceAccountId":"ACC_A","destinationAccountId":"ACC_B","amount":150.00,"description":"Pagamento","idempotencyKey":"trf-0001"}'
```

### Estorno de transação

```bash
curl -X POST http://localhost:8081/api/transactions/{transactionId}/reverse \
  -H "Content-Type: application/json" \
  -d '{"reason":"Estorno solicitado","idempotencyKey":"rev-0001"}'
```

### Relatório de extrato por período

```bash
curl "http://localhost:8081/api/accounts/{accountId}/statement?fromUtc=2026-01-01T00:00:00Z&toUtc=2026-12-31T23:59:59Z"
```

---

## 12. Decisões Técnicas

- **Modelo `transactions` + `ledger_entries`:** separa a intenção de negócio (depósito, saque, transferência, estorno) dos impactos individuais em cada conta, permitindo consultas com `JOIN` e auditoria de `BalanceAfter`.
- **Índices estratégicos:** índices únicos em `accounts.AccountNumber`, `transactions.IdempotencyKey` e `transactions.ReversedTransactionId`, além de índice composto `(AccountId, CreatedAtUtc)` em `ledger_entries` para acelerar extratos por período.

---

## 13. Limitações Conhecidas

- Não implementa conversão cambial entre contas de moedas diferentes (retorna `400 Bad Request`).
- Controle de concorrência utiliza locking otimista (`Version`) — cenários de altíssima contenção em uma única conta podem exigir fila ou locking pessimista (`SELECT ... FOR UPDATE`).

---

## 14. Melhorias Futuras

- Implementar testes de carga concorrente contra PostgreSQL real usando **Testcontainers**.
- Adicionar **Transactional Outbox** para publicar eventos financeiros de forma confiável.
- Suporte a paginação no histórico de movimentações.
