using Npgsql;
using StudentRecords.Contracts;
using StudentRecords.Core;

namespace StudentRecords.Api;

/// <summary>
/// Маршруты HTTP API. Обработчики только вызывают сервисы ядра и переводят результат в DTO:
/// ошибки не перехватываются здесь, их обрабатывает <see cref="ErrorHandlingMiddleware"/>.
/// </summary>
internal static class Endpoints
{
    public static void MapHealth(this IEndpointRouteBuilder app) =>
        app.MapGet("/health", (NpgsqlDataSource dataSource, DatabaseState state) =>
        {
            if (!state.IsReady)
                throw new StorageUnavailableException("База данных ещё не готова.");
            try
            {
                using var command = dataSource.CreateCommand("SELECT 1");
                command.ExecuteScalar();
            }
            catch (NpgsqlException error)
            {
                throw new StorageUnavailableException("База данных не отвечает.", error);
            }
            return Results.Ok(new HealthDto("ok"));
        });

    public static void MapGroups(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/groups", (GroupDirectory groups) =>
        {
            var counts = groups.GetStudentCounts();
            return Results.Ok(groups.GetAll().Select(group => group.ToDto(counts.GetValueOrDefault(group.Id))));
        });

        app.MapPost("/api/groups", (SaveNameRequest request, GroupDirectory groups, ILogger<Program> logger) =>
        {
            var group = groups.Add(request.Name);
            logger.LogInformation("Добавлена учебная группа {GroupId}", group.Id);
            return Results.Created($"/api/groups/{group.Id}", group.ToDto(0));
        });

        app.MapPut("/api/groups/{groupId:guid}", (Guid groupId, SaveNameRequest request, GroupDirectory groups, ILogger<Program> logger) =>
        {
            var group = groups.Rename(groupId, request.Name);
            logger.LogInformation("Переименована учебная группа {GroupId}", group.Id);
            return Results.Ok(group.ToDto(groups.GetStudentCounts().GetValueOrDefault(group.Id)));
        });

