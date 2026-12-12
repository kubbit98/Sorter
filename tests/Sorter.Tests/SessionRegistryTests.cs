using Sorter.Data;

namespace Sorter.Tests;

public class SessionRegistryTests
{
    private readonly SessionRegistry _registry = new();

    private void StartSession(string sessionId, int takenFiles)
    {
        _registry.Attach(sessionId);
        for (int i = 0; i < takenFiles; i++) _registry.RecordTakenFile(sessionId);
    }

    [Fact]
    public void OtherSessions_ExcludeTheAskingSession()
    {
        StartSession("a", 2);
        StartSession("b", 3);
        StartSession("c", 1);

        Assert.Equal(new OtherSessions(2, 4), _registry.GetOtherSessions("a"));
        Assert.Equal(new OtherSessions(3, 6), _registry.GetOtherSessions("unknown"));
    }

    [Fact]
    public void IdleSession_IsNotCounted()
    {
        StartSession("a", 1);
        _registry.Attach("idle");

        Assert.Equal(new OtherSessions(0, 0), _registry.GetOtherSessions("a"));
    }

    [Fact]
    public void ClosedSession_IsNotCounted()
    {
        StartSession("a", 1);
        StartSession("b", 2);

        _registry.Detach("b");

        Assert.Equal(new OtherSessions(0, 0), _registry.GetOtherSessions("a"));
    }

    [Fact]
    public void ReloadedSession_KeepsItsFiles()
    {
        StartSession("b", 2);

        _registry.Detach("b");
        _registry.Attach("b");

        Assert.Equal(new OtherSessions(1, 2), _registry.GetOtherSessions("a"));
    }

    [Fact]
    public void DuplicatedTab_KeepsTheSessionActiveUntilBothPagesClose()
    {
        StartSession("b", 1);
        _registry.Attach("b");

        _registry.Detach("b");
        Assert.Equal(new OtherSessions(1, 1), _registry.GetOtherSessions("a"));

        _registry.Detach("b");
        Assert.Equal(new OtherSessions(0, 0), _registry.GetOtherSessions("a"));
    }

    [Fact]
    public void ResetTakenFiles_ZeroesActiveSessionsAndForgetsClosedOnes()
    {
        StartSession("active", 2);
        StartSession("closed", 3);
        _registry.Detach("closed");

        _registry.ResetTakenFiles();
        Assert.Equal(new OtherSessions(0, 0), _registry.GetOtherSessions("a"));

        _registry.Attach("closed");
        _registry.RecordTakenFile("active");
        Assert.Equal(new OtherSessions(1, 1), _registry.GetOtherSessions("a"));
    }

    [Fact]
    public void Detach_OfUnknownSession_DoesNothing()
    {
        _registry.Detach("unknown");

        Assert.Equal(new OtherSessions(0, 0), _registry.GetOtherSessions("a"));
    }

    [Fact]
    public void EveryChange_RaisesChanged()
    {
        int changes = 0;
        _registry.Changed += () => changes++;

        _registry.Attach("a");
        _registry.RecordTakenFile("a");
        _registry.ResetTakenFiles();
        _registry.Detach("a");

        Assert.Equal(4, changes);
    }
}
