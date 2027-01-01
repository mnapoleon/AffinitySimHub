using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Affinity;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Affinity.Tests
{
    [TestClass]
    public class AffinityOverviewSummaryTests
    {
        [TestMethod]
        public void Explorer_RanksByPeriodSharesAndKeepsTheSelectedGameDuringRefresh()
        {
            var plugin = new AffinityPlugin();
            var tab = plugin.TopLevelTabs.OfType<AffinityOverviewTab>().Single();
            plugin.SelectedTopLevelTab = tab;
            var rows = new[]
            {
                new DistanceSummary { GameName = "iRacing", TrackNameWithConfig = "Spa", CarModel = "BMW", TotalDistanceKm = 40, UsedTime = 10 },
                new DistanceSummary { GameName = "iRacing", TrackNameWithConfig = "Imola", CarModel = "GT3", CarDisplayName = "Porsche", TotalDistanceKm = 20, UsedTime = 20 },
                new DistanceSummary { GameName = "Assetto Corsa", TrackNameWithConfig = "Monza", CarModel = "Lotus", TotalDistanceKm = 40, UsedTime = 90 }
            };
            var snapshot = AffinitySummaryBuilder.BuildSnapshot(rows, false, null);
            InvokeApplySummarySnapshot(plugin, snapshot, null);
            Assert.AreEqual("iRacing", tab.SelectedGameName);
            Assert.AreEqual(60d, tab.SharePercent.Value, 0.001);
            Assert.AreEqual("Spa · BMW", tab.Combinations.First().Label);
            Assert.AreEqual(2.0 / 3, tab.Combinations.First().BarFraction, 0.001);
            tab.SelectedSortModeKey = GameDistanceTab.SortByTimeDriven;
            Assert.AreEqual("Assetto Corsa", tab.Games.First().GameName);
            Assert.AreEqual(25d, tab.SharePercent.Value, 0.001);
            Assert.AreEqual("Imola · Porsche", tab.Combinations.First().Label);
            tab.SelectedGameName = "Assetto Corsa";
            InvokeApplySummarySnapshot(plugin, AffinitySummaryBuilder.BuildSnapshot(rows, false, null), null);
            Assert.AreSame(tab, plugin.SelectedTopLevelTab);
            Assert.AreEqual("Assetto Corsa", tab.SelectedGameName);
            Assert.AreEqual(75d, tab.SharePercent.Value, 0.001);
            InvokeApplySummarySnapshot(plugin, null, null);
            Assert.IsNull(tab.SelectedGameName);
            Assert.IsNull(tab.SharePercent);
            Assert.AreEqual(0, tab.Combinations.Count);
        }

        [TestMethod]
        public void Explorer_PeriodUsesStoredRowsWithoutChangingTheIndividualTabs()
        {
            WithRepository((plugin, repository) =>
            {
                AddSession(repository, "old", DateTime.Now.AddDays(-40));
                AddSession(repository, "recent", DateTime.Now.AddDays(-2));
                var tab = plugin.TopLevelTabs.OfType<AffinityOverviewTab>().Single();
                var rows = repository.GetGameDistanceSummaries();
                var snapshot = AffinitySummaryBuilder.BuildSnapshot(rows, false, null);
                InvokeApplySummarySnapshot(plugin, snapshot, null);
                plugin.ApplyOverviewPeriod(GameDistanceTab.TimePeriodLast7Days);
                Assert.AreEqual(1d, tab.SelectedGame.TotalDistanceDisplay);
                Assert.AreEqual(2d, plugin.TotalDistanceDisplay);
                Assert.AreEqual(GameDistanceTab.TimePeriodAllTime, plugin.GameTabs.Single().SelectedTimePeriodFilterKey);
                InvokeApplySummarySnapshot(plugin, snapshot, null);
                Assert.AreEqual(1d, tab.SelectedGame.TotalDistanceDisplay);
                plugin.DisplayInMiles = true;
                Assert.AreEqual(1 / 1.609344, tab.SelectedGame.TotalDistanceDisplay, 0.001);
            });
        }

        [TestMethod]
        public void NewPlugin_InitializesOverviewAndPatternStateSafely()
        {
            var plugin = new AffinityPlugin();
            Assert.AreEqual("Top Overall", plugin.OverallTopSummarySection.Header);
            var overview = plugin.TopLevelTabs.OfType<AffinityOverviewTab>().Single();
            Assert.AreEqual(GameDistanceTab.TimePeriodAllTime, overview.PeriodKey);
            CollectionAssert.AreEquivalent(new[] { "AllTime", "ThisMonth", "LastMonth", "Last7Days", "Last30Days", "Last90Days", "ThisYear" },
                overview.PeriodOptions.Select(option => option.Key).ToArray());
            AssertEmptySnapshot(GetProperty<AffinityPatternSnapshot>(plugin, "DrivingPatternSnapshot"));
        }

        [TestMethod]
        public void ApplySummarySnapshot_PopulatesOverviewAndPatternSources()
        {
            var plugin = new AffinityPlugin();
            var summary = new AffinitySummarySnapshot
            {
                FeaturedGameTab = new GameDistanceTab { GameName = "All Game", GameLogoPath = @"C:\SimHub\Logos\All Game.jpg" },
                FeaturedTrackSummary = new TrackDistanceSummary { TrackDisplayName = "All Track" },
                FeaturedCarSummary = new CarDistanceSummary { CarModel = "All Car" },
                TotalDistanceKm = 12.5,
                TotalUsedTime = 600
            };
            var pattern = new AffinityPatternSnapshot { HasSufficientData = true };
            string notifiedProperty = null;
            plugin.PropertyChanged += (sender, args) => { if (args.PropertyName == "DrivingPatternSnapshot") notifiedProperty = args.PropertyName; };

            InvokeApplySummarySnapshot(plugin, summary, pattern);

            Assert.AreEqual("Top Overall", plugin.OverallTopSummarySection.Header);
            Assert.AreSame(summary.FeaturedGameTab, plugin.OverallTopSummarySection.FeaturedGameTab);
            Assert.AreSame(summary.FeaturedGameTab, plugin.FeaturedGameTab);
            Assert.AreSame(summary.FeaturedTrackSummary, plugin.FeaturedTrackSummary);
            Assert.AreSame(summary.FeaturedCarSummary, plugin.FeaturedCarSummary);
            Assert.AreEqual(12.5, plugin.TotalDistanceKm);
            Assert.AreEqual(600.0, plugin.TotalUsedTime);
            Assert.AreSame(pattern, GetProperty<AffinityPatternSnapshot>(plugin, "DrivingPatternSnapshot"));
            Assert.AreEqual("DrivingPatternSnapshot", notifiedProperty);
        }

        [TestMethod]
        public void ApplySummarySnapshot_NullInputsLeaveBindableEmptyState()
        {
            var plugin = new AffinityPlugin();
            InvokeApplySummarySnapshot(plugin, null, null);
            Assert.IsNotNull(plugin.OverallTopSummarySection);
            AssertEmptySnapshot(GetProperty<AffinityPatternSnapshot>(plugin, "DrivingPatternSnapshot"));
            Assert.AreEqual(0, plugin.GameTabs.Count);
        }

        [TestMethod]
        public void OverviewPeriod_UpdatesExplorerAndPatternsTogetherAndKeepsAllTimeTrends()
        {
            WithRepository((plugin, repository) =>
            {
                var now = DateTime.Now;
                for (int i = 1; i <= 5; i++)
                    AddSession(repository, "recent-" + i, now.AddDays(-i));
                AddSession(repository, "older", now.AddDays(-60));
                AddSession(repository, "oldest", now.AddDays(-150));
                AddSession(repository, "legacy-import", now.AddDays(-180));
                var tab = plugin.TopLevelTabs.OfType<AffinityOverviewTab>().Single();
                var rows = repository.GetGameDistanceSummaries();
                InvokeApplySummarySnapshot(plugin, AffinitySummaryBuilder.BuildSnapshot(rows, false, null), null);

                plugin.ApplyOverviewPeriod("Last7Days");
                Assert.AreEqual(5d, tab.PeriodDistance);
                Assert.AreEqual(5, plugin.DrivingPatternSnapshot.Comparison.CurrentSessionCount);
                plugin.ApplyOverviewPeriod("Last90Days");
                Assert.AreEqual(6d, tab.PeriodDistance);
                Assert.AreEqual(6, plugin.DrivingPatternSnapshot.Comparison.CurrentSessionCount);
                plugin.ApplyOverviewPeriod("AllTime");
                Assert.AreEqual(8d, tab.PeriodDistance);
                var comparison = plugin.DrivingPatternSnapshot.Comparison;
                Assert.AreEqual(7, comparison.CurrentSessionCount, "Imported legacy dates cannot establish driving patterns.");
                Assert.IsFalse(comparison.HasComparison);
                Assert.AreEqual(7, comparison.TrendBuckets.Sum(bucket => bucket.SessionCount));
                Assert.AreEqual(1, comparison.TrendBuckets.First().SessionCount);
                Assert.AreEqual(5, comparison.TrendBuckets.Last().SessionCount);
            });
        }

        [TestMethod]
        public void BuildPatternSnapshot_PartitionsRollingSessionsAtHalfOpenBoundaries()
        {
            WithRepository((plugin, repository) =>
            {
                AddSession(repository, "previous-start", new DateTime(2026, 5, 3, 12, 0, 0, DateTimeKind.Local));
                AddSession(repository, "previous-middle", new DateTime(2026, 5, 20, 12, 0, 0, DateTimeKind.Local));
                AddSession(repository, "previous-end", new DateTime(2026, 6, 2, 11, 59, 59, DateTimeKind.Local));
                for (int day = 2; day <= 6; day++) AddSession(repository, "current-" + day, new DateTime(2026, 6, day, 12, 0, 0, DateTimeKind.Local));
                AddSession(repository, "before-range", new DateTime(2026, 5, 3, 11, 59, 59, DateTimeKind.Local));
                AddSession(repository, "at-end", new DateTime(2026, 7, 2, 12, 0, 0, DateTimeKind.Local));
                AddSession(repository, "legacy-imported", new DateTime(2026, 6, 10, 12, 0, 0, DateTimeKind.Local));

                AffinityPatternSnapshot snapshot = BuildPatternSnapshot(plugin, new DateTime(2026, 7, 2, 12, 0, 0, DateTimeKind.Local));

                Assert.IsTrue(snapshot.HasSufficientData);
                Assert.AreEqual(5, snapshot.Comparison.CurrentSessionCount);
                Assert.AreEqual(5000.0, snapshot.Comparison.CurrentDistanceMeters);
                Assert.IsTrue(snapshot.Comparison.HasComparison);
                Assert.AreEqual(2, snapshot.Comparison.SessionCountDifference);
            });
        }

        [TestMethod]
        public void BuildPatternSnapshot_ExcludesGapBetweenYearToDateComparisonWindows()
        {
            WithRepository((plugin, repository) =>
            {
                for (int day = 1; day <= 3; day++) AddSession(repository, "previous-" + day, new DateTime(2025, 1, day, 12, 0, 0, DateTimeKind.Local));
                for (int day = 1; day <= 5; day++) AddSession(repository, "current-" + day, new DateTime(2026, 1, day, 12, 0, 0, DateTimeKind.Local));
                AddSession(repository, "at-previous-end", new DateTime(2025, 7, 2, 12, 0, 0, DateTimeKind.Local));
                AddSession(repository, "in-gap", new DateTime(2025, 12, 1, 12, 0, 0, DateTimeKind.Local));

                AffinityPatternSnapshot snapshot = BuildPatternSnapshot(plugin, new DateTime(2026, 7, 2, 12, 0, 0, DateTimeKind.Local), "ThisYear");

                Assert.AreEqual(5, snapshot.Comparison.CurrentSessionCount);
                Assert.IsTrue(snapshot.Comparison.HasComparison);
                Assert.AreEqual(2, snapshot.Comparison.SessionCountDifference);
            });
        }

        [TestMethod]
        public void BuildPatternSnapshot_CombinesRaceRoomLayoutNamesWithoutRewritingSessions()
        {
            WithRepository((plugin, repository) =>
            {
                typeof(AffinityPlugin).GetField("_trackDisplayContext", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(plugin, AffinityPlugin.LoadTrackMaps(AppDomain.CurrentDomain.BaseDirectory));
                for (int day = 2; day <= 6; day++)
                {
                    var start = new DateTime(2026, 6, day + 10, 12, 0, 0, DateTimeKind.Utc);
                    string key = day < 4 ? "Monza Circuit-Junior" : "Autodromo di Monza-Junior";
                    repository.UpsertSession("monza-" + day, "RRRE", "BMW", "Monza", key, start,
                        start.AddMinutes(10), 1000, 600);
                }

                var snapshot = BuildPatternSnapshot(plugin, new DateTime(2026, 7, 2, 12, 0, 0, DateTimeKind.Local));
                Assert.AreEqual(1, snapshot.TrackShares.Count);
                Assert.AreEqual(5d, snapshot.TrackShares.Single().DistanceDisplay);
                Assert.AreEqual(5, snapshot.Comparison.CurrentSessionCount);
                Assert.AreEqual(2, repository.GetGameDistanceSummaries().Count);
            });
        }

        [TestMethod]
        public void BuildPatternSnapshot_AppliesGameProfileTrackDisplayNames()
        {
            WithRepository((plugin, repository) =>
            {
                var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["ks_brands_hatch-indy"] = "Brands Hatch - Indy"
                };
                typeof(AffinityPlugin).GetField("_trackDisplayContext", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(plugin, new AffinityTrackDisplayContext(map));
                for (int day = 2; day <= 6; day++)
                {
                    DateTime startedLocal = new DateTime(2026, 6, day, 12, 0, 0, DateTimeKind.Local);
                    repository.UpsertSession("mapped-" + day, "Assetto Corsa", "MX-5",
                        "ks_brands_hatch", "ks_brands_hatch-indy", startedLocal.ToUniversalTime(),
                        startedLocal.AddMinutes(10).ToUniversalTime(), 1000, 600);
                }

                AffinityPatternSnapshot snapshot = BuildPatternSnapshot(
                    plugin, new DateTime(2026, 7, 2, 12, 0, 0, DateTimeKind.Local));

                Assert.AreEqual("Brands Hatch - Indy", snapshot.TrackShares.Single().TrackDisplayName);
            });
        }

        private static void WithRepository(Action<AffinityPlugin, AffinitySqliteRepository> test)
        {
            string directory = Path.Combine(Path.GetTempPath(), "AffinityTests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                using (var repository = new AffinitySqliteRepository(Path.Combine(directory, "patterns.db")))
                {
                    repository.Initialize();
                    var plugin = new AffinityPlugin();
                    typeof(AffinityPlugin).GetField("_sqliteRepository", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(plugin, repository);
                    test(plugin, repository);
                }
            }
            finally { Directory.Delete(directory, recursive: true); }
        }

        private static void AddSession(AffinitySqliteRepository repository, string uid, DateTime startedLocal)
        {
            repository.UpsertSession(uid, "iRacing", "MX-5", "spa", "Spa", startedLocal.ToUniversalTime(),
                startedLocal.AddMinutes(10).ToUniversalTime(), 1000, 600);
        }

        private static AffinityPatternSnapshot BuildPatternSnapshot(AffinityPlugin plugin, DateTime reference, string period = "Last30Days")
        {
            return plugin.BuildPatternSnapshot(period, reference);
        }

        [TestMethod]
        public void TopSummarySection_HelperPropertiesExposeNullSafeState()
        {
            var section = new AffinityTopSummarySection();
            Assert.AreEqual("No driving history yet", section.EmptyStateText);
            Assert.IsFalse(section.HasFeaturedGame);
            Assert.IsFalse(section.HasFeaturedTrack);
            Assert.IsFalse(section.HasFeaturedCar);
            section.FeaturedGameTab = new GameDistanceTab { GameName = "Assetto Corsa" };
            section.FeaturedTrackSummary = new TrackDistanceSummary { TrackDisplayName = "Spa" };
            section.FeaturedCarSummary = new CarDistanceSummary { CarModel = "Mazda MX-5" };
            Assert.IsTrue(section.HasFeaturedGame);
            Assert.IsTrue(section.HasFeaturedTrack);
            Assert.IsTrue(section.HasFeaturedCar);
        }

        private static void AssertEmptySnapshot(AffinityPatternSnapshot snapshot)
        {
            Assert.IsNotNull(snapshot);
            Assert.IsFalse(snapshot.HasSufficientData);
            Assert.IsFalse(string.IsNullOrWhiteSpace(snapshot.EmptyStateText));
            Assert.IsNotNull(snapshot.Observations);
            Assert.IsNotNull(snapshot.WeekdayBuckets);
            Assert.IsNotNull(snapshot.TrackShares);
            Assert.IsNotNull(snapshot.Comparison);
        }

        internal static T GetProperty<T>(AffinityPlugin plugin, string name)
        {
            PropertyInfo property = typeof(AffinityPlugin).GetProperty(name);
            Assert.IsNotNull(property, name + " must be bindable.");
            return (T)property.GetValue(plugin);
        }

        internal static void InvokeApplySummarySnapshot(AffinityPlugin plugin, AffinitySummarySnapshot summary, AffinityPatternSnapshot pattern)
        {
            MethodInfo method = typeof(AffinityPlugin).GetMethod("ApplySummarySnapshot", BindingFlags.Instance | BindingFlags.NonPublic,
                null, new[] { typeof(AffinitySummarySnapshot), typeof(AffinityPatternSnapshot) }, null);
            Assert.IsNotNull(method, "Summary refresh must accept the all-time summary and pattern snapshot.");
            method.Invoke(plugin, new object[] { summary, pattern });
        }
    }
}
