using System;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows.Threading;

namespace Flowmodoro.Tests;

/// <summary>
/// Single persistent STA WPF Dispatcher thread shared by all UI tests.
/// Prevents orphaned HWNDs from receiving Win32 messages on exited STA threads
/// (which crashes testhost in MS.Win32.HwndSubclass.SubclassWndProc).
/// </summary>
internal static class WpfTestHost
{
    private static readonly object InitLock = new();
    private static Dispatcher? _dispatcher;

    private static Dispatcher EnsureDispatcher()
    {
        if (_dispatcher != null)
            return _dispatcher;

        lock (InitLock)
        {
            if (_dispatcher != null)
                return _dispatcher;

            using var ready = new ManualResetEventSlim(false);
            Exception? startupError = null;
            Dispatcher? createdDispatcher = null;

            var thread = new Thread(() =>
            {
                try
                {
                    createdDispatcher = Dispatcher.CurrentDispatcher;
                    if (System.Windows.Application.Current == null)
                    {
                        Flowmodoro.App.SuppressStartupForTests = true;
                        var app = new Flowmodoro.App();
                        app.InitializeComponent();
                        app.ShutdownMode = System.Windows.ShutdownMode.OnExplicitShutdown;
                    }
                }
                catch (Exception ex)
                {
                    startupError = ex;
                }
                finally
                {
                    ready.Set();
                }

                if (startupError == null)
                {
                    Dispatcher.Run();
                }
            })
            {
                IsBackground = true,
                Name = "Flowmodoro.WpfTestHost.STA"
            };

            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            ready.Wait();

            if (startupError != null)
                ExceptionDispatchInfo.Capture(startupError).Throw();

            _dispatcher = createdDispatcher ?? throw new InvalidOperationException("Failed to start WPF test dispatcher.");
            return _dispatcher;
        }
    }

    public static void Run(Action action)
    {
        var dispatcher = EnsureDispatcher();
        Exception? captured = null;

        dispatcher.Invoke(() =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                captured = ex;
            }
        });

        if (captured != null)
        {
            throw new InvalidOperationException($"STA UI test failed: {captured.Message}", captured);
        }
    }
}
