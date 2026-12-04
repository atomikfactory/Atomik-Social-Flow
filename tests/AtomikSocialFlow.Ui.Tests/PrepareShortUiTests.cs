using System.Diagnostics;
using System.Globalization;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Conditions;
using FlaUI.Core.Tools;
using FlaUI.UIA3;
using Xunit.Sdk;

namespace AtomikSocialFlow.Ui.Tests;

/// <summary>
/// Drives the built application through Windows UI Automation, as a user would: launch with a video,
/// wait for the phone, check the preview plays, add a track through the flyout, enter a title, check
/// Prepare becomes enabled and, when asked to, run the whole "Prepare Short" flow against the phone
/// until the "Ready for review" bar appears. Nothing is ever published.
///
/// Environment variables (all tests skip without <c>ASF_UI=1</c>):
/// <list type="bullet">
/// <item><c>ASF_UI=1</c> — opt in.</item>
/// <item><c>ASF_UI_APP</c> — path to <c>AtomikSocialFlow.App.exe</c>; default: the per-user install
/// (<c>%LOCALAPPDATA%\Programs\Atomik Social Flow\AtomikSocialFlow.App.exe</c>).</item>
/// <item><c>ASF_UI_VIDEO</c> — a local portrait clip; the test is skipped without it.</item>
/// <item><c>ASF_HARDWARE=1</c> — a phone is attached: the test then requires "Connected" and an
/// enabled Prepare button; without it, it requires Prepare to be disabled with the device named
/// as the blocker.</item>
/// <item><c>ASF_UI_RUN_WORKFLOW=1</c> — also click Prepare and wait (up to 6 minutes) for the run
/// to reach "Ready for review" on the phone (needs <c>ASF_HARDWARE=1</c>, an unlocked phone, and a
/// track YouTube can find: <c>ASF_UI_TRACK_ARTIST</c> / <c>ASF_UI_TRACK_TITLE</c>, default
/// "Atomik Circus" / "Crowd Noise").</item>
/// <item><c>ASF_UI_PLATFORMS</c> — comma-separated platform chips to select (default <c>YouTube</c>); with more than
/// one, the run is a batch and the test presses Continue on each platform's "Ready for review" bar.</item>
/// <item><c>ASF_UI_TITLE</c> / <c>ASF_UI_DESCRIPTION_FILE</c> — the title, and a UTF-8 file whose text goes into the
/// description box (real-world text: line breaks, em dashes, accents), set through the real WinUI text boxes.
/// <c>ASF_UI_TITLE</c> is ignored when no selected platform has a separate title (the Title box only shows for
/// YouTube; with caption-only platforms such as TikTok or Instagram it stays collapsed).</item>
/// </list>
/// The app is started with <c>ASF_DATA_ROOT</c> pointing at a fresh temporary folder, so the user's
/// own settings and catalog are never touched. On failure a screenshot and the app log are copied
/// next to the test results (path printed in the failure message).
/// </summary>
[Trait("Category", "Ui")]
public sealed class PrepareShortUiTests
{
    private static readonly TimeSpan _shortWait = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan _deviceWait = TimeSpan.FromSeconds(45);
    private static readonly TimeSpan _workflowWait = TimeSpan.FromMinutes(6);

    private static bool Enabled => Environment.GetEnvironmentVariable("ASF_UI") == "1";

    private static bool DeviceExpected => Environment.GetEnvironmentVariable("ASF_HARDWARE") == "1";

    private static bool RunWorkflow => Environment.GetEnvironmentVariable("ASF_UI_RUN_WORKFLOW") == "1";

    private static string[] Platforms =>
        (Environment.GetEnvironmentVariable("ASF_UI_PLATFORMS") is { Length: > 0 } configured ? configured : "YouTube")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static string AppPath =>
        Environment.GetEnvironmentVariable("ASF_UI_APP") is { Length: > 0 } configured
            ? configured
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Atomik Social Flow", "AtomikSocialFlow.App.exe");

