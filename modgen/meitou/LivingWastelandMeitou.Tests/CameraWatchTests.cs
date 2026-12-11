using System.Numerics;
using LivingWasteland.MeitouMod;
using Xunit;

public sealed class CameraWatchTests
{
    // play test cr (2026-12-09): one member in The Hub, one in Shark; "near you" listed the Border Zone while the camera was in Shark
    static readonly List<(float X, float Z)> Squad = [(0, 0), (90_000, 40_000)];

    [Fact]
    public void Near_you_measures_from_the_member_the_camera_is_on()
    {
        Assert.Equal([(90_000f, 40_000f)], CameraWatch.Focus(Squad, new Vector3(88_000, 500, 41_000)));
        Assert.Equal([(0f, 0f)], CameraWatch.Focus(Squad, new Vector3(-2_000, 0, 1_000)));
    }

    [Fact]
    public void Without_a_camera_every_member_counts()
    {
        Assert.Equal(Squad, CameraWatch.Focus(Squad, null));
        Assert.Empty(CameraWatch.Focus([], new Vector3(1, 2, 3)));
    }
}
