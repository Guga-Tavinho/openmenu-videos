using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using GDMENUCardManager.Core;
using GDMENUCardManager.Core.Video;

namespace GDMENUCardManager
{
    /// <summary>
    /// Finds a video in the online repository for every game on the card that
    /// has none, lets the user review the matches, then downloads and converts
    /// the chosen ones in one go.
    /// </summary>
    public class OnlineVideosBatchWindow : Window
    {
        private readonly Manager _manager;
        private readonly ObservableCollection<Row> _rows = new ObservableCollection<Row>();
        private IReadOnlyList<RemoteVideo> _videos;

        private readonly DataGrid _grid;
        private readonly TextBlock _status;
        private readonly ProgressBar _progress;
        private readonly ComboBox _length;
        private readonly Button _start, _close;
        private CancellationTokenSource _cancel;
        private bool _running;

        public int Converted { get; private set; }

        public sealed class Row : INotifyPropertyChanged
        {
            private bool _use;
            private RemoteVideo _video;
            private double _score;
            private string _result = string.Empty;

            public GdItem Item { get; init; }
            public string Serial { get; init; }
            public string Game => Item.Name;

            public bool Use { get => _use; set { _use = value; Changed(); } }
            public RemoteVideo Video { get => _video; set { _video = value; Changed(); Changed(nameof(VideoText)); } }
            public double Score { get => _score; set { _score = value; Changed(); Changed(nameof(Match)); } }
            public string Result { get => _result; set { _result = value; Changed(); } }

            public string VideoText => _video?.Title ?? Loc.T("(none, double-click to choose)");
            public string Match => _video == null ? string.Empty
                : _score >= OnlineVideoCatalog.AutoMatchScore ? Loc.T("good") : Loc.T("check");

            public event PropertyChangedEventHandler PropertyChanged;
            private void Changed([CallerMemberName] string name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }

        public OnlineVideosBatchWindow(Manager manager)
        {
            _manager = manager;
            Title = Loc.T("Online Videos");
            Width = 900;
            Height = 600;
            MinWidth = 600;
            MinHeight = 380;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            ShowInTaskbar = false;

            var root = new DockPanel { Margin = new Thickness(12) };

            var intro = new TextBlock
            {
                Text = Loc.T("Finds a video in {0} for each game that has none. Check the list: untick what you don't want and double-click a game to pick another video.", OnlineVideoCatalog.Repo),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 8),
            };
            DockPanel.SetDock(intro, Dock.Top);
            root.Children.Add(intro);

            var bottom = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
            DockPanel.SetDock(bottom, Dock.Bottom);
            _status = new TextBlock { Margin = new Thickness(0, 0, 0, 4), TextWrapping = TextWrapping.Wrap };
            _progress = new ProgressBar { Height = 14, Maximum = 1 };
            bottom.Children.Add(_status);
            bottom.Children.Add(_progress);

