using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;

namespace HaCtrl.ViewModels;

public partial class AreaGroupViewModel : ObservableObject
{
    public string Key { get; }

    [ObservableProperty]
    public partial string Name { get; set; }

    [ObservableProperty]
    public partial bool IsEditMode { get; set; }

    [ObservableProperty]
    public partial bool SensorsExpanded { get; set; }

    public ObservableCollection<EntityItemViewModel> Controls { get; } = [];
    public ObservableCollection<EntityItemViewModel> Sensors { get; } = [];

    public AreaGroupViewModel(string key, string name)
    {
        Key = key;
        Name = name;
    }

    public bool HasSensors => Sensors.Count > 0;
    public bool HasControls => Controls.Count > 0;
    public bool ShowHeaderSensors => !IsEditMode && Sensors.Count > 0;
    public bool ShowEditSensors => IsEditMode && Sensors.Count > 0;

    public IEnumerable<EntityItemViewModel> VisibleHeaderSensors =>
        SensorsExpanded ? Sensors : Sensors.Take(3);

    public int ExtraSensorCount =>
        SensorsExpanded ? 0 : Math.Max(0, Sensors.Count - 3);

    public bool HasExtraSensors => ExtraSensorCount > 0;

    public void ToggleSensorsExpanded()
    {
        if (Sensors.Count <= 3) return;
        SensorsExpanded = !SensorsExpanded;
        OnPropertyChanged(nameof(VisibleHeaderSensors));
        OnPropertyChanged(nameof(ExtraSensorCount));
        OnPropertyChanged(nameof(HasExtraSensors));
    }

    public void NotifyLayoutChanged()
    {
        OnPropertyChanged(nameof(HasSensors));
        OnPropertyChanged(nameof(HasControls));
        OnPropertyChanged(nameof(ShowHeaderSensors));
        OnPropertyChanged(nameof(ShowEditSensors));
        OnPropertyChanged(nameof(VisibleHeaderSensors));
        OnPropertyChanged(nameof(ExtraSensorCount));
        OnPropertyChanged(nameof(HasExtraSensors));
    }
}
