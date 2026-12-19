using StreakUp.Core.Auth;

namespace StreakUp.Core.Tests;

public class LoopbackAuthTests
{
    private const string Success = "<p>signed in</p>";
    private const string Failure = "<p>failed</p>";

    [Fact]
    public void Pkce_challenge_matches_the_rfc_7636_example() =>
        Assert.Equal("E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM", Pkce.Challenge("dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk"));

    [Fact]
    public async Task Returns_the_code_from_the_browser_redirect()
    {
        using var receiver = new LoopbackReceiver();
        using var http = new HttpClient();
        var ct = TestContext.Current.CancellationToken;

        var waiting = receiver.WaitForCodeAsync("s1", Success, Failure, ct);
        var favicon = await http.GetAsync($"{receiver.RedirectUri}favicon.ico", ct);
        var page = await http.GetStringAsync($"{receiver.RedirectUri}?state=s1&code=4%2F0Ab-c%2Bd&scope=email", ct);

        Assert.Equal(System.Net.HttpStatusCode.NotFound, favicon.StatusCode);
        Assert.Equal(Success, page);
        Assert.Equal("4/0Ab-c+d", await waiting);
    }

    [Fact]
    public async Task Rejects_a_redirect_for_a_different_sign_in()
    {
        using var receiver = new LoopbackReceiver();
        using var http = new HttpClient();
        var ct = TestContext.Current.CancellationToken;

        var waiting = receiver.WaitForCodeAsync("expected", Success, Failure, ct);
        await http.GetAsync($"{receiver.RedirectUri}?state=other&code=abc", ct);

        var ex = await Assert.ThrowsAsync<AuthorizationException>(() => waiting);
        Assert.False(ex.Cancelled);
    }

    [Fact]
    public async Task Treats_access_denied_as_the_user_cancelling()
    {
        using var receiver = new LoopbackReceiver();
        using var http = new HttpClient();
        var ct = TestContext.Current.CancellationToken;

        var waiting = receiver.WaitForCodeAsync("s1", Success, Failure, ct);
        var page = await http.GetStringAsync($"{receiver.RedirectUri}?state=s1&error=access_denied", ct);

        Assert.Equal(Failure, page);
        Assert.True((await Assert.ThrowsAsync<AuthorizationException>(() => waiting)).Cancelled);
    }
}
