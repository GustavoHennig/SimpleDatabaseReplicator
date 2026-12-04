using Aprillz.MewUI;
using Aprillz.MewUI.Controls;

namespace SimpleDatabaseReplicator.UI
{
    /// <summary>
    /// Vector icon set for buttons, menus and toolbar commands. Every icon is an SVG path
    /// drawn on a 24x24 grid and stroked with the theme text color, so it scales cleanly on
    /// high DPI and follows light/dark theme changes.
    /// </summary>
    internal static class Icons
    {
        private const double StrokeWidth = 1.7;

        public static IconTemplate Add { get; } = Of("M12 5v14M5 12h14");
        public static IconTemplate Edit { get; } = Of("M12 20h9M16.5 3.5a2.1 2.1 0 0 1 3 3L7 19l-4 1 1-4Z");
        public static IconTemplate Duplicate { get; } = Of("M9 9h13v13H9zM5 15H4a2 2 0 0 1-2-2V4a2 2 0 0 1 2-2h9a2 2 0 0 1 2 2v1");
        public static IconTemplate Delete { get; } = Of("M3 6h18M8 6V4h8v2M19 6l-1 14H6L5 6M10 11v6M14 11v6");
        public static IconTemplate Home { get; } = Of("M3 11l9-8 9 8M5 10v10h5v-6h4v6h5V10");
        public static IconTemplate Play { get; } = Of("M7 4l13 8-13 8z");
        public static IconTemplate Stop { get; } = Of("M6 6h12v12H6z");
        public static IconTemplate Transfer { get; } = Of("M8 3L4 7l4 4M4 7h16M16 21l4-4-4-4M20 17H4");
        public static IconTemplate Eye { get; } = Of("M2 12s3.5-7 10-7 10 7 10 7-3.5 7-10 7S2 12 2 12zM12 9a3 3 0 1 0 0 6a3 3 0 1 0 0-6");
        public static IconTemplate Compare { get; } = Of("M3 5h7v14H3zM14 5h7v14h-7zM10 12h4");
        public static IconTemplate Script { get; } = Of("M14 2H6a2 2 0 0 0-2 2v16a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V8zM14 2v6h6M10 12l-2 2 2 2M14 12l2 2-2 2");
        public static IconTemplate Database { get; } = Of("M12 3c5 0 8 1.3 8 3s-3 3-8 3-8-1.3-8-3 3-3 8-3zM4 6v12c0 1.7 3 3 8 3s8-1.3 8-3V6M4 12c0 1.7 3 3 8 3s8-1.3 8-3");
        public static IconTemplate Settings { get; } = Of("M4 6h8M18 6h2M4 12h2M12 12h8M4 18h12M22 18h0M14 6a2 2 0 1 0 4 0a2 2 0 1 0-4 0M8 12a2 2 0 1 0 4 0a2 2 0 1 0-4 0M18 18a2 2 0 1 0 4 0a2 2 0 1 0-4 0");
        public static IconTemplate Import { get; } = Of("M12 3v12M7 10l5 5 5-5M4 19h16");
        public static IconTemplate Export { get; } = Of("M12 15V3M7 8l5-5 5 5M4 19h16");
        public static IconTemplate Globe { get; } = Of("M12 2a10 10 0 1 0 0 20a10 10 0 1 0 0-20M2 12h20M12 2c3 3 4 6.5 4 10s-1 7-4 10c-3-3-4-6.5-4-10s1-7 4-10");
        public static IconTemplate Info { get; } = Of("M12 2a10 10 0 1 0 0 20a10 10 0 1 0 0-20M12 16v-5M12 8h.01");
        public static IconTemplate Check { get; } = Of("M5 12l5 5L20 7");
        public static IconTemplate Close { get; } = Of("M6 6l12 12M18 6L6 18");
        public static IconTemplate Search { get; } = Of("M11 4a7 7 0 1 0 0 14a7 7 0 1 0 0-14M16 16l5 5");
        public static IconTemplate Refresh { get; } = Of("M21 12a9 9 0 1 1-2.6-6.4M21 3v6h-6");
        public static IconTemplate ExternalLink { get; } = Of("M14 4h6v6M20 4l-9 9M18 13v6a1 1 0 0 1-1 1H5a1 1 0 0 1-1-1V7a1 1 0 0 1 1-1h6");
        public static IconTemplate Lock { get; } = Of("M6 11h12v9H6zM9 11V7a3 3 0 0 1 6 0v4");
        public static IconTemplate Table { get; } = Of("M3 5h18v14H3zM3 10h18M9 10v9");
        public static IconTemplate Terminal { get; } = Of("M4 5h16v14H4zM7 9l3 3-3 3M13 15h4");
        public static IconTemplate Filter { get; } = Of("M3 5h18l-7 8v6l-4-2v-4z");
        public static IconTemplate Key { get; } = Of("M7.5 12a3.5 3.5 0 1 0 0 7a3.5 3.5 0 1 0 0-7M10 13L20 3M17 6l3 3M14 9l2 2");
        public static IconTemplate Link { get; } = Of("M9 15l6-6M10.5 6.5l2-2a4 4 0 0 1 5.7 5.7l-2 2M13.5 17.5l-2 2a4 4 0 0 1-5.7-5.7l2-2");
        public static IconTemplate Plug { get; } = Of("M9 7V3M15 7V3M6 7h12v4a6 6 0 0 1-12 0zM12 17v4");
        public static IconTemplate Folder { get; } = Of("M3 6a1 1 0 0 1 1-1h5l2 2h9a1 1 0 0 1 1 1v11a1 1 0 0 1-1 1H4a1 1 0 0 1-1-1z");
        public static IconTemplate Save { get; } = Of("M5 3h11l5 5v11a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2zM8 3v5h7V3M8 21v-7h8v7");
        public static IconTemplate Clock { get; } = Of("M12 2a10 10 0 1 0 0 20a10 10 0 1 0 0-20M12 6v6l4 2");
        public static IconTemplate Warning { get; } = Of("M12 3l10 18H2zM12 10v4M12 17h.01");
        public static IconTemplate ArrowUp { get; } = Of("M6 15l6-6 6 6");
        public static IconTemplate ArrowDown { get; } = Of("M6 9l6 6 6-6");
        public static IconTemplate Copy { get; } = Of("M9 9h13v13H9zM5 15H4a2 2 0 0 1-2-2V4a2 2 0 0 1 2-2h9a2 2 0 0 1 2 2v1M12 12h7M12 16h7");
        public static IconTemplate List { get; } = Of("M8 6h13M8 12h13M8 18h13M3 6h.01M3 12h.01M3 18h.01");
        public static IconTemplate Sun { get; } = Of("M12 8a4 4 0 1 0 0 8a4 4 0 1 0 0-8M12 2v2M12 20v2M2 12h2M20 12h2M4.9 4.9l1.4 1.4M17.7 17.7l1.4 1.4M4.9 19.1l1.4-1.4M17.7 6.3l1.4-1.4");
        public static IconTemplate Monitor { get; } = Of("M3 4h18v12H3zM8 20h8M12 16v4");
        public static IconTemplate Languages { get; } = Of("M4 5h8M8 3v2M6 5c0 5-2 7-4 8M7 7c1 3 3 5 5 6M13 21l4-9 4 9M14.5 18h5");
        public static IconTemplate Broom { get; } = Of("M15 3l6 6M12 6l6 6M12 6L4 20l14-8");

        /// <summary>
        /// Builds an icon template from SVG path data. The stroke is bound to the theme so
        /// the icon keeps contrast when the user switches between light and dark themes.
        /// </summary>
        public static IconTemplate Of(string pathData)
        {
            return new IconTemplate(size =>
            {
                var shape = new PathShape()
                    .Data(pathData)
                    .Width(size.Dip)
                    .Height(size.Dip);
                shape.Stretch(Stretch.Uniform);
                shape.WithTheme((theme, element) =>
                    ((PathShape)element).Stroke(theme.Palette.WindowText, StrokeWidth), true);
                return shape;
            });
        }
    }
}
