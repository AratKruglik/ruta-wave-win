using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using RutaWave.App.Components;
using RutaWave.App.Theme;
using RutaWave.Music.Catalog;
using RutaWave.Presentation.Components;
using RutaWave.Presentation.Localization;

namespace RutaWave.App.Entity;

/// <summary>Songs offered for an own playlist, each with a button that adds it. They have a selection of their own.</summary>
internal sealed partial class SuggestionsView : StackPanel
{
    public SuggestionsView(Shelf shelf, IItemHost host, SelectionScope scope, Action<Track> onAdd)
    {
        Spacing = AppResources.Get<double>("Space16");
        TextBlock heading = new() { Text = host.Strings.GetString(StringKeys.Suggestions), Style = AppResources.Style("ShelfTitleTextStyle") };
        AutomationProperties.SetHeadingLevel(heading, AutomationHeadingLevel.Level2);
        Children.Add(heading);

        StackPanel rows = new();
        Dictionary<string, TrackRow> byKey = [];
        TrackListControls tracks = new(host, scope, byKey.GetValueOrDefault);
        tracks.Selection.Show([.. shelf.Items.OfType<MusicItem.TrackItem>().Select(item => item.Value)]);
        tracks.Listen(this, isPage: false);
        Children.Add(tracks.Bar);
        foreach ((string key, Track song) in tracks.Selection.Keys.Zip(tracks.Selection.Songs))
        {
            TrackRow row = byKey[key] = new TrackRow();
            row.Show(song, new TrackRowOptions(TrackRowDensity.Detailed, List: tracks.Selection, Key: key), host);
            Button add = new() { Content = host.Strings.GetString(StringKeys.Add), Style = AppResources.Style("PillButtonStyle") };
            AutomationProperties.SetName(add, host.Strings.Format(StringKeys.AddValue, song.Title));
            add.Click += (_, _) => onAdd(song);
            Grid line = new() { ColumnSpacing = AppResources.Get<double>("Space12") };
            line.ColumnDefinitions.Add(new ColumnDefinition());
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(add, 1);
            line.Children.Add(row);
            line.Children.Add(add);
            rows.Children.Add(line);
        }

        Children.Add(rows);
    }
}
