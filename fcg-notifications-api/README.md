# FCG NotificationsAPI

Microsserviço responsável por simular o envio de e-mails de notificação da plataforma FIAP Cloud Games. Não possui banco de dados nem endpoints HTTP externos - opera exclusivamente via mensageria.

## Responsabilidades

- Consome `UserCreatedEvent` -> loga "e-mail de boas-vindas" no console
- Consome `PaymentProcessedEvent` -> se `Approved`, loga "e-mail de confirmação de compra"; se `Rejected`, loga mensagem de rejeição

## Eventos Consumidos

| Evento | Fila | Ação |
|--------|------|------|
| `UserCreatedEvent` | `notifications-user-created` | Log de boas-vindas |
| `PaymentProcessedEvent` | `notifications-payment-processed` | Log de confirmação ou rejeição |

## Variáveis de Ambiente

| Variável | Descrição | Exemplo |
|----------|-----------|---------|
| `RabbitMQ_Host` | Host do RabbitMQ | `rabbitmq` |
| `RabbitMQ_Username` | Usuário RabbitMQ | `fcg` |
| `RabbitMQ_Password` | Senha RabbitMQ | `fcg@pass` |

## Executar Localmente

```bash
# A partir do repositório fcg-infra
docker-compose up notifications-api
```

## Testes

```bash
dotnet test tests/Notifications.UnitTests/
```