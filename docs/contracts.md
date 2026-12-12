# Контракты модулей, версия 3

## Протокол 1. HTTP API

| Пункт | Описание |
|---|---|
| Инициатор → получатель | WPF-клиент (`StudentRecords.Client`) → ASP.NET Core API |
| Механизм | HTTP/1.1, JSON, адрес по умолчанию `http://localhost:5080/` (переменная `STUDENT_API_URL`, `ASPNETCORE_URLS`). |
| Успех | `200 OK`, `201 Created` (создание), `204 No Content` (удаление). |
| Ошибки | Единый формат `ErrorDto {code, message}`; см. таблицу кодов. |
| Таймаут клиента | 15 секунд; при превышении клиент показывает сообщение о таймауте. |
| Повтор | Автоматических повторов запросов нет; клиент перезагружает данные после восстановления связи. |
| Идемпотентность | Точное повторение `POST` оценки в течение 5 секунд отклоняется как случайный дубль. |
| Аутентификация | Не применяется. |
| Версия | 3. Изменение DTO требует обновления этого документа и тестов. |

### Коды ответов об ошибках

| HTTP | `code` | Когда |
|---|---|---|
| 400 | `validation_error`, `unknown_reference`, `bad_request` | пустое или слишком длинное значение, оценка вне 2–5, неизвестная группа или дисциплина, неверный формат тела или идентификатора |
| 404 | `not_found` | студент, группа, дисциплина, оценка или адрес не найдены |
| 405 | `method_not_allowed` | метод не поддерживается для адреса |
| 409 | `conflict`, `duplicate`, `in_use`, `student_has_grades` | дубликат записи или оценки, удаление используемой группы или дисциплины, удаление студента с оценками без `withGrades=true` |
| 503 | `database_unavailable` | база данных недоступна или ещё не готова (заголовок `Retry-After: 5`) |
| 500 | `internal_error` | непредвиденная ошибка; подробности только в журнале сервера |

### Эндпоинты

| Метод и путь | Запрос | Ответ |
|---|---|---|
| `GET /health` | нет | `200` `HealthDto`; `503`, пока база не готова |
| `GET /api/groups` | нет | `200` массив `GroupDto` |
| `POST /api/groups` | `SaveNameRequest` | `201` `GroupDto`; `400`, `409` |
| `PUT /api/groups/{id}` | `SaveNameRequest` | `200` `GroupDto`; `400`, `404`, `409` |
| `DELETE /api/groups/{id}` | нет | `204`; `404`; `409`, если в группе есть студенты |
| `GET /api/subjects` | нет | `200` массив `SubjectDto` |
| `POST /api/subjects` | `SaveNameRequest` | `201` `SubjectDto`; `400`, `409` |
| `PUT /api/subjects/{id}` | `SaveNameRequest` | `200` `SubjectDto`; `400`, `404`, `409` |
| `DELETE /api/subjects/{id}` | нет | `204`; `404`; `409`, если есть оценки |
| `GET /api/students?groupId=&search=` | нет | `200` массив `StudentDto` |
| `GET /api/students/{id}` | нет | `200` `StudentDto`; `404` |
| `POST /api/students` | `SaveStudentRequest` | `201` `StudentDto`; `400`, `404` (группа) |
| `PUT /api/students/{id}` | `SaveStudentRequest` | `200` `StudentDto`; `400`, `404` |
| `DELETE /api/students/{id}?withGrades=` | нет | `204`; `409`, если есть оценки и `withGrades` не задан |
| `GET /api/students/{id}/grades` | нет | `200` массив `GradeDto` |
| `POST /api/students/{id}/grades` | `SaveGradeRequest` | `201` `GradeDto`; `400`, `404`, `409` |
| `GET /api/grades/{id}` | нет | `200` `GradeDto`; `404` |
| `PUT /api/grades/{id}` | `SaveGradeRequest` | `200` `GradeDto`; `400`, `404` |
| `DELETE /api/grades/{id}` | нет | `204`; `404` |
| `GET /api/students/{id}/average` | нет | `200` `AverageDto` |
| `GET /api/students/{id}/performance` | нет | `200` `StudentPerformanceDto` |
| `GET /api/groups/{id}/performance?subjectId=` | нет | `200` `GroupPerformanceDto` |
| `GET /api/performance/summary?groupId=&subjectId=` | нет | `200` `PerformanceSummaryDto` |
| `GET /api/performance/unsatisfactory?groupId=&subjectId=` | нет | `200` массив `UnsatisfactoryDto` |

### Пример

```http
POST /api/students/3f1c…/grades
Content-Type: application/json

{"subjectId":"9a2b…","value":5,"isRetake":false}
```

```http
HTTP/1.1 201 Created

{"id":17,"studentId":"3f1c…","subjectId":"9a2b…","subject":"Математика","value":5,"isRetake":false,"isCounted":true,"createdAt":"2026-12-12T10:00:00+00:00"}
```

```http
HTTP/1.1 400 Bad Request

{"code":"validation_error","message":"<сообщение для пользователя>"}
```

## Протокол 2. Внутренние вызовы Core

| Пункт | Описание |
|---|---|
| Инициатор → получатель | `GradeService`, `StudentRegistry`, `PerformanceService`, справочники → интерфейсы `IStudentStore`, `IGradeStore`, `IGroupStore`, `ISubjectStore`. |
| Механизм | Прямой синхронный вызов интерфейсов в одном процессе API. |
| Ошибки | Доменные исключения из `Errors.cs` (проверка данных, отсутствие записи, конфликт, недоступность хранилища). `Db` в слое Data переводит ошибки PostgreSQL в эти исключения. |
| Версия | 3. |

## Модели

- `GroupDto(Id, Name, StudentsCount)`, `SubjectDto(Id, Name, GradesCount)`, `SaveNameRequest(Name)`.
- `StudentDto(Id, FullName, GroupId, Group, RecordNumber)`; `DisplayName` = «ФИО · группа · № номер» отличает однофамильцев.
- `SaveStudentRequest(FullName, GroupId)`.
- `GradeDto(Id, StudentId, SubjectId, Subject, Value, IsRetake, IsCounted, CreatedAt)`; `SaveGradeRequest(SubjectId, Value, IsRetake)`.
- `AverageDto(StudentId, Average)`: `Average` равен `null`, если учитываемых оценок нет.
- `StudentPerformanceDto`, `GroupPerformanceDto`, `GroupPerformanceRowDto`, `PerformanceSummaryDto`, `SubjectAverageDto`, `GradeDistributionDto(Two, Three, Four, Five)`, `UnsatisfactoryDto`.
- `ErrorDto(Code, Message)`, `HealthDto(Status)`.
- Предельные длины: ФИО 120, группа 40, дисциплина 120 (`FieldLimits`).
