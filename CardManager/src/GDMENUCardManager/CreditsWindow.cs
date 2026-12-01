using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using GDMENUCardManager.Core;

namespace GDMENUCardManager
{
    /// <summary>
    /// Credits of this edition (openMenu with videos) and of the projects it
    /// builds on, with links to the author's channels.
    /// </summary>
    public class CreditsWindow : Window
    {
        private static readonly (string Label, string Url)[] AuthorLinks =
        {
            ("GitHub", "https://github.com/Guga-Tavinho"),
            ("YouTube", "https://www.youtube.com/@tavinho-games"),
            ("Instagram", "https://www.instagram.com/tavinho.games"),
        };

        private static readonly (string Name, string Role, string Url)[] BasedOn =
        {
            ("openMenu", "mrneo240 (Hayden Kowalchuk)", "https://github.com/mrneo240/openMenu"),
            ("openMenu Virtual Folder Bundle", "Derek Pascarella, ateam", "https://github.com/DerekPascarella/openMenu-Virtual-Folder-Bundle"),
            ("GD MENU Card Manager", "sonik-br", "https://github.com/sonik-br/GDMENUCardManager"),
        };

        public CreditsWindow()
        {
            Title = Loc.T("Credits");
            SizeToContent = SizeToContent.WidthAndHeight;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            ShowInTaskbar = false;

            var root = new StackPanel { Margin = new Thickness(24, 20, 24, 16), MinWidth = 360 };

            root.Children.Add(new TextBlock
            {
                Text = "Tavinho Games",
                FontSize = 22,
                FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Center,
            });
            root.Children.Add(new TextBlock
            {
                Text = Loc.T("Game videos, screensaver and Brazilian Portuguese translation"),
                Margin = new Thickness(0, 4, 0, 12),
                HorizontalAlignment = HorizontalAlignment.Center,
                Foreground = Brushes.DimGray,
            });

            var links = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            foreach (var (label, url) in AuthorLinks)
            {
                var button = new Button
                {
                    Content = label,
                    Padding = new Thickness(14, 4, 14, 4),
                    Margin = new Thickness(4, 0, 4, 0),
                    ToolTip = url,
                };
                button.Click += (_, _) => Open(url);
                links.Children.Add(button);
            }
            root.Children.Add(links);

            root.Children.Add(new Separator { Margin = new Thickness(0, 18, 0, 10) });
            root.Children.Add(new TextBlock
            {
                Text = Loc.T("Based on"),
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 0, 0, 6),
            });
            foreach (var (name, role, url) in BasedOn)
            {
                var link = new Hyperlink(new Run(name)) { NavigateUri = new Uri(url), ToolTip = url };
                link.RequestNavigate += (_, e) => { Open(e.Uri.AbsoluteUri); e.Handled = true; };
                var line = new TextBlock { Margin = new Thickness(0, 2, 0, 2) };
                line.Inlines.Add(link);
                line.Inlines.Add(new Run(" - " + role) { Foreground = Brushes.DimGray });
                root.Children.Add(line);
            }

            var close = new Button
            {
                Content = Loc.T("Close"),
                IsCancel = true,
                IsDefault = true,
                MinWidth = 90,
                Padding = new Thickness(10, 3, 10, 3),
                Margin = new Thickness(0, 18, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Right,
            };
            close.Click += (_, _) => Close();
            root.Children.Add(close);

            Content = root;
        }

        private static void Open(string url)
        {
            try
            {
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show(ex.Message, Loc.T("Credits"), MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
    }
}
