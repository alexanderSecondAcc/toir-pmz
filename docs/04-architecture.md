# Архитектура

```mermaid
flowchart LR
  Web[Веб, React] --> N[nginx]
  Desk[Десктоп, Avalonia] --> N
  Mob[Мобильное, MAUI] --> N
  N --> G[API Gateway, YARP<br>JWT, лимит запросов]
  G --> A[auth-service]
  G --> C[core-service]
  G --> R[reporting-service]
  G --> S[notification-service]
  C -- события --> Q[(RabbitMQ)]
  R -- отчёт готов --> Q
  Q --> S
  S -- SSE --> G
  S -- email --> M[SMTP]
  A & C & R & S --> D[(PostgreSQL)]
```

Микросервисы требует задание. База одна, схемы разные: для одного завода это проще в обслуживании, чем четыре базы. Сервис отчётов только читает схему `core`.

## Паттерны

| Паттерн | Где | Зачем |
|---|---|---|
| API Gateway | `src/Gateway` | одна точка входа, общий лимит запросов |
| Observer через брокер | `EventBus`, `EventConsumer` | core не знает, кто и как уведомляет |
| Strategy | `IReportBuilder` | новый отчёт добавляется одним классом |
| Template Method | `ReferenceController<T>` | один CRUD на все справочники |
| DTO | `src/Contracts` | одни модели для сервисов, десктопа и мобильного |
| MVVM | `desktop/ViewModels` | логика отдельно от разметки |
| Очередь операций | `SyncService` | работа без связи с последующей отправкой |

## Безопасность

- Пароли хранятся как bcrypt. JWT живёт 1 час, refresh-токен 7 дней, одноразовый, в базе только его SHA-256.
- В вебе refresh-токен лежит в HttpOnly SameSite=Strict cookie, а запросы с ней требуют заголовка `X-Client` (защита от CSRF).
- Область видимости по роли накладывается в одном месте: `Queries.VisibleTo`.
- Все запросы к БД параметризованы, React экранирует вывод, CSP запрещает чужие скрипты.
- Лимит: 100 запросов в минуту на пользователя, 20 попыток входа в минуту с одного адреса.
- Файлы отчётов и локальный кэш клиентов зашифрованы AES-256-GCM. Ключ десктопа защищён DPAPI, мобильного Android Keystore.
- Все изменяющие операции пишутся в `audit.log`.
- HTTPS включается на внешнем прокси. На учебном стенде его нет.

## API

Спецификации OpenAPI: [docs/openapi](openapi), в работающей системе Swagger UI: <http://localhost:8080/swagger>. Ошибки всех сервисов приходят в формате ProblemDetails:

```json
{ "title": "Недостаточно материала «Ремень приводной (6Р13Ф3)»: остаток 10.00 шт", "status": 409 }
```
