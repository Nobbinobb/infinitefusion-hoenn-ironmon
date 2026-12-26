namespace Ironmon.Tracker.UI.Components;

/// <summary>
/// Identifies the outline icons shared by redesigned views.
/// </summary>
public enum UiIconKind
{
    /// <summary>
    /// Identifies automatic random selection.
    /// </summary>
    Shuffle = 0,

    /// <summary>
    /// Identifies branching relationships.
    /// </summary>
    Branch = 1,

    /// <summary>
    /// Identifies an image library.
    /// </summary>
    Images = 2,

    /// <summary>
    /// Identifies favorites.
    /// </summary>
    Heart = 3,

    /// <summary>
    /// Identifies exporting data.
    /// </summary>
    Upload = 4,

    /// <summary>
    /// Identifies importing data.
    /// </summary>
    Download = 5,

    /// <summary>
    /// Identifies a successful or available state.
    /// </summary>
    CheckCircle = 6,

    /// <summary>
    /// Identifies an unavailable state.
    /// </summary>
    Circle = 7,

    /// <summary>
    /// Identifies opening a file.
    /// </summary>
    FolderOpen = 8,

    /// <summary>
    /// Identifies opening additional detail.
    /// </summary>
    ArrowUpRight = 9,

    /// <summary>
    /// Identifies continuing to the next action.
    /// </summary>
    ArrowRight = 10,

    /// <summary>
    /// Identifies copying content.
    /// </summary>
    Copy = 11,

    /// <summary>
    /// Identifies saving a file.
    /// </summary>
    FileDown = 12,

    /// <summary>
    /// Identifies seeded-run sharing.
    /// </summary>
    Sprout = 13,

    /// <summary>
    /// Identifies a signed access token.
    /// </summary>
    Key = 14,

    /// <summary>
    /// Identifies diagnostic tools.
    /// </summary>
    Wrench = 15,

    /// <summary>
    /// Identifies validated access.
    /// </summary>
    ShieldCheck = 16,

    /// <summary>
    /// Identifies a granted permission.
    /// </summary>
    Check = 17,

    /// <summary>
    /// Identifies a permission implied by another grant.
    /// </summary>
    Included = 18,

    /// <summary>
    /// Identifies supplementary information.
    /// </summary>
    Info = 19,

    /// <summary>
    /// Identifies removal.
    /// </summary>
    Trash = 20,

    /// <summary>
    /// Identifies health recovery items.
    /// </summary>
    HeartPulse = 21,

    /// <summary>
    /// Identifies status and move-point recovery items.
    /// </summary>
    Pill = 22,

    /// <summary>
    /// Identifies general utility items.
    /// </summary>
    Backpack = 23,

    /// <summary>
    /// Identifies evolution items with a leaf engraved in a stone.
    /// </summary>
    EvolutionStone = 24,

    /// <summary>
    /// Identifies capture balls.
    /// </summary>
    Ball = 25,

    /// <summary>
    /// Identifies technical machines.
    /// </summary>
    Disc = 26,

    /// <summary>
    /// Identifies consumable battle boosts.
    /// </summary>
    Lightning = 27,

    /// <summary>
    /// Identifies held combat items.
    /// </summary>
    Swords = 28,

    /// <summary>
    /// Identifies concealed information.
    /// </summary>
    Question = 29,

    /// <summary>
    /// Identifies collapsed sections or forward paging.
    /// </summary>
    ChevronRight = 30,

    /// <summary>
    /// Identifies expanded sections.
    /// </summary>
    ChevronDown = 31,

    /// <summary>
    /// Identifies backward paging.
    /// </summary>
    ChevronLeft = 32,

    /// <summary>
    /// Identifies cave encounters.
    /// </summary>
    Mountain = 33,

    /// <summary>
    /// Identifies water encounters.
    /// </summary>
    Waves = 34,

    /// <summary>
    /// Identifies fishing encounters.
    /// </summary>
    Fish = 35,

    /// <summary>
    /// Identifies special encounter methods.
    /// </summary>
    Sparkles = 36,

    /// <summary>
    /// Identifies cross-environment combinations.
    /// </summary>
    Merge = 37,

    /// <summary>
    /// Identifies resetting a selection or retrying work.
    /// </summary>
    Reset = 38,

    /// <summary>
    /// Identifies preparing a set of lookup data.
    /// </summary>
    Layers = 39,

    /// <summary>
    /// Identifies archived runs.
    /// </summary>
    Archive = 40,

    /// <summary>
    /// Identifies save-file histories.
    /// </summary>
    Files = 41,

    /// <summary>
    /// Identifies run statistics.
    /// </summary>
    Chart = 42,

    /// <summary>
    /// Identifies world areas.
    /// </summary>
    Map = 43,

    /// <summary>
    /// Identifies Pokémon search.
    /// </summary>
    Search = 44,

    /// <summary>
    /// Identifies active play time.
    /// </summary>
    Clock = 45,

    /// <summary>
    /// Identifies the highest level reached.
    /// </summary>
    TrendingUp = 46,

    /// <summary>
    /// Identifies badges earned.
    /// </summary>
    Award = 47,

    /// <summary>
    /// Identifies clearing a field or closing a surface.
    /// </summary>
    Close = 48,

    /// <summary>
    /// Identifies granting an inventory item.
    /// </summary>
    PackagePlus = 49,

    /// <summary>
    /// Identifies a connected data source.
    /// </summary>
    Plug = 50,

    /// <summary>
    /// Identifies structured state data.
    /// </summary>
    Database = 51,

