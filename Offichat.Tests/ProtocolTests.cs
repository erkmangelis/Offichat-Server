using System.Text;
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
    public void Every_default_look_is_valid() =>
        Assert.All(Enumerable.Range(-500, 1000), seed => Assert.True(Appearance.DefaultFor(seed).IsValid));
}
