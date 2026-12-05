using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SynthesiaClone;

[JsonConverter(typeof(JsonStringEnumConverter<OmrEngine>))]
public enum OmrEngine
{
    Homr,
    Zeus,
    MusicXml,
    DirectMidi,
    Homr465,
    Homr480,
    Homr566,
    Homr617
}

public static class OmrEngines
{
    /// <summary>
    /// The engines the home screen offers, the default first. HOMR 426 and Zeus were taken off it on
    /// 2026-10-20 at the user's request ("only 480 and 465 remains in the frontend"); they stay
    /// here so songs converted with them keep loading and the research tools keep running. HOMR 465
    /// joined them on 2026-11-14, when the user made HOMR 566 the default and 480 the secondary
    /// ("update the frontend so its 566 and 480"), and HOMR 480 on 2026-12-05, when HOMR 617 took
    /// its place ("add 617 as a new engine alongside 566 and 480 remove 480").
    /// </summary>
    public static readonly IReadOnlyList<OmrEngine> Offered = [OmrEngine.Homr566, OmrEngine.Homr617];

    /// <summary>The engine a stored choice converts with: an offered one as it is, anything else HOMR 566.</summary>
    public static OmrEngine ToOffered(OmrEngine engine) => engine == OmrEngine.Homr617 ? engine : OmrEngine.Homr566;

    /// <summary>
    /// Whether the cache playlist lists songs converted with this engine. HOMR 480's songs were taken
    /// off it on 2026-12-05 at the user's request ("delete the 480 from that playlist"), and the
    /// library was converted with HOMR 617 instead; their caches stay on disk and still load.
    /// </summary>
    public static bool ShownInPlaylist(OmrEngine engine) => engine != OmrEngine.Homr480;

    /// <summary>True for the engines that read a score image, as opposed to importing a file.</summary>
    public static bool RunsOmr(OmrEngine engine) =>
        engine is OmrEngine.Homr or OmrEngine.Zeus or OmrEngine.Homr465 or OmrEngine.Homr480 or OmrEngine.Homr566 or OmrEngine.Homr617;
}

public sealed class TempoChange
{
    [JsonPropertyName("start_beat")]
    public double StartBeat { get; init; }

    [JsonPropertyName("bpm")]
    public double Bpm { get; init; }
}

public sealed class MusicNote
{
    [JsonPropertyName("pitch")]
    public string Pitch { get; init; } = string.Empty;

    [JsonPropertyName("midi_pitch")]
    public int MidiPitch { get; init; }

    [JsonPropertyName("start_beat")]
    public double StartBeat { get; init; }

    [JsonPropertyName("duration_beats")]
    public double DurationBeats { get; init; }

    [JsonPropertyName("start_seconds")]
    public double StartSeconds { get; init; }

    [JsonPropertyName("duration_seconds")]
    public double DurationSeconds { get; init; }

    [JsonPropertyName("part_index")]
    public int PartIndex { get; init; }

    [JsonPropertyName("staff_index")]
    public int StaffIndex { get; init; }

    [JsonPropertyName("voice_identifier")]
    public string VoiceIdentifier { get; init; } = string.Empty;
}

public sealed class OmrResult
{
    [JsonPropertyName("model_revision")]
    public string? ModelRevision { get; init; }

    [JsonPropertyName("runtime_profile_sha256")]
    public string? RuntimeProfileSha256 { get; init; }

    [JsonPropertyName("schema_version")]
    public int SchemaVersion { get; init; }

    [JsonPropertyName("engine")]
    public OmrEngine Engine { get; init; }

    [JsonPropertyName("engine_revision")]
    public string EngineRevision { get; init; } = string.Empty;

    [JsonPropertyName("tempo_changes")]
    public List<TempoChange> TempoChanges { get; init; } = [];

    [JsonPropertyName("notes")]
    public List<MusicNote> Notes { get; init; } = [];
}

public class OmrPipelineException : Exception
{
    public OmrPipelineException(
        string message,
        string? errorCode = null,
        string? stage = null,
        int? exitCode = null,
        int? page = null,
        string? standardError = null)
        : base(message)
    {
        ErrorCode = errorCode;
        Stage = stage;
        ExitCode = exitCode;
        Page = page;
        StandardError = standardError ?? string.Empty;
    }

    public OmrPipelineException(
        string message,
        Exception innerException,
        string? errorCode = null,
        string? stage = null,
        int? exitCode = null,
        int? page = null,
        string? standardError = null)
        : base(message, innerException)
    {
        ErrorCode = errorCode;
        Stage = stage;
        ExitCode = exitCode;
        Page = page;
        StandardError = standardError ?? string.Empty;
    }

    public string? ErrorCode { get; }
    public string? Stage { get; }
    public int? ExitCode { get; }
    public int? Page { get; }
    public string StandardError { get; }
}

