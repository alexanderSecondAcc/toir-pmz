# ТОиР АО «ПМЗ»

Система управления техническим обслуживанием и ремонтом: заявки, график ТО, материалы, простои, отчёты.

| Часть | Технологии |
|---|---|
| API | C#, .NET 9, EF Core, YARP, RabbitMQ, PostgreSQL |
| Веб | React, TypeScript |
| Десктоп | Avalonia (Windows) |
| Мобильное | .NET MAUI (Android) |

## Запуск

Нужен Docker.

```
docker compose up -d --build
```

- веб: <http://localhost:3000>
- Swagger: <http://localhost:8080/swagger>
- письма: <http://localhost:8025>

База создаётся при первом запуске. Начать заново: `docker compose down -v`.

Пароль всех учебных записей: `Toir2027!`

| Email | Роль |
|---|---|
| gromov@pmz.local | начальник РМС |
| egorov@pmz.local | главный инженер |
| belov@pmz.local | инженер по ТОиР |
| ivanov@pmz.local | мастер цеха №1 |
| foreman1@pmz.local | бригадир бригады №1 |
| worker1@pmz.local | член бригады №1 |
| admin@pmz.local | администратор |

Пароли и ключи по умолчанию годятся только для учебного стенда. Для другого окружения задайте `DB_PASSWORD`, `JWT_KEY`, `RABBIT_PASSWORD` и `FILES_KEY` в файле `.env`.

История заявок за осень 2026 вымышленная ([db/04_demo.sql](db/04_demo.sql)), остальные данные из задания.

### Десктоп и мобильное

Нужен .NET SDK 9.

```
dotnet run --project desktop
```

```
dotnet workload install maui-android
dotnet build mobile -t:InstallAndroidDependencies -p:AndroidSdkDirectory=C:\android-sdk -p:JavaSdkDirectory=C:\android-jdk -p:AcceptAndroidSDKLicenses=True
dotnet build mobile -t:Run -p:AndroidSdkDirectory=C:\android-sdk -p:JavaSdkDirectory=C:\android-jdk
```

В мобильном приложении на экране входа укажите адрес компьютера, например `http://192.168.0.10:3000`.

## Проверка

```
node tests/smoke.mjs
```

Проходит три сценария из задания, права ролей и защиту. Создаёт заявки в базе.

## Структура

```
db/       схема, триггеры и функции, CSV и импорт
src/      Contracts (DTO), Shared, Gateway, 4 сервиса, Client (общий для десктопа и мобильного)
web/      веб-клиент
desktop/  настольное приложение
mobile/   приложение для Android
docs/     анализ, макеты, модель данных, архитектура, OpenAPI
```

Документация: [анализ](docs/01-analysis.md), [макеты](docs/02-ui.md), [база данных](docs/03-database.md), [архитектура и API](docs/04-architecture.md).

## Ограничения

- Уведомления на телефон приходят, пока приложение запущено. Для push в закрытое приложение нужен Firebase.
- Без связи в десктопе и мобильном можно создавать заявки и менять их статус, а отчёты и импорт требуют сервера.
