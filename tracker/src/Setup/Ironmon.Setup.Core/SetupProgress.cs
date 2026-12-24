using Ironmon.Updater.Infrastructure;

namespace Ironmon.Setup.Core;

/// <summary>
/// Tracks one installation or optional retry across repeated and interleaved file measurements.
/// </summary>
public sealed class SetupProgress
{
    private readonly List<SetupStep> _steps = [];
    private readonly bool _includesGame;
    private int _index;

    /// <summary>
    /// Captures the selected work before a prerequisite or optional task can change its own eligibility.
    /// </summary>
    /// <param name="review">The signed review, or null when retrying only unfinished optional work.</param>
    /// <param name="installWebView">Whether the browser prerequisite is needed.</param>
    /// <param name="createShortcut">Whether a shortcut was requested.</param>
    /// <param name="installSprites">Whether sprite downloads were requested.</param>
    public SetupProgress(SetupReview? review, bool installWebView, bool createShortcut, bool installSprites)
    {
        if (review is not null)
        {
            _includesGame = review.IncludesGame;
            _steps.AddRange([SetupStep.Download, SetupStep.VerifyDownload, SetupStep.PrepareFiles]);
            if (installWebView)
                _steps.Add(SetupStep.InstallWebView);

            _steps.AddRange([SetupStep.CloseApplications, SetupStep.InstallFiles, SetupStep.VerifyInstallation]);
        }

        if (createShortcut)
            _steps.Add(SetupStep.CreateShortcut);

        if (installSprites)
            _steps.Add(SetupStep.DownloadSprites);

        ArgumentOutOfRangeException.ThrowIfZero(_steps.Count);
        Steps = _steps.AsReadOnly();
        Current = _steps[0];
    }

    /// <summary>
    /// Gets the complete checklist in execution order.
    /// </summary>
    public IReadOnlyList<SetupStep> Steps { get; }

    /// <summary>
    /// Gets the active checklist item or the exceptional restoration state.
    /// </summary>
    public SetupStep Current { get; private set; }

    /// <summary>
    /// Gets overall progress from zero to one. Each selected step contributes one equal share.
    /// </summary>
    public double Fraction { get; private set; }

    /// <summary>
    /// Gets whether the shortcut still needs attention while sprite downloads continue.
    /// </summary>
    public bool ShortcutFailed { get; internal set; }

    /// <summary>
    /// Folds file counters into their owning step. Repeated checks and late companion downloads cannot rewind it.
    /// </summary>
    /// <param name="progress">The latest measurement from the local or elevated installer.</param>
    public void Report(InstallationProgress progress)
    {
        double part = progress.Total > 0 ? (double)progress.Completed / progress.Total : 0;
        var (step, fraction) = progress.Stage switch
        {
            InstallationStage.DownloadingGame => (SetupStep.Download, part / 4),
            InstallationStage.ProcessingGame => (SetupStep.Download, (1 + part) / 4),
            InstallationStage.PreparingGame => (SetupStep.Download, (2 + part) / 4),
            InstallationStage.DownloadingPackage when Current == SetupStep.PrepareFiles => (SetupStep.PrepareFiles, part / 3),
            InstallationStage.DownloadingPackage => (SetupStep.Download, _includesGame ? (3 + part) / 4 : part),
            InstallationStage.ExtractingFiles => (SetupStep.VerifyDownload, part),
            InstallationStage.PreparingRecovery => (SetupStep.PrepareFiles, part / 2),
            InstallationStage.CheckingPreparedInstallation => (SetupStep.PrepareFiles, (1 + part) / 2),
            InstallationStage.WaitingForApplications => (SetupStep.CloseApplications, 0d),
            InstallationStage.CheckingInstallation => (SetupStep.InstallFiles, part / 3),
            InstallationStage.VerifyingRecovery => (SetupStep.InstallFiles, (1 + part) / 3),
            InstallationStage.InstallingFiles => (SetupStep.InstallFiles, (2 + part) / 3),
            InstallationStage.VerifyingInstallation => (SetupStep.VerifyInstallation, part / 2),
            InstallationStage.VerifyingComponents => (SetupStep.VerifyInstallation, (1 + part) / 2),
            InstallationStage.DownloadingSprites => (SetupStep.DownloadSprites, part),
            InstallationStage.RestoringFiles => (SetupStep.RestoreFiles, 0d),
            _ => (Current, 0d)
        };

        Advance(step, fraction);
    }

    /// <summary>
    /// Advances to a selected step, reserving the last percent for the confirmed outcome.
    /// </summary>
    /// <param name="step">The step reached by the installer.</param>
    /// <param name="fraction">The measured share of that step, or zero when its total is unknown.</param>
    internal void Advance(SetupStep step, double fraction = 0)
    {
        if (Current == SetupStep.RestoreFiles)
            return;

        if (step == SetupStep.RestoreFiles)
        {
            Current = step;
            return;
        }

        var index = _steps.IndexOf(step);
        if (index < _index)
            return;

        _index = index;
        Current = step;
        Fraction = Math.Max(Fraction, Math.Min(0.99, (index + fraction) / _steps.Count));
    }

    /// <summary>
    /// Finishes progress only after core commit and successful completion of the selected extras.
    /// </summary>
    internal void Complete()
        => Fraction = 1;
}