    [Fact]
    public void PrepareShort_ThroughTheRealUi_FromLaunchToEnabledPrepare_AndOptionallyToReadyForReview()
    {
        if (!Enabled)
        {
            Assert.Skip("Set ASF_UI=1 (and ASF_UI_VIDEO=<mp4>) to run the UI end-to-end test against the built app.");
            return;
        }

        var video = Environment.GetEnvironmentVariable("ASF_UI_VIDEO");
        if (!File.Exists(video))
        {
            Assert.Skip("ASF_UI_VIDEO must point at an existing video file.");
            return;
        }

        File.Exists(AppPath).ShouldBeTrue($"App not found at {AppPath}; set ASF_UI_APP or install the app.");

        using var session = UiSession.Launch(AppPath, video);
        try
        {
            RunScenario(session, video);

            // 2026-09-23: every app instance left its `adb track-devices` running after it closed (an orphan from this
            // test's app kept a shell pipeline open). Nothing the app started may outlive it.
            session.CloseAndCountOrphanedAdbProcesses().ShouldBe(0, "the app left adb processes running after it closed");
            session.MarkPassed();
        }
        catch (Exception ex)
        {
            throw new XunitException($"{ex.Message}{Environment.NewLine}Artifacts: {session.SaveFailureArtifacts()}", ex);
        }
    }

