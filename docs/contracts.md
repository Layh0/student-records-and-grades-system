# Контракты модулей, версия 2

## Протокол 1. HTTP API учёта студентов и оценок

| Пункт | Описание |
|---|---|
| Инициатор → получатель | WPF-клиент → ASP.NET Core API |
| Назначение | Регистрация студентов, оценок и получение среднего балла. |
| Механизм / точка входа | HTTP/1.1, JSON, базовый адрес `http://localhost:5080/`. |
| Запрос | `POST /api/students` с `CreateStudentRequest`; `POST /api/students/{id}/grades` с `AddGradeRequest`. |
| Успех | `201 Created` с телом `StudentDto` или `GradeDto`; `200 OK` для списков и среднего. |
| Ошибки | `400 Bad Request` с `ErrorDto` при неверных данных; `404 Not Found` с `ErrorDto`, если студента нет. |
| Таймаут | Стандартный таймаут HttpClient (100 секунд). |
| Повтор | Клиент не повторяет запросы автоматически; `POST` не идемпотентен. |
| Аутентификация | Не применяется: учебное приложение для локальной сети. |
| Версия | 2; изменение DTO требует обновления этого документа и тестов. |

### Эндпоинты

| Метод и путь | Тело запроса | Ответ |
|---|---|---|
| `GET /api/students` | нет | `200` — массив `StudentDto` |
| `POST /api/students` | `CreateStudentRequest` | `201` — `StudentDto`; `400` — `ErrorDto` |
| `GET /api/students/{id}/grades` | нет | `200` — массив `GradeDto`; `404` — `ErrorDto` |
| `POST /api/students/{id}/grades` | `AddGradeRequest` | `201` — `GradeDto`; `400`/`404` — `ErrorDto` |
| `GET /api/students/{id}/average` | нет | `200` — `AverageDto`; `404` — `ErrorDto` |

### Пример обмена

Запрос:

```http
POST /api/students/3f1c…/grades
Content-Type: application/json

{"subject":"Математика","value":5}
```

Успешный ответ:

```http
HTTP/1.1 201 Created

{"studentId":"3f1c…","subject":"Математика","value":5}
```

Ошибка значения:

```http
HTTP/1.1 400 Bad Request

{"message":"Оценка должна быть от 2 до 5. (Parameter 'value')"}
```

## Протокол 2. Внутренние вызовы Core

| Пункт | Описание |
|---|---|
| Инициатор → получатель | `GradeService` → `IStudentLookup` (реализация `StudentRegistry`) и `IGradeStore`. |
| Назначение | Проверка существования студента и сохранение оценок. |
| Механизм / точка входа | Прямой синхронный вызов интерфейсов в одном процессе API. |
| Запрос | `Find(Guid studentId)`; `Save(Grade)`; `GetByStudent(Guid studentId)`; `Save(Student)`; `GetAll()`. |
| Успех | `Student`, `Grade`, списки записей. |
| Ошибки | `Find` возвращает `null` для неизвестного студента; сервис оценок выбрасывает `ArgumentException` (студент, предмет) или `ArgumentOutOfRangeException` (оценка вне 2–5). |
| Таймаут | Не применяется: вызов в памяти процесса, сетевой вызов выполняет слой Data через Npgsql. |
| Повтор | Нет. |
| Аутентификация | Не применяется. |
| Версия | 2. |

## Модели

- `StudentDto`: `Id` (Guid), `FullName`, `Group`; свойство `DisplayName` для списка.
- `CreateStudentRequest`: `FullName`, `Group`.
- `GradeDto`: `StudentId`, `Subject`, `Value` (целое 2–5).
- `AddGradeRequest`: `Subject`, `Value`.
- `AverageDto`: `StudentId`, `Average` (число или `null`, если оценок нет).
- `ErrorDto`: `Message`.
