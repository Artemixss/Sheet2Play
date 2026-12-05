using System.Text.Json;
using SynthesiaClone;

namespace Visualization_engine.Tests;

public sealed class Homr617IntegrationTests
{
    [Fact]
    public void EngineIdentityIsPinnedBesideHomr566()
    {
        Assert.Equal(7, (int)OmrEngine.Homr617);
        Assert.Equal(OmrEngine.Homr617, JsonSerializer.Deserialize<OmrEngine>("\"homr617\""));
        Assert.Equal("homr617", OmrPipeline.GetEngineName(OmrEngine.Homr617));
        Assert.Equal(OmrPipeline.Homr617EngineRevision, OmrPipeline.GetEngineRevision(OmrEngine.Homr617));
        Assert.Equal(OmrPipeline.Homr617ModelRevision, OmrPipeline.GetModelRevision(OmrEngine.Homr617));
        Assert.True(OmrPipeline.IsPinnedNative(OmrEngine.Homr617));
        Assert.True(OmrPipeline.SupportsTimingCorrection(OmrEngine.Homr617));
        Assert.True(OmrPipeline.SupportsSongPackage(OmrEngine.Homr617));
        Assert.True(OmrEngines.RunsOmr(OmrEngine.Homr617));
        Assert.NotEqual(OmrPipeline.GetProfileSha256(OmrEngine.Homr566), OmrPipeline.GetProfileSha256(OmrEngine.Homr617));
        // Adding 617 changed no pinned Bridge file, so the older engines keep their identities.
        Assert.Equal(6, (int)OmrEngine.Homr566);
        Assert.Equal(5, (int)OmrEngine.Homr480);
        Assert.Equal(4, (int)OmrEngine.Homr465);
    }

    [Fact]
    public void Homr617FallsBackToTheDefaultHomr566()
    {
        Assert.Contains(OmrRecoveryAction.RetryWithHomr, OmrRecoveryPolicy.GetActions(OmrEngine.Homr617));
        Assert.Equal(OmrEngine.Homr566, OmrRecoveryPolicy.GetAlternateEngine(OmrEngine.Homr617));
        Assert.Equal("Retry HOMR 566", OmrRecoveryPolicy.GetAlternateLabel(OmrEngine.Homr617));
        Assert.Equal("Retry HOMR 617", OmrRecoveryPolicy.GetSameEngineLabel(OmrEngine.Homr617));
    }

    [Fact]
    public void ThePlaylistListsEveryEngineButHomr480()
    {
        Assert.False(OmrEngines.ShownInPlaylist(OmrEngine.Homr480));
        Assert.True(OmrEngines.ShownInPlaylist(OmrEngine.Homr566));
        Assert.True(OmrEngines.ShownInPlaylist(OmrEngine.Homr617));
        Assert.True(OmrEngines.ShownInPlaylist(OmrEngine.Homr465));
        Assert.True(OmrEngines.ShownInPlaylist(OmrEngine.MusicXml));
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("wrong", OmrPipeline.Homr617ProfileSha256)]
    [InlineData(OmrPipeline.Homr617ModelRevision, OmrPipeline.Homr566ProfileSha256)]
    [InlineData(OmrPipeline.Homr566ModelRevision, OmrPipeline.Homr617ProfileSha256)]
    public void MissingOrWrongIdentityIsRejected(string? model, string? profile)
    {
        Assert.Throws<OmrPipelineException>(() => OmrPipeline.ValidateResult(CreateResult(model, profile), OmrEngine.Homr617));
    }

    [Fact]
    public void AResultNamedForTheEngineThatCarriesItIsRejected()
    {
        // song_entry.py runs 617 on the bridge's 480 path and must put the name back.
        OmrResult carried = CreateResult(engine: OmrEngine.Homr480);
        Assert.Throws<OmrPipelineException>(() => OmrPipeline.ValidateResult(carried, OmrEngine.Homr617));
        OmrPipeline.ValidateResult(CreateResult(), OmrEngine.Homr617);
    }

    [Fact]
    public void CacheKeepsHomr617And566ApartAndListsThe566VersionFirst()
    {
        using TemporaryDirectory temporary = new();
        string source = temporary.CreateFile("score.png", "image");
        SongLoadResult other = SongCache.LoadOrCreateDetailedForTesting(source, OmrEngine.Homr617, temporary.Path,
            (_, _, _) => CreateResult());
        SongLoadResult main = SongCache.LoadOrCreateDetailedForTesting(source, OmrEngine.Homr566, temporary.Path,
            (_, _, _) => CreateResult(OmrPipeline.Homr566ModelRevision, OmrPipeline.Homr566ProfileSha256, OmrEngine.Homr566));
        Assert.Contains(OmrPipeline.Homr617ProfileSha256, other.ManifestRelativePath!);
        Assert.NotEqual(other.ManifestRelativePath, main.ManifestRelativePath);
        Assert.True(SongCache.LoadOrCreateDetailedForTesting(source, OmrEngine.Homr617, temporary.Path,
            (_, _, _) => throw new InvalidOperationException("Unexpected recognition")).LoadedFromCache);
        Assert.Equal(new[] { OmrEngine.Homr566, OmrEngine.Homr617 },
            SongCache.GetCachedSongsForTesting(temporary.Path).Select(entry => entry.RecentSong.Engine));
    }

    private static OmrResult CreateResult(string? model = OmrPipeline.Homr617ModelRevision,
        string? profile = OmrPipeline.Homr617ProfileSha256, OmrEngine engine = OmrEngine.Homr617) => new()
    {
        SchemaVersion = 2,
        Engine = engine,
        EngineRevision = OmrPipeline.GetEngineRevision(engine),
        ModelRevision = model,
        RuntimeProfileSha256 = profile,
        TempoChanges = [new TempoChange { StartBeat = 0, Bpm = 120 }],
        Notes = [new MusicNote { Pitch = "C4", MidiPitch = 60, StartBeat = 0, DurationBeats = 1,
            StartSeconds = 0, DurationSeconds = 0.5, PartIndex = 0, StaffIndex = 0, VoiceIdentifier = "1" }]
    };
}
