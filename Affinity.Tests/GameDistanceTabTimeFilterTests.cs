using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Affinity;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Affinity.Tests
{
    [TestClass]
    public class GameDistanceTabTimeFilterTests
    {
        [TestMethod]
        public void SetTimePeriodSummaries_UpdatesCurrentTabWithoutChangingAllTimeRows()
        {
            GameDistanceTab tab = BuildTab();

            tab.SelectedTimePeriodFilterKey = GameDistanceTab.TimePeriodLast30Days;
            tab.SetTimePeriodSummaries(new[]
            {
                Row("Assetto Corsa", "Ferrari 488 GT3", "spa", 4.0, 2400.0, new DateTime(2026, 6, 20, 0, 0, 0, DateTimeKind.Utc))
            });

            Assert.AreEqual(5, tab.RawSummaries.Count);
            Assert.AreEqual(1, tab.VisibleTrackSummaries.Count);
            Assert.AreEqual("spa", tab.VisibleTrackSummaries.Single().TrackName);
            Assert.AreEqual(1, tab.VisibleCarSummaries.Count);
            Assert.AreEqual("Ferrari 488 GT3", tab.VisibleCarSummaries.Single().CarModel);
            Assert.AreEqual("Period: Last 30 days", tab.ActiveFilterDescription);
        }

        [TestMethod]
        public void SortByTimeAndTopLimit_AppliesToTrackAndCarSummaries()
        {
            GameDistanceTab tab = BuildTab();

            tab.SelectedSortModeKey = GameDistanceTab.SortByTimeDriven;
            tab.SelectedResultLimitKey = GameDistanceTab.ResultLimitTop5;

            Assert.AreEqual("spa", tab.VisibleTrackSummaries[0].TrackName);
            Assert.AreEqual("nurburgring", tab.VisibleTrackSummaries[1].TrackName);
            Assert.AreEqual(4, tab.VisibleTrackSummaries.Count);
            Assert.AreEqual("Ferrari 488 GT3", tab.VisibleCarSummaries[0].CarModel);
            Assert.AreEqual("Porsche 911 GT3 R", tab.VisibleCarSummaries[1].CarModel);
            Assert.AreEqual("Sort: Time driven; Limit: Top 5", tab.ActiveFilterDescription);
        }

        [TestMethod]
        public void PublicFilterSurface_DoesNotExposeRecencyFilter()
        {
            List<string> recencyMembers = typeof(GameDistanceTab)
                .GetMembers(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static)
                .Where(member => member.Name.IndexOf("Recency", StringComparison.OrdinalIgnoreCase) >= 0)
                .Select(member => member.Name)
                .Distinct()
                .OrderBy(name => name)
                .ToList();

            CollectionAssert.AreEqual(new List<string>(), recencyMembers);
        }

        [TestMethod]
        public void TrackFilter_ComposesWithTimeFilters()
        {
            GameDistanceTab tab = BuildTab();
            tab.SelectedSortModeKey = GameDistanceTab.SortByTimeDriven;
            tab.SelectedResultLimitKey = GameDistanceTab.ResultLimitTop5;

            tab.SelectedTrackSummary = tab.TrackSummaries.Single(summary => summary.TrackName == "monza_gp");

            Assert.AreEqual("monza_gp", tab.TopTrackSummary.TrackName);
            Assert.AreEqual(2, tab.VisibleCarSummaries.Count);
            Assert.AreEqual("BMW M3 GT2", tab.VisibleCarSummaries[0].CarModel);
            Assert.AreEqual("Ferrari 488 GT3", tab.VisibleCarSummaries[1].CarModel);
            Assert.AreEqual("Filtered by track: Monza GP; Sort: Time driven; Limit: Top 5", tab.ActiveFilterDescription);
        }

        [TestMethod]
        public void TrackSearch_MatchesCircuitNameAndLayoutDisplayText()
        {
            GameDistanceTab tab = AffinitySummaryBuilder.BuildSnapshot(new[]
            {
                Row(
                    "Automobilista 2",
                    "Formula Trainer",
                    "Buenos_Aires-Buenos_Aires_Circuito_15",
                    1.0,
                    60.0,
                    new DateTime(2026, 6, 20, 0, 0, 0, DateTimeKind.Utc))
            }, displayInMiles: false, trackDisplayContext: null).GameTabs.Single();

            tab.TrackSearchText = "Circuito 15";

            Assert.AreEqual(1, tab.VisibleTrackSummaries.Count);
            Assert.AreEqual("Buenos Aires", tab.VisibleTrackSummaries.Single().CircuitNameDisplay);
            Assert.AreEqual("Buenos Aires Circuito 15", tab.VisibleTrackSummaries.Single().CircuitLayoutDisplay);
        }

        [TestMethod]
        public void ClearFilter_ResetsTimeFiltersAndRestoresAllTimeRows()
        {
            GameDistanceTab tab = BuildTab();
            tab.SelectedTimePeriodFilterKey = GameDistanceTab.TimePeriodLast7Days;
            tab.SetTimePeriodSummaries(new[]
            {
                Row("Assetto Corsa", "Ferrari 488 GT3", "spa", 4.0, 2400.0, new DateTime(2026, 6, 20, 0, 0, 0, DateTimeKind.Utc))
            });
            tab.SelectedSortModeKey = GameDistanceTab.SortByTimeDriven;
            tab.SelectedResultLimitKey = GameDistanceTab.ResultLimitTop5;

            tab.ClearFilter();

            Assert.AreEqual(GameDistanceTab.TimePeriodAllTime, tab.SelectedTimePeriodFilterKey);
            Assert.AreEqual(GameDistanceTab.SortByDistance, tab.SelectedSortModeKey);
            Assert.AreEqual(GameDistanceTab.ResultLimitAll, tab.SelectedResultLimitKey);
            Assert.AreEqual(4, tab.VisibleTrackSummaries.Count);
            Assert.AreEqual(4, tab.VisibleCarSummaries.Count);
            Assert.AreEqual("No filter", tab.ActiveFilterDescription);
        }

        [TestMethod]
        public void Explorer_UsesFullPeriodForSharesAndSelectedPairsForDetails()
        {
            var tab = BuildTab();
            tab.TrackSearchText = "monza";
            var view = GameExplorerBuilder.Build(tab, false, "monza_gp", new DateTime(2026, 6, 21));
            Assert.AreEqual(21d, view.PeriodDistanceDisplay, 1e-6);
            Assert.AreEqual(3240d, view.PeriodSeconds, 1e-6);
            Assert.AreEqual(7d, view.Selected.DistanceDisplay, 1e-6);
            Assert.AreEqual(100d * 7 / 21, view.SharePercent.Value, 1e-6);
            Assert.AreEqual(2, view.RelatedCount);
            CollectionAssert.AreEqual(new[] { "BMW M3 GT2", "Ferrari 488 GT3" },
                view.Related.Select(r => r.Key).ToArray());
            Assert.AreEqual(5d / 7, view.Related[0].BarFraction, 1e-6);
            Assert.AreEqual(2d / 7, view.Related[1].BarFraction, 1e-6);
        }

        [TestMethod]
        public void Explorer_CarTimeAndRecentRanking()
        {
            var tab = BuildTab();
            tab.SelectedSortModeKey = GameDistanceTab.SortByTimeDriven;
            var view = GameExplorerBuilder.Build(tab, true, "Ferrari 488 GT3", DateTime.Today);
            Assert.AreEqual(12d, view.Selected.DistanceDisplay);
            Assert.AreEqual(1440d, view.Selected.UsedTime);
            Assert.AreEqual(100d * 1440 / 3240, view.SharePercent.Value, 1e-6);
            CollectionAssert.AreEqual(new[] { "spa", "monza_gp" }, view.Related.Select(r => r.Key).ToArray());
            Assert.AreEqual(1200d / 1440, view.Related[0].BarFraction, 1e-6);
            Assert.AreEqual(240d / 1440, view.Related[1].BarFraction, 1e-6);
            tab.SelectedSortModeKey = GameDistanceTab.SortByRecentlyDriven;
            view = GameExplorerBuilder.Build(tab, true, "Ferrari 488 GT3", DateTime.Today);
            Assert.IsFalse(view.ShowBars);
            Assert.AreEqual("spa", view.Related.First().Key);
            Assert.AreEqual(100d * 12 / 21, view.SharePercent.Value, 1e-6);
        }

        [TestMethod]
        public void Explorer_SeparatesLayouts()
        {
            var rows = new[] { Row("Assetto Corsa", "A", "one", 2, 60, default),
                               Row("Assetto Corsa", "B", "two", 1, 60, default) };
            var map = new Dictionary<string, string> { ["one"] = "Monza", ["two"] = "Monza" };
            var tab = AffinitySummaryBuilder.BuildSnapshot(rows, false, new AffinityTrackDisplayContext(map)).GameTabs.Single();
            Assert.AreEqual(1, tab.TrackSummaries.Select(t => t.TrackDisplayName).Distinct().Count());
            Assert.AreEqual("A", GameExplorerBuilder.Build(tab, false, "one", DateTime.Today).Related.Single().Key);
            Assert.AreEqual("B", GameExplorerBuilder.Build(tab, false, "two", DateTime.Today).Related.Single().Key);
        }

        [TestMethod]
        public void Explorer_TopFiveKeepsFullCount()
        {
            var tab = BuildTab();
            var rows = Enumerable.Range(1, 6).Select(i => Row("iRacing", "Car " + i, "one", i, 60, default));
            tab.SetTimePeriodSummaries(rows.Concat(new[] { Row("iRacing", "B", "two", 9, 60, default) }));
            tab.SelectedResultLimitKey = GameDistanceTab.ResultLimitTop5;
            var view = GameExplorerBuilder.Build(tab, false, "one", DateTime.Today);
            Assert.AreEqual(5, view.Related.Count);
            Assert.AreEqual(6, view.RelatedCount);
            Assert.AreEqual(21d, view.Selected.DistanceDisplay);
            Assert.AreEqual(30d, view.PeriodDistanceDisplay);
            Assert.AreEqual(70d, view.SharePercent.Value, 1e-6);
            Assert.AreEqual(6d / 21, view.Related[0].BarFraction, 1e-6);
            Assert.AreEqual(20d / 21, view.Related.Sum(r => r.BarFraction), 1e-6);
        }

        [TestMethod]
        public void Explorer_RelatedSharesUseSelectedCarAndPeriodForEachMetric()
        {
            var tab = BuildTab();
            tab.SelectedTimePeriodFilterKey = GameDistanceTab.TimePeriodLast7Days;
            tab.SetTimePeriodSummaries(new[]
            {
                Row("Assetto Corsa", "Ferrari 488 GT3", "spa", 3, 60, default),
                Row("Assetto Corsa", "Ferrari 488 GT3", "monza_gp", 1, 240, default),
                Row("Assetto Corsa", "BMW M3 GT2", "spa", 20, 900, default)
            });
            tab.BrowseCars = true;
            tab.ExplorerSelectedKey = "Ferrari 488 GT3";
            Assert.AreEqual("spa", tab.Explorer.Related[0].Key);
            Assert.AreEqual(0.75, tab.Explorer.Related[0].BarFraction, 1e-6);
            tab.SelectedSortModeKey = GameDistanceTab.SortByTimeDriven;
            Assert.AreEqual("monza_gp", tab.Explorer.Related[0].Key);
            Assert.AreEqual(0.8, tab.Explorer.Related[0].BarFraction, 1e-6);
            Assert.AreEqual(0.2, tab.Explorer.Related[1].BarFraction, 1e-6);
            tab.ExplorerSelectedKey = "BMW M3 GT2";
            Assert.AreEqual(1d, tab.Explorer.Related.Single().BarFraction);
        }

        [TestMethod]
        public void Explorer_HandlesUnitsDatesAndZeros()
        {
            var noon = new DateTime(2026, 6, 20, 12, 0, 0, DateTimeKind.Local);
            var tab = BuildTab();
            tab.DisplayInMiles = true;
            var rows = Enumerable.Range(0, 4).Select(i =>
                Row("iRacing", "A", "T" + i, 3 - i, 0, i == 3 ? default : noon.AddDays(-i).ToUniversalTime()));
            tab.SetTimePeriodSummaries(rows);
            var view = GameExplorerBuilder.Build(tab, false, "T0", noon.Date);
            Assert.AreEqual(3 / 1.609344, view.Selected.DistanceDisplay, 1e-6);
            Assert.AreEqual(50d, view.SharePercent.Value, 1e-6);
            CollectionAssert.AreEqual(new[] { "Today", "Yesterday", noon.AddDays(-2).ToShortDateString(), "—" },
                view.Items.Select(r => r.LastDrivenDisplay).ToArray());
            Assert.AreEqual(0d, GameExplorerBuilder.Build(tab, false, "T3", noon.Date).SharePercent.Value);
            tab.SelectedSortModeKey = GameDistanceTab.SortByTimeDriven;
            var noTime = GameExplorerBuilder.Build(tab, false, "T0", noon.Date);
            Assert.IsNull(noTime.SharePercent);
            Assert.AreEqual(0d, noTime.Related.Single().BarFraction);
        }

        [TestMethod]
        public void Explorer_EmptyPeriod()
        {
            var tab = BuildTab();
            Assert.IsNotNull(tab.Explorer.Selected);
            tab.SetTimePeriodSummaries(Array.Empty<DistanceSummary>());
            Assert.AreEqual("No driving in this period", tab.Explorer.EmptyMessage);
            Assert.IsNull(tab.ExplorerSelectedKey);
            Assert.IsNull(tab.Explorer.Selected);
            Assert.IsNull(tab.Explorer.SharePercent);
            Assert.AreEqual(0d, tab.Explorer.PeriodDistanceDisplay);
            Assert.AreEqual(0d, tab.Explorer.PeriodSeconds);
        }

        [TestMethod]
        public void Explorer_OmitsDuplicateCircuitLabel()
        {
            var tab = BuildTab();
            var view = GameExplorerBuilder.Build(tab, false, "monza_gp", DateTime.Today);
            Assert.AreEqual("Monza GP", view.Selected.Name);
            Assert.AreEqual(string.Empty, view.Selected.Layout);
        }

        [TestMethod]
        public void Explorer_SelectionAfterMidnightUpdatesBothLists()
        {
            var tab = BuildTab();
            var noon = new DateTime(2026, 6, 20, 12, 0, 0, DateTimeKind.Local);
            tab.SetTimePeriodSummaries(new[] { Row("iRacing", "Car", "spa", 1, 60, noon.ToUniversalTime()) });
            var view = GameExplorerBuilder.Build(tab, false, "spa", noon.Date);
            Assert.AreEqual("Today", view.Selected.LastDrivenDisplay);
            view = GameExplorerBuilder.Select(tab, view, false, "spa", noon.Date.AddDays(1));
            Assert.AreEqual("Yesterday", view.Selected.LastDrivenDisplay);
            Assert.AreEqual("Yesterday", view.Related.Single().LastDrivenDisplay);
        }

        private static GameDistanceTab BuildTab()
        {
            Dictionary<string, string> trackMap = new Dictionary<string, string>
            {
                ["monza_gp"] = "Monza GP"
            };

            return AffinitySummaryBuilder.BuildSnapshot(new[]
            {
                Row("Assetto Corsa", "BMW M3 GT2", "monza_gp", 5.0, 600.0, new DateTime(2026, 6, 15, 0, 0, 0, DateTimeKind.Utc)),
                Row("Assetto Corsa", "Ferrari 488 GT3", "spa", 10.0, 1200.0, new DateTime(2026, 6, 20, 0, 0, 0, DateTimeKind.Utc)),
                Row("Assetto Corsa", "Ferrari 488 GT3", "monza_gp", 2.0, 240.0, new DateTime(2026, 6, 18, 0, 0, 0, DateTimeKind.Utc)),
                Row("Assetto Corsa", "Porsche 911 GT3 R", "nurburgring", 1.0, 900.0, new DateTime(2026, 5, 1, 0, 0, 0, DateTimeKind.Utc)),
                Row("Assetto Corsa", "Lotus 49", "ks_silverstone", 3.0, 300.0, new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc))
            }, displayInMiles: false, new AffinityTrackDisplayContext(trackMap)).GameTabs.Single();
        }

        private static DistanceSummary Row(
            string gameName,
            string carModel,
            string trackNameWithConfig,
            double distanceKm,
            double usedTime,
            DateTime lastUpdatedUtc)
        {
            return new DistanceSummary
            {
                GameName = gameName,
                CarModel = carModel,
                TrackName = trackNameWithConfig,
                TrackNameWithConfig = trackNameWithConfig,
                TrackDisplayName = trackNameWithConfig,
                TotalDistanceKm = distanceKm,
                TotalDistanceMiles = distanceKm / 1.609344,
                UsedTime = usedTime,
                LastUpdatedUtc = lastUpdatedUtc
            };
        }
    }
}
