using Imago.Support.Drawing;

namespace Imago.DevConsole;

/// <summary>
/// The colors of the developer console.
/// </summary>
internal static class ConsoleColors
{
    public static readonly Color Background = TailwindColors.Slate900.WithAlpha(230f / 255f);
    public static readonly Color InputBackground = TailwindColors.Slate800;
    public static readonly Color Separator = TailwindColors.Slate700;
    public static readonly Color OutputText = TailwindColors.Slate300;
    public static readonly Color CommandText = TailwindColors.Slate100;
    public static readonly Color Prompt = TailwindColors.Emerald400;
    public static readonly Color ErrorText = TailwindColors.Red400;
    public static readonly Color PopupBackground = TailwindColors.Slate800;
    public static readonly Color PopupBorder = TailwindColors.Slate600;
    public static readonly Color PopupSelected = TailwindColors.Slate700;
    public static readonly Color PopupDescription = TailwindColors.Slate500;
}