        app.MapDelete("/api/groups/{groupId:guid}", (Guid groupId, GroupDirectory groups, ILogger<Program> logger) =>
        {
            groups.Delete(groupId);
            logger.LogInformation("Удалена учебная группа {GroupId}", groupId);
            return Results.NoContent();
        });
    }

    public static void MapSubjects(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/subjects", (SubjectDirectory subjects) =>
        {
            var counts = subjects.GetGradeCounts();
            return Results.Ok(subjects.GetAll().Select(subject => subject.ToDto(counts.GetValueOrDefault(subject.Id))));
        });

        app.MapPost("/api/subjects", (SaveNameRequest request, SubjectDirectory subjects, ILogger<Program> logger) =>
        {
            var subject = subjects.Add(request.Name);
            logger.LogInformation("Добавлена дисциплина {SubjectId}", subject.Id);
            return Results.Created($"/api/subjects/{subject.Id}", subject.ToDto(0));
        });

        app.MapPut("/api/subjects/{subjectId:guid}", (Guid subjectId, SaveNameRequest request, SubjectDirectory subjects, ILogger<Program> logger) =>
        {
            var subject = subjects.Rename(subjectId, request.Name);
            logger.LogInformation("Переименована дисциплина {SubjectId}", subject.Id);
            return Results.Ok(subject.ToDto(subjects.GetGradeCounts().GetValueOrDefault(subject.Id)));
        });

        app.MapDelete("/api/subjects/{subjectId:guid}", (Guid subjectId, SubjectDirectory subjects, ILogger<Program> logger) =>
        {
            subjects.Delete(subjectId);
            logger.LogInformation("Удалена дисциплина {SubjectId}", subjectId);
            return Results.NoContent();
        });
    }

    public static void MapStudents(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/students", (Guid? groupId, string? search, StudentRegistry students) =>
            Results.Ok(students.GetStudents(groupId, search).Select(student => student.ToDto())));

        app.MapGet("/api/students/{studentId:guid}", (Guid studentId, StudentRegistry students) =>
            Results.Ok(students.Get(studentId).ToDto()));

        app.MapPost("/api/students", (SaveStudentRequest request, StudentRegistry students, ILogger<Program> logger) =>
        {
            var student = students.Add(request.FullName, request.GroupId);
            logger.LogInformation("Добавлен студент {StudentId}, группа {GroupId}", student.Id, student.GroupId);
            return Results.Created($"/api/students/{student.Id}", student.ToDto());
        });

        app.MapPut("/api/students/{studentId:guid}", (Guid studentId, SaveStudentRequest request, StudentRegistry students, ILogger<Program> logger) =>
        {
            var student = students.Update(studentId, request.FullName, request.GroupId);
            logger.LogInformation("Изменён студент {StudentId}, группа {GroupId}", student.Id, student.GroupId);
            return Results.Ok(student.ToDto());
        });

        app.MapDelete("/api/students/{studentId:guid}", (Guid studentId, bool? withGrades, StudentRegistry students, ILogger<Program> logger) =>
        {
            students.Delete(studentId, withGrades ?? false);
            logger.LogInformation("Удалён студент {StudentId}", studentId);
            return Results.NoContent();
        });
    }

    public static void MapGrades(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/students/{studentId:guid}/grades", (Guid studentId, GradeService grades) =>
        {
            var all = grades.GetGrades(studentId);
            var superseded = GradeRules.FindSuperseded(all);
            return Results.Ok(all.Select(grade => grade.ToDto(superseded)));
        });

        app.MapPost("/api/students/{studentId:guid}/grades", (Guid studentId, SaveGradeRequest request, GradeService grades, ILogger<Program> logger) =>
        {
            var grade = grades.AddGrade(studentId, request.SubjectId, request.Value, request.IsRetake);
            logger.LogInformation("Добавлена оценка {GradeId} студенту {StudentId}", grade.Id, studentId);
            return Results.Created($"/api/grades/{grade.Id}", WithState(grade, grades));
        });

        app.MapGet("/api/grades/{gradeId:long}", (long gradeId, GradeService grades) =>
            Results.Ok(WithState(grades.GetGrade(gradeId), grades)));

        app.MapPut("/api/grades/{gradeId:long}", (long gradeId, SaveGradeRequest request, GradeService grades, ILogger<Program> logger) =>
        {
            var grade = grades.UpdateGrade(gradeId, request.SubjectId, request.Value, request.IsRetake);
            logger.LogInformation("Изменена оценка {GradeId}", grade.Id);
            return Results.Ok(WithState(grade, grades));
        });

        app.MapDelete("/api/grades/{gradeId:long}", (long gradeId, GradeService grades, ILogger<Program> logger) =>
        {
            grades.DeleteGrade(gradeId);
            logger.LogInformation("Удалена оценка {GradeId}", gradeId);
            return Results.NoContent();
        });

        app.MapGet("/api/students/{studentId:guid}/average", (Guid studentId, GradeService grades) =>
            Results.Ok(new AverageDto(studentId, grades.GetAverage(studentId))));
    }

    public static void MapPerformance(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/students/{studentId:guid}/performance", (Guid studentId, PerformanceService performance) =>
            Results.Ok(performance.GetStudentPerformance(studentId).ToDto()));

        app.MapGet("/api/groups/{groupId:guid}/performance", (Guid groupId, Guid? subjectId, PerformanceService performance) =>
            Results.Ok(performance.GetGroupPerformance(groupId, subjectId).ToDto()));

        app.MapGet("/api/performance/summary", (Guid? groupId, Guid? subjectId, PerformanceService performance) =>
            Results.Ok(performance.GetSummary(groupId, subjectId).ToDto()));

        app.MapGet("/api/performance/unsatisfactory", (Guid? groupId, Guid? subjectId, PerformanceService performance) =>
            Results.Ok(performance.GetUnsatisfactory(groupId, subjectId).Select(record => record.ToDto())));
    }

    /// <summary>Оценка с признаком учёта, который зависит от остальных оценок студента.</summary>
    private static GradeDto WithState(Grade grade, GradeService grades) =>
        grade.ToDto(GradeRules.FindSuperseded(grades.GetGrades(grade.StudentId)));
}