    private static void RunScenario(UiSession session, string video)
    {
        // 0. Platform picker: YouTube is the default when nothing was persisted (a fresh, per-run
        // ASF_DATA_ROOT never has a settings.json unless RunWorkflow wrote one above, which itself
        // omits lastPlatforms/lastFinish and so still resolves to the same defaults). Select it alone
        // defensively in case a previous run left other chips checked too (phase 2's picker is
        // multi-select), then confirm the Finish choice defaults to "Stop at review" (FR-13) before
        // anything else is touched.
        foreach (var platform in Platforms)
        {
            var chip = session.WaitFor("PlatformChip_" + platform).AsCheckBox();
            if (chip.IsChecked != true)
            {
                chip.IsChecked = true;
            }
        }

        foreach (var otherId in new[] { "PlatformChip_YouTube", "PlatformChip_Instagram", "PlatformChip_TikTok" }
                     .Where(id => !Platforms.Contains(id["PlatformChip_".Length..], StringComparer.Ordinal)))
        {
            if (session.Exists(otherId))
            {
                var other = session.WaitFor(otherId).AsCheckBox();
                if (other.IsChecked == true)
                {
                    other.IsChecked = false;
                }
            }
        }

        session.WaitFor("FinishStopAtReview").AsRadioButton().IsChecked.ShouldBe(true);

        // 1. Device panel.
        var status = session.WaitFor("DeviceStatusText");
        session.Snap("01-prepare-launch");
        if (DeviceExpected)
        {
            UiSession.WaitUntil(() => status.Name.Contains("Connected", StringComparison.Ordinal), _deviceWait,
                () => $"device never reported as connected; status stayed '{status.Name}'");
        }
        else
        {
            status.Name.ShouldNotBeNullOrWhiteSpace();
        }

        // 2. Video pre-selected from the command line: summary, preview, and real playback.
        var fileName = session.WaitFor("VideoFileNameText");
        UiSession.WaitUntil(() => string.Equals(fileName.Name, Path.GetFileName(video), StringComparison.Ordinal), _shortWait,
            () => $"video file name not shown; got '{fileName.Name}'");
        session.WaitFor("VideoSummaryText").Name.ShouldContain("Portrait");
        // MediaPlayerElement has no UI Automation peer, so the preview's presence is observed through the
        // controls that share its visibility, and real playback through the Play/Pause label below.
        session.WaitFor("OpenInPlayerButton").IsOffscreen.ShouldBeFalse("preview controls are not visible");

        var playPause = session.WaitFor("PlayPauseButton").AsButton();
        playPause.Name.ShouldBe("Play");
        playPause.Invoke();
        UiSession.WaitUntil(() => playPause.Name == "Pause", _shortWait, () => "playback did not start after Play");
        playPause.Invoke();
        UiSession.WaitUntil(() => playPause.Name == "Play", _shortWait, () => "playback did not pause after Pause");
        session.Snap("02-prepare-video");

        // 3. Add a track through the flyout.
        var artist = Environment.GetEnvironmentVariable("ASF_UI_TRACK_ARTIST") is { Length: > 0 } a ? a : "Atomik Circus";
        var title = Environment.GetEnvironmentVariable("ASF_UI_TRACK_TITLE") is { Length: > 0 } t ? t : "Crowd Noise";
        session.WaitFor("AddTrackButton").AsButton().Invoke();
        session.WaitFor("NewArtistBox").AsTextBox().Text = artist;
        session.WaitFor("NewTitleBox").AsTextBox().Text = title;
        session.WaitFor("AddTrackConfirmButton").AsButton().Invoke();
        UiSession.WaitUntil(() => session.CatalogContains(artist, title), _shortWait,
            () => $"catalog.json does not contain '{artist} - {title}' after Add track; flyout error: '{session.TryReadName("AddTrackErrorText")}'");
        session.CloseFlyout();
        // A WinUI ComboBox reports its header as its UIA name, so the selection is read from the line under it.
        UiSession.WaitUntil(() => session.TryReadName("SelectedTrackText")?.Contains($"{artist} - {title}", StringComparison.Ordinal) == true, _shortWait,
            () => $"the new track is not selected; the Music panel shows '{session.TryReadName("SelectedTrackText")}'");

        session.Snap("03-prepare-track");

        // 4. Title and description. The Title box only shows when a selected platform has a separate
        // title (YouTube, see PreparePage.xaml's binding to Metadata.ShowsTitle); with only caption-only
        // platforms selected (TikTok, Instagram) it stays collapsed, so ASF_UI_TITLE is ignored and the
        // box's absence is asserted instead (2026-09-28: WaitFor("TitleBox") always ran and timed out
        // after 15 s with ASF_UI_PLATFORMS=TikTok).
        var showsTitle = Platforms.Contains("YouTube", StringComparer.Ordinal);
        if (showsTitle)
        {
            session.WaitFor("TitleBox").AsTextBox().Text =
                Environment.GetEnvironmentVariable("ASF_UI_TITLE") is { Length: > 0 } customTitle ? customTitle : "ASF UI run - do not publish";
        }
        else
        {
            var titleBox = session.TryFind("TitleBox");
            (titleBox is null || titleBox.IsOffscreen).ShouldBeTrue(
                "TitleBox should not be shown or visible when no selected platform has a separate title");
        }

        session.WaitFor("DescriptionBox").AsTextBox().Text =
            Environment.GetEnvironmentVariable("ASF_UI_DESCRIPTION_FILE") is { Length: > 0 } descriptionFile
                ? File.ReadAllText(descriptionFile)
                : "Automated UI end-to-end run of Atomik Social Flow. #shorts";

        // 5. Prepare button state must follow the three prerequisites.
        var prepare = session.WaitFor("PrepareButton").AsButton();
        if (DeviceExpected)
        {
            UiSession.WaitUntil(() => prepare.IsEnabled, _shortWait,
                () => $"Prepare stayed disabled; blockers: '{session.TryReadName("PrepareBlockersText")}'");
        }
        else
        {
            prepare.IsEnabled.ShouldBeFalse();
            (session.TryReadName("PrepareBlockersText") ?? string.Empty).ShouldContain("connect a device");
        }

        session.Snap("04-prepare-ready");
        TourOtherPages(session, $"{artist} - {title}");

        if (!DeviceExpected || !RunWorkflow)
        {
            return;
        }

        // 6. The whole flow on the phone, up to the review screen.
        prepare.Invoke();
        var stopwatch = Stopwatch.StartNew();
        var readyPlatforms = 0;
        UiSession.WaitUntil(
            () =>
            {
                if (session.Exists("CompletedBar"))
                {
                    return true;
                }

                if (session.Exists("AwaitingUserDecisionBar"))
                {
                    throw new XunitException(
                        $"a platform failed after {stopwatch.Elapsed:m\\:ss}: {session.TryReadName("AwaitingUserDecisionBar")}");
                }

                if (session.Exists("AwaitingUserPublishBar"))
                {
                    readyPlatforms++;
                    session.Snap($"05-prepare-ready-{readyPlatforms}");
                    session.WaitFor("ContinueBatchButton").AsButton().Invoke();
                    UiSession.WaitUntil(() => !session.Exists("AwaitingUserPublishBar"), _shortWait, () => "Continue did not move the batch on");
                    return false;
                }

                if (session.Exists("FailedBar"))
                {
                    throw new XunitException($"the run failed after {stopwatch.Elapsed:m\\:ss}: {session.TryReadName("FailedBar")}");
                }

                if (session.Exists("ActionRequiredBar"))
                {
                    throw new XunitException(
                        $"the run paused for a manual action after {stopwatch.Elapsed:m\\:ss}: {session.TryReadName("ManualActionInstructionsText")}");
                }

                return false;
            },
            _workflowWait * Platforms.Length,
            () => $"the run did not reach 'Ready for review' within {(_workflowWait * Platforms.Length).TotalMinutes:0} minutes");
        (session.TryReadName("CompletedBar") ?? string.Empty).ShouldContain("Ready for review");
        session.Snap("05-prepare-completed");
        prepare.IsEnabled.ShouldBeTrue("Prepare should be available again after a completed run");
    }

