using System.Net;
using System.Net.Http.Json;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using StudentRecords.Contracts;
using Xunit;

namespace StudentRecords.Tests;

/// <summary>API, запущенный в памяти процесса тестов с указанной строкой подключения.</summary>
public sealed class ApiFactory(string connectionString) : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Production");
        builder.UseSetting("ConnectionStrings:Default", connectionString);
        builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
            new Dictionary<string, string?> { ["ConnectionStrings:Default"] = connectionString }));
    }

    /// <summary>Клиент, готовый к работе: ждёт, пока API создаст схему базы данных.</summary>
    public async Task<HttpClient> CreateReadyClientAsync()
    {
        var client = CreateClient();
        for (var attempt = 0; attempt < 150; attempt++)
        {
            using var response = await client.GetAsync("/health");
            if (response.IsSuccessStatusCode)
                return client;
            await Task.Delay(200);
        }
        throw new InvalidOperationException("API не подготовил базу данных за отведённое время.");
    }
}

[Collection("PostgreSQL")]
[Trait("Category", "Integration")]
public class ApiTests : IAsyncLifetime
{
    private ApiFactory factory = null!;
    private HttpClient http = null!;

    public async Task InitializeAsync()
    {
        if (!TestDatabase.IsConfigured)
            return;
        TestDatabase.OpenClean().Dispose();
        factory = new ApiFactory(TestDatabase.RequireSafeConnectionString());
        http = await factory.CreateReadyClientAsync();
    }

    public async Task DisposeAsync()
    {
        http?.Dispose();
        if (factory is not null)
            await factory.DisposeAsync();
    }

    [PostgresFact]
    public async Task FullScenario_WorksThroughHttp()
    {
        var group = await CreateAsync<GroupDto>("/api/groups", new SaveNameRequest("ИС-21"));
        var math = await CreateAsync<SubjectDto>("/api/subjects", new SaveNameRequest("Математика"));
        var physics = await CreateAsync<SubjectDto>("/api/subjects", new SaveNameRequest("Физика"));
        var student = await CreateAsync<StudentDto>("/api/students", new SaveStudentRequest("Иван Петров", group.Id));

        Assert.Equal("ИС-21", student.Group);
        Assert.True(student.RecordNumber > 0);

        var failed = await CreateAsync<GradeDto>($"/api/students/{student.Id}/grades", new SaveGradeRequest(math.Id, 2));
        var good = await CreateAsync<GradeDto>($"/api/students/{student.Id}/grades", new SaveGradeRequest(physics.Id, 4));
        var retake = await CreateAsync<GradeDto>($"/api/students/{student.Id}/grades", new SaveGradeRequest(math.Id, 5, true));
        Assert.NotEqual(failed.Id, good.Id);
        Assert.True(retake.IsRetake && retake.IsCounted);

        var grades = await GetAsync<List<GradeDto>>($"/api/students/{student.Id}/grades");
        Assert.Equal(new[] { failed.Id, good.Id, retake.Id }, grades.Select(grade => grade.Id).ToArray());
        Assert.False(grades[0].IsCounted);
        Assert.Equal("Математика", grades[0].Subject);

        Assert.Equal(4.5, (await GetAsync<AverageDto>($"/api/students/{student.Id}/average")).Average);

        var changed = await SendAsync<GradeDto>(HttpMethod.Put, $"/api/grades/{good.Id}", new SaveGradeRequest(physics.Id, 3));
        Assert.Equal(good.Id, changed.Id);
        Assert.Equal(3, changed.Value);

        var performance = await GetAsync<StudentPerformanceDto>($"/api/students/{student.Id}/performance");
        Assert.Equal(4.0, performance.Average);
        Assert.Equal(2, performance.GradesCount);
        Assert.Equal(new GradeDistributionDto(0, 1, 0, 1), performance.Distribution);
        Assert.Equal(2, performance.Subjects.Count);

        var renamed = await SendAsync<GroupDto>(HttpMethod.Put, $"/api/groups/{group.Id}", new SaveNameRequest("ИС-31"));
        Assert.Equal(1, renamed.StudentsCount);
        Assert.Equal("ИС-31", (await GetAsync<StudentDto>($"/api/students/{student.Id}")).Group);

        var summary = await GetAsync<PerformanceSummaryDto>($"/api/performance/summary?groupId={group.Id}&subjectId={math.Id}");
        Assert.Equal(5.0, summary.Average);
        var table = await GetAsync<GroupPerformanceDto>($"/api/groups/{group.Id}/performance");
        Assert.Equal(student.Id, Assert.Single(table.Students).Student.Id);
        Assert.Equal(2, table.Subjects.Count);
        Assert.Empty(await GetAsync<List<UnsatisfactoryDto>>("/api/performance/unsatisfactory"));

        using var deleted = await http.DeleteAsync($"/api/grades/{retake.Id}");
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.Equal(student.Id, Assert.Single(await GetAsync<List<UnsatisfactoryDto>>($"/api/performance/unsatisfactory?groupId={group.Id}")).Student.Id);

        var found = await GetAsync<List<StudentDto>>($"/api/students?groupId={group.Id}&search={Uri.EscapeDataString("петр")}");
        Assert.Equal(student.Id, Assert.Single(found).Id);
        Assert.Empty(await GetAsync<List<StudentDto>>($"/api/students?search={Uri.EscapeDataString("Сидоров")}"));
    }

