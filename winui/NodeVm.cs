using System.ComponentModel;
namespace WinRemain;
public enum NodeKind { Root, Dir, App }
public sealed class NodeVm : INotifyPropertyChanged
{
    public string Label { get; init; } = "";
    private string _detail = "";
    public string Detail
    {
        get => _detail;
        set
        {
            if (_detail == value) return;
            _detail = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Detail)));
        }
    }
    public string FullPath { get; init; } = "";
    public string RelPath { get; init; } = "";
    public string RegistryKey { get; init; } = "";
    public string ValueName { get; init; } = "";
    public string IconPath { get; init; } = "";
    public string IconPng { get; init; } = "";
    private Microsoft.UI.Xaml.Media.ImageSource? _icon;
    public Microsoft.UI.Xaml.Media.ImageSource? Icon
    {
        get => _icon;
        set
        {
            if (ReferenceEquals(_icon, value)) return;
            _icon = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Icon)));
        }
    }
    private Microsoft.UI.Xaml.Visibility _iconVisibility = Microsoft.UI.Xaml.Visibility.Collapsed;
    public Microsoft.UI.Xaml.Visibility IconVisibility
    {
        get => _iconVisibility;
        set
        {
            if (_iconVisibility == value) return;
            _iconVisibility = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IconVisibility)));
        }
    }
    public NodeKind Kind { get; init; }
    public NodeVm? Parent { get; init; }
    public List<NodeVm> Children { get; } = new();
    public bool Loaded { get; set; }
    public bool CanExpand { get; init; }
    private bool? _isChecked;
    public bool? IsChecked
    {
        get => _isChecked;
        set
        {
            if (_isChecked == value) return;
            _isChecked = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsChecked)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(PartialVisibility)));
        }
    }
    public Microsoft.UI.Xaml.Visibility PartialVisibility => IsChecked == null ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;
    public event PropertyChangedEventHandler? PropertyChanged;
    public void SetCascade(bool? value)
    {
        IsChecked = value;
        foreach (var c in Children) c.SetCascade(value);
        Parent?.RefreshFromChildren();
    }
    public void RefreshFromChildren()
    {
        if (Children.Count > 0)
        {
            bool all = Children.All(c => c.IsChecked == true);
            bool none = Children.All(c => c.IsChecked == false);
            IsChecked = all ? true : none ? false : null;
        }
        Parent?.RefreshFromChildren();
    }
}
