using Ironmon.Tracker.App.Components.Common.Sprites;
using System.Globalization;

namespace Ironmon.Tracker.App.Components.Lookup.Areas;

/// <summary>
/// Resolves local trainer art using the public class key in a catalog entry.
/// </summary>
internal static class TrainerPortraitLoader
{
    private const string _entryKind = "trainer";
    private const string _leader = "Gym Leader";
    private const string _leaderPrefix = "LEADER_";
    private const string _battleGirl = "Battle Girl";
    private const string _crushGirl = "CRUSHGIRL";
    private const string _portrait = "Graphics/Trainers/{0}.png";
    private const string _player = "Graphics/Characters/player/";
    private const string _body = _player + "base/trainer/trainer_{0}.png";
    private const string _clothes = _player + "clothes/{0}/clothes_trainer_{0}.png";
    private const string _hair = _player + "hair/{0}/hair_trainer_{1}_{0}.png";
    private const string _hat = _player + "hat/{0}/hat_trainer_{0}.png";

    // Hoenn's TYPE_EXPERTS_APPEARANCES defines these six designers without standalone trainer PNGs.
    private const string _kanto = "ADVENTURER_KANTO", _leaf = "leaf", _boxBraids = "boxbraids", _ash = "ash";
    private const string _johto = "ADVENTURER_JOHTO", _kris = "kris", _lass = "lass", _gold = "gold";
    private const string _sinnoh = "ADVENTURER_SINNOH", _longSkirt = "longshirtskirt", _hime = "hime", _lucas = "lucasDPP";
    private const string _unova = "ADVENTURER_UNOVA", _red = "red", _nHair = "nhair", _hilbert = "hilbert";
    private const string _kalos = "ADVENTURER_KALOS", _ramos = "Ramos", _naveen = "naveen", _serena = "serena";
    private const string _alola = "ADVENTURER_ALOLA", _dress = "chimingdress", _cheryl = "cheryl", _selene = "seleneUSUM";
    private static readonly Dictionary<string, (int Skin, string Clothes, string Hair, int Version, string Hat, int HairHue)> _designers = new(StringComparer.Ordinal)
    {
        [_kanto] = (3, _leaf, _boxBraids, 4, _ash, 0),
        [_johto] = (5, _kris, _lass, 3, _gold, 50),
        [_sinnoh] = (6, _longSkirt, _hime, 1, _lucas, 0),
        [_unova] = (5, _red, _nHair, 1, _hilbert, 0),
        [_kalos] = (5, _ramos, _naveen, 2, _serena, 0),
        [_alola] = (4, _dress, _cheryl, 4, _selene, 0)
    };

    /// <summary>
    /// Loads a battle portrait or a designer's complete set of appearance layers, in paint order.
    /// </summary>
    /// <param name="gameRoot">The connected game installation directory, when available.</param>
    /// <param name="trainer">The area entry whose class identifies the artwork.</param>
    /// <returns>Image sources and hair hue in degrees, or no layers when artwork is incomplete.</returns>
    internal static (string[] Layers, int HairHue) Load(string? gameRoot, AreaTrainerEntryPayload trainer)
    {
        if (string.IsNullOrWhiteSpace(gameRoot))
            return ([], 0);

        string key = GetClassKey(trainer);
        if (key.Length == 0 || !key.All(character => char.IsAsciiLetterOrDigit(character) || character == '_'))
            return ([], 0);

        if (LocalSpriteLoader.Load(gameRoot, string.Format(CultureInfo.InvariantCulture, _portrait, key)) is { } portrait)
            return ([portrait], 0);

        if (!_designers.TryGetValue(key, out var designer))
            return ([], 0);

        string? body = LocalSpriteLoader.Load(gameRoot, string.Format(CultureInfo.InvariantCulture, _body, designer.Skin));
        string? clothes = LocalSpriteLoader.Load(gameRoot, string.Format(CultureInfo.InvariantCulture, _clothes, designer.Clothes));
        string? hair = LocalSpriteLoader.Load(gameRoot, string.Format(CultureInfo.InvariantCulture, _hair, designer.Hair, designer.Version));
        string? hat = LocalSpriteLoader.Load(gameRoot, string.Format(CultureInfo.InvariantCulture, _hat, designer.Hat));
        return body is not null && clothes is not null && hair is not null && hat is not null
            ? ([body, clothes, hair, hat], designer.HairHue)
            : ([], 0);
    }

    /// <summary>
    /// Reads the stable trainer:map:class:name key and preserves display-name matching for older entries without a class key.
    /// </summary>
    /// <param name="trainer">The public area trainer identity.</param>
    /// <returns>The class sprite key, or an empty string for a malformed catalog identifier.</returns>
    private static string GetClassKey(AreaTrainerEntryPayload trainer)
    {
        string[] fields = trainer.EntryId.Split(':', 4);
        if (fields.Length == 4)
        {
            return fields[0] == _entryKind && int.TryParse(fields[1], NumberStyles.None, CultureInfo.InvariantCulture, out int map)
                && map > 0 && (trainer.MapId == 0 || trainer.MapId == map) ? fields[2] : string.Empty;
        }

        return trainer.TrainerType switch
        {
            _leader => _leaderPrefix + trainer.TrainerName,
            _battleGirl => _crushGirl,
            _ => string.Concat(trainer.TrainerType.Where(character => character != ' ')).ToUpperInvariant()
        };
    }
}
