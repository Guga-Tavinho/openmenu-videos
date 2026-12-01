using System;
using System.Configuration;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Media;
using GDMENUCardManager.Core;

namespace GDMENUCardManager
{
    /// <summary>
    /// Translates every window as it loads: fixed labels are replaced once,
    /// and bound labels get a converter so text set from code is translated
    /// too. Cells of the games list are skipped, so game titles are never
    /// touched. Message boxes go through the MessageBox class below.
    /// </summary>
    public static class LocalizationHooks
    {
        public const string SettingKey = "Language";

        private static readonly DependencyProperty DoneProperty =
            DependencyProperty.RegisterAttached("LocDone", typeof(bool), typeof(LocalizationHooks));

        public static void Install()
        {
            Loc.SetLanguage(Loc.Resolve(ConfigurationManager.AppSettings[SettingKey]));
            if (!Loc.IsTranslating)
                return;
            // WPF only raises Loaded on elements that have their own handler, so a
            // class handler misses most of them. Instead each window is walked when it
            // first gets a size, and again (at most a few times a second) whenever its
            // layout changes, which picks up tabs, rows and panels created later.
            EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.SizeChangedEvent,
                new SizeChangedEventHandler((s, e) => Attach(s as Window)));
            EventManager.RegisterClassHandler(typeof(FrameworkElement), FrameworkElement.ToolTipOpeningEvent,
                new ToolTipEventHandler((s, e) => TranslateToolTip(s as FrameworkElement)));
            EventManager.RegisterClassHandler(typeof(FrameworkElement), FrameworkElement.ContextMenuOpeningEvent,
                new ContextMenuEventHandler((s, e) =>
                {
                    if (s is FrameworkElement fe && fe.ContextMenu != null)
                        Walk(fe.ContextMenu, false);
                }));
        }

        private static readonly DependencyProperty AttachedProperty =
            DependencyProperty.RegisterAttached("LocAttached", typeof(bool), typeof(LocalizationHooks));

