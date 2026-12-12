using System.Net;
using System.Text;
using StudentRecords.Client;
using StudentRecords.Contracts;
using Xunit;

namespace StudentRecords.Tests;

[Trait("Category", "Unit")]
public class ApiClientTests
{
    private sealed class StubHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        public List<(HttpMethod Method, string Uri, string? Body)> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            Requests.Add((request.Method, request.RequestUri!.PathAndQuery, body));
            return await respond(request, cancellationToken);
        }
    }

    private static ApiClient Client(StubHandler handler, TimeSpan? timeout = null) =>
        new(new HttpClient(handler) { BaseAddress = new Uri("http://localhost:5080/"), Timeout = timeout ?? TimeSpan.FromSeconds(5) });

    private static StubHandler Responds(HttpStatusCode status, string body, string mediaType = "application/json") =>
        new((_, _) => Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, mediaType) }));

    [Fact]
    public async Task SuccessfulResponse_IsDeserialized()
    {
        var id = Guid.NewGuid();
        var client = Client(Responds(HttpStatusCode.OK, $$"""[{"id":"{{id}}","name":"ИС-21","studentsCount":2}]"""));

        var groups = await client.GetGroupsAsync();

        Assert.Equal(new GroupDto(id, "ИС-21", 2), Assert.Single(groups));
    }

    [Fact]
    public async Task NetworkFailure_IsReportedAsConnectionProblem()
    {
        var client = Client(new StubHandler((_, _) => throw new HttpRequestException("connection refused")));

        var error = await Assert.ThrowsAsync<ApiException>(() => client.GetStudentsAsync());

        Assert.Equal(ApiErrorKind.Network, error.Kind);
        Assert.True(error.IsConnectionProblem);
        Assert.DoesNotContain("connection refused", error.Message);
    }

    [Fact]
    public async Task Timeout_IsReportedSeparatelyFromCancellation()
    {
        var handler = new StubHandler(async (_, token) =>
        {
            await Task.Delay(Timeout.Infinite, token);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        var client = Client(handler, TimeSpan.FromMilliseconds(100));

        var error = await Assert.ThrowsAsync<ApiException>(() => client.GetStudentsAsync());

        Assert.Equal(ApiErrorKind.Timeout, error.Kind);
        Assert.True(error.IsConnectionProblem);
    }

    [Fact]
    public async Task CallerCancellation_IsNotConvertedToApiError()
    {
        var handler = new StubHandler(async (_, token) =>
        {
            await Task.Delay(Timeout.Infinite, token);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        var client = Client(handler);
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.GetStudentsAsync(cancellationToken: cancellation.Token));
    }

    [Theory]
    [InlineData("<html>bad gateway page</html>", "text/html")]
    [InlineData("", "application/json")]
    [InlineData("null", "application/json")]
    [InlineData("{\"id\":", "application/json")]
    public async Task InvalidSuccessBody_IsReportedAsInvalidResponse(string body, string mediaType)
    {
        var client = Client(Responds(HttpStatusCode.OK, body, mediaType));

        var error = await Assert.ThrowsAsync<ApiException>(() => client.GetStudentPerformanceAsync(Guid.NewGuid()));

        Assert.Equal(ApiErrorKind.InvalidResponse, error.Kind);
        Assert.False(error.IsConnectionProblem);
    }

    [Fact]
    public async Task ErrorDto_ProvidesMessageCodeAndStatus()
    {
        var client = Client(Responds(HttpStatusCode.Conflict, """{"code":"student_has_grades","message":"У студента есть оценки (2)."}"""));

        var error = await Assert.ThrowsAsync<ApiException>(() => client.DeleteStudentAsync(Guid.NewGuid()));

        Assert.Equal(ApiErrorKind.Rejected, error.Kind);
        Assert.Equal("student_has_grades", error.Code);
        Assert.Equal(409, error.StatusCode);
        Assert.Equal("У студента есть оценки (2).", error.Message);
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError, ApiErrorKind.Server)]
    [InlineData(HttpStatusCode.ServiceUnavailable, ApiErrorKind.Unavailable)]
    [InlineData(HttpStatusCode.BadGateway, ApiErrorKind.Unavailable)]
    [InlineData(HttpStatusCode.BadRequest, ApiErrorKind.Rejected)]
    public async Task ErrorWithoutErrorDto_GetsReadableMessage(HttpStatusCode status, ApiErrorKind expected)
    {
        var client = Client(Responds(status, "<html>error</html>", "text/html"));

        var error = await Assert.ThrowsAsync<ApiException>(() => client.GetSubjectsAsync());

        Assert.Equal(expected, error.Kind);
        Assert.False(string.IsNullOrWhiteSpace(error.Message));
        Assert.DoesNotContain("html", error.Message);
    }

    [Fact]
    public async Task Ping_ReturnsFalseInsteadOfThrowing()
    {
        var offline = Client(new StubHandler((_, _) => throw new HttpRequestException("down")));
        var notReady = Client(Responds(HttpStatusCode.ServiceUnavailable, """{"code":"database_unavailable","message":"База данных временно недоступна."}"""));
        var online = Client(Responds(HttpStatusCode.OK, """{"status":"ok"}"""));

        Assert.False(await offline.PingAsync());
        Assert.False(await notReady.PingAsync());
        Assert.True(await online.PingAsync());
    }

    [Fact]
    public async Task Requests_UseDocumentedRoutesAndBodies()
    {
        var student = Guid.NewGuid();
        var group = Guid.NewGuid();
        var subject = Guid.NewGuid();
        var handler = new StubHandler((request, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(request.Method == HttpMethod.Get ? "[]" : "{}", Encoding.UTF8, "application/json"),
        }));
        var client = Client(handler);

        await client.GetStudentsAsync(group, "Иван Петров");
        await client.AddGradeAsync(student, subject, 4, true);
        await client.DeleteStudentAsync(student, withGrades: true);
        await client.GetUnsatisfactoryAsync(group, subject);

        Assert.Equal(HttpMethod.Get, handler.Requests[0].Method);
        Assert.Equal($"/api/students?groupId={group}&search={Uri.EscapeDataString("Иван Петров")}", handler.Requests[0].Uri);
        Assert.Equal(HttpMethod.Post, handler.Requests[1].Method);
        Assert.Equal($"/api/students/{student}/grades", handler.Requests[1].Uri);
        Assert.Equal($$"""{"subjectId":"{{subject}}","value":4,"isRetake":true}""", handler.Requests[1].Body);
        Assert.Equal(HttpMethod.Delete, handler.Requests[2].Method);
        Assert.Equal($"/api/students/{student}?withGrades=true", handler.Requests[2].Uri);
        Assert.Equal($"/api/performance/unsatisfactory?groupId={group}&subjectId={subject}", handler.Requests[3].Uri);
    }

    [Fact]
    public void Create_NormalizesAddressAndRejectsInvalidOne()
    {
        Assert.Equal(new Uri("http://localhost:5080/"), ApiClient.Create().BaseAddress);
        Assert.Equal(new Uri("http://10.0.0.5:8080/"), ApiClient.Create(" http://10.0.0.5:8080 ").BaseAddress);
        Assert.Throws<ArgumentException>(() => ApiClient.Create("not an address"));
        Assert.Throws<ArgumentException>(() => ApiClient.Create("ftp://localhost/"));
    }

    [Fact]
    public void LatestRequest_CancelsPreviousAndTracksCurrent()
    {
        using var latest = new LatestRequest();

        var first = latest.Begin();
        var second = latest.Begin();

        Assert.True(first.IsCancellationRequested);
        Assert.False(latest.IsCurrent(first));
        Assert.True(latest.IsCurrent(second));

        latest.Cancel();
        Assert.True(second.IsCancellationRequested);
        Assert.False(latest.IsCurrent(second));
    }
}