    /// <summary>Visits the three other destinations of the top navigation, checks each page rendered its
    /// title, and returns to Prepare. On the catalog page a throwaway track is added, edited and removed
    /// through the row buttons, so the per-row commands are proven against the real ListView (they once
    /// silently did nothing). Screenshots are taken when ASF_UI_SCREENSHOTS is set.</summary>
    private static void TourOtherPages(UiSession session, string selectedTrackDisplay)
    {
        session.ClickByAutomationId("NavCatalog");
        session.WaitFor("CatalogCountText");
        session.Snap("06-catalog");
        ExerciseCatalogRowButtons(session);

        session.ClickByAutomationId("NavDiagnostics");
        session.WaitForName("Diagnostics");
        session.Snap("07-diagnostics");

        session.ClickByName("Settings");
        session.WaitFor("SaveSettingsButton");
        session.Snap("08-settings");

        session.ClickByAutomationId("NavPrepare");
        session.WaitFor("PrepareButton");
        // Managing the catalog must not have touched the run's track (UI run 2026-09-22: it did, and the run
        // then started with no track at all).
        UiSession.WaitUntil(() => session.TryReadName("SelectedTrackText")?.Contains(selectedTrackDisplay, StringComparison.Ordinal) == true, _shortWait,
            () => $"the catalog tour changed the selected track; the Music panel shows '{session.TryReadName("SelectedTrackText")}'");
    }