            var buttons = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
            var lengthPanel = new StackPanel { Orientation = Orientation.Horizontal };
            lengthPanel.Children.Add(new TextBlock { Text = Loc.T("Length:"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
            _length = new ComboBox { ItemsSource = new[] { 15, 20, 30 }, SelectedItem = 30, Width = 70, ItemStringFormat = "{0} s" };
            lengthPanel.Children.Add(_length);
            var all = new Button { Content = Loc.T("Select all"), Padding = new Thickness(10, 3, 10, 3), Margin = new Thickness(16, 0, 0, 0) };
            all.Click += (_, _) => { foreach (var r in _rows.Where(r => r.Video != null)) r.Use = true; UpdateStart(); };
            var none = new Button { Content = Loc.T("Select none"), Padding = new Thickness(10, 3, 10, 3), Margin = new Thickness(6, 0, 0, 0) };
            none.Click += (_, _) => { foreach (var r in _rows) r.Use = false; UpdateStart(); };
            lengthPanel.Children.Add(all);
            lengthPanel.Children.Add(none);
            DockPanel.SetDock(lengthPanel, Dock.Left);
            buttons.Children.Add(lengthPanel);

            var right = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            _start = new Button { Content = Loc.T("Download and Convert"), Padding = new Thickness(12, 4, 12, 4), IsEnabled = false };
            _start.Click += async (_, _) => await RunAsync();
            _close = new Button { Content = Loc.T("Close"), Padding = new Thickness(12, 4, 12, 4), Margin = new Thickness(8, 0, 0, 0) };
            _close.Click += (_, _) => { if (_running) _cancel?.Cancel(); else Close(); };
            right.Children.Add(_start);
            right.Children.Add(_close);
            buttons.Children.Add(right);
            bottom.Children.Add(buttons);
            root.Children.Add(bottom);

            _grid = new DataGrid
            {
                ItemsSource = _rows,
                AutoGenerateColumns = false,
                CanUserAddRows = false,
                CanUserDeleteRows = false,
                HeadersVisibility = DataGridHeadersVisibility.Column,
                SelectionMode = DataGridSelectionMode.Single,
                GridLinesVisibility = DataGridGridLinesVisibility.None,
            };
            // a plain CheckBox in the cell toggles with one click (a DataGridCheckBoxColumn needs two)
            var check = new FrameworkElementFactory(typeof(CheckBox));
            check.SetBinding(CheckBox.IsCheckedProperty,
                new Binding(nameof(Row.Use)) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
            check.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
            check.AddHandler(CheckBox.ClickEvent, new RoutedEventHandler((_, _) => UpdateStart()));
            _grid.Columns.Add(new DataGridTemplateColumn
            {
                Header = Loc.T("Use"),
                CellTemplate = new DataTemplate { VisualTree = check },
                Width = 45,
            });
            _grid.Columns.Add(new DataGridTextColumn { Header = Loc.T("Game"), Binding = new Binding(nameof(Row.Game)), IsReadOnly = true, Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
            _grid.Columns.Add(new DataGridTextColumn { Header = Loc.T("Video found"), Binding = new Binding(nameof(Row.VideoText)), IsReadOnly = true, Width = new DataGridLength(1.4, DataGridLengthUnitType.Star) });
            _grid.Columns.Add(new DataGridTextColumn { Header = Loc.T("Match"), Binding = new Binding(nameof(Row.Match)), IsReadOnly = true, Width = 95 });
            _grid.Columns.Add(new DataGridTextColumn { Header = Loc.T("Result"), Binding = new Binding(nameof(Row.Result)), IsReadOnly = true, Width = 150 });
            _grid.MouseDoubleClick += (_, _) => PickFor(_grid.SelectedItem as Row);
            _grid.CurrentCellChanged += (_, _) => UpdateStart();
            root.Children.Add(_grid);

            Content = root;
            Loaded += async (_, _) => await LoadAsync();
            Closing += (_, e) =>
            {
                if (_running)
                {
                    e.Cancel = true;
                    _cancel?.Cancel();
                }
            };
        }

        private async Task LoadAsync()
        {
            _status.Text = Loc.T("Reading the online video list...");
            _progress.IsIndeterminate = true;
            try
            {
                _videos = await OnlineVideoCatalog.GetVideosAsync();
            }
            catch (Exception ex)
            {
                _progress.IsIndeterminate = false;
                _status.Text = Loc.T("Could not read the online video list:") + " " + ex.Message;
                return;
            }
            _progress.IsIndeterminate = false;

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in _manager.ItemList)
            {
                var serial = BoxDatManager.NormalizeSerial(item.ProductNumber);
                if (item.IsMenuItem || string.IsNullOrEmpty(serial) || string.IsNullOrWhiteSpace(item.Name) || !seen.Add(serial))
                    continue;
                if (_manager.Videos.HasVideo(serial))
                    continue;
                var best = OnlineVideoCatalog.FindMatches(_videos, item.Name, item.Region, item.Disc, 1).FirstOrDefault();
                _rows.Add(new Row
                {
                    Item = item,
                    Serial = serial,
                    Video = best?.Video,
                    Score = best?.Score ?? 0,
                    Use = best != null && best.Score >= OnlineVideoCatalog.AutoMatchScore,
                });
            }

            int good = _rows.Count(r => r.Use);
            _status.Text = _rows.Count == 0
                ? Loc.T("Every game on the list already has a video.")
                : Loc.T("{0} game(s) without a video. {1} with a good match are ticked.", _rows.Count, good);
            UpdateStart();
        }

        private void PickFor(Row row)
        {
            if (row == null || _running || _videos == null)
                return;
            var picker = new OnlineVideoPickerWindow(_videos, row.Item.Name, row.Item.Region, row.Item.Disc) { Owner = this };
            if (picker.ShowDialog() == true && picker.SelectedVideo != null)
            {
                row.Video = picker.SelectedVideo;
                row.Score = 1;
                row.Use = true;
                UpdateStart();
            }
        }

        private void UpdateStart()
        {
            int n = _rows.Count(r => r.Use && r.Video != null);
            _start.Content = n > 0 ? Loc.T("Download and Convert ({0})", n) : Loc.T("Download and Convert");
            _start.IsEnabled = n > 0 && !_running;
        }

        private async Task RunAsync()
        {
            if (!OmvEncoder.IsFfmpegAvailable())
            {
                MessageBox.Show(this, "Converting videos needs ffmpeg.", Title, MessageBoxButton.OK, MessageBoxImage.None);
                return;
            }
            var todo = _rows.Where(r => r.Use && r.Video != null).ToList();
            if (todo.Count == 0)
                return;

            _running = true;
            _cancel = new CancellationTokenSource();
            _grid.IsHitTestVisible = false;
            _start.IsEnabled = false;
            _length.IsEnabled = false;
            _close.Content = Loc.T("Stop");
            int seconds = _length.SelectedItem is int s ? s : 30;
            int failed = 0;

            try
            {
                Directory.CreateDirectory(_manager.Videos.Folder);
                for (int i = 0; i < todo.Count; i++)
                {
                    var row = todo[i];
                    if (_cancel.IsCancellationRequested)
                        break;
                    _grid.ScrollIntoView(row);
                    double baseValue = (double)i / todo.Count;
                    try
                    {
                        row.Result = Loc.T("downloading...");
                        _status.Text = Loc.T("{0} of {1}: downloading {2}", i + 1, todo.Count, row.Video.FileName);
                        var dl = new Progress<double>(p => _progress.Value = baseValue + p * 0.3 / todo.Count);
                        var file = await OnlineVideoCatalog.DownloadAsync(row.Video, dl, _cancel.Token);

                        row.Result = Loc.T("converting...");
                        _status.Text = Loc.T("{0} of {1}: converting {2}", i + 1, todo.Count, row.Game);
                        var conv = new Progress<double>(p => _progress.Value = baseValue + (0.3 + p * 0.7) / todo.Count);
                        await OmvEncoder.EncodeAsync(file, _manager.Videos.ClipPath(row.Serial), new OmvOptions { MaxSeconds = seconds }, conv, _cancel.Token);
                        row.Result = "✓";
                        row.Use = false;
                        Converted++;
                    }
                    catch (OperationCanceledException)
                    {
                        row.Result = Loc.T("stopped");
                        break;
                    }
                    catch (Exception ex)
                    {
                        row.Result = ex.Message;
                        failed++;
                    }
                }

                if (Converted > 0)
                {
                    _status.Text = Loc.T("Updating VIDEO.DAT...");
                    _progress.IsIndeterminate = true;
                    await Task.Run(() => _manager.RebuildVideoDat());
                    _progress.IsIndeterminate = false;
                }
                _progress.Value = 1;
                _status.Text = Loc.T("{0} video(s) converted, {1} failed.", Converted, failed) +
                               (Converted > 0 ? " " + Loc.T("Click \"Save Changes\" in the main window to send them to the SD card.") : string.Empty);
            }
            finally
            {
                _running = false;
                _grid.IsHitTestVisible = true;
                _length.IsEnabled = true;
                _close.Content = Loc.T("Close");
                UpdateStart();
            }
        }
    }
}
