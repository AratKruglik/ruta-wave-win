using RutaWave.AppSettings;
using RutaWave.Auth;
using RutaWave.Presentation.Account;
using Xunit;

namespace RutaWave.Presentation.Tests.Account;

public sealed class PreferencesChannelStoreTests
{
    [Fact]
    public void TheSelectedChannelSurvivesARelaunch()
    {
        InMemorySettingsStore settings = new();
        FakeSessionStore store = new() { Data = SessionCookies.Encode([.. Fakes.SessionCookieSet]) };
        AuthSession session = new(store, new FakeSessionCleaner(), new PreferencesChannelStore(new Preferences(settings)));
        session.SelectChannel(new SelectedChannel("123", "Канал"));

        AuthSession relaunched = new(store, new FakeSessionCleaner(), new PreferencesChannelStore(new Preferences(settings)));
        Assert.Equal(new SelectedChannel("123", "Канал"), relaunched.Channel);
        Assert.NotNull(settings.Get(AuthSession.ChannelKey));

        relaunched.SelectChannel(null);
        Assert.Null(settings.Get(AuthSession.ChannelKey));
    }
}
