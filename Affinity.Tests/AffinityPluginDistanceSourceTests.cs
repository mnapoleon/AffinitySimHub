using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using Affinity;
using GameReaderCommon;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SimHub.Plugins;

namespace Affinity.Tests
{
    [TestClass]
    public class AffinityPluginDistanceSourceTests
    {
        private static void AssertDashboardDistances(PluginManager manager, double comboKm, double carKm, double trackKm)
        {
            void AssertDistance(string name, double expectedKm)
            {
                string prefix = "AffinityPlugin.Affinity." + name + "Distance";
                Assert.AreEqual(expectedKm, (double)manager.GetPropertyValue(prefix + "Km"), 0.000001, name + " km");
                Assert.AreEqual(expectedKm / 1.609344, (double)manager.GetPropertyValue(prefix + "Miles"), 0.000001, name + " mi");
            }

            AssertDistance("Combo", comboKm);
            AssertDistance("Car", carKm);
            AssertDistance("Track", trackKm);
        }

        [TestMethod]
        public void DataUpdate_RallyLogsOptedInSnapshotsWhileTrackingWithoutLoggingPlayerNames()
        {
            string directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                var plugin = new AffinityPlugin();
                var manager = CreatePluginManager(plugin);
                SetPrivateField(plugin, "_debugLogPath", Path.Combine(directory, "debug.log"));
                string path = Path.Combine(directory, "debug.assettocorsarally.log");
                var status = CreateStatus(0, 2000, 100, 50);
                status.RawData = new
                {
                    StaticInfo = new { CarModel = "Alpine", Track = "Hafren", TrackSplineLength = 2001.5f,
                        PlayerName = "private1", PlayerSurname = "private2", PlayerNick = "private3" },
                    Graphics = new { Status = "AC_LIVE", DistanceTraveled = 101.25f, NormalizedCarPosition = 0.05f,
                        CarCoordinates = new[] { new { x = 10, y = 20, z = 30 } } },
                    Physics = new { SpeedKmh = 50.5f, WheelSlip = new[] { 0, 1, 2, 3 } }
                };
                var data = CreateGameData(status, Guid.NewGuid());
                SetMemberValue(data, "GameName", "AssettoCorsaRally");
                plugin.Settings.GameDebugLogging["assettocorsarally"] = true;
                plugin.DataUpdate(manager, ref data);
                plugin.Settings.EnableDebugLogging = true;
                plugin.Settings.GameDebugLogging["assettocorsarally"] = false;
                plugin.DataUpdate(manager, ref data);
                Assert.IsTrue(GetPrivateField<System.Threading.Tasks.Task>(plugin, "_diagnosticWrite").Wait(5000));
                Assert.IsFalse(File.Exists(path));
                plugin.Settings.GameDebugLogging["assettocorsarally"] = true;
                plugin.DataUpdate(manager, ref data);
                SetProperty(status, "TrackPositionMeters", 150.0);
                SetProperty(status, "StintOdo", 5.0);
                SetPrivateField(plugin, "_lastSessionSampleUtc", DateTime.UtcNow.AddSeconds(-0.4));
                plugin.DataUpdate(manager, ref data);

                Assert.AreEqual(path, manager.GetPropertyValue("AffinityPlugin.Affinity.DebugLogPath"));
                Assert.IsTrue(plugin.IsTelemetryActive);
                Assert.AreEqual(0.005, plugin.SessionDistanceKm, 0.00001);
                Assert.IsTrue(GetPrivateField<System.Threading.Tasks.Task>(plugin, "_diagnosticWrite").Wait(5000));
                string line = File.ReadAllLines(path).Single();
                foreach (string value in new[] { "\"Track\":\"Hafren\"", "\"TrackSplineLength\":2001.5",
                    "\"DistanceTraveled\":101.25", "\"Status\":\"AC_LIVE\"", "\"x\":10",
                    "\"SpeedKmh\":50.5", "\"WheelSlip\":[0,1,2,3]", "\"TrackPositionMeters\":100",
                    "\"StintOdo\":", "\"StintOdoLocalUnit\":", "\"SessionOdo\":", "\"SessionOdoLocalUnit\":" })
                    Assert.IsTrue(line.Contains(value), value);
                Assert.IsFalse(line.Contains("private"));

                SetPrivateField(plugin, "_lastDiagnosticSampleUtc", DateTime.MinValue);
                status.RawData = new { IsReplayPlaying = true, Graphics = new { Status = "AC_REPLAY" } };
                plugin.DataUpdate(manager, ref data);
                Assert.IsTrue(GetPrivateField<System.Threading.Tasks.Task>(plugin, "_diagnosticWrite").Wait(5000));
                string[] lines = File.ReadAllLines(path);
                Assert.AreEqual(2, lines.Length);
                Assert.IsTrue(lines[1].Contains("disposition=Replay"));
                Assert.IsTrue(lines[1].Contains("AC_REPLAY"));
                Assert.IsFalse(plugin.IsTelemetryActive);
            }
            finally
            {
                Directory.Delete(directory, recursive: true);
            }
        }

        [TestMethod]
        public void RallyLogging_ReplayWithMissingPagesStillShowsAvailableValues()
        {
            var profile = AffinityGameProfileRegistry.CreateDefault().Resolve("AssettoCorsaRally");
            var status = CreateStatus(0, 2000, 0, 0);
            status.RawData = new { Graphics = new { Status = "AC_REPLAY", DistanceTraveled = 0 } };
            string log = profile.GetDebugTelemetry(status);
            Assert.IsTrue(log.Contains("\"Status\":\"AC_REPLAY\""), log);
            Assert.IsTrue(log.Contains("\"DistanceTraveled\":0"), log);
            Assert.IsTrue(log.Contains("\"StaticInfo\":null"), log);
            Assert.IsTrue(log.Contains("\"Physics\":null"), log);
        }

        private sealed class RallyRun
        {
            public readonly AffinityPlugin Plugin = new AffinityPlugin();
            public readonly TestStatusData Status = CreateStatus(0, 9513.66, 0, 72);
            public readonly PluginManager Manager;
            public GameData Data;
            private int _packet;

            public RallyRun(string stage = "Alsace La Mossig")
            {
                Manager = CreatePluginManager(Plugin);
                SetProperty(Status, "TrackName", stage);
                SetProperty(Status, "CarModel", "Mini Cooper S 1275");
                Data = CreateGameData(Status, Guid.NewGuid());
                SetMemberValue(Data, "GameName", "AssettoCorsaRally");
            }

            public void Sample(double meters, double position = 0, double seconds = 0.5, bool duplicate = false,
                string state = "AC_OFF", double multiplier = 0, bool setup = false, string clock = "00:00.000")
            {
                if (!duplicate) _packet++;
                Status.RawData = new
                {
                    Graphics = new { PacketId = _packet, Status = state, ReplayTimeMultiplier = multiplier,
                        IsSetupMenuVisible = setup ? 1 : 0, DistanceTraveled = position, CurrentTime = clock },
                    Physics = new { PacketId = _packet }
                };
                SetProperty(Status, "StintOdo", meters);
                SetProperty(Status, "TrackPositionMeters", position);
                SetPrivateField(Plugin, "_lastSessionSampleUtc", DateTime.UtcNow.AddSeconds(-seconds));
                Plugin.DataUpdate(Manager, ref Data);
            }

            public void Disconnect()
            {
                var stopped = new GameData();
                SetPrivateField(Plugin, "_lastSessionSampleUtc", DateTime.UtcNow.AddSeconds(-1));
                Plugin.DataUpdate(Manager, ref stopped);
            }
        }

        [DataTestMethod]
        [DataRow(false, false)]
        [DataRow(false, true)]
        [DataRow(true, false)]
        [DataRow(true, true)]
        public void DataUpdate_RallyUsesMetricStintCounterInBothUnitSystems(bool imperial, bool displayMiles)
        {
            var run = new RallyRun();
            run.Plugin.Settings.DisplayInMiles = displayMiles;
            SetProperty(run.Status, "SpeedKmh", 60.0);
            run.Sample(0, 4605.24);
            SetProperty(run.Status, "SpeedKmh", 84.0);
            SetProperty(run.Status, "StintOdoLocalUnit", imperial ? 6.213712 : 10.0);
            SetProperty(run.Status, "SessionOdo", imperial ? 6.213712 : 10.0);
            SetProperty(run.Status, "SessionOdoLocalUnit", 0.0);
            run.Sample(10, 4615.24);
            AssertDashboardDistances(run.Manager, 0.01, 0.01, 0.01);
        }

        [TestMethod]
        public void DataUpdate_RallyNeverUsesPositionOrLapFloorsForMissingStalledOrResetCounters()
        {
            var run = new RallyRun();
            run.Sample(double.NaN, 100);
            run.Sample(double.PositiveInfinity, 200);
            run.Sample(80, 300);
            run.Sample(80, 310);
            Assert.AreEqual(0, run.Plugin.SessionDistanceKm);
            run.Sample(100, 320);
            run.Sample(0, 10);
            run.Sample(10, 20);
            run.Sample(-1, 1000);
            run.Sample(500, 1300);
            run.Sample(510, 1310);
            run.Sample(700, 1500); // Implausible change in half a second.
            run.Sample(710, 1510);
            double time = run.Plugin.CurrentContextUsedTime;
            run.Sample(720, 1520, seconds: 8);
            Assert.AreEqual(time, run.Plugin.CurrentContextUsedTime);
            run.Sample(730, 1530);
            Assert.AreEqual(0.060, run.Plugin.SessionDistanceKm, 0.000001);
        }

        [TestMethod]
        public void DataUpdate_RallyDoesNotCreditStaleMovementOnTheNextFreshPacket()
        {
            var run = new RallyRun();
            run.Sample(0);
            run.Sample(10, duplicate: true);
            run.Sample(20);
            Assert.AreEqual(0, run.Plugin.CurrentContextDistanceKm);
            Assert.AreEqual(0, run.Plugin.CurrentContextUsedTime);

            run.Sample(30);
            Assert.AreEqual(0.010, run.Plugin.CurrentContextDistanceKm, 0.000001);
            Assert.AreEqual(0.5, run.Plugin.CurrentContextUsedTime, 0.1);
        }

        [DataTestMethod]
        [DataRow("Alsace Obersteigen")]
        [DataRow("Livigno Circuit Main Circuit")]
        public void DataUpdate_RallyIgnoresInactiveAndReplayIntervalsAndReanchorsOnReturn(string stage)
        {
            var run = new RallyRun(stage);
            run.Sample(0);
            run.Sample(10);
            double time = run.Plugin.CurrentContextUsedTime;
            run.Sample(15, duplicate: true);
            Assert.AreEqual(time, run.Plugin.CurrentContextUsedTime);
            Assert.AreEqual(0.010, run.Plugin.CurrentContextDistanceKm, 0.000001);

            void Exclude(Action sample)
            {
                sample();
                Assert.IsFalse(run.Plugin.IsTelemetryActive);
                Assert.AreEqual(time, run.Plugin.CurrentContextUsedTime);
                Assert.AreEqual(0.010, run.Plugin.CurrentContextDistanceKm, 0.000001);
                run.Sample(100);
                Assert.IsTrue(run.Plugin.IsTelemetryActive);
                Assert.AreEqual(time, run.Plugin.CurrentContextUsedTime);
                Assert.AreEqual(0.010, run.Plugin.CurrentContextDistanceKm, 0.000001);
            }

            foreach (string flag in new[] { "GamePaused", "GameInMenu", "Spectating", "GameReplay" })
            {
                Exclude(() =>
                {
                    SetMemberValue(run.Data, flag, true);
                    run.Sample(110);
                    SetMemberValue(run.Data, flag, false);
                });
            }
            Exclude(() => run.Sample(110, state: "AC_PAUSE"));
            Exclude(() =>
            {
                SetProperty(run.Status, "Spectating", true);
                run.Sample(110);
                SetProperty(run.Status, "Spectating", false);
            });
            Exclude(() => run.Sample(110, setup: true));
            Exclude(() => run.Sample(110, state: "AC_REPLAY"));
            Exclude(() => run.Sample(95, multiplier: -1));
            Exclude(() => run.Sample(110, multiplier: 0.5));
            Exclude(() => run.Sample(110, multiplier: 2));
            run.Sample(110);
            Assert.AreEqual(0.020, run.Plugin.CurrentContextDistanceKm, 0.000001);
            Assert.IsTrue(run.Plugin.CurrentContextUsedTime > time);
        }

