using System.ComponentModel;
using System.Runtime.CompilerServices;
using IBases.Models;
using IBases.Services;

namespace IBases;

public sealed class SettingsVersionRow : INotifyPropertyChanged
{
    private string _from;
    private string _to;
    private AppArch _arch;

    public SettingsVersionRow(string from, string to, AppArch arch)
    {
        _from = from;
        _to = to;
        _arch = arch;
    }

    public string From
    {
        get => _from;
        set
        {
            if (_from == value) return;
            _from = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(Display));
        }
    }

    public string To
    {
        get => _to;
        set
        {
            if (_to == value) return;
            _to = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(Display));
        }
    }

    public AppArch Arch
    {
        get => _arch;
        set
        {
            if (_arch == value) return;
            _arch = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(Display));
        }
    }

    public string Display
    {
        get
        {
            var text = $"{From} → {To}";
            return Arch == AppArch.Unspecified
                ? text
                : $"{text}; {AppArchText.ToDisplay(Arch)}";
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
