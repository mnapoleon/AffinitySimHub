using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Affinity;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Affinity.Tests
{
    [TestClass]
    public class AffinityUiStructureTests
    {
        [TestMethod]
        public void Overview_ExposesDrivingPatternsAndSharedRangeInsteadOfOldSections()
        {
            string xaml = ReadSource("AffinitySimHub.xaml");
            foreach (string heading in new[] { "Driving patterns", "Pattern observations", "When you drive", "Where your distance went" })
                Assert.IsTrue(xaml.Contains("Text=\"" + heading + "\""), heading);
            Assert.IsTrue(xaml.Contains("DataContext.PatternRangeOptions"));
            Assert.IsTrue(xaml.Contains("DataContext.SelectedPatternRangeKey"));
            Assert.IsTrue(xaml.Contains("SelectionChanged=\"PatternRangeSelectionChanged\""));
            foreach (string removed in new[] { "Recent highlights", "Game totals", "RecentHighlightsRangeSelectionChanged" })
                Assert.IsFalse(xaml.Contains(removed), removed + " should no longer be displayed.");
            Assert.IsFalse(ReadSource("AffinitySimHub.xaml.cs").Contains("RecentHighlightsRangeSelectionChanged"));
        }

        [TestMethod]
        public void Overview_BindsPatternCardsChartsAndComparisonToSnapshot()
        {
            string xaml = ReadSource("AffinitySimHub.xaml");
            foreach (string path in new[] { "DrivingPatternSnapshot", "HasSufficientData", "EmptyStateText", "Observations", "WeekdayBuckets", "TrackShares", "RelativeHeight", "Comparison.CurrentDistanceDisplay", "Comparison.DistanceChangeDisplay", "Comparison.CurrentSessionCountDisplay", "Comparison.SessionCountChangeDisplay", "Comparison.CurrentMedianDurationDisplay", "Comparison.MedianDurationChangeDisplay" })
                Assert.IsTrue(xaml.Contains(path), path);
        }

        [TestMethod]
        public void Overview_UsesNativeDonutLegendAndThreeSparklines()
        {
            XNamespace wpf = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
            XNamespace local = "clr-namespace:Affinity";
            XDocument document = XDocument.Parse(ReadSource("AffinitySimHub.xaml"));
            XElement distanceSection = document.Descendants(wpf + "TextBlock")
                .Single(element => (string)element.Attribute("Text") == "Where your distance went")
                .Parent;

            Assert.AreEqual("{Binding TrackShares}", (string)distanceSection.Descendants(local + "AffinityDonutChart").Single().Attribute("ItemsSource"));
            Assert.AreEqual(1, distanceSection.Descendants(wpf + "ItemsControl").Count(element => (string)element.Attribute("ItemsSource") == "{Binding TrackShares}"), "The track legend should remain visible.");
            Assert.AreEqual(0, distanceSection.Descendants(wpf + "ProgressBar").Count(), "The distance section should use the donut, not progress bars.");

            string[] expectedBindings =
            {
                "{Binding Comparison.DistanceTrendValues}",
                "{Binding Comparison.SessionCountTrendValues}",
                "{Binding Comparison.MedianDurationTrendValues}"
            };
            CollectionAssert.AreEquivalent(
                expectedBindings,
                document.Descendants(local + "AffinitySparkline").Select(element => (string)element.Attribute("Values")).ToArray());
        }

        [TestMethod]
        public void Overview_DonutLegendMatchesSegmentsAndSupportsNarrowLayouts()
        {
            string xaml = ReadSource("AffinitySimHub.xaml");
            string controls = ReadSource("AffinityPatternChartControls.cs");
            XNamespace wpf = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
            XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
            XElement distancePanel = XDocument.Parse(xaml).Descendants(wpf + "Border")
                .Single(element => (string)element.Attribute(x + "Name") == "DistancePatternPanel");

            Assert.IsTrue(xaml.Contains("AlternationCount=\"5\""), "Legend entries should cycle through the donut palette.");
            Assert.IsTrue(xaml.Contains("ItemsControl.AlternationIndex"));
            XElement legend = distancePanel.Descendants(wpf + "ItemsControl").Single();
            string[] legendColors = legend.Descendants(wpf + "Setter")
                .Where(element => (string)element.Attribute("Property") == "Tag")
                .Select(element => (string)element.Attribute("Value")).ToArray();
            string palette = controls.Split(new[] { "private static readonly Brush[] SegmentBrushes =" }, StringSplitOptions.None)[1].Split('}')[0];
            string[] segmentColors = Regex.Matches(palette, "#[0-9A-Fa-f]{6}").Cast<Match>().Select(match => match.Value).ToArray();
            CollectionAssert.AreEqual(segmentColors, legendColors, "Legend colors must match the donut segments in order.");
            Assert.AreEqual(5, segmentColors.Distinct().Count(), "Each track should have a distinct color.");
            Assert.IsFalse(distancePanel.ToString().Contains("Width=\"360\""), "The legend should not force a width wider than a narrow settings panel.");
            Assert.IsTrue(controls.Contains("leader.TrackDisplayName"), "The donut center should use the shorter track name.");
            Assert.IsTrue(controls.Contains("TextTrimming.CharacterEllipsis"), "Long center labels should stay on one line.");
        }

        [TestMethod]
        public void Overview_UsesEqualWidthRowsForEveryCardSection()
        {
            XNamespace wpf = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
            XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
            XNamespace local = "clr-namespace:Affinity";
            XDocument document = XDocument.Parse(ReadSource("AffinitySimHub.xaml"));

            XElement observations = document.Descendants(wpf + "ItemsControl")
                .Single(element => (string)element.Attribute(x + "Name") == "PatternObservationCards");
            Assert.AreEqual("{Binding Observations}", (string)observations.Attribute("ItemsSource"));
            Assert.AreEqual("0,0,-10,0", (string)observations.Attribute("Margin"), "The observation row should cancel the last card's right margin and align with the summary row.");
            XElement observationPanel = observations.Descendants(wpf + "ItemsPanelTemplate").Single();
            XElement observationGrid = observationPanel.Descendants(wpf + "UniformGrid").Single();
            Assert.AreEqual("1", (string)observationGrid.Attribute("Rows"));
            Assert.IsNull(observationGrid.Attribute("Columns"), "The grid should derive equal columns from the number of visible observation cards.");
            Assert.AreEqual(0, observationPanel.Descendants(wpf + "WrapPanel").Count());
            XElement observationCard = observations.Descendants(wpf + "DataTemplate").Single().Element(wpf + "Border");
            Assert.IsNull(observationCard.Attribute("Width"), "The one-row grid should size every visible observation card equally across the available width.");
            Assert.AreEqual("112", (string)observationCard.Attribute("MinHeight"));
            Assert.IsNull(observationCard.Attribute("Height"), "Observation text must be able to grow beyond the minimum card height.");

            XElement chartRow = document.Descendants(wpf + "UniformGrid")
                .Single(element => (string)element.Attribute(x + "Name") == "PatternChartRow");
            Assert.AreEqual("1", (string)chartRow.Attribute("Rows"));
            Assert.IsNull(chartRow.Attribute("Columns"), "The chart row should derive equal columns from its card count.");
            Assert.AreEqual("0,8,-10,0", (string)chartRow.Attribute("Margin"));
            XElement[] chartCards = chartRow.Elements(wpf + "Border").ToArray();
            Assert.AreEqual(2, chartCards.Length);
            Assert.IsTrue(chartCards.All(card => card.Attribute("Width") == null));
            Assert.IsTrue(chartCards.All(card => (string)card.Attribute("Margin") == "0,0,10,12"));
            XElement weekdayPanel = chartRow.Elements(wpf + "Border")
                .Single(element => (string)element.Attribute(x + "Name") == "WeekdayPatternPanel");
            XElement distancePanel = chartRow.Elements(wpf + "Border")
                .Single(element => (string)element.Attribute(x + "Name") == "DistancePatternPanel");
            Assert.AreEqual(1, weekdayPanel.Descendants(wpf + "ItemsControl").Count(element => (string)element.Attribute("ItemsSource") == "{Binding WeekdayBuckets}"));
            Assert.AreEqual("{Binding TrackShares}", (string)distancePanel.Descendants(local + "AffinityDonutChart").Single().Attribute("ItemsSource"));
            Assert.AreEqual(1, distancePanel.Descendants(wpf + "ItemsControl").Count(element => (string)element.Attribute("ItemsSource") == "{Binding TrackShares}"));

            XElement comparisonRow = document.Descendants(wpf + "UniformGrid")
                .Single(element => (string)element.Attribute(x + "Name") == "PatternComparisonRow");
            Assert.AreEqual("1", (string)comparisonRow.Attribute("Rows"));
            Assert.IsNull(comparisonRow.Attribute("Columns"), "The comparison row should derive equal columns from its card count.");
            Assert.AreEqual("0,0,-10,0", (string)comparisonRow.Attribute("Margin"));
            XElement[] comparisonCards = comparisonRow.Elements(wpf + "Border").ToArray();
            Assert.AreEqual(3, comparisonCards.Length);
            Assert.IsTrue(comparisonCards.All(card => card.Attribute("Width") == null));
            Assert.IsTrue(comparisonCards.All(card => (string)card.Attribute("Margin") == "0,0,10,10"));
            foreach (XElement card in comparisonCards)
            {
                Assert.AreEqual("204", (string)card.Attribute("MinHeight"));
                XElement panel = card.Element(wpf + "DockPanel");
                Assert.IsNotNull(panel);
                XElement values = panel.Elements().First();
                Assert.AreEqual("Top", (string)values.Attribute("DockPanel.Dock"));
                Assert.IsTrue(values.Descendants(wpf + "Viewbox").Any());
                XElement trend = panel.Elements().Last();
                Assert.AreEqual(local + "AffinitySparkline", trend.Name);
                Assert.IsNull(trend.Attribute("Width"));
                Assert.IsNull(trend.Attribute("Height"));
            }
            CollectionAssert.AreEquivalent(
                new[]
                {
                    "{Binding Comparison.DistanceTrendValues}",
                    "{Binding Comparison.SessionCountTrendValues}",
                    "{Binding Comparison.MedianDurationTrendValues}"
                },
                comparisonRow.Descendants(local + "AffinitySparkline")
                    .Select(element => (string)element.Attribute("Values"))
                    .ToArray());
        }

        [TestMethod]
        public void Overview_UsesSharedHighlightsAndPatternCardFormatting()
        {
            XNamespace wpf = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
            XElement overview = XDocument.Parse(ReadSource("AffinitySimHub.xaml")).Descendants(wpf + "DataTemplate")
                .Single(t => (string)t.Attribute("DataType") == "{x:Type local:AffinityOverviewTab}");
            var presenters = overview.Descendants(wpf + "ContentPresenter").ToArray();
            Assert.IsTrue(presenters.Any(p => (string)p.Attribute("Content") == "{Binding FeaturedGameTab}" &&
                (string)p.Attribute("ContentTemplate") == "{StaticResource GameBanner}"));
            CollectionAssert.AreEqual(new[] { "{Binding FeaturedTrackSummary}", "{Binding FeaturedCarSummary}" },
                presenters.Where(p => (string)p.Attribute("Style") == "{StaticResource HighlightPresenter}")
                    .Select(p => (string)p.Attribute("Content")).ToArray());
            Assert.AreEqual(6, overview.Descendants(wpf + "Border").Count(b => (string)b.Attribute("Style") == "{StaticResource PatternCard}"));
            Assert.AreEqual(3, overview.Descendants(wpf + "Viewbox").Count(v => (string)v.Attribute("StretchDirection") == "DownOnly"));
        }

        [TestMethod]
        public void GameTab_ShowsExplorerBelowLifetimeTotals()
        {
            XNamespace wpf = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
            XNamespace local = "clr-namespace:Affinity";
            var template = XDocument.Parse(ReadSource("AffinitySimHub.xaml")).Descendants(wpf + "DataTemplate")
                .Single(t => (string)t.Attribute("DataType") == "{x:Type local:GameDistanceTab}");
            var selectors = template.Descendants(wpf + "ComboBox").ToArray();
            Assert.AreEqual(3, selectors.Length);
            var period = selectors.Single(e => e.Attribute("SelectionChanged") != null);
            Assert.AreEqual("{Binding TimePeriodFilterOptions}", (string)period.Attribute("ItemsSource"));
            var browser = template.Descendants(wpf + "ListBox").Single();
            Assert.AreEqual("{Binding Explorer.Items}", (string)browser.Attribute("ItemsSource"));
            Assert.AreEqual("Key", (string)browser.Attribute("SelectedValuePath"));
            Assert.IsTrue(((string)browser.Attribute("SelectedValue")).Contains("ExplorerSelectedKey"));
            Assert.IsTrue(template.Descendants(wpf + "ItemsControl").Any(e =>
                (string)e.Attribute("ItemsSource") == "{Binding Explorer.Related}"));
            Assert.AreEqual(1, template.Descendants(local + "ExplorerShareRing").Count());
            Assert.AreEqual(2, template.Descendants(wpf + "RadioButton").Count());
            foreach (var path in new[] { "GameLogo", "TotalDistanceDisplay", "TotalUsedTimeDisplay", "TrackSummaries.Count",
                "CarSummaries.Count", "ExplorerSearch", "BrowseCars", "Explorer.EmptyMessage", "Explorer.SharePercent" })
                Assert.IsTrue(template.ToString().Contains(path), path);
            Assert.IsFalse(template.ToString().Contains("HighlightPresenter"));
        }

        [TestMethod]
        public void ExplorerRingGeometry_SweepDegrees()
        {
            Assert.AreEqual(0d, ExplorerRingGeometry.SweepDegrees(null));
            Assert.AreEqual(0d, ExplorerRingGeometry.SweepDegrees(0));
            Assert.AreEqual(90d, ExplorerRingGeometry.SweepDegrees(25));
            Assert.AreEqual(360d, ExplorerRingGeometry.SweepDegrees(100));
        }

        [TestMethod]
        public void Overview_RetainsGameBannerAndHighlightMetrics()
        {
            XNamespace wpf = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
            XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
            var templates = XDocument.Parse(ReadSource("AffinitySimHub.xaml")).Descendants(wpf + "DataTemplate").ToArray();

            XElement banner = templates.Single(t => (string)t.Attribute(x + "Key") == "GameBanner").Element(wpf + "Border");
            XElement layout = banner.Element(wpf + "Grid");
            Assert.IsNotNull(layout, "The game banner should use a grid.");
            XElement identity = layout.Element(wpf + "Grid");
            Assert.IsNotNull(identity, "Keep the logo and game name together in the first third.");
            Assert.IsTrue(identity.Descendants(wpf + "TextBlock").Any(t => (string)t.Attribute("Text") == "{Binding GameName}"));
            Assert.AreEqual("{Binding GameLogo}", (string)banner.Descendants(wpf + "Image").Single().Attribute("Source"));
            Assert.IsTrue(identity.Descendants(wpf + "Image").Any());
            XElement distance = layout.Descendants(wpf + "TextBlock").Single(t => (string)t.Attribute("Text") == "{Binding TotalDistanceDisplay, StringFormat=N2}");
            XElement time = layout.Descendants(wpf + "TextBlock").Single(t => (string)t.Attribute("Text") == "{Binding TotalUsedTimeDisplay}");
            Assert.IsNotNull(distance.Attribute("FontSize"));
            Assert.AreEqual((string)distance.Attribute("FontSize"), (string)time.Attribute("FontSize"));

            string[] bindings = templates.Single(t => (string)t.Attribute(x + "Key") == "HighlightMetrics")
                .Descendants(wpf + "TextBlock").Select(t => (string)t.Attribute("Text")).ToArray();
            CollectionAssert.Contains(bindings, "{Binding DistanceDisplay, StringFormat=N2}");
            CollectionAssert.Contains(bindings, "{Binding UsedTimeDisplay}");
        }

        [TestMethod]
        public void GameTab_TotalDisplayChangesNotifyBindings()
        {
            var tab = new GameDistanceTab();
            var changed = new List<string>();
            tab.PropertyChanged += (sender, e) => changed.Add(e.PropertyName);

            tab.TotalDistanceDisplay = 12.5;
            tab.TotalUsedTimeDisplay = "2h";

            CollectionAssert.Contains(changed, nameof(GameDistanceTab.TotalDistanceDisplay));
            CollectionAssert.Contains(changed, nameof(GameDistanceTab.TotalUsedTimeDisplay));
        }

        private static string ReadSource(string name)
        {
            string directory = AppDomain.CurrentDomain.BaseDirectory;
            while (!string.IsNullOrEmpty(directory) && !Directory.Exists(Path.Combine(directory, "Affinity")))
                directory = Path.GetDirectoryName(directory);
            Assert.IsFalse(string.IsNullOrEmpty(directory), "Could not locate Affinity source.");
            return File.ReadAllText(Path.Combine(directory, "Affinity", name));
        }
    }
}
