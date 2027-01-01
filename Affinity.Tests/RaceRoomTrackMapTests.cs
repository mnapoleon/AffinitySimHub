using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Affinity.Tests
{
    [TestClass]
    public class RaceRoomTrackMapTests
    {
        [TestMethod]
        public void RenamedLayouts_CombineHistoryAndFilterAcrossCarsWithoutMergingOtherLayouts()
        {
            var context = AffinityPlugin.LoadTrackMaps(AppDomain.CurrentDomain.BaseDirectory);
            const string tourist = "Nürburgring - Nordschleife-Tourist";
            var rows = new[]
            {
                Row("Nordschleife-Tourist", "BMW", 4),
                Row(tourist, "BMW", 3),
                Row("5093", "Audi", 2),
                Row("Nordschleife-NLS", "Audi", 8)
            };
            var snapshot = AffinitySummaryBuilder.BuildSnapshot(rows, false, context);
            var tab = snapshot.GameTabs.Single();
            Assert.AreEqual(2, tab.TrackSummaries.Count);
            Assert.AreEqual(tourist, snapshot.FeaturedTrackSummary.TrackDisplayName);
            Assert.AreEqual(9d, snapshot.FeaturedTrackSummary.DistanceKm);
            Assert.AreEqual(540d, snapshot.FeaturedTrackSummary.UsedTime);
            Assert.AreEqual(rows[0].LastUpdatedUtc, snapshot.FeaturedTrackSummary.LastUpdatedUtc);
            Assert.AreEqual(17d, tab.TotalDistanceKm);

            var view = GameExplorerBuilder.Build(tab, false, null, DateTime.Today);
            Assert.AreEqual("Nürburgring - Nordschleife", view.Selected.Name);
            Assert.AreEqual("Tourist", view.Selected.Layout);
            Assert.AreEqual("5093", view.Selected.Key);
            Assert.AreEqual(7d, view.Related.Single(car => car.Name == "BMW").DistanceDisplay);
            Assert.AreEqual(2d, view.Related.Single(car => car.Name == "Audi").DistanceDisplay);
            var related = GameExplorerBuilder.Build(tab, true, "BMW", DateTime.Today).Related.Single();
            Assert.AreEqual(view.Selected.Key, related.Key);
            Assert.AreEqual(7d, related.DistanceDisplay);

            tab.ApplyTrackFilter(view.Selected.Key);
            Assert.AreEqual(2d, tab.VisibleCarSummaries.Single(car => car.CarModel == "Audi").DistanceKm);
            tab.SetTimePeriodSummaries(tab.RawSummaries.Where(row => row.TrackNameWithConfig == tourist));
            Assert.AreEqual(3d, tab.SelectedTrackSummary.DistanceKm);
            Assert.AreEqual(view.Selected.Key, GameExplorerBuilder.Build(tab, false, null, DateTime.Today).Selected.Key);
        }

        [TestMethod]
        public void Overview_CombinesAliasesForTheSameCarOnly()
        {
            var context = AffinityPlugin.LoadTrackMaps(AppDomain.CurrentDomain.BaseDirectory);
            var rows = new[]
            {
                Row("Mid Ohio-Full", "BMW", 4),
                Row("Mid-Ohio Sports Car Course-Full", "BMW", 3),
                Row("1674", "Audi", 2)
            };
            var overview = new AffinityOverviewTab();
            overview.SetGames(GameDistanceTab.TimePeriodAllTime, AffinitySummaryBuilder.BuildSnapshot(rows, false, context).GameTabs);
            Assert.AreEqual(2, overview.Combinations.Count);
            Assert.AreEqual("Mid-Ohio Sports Car Course-Full · BMW", overview.Combinations.First().Label);
            Assert.AreEqual(7d / 9, overview.Combinations.First().BarFraction, 0.000001);
            overview.SelectedSortModeKey = GameDistanceTab.SortByTimeDriven;
            Assert.AreEqual("00:07:00", overview.Combinations.First().MetricDisplay);
        }

        private static DistanceSummary Row(string key, string car, int km) => new DistanceSummary
        {
            GameName = "RRRE", CarModel = car, TrackNameWithConfig = key,
            TotalDistanceKm = km, TotalDistanceMiles = km / 1.609344, UsedTime = km * 60,
            LastUpdatedUtc = new DateTime(2026, 10, km, 0, 0, 0, DateTimeKind.Utc)
        };

        [DataTestMethod]
        [DataRow("RRRE", "Interlagos-Grand Prix")]
        [DataRow("R3E", "10463")]
        [DataRow("RaceRoom Racing Experience", "Interlagos-Grand Prix")]
        public void ShippedMap_ChangesDisplayWithoutChangingHistoryKeys(string game, string key)
        {
            var context = AffinityPlugin.LoadTrackMaps(AppDomain.CurrentDomain.BaseDirectory);
            var row = new DistanceSummary { GameName = game, CarModel = "GT3", TrackNameWithConfig = key };
            var snapshot = AffinitySummaryBuilder.BuildSnapshot(new[] { row }, false, context);
            var tab = snapshot.GameTabs.Single();
            tab.ApplyCarFilter("GT3");

            Assert.AreEqual(key, tab.RawSummaries.Single().TrackNameWithConfig);
            Assert.AreEqual(key, tab.VisibleTrackSummaries.Single().TrackName);
            Assert.AreEqual("Autódromo José Carlos Pace-Grand Prix", tab.VisibleTrackSummaries.Single().TrackDisplayName);
            Assert.AreEqual("Autódromo José Carlos Pace-Grand Prix", snapshot.FeaturedTrackSummary.TrackDisplayName);
        }

        [DataTestMethod]
        [DataRow("Mid Ohio-Full", "Mid-Ohio Sports Car Course", "Full")]
        [DataRow("Mid-Ohio Sports Car Course-Full", "Mid-Ohio Sports Car Course", "Full")]
        [DataRow("13256", "Circuit de Spa-Francorchamps - Modern", "Grand Prix")]
        [DataRow("4246", "Circuit Paul Ricard", "Solution 1A-V2")]
        [DataRow("4247", "Circuit Paul Ricard", "Solution 1C-V2")]
        [DataRow("Brands Hatch Indy-Indy", "Brands Hatch Circuit", "Indy")]
        public void ShippedMap_ShowsLayoutBelowCircuitInExplorer(string key, string circuit, string layout)
        {
            var context = AffinityPlugin.LoadTrackMaps(AppDomain.CurrentDomain.BaseDirectory);
            var row = new DistanceSummary { GameName = "RRRE", CarModel = "GT3", TrackNameWithConfig = key };
            var tab = AffinitySummaryBuilder.BuildSnapshot(new[] { row }, false, context).GameTabs.Single();
            var selected = GameExplorerBuilder.Build(tab, false, null, DateTime.Today).Selected;
            var related = GameExplorerBuilder.Build(tab, true, "GT3", DateTime.Today).Related.Single();

            Assert.AreEqual(circuit, selected.Name);
            Assert.AreEqual(layout, selected.Layout);
            Assert.AreEqual(circuit, related.Name);
            Assert.AreEqual(layout, related.Layout);
            Assert.AreEqual(circuit + "-" + layout, tab.TrackSummaries.Single().TrackDisplayName);
        }

        [TestMethod]
        public void StructuredMap_UsesDeclaredFieldsAndKeepsDifferentLayoutIdsSeparate()
        {
            var context = LoadMaps(@"{
                ""91"": { ""circuit"": ""North-West"", ""layout"": ""Club-Short"", ""aliases"": [""old"", ""new""] },
                ""92"": { ""circuit"": ""North-West"", ""layout"": ""Club-Short"", ""aliases"": [""other""] }
            }");
            var rows = new[] { Row("old", "BMW", 3), Row("new", "BMW", 2), Row("91", "BMW", 1), Row("other", "BMW", 4) };
            var tab = AffinitySummaryBuilder.BuildSnapshot(rows, false, context).GameTabs.Single();
            var view = GameExplorerBuilder.Build(tab, false, "91", DateTime.Today);
            Assert.AreEqual(2, view.Items.Count);
            Assert.AreEqual("North-West", view.Selected.Name);
            Assert.AreEqual("Club-Short", view.Selected.Layout);
            Assert.AreEqual(6d, view.Selected.DistanceDisplay);
            Assert.AreEqual(4d, view.Items.Single(item => item.Key == "92").DistanceDisplay);
        }

        [DataTestMethod]
        [DataRow(null)]
        [DataRow("{broken")]
        [DataRow("{\"Test_Track-Club-Short\":\"Old flat label\"}")]
        [DataRow("{\"123\":{\"circuit\":\"Other\",\"layout\":\"Club\",\"aliases\":[\"other\"]}}")]
        [DataRow("{\"123\":{\"circuit\":\"   \",\"layout\":\"Club\",\"aliases\":[\"Test_Track-Club-Short\"]}}")]
        [DataRow("{\"123\":{\"circuit\":\"Test\",\"aliases\":[\"Test_Track-Club-Short\"]}}")]
        public void UnavailableMapping_KeepsOriginalCircuitAndLayoutAndDoesNotAffectAc(string json)
        {
            const string key = "Test_Track-Club-Short";
            var context = LoadMaps(json);
            var row = new DistanceSummary { GameName = "RRRE", CarModel = "GT3", TrackNameWithConfig = key };
            var track = AffinitySummaryBuilder.BuildSnapshot(new[] { row }, false, context).FeaturedTrackSummary;
            Assert.AreEqual(key, track.TrackDisplayName);
            Assert.AreEqual("Test Track", track.CircuitNameDisplay);
            Assert.AreEqual("Club-Short", track.CircuitLayoutDisplay);
            Assert.AreEqual("AC Only", new AssettoCorsaProfile().GetTrackDisplayName(key, context));
        }

        private static AffinityTrackDisplayContext LoadMaps(string json)
        {
            string directory = Path.Combine(Path.GetTempPath(), "AffinityTests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                File.WriteAllText(Path.Combine(directory, "ac_track_id_map.json"), "{\"Test_Track-Club-Short\":\"AC Only\"}");
                // An old installation can still have an outdated map next to Affinity.dll.
                File.WriteAllText(Path.Combine(directory, "rrre_track_id_map.json"),
                    @"{""91"":{""circuit"":""Stale"",""layout"":""Root"",""aliases"":[""old"",""Test_Track-Club-Short""]}}");
                if (json != null)
                {
                    string storage = Path.Combine(directory, "PluginsData", "Affinity");
                    Directory.CreateDirectory(storage);
                    File.WriteAllText(Path.Combine(storage, "rrre_track_id_map.json"), json);
                }

                return AffinityPlugin.LoadTrackMaps(directory);
            }
            finally
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }
}
