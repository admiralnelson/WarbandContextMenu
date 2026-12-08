using Xunit;

namespace WarbandContextMenu.Tests;

public class StallGuardTests
{
    private const float Smooth = 1f / 60f;

    private static void SmoothTicks(StallGuard guard, int count)
    {
        for (int i = 0; i < count; i++)
            guard.OnTick(Smooth, screenChanged: false);
    }

    [Fact]
    public void Allows_open_on_smooth_frames()
    {
        var guard = new StallGuard();
        SmoothTicks(guard, 3);
        Assert.True(guard.AllowsOpen);
    }

    [Theory]
    [InlineData(0.5f)]
    [InlineData(30f)]
    [InlineData(float.NaN)]
    public void Blocks_on_the_tick_after_a_stall_and_while_settling(float stalledFrame)
    {
        var guard = new StallGuard();
        guard.OnTick(stalledFrame, screenChanged: false);
        Assert.False(guard.AllowsOpen);

        SmoothTicks(guard, StallGuard.SettleTicks - 1);
        Assert.False(guard.AllowsOpen);

        SmoothTicks(guard, 1);
        Assert.True(guard.AllowsOpen);
    }

    [Fact]
    public void Frame_at_three_fps_or_faster_is_not_a_stall()
    {
        var guard = new StallGuard();
        guard.OnTick(0.3f, screenChanged: false);
        Assert.True(guard.AllowsOpen);
    }

    [Fact]
    public void Screen_change_blocks_even_on_a_smooth_frame()
    {
        var guard = new StallGuard();
        guard.OnTick(Smooth, screenChanged: true);
        Assert.False(guard.AllowsOpen);

        SmoothTicks(guard, StallGuard.SettleTicks);
        Assert.True(guard.AllowsOpen);
    }

    [Fact]
    public void A_second_stall_restarts_the_settle_period()
    {
        var guard = new StallGuard();
        guard.OnTick(1f, screenChanged: false);
        SmoothTicks(guard, StallGuard.SettleTicks - 1);
        guard.OnTick(1f, screenChanged: false);
        SmoothTicks(guard, StallGuard.SettleTicks - 1);
        Assert.False(guard.AllowsOpen);
    }
}
