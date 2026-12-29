namespace Offichat.Domain.Entities;

/// <summary>A signed-in device. Only a hash of its token is stored, so a leaked table can't be used to sign in.</summary>
public class AuthSession
{
    public int Id { get; set; }
    public required byte[] TokenHash { get; set; }
    public int UserId { get; set; }
    public User? User { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
}
