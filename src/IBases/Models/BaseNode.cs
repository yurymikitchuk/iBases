using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace IBases.Models;

public enum BaseNodeKind
{
    Group,
    InfoBase
}

public sealed class BaseNode : INotifyPropertyChanged
{
    private bool _isExpanded = true;
    private bool _isSelected;
    private bool _isFavorite;
    private string? _iconKey;

    public required string Id { get; init; }
    public required string Title { get; init; }

    /// <summary>Exact [.v8i] section name for /IBName (may include Connect suffix).</summary>
    public string ListName { get; init; } = "";

    public string ConnectString { get; init; } = "";
    public string Comment { get; init; } = "";
    public BaseNodeKind Kind { get; init; }
    public bool IsExternal { get; init; }
    public bool IsRootHeader { get; init; }
    public int Depth { get; set; }

    /// <summary>App= from v8i (used when launch mode is Auto).</summary>
    public ClientAppMode AppMode { get; init; } = ClientAppMode.Auto;

    /// <summary>DefaultApp= from v8i (Thin/Thick hint when App=Auto); null if absent.</summary>
    public ClientAppMode? DefaultAppMode { get; init; }

    /// <summary>Version= from v8i (e.g. 8.3 or 8.3.26.1581).</summary>
    public string Version { get; init; } = "";

    /// <summary>AppArch= from v8i (x86 / x86_prt / x86_64 / x86_64_prt).</summary>
    public string AppArchField { get; init; } = "";

    /// <summary>Folder= from v8i (parent path in the list tree).</summary>
    public string Folder { get; init; } = "/";

    /// <summary>OrderInTree= from v8i.</summary>
    public int OrderInTree { get; init; }

    /// <summary>OrderInList= from v8i.</summary>
    public int OrderInList { get; init; }

    /// <summary>Full group path (Folder + Name) for group nodes; empty for bases.</summary>
    public string GroupPath { get; init; } = "";

    /// <summary>ClientConnectionSpeed= from v8i.</summary>
    public ClientConnectionSpeed ConnectionSpeed { get; init; } = ClientConnectionSpeed.Unspecified;

    /// <summary>AdditionalParameters= from v8i, appended to client command line.</summary>
    public string AdditionalParameters { get; init; } = "";

    /// <summary>DisableLocalSpeechToText= from v8i (stock speech flag).</summary>
    public bool DisableLocalSpeechToText { get; init; }

    /// <summary>WA= from v8i (null = not set).</summary>
    public bool? UseWindowsAuth { get; init; }

    /// <summary>WSA= from v8i (null = not set).</summary>
    public bool? UseWebServerOsAuth { get; init; }

    public bool IsGroup => Kind == BaseNodeKind.Group;
    public bool HasComment => !string.IsNullOrWhiteSpace(Comment);

    /// <summary>List caption = section name as stored in .v8i (Connect is separate).</summary>
    public string DisplayLine => Title;

    public string StatusText => IsGroup ? "" : ConnectString;

    public bool IsFavorite
    {
        get => _isFavorite;
        set
        {
            if (_isFavorite == value) return;
            _isFavorite = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(ShowFavorite));
        }
    }

    public bool ShowFavorite => IsFavorite && !IsGroup && !IsRootHeader;

    /// <summary>
    /// Prefs icon key for this info base (<see cref="Services.IbIconCatalog"/>).
    /// Null/empty → default Database.png. Groups ignore this (Folder.png).
    /// </summary>
    public string? IconKey
    {
        get => _iconKey;
        set
        {
            var normalized = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
            if (string.Equals(_iconKey, normalized, StringComparison.Ordinal))
                return;
            _iconKey = normalized;
            OnPropertyChanged();
            OnPropertyChanged(nameof(RowIconSource));
        }
    }

    /// <summary>Pack URI for the list-row Image (bases only).</summary>
    public string RowIconSource => Services.IbIconCatalog.ResolvePackUri(_iconKey);

    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            if (_isExpanded == value) return;
            _isExpanded = value;
            OnPropertyChanged();
        }
    }

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected == value) return;
            _isSelected = value;
            OnPropertyChanged();
        }
    }

    public ObservableCollection<BaseNode> Children { get; } = new();

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
