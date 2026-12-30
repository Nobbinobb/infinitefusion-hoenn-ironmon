namespace Ironmon.Tracker.Connection.Nicknames;

/// <summary>
/// Selects optional context shared with the authenticated nickname provider.
/// </summary>
[Flags]
public enum NicknameFields
{
    /// <summary>
    /// Only the required slot identifiers.
    /// </summary>
    None = 0,

    /// <summary>
    /// Species and form.
    /// </summary>
    Species = 1,

    /// <summary>
    /// Current level.
    /// </summary>
    Level = 2,

    /// <summary>
    /// Elemental types.
    /// </summary>
    Types = 4,

    /// <summary>
    /// Whether the Pokémon is fused.
    /// </summary>
    Fusion = 8,

    /// <summary>
    /// Gender.
    /// </summary>
    Gender = 16,

    /// <summary>
    /// Nature.
    /// </summary>
    Nature = 32,

    /// <summary>
    /// Shiny status.
    /// </summary>
    Shiny = 64,

    /// <summary>
    /// Species height.
    /// </summary>
    Height = 128,

    /// <summary>
    /// Species weight.
    /// </summary>
    Weight = 256,

    /// <summary>
    /// Egg groups.
    /// </summary>
    EggGroups = 512,

    /// <summary>
    /// Pokédex category.
    /// </summary>
    Category = 1024,

    /// <summary>
    /// Already revealed fusion components.
    /// </summary>
    Components = 2048,

    /// <summary>
    /// The basic sharing preset.
    /// </summary>
    Basic = Species | Level | Types | Fusion,

    /// <summary>
    /// All selectable fields.
    /// </summary>
    Full = Basic | Gender | Nature | Shiny | Height | Weight | EggGroups | Category | Components
}
