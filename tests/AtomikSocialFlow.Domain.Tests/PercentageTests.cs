namespace AtomikSocialFlow.Domain.Tests;

public sealed class PercentageTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(100)]
    [InlineData(50)]
    public void Constructor_ValueWithinRange_Accepted(int value)
    {
        var percentage = new Percentage(value);

        percentage.Value.ShouldBe(value);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(101)]
    public void Constructor_ValueOutOfRange_Throws(int value)
    {
        Should.Throw<ArgumentOutOfRangeException>(() => new Percentage(value));
    }

    [Fact]
    public void Equality_SameValue_AreEqual()
    {
        var a = new Percentage(30);
        var b = new Percentage(30);

        a.ShouldBe(b);
        (a == b).ShouldBeTrue();
    }

    [Fact]
    public void Equality_DifferentValue_AreNotEqual()
    {
        var a = new Percentage(30);
        var b = new Percentage(31);

        a.ShouldNotBe(b);
    }
}

public sealed class AudioMixTests
{
    [Fact]
    public void Default_Value_Is100OriginalAnd30Music()
    {
        var mix = AudioMix.Default;

        mix.OriginalVolume.Value.ShouldBe(100);
        mix.AddedMusicVolume.Value.ShouldBe(30);
    }

    [Fact]
    public void Constructor_ValidPercentages_StoresBoth()
    {
        var mix = new AudioMix(new Percentage(80), new Percentage(20));

        mix.OriginalVolume.Value.ShouldBe(80);
        mix.AddedMusicVolume.Value.ShouldBe(20);
    }

    [Fact]
    public void Equality_SameValues_AreEqual()
    {
        var a = new AudioMix(new Percentage(80), new Percentage(20));
        var b = new AudioMix(new Percentage(80), new Percentage(20));

        a.ShouldBe(b);
    }
}
