using System.Text.Json;

namespace Ironmon.Tracker.Connection.Nicknames;

/// <summary>
/// Projects game data onto the nickname wire contract and validates provider replies.
/// </summary>
internal static class NicknameMessages
{
    private const string _request = "request";
    private const string _result = "result";
    private const string _suggestion = "suggestion";
    private const string _pass = "pass";
    private const string _type = "type";
    private const string _id = "id";
    private const string _names = "names";
    private const string _slot = "slot";
    private const string _name = "name";
    private const string _species = "species";
    private const string _form = "form";
    private const string _level = "level";
    private const string _types = "types";
    private const string _fusion = "fusion";
    private const string _gender = "gender";
    private const string _nature = "nature";
    private const string _shiny = "shiny";
    private const string _height = "height";
    private const string _weight = "weight";
    private const string _eggGroups = "egg_groups";
    private const string _category = "category";
    private const string _components = "components";

    /// <summary>
    /// Checks the sender's target and member shape before reaching the provider.
    /// </summary>
    /// <param name="request">The attempt received from the game.</param>
    /// <returns>Whether all members and targets have unique one-based slot numbers.</returns>
    internal static bool IsValid(NicknameRequest request)
    {
        if (request.Members.ValueKind != JsonValueKind.Array || request.Members.GetArrayLength() is not (1 or 2))
            return false;

        int count = request.Members.GetArrayLength();
        if (request.Targets is not { Length: 1 or 2 } || request.Targets.Distinct().Count() != request.Targets.Length || request.Targets.Any(slot => slot < 1 || slot > count))
            return false;

        int expected = 0;
        foreach (JsonElement member in request.Members.EnumerateArray())
        {
            if (member.ValueKind != JsonValueKind.Object || !member.TryGetProperty(_slot, out JsonElement slot)
                || slot.ValueKind != JsonValueKind.Number || !slot.TryGetInt32(out int index) || index != ++expected)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Creates a request without game identifiers, private rules or unselected member data.
    /// </summary>
    /// <param name="request">The validated request with a fresh app-facing identifier.</param>
    /// <param name="settings">The privacy and timing snapshot for this attempt.</param>
    /// <returns>One JSON object without the line feed.</returns>
    internal static string Request(NicknameRequest request, NicknameSettings settings)
    {
        var members = request.Members.EnumerateArray().Select(member => Share(member, settings.Sharing));
        return JsonSerializer.Serialize(new { type = _request, id = request.Id, targets = request.Targets, members, max_length = NicknameReplacement.NameLimit, response_seconds = settings.ResponseSeconds }, TrackerJson.Options);
    }

    /// <summary>
    /// Creates an outcome containing only the opaque attempt identifier, decision and affected slots.
    /// </summary>
    /// <param name="id">The app-facing attempt identifier.</param>
    /// <param name="status">The decision for the specified slots.</param>
    /// <param name="slots">The settled one-based slots.</param>
    /// <returns>One JSON object, or null for an unknown result.</returns>
    internal static string? Result(string id, string status, int[] slots)
    {
        return status is NicknameCompletion.Applied or NicknameCompletion.Cancelled or NicknameCompletion.Rejected or NicknameCompletion.Timeout or NicknameCompletion.Passed or NicknameCompletion.Rerolled or NicknameCompletion.Skipped
            ? JsonSerializer.Serialize(new { type = _result, id, status, slots }, TrackerJson.Options)
            : null;
    }

    /// <summary>
    /// Reads the correlation identifier of a supported provider message.
    /// </summary>
    /// <param name="root">A complete provider frame.</param>
    /// <returns>The opaque identifier or null for unsupported traffic.</returns>
    internal static string? ResponseId(JsonElement root)
    {
        return root.ValueKind == JsonValueKind.Object && root.TryGetProperty(_type, out JsonElement type)
            && type.ValueKind == JsonValueKind.String && type.GetString() is _pass or _suggestion
            && root.TryGetProperty(_id, out JsonElement id) && id.ValueKind == JsonValueKind.String
            ? id.GetString()
            : null;
    }

    /// <summary>
    /// Requires all requested slots exactly once before applying exact, case-sensitive replacements.
    /// </summary>
    /// <param name="root">The provider response for this attempt.</param>
    /// <param name="targets">The expected one-based slot numbers.</param>
    /// <param name="settings">The correction snapshot for this attempt.</param>
    /// <returns>A suggestion, explicit pass or structurally invalid reply.</returns>
    internal static NicknameReply Read(JsonElement root, int[] targets, NicknameSettings settings)
    {
        if (root.GetProperty(_type).GetString() == _pass)
            return new(root.TryGetProperty(_names, out _) ? NicknameReplyStatus.Invalid : NicknameReplyStatus.Passed, []);

        if (!root.TryGetProperty(_names, out JsonElement names) || names.ValueKind != JsonValueKind.Array || names.GetArrayLength() != targets.Length)
            return new(NicknameReplyStatus.Invalid, []);

        NicknameSuggestion[] results = new NicknameSuggestion[targets.Length];
        foreach (JsonElement item in names.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object || !item.TryGetProperty(_slot, out JsonElement index)
                || index.ValueKind != JsonValueKind.Number || !index.TryGetInt32(out int slot)
                || !item.TryGetProperty(_name, out JsonElement name) || name.ValueKind != JsonValueKind.String)
            {
                return new(NicknameReplyStatus.Invalid, []);
            }

            int position = Array.IndexOf(targets, slot);
            string original = name.GetString()!;
            if (position < 0 || results[position] is not null || !NicknameReplacement.IsSafeSuggestion(original))
                return new(NicknameReplyStatus.Invalid, []);

            NicknameReplacement? rule = settings.Replacements.FirstOrDefault(r => r.Suggestion == original && r.CanSave());
            string? replacement = settings.UseReplacements ? rule?.Replacement : null;
            string? prior = !settings.UseReplacements && settings.Memory != NicknameMemory.Never ? rule?.Replacement : null;
            results[position] = new(slot, original, replacement ?? original.Normalize(), replacement is not null, prior);
        }

        return new(NicknameReplyStatus.Suggested, results);
    }

    /// <summary>
    /// Allows only known, selected fields with the expected primitive shape.
    /// </summary>
    /// <param name="member">A single game member.</param>
    /// <param name="fields">Fields selected for the external provider.</param>
    /// <returns>The provider-visible context for this slot.</returns>
    private static Dictionary<string, JsonElement> Share(JsonElement member, NicknameFields fields)
    {
        Dictionary<string, JsonElement> context = new(StringComparer.Ordinal) { [_slot] = member.GetProperty(_slot) };
        foreach (JsonProperty property in member.EnumerateObject())
        {
            JsonElement value = property.Value;
            NicknameFields field = property.Name switch
            {
                _species when value.ValueKind == JsonValueKind.String => NicknameFields.Species,
                _form when IsInteger(value) => NicknameFields.Species,
                _level when IsInteger(value) => NicknameFields.Level,
                _types when IsStrings(value) => NicknameFields.Types,
                _fusion when value.ValueKind is JsonValueKind.True or JsonValueKind.False => NicknameFields.Fusion,
                _gender when value.ValueKind == JsonValueKind.String => NicknameFields.Gender,
                _nature when value.ValueKind == JsonValueKind.String => NicknameFields.Nature,
                _shiny when value.ValueKind is JsonValueKind.True or JsonValueKind.False => NicknameFields.Shiny,
                _height when IsInteger(value) => NicknameFields.Height,
                _weight when IsInteger(value) => NicknameFields.Weight,
                _eggGroups when IsStrings(value) => NicknameFields.EggGroups,
                _category when value.ValueKind == JsonValueKind.String => NicknameFields.Category,
                _components when IsStrings(value) => NicknameFields.Components,
                _ => NicknameFields.None
            };

            if ((fields & field) != 0)
                context[property.Name] = value;
        }

        return context;
    }

    /// <summary>
    /// Checks an integer context field.
    /// </summary>
    /// <param name="value">Candidate value.</param>
    /// <returns>Whether the value is an integer.</returns>
    private static bool IsInteger(JsonElement value)
        => value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out _);

    /// <summary>
    /// Rejects nested object data from fields containing lists of species, types or groups.
    /// </summary>
    /// <param name="value">Candidate value.</param>
    /// <returns>Whether each item is text.</returns>
    private static bool IsStrings(JsonElement value)
        => value.ValueKind == JsonValueKind.Array && value.EnumerateArray().All(item => item.ValueKind == JsonValueKind.String);
}
