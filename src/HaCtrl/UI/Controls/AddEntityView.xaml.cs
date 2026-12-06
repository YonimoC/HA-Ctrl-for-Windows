using HaCtrl.UI.Themes;
using HaCtrl.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace HaCtrl.UI.Controls;

public sealed partial class AddEntityView : UserControl
{
    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel), typeof(AddEntityViewModel), typeof(AddEntityView), new PropertyMetadata(null, OnViewModelChanged));

    private static readonly SolidColorBrush GreenBrush = new(Color.FromArgb(0xFF, 0x30, 0xD1, 0x58));
    private static readonly SolidColorBrush WhiteBrush = new(Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF));

    public ThemePalette Palette => ThemePalette.Current;

    public AddEntityView()
    {
        InitializeComponent();
        Palette.PropertyChanged += (_, _) =>
        {
            Bindings.Update();
            RebuildCandidates();
        };
        Loaded += (_, _) =>
        {
            SearchTextBox.Focus(FocusState.Programmatic);
        };
    }

    public AddEntityViewModel? ViewModel
    {
        get => (AddEntityViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    private static void OnViewModelChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is AddEntityView view)
            view.BindViewModel(e.OldValue as AddEntityViewModel, e.NewValue as AddEntityViewModel);
    }

    private void BindViewModel(AddEntityViewModel? oldVm, AddEntityViewModel? newVm)
    {
        if (oldVm is not null) oldVm.PropertyChanged -= OnVmPropertyChanged;
        if (newVm is not null) newVm.PropertyChanged += OnVmPropertyChanged;
        SearchTextBox.Text = newVm?.Query ?? string.Empty;
        Bindings.Update();
        RebuildCandidates();
    }

    private void OnVmPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        Bindings.Update();
        if (e.PropertyName == nameof(AddEntityViewModel.Candidates))
            RebuildCandidates();
    }

    private void OnSearchTextChanged(object sender, TextChangedEventArgs e)
    {
        if (ViewModel is not null)
            ViewModel.Query = SearchTextBox.Text;
    }

    private void RebuildCandidates()
    {
        CandidatesPanel.Children.Clear();
        if (ViewModel is null) return;

        foreach (var item in ViewModel.Candidates)
        {
            var btn = new Button
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Padding = new Thickness(10, 8, 10, 8),
                CornerRadius = Palette.TileCornerRadius,
                Background = Palette.TileOffBackground,
                BorderBrush = Palette.TileBorderBrush,
                BorderThickness = new Thickness(1)
            };

            var row = new Grid { ColumnSpacing = 10 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var badge = new CircleIconBadge
            {
                IconName = item.JustAdded ? "check" : VectorIcon.IconNameForDomain(item.Domain, item.DeviceClass),
                BadgeSize = 30,
                IconSize = 16,
                BadgeBackground = item.JustAdded ? GreenBrush : Palette.BadgeOffBackground,
                IconForeground = item.JustAdded ? WhiteBrush : Palette.BadgeOffForeground,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(badge, 0);
            row.Children.Add(badge);

            var textStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 1 };
            textStack.Children.Add(new TextBlock
            {
                Text = item.Name,
                Foreground = Palette.PrimaryText,
                FontSize = 13,
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            textStack.Children.Add(new TextBlock
            {
                Text = item.EntityId,
                Foreground = Palette.MutedText,
                FontSize = 11,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            Grid.SetColumn(textStack, 1);
            row.Children.Add(textStack);

            var areaPill = new Border
            {
                CornerRadius = new CornerRadius(8),
                Background = Palette.PillBackground,
                Padding = new Thickness(7, 3, 7, 3),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = item.AreaLabel,
                    Foreground = Palette.SecondaryText,
                    FontSize = 11
                }
            };
            Grid.SetColumn(areaPill, 2);
            row.Children.Add(areaPill);

            btn.Content = row;
            string entityId = item.EntityId;
            btn.Click += (_, _) => ViewModel?.AddEntity(entityId);
            CandidatesPanel.Children.Add(btn);
        }
    }
}
