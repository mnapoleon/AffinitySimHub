using System.Collections.ObjectModel;
using System.Collections.Generic;
using System.Reflection;
using Affinity;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Affinity.Tests
{
    [TestClass]
    public class AffinityPluginTabRefreshTests
    {
        [DataTestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public void ApplySummarySnapshot_PreservesSelectedGameAndFiltersWhenTabsRefresh(bool structureChanges)
        {
            var plugin = new AffinityPlugin();
            var previous = new GameDistanceTab
            {
                GameName = "iRacing",
                SelectedTimePeriodFilterKey = GameDistanceTab.TimePeriodLast30Days,
                SelectedSortModeKey = GameDistanceTab.SortByTimeDriven,
                SelectedResultLimitKey = GameDistanceTab.ResultLimitTop5
            };
            plugin.GameTabs.Add(previous);
            plugin.TopLevelTabs.Insert(1, previous);
            plugin.SelectedTopLevelTab = previous;
            var refreshed = new GameDistanceTab { GameName = "iRacing" };
            var summary = new AffinitySummarySnapshot { GameTabs = new List<GameDistanceTab> { refreshed } };
            if (structureChanges) summary.GameTabs.Insert(0, new GameDistanceTab { GameName = "Assetto Corsa" });
            var pattern = new AffinityPatternSnapshot { HasSufficientData = true };

            AffinityOverviewSummaryTests.InvokeApplySummarySnapshot(plugin, summary, pattern);

            Assert.AreSame(refreshed, plugin.SelectedTopLevelTab);
            Assert.AreSame(refreshed, plugin.SelectedGameTab);
            Assert.AreEqual(GameDistanceTab.TimePeriodLast30Days, refreshed.SelectedTimePeriodFilterKey);
            Assert.AreEqual(GameDistanceTab.SortByTimeDriven, refreshed.SelectedSortModeKey);
            Assert.AreEqual(GameDistanceTab.ResultLimitTop5, refreshed.SelectedResultLimitKey);
            Assert.AreSame(pattern, AffinityOverviewSummaryTests.GetProperty<AffinityPatternSnapshot>(plugin, "DrivingPatternSnapshot"));
        }

        [TestMethod]
        public void Explorer_UnitChangeAndGameSwitch()
        {
            var plugin = new AffinityPlugin();
            var before = ExplorerSnapshot(1, true, false);
            AffinityOverviewSummaryTests.InvokeApplySummarySnapshot(plugin, before, null);
            var first = before.GameTabs.Find(t => t.GameName == "iRacing");
            plugin.SelectedTopLevelTab = first;
            first.BrowseCars = true;
            first.ExplorerSearch = "BMW";
            first.ExplorerSelectedKey = "BMW M8";
            var other = before.GameTabs.Find(t => t.GameName == "Assetto Corsa");
            plugin.SelectedTopLevelTab = other;
            other.ExplorerSearch = "spa";

            var after = ExplorerSnapshot(1, true, true);
            AffinityOverviewSummaryTests.InvokeApplySummarySnapshot(plugin, after, null);
            Assert.AreEqual("spa", plugin.SelectedGameTab.ExplorerSearch);
            Assert.IsFalse(plugin.SelectedGameTab.BrowseCars);
            plugin.SelectedTopLevelTab = after.GameTabs.Find(t => t.GameName == "iRacing");
            Assert.AreEqual("BMW", plugin.SelectedGameTab.ExplorerSearch);
            Assert.AreEqual("BMW M8", plugin.SelectedGameTab.ExplorerSelectedKey);
            Assert.AreEqual(1 / 1.609344, plugin.SelectedGameTab.Explorer.Selected.DistanceDisplay, 1e-6);
            Assert.AreEqual(first.Explorer.SharePercent, plugin.SelectedGameTab.Explorer.SharePercent);
        }

        [DataTestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public void Explorer_RefreshPreservesSelectionByIdentity(bool structureChanges)
        {
            var plugin = new AffinityPlugin();
            var before = ExplorerSnapshot(1, false, false);
            AffinityOverviewSummaryTests.InvokeApplySummarySnapshot(plugin, before, null);
            var previous = before.GameTabs[0];
            plugin.SelectedTopLevelTab = previous;
            previous.BrowseCars = true;
            previous.ExplorerSearch = "BMW";
            previous.ExplorerSelectedKey = "BMW M8";
            Assert.AreEqual(2, previous.Explorer.Selected.Rank);

            var after = ExplorerSnapshot(4, structureChanges, false);
            AffinityOverviewSummaryTests.InvokeApplySummarySnapshot(plugin, after, null);
            var refreshed = after.GameTabs.Find(t => t.GameName == "iRacing");
            Assert.AreSame(refreshed, plugin.SelectedTopLevelTab);
            Assert.IsTrue(refreshed.BrowseCars);
            Assert.AreEqual("BMW", refreshed.ExplorerSearch);
            Assert.AreEqual("BMW M8", refreshed.Explorer.Selected.Key);
            Assert.AreEqual(1, refreshed.Explorer.Selected.Rank);
            Assert.AreEqual(4d, refreshed.Explorer.Related[0].DistanceDisplay);
            Assert.AreNotSame(previous.Explorer.Selected, refreshed.Explorer.Selected);
        }

        private static AffinitySummarySnapshot ExplorerSnapshot(double m8Km, bool secondGame, bool miles)
        {
            DistanceSummary Row(string game, string car, double km) => new DistanceSummary
            {
                GameName = game, CarModel = car, TrackNameWithConfig = "spa",
                TotalDistanceKm = km, TotalDistanceMiles = km / 1.609344
            };
            var rows = new List<DistanceSummary> { Row("iRacing", "BMW M4", 3), Row("iRacing", "BMW M8", m8Km) };
            if (secondGame)
                rows.Add(Row("Assetto Corsa", "Lotus", 2));
            return AffinitySummaryBuilder.BuildSnapshot(rows, miles, null);
        }

        [TestMethod]
        public void ApplySelectedPatternRange_LeavesGameTabInstancesAndFiltersIntact()
        {
            var plugin = new AffinityPlugin();
            var selected = new GameDistanceTab
            {
                GameName = "iRacing",
                SelectedTimePeriodFilterKey = GameDistanceTab.TimePeriodLast30Days,
                SelectedSortModeKey = GameDistanceTab.SortByTimeDriven,
                SelectedResultLimitKey = GameDistanceTab.ResultLimitTop5
            };
            plugin.GameTabs.Add(selected);
            plugin.TopLevelTabs.Insert(1, selected);
            plugin.SelectedTopLevelTab = selected;
            MethodInfo method = typeof(AffinityPlugin).GetMethod("ApplySelectedPatternRange", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(method);

            method.Invoke(plugin, null);

            Assert.AreSame(selected, plugin.GameTabs[0]);
            Assert.AreSame(selected, plugin.SelectedTopLevelTab);
            Assert.AreEqual(GameDistanceTab.TimePeriodLast30Days, selected.SelectedTimePeriodFilterKey);
            Assert.AreEqual(GameDistanceTab.SortByTimeDriven, selected.SelectedSortModeKey);
            Assert.AreEqual(GameDistanceTab.ResultLimitTop5, selected.SelectedResultLimitKey);
        }

        [TestMethod]
        public void CanReuseTopLevelTabStructure_ReturnsTrueWhenGameTabsMatchByName()
        {
            GameDistanceTab[] existingTabs =
            {
                new GameDistanceTab { GameName = "Assetto Corsa" },
                new GameDistanceTab { GameName = "iRacing" }
            };
            GameDistanceTab[] refreshedTabs =
            {
                new GameDistanceTab { GameName = "Assetto Corsa", TotalDistanceDisplay = 12.3, GameLogoPath = @"C:\SimHub\Logos\244210.jpg" },
                new GameDistanceTab { GameName = "iRacing", TotalDistanceDisplay = 45.6, GameLogoPath = @"C:\SimHub\Logos\iRacing.jpg" }
            };

            bool canReuse = AffinityPlugin.CanReuseTopLevelTabStructure(existingTabs, refreshedTabs);

            Assert.IsTrue(canReuse);
        }

        [TestMethod]
        public void ReplaceGameTabsInCollections_PreservesOverviewAndSettingsTabs()
        {
            AffinityOverviewTab overviewTab = new AffinityOverviewTab();
            AffinitySettingsTab settingsTab = new AffinitySettingsTab();
            ObservableCollection<GameDistanceTab> gameTabs = new ObservableCollection<GameDistanceTab>
            {
                new GameDistanceTab { GameName = "Assetto Corsa", TotalDistanceDisplay = 10.0 },
                new GameDistanceTab { GameName = "iRacing", TotalDistanceDisplay = 20.0 }
            };
            ObservableCollection<object> topLevelTabs = new ObservableCollection<object>
            {
                overviewTab,
                gameTabs[0],
                gameTabs[1],
                settingsTab
            };
            GameDistanceTab[] refreshedTabs =
            {
                new GameDistanceTab { GameName = "Assetto Corsa", TotalDistanceDisplay = 12.3, GameLogoPath = @"C:\SimHub\Logos\244210.jpg" },
                new GameDistanceTab { GameName = "iRacing", TotalDistanceDisplay = 45.6, GameLogoPath = @"C:\SimHub\Logos\iRacing.jpg" }
            };

            AffinityPlugin.ReplaceGameTabsInCollections(gameTabs, topLevelTabs, refreshedTabs);

            Assert.AreSame(overviewTab, topLevelTabs[0]);
            Assert.AreSame(settingsTab, topLevelTabs[3]);
            Assert.AreSame(refreshedTabs[0], gameTabs[0]);
            Assert.AreSame(refreshedTabs[0], topLevelTabs[1]);
            Assert.AreEqual(@"C:\SimHub\Logos\244210.jpg", gameTabs[0].GameLogoPath);
            Assert.AreSame(refreshedTabs[1], gameTabs[1]);
            Assert.AreSame(refreshedTabs[1], topLevelTabs[2]);
            Assert.AreEqual(@"C:\SimHub\Logos\iRacing.jpg", gameTabs[1].GameLogoPath);
        }

        [TestMethod]
        public void ResolveSelectedTopLevelTab_PreservesSelectedGameTabByGameName()
        {
            AffinityOverviewTab overviewTab = new AffinityOverviewTab();
            AffinitySettingsTab settingsTab = new AffinitySettingsTab();
            GameDistanceTab previouslySelectedTab = new GameDistanceTab { GameName = "iRacing" };
            ObservableCollection<GameDistanceTab> refreshedTabs = new ObservableCollection<GameDistanceTab>
            {
                new GameDistanceTab { GameName = "Assetto Corsa" },
                new GameDistanceTab { GameName = "iRacing" }
            };

            object selectedTab = AffinityPlugin.ResolveSelectedTopLevelTab(previouslySelectedTab, refreshedTabs, overviewTab, settingsTab);

            Assert.AreSame(refreshedTabs[1], selectedTab);
        }

        [TestMethod]
        public void ResolveSelectedTopLevelTab_PreservesOverviewTabSelection()
        {
            AffinityOverviewTab overviewTab = new AffinityOverviewTab();
            AffinitySettingsTab settingsTab = new AffinitySettingsTab();
            ObservableCollection<GameDistanceTab> refreshedTabs = new ObservableCollection<GameDistanceTab>
            {
                new GameDistanceTab { GameName = "Assetto Corsa" }
            };

            object selectedTab = AffinityPlugin.ResolveSelectedTopLevelTab(overviewTab, refreshedTabs, overviewTab, settingsTab);

            Assert.AreSame(overviewTab, selectedTab);
        }
    }
}
