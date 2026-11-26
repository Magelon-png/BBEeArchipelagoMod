namespace BbEeArchipelagoMod.Client;

/// <summary>
/// The subset of the Archipelago palette used for coloured chat/log rendering. The
/// values mirror <c>Archipelago.MultiClient.Net.Colors.PaletteColor</c>; the UI maps
/// each one to a TMP colour tag. Kept in its own library-free file so the UI log and
/// the tests compile without the Archipelago client assembly.
/// </summary>
public enum ApMessageColor
{
    Default,
    White,
    Black,
    Red,
    Green,
    Blue,
    Cyan,
    Magenta,
    Yellow,
    SlateBlue,
    Salmon,
    Plum
}
