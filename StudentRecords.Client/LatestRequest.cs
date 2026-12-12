namespace StudentRecords.Client;

/// <summary>
/// Следит за тем, чтобы на экран попадал результат только последнего запроса.
/// Каждый вызов <see cref="Begin"/> отменяет предыдущий запрос и выдаёт токен нового.
/// </summary>
public sealed class LatestRequest : IDisposable
{
    private CancellationTokenSource? current;

    public CancellationToken Begin()
    {
        Cancel();
        current = new CancellationTokenSource();
        return current.Token;
    }

    /// <summary>Истина, если токен принадлежит последнему начатому и не отменённому запросу.</summary>
    public bool IsCurrent(CancellationToken token) =>
        current is not null && current.Token == token && !token.IsCancellationRequested;

    public void Cancel()
    {
        var previous = current;
        current = null;
        if (previous is null)
            return;
        previous.Cancel();
        previous.Dispose();
    }

    public void Dispose() => Cancel();
}
