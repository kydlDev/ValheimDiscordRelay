// ClientCaptureService.cs - GPU-side capture pipeline for the rolling death-video / boss-video frame buffer. ...

using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Threading;
using BepInEx;
using KydlCore.Common;
using UnityEngine;
using ValheimDiscordRelay.Bootstrap;
using ValheimDiscordRelay.Configuration;
using ValheimDiscordRelay.Core;
using ValheimDiscordRelay.Features.Clips.Domain;
using ValheimDiscordRelay.Features.PlayerDeaths.Infrastructure;
using ValheimDiscordRelay.Features.Screenshots.Infrastructure;
using Object = UnityEngine.Object;

namespace ValheimDiscordRelay.Shared.Capture;

[SuppressMessage("Major Code Smell", "S6566:Use \"DateTimeOffset\" instead of \"DateTime\"",
    Justification =
        "Wall-clock time of the running game and the report schedule; a time-provider abstraction changes no " +
        "behavior and is listed in ALL_MODS_PLAN_1.2.4.md for a later refactor")]
[SuppressMessage("Major Code Smell", "S6354:Use a testable date/time provider",
    Justification =
        "Wall-clock time of the running game and the report schedule; a time-provider abstraction changes no " +
        "behavior and is listed in ALL_MODS_PLAN_1.2.4.md for a later refactor")]
[SuppressMessage("Major Code Smell", "S4487:Unread \"private\" fields should be removed",
    Justification =
        "Shape fixed by the game, Harmony or the bundled ConfigSync library (hooks found by reflection, fields " +
        "assigned at Bind, network and Uri handling kept as written); changing it risks the network handshake. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md")]
[SuppressMessage("Major Code Smell", "S4055:Literals should not be passed as localized parameters",
    Justification =
        "Log and diagnostic text for the mod log, not player-facing text: everything the player reads goes through " +
        "KydlCore Loc (checked by the text-check gate)")]
