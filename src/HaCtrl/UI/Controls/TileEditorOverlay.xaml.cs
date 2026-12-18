using System.ComponentModel;
using HaCtrl.Core.Models;
using HaCtrl.Core.Services;
using HaCtrl.UI.Themes;
using HaCtrl.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

namespace HaCtrl.UI.Controls;

public sealed partial class TileEditorOverlay : UserControl
{
    private sealed record AreaOption(string AreaId, string Name);

    public static readonly DependencyProperty ItemProperty = DependencyProperty.Register(
        nameof(Item), typeof(EntityItemViewModel), typeof(TileEditorOverlay), new PropertyMetadata(null, OnItemChanged));

    private bool _paletteSubscribed;

    public ThemePalette Palette => ThemePalette.Current;

    public IReadOnlyList<AreaRecord> Areas { get; set; } = Array.Empty<AreaRecord>();
    public DashboardConfig? Dashboard { get; set; }

    public event Action<string, string, string>? SaveRequested;
    public event Action<string>? RemoveRequested;
    public event Action? CloseRequested;

    public TileEditorOverlay()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (!_paletteSubscribed)
        {
            Palette.PropertyChanged += OnPalettePropertyChanged;
            _paletteSubscribed = true;
        }
        Bindings.Update();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (_paletteSubscribed)
        {
            Palette.PropertyChanged -= OnPalettePropertyChanged;
            _paletteSubscribed = false;
        }
    }

    private void OnPalettePropertyChanged(object? sender, PropertyChangedEventArgs e) => Bindings.Update();

    public EntityItemViewModel? Item
    {
        get => (EntityItemViewModel?)GetValue(ItemProperty);
        set => SetValue(ItemProperty, value);
    }

    public string ItemIconName => Item is not null
        ? VectorIcon.IconNameForDomain(Item.Domain, Item.DeviceClass)
        : "plug";

    private static void OnItemChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is TileEditorOverlay overlay)
            overlay.PopulateFields();
    }

    public void PopulateFields()
    {
        Bindings.Update();
        if (Item is null) return;

        string? overrideName = null;
        Dashboard?.Names.TryGetValue(Item.EntityId, out overrideName);
        NameTextBox.Text = overrideName ?? string.Empty;

        var options = Areas.Select(a => new AreaOption(a.AreaId, a.Name)).ToList();
        options.Add(new AreaOption(EntityGroupingService.UnassignedKey, "未分配房间"));
        AreaComboBox.ItemsSource = options;
        AreaComboBox.SelectedValue = Item.Meta.AreaId ?? EntityGroupingService.UnassignedKey;
    }

    private void OnBackdropPressed(object sender, PointerRoutedEventArgs e) => CloseRequested?.Invoke();

    private void OnCardPressed(object sender, PointerRoutedEventArgs e) => e.Handled = true;

    private void OnCancelClick(object sender, RoutedEventArgs e) => CloseRequested?.Invoke();

    private void OnRemoveClick(object sender, RoutedEventArgs e)
    {
        if (Item is not null) RemoveRequested?.Invoke(Item.EntityId);
    }

    private void OnSaveClick(object sender, RoutedEventArgs e)
    {
        if (Item is null) return;
        string areaKey = (AreaComboBox.SelectedValue as string) ?? EntityGroupingService.UnassignedKey;
        SaveRequested?.Invoke(Item.EntityId, NameTextBox.Text, areaKey);
    }
}
