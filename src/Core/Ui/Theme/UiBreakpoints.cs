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
        public const int MediumMinWidth = 960;
        public const int ExpandedMinWidth = 1280;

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
