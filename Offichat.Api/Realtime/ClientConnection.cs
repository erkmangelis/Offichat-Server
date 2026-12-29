using System.Net.WebSockets;
using System.Threading.Channels;
using Offichat.Application.Office;
using Offichat.Application.Protocol;

namespace Offichat.Api.Realtime;

/// <summary>
/// One WebSocket. Outgoing messages go through a queue with a single writer, because a socket allows
/// one send at a time and because a slow client must not hold up everyone else.
/// </summary>
public sealed class ClientConnection(WebSocket socket, TrafficCounter traffic) : IClientLink, IDisposable
{
    private const int QueueLength = 512;
    private const int MaxMessageBytes = 8 * 1024;
    private static readonly TimeSpan CloseTimeout = TimeSpan.FromSeconds(5);

    private readonly Channel<ReadOnlyMemory<byte>> _outbox = Channel.CreateBounded<ReadOnlyMemory<byte>>(
        new BoundedChannelOptions(QueueLength) { SingleReader = true });
    private readonly CancellationTokenSource _abort = new();
    private readonly byte[] _buffer = new byte[MaxMessageBytes];
    private int _closeCode;

    /// <summary>True once either side has decided to end the connection.</summary>
    public bool IsClosing => Volatile.Read(ref _closeCode) != 0;

    /// <summary>Messages that are waiting to be sent. Stays near zero unless the client can't keep up.</summary>
    public int Queued => _outbox.Reader.Count;

    /// <summary>Cancelled when there is no point in waiting for the client any longer.</summary>
    public CancellationToken Aborted => _abort.Token;

    public void Send(ReadOnlyMemory<byte> message)
    {
        if (!IsClosing && !_outbox.Writer.TryWrite(message))
            Close(CloseCodes.TooSlow);
    }

    /// <summary>Sends what is already queued, then closes. A client that can't keep up is cut off at once.</summary>
    public void Close(int closeCode)
    {
        if (Interlocked.CompareExchange(ref _closeCode, closeCode, 0) != 0)
            return;
        _outbox.Writer.TryComplete();
        // Neither call runs callbacks on this thread, which may be holding the office lock.
        if (closeCode == CloseCodes.TooSlow)
            _ = _abort.CancelAsync();
        else
            _abort.CancelAfter(CloseTimeout);
    }

    /// <summary>
    /// Returns the next message, or null when the client is gone. The bytes are valid until the next call.
    /// </summary>
    public async Task<ReadOnlyMemory<byte>?> ReceiveAsync(CancellationToken ct)
    {
        var length = 0;
        while (true)
        {
            var result = await socket.ReceiveAsync(_buffer.AsMemory(length), ct);
            if (result.MessageType == WebSocketMessageType.Close)
                return null;
            length += result.Count;
            if (result.EndOfMessage)
            {
                traffic.Received(length);
                return _buffer.AsMemory(0, length);
            }
            if (length == _buffer.Length)
            {
                Close((int)WebSocketCloseStatus.MessageTooBig);
                return null;
            }
        }
    }

    /// <summary>Sends queued messages until the connection is closed, then says goodbye.</summary>
    public async Task WriteLoopAsync()
    {
        try
        {
            await foreach (var message in _outbox.Reader.ReadAllAsync(_abort.Token))
            {
                traffic.Sent(message.Length);
                await socket.SendAsync(message, WebSocketMessageType.Text, endOfMessage: true, _abort.Token);
            }

            if (socket.State is WebSocketState.Open or WebSocketState.CloseReceived)
                await socket.CloseOutputAsync((WebSocketCloseStatus)_closeCode, null, _abort.Token);
        }
        catch (Exception e) when (e is WebSocketException or OperationCanceledException or ObjectDisposedException)
        {
            Close(CloseCodes.TooSlow);
            socket.Abort();
        }
    }

    public void Dispose() => _abort.Dispose();
}
