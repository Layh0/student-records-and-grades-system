using Npgsql;
using StudentRecords.Api;
using StudentRecords.Core;
using StudentRecords.Data;

var builder = WebApplication.CreateBuilder(args);

// Без явной настройки API всегда слушает один и тот же адрес: его ожидает клиент.
// Переопределяется переменной ASPNETCORE_URLS или параметром --urls.
if (string.IsNullOrWhiteSpace(builder.Configuration[WebHostDefaults.ServerUrlsKey])
    && string.IsNullOrWhiteSpace(builder.Configuration["HTTP_PORTS"]))
    builder.WebHost.UseUrls(ApiDefaults.Url);

// Ошибки разбора запроса превращаются в исключения и попадают в общий обработчик.
builder.Services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = true);

builder.Services.AddSingleton(services =>
{
    var connectionString = services.GetRequiredService<IConfiguration>().GetConnectionString("Default");
    if (string.IsNullOrWhiteSpace(connectionString))
        throw new InvalidOperationException("Не задана строка подключения ConnectionStrings__Default.");
    return new NpgsqlDataSourceBuilder(connectionString).Build();
});
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<IGroupStore, PostgresGroupStore>();
builder.Services.AddSingleton<ISubjectStore, PostgresSubjectStore>();
builder.Services.AddSingleton<IStudentStore, PostgresStudentStore>();
builder.Services.AddSingleton<IGradeStore, PostgresGradeStore>();
builder.Services.AddSingleton<GroupDirectory>();
builder.Services.AddSingleton<SubjectDirectory>();
builder.Services.AddSingleton<StudentRegistry>();
builder.Services.AddSingleton<IStudentLookup>(services => services.GetRequiredService<StudentRegistry>());
builder.Services.AddSingleton<GradeService>();
builder.Services.AddSingleton<PerformanceService>();
builder.Services.AddSingleton<DatabaseState>();
builder.Services.AddHostedService<DatabaseInitializer>();

var app = builder.Build();

app.UseMiddleware<ErrorHandlingMiddleware>();
app.UseMiddleware<DatabaseReadinessMiddleware>();

app.MapHealth();
app.MapGroups();
app.MapSubjects();
app.MapStudents();
app.MapGrades();
app.MapPerformance();

app.Run();

/// <summary>Точка входа API. Объявлена явно, чтобы тесты могли запускать приложение в памяти.</summary>
public partial class Program;