    private static void ExerciseCatalogRowButtons(UiSession session)
    {
        const string artist = "ASF Throwaway";
        const string title = "Row Buttons";
        const string editedTitle = "Row Buttons (edited)";

        // Add on the catalog page itself.
        session.WaitFor("CatalogNewArtistBox").AsTextBox().Text = artist;
        session.WaitFor("CatalogNewTitleBox").AsTextBox().Text = title;
        session.WaitFor("CatalogAddButton").AsButton().Invoke();
        UiSession.WaitUntil(() => session.CatalogContains(artist, title), _shortWait,
            () => $"catalog.json does not contain '{artist} - {title}' after Add; error: '{session.TryReadName("CatalogErrorText")}'");

        // Edit through the row's button: the edit panel must open pre-filled, and Save must persist.
        session.RowButton($"{artist} - {title}", "CatalogEditButton").Invoke();
        var editTitle = session.WaitFor("EditTitleBox").AsTextBox();
        UiSession.WaitUntil(() => editTitle.Text == title, _shortWait, () => $"the edit panel shows '{editTitle.Text}', not the row's title");
        editTitle.Text = editedTitle;
        session.WaitFor("SaveEditButton").AsButton().Invoke();
        UiSession.WaitUntil(() => session.CatalogContains(artist, editedTitle), _shortWait,
            () => $"catalog.json does not contain the edited title; error: '{session.TryReadName("CatalogErrorText")}'");
        UiSession.WaitUntil(() => !session.Exists("SaveEditButton"), _shortWait, () => "the edit panel stayed open after Save");

        // Remove through the row's button.
        session.RowButton($"{artist} - {editedTitle}", "CatalogRemoveButton").Invoke();
        UiSession.WaitUntil(() => !session.CatalogContains(artist, editedTitle), _shortWait,
            () => $"catalog.json still contains the throwaway track after Remove; error: '{session.TryReadName("CatalogErrorText")}'");
        session.CatalogContains(artist, title).ShouldBeFalse("the pre-edit title must not have been re-added");
    }

    /// <summary>One launched app instance plus the UIA helpers around it.</summary>
    private sealed class UiSession : IDisposable
    {
        private readonly FlaUI.Core.Application _app;
        private bool _closed;
        private readonly UIA3Automation _automation;
        private readonly Window _window;
        private bool _passed;

        private UiSession(FlaUI.Core.Application app, UIA3Automation automation, Window window, string dataRoot)
        {
            _app = app;
            _automation = automation;
            _window = window;
            DataRoot = dataRoot;
        }

        public string DataRoot { get; }

