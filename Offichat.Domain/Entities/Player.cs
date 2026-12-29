namespace Offichat.Domain.Entities;

/// <summary>The character that a user walks around the office with.</summary>
public class Player
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public User? User { get; set; }

    public required string DisplayName { get; set; }
    public required string JobTitle { get; set; }
    public required string StatusMessage { get; set; }

    /// <summary>Avatar choices, stored as JSON.</summary>
    public required string AppearanceData { get; set; }
}
