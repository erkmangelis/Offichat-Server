namespace Offichat.Application.Office;

/// <summary>The way back to one connected client. Neither method may block.</summary>
public interface IClientLink
{
    void Send(ReadOnlyMemory<byte> message);
    void Close(int closeCode);
}
