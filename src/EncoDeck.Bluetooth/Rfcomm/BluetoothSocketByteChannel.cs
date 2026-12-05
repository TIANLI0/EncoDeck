// SPDX-License-Identifier: GPL-3.0-only
using System.Net;
using System.Net.Sockets;
using EncoDeck.Protocol.Brands.Moondrop;
using EncoDeck.Protocol.Transport;

namespace EncoDeck.Bluetooth.Rfcomm;

/// <summary>Windows AF_BTH stream connected by service UUID or RFCOMM channel.</summary>
internal sealed class BluetoothSocketByteChannel(Socket socket, string description) : IDuplexByteChannel
{
    private int _disposed;

    public string Description => description;

    internal static Task<ChannelOpenResult> OpenAsync(ulong address, uint channel, CancellationToken cancellationToken, string label = "MOONDROP")
    {
        if (channel is < 1 or > 30) throw new ArgumentOutOfRangeException(nameof(channel));
        return ConnectAsync(new BluetoothEndPoint(address, Guid.Empty, channel), MoondropConstants.SppServiceId,
            $"RFCOMM {label} channel {channel}", cancellationToken);
    }

    internal static Task<ChannelOpenResult> OpenAsync(ulong address, Guid serviceUuid, CancellationToken cancellationToken) =>
        ConnectAsync(new BluetoothEndPoint(address, serviceUuid, 0), serviceUuid, $"RFCOMM Winsock {serviceUuid:D}", cancellationToken);

    private static async Task<ChannelOpenResult> ConnectAsync(BluetoothEndPoint endpoint, Guid serviceUuid, string description, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var socket = new Socket((AddressFamily)32, SocketType.Stream, (ProtocolType)3);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        using var cancelConnect = timeout.Token.Register(socket.Dispose);
        try
        {
            // Socket.ConnectAsync uses ConnectEx, which the Windows Bluetooth provider rejects.
            // Ordinary Winsock connect runs off the UI thread; disposal cancels the blocking call.
            await Task.Run(() => socket.Connect(endpoint), timeout.Token).ConfigureAwait(false);
            timeout.Token.ThrowIfCancellationRequested();
            return new ChannelOpenResult(ChannelOpenStatus.Opened, new BluetoothSocketByteChannel(socket, description), serviceUuid, null);
        }
        catch (Exception ex) when (ex is SocketException or ObjectDisposedException or OperationCanceledException)
        {
            socket.Dispose();
            cancellationToken.ThrowIfCancellationRequested();
            return ChannelOpenResult.Failed(ChannelOpenStatus.ConnectFailed, timeout.IsCancellationRequested
                ? "RFCOMM connection timed out."
                : $"{description}: {ex.Message} (0x{ex.HResult:X8})");
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    public async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        return await socket.ReceiveAsync(buffer, SocketFlags.None, cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask WriteAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        while (!data.IsEmpty)
        {
            int written = await socket.SendAsync(data, SocketFlags.None, cancellationToken).ConfigureAwait(false);
            if (written == 0) throw new IOException("RFCOMM closed during write.");
            data = data[written..];
        }
    }

    public ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0) socket.Dispose();
        return ValueTask.CompletedTask;
    }

    // SOCKADDR_BTH is packed: AF_BTH(2), BTH_ADDR(8), service GUID(16), channel(4).
    // With channel 0, Winsock looks up the service UUID over SDP.
    internal sealed class BluetoothEndPoint(ulong address, Guid serviceUuid, uint channel) : EndPoint
    {
        public override AddressFamily AddressFamily => (AddressFamily)32;

        public override SocketAddress Serialize()
        {
            var result = new SocketAddress(AddressFamily, 30);
            for (int i = 0; i < 8; i++) result[i + 2] = (byte)(address >> (8 * i));
            var uuidBytes = serviceUuid.ToByteArray();
            for (int i = 0; i < uuidBytes.Length; i++) result[i + 10] = uuidBytes[i];
            for (int i = 0; i < 4; i++) result[i + 26] = (byte)(channel >> (8 * i));
            return result;
        }

        public override EndPoint Create(SocketAddress socketAddress) => this;
    }
}
