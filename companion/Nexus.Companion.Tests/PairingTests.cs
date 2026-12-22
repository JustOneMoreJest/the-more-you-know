using Microsoft.Extensions.Time.Testing;
using Nexus.Companion;
using Xunit;

public class PairingTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "nexus-pair-" + Guid.NewGuid().ToString("N"));
    readonly FakeTimeProvider _time = new(DateTimeOffset.Parse("2026-01-01T00:00:00Z"));
    string StorePath => Path.Combine(_dir, "devices.json");

    DeviceStore NewStore() => new(StorePath, _time);
    public void Dispose() { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); }

    [Fact] public void Correct_code_pairs_once_and_secret_authenticates()
    {
        var store = NewStore(); var pm = new PairingManager(store, _time);
        var code = pm.Start();
        Assert.Matches(@"^\d{4}-\d{4}$", code);

        var (result, id, secret) = pm.Redeem(code, "Owner iPhone");
        Assert.Equal(PairResult.Success, result);
        Assert.NotNull(secret);
        Assert.Equal(id, store.Authenticate(secret)!.Id);

        Assert.Equal(PairResult.NoActiveCode, pm.Redeem(code, "Second").Result); // single use
        Assert.Single(store.List());
    }

    [Fact] public void Code_works_just_before_five_minutes_and_expires_at_five()
    {
        var pm = new PairingManager(NewStore(), _time);
        var code = pm.Start();
        _time.Advance(TimeSpan.FromMinutes(4.9));
        Assert.Equal(PairResult.Success, pm.Redeem(code, "x").Result);

        var code2 = pm.Start();
        _time.Advance(TimeSpan.FromMinutes(5));
        Assert.Equal(PairResult.Expired, pm.Redeem(code2, "x").Result);
    }

    [Fact] public void Five_wrong_guesses_cancel_the_code_even_if_the_right_one_follows()
    {
        var store = NewStore(); var pm = new PairingManager(store, _time);
        var code = pm.Start();
        var wrong = code == "0000-0000" ? "1111-1111" : "0000-0000";
        for (int i = 0; i < PairingManager.MaxWrongAttempts - 1; i++) Assert.Equal(PairResult.WrongCode, pm.Redeem(wrong, "x").Result);
        Assert.Equal(PairResult.TooManyAttempts, pm.Redeem(wrong, "x").Result);
        Assert.Equal(PairResult.NoActiveCode, pm.Redeem(code, "x").Result);
        Assert.Empty(store.List());
    }

    [Fact] public void Starting_a_new_code_cancels_the_old_one()
    {
        var pm = new PairingManager(NewStore(), _time);
        var old = pm.Start(); var fresh = pm.Start();
        if (old != fresh) Assert.Equal(PairResult.WrongCode, pm.Redeem(old, "x").Result);
        Assert.Equal(PairResult.Success, pm.Redeem(fresh, "x").Result);
    }

    [Fact] public void Revoked_and_unknown_secrets_are_rejected()
    {
        var store = NewStore();
        var (device, secret) = store.Add("Phone");
        Assert.NotNull(store.Authenticate(secret));
        Assert.True(store.Revoke(device.Id));
        Assert.Null(store.Authenticate(secret));
        Assert.False(store.Revoke(device.Id));
        Assert.Null(store.Authenticate("not-a-real-secret"));
        Assert.Null(store.Authenticate(null));
        Assert.Null(store.Authenticate(new string('a', 500)));
    }

    [Fact] public void Secret_is_not_stored_and_devices_survive_restart()
    {
        var store = NewStore();
        var (device, secret) = store.Add("Phone\u0007\nname-that-is-way-too-long-" + new string('x', 80));
        Assert.DoesNotContain(secret, File.ReadAllText(StorePath));
        Assert.True(device.Name.Length <= 40);
        Assert.DoesNotContain('\n', device.Name);

        var reloaded = NewStore();
        Assert.NotNull(reloaded.Authenticate(secret));
        Assert.NotNull(reloaded.List()[0].LastSeen);
    }
}
