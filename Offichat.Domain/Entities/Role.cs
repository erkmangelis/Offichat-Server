namespace Offichat.Domain.Entities;

public class Role
{
    public const int AdminId = 1;
    public const int UserId = 2;

    public int Id { get; set; }
    public required string Name { get; set; }
    public ICollection<User> Users { get; } = [];
}
