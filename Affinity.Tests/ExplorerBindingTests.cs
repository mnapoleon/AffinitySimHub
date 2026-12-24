using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Affinity;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Affinity.Tests
{
    [TestClass]
    public class ExplorerBindingTests
    {
        [TestMethod]
        public void OverlayGreen_IsLocalToAffinityAndFollowsTabSelection()
        {
            RunOnSta(() =>
            {
                var plugin = new AffinityPlugin();
                var view = plugin.GetWPFSettingsControl(null);
                var parent = new Border { Child = view };
                parent.Resources["AccentBaseColorBrush"] = Brushes.Blue;
                using (var host = new HwndSource(new HwndSourceParameters("Affinity colors", 900, 680) { WindowStyle = 0 }))
                {
                    host.RootVisual = parent;
                    parent.UpdateLayout();
                    var tabs = Descendants<TabControl>(view).Single();
                    var green = Color.FromRgb(0xC2, 0xFB, 0x57);
                    Assert.AreEqual(green, ((SolidColorBrush)tabs.FindResource("AccentBaseColorBrush")).Color);
                    Assert.AreSame(Brushes.Blue, parent.FindResource("AccentBaseColorBrush"));
                    Assert.AreEqual(green, ((SolidColorBrush)Descendants<ExplorerShareRing>(view).Single().Stroke).Color);
                    foreach (var tab in plugin.TopLevelTabs)
                    {
                        tabs.SetCurrentValue(TabControl.SelectedItemProperty, tab);
                        view.UpdateLayout();
                        Assert.AreSame(tab, plugin.SelectedTopLevelTab);
                        var item = (TabItem)tabs.ItemContainerGenerator.ContainerFromItem(tab);
                        Assert.IsTrue(Descendants<Border>(item).Any(b => (b.Background as SolidColorBrush)?.Color == green),
                            "The active tab should use the overlay green.");
                        var label = Descendants<TextBlock>(item).Single(t => t.Name == "TabLabel");
                        Assert.AreEqual(Color.FromRgb(0x16, 0x20, 0x0E), ((SolidColorBrush)label.Foreground).Color);
                    }
                }
            });
        }

        [TestMethod]
        public void ThemePicker_SwitchesBothAccentsWithoutChangingTabsOrUnits()
        {
            RunOnSta(() =>
            {
                var plugin = new AffinityPlugin { UseClassicTheme = true, DisplayInMiles = true };
                plugin.SelectedTopLevelTab = plugin.TopLevelTabs[2];
                using (var host = new HwndSource(new HwndSourceParameters("Theme picker", 720, 540) { WindowStyle = 0 }))
                {
                    var view = plugin.GetWPFSettingsControl(null);
                    host.RootVisual = view;
                    view.UpdateLayout();
                    var picker = Descendants<ComboBox>(view).Single(c => c.Name == "ThemePicker");
                    Assert.AreEqual(1, picker.SelectedIndex);
                    foreach (bool classic in new[] { false, true })
                    {
                        picker.SetCurrentValue(ComboBox.SelectedIndexProperty, classic ? 1 : 0);
                        view.UpdateLayout();
                        Assert.AreEqual(classic ? "Classic blue and orange" : "Lime and lavender",
                            Descendants<TextBlock>(picker).Single(t => t.Name == "ThemeLabel").Text);
                        Assert.AreEqual(classic, plugin.Settings.UseClassicTheme);
                        Assert.AreSame(plugin.TopLevelTabs[2], plugin.SelectedTopLevelTab);
                        Assert.IsTrue(plugin.DisplayInMiles);
                        Assert.AreEqual(classic ? "#FF56C9FC" : "#FFC2FB57", view.FindResource("TrackAccent").ToString());
                        Assert.AreEqual(classic ? "#FFFFBD73" : "#FFC4ADFF", view.FindResource("CarAccent").ToString());
                        var item = Descendants<TabItem>(view).Single(t => t.IsSelected);
                        Assert.IsTrue(Descendants<Border>(item).Any(b => b.Background?.ToString() ==
                            (classic ? "#FF119EDA" : "#FFC2FB57")));
                    }
                }
            });
        }

        [TestMethod]
        public void Games_DropdownKeepsSelectionAndPerGameFiltersAcrossRefreshes()
        {
            RunOnSta(() =>
            {
                var plugin = new AffinityPlugin();
                Assert.AreEqual(3, plugin.TopLevelTabs.Count);
                var games = plugin.TopLevelTabs[1];
                plugin.SelectedTopLevelTab = games;
                using (var host = new HwndSource(new HwndSourceParameters("Game picker", 900, 680) { WindowStyle = 0 }))
                {
                    var view = plugin.GetWPFSettingsControl(null);
                    host.RootVisual = view;
                    void Layout()
                    {
                        view.UpdateLayout();
                        view.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                    }
                    ComboBox Picker() => Descendants<ComboBox>(view).Single(c => c.Name == "GamePicker");
                    ComboBox Period() => Descendants<ComboBox>(view).Single(c =>
                        ReferenceEquals(c.ItemsSource, plugin.SelectedGameTab.TimePeriodFilterOptions));
                    void Refresh(params string[] names)
                    {
                        var rows = names.Select(name => new DistanceSummary
                        {
                            GameName = name, TrackNameWithConfig = "spa", CarModel = "BMW", TotalDistanceKm = 10
                        });
                        AffinityOverviewSummaryTests.InvokeApplySummarySnapshot(plugin,
                            AffinitySummaryBuilder.BuildSnapshot(rows, false, null), null);
                        Layout();
                    }

                    Layout();
                    Assert.IsTrue(Descendants<TextBlock>(view).Any(t => t.Name == "NoGames" && t.IsVisible));
                    Refresh("AssettoCorsa", "iRacing");
                    Assert.AreEqual("AssettoCorsa", Picker().SelectedValue);
                    Assert.AreEqual(2, Picker().Items.Count);
                    Period().SelectedIndex = 3;
                    Picker().SelectedIndex = 1;
                    Layout();
                    Assert.AreEqual("iRacing", plugin.SelectedGameTab.GameName);
                    Assert.AreEqual(0, Period().SelectedIndex);
                    Assert.IsNotNull(plugin.SelectedGameTab.Explorer.Selected);
                    var choices = Picker().ItemsSource;
                    Refresh("AssettoCorsa", "iRacing");
                    Assert.AreSame(choices, Picker().ItemsSource, "A totals update should leave the game list intact.");
                    Refresh("AssettoCorsa", "Automobilista2", "iRacing");
                    Assert.AreSame(games, plugin.SelectedTopLevelTab);
                    Assert.AreEqual("iRacing", Picker().SelectedValue);
                    Assert.AreEqual(3, Picker().Items.Count);
                    Picker().SelectedIndex = 0;
                    Layout();
                    Assert.AreEqual(3, Period().SelectedIndex);
                    Assert.IsNull(plugin.SelectedGameTab.Explorer.Selected);
                    Refresh("AssettoCorsaCompetizione");
                    Assert.AreEqual("AssettoCorsaCompetizione", Picker().SelectedValue);
                    var label = Descendants<TextBlock>(Picker()).Single(t => t.Text == "Assetto Corsa Competizione");
                    Assert.IsTrue(label.IsVisible && label.ActualWidth > 0 && label.ActualWidth <= Picker().ActualWidth);
                    Refresh();
                    Assert.IsNull(plugin.SelectedGameTab);
                    Assert.IsTrue(Descendants<TextBlock>(view).Any(t => t.Name == "NoGames" && t.IsVisible));
                }
            });
        }

        [TestMethod]
        public void Games_BannerShowsLifetimeLeadersThroughEmptyPeriodsAndGameChanges()
        {
            RunOnSta(() =>
            {
                var plugin = new AffinityPlugin();
                plugin.SelectedTopLevelTab = plugin.TopLevelTabs[1];
                using (var host = new HwndSource(new HwndSourceParameters("Game rankings", 720, 620) { WindowStyle = 0 }))
                {
                    var view = plugin.GetWPFSettingsControl(null);
                    host.RootVisual = view;
                    void Refresh(double spaKm)
                    {
                        var snapshot = AffinitySummaryBuilder.BuildSnapshot(new[]
                        {
                            new DistanceSummary { GameName = "Assetto Corsa", TrackNameWithConfig = "Spa",
                                CarModel = "BMW", TotalDistanceKm = spaKm, UsedTime = 600 },
                            new DistanceSummary { GameName = "Assetto Corsa", TrackNameWithConfig = "Monza",
                                CarModel = "Ferrari", TotalDistanceKm = 8, UsedTime = 900 },
                            new DistanceSummary { GameName = "Assetto Corsa", TrackNameWithConfig = "Nürburgring Nordschleife - Tourist",
                                CarModel = "Porsche 911 GT3 RS", TotalDistanceKm = 4, UsedTime = 180 },
                            new DistanceSummary { GameName = "Assetto Corsa", TrackNameWithConfig = "Imola",
                                CarModel = "Lotus", TotalDistanceKm = 2, UsedTime = 100 },
                            new DistanceSummary { GameName = "iRacing", TrackNameWithConfig = "Daytona",
                                CarModel = "Mazda", TotalDistanceKm = 4, UsedTime = 120 }
                        }, false, null);
                        AffinityOverviewSummaryTests.InvokeApplySummarySnapshot(plugin, snapshot, null);
                        view.UpdateLayout();
                        view.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                    }
                    string[] Labels(string panel)
                    {
                        var list = Descendants<ItemsControl>(view).SingleOrDefault(c => c.Name == panel);
                        Assert.IsNotNull(list, panel);
                        var labels = Descendants<TextBlock>(list).Where(t => t.IsVisible).ToArray();
                        Assert.IsFalse(labels.Any(t => t.Text == "Share" || t.Text.EndsWith("%")));
                        return labels.Where(t => t.Name == "LeaderName").Select(t => t.Text).ToArray();
                    }
                    double FirstBar(string panel) => Descendants<Border>(Descendants<ItemsControl>(view).Single(c => c.Name == panel))
                        .Select(b => b.RenderTransform).OfType<ScaleTransform>().First().ScaleX;
                    void CheckTooltip(string name, double fraction)
                    {
                        var tooltip = Descendants<Grid>(view).Where(g => g.DataContext is GameExplorerRow entry &&
                            entry.DisplayName == name).Select(g => g.ToolTip).OfType<string>().SingleOrDefault();
                        Assert.IsNotNull(tooltip, $"Missing all-time tooltip for {name}.");
                        Assert.IsTrue(tooltip.Contains(name), tooltip);
                        Assert.IsTrue(tooltip.Contains($"{fraction:0.0%} of this game's all-time distance"), tooltip);
                    }

                    Refresh(10);
                    var related = Descendants<ItemsControl>(view).Single(c =>
                        ReferenceEquals(c.ItemsSource, plugin.SelectedGameTab.Explorer.Related));
                    var viewport = (ScrollViewer)related.Parent;
                    Assert.IsTrue(viewport.ActualHeight >= related.DesiredSize.Height,
                        $"The first related car should fit below the banner ({viewport.ActualHeight} available for {related.DesiredSize.Height}).");
                    CollectionAssert.AreEqual(new[] { "Spa", "Monza", "Nürburgring Nordschleife - Tourist" }, Labels("AllTimeTracks"));
                    CheckTooltip("Nürburgring Nordschleife - Tourist", 4d / 24);
                    var period = Descendants<ComboBox>(view).Single(c =>
                        ReferenceEquals(c.ItemsSource, plugin.SelectedGameTab.TimePeriodFilterOptions));
                    period.SelectedIndex = 3;
                    view.UpdateLayout();
                    Assert.IsNull(plugin.SelectedGameTab.Explorer.Selected);
                    CollectionAssert.AreEqual(new[] { "BMW", "Ferrari", "Porsche 911 GT3 RS" }, Labels("AllTimeCars"));
                    Assert.AreEqual(10d / 24, FirstBar("AllTimeCars"), 1e-6);
                    CheckTooltip("BMW", 10d / 24);
                    Refresh(5);
                    Assert.AreEqual(8d / 19, FirstBar("AllTimeTracks"), 1e-6);
                    CheckTooltip("BMW", 5d / 19);
                    CollectionAssert.AreEqual(new[] { "Monza", "Spa", "Nürburgring Nordschleife - Tourist" }, Labels("AllTimeTracks"));
                    CollectionAssert.AreEqual(new[] { "Ferrari", "BMW", "Porsche 911 GT3 RS" }, Labels("AllTimeCars"));
                    Assert.IsTrue(Descendants<TextBlock>(view).Any(t => t.Name == "LeaderTime" && t.Text == "00:15:00"));
                    var distance = Descendants<TextBlock>(view).First(t => t.Name == "LeaderDistance");
                    var text = new System.Windows.Documents.TextRange(distance.ContentStart, distance.ContentEnd);
                    Assert.IsTrue(text.Text.Contains("km"), text.Text);

                    Descendants<ComboBox>(view).Single(c => c.Name == "GamePicker").SelectedIndex = 1;
                    view.UpdateLayout();
                    CollectionAssert.AreEqual(new[] { "Daytona" }, Labels("AllTimeTracks"));
                    CollectionAssert.AreEqual(new[] { "Mazda" }, Labels("AllTimeCars"));
                    Assert.AreEqual(1d, FirstBar("AllTimeCars"), 1e-6);
                    CheckTooltip("Daytona", 1d);
                }
            });
        }

        [TestMethod]
        public void Explorer_BoundsLongListsAndResetsAnEmptyPeriod()
        {
            RunOnSta(VerifyExplorerBindings);
        }

        [DataTestMethod]
        [DataRow(1280, 10)]
        [DataRow(1280, 2)]
        [DataRow(720, 2)]
        public void Overview_ShareSwitchKeepsChartRowHeight(int width, int gameCount)
        {
            RunOnSta(() =>
            {
                var plugin = new AffinityPlugin();
                var patterns = new AffinityPatternSnapshot
                {
                    HasSufficientData = true,
                    DistanceShares = Enumerable.Range(1, gameCount)
                        .Select(i => new OverviewShareRow { Label = $"Game {i}", MetricDisplay = "50 km" }).ToArray(),
                    TrackShares = new[] { "Spa", "Monza", "Brands Hatch", "Imola", "Other" }
                        .Select(name => new AffinityTrackShare { Label = name, DistanceDisplayText = "20 km", SharePercent = 20 }).ToList()
                };
                AffinityOverviewSummaryTests.InvokeApplySummarySnapshot(plugin, new AffinitySummarySnapshot(), patterns);
                using (var host = new HwndSource(new HwndSourceParameters("Share layout", width, 740) { WindowStyle = 0 }))
                {
                    var view = plugin.GetWPFSettingsControl(null);
                    host.RootVisual = view;
                    view.UpdateLayout();
                    view.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                    var panel = Descendants<Border>(view).Single(b => b.Name == "DistancePatternPanel");
                    var chart = Descendants<AffinityDonutChart>(panel).Single();
                    double gameHeight = panel.ActualHeight;
                    Assert.IsFalse(chart.IsVisible);

                    Descendants<RadioButton>(panel).Single(b => b.Name == "TrackShareMode").IsChecked = true;
                    view.UpdateLayout();
                    Assert.IsTrue(chart.IsVisible);
                    var legend = Descendants<ItemsControl>(panel).Single(c => ReferenceEquals(c.ItemsSource, patterns.TrackShares));
                    foreach (bool classic in new[] { false, true })
                    {
                        plugin.UseClassicTheme = classic;
                        view.UpdateLayout();
                        var colors = Descendants<System.Windows.Shapes.Ellipse>(legend)
                            .Select(dot => ((SolidColorBrush)dot.Fill).Color).ToArray();
                        Assert.AreEqual(5, colors.Distinct().Count());
                        Assert.AreEqual(classic ? "#FF2CB7F0" : "#FFC2FB57", colors[0].ToString());
                        CollectionAssert.AreEqual(Enumerable.Range(0, 5).Select(i => ((SolidColorBrush)chart.GetSegmentBrush(i)).Color).ToArray(),
                            colors, "Legend colors must match the donut segments in order.");
                        Assert.IsTrue(Descendants<AffinitySparkline>(view).All(line => ((SolidColorBrush)line.Stroke).Color == colors[0]));
                    }
                    Assert.AreEqual(gameHeight, panel.ActualHeight, 0.1, "Switching to tracks moved the content below the charts.");
                    Assert.IsTrue(Math.Min(chart.ActualHeight, chart.ActualWidth) > 180, "The donut should be larger than before.");

                    Descendants<RadioButton>(panel).Single(b => b.Name == "GameShareMode").IsChecked = true;
                    view.UpdateLayout();
                    Assert.IsFalse(chart.IsVisible);
                    Assert.AreEqual(gameHeight, panel.ActualHeight, 0.1);
                }
            });
        }

        [TestMethod]
        public void Overview_SelectionAndSharesFollowRankingAndOneSharedPeriod()
        {
            RunOnSta(() =>
            {
                var plugin = new AffinityPlugin();
                var snapshot = AffinitySummaryBuilder.BuildSnapshot(new[]
                {
                    new DistanceSummary { GameName = "iRacing", TotalDistanceKm = 30, UsedTime = 10 },
                    new DistanceSummary { GameName = "Assetto Corsa", TotalDistanceKm = 10, UsedTime = 90 }
                }, false, null);
                var patterns = new AffinityPatternSnapshot
                {
                    HasSufficientData = true,
                    DistanceShares = new[] { new OverviewShareRow { Label = "iRacing" } },
                    TimeShares = new[] { new OverviewShareRow { Label = "Assetto Corsa" } }
                };
                AffinityOverviewSummaryTests.InvokeApplySummarySnapshot(plugin, snapshot, patterns);
                var overview = plugin.TopLevelTabs.OfType<AffinityOverviewTab>().Single();
                plugin.SelectedTopLevelTab = overview;
                using (var host = new HwndSource(new HwndSourceParameters("Overview tests", 720, 640) { WindowStyle = 0 }))
                {
                    var view = plugin.GetWPFSettingsControl(null);
                    host.RootVisual = view;
                    view.UpdateLayout();
                    view.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                    var list = Descendants<ListBox>(view).Single();
                    Assert.AreEqual("iRacing", list.SelectedValue);
                    list.SelectedIndex = 1;
                    var sort = Descendants<ComboBox>(view).Single(c => ReferenceEquals(c.ItemsSource, overview.SortOptions));
                    sort.SelectedIndex = 1;
                    view.UpdateLayout();
                    Assert.AreEqual("Assetto Corsa", list.SelectedValue);
                    Assert.AreEqual(0, list.SelectedIndex);
                    Assert.AreEqual(90d, Descendants<ExplorerShareRing>(view).Single().SharePercent.Value);
                    var shares = Descendants<ItemsControl>(view).Single(c => c.Name == "GameShares");
                    Assert.AreSame(patterns.TimeShares, shares.ItemsSource);
                    var tracks = Descendants<RadioButton>(view).Single(c => c.Name == "TrackShareMode");
                    tracks.IsChecked = true;
                    view.UpdateLayout();
                    Assert.IsFalse(shares.IsVisible);
                    Assert.IsTrue(Descendants<AffinityDonutChart>(view).Single().IsVisible);
                    var period = Descendants<ComboBox>(view).Single(c => ReferenceEquals(c.ItemsSource, overview.PeriodOptions));
                    Assert.AreEqual(2, Descendants<ComboBox>(view).Count(), "Only Period and Rank by should remain.");
                    Assert.IsTrue(Descendants<TextBlock>(view).Any(t => t.Text == "All-time session trends"));
                    period.SelectedIndex = 3;
                    Assert.IsNull(overview.SelectedGame);
                    Assert.AreNotSame(patterns, plugin.DrivingPatternSnapshot);
                    Assert.IsFalse(plugin.DrivingPatternSnapshot.HasSufficientData);
                    var emptyPeriod = plugin.DrivingPatternSnapshot;
                    period.SelectedIndex = 0;
                    Assert.AreEqual("Assetto Corsa", overview.SelectedGameName);
                    Assert.AreNotSame(emptyPeriod, plugin.DrivingPatternSnapshot);
                    Assert.AreSame(overview, plugin.SelectedTopLevelTab);
                }
            });
        }

        [TestMethod]
        public void Settings_UnitChangesKeepTabAndPerGameLoggingSelection()
        {
            RunOnSta(() =>
            {
                var plugin = new AffinityPlugin();
                plugin.RefreshDistanceSummaries();
                var settings = plugin.TopLevelTabs.OfType<AffinitySettingsTab>().Single();
                plugin.SelectedTopLevelTab = settings;
                using (var host = new HwndSource(new HwndSourceParameters("Settings tests", 900, 540) { WindowStyle = 0 }))
                {
                    var view = plugin.GetWPFSettingsControl(null);
                    host.RootVisual = view;
                    view.UpdateLayout();
                    view.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                    var units = Descendants<RadioButton>(view).ToArray();
                    Assert.AreEqual(2, units.Length);
                    Assert.IsTrue(units[0].IsChecked == true);
                    var games = Descendants<ItemsControl>(view).Single(c => ReferenceEquals(c.ItemsSource, plugin.GameDebugLoggingOptions));
                    Assert.IsFalse(games.IsEnabled);
                    var logging = Descendants<CheckBox>(view).Single(c => !(c.DataContext is GameDebugLoggingOption));
                    logging.SetCurrentValue(CheckBox.IsCheckedProperty, true);
                    Assert.IsTrue(games.IsEnabled);
                    var game = Descendants<CheckBox>(games).First();
                    string key = ((GameDebugLoggingOption)game.DataContext).SettingsKey;
                    game.SetCurrentValue(CheckBox.IsCheckedProperty, true);

                    units[1].SetCurrentValue(RadioButton.IsCheckedProperty, true);
                    view.UpdateLayout();
                    Assert.AreEqual("mi", plugin.DistanceUnitLabel);
                    Assert.AreSame(settings, plugin.SelectedTopLevelTab);
                    Assert.IsTrue(plugin.Settings.GameDebugLogging[key]);
                    Assert.IsTrue(Descendants<CheckBox>(games).First().IsChecked == true);
                    units[0].SetCurrentValue(RadioButton.IsCheckedProperty, true);
                    Assert.AreEqual("km", plugin.DistanceUnitLabel);
                    Assert.IsTrue(units[1].IsChecked == false);
                }
            });
        }

        private static void RunOnSta(Action verify)
        {
            ExceptionDispatchInfo failure = null;
            var thread = new Thread(() =>
            {
                try
                {
                    verify();
                }
                catch (Exception error)
                {
                    failure = ExceptionDispatchInfo.Capture(error);
                }
                finally
                {
                    Dispatcher.CurrentDispatcher.InvokeShutdown();
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            failure?.Throw();
        }

        private static void VerifyExplorerBindings()
        {
            var rows = Enumerable.Range(1, 120).Select(i => new DistanceSummary
            {
                GameName = "iRacing", TrackNameWithConfig = "spa", CarModel = "Car " + i,
                TotalDistanceKm = i, UsedTime = i * 10
            });
            var snapshot = AffinitySummaryBuilder.BuildSnapshot(rows, false, null);
            var plugin = new AffinityPlugin();
            AffinityOverviewSummaryTests.InvokeApplySummarySnapshot(plugin, snapshot, null);
            var tab = snapshot.GameTabs.Single();
            plugin.SelectedTopLevelTab = plugin.TopLevelTabs[1];

            // A non-visible presentation source lets the real Loaded and selection events run.
            using (var host = new HwndSource(new HwndSourceParameters("Explorer tests", 900, 820) { WindowStyle = 0 }))
            {
                var view = plugin.GetWPFSettingsControl(null);
                host.RootVisual = view;
                view.UpdateLayout();
                view.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                var related = Descendants<ItemsControl>(view).Single(c => ReferenceEquals(c.ItemsSource, tab.Explorer.Related));
                var scroll = (ScrollViewer)related.Parent;
                Assert.IsTrue(scroll.ScrollableHeight > 0 && scroll.ActualHeight < view.ActualHeight);
                scroll.ScrollToBottom();
                view.UpdateLayout();
                Assert.IsNotNull(related.ItemContainerGenerator.ContainerFromIndex(119));

                var period = Descendants<ComboBox>(view).Single(c => ReferenceEquals(c.ItemsSource, tab.TimePeriodFilterOptions));
                period.SelectedIndex = 3;
                Assert.AreEqual(GameDistanceTab.TimePeriodLast7Days, tab.SelectedTimePeriodFilterKey);
                Assert.IsNull(tab.Explorer.Selected);
                tab.ClearFilter();
                Assert.AreEqual(GameDistanceTab.TimePeriodAllTime, tab.SelectedTimePeriodFilterKey);
                Assert.AreEqual(0, period.SelectedIndex);
                Assert.AreEqual(120, tab.Explorer.RelatedCount);
            }
        }

        [TestMethod]
        public void Explorer_RelatedPercentagesFollowSelectionAndRanking()
        {
            RunOnSta(() =>
            {
                var plugin = new AffinityPlugin();
                var snapshot = AffinitySummaryBuilder.BuildSnapshot(new[]
                {
                    new DistanceSummary { GameName = "iRacing", TrackNameWithConfig = "spa", CarModel = "A", TotalDistanceKm = 9, UsedTime = 60 },
                    new DistanceSummary { GameName = "iRacing", TrackNameWithConfig = "spa", CarModel = "B", TotalDistanceKm = 3, UsedTime = 240 },
                    new DistanceSummary { GameName = "iRacing", TrackNameWithConfig = "monza", CarModel = "A", TotalDistanceKm = 6, UsedTime = 40 }
                }, false, null);
                AffinityOverviewSummaryTests.InvokeApplySummarySnapshot(plugin, snapshot, null);
                plugin.SelectedTopLevelTab = plugin.TopLevelTabs[1];
                var tab = plugin.SelectedGameTab;
                using (var host = new HwndSource(new HwndSourceParameters("Related shares", 900, 820) { WindowStyle = 0 }))
                {
                    var view = plugin.GetWPFSettingsControl(null);
                    host.RootVisual = view;
                    view.UpdateLayout();
                    view.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                    void CheckShares(string header, params string[] expected)
                    {
                        view.UpdateLayout();
                        var labels = Descendants<TextBlock>(view).Where(t => t.IsVisible).ToArray();
                        Assert.AreEqual(header, labels.Single(t => t.Name == "RelatedMetricHeader").Text);
                        CollectionAssert.AreEqual(expected, labels.Where(t => t.Name == "RelatedShare").Select(t => t.Text).ToArray());
                    }
                    CheckShares("Distance %", "75.0%", "25.0%");
                    tab.SelectedSortModeKey = GameDistanceTab.SortByTimeDriven;
                    CheckShares("Time %", "80.0%", "20.0%");
                    tab.BrowseCars = true;
                    tab.ExplorerSelectedKey = "A";
                    CheckShares("Time %", "60.0%", "40.0%");
                    tab.SelectedSortModeKey = GameDistanceTab.SortByRecentlyDriven;
                    CheckShares("Last driven");
                    Assert.IsTrue(Descendants<TextBlock>(view).Any(t => t.Name == "Date" && t.IsVisible));
                }
            });
        }

        private static IEnumerable<T> Descendants<T>(DependencyObject parent) where T : DependencyObject
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                if (child is T match)
                    yield return match;
                foreach (var nested in Descendants<T>(child))
                    yield return nested;
            }
        }
    }
}