        private static void Attach(Window window)
        {
            if (window == null || (bool)window.GetValue(AttachedProperty))
                return;
            window.SetValue(AttachedProperty, true);
            Walk(window, false);

            var pending = false;
            var last = DateTime.MinValue;
            window.LayoutUpdated += (s, e) =>
            {
                if (pending)
                    return;
                pending = true;
                var wait = TimeSpan.FromMilliseconds(250) - (DateTime.UtcNow - last);
                var timer = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Background)
                {
                    Interval = wait > TimeSpan.Zero ? wait : TimeSpan.FromMilliseconds(1)
                };
                timer.Tick += (_, __) =>
                {
                    timer.Stop();
                    pending = false;
                    last = DateTime.UtcNow;
                    Walk(window, false);
                };
                timer.Start();
            };
        }

        /// <summary>Translates d and everything under it; userData marks game titles, typed text and the like</summary>
        private static void Walk(DependencyObject d, bool userData)
        {
            if (d is ButtonBase)
                userData = false; // buttons inside the games list are still interface
            else if (d is DataGridCell || d is TextBox || d is TreeViewItem || (d is ListBoxItem && !(d is ComboBoxItem))
                     || (d is ComboBox cb && cb.ItemsSource != null))
                userData = true;

            if (!userData && d is FrameworkElement fe)
                Translate(fe);

            if (d is Visual || d is System.Windows.Media.Media3D.Visual3D)
            {
                int n = VisualTreeHelper.GetChildrenCount(d);
                for (int i = 0; i < n; i++)
                    Walk(VisualTreeHelper.GetChild(d, i), userData);
            }
            // Items of closed drop-downs and menus are not in the visual tree yet
            if (d is ItemsControl ic && ic.ItemsSource == null && !userData)
                foreach (var item in ic.Items)
                    if (item is DependencyObject child && !(child is Visual v && VisualTreeHelper.GetParent(v) != null))
                        Walk(child, false);
        }

        /// <summary>Saves the language for the next start</summary>
        public static void Save(string language)
        {
            var config = ConfigurationManager.OpenExeConfiguration(ConfigurationUserLevel.None);
            if (config.AppSettings.Settings[SettingKey] == null)
                config.AppSettings.Settings.Add(SettingKey, language);
            else
                config.AppSettings.Settings[SettingKey].Value = language;
            config.Save(ConfigurationSaveMode.Modified);
            ConfigurationManager.RefreshSection("appSettings");
        }

        private static void Translate(FrameworkElement element)
        {
            if (element == null || (bool)element.GetValue(DoneProperty))
                return;
            element.SetValue(DoneProperty, true);

            switch (element)
            {
                case Window w:
                    TranslateProperty(w, Window.TitleProperty);
                    break;
                case TextBlock tb:
                    if (tb.Inlines.Count > 1 || (tb.Inlines.Count == 1 && !(tb.Inlines.FirstInline is Run)))
                        TranslateInlines(tb.Inlines);
                    else
                        TranslateProperty(tb, TextBlock.TextProperty);
                    break;
                // Column headers are translated on the header controls (DataGridColumnHeader is a
                // ContentControl), not on the columns: the code finds columns by their English header
                case TextBox _:
                    return; // what the user types stays as typed
            }

            if (element is HeaderedContentControl hc)
                TranslateProperty(hc, HeaderedContentControl.HeaderProperty);
            if (element is HeaderedItemsControl hi)
                TranslateProperty(hi, HeaderedItemsControl.HeaderProperty);
            if (element is ContentControl cc && !(element is Window) && !(element is DataGridCell))
                TranslateProperty(cc, ContentControl.ContentProperty);
            TranslateToolTip(element);
        }

        private static void TranslateToolTip(FrameworkElement element)
        {
            if (element == null || IsUserData(element))
                return;
            if (element.ToolTip is string)
                TranslateProperty(element, FrameworkElement.ToolTipProperty);
            else if (element.ToolTip is ToolTip tt && tt.Content is string)
                TranslateProperty(tt, ContentControl.ContentProperty);
        }

        private static void TranslateInlines(InlineCollection inlines)
        {
            // Changing a Run's text edits the collection, so work on a copy
            foreach (var inline in System.Linq.Enumerable.ToList(inlines))
            {
                if (inline is Run run)
                {
                    if (BindingOperations.GetBindingExpression(run, Run.TextProperty) == null)
                        run.Text = Loc.T(run.Text);
                }
                else if (inline is Span span)
                {
                    TranslateInlines(span.Inlines);
                }
            }
        }

        /// <summary>Fixed string: replace it. Single binding: translate whatever it produces.</summary>
        private static void TranslateProperty(DependencyObject target, DependencyProperty property)
        {
            var expression = BindingOperations.GetBindingExpression(target, property);
            if (expression != null)
            {
                var b = expression.ParentBinding;
                if (b.Converter is TranslateConverter || b.Mode == BindingMode.TwoWay || b.Mode == BindingMode.OneWayToSource)
                    return;
                var copy = new Binding
                {
                    Path = b.Path,
                    Mode = BindingMode.OneWay,
                    Converter = new TranslateConverter(b.Converter, b.ConverterParameter, b.ConverterCulture),
                    StringFormat = b.StringFormat == null ? null : Loc.T(b.StringFormat),
                    FallbackValue = b.FallbackValue,
                    TargetNullValue = b.TargetNullValue,
                    XPath = b.XPath,
                };
                if (b.ElementName != null) copy.ElementName = b.ElementName;
                else if (b.RelativeSource != null) copy.RelativeSource = b.RelativeSource;
                else if (b.Source != null) copy.Source = b.Source;
                BindingOperations.SetBinding(target, property, copy);
                return;
            }
            if (BindingOperations.IsDataBound(target, property))
                return; // MultiBinding/PriorityBinding: leave alone
            if (target.GetValue(property) is string s)
            {
                var t = Loc.T(s);
                if (!ReferenceEquals(t, s) && t != s)
                    target.SetCurrentValue(property, t);
            }
        }

        /// <summary>Game titles, file names and anything else typed by the user</summary>
        private static bool IsUserData(DependencyObject element)
        {
            for (var d = element; d != null; d = VisualTreeHelper.GetParent(d) ?? LogicalTreeHelper.GetParent(d))
            {
                // Buttons inside the list ("Assign", "Manage"...) are interface, not data
                if (d is ButtonBase)
                    return false;
                if (d is DataGridCell || d is TextBox || d is TreeViewItem || (d is ListBoxItem && !(d is ComboBoxItem)))
                    return true;
                if (d is ComboBox cb && cb.ItemsSource != null)
                    return true;
                if (d is Window)
                    break;
                if (!(d is Visual) && !(d is System.Windows.Media.Media3D.Visual3D))
                    break;
            }
            return false;
        }

        private sealed class TranslateConverter : IValueConverter
        {
            private readonly IValueConverter inner;
            private readonly object parameter;
            private readonly CultureInfo culture;

            public TranslateConverter(IValueConverter inner, object parameter, CultureInfo culture)
            {
                this.inner = inner;
                this.parameter = parameter;
                this.culture = culture;
            }

            public object Convert(object value, Type targetType, object p, CultureInfo c)
            {
                if (inner != null)
                    value = inner.Convert(value, targetType, parameter, culture ?? c);
                return value is string s ? Loc.T(s) : value;
            }

            public object ConvertBack(object value, Type targetType, object p, CultureInfo c) => Binding.DoNothing;
        }
    }

    /// <summary>
    /// Shadows System.Windows.MessageBox for every window in this namespace,
    /// so all existing MessageBox.Show calls come out translated.
    /// </summary>
    public static class MessageBox
    {
        private static string T(string s) => Loc.T(s);

        public static MessageBoxResult Show(string text) =>
            System.Windows.MessageBox.Show(T(text));
        public static MessageBoxResult Show(string text, string caption) =>
            System.Windows.MessageBox.Show(T(text), T(caption));
        public static MessageBoxResult Show(string text, string caption, MessageBoxButton button) =>
            System.Windows.MessageBox.Show(T(text), T(caption), button);
        public static MessageBoxResult Show(string text, string caption, MessageBoxButton button, MessageBoxImage icon) =>
            System.Windows.MessageBox.Show(T(text), T(caption), button, icon);
        public static MessageBoxResult Show(string text, string caption, MessageBoxButton button, MessageBoxImage icon, MessageBoxResult defaultResult) =>
            System.Windows.MessageBox.Show(T(text), T(caption), button, icon, defaultResult);
        public static MessageBoxResult Show(Window owner, string text) =>
            System.Windows.MessageBox.Show(owner, T(text));
        public static MessageBoxResult Show(Window owner, string text, string caption) =>
            System.Windows.MessageBox.Show(owner, T(text), T(caption));
        public static MessageBoxResult Show(Window owner, string text, string caption, MessageBoxButton button) =>
            System.Windows.MessageBox.Show(owner, T(text), T(caption), button);
        public static MessageBoxResult Show(Window owner, string text, string caption, MessageBoxButton button, MessageBoxImage icon) =>
            System.Windows.MessageBox.Show(owner, T(text), T(caption), button, icon);
        public static MessageBoxResult Show(Window owner, string text, string caption, MessageBoxButton button, MessageBoxImage icon, MessageBoxResult defaultResult) =>
            System.Windows.MessageBox.Show(owner, T(text), T(caption), button, icon, defaultResult);
    }
}
