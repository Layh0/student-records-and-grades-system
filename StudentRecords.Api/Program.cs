using Npgsql;
using StudentRecords.Contracts;
using StudentRecords.Core;
using StudentRecords.Data;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("Default")
    ?? throw new InvalidOperationException("Не задана строка подключения ConnectionStrings__Default.");
var dataSource = new NpgsqlDataSourceBuilder(connectionString).Build();

builder.Services.AddSingleton(dataSource);
builder.Services.AddSingleton<IStudentStore, PostgresStudentStore>();
builder.Services.AddSingleton<IGradeStore, PostgresGradeStore>();
builder.Services.AddSingleton<StudentRegistry>();
builder.Services.AddSingleton<IStudentLookup>(services => services.GetRequiredService<StudentRegistry>());
builder.Services.AddSingleton<GradeService>();

var app = builder.Build();

DatabaseSchema.Initialize(dataSource);

app.MapGet("/api/students", (StudentRegistry students) =>
    Results.Ok(students.GetStudents().Select(ToStudentDto)));

app.MapPost("/api/students", (CreateStudentRequest request, StudentRegistry students, ILogger<Program> logger) =>
    Run(() =>
    {
        var student = students.Add(request.FullName, request.Group);
        logger.LogInformation("Добавлен студент {StudentId}, группа {Group}", student.Id, student.Group);
        return Results.Created($"/api/students/{student.Id}", ToStudentDto(student));
    }));

app.MapGet("/api/students/{studentId:guid}/grades", (Guid studentId, StudentRegistry students, GradeService grades) =>
    Run(() => students.Find(studentId) is null
        ? NotFoundStudent()
        : Results.Ok(grades.GetGrades(studentId).Select(ToGradeDto))));

app.MapPost("/api/students/{studentId:guid}/grades", (Guid studentId, AddGradeRequest request, StudentRegistry students, GradeService grades, ILogger<Program> logger) =>
    Run(() =>
    {
        if (students.Find(studentId) is null)
            return NotFoundStudent();
        var grade = grades.AddGrade(studentId, request.Subject, request.Value);
        logger.LogInformation("Добавлена оценка {Value} студенту {StudentId}", grade.Value, studentId);
        return Results.Created($"/api/students/{studentId}/grades", ToGradeDto(grade));
    }));

app.MapGet("/api/students/{studentId:guid}/average", (Guid studentId, StudentRegistry students, GradeService grades) =>
    Run(() => students.Find(studentId) is null
        ? NotFoundStudent()
        : Results.Ok(new AverageDto(studentId, grades.GetAverage(studentId)))));

app.Run();

static IResult Run(Func<IResult> action)
{
    try
    {
        return action();
    }
    catch (ArgumentException error)
    {
        return Results.BadRequest(new ErrorDto(error.Message));
    }
}

static IResult NotFoundStudent() => Results.NotFound(new ErrorDto("Студент не найден."));

static StudentDto ToStudentDto(StudentRecords.Core.Student student) =>
    new(student.Id, student.FullName, student.Group);

static GradeDto ToGradeDto(StudentRecords.Core.Grade grade) =>
    new(grade.StudentId, grade.Subject, grade.Value);