        public static UiSession Launch(string appPath, string video)
        {
            var dataRoot = Path.Combine(Path.GetTempPath(), "asf-ui-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dataRoot);

            if (RunWorkflow)
            {
                // A test phone may still show the leftovers of an earlier run (a "Discard edits?" sheet,
                // a draft prompt). Those are test artefacts, so this private data root opts into discarding
                // them, exactly as the hardware suite does; the production default stays "stop and ask".
                File.WriteAllText(
                    Path.Combine(dataRoot, "settings.json"),
                    """{ "schemaVersion": 1, "data": { "adbPathOverride": null, "defaultAudioMix": { "originalVolume": 100, "addedMusicVolume": 30 }, "lastDeviceSerial": null, "validationOverrides": null, "discardExistingDraftOnEntry": true } }""");
            }

            var startInfo = new ProcessStartInfo(appPath, $"\"{video}\"") { UseShellExecute = false };
            startInfo.Environment["ASF_DATA_ROOT"] = dataRoot;

            var app = FlaUI.Core.Application.Launch(startInfo);
            var automation = new UIA3Automation();
            var window = app.GetMainWindow(automation, TimeSpan.FromSeconds(60))
                ?? throw new XunitException("the app's main window did not appear within 60 s");
            var session = new UiSession(app, automation, window, dataRoot);
            session.BringToFront();
            return session;
        }

        public AutomationElement WaitFor(string automationId)
        {
            var result = Retry.WhileNull(() => Find(automationId), _shortWait, TimeSpan.FromMilliseconds(250));
            return result.Result ?? throw new XunitException($"element '{automationId}' not found within {_shortWait.TotalSeconds:0} s");
        }

        public bool Exists(string automationId) => Find(automationId) is not null;

        /// <summary>The element with this automation id, or null when it is not present (e.g. collapsed) —
        /// a non-throwing alternative to <see cref="WaitFor" /> for asserting an element is absent.</summary>
        public AutomationElement? TryFind(string automationId) => Find(automationId);

        /// <summary>The button with <paramref name="buttonId" /> in the catalog row whose display text is
        /// exactly <paramref name="displayName" /> ("Artist - Title"). Row buttons share one automation id,
        /// so the row is told apart by the text next to the button.</summary>
        public Button RowButton(string displayName, string buttonId)
        {
            var condition = new PropertyCondition(_automation.PropertyLibrary.Element.AutomationId, buttonId);
            var result = Retry.WhileNull(
                () => _window.FindAllDescendants(condition).FirstOrDefault(button =>
                    button.Parent?.FindAllDescendants().Any(d => d.Properties.Name.ValueOrDefault == displayName) == true),
                _shortWait,
                TimeSpan.FromMilliseconds(250));
            return result.Result?.AsButton() ?? throw new XunitException($"no '{buttonId}' in a catalog row showing '{displayName}' within {_shortWait.TotalSeconds:0} s");
        }

        /// <summary>Invokes (or selects) the element with this automation id — buttons and navigation items alike.</summary>
        public void ClickByAutomationId(string automationId) => Activate(WaitFor(automationId));

        /// <summary>Invokes the first element whose UIA name is exactly <paramref name="name" /> (the
        /// NavigationView's built-in Settings item has no automation id of ours).</summary>
        public void ClickByName(string name) => Activate(WaitForName(name));

        public AutomationElement WaitForName(string name)
        {
            var condition = new PropertyCondition(_automation.PropertyLibrary.Element.Name, name);
            var result = Retry.WhileNull(() => _window.FindFirstDescendant(condition), _shortWait, TimeSpan.FromMilliseconds(250));
            return result.Result ?? throw new XunitException($"element named '{name}' not found within {_shortWait.TotalSeconds:0} s");
        }

        private static void Activate(AutomationElement element)
        {
            if (element.Patterns.Invoke.IsSupported)
            {
                element.Patterns.Invoke.Pattern.Invoke();
            }
            else if (element.Patterns.SelectionItem.IsSupported)
            {
                element.Patterns.SelectionItem.Pattern.Select();
            }
            else
            {
                element.Click();
            }
        }

        /// <summary>Saves a screenshot of the app window as <c>&lt;name&gt;.png</c> under the folder named by
        /// ASF_UI_SCREENSHOTS, when set (used for visual review and README pictures). No-op otherwise.</summary>
        public void Snap(string name)
        {
            var folder = Environment.GetEnvironmentVariable("ASF_UI_SCREENSHOTS");
            if (string.IsNullOrWhiteSpace(folder))
            {
                return;
            }

            try
            {
                Directory.CreateDirectory(folder);
                BringToFront();
                Thread.Sleep(600); // let animations settle
                _window.Capture().Save(Path.Combine(folder, name + ".png"));
            }
            catch (Exception ex)
            {
                File.WriteAllText(Path.Combine(folder, name + ".failed.txt"), ex.ToString());
            }
        }

        /// <summary>The element's text, or the concatenated text of its descendants when the element
        /// itself has no Name (InfoBar), or null when it is absent or vanished mid-read.</summary>
        public string? TryReadName(string automationId)
        {
            var element = Find(automationId);
            if (element is null)
            {
                return null;
            }

            try
            {
                var own = element.Properties.Name.ValueOrDefault;
                if (!string.IsNullOrWhiteSpace(own))
                {
                    return own;
                }

                var parts = element.FindAllDescendants()
                    .Select(d => d.Properties.Name.ValueOrDefault)
                    .Where(n => !string.IsNullOrWhiteSpace(n));
                return string.Join(" | ", parts);
            }
            catch (Exception)
            {
                return null;
            }
        }

        public static void WaitUntil(Func<bool> condition, TimeSpan timeout, Func<string> failure)
        {
            var result = Retry.WhileFalse(condition, timeout, TimeSpan.FromMilliseconds(500), ignoreException: false);
            if (!result.Success)
            {
                throw new XunitException(failure());
            }
        }

        public bool CatalogContains(string artist, string title)
        {
            var catalog = Path.Combine(DataRoot, "catalog.json");
            if (!File.Exists(catalog))
            {
                return false;
            }

            var json = File.ReadAllText(catalog);
            return json.Contains(artist, StringComparison.Ordinal) && json.Contains(title, StringComparison.Ordinal);
        }

        /// <summary>Dismisses an open flyout with Escape, after making sure the keystroke goes to the app
        /// under test and not to whatever window the tester has in front.</summary>
        public void CloseFlyout()
        {
            BringToFront();
            FlaUI.Core.Input.Keyboard.Press(FlaUI.Core.WindowsAPI.VirtualKeyShort.ESCAPE);
        }

        /// <summary>Foregrounds the app window: needed for keyboard input and for screenshots to show
        /// the app rather than the window covering it (UIA patterns themselves work in the background).</summary>
        public void BringToFront()
        {
            try
            {
                _window.SetForeground();
                _window.Focus();
            }
            catch (Exception)
            {
                // Best effort: some window managers refuse foreground changes; UIA interactions still work.
            }
        }

        public void MarkPassed() => _passed = true;

        /// <summary>Saves a screenshot of the window and the app log for a failed run; returns the folder.</summary>
        public string SaveFailureArtifacts()
        {
            var folder = Path.Combine(AppContext.BaseDirectory, "UiTestArtifacts", DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture));
            Directory.CreateDirectory(folder);
            try
            {
                _window.Capture().Save(Path.Combine(folder, "window.png"));
            }
            catch (Exception ex)
            {
                File.WriteAllText(Path.Combine(folder, "screenshot-failed.txt"), ex.ToString());
            }

            var logs = Path.Combine(DataRoot, "logs");
            if (Directory.Exists(logs))
            {
                foreach (var log in Directory.GetFiles(logs))
                {
                    File.Copy(log, Path.Combine(folder, Path.GetFileName(log)), overwrite: true);
                }
            }

            return folder;
        }

