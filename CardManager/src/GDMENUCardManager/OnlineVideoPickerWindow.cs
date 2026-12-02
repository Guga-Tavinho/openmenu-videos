using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ByteSizeLib;
using GDMENUCardManager.Core;
using GDMENUCardManager.Core.Video;

namespace GDMENUCardManager
{
    /// <summary>
    /// Picks one video from the online repository for a game. Opens with the
    /// closest titles already listed (best one selected) and a search box for
    /// anything the automatic match got wrong.
    /// </summary>
    public class OnlineVideoPickerWindow : Window
    {
        private readonly IReadOnlyList<RemoteVideo> _videos;
        private readonly string _gameName, _region, _disc;
        private readonly TextBox _search;
        private readonly ListBox _list;
        private readonly TextBlock _count;
        private readonly Button _ok;

        public RemoteVideo SelectedVideo { get; private set; }

        private sealed class Row
        {
            public RemoteVideo Video { get; init; }
            public string Text { get; init; }
            public override string ToString() => Text;
        }

        public OnlineVideoPickerWindow(IReadOnlyList<RemoteVideo> videos, string gameName, string region, string disc)
        {
            _videos = videos;
            _gameName = gameName;
            _region = region;
            _disc = disc;

            Title = Loc.T("Search Online Video");
            Width = 620;
            Height = 520;
            MinWidth = 420;
            MinHeight = 320;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            ShowInTaskbar = false;

            var root = new DockPanel { Margin = new Thickness(12) };

            var header = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
            DockPanel.SetDock(header, Dock.Top);
            header.Children.Add(new TextBlock
            {
                Text = Loc.T("Videos from {0}", OnlineVideoCatalog.Repo),
                Foreground = Brushes.DimGray,
                Margin = new Thickness(0, 0, 0, 6),
            });
            var searchRow = new DockPanel();
            var searchLabel = new TextBlock { Text = Loc.T("Search:"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
            DockPanel.SetDock(searchLabel, Dock.Left);
            searchRow.Children.Add(searchLabel);
            _search = new TextBox { Text = gameName ?? string.Empty, Padding = new Thickness(3) };
            _search.TextChanged += (_, _) => Refresh();
            searchRow.Children.Add(_search);
            header.Children.Add(searchRow);
            root.Children.Add(header);

            var buttons = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
            DockPanel.SetDock(buttons, Dock.Bottom);
            _count = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Foreground = Brushes.DimGray };
            DockPanel.SetDock(_count, Dock.Left);
            buttons.Children.Add(_count);
            var right = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            _ok = new Button { Content = Loc.T("Download and Convert"), Padding = new Thickness(12, 4, 12, 4), IsDefault = true, IsEnabled = false };
            _ok.Click += (_, _) => Accept();
            var cancel = new Button { Content = Loc.T("Cancel"), Padding = new Thickness(12, 4, 12, 4), Margin = new Thickness(8, 0, 0, 0), IsCancel = true };
            right.Children.Add(_ok);
            right.Children.Add(cancel);
            buttons.Children.Add(right);
            root.Children.Add(buttons);

            _list = new ListBox();
            _list.SelectionChanged += (_, _) => _ok.IsEnabled = _list.SelectedItem != null;
            _list.MouseDoubleClick += (_, e) => { if (_list.SelectedItem != null) Accept(); };
            root.Children.Add(_list);

            Content = root;
            Loaded += (_, _) => { Refresh(); _search.Focus(); _search.SelectAll(); };
        }

        private void Refresh()
        {
            var text = _search.Text;
            List<Row> rows;
            if (string.Equals(text?.Trim(), _gameName?.Trim(), StringComparison.Ordinal))
            {
                // the game's own name: closest titles, best first
                rows = OnlineVideoCatalog.FindMatches(_videos, text, _region, _disc)
                    .Select(m => new Row { Video = m.Video, Text = Describe(m.Video, m.Score) })
                    .ToList();
            }
            else
            {
                var found = OnlineVideoCatalog.Search(_videos, text);
                rows = found.Take(300).Select(v => new Row { Video = v, Text = Describe(v, null) }).ToList();
            }
            _list.ItemsSource = rows;
            _count.Text = rows.Count == 0 ? Loc.T("Nothing found. Try fewer words.") : Loc.T("{0} video(s)", rows.Count);
            if (rows.Count > 0)
                _list.SelectedIndex = 0;
        }

        private static string Describe(RemoteVideo v, double? score)
        {
            var size = v.Size > 0 ? "  (" + ByteSize.FromBytes(v.Size).ToString("0.#") + ")" : string.Empty;
            var sure = score.HasValue && score.Value >= OnlineVideoCatalog.AutoMatchScore ? "★ " : string.Empty;
            return sure + v.Title + size;
        }

        private void Accept()
        {
            if (_list.SelectedItem is Row row)
            {
                SelectedVideo = row.Video;
                DialogResult = true;
            }
        }
    }
}
