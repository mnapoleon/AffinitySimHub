using System.Windows;
using System.Windows.Media;

namespace Affinity
{
    internal static class AffinityPalette
    {
        // Keep the overlay lime and the original track blue shared with the menu icon.
        internal static readonly Brush Lime = CreateBrush("#C2FB57");
        private static readonly Brush Blue = CreateBrush("#56C9FC");
        private static readonly DrawingImage LimeMark = CreateMark(Lime);
        private static readonly DrawingImage BlueMark = CreateMark(Blue);

        internal static ImageSource GetMark(bool classic) => classic ? BlueMark : LimeMark;

        internal static ResourceDictionary CreateResources(bool classic)
        {
            Brush Pick(string standard, string original) => CreateBrush(classic ? original : standard);
            Brush chart = classic ? CreateBrush("#2CB7F0") : Lime;
            Brush[] segments =
            {
                chart,
                CreateBrush("#F4A340"),
                Pick("#52C9A0", "#76C77A"),
                CreateBrush("#D888D6"),
                CreateBrush("#F17474")
            };

            return new ResourceDictionary
            {
                // SimHub and MahApps resolve these keys locally within the Affinity view.
                ["AccentBaseColorBrush"] = classic ? CreateBrush("#119EDA") : Lime,
                ["AccentColorBrush"] = Pick("#506831", "#CC119EDA"),
                ["AccentColorBrush3"] = Pick("#41572B", "#66119EDA"),
                ["AccentSelectedColorBrush"] = Brushes.White,
                ["HighlightBrush"] = Pick("#B4EB51", "#086F9E"),
                ["SelectedTabText"] = Pick("#16200E", "#FFFFFF"),
                ["TrackAccent"] = classic ? Blue : Lime,
                ["CarAccent"] = Pick("#C4ADFF", "#FFBD73"),
                ["CarSelection"] = Pick("#433856", "#483B2E"),
                ["CarMode"] = Pick("#564575", "#694626"),
                ["AccentLabel"] = Pick("#D8FFA0", "#9ADFFF"),
                ["AccentSelection"] = Pick("#3B502A", "#254355"),
                ["AccentHover"] = Pick("#374331", "#394149"),
                ["AccentBanner"] = Pick("#283425", "#25323C"),
                ["PanelHeaderBrush"] = Pick("#333A31", "#30363B"),
                ["PanelBrush"] = Pick("#292D29", "#282B2E"),
                ["PanelBorder"] = Pick("#434A41", "#41454A"),
                ["DividerBrush"] = Pick("#4E5A48", "#48515A"),
                ["RowBorder"] = Pick("#3C4239", "#393D42"),
                ["ColumnHeader"] = Pick("#232723", "#222528"),
                ["ModeBackground"] = Pick("#1F221E", "#1E2022"),
                ["ModeText"] = Pick("#CBD3C5", "#C4CCD3"),
                ["CaptionBrush"] = Pick("#C2CCBD", "#BCC5CE"),
                ["DisabledLabel"] = Pick("#ADB6A8", "#A6AFB8"),
                ["BarBackground"] = Pick("#424940", "#404449"),
                ["RingBackground"] = Pick("#4E5A48", "#444B51"),
                ["ChartAccent"] = chart,
                ["LegendPercentage"] = Pick("#D8FFA0", "#89D9FF"),
                ["DonutBrushes"] = segments,
                ["DonutSecond"] = segments[1],
                ["DonutThird"] = segments[2],
                ["DonutFourth"] = segments[3],
                ["DonutFifth"] = segments[4]
            };
        }

        private static Brush CreateBrush(string color)
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
            brush.Freeze();
            return brush;
        }

        private static DrawingImage CreateMark(Brush brush)
        {
            var mark = new DrawingImage(new GeometryDrawing(brush, null,
                Geometry.Parse("M0,16 L11,0 H18 L7,16 Z M10,16 L21,0 H25 L31,16 H24 L21,8 L16,16 Z")));
            mark.Freeze();
            return mark;
        }
    }
}
