# FCG - Repositório de Orquestração

Repositório central de infraestrutura da plataforma **FIAP Cloud Games (FCG)** - Fase 2 (Microsserviços).
Contém o `docker-compose.yml` para execução local e todos os manifestos Kubernetes organizados por serviço.

---

## Visão Geral da Arquitetura

```
[UsersAPI] —— UserCreatedEvent ——————————————————————> [NotificationsAPI]

[CatalogAPI] —— OrderPlacedEvent ——> [PaymentsAPI]
                                         │
                                PaymentProcessedEvent
                                         │
                   ┌─────────────────────┴─────────────────────┐
                   ▼                                           ▼
             [CatalogAPI]                              [NotificationsAPI]
       (adiciona à biblioteca)                          (log confirmação)
```

**Broker**: RabbitMQ | **Biblioteca de mensageria**: MassTransit | **DB por serviço**: PostgreSQL

---

## Repositórios dos Microsserviços

| Repositório | Responsabilidade | Porta Docker | NodePort K8s |
|---|---|---|---|
| `fcg-users-api` | Usuários + Auth JWT | 5001 | 30001 |
| `fcg-catalog-api` | Jogos + Biblioteca | 5002 | 30002 |
| `fcg-payments-api` | Simulação de pagamento | - | - |
| `fcg-notifications-api` | Log de eventos | - | - |
| `fcg-shared-events` | Contratos de eventos compartilhados | - | - |

---

## Pré-requisitos

| Ferramenta | Versão mínima | Verificação |
|---|---|---|
| Docker Desktop | 4.x | `docker --version` |
| Kubernetes (Docker Desktop) | - | Settings -> Kubernetes -> Enable |
| kubectl | 1.28+ | `kubectl version --client` |
| .NET SDK | 8.0+ | `dotnet --version` |

---

## Estrutura do Repositório

```
fcg-infra/
├── .env                    # Credenciais (NÃO commitat - ver .gitignore)
├── .env.example            # Template de variáveis de ambiente
├── .gitignore
├── docker-compose.yml
├── k8s/
│   ├── namespace.yaml
│   ├── infra-secrets.yaml
│   ├── rabbitmq.yaml
│   ├── postgres-users.yaml
│   ├── postgres-catalog.yaml
│   ├── users-api/
│   │   ├── deployment.yaml
│   │   ├── service.yaml
│   │   ├── configmap.yaml
│   │   └── secret.yaml
│   ├── catalog-api/
│   │   ├── deployment.yaml
│   │   ├── service.yaml
│   │   ├── configmap.yaml
│   │   └── secret.yaml
│   ├── payments-api/
│   │   ├── deployment.yaml
│   │   ├── service.yaml
│   │   ├── configmap.yaml
│   │   └── secret.yaml
│   └── notifications-api/
│       ├── deployment.yaml
│       ├── service.yaml
│       ├── configmap.yaml
│       └── secret.yaml
└── README.md
```

---

## Variáveis de Ambiente

| Variável | Serviços | Descrição |
|---|---|---|
| `RABBITMQ_USER` / `RABBITMQ_PASSWORD` | Todos | Credenciais do broker RabbitMQ |
| `POSTGRES_USERS_DB/USER/PASSWORD` | UsersAPI | Banco PostgreSQL de usuários |
| `POSTGRES_CATALOG_DB/USER/PASSWORD` | CatalogAPI | Banco PostgreSQL do catálogo |
| `JWT_SECRET_KEY` | UsersAPI, CatalogAPI | Chave de assinatura JWT (mín. 32 chars) |
| `JWT_ISSUER` / `JWT_AUDIENCE` | UsersAPI, CatalogAPI | Configuração JWT |
| `PAYMENT_REJECT_PROBABILITY` | PaymentsAPI | Probabilidade de rejeição (0.0-1.0) |

---

## Parte 1 - Execução com Docker Compose

```bash
# 1. Configure as variáveis de ambiente
cp .env.example .env
# Edite o .env se necessário

# 2. Suba toda a stack (infra + microsserviços)
docker-compose up --build

# 3. Ou em background
docker-compose up --build -d

# 4. Verificar status
docker-compose ps
```

**Serviços expostos:**

| Serviço | URL |
|---|---|
| UsersAPI Swagger | http://localhost:5001/swagger |
| CatalogAPI Swagger | http://localhost:5002/swagger |
| RabbitMQ Management | http://localhost:15672 (fcg / fcgpass) |
| PostgreSQL Users | localhost:5433 |
| PostgreSQL Catalog | localhost:5434 |

---

## Parte 2 - Deploy no Kubernetes (Docker Desktop)

