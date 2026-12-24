using System;
using System.ComponentModel;
using System.Globalization;
using System.Windows.Data;
using System.Windows;
using System.Windows.Controls;

namespace Affinity
{
    // Leave room for the all-time rankings and scrollable explorer when the host is short.
    public sealed class GameTabHeightConverter : IMultiValueConverter
    {
        public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture) =>
            values[0] is AffinityGamesTab && values[1] is double height
                ? Math.Max(770, height)
                : double.PositiveInfinity;

        public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) =>
            throw new NotSupportedException();
    }

    public partial class AffinitySimHub : UserControl
    {
        private readonly AffinityPlugin _plugin;

        public AffinitySimHub(AffinityPlugin plugin)
        {
            _plugin = plugin;
            InitializeComponent();
            Resources.MergedDictionaries.Add(AffinityPalette.CreateResources(plugin.UseClassicTheme));
            PropertyChangedEventManager.AddHandler(plugin, ThemeChanged, nameof(AffinityPlugin.UseClassicTheme));
        }

        private void ThemeChanged(object sender, PropertyChangedEventArgs args)
        {
            Resources.MergedDictionaries[0] = AffinityPalette.CreateResources(_plugin.UseClassicTheme);
        }

        private void SaveButton_Click(object sender, RoutedEventArgs e)
        {
            _plugin.SaveSettings();
        }

        private void RefreshButton_Click(object sender, RoutedEventArgs e)
        {
            _plugin.RefreshDistanceSummaries();
        }

        private void ResetButton_Click(object sender, RoutedEventArgs e)
        {
            _plugin.ResetSettings();
        }

        private void ClearFilterButton_Click(object sender, RoutedEventArgs e)
        {
            _plugin.ClearSelectedGameTabFilter();
        }

        private void GameTabFilterSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            // One-way binding keeps initialization, refresh and Reset from requesting history.
            var combo = (ComboBox)sender;
            if (!combo.IsLoaded || !(combo.DataContext is GameDistanceTab tab) ||
                !ReferenceEquals(tab, _plugin.SelectedGameTab) ||
                e.AddedItems.Count != 1 || !(e.AddedItems[0] is GameTabFilterOption period) ||
                period.Key == tab.SelectedTimePeriodFilterKey)
                return;

            // Some WPF hosts still expose the previous SelectedValue during SelectionChanged.
            tab.SelectedTimePeriodFilterKey = period.Key;
            _plugin.ApplySelectedGameTabTimeFilter();
        }

        private void ExplorerSelectionChanged(object sender, RoutedEventArgs e)
        {
            var browser = (ListBox)sender;
            if (browser.IsLoaded && browser.SelectedItem != null)
                browser.ScrollIntoView(browser.SelectedItem);
        }

        private void OverviewPeriodChanged(object sender, SelectionChangedEventArgs e)
        {
            var combo = (ComboBox)sender;
            if (combo.IsLoaded && combo.DataContext is AffinityOverviewTab overview &&
                combo.SelectedItem is GameTabFilterOption period && period.Key != overview.PeriodKey)
                _plugin.ApplyOverviewPeriod(period.Key);
        }
    }
}