    /// <summary>
    /// Identifies expanding the graph window.
    /// </summary>
    Expand = 52,

    /// <summary>
    /// Identifies restoring the compact graph window.
    /// </summary>
    Shrink = 53,

    /// <summary>
    /// Identifies centering the graph viewport.
    /// </summary>
    Crosshair = 54,

    /// <summary>
    /// Identifies increasing graph magnification.
    /// </summary>
    Plus = 55,

    /// <summary>
    /// Identifies decreasing graph magnification.
    /// </summary>
    Minus = 56,

    /// <summary>
    /// Identifies a favorite starter.
    /// </summary>
    Star = 57,

    /// <summary>
    /// Identifies the random starter pick.
    /// </summary>
    Dice = 58,

    /// <summary>
    /// Identifies a restricted selection.
    /// </summary>
    Lock = 59,

    /// <summary>
    /// Identifies the home icon.
    /// </summary>
    Home = 60,

    /// <summary>
    /// Identifies the history icon.
    /// </summary>
    History = 61,

    /// <summary>
    /// Identifies the trophy icon.
    /// </summary>
    Trophy = 62,

    /// <summary>
    /// Identifies the clipboard icon.
    /// </summary>
    Clipboard = 63,

    /// <summary>
    /// Identifies the gear icon.
    /// </summary>
    Gear = 64,

    /// <summary>
    /// Identifies the moon icon.
    /// </summary>
    Moon = 65,

    /// <summary>
    /// Identifies the person icon.
    /// </summary>
    Person = 66,

    /// <summary>
    /// Identifies the team icon.
    /// </summary>
    Team = 67,

    /// <summary>
    /// Identifies the pin icon.
    /// </summary>
    Pin = 68,

    /// <summary>
    /// Identifies the bookmark icon.
    /// </summary>
    Bookmark = 69,

    /// <summary>
    /// Identifies the bookmarkplus icon.
    /// </summary>
    BookmarkPlus = 70,

    /// <summary>
    /// Identifies the pencil icon.
    /// </summary>
    Pencil = 71,

    /// <summary>
    /// Identifies the warning icon.
    /// </summary>
    Warning = 72,

    /// <summary>
    /// Identifies the leaf icon.
    /// </summary>
    Leaf = 73,

    /// <summary>
    /// Identifies the share icon.
    /// </summary>
    Share = 74,

    /// <summary>
    /// Identifies the chevronup icon.
    /// </summary>
    ChevronUp = 75,

    /// <summary>
    /// Identifies a game already running.
    /// </summary>
    Gamepad = 76,

    /// <summary>
    /// Indicates an unavailable remote service.
    /// </summary>
    CloudOff = 77,

    /// <summary>
    /// Indicates evolution graph.
    /// </summary>
    Hierarchy = 78,

    /// <summary>
    /// Indicates overworld.
    /// </summary>
    Trees = 79,

    /// <summary>
    /// Indicates game session.
    /// </summary>
    Power = 80,

    /// <summary>
    /// Indicates painted scenery.
    /// </summary>
    Palette = 81,

    /// <summary>
    /// Indicates pixel art.
    /// </summary>
    PixelArt = 82,

    /// <summary>
    /// Indicates synchronization.
    /// </summary>
    Refresh = 83,

    /// <summary>
    /// Indicates movement controls.
    /// </summary>
    Move = 84,

    /// <summary>
    /// Indicates field controls.
    /// </summary>
    Footprints = 85,

    /// <summary>
    /// Indicates menu controls.
    /// </summary>
    Panels = 86,

    /// <summary>
    /// Indicates tracker controls.
    /// </summary>
    Monitor = 87,

    /// <summary>
    /// Indicates system controls.
    /// </summary>
    Sliders = 88,

    /// <summary>
    /// Indicates binding selection.
    /// </summary>
    Pointer = 89,

    /// <summary>
    /// Indicates reordering.
    /// </summary>
    DragHandle = 90,

    /// <summary>
    /// Indicates speed links.
    /// </summary>
    Link = 91,

    /// <summary>
    /// Indicates worn clothing.
    /// </summary>
    Shirt = 92,

    /// <summary>
    /// Indicates an encrypted file.
    /// </summary>
    FileLock = 93,

    /// <summary>
    /// Indicates export to a file.
    /// </summary>
    FileExport = 94,

    /// <summary>
    /// Indicates import from a file.
    /// </summary>
    FileImport = 95,

    /// <summary>
    /// Runtime diagnostics.
    /// </summary>
    Pulse = 96,

    /// <summary>
    /// Protocol activity.
    /// </summary>
    RadioTower = 97,

    /// <summary>
    /// Generator fingerprint.
    /// </summary>
    Fingerprint = 98,

    /// <summary>
    /// Item pool.
    /// </summary>
    Package = 99,

    /// <summary>
    /// Banned result.
    /// </summary>
    Ban = 100,

    /// <summary>
    /// Pause.
    /// </summary>
    Pause = 101,

    /// <summary>
    /// Event filter.
    /// </summary>
    Filter = 102,

    /// <summary>
    /// Access unavailable.
    /// </summary>
    ShieldAlert = 103,

    /// <summary>
    /// Unfusion.
    /// </summary>
    Split = 104,

    /// <summary>
    /// Identifies release notes.
    /// </summary>
    Notebook = 105,

    /// <summary>
    /// Marks an inline error.
    /// </summary>
    CircleAlert = 106,

    /// <summary>
    /// Identifies a successfully loaded file.
    /// </summary>
    FileCheck = 107
}