### 2.1 Build das imagens locais

```bash
# A partir da pasta raiz (pai de fcg-infra)
docker build -t fcg-users-api:latest -f fcg-users-api/Dockerfile .
docker build -t fcg-catalog-api:latest -f fcg-catalog-api/Dockerfile .
docker build -t fcg-payments-api:latest -f fcg-payments-api/Dockerfile .
docker build -t fcg-notifications-api:latest -f fcg-notifications-api/Dockerfile .
```

### 2.2 Aplicar todos os manifestos

```bash
cd fcg-infra

# Criar namespace
kubectl apply -f k8s/namespace.yaml

# Aplicar toda a stack de uma vez (recursive)
kubectl apply -f k8s/ --recursive
```

### 2.3 Verificar status

```bash
# Todos os pods devem estar Running
kubectl get pods -n fcg

# Verificar serviços
kubectl get services -n fcg

# Verificar configmaps e secrets
kubectl get configmaps -n fcg
kubectl get secrets -n fcg
```

**Saída esperada:**

```
NAME                    READY   STATUS    RESTARTS
rabbitmq-xxx            1/1     Running   0
postgres-users-xxx      1/1     Running   0
postgres-catalog-xxx    1/1     Running   0
users-api-xxx           1/1     Running   0
catalog-api-xxx         1/1     Running   0
payments-api-xxx        1/1     Running   0
notifications-api-xxx   1/1     Running   0
```

### 2.4 Serviços expostos no Kubernetes

| Serviço | NodePort | URL |
|---|---|---|
| UsersAPI | 30001 | http://localhost:30001/swagger |
| CatalogAPI | 30002 | http://localhost:30002/swagger |
| RabbitMQ Management | 30005 | http://localhost:30005 |

### 2.5 Remover o deploy

```bash
kubectl delete namespace fcg
```

---

## Fluxos de Demonstração

### Fluxo 1 - Cadastro de Usuário

```bash
# Registrar (troca 5001 por 30001 para K8s)
curl -X POST http://localhost:5001/api/auth/register \
  -H "Content-Type: application/json" \
  -d '{"name":"João Silva","email":"joao@fcg.com","password":"Pass@1234"}'

# Verificar log de boas-vindas
docker-compose logs notifications-api
# -> [NOTIFICATION] Sending welcome email to: joao@fcg.com
```

### Fluxo 2 - Compra de Jogo (Aprovada)

```bash
# 1. Login como admin (seed automático: admin@fcg.com / Admin@1234)
ADMIN_TOKEN=$(curl -s -X POST http://localhost:5001/api/auth/login \
  -H "Content-Type: application/json" \
  -d '{"email":"admin@fcg.com","password":"Admin@1234"}' | jq -r '.token')

# 2. Criar jogo
GAME_ID=$(curl -s -X POST http://localhost:5002/api/games \
  -H "Content-Type: application/json" \
  -H "Authorization: Bearer $ADMIN_TOKEN" \
  -d '{"title":"The Witcher 3","description":"RPG","price":99.90,"genre":2,"developer":"CD Projekt","releaseDate":"2015-05-19T00:00:00Z"}' | jq -r '.id')

# 3. Login como usuário
USER_TOKEN=$(curl -s -X POST http://localhost:5001/api/auth/login \
  -H "Content-Type: application/json" \
  -d '{"email":"joao@fcg.com","password":"Pass@1234"}' | jq -r '.token')

# 4. Comprar jogo (publica OrderPlacedEvent)
curl -X POST http://localhost:5002/api/games/$GAME_ID/purchase \
  -H "Authorization: Bearer $USER_TOKEN"
# -> 202 Accepted com orderId

# 5. Verificar logs dos 3 serviços
docker-compose logs payments-api       # Pagamento Aprovado
docker-compose logs catalog-api        # Jogo adicionado à biblioteca
docker-compose logs notifications-api  # E-mail de confirmação
```

### Fluxo 3 - Compra Rejeitada

```bash
# Para forçar rejeição, edite o .env:
# PAYMENT_REJECT_PROBABILITY=1.1
# Reinicie: docker-compose restart payments-api

# Repita o Fluxo 2 - o jogo NÃO será adicionado à biblioteca
docker-compose logs catalog-api        # Payment rejected for OrderId=...
docker-compose logs notifications-api  # (log de rejeição)
```

---

## Observability Stack

