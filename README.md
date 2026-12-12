# Система учёта студентов и оценок

Учебное клиент-серверное приложение: WPF-клиент для учёта студентов, групп, дисциплин и оценок, расчёта успеваемости. Данные хранятся в **PostgreSQL** и сохраняются между запусками. Приложение не предназначено для реальных персональных данных.

## Возможности

- справочники учебных групп и дисциплин (добавление, переименование, удаление с контролем связанных данных);
- студенты: добавление, редактирование ФИО и группы, удаление с подтверждением, поиск по ФИО, отбор по группе;
- оценки от 2 до 5: добавление, изменение, удаление, пересдача (заменяет последнюю учитываемую оценку по дисциплине);
- успеваемость: средний балл студента, дисциплины, группы, распределение оценок, сводная таблица по группе, список неудовлетворительных оценок;
- единый формат ошибок API, понятные сообщения в клиенте, автоматическое восстановление после потери связи с API.

## Состав

| Проект | Назначение |
|---|---|
| `StudentRecords.Core` | правила предметной области, сервисы, интерфейсы хранилищ |
| `StudentRecords.Data` | хранилища на Npgsql, миграции схемы PostgreSQL |
| `StudentRecords.Contracts` | DTO, общие для API и клиента |
| `StudentRecords.Client` | HTTP-клиент API без зависимости от WPF (используется клиентом и тестами) |
| `StudentRecords.Api` | ASP.NET Core API, `Dockerfile` |
| `student-records-and-grades-system` | WPF-клиент |
| `StudentRecords.Tests` | модульные, интеграционные и HTTP-тесты |

## Версии и требования

| Компонент | Версия |
|---|---|
| .NET SDK | 9.0 |
| Windows Desktop Runtime (для WPF) | 9.0, Windows 10/11 |
| PostgreSQL | 14 и новее (в Docker Compose используется 16) |
| Docker (по желанию) | Docker Desktop / Engine с Compose v2 |
| Npgsql | 9.0.x |

## Переменные окружения

| Переменная | Где используется | Значение по умолчанию |
|---|---|---|
| `ConnectionStrings__Default` | API | нет, обязательна при запуске без Docker |
| `ASPNETCORE_URLS` | API | `http://localhost:5080` |
| `STUDENT_API_URL` | WPF-клиент | `http://localhost:5080/` |
| `POSTGRES_USER`, `POSTGRES_PASSWORD` | Docker Compose, файл `.env` | задаются вручную, значений по умолчанию нет |
| `API_PORT`, `POSTGRES_PORT` | Docker Compose | `5080`, `5432` |
| `STUDENT_RECORDS_TEST_DB` | тесты | если не задана, тесты на PostgreSQL пропускаются |

## Запуск через Docker Compose (PowerShell)

```powershell
Copy-Item .env.example .env
# откройте .env и задайте POSTGRES_PASSWORD
docker compose up --build -d
docker compose ps          # db и api должны быть healthy/running
Invoke-RestMethod http://localhost:5080/health
```

API стартует только после того, как база стала доступной (healthcheck `pg_isready`). Порты опубликованы только на `127.0.0.1`, снаружи компьютера они недоступны. Схема создаётся и обновляется автоматически при старте API.

Остановка и перезапуск:

```powershell
docker compose stop        # остановить, данные сохраняются
docker compose start       # запустить снова
docker compose down        # удалить контейнеры, данные остаются в томе pgdata
docker compose down -v     # удалить контейнеры и данные
```

## Запуск без Docker (PowerShell)

1. Создайте базу `student_records` в PostgreSQL.
2. Запустите API:
   ```powershell
   $env:ConnectionStrings__Default = "Host=localhost;Database=student_records;Username=postgres;Password=<пароль>"
   dotnet run --project StudentRecords.Api
   ```
3. В другом окне PowerShell запустите клиент (Windows):
   ```powershell
   dotnet run --project student-records-and-grades-system
   ```
   Другой адрес API: `$env:STUDENT_API_URL = "http://localhost:5080/"`.

Если база недоступна, API отвечает `503` с понятным сообщением и сам подключится к базе, когда она появится. Клиент при потере связи показывает состояние в строке статуса и сам перезагружает данные после восстановления.

## Публикация клиента

```powershell
dotnet publish student-records-and-grades-system -c Release -r win-x64 --self-contained false -o artifacts/publish
```

Для запуска нужен .NET 9 Desktop Runtime.

## Сборка и тесты

```powershell
dotnet restore
dotnet build -c Release
dotnet test -c Release        # тесты без PostgreSQL выполняются всегда
```

Тесты, которым нужен PostgreSQL, очищают таблицы. Они работают только с базой, имя которой заканчивается на `_test`, иначе тест отказывается запускаться и рабочие данные не затрагиваются:

```powershell
# один раз создайте пустую базу student_records_test
$env:STUDENT_RECORDS_TEST_DB = "Host=localhost;Database=student_records_test;Username=postgres;Password=<пароль>"
dotnet test -c Release
```

Подробности и список проверок: [docs/testing.md](docs/testing.md).

## Автоматическая проверка (GitHub Actions)

Workflow `.github/workflows/ci.yml` на каждый push в `main` запускает:
- Linux: сборка и все тесты с PostgreSQL в сервисном контейнере;
- Docker Compose: сборка образа, запуск на чистом окружении, проверка недоступности базы и сохранения данных после перезапуска (`scripts/check-docker.sh`);
- Windows: сборка, тесты, публикация клиента и функциональная проверка окна через UI Automation (`scripts/ui-check.ps1`; результат информационный, журнал сохраняется в артефакт `windows-check`).

## Решение проблем

| Симптом | Что делать |
|---|---|
| Клиент пишет, что сервер недоступен | Проверьте `Invoke-RestMethod http://localhost:5080/health`, `docker compose ps`, значение `STUDENT_API_URL`. |
| API отвечает 503 | База ещё не готова или недоступна: `docker compose logs db`; проверьте строку подключения. |
| `docker compose up` ругается на `POSTGRES_PASSWORD` | Создайте `.env` из `.env.example` и задайте пароль. |
| Порт 5080 или 5432 занят | Задайте `API_PORT` или `POSTGRES_PORT` в `.env`. |
| Тесты PostgreSQL пропущены | Задайте `STUDENT_RECORDS_TEST_DB` (база с суффиксом `_test`). |
| Клиент не запускается | Установите .NET 9 Desktop Runtime. |

## Документация

- [Требования и трассировка](docs/requirements.md)
- [Архитектура и решения](docs/architecture.md)
- [Контракты API и внутренние вызовы](docs/contracts.md)
- [Тестирование](docs/testing.md)
- [Правила Git](docs/version-control.md)
- [Отчёты по этапам](docs/stages/)

Схемы в `docs/images/` и скриншоты этапа 6 отражают состояние до этапа 7: они не показывают разделы «Группы», «Дисциплины» и «Успеваемость». Новые скриншоты не снимались.
