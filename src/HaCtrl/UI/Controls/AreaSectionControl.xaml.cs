using System.ComponentModel;
using HaCtrl.UI.Themes;
using HaCtrl.ViewModels;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace HaCtrl.UI.Controls;

public sealed partial class AreaSectionControl : UserControl, IDetachableControl
{
    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel), typeof(AreaGroupViewModel), typeof(AreaSectionControl), new PropertyMetadata(null, OnViewModelChanged));

    private static readonly SolidColorBrush TransparentBrush = new(Color.FromArgb(0, 0, 0, 0));
    private static readonly SolidColorBrush DropHighlightBrush = new(Color.FromArgb(0xCC, 0x0A, 0x84, 0xFF));
    private const double DragStartThresholdDip = 6.0;

    private sealed record DragSlotInfo(Grid Slot, Border DropHighlight, string EntityId, Grid ContainerGrid);

    public ThemePalette Palette => ThemePalette.Current;

    public event Action<string>? AddEntityRequested;
    public event Action<string>? DetailEntityRequested;
    public event Action<string>? EditEntityRequested;
    public event Action<string>? RemoveEntityRequested;
    public event Action<string, string, string>? ReorderEntityRequested;

    private readonly List<(EntityItemViewModel Vm, PropertyChangedEventHandler Handler)> _sensorSubscriptions = [];
    private DragSlotInfo? _activeDrag;
    private DragSlotInfo? _hoveredDropTarget;
    private Windows.Foundation.Point _dragStartInContainer;
    private bool _isDragging;
    private uint _dragPointerId;
    private bool _paletteSubscribed;
    private bool _vmSubscribed;
    private bool _detached;

    public AreaSectionControl()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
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
        if (oldVm is not null && _vmSubscribed)
        {
            oldVm.PropertyChanged -= OnVmPropertyChanged;
            oldVm.Controls.CollectionChanged -= OnCollectionChanged;
            oldVm.Sensors.CollectionChanged -= OnCollectionChanged;
            _vmSubscribed = false;
        }
        if (!_detached && newVm is not null)
        {
            newVm.PropertyChanged += OnVmPropertyChanged;
            newVm.Controls.CollectionChanged += OnCollectionChanged;
            newVm.Sensors.CollectionChanged += OnCollectionChanged;
            _vmSubscribed = true;
        }
        if (!_detached)
            RebuildAll();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_detached) return;
        if (!_paletteSubscribed)
        {
            Palette.PropertyChanged += OnPalettePropertyChanged;
            _paletteSubscribed = true;
        }
        if (ViewModel is not null && !_vmSubscribed)
        {
            ViewModel.PropertyChanged += OnVmPropertyChanged;
            ViewModel.Controls.CollectionChanged += OnCollectionChanged;
            ViewModel.Sensors.CollectionChanged += OnCollectionChanged;
            _vmSubscribed = true;
        }
        if (ViewModel is not null && _sensorSubscriptions.Count == 0 && ViewModel.Sensors.Count > 0)
        {
            RebuildSensorPills();
        }
        Bindings.Update();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        ResetDragState();
        ClearSensorSubscriptions();
        UnsubscribePaletteAndVm();
    }

    public void Detach()
    {
        if (_detached) return;
        _detached = true;
        ResetDragState();
        ClearSensorSubscriptions();
        UnsubscribePaletteAndVm();
        DetachGridCards(EditSensorsGrid);
        DetachGridCards(ControlsGrid);
        SensorPillsPanel.Children.Clear();
        Bindings.StopTracking();
    }

    private void UnsubscribePaletteAndVm()
    {
        if (_paletteSubscribed)
        {
            Palette.PropertyChanged -= OnPalettePropertyChanged;
            _paletteSubscribed = false;
        }
        if (ViewModel is not null && _vmSubscribed)
        {
            ViewModel.PropertyChanged -= OnVmPropertyChanged;
            ViewModel.Controls.CollectionChanged -= OnCollectionChanged;
            ViewModel.Sensors.CollectionChanged -= OnCollectionChanged;
            _vmSubscribed = false;
        }
    }

    private void OnPalettePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_detached) return;
        Bindings.Update();
        RebuildSensorPills();
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_detached) return;
        Bindings.Update();
        if (string.IsNullOrEmpty(e.PropertyName) ||
            e.PropertyName is nameof(AreaGroupViewModel.SensorsExpanded) or nameof(AreaGroupViewModel.IsEditMode))
        {
            RebuildSensorPills();
        }
        if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == nameof(AreaGroupViewModel.IsEditMode))
        {
            ResetDragState();
        }
    }

    private void OnCollectionChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
    {
        if (!_detached) RebuildAll();
    }

    private void RebuildAll()
    {
        if (_detached) return;
        ResetDragState();
        Bindings.Update();
        RebuildSensorPills();
        RebuildEditSensorsGrid();
        RebuildControlsGrid();
    }

    private static void DetachGridCards(Grid grid)
    {
        foreach (var child in grid.Children)
        {
            if (child is Grid slot)
            {
                foreach (var inner in slot.Children)
                {
                    if (inner is IDetachableControl detachable)
                        detachable.Detach();
                }
                slot.Children.Clear();
            }
            else if (child is IDetachableControl directDetachable)
            {
                directDetachable.Detach();
            }
        }
        grid.Children.Clear();
    }

    private void ClearSensorSubscriptions()
    {
        foreach (var (vm, handler) in _sensorSubscriptions)
            vm.PropertyChanged -= handler;
        _sensorSubscriptions.Clear();
    }

    private void RebuildSensorPills()
    {
        ClearSensorSubscriptions();
        SensorPillsPanel.Children.Clear();
        if (ViewModel is null) return;

        foreach (var sensor in ViewModel.VisibleHeaderSensors)
        {
            var pill = new Border
            {
                CornerRadius = new CornerRadius(10),
                Background = Palette.PillBackground,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(7, 3, 7, 3)
            };
            ToolTipService.SetToolTip(pill, sensor.Name);

            var row = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 4
            };
            var icon = new VectorIcon
            {
                Size = 12,
                VerticalAlignment = VerticalAlignment.Center
            };
            var text = new TextBlock
            {
                FontSize = 11,
                VerticalAlignment = VerticalAlignment.Center
            };

            void ApplyPillVisuals()
            {
                bool unavail = sensor.IsUnavailable;
                var fg = unavail ? Palette.UnavailableAccentText : Palette.SecondaryText;
                icon.IconName = unavail
                    ? "alert"
                    : VectorIcon.IconNameForDomain(sensor.Domain, sensor.DeviceClass);
                icon.Foreground = fg;
                text.Text = sensor.SensorDisplayText;
                text.Foreground = fg;
                pill.BorderBrush = unavail ? Palette.TileUnavailableBorderBrush : Palette.PillBorderBrush;
            }

            ApplyPillVisuals();

            PropertyChangedEventHandler propHandler = (_, args) =>
            {
                if (string.IsNullOrEmpty(args.PropertyName) ||
                    args.PropertyName is nameof(EntityItemViewModel.SensorDisplayText) or nameof(EntityItemViewModel.IsUnavailable))
                {
                    ApplyPillVisuals();
                }
            };
            sensor.PropertyChanged += propHandler;
            _sensorSubscriptions.Add((sensor, propHandler));

            bool pillPressed = false;
            Windows.Foundation.Point pillOrigin = default;
            pill.PointerPressed += (_, args) =>
            {
                if (ViewModel?.IsEditMode == true) return;
                var pt = args.GetCurrentPoint(pill);
                if (args.Pointer.PointerDeviceType == PointerDeviceType.Mouse && !pt.Properties.IsLeftButtonPressed)
                    return;
                pillPressed = true;
                pillOrigin = pt.Position;
            };
            pill.PointerReleased += (_, args) =>
            {
                if (!pillPressed) return;
                pillPressed = false;
                if (ViewModel?.IsEditMode == true) return;
                var pos = args.GetCurrentPoint(pill).Position;
                double dx = pos.X - pillOrigin.X;
                double dy = pos.Y - pillOrigin.Y;
                if (dx * dx + dy * dy <= 64.0)
                {
                    DetailEntityRequested?.Invoke(sensor.EntityId);
                    args.Handled = true;
                }
            };
            pill.PointerCanceled += (_, _) => pillPressed = false;
            pill.PointerCaptureLost += (_, _) => pillPressed = false;
            pill.PointerExited += (_, _) => pillPressed = false;

            row.Children.Add(icon);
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
                BorderBrush = Palette.PillBorderBrush,
                BorderThickness = new Thickness(1),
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
        DetachGridCards(EditSensorsGrid);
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
            tile.RemoveRequested += id => RemoveEntityRequested?.Invoke(id);

            var slot = WrapDraggableSlot(tile, sensor.EntityId, EditSensorsGrid);
            Grid.SetRow(slot, i / 2);
            Grid.SetColumn(slot, i % 2);
            EditSensorsGrid.Children.Add(slot);
        }
    }

    private void RebuildControlsGrid()
    {
        DetachGridCards(ControlsGrid);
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
            FrameworkElement slot = WrapDraggableSlot(card, item.EntityId, ControlsGrid);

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
                climate.DetailRequested += id => DetailEntityRequested?.Invoke(id);
                climate.RemoveRequested += id => RemoveEntityRequested?.Invoke(id);
                return climate;

            case EntityControlKind.DimmableLight:
                var light = new LightCard { ViewModel = item };
                light.DetailRequested += id => DetailEntityRequested?.Invoke(id);
                light.RemoveRequested += id => RemoveEntityRequested?.Invoke(id);
                return light;

            case EntityControlKind.PositionCover:
            case EntityControlKind.SimpleCover:
                var cover = new CoverCard { ViewModel = item };
                cover.DetailRequested += id => DetailEntityRequested?.Invoke(id);
                cover.RemoveRequested += id => RemoveEntityRequested?.Invoke(id);
                return cover;

            case EntityControlKind.SpeedFan:
                var fan = new FanCard { ViewModel = item };
                fan.DetailRequested += id => DetailEntityRequested?.Invoke(id);
                fan.RemoveRequested += id => RemoveEntityRequested?.Invoke(id);
                return fan;

            default:
                var tile = new SwitchTile { ViewModel = item };
                tile.DetailRequested += id => DetailEntityRequested?.Invoke(id);
                tile.RemoveRequested += id => RemoveEntityRequested?.Invoke(id);
                return tile;
        }
    }

    private Grid WrapDraggableSlot(UIElement content, string entityId, Grid containerGrid)
    {
        var dropHighlight = new Border
        {
            CornerRadius = Palette.TileCornerRadius,
            BorderThickness = new Thickness(2),
            BorderBrush = TransparentBrush,
            IsHitTestVisible = false
        };

        var slot = new Grid
        {
            Background = TransparentBrush
        };
        var info = new DragSlotInfo(slot, dropHighlight, entityId, containerGrid);
        slot.Tag = info;
        slot.Children.Add(content);
        slot.Children.Add(dropHighlight);

        slot.PointerPressed += (_, args) =>
        {
            if (ViewModel?.IsEditMode != true || args.Handled) return;

            var pt = args.GetCurrentPoint(info.ContainerGrid);
            if (args.Pointer.PointerDeviceType == PointerDeviceType.Mouse && !pt.Properties.IsLeftButtonPressed)
                return;

            ResetDragState();
            if (!slot.CapturePointer(args.Pointer))
                return;

            _activeDrag = info;
            _dragPointerId = args.Pointer.PointerId;
            _dragStartInContainer = pt.Position;
            _isDragging = false;
            args.Handled = true;
        };

        slot.PointerMoved += (_, args) =>
        {
            if (_activeDrag != info || args.Pointer.PointerId != _dragPointerId) return;

            var pos = args.GetCurrentPoint(info.ContainerGrid).Position;
            double dx = pos.X - _dragStartInContainer.X;
            double dy = pos.Y - _dragStartInContainer.Y;

            if (!_isDragging)
            {
                if (dx * dx + dy * dy < DragStartThresholdDip * DragStartThresholdDip)
                    return;

                _isDragging = true;
                Canvas.SetZIndex(info.Slot, 100);
                info.Slot.Opacity = 0.88;
                info.Slot.RenderTransform = new TranslateTransform();
            }

            if (info.Slot.RenderTransform is TranslateTransform transform)
            {
                transform.X = dx;
                transform.Y = dy;
            }

            SetHoveredDropTarget(FindDropTarget(info, pos));
            args.Handled = true;
        };

        slot.PointerReleased += (_, args) =>
        {
            if (_activeDrag != info || args.Pointer.PointerId != _dragPointerId) return;

            bool wasDragging = _isDragging;
            var dropTarget = _hoveredDropTarget;
            ResetDragState(args.Pointer);
            args.Handled = true;

            if (wasDragging)
            {
                if (dropTarget is not null && ViewModel is not null && dropTarget.EntityId != info.EntityId)
                {
                    ReorderEntityRequested?.Invoke(ViewModel.Key, info.EntityId, dropTarget.EntityId);
                }
            }
            else
            {
                EditEntityRequested?.Invoke(info.EntityId);
            }
        };

        slot.PointerCanceled += (_, args) =>
        {
            if (_activeDrag == info) ResetDragState(args.Pointer);
        };

        slot.PointerCaptureLost += (_, args) =>
        {
            if (_activeDrag == info) ResetDragState(args.Pointer);
        };

        return slot;
    }

    private static DragSlotInfo? FindDropTarget(DragSlotInfo active, Windows.Foundation.Point posInContainer)
    {
        DragSlotInfo? marginMatch = null;
        foreach (var child in active.ContainerGrid.Children)
        {
            if (child is not Grid candidateSlot || candidateSlot.Tag is not DragSlotInfo candidate)
                continue;
            if (ReferenceEquals(candidate, active))
                continue;

            var bounds = candidateSlot.TransformToVisual(active.ContainerGrid)
                .TransformBounds(new Windows.Foundation.Rect(0, 0, candidateSlot.ActualWidth, candidateSlot.ActualHeight));

            if (posInContainer.X >= bounds.Left && posInContainer.X <= bounds.Right &&
                posInContainer.Y >= bounds.Top && posInContainer.Y <= bounds.Bottom)
            {
                return candidate;
            }

            if (marginMatch is null &&
                posInContainer.X >= bounds.Left - 4 && posInContainer.X <= bounds.Right + 4 &&
                posInContainer.Y >= bounds.Top - 4 && posInContainer.Y <= bounds.Bottom + 4)
            {
                marginMatch = candidate;
            }
        }
        return marginMatch;
    }

    private void SetHoveredDropTarget(DragSlotInfo? next)
    {
        if (ReferenceEquals(_hoveredDropTarget, next)) return;

        if (_hoveredDropTarget is not null)
            _hoveredDropTarget.DropHighlight.BorderBrush = TransparentBrush;

        _hoveredDropTarget = next;

        if (_hoveredDropTarget is not null)
        {
            _hoveredDropTarget.DropHighlight.CornerRadius = Palette.TileCornerRadius;
            _hoveredDropTarget.DropHighlight.BorderBrush = DropHighlightBrush;
        }
    }

    private void ResetDragState(Pointer? pointer = null)
    {
        SetHoveredDropTarget(null);
        var active = _activeDrag;
        _activeDrag = null;
        _isDragging = false;
        _dragPointerId = 0;

        if (active is null) return;

        Canvas.SetZIndex(active.Slot, 0);
        active.Slot.Opacity = 1.0;
        active.Slot.RenderTransform = null;
        if (pointer is not null)
            active.Slot.ReleasePointerCapture(pointer);
        else
            active.Slot.ReleasePointerCaptures();
    }

    private void OnAddClick(object sender, RoutedEventArgs e)
    {
        if (ViewModel is not null)
            AddEntityRequested?.Invoke(ViewModel.Key);
    }
}
