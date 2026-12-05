using System.Text.Json;
using SynthesiaClone;

namespace Visualization_engine.Tests;

public sealed class Homr566IntegrationTests
{
    [Fact]
    public void EngineIdentityIsPinnedBesideHomr480()
    {
        Assert.Equal(6, (int)OmrEngine.Homr566);
        Assert.Equal(OmrEngine.Homr566, JsonSerializer.Deserialize<OmrEngine>("\"homr566\""));
        Assert.Equal("homr566", OmrPipeline.GetEngineName(OmrEngine.Homr566));
        Assert.Equal(OmrPipeline.Homr566EngineRevision, OmrPipeline.GetEngineRevision(OmrEngine.Homr566));
        Assert.Equal(OmrPipeline.Homr566ModelRevision, OmrPipeline.GetModelRevision(OmrEngine.Homr566));
        Assert.True(OmrPipeline.IsPinnedNative(OmrEngine.Homr566));
        Assert.True(OmrPipeline.SupportsTimingCorrection(OmrEngine.Homr566));
        Assert.True(OmrPipeline.SupportsSongPackage(OmrEngine.Homr566));
        Assert.True(OmrEngines.RunsOmr(OmrEngine.Homr566));
        Assert.NotEqual(OmrPipeline.GetProfileSha256(OmrEngine.Homr480), OmrPipeline.GetProfileSha256(OmrEngine.Homr566));
        // Adding 566 changed no pinned Bridge file, so the older engines keep their identities.
        Assert.Equal(5, (int)OmrEngine.Homr480);
        Assert.Equal(4, (int)OmrEngine.Homr465);
    }

    [Fact]
    public void Homr566IsTheDefaultAndHomr617TheOtherChoice()
    {
        Assert.Equal([OmrEngine.Homr566, OmrEngine.Homr617], OmrEngines.Offered);
        Assert.Equal(OmrEngine.Homr617, OmrEngines.ToOffered(OmrEngine.Homr617));
        Assert.Equal(OmrEngine.Homr566, OmrEngines.ToOffered(OmrEngine.Homr480));
        Assert.Equal(OmrEngine.Homr566, OmrEngines.ToOffered(OmrEngine.Homr465));
        Assert.Equal(OmrEngine.Homr617, OmrRecoveryPolicy.GetAlternateEngine(OmrEngine.Homr566));
        Assert.Equal("Retry HOMR 617", OmrRecoveryPolicy.GetAlternateLabel(OmrEngine.Homr566));
        Assert.Equal("Retry HOMR 566", OmrRecoveryPolicy.GetSameEngineLabel(OmrEngine.Homr566));
        Assert.Contains(OmrRecoveryAction.RetryWithHomr, OmrRecoveryPolicy.GetActions(OmrEngine.Homr566));
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("wrong", OmrPipeline.Homr566ProfileSha256)]
    [InlineData(OmrPipeline.Homr566ModelRevision, OmrPipeline.Homr480ProfileSha256)]
    public void MissingOrWrongIdentityIsRejected(string? model, string? profile)
    {
        Assert.Throws<OmrPipelineException>(() => OmrPipeline.ValidateResult(CreateResult(model, profile), OmrEngine.Homr566));
    }

    [Fact]
    public void AResultNamedForTheEngineThatCarriesItIsRejected()
    {
        // song_entry.py runs 566 on the bridge's 480 path and must put the name back.
        OmrResult carried = CreateResult(engine: OmrEngine.Homr480);
        Assert.Throws<OmrPipelineException>(() => OmrPipeline.ValidateResult(carried, OmrEngine.Homr566));
        OmrPipeline.ValidateResult(CreateResult(), OmrEngine.Homr566);
    }

    [Fact]
    public void CacheKeepsHomr566And480ApartAndListsThe566VersionFirst()
    {
        using TemporaryDirectory temporary = new();
        string source = temporary.CreateFile("score.png", "image");
        SongLoadResult latest = SongCache.LoadOrCreateDetailedForTesting(source, OmrEngine.Homr566, temporary.Path,
            (_, _, _) => CreateResult());
        SongLoadResult secondary = SongCache.LoadOrCreateDetailedForTesting(source, OmrEngine.Homr480, temporary.Path,
            (_, _, _) => CreateResult(OmrPipeline.Homr480ModelRevision, OmrPipeline.Homr480ProfileSha256, OmrEngine.Homr480));
        Assert.Contains(OmrPipeline.Homr566ProfileSha256, latest.ManifestRelativePath!);
        Assert.NotEqual(latest.ManifestRelativePath, secondary.ManifestRelativePath);
        Assert.True(SongCache.LoadOrCreateDetailedForTesting(source, OmrEngine.Homr566, temporary.Path,
            (_, _, _) => throw new InvalidOperationException("Unexpected recognition")).LoadedFromCache);
        Assert.Equal(new[] { OmrEngine.Homr566, OmrEngine.Homr480 },
            SongCache.GetCachedSongsForTesting(temporary.Path).Select(entry => entry.RecentSong.Engine));
    }

    private static OmrResult CreateResult(string? model = OmrPipeline.Homr566ModelRevision,
        string? profile = OmrPipeline.Homr566ProfileSha256, OmrEngine engine = OmrEngine.Homr566) => new()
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
