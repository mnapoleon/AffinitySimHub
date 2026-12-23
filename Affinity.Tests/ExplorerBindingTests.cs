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
        public void Explorer_BoundsLongListsAndResetsAnEmptyPeriod()
        {
            RunOnSta(VerifyExplorerBindings);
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
                    var panels = Descendants<StackPanel>(view).ToArray();
                    Assert.AreEqual(Visibility.Collapsed, panels.Single(p => p.Name == "GameSharePanel").Visibility);
                    Assert.AreEqual(Visibility.Visible, panels.Single(p => p.Name == "TrackSharePanel").Visibility);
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
