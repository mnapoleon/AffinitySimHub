using System.Collections.Generic;
using System.Linq;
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
            AffinityOverviewSummaryTests.InvokeApplySummarySnapshot(plugin,
                new AffinitySummarySnapshot { GameTabs = { previous } }, null);
            plugin.SelectedTopLevelTab = plugin.TopLevelTabs[1];
            var refreshed = new GameDistanceTab { GameName = "iRacing" };
            var summary = new AffinitySummarySnapshot { GameTabs = new List<GameDistanceTab> { refreshed } };
            if (structureChanges) summary.GameTabs.Insert(0, new GameDistanceTab { GameName = "Assetto Corsa" });
            var pattern = new AffinityPatternSnapshot { HasSufficientData = true };

            AffinityOverviewSummaryTests.InvokeApplySummarySnapshot(plugin, summary, pattern);

            Assert.AreSame(plugin.TopLevelTabs[1], plugin.SelectedTopLevelTab);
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
            plugin.SelectedTopLevelTab = plugin.TopLevelTabs[1];
            plugin.SelectedGameName = first.GameName;
            first.BrowseCars = true;
            first.ExplorerSearch = "BMW";
            first.ExplorerSelectedKey = "BMW M8";
            var other = before.GameTabs.Find(t => t.GameName == "Assetto Corsa");
            plugin.SelectedGameName = other.GameName;
            other.ExplorerSearch = "spa";

            var after = ExplorerSnapshot(1, true, true);
            AffinityOverviewSummaryTests.InvokeApplySummarySnapshot(plugin, after, null);
            Assert.AreEqual("spa", plugin.SelectedGameTab.ExplorerSearch);
            Assert.IsFalse(plugin.SelectedGameTab.BrowseCars);
            plugin.SelectedGameName = "iRacing";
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
            plugin.SelectedTopLevelTab = plugin.TopLevelTabs[1];
            previous.BrowseCars = true;
            previous.ExplorerSearch = "BMW";
            previous.ExplorerSelectedKey = "BMW M8";
            Assert.AreEqual(2, previous.Explorer.Selected.Rank);

            var after = ExplorerSnapshot(4, structureChanges, false);
            AffinityOverviewSummaryTests.InvokeApplySummarySnapshot(plugin, after, null);
            var refreshed = after.GameTabs.Find(t => t.GameName == "iRacing");
            Assert.AreSame(refreshed, plugin.SelectedGameTab);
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
        public void ApplyOverviewPeriod_LeavesGameTabInstancesAndFiltersIntact()
        {
            var plugin = new AffinityPlugin();
            var selected = new GameDistanceTab
            {
                GameName = "iRacing",
                SelectedTimePeriodFilterKey = GameDistanceTab.TimePeriodLast30Days,
                SelectedSortModeKey = GameDistanceTab.SortByTimeDriven,
                SelectedResultLimitKey = GameDistanceTab.ResultLimitTop5
            };
            AffinityOverviewSummaryTests.InvokeApplySummarySnapshot(plugin,
                new AffinitySummarySnapshot { GameTabs = { selected } }, null);
            plugin.SelectedTopLevelTab = plugin.TopLevelTabs[1];
            plugin.ApplyOverviewPeriod(GameDistanceTab.TimePeriodLast7Days);

            Assert.AreSame(selected, plugin.GameTabs[0]);
            Assert.AreSame(selected, plugin.SelectedGameTab);
            Assert.AreEqual(GameDistanceTab.TimePeriodLast30Days, selected.SelectedTimePeriodFilterKey);
            Assert.AreEqual(GameDistanceTab.SortByTimeDriven, selected.SelectedSortModeKey);
            Assert.AreEqual(GameDistanceTab.ResultLimitTop5, selected.SelectedResultLimitKey);
        }

        [TestMethod]
        public void Games_DistinguishesSeparateHistoriesWithTheSameProfile()
        {
            var plugin = new AffinityPlugin();
            var snapshot = AffinitySummaryBuilder.BuildSnapshot(new[]
            {
                new DistanceSummary { GameName = "RRRE", TotalDistanceKm = 5 },
                new DistanceSummary { GameName = "R3E", TotalDistanceKm = 2 },
                new DistanceSummary { GameName = "AssettoCorsaCompetizione", TotalDistanceKm = 9 }
            }, false, null);
            AffinityOverviewSummaryTests.InvokeApplySummarySnapshot(plugin, snapshot, null);

            Assert.AreEqual("Assetto Corsa Competizione", plugin.GameOptions.Single(o => o.Key == "AssettoCorsaCompetizione").DisplayName);
            Assert.AreEqual(3, plugin.GameOptions.Select(o => o.DisplayName).Distinct().Count());
            plugin.SelectedGameName = "R3E";
            Assert.AreEqual(2d, plugin.SelectedGameTab.TotalDistanceKm);
            plugin.SelectedGameName = "RRRE";
            Assert.AreEqual(5d, plugin.SelectedGameTab.TotalDistanceKm);
        }

        [TestMethod]
        public void Games_RefreshWhileInSettingsPreservesSelectionOrFallsBackToFirstAvailableGame()
        {
            var plugin = new AffinityPlugin();
            var overview = plugin.TopLevelTabs[0];
            var games = plugin.TopLevelTabs[1];
            var settings = plugin.TopLevelTabs[2];
            Assert.IsInstanceOfType(overview, typeof(AffinityOverviewTab));
            Assert.IsInstanceOfType(settings, typeof(AffinitySettingsTab));
            Assert.AreSame(overview, plugin.SelectedTopLevelTab);

            AffinityOverviewSummaryTests.InvokeApplySummarySnapshot(plugin, ExplorerSnapshot(1, true, false), null);
            Assert.AreEqual("Assetto Corsa", plugin.SelectedGameTab.GameName);
            plugin.SelectedTopLevelTab = games;
            plugin.SelectedGameName = "iRacing";
            plugin.SelectedTopLevelTab = settings;
            AffinityOverviewSummaryTests.InvokeApplySummarySnapshot(plugin, ExplorerSnapshot(4, true, false), null);
            Assert.AreSame(settings, plugin.SelectedTopLevelTab);
            Assert.AreEqual("iRacing", plugin.SelectedGameTab.GameName);
            Assert.AreEqual(7d, plugin.SelectedGameTab.TotalDistanceKm);

            plugin.SelectedTopLevelTab = games;
            plugin.SelectedGameName = "Assetto Corsa";
            AffinityOverviewSummaryTests.InvokeApplySummarySnapshot(plugin, ExplorerSnapshot(1, false, false), null);
            Assert.AreSame(games, plugin.SelectedTopLevelTab);
            Assert.AreEqual("iRacing", plugin.SelectedGameTab.GameName);
            CollectionAssert.AreEqual(new[] { overview, games, settings }, plugin.TopLevelTabs.ToArray());
        }
    }
}