        [TestMethod]
        public void DataUpdate_RallyPersistsPartialAttemptsAndSeparateRoutesWithoutStaleReconnects()
        {
            string dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                using var repository = new AffinitySqliteRepository(Path.Combine(dir, "distance.db"));
                repository.Initialize();
                var run = new RallyRun("Wales Severn");
                SetPrivateField(run.Plugin, "_sqliteRepository", repository);
                run.Sample(500, 215);
                run.Sample(510, 225);
                double time = run.Plugin.CurrentContextUsedTime;
                run.Disconnect();
                SetMemberValue(run.Data, "SessionId", Guid.NewGuid());
                run.Sample(0, 225);
                run.Disconnect();
                run.Sample(0, 225);
                run.Sample(0.25, 225);
                Assert.AreEqual(time, run.Plugin.CurrentContextUsedTime);
                Assert.AreEqual(0.010, run.Plugin.CurrentContextDistanceKm, 0.000001);
                run.Disconnect();
                SetMemberValue(run.Data, "SessionId", Guid.NewGuid());
                run.Sample(0, 215);
                Assert.AreEqual(time, run.Plugin.CurrentContextUsedTime);
                run.Sample(0.25, 215);
                run.Sample(10, 225);
                run.Sample(10.01, 88); // Recovery.
                run.Sample(20.01, 98);
                run.Sample(30.01, 88); // Reverse.
                Assert.AreEqual(0.04001, run.Plugin.CurrentContextDistanceKm, 0.000001);
                SetProperty(run.Status, "TrackName", "Alsace La Mossig");
                run.Sample(40, 258);
                run.Sample(50, 268);
                SetProperty(run.Status, "TrackName", "Alsace Obersteigen");
                run.Sample(60, 4605);
                run.Sample(70, 4615);
                SetProperty(run.Status, "CarModel", "Subaru Impreza S3");
                run.Sample(80, 4605);
                run.Sample(90, 4615);
                SetProperty(run.Status, "IsSessionRestart", true);
                run.Sample(100, 4605);
                SetProperty(run.Status, "IsSessionRestart", false);
                run.Sample(110, 4615);
                SetProperty(run.Status, "TrackName", "Livigno Circuit Main Circuit");
                SetProperty(run.Status, "TrackLength", 923.57);
                run.Sample(120, 920, clock: "01:06.124");
                run.Sample(130, 6);
                SetProperty(run.Status, "CompletedLaps", 1);
                run.Sample(140, 16);
                run.Disconnect();

                var sessions = repository.GetPatternSessions(DateTime.UtcNow.AddMinutes(-5), DateTime.UtcNow.AddMinutes(5));
                Assert.AreEqual(7, sessions.Count);
                Assert.IsTrue(sessions.All(row => row.GameName == "AssettoCorsaRally"));
                Assert.AreEqual(2, sessions.Count(row => row.TrackName == "Wales Severn"));
                Assert.AreEqual(2, sessions.Count(row => row.CarModel == "Subaru Impreza S3" && row.TrackName == "Alsace Obersteigen"));
                Assert.AreEqual(20, sessions.Single(row => row.TrackName == "Livigno Circuit Main Circuit").DistanceMeters, 0.001);
                var live = AffinitySummaryBuilder.BuildSnapshot(GetPrivateField<AffinityDatabase>(run.Plugin, "_database"), false, null);
                var saved = AffinitySummaryBuilder.BuildSnapshot(repository.GetDistanceSummaries(), true, null);
                Assert.AreEqual(0.10001, live.TotalDistanceKm, 0.000001);
                Assert.AreEqual(live.TotalDistanceKm, saved.TotalDistanceKm, 0.000001);
                Assert.AreEqual(live.TotalUsedTime, saved.TotalUsedTime, 0.000001);
                Assert.IsTrue(saved.TotalUsedTime >= 5.5);
                var tab = saved.GameTabs.Single();
                Assert.AreEqual(4, tab.TrackSummaries.Count);
                Assert.AreEqual(live.TotalDistanceKm / 1.609344, tab.TotalDistanceDisplay, 0.000001);
            }
            finally
            {
                Directory.Delete(dir, true);
            }
        }

        [TestMethod]
        public void DataUpdate_Ams2ComparesOdometerAcrossActiveFramesAndSeparatesCars()
        {
            string directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                var plugin = new AffinityPlugin();
                var manager = CreatePluginManager(plugin);
                plugin.Settings.EnableDebugLogging = true;
                plugin.Settings.GameDebugLogging["automobilista2"] = true;
                SetPrivateField(plugin, "_debugLogPath", Path.Combine(directory, "debug.log"));
                var status = CreateStatus(0, 2000, 100, 50);
                GameData data = CreateGameData(status, Guid.NewGuid());
                SetMemberValue(data, "GameName", "Automobilista2");
                void Sample(double position, float km, int participant = 1)
                {
                    status.RawData = new { mOdometerKM = km, mViewedParticipantIndex = participant };
                    SetProperty(status, "TrackPositionMeters", position);
                    SetProperty(status, "TrackPositionPercent", position / 2000);
                    plugin.DataUpdate(manager, ref data);
                }

                Sample(100, 120.5f);
                Sample(101, 120.501f);
                Sample(102, 120.5025f);
                Assert.AreEqual(0.0025, plugin.SessionDistanceKm, 0.000005);
                SetProperty(status, "CarModel", "Other Car");
                Sample(100, -1);
                Sample(101, 0);
                Sample(102, 0.002f);
                Sample(103, 0.001f);
                Sample(104, float.NaN);
                Sample(210, 999, participant: 2);

                string[] lines = File.ReadAllLines(Path.Combine(directory, "debug.automobilista2.log"));
                Assert.IsTrue(lines.First().Contains("mOdometerKM=120.5"), lines.First());
                string[] ends = lines.Where(line => line.Contains("reason=session-end")).ToArray();
                Assert.AreEqual(2, ends.Length);
                Assert.IsTrue(ends[0].Contains("car=\"Test Car\""), ends[0]);
                Assert.IsTrue(ends[0].Contains("odoFirstKm=120.500000"), ends[0]);
                Assert.IsTrue(ends[0].Contains("odoDeltaM=2.50 affinityDeltaM=2.50 odoMinusAffinityM=0.00"), ends[0]);
                Assert.IsTrue(ends[1].Contains("car=\"Other Car\""), ends[1]);
                Assert.IsTrue(ends[1].Contains("sessM=4.00"), ends[1]);
                Assert.IsTrue(ends[1].Contains("odoFirstKm=0.000000 odoLastKm=0.001000"), ends[1]);
                Assert.IsTrue(ends[1].Contains("odoDeltaM=1.00 affinityDeltaM=2.00 odoMinusAffinityM=-1.00"), ends[1]);
                Assert.IsTrue(ends[1].Contains("odoDrops=1"), ends[1]);
            }
            finally
            {
                Directory.Delete(directory, recursive: true);
            }
        }

        [TestMethod]
        public void DataUpdate_Ams2ReportsMissingReadingsAtRestartAndHonorsLoggingToggle()
        {
            string directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                var plugin = new AffinityPlugin();
                var manager = CreatePluginManager(plugin);
                plugin.Settings.EnableDebugLogging = true;
                plugin.Settings.GameDebugLogging["automobilista2"] = false;
                SetPrivateField(plugin, "_debugLogPath", Path.Combine(directory, "debug.log"));
                string path = Path.Combine(directory, "debug.automobilista2.log");
                var status = CreateStatus(0, 2000, 100, 50);
                GameData data = CreateGameData(status, Guid.NewGuid());
                SetMemberValue(data, "GameName", "Automobilista2");
                status.RawData = new { mOdometerKM = 44f };
                plugin.DataUpdate(manager, ref data);
                var stopped = new GameData();
                plugin.DataUpdate(manager, ref stopped);
                Assert.IsFalse(File.Exists(path));

                plugin.Settings.GameDebugLogging["automobilista2"] = true;
                status.RawData = null;
                plugin.DataUpdate(manager, ref data);
                status.RawData = new { mOdometerKM = float.PositiveInfinity };
                plugin.DataUpdate(manager, ref data);
                SetProperty(status, "IsSessionRestart", true);
                status.RawData = new { mOdometerKM = 44f };
                plugin.DataUpdate(manager, ref data);
                plugin.DataUpdate(manager, ref stopped);
                plugin.DataUpdate(manager, ref stopped);

                string[] ends = File.ReadAllLines(path).Where(line => line.Contains("reason=session-end")).ToArray();
                Assert.AreEqual(2, ends.Length);
                Assert.IsTrue(ends[0].Contains("odoSamples=0 odoDeltaM=<missing>"), ends[0]);
                Assert.IsTrue(ends[1].Contains("odoSamples=1 odoFirstKm=44.000000"), ends[1]);
                Assert.IsTrue(ends[1].Contains("odoDeltaM=<missing>"), ends[1]);
            }
            finally
            {
                Directory.Delete(directory, recursive: true);
            }
        }

        private sealed class Ams2Run
        {
            public readonly AffinityPlugin Plugin = new AffinityPlugin();
            public readonly PluginManager Manager;
            public readonly TestStatusData Status = CreateStatus(0, 2000, 100, 50);
            public GameData Data;

            public Ams2Run()
            {
                Manager = CreatePluginManager(Plugin);
                Data = CreateGameData(Status, Guid.NewGuid());
                SetMemberValue(Data, "GameName", "Automobilista2");
            }

            public void Sample(double? km, double position = 100, double speed = 50, int participant = 0, int gameState = 2)
            {
                Status.RawData = km.HasValue
                    ? new { mOdometerKM = km.Value, mViewedParticipantIndex = participant, mGameState = gameState }
                    : null;
                SetProperty(Status, "TrackPositionMeters", position);
                SetProperty(Status, "TrackPositionPercent", position / 2000);
                SetProperty(Status, "SpeedKmh", speed);
                Plugin.DataUpdate(Manager, ref Data);
            }
        }

        [TestMethod]
        [DataRow(2.058354, 2.081868, 317.03, 316.19, 267.10, 17.446)]
        [DataRow(9.043539, 9.060188, 231.65, 231.50, 268.75, 18.006)]
        [DataRow(9.570470, 9.581363, 151.30, 148.46, 266.09, 17.247)]
        [DataRow(11.058105, 11.079530, 289.90, 289.83, 267.60, 17.911)]
        [DataRow(12.481810, 12.503704, 293.33, 292.05, 265.63, 16.018)]
        public void DataUpdate_Ams2RecoversOneDelayedIncreaseAfterResumeAtIndianapolis(
            double before, double after, double speedBefore, double speedAfter, double resumeMs, double frameMs)
        {
            var run = new Ams2Run();
            run.Sample(before - 0.001, speed: speedBefore);
            SetMemberValue(run.Data, "GamePaused", true);
            run.Sample(before - 0.001, speed: speedBefore);
            SetMemberValue(run.Data, "GamePaused", false);
            run.Sample(before, speed: speedBefore);
            // The last SimHub update before the odometer catches up still has the previous reading.
            SetPrivateField(run.Plugin, "_lastSessionSampleUtc", DateTime.UtcNow.AddMilliseconds(frameMs - resumeMs));
            run.Sample(before, speed: speedBefore);
            SetPrivateField(run.Plugin, "_lastSessionSampleUtc", DateTime.UtcNow.AddMilliseconds(-frameMs));
            run.Sample(after, speed: speedAfter);
            double expectedKm = 0.001 + after - before;
            Assert.AreEqual(expectedKm, run.Plugin.SessionDistanceKm, 0.000001);
            run.Sample(after + (after - before), speed: speedAfter);
            Assert.AreEqual(expectedKm, run.Plugin.SessionDistanceKm, 0.000001);
            AssertDashboardDistances(run.Manager, expectedKm, expectedKm, expectedKm);
        }

        [TestMethod]
        [DataRow("no-pause")]
        [DataRow("still-paused")]
        [DataRow("too-early")]
        [DataRow("expired")]
        [DataRow("restart")]
        [DataRow("counter-drop")]
        [DataRow("missing")]
        [DataRow("too-slow")]
        [DataRow("too-large")]
        public void DataUpdate_Ams2ResumeDoesNotBypassJumpProtection(string scenario)
        {
            var run = new Ams2Run();
            double speed = scenario == "too-slow" ? 30 : 300;
            run.Sample(1, speed: speed);
            SetMemberValue(run.Data, "GamePaused", scenario != "no-pause");
            run.Sample(1, speed: speed);
            SetMemberValue(run.Data, "GamePaused", scenario == "still-paused");
            run.Sample(1, speed: speed);
            if (scenario != "too-early")
                SetPrivateField(run.Plugin, "_lastSessionSampleUtc", DateTime.UtcNow.AddMilliseconds(scenario == "expired" ? -1000 : -250));
            if (scenario == "restart")
                SetProperty(run.Status, "IsSessionRestart", true);
            if (scenario == "missing")
                run.Sample(null, speed: speed);
            double baseline = scenario == "counter-drop" ? 0 : 1;
            run.Sample(baseline, speed: speed);
            SetProperty(run.Status, "IsSessionRestart", false);
            run.Sample(baseline + (scenario == "too-large" ? 0.1 : 0.02), speed: speed);
            Assert.AreEqual(0, run.Plugin.SessionDistanceKm, 0.000001);
        }

        [TestMethod]
        public void DataUpdate_Ams2LogsResumeRecoverySeparatelyFromRejectedIncreases()
        {
            string directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                var run = new Ams2Run();
                run.Plugin.Settings.EnableDebugLogging = true;
                run.Plugin.Settings.GameDebugLogging["automobilista2"] = true;
                SetPrivateField(run.Plugin, "_debugLogPath", Path.Combine(directory, "debug.log"));
                run.Sample(1, speed: 300);
                SetMemberValue(run.Data, "GamePaused", true);
                run.Sample(1, speed: 300);
                SetMemberValue(run.Data, "GamePaused", false);
                run.Sample(1, speed: 300);
                SetPrivateField(run.Plugin, "_lastSessionSampleUtc", DateTime.UtcNow.AddMilliseconds(-250));
                run.Sample(1, speed: 300);
                run.Sample(1.022, speed: 300);
                var stopped = new GameData();
                run.Plugin.DataUpdate(run.Manager, ref stopped);
                string[] lines = File.ReadAllLines(Path.Combine(directory, "debug.automobilista2.log"));
                Assert.IsFalse(lines.Any(line => line.Contains("reason=odometer-rejected")));
                string recovered = lines.Single(line => line.Contains("reason=odometer-recovered"));
                Assert.IsTrue(recovered.Contains("creditedM=22.000"), recovered);
                Assert.IsTrue(lines.Last().Contains("odoMinusAffinityM=0.00"), lines.Last());
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        [TestMethod]
        public void DataUpdate_Ams2LogsEachRejectedIncreaseBetweenSnapshotsWithoutChangingDistance()
        {
            string directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                var run = new Ams2Run();
                run.Plugin.Settings.EnableDebugLogging = true;
                run.Plugin.Settings.GameDebugLogging["automobilista2"] = true;
                SetPrivateField(run.Plugin, "_debugLogPath", Path.Combine(directory, "debug.log"));
                run.Sample(15.410, speed: 0);
                run.Sample(15.411, speed: 0);
                run.Sample(15.42152, speed: 0, gameState: 4);
                run.Sample(15.430, speed: 0);
                SetPrivateField(run.Plugin, "_lastTelemetryDebugLogUtc", DateTime.MinValue);
                run.Sample(15.431, speed: 0);
                Assert.AreEqual(0.002, run.Plugin.SessionDistanceKm, 0.000001);

                string[] rejects = File.ReadAllLines(Path.Combine(directory, "debug.automobilista2.log"))
                    .Where(line => line.Contains("reason=odometer-rejected")).ToArray();
                Assert.AreEqual(2, rejects.Length);
                Assert.IsTrue(rejects[0].Contains("cause=above-limit"), rejects[0]);
                Assert.IsTrue(rejects[0].Contains("odoPreviousKm=15.411000"), rejects[0]);
                Assert.IsTrue(rejects[0].Contains("odoCurrentKm=15.421520"), rejects[0]);
                Assert.IsTrue(rejects[0].Contains("attemptedM=10.520"), rejects[0]);
                Assert.IsTrue(rejects[0].Contains("limitM=5.000"), rejects[0]);
                Assert.IsTrue(rejects[0].Contains("speedKmh=0.00"), rejects[0]);
                Assert.IsTrue(rejects[0].Contains("elapsedMs="), rejects[0]);
                Assert.IsTrue(rejects[0].Contains("mGameState=4"), rejects[0]);
                Assert.IsTrue(rejects[0].Contains("sessionId=" + run.Data.SessionId), rejects[0]);
                Assert.IsTrue(rejects[1].Contains("attemptedM=8.480"), rejects[1]);
                Assert.IsTrue(rejects[1].Contains("mGameState=2"), rejects[1]);
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        [TestMethod]
        public void DataUpdate_Ams2LogsFallbackRecoveryOnlyWhenEnabled()
        {
            string directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                var run = new Ams2Run();
                SetPrivateField(run.Plugin, "_debugLogPath", Path.Combine(directory, "debug.log"));
                run.Plugin.Settings.EnableDebugLogging = true;
                run.Plugin.Settings.GameDebugLogging["automobilista2"] = false;
                run.Sample(0, speed: 0);
                run.Sample(1, speed: 0);
                string path = Path.Combine(directory, "debug.automobilista2.log");
                Assert.IsFalse(File.Exists(path));

                run.Plugin.Settings.GameDebugLogging["automobilista2"] = true;
                run.Sample(1, 103);
                run.Sample(1, 106);
                SetPrivateField(run.Plugin, "_lastTelemetryDebugLogUtc", DateTime.UtcNow);
                run.Sample(1.008, 108);
                Assert.AreEqual(0.008, run.Plugin.SessionDistanceKm, 0.000001);
                var stopped = new GameData();
                run.Plugin.DataUpdate(run.Manager, ref stopped);
                string line = File.ReadAllLines(path).Single(l => l.Contains("reason=odometer-rejected"));
                Assert.IsTrue(line.Contains("cause=fallback-recovery"), line);
                Assert.IsTrue(line.Contains("attemptedM=8.000"), line);
                Assert.IsTrue(line.Contains("creditedM=2.000"), line);
                Assert.IsTrue(line.Contains("speedKmh=50.00"), line);
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        [TestMethod]
        public void DataUpdate_Ams2PersistsReverseDrivingAndOnlyActualGarageReturnMovement()
        {
            string directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                using var repository = new AffinitySqliteRepository(Path.Combine(directory, "distance.db"));
                repository.Initialize();
                var run = new Ams2Run();
                SetPrivateField(run.Plugin, "_sqliteRepository", repository);
                run.Sample(143.897064, 1322.22);
                Assert.AreEqual(0, run.Plugin.SessionDistanceKm);
                SetPrivateField(run.Plugin, "_lastSessionSampleUtc", DateTime.UtcNow.AddSeconds(-7));
                run.Sample(143.958094, 1287.25);
                Assert.AreEqual(0.06103, run.Plugin.SessionDistanceKm, 0.000001);
                run.Sample(143.958154, 1298.48, speed: 0);
                Assert.AreEqual(0.06109, run.Plugin.SessionDistanceKm, 0.000001);
                Assert.AreEqual($"{0.06109:F2} km", run.Plugin.CurrentSessionDistanceDisplay);
                Assert.AreEqual(0.06109, (double)run.Manager.GetPropertyValue("AffinityPlugin.Affinity.SessionDistanceKm"), 0.000001);
                AssertDashboardDistances(run.Manager, 0.06109, 0.06109, 0.06109);
                var stopped = new GameData();
                run.Plugin.DataUpdate(run.Manager, ref stopped);
                var saved = repository.GetPatternSessions(DateTime.UtcNow.AddMinutes(-5), DateTime.UtcNow.AddMinutes(5));
                Assert.AreEqual(61.09, saved.Single().DistanceMeters, 0.001);
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        [TestMethod]
        public void DataUpdate_Ams2ReanchorsAfterSessionRestartCarAndTrackChanges()
        {
            var run = new Ams2Run();
            void Segment(double km)
            {
                run.Sample(km);
                Assert.AreEqual(0, run.Plugin.SessionDistanceKm, 0.000001);
                SetProperty(run.Status, "IsSessionRestart", false);
                run.Sample(km + 0.002);
                Assert.AreEqual(0.002, run.Plugin.SessionDistanceKm, 0.000001);
            }
            Segment(0);
            SetMemberValue(run.Data, "SessionId", Guid.NewGuid());
            Segment(0.004);
            SetProperty(run.Status, "IsSessionRestart", true);
            Segment(0.008);
            SetProperty(run.Status, "CarModel", "Mazda MX-5 (NC)");
            Segment(0.000068);
            SetProperty(run.Status, "TrackName", "Silverstone");
            Segment(6.042898);
        }

        [TestMethod]
        public void DataUpdate_Ams2ExcludesInactiveIntervalsAndReanchorsOnPlayerReturn()
        {
            var run = new Ams2Run();
            run.Sample(1);
            run.Sample(1.002);
            foreach (string reason in new[] { "garage", "spectator", "replay", "rawReplay", "participant" })
            {
                run.Status.IsInGarage = reason == "garage";
                run.Status.IsSpectator = reason == "spectator";
                SetMemberValue(run.Data, "GameReplay", reason == "replay");
                run.Sample(1.003, participant: reason == "participant" ? 1 : 0, gameState: reason == "rawReplay" ? 6 : 2);
                Assert.IsFalse(run.Plugin.IsTelemetryActive, reason);
                run.Status.IsInGarage = false;
                run.Status.IsSpectator = false;
                SetMemberValue(run.Data, "GameReplay", false);
                run.Sample(1.004);
                Assert.AreEqual(0, run.Plugin.SessionDistanceKm, 0.000001, reason);
                run.Sample(1.006);
            }
            Assert.AreEqual(0.012, run.Plugin.CurrentContextDistanceKm, 0.000001);
        }

        [TestMethod]
        public void DataUpdate_Ams2IgnoresDiscontinuitiesAndReanchorsWithoutTrackLength()
        {
            var run = new Ams2Run();
            SetProperty(run.Status, "TrackLength", 0.0);
            run.Sample(0);
            run.Sample(0.002);
            run.Sample(0);
            run.Sample(0.001);
            run.Sample(35);
            run.Sample(35.002);
            foreach (double? invalid in new double?[] { -1, double.NaN, double.PositiveInfinity, double.NegativeInfinity, null })
            {
                run.Sample(invalid);
                run.Sample(35.004);
            }
            run.Sample(35.005);
            Assert.AreEqual(0.006, run.Plugin.SessionDistanceKm, 0.000001);
            run.Sample(35.005, speed: 0);
            SetPrivateField(run.Plugin, "_lastSessionSampleUtc", DateTime.UtcNow.AddSeconds(-10));
            run.Sample(36.005, speed: 0);
            Assert.AreEqual(0.006, run.Plugin.SessionDistanceKm, 0.000001);
        }

        [TestMethod]
        public void DataUpdate_Ams2FallsBackAcrossLineAndRecoversWithoutCountingTheSameMovementTwice()
        {
            var run = new Ams2Run();
            run.Sample(null, 1997);
            run.Sample(null, 1999);
            run.Sample(null, 1);
            run.Sample(5, 3);
            Assert.AreEqual(0.006, run.Plugin.SessionDistanceKm, 0.000001);
            run.Sample(5.001, 5);
            run.Sample(5.001, 7);
            Assert.AreEqual(0.007, run.Plugin.SessionDistanceKm, 0.000001);
            run.Sample(5.001, 9);
            run.Sample(5.001, 11);
            Assert.AreEqual(0.013, run.Plugin.SessionDistanceKm, 0.000001);
            run.Sample(5.009, 13);
            run.Sample(5.011, 12);
            Assert.AreEqual(0.017, run.Plugin.SessionDistanceKm, 0.000001);
            run.Sample(null, 14);
            run.Sample(5.015, 16);
            run.Sample(5.016, 16);
            Assert.AreEqual(0.022, run.Plugin.SessionDistanceKm, 0.000001);
        }

        [TestMethod]
        public void DataUpdate_Ams2RejectsStationarySnapsAndBriefCounterStalls()
        {
            var run = new Ams2Run();
            run.Sample(0, 100);
            run.Sample(0, 111.23, speed: 0);
            run.Sample(null, 122.46, speed: 0);
            run.Sample(0, 122.46);
            run.Sample(0, 125);
            run.Sample(0.003, 126);
            run.Sample(null, 426);
            Assert.AreEqual(0.003, run.Plugin.SessionDistanceKm, 0.000001);
        }

        [TestMethod]
        public void DataUpdate_PublishesAllTimeComboDistanceInBothUnitsAcrossSessions()
        {
            var plugin = new AffinityPlugin();
            var manager = CreatePluginManager(plugin);
            AssertDashboardDistances(manager, 0, 0, 0);

            Guid first = Guid.NewGuid();
            UpdateEvo(plugin, manager, first, 0.0);
            UpdateEvo(plugin, manager, first, 1.0);
            Guid second = Guid.NewGuid();
            UpdateEvo(plugin, manager, second, 0.0);
            UpdateEvo(plugin, manager, second, 0.609344);

            AssertDashboardDistances(manager, 1.609344, 1.609344, 1.609344);
            Assert.AreEqual(1.609344, (double)manager.GetPropertyValue("AffinityPlugin.Affinity.CurrentContextDistanceKm"), 0.000001);
            Assert.AreEqual(0.609344, (double)manager.GetPropertyValue("AffinityPlugin.Affinity.SessionDistanceKm"), 0.000001);

            var stopped = new GameData();
            plugin.DataUpdate(manager, ref stopped);
            AssertDashboardDistances(manager, 0, 0, 0);
        }

        [TestMethod]
        public void DataUpdate_SwitchesDashboardDistanceWithGameCarAndTrackLayout()
        {
            var plugin = new AffinityPlugin();
            var manager = CreatePluginManager(plugin);
            var status = CreateStatus(0, 1000, 100, 50);
            SetProperty(status, "TrackConfig", "Grand Prix");
            GameData data = CreateGameData(status, Guid.NewGuid());
            SetMemberValue(data, "GameName", "LMU");
            plugin.DataUpdate(manager, ref data);
            SetProperty(status, "TrackPositionMeters", 110.0);
            SetProperty(status, "TrackPositionPercent", 0.11);
            plugin.DataUpdate(manager, ref data);

            AssertDashboardDistances(manager, 0.01, 0.01, 0.01);
            SetProperty(status, "TrackConfig", "Short");
            plugin.DataUpdate(manager, ref data);
            AssertDashboardDistances(manager, 0, 0.01, 0);
            SetProperty(status, "TrackConfig", "Grand Prix");
            SetProperty(status, "CarModel", "Other Car");
            plugin.DataUpdate(manager, ref data);
            AssertDashboardDistances(manager, 0, 0, 0.01);
            SetProperty(status, "CarModel", "Test Car");
            SetMemberValue(data, "GameName", "iRacing");
            plugin.DataUpdate(manager, ref data);
            AssertDashboardDistances(manager, 0, 0, 0);
            SetMemberValue(data, "GameName", "LMU");
            plugin.DataUpdate(manager, ref data);
            AssertDashboardDistances(manager, 0.01, 0.01, 0.01);
        }

        [TestMethod]
        public void DataUpdate_RecalculatesDashboardTotalsWhenAccResolvesTrackName()
        {
            var plugin = new AffinityPlugin();
            var manager = CreatePluginManager(plugin);
            const string game = "Assetto Corsa Competizione";
            const string track = "Brands Hatch Circuit";
            var history = new GameBucket();
            history.Cars["Test Car"] = new CarBucket();
            history.Cars["Other Car"] = new CarBucket();
            history.Cars["Test Car"].Tracks[track] = new TrackBucket { TotalDistanceMeters = 1000 };
            history.Cars["Other Car"].Tracks[track] = new TrackBucket { TotalDistanceMeters = 2000 };
            GetPrivateField<AffinityDatabase>(plugin, "_database").Games[game] = history;

            var status = CreateStatus(0, 1000, 0, 50);
            SetProperty(status, "TrackName", "brands_hatch");
            GameData data = CreateGameData(status, Guid.NewGuid());
            SetMemberValue(data, "GameName", game);
            plugin.DataUpdate(manager, ref data);
            AssertDashboardDistances(manager, 0, 1, 0);

            SetProperty(status, "TrackName", track);
            plugin.DataUpdate(manager, ref data);
            AssertDashboardDistances(manager, 1, 1, 3);
        }

        [TestMethod]
        public void DataUpdate_AddsLiveDistanceOnceToSavedComboCarAndTrackTotals()
        {
            string directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                var plugin = new AffinityPlugin();
                var manager = CreatePluginManager(plugin);
                using (var repository = new AffinitySqliteRepository(Path.Combine(directory, "distance.db")))
                {
                    repository.Initialize();
                    DateTime now = DateTime.UtcNow;
                    const string game = "AssettoCorsaEVO", car = "Alpine A110 S", track = "Eifel-Freeroam";
                    repository.UpsertSession("combo", game, car, track, track, now, now, 1000, 60);
                    repository.UpsertSession("car", game, car, "Spa", "Spa", now, now, 2000, 120);
                    repository.UpsertSession("track", game, "MX-5", track, track, now, now, 4000, 240);
                    repository.UpsertSession("other", "iRacing", car, track, track, now, now, 8000, 480);
                    SetPrivateField(plugin, "_sqliteRepository", repository);
                    var load = typeof(AffinityPlugin).GetMethod("LoadRuntimeDatabase", BindingFlags.Instance | BindingFlags.NonPublic);
                    SetPrivateField(plugin, "_database", load.Invoke(plugin, null));
                    Guid id = Guid.NewGuid();
                    UpdateEvo(plugin, manager, id, 0);
                    AssertDashboardDistances(manager, 1, 3, 5);
                    UpdateEvo(plugin, manager, id, 0.02);
                    AssertDashboardDistances(manager, 1.02, 3.02, 5.02);
                    UpdateEvo(plugin, manager, id, 0.12);
                    AssertDashboardDistances(manager, 1.12, 3.12, 5.12);
                    var stopped = new GameData();
                    plugin.DataUpdate(manager, ref stopped);
                    AssertDashboardDistances(manager, 0, 0, 0);
                }
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        [TestMethod]
        public void DataUpdate_EvoCounterCountsFreeroamAcrossGarageResetAndSessionRestart()
        {
            var plugin = new AffinityPlugin();
            var manager = CreatePluginManager(plugin);
            Guid id = Guid.NewGuid();
            UpdateEvo(plugin, manager, id, 0.0);
            UpdateEvo(plugin, manager, id, 1.25);
            Assert.AreEqual(1.25, plugin.SessionDistanceKm, 0.0001);
            UpdateEvo(plugin, manager, id, 0.0);
            UpdateEvo(plugin, manager, id, 0.5);
            Assert.AreEqual(1.75, plugin.SessionDistanceKm, 0.0001);
            Assert.AreEqual(1.75, plugin.CurrentContextDistanceKm, 0.0001);
            Guid restarted = Guid.NewGuid();
            UpdateEvo(plugin, manager, restarted, 0.5);
            UpdateEvo(plugin, manager, restarted, 0.0);
            UpdateEvo(plugin, manager, restarted, 0.3);
            Assert.AreEqual(0.3, plugin.SessionDistanceKm, 0.0001);
            Assert.AreEqual(2.05, plugin.CurrentContextDistanceKm, 0.0001);
        }

        [TestMethod]
        public void DataUpdate_EvoCounterReanchorsAfterInvalidSampleAndIgnoresRepeatedSamples()
        {
            var plugin = new AffinityPlugin();
            var manager = CreatePluginManager(plugin);
            Guid id = Guid.NewGuid();
            UpdateEvo(plugin, manager, id, 0.0);
            UpdateEvo(plugin, manager, id, 0.1);
            UpdateEvo(plugin, manager, id, 0.1);
            UpdateEvo(plugin, manager, id, double.NaN);
            UpdateEvo(plugin, manager, id, 3.0);
            Assert.AreEqual(0.1, plugin.SessionDistanceKm, 0.0001);
            UpdateEvo(plugin, manager, id, 3.1);
            Assert.AreEqual(0.2, plugin.SessionDistanceKm, 0.0001);
        }

        [TestMethod]
        public void DataUpdate_EvoCounterPersistsAccumulatedDistanceAcrossReset()
        {
            string dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            AffinitySqliteRepository repository = null;
            try
            {
                var plugin = new AffinityPlugin();
                var manager = CreatePluginManager(plugin);
                repository = new AffinitySqliteRepository(Path.Combine(dir, "distance.db"));
                repository.Initialize();
                SetPrivateField(plugin, "_sqliteRepository", repository);
                Guid id = Guid.NewGuid();
                UpdateEvo(plugin, manager, id, 0.0);
                UpdateEvo(plugin, manager, id, 0.2);
                UpdateEvo(plugin, manager, id, 0.0);
                UpdateEvo(plugin, manager, id, 0.1);
                UpdateEvo(plugin, manager, Guid.NewGuid(), 0.1);
                var sessions = repository.GetPatternSessions(DateTime.UtcNow.AddMinutes(-5), DateTime.UtcNow.AddMinutes(5));
                Assert.AreEqual(300.0, sessions.Sum(item => item.DistanceMeters), 0.01);
            }
            finally
            {
                repository?.Dispose();
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
        }

        [TestMethod]
        public void ResolveSessionDistanceSource_EvoFallsBackWhenCounterMissingOrInvalid()
        {
            var plugin = new AffinityPlugin();
            var profile = ResolveProfile("AssettoCorsaEVO");
            var status = new RaceRoomStatusData { RawData = new EvoRawData { Graphics = new EvoGraphics { current_km = double.NaN } } };
            var resolve = typeof(AffinityPlugin).GetMethod("ResolveSessionDistanceSource", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.AreEqual("Derived", resolve.Invoke(plugin, new object[] { profile, status }).ToString());
            status.RawData = null;
            Assert.AreEqual("Derived", resolve.Invoke(plugin, new object[] { profile, status }).ToString());
        }

        [TestMethod]
        public void DataUpdate_EvoCounterCountsMovementEvenIfNextSampleIsStationary()
        {
            var plugin = new AffinityPlugin();
            var manager = CreatePluginManager(plugin);
            Guid id = Guid.NewGuid();
            UpdateEvo(plugin, manager, id, 0.0);
            var status = new RaceRoomStatusData { RawData = new EvoRawData { Graphics = new EvoGraphics { current_km = 0.3 } } };
            SetProperty(status, "CarModel", "Alpine A110 S");
            SetProperty(status, "TrackName", "Eifel-Freeroam");
            SetProperty(status, "SpeedKmh", 0.0);
            GameData data = CreateGameData(status, id);
            SetMemberValue(data, "GameName", "AssettoCorsaEVO");
            plugin.DataUpdate(manager, ref data);
            Assert.AreEqual(0.3, plugin.CurrentContextDistanceKm, 0.0001);
        }

        [TestMethod]
        public void DataUpdate_RbrCountsRepeatedPartialStagesAndReversingWithoutPositionWrap()
        {
            var plugin = new AffinityPlugin();
            var manager = CreatePluginManager(plugin);
            Guid id = Guid.NewGuid();

            UpdateRbr(plugin, manager, id, 0.0, 161.69);
            UpdateRbr(plugin, manager, id, 200.0, 361.69);
            // Stage progress decreases while reversing, but the odometer increases.
            UpdateRbr(plugin, manager, id, 210.0, 351.69);
            Assert.AreEqual(0.210, plugin.CurrentContextDistanceKm, 0.0001);

            UpdateRbr(plugin, manager, id, 0.0, 0.0);
            UpdateRbr(plugin, manager, id, 150.0, 150.0);
            Assert.AreEqual(0.360, plugin.CurrentContextDistanceKm, 0.0001);

            // A new session may inherit the old stint counter before it resets.
            Guid restarted = Guid.NewGuid();
            UpdateRbr(plugin, manager, restarted, 150.0, 0.0);
            UpdateRbr(plugin, manager, restarted, 0.0, 161.69);
            UpdateRbr(plugin, manager, restarted, 400.0, 561.69);
            Assert.AreEqual(0.400, plugin.SessionDistanceKm, 0.0001);
            Assert.AreEqual(0.760, plugin.CurrentContextDistanceKm, 0.0001);
            Assert.AreEqual("bmw m3 e36", plugin.CurrentCarModel);
            Assert.AreEqual("Ponteareas 2008", plugin.CurrentTrackName);
            Assert.AreEqual("RBR", plugin.CurrentGameName);
        }

        [TestMethod]
        public void DataUpdate_RbrDoesNotFallBackToStageProgressWhenCounterIsInvalid()
        {
            var plugin = new AffinityPlugin();
            var manager = CreatePluginManager(plugin);
            Guid id = Guid.NewGuid();

            UpdateRbr(plugin, manager, id, double.NaN, 2500.0);
            UpdateRbr(plugin, manager, id, 500.0, 2600.0);
            Assert.AreEqual(0.0, plugin.CurrentContextDistanceKm, 0.0001);
            UpdateRbr(plugin, manager, id, 550.0, 2650.0);
            Assert.AreEqual(0.050, plugin.CurrentContextDistanceKm, 0.0001);

            UpdateRbr(plugin, manager, id, -1.0, 3000.0);
            UpdateRbr(plugin, manager, id, 1000.0, 3100.0);
            UpdateRbr(plugin, manager, id, 1025.0, 3125.0);
            Assert.AreEqual(0.075, plugin.CurrentContextDistanceKm, 0.0001);
        }

        [TestMethod]
        public void DataUpdate_RbrIgnoresReplayAndInactiveSamples()
        {
            var plugin = new AffinityPlugin();
            var manager = CreatePluginManager(plugin);
            Guid id = Guid.NewGuid();

            UpdateRbr(plugin, manager, id, 0.0, 0.0);
            UpdateRbr(plugin, manager, id, 100.0, 100.0);
            UpdateRbr(plugin, manager, id, 2000.0, 2000.0, replay: true);
            UpdateRbr(plugin, manager, id, 3000.0, 3000.0, raceDataRead: false);
            UpdateRbr(plugin, manager, id, 4000.0, 4000.0, running: false);
            UpdateRbr(plugin, manager, id, 4000.0, 4000.0);
            UpdateRbr(plugin, manager, id, 4050.0, 3950.0);
            Assert.AreEqual(0.150, plugin.CurrentContextDistanceKm, 0.0001);
        }

        [TestMethod]
        public void DataUpdate_RbrPersistsDistanceAndKeepsCarAndStageContextsSeparate()
        {
            string dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            AffinitySqliteRepository repository = null;
            try
            {
                var plugin = new AffinityPlugin();
                var manager = CreatePluginManager(plugin);
                repository = new AffinitySqliteRepository(Path.Combine(dir, "distance.db"));
                repository.Initialize();
                SetPrivateField(plugin, "_sqliteRepository", repository);
                Guid id = Guid.NewGuid();
                UpdateRbr(plugin, manager, id, 0.0, 0.0);
                UpdateRbr(plugin, manager, id, 200.0, 200.0);
                UpdateRbr(plugin, manager, id, 0.0, 0.0);
                UpdateRbr(plugin, manager, id, 100.0, 100.0);

                UpdateRbr(plugin, manager, id, 100.0, 0.0, car: "subaru impreza");
                UpdateRbr(plugin, manager, id, 150.0, 50.0, car: "subaru impreza");
                Assert.AreEqual(0.050, plugin.CurrentContextDistanceKm, 0.0001);
                UpdateRbr(plugin, manager, id, 150.0, 0.0, stage: "Another Stage");
                UpdateRbr(plugin, manager, id, 225.0, 75.0, stage: "Another Stage");
                Assert.AreEqual(0.075, plugin.CurrentContextDistanceKm, 0.0001);

                UpdateRbr(plugin, manager, Guid.NewGuid(), 225.0, 0.0);
                Assert.AreEqual(0.300, plugin.CurrentContextDistanceKm, 0.0001);
                var sessions = repository.GetPatternSessions(DateTime.UtcNow.AddMinutes(-5), DateTime.UtcNow.AddMinutes(5));
                Assert.AreEqual(425.0, sessions.Sum(item => item.DistanceMeters), 0.01);
            }
            finally
            {
                repository?.Dispose();
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
        }

        private static void UpdateRbr(
            AffinityPlugin plugin, PluginManager manager, Guid id, double stintOdo, double stagePosition,
            bool replay = false, bool raceDataRead = true, bool running = true,
            string car = "bmw m3 e36", string stage = "Ponteareas 2008")
        {
            var status = new RaceRoomStatusData
            {
                RawData = new RbrRawData
                {
                    IsReplayPlaying = replay,
                    RaceDataRead = raceDataRead,
                    IsRunning = running
                }
            };
            SetProperty(status, "CarModel", car);
            SetProperty(status, "TrackName", stage);
            SetProperty(status, "TrackLength", 6377.51);
            SetProperty(status, "TrackPositionMeters", stagePosition);
            SetProperty(status, "TrackPositionPercent", stagePosition / 6377.51);
            SetProperty(status, "StintOdo", stintOdo);
            // SessionOdo was unit-converted on the live RSF installation.
            SetProperty(status, "SessionOdo", stintOdo / 1.609344);
            GameData data = CreateGameData(status, id);
            SetMemberValue(data, "GameName", "RBR");
            plugin.DataUpdate(manager, ref data);
        }

        private sealed class RbrRawData
        {
            public bool IsReplayPlaying;
            public bool RaceDataRead;
            public bool IsRunning;
        }

        private static void UpdateEvo(AffinityPlugin plugin, PluginManager manager, Guid id, double km)
        {
            var status = new RaceRoomStatusData { RawData = new EvoRawData { Graphics = new EvoGraphics { current_km = km } } };
            SetProperty(status, "CarModel", "Alpine A110 S");
            SetProperty(status, "TrackName", "Eifel-Freeroam");
            SetProperty(status, "SpeedKmh", 50.0);
            GameData data = CreateGameData(status, id);
            SetMemberValue(data, "GameName", "AssettoCorsaEVO");
            plugin.DataUpdate(manager, ref data);
        }

        private sealed class EvoRawData { public EvoGraphics Graphics; }
        private sealed class EvoGraphics { public double current_km; }

        [TestMethod]
        public void ResolveSessionDistanceSource_UsesDerivedDistanceForLmu()
        {
            AffinityPlugin plugin = new AffinityPlugin();
            TestStatusData status = new TestStatusData();
            SetProperty(status, "TrackLength", 5000.0);
            SetProperty(status, "SessionOdo", 12.34);

            object result = typeof(AffinityPlugin)
                .GetMethod("ResolveSessionDistanceSource", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(plugin, new object[] { ResolveProfile("LMU"), status });

            Assert.AreEqual("Derived", result.ToString());
        }

        [TestMethod]
        public void ResolveSessionDistanceSource_UsesDerivedDistanceForAssettoCorsaCompetizione()
        {
            AffinityPlugin plugin = new AffinityPlugin();
            TestStatusData status = new TestStatusData();
            SetProperty(status, "TrackLength", 5793.0);
            SetProperty(status, "SessionOdo", 9.87);

            object result = typeof(AffinityPlugin)
                .GetMethod("ResolveSessionDistanceSource", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(plugin, new object[] { ResolveProfile("Assetto Corsa Competizione"), status });

            Assert.AreEqual("Derived", result.ToString());
        }

        [TestMethod]
        public void ResolveSessionDistanceSource_UsesDerivedDistanceForProjectMotorRacing()
        {
            AffinityPlugin plugin = new AffinityPlugin();
            TestStatusData status = new TestStatusData();
            SetProperty(status, "TrackLength", 5000.0);
            SetProperty(status, "SessionOdo", 12.34);

            object result = typeof(AffinityPlugin)
                .GetMethod("ResolveSessionDistanceSource", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(plugin, new object[] { ResolveProfile("ProjectMotorRacing"), status });

            Assert.AreEqual("Derived", result.ToString());
        }

        [TestMethod]
        public void GetAbsoluteSessionDistanceMeters_UsesStatefulDerivedDistanceForProjectMotorRacing()
        {
            AffinityPlugin plugin = new AffinityPlugin();
            TestStatusData status = new TestStatusData();
            SetProperty(status, "TrackLength", 5000.0);
            SetProperty(status, "CompletedLaps", 1);
            SetProperty(status, "TrackPositionMeters", 1234.0);
            typeof(AffinityPlugin)
                .GetField("_sessionStatefulAbsoluteMeters", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(plugin, 8765.0);

            object derivedSource = typeof(AffinityPlugin)
                .GetMethod("ResolveSessionDistanceSource", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(plugin, new object[] { ResolveProfile("ProjectMotorRacing"), status });

            object result = typeof(AffinityPlugin)
                .GetMethod("GetAbsoluteSessionDistanceMeters", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(plugin, new object[] { ResolveProfile("ProjectMotorRacing"), status, derivedSource });

            Assert.AreEqual(8765.0, (double)result, 0.001);
        }

        [TestMethod]
        public void GetAbsoluteSessionDistanceMeters_UsesStatefulDerivedDistanceForRaceRoom()
        {
            AffinityPlugin plugin = new AffinityPlugin();
            TestStatusData status = new TestStatusData();
            SetProperty(status, "TrackLength", 1939.54);
            SetProperty(status, "CompletedLaps", 0);
            SetProperty(status, "TrackPositionMeters", 1419.73);
            typeof(AffinityPlugin)
                .GetField("_sessionStatefulAbsoluteMeters", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(plugin, 518.75);

            object derivedSource = typeof(AffinityPlugin)
                .GetMethod("ResolveSessionDistanceSource", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(plugin, new object[] { ResolveProfile("RRRE"), status });

            object result = typeof(AffinityPlugin)
                .GetMethod("GetAbsoluteSessionDistanceMeters", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(plugin, new object[] { ResolveProfile("RRRE"), status, derivedSource });

            Assert.AreEqual(518.75, (double)result, 0.001);
        }

        [TestMethod]
        public void UpdateStatefulDerivedAbsoluteSessionDistanceMeters_KeepsRaceRoomFormationLapDistanceAcrossLineWrap()
        {
            AffinityPlugin plugin = new AffinityPlugin();

            TestStatusData anchorStatus = new TestStatusData();
            SetProperty(anchorStatus, "TrackLength", 1939.54);
            SetProperty(anchorStatus, "CompletedLaps", 0);
            SetProperty(anchorStatus, "TrackPositionMeters", 1421.20);
            SetProperty(anchorStatus, "SpeedKmh", 34.40);

            object anchorResult = typeof(AffinityPlugin)
                .GetMethod("UpdateStatefulDerivedAbsoluteSessionDistanceMeters", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(plugin, new object[] { ResolveProfile("RRRE"), anchorStatus, 1939.54 });

            Assert.AreEqual(0.0, (double)anchorResult, 0.001);

            TestStatusData preWrapStatus = new TestStatusData();
            SetProperty(preWrapStatus, "TrackLength", 1939.54);
            SetProperty(preWrapStatus, "CompletedLaps", 0);
            SetProperty(preWrapStatus, "TrackPositionMeters", 1919.32);
            SetProperty(preWrapStatus, "SpeedKmh", 77.76);

            object preWrapResult = typeof(AffinityPlugin)
                .GetMethod("UpdateStatefulDerivedAbsoluteSessionDistanceMeters", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(plugin, new object[] { ResolveProfile("RRRE"), preWrapStatus, 1939.54 });

            Assert.AreEqual(498.12, (double)preWrapResult, 0.05);

            TestStatusData postWrapStatus = new TestStatusData();
            SetProperty(postWrapStatus, "TrackLength", 1939.54);
            SetProperty(postWrapStatus, "CompletedLaps", 0);
            SetProperty(postWrapStatus, "TrackPositionMeters", 0.28);
            SetProperty(postWrapStatus, "SpeedKmh", 78.24);

            object postWrapResult = typeof(AffinityPlugin)
                .GetMethod("UpdateStatefulDerivedAbsoluteSessionDistanceMeters", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(plugin, new object[] { ResolveProfile("RRRE"), postWrapStatus, 1939.54 });

            Assert.AreEqual(518.62, (double)postWrapResult, 0.05);
        }

        [TestMethod]
        public void UpdateStatefulDerivedAbsoluteSessionDistanceMeters_CountsRaceRoomLapIncrementAsFullLap()
        {
            AffinityPlugin plugin = new AffinityPlugin();

            TestStatusData anchorStatus = new TestStatusData();
            SetProperty(anchorStatus, "TrackLength", 20785.39);
            SetProperty(anchorStatus, "CompletedLaps", 0);
            SetProperty(anchorStatus, "TrackPositionMeters", 20753.44);
            SetProperty(anchorStatus, "SpeedKmh", 0.93);

            object anchorResult = typeof(AffinityPlugin)
                .GetMethod("UpdateStatefulDerivedAbsoluteSessionDistanceMeters", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(plugin, new object[] { ResolveProfile("RRRE"), anchorStatus, 20785.39 });

            Assert.AreEqual(0.0, (double)anchorResult, 0.001);

            TestStatusData lineCrossingStatus = new TestStatusData();
            SetProperty(lineCrossingStatus, "TrackLength", 20785.39);
            SetProperty(lineCrossingStatus, "CompletedLaps", 1);
            SetProperty(lineCrossingStatus, "TrackPositionMeters", 0.64);
            SetProperty(lineCrossingStatus, "SpeedKmh", 145.73);

            object lineCrossingResult = typeof(AffinityPlugin)
                .GetMethod("UpdateStatefulDerivedAbsoluteSessionDistanceMeters", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(plugin, new object[] { ResolveProfile("RRRE"), lineCrossingStatus, 20785.39 });

            Assert.AreEqual(20786.03, (double)lineCrossingResult, 0.05);
        }

        [TestMethod]
        public void UpdateStatefulDerivedAbsoluteSessionDistanceMeters_DoesNotCreditCarriedRaceRoomLapsAfterGarageReturn()
        {
            AffinityPlugin plugin = new AffinityPlugin();
            SetPrivateField(plugin, "_sessionStartTrackPositionMeters", 170.30);
            SetPrivateField(plugin, "_sessionLapCounterDistanceBaselineMeters", (2 * 2632.93) + 170.30);
            SetPrivateField(plugin, "_lastObservedCompletedLaps", 2);
            SetPrivateField(plugin, "_lastTrackPositionWithinLapMeters", 170.30);

            TestStatusData stationaryDeparture = CreateStatus(
                completedLaps: 2,
                trackLengthMeters: 2632.93,
                trackPositionMeters: 170.30,
                speedKmh: 0.0);
            object stationaryResult = typeof(AffinityPlugin)
                .GetMethod("UpdateStatefulDerivedAbsoluteSessionDistanceMeters", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(plugin, new object[] { ResolveProfile("RRRE"), stationaryDeparture, 2632.93 });

            Assert.AreEqual(0.0, (double)stationaryResult, 0.001);

            TestStatusData movingDeparture = CreateStatus(
                completedLaps: 2,
                trackLengthMeters: 2632.93,
                trackPositionMeters: 220.30,
                speedKmh: 50.0);
            object movingResult = typeof(AffinityPlugin)
                .GetMethod("UpdateStatefulDerivedAbsoluteSessionDistanceMeters", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(plugin, new object[] { ResolveProfile("RRRE"), movingDeparture, 2632.93 });

            Assert.AreEqual(50.0, (double)movingResult, 0.001);

            UpdateRaceRoomDistance(plugin, ResolveProfile("RRRE"), 2632.93, 2, 800.0, "Silverstone Circuit - Stowe Circuit-Short");
            UpdateRaceRoomDistance(plugin, ResolveProfile("RRRE"), 2632.93, 2, 1600.0, "Silverstone Circuit - Stowe Circuit-Short");
            UpdateRaceRoomDistance(plugin, ResolveProfile("RRRE"), 2632.93, 2, 2400.0, "Silverstone Circuit - Stowe Circuit-Short");
            double firstCrossing = UpdateRaceRoomDistance(plugin, ResolveProfile("RRRE"), 2632.93, 3, 1.0, "Silverstone Circuit - Stowe Circuit-Short");

            Assert.AreEqual(2463.63, firstCrossing, 0.01);
        }

        [TestMethod]
        public void DataUpdate_RaceRoomDashboardIncludesOldNamesOnceAndKeepsRawBuckets()
        {
            var plugin = new AffinityPlugin();
            SetPrivateField(plugin, "_trackDisplayContext", AffinityPlugin.LoadTrackMaps(AppDomain.CurrentDomain.BaseDirectory));
            var manager = CreatePluginManager(plugin);
            void Drive(string car, string track)
            {
                var session = Guid.NewGuid();
                foreach (double position in new[] { 170.30, 220.30 })
                {
                    var status = CreateRaceRoomStatus(0, position, false);
                    SetProperty(status, "CarModel", car);
                    SetProperty(status, "TrackName", track);
                    GameData data = CreateRaceRoomGameData(status, session);
                    plugin.DataUpdate(manager, ref data);
                }
            }

            Drive("BMW", "Mid Ohio-Full");
            Drive("BMW", "Mid Ohio-Short");
            Drive("Audi", "Mid Ohio-Full");
            Drive("BMW", "Mid-Ohio Sports Car Course-Full");
            AssertDashboardDistances(manager, 0.10, 0.15, 0.15);
            Assert.AreEqual(0.05, plugin.SessionDistanceKm, 0.000001);
            var tracks = GetPrivateField<AffinityDatabase>(plugin, "_database").Games["RRRE"].Cars["BMW"].Tracks;
            Assert.AreEqual(50d, tracks["Mid Ohio-Full"].TotalDistanceMeters, 0.000001);
            Assert.AreEqual(50d, tracks["Mid-Ohio Sports Car Course-Full"].TotalDistanceMeters, 0.000001);
        }

        [TestMethod]
        public void DataUpdate_RaceRoomPublishesMappedTrackWithRawContextKey()
        {
            var plugin = new AffinityPlugin();
            SetPrivateField(plugin, "_trackDisplayContext", AffinityPlugin.LoadTrackMaps(AppDomain.CurrentDomain.BaseDirectory));
            PluginManager manager = CreatePluginManager(plugin);
            var status = CreateRaceRoomStatus(0, 170.30, false);
            SetProperty(status, "TrackName", "Stowe Circuit-Short");
            GameData data = CreateRaceRoomGameData(status, Guid.NewGuid());

            plugin.DataUpdate(manager, ref data);

            Assert.AreEqual("Stowe Circuit-Short", plugin.CurrentTrackNameWithConfig);
            Assert.AreEqual("Silverstone Circuit - Stowe Circuit-Short", manager.GetPropertyValue("AffinityPlugin.Affinity.TrackName"));
        }

        [TestMethod]
        public void DataUpdate_RaceRoomGarageReturnsPersistDrivenSegmentsWithoutCarriedLapDistance()
        {
            string tempDirectory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDirectory);
            AffinitySqliteRepository repository = null;
            try
            {
                AffinityPlugin plugin = new AffinityPlugin();
                PluginManager pluginManager = CreatePluginManager(plugin);
                repository = new AffinitySqliteRepository(Path.Combine(tempDirectory, "Affinity.distance.db"));
                repository.Initialize();
                SetPrivateField(plugin, "_sqliteRepository", repository);
                Guid sessionId = Guid.NewGuid();

                GameData start = CreateRaceRoomGameData(CreateRaceRoomStatus(0, 170.30, false), sessionId);
                plugin.DataUpdate(pluginManager, ref start);
                GameData firstDrive = CreateRaceRoomGameData(CreateRaceRoomStatus(0, 220.30, false), sessionId);
                plugin.DataUpdate(pluginManager, ref firstDrive);
                Assert.AreEqual(0.05, plugin.CurrentContextDistanceKm, 0.0001);

                GameData firstGarage = CreateRaceRoomGameData(CreateRaceRoomStatus(2, 170.30, true), sessionId);
                plugin.DataUpdate(pluginManager, ref firstGarage);
                Assert.AreEqual(50.0, repository.GetPatternSessions(DateTime.UtcNow.AddMinutes(-5), DateTime.UtcNow.AddMinutes(5)).Single().DistanceMeters, 0.01);

                GameData departure = CreateRaceRoomGameData(CreateRaceRoomStatus(2, 170.30, false), sessionId);
                plugin.DataUpdate(pluginManager, ref departure);
                GameData stationary = CreateRaceRoomGameData(CreateRaceRoomStatus(2, 170.30, false), sessionId);
                plugin.DataUpdate(pluginManager, ref stationary);
                Assert.AreEqual(0.05, plugin.CurrentContextDistanceKm, 0.0001);

                GameData secondDrive = CreateRaceRoomGameData(CreateRaceRoomStatus(2, 220.30, false), sessionId);
                plugin.DataUpdate(pluginManager, ref secondDrive);
                Assert.AreEqual(0.10, plugin.CurrentContextDistanceKm, 0.0001);

                GameData segmentProgress1 = CreateRaceRoomGameData(CreateRaceRoomStatus(2, 800.0, false), sessionId);
                plugin.DataUpdate(pluginManager, ref segmentProgress1);
                GameData segmentProgress2 = CreateRaceRoomGameData(CreateRaceRoomStatus(2, 1600.0, false), sessionId);
                plugin.DataUpdate(pluginManager, ref segmentProgress2);
                GameData segmentProgress3 = CreateRaceRoomGameData(CreateRaceRoomStatus(2, 2400.0, false), sessionId);
                plugin.DataUpdate(pluginManager, ref segmentProgress3);
                GameData firstCrossing = CreateRaceRoomGameData(CreateRaceRoomStatus(3, 1.0, false), sessionId);
                plugin.DataUpdate(pluginManager, ref firstCrossing);
                Assert.AreEqual(2.51363, plugin.CurrentContextDistanceKm, 0.00001);

                GameData secondGarage = CreateRaceRoomGameData(CreateRaceRoomStatus(3, 1.0, true), sessionId);
                plugin.DataUpdate(pluginManager, ref secondGarage);
                Assert.AreEqual(2513.63, repository.GetPatternSessions(DateTime.UtcNow.AddMinutes(-5), DateTime.UtcNow.AddMinutes(5)).Sum(session => session.DistanceMeters), 0.01);
            }
            finally
            {
                repository?.Dispose();
                if (Directory.Exists(tempDirectory))
                {
                    Directory.Delete(tempDirectory, recursive: true);
                }
            }
        }

        [TestMethod]
        [DataRow(4224.09, 1974.61, 4056.06, 1964.52, 4056.74)]
        [DataRow(3934.64, 1250.0, 3800.0, 1255.0, 3800.0)]
        public void DataUpdate_RaceRoomSectorPracticeCountsDrivingBetweenRepeatedResets(
            double trackLength, double firstTrigger, double firstSpawn, double secondTrigger, double secondSpawn)
        {
            var plugin = new AffinityPlugin();
            PluginManager manager = CreatePluginManager(plugin);
            Guid sessionId = Guid.NewGuid();
            double seconds = 58.0;

            void Update(double position, double elapsedSeconds)
            {
                seconds += elapsedSeconds;
                UpdateRaceRoomChallengeDistance(plugin, manager, sessionId, 1, trackLength, position, seconds);
            }

            Update(firstTrigger - 1.0, 0.0);
            Update(firstTrigger, 0.025);
            Assert.AreEqual(0.001, plugin.CurrentContextDistanceKm, 0.000001);

            Update(firstSpawn, 0.035);
            Assert.AreEqual(0.001, plugin.CurrentContextDistanceKm, 0.000001);
            Update(firstSpawn + 1.0, 0.025);
            Assert.AreEqual(0.002, plugin.CurrentContextDistanceKm, 0.000001);

            Update(trackLength - 1.0, (trackLength - firstSpawn - 2.0) / 50.0);
            Update(1.0, 0.04);
            Update(secondTrigger, (secondTrigger - 1.0) / 50.0);
            double beforeSecondResetMeters = 1.0 + (trackLength - firstSpawn) + secondTrigger;
            Assert.AreEqual(beforeSecondResetMeters / 1000.0, plugin.CurrentContextDistanceKm, 0.000001);

            Update(secondSpawn, 0.035);
            Assert.AreEqual(beforeSecondResetMeters / 1000.0, plugin.CurrentContextDistanceKm, 0.000001);
            Update(secondSpawn + 1.0, 0.025);
            Assert.AreEqual((beforeSecondResetMeters + 1.0) / 1000.0, plugin.CurrentContextDistanceKm, 0.000001);
        }

        [TestMethod]
        [DataRow(2800.0, 200.0, false)]
        [DataRow(2800.0, 200.0, true)]
        [DataRow(1200.0, 3000.0, false)]
        public void DataUpdate_RaceRoomLeaderboardCountsLapAfterManualRestart(
            double beforeReset, double afterReset, bool resetsSimulationClock)
        {
            var plugin = new AffinityPlugin();
            PluginManager manager = CreatePluginManager(plugin);
            Guid sessionId = Guid.NewGuid();
            const double trackLength = 4000.0;

            void Update(double position, double seconds, int completedLaps = 0)
            {
                UpdateRaceRoomChallengeDistance(plugin, manager, sessionId, 1, trackLength, position, seconds, completedLaps);
            }

            Update(beforeReset - 2.0, 60.0);
            Update(beforeReset, 60.04);
            double restartSeconds = resetsSimulationClock ? 0.0 : 60.08;
            Update(afterReset, restartSeconds);
            Assert.AreEqual(0.002, plugin.CurrentContextDistanceKm, 0.000001);

            Update(afterReset + 2.0, restartSeconds + 0.04);
            Assert.AreEqual(0.004, plugin.CurrentContextDistanceKm, 0.000001);

            double halfwayToLine = (afterReset + trackLength) * 0.5;
            double lineCrossingSeconds = restartSeconds + (trackLength - afterReset + 1.0) / 50.0;
            Update(halfwayToLine, restartSeconds + (halfwayToLine - afterReset) / 50.0);
            Update(3999.0, lineCrossingSeconds - 0.04);
            Update(1.0, lineCrossingSeconds, completedLaps: 1);
            double afterCrossingMeters = trackLength - afterReset + 3.0;
            Assert.AreEqual(afterCrossingMeters / 1000.0, plugin.CurrentContextDistanceKm, 0.000001);

            Update(1501.0, lineCrossingSeconds + 30.0, completedLaps: 1);
            Update(3001.0, lineCrossingSeconds + 60.0, completedLaps: 1);
            Update(3999.0, lineCrossingSeconds + 79.96, completedLaps: 1);
            Update(1.0, lineCrossingSeconds + 80.0, completedLaps: 2);
            Assert.AreEqual((afterCrossingMeters + trackLength) / 1000.0, plugin.SessionDistanceKm, 0.000001);
            Assert.AreEqual((afterCrossingMeters + trackLength) / 1000.0, plugin.CurrentContextDistanceKm, 0.000001);
        }

        [TestMethod]
        public void DataUpdate_RaceRoomLeaderboardCountsUninterruptedLapAcrossStartFinish()
        {
            var plugin = new AffinityPlugin();
            PluginManager manager = CreatePluginManager(plugin);
            Guid sessionId = Guid.NewGuid();
            const double trackLength = 4000.0;

            UpdateRaceRoomChallengeDistance(plugin, manager, sessionId, 1, trackLength, 3999.0, 0.0);
            UpdateRaceRoomChallengeDistance(plugin, manager, sessionId, 1, trackLength, 1.0, 0.04);
            UpdateRaceRoomChallengeDistance(plugin, manager, sessionId, 1, trackLength, 1500.0, 30.02);
            UpdateRaceRoomChallengeDistance(plugin, manager, sessionId, 1, trackLength, 3000.0, 60.02);
            UpdateRaceRoomChallengeDistance(plugin, manager, sessionId, 1, trackLength, 3999.0, 80.0);
            UpdateRaceRoomChallengeDistance(plugin, manager, sessionId, 1, trackLength, 1.0, 80.04, completedLaps: 1);

            Assert.AreEqual(4.002, plugin.CurrentContextDistanceKm, 0.000001);
        }

        [TestMethod]
        [DataRow(double.NaN)]
        [DataRow(0.0)]
        public void DataUpdate_RaceRoomChallengeUsesTicksWhenSimulationTimeIsUnavailableOrStopped(double simulationSeconds)
        {
            var plugin = new AffinityPlugin();
            PluginManager manager = CreatePluginManager(plugin);
            Guid sessionId = Guid.NewGuid();
            const double trackLength = 4000.0;

            void Update(double position, int simulationTicks)
            {
                UpdateRaceRoomChallengeDistance(
                    plugin, manager, sessionId, 1, trackLength, position, simulationSeconds, simulationTicks: simulationTicks);
            }

            Update(1998.0, 23000);
            Update(2000.0, 23016);
            Assert.AreEqual(0.002, plugin.CurrentContextDistanceKm, 0.000001);
            Update(3900.0, 23032);
            Assert.AreEqual(0.002, plugin.CurrentContextDistanceKm, 0.000001);
            Update(3902.0, 23048);
            Assert.AreEqual(0.004, plugin.CurrentContextDistanceKm, 0.000001);

            Update(100.0, 0);
            Assert.AreEqual(0.004, plugin.CurrentContextDistanceKm, 0.000001);
            Update(102.0, 16);
            Assert.AreEqual(0.006, plugin.CurrentContextDistanceKm, 0.000001);
        }

        [TestMethod]
        [DataRow(0)]
        [DataRow(3)]
        public void DataUpdate_RaceRoomTestDayAndRaceRetainExistingDistanceRules(int gameMode)
        {
            var plugin = new AffinityPlugin();
            PluginManager manager = CreatePluginManager(plugin);
            Guid sessionId = Guid.NewGuid();
            const double trackLength = 4000.0;

            UpdateRaceRoomChallengeDistance(plugin, manager, sessionId, gameMode, trackLength, 2798.0, 60.0);
            UpdateRaceRoomChallengeDistance(plugin, manager, sessionId, gameMode, trackLength, 2800.0, 60.04);
            UpdateRaceRoomChallengeDistance(plugin, manager, sessionId, gameMode, trackLength, 3999.0, 60.08);
            UpdateRaceRoomChallengeDistance(plugin, manager, sessionId, gameMode, trackLength, 1.0, 60.12, completedLaps: 1);

            Assert.AreEqual(1.203, plugin.CurrentContextDistanceKm, 0.000001);
        }

        [TestMethod]
        public void DataUpdate_NewRaceRoomSessionResetsNlsLapCounterFloorSuppression()
        {
            AffinityPlugin plugin = new AffinityPlugin();
            PluginManager pluginManager = CreatePluginManager(plugin);
            Guid firstSessionId = Guid.NewGuid();
            GameData firstSession = CreateRaceRoomGameData(CreateRaceRoomStatus(0, 170.30, false), firstSessionId);
            plugin.DataUpdate(pluginManager, ref firstSession);
            SetPrivateField(plugin, "_lapCounterDistanceFloorDisabled", true);

            GameData replacementSession = CreateRaceRoomGameData(
                CreateRaceRoomStatus(0, 170.30, false),
                Guid.NewGuid());
            plugin.DataUpdate(pluginManager, ref replacementSession);

            Assert.IsFalse(GetPrivateField<bool>(plugin, "_lapCounterDistanceFloorDisabled"));
        }

        [DataTestMethod]
        [DataRow(0, 170.30)]
        [DataRow(1, 2803.23)]
        [DataRow(2, 5436.16)]
        public void GetLapCounterDistanceBaselineMeters_IsRelativeForAnyCarriedLapCount(
            int completedLaps,
            double expectedBaselineMeters)
        {
            object result = typeof(AffinityPlugin)
                .GetMethod("GetLapCounterDistanceBaselineMeters", BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, new object[] { completedLaps, 2632.93, 170.30 });

            Assert.AreEqual(expectedBaselineMeters, (double)result, 0.01);
        }

        [TestMethod]
        public void UpdateStatefulDerivedAbsoluteSessionDistanceMeters_RejectsNlsShortcutLapAndKeepsFollowingFullLap()
        {
            AffinityPlugin plugin = new AffinityPlugin();
            IAffinityGameProfile profile = ResolveProfile("RRRE");
            const double trackLength = 24321.31;

            UpdateRaceRoomDistance(plugin, profile, trackLength, 0, 300.0, "Nürburgring - Nordschleife-NLS");
            double beforeShortcut = UpdateRaceRoomDistance(plugin, profile, trackLength, 0, 3560.0, "Nürburgring - Nordschleife-NLS");
            Assert.AreEqual(3260.0, beforeShortcut, 0.001);

            double afterShortcut = UpdateRaceRoomDistance(plugin, profile, trackLength, 1, 1.44, "Nürburgring - Nordschleife-NLS");
            Assert.AreEqual(3260.0, afterShortcut, 0.001);

            UpdateRaceRoomDistance(plugin, profile, trackLength, 1, 6000.0, "Nürburgring - Nordschleife-NLS");
            UpdateRaceRoomDistance(plugin, profile, trackLength, 1, 12000.0, "Nürburgring - Nordschleife-NLS");
            UpdateRaceRoomDistance(plugin, profile, trackLength, 1, 18000.0, "Nürburgring - Nordschleife-NLS");
            UpdateRaceRoomDistance(plugin, profile, trackLength, 1, 24300.0, "Nürburgring - Nordschleife-NLS");
            double afterFullLap = UpdateRaceRoomDistance(plugin, profile, trackLength, 2, 2.0, "Nürburgring - Nordschleife-NLS");

            Assert.AreEqual(27581.87, afterFullLap, 0.05);
        }

        [TestMethod]
        public void GetAbsoluteSessionDistanceMeters_UsesStatefulDerivedDistanceForLmu()
        {
            AffinityPlugin plugin = new AffinityPlugin();
            TestStatusData status = new TestStatusData();
            SetProperty(status, "TrackLength", 4900.67);
            SetProperty(status, "CompletedLaps", 1);
            SetProperty(status, "TrackPositionMeters", 846.36);
            typeof(AffinityPlugin)
                .GetField("_sessionStatefulAbsoluteMeters", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(plugin, 5747.03);

            object derivedSource = typeof(AffinityPlugin)
                .GetMethod("ResolveSessionDistanceSource", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(plugin, new object[] { ResolveProfile("LMU"), status });

            object result = typeof(AffinityPlugin)
                .GetMethod("GetAbsoluteSessionDistanceMeters", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(plugin, new object[] { ResolveProfile("LMU"), status, derivedSource });

            Assert.AreEqual(5747.03, (double)result, 0.001);
        }

        [TestMethod]
        public void UpdateStatefulDerivedAbsoluteSessionDistanceMeters_KeepsLmuDistanceAcrossSkippedRollingStartTeleport()
        {
            AffinityPlugin plugin = new AffinityPlugin();

            TestStatusData preSkipStatus = new TestStatusData();
            SetProperty(preSkipStatus, "TrackLength", 4900.67);
            SetProperty(preSkipStatus, "CompletedLaps", 0);
            SetProperty(preSkipStatus, "TrackPositionMeters", 4740.72);
            SetProperty(preSkipStatus, "TrackPositionPercent", 0.96736);
            SetProperty(preSkipStatus, "SpeedKmh", 213.71);

            object preSkipResult = typeof(AffinityPlugin)
                .GetMethod("UpdateStatefulDerivedAbsoluteSessionDistanceMeters", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(plugin, new object[] { ResolveProfile("LMU"), preSkipStatus, 4900.67 });

            Assert.AreEqual(0.0, (double)preSkipResult, 0.001);

            TestStatusData postSkipStatus = new TestStatusData();
            SetProperty(postSkipStatus, "TrackLength", 4900.67);
            SetProperty(postSkipStatus, "CompletedLaps", 0);
            SetProperty(postSkipStatus, "TrackPositionMeters", 977.42);
            SetProperty(postSkipStatus, "TrackPositionPercent", 0.19945);
            SetProperty(postSkipStatus, "SpeedKmh", 152.50);

            object postSkipResult = typeof(AffinityPlugin)
                .GetMethod("UpdateStatefulDerivedAbsoluteSessionDistanceMeters", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(plugin, new object[] { ResolveProfile("LMU"), postSkipStatus, 4900.67 });

            Assert.AreEqual(1137.37, (double)postSkipResult, 0.05);

            TestStatusData resumedStatus = new TestStatusData();
            SetProperty(resumedStatus, "TrackLength", 4900.67);
            SetProperty(resumedStatus, "CompletedLaps", 0);
            SetProperty(resumedStatus, "TrackPositionMeters", 1836.57);
            SetProperty(resumedStatus, "TrackPositionPercent", 0.37476);
            SetProperty(resumedStatus, "SpeedKmh", 135.62);

            object resumedResult = typeof(AffinityPlugin)
                .GetMethod("UpdateStatefulDerivedAbsoluteSessionDistanceMeters", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(plugin, new object[] { ResolveProfile("LMU"), resumedStatus, 4900.67 });

            Assert.AreEqual(1996.52, (double)resumedResult, 0.05);
        }

        [TestMethod]
        public void UpdateStatefulDerivedAbsoluteSessionDistanceMeters_IgnoresProjectMotorRacingStartupPlaceholderBeforeCarMoves()
        {
            AffinityPlugin plugin = new AffinityPlugin();

            typeof(AffinityPlugin)
                .GetField("_lastTrackPositionWithinLapMeters", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(plugin, 0.0);

            TestStatusData placeholderStatus = new TestStatusData();
            SetProperty(placeholderStatus, "TrackLength", 2462.0);
            SetProperty(placeholderStatus, "CompletedLaps", 0);
            SetProperty(placeholderStatus, "TrackPositionMeters", 77.86);
            SetProperty(placeholderStatus, "SpeedKmh", 0.11);

            object placeholderResult = typeof(AffinityPlugin)
                .GetMethod("UpdateStatefulDerivedAbsoluteSessionDistanceMeters", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(plugin, new object[] { ResolveProfile("ProjectMotorRacing"), placeholderStatus, 2462.0 });

            Assert.AreEqual(0.0, (double)placeholderResult, 0.001);

            TestStatusData flickerToLineStatus = new TestStatusData();
            SetProperty(flickerToLineStatus, "TrackLength", 2462.0);
            SetProperty(flickerToLineStatus, "CompletedLaps", 0);
            SetProperty(flickerToLineStatus, "TrackPositionMeters", 0.0);
            SetProperty(flickerToLineStatus, "SpeedKmh", 0.15);

            object flickerResult = typeof(AffinityPlugin)
                .GetMethod("UpdateStatefulDerivedAbsoluteSessionDistanceMeters", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(plugin, new object[] { ResolveProfile("ProjectMotorRacing"), flickerToLineStatus, 2462.0 });

            Assert.AreEqual(0.0, (double)flickerResult, 0.001);

            TestStatusData movingStatus = new TestStatusData();
            SetProperty(movingStatus, "TrackLength", 2462.0);
            SetProperty(movingStatus, "CompletedLaps", 0);
            SetProperty(movingStatus, "TrackPositionMeters", 79.19);
            SetProperty(movingStatus, "SpeedKmh", 13.91);

            object movingResult = typeof(AffinityPlugin)
                .GetMethod("UpdateStatefulDerivedAbsoluteSessionDistanceMeters", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(plugin, new object[] { ResolveProfile("ProjectMotorRacing"), movingStatus, 2462.0 });

            Assert.AreEqual(1.33, (double)movingResult, 0.05);
        }

        [TestMethod]
        public void UpdateStatefulDerivedAbsoluteSessionDistanceMeters_UsesProfileLineWrapDecision()
        {
            AffinityPlugin plugin = new AffinityPlugin();
            typeof(AffinityPlugin)
                .GetField("_sessionStatefulAbsoluteMeters", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(plugin, 200.0);
            typeof(AffinityPlugin)
                .GetField("_lastTrackPositionWithinLapMeters", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(plugin, 1500.0);

            TestStatusData status = new TestStatusData();
            SetProperty(status, "TrackLength", 2000.0);
            SetProperty(status, "CompletedLaps", 0);
            SetProperty(status, "TrackPositionMeters", 100.0);
            SetProperty(status, "SpeedKmh", 100.0);

            object result = typeof(AffinityPlugin)
                .GetMethod("UpdateStatefulDerivedAbsoluteSessionDistanceMeters", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(plugin, new object[] { new IgnoreLineWrapProfile(), status, 2000.0 });

            Assert.AreEqual(200.0, (double)result, 0.001);
        }

        [TestMethod]
        public void DataUpdate_UsesResolvedLmuModelForLiveContextAndMileage()
        {
            AffinityPlugin plugin = new AffinityPlugin();
            PluginManager pluginManager = CreatePluginManager(plugin);
            Guid sessionId = Guid.NewGuid();
            TestStatusData status = CreateStatus(0, 1000.0, 100.0, 50.0);
            status.RawData = new { PlayerNativeTelemetry = new { mVehicleModel = System.Text.Encoding.UTF8.GetBytes("Porsche 963. !\0") } };
            SetProperty(status, "CarModel", "Proton Competition 2025");
            GameData data = CreateGameData(status, sessionId);
            SetMemberValue(data, "GameName", "LMU");

            plugin.DataUpdate(pluginManager, ref data);
            Assert.AreEqual("Porsche 963", plugin.CurrentCarModel);
            string initialContext = GetPrivateField<string>(plugin, "_activeContextKey");
            Assert.IsTrue(initialContext.StartsWith("LMU|Porsche 963|", StringComparison.Ordinal));

            // The same model remains the same context even if its livery and trailing punctuation change.
            status.RawData = new { PlayerNativeTelemetry = new { mVehicleModel = System.Text.Encoding.UTF8.GetBytes("Porsche 963\0") } };
            SetProperty(status, "CarModel", "Porsche Penske Motorsport");
            SetProperty(status, "TrackPositionMeters", 110.0);
            SetProperty(status, "TrackPositionPercent", 0.11);
            plugin.DataUpdate(pluginManager, ref data);

            Assert.AreEqual("Porsche 963", plugin.CurrentCarModel);
            Assert.AreEqual(initialContext, GetPrivateField<string>(plugin, "_activeContextKey"));
            Assert.AreEqual(0.01, plugin.SessionDistanceKm, 0.001);
        }

        [TestMethod]
        public void DataUpdate_DelegatesTransientResetToResolvedProfile()
        {
            RecordingDistanceProfile profile = new RecordingDistanceProfile
            {
                IgnoreTransientReset = true
            };
            AffinityPlugin plugin = CreatePlugin(profile);
            PluginManager pluginManager = CreatePluginManager(plugin);
            Guid sessionId = Guid.NewGuid();

            TestStatusData initialStatus = CreateStatus(
                completedLaps: 1,
                trackLengthMeters: 1000.0,
                trackPositionMeters: 500.0,
                speedKmh: 50.0);
            GameData initialData = CreateGameData(initialStatus, sessionId);
            plugin.DataUpdate(pluginManager, ref initialData);

            SetPrivateField(plugin, "_sessionStatefulAbsoluteMeters", 1234.0);
            SetPrivateField(plugin, "_lastObservedSessionMeters", 1234.0);
            SetPrivateField(plugin, "_lastObservedCompletedLaps", 1);

            TestStatusData resetStatus = CreateStatus(
                completedLaps: 0,
                trackLengthMeters: 1000.0,
                trackPositionMeters: 0.0,
                speedKmh: 0.0);
            GameData resetData = CreateGameData(resetStatus, sessionId);
            plugin.DataUpdate(pluginManager, ref resetData);

            Assert.AreEqual(1, profile.TransientResetContexts.Count);
            Assert.AreSame(resetStatus, profile.TransientResetContexts[0].Status);
            Assert.AreEqual(1234.0, profile.TransientResetContexts[0].LastObservedSessionMeters, 0.001);
            Assert.AreEqual(1, profile.TransientResetContexts[0].LastObservedCompletedLaps);
            Assert.AreEqual("Ignoring transient iRacing telemetry reset", plugin.DataStatus);
            Assert.AreEqual(1.234, plugin.SessionDistanceKm, 0.001);
        }

        [TestMethod]
        public void DataUpdate_DelegatesPlaceholderSessionStartToResolvedProfile()
        {
            RecordingDistanceProfile profile = new RecordingDistanceProfile
            {
                IgnorePlaceholderSessionStart = true
            };
            AffinityPlugin plugin = CreatePlugin(profile);
            PluginManager pluginManager = CreatePluginManager(plugin);
            SetPrivateField(plugin, "_currentContextDistanceKm", 12.0);
            SetPrivateField(plugin, "_sessionStatefulAbsoluteMeters", 500.0);
            SetPrivateField(plugin, "_lastIgnoredSessionMeters", 77.0);

            TestStatusData placeholderStatus = CreateStatus(
                completedLaps: 4,
                trackLengthMeters: 1000.0,
                trackPositionMeters: 2.0,
                speedKmh: 0.0);
            GameData placeholderData = CreateGameData(placeholderStatus, Guid.NewGuid());
            plugin.DataUpdate(pluginManager, ref placeholderData);

            Assert.AreEqual(1, profile.PlaceholderSessionStartContexts.Count);
            Assert.AreSame(placeholderStatus, profile.PlaceholderSessionStartContexts[0].Status);
            Assert.AreEqual(500.0, profile.PlaceholderSessionStartContexts[0].SessionStatefulAbsoluteMeters, 0.001);
            Assert.AreEqual(77.0, profile.PlaceholderSessionStartContexts[0].LastIgnoredSessionMeters, 0.001);
            Assert.AreEqual("Waiting for LMU telemetry reset after exit", plugin.DataStatus);
            Assert.AreEqual(12.0, pluginManager.GetPropertyValue("AffinityPlugin.Affinity.CurrentContextDistanceKm"));
            AssertDashboardDistances(pluginManager, 0, 0, 0);
            Assert.IsFalse(plugin.IsTelemetryActive);
            Assert.AreEqual(77.0, GetPrivateField<double>(plugin, "_lastIgnoredSessionMeters"), 0.001);
        }

        [TestMethod]
        public void DataUpdate_ReusesResolvedProfileForLiveDebugAndDisplay()
        {
            string tempDirectory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            string debugLogPath = Path.Combine(tempDirectory, "Affinity.distance.debug.log");
            string gameDebugLogPath = Path.Combine(tempDirectory, "Affinity.distance.debug.test.log");
            try
            {
                ResolveOnceProfile profile = new ResolveOnceProfile();
                AffinityPlugin plugin = CreatePlugin(profile);
                plugin.Settings.EnableDebugLogging = true;
                plugin.Settings.GameDebugLogging[profile.SettingsKey] = true;
                SetPrivateField(plugin, "_debugLogPath", debugLogPath);
                PluginManager pluginManager = CreatePluginManager(plugin);
                TestStatusData status = CreateStatus(
                    completedLaps: 0,
                    trackLengthMeters: 1000.0,
                    trackPositionMeters: 100.0,
                    speedKmh: 50.0);
                GameData data = CreateGameData(status, Guid.NewGuid());

                plugin.DataUpdate(pluginManager, ref data);

                Assert.IsTrue(File.Exists(gameDebugLogPath), "The supplied profile settings key should select the per-game debug log.");
                Assert.IsTrue(File.ReadAllText(gameDebugLogPath).Contains("reason=session-start"));
                Assert.AreEqual(1, profile.TrackDisplayCalls, "The live display path should delegate to the supplied profile.");
                Assert.AreEqual("Test Track", profile.LastRawTrackName);
                Assert.AreEqual(1, profile.MatchingResolveCalls, "The game profile should be resolved only once per telemetry sample.");
            }
            finally
            {
                if (Directory.Exists(tempDirectory))
                {
                    Directory.Delete(tempDirectory, recursive: true);
                }
            }
        }

        [TestMethod]
        public void DataUpdate_ReevaluatesLapIncrementAfterDistanceMutation()
        {
            string tempDirectory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            string debugLogPath = Path.Combine(tempDirectory, "Affinity.distance.debug.log");
            string gameDebugLogPath = Path.Combine(tempDirectory, "Affinity.distance.debug.test.log");
            try
            {
                RecordingDistanceProfile profile = new RecordingDistanceProfile
                {
                    UseThresholdLapIncrementDecision = true
                };
                AffinityPlugin plugin = CreatePlugin(profile);
                plugin.Settings.EnableDebugLogging = true;
                plugin.Settings.GameDebugLogging["test"] = true;
                SetPrivateField(plugin, "_debugLogPath", debugLogPath);
                PluginManager pluginManager = CreatePluginManager(plugin);
                Guid sessionId = Guid.NewGuid();

                TestStatusData initialStatus = CreateStatus(
                    completedLaps: 0,
                    trackLengthMeters: 1000.0,
                    trackPositionMeters: 999.0,
                    speedKmh: 50.0);
                GameData initialData = CreateGameData(initialStatus, sessionId);
                plugin.DataUpdate(pluginManager, ref initialData);

                SetPrivateField(plugin, "_sessionStatefulAbsoluteMeters", 999.0);
                SetPrivateField(plugin, "_lastObservedSessionMeters", 999.0);

                TestStatusData lineCrossingStatus = CreateStatus(
                    completedLaps: 1,
                    trackLengthMeters: 1000.0,
                    trackPositionMeters: 1.0,
                    speedKmh: 1.0);
                GameData lineCrossingData = CreateGameData(lineCrossingStatus, sessionId);
                plugin.DataUpdate(pluginManager, ref lineCrossingData);

                Assert.AreEqual(2, profile.LapIncrementContexts.Count);
                Assert.AreEqual(999.0, profile.LapIncrementContexts[0].LastObservedSessionMeters, 0.001);
                Assert.IsFalse(profile.LapIncrementDecisions[0]);
                Assert.AreEqual(1001.0, profile.LapIncrementContexts[1].LastObservedSessionMeters, 0.001);
                Assert.IsTrue(profile.LapIncrementDecisions[1]);
                Assert.AreEqual(1.001, plugin.SessionDistanceKm, 0.001);

                string debugLog = File.ReadAllText(gameDebugLogPath);
                Assert.IsTrue(debugLog.Contains("reason=lap-increment-ignored"), debugLog);
                Assert.IsFalse(debugLog.Contains("reason=lap-change"), debugLog);
            }
            finally
            {
                if (Directory.Exists(tempDirectory))
                {
                    Directory.Delete(tempDirectory, recursive: true);
                }
            }
        }

        [TestMethod]
        public void DataUpdate_UsesDistinctLapIncrementDecisionsAtBothStages()
        {
            RecordingDistanceProfile profile = new RecordingDistanceProfile
            {
                UseIgnoredMarkerLapIncrementDecision = true
            };
            AffinityPlugin plugin = CreatePlugin(profile);
            PluginManager pluginManager = CreatePluginManager(plugin);
            Guid sessionId = Guid.NewGuid();

            TestStatusData initialStatus = CreateStatus(
                completedLaps: 0,
                trackLengthMeters: 1000.0,
                trackPositionMeters: 100.0,
                speedKmh: 50.0);
            GameData initialData = CreateGameData(initialStatus, sessionId);
            plugin.DataUpdate(pluginManager, ref initialData);

            SetPrivateField(plugin, "_sessionStatefulAbsoluteMeters", 1000.0);
            SetPrivateField(plugin, "_lastObservedSessionMeters", 1000.0);

            TestStatusData jumpStatus = CreateStatus(
                completedLaps: 1,
                trackLengthMeters: 1000.0,
                trackPositionMeters: 600.0,
                speedKmh: 50.0);
            GameData jumpData = CreateGameData(jumpStatus, sessionId);
            plugin.DataUpdate(pluginManager, ref jumpData);

            Assert.AreEqual(2, profile.LapIncrementContexts.Count);
            Assert.AreEqual(-1.0, profile.LapIncrementContexts[0].LastIgnoredSessionMeters, 0.001);
            Assert.IsTrue(profile.LapIncrementDecisions[0]);
            Assert.AreEqual(1500.0, profile.LapIncrementContexts[1].LastIgnoredSessionMeters, 0.001);
            Assert.IsFalse(profile.LapIncrementDecisions[1]);
            Assert.AreEqual(1.0, plugin.SessionDistanceKm, 0.001);
            Assert.AreEqual(1500.0, GetPrivateField<double>(plugin, "_lastIgnoredSessionMeters"), 0.001);
            Assert.IsTrue(plugin.DataStatus.StartsWith("Recorded "), plugin.DataStatus);
        }

        [TestMethod]
        public void ShouldIgnoreDistanceJumpForIgnoredLapIncrement_IgnoresLargeJumpForCachedDecision()
        {
            AffinityPlugin plugin = new AffinityPlugin();
            AffinityDistanceSampleContext context = new AffinityDistanceSampleContext
            {
                TrackLengthMeters = 4273.22,
                DeltaMeters = 4328.51
            };

            object result = typeof(AffinityPlugin)
                .GetMethod("ShouldIgnoreDistanceJumpForIgnoredLapIncrement", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(plugin, new object[] { true, context });

            Assert.AreEqual(true, result);
        }

        [TestMethod]
        public void ShouldIgnoreRepeatedIgnoredDistanceJump_MatchesSameInflatedSessionDistance()
        {
            AffinityPlugin plugin = new AffinityPlugin();

            typeof(AffinityPlugin)
                .GetField("_lastIgnoredSessionMeters", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(plugin, 17092.89);

            object result = typeof(AffinityPlugin)
                .GetMethod("ShouldIgnoreRepeatedIgnoredDistanceJump", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(plugin, new object[] { 17092.89 });

            Assert.AreEqual(true, result);
        }

        [TestMethod]
        public void ShouldPersistFinalizedSession_IgnoresEffectivelyEmptySession()
        {
            object result = typeof(AffinityPlugin)
                .GetMethod("ShouldPersistFinalizedSession", BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, new object[] { 0.5, 0.5 });

            Assert.AreEqual(false, result);
        }

        [TestMethod]
        public void ShouldPersistFinalizedSession_IgnoresStationaryTimeOnlySession()
        {
            object result = typeof(AffinityPlugin)
                .GetMethod("ShouldPersistFinalizedSession", BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, new object[] { 0.0, 30.0 });

            Assert.AreEqual(false, result);
        }

        [TestMethod]
        public void ShouldPersistFinalizedSession_PersistsMeaningfulSession()
        {
            object result = typeof(AffinityPlugin)
                .GetMethod("ShouldPersistFinalizedSession", BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, new object[] { 1.5, 0.0 });

            Assert.AreEqual(true, result);
        }

        private static IAffinityGameProfile ResolveProfile(string gameName)
        {
            return AffinityGameProfileRegistry.CreateDefault().Resolve(gameName);
        }

        private static AffinityPlugin CreatePlugin(IAffinityGameProfile profile)
        {
            AffinityPlugin plugin = new AffinityPlugin();
            SetPrivateField(
                plugin,
                "_gameProfiles",
                new AffinityGameProfileRegistry(new[] { profile }));
            return plugin;
        }

        private static PluginManager CreatePluginManager(AffinityPlugin plugin)
        {
            PluginManager pluginManager =
                (PluginManager)FormatterServices.GetUninitializedObject(typeof(PluginManager));
            typeof(PluginManager)
                .GetField("GeneratedProperties", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .SetValue(pluginManager, new ConcurrentDictionary<string, PropertyEntry>());

            MethodInfo register = typeof(AffinityPlugin).GetMethod("RegisterProperties", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(register);
            register.Invoke(plugin, new object[] { pluginManager });
            return pluginManager;
        }

        private static TestStatusData CreateStatus(
            int completedLaps,
            double trackLengthMeters,
            double trackPositionMeters,
            double speedKmh)
        {
            TestStatusData status = new TestStatusData();
            SetProperty(status, "CarModel", "Test Car");
            SetProperty(status, "TrackName", "Test Track");
            SetProperty(status, "CompletedLaps", completedLaps);
            SetProperty(status, "TrackLength", trackLengthMeters);
            SetProperty(status, "TrackPositionMeters", trackPositionMeters);
            SetProperty(status, "TrackPositionPercent", trackPositionMeters / trackLengthMeters);
            SetProperty(status, "SpeedKmh", speedKmh);
            return status;
        }

        private static double UpdateRaceRoomDistance(
            AffinityPlugin plugin,
            IAffinityGameProfile profile,
            double trackLengthMeters,
            int completedLaps,
            double trackPositionMeters,
            string trackNameWithConfig)
        {
            TestStatusData status = CreateStatus(completedLaps, trackLengthMeters, trackPositionMeters, 100.0);
            SetProperty(status, "TrackName", trackNameWithConfig);
            return (double)typeof(AffinityPlugin)
                .GetMethod("UpdateStatefulDerivedAbsoluteSessionDistanceMeters", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(plugin, new object[] { profile, status, trackLengthMeters });
        }

        private static GameData CreateGameData(StatusDataBase status, Guid sessionId)
        {
            GameData data = new GameData();
            SetMemberValue(data, "GameRunning", true);
            SetMemberValue(data, "GameName", "Test Game");
            SetMemberValue(data, "SessionId", sessionId);
            SetMemberValue(data, "NewData", status);
            return data;
        }

        private static RaceRoomStatusData CreateRaceRoomStatus(int completedLaps, double trackPositionMeters, bool inGarage)
        {
            var status = new RaceRoomStatusData
            {
                RawData = new RaceRoomRawData { GamePlayerInGarage = inGarage ? 1 : 0 }
            };
            SetProperty(status, "CarModel", "Alpine A110 GT4+");
            SetProperty(status, "TrackName", "Silverstone Circuit - Stowe Circuit-Short");
            SetProperty(status, "CompletedLaps", completedLaps);
            SetProperty(status, "TrackLength", 2632.93);
            SetProperty(status, "TrackPositionMeters", trackPositionMeters);
            SetProperty(status, "TrackPositionPercent", trackPositionMeters / 2632.93);
            SetProperty(status, "SpeedKmh", inGarage ? 0.0 : 50.0);
            return status;
        }

        private static GameData CreateRaceRoomGameData(StatusDataBase status, Guid sessionId)
        {
            GameData data = new GameData();
            SetMemberValue(data, "GameRunning", true);
            SetMemberValue(data, "GameName", "RRRE");
            SetMemberValue(data, "SessionId", sessionId);
            SetMemberValue(data, "NewData", status);
            return data;
        }

        private static void UpdateRaceRoomChallengeDistance(
            AffinityPlugin plugin,
            PluginManager manager,
            Guid sessionId,
            int gameMode,
            double trackLength,
            double position,
            double simulationSeconds,
            int completedLaps = 0,
            int simulationTicks = 0)
        {
            RaceRoomStatusData status = CreateRaceRoomStatus(completedLaps, position, false);
            status.RawData = new RaceRoomRawData
            {
                GameMode = gameMode,
                Player = new RaceRoomPlayerData
                {
                    GameSimulationTime = simulationSeconds,
                    GameSimulationTicks = simulationTicks
                }
            };
            SetProperty(status, "TrackLength", trackLength);
            SetProperty(status, "TrackPositionPercent", position / trackLength);
            SetProperty(status, "SpeedKmh", 180.0);
            GameData data = CreateRaceRoomGameData(status, sessionId);
            plugin.DataUpdate(manager, ref data);
        }

        private static void SetMemberValue(object instance, string memberName, object value)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

            PropertyInfo property = instance.GetType().GetProperty(memberName, flags);
            if (property != null && property.SetMethod != null)
            {
                property.SetValue(instance, value);
                return;
            }

            FieldInfo field = instance.GetType().GetField(memberName, flags);
            Assert.IsNotNull(field, $"Expected {instance.GetType().Name} to expose writable member {memberName}.");
            field.SetValue(instance, value);
        }

        private static void SetPrivateField(object instance, string fieldName, object value)
        {
            FieldInfo field = instance.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(field, $"Expected {instance.GetType().Name} to expose field {fieldName}.");
            field.SetValue(instance, value);
        }

        private static T GetPrivateField<T>(object instance, string fieldName)
        {
            FieldInfo field = instance.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(field, $"Expected {instance.GetType().Name} to expose field {fieldName}.");
            return (T)field.GetValue(instance);
        }

        private static void SetProperty(StatusDataBase status, string propertyName, object value)
        {
            typeof(StatusDataBase)
                .GetProperty(propertyName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .SetValue(status, value);
        }

        private sealed class TestStatusData : StatusDataBase
        {
            public bool IsInGarage { get; set; }
            public bool IsSpectator { get; set; }

            public object RawData { get; set; }

            public override object GetRawDataObject()
            {
                return RawData;
            }
        }

        private sealed class RaceRoomStatusData : StatusDataBase
        {
            public object RawData { get; set; }

            public override object GetRawDataObject()
            {
                return RawData;
            }
        }

        private sealed class RaceRoomRawData
        {
            public int GamePlayerInGarage;
            public int GameMode;
            public RaceRoomPlayerData Player;
        }

        private sealed class RaceRoomPlayerData
        {
            public double GameSimulationTime;
            public int GameSimulationTicks;
        }

        private sealed class IgnoreLineWrapProfile : AffinityGameProfileBase
        {
            public IgnoreLineWrapProfile()
                : base("test", "Test", "test.jpg", "Test")
            {
            }

            public override bool ShouldIgnoreLowSpeedLineWrap(AffinityDistanceSampleContext context)
            {
                return true;
            }
        }

        private sealed class ResolveOnceProfile : IAffinityGameProfile
        {
            public string GetDebugTelemetry(StatusDataBase status) => string.Empty;
            public string ResolveCarModel(StatusDataBase status, string fallback) => fallback;
            public bool TryGetDistanceCounterMeters(StatusDataBase status, out double meters) { meters = 0.0; return false; }

            public string SettingsKey => "test";

            public string DisplayName => "Test";

            public string LogoFileName => "test.jpg";

            public bool IsSupported => true;

            public int MatchingResolveCalls { get; private set; }

            public int TrackDisplayCalls { get; private set; }

            public string LastRawTrackName { get; private set; }

            public AffinityDistanceMode DistanceMode => AffinityDistanceMode.StatefulDerived;

            public bool CapturesSessionStartTrackPosition => false;

            public bool UsesStationaryStartupAnchor => false;

            public bool AcceptsInitialPositionSnap => false;

            public bool UsesLapCounterDistanceFloor => false;

            public bool UsesDiagnosticSamples => false;

            public bool TryGetTelemetrySampleSequence(StatusDataBase status, out long sampleSequence)
            {
                sampleSequence = 0;
                return false;
            }

            public double UpdateTrackPositionDeltaMeters(
                StatusDataBase status,
                double normalizedDeltaMeters,
                ref AffinityTrackPositionSample previousSample)
            {
                return normalizedDeltaMeters;
            }

            public LapCounterDistanceFloorDecision GetLapCounterDistanceFloorDecision(
                AffinityDistanceSampleContext context)
            {
                return LapCounterDistanceFloorDecision.Apply;
            }

            public bool Matches(string gameName)
            {
                if (!string.Equals(AffinityGameName.Normalize(gameName), "testgame", StringComparison.Ordinal))
                {
                    return false;
                }

                MatchingResolveCalls++;
                return MatchingResolveCalls == 1;
            }

            public bool MatchesLogoName(string gameName)
            {
                return false;
            }

            public TelemetryDisposition EvaluateTelemetry(AffinityTelemetryContext context)
            {
                return TelemetryDisposition.Active;
            }

            public TrackDisplay ResolveTrackDisplay(
                string rawTrackNameWithConfig,
                AffinityTrackDisplayContext context)
            {
                TrackDisplayCalls++;
                LastRawTrackName = rawTrackNameWithConfig;
                return new TrackDisplay($"Profile display: {rawTrackNameWithConfig}");
            }

            public CircuitDisplayParts GetCircuitDisplayParts(string trackDisplayName)
            {
                return new CircuitDisplayParts
                {
                    CircuitNameDisplay = trackDisplayName ?? string.Empty,
                    CircuitLayoutDisplay = string.Empty
                };
            }

            public bool CanPromoteTrackContext(
                string previousTrackNameWithConfig,
                string updatedTrackNameWithConfig)
            {
                return false;
            }

            public bool ShouldIgnoreTransientReset(AffinityDistanceSampleContext context)
            {
                return false;
            }

            public bool ShouldIgnoreLowSpeedLineWrap(AffinityDistanceSampleContext context)
            {
                return false;
            }

            public bool ShouldIgnoreLapIncrement(AffinityDistanceSampleContext context)
            {
                return false;
            }

            public bool ShouldIgnorePlaceholderSessionStart(AffinityDistanceSampleContext context)
            {
                return false;
            }
        }

        private sealed class RecordingDistanceProfile : AffinityGameProfileBase
        {
            public RecordingDistanceProfile()
                : base("test", "Test", "test.jpg", "Test Game")
            {
            }

            public bool IgnoreTransientReset { get; set; }

            public bool IgnorePlaceholderSessionStart { get; set; }

            public bool UseThresholdLapIncrementDecision { get; set; }

            public bool UseIgnoredMarkerLapIncrementDecision { get; set; }

            public List<AffinityDistanceSampleContext> TransientResetContexts { get; } =
                new List<AffinityDistanceSampleContext>();

            public List<AffinityDistanceSampleContext> PlaceholderSessionStartContexts { get; } =
                new List<AffinityDistanceSampleContext>();

            public List<AffinityDistanceSampleContext> LapIncrementContexts { get; } =
                new List<AffinityDistanceSampleContext>();

            public List<bool> LapIncrementDecisions { get; } = new List<bool>();

            public override bool ShouldIgnoreTransientReset(AffinityDistanceSampleContext context)
            {
                TransientResetContexts.Add(context);
                return IgnoreTransientReset;
            }

            public override bool ShouldIgnorePlaceholderSessionStart(AffinityDistanceSampleContext context)
            {
                PlaceholderSessionStartContexts.Add(context);
                return IgnorePlaceholderSessionStart;
            }

            public override bool ShouldIgnoreLapIncrement(AffinityDistanceSampleContext context)
            {
                LapIncrementContexts.Add(context);
                bool isNearLine = context.Status.TrackPositionMeters <= 5.0 ||
                    context.Status.TrackPositionMeters >= context.TrackLengthMeters - 5.0;
                bool decision = (UseThresholdLapIncrementDecision &&
                        context.LapDelta > 0 &&
                        context.CompletedLaps > 0 &&
                        context.Status.SpeedKmh < 5.0 &&
                        isNearLine &&
                        context.LastObservedSessionMeters >= context.TrackLengthMeters) ||
                    (UseIgnoredMarkerLapIncrementDecision && context.LastIgnoredSessionMeters < 0.0);
                LapIncrementDecisions.Add(decision);
                return decision;
            }
        }
    }
}