public static class OmrPipeline
{
    private const string ProgressPrefix = "SHEET2PLAY_PROGRESS:";
    public const int SchemaVersion = 2;
    public const string HomrEngineRevision = "homr-0.7.0.post38+457e7c6+pr146";
    public const string HomrModelRevision = "homr-default-models";
    public const string Homr465EngineRevision = "33baa326900faa12702df8c4bdcbea034a3d6a34";
    public const string Homr465ModelRevision = "465-597144cab54c8f6d0f6c9619df5c5312694eadd6-fp16";
    public const string Homr465ProfileSha256 = "c06852f3471e02fee5611f6e5919f1d6d3bde33d19304f683c048faed8fbbd9d";
    // HOMR 480 on upstream main is the default engine since 2026-10-19; 465 is the secondary.
    public const string Homr480EngineRevision = "ab369ac54277afab582afa4725441f7cbba76593";
    public const string Homr480ModelRevision = "480-5eed84636c96eca5ce6d8e2f62580b74e7ed85e8-fp16-encoder-fp32-decoder";
    public const string Homr480ProfileSha256 = "82dc0b0194215cfc89962d21dbfc8fb713b4c665775e50fd8292ecab225585d6";
    // HOMR 566 on upstream main with PR #224 is the default engine since 2026-11-14; 480 is the
    // secondary. The pinned bridge does not name it: song_entry.py runs it on the 480 path.
    public const string Homr566EngineRevision = "72fdfa85e59933abb84e5ac2815e5918b28c48d6-pr224-waitfit";
    public const string Homr566ModelRevision = "566-ccd1cb311c368b5711dd238d2464c615397a3f2b-fp16";
    public const string Homr566ProfileSha256 = "a9e58d7507d1d84ef8b8e1fef8d2690fe23e4dbfc8593bc208518ce7c110bd97";
    // HOMR 617 on upstream main with its digit reader and the waitfit exporter patch, offered beside
    // 566 since 2026-12-05. The song entry runs it on the 480 path too.
    public const string Homr617EngineRevision = "684dfba51cb2eecbabb17c57b4159525ac1f111f-waitfit";
    public const string Homr617ModelRevision = "617-b37c78a93962ecd3b4d64c17c1e4e9452e695497-fp16";
    public const string Homr617ProfileSha256 = "0ab6b2ec3d8f03ef29e87b8e5dcfebf80d430e6c764ed67426fc0c63b1e50fd8";
    public const string ZeusEngineRevision =
        "df0d842596ccd199882ff958e628d59327ca6cba";
    public const string ZeusModelRevision =
        "2024-02-12";
    public const string ZeusModelSha256 =
        "df0d842596ccd199882ff958e628d59327ca6cba";

    public const string TimingCorrectionScriptName = "timing_correction.py";
    // The song package entry (keeps the MusicXML a conversion reads) and the interpreter that
    // turns a package's MusicXML into the performance the app plays. Neither is a pinned file.
    public const string SongEntryScriptName = "song_entry.py";
    public const string SongModelScriptName = "song_model.py";

