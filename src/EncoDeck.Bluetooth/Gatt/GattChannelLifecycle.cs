// SPDX-License-Identifier: GPL-3.0-only
namespace EncoDeck.Bluetooth.Gatt;

/// <summary>
/// Serializes GATT operations and coordinates their gate with asynchronous disposal. Final resource
/// cleanup runs exactly once, and only after any operation holding the gate has exited it: when
/// disposal cannot acquire the gate within its wait window, the operation exiting the gate performs
/// the cleanup instead.
/// </summary>
internal sealed class GattChannelLifecycle(Action releaseResources)
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly CancellationTokenSource _lifetime = new();
    private readonly Lock _stateGate = new();
    private readonly TaskCompletionSource _cleanupDone = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Task _releaseBarrier = Task.CompletedTask;
    private bool _disposeRequested;
    private bool _occupied;
    private bool _cleanupClaimed;
    private int _disposeClaimed;

    /// <summary>Cancelled as soon as disposal begins; becomes cancelled after cleanup too.</summary>
    public CancellationToken LifetimeToken
    {
        get
        {
            try
            {
                return _lifetime.Token;
            }
            catch (ObjectDisposedException)
            {
                return new CancellationToken(canceled: true);
            }
        }
    }

    /// <summary>
    /// Waits to enter the gate. Returns false when disposal has started or finished, so the caller must
    /// not touch the device's characteristics. Cancellation of the caller's token or of the channel
    /// lifetime propagates as <see cref="OperationCanceledException"/>.
    /// </summary>
    public async ValueTask<bool> EnterAsync(CancellationToken cancellationToken)
    {
        lock (_stateGate)
            if (_disposeRequested) return false;
        try
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, LifetimeToken);
            await _gate.WaitAsync(linked.Token).ConfigureAwait(false);
        }
        catch (ObjectDisposedException)
        {
            return false;
        }
        lock (_stateGate)
        {
            if (_disposeRequested) return false;
            _occupied = true;
            return true;
        }
    }

    /// <summary>Leaves the gate; performs the handoff cleanup when disposal was requested while occupied.</summary>
    public async ValueTask ExitAsync()
    {
        bool runCleanup = false;
        lock (_stateGate)
        {
            _occupied = false;
            if (_disposeRequested && !_cleanupClaimed)
            {
                _cleanupClaimed = true;
                runCleanup = true;
            }
        }
        if (runCleanup)
        {
            await CleanupAsync().ConfigureAwait(false);
            return;
        }
        ReleaseGate();
    }

    /// <summary>
    /// Requests disposal: cancels the lifetime and releases resources immediately when no operation holds
    /// the gate. When an operation is in flight, waits up to <paramref name="waitWindow"/> for it to exit
    /// and complete the handoff cleanup. <paramref name="releaseBarrier"/> (when provided) is awaited
    /// before the native handles are released.
    /// </summary>
    public async ValueTask DisposeAsync(TimeSpan waitWindow, Task? releaseBarrier = null)
    {
        if (Interlocked.Exchange(ref _disposeClaimed, 1) != 0) return;
        try
        {
            _lifetime.Cancel();
        }
        catch (ObjectDisposedException)
        {
        }
        bool runCleanup = false;
        lock (_stateGate)
        {
            _releaseBarrier = releaseBarrier ?? Task.CompletedTask;
            _disposeRequested = true;
            if (!_occupied && !_cleanupClaimed)
            {
                _cleanupClaimed = true;
                runCleanup = true;
            }
        }
        if (runCleanup)
        {
            await CleanupAsync().ConfigureAwait(false);
            return;
        }
        try
        {
            await _cleanupDone.Task.WaitAsync(waitWindow).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
        }
    }

    private void ReleaseGate()
    {
        try
        {
            _gate.Release();
        }
        catch (ObjectDisposedException)
        {
            // Cleanup already disposed the gate after an earlier handoff.
        }
    }

    private async Task CleanupAsync()
    {
        Task barrier;
        lock (_stateGate) barrier = _releaseBarrier;
        try
        {
            await barrier.ConfigureAwait(false);
        }
        catch (Exception)
        {
            // A failed unsubscribe must not keep the native handles open.
        }
        try
        {
            releaseResources();
        }
        finally
        {
            try { _gate.Dispose(); }
            catch (ObjectDisposedException) { }
            try { _lifetime.Dispose(); }
            catch (ObjectDisposedException) { }
            _cleanupDone.TrySetResult();
        }
    }
}
