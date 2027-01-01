using System.Collections.Generic;
using System.Linq;
using Affinity;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Affinity.Tests
{
    [TestClass]
    public class GameDistanceTabFilterTests
    {
        [TestMethod]
        public void SelectedTrackSummary_FiltersVisibleCarsForThatTrack()
        {
            GameDistanceTab tab = BuildSnapshot().GameTabs.Single();
            TrackDistanceSummary monza = tab.TrackSummaries.Single(summary => summary.TrackName == "monza_gp");

            tab.SelectedTrackSummary = monza;

            Assert.AreEqual("Filtered by track: Monza GP", tab.ActiveFilterDescription);
            Assert.AreEqual("Monza GP", tab.TopTrackSummary.TrackDisplayName);
            Assert.AreEqual(2, tab.VisibleCarSummaries.Count);
            Assert.AreEqual("BMW M3 GT2", tab.VisibleCarSummaries[0].CarModel);
            Assert.AreEqual(7.0, tab.VisibleCarSummaries.Sum(summary => summary.DistanceKm), 0.000001);
            Assert.AreEqual("Ferrari 488 GT3", tab.VisibleCarSummaries[1].CarModel);
            Assert.IsNull(tab.SelectedCarSummary);
        }

        [TestMethod]
        public void SelectedCarSummary_FiltersVisibleTracksForThatCarAndClearsTrackFilter()
        {
            GameDistanceTab tab = BuildSnapshot().GameTabs.Single();
            tab.SelectedTrackSummary = tab.TrackSummaries.Single(summary => summary.TrackName == "monza_gp");

            CarDistanceSummary ferrari = tab.CarSummaries.Single(summary => summary.CarModel == "Ferrari 488 GT3");
            tab.SelectedCarSummary = ferrari;

            Assert.AreEqual("Filtered by car: Ferrari 488 GT3", tab.ActiveFilterDescription);
            Assert.IsNull(tab.SelectedTrackSummary);
            Assert.AreEqual("Ferrari 488 GT3", tab.TopCarSummary.CarModel);
            Assert.AreEqual(2, tab.VisibleTrackSummaries.Count);
            Assert.AreEqual("spa", tab.VisibleTrackSummaries[0].TrackDisplayName);
            Assert.AreEqual("Monza GP", tab.VisibleTrackSummaries[1].TrackDisplayName);
            Assert.AreEqual(12.0, tab.VisibleTrackSummaries.Sum(summary => summary.DistanceKm), 0.000001);
        }

        [TestMethod]
        public void ClearFilter_RestoresFullTrackAndCarLists()
        {
            GameDistanceTab tab = BuildSnapshot().GameTabs.Single();
            tab.SelectedCarSummary = tab.CarSummaries.Single(summary => summary.CarModel == "Ferrari 488 GT3");

            tab.ClearFilter();

            Assert.AreEqual("No filter", tab.ActiveFilterDescription);
            Assert.IsFalse(tab.HasActiveFilter);
            Assert.IsNull(tab.SelectedTrackSummary);
            Assert.IsNull(tab.SelectedCarSummary);
            CollectionAssert.AreEqual(tab.TrackSummaries.Select(summary => summary.TrackName).ToList(), tab.VisibleTrackSummaries.Select(summary => summary.TrackName).ToList());
            CollectionAssert.AreEqual(tab.CarSummaries.Select(summary => summary.CarModel).ToList(), tab.VisibleCarSummaries.Select(summary => summary.CarModel).ToList());
            Assert.AreEqual(tab.TrackSummaries[0].TrackDisplayName, tab.TopTrackSummary.TrackDisplayName);
            Assert.AreEqual(tab.CarSummaries[0].CarModel, tab.TopCarSummary.CarModel);
        }

        [TestMethod]
        public void TrackSearchText_FiltersVisibleTracksAndUpdatesDescription()
        {
            GameDistanceTab tab = BuildSnapshot().GameTabs.Single();

            tab.TrackSearchText = "monza";

            Assert.AreEqual("Track search: monza", tab.ActiveFilterDescription);
            Assert.IsTrue(tab.HasActiveFilter);
            Assert.AreEqual(1, tab.VisibleTrackSummaries.Count);
            Assert.AreEqual("Monza GP", tab.VisibleTrackSummaries.Single().TrackDisplayName);
            CollectionAssert.AreEqual(
                tab.CarSummaries.Select(summary => summary.CarModel).ToList(),
                tab.VisibleCarSummaries.Select(summary => summary.CarModel).ToList());
            Assert.IsTrue(tab.HasVisibleTrackSummaries);
            Assert.IsTrue(tab.HasVisibleCarSummaries);
        }

        [TestMethod]
        public void CarSearchText_FiltersVisibleCarsAndUpdatesDescription()
        {
            GameDistanceTab tab = BuildSnapshot().GameTabs.Single();

            tab.CarSearchText = "ferrari";

            Assert.AreEqual("Car search: ferrari", tab.ActiveFilterDescription);
            Assert.IsTrue(tab.HasActiveFilter);
            Assert.AreEqual(1, tab.VisibleCarSummaries.Count);
            Assert.AreEqual("Ferrari 488 GT3", tab.VisibleCarSummaries.Single().CarModel);
            CollectionAssert.AreEqual(
                tab.TrackSummaries.Select(summary => summary.TrackName).ToList(),
                tab.VisibleTrackSummaries.Select(summary => summary.TrackName).ToList());
            Assert.IsTrue(tab.HasVisibleTrackSummaries);
            Assert.IsTrue(tab.HasVisibleCarSummaries);
        }

        [TestMethod]
        public void ClearFilter_ClearsTrackAndCarSearchText()
        {
            GameDistanceTab tab = BuildSnapshot().GameTabs.Single();
            tab.TrackSearchText = "monza";
            tab.CarSearchText = "ferrari";

            tab.ClearFilter();

            Assert.AreEqual(string.Empty, tab.TrackSearchText);
            Assert.AreEqual(string.Empty, tab.CarSearchText);
            Assert.AreEqual("No filter", tab.ActiveFilterDescription);
            Assert.IsFalse(tab.HasActiveFilter);
        }

        [TestMethod]
        public void SearchText_IsTrimmedInDescriptionAndWhitespaceDoesNotActivateFilter()
        {
            GameDistanceTab tab = BuildSnapshot().GameTabs.Single();

            tab.TrackSearchText = "  monza  ";
            tab.CarSearchText = "   ";

            Assert.AreEqual("Track search: monza", tab.ActiveFilterDescription);
            Assert.IsTrue(tab.HasActiveFilter);
            Assert.AreEqual(1, tab.VisibleTrackSummaries.Count);
            Assert.AreEqual("Monza GP", tab.VisibleTrackSummaries.Single().TrackDisplayName);

            tab.TrackSearchText = "   ";

            Assert.AreEqual("No filter", tab.ActiveFilterDescription);
            Assert.IsFalse(tab.HasActiveFilter);
            CollectionAssert.AreEqual(
                tab.TrackSummaries.Select(summary => summary.TrackName).ToList(),
                tab.VisibleTrackSummaries.Select(summary => summary.TrackName).ToList());
        }

        [TestMethod]
        public void SearchEmptyStateFlags_ReflectEmptyVisibleLists()
        {
            GameDistanceTab tab = BuildSnapshot().GameTabs.Single();

            tab.TrackSearchText = "zz-no-track";

            Assert.IsFalse(tab.HasVisibleTrackSummaries);
            Assert.IsTrue(tab.HasVisibleCarSummaries);
            Assert.IsTrue(tab.TrackEmptyStateText.Contains("Track search: zz-no-track"));

            tab.TrackSearchText = string.Empty;
            tab.CarSearchText = "zz-no-car";

            Assert.IsTrue(tab.HasVisibleTrackSummaries);
            Assert.IsFalse(tab.HasVisibleCarSummaries);
            Assert.IsTrue(tab.CarEmptyStateText.Contains("Car search: zz-no-car"));
        }

        [TestMethod]
        public void NoMatchSearches_ExposeStableTopCardEmptyStates()
        {
            GameDistanceTab tab = BuildSnapshot().GameTabs.Single();

            tab.TrackSearchText = "zz-no-track";

            Assert.IsNull(tab.TopTrackSummary);
            Assert.IsFalse(tab.HasTopTrackSummary);
            Assert.AreEqual("No matching tracks", tab.TopTrackEmptyStateText);
            Assert.IsNotNull(tab.TopCarSummary);
            Assert.IsTrue(tab.HasTopCarSummary);

            tab.TrackSearchText = string.Empty;
            tab.CarSearchText = "zz-no-car";

            Assert.IsNotNull(tab.TopTrackSummary);
            Assert.IsTrue(tab.HasTopTrackSummary);
            Assert.IsNull(tab.TopCarSummary);
            Assert.IsFalse(tab.HasTopCarSummary);
            Assert.AreEqual("No matching cars", tab.TopCarEmptyStateText);
        }

        [TestMethod]
        public void SelectedTrackSummary_WhenTrackSearchExcludesSelection_ClearsSelectedTrackAndUsesSearchedTrackList()
        {
            GameDistanceTab tab = BuildSnapshot().GameTabs.Single();
            tab.SelectedTrackSummary = tab.TrackSummaries.Single(summary => summary.TrackName == "monza_gp");

            tab.TrackSearchText = "spa";

            Assert.IsNull(tab.SelectedTrackSummary);
            Assert.AreEqual("Track search: spa", tab.ActiveFilterDescription);
            Assert.AreEqual(1, tab.VisibleTrackSummaries.Count);
            Assert.AreEqual("spa", tab.VisibleTrackSummaries.Single().TrackDisplayName);
            Assert.AreEqual(3, tab.VisibleCarSummaries.Count);
            CollectionAssert.Contains(tab.VisibleCarSummaries.Select(summary => summary.CarModel).ToList(), "Porsche 911 GT3 R");
            Assert.AreEqual("spa", tab.TopTrackSummary.TrackDisplayName);
        }

        [TestMethod]
        public void SelectedCarSummary_WhenCarSearchExcludesSelection_ClearsSelectedCarAndUsesSearchedCarList()
        {
            GameDistanceTab tab = BuildSnapshot().GameTabs.Single();
            tab.SelectedCarSummary = tab.CarSummaries.Single(summary => summary.CarModel == "Ferrari 488 GT3");

            tab.CarSearchText = "porsche";

            Assert.IsNull(tab.SelectedCarSummary);
            Assert.AreEqual("Car search: porsche", tab.ActiveFilterDescription);
            Assert.AreEqual(1, tab.VisibleCarSummaries.Count);
            Assert.AreEqual("Porsche 911 GT3 R", tab.VisibleCarSummaries.Single().CarModel);
            Assert.AreEqual(3, tab.VisibleTrackSummaries.Count);
            CollectionAssert.Contains(tab.VisibleTrackSummaries.Select(summary => summary.TrackName).ToList(), "nurburgring");
            Assert.AreEqual("Porsche 911 GT3 R", tab.TopCarSummary.CarModel);
        }

        [TestMethod]
        public void AllTimeLeaders_AggregateDistanceAndIgnoreExplorerFilters()
        {
            var tab = BuildSnapshot().GameTabs.Single();
            tab.SelectedSortModeKey = GameDistanceTab.SortByRecentlyDriven;
            tab.SelectedResultLimitKey = GameDistanceTab.ResultLimitTop5;
            tab.BrowseCars = true;
            tab.ExplorerSearch = "Porsche";
            tab.SelectedTimePeriodFilterKey = GameDistanceTab.TimePeriodLast7Days;
            tab.SetTimePeriodSummaries(tab.RawSummaries.Where(row => row.CarModel == "Porsche 911 GT3 R"));
            Assert.AreEqual("Porsche 911 GT3 R", tab.Explorer.Items.Single().Name);

            var tracks = tab.AllTimeTopTracks;
            var cars = tab.AllTimeTopCars;
            CollectionAssert.AreEqual(new[] { "spa", "Monza GP", "nurburgring" }, tracks.Select(t => t.DisplayName).ToArray());
            CollectionAssert.AreEqual(new[] { "Ferrari 488 GT3", "BMW M3 GT2", "Porsche 911 GT3 R" }, cars.Select(c => c.Name).ToArray());
            Assert.AreEqual(7d, tracks[1].DistanceDisplay);
            Assert.AreEqual("00:14:00", tracks[1].UsedTimeDisplay);
            Assert.AreEqual(7d / 18, tracks[1].BarFraction, 1e-6);
            Assert.AreEqual(12d, cars[0].DistanceDisplay);
            Assert.AreEqual("00:24:00", cars[0].UsedTimeDisplay);
            Assert.AreEqual(12d / 18, cars[0].BarFraction, 1e-6);
        }

        [TestMethod]
        public void AllTimeLeaders_LimitEachListToThreeAndKeepLayoutsAndDisplayUnits()
        {
            var rows = Enumerable.Range(1, 5).Select(i => new DistanceSummary
            {
                GameName = "iRacing", TrackNameWithConfig = "spa-" + i, TrackDisplayName = "Spa - Layout " + i,
                CarModel = "car_" + i, CarDisplayName = "Car " + i,
                TotalDistanceKm = i * 1.609344, TotalDistanceMiles = i, UsedTime = 600 - i * 60
            });
            var tab = AffinitySummaryBuilder.BuildSnapshot(rows, true, null).GameTabs.Single();
            tab.SelectedSortModeKey = GameDistanceTab.SortByTimeDriven;
            var tracks = tab.AllTimeTopTracks;
            var cars = tab.AllTimeTopCars;
            CollectionAssert.AreEqual(new[] { 1, 2, 3 }, tracks.Select(t => t.Rank).ToArray());
            CollectionAssert.AreEqual(new[] { "Car 5", "Car 4", "Car 3" }, cars.Select(c => c.DisplayName).ToArray());
            Assert.AreEqual("Spa · Layout 5", tracks[0].DisplayName);
            Assert.AreEqual(5d, tracks[0].DistanceDisplay);
            Assert.AreEqual(3d, cars[2].DistanceDisplay);
            // All five entries contribute to the 15-mile total, including the two outside the banner.
            Assert.AreEqual(5d / 15, tracks[0].BarFraction, 1e-6);
            Assert.AreEqual(3d / 15, cars[2].BarFraction, 1e-6);
        }

        [TestMethod]
        public void AllTimeLeaders_ZeroGameDistanceLeavesBothBarsEmpty()
        {
            var row = new DistanceSummary { GameName = "iRacing", CarModel = "Mazda", TrackNameWithConfig = "Spa", UsedTime = 10 };
            var tab = AffinitySummaryBuilder.BuildSnapshot(new[] { row }, false, null).GameTabs.Single();
            Assert.AreEqual(0d, tab.AllTimeTopTracks.Single().BarFraction);
            Assert.AreEqual(0d, tab.AllTimeTopCars.Single().BarFraction);
        }

        [TestMethod]
        public void Explorer_ModeSearchAndReset()
        {
            var tab = BuildSnapshot().GameTabs.Single();
            Assert.AreEqual("spa", tab.Explorer.Selected.Key);
            tab.ExplorerSearch = "Monza";
            Assert.AreEqual("monza_gp", tab.Explorer.Selected.Key);
            tab.BrowseCars = true;
            Assert.AreEqual("", tab.ExplorerSearch);
            Assert.AreEqual("Ferrari 488 GT3", tab.Explorer.Selected.Key);
            tab.ExplorerSearch = "missing";
            Assert.IsNull(tab.Explorer.Selected);
            Assert.AreEqual(0, tab.Explorer.Related.Count);
            Assert.AreEqual("No matching cars", tab.Explorer.EmptyMessage);
            tab.ClearFilter();
            Assert.IsFalse(tab.BrowseCars);
            Assert.AreEqual("spa", tab.Explorer.Selected.Key);
            Assert.IsFalse(tab.HasActiveFilter);
        }

        [TestMethod]
        public void Explorer_ResolvesSelectionAfterFilters()
        {
            var tab = BuildSnapshot().GameTabs.Single();
            var changed = new List<string>();
            tab.PropertyChanged += (sender, e) => changed.Add(e.PropertyName);
            var items = tab.Explorer.Items;
            tab.ExplorerSelectedKey = "monza_gp";
            Assert.AreSame(items, tab.Explorer.Items, "Moving the selection should keep the list and keyboard focus.");
            tab.ExplorerSelectedKey = null;
            tab.SelectedSortModeKey = GameDistanceTab.SortByTimeDriven;
            Assert.AreEqual("monza_gp", tab.ExplorerSelectedKey);
            tab.ExplorerSearch = "spa";
            Assert.AreEqual("spa", tab.ExplorerSelectedKey);
            tab.ExplorerSearch = "";
            Assert.AreEqual("spa", tab.ExplorerSelectedKey);
            tab.SetTimePeriodSummaries(Enumerable.Range(1, 6).Select(i => new DistanceSummary
            {
                TrackNameWithConfig = "Track " + i, CarModel = "A", UsedTime = i
            }));
            tab.ExplorerSelectedKey = "Track 1";
            Assert.AreEqual(6, tab.Explorer.Selected.Rank);
            changed.Clear();
            tab.SelectedResultLimitKey = GameDistanceTab.ResultLimitTop5;
            Assert.AreEqual("Track 6", tab.ExplorerSelectedKey);
            CollectionAssert.Contains(changed, nameof(tab.Explorer));
            CollectionAssert.Contains(changed, nameof(tab.ExplorerSelectedKey));
        }

        private static AffinitySummarySnapshot BuildSnapshot()
        {
            List<DistanceSummary> rows = new List<DistanceSummary>
            {
                new DistanceSummary
                {
                    GameName = "Assetto Corsa",
                    CarModel = "BMW M3 GT2",
                    TrackName = "monza",
                    TrackNameWithConfig = "monza_gp",
                    TotalDistanceKm = 5.0,
                    TotalDistanceMiles = 5.0 / 1.609344,
                    UsedTime = 600.0
                },
                new DistanceSummary
                {
                    GameName = "Assetto Corsa",
                    CarModel = "Ferrari 488 GT3",
                    TrackName = "spa",
                    TrackNameWithConfig = "spa",
                    TotalDistanceKm = 10.0,
                    TotalDistanceMiles = 10.0 / 1.609344,
                    UsedTime = 1200.0
                },
                new DistanceSummary
                {
                    GameName = "Assetto Corsa",
                    CarModel = "Ferrari 488 GT3",
                    TrackName = "monza",
                    TrackNameWithConfig = "monza_gp",
                    TotalDistanceKm = 2.0,
                    TotalDistanceMiles = 2.0 / 1.609344,
                    UsedTime = 240.0
                },
                new DistanceSummary
                {
                    GameName = "Assetto Corsa",
                    CarModel = "Porsche 911 GT3 R",
                    TrackName = "nurburgring",
                    TrackNameWithConfig = "nurburgring",
                    TotalDistanceKm = 1.0,
                    TotalDistanceMiles = 1.0 / 1.609344,
                    UsedTime = 120.0
                }
            };

            Dictionary<string, string> trackMap = new Dictionary<string, string>
            {
                ["monza_gp"] = "Monza GP"
            };

            return AffinitySummaryBuilder.BuildSnapshot(rows, displayInMiles: false, new AffinityTrackDisplayContext(trackMap));
        }
    }
}