    [PostgresFact]
    public async Task Created_ReturnsLocationOfNewResource()
    {
        using var response = await http.PostAsJsonAsync("/api/groups", new SaveNameRequest("ИС-21"));
        var group = await response.Content.ReadFromJsonAsync<GroupDto>();

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal($"/api/groups/{group!.Id}", response.Headers.Location?.OriginalString);
    }

    [PostgresFact]
    public async Task InvalidInput_Returns400WithErrorDto()
    {
        var group = await CreateAsync<GroupDto>("/api/groups", new SaveNameRequest("ИС-21"));
        var subject = await CreateAsync<SubjectDto>("/api/subjects", new SaveNameRequest("Физика"));
        var student = await CreateAsync<StudentDto>("/api/students", new SaveStudentRequest("Иван Петров", group.Id));

        await AssertErrorAsync(HttpStatusCode.BadRequest, "validation_error", HttpMethod.Post, "/api/groups", new SaveNameRequest("  "));
        await AssertErrorAsync(HttpStatusCode.BadRequest, "validation_error", HttpMethod.Post, "/api/groups", new SaveNameRequest(new string('Г', 41)));
        await AssertErrorAsync(HttpStatusCode.BadRequest, "validation_error", HttpMethod.Post, "/api/subjects", new SaveNameRequest(null));
        await AssertErrorAsync(HttpStatusCode.BadRequest, "validation_error", HttpMethod.Post, "/api/subjects", new SaveNameRequest(new string('Д', 121)));
        await AssertErrorAsync(HttpStatusCode.BadRequest, "validation_error", HttpMethod.Post, "/api/students", new SaveStudentRequest("", group.Id));
        await AssertErrorAsync(HttpStatusCode.BadRequest, "validation_error", HttpMethod.Post, "/api/students", new SaveStudentRequest(new string('С', 121), group.Id));
        await AssertErrorAsync(HttpStatusCode.BadRequest, "validation_error", HttpMethod.Post, "/api/students", new SaveStudentRequest("Пётр Иванов", Guid.Empty));
        await AssertErrorAsync(HttpStatusCode.BadRequest, "unknown_reference", HttpMethod.Post, "/api/students", new SaveStudentRequest("Пётр Иванов", Guid.NewGuid()));
        await AssertErrorAsync(HttpStatusCode.BadRequest, "validation_error", HttpMethod.Post, $"/api/students/{student.Id}/grades", new SaveGradeRequest(subject.Id, 6));
        await AssertErrorAsync(HttpStatusCode.BadRequest, "validation_error", HttpMethod.Post, $"/api/students/{student.Id}/grades", new SaveGradeRequest(subject.Id, 1));
        await AssertErrorAsync(HttpStatusCode.BadRequest, "unknown_reference", HttpMethod.Post, $"/api/students/{student.Id}/grades", new SaveGradeRequest(Guid.NewGuid(), 4));
        await AssertErrorAsync(HttpStatusCode.BadRequest, "validation_error", HttpMethod.Post, $"/api/students/{student.Id}/grades", new SaveGradeRequest(subject.Id, 4, true));
        await AssertErrorAsync(HttpStatusCode.BadRequest, "validation_error", HttpMethod.Put, $"/api/students/{student.Id}", new SaveStudentRequest(" ", group.Id));

        Assert.Single(await GetAsync<List<GroupDto>>("/api/groups"));
        Assert.Single(await GetAsync<List<SubjectDto>>("/api/subjects"));
        Assert.Single(await GetAsync<List<StudentDto>>("/api/students"));
        Assert.Empty(await GetAsync<List<GradeDto>>($"/api/students/{student.Id}/grades"));
    }

