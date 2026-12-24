using Ironmon.Tracker.App.Files;

namespace Ironmon.Tracker.App.History;

/// <summary>
/// Routes the history review to the matching Windows file picker.
/// </summary>
public sealed class HistoryArchivePicker : IHistoryArchivePicker
{
    /// <summary>
    /// Opens the native archive destination picker.
    /// </summary>
    /// <returns>The selected absolute path, or null on cancellation.</returns>
    public Task<string?> ChooseExportAsync()
        => TrackerFilePicker.SaveHistoryAsync();

    /// <summary>
    /// Opens the native existing-archive picker.
    /// </summary>
    /// <returns>The selected absolute path, or null on cancellation.</returns>
    public Task<string?> ChooseImportAsync()
        => TrackerFilePicker.OpenHistoryAsync();
}