> **Stack choice justification (Tech Challenge Phase 3 - Opção B equivalente):**
> This project implements an **AWS-native APM stack** using CloudWatch + AWSSDK.CloudWatch + CloudWatch Logs, which satisfies all three pillars required by the challenge:
>
> | Pillar | Challenge Requirement | AWS Implementation |
> |---|---|---|
> | **Metrics** | Latency, throughput, error rate per status code | `AWSSDK.CloudWatch` - `MetricsMiddleware` emits `RequestCount`, `Latency`, `Http4xx`, `Http5xx` to the `FCG/ApiMetrics` namespace on every HTTP request |
> | **Logs** | Centralized log search | CloudWatch Logs - ECS `awslogs` driver ships all stdout logs from UsersAPI, CatalogAPI, and PaymentsAPI to `/ecs/fcg-*` log groups automatically |
> | **Traces** | Distributed trace of "Compra de Jogo" flow | AWS X-Ray daemon sidecar in ECS task definitions traces HTTP segments; SQS -> Lambda hops appear in the X-Ray Service Map |
>
> The challenge explicitly permits **"(Opcional) AWS API Gateway: para quem desejar explorar a integração com serviços de nuvem gerenciados"**, confirming that an AWS-native stack is an accepted Opção B approach.

### Dashboard

The CloudWatch dashboard definition is stored at `observability/cloudwatch-dashboard.json`.

**Import via AWS CLI:**
```bash
aws cloudwatch put-dashboard \
  --dashboard-name FCG-Overview \
  --dashboard-body file://observability/cloudwatch-dashboard.json \
  --region sa-east-1
```

### Widgets included

| Widget | Source | Metric |
|---|---|---|
| Request Count per Service | `FCG/ApiMetrics` | `RequestCount` (Sum, 60s) |
| Latency p99 | `FCG/ApiMetrics` | `Latency` (p99, 60s) |
| 4xx Errors | `FCG/ApiMetrics` | `Http4xx` (Sum) |
| 5xx Errors | `FCG/ApiMetrics` | `Http5xx` (Sum) |
| ECS CPU Utilization | `AWS/ECS` | `CPUUtilization` per service |
| Lambda Invocations | `AWS/Lambda` | `Invocations` per function |
| Lambda Errors | `AWS/Lambda` | `Errors` per function |
| SQS Messages Sent | `AWS/SQS` | `NumberOfMessagesSent` per queue |

### Log Groups

| Log Group | Populated by |
|---|---|
| `/ecs/fcg-users-api` | ECS awslogs driver |
| `/ecs/fcg-catalog-api` | ECS awslogs driver |
| `/ecs/fcg-payments-api` | ECS awslogs driver |
| `/aws/lambda/fcg-payments-processor` | Lambda runtime |
| `/aws/lambda/fcg-notification-user-created` | Lambda runtime |
| `/aws/lambda/fcg-notification-payment-processed` | Lambda runtime |

---

## API Gateway Configuration

The HTTP API routes and JWT authorizer policy are versioned at `api-gateway/openapi.yaml`.

**Import/update via AWS CLI:**
```bash
# Get the current HTTP API ID
API_ID=$(aws apigatewayv2 get-apis --region sa-east-1 \
  --query "Items[?Name=='fcg-api'].ApiId" --output text)

# Update routes from OpenAPI spec
aws apigatewayv2 reimport-api \
  --api-id $API_ID \
  --body file://api-gateway/openapi.yaml \
  --region sa-east-1
```

**Routes defined:**

| Method | Path | Auth | Backend |
|---|---|---|---|
| POST | `/api/auth/register` | Public | UsersAPI |
| POST | `/api/auth/login` | Public | UsersAPI |
| GET/PUT/DELETE | `/api/users/{id}` | JWT | UsersAPI |
| GET | `/api/games` | Public | CatalogAPI |
| GET | `/api/games/{id}` | Public | CatalogAPI |
| POST | `/api/games` | JWT (Admin) | CatalogAPI |
| POST | `/api/games/{id}/purchase` | JWT | CatalogAPI |
| GET/POST | `/api/games/{gameId}/reviews` | GET=Public, POST=JWT | CatalogAPI |

---

## Serverless Functions - SAM IaC

Lambda function definitions live in `fcg-notifications-api/template.yaml`.

**Deploy all functions:**
```bash
cd ../fcg-notifications-api

# Build
sam build

# Deploy (first time - guided)
sam deploy --guided

# Subsequent deploys
sam deploy
```

**Functions defined:**

| Function | Trigger Queue | Description |
|---|---|---|
| `fcg-notification-user-created` | `fcg-user-created` | Welcome notification on registration |
| `fcg-notification-payment-processed` | `fcg-payment-processed` | Purchase confirmation/rejection notification |
| `fcg-payments-processor` | `fcg-order-placed` | Simulates payment, publishes `PaymentProcessedEvent` |
