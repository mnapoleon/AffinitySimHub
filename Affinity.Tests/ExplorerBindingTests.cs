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
        public void Explorer_BoundsLongListsAndResetsAnEmptyPeriod()
        {
            ExceptionDispatchInfo failure = null;
            var thread = new Thread(() =>
            {
                try
                {
                    VerifyExplorerBindings();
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
            plugin.SelectedTopLevelTab = tab;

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