    private static readonly TimeSpan DefaultTimeout = TimeSpan.FromMinutes(30);
    private static readonly Lazy<string?> DefaultTimingCorrectionSha256 = new(() =>
        GetTimingCorrectionSha256(GetDefaultBridgeScriptPath()));
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Converters = { new JsonStringEnumConverter<OmrEngine>(JsonNamingPolicy.CamelCase) }
    };

    public static OmrResult Run(
        string inputPath,
        OmrEngine engine,
        string? bridgeScriptPath = null,
        string pythonExecutable = "python",
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default,
        IProgress<OmrProgress>? progress = null,
        bool timingCorrection = false,
        string? songOutputDirectory = null)
    {
        return RunAsync(
                inputPath,
                engine,
                bridgeScriptPath,
                pythonExecutable,
                timeout,
                cancellationToken,
                progress,
                timingCorrection,
                songOutputDirectory)
            .GetAwaiter()
            .GetResult();
    }

    /// <summary>
    /// Whether the timing correction applies: it re-lays HOMR's per-page MusicXML, so only the
    /// HOMR engines have anything for it to correct.
    /// </summary>
    public static bool SupportsTimingCorrection(OmrEngine engine) =>
        engine is OmrEngine.Homr or OmrEngine.Homr465 or OmrEngine.Homr480 or OmrEngine.Homr566 or OmrEngine.Homr617;

    /// <summary>
    /// The native HOMR engines whose runtime is pinned by a profile beside the bridge: every run
    /// checks the profile's hash, and their caches are named and validated by it.
    /// </summary>
    public static bool IsPinnedNative(OmrEngine engine) =>
        engine is OmrEngine.Homr465 or OmrEngine.Homr480 or OmrEngine.Homr566 or OmrEngine.Homr617;

    /// <summary>
    /// The engines whose conversions read MusicXML, so a song keeps that MusicXML and plays from
    /// it. Zeus produces notes directly and keeps the MIDI cache.
    /// </summary>
    public static bool SupportsSongPackage(OmrEngine engine) =>
        engine is OmrEngine.Homr or OmrEngine.Homr465 or OmrEngine.Homr480 or OmrEngine.Homr566 or OmrEngine.Homr617 or OmrEngine.MusicXml;

    /// <summary>The folder holding the shipped bridge and its sibling scripts.</summary>
    internal static string DefaultBridgeDirectory => Path.GetDirectoryName(GetDefaultBridgeScriptPath())!;

    public static string GetProfileSha256(OmrEngine engine) => engine switch
    {
        OmrEngine.Homr465 => Homr465ProfileSha256,
        OmrEngine.Homr480 => Homr480ProfileSha256,
        OmrEngine.Homr566 => Homr566ProfileSha256,
        OmrEngine.Homr617 => Homr617ProfileSha256,
        _ => throw new ArgumentOutOfRangeException(nameof(engine), engine, "Engine has no pinned runtime profile.")
    };

    private static string GetPinnedLabel(OmrEngine engine) => engine switch
    {
        OmrEngine.Homr617 => "HOMR 617",
        OmrEngine.Homr566 => "HOMR 566",
        OmrEngine.Homr480 => "HOMR 480",
        _ => "HOMR 465"
    };

    /// <summary>
    /// SHA-256 of the shipped timing correction beside the default bridge, or null when it is
    /// missing. Corrected caches are keyed by it, so a changed correction never reuses MIDI
    /// that an earlier version wrote.
    /// </summary>
    public static string? TimingCorrectionSha256 => DefaultTimingCorrectionSha256.Value;

    internal static string? GetTimingCorrectionSha256(string bridgeScriptPath)
    {
        string? directory = Path.GetDirectoryName(bridgeScriptPath);
        string scriptPath = Path.Combine(directory ?? "", TimingCorrectionScriptName);
        return directory is not null && File.Exists(scriptPath)
            ? Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(scriptPath)))
            : null;
    }

    public static async Task<OmrResult> RunAsync(
        string inputPath,
        OmrEngine engine,
        string? bridgeScriptPath = null,
        string pythonExecutable = "python",
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default,
        IProgress<OmrProgress>? progress = null,
        bool timingCorrection = false,
        string? songOutputDirectory = null)
    {
        if (!Enum.IsDefined(engine))
        {
            throw new ArgumentOutOfRangeException(nameof(engine), engine, "Unknown OMR engine.");
        }

        string validatedInputPath = ValidateFilePath(inputPath, "OMR input");
        string validatedBridgePath = ValidateFilePath(
            bridgeScriptPath ?? GetDefaultBridgeScriptPath(),
            "Python bridge script");

        if (string.IsNullOrWhiteSpace(pythonExecutable))
        {
            throw new ArgumentException("Python executable cannot be empty.", nameof(pythonExecutable));
        }

        TimeSpan effectiveTimeout = timeout ?? DefaultTimeout;
        if (effectiveTimeout <= TimeSpan.Zero && effectiveTimeout != Timeout.InfiniteTimeSpan)
        {
            throw new ArgumentOutOfRangeException(
                nameof(timeout),
                timeout,
                "Timeout must be positive or Timeout.InfiniteTimeSpan.");
        }

        bool useManagedEngineRuntime = bridgeScriptPath is null && pythonExecutable == "python";
        if (IsPinnedNative(engine) && useManagedEngineRuntime)
        {
            string profilePath = Path.Combine(Path.GetDirectoryName(validatedBridgePath)!,
                $"{GetEngineName(engine)}-profile.json");
            if (!File.Exists(profilePath) || Convert.ToHexStringLower(
                    System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(profilePath))) != GetProfileSha256(engine))
            {
                throw new OmrPipelineException($"The pinned {GetPinnedLabel(engine)} runtime profile is missing or changed.",
                    errorCode: "MODEL_INVALID", stage: "runtime_profile");
            }
        }
        string effectivePythonExecutable = useManagedEngineRuntime
            ? ResolveEnginePythonExecutable(validatedBridgePath, engine)
            : pythonExecutable;
        if (useManagedEngineRuntime && !File.Exists(effectivePythonExecutable))
        {
            throw new OmrPipelineException(
                $"The {GetEngineName(engine)} Python runtime was not found at " +
                $"'{effectivePythonExecutable}'. {GetRuntimeSetupInstruction(engine)}",
                errorCode: "RUNTIME_MISSING",
                stage: "runtime_start");
        }
        // The correction and the song package run the same bridge from their own entry scripts
        // beside it, so the interpreter and runtime checks above are those of the plain engine.
        // The song entry applies the correction itself when asked.
        string bridgeDirectory = Path.GetDirectoryName(validatedBridgePath)!;
        if (engine is OmrEngine.Homr566 or OmrEngine.Homr617 && songOutputDirectory is null)
        {
            // The pinned bridge does not know these engines; only the song entry can run them.
            throw new OmrPipelineException($"{GetPinnedLabel(engine)} converts through the song entry and needs a song package folder.");
        }
        List<string> entryArguments = [];
        string entryScriptPath;
        if (songOutputDirectory is not null && SupportsSongPackage(engine))
        {
            entryScriptPath = ValidateFilePath(Path.Combine(bridgeDirectory, SongEntryScriptName), "Song entry script");
            entryArguments.AddRange(["--song-output", Path.GetFullPath(songOutputDirectory)]);
            if (timingCorrection && SupportsTimingCorrection(engine))
            {
                entryArguments.Add("--timing-correction");
            }
        }
        else
        {
            entryScriptPath = timingCorrection && SupportsTimingCorrection(engine)
                ? ValidateFilePath(Path.Combine(bridgeDirectory, TimingCorrectionScriptName), "Timing correction script")
                : validatedBridgePath;
        }
        if (IsPinnedNative(engine) && useManagedEngineRuntime)
        {
            ReleaseAbandonedJobLock(GetNativeJobDirectory());
        }
        ProcessStartInfo startInfo = CreateStartInfo(
            effectivePythonExecutable,
            entryScriptPath,
            validatedInputPath,
            engine,
            entryArguments);

        using Process process = new() { StartInfo = startInfo };
        try
        {
            if (!process.Start())
            {
                throw new OmrPipelineException(
                    $"Failed to start Python executable '{effectivePythonExecutable}'.");
            }
            process.StandardInput.Close();
        }
        catch (Exception exception) when (exception is Win32Exception or InvalidOperationException)
        {
            throw new OmrPipelineException(
                $"Could not start Python executable '{effectivePythonExecutable}'. " +
                    GetRuntimeSetupInstruction(engine),
                exception,
                errorCode: "RUNTIME_MISSING",
                stage: "runtime_start");
        }

        Task<string> standardOutputTask = process.StandardOutput.ReadToEndAsync();
        Task<string> standardErrorTask = ConsumeStandardErrorAsync(
            process.StandardError,
            progress);

        using CancellationTokenSource? timeoutSource = CreateTimeoutSource(effectiveTimeout);
        using CancellationTokenSource linkedSource = timeoutSource is null
            ? CancellationTokenSource.CreateLinkedTokenSource(cancellationToken)
            : CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutSource.Token);

        try
        {
            await process.WaitForExitAsync(linkedSource.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            KillProcessTree(process);
            await WaitForTerminationAsync(process).ConfigureAwait(false);
            await Task.WhenAll(standardOutputTask, standardErrorTask).ConfigureAwait(false);

            if (timeoutSource?.IsCancellationRequested == true &&
                !cancellationToken.IsCancellationRequested)
            {
                throw new TimeoutException(
                    $"{engine} OMR processing exceeded the timeout of {effectiveTimeout}.");
            }

            throw;
        }

        string standardOutput = await standardOutputTask.ConfigureAwait(false);
        string standardError = await standardErrorTask.ConfigureAwait(false);
        if (process.ExitCode != 0)
        {
            StructuredBridgeError? bridgeError = ParseStructuredError(standardError);
            string failureMessage = bridgeError is null
                ? $"Python {engine} OMR bridge failed with exit code {process.ExitCode}." +
                  FormatStandardError(standardError)
                : FormatStructuredFailure(engine, process.ExitCode, bridgeError);
            throw new OmrPipelineException(
                failureMessage,
                errorCode: bridgeError?.Code,
                stage: bridgeError?.Stage,
                exitCode: process.ExitCode,
                page: bridgeError?.Page,
                standardError: standardError);
        }
        if (string.IsNullOrWhiteSpace(standardOutput))
        {
            throw new OmrPipelineException(
                $"Python {engine} OMR bridge returned no JSON." +
                FormatStandardError(standardError),
                standardError: standardError);
        }

        OmrResult result;
        try
        {
            result = JsonSerializer.Deserialize<OmrResult>(standardOutput, JsonOptions)
                ?? throw new JsonException("The JSON document contained null.");
        }
        catch (JsonException exception)
        {
            throw new OmrPipelineException(
                "Python OMR bridge returned invalid result JSON. " +
                $"Output: {Truncate(standardOutput, 2_000)}" +
                FormatStandardError(standardError),
                exception,
                standardError: standardError);
        }

        ValidateResult(result, engine);
        return result;
    }

    private static async Task<string> ConsumeStandardErrorAsync(
        StreamReader reader,
        IProgress<OmrProgress>? progress)
    {
        StringBuilder captured = new();
        while (await reader.ReadLineAsync().ConfigureAwait(false) is { } line)
        {
            captured.AppendLine(line);
            Console.Error.WriteLine(line);
            OmrProgress? update = ParseProgress(line);
            if (update is not null)
            {
                progress?.Report(update);
            }
        }
        return captured.ToString();
    }

    internal static OmrProgress? ParseProgress(string line)
    {
        if (!line.StartsWith(ProgressPrefix, StringComparison.Ordinal))
        {
            return null;
        }
        try
        {
            OmrProgress? progress = JsonSerializer.Deserialize<OmrProgress>(
                line[ProgressPrefix.Length..],
                JsonOptions);
            if (progress is null || progress.SchemaVersion != 1 ||
                string.IsNullOrWhiteSpace(progress.Stage) ||
                string.IsNullOrWhiteSpace(progress.Status) ||
                string.IsNullOrWhiteSpace(progress.Message))
            {
                return null;
            }
            return progress;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static string GetEngineRevision(OmrEngine engine) => engine switch
    {
        OmrEngine.Homr => HomrEngineRevision,
        OmrEngine.Homr465 => Homr465EngineRevision,
        OmrEngine.Homr480 => Homr480EngineRevision,
        OmrEngine.Homr566 => Homr566EngineRevision,
        OmrEngine.Homr617 => Homr617EngineRevision,
        OmrEngine.Zeus => ZeusEngineRevision,
        OmrEngine.MusicXml => "direct-xml",
        _ => throw new ArgumentOutOfRangeException(nameof(engine), engine, "Unknown OMR engine.")
    };

    public static string GetModelRevision(OmrEngine engine) => engine switch
    {
        OmrEngine.Homr => HomrModelRevision,
        OmrEngine.Homr465 => Homr465ModelRevision,
        OmrEngine.Homr480 => Homr480ModelRevision,
        OmrEngine.Homr566 => Homr566ModelRevision,
        OmrEngine.Homr617 => Homr617ModelRevision,
        OmrEngine.Zeus => ZeusModelRevision,
        OmrEngine.MusicXml => "none",
        _ => throw new ArgumentOutOfRangeException(nameof(engine), engine, "Unknown OMR engine.")
    };

    public static string GetEngineName(OmrEngine engine) => engine switch
    {
        OmrEngine.Homr => "homr",
        OmrEngine.Homr465 => "homr465",
        OmrEngine.Homr480 => "homr480",
        OmrEngine.Homr566 => "homr566",
        OmrEngine.Homr617 => "homr617",
        OmrEngine.Zeus => "zeus",
        OmrEngine.MusicXml => "musicxml",
        OmrEngine.DirectMidi => "directmidi",
        _ => throw new ArgumentOutOfRangeException(nameof(engine), engine, "Unknown OMR engine.")
    };

    public static string GetSettingsFingerprint(OmrEngine engine) => engine switch
    {
        OmrEngine.Homr => "cuda|CUDAExecutionProvider|homr-default-300-dpi|120",
        OmrEngine.Homr465 => "cuda|CUDAExecutionProvider|no-title-300-dpi|8:1|" + Homr465ProfileSha256,
        OmrEngine.Homr480 => "cuda|CUDAExecutionProvider|no-title-300-dpi|8:1|" + Homr480ProfileSha256,
        OmrEngine.Homr566 => "cuda|CUDAExecutionProvider|no-title-300-dpi|8:1|" + Homr566ProfileSha256,
        OmrEngine.Homr617 => "cuda|CUDAExecutionProvider|no-title-300-dpi|8:1|" + Homr617ProfileSha256,
        OmrEngine.Zeus =>
            "cuda|1485x1050|300dpi|beam3-then-grammar1|max2048|numeric-tempo-or-120",
        OmrEngine.MusicXml => "musicxml-native-120",
        OmrEngine.DirectMidi => "direct-midi-playback",
        _ => throw new ArgumentOutOfRangeException(nameof(engine), engine, "Unknown OMR engine.")
    };

    private static ProcessStartInfo CreateStartInfo(
        string pythonExecutable,
        string bridgeScriptPath,
        string inputPath,
        OmrEngine engine,
        IReadOnlyList<string>? entryArguments = null)
    {
        ProcessStartInfo startInfo = new()
        {
            FileName = pythonExecutable,
            WorkingDirectory = Path.GetDirectoryName(bridgeScriptPath)
                ?? throw new InvalidOperationException("Bridge script has no parent directory."),
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        startInfo.ArgumentList.Add(bridgeScriptPath);
        foreach (string argument in entryArguments ?? [])
        {
            startInfo.ArgumentList.Add(argument);
        }
        startInfo.ArgumentList.Add("--engine");
        startInfo.ArgumentList.Add(GetEngineName(engine));
        startInfo.ArgumentList.Add(inputPath);
        startInfo.Environment["PYTHONUNBUFFERED"] = "1";
        return startInfo;
    }

    private static string GetDefaultBridgeScriptPath()
    {
        return Path.Combine(AppContext.BaseDirectory, "Bridge", "bridge.py");
    }

    internal static string ResolveEnginePythonExecutable(
        string bridgeScriptPath,
        OmrEngine engine)
    {
        string bridgeDirectory = Path.GetDirectoryName(bridgeScriptPath)
            ?? throw new InvalidOperationException("Bridge script has no parent directory.");
        DirectoryInfo? directory = new(bridgeDirectory);
        while (directory is not null)
        {
            string candidate = engine switch
            {
                OmrEngine.Homr or OmrEngine.Homr465 or OmrEngine.Homr480 or OmrEngine.Homr566 or OmrEngine.Homr617 or OmrEngine.MusicXml => Path.Combine(
                    directory.FullName,
                    "Bridge",
                    ".venv-homr-gpu",
                    "Scripts",
                    "python.exe"),
                OmrEngine.Zeus => Path.Combine(
                    directory.FullName,
                    "Research",
                    "omr",
                    ".venv",
                    "Scripts",
                    "python.exe"),
                _ => throw new ArgumentOutOfRangeException(
                    nameof(engine), engine, "Unknown OMR engine.")
            };
            if (File.Exists(candidate))
            {
                return candidate;
            }

            if (engine is OmrEngine.Homr or OmrEngine.Homr465 or OmrEngine.Homr480 or OmrEngine.Homr566 or OmrEngine.Homr617 or OmrEngine.MusicXml)
            {
                string directCandidate = Path.Combine(
                    directory.FullName,
                    ".venv-homr-gpu",
                    "Scripts",
                    "python.exe");
                if (File.Exists(directCandidate))
                {
                    return directCandidate;
                }
            }
            directory = directory.Parent;
        }

        return engine switch
        {
            OmrEngine.Homr or OmrEngine.Homr465 or OmrEngine.Homr480 or OmrEngine.Homr566 or OmrEngine.Homr617 or OmrEngine.MusicXml => Path.Combine(
                bridgeDirectory, ".venv-homr-gpu", "Scripts", "python.exe"),
            OmrEngine.Zeus => Path.GetFullPath(Path.Combine(
                bridgeDirectory,
                "..",
                "Research",
                "omr",
                ".venv",
                "Scripts",
                "python.exe")),
            _ => throw new ArgumentOutOfRangeException(
                nameof(engine), engine, "Unknown OMR engine.")
        };
    }

    internal static string GetRuntimeSetupInstruction(OmrEngine engine) => engine switch
    {
        OmrEngine.Homr => "Run Bridge/setup_gpu.ps1 first.",
        OmrEngine.Homr465 => "Provision the pinned runtime with Bridge/setup_homr465.py after Bridge/setup_gpu.ps1.",
        OmrEngine.Homr480 => "Provision the pinned runtime with Research/omr/homr480_provision.py after Bridge/setup_gpu.ps1.",
        OmrEngine.Homr566 => "Provision the pinned runtime with Research/omr/homr566_provision.py after Bridge/setup_gpu.ps1.",
        OmrEngine.Homr617 => "Provision the pinned runtime with Research/omr/homr617_provision.py after Bridge/setup_gpu.ps1.",
        OmrEngine.MusicXml => "Run Bridge/setup_gpu.ps1 first.",
        OmrEngine.Zeus =>
            "Run Research/omr/setup_research.ps1 -Profile Inference first.",
        _ => throw new ArgumentOutOfRangeException(nameof(engine), engine, "Unknown OMR engine.")
    };

    private static StructuredBridgeError? ParseStructuredError(string standardError)
    {
        const string prefix = "SHEET2PLAY_ERROR:";
        foreach (string line in standardError.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries).Reverse())
        {
            int prefixIndex = line.IndexOf(prefix, StringComparison.Ordinal);
            if (prefixIndex < 0)
            {
                continue;
            }
            try
            {
                return JsonSerializer.Deserialize<StructuredBridgeError>(
                    line[(prefixIndex + prefix.Length)..],
                    JsonOptions);
            }
            catch (JsonException)
            {
                return null;
            }
        }
        return null;
    }

    private static string FormatStructuredFailure(
        OmrEngine engine,
        int exitCode,
        StructuredBridgeError error)
    {
        string code = string.IsNullOrWhiteSpace(error.Code) ? "UNKNOWN" : error.Code;
        string stage = string.IsNullOrWhiteSpace(error.Stage) ? "unknown" : error.Stage;
        string page = error.Page is null ? string.Empty : $", page {error.Page}";
        string detail = string.IsNullOrWhiteSpace(error.Message)
            ? "The bridge did not provide an error message."
            : error.Message;
        return $"{engine} OMR failed [{code}] at {stage}{page} " +
               $"(exit code {exitCode}): {detail}";
    }

    private static string ValidateFilePath(string path, string description)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new ArgumentException($"{description} path cannot be empty.", nameof(path));
        }

        string fullPath;
        try
        {
            fullPath = Path.GetFullPath(path);
        }
        catch (Exception exception) when (
            exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            throw new ArgumentException(
                $"{description} path is invalid: {path}", nameof(path), exception);
        }

        if (!File.Exists(fullPath))
        {
            throw new FileNotFoundException($"{description} file was not found.", fullPath);
        }
        return fullPath;
    }

    private static CancellationTokenSource? CreateTimeoutSource(TimeSpan timeout)
    {
        if (timeout == Timeout.InfiniteTimeSpan)
        {
            return null;
        }
        CancellationTokenSource source = new();
        source.CancelAfter(timeout);
        return source;
    }

    private static void KillProcessTree(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch (InvalidOperationException)
        {
        }
        catch (Win32Exception)
        {
        }
    }

    /// <summary>
    /// The library's folder for native job receipts and the bridge's one-job lock, found the way
    /// bridge.py finds it: SHEET2PLAY_HOME, else %LOCALAPPDATA%\Sheet2Play.
    /// </summary>
    internal static string GetNativeJobDirectory()
    {
        string? home = Environment.GetEnvironmentVariable("SHEET2PLAY_HOME");
        return Path.Combine(
            string.IsNullOrEmpty(home)
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Sheet2Play")
                : home,
            "omr-jobs");
    }

    /// <summary>
    /// Removes the bridge's job lock when the supervisor that took it is gone without releasing
    /// it. Cancelling a conversion, or closing the app during one, kills the bridge's process tree
    /// before its cleanup runs, and every later conversion would then stop on the lock. A dead
    /// supervisor leaves no OMR work behind: its worker starts only on a message sent after it
    /// joins a Windows job that closes with the supervisor. A lock kept after the supervisor wrote
    /// result.json is deliberate, and one that cannot be read names no owner; both stay.
    /// Lives here rather than in the bridge because the native profiles pin the bridge's files.
    /// </summary>
    internal static bool ReleaseAbandonedJobLock(string jobDirectory)
    {
        string lockPath = Path.Combine(jobDirectory, ".worker.lock");
        string text;
        int ownerId;
        DateTime lockedUtc;
        try
        {
            text = File.ReadAllText(lockPath);
            using JsonDocument owner = JsonDocument.Parse(text);
            ownerId = owner.RootElement.GetProperty("supervisor_pid").GetInt32();
            string output = owner.RootElement.GetProperty("output").GetString() ?? "";
            if (output.Length == 0 || File.Exists(Path.Combine(output, "result.json")))
            {
                return false;
            }
            lockedUtc = File.GetLastWriteTimeUtc(lockPath);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or
            JsonException or KeyNotFoundException or InvalidOperationException or FormatException or ArgumentException)
        {
            return false;
        }
        if (IsRunningSince(ownerId, lockedUtc))
        {
            return false;
        }

        string releasedPath = $"{lockPath}.{ownerId}.{Environment.ProcessId}.released";
        try
        {
            File.Move(lockPath, releasedPath);
            if (File.ReadAllText(releasedPath) != text)
            {
                // Another conversion released this lock and took a new one between the read and the move.
                File.Move(releasedPath, lockPath);
                return false;
            }
            File.Delete(releasedPath);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
        Console.Error.WriteLine($"[OMR] Released the job lock left by stopped bridge process {ownerId}.");
        return true;
    }

    // Whether the process still runs and is the one that took the lock, rather than a later process
    // that reused its id. One that cannot be inspected counts as the owner.
    private static bool IsRunningSince(int processId, DateTime lockedUtc)
    {
        try
        {
            using Process process = Process.GetProcessById(processId);
            return process.StartTime.ToUniversalTime() <= lockedUtc;
        }
        catch (ArgumentException)
        {
            return false;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
        catch (Win32Exception)
        {
            return true;
        }
    }

    private static async Task WaitForTerminationAsync(Process process)
    {
        try
        {
            await process.WaitForExitAsync().ConfigureAwait(false);
        }
        catch (InvalidOperationException)
        {
        }
    }

    internal static void ValidateResult(OmrResult result, OmrEngine requestedEngine)
    {
        if (result.SchemaVersion != SchemaVersion)
        {
            throw new OmrPipelineException(
                $"Unsupported bridge schema {result.SchemaVersion}; expected {SchemaVersion}.");
        }
        if (result.Engine != requestedEngine)
        {
            throw new OmrPipelineException(
                $"Bridge returned engine {result.Engine} after {requestedEngine} was requested.");
        }
        if (IsPinnedNative(requestedEngine) &&
            (result.ModelRevision != GetModelRevision(requestedEngine) ||
             result.RuntimeProfileSha256 != GetProfileSha256(requestedEngine)))
        {
            throw new OmrPipelineException($"{GetPinnedLabel(requestedEngine)} result model/profile identity is missing or changed.",
                errorCode: "MODEL_INVALID", stage: "runtime_profile");
        }

        string expectedRevision = GetEngineRevision(requestedEngine);
        if (!string.Equals(result.EngineRevision, expectedRevision, StringComparison.Ordinal))
        {
            throw new OmrPipelineException(
                $"Bridge engine revision '{result.EngineRevision}' does not match " +
                $"expected revision '{expectedRevision}'.");
        }
        if (result.TempoChanges.Count == 0)
        {
            throw new OmrPipelineException("Bridge result contains no tempo map.");
        }

        double previousBeat = -1;
        for (int index = 0; index < result.TempoChanges.Count; index++)
        {
            TempoChange change = result.TempoChanges[index]
                ?? throw new OmrPipelineException($"Tempo change at index {index} is null.");
            if (!double.IsFinite(change.StartBeat) || change.StartBeat < 0 ||
                change.StartBeat < previousBeat)
            {
                throw new OmrPipelineException(
                    $"Tempo change at index {index} has invalid start_beat {change.StartBeat}.");
            }
            if (!double.IsFinite(change.Bpm) || change.Bpm <= 0)
            {
                throw new OmrPipelineException(
                    $"Tempo change at index {index} has invalid BPM {change.Bpm}.");
            }
            previousBeat = change.StartBeat;
        }
        if (Math.Abs(result.TempoChanges[0].StartBeat) > 1e-9)
        {
            throw new OmrPipelineException("Tempo map must start at beat zero.");
        }
        if (result.Notes.Count == 0)
        {
            throw new OmrPipelineException("Bridge result contains no notes.");
        }

        for (int index = 0; index < result.Notes.Count; index++)
        {
            MusicNote note = result.Notes[index]
                ?? throw new OmrPipelineException($"JSON note at index {index} is null.");
            if (string.IsNullOrWhiteSpace(note.Pitch))
            {
                throw new OmrPipelineException($"JSON note at index {index} has no pitch.");
            }
            if (note.MidiPitch is < 0 or > 127)
            {
                throw new OmrPipelineException(
                    $"JSON note at index {index} has invalid MIDI pitch {note.MidiPitch}.");
            }
            ValidateNonNegative(note.StartBeat, "start_beat", index);
            ValidatePositive(note.DurationBeats, "duration_beats", index);
            ValidateNonNegative(note.StartSeconds, "start_seconds", index);
            ValidatePositive(note.DurationSeconds, "duration_seconds", index);
            if (note.PartIndex < 0 || note.StaffIndex < 0)
            {
                throw new OmrPipelineException(
                    $"JSON note at index {index} has a negative part or staff index.");
            }
            if (string.IsNullOrWhiteSpace(note.VoiceIdentifier))
            {
                throw new OmrPipelineException(
                    $"JSON note at index {index} has no voice identifier.");
            }
        }
    }

    private static void ValidateNonNegative(double value, string name, int index)
    {
        if (!double.IsFinite(value) || value < 0)
        {
            throw new OmrPipelineException(
                $"JSON note at index {index} has invalid {name} {value}.");
        }
    }

    private static void ValidatePositive(double value, string name, int index)
    {
        if (!double.IsFinite(value) || value <= 0)
        {
            throw new OmrPipelineException(
                $"JSON note at index {index} has invalid {name} {value}; expected a positive value.");
        }
    }

    private static string FormatStandardError(string standardError)
    {
        return string.IsNullOrWhiteSpace(standardError)
            ? string.Empty
            : $" stderr: {Truncate(standardError.Trim(), 8_000)}";
    }

    private static string Truncate(string value, int maximumLength)
    {
        return value.Length <= maximumLength
            ? value
            : $"{value[..maximumLength]} [truncated]";
    }

    private sealed class StructuredBridgeError
    {
        [JsonPropertyName("code")]
        public string? Code { get; init; }

        [JsonPropertyName("stage")]
        public string? Stage { get; init; }

        [JsonPropertyName("message")]
        public string? Message { get; init; }

        [JsonPropertyName("page")]
        public int? Page { get; init; }
    }
}
