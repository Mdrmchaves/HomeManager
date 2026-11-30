using Microsoft.Extensions.Time.Testing;

namespace HomeManager.API.Tests.Infrastructure;

/// <summary>
/// <see cref="FakeTimeProvider"/> whose <see cref="SetUtcNow"/> may also move time BACKWARDS
/// (the stock one throws), so tests can jump to any date regardless of what the previous test did.
/// Always use the instance through this type (<c>api.Clock</c>) so the hiding <c>SetUtcNow</c> is the one called.
/// <c>Advance</c> keeps working as usual. Timers are not rebased by <c>SetUtcNow</c> (none are used by the API).
/// </summary>
public sealed class TestClock(DateTimeOffset start) : FakeTimeProvider(start)
{
    private TimeSpan m_offset = TimeSpan.Zero;

    public new void SetUtcNow(DateTimeOffset value) => m_offset = value - base.GetUtcNow();

    public override DateTimeOffset GetUtcNow() => base.GetUtcNow() + m_offset;

}
