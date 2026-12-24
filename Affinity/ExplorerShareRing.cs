using System;
using System.Windows;
using System.Windows.Media;

namespace Affinity
{
    internal static class ExplorerRingGeometry
    {
        internal static double SweepDegrees(double? percent) =>
            Math.Max(0, Math.Min(100, percent ?? 0)) * 3.6;
    }

    public sealed class ExplorerShareRing : FrameworkElement
    {
        public static readonly DependencyProperty SharePercentProperty = DependencyProperty.Register(
            nameof(SharePercent), typeof(double?), typeof(ExplorerShareRing),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

        public static readonly DependencyProperty StrokeProperty = DependencyProperty.Register(
            nameof(Stroke), typeof(Brush), typeof(ExplorerShareRing),
            new FrameworkPropertyMetadata(AffinityPalette.Lime, FrameworkPropertyMetadataOptions.AffectsRender));

        public static readonly DependencyProperty RingBackgroundProperty = DependencyProperty.Register(
            nameof(RingBackground), typeof(Brush), typeof(ExplorerShareRing),
            new FrameworkPropertyMetadata(Brushes.DimGray, FrameworkPropertyMetadataOptions.AffectsRender));

        public Brush RingBackground
        {
            get => (Brush)GetValue(RingBackgroundProperty);
            set => SetValue(RingBackgroundProperty, value);
        }

        public double? SharePercent
        {
            get => (double?)GetValue(SharePercentProperty);
            set => SetValue(SharePercentProperty, value);
        }

        public Brush Stroke
        {
            get => (Brush)GetValue(StrokeProperty);
            set => SetValue(StrokeProperty, value);
        }

        protected override void OnRender(DrawingContext context)
        {
            base.OnRender(context);
            if (!SharePercent.HasValue)
                return;

            double thickness = 7;
            double radius = (Math.Min(ActualWidth, ActualHeight) - thickness) / 2;
            if (radius <= 0)
                return;

            var center = new Point(ActualWidth / 2, ActualHeight / 2);
            context.DrawEllipse(null, new Pen(RingBackground, thickness),
                center, radius, radius);
            double sweep = ExplorerRingGeometry.SweepDegrees(SharePercent);
            if (sweep > 0)
                AffinityDonutChart.DrawSegment(context, center, radius, thickness, new AffinityDonutSegment(0, sweep), Stroke);
        }
    }
}
