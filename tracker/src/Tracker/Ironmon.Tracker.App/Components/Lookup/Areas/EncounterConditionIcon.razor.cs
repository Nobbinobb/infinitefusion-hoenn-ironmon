using Microsoft.AspNetCore.Components;

namespace Ironmon.Tracker.App.Components.Lookup.Areas;

/// <summary>
/// Renders symbols for the live encounter menus and their summaries.
/// </summary>
public partial class EncounterConditionIcon
{
    /// <summary>
    /// Line artwork for a same-table fusion.
    /// </summary>
    internal const string Fusions = "M6 21V9a9 9 0 0 0 9 9M9 6a3 3 0 1 1-6 0a3 3 0 1 1 6 0M21 18a3 3 0 1 1-6 0a3 3 0 1 1 6 0";

    /// <summary>
    /// Identifies mixed pairs in both the method selector and the rate menu.
    /// </summary>
    internal const string MixedPairs = "M18 14l4 4-4 4M18 2l4 4-4 4M2 18h2a4 4 0 0 0 3.3-1.7l5.4-8.6A4 4 0 0 1 16 6h6M2 6h2a4 4 0 0 1 3.6 2.2M22 18h-6a4 4 0 0 1-3.3-1.8l-.4-.5";

    /// <summary>
    /// Returns the symbol for an encounter method.
    /// </summary>
    /// <param name="kind">The icon associated with this method.</param>
    /// <returns>The line artwork or null to use the standard icon.</returns>
    internal static string? MethodPath(UiIconKind kind)
    {
        return kind switch
        {
            UiIconKind.Merge => MixedPairs,
            UiIconKind.Sprout => "M14 9.5V7a4 4 0 0 1 4-4h1.5a.5.5 0 0 1 .5.5V5a4 4 0 0 1-4 4 4 4 0 0 0-4 4c0 2 1 3 1 5a5 5 0 0 1-1 3M4 9a5 5 0 0 1 8 4 5 5 0 0 1-8-4M5 21h14",
            UiIconKind.Waves => "M2 6q2.5 2 5 0t5 0 5 0 5 0M2 12q2.5 2 5 0t5 0 5 0 5 0M2 18q2.5 2 5 0t5 0 5 0 5 0",
            UiIconKind.Fish => "M6.5 12C8 5 20 3 22 12c-2 9-14 7-15.5 0ZM18 12v.5M16 18a10 10 0 0 1 0-12M7 11Q7 6 3 5.5A7 7 0 0 0 3 12a7 7 0 0 0 0 6.5Q7 18 7 13M11 7l-3-4h6l2 3M16 18l-2 3H9l2-4",
            _ => null
        };
    }

    /// <summary>
    /// Gets or sets the line artwork for the condition.
    /// </summary>
    [Parameter, EditorRequired]
    public required string Path { get; set; }
}