        /// <summary>Closes the app like a user would, waits a moment, and counts the adb processes it started that are
        /// still running (their parent process is the closed app).</summary>
        public int CloseAndCountOrphanedAdbProcesses()
        {
            var appProcessId = _app.ProcessId;
            CloseApp();
            Thread.Sleep(TimeSpan.FromSeconds(3));
            var query = new ProcessStartInfo(
                "powershell",
                ["-NoProfile", "-Command", $"@(Get-CimInstance Win32_Process -Filter \"Name='adb.exe' AND ParentProcessId={appProcessId}\").Count"])
            {
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            using var powershell = Process.Start(query)!;
            var output = powershell.StandardOutput.ReadToEnd();
            powershell.WaitForExit();
            return int.Parse(output.Trim(), CultureInfo.InvariantCulture);
        }

        private void CloseApp()
        {
            if (_closed)
            {
                return;
            }

            _closed = true;
            try
            {
                if (!_app.Close())
                {
                    _app.Kill();
                }
            }
            catch (Exception)
            {
                _app.Kill();
            }
        }

        public void Dispose()
        {
            CloseApp();

            _app.Dispose();
            _automation.Dispose();

            if (_passed)
            {
                try
                {
                    Directory.Delete(DataRoot, recursive: true);
                }
                catch (IOException)
                {
                    // Log file still held for a moment by the closing process; harmless temp leftovers.
                }
            }
        }

        private AutomationElement? Find(string automationId)
        {
            var condition = new PropertyCondition(_automation.PropertyLibrary.Element.AutomationId, automationId);
            // Flyouts open in a popup that WinUI may parent to the desktop rather than the window.
            return _window.FindFirstDescendant(condition) ?? _automation.GetDesktop().FindFirstDescendant(condition);
        }
    }
}
