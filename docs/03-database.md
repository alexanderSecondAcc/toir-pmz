# Модель данных

PostgreSQL 17, у каждого сервиса своя схема: `auth`, `core`, `reporting`, `notify`, общий журнал в `audit`. Физическая модель: [db/01_schema.sql](../db/01_schema.sql).

```mermaid
erDiagram
  WORKSHOPS ||--o{ BRIGADES : "имеет"
  WORKSHOPS ||--o{ EQUIPMENT : "содержит"
  EQUIPMENT ||--o{ SCHEDULE : "обслуживается"
  EQUIPMENT ||--o{ REQUESTS : "ремонтируется"
  EQUIPMENT ||--o{ DOWNTIMES : "простаивает"
  MAINTENANCE_TYPES ||--o{ MAINTENANCE_NORMS : "нормируется"
  MAINTENANCE_TYPES ||--o{ SCHEDULE : ""
  MAINTENANCE_TYPES ||--o{ REQUESTS : ""
  BRIGADES |o--o{ SCHEDULE : ""
  BRIGADES |o--o{ REQUESTS : "выполняет"
  SCHEDULE |o--o{ REQUESTS : "порождает"
  REQUESTS ||--o{ REQUEST_HISTORY : ""
  REQUESTS ||--o{ REQUEST_PHOTOS : ""
  REQUESTS ||--o{ MATERIAL_WRITEOFFS : ""
  REQUESTS |o--o{ DOWNTIMES : ""
  MATERIALS ||--o{ MATERIAL_WRITEOFFS : "списывается"
  WORKSHOPS |o--o{ USERS : ""
  BRIGADES |o--o{ USERS : ""
  USERS ||--o{ REFRESH_TOKENS : ""
  EQUIPMENT { int id PK
    text inventory_number UK
    text model
    text status
    int workshop_id FK }
  REQUESTS { int id PK
    uuid client_id UK
    text type
    text status
    int equipment_id FK
    int brigade_id FK
    int schedule_id FK }
  SCHEDULE { int id PK
    int equipment_id FK
    text type_code FK
    date planned_date }
  MATERIALS { int id PK
    text code UK
    numeric stock
    numeric min_stock }
  DOWNTIMES { int id PK
    text reason
    timestamptz started_at
    timestamptz ended_at }
```

`maintenance_norms` связана с оборудованием по модели, а не ключом: норматив задаётся на модель, и не для каждой модели он есть.

## Логика в БД ([db/02_logic.sql](../db/02_logic.sql))

| Объект | Назначение |
|---|---|
| триггер `request_check` | допустимые переходы статуса, обязательность бригады и отчёта, даты |
| триггер `request_effects` | история, начало и конец простоя, статус оборудования |
| триггер `equipment_idle` | простой при ручной смене статуса |
| функция `write_off_material` | списание с блокировкой строки, проверка остатка |
| функция `close_request` | закрытие и планирование следующего ТО |
| функция `report_downtime` | часы простоя внутри периода |

## Подготовка данных

Таблицы из задания переведены в CSV (`db/data`), импорт: [db/03_import.sql](../db/03_import.sql).

- даты и статусы приведены к типам БД;
- норматив «8-24» разделён на минимум и максимум;
- модели в нормативах приведены к полным названиям из списка оборудования (ТМ-400 → ТМ-400/10);
- статусы «В ремонте» и «В простое» оформлены заявкой и записью о простое.