    [PostgresFact]
    public async Task MalformedRequest_Returns400WithoutTechnicalDetails()
    {
        foreach (var body in new[] { "{\"fullName\":", "{\"fullName\":\"Иван\",\"groupId\":\"not-a-guid\"}", "", "[]" })
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/students")
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json"),
            };
            using var response = await http.SendAsync(request);
            var text = await response.Content.ReadAsStringAsync();
            var error = await response.Content.ReadFromJsonAsync<ErrorDto>();

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal("bad_request", error!.Code);
            Assert.DoesNotContain("Exception", text);
            Assert.DoesNotContain("System.", text);
            Assert.DoesNotContain("   at ", text);
        }

        using var badQuery = await http.GetAsync("/api/students?groupId=not-a-guid");
        Assert.Equal(HttpStatusCode.BadRequest, badQuery.StatusCode);
        Assert.Equal("bad_request", (await badQuery.Content.ReadFromJsonAsync<ErrorDto>())!.Code);
    }

    [PostgresFact]
    public async Task UnknownRecords_Return404WithErrorDto()
    {
        var group = await CreateAsync<GroupDto>("/api/groups", new SaveNameRequest("ИС-21"));
        var subject = await CreateAsync<SubjectDto>("/api/subjects", new SaveNameRequest("Физика"));
        var unknown = Guid.NewGuid();

        await AssertErrorAsync(HttpStatusCode.NotFound, "not_found", HttpMethod.Get, $"/api/students/{unknown}");
        await AssertErrorAsync(HttpStatusCode.NotFound, "not_found", HttpMethod.Get, $"/api/students/{unknown}/grades");
        await AssertErrorAsync(HttpStatusCode.NotFound, "not_found", HttpMethod.Get, $"/api/students/{unknown}/average");
        await AssertErrorAsync(HttpStatusCode.NotFound, "not_found", HttpMethod.Get, $"/api/students/{unknown}/performance");
        await AssertErrorAsync(HttpStatusCode.NotFound, "not_found", HttpMethod.Post, $"/api/students/{unknown}/grades", new SaveGradeRequest(subject.Id, 4));
        await AssertErrorAsync(HttpStatusCode.NotFound, "not_found", HttpMethod.Put, $"/api/students/{unknown}", new SaveStudentRequest("Иван Петров", group.Id));
        await AssertErrorAsync(HttpStatusCode.NotFound, "not_found", HttpMethod.Delete, $"/api/students/{unknown}");
        await AssertErrorAsync(HttpStatusCode.NotFound, "not_found", HttpMethod.Put, $"/api/groups/{unknown}", new SaveNameRequest("ИС-22"));
        await AssertErrorAsync(HttpStatusCode.NotFound, "not_found", HttpMethod.Delete, $"/api/subjects/{unknown}");
        await AssertErrorAsync(HttpStatusCode.NotFound, "not_found", HttpMethod.Put, "/api/grades/123456", new SaveGradeRequest(subject.Id, 4));
        await AssertErrorAsync(HttpStatusCode.NotFound, "not_found", HttpMethod.Delete, "/api/grades/123456");
        await AssertErrorAsync(HttpStatusCode.NotFound, "not_found", HttpMethod.Get, $"/api/groups/{unknown}/performance");
        await AssertErrorAsync(HttpStatusCode.NotFound, "not_found", HttpMethod.Get, $"/api/performance/summary?groupId={unknown}");
        await AssertErrorAsync(HttpStatusCode.NotFound, "not_found", HttpMethod.Get, $"/api/students?groupId={unknown}");
        await AssertErrorAsync(HttpStatusCode.NotFound, "not_found", HttpMethod.Get, "/api/unknown");
        await AssertErrorAsync(HttpStatusCode.NotFound, "not_found", HttpMethod.Get, "/api/students/not-a-guid/grades");
        await AssertErrorAsync(HttpStatusCode.MethodNotAllowed, "method_not_allowed", HttpMethod.Delete, "/api/groups");
    }

    [PostgresFact]
    public async Task Conflicts_Return409WithReasonCode()
    {
        var group = await CreateAsync<GroupDto>("/api/groups", new SaveNameRequest("ИС-21"));
        var other = await CreateAsync<GroupDto>("/api/groups", new SaveNameRequest("ИС-22"));
        var subject = await CreateAsync<SubjectDto>("/api/subjects", new SaveNameRequest("Физика"));
        var student = await CreateAsync<StudentDto>("/api/students", new SaveStudentRequest("Иван Петров", group.Id));
        await CreateAsync<GradeDto>($"/api/students/{student.Id}/grades", new SaveGradeRequest(subject.Id, 4));

        await AssertErrorAsync(HttpStatusCode.Conflict, "duplicate", HttpMethod.Post, "/api/groups", new SaveNameRequest("ИС-21"));
        await AssertErrorAsync(HttpStatusCode.Conflict, "duplicate", HttpMethod.Put, $"/api/groups/{other.Id}", new SaveNameRequest("ИС-21"));
        await AssertErrorAsync(HttpStatusCode.Conflict, "duplicate", HttpMethod.Post, "/api/subjects", new SaveNameRequest("Физика"));
        await AssertErrorAsync(HttpStatusCode.Conflict, "duplicate", HttpMethod.Post, "/api/students", new SaveStudentRequest("Иван Петров", group.Id));
        await AssertErrorAsync(HttpStatusCode.Conflict, "duplicate", HttpMethod.Post, $"/api/students/{student.Id}/grades", new SaveGradeRequest(subject.Id, 4));
        await AssertErrorAsync(HttpStatusCode.Conflict, "in_use", HttpMethod.Delete, $"/api/groups/{group.Id}");
        await AssertErrorAsync(HttpStatusCode.Conflict, "in_use", HttpMethod.Delete, $"/api/subjects/{subject.Id}");
        await AssertErrorAsync(HttpStatusCode.Conflict, "student_has_grades", HttpMethod.Delete, $"/api/students/{student.Id}");

        using var confirmed = await http.DeleteAsync($"/api/students/{student.Id}?withGrades=true");
        Assert.Equal(HttpStatusCode.NoContent, confirmed.StatusCode);
        using var groupDeleted = await http.DeleteAsync($"/api/groups/{group.Id}");
        Assert.Equal(HttpStatusCode.NoContent, groupDeleted.StatusCode);
        using var subjectDeleted = await http.DeleteAsync($"/api/subjects/{subject.Id}");
        Assert.Equal(HttpStatusCode.NoContent, subjectDeleted.StatusCode);
        Assert.Equal(other.Id, Assert.Single(await GetAsync<List<GroupDto>>("/api/groups")).Id);
    }

    [PostgresFact]
    public async Task Data_SurvivesApiRestart()
    {
        var group = await CreateAsync<GroupDto>("/api/groups", new SaveNameRequest("ИС-21"));
        var student = await CreateAsync<StudentDto>("/api/students", new SaveStudentRequest("Иван Петров", group.Id));

        await using var restarted = new ApiFactory(TestDatabase.RequireSafeConnectionString());
        using var client = await restarted.CreateReadyClientAsync();
        var students = await client.GetFromJsonAsync<List<StudentDto>>("/api/students");

        Assert.Equal(student, Assert.Single(students!));
    }

    private Task<T> GetAsync<T>(string uri) => SendAsync<T>(HttpMethod.Get, uri, null);

    private async Task<T> CreateAsync<T>(string uri, object body)
    {
        using var response = await http.PostAsJsonAsync(uri, body);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<T>())!;
    }

    private async Task<T> SendAsync<T>(HttpMethod method, string uri, object? body)
    {
        using var request = new HttpRequestMessage(method, uri);
        if (body is not null)
            request.Content = JsonContent.Create(body, body.GetType());
        using var response = await http.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<T>())!;
    }

    private async Task AssertErrorAsync(HttpStatusCode status, string code, HttpMethod method, string uri, object? body = null)
    {
        using var request = new HttpRequestMessage(method, uri);
        if (body is not null)
            request.Content = JsonContent.Create(body, body.GetType());
        using var response = await http.SendAsync(request);
        var error = await response.Content.ReadFromJsonAsync<ErrorDto>();

        Assert.Equal(status, response.StatusCode);
        Assert.NotNull(error);
        Assert.Equal(code, error.Code);
        Assert.False(string.IsNullOrWhiteSpace(error.Message));
        Assert.DoesNotContain("Exception", error.Message);
        Assert.DoesNotContain("Parameter '", error.Message);
    }
}

/// <summary>Поведение API при недоступной базе данных. PostgreSQL для этих тестов не нужен.</summary>
[Trait("Category", "Unit")]
public class ApiAvailabilityTests
{
    private const string DeadDatabase = "Host=127.0.0.1;Port=1;Database=student_records_test;Username=nobody;Password=nobody;Timeout=2;Command Timeout=2";

    [Fact]
    public async Task UnavailableDatabase_Returns503InsteadOfCrashing()
    {
        await using var factory = new ApiFactory(DeadDatabase);
        using var client = factory.CreateClient();

        foreach (var uri in new[] { "/api/students", "/api/groups", "/health" })
        {
            using var response = await client.GetAsync(uri);
            var error = await response.Content.ReadFromJsonAsync<ErrorDto>();

            Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
            Assert.Equal("database_unavailable", error!.Code);
            Assert.DoesNotContain("127.0.0.1", error.Message);
            Assert.DoesNotContain("Npgsql", error.Message);
        }
    }

    [Fact]
    public async Task UnknownAddress_Returns404EvenWithoutDatabase()
    {
        await using var factory = new ApiFactory(DeadDatabase);
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/unknown");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("not_found", (await response.Content.ReadFromJsonAsync<ErrorDto>())!.Code);
    }
}
