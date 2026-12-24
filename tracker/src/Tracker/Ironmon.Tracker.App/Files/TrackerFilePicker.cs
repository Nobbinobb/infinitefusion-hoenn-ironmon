using Microsoft.UI;
using Microsoft.Windows.Storage.Pickers;
using System.Globalization;
using System.Text;

namespace Ironmon.Tracker.App.Files;

/// <summary>
/// Opens the tracker-owned Windows dialogs and returns paths without creating placeholder files.
/// </summary>
internal static class TrackerFilePicker
{
    private const string _accessExtension = ".ironmon-access";
    private const string _historyExtension = ".irmhistory";
    private const string _historyName = "ironmon-history";
    private const string _seedName = "ironmon-seed-{0}";
    private const string _seedDescription = "Ironmon seeded run";
    private const string _historyDescription = "Encrypted Ironmon history";

    /// <summary>
    /// Gets the native owner of the file picker.
    /// </summary>
    private static WindowId Owner => Application.Current?.Windows.FirstOrDefault()?.Handler?.PlatformView is Microsoft.UI.Xaml.Window window
        ? window.AppWindow.Id
        : throw new InvalidOperationException("The tracker window is not ready.");

    /// <summary>
    /// Loads a diagnostic token without changing the active permissions.
    /// </summary>
    /// <returns>The unvalidated text or null after cancellation.</returns>
    internal static Task<string?> LoadAccessTokenAsync()
        => OpenTokenAsync(_accessExtension, DiagnosticAccessTokenConstants.MaximumTokenLength);

    /// <summary>
    /// Loads a seed without requiring a connection or initiating an import.
    /// </summary>
    /// <returns>The unvalidated text or null after cancellation.</returns>
    internal static Task<string?> LoadSeedTokenAsync()
        => OpenTokenAsync(SeedTokenConstants.FileExtension, SeedTokenConstants.MaximumTokenLength);

    /// <summary>
    /// Chooses the destination of a generated token.
    /// </summary>
    /// <param name="seed">The numeric seed for the suggested file name.</param>
    /// <returns>The destination path or null after cancellation.</returns>
    internal static Task<string?> SaveSeedAsync(long seed)
        => SaveAsync(SeedTokenConstants.FileExtension, string.Format(CultureInfo.InvariantCulture, _seedName, seed), _seedDescription);

    /// <summary>
    /// Chooses an existing encrypted archive for verification and restoration.
    /// </summary>
    /// <returns>The source path or null after cancellation.</returns>
    internal static Task<string?> OpenHistoryAsync()
        => OpenAsync(_historyExtension);

    /// <summary>
    /// Chooses an archive destination. The history store enforces creation without replacement.
    /// </summary>
    /// <returns>The destination path or null after cancellation.</returns>
    internal static Task<string?> SaveHistoryAsync()
        => SaveAsync(_historyExtension, _historyName, _historyDescription);

    /// <summary>
    /// Identifies recoverable picker, file and text-decoding failures.
    /// </summary>
    /// <param name="error">The failure reported by Windows or the file reader.</param>
    /// <returns>Whether the editor should retain the current draft and allow retry.</returns>
    internal static bool IsReadFailure(Exception error)
        => error is IOException or InvalidOperationException or UnauthorizedAccessException or ArgumentException or System.Runtime.InteropServices.COMException;

    /// <summary>
    /// Checks the file size before decoding UTF-8 so an oversized or unreadable token cannot erase a draft.
    /// </summary>
    /// <param name="stream">An open, seekable file stream.</param>
    /// <param name="limit">The maximum number of bytes accepted.</param>
    /// <returns>The unvalidated contents, excluding the optional byte-order mark.</returns>
    internal static async Task<string> ReadTokenAsync(Stream stream, int limit)
    {
        if (stream.Length > limit)
            throw new InvalidDataException("The token exceeds the file size limit.");

        using StreamReader reader = new(stream, new UTF8Encoding(true, true), detectEncodingFromByteOrderMarks: false, leaveOpen: true);
        return await reader.ReadToEndAsync();
    }

    /// <summary>
    /// Opens one text file and reads a bounded draft for the calling editor.
    /// </summary>
    /// <param name="extension">The token extension, including the leading dot.</param>
    /// <param name="limit">The maximum number of bytes accepted.</param>
    /// <returns>The unvalidated text or null after cancellation.</returns>
    private static async Task<string?> OpenTokenAsync(string extension, int limit)
    {
        string? path = await OpenAsync(extension);
        if (path is null)
            return null;

        await using FileStream stream = File.OpenRead(path);
        return await ReadTokenAsync(stream, limit);
    }

    /// <summary>
    /// Opens the Windows single-file picker with the expected format.
    /// </summary>
    /// <param name="extension">The permitted file extension.</param>
    /// <returns>The selected path or null after cancellation.</returns>
    private static async Task<string?> OpenAsync(string extension)
    {
        FileOpenPicker picker = new(Owner) { SuggestedStartLocation = PickerLocationId.DocumentsLibrary };
        picker.FileTypeFilter.Add(extension);
        return (await picker.PickSingleFileAsync())?.Path;
    }

    /// <summary>
    /// Chooses a destination without creating or replacing it.
    /// </summary>
    /// <param name="extension">The permitted file extension.</param>
    /// <param name="name">The suggested base name.</param>
    /// <param name="description">The type description for the file format.</param>
    /// <returns>The selected path or null after cancellation.</returns>
    private static async Task<string?> SaveAsync(string extension, string name, string description)
    {
        FileSavePicker picker = new(Owner) { SuggestedStartLocation = PickerLocationId.DocumentsLibrary, SuggestedFileName = name, DefaultFileExtension = extension };
        picker.FileTypeChoices.Add(description, [extension]);
        return (await picker.PickSaveFileAsync())?.Path;
    }
}
