# Система учёта студентов и оценок

Учебное клиент-серверное приложение: WPF-клиент для учёта студентов, оценок по предметам и среднего балла. Данные хранятся в **PostgreSQL** и сохраняются между запусками. Приложение не предназначено для реальных персональных данных.

## Состав

| Проект | Назначение |
|---|---|
| `StudentRecords.Core` | правила валидации, реестр студентов, сервис оценок, интерфейсы хранилищ |
| `StudentRecords.Data` | хранилища на Npgsql и создание схемы PostgreSQL |
| `StudentRecords.Contracts` | DTO, общие для API и клиента |
| `StudentRecords.Api` | ASP.NET Core API, Dockerfile |
| `student-records-and-grades-system` | WPF-клиент |
| `StudentRecords.Tests` | модульные и интеграционные тесты |

Схемы: [архитектура](docs/images/architecture.png), [поток данных](docs/images/data-flow.png), [схема базы данных](docs/images/database-schema.png).

## Требования

- .NET SDK 9 и Git;
- PostgreSQL 14+ или Docker с Docker Compose;
- Windows 10/11 с .NET 9 Desktop Runtime для запуска WPF-клиента.

## Запуск через Docker Compose

1. Скопируйте `.env.example` в `.env` и задайте пароль:
   ```bash
   cp .env.example .env
   ```
2. Запустите базу и API:
   ```bash
   docker compose up --build
   ```
   API будет доступен на `http://localhost:5080`.

## Запуск без Docker

1. Создайте базу `student_records` в PostgreSQL.
2. Задайте строку подключения переменной окружения и запустите API:
   ```bash
   export ConnectionStrings__Default="Host=localhost;Database=student_records;Username=postgres;Password=<пароль>"
   dotnet run --project StudentRecords.Api
   ```
3. В другом окне Git Bash или PowerShell запустите клиент (Windows):
   ```bash
   dotnet run --project student-records-and-grades-system
   ```
   Адрес API можно переопределить переменной `STUDENT_API_URL` (по умолчанию `http://localhost:5080/`).

## Сборка и тесты

```bash
dotnet restore
dotnet build
STUDENT_RECORDS_TEST_DB="Host=localhost;Database=student_records;Username=postgres;Password=<пароль>" dotnet test
```

Интеграционные тесты очищают таблицы `students` и `grades` в указанной базе. Используйте отдельную тестовую базу.

## Работа в окне

Добавьте студента (фамилия, имя и группа), выберите его в списке. Введите предмет и оценку от 2 до 5: таблица и средний балл обновятся. Если студент не выбран или данные некорректны, появится предупреждение.

![Студент с оценками и средним баллом](docs/images/app-student-grades.png)

## Документация

- [Архитектура и решения](docs/architecture.md)
- [Контракты API и внутренние вызовы](docs/contracts.md)
- [Правила Git](docs/version-control.md)
- [Отчёты по этапам](docs/stages/)
