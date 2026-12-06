using HaCtrl.UI.Themes;
using HaCtrl.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.ApplicationModel.DataTransfer;
using Windows.UI;

namespace HaCtrl.UI.Controls;

public sealed partial class AreaSectionControl : UserControl
{
    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel), typeof(AreaGroupViewModel), typeof(AreaSectionControl), new PropertyMetadata(null, OnViewModelChanged));

    public ThemePalette Palette => ThemePalette.Current;

    public event Action<string>? AddEntityRequested;
    public event Action<string>? EditEntityRequested;
    public event Action<string>? RemoveEntityRequested;
    public event Action<string, string, string>? ReorderEntityRequested;

    private string? _draggingEntityId;

    public AreaSectionControl()
    {
        InitializeComponent();
        Palette.PropertyChanged += (_, _) =>
        {
            Bindings.Update();
            RebuildSensorPills();
        };
    }

    public AreaGroupViewModel? ViewModel
    {
        get => (AreaGroupViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    private static void OnViewModelChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is AreaSectionControl ctrl)
            ctrl.BindViewModel(e.OldValue as AreaGroupViewModel, e.NewValue as AreaGroupViewModel);
    }

    private void BindViewModel(AreaGroupViewModel? oldVm, AreaGroupViewModel? newVm)
    {
        if (oldVm is not null)
        {
            oldVm.PropertyChanged -= OnVmPropertyChanged;
            oldVm.Controls.CollectionChanged -= OnCollectionChanged;
            oldVm.Sensors.CollectionChanged -= OnCollectionChanged;
        }
        if (newVm is not null)
        {
            newVm.PropertyChanged += OnVmPropertyChanged;
            newVm.Controls.CollectionChanged += OnCollectionChanged;
            newVm.Sensors.CollectionChanged += OnCollectionChanged;
        }
        RebuildAll();
    }

    private void OnVmPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        Bindings.Update();
        if (e.PropertyName is nameof(AreaGroupViewModel.SensorsExpanded) or nameof(AreaGroupViewModel.IsEditMode))
        {
            RebuildSensorPills();
        }
        if (e.PropertyName == nameof(AreaGroupViewModel.IsEditMode))
        {
            UpdateSlotDragStates();
        }
    }

    private void OnCollectionChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
    {
        RebuildAll();
    }

    private void RebuildAll()
    {
        Bindings.Update();
        RebuildSensorPills();
        RebuildEditSensorsGrid();
        RebuildControlsGrid();
    }

    private void RebuildSensorPills()
    {
        SensorPillsPanel.Children.Clear();
        if (ViewModel is null) return;

        foreach (var sensor in ViewModel.VisibleHeaderSensors)
        {
            var pill = new Border
            {
                CornerRadius = new CornerRadius(10),
                Background = Palette.PillBackground,
                Padding = new Thickness(7, 3, 7, 3)
            };
            ToolTipService.SetToolTip(pill, sensor.Name);

            var row = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 4
            };
            row.Children.Add(new VectorIcon
            {
                IconName = VectorIcon.IconNameForDomain(sensor.Domain, sensor.DeviceClass),
                Size = 12,
                Foreground = Palette.SecondaryText,
                VerticalAlignment = VerticalAlignment.Center
            });
            var text = new TextBlock
            {
                Text = sensor.SensorDisplayText,
                FontSize = 11,
                Foreground = Palette.SecondaryText,
                VerticalAlignment = VerticalAlignment.Center
            };
            sensor.PropertyChanged += (_, args) =>
            {
                if (args.PropertyName == nameof(EntityItemViewModel.SensorDisplayText))
                    text.Text = sensor.SensorDisplayText;
            };
            row.Children.Add(text);
            pill.Child = row;
            SensorPillsPanel.Children.Add(pill);
        }

        if (ViewModel.HasExtraSensors)
        {
            var moreBtn = new Button
            {
                Content = $"+{ViewModel.ExtraSensorCount}",
                Padding = new Thickness(7, 2, 7, 2),
                MinWidth = 0,
                MinHeight = 20,
                CornerRadius = new CornerRadius(10),
                BorderThickness = new Thickness(0),
                Background = Palette.PillBackground,
                Foreground = Palette.SecondaryText,
                FontSize = 11
            };
            moreBtn.Click += (_, _) => ViewModel?.ToggleSensorsExpanded();
            SensorPillsPanel.Children.Add(moreBtn);
        }
    }

    private void RebuildEditSensorsGrid()
    {
        EditSensorsGrid.Children.Clear();
        EditSensorsGrid.ColumnDefinitions.Clear();
        EditSensorsGrid.RowDefinitions.Clear();
        if (ViewModel is null || ViewModel.Sensors.Count == 0) return;

        EditSensorsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        EditSensorsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        int rows = (int)Math.Ceiling(ViewModel.Sensors.Count / 2.0);
        for (int r = 0; r < rows; r++)
            EditSensorsGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        for (int i = 0; i < ViewModel.Sensors.Count; i++)
        {
            var sensor = ViewModel.Sensors[i];
            var tile = new SwitchTile { ViewModel = sensor };
            tile.EditRequested += id => EditEntityRequested?.Invoke(id);
            tile.RemoveRequested += id => RemoveEntityRequested?.Invoke(id);

            var slot = WrapDraggableSlot(tile, sensor.EntityId);
            Grid.SetRow(slot, i / 2);
            Grid.SetColumn(slot, i % 2);
            EditSensorsGrid.Children.Add(slot);
        }
    }

    private void RebuildControlsGrid()
    {
        ControlsGrid.Children.Clear();
        ControlsGrid.ColumnDefinitions.Clear();
        ControlsGrid.RowDefinitions.Clear();
        if (ViewModel is null || ViewModel.Controls.Count == 0) return;

        ControlsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        ControlsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        int row = 0;
        int col = 0;

        foreach (var item in ViewModel.Controls)
        {
            bool isFullWidth = item.ControlKind is not EntityControlKind.CompactTile;

            if (isFullWidth && col != 0)
            {
                row++;
                col = 0;
            }

            while (ControlsGrid.RowDefinitions.Count <= row)
                ControlsGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            UIElement card = CreateControlForItem(item);
            FrameworkElement slot = WrapDraggableSlot(card, item.EntityId);

            if (isFullWidth)
            {
                Grid.SetRow(slot, row);
                Grid.SetColumn(slot, 0);
                Grid.SetColumnSpan(slot, 2);
                row++;
                col = 0;
            }
            else
            {
                Grid.SetRow(slot, row);
                Grid.SetColumn(slot, col);
                col++;
                if (col >= 2)
                {
                    col = 0;
                    row++;
                }
            }

            ControlsGrid.Children.Add(slot);
        }
    }

    private UIElement CreateControlForItem(EntityItemViewModel item)
    {
        switch (item.ControlKind)
        {
            case EntityControlKind.Climate:
                var climate = new ClimateCard { ViewModel = item };
                climate.EditRequested += id => EditEntityRequested?.Invoke(id);
                climate.RemoveRequested += id => RemoveEntityRequested?.Invoke(id);
                return climate;

            case EntityControlKind.DimmableLight:
                var light = new LightCard { ViewModel = item };
                light.EditRequested += id => EditEntityRequested?.Invoke(id);
                light.RemoveRequested += id => RemoveEntityRequested?.Invoke(id);
                return light;

            case EntityControlKind.PositionCover:
            case EntityControlKind.SimpleCover:
                var cover = new CoverCard { ViewModel = item };
                cover.EditRequested += id => EditEntityRequested?.Invoke(id);
                cover.RemoveRequested += id => RemoveEntityRequested?.Invoke(id);
                return cover;

            case EntityControlKind.SpeedFan:
                var fan = new FanCard { ViewModel = item };
                fan.EditRequested += id => EditEntityRequested?.Invoke(id);
                fan.RemoveRequested += id => RemoveEntityRequested?.Invoke(id);
                return fan;

            default:
                var tile = new SwitchTile { ViewModel = item };
                tile.EditRequested += id => EditEntityRequested?.Invoke(id);
                tile.RemoveRequested += id => RemoveEntityRequested?.Invoke(id);
                return tile;
        }
    }

    private Border WrapDraggableSlot(UIElement content, string entityId)
    {
        bool edit = ViewModel?.IsEditMode == true;
        var slot = new Border
        {
            Tag = entityId,
            Child = content,
            CanDrag = edit,
            AllowDrop = edit,
            BorderThickness = new Thickness(1.5),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0, 0, 0, 0)),
            CornerRadius = Palette.TileCornerRadius
        };

        slot.DragStarting += (_, args) =>
        {
            _draggingEntityId = entityId;
            args.Data.SetText(entityId);
            args.Data.RequestedOperation = DataPackageOperation.Move;
        };

        slot.DragOver += (_, args) =>
        {
            if (ViewModel?.IsEditMode != true) return;
            args.AcceptedOperation = DataPackageOperation.Move;
            if (_draggingEntityId != entityId)
                slot.BorderBrush = new SolidColorBrush(Color.FromArgb(0xCC, 0x0A, 0x84, 0xFF));
        };

        slot.DragLeave += (_, _) =>
        {
            slot.BorderBrush = new SolidColorBrush(Color.FromArgb(0, 0, 0, 0));
        };

        slot.Drop += async (_, args) =>
        {
            slot.BorderBrush = new SolidColorBrush(Color.FromArgb(0, 0, 0, 0));
            if (ViewModel is null) return;
            string? sourceId = _draggingEntityId;
            if (string.IsNullOrEmpty(sourceId) && args.DataView.Contains(StandardDataFormats.Text))
            {
                sourceId = await args.DataView.GetTextAsync();
            }
            _draggingEntityId = null;
            if (!string.IsNullOrEmpty(sourceId) && sourceId != entityId)
            {
                ReorderEntityRequested?.Invoke(ViewModel.Key, sourceId, entityId);
            }
        };

        return slot;
    }

    private void UpdateSlotDragStates()
    {
        bool edit = ViewModel?.IsEditMode == true;
        foreach (var child in ControlsGrid.Children.Concat(EditSensorsGrid.Children))
        {
            if (child is Border slot)
            {
                slot.CanDrag = edit;
                slot.AllowDrop = edit;
            }
        }
    }

    private void OnAddClick(object sender, RoutedEventArgs e)
    {
        if (ViewModel is not null)
            AddEntityRequested?.Invoke(ViewModel.Key);
    }
}
