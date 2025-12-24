// See https://aka.ms/new-console-template for more information
using System.Collections.Concurrent;

Console.WriteLine("Hello, ");
// Delay example
MyTask.Delay(2000).ContinueWith(delegate
{
    Console.WriteLine("World !.");
}).Wait();

Console.Read();

AsyncLocal<int> localVar = new AsyncLocal<int>();
List<MyTask> tasks = new List<MyTask>();
for (int i = 0; i < 50; i++)
{
    //int localI = i; // create a local copy to avoid closure issues
    // the localI is not basically threadlocal storage, but it is stored in a object which is passed to the thread pool thread.
    localVar.Value = i;
    //MyThreadPool.QueueUserWorkItem(delegate
    //{
    //    Console.WriteLine(localVar.Value);
    //    Thread.Sleep(1000);
    //});

    tasks.Add(MyTask.Run(delegate
    {
        Console.WriteLine(localVar.Value);
        Thread.Sleep(1000);
    }));
}

//foreach (var task in tasks) task.Wait();

// we can write WhenAll(tasks) method to wait for multiple tasks to complete.
MyTask.WhenAll(tasks).Wait();

class MyTask
{
    private bool _isCompleted;
    private Exception? _exception;
    private Action? _continuation;
    private ExecutionContext? _executionContext;

    public bool IsCompleted
    {
        get
        {
            lock (this)
            {
                return _isCompleted;
            }
        }
    }

    public void SetResult() => Complete(null);

    public void SetException(Exception ex) => Complete(ex);

    private void Complete(Exception? exception)
    {
        if (IsCompleted)
            throw new InvalidOperationException("Task is already completed.");
        lock (this)
        {
            _isCompleted = true;
            _exception = exception;
            if (_continuation is not null)
            {
                //MyThreadPool.QueueUserWorkItem(_continuation); // without ExecutionContext

                MyThreadPool.QueueUserWorkItem(delegate
                {
                    if (_executionContext != null)
                        ExecutionContext.Run(_executionContext, delegate { _continuation.Invoke(); }, null);
                    else
                        _continuation.Invoke();
                });
            }
        }
    }

    public void Wait()
    {
        ManualResetEventSlim? mre = null;
        lock (this)
        {
            if (!_isCompleted)
            {
                mre = new ManualResetEventSlim();
                ContinueWith(() => mre.Set());
            }
        }
        mre?.Wait();

        if (_exception is not null)
        {
            //throw _exception; // not recommended, because it is not preserving complete stack trace

            //throw new Exception("Task failed", _exception); // recommended way to preserve stack trace

            throw new AggregateException(_exception); // better recommended way to preserve stack trace

            //ExceptionDispatchInfo.Throw(_exception); // another recommended way to preserve stack trace
        }
    }

    public MyTask ContinueWith(Action action)
    {
        MyTask myTask = new MyTask();


        Action callback = () =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                myTask.SetException(ex);
                return;
            }
            myTask.SetResult();
        };

        lock (this)
        {
            if (IsCompleted)
            {
                MyThreadPool.QueueUserWorkItem(callback);
            }
            else
            {
                _continuation = callback;
                _executionContext = ExecutionContext.Capture();
            }
        }

        return myTask;
    }

    public static MyTask Run(Action action)
    {
        MyTask myTask = new MyTask();

        MyThreadPool.QueueUserWorkItem(delegate
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                myTask.SetException(ex);
                return;
            }

            myTask.SetResult();
        });
        return myTask;
    }

    public static MyTask WhenAll(List<MyTask> tasks)
    {
        MyTask task = new MyTask();

        if (tasks.Count == 0)
        {
            task.SetResult();
        }
        else
        {
            int remaining = tasks.Count;

            Action continuation = () =>
            {
                if (Interlocked.Decrement(ref remaining) == 0)
                {
                    // check for exceptions
                    List<Exception> exceptions = new List<Exception>();
                    foreach (var t in tasks)
                    {
                        if (t._exception is not null)
                        {
                            exceptions.Add(t._exception);
                        }
                    }
                    if (exceptions.Count > 0)
                    {
                        task.SetException(new AggregateException(exceptions));
                    }
                    else
                    {
                        task.SetResult();
                    }
                }
            };

            foreach (var t in tasks)
            {
                t.ContinueWith(continuation);
            }
        }

        return task;
    }

    public static MyTask Delay(int timeout)
    {
        MyTask myTask = new MyTask();
        // Not using Thread.Sleep because it would block a thread
        // so, if I have 12 threads in the thread pool then Thread.Sleep() will block all 12 threads and no other work can be done.
        // Timer will logically wait without blocking a thread.
        new Timer(_ => myTask.SetResult()).Change(timeout, -1);

        return myTask;
    }
}

static class MyThreadPool
{
    private static readonly BlockingCollection<(Action, ExecutionContext?)> workItemsQueue = new();
    public static void QueueUserWorkItem(Action action) => workItemsQueue.Add((action, ExecutionContext.Capture()));

    static MyThreadPool()
    {
        for (int i = 0; i < Environment.ProcessorCount; i++)
        {

            var thread = new Thread(() =>
            {
                while (true)
                {
                    (Action workItem, ExecutionContext? executionContext) = workItemsQueue.Take();

                    if (executionContext != null)
                        ExecutionContext.Run(executionContext, _ => workItem.Invoke(), null);
                    else
                        workItem.Invoke();
                }
            });

            //If IsBackground == true the CLR will not wait for that thread when shutting down the process.
            //If IsBackground == false the thread is a foreground thread and keeps the process running until it completes.

            //main thread (the one that starts the process) is a foreground thread by default.
            //Threads created with the thread pool (e.g., Task.Run, ThreadPool.QueueUserWorkItem) are background threads.
            //Threads created with new Thread(...) default to foreground(you can set IsBackground = true).
            thread.IsBackground = true;
            thread.Start();
        }
    }
}