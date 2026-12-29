namespace Offichat.Domain.Entities;

public class User
{
    public int Id { get; set; }
    public required string Username { get; set; }
    public required string PasswordHash { get; set; }
    public DateTime CreatedAt { get; set; }

    public int RoleId { get; set; }
    public Role? Role { get; set; }

    public ICollection<Player> Players { get; } = [];
    public ICollection<AuthSession> Sessions { get; } = [];
}
