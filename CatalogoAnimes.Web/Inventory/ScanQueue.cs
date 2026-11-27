using System.Threading.Channels;

namespace CatalogoAnimes.Web.Inventory;

public sealed class ScanQueue
{
    private readonly Lock gate = new();
    private readonly Dictionary<int, ScanRequest> active = [];
    private readonly HashSet<int> editing = [];
    private readonly Channel<ScanRequest> requests = Channel.CreateBounded<ScanRequest>(new BoundedChannelOptions(8)
    {
        SingleReader = true
    });

    public bool TryEnqueue(int sourceId)
    {
        lock (gate)
        {
            if (active.ContainsKey(sourceId) || editing.Contains(sourceId))
                return false;

            var request = new ScanRequest(sourceId, new CancellationTokenSource());
            if (!requests.Writer.TryWrite(request))
            {
                request.Cancellation.Dispose();
                return false;
            }

            active.Add(sourceId, request);
            return true;
        }
    }

    public bool Cancel(int sourceId)
    {
        lock (gate)
        {
            if (!active.TryGetValue(sourceId, out var request))
                return false;

            request.Cancellation.Cancel();
            return true;
        }
    }

    public bool IsQueuedOrRunning(int sourceId)
    {
        lock (gate)
            return active.ContainsKey(sourceId);
    }

    internal bool TryBeginSourceEdit(int sourceId)
    {
        lock (gate)
            return !active.ContainsKey(sourceId) && editing.Add(sourceId);
    }

    internal void EndSourceEdit(int sourceId)
    {
        lock (gate)
            editing.Remove(sourceId);
    }

    internal IAsyncEnumerable<ScanRequest> ReadAllAsync(CancellationToken cancellationToken) =>
        requests.Reader.ReadAllAsync(cancellationToken);

    internal void Complete(ScanRequest request)
    {
        lock (gate)
        {
            active.Remove(request.SourceId);
            request.Cancellation.Dispose();
        }
    }

    internal sealed record ScanRequest(int SourceId, CancellationTokenSource Cancellation);
}
