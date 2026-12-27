namespace FaxTracker.Core.Ui.Theme
{
    public enum UiBreakpoint
    {
        Compact,
        Medium,
        Expanded
    }

    public static class UiBreakpoints
    {
        public const int MediumMinWidth = 1100;
        public const int ExpandedMinWidth = 1440;

        public static UiBreakpoint For(int width)
        {
            if (width < MediumMinWidth)
                return UiBreakpoint.Compact;
            if (width < ExpandedMinWidth)
                return UiBreakpoint.Medium;
            return UiBreakpoint.Expanded;
        }
    }
}
