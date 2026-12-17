using NSubstitute;

namespace KRT.Tests.Application;

internal static class TimeProviderSubstitute
{
    // A substitute's timers never fire, so Task.Delay on it would never end: fire them at once.
    public static TimeProvider FireTimersAtOnce(this TimeProvider timeProvider)
    {
        timeProvider
            .CreateTimer(Arg.Any<TimerCallback>(), Arg.Any<object?>(), Arg.Any<TimeSpan>(), Arg.Any<TimeSpan>())
            .Returns(call =>
            {
                call.Arg<TimerCallback>()(call.ArgAt<object?>(1));

                return Substitute.For<ITimer>();
            });

        return timeProvider;
    }
}
