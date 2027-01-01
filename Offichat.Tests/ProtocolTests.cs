using System.Text;
using System.Text.Json;
using Offichat.Application.Accounts;
using Offichat.Application.Protocol;

namespace Offichat.Tests;

public class ProtocolTests
{
    private static ClientMessage? Parse(string json) => ProtocolJson.Deserialize(Encoding.UTF8.GetBytes(json));

    [Fact]
    public void The_type_may_come_last() => Assert.Equal(
        new SendChatMessage(ChatScope.Nearby, "selam"),
        Parse("""{"scope":"nearby","text":"selam","t":"chat"}"""));

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("""{"t":"nope"}""")]
    [InlineData("""{"t":"chat","scope":"nearby"}""")]
    [InlineData("""{"t":"chat","scope":"nearby","text":null}""")]
    [InlineData("""{"t":"chat","scope":7,"text":"hi"}""")]
    [InlineData("""{"t":"move","x":"NaN","y":0,"facing":"up","pose":"walk"}""")]
    public void Broken_messages_are_not_accepted(string json) => Assert.Null(Parse(json));

    [Theory]
    [InlineData("ali", true)]
    [InlineData("a.b_c-9", true)]
    [InlineData("al", false)]
    [InlineData("çağrı", false)]
    [InlineData("ali\n", false)]
    [InlineData("a name", false)]
    [InlineData("abcdefghijklmnopqrstu", false)]
    [InlineData(null, false)]
    public void Usernames(string? username, bool valid) =>
        Assert.Equal(valid, AccountRules.IsValidUsername(username));

    [Theory]
    [InlineData("1234567", false)]
    [InlineData("12345678", true)]
    [InlineData("ğğğğğğğğğğğğğğğğğğğğğğğğğğğğğğğğğğğğ", true)]
    [InlineData("ğğğğğğğğğğğğğğğğğğğğğğğğğğğğğğğğğğğğğ", false)]
    public void Passwords_are_measured_in_bytes_because_bcrypt_cuts_them_off(string password, bool valid) =>
        Assert.Equal(valid, AccountRules.IsValidPassword(password));

    [Fact]
    public void A_look_from_before_there_were_outfits_still_counts()
    {
        var look = JsonSerializer.Deserialize<Appearance>(
            """{"skin":1,"hairStyle":2,"hair":3,"shirt":4,"pants":5}""", ProtocolJson.Options)!;
        Assert.Equal(new Appearance(1, 2, 3, 4, 5, Outfit: 0, Accessory: 0), look);
        Assert.True(look.IsValid);
        Assert.False((look with { Outfit = Appearance.OutfitCount }).IsValid);
        Assert.False((look with { Accessory = -1 }).IsValid);
    }

    [Fact]
    public void Every_default_look_is_valid() =>
        Assert.All(Enumerable.Range(-500, 1000), seed => Assert.True(Appearance.DefaultFor(seed).IsValid));
}
