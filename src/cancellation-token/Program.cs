// See https://aka.ms/new-console-template for more information
Console.WriteLine("Hello, World!");

MyCancellationTokenSource cts = new MyCancellationTokenSource();

await MyFoo(cts.Token);
cts.Cancel(); // Only Source can Request cancellation

static Task MyFoo(MyCancellationToken myCancellation)
{
    // Simulate some work
    return Task.Delay(5000);
}

static async Task CopyAsync(Stream source, Stream destination, CancellationToken cancellationToken)
{
    byte[] buffer = new byte[81920]; // 80 KB buffer
    int bytesRead;
    while ((bytesRead = await source.ReadAsync(buffer, 0, buffer.Length, cancellationToken)) != 0)
    {
        // we have passed the cancellationToken to ReadAsync above, and writeAsync below.
        // there is no need to check for cancellationToken.IsCancellationRequested here.
        // the underlying methods will take care if cancellation is requested.

        // cancellationToken.ThrowIfCancellationRequested(); // Not needed and also not recommended to use `cancellationToken.ThrowIfCancellationRequested()`
        await destination.WriteAsync(buffer, 0, bytesRead, cancellationToken);
    }
}

static async Task ReadAsync(CancellationToken cancellationToken)
{
    // instead of cancellationToken.ThrowIfCancellationRequested();
    using var registration = cancellationToken.Register(() =>
     {
         // perform cleanup or logging when cancellation is requested
         Console.WriteLine("Cancellation requested");
     });

    // cancellationToken.Register returns a CancellationTokenRegistration which is IDisposable, so in order to dispose it properly we using it in `using`
    while (true)
    {
        // Simulate some asynchronous work
        Console.WriteLine("Reading...");
    }
}

#region CancellationTokenSource Example

struct MyCancellationToken
{
    private readonly MyCancellationTokenSource _source;

    internal MyCancellationToken(MyCancellationTokenSource source)
    {
        _source = source;
    }

    public bool IsCancellationRequested => _source.IsCancellationRequested;

    public void Register(Action callback) => _source.Register(callback);

    public void ThrowIfCancellationRequested()
    {
        if (IsCancellationRequested)
        {
            throw new OperationCanceledException();
        }
    }
}

class MyCancellationTokenSource
{
    private volatile bool _isCancellationRequested;
    private MyCancellationToken _token;

    private List<Action> _callbacks = new List<Action>();

    public MyCancellationTokenSource()
    {
        _token = new MyCancellationToken(this);
    }

    public MyCancellationToken Token => _token;

    public void Cancel()
    {
        lock (_callbacks)
        {
            if (_isCancellationRequested)
            {
                return; // already cancelled
            }

            // Logic to signal cancellation
            _isCancellationRequested = true;
        }

        foreach (var callback in _callbacks)
        {
            callback();
        }
    }

    public bool IsCancellationRequested => _isCancellationRequested;

    internal void Register(Action callback)
    {
        lock (_callbacks)
        {
            if (!IsCancellationRequested)
            {
                _callbacks.Add(callback);
                return;
            }
        }

        callback();
    }
}

#endregion
