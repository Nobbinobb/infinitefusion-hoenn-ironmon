namespace Ironmon.Tracker.App.Components.Lookup;

/// <summary>
/// Presents the game's authored encounter tables and one-based source slots.
/// </summary>
internal static class EncounterSources
{
    private const string _tablePrefix = "Encounter.Table.";
    private const string _tableSlot = "Prism.Research.TableSlot";
    private const string _slot = "Encounter.SourceSlot";
    private const string _pair = "Encounter.SourcePair";
    private const string _orderedPair = "Encounter.OrderedSourcePair";

    /// <summary>
    /// Resolves an encounter method or condition without losing unfamiliar table identifiers.
    /// </summary>
    /// <param name="text">The tracker's localized strings.</param>
    /// <param name="type">The game's encounter table identifier.</param>
    /// <returns>The readable table name, or its identifier when no translation exists.</returns>
    internal static string Table(IStringLocalizer<TrackerResources> text, string type)
    {
        LocalizedString label = text[_tablePrefix + type];
        return label.ResourceNotFound ? type : label.Value;
    }

    /// <summary>
    /// Labels one authored slot or both draws of a fusion, naming a shared table only once.
    /// </summary>
    /// <param name="text">The tracker's localized strings.</param>
    /// <param name="firstType">The first encounter table identifier.</param>
    /// <param name="firstSlot">The first one-based slot number.</param>
    /// <param name="secondType">The partner table, or null when it is the first table.</param>
    /// <param name="secondSlot">The partner's one-based slot number, or null for a single encounter.</param>
    /// <param name="ordered">Whether the partner's odds are conditional on the first draw.</param>
    /// <returns>The source label with slot order and repeated draws preserved.</returns>
    internal static string Format(IStringLocalizer<TrackerResources> text, string firstType, int firstSlot, string? secondType = null, int? secondSlot = null, bool ordered = false)
    {
        string first = text[_tableSlot, Table(text, firstType), firstSlot];
        if (secondSlot is not int partner)
            return first;

        string second = string.IsNullOrEmpty(secondType) || secondType == firstType
            ? text[_slot, partner]
            : text[_tableSlot, Table(text, secondType), partner];
        return text[ordered ? _orderedPair : _pair, first, second];
    }
}