[SuppressMessage("Major Code Smell", "S3776:Cognitive Complexity of methods should not be too high",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell", "S1541:Methods and properties should not be too complex",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell", "S138:Functions should not have too many lines of code",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
[SuppressMessage("Major Code Smell",
    "S134:Control flow statements \"if\", \"for\", \"while\", \"switch\" and \"try\" should not be nested too deeply",
    Justification =
        "Legacy relay code written for readability as one flow; verified by the unit, integration and TestLab tests. " +
        "Listed in ALL_MODS_PLAN_1.2.4.md for a later verified refactor")]
internal sealed partial class ClientCaptureService : IDisposable
{
    private const float CleanupIntervalSeconds = 300f;
    private const float RepeatDeathMessageWindowSeconds = 30f;
    private readonly MonoBehaviour _host;
    private readonly CaptureScheduler _rollingScheduler = new();
    private readonly object _sync = new();

    /// <summary>
    ///     GPU-side capture pipeline for the rolling death-video / boss-video frame buffer. Manual screenshots use
    ///     their own instance (_screenshotPipeline, see ClientCaptureService.Screenshot.cs) so the two never share
    ///     textures.
    /// </summary>
    private ScreenCapturePipeline _capturePipeline;

    private volatile bool _cleanupInProgress;

    /// <summary>
    ///     0 until the Discord message for the current death has been handed over (video upload succeeded, or a
    ///     text-only message was sent); then 1. Claimed with Interlocked so the worker thread and the quit handler
    ///     never both send it.
    /// </summary>
    private int _deathDelivery;

    private bool _deathEventHandledForCurrentPlayer;
    private string _deathMessage;
    private string _deathPlayer;

    /// <summary>
    ///     True while the death clip is being staged/encoded/uploaded on a worker thread. Has no effect on the rolling
    ///     frame buffer; it only stops a second death from starting a second video at the same time.
    /// </summary>
    private volatile bool _deathProcessing;

    /// <summary>
    ///     The death-cause line in its raw Discord form (not code-block wrapped), for building the quit message.
    /// </summary>
    private string _deathQuote;

    /// <summary>
    ///     True from the moment of death until the post-death window has elapsed (frames must not be pruned).
    /// </summary>
    private volatile bool _deathRecording;

    private float _deathTime;
    private string _encodingRootDirectory;

    /// <summary>
    ///     Legacy per-frame JPEG directory, still swept by CleanupOldFiles for old leftovers.
    /// </summary>
    private string _frameDirectory;

    private int _frameEncodeHeight;

    /// <summary>
    ///     Reused, persistent encode target for rolling death-video frames.
    /// </summary>
    private Texture2D _frameEncodeTexture;

    private int _frameEncodeWidth;
    private bool _haveKnownLocalPlayer;

    /// <summary>Snapshot of the last creature/player that damaged the local player (captured at hit time).</summary>
    private AttackerInfo _lastAttacker;

    private float _lastDeathEventTime = -99999f;

    private Player _lastKnownLocalPlayer;
    private string _lastKnownPlayerName = "Valheim Player";
    private HitData _lastLocalPlayerHit;
    private float _lastLocalPlayerHitTime = -99999f;

    /// <summary>
    ///     Next Time.unscaledTime at which a background CleanupOldFiles scan may start.
    /// </summary>
    private float _nextCleanupCheckTime;

    /// <summary>Frame in which health first read zero without Player.OnDeath having fired yet; -1 if none.</summary>
    private int _pendingDeathFrame = -1;

    /// <summary>Latched by OnApplicationQuitting; worker threads poll it to stop encoding/uploading at once.</summary>
    private int _quitState;

    private string _rootDirectory;
    private int _screenshotEncodeHeight;
    private Texture2D _screenshotEncodeTexture;
    private int _screenshotEncodeWidth;

    internal ClientCaptureService(MonoBehaviour host)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose($"ClientCaptureService.ClientCaptureService(host={host})");
        }

        _host = host;
    }

    public void Dispose()
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.Dispose", Number2,
                $"ClientCaptureService.Dispose: _deathRecording={_deathRecording}, " +
                $"_deathProcessing={_deathProcessing}");
        }

        DebugLog("Capture service disposing.");
        _deathRecording = false;
        _deathProcessing = false;

        lock (_sync)
        {
            _frames.Clear();
        }

        if (_capturePipeline != null)
        {
            _capturePipeline.Dispose();
            _capturePipeline = null;
        }

        if (_screenshotPipeline != null)
        {
            _screenshotPipeline.Dispose();
            _screenshotPipeline = null;
        }

        if (_frameEncodeTexture != null)
        {
            Object.Destroy(_frameEncodeTexture);
            _frameEncodeTexture = null;
        }

        if (_screenshotEncodeTexture != null)
        {
            Object.Destroy(_screenshotEncodeTexture);
            _screenshotEncodeTexture = null;
        }

        DisposeBossVideo();
        DisposeClip();

        CleanupOldFiles();
    }

    internal void Initialize()
    {
        if (RuleLog.IsOn())
        {
            ModLog.Verbose(
                $"ClientCaptureService.Initialize: _rootDirectory={_rootDirectory}, " +
                $"_encodingRootDirectory={_encodingRootDirectory}");
        }

        DebugLog("=== ValheimDiscordRelay death-video logger started ===");
        DebugLog("Plugin version: " + ValheimDiscordRelayPlugin.ModVersion + " (" +
                 ValheimDiscordRelayPlugin.DescribeBuild() + ")");

        _rootDirectory = Path.Combine(Paths.CachePath, "ValheimDiscordRelay");

        _encodingRootDirectory = Path.Combine(Path.GetTempPath(), "ValheimDiscordRelay");
        _frameDirectory = Path.Combine(_rootDirectory, "DeathFrames");

        try
        {
            Directory.CreateDirectory(_frameDirectory);
            Directory.CreateDirectory(_encodingRootDirectory);
            CleanupOldFiles();
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"ClientCaptureService.113: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Error("Could not initialize capture cache.", ex);
        }

        _capturePipeline = new ScreenCapturePipeline();

        LoadSavedScreenshotStrategy();
    }

    internal void Tick()
    {
        if (!_cleanupInProgress && Time.unscaledTime >= _nextCleanupCheckTime)
        {
            _nextCleanupCheckTime = Time.unscaledTime + CleanupIntervalSeconds;
            _cleanupInProgress = true;

            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    CleanupOldFiles();
                }
                catch (Exception ex)
                {
                    if (RuleLog.IsOn())
                    {
                        RuleLog.Verbose($"ClientCaptureService.134: caught {ex.GetType().FullName}: {ex.Message}");
                    }

                    RelayDiagnostics.Error("Background cleanup failed.", ex);
                }
                finally
                {
                    _cleanupInProgress = false;
                }
            });
        }

        TickScreenshotIdleRelease();

        // Death detection always tracks the local player (it also feeds the weekly report and the session-teardown
        // guard); whether a death is announced is decided in NotifyDeath by the [Player Deaths] switches.
        CheckLocalPlayerLifecycle();

        TickScreenshotHotkeys();

        TickClip();

        TickBossVideo();

        // The rolling buffer is independent of death/boss/clip *processing* (staging, WebP encode, upload). It keeps
        // running while any is in flight, so a boss kill (or second death) that lands during an upload still has fresh
        // frames to cut its clip from. Only the "recording" flags pause pruning, never capture. It runs for death
        // videos, and also when manual clips are ready (see RollingBufferWanted).
        if (!RollingBufferWanted)
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ClientCaptureService.Tick:156", Number2,
                    $"ClientCaptureService.Tick: returns (line 156) - when !RollingBufferWanted: " +
                    $"RollingBufferWanted={RollingBufferWanted}");
            }

            return;
        }

        int fps = Mathf.Clamp(ClientConfig.DeathVideoFps.Value, 20, 30);

        if (_rollingScheduler.TryBegin(Time.unscaledTime, fps))
        {
            _host.StartCoroutine(CaptureRollingFrame());
        }
    }

    private void CleanupOldFiles()
    {
        if (string.IsNullOrWhiteSpace(_rootDirectory) || !Directory.Exists(_rootDirectory))
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ClientCaptureService.CleanupOldFiles:168", Number2,
                    $"ClientCaptureService.CleanupOldFiles: returns (line 168) - when " +
                    $"string.IsNullOrWhiteSpace(_rootDirectory) || !Directory.Exists(_rootDirectory): " +
                    $"_rootDirectory={_rootDirectory}");
            }

            return;
        }

        try
        {
            DateTime cutoff = DateTime.UtcNow.AddHours(-24);

            if (Directory.Exists(_frameDirectory))
            {
                foreach (string file in Directory.GetFiles(_frameDirectory, "*", SearchOption.TopDirectoryOnly))
                {
                    try
                    {
                        if (File.GetLastWriteTimeUtc(file) < cutoff)
                        {
                            File.Delete(file);
                        }
                    }
                    catch (Exception ex)
                    {
                        if (RuleLog.IsOn())
                        {
                            RuleLog.Verbose($"ClientCaptureService.182: caught {ex.GetType().FullName}: {ex.Message}");
                        }

                        RelayDiagnostics.Error("Could not clean old death frame '" + file + "'.", ex);
                    }
                }
            }

            string encodingRoot = Path.Combine(_encodingRootDirectory, "DeathEncoding");
            if (Directory.Exists(encodingRoot))
            {
                foreach (string directory in Directory.GetDirectories(encodingRoot))
                {
                    try
                    {
                        if (Directory.GetLastWriteTimeUtc(directory) < cutoff)
                        {
                            Directory.Delete(directory, true);
                        }
                    }
                    catch (Exception ex)
                    {
                        if (RuleLog.IsOn())
                        {
                            RuleLog.Verbose($"ClientCaptureService.200: caught {ex.GetType().FullName}: {ex.Message}");
                        }

                        RelayDiagnostics.Error("Could not clean old death encoding directory '" + directory + "'.", ex);
                    }
                }
            }

            foreach (string file in Directory.GetFiles(_rootDirectory, "death-*.webp", SearchOption.TopDirectoryOnly))
            {
                try
                {
                    if (File.GetLastWriteTimeUtc(file) < cutoff)
                    {
                        File.Delete(file);
                    }
                }
                catch (Exception ex)
                {
                    if (RuleLog.IsOn())
                    {
                        RuleLog.Verbose($"ClientCaptureService.215: caught {ex.GetType().FullName}: {ex.Message}");
                    }

                    RelayDiagnostics.Error("Could not clean old WebP output '" + file + "'.", ex);
                }
            }
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"ClientCaptureService.222: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Error("Death cache cleanup failed.", ex);
        }
    }

    private static void SafeDelete(string file)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.SafeDelete", Number2, $"ClientCaptureService.SafeDelete(file={file})");
        }

        if (string.IsNullOrWhiteSpace(file))
        {
            if (RuleLog.IsOn())
            {
                ModLog.Every("ClientCaptureService.SafeDelete:230", Number2,
                    $"ClientCaptureService.SafeDelete: returns (line 230) - inputs (file={file})");
            }

            return;
        }

        try
        {
            if (File.Exists(file))
            {
                File.Delete(file);
            }
        }
        catch (Exception ex)
        {
            if (RuleLog.IsOn())
            {
                RuleLog.Verbose($"ClientCaptureService.240: caught {ex.GetType().FullName}: {ex.Message}");
            }

            RelayDiagnostics.Error("Could not delete file '" + file + "'.", ex);
        }
    }

    /// <summary>
    ///     Logs a death-video trace line at DEBUG severity via RelayDiagnostics.
    /// </summary>
    /// <param name="message">The message to log.</param>
    private void DebugLog(string message)
    {
        if (RuleLog.IsOn())
        {
            ModLog.Every("ClientCaptureService.DebugLog", Number2, $"ClientCaptureService.DebugLog(message={message})");
        }

        RelayDiagnostics.Debug("[DeathVideo] " + message);
    }
}
