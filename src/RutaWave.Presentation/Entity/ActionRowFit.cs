namespace RutaWave.Presentation.Entity;

/// <summary>How the action row of a page stands: the first arrangement that fits, from the widest.</summary>
/// <param name="ShowsTitles">The buttons show their titles; otherwise their icons alone.</param>
/// <param name="IsOneLine">The trailing part (the filter) is on the line of the buttons; otherwise below them.</param>
public readonly record struct ActionRowFit(bool ShowsTitles, bool IsOneLine)
{
    /// <param name="available">The width of the row.</param>
    /// <param name="titled">The widths of the buttons with titles.</param>
    /// <param name="compact">Their widths with icons alone.</param>
    /// <param name="trailing">The width of the part at the end, 0 without one.</param>
    /// <param name="gap">The space between buttons; the trailing part stands at least three of them away.</param>
    /// <param name="wraps">The trailing part may go below.</param>
    public static ActionRowFit Of(
        double available, IReadOnlyList<double> titled, IReadOnlyList<double> compact, double trailing, double gap, bool wraps)
    {
        double end = trailing > 0 ? trailing + (3 * gap) : 0;
        double titledWidth = WidthOf(titled, gap);
        return titledWidth + end <= available ? new(true, true)
            : wraps && titledWidth <= available ? new(true, false)
            : !wraps || WidthOf(compact, gap) + end <= available ? new(false, true)
            : new(false, false);
    }

    private static double WidthOf(IReadOnlyList<double> buttons, double gap) => buttons.Sum() + (gap * Math.Max(buttons.Count - 1, 0));
}
