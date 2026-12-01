using System.Collections.Generic;
using System.Configuration;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using GDMENUCardManager.Core;
using MsBox.Avalonia.Base;
using MsBox.Avalonia.Dto;
using MsBox.Avalonia.Enums;

namespace GDMENUCardManager
{
    /// <summary>
    /// Translates every window as it loads, and keeps translating text that
    /// bindings change later. Cells of the games list and anything the user
    /// types are skipped. Message boxes go through MessageBoxManager below.
    /// </summary>
    public static class LocalizationHooks
    {
        public const string SettingKey = "Language";

        private static readonly AttachedProperty<bool> DoneProperty =
            AvaloniaProperty.RegisterAttached<Control, bool>("LocDone", typeof(LocalizationHooks));

        public static void Install()
        {
            Loc.SetLanguage(Loc.Resolve(ConfigurationManager.AppSettings[SettingKey]));
            if (!Loc.IsTranslating)
                return;
            Control.LoadedEvent.AddClassHandler<Control>((c, _) => Translate(c), RoutingStrategies.Direct);
        }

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

        private static readonly HashSet<AvaloniaProperty> Watched = new HashSet<AvaloniaProperty>
        {
            Window.TitleProperty, TextBlock.TextProperty, ContentControl.ContentProperty,
            HeaderedContentControl.HeaderProperty, HeaderedItemsControl.HeaderProperty, ToolTip.TipProperty,
        };

        private static void Translate(Control c)
        {
            if (c.GetValue(DoneProperty) || IsUserData(c) || c is TextBox)
                return;
            c.SetValue(DoneProperty, true);

            if (c is TextBlock tb && tb.Inlines != null && tb.Inlines.Count > 0)
            {
                foreach (var inline in tb.Inlines)
                    if (inline is Run run && run.Text != null)
                        run.Text = Loc.T(run.Text);
            }
            // Column headers are translated on the header controls (ContentControls), not on the
            // columns: the code finds columns by their English header

            foreach (var property in Watched)
                Apply(c, property);

            // Text set later by bindings or code
            c.PropertyChanged += (s, e) =>
            {
                if (Watched.Contains(e.Property))
                    Apply(c, e.Property);
            };
        }

        private static void Apply(Control c, AvaloniaProperty property)
        {
            if (!property.OwnerType.IsAssignableFrom(c.GetType()) && property != ToolTip.TipProperty)
                return;
            if (property == ContentControl.ContentProperty && c is DataGridCell)
                return;
            if (c.GetValue(property) is string s)
            {
                var t = Loc.T(s);
                if (t != s)
                    c.SetCurrentValue(property, t);
            }
        }

        private static bool IsUserData(Control c)
        {
            for (Visual v = c; v != null; v = v.GetVisualParent() ?? (v as ILogical)?.LogicalParent as Visual)
            {
                if (v is Button || v is ToggleButton)
                    return false;
                if (v is DataGridCell || v is TextBox || v is TreeViewItem || (v is ListBoxItem && !(v is ComboBoxItem)))
                    return true;
                if (v is ComboBox cb && cb.ItemsSource != null)
                    return true;
                if (v is Window)
                    break;
            }
            return false;
        }
    }

    /// <summary>
    /// Shadows MsBox.Avalonia.MessageBoxManager for this namespace so every
    /// message box comes out translated. Custom button names stay in English
    /// because the code compares the clicked name.
    /// </summary>
    public static class MessageBoxManager
    {
        public static IMsBox<ButtonResult> GetMessageBoxStandard(string title, string text,
            ButtonEnum @enum = ButtonEnum.Ok, Icon icon = Icon.None,
            WindowStartupLocation windowStartupLocation = WindowStartupLocation.CenterScreen) =>
            MsBox.Avalonia.MessageBoxManager.GetMessageBoxStandard(Loc.T(title), Loc.T(text), @enum, icon, windowStartupLocation);

        public static IMsBox<ButtonResult> GetMessageBoxStandard(MessageBoxStandardParams p)
        {
            p.ContentTitle = Loc.T(p.ContentTitle);
            p.ContentHeader = Loc.T(p.ContentHeader);
            p.ContentMessage = Loc.T(p.ContentMessage);
            return MsBox.Avalonia.MessageBoxManager.GetMessageBoxStandard(p);
        }

        public static IMsBox<string> GetMessageBoxCustom(MessageBoxCustomParams p)
        {
            p.ContentTitle = Loc.T(p.ContentTitle);
            p.ContentHeader = Loc.T(p.ContentHeader);
            p.ContentMessage = Loc.T(p.ContentMessage);
            return MsBox.Avalonia.MessageBoxManager.GetMessageBoxCustom(p);
        }
    }
}
