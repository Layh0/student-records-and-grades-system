# Тестирование

## Уровни

| Уровень | Где | Что проверяет |
|---|---|---|
| Модульные | `GradeServiceTests`, `RegistryTests`, `DirectoryTests`, `PerformanceTests`, `BoundaryTests`, `DebuggingRegressionTests` | правила на тестовых хранилищах без БД: границы длин и оценок, дубли, пересдачи, расчёты, регрессии найденных дефектов |
| Контракты | `ContractTests`, `DebuggingRegressionTests` | формат DTO и `ErrorDto`; различимость однофамильцев в `StudentDto.DisplayName` |
| Клиент | `ApiClientTests` | отказ сети, таймаут, ответ без `ErrorDto`, отмена запроса вызывающим кодом |
| HTTP API | `ApiTests` (WebApplicationFactory) | коды 200/201/204/400/404/409/503, единый формат ошибок, недоступная база |
| Интеграционные | `IntegrationTests` (`[PostgresFact]`) | хранилища, миграции, ограничения БД на настоящем PostgreSQL |
| Функциональные (окно) | `scripts/ui-check.ps1` | 25 сценариев UI Automation на Windows: запуск, поиск, отбор, добавление, редактирование, оценки, пересдача, справочники, сводка, потеря и восстановление API, перезапуск |
| Развёртывание | `scripts/check-docker.sh` | сборка образа, запуск на чистом окружении, недоступная база, сохранение данных после перезапуска |

## Тестовая база

Тесты на PostgreSQL выполняются при заданной переменной `STUDENT_RECORDS_TEST_DB`. Имя базы обязано заканчиваться на `_test`, иначе тесты не запускаются (`TestDatabase`). Рабочая база `student_records` не затрагивается. Без переменной такие тесты пропускаются.

## Запуск

```powershell
dotnet test -c Release
$env:STUDENT_RECORDS_TEST_DB = "Host=localhost;Database=student_records_test;Username=postgres;Password=<пароль>"
dotnet test -c Release
.\scripts\ui-check.ps1 -ClientExe <путь к exe клиента> -ApiDll <путь к StudentRecords.Api.dll> -OutDir artifacts/ui
```

## Результаты (GitHub Actions, запуск №1 на коммите `62e7a21`, 12.12.2026)

| Проверка | Результат |
|---|---|
| Linux: сборка и тесты с PostgreSQL | успешно |
| Docker Compose: развёртывание и `check-docker.sh` | успешно |
| Windows: сборка, 126 тестов, публикация клиента | успешно, 0 ошибок и 0 предупреждений компилятора |
| Windows: проверка окна `ui-check.ps1` | UI-01…07 и UI-25 пройдены; UI-08…24 не прошли из-за ошибки сценария (поиск кнопок системного диалога), исправлено в следующем коммите, результат повторного запуска см. в журнале Actions |

Сценарии UI Automation запускаются на раннере без интерактивного рабочего стола и могут вести себя иначе, чем на настоящем рабочем месте; шаг проверки окна не блокирует сборку. Ручная проверка на Windows остаётся желательной.
