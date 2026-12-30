using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using IBases.Models;
using IBases.Services;
using IBases.V8i;
using System.Linq;

namespace IBases.ViewModels;

public sealed class MainWindowViewModel : INotifyPropertyChanged
{
    private readonly UiPrefs _prefs;
    private V8iDocument _listDocument = new();
    private int _mergeGeneration;
    private BaseNode? _selected;
    /// <summary>Last non-null selection; restored after an empty F8/F9 view.</summary>
    private string? _lastSelectedId;
    private bool _displayAsTree = true;
    private bool _showConfigurator = true;
    private bool _showAbout = true;
    private bool _showStatusBar = true;
    private bool _allowEditInfoBaseList = true;
    private ListSortMode _sortMode = ListSortMode.ByName;
    private bool _canLaunch;
    private bool _canMaintain;
    private bool _canEdit;
    private bool _canDelete;
    private bool _isLaunching;
    private string _statusConnect = "";
    private string _statusMeta = "";
    private string _statusToolTip = "";
    private bool _isSearchOpen;
    private string _searchText = "";
    private bool _showFavoritesOnly;
    private bool _showRecentOnly;
    private int _rememberRecentCount = RecentBases.DefaultCount;
    private int _matchIndex = -1;
    private readonly List<BaseNode> _matches = new();

    public MainWindowViewModel()
        : this(UiPrefs.Load())
    {
    }

    public MainWindowViewModel(UiPrefs prefs)
    {
        _prefs = prefs;
        _listDocument = IbasesStore.LoadRepaired();
        Roots = BaseListService.BuildTree(_listDocument, prefs);
        InitializeFromPrefs(prefs);
        ScheduleCommonMerge();
    }

    /// <summary>Test / injected-tree constructor — skips CommonInfoBases merge.</summary>
    public MainWindowViewModel(ObservableCollection<BaseNode> roots, UiPrefs prefs)
    {
        _prefs = prefs;
        Roots = roots;
        InitializeFromPrefs(prefs);
    }

    private void InitializeFromPrefs(UiPrefs prefs)
    {
        _displayAsTree = prefs.DisplayAsTree;
        _showConfigurator = prefs.ShowConfigurator;
        _showAbout = prefs.ShowAbout;
        _showStatusBar = prefs.ShowStatusBar;
        _allowEditInfoBaseList = prefs.AllowEditInfoBaseList;
        _sortMode = prefs.SortMode;
        RecentBases.Normalize(prefs);
        _rememberRecentCount = prefs.RememberRecentCount;
        RebuildFlat(keepSelection: false);
        SelectLastLaunchedOrFirst();

        ToggleGroupCommand = new RelayCommand(o =>
        {
            if (o is BaseNode { IsGroup: true } g)
                ToggleGroup(g);
        });

        ToggleFavoriteCommand = new RelayCommand(
            _ => ToggleFavorite(Selected),
            _ => CanToggleFavorite(Selected));

        OpenSearchCommand = new RelayCommand(_ => OpenSearch());
        CloseSearchCommand = new RelayCommand(_ => CloseSearch(), _ => IsSearchOpen);
        FindNextCommand = new RelayCommand(_ => FindNext(), _ => IsSearchOpen && _matches.Count > 0);
        FindPreviousCommand = new RelayCommand(_ => FindPrevious(), _ => IsSearchOpen && _matches.Count > 0);
        MoveUpCommand = new RelayCommand(_ => MoveSelected(-1), _ => CanMoveUp);
        MoveDownCommand = new RelayCommand(_ => MoveSelected(1), _ => CanMoveDown);
    }

    public ObservableCollection<BaseNode> Roots { get; }
    public ObservableCollection<BaseNode> FlatItems { get; } = new();

    /// <summary>Fired after a full FlatItems rebuild (not after incremental expand/collapse).</summary>
    public event Action? ListRebuilt;

    public bool IsSearchOpen
    {
        get => _isSearchOpen;
        private set
        {
            if (_isSearchOpen == value) return;
            _isSearchOpen = value;
            OnPropertyChanged();
            UpdateCommands();
        }
    }

    public string SearchText
    {
        get => _searchText;
        set
        {
            var next = value ?? "";
            if (_searchText == next) return;
            _searchText = next;
            OnPropertyChanged();
            RebuildFlat(keepSelection: false);
            SelectCurrentOrFirstMatch();
            UpdateCommands();
        }
    }

    public string MatchStatus
    {
        get
        {
            if (!IsSearchOpen || string.IsNullOrWhiteSpace(SearchText))
                return "";
            if (_matches.Count == 0)
                return "Нет совпадений";
            return $"{_matchIndex + 1} из {_matches.Count}";
        }
    }

    public BaseNode? Selected
    {
        get => _selected;
        set
        {
            if (_selected == value) return;
            if (_selected != null) _selected.IsSelected = false;
            _selected = value;
            if (_selected != null)
            {
                _selected.IsSelected = true;
                _lastSelectedId = _selected.Id;
            }
            OnPropertyChanged();
            OnPropertyChanged(nameof(FavoriteMenuHeader));
            UpdateStatusBar(_selected);
            UpdateCommands();

            if (_matches.Count > 0 && _selected != null)
            {
                var idx = _matches.IndexOf(_selected);
                if (idx >= 0 && idx != _matchIndex)
                {
                    _matchIndex = idx;
                    OnPropertyChanged(nameof(MatchStatus));
                }
            }
        }
    }

    public string StatusConnect
    {
        get => _statusConnect;
        private set { if (_statusConnect != value) { _statusConnect = value; OnPropertyChanged(); } }
    }

    public string StatusMeta
    {
        get => _statusMeta;
        private set { if (_statusMeta != value) { _statusMeta = value; OnPropertyChanged(); } }
    }

    public string StatusToolTip
    {
        get => _statusToolTip;
        private set { if (_statusToolTip != value) { _statusToolTip = value; OnPropertyChanged(); } }
    }

    /// <summary>True while client process is starting (WaitForInputIdle).</summary>
    public bool IsLaunching
    {
        get => _isLaunching;
        private set
        {
            if (_isLaunching == value) return;
            _isLaunching = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(StatusBarVisible));
            UpdateCommands();
        }
    }

    /// <summary>Status bar stays visible during launch even if the user hid it.</summary>
    public bool StatusBarVisible => _showStatusBar || _isLaunching;

    public void BeginLaunch(string displayName)
    {
        var name = string.IsNullOrWhiteSpace(displayName) ? "информационной базы" : displayName.Trim();
        IsLaunching = true;
        StatusConnect = "Запуск: " + name + "…";
        StatusMeta = "";
        StatusToolTip = StatusConnect;
    }

    public void EndLaunch()
    {
        if (!IsLaunching) return;
        IsLaunching = false;
        UpdateStatusBar(Selected);
    }

    private void UpdateStatusBar(BaseNode? node)
    {
        if (_isLaunching)
            return;

        // Favorites-only / recent-only with nothing to show — hint in status (not a modal).
        if (ShowFavoritesOnly && !FlatItems.Any(n => !n.IsGroup && !n.IsRootHeader))
        {
            StatusConnect = "Нет избранных";
            StatusMeta = "";
            StatusToolTip = "Нет избранных";
            return;
        }

        if (ShowRecentOnly && !FlatItems.Any(n => !n.IsGroup && !n.IsRootHeader))
        {
            StatusConnect = "Нет последних выбранных";
            StatusMeta = "";
            StatusToolTip = "Нет последних выбранных";
            return;
        }

        if (node is null || node.IsRootHeader)
        {
            StatusConnect = "";
            StatusMeta = "";
            StatusToolTip = "";
            return;
        }

        if (node.IsGroup)
        {
            var path = string.IsNullOrWhiteSpace(node.GroupPath) ? "/" : node.GroupPath;
            var groups = CountGroups(node);
            var bases = CountInfoBases(node);
            StatusConnect = FormatGroupContents(groups, bases);
            StatusMeta = "";
            StatusToolTip = string.Join(Environment.NewLine, new[]
            {
                $"Группа \"{node.Title}\"",
                "Путь: " + path,
                FormatGroupContents(groups, bases),
                string.IsNullOrWhiteSpace(node.Comment) ? null : "Комментарий: " + node.Comment.Trim()
            }.Where(s => !string.IsNullOrEmpty(s))!);
            return;
        }

        StatusConnect = node.ConnectString;
        var mode = ClientAppModeText.ToDisplay(node.AppMode);
        var version = string.IsNullOrWhiteSpace(node.Version)
            ? "Версия авто"
            : "Версия " + node.Version.Trim();
        StatusMeta = mode + "  ·  " + version;
        StatusToolTip = string.Join(Environment.NewLine, new[]
        {
            string.IsNullOrWhiteSpace(node.ConnectString) ? null : "Подключение: " + node.ConnectString,
            "Режим: " + mode,
            version
        }.Where(s => !string.IsNullOrEmpty(s))!);
    }

    private static int CountInfoBases(BaseNode node)
    {
        var count = 0;
        foreach (var child in node.Children)
        {
            if (child.IsGroup)
                count += CountInfoBases(child);
            else if (!child.IsRootHeader)
                count++;
        }
        return count;
    }

    private static int CountGroups(BaseNode node)
    {
        var count = 0;
        foreach (var child in node.Children)
        {
            if (!child.IsGroup) continue;
            count++;
            count += CountGroups(child);
        }
        return count;
    }

    private static string FormatGroupContents(int groups, int bases)
    {
        if (groups > 0)
            return $"{FormatGroupCount(groups)}, {FormatBaseCount(bases)}";
        return FormatBaseCount(bases);
    }

    private static string FormatGroupCount(int count)
    {
        var mod10 = count % 10;
        var mod100 = count % 100;
        if (mod10 == 1 && mod100 != 11)
            return $"{count} группа";
        if (mod10 is >= 2 and <= 4 && (mod100 < 12 || mod100 > 14))
            return $"{count} группы";
        return $"{count} групп";
    }

    private static string FormatBaseCount(int count)
    {
        var mod10 = count % 10;
        var mod100 = count % 100;
        if (mod10 == 1 && mod100 != 11)
            return $"{count} информационная база";
        if (mod10 is >= 2 and <= 4 && (mod100 < 12 || mod100 > 14))
            return $"{count} информационные базы";
        return $"{count} информационных баз";
    }

    public bool DisplayAsTree
    {
        get => _displayAsTree;
        set
        {
            if (_displayAsTree == value) return;
            _displayAsTree = value;
            OnPropertyChanged();
            RebuildFlat(keepSelection: true);
        }
    }

    public bool ShowConfigurator
    {
        get => _showConfigurator;
        private set
        {
            if (_showConfigurator == value) return;
            _showConfigurator = value;
            OnPropertyChanged();
        }
    }

    public bool ShowAbout
    {
        get => _showAbout;
        private set
        {
            if (_showAbout == value) return;
            _showAbout = value;
            OnPropertyChanged();
        }
    }

    public bool ShowStatusBar
    {
        get => _showStatusBar;
        private set
        {
            if (_showStatusBar == value) return;
            _showStatusBar = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(StatusBarVisible));
        }
    }

    public bool AllowEditInfoBaseList
    {
        get => _allowEditInfoBaseList;
        private set
        {
            if (_allowEditInfoBaseList == value) return;
            _allowEditInfoBaseList = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(CanReorder));
            OnPropertyChanged(nameof(CanMoveUp));
            OnPropertyChanged(nameof(CanMoveDown));
            CommandManager.InvalidateRequerySuggested();
        }
    }

    public ListSortMode SortMode
    {
        get => _sortMode;
        private set
        {
            if (_sortMode == value) return;
            _sortMode = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(CanReorder));
            OnPropertyChanged(nameof(CanMoveUp));
            OnPropertyChanged(nameof(CanMoveDown));
            CommandManager.InvalidateRequerySuggested();
        }
    }

    /// <summary>Apply prefs after Settings dialog OK (reloads tree with new sort mode).</summary>
    public void ApplySettingsFromPrefs()
    {
        ShowConfigurator = _prefs.ShowConfigurator;
        ShowAbout = _prefs.ShowAbout;
        ShowStatusBar = _prefs.ShowStatusBar;
        AllowEditInfoBaseList = _prefs.AllowEditInfoBaseList;
        SortMode = _prefs.SortMode;
        _displayAsTree = _prefs.DisplayAsTree;
        OnPropertyChanged(nameof(DisplayAsTree));
        RecentBases.Normalize(_prefs);
        RememberRecentCount = _prefs.RememberRecentCount;
        SyncRecentFromPrefs();
        ReloadFromDisk(Selected?.Id);
        UpdateCommands();
    }

    /// <summary>Refresh F9 / PKM after the recent list changed outside Settings OK.</summary>
    public void SyncRecentFromPrefs()
    {
        OnPropertyChanged(nameof(CanShowRecentOnly));
        if (ShowRecentOnly && !CanShowRecentOnly)
            ShowRecentOnly = false;
        else if (ShowRecentOnly)
            RebuildFlat(keepSelection: true);
        UpdateCommands();
    }

    public int RememberRecentCount
    {
        get => _rememberRecentCount;
        private set
        {
            var next = RecentBases.ClampCount(value);
            if (_rememberRecentCount == next) return;
            _rememberRecentCount = next;
            OnPropertyChanged();
            OnPropertyChanged(nameof(CanShowRecentOnly));
            if (_rememberRecentCount <= 0 && _showRecentOnly)
                ShowRecentOnly = false;
            CommandManager.InvalidateRequerySuggested();
        }
    }

    /// <summary>F9 / PKM: remembering last selected is on (count &gt; 0). Empty history still allowed.</summary>
    public bool CanShowRecentOnly => _rememberRecentCount > 0;

    public bool CanLaunch
    {
        get => _canLaunch;
        private set { if (_canLaunch != value) { _canLaunch = value; OnPropertyChanged(); } }
    }

    /// <summary>Info-base row (not group): maintenance / cache actions.</summary>
    public bool CanMaintain
    {
        get => _canMaintain;
        private set { if (_canMaintain != value) { _canMaintain = value; OnPropertyChanged(); } }
    }

    public bool CanEdit
    {
        get => _canEdit;
        private set { if (_canEdit != value) { _canEdit = value; OnPropertyChanged(); } }
    }

    public bool CanDelete
    {
        get => _canDelete;
        private set { if (_canDelete != value) { _canDelete = value; OnPropertyChanged(); } }
    }

    /// <summary>Manual order (sort-by-name off), list editable, and not filtering.</summary>
    public bool CanReorder =>
        !_isLaunching && _allowEditInfoBaseList && _sortMode == ListSortMode.Manual && !IsViewNarrowed
        && !ShowRecentOnly;

    public bool CanMoveUp => CanMoveSelected(-1);
    public bool CanMoveDown => CanMoveSelected(1);

    public string FavoriteMenuHeader =>
        Selected is { IsFavorite: true } ? "Убрать из избранного" : "В избранное";

    /// <summary>Stock caption; F8/F9 append a session-filter suffix.</summary>
    public const string BaseWindowTitle = "Запуск 1С:Предприятия";

    public string WindowTitle =>
        ShowRecentOnly ? BaseWindowTitle + " — последние выбранные"
        : ShowFavoritesOnly ? BaseWindowTitle + " — избранные"
        : BaseWindowTitle;

    /// <summary>
    /// Session-only filter (IS1): like search — keep folders that contain favorites
    /// and the favorites themselves. Not stored in ui.json; always off at startup.
    /// </summary>
    public bool ShowFavoritesOnly
    {
        get => _showFavoritesOnly;
        set
        {
            if (_showFavoritesOnly == value) return;
            if (value && _showRecentOnly)
            {
                _showRecentOnly = false;
                OnPropertyChanged(nameof(ShowRecentOnly));
            }

            _showFavoritesOnly = value;
            OnPropertyChanged();
            NotifyNarrowedViewChanged();
        }
    }

    /// <summary>
    /// Session-only filter (F2): flat MRU of last launched bases. Not stored in ui.json.
    /// Mutually exclusive with <see cref="ShowFavoritesOnly"/>.
    /// </summary>
    public bool ShowRecentOnly
    {
        get => _showRecentOnly;
        set
        {
            if (value && !CanShowRecentOnly)
                value = false;
            if (_showRecentOnly == value) return;
            if (value && _showFavoritesOnly)
            {
                _showFavoritesOnly = false;
                OnPropertyChanged(nameof(ShowFavoritesOnly));
            }

            _showRecentOnly = value;
            OnPropertyChanged();
            NotifyNarrowedViewChanged();
        }
    }

    public void ToggleFavoritesOnly() => ShowFavoritesOnly = !ShowFavoritesOnly;

    public void ToggleRecentOnly()
    {
        if (!ShowRecentOnly && !CanShowRecentOnly)
            return;
        ShowRecentOnly = !ShowRecentOnly;
    }

    private void NotifyNarrowedViewChanged()
    {
        OnPropertyChanged(nameof(CanReorder));
        OnPropertyChanged(nameof(CanMoveUp));
        OnPropertyChanged(nameof(CanMoveDown));
        OnPropertyChanged(nameof(WindowTitle));

        var keepId = Selected?.Id;
        if (!ShowFavoritesOnly && !ShowRecentOnly && !string.IsNullOrWhiteSpace(keepId))
            ExpandPathTo(Roots, keepId);

        RebuildFlat(keepSelection: true, preferredId: keepId);
        UpdateStatusBar(Selected);
        CommandManager.InvalidateRequerySuggested();
    }

    public ICommand ToggleGroupCommand { get; private set; } = null!;
    public ICommand ToggleFavoriteCommand { get; private set; } = null!;
    public ICommand OpenSearchCommand { get; private set; } = null!;
    public ICommand CloseSearchCommand { get; private set; } = null!;
    public ICommand FindNextCommand { get; private set; } = null!;
    public ICommand FindPreviousCommand { get; private set; } = null!;
    public ICommand MoveUpCommand { get; private set; } = null!;
    public ICommand MoveDownCommand { get; private set; } = null!;

    public event PropertyChangedEventHandler? PropertyChanged;

    public void OpenSearch()
    {
        IsSearchOpen = true;
    }

    public void CloseSearch()
    {
        if (!IsSearchOpen) return;
        var keepId = Selected?.Id;
        IsSearchOpen = false;
        if (_searchText.Length > 0)
        {
            _searchText = "";
            OnPropertyChanged(nameof(SearchText));
        }

        // Filtering shows matches without setting IsExpanded; restore the path
        // so keepId stays visible (otherwise RebuildFlat falls back to first row).
        if (!string.IsNullOrWhiteSpace(keepId))
            ExpandPathTo(Roots, keepId);

        RebuildFlat(keepSelection: true, preferredId: keepId);
        _matches.Clear();
        _matchIndex = -1;
        OnPropertyChanged(nameof(MatchStatus));
        CommandManager.InvalidateRequerySuggested();
    }

    public void FindNext()
    {
        if (_matches.Count == 0) return;
        _matchIndex = (_matchIndex + 1) % _matches.Count;
        Selected = _matches[_matchIndex];
        OnPropertyChanged(nameof(MatchStatus));
    }

    public void FindPrevious()
    {
        if (_matches.Count == 0) return;
        _matchIndex = (_matchIndex - 1 + _matches.Count) % _matches.Count;
        Selected = _matches[_matchIndex];
        OnPropertyChanged(nameof(MatchStatus));
    }

    private bool IsSearchFiltering => IsSearchOpen && !string.IsNullOrWhiteSpace(SearchText);

    /// <summary>Search text and/or favorites-only mode narrow the visible tree/list.</summary>
    private bool IsViewNarrowed => IsSearchFiltering || ShowFavoritesOnly || ShowRecentOnly;

    private void UpdateCommands()
    {
        var n = Selected;
        CanLaunch = !_isLaunching && n is { IsGroup: false };
        CanMaintain = !_isLaunching && n is { IsGroup: false, IsRootHeader: false };
        // Stock: Изменить works for local bases and groups (rename).
        CanEdit = !_isLaunching && _allowEditInfoBaseList && n is { IsExternal: false, IsRootHeader: false };
        CanDelete = !_isLaunching && _allowEditInfoBaseList && n is not null && !n.IsRootHeader && !n.IsExternal;
        OnPropertyChanged(nameof(CanReorder));
        OnPropertyChanged(nameof(CanMoveUp));
        OnPropertyChanged(nameof(CanMoveDown));
        CommandManager.InvalidateRequerySuggested();
    }

    /// <summary>
    /// Whether manual reorder of <paramref name="source"/> relative to <paramref name="target"/>
    /// is allowed (same favorite block, not External, peers share a reorder scope).
    /// </summary>
    public bool CanReorderRelative(BaseNode source, BaseNode target)
    {
        if (!CanReorder || source.IsRootHeader || target.IsRootHeader)
            return false;
        if (source.Id.Equals(target.Id, StringComparison.OrdinalIgnoreCase))
            return false;
        if (source.IsExternal || target.IsExternal)
            return false;
        // Favorites stay a top block: no dragging across favorite / non-favorite.
        if (source.IsFavorite != target.IsFavorite)
            return false;

        var peers = GetReorderPeers(source);
        if (peers.Count == 0)
            return false;

        var from = peers.FindIndex(n => n.Id.Equals(source.Id, StringComparison.OrdinalIgnoreCase));
        var to = peers.FindIndex(n => n.Id.Equals(target.Id, StringComparison.OrdinalIgnoreCase));
        return from >= 0 && to >= 0;
    }

    /// <summary>
    /// Places <paramref name="source"/> before/after <paramref name="target"/> among peers
    /// (same folder in tree; all bases in list). Blocks crossing favorite / non-favorite.
    /// </summary>
    public bool TryReorderRelative(BaseNode source, BaseNode target, bool placeAfter)
    {
        if (!CanReorderRelative(source, target))
            return false;

        var peers = GetReorderPeers(source);
        var from = peers.FindIndex(n => n.Id.Equals(source.Id, StringComparison.OrdinalIgnoreCase));
        var to = peers.FindIndex(n => n.Id.Equals(target.Id, StringComparison.OrdinalIgnoreCase));

        peers.RemoveAt(from);
        if (from < to)
            to--;

        var insertAt = placeAfter ? to + 1 : to;
        if (insertAt < 0) insertAt = 0;
        if (insertAt > peers.Count) insertAt = peers.Count;
        peers.Insert(insertAt, source);

        if (!IbasesStore.TryApplyOrder(
                peers.Select(n => n.Id).ToList(),
                treeMode: DisplayAsTree))
            return false;

        ReloadFromDisk(source.Id);
        return true;
    }

    public bool MoveSelected(int delta)
    {
        if (!CanMoveSelected(delta) || Selected is null)
            return false;

        var peers = GetReorderPeers(Selected);
        var index = peers.FindIndex(n => n.Id.Equals(Selected.Id, StringComparison.OrdinalIgnoreCase));
        var swapWith = peers[index + delta];
        return TryReorderRelative(Selected, swapWith, placeAfter: delta > 0);
    }

    private bool CanMoveSelected(int delta)
    {
        if (!CanReorder || Selected is null || Selected.IsRootHeader || Selected.IsExternal)
            return false;

        var peers = GetReorderPeers(Selected);
        var index = peers.FindIndex(n => n.Id.Equals(Selected.Id, StringComparison.OrdinalIgnoreCase));
        if (index < 0)
            return false;

        var neighbor = index + delta;
        if (neighbor < 0 || neighbor >= peers.Count)
            return false;

        return peers[index].IsFavorite == peers[neighbor].IsFavorite;
    }

    private List<BaseNode> GetReorderPeers(BaseNode node)
    {
        // Only local (!External) peers — CommonInfoBases rows must not enter TryApplyOrder
        // (local ibases.v8i has no such IDs → silent membership fail). B4.
        if (!DisplayAsTree)
        {
            var bases = new List<BaseNode>();
            CollectBases(Roots, bases);
            return Ordered(bases.Where(n => !n.IsExternal)).ToList();
        }

        var siblings = FindSiblingList(node);
        return siblings == null
            ? new List<BaseNode>()
            : Ordered(siblings.Where(n => !n.IsRootHeader && !n.IsExternal)).ToList();
    }

    private IList<BaseNode>? FindSiblingList(BaseNode node)
    {
        if (Roots.Any(r => r.Id.Equals(node.Id, StringComparison.OrdinalIgnoreCase)))
            return Roots;

        foreach (var root in Roots)
        {
            var found = FindSiblingListIn(root, node);
            if (found != null)
                return found;
        }

        return null;
    }

    private static IList<BaseNode>? FindSiblingListIn(BaseNode parent, BaseNode node)
    {
        if (parent.Children.Any(c => c.Id.Equals(node.Id, StringComparison.OrdinalIgnoreCase)))
            return parent.Children;

        foreach (var child in parent.Children)
        {
            if (!child.IsGroup) continue;
            var found = FindSiblingListIn(child, node);
            if (found != null)
                return found;
        }

        return null;
    }

    private static bool CanToggleFavorite(BaseNode? node)
        => node is { IsGroup: false, IsRootHeader: false };

    private void ToggleFavorite(BaseNode? node)
    {
        if (!CanToggleFavorite(node)) return;

        node!.IsFavorite = !node.IsFavorite;

        var ids = _prefs.FavoriteIds ??= new List<string>();
        if (node.IsFavorite)
        {
            if (!ids.Exists(x => x.Equals(node.Id, StringComparison.OrdinalIgnoreCase)))
                ids.Add(node.Id);
        }
        else
        {
            ids.RemoveAll(x => x.Equals(node.Id, StringComparison.OrdinalIgnoreCase));
        }

        _prefs.Save();
        RebuildFlat(keepSelection: true);
        OnPropertyChanged(nameof(FavoriteMenuHeader));
    }

    /// <summary>Persists list icon for an info base in UI-prefs (F1). Null key → stock Database.png.</summary>
    public void SetBaseIcon(BaseNode node, string? iconKey)
    {
        if (node.IsGroup || node.IsRootHeader)
            return;

        _prefs.SetBaseIconKey(node.Id, iconKey);
        var canonical = IbIconCatalog.CanonicalKey(iconKey);
        node.IconKey = canonical != null && IbIconCatalog.IsKnownKey(canonical) ? canonical : null;
        _prefs.Save();
    }

    private void SelectLastLaunchedOrFirst()
    {
        CollapseAllGroups(Roots);

        var id = _prefs.LastLaunchedId;
        if (string.IsNullOrWhiteSpace(id) || !ExpandPathTo(Roots, id))
        {
            if (!TryFindFirstInfoBaseId(Roots, out id))
            {
                RebuildFlat(keepSelection: false);
                Selected = FlatItems.FirstOrDefault(x => !x.IsRootHeader);
                return;
            }

            ExpandPathTo(Roots, id);
        }

        RebuildFlat(keepSelection: false, preferredId: id);
    }

    private static void CollapseAllGroups(IEnumerable<BaseNode> nodes)
    {
        foreach (var node in nodes)
        {
            if (!node.IsGroup) continue;
            node.IsExpanded = false;
            CollapseAllGroups(node.Children);
        }
    }

    private static bool ExpandPathTo(IEnumerable<BaseNode> nodes, string id)
    {
        foreach (var node in nodes)
        {
            if (node.Id.Equals(id, StringComparison.OrdinalIgnoreCase))
                return true;

            if (node.IsGroup && ExpandPathTo(node.Children, id))
            {
                node.IsExpanded = true;
                return true;
            }
        }

        return false;
    }

    private bool TryFindFirstInfoBaseId(IEnumerable<BaseNode> nodes, out string id)
    {
        foreach (var node in Ordered(nodes))
        {
            if (!node.IsGroup)
            {
                id = node.Id;
                return true;
            }

            if (TryFindFirstInfoBaseId(node.Children, out id))
                return true;
        }

        id = "";
        return false;
    }

    public void RememberLastLaunched(BaseNode node)
    {
        if (node.IsGroup) return;
        _prefs.LastLaunchedId = node.Id;
        RecentBases.Remember(_prefs, node.Id);
        _prefs.Save();
        if (ShowRecentOnly)
            RebuildFlat(keepSelection: true, preferredId: node.Id);
    }

    public void ForgetRecent(string? id)
    {
        RecentBases.Remove(_prefs, id);
        if (ShowRecentOnly)
            RebuildFlat(keepSelection: true);
    }

    public void ReloadFromDisk(string? selectId = null)
    {
        var expanded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        CollectExpandedIds(Roots, expanded);

        var id = selectId ?? Selected?.Id;
        // Keep External=1 cache for offline (stock); ScheduleCommonMerge syncs or purges.
        _listDocument = IbasesStore.LoadRepaired();
        ApplyLoadedTree(BaseListService.BuildTree(_listDocument, _prefs), id, expanded);
        ScheduleCommonMerge();
    }

    /// <summary>Saves the selected info-base as a single-section .v8i link file.</summary>
    public bool TrySaveSelectedLink(string targetPath)
    {
        if (Selected is not { IsGroup: false, IsRootHeader: false } node)
            return false;
        return BaseListService.TryWriteLinkFile(_listDocument, node.Id, targetPath);
    }

    /// <summary>
    /// Stock-like CommonInfoBases sync (B9):
    /// empty list → drop External=1 from local ibases.v8i;
    /// non-empty → refresh External cache only after a successful read (keep old cache offline).
    /// </summary>
    private void ScheduleCommonMerge()
    {
        var generation = Interlocked.Increment(ref _mergeGeneration);
        var prefs = _prefs;
        var cachedSnapshot = BaseListService.CloneDocument(_listDocument);

        _ = Task.Run(() =>
        {
            try
            {
                var cfg = StartCfgReader.Load();
                var dispatcher = Application.Current?.Dispatcher;
                if (dispatcher is null)
                    return;

                if (cfg.CommonInfoBases.Count == 0)
                {
                    dispatcher.BeginInvoke(() =>
                    {
                        if (generation != _mergeGeneration)
                            return;

                        if (BaseListService.RemoveExternalSections(_listDocument) <= 0)
                            return;

                        IbasesStore.Save(_listDocument);
                        var expanded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        CollectExpandedIds(Roots, expanded);
                        ApplyLoadedTree(
                            BaseListService.BuildTree(_listDocument, prefs),
                            Selected?.Id,
                            expanded);
                    }, DispatcherPriority.Background);
                    return;
                }

                var fresh = BaseListService.CloneDocument(cachedSnapshot);
                BaseListService.RemoveExternalSections(fresh);
                var added = BaseListService.AppendCommonInfoBases(
                    fresh,
                    cfg.CommonInfoBases,
                    BaseListService.DefaultCommonTimeoutMs);
                if (added <= 0)
                    return; // keep on-screen / on-disk External=1 cache (offline)

                var tree = BaseListService.BuildTree(fresh, prefs);
                dispatcher.BeginInvoke(() =>
                {
                    if (generation != _mergeGeneration)
                        return;

                    IbasesStore.Save(fresh);
                    var expanded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    CollectExpandedIds(Roots, expanded);
                    _listDocument = fresh;
                    ApplyLoadedTree(tree, Selected?.Id, expanded);
                }, DispatcherPriority.Background);
            }
            catch
            {
                // Best-effort: cached local list (incl. External) already shown.
            }
        });
    }

    private void ApplyLoadedTree(
        ObservableCollection<BaseNode> loaded,
        string? selectId,
        HashSet<string>? expanded)
    {
        Roots.Clear();
        foreach (var root in loaded)
            Roots.Add(root);

        if (expanded is { Count: > 0 })
            ApplyExpandedIds(Roots, expanded);
        if (!string.IsNullOrWhiteSpace(selectId))
            ExpandPathTo(Roots, selectId);

        RebuildFlat(keepSelection: false, preferredId: selectId);
    }

    /// <summary>
    /// Stock-like neighbor after delete: next surviving row, else previous.
    /// </summary>
    public string? GetNeighborIdAfterRemoval(BaseNode removed)
    {
        var index = -1;
        for (var i = 0; i < FlatItems.Count; i++)
        {
            if (FlatItems[i].Id.Equals(removed.Id, StringComparison.OrdinalIgnoreCase))
            {
                index = i;
                break;
            }
        }

        if (index < 0)
            return null;

        var removedIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { removed.Id };
        if (removed.IsGroup)
            CollectDescendantIds(removed, removedIds);

        for (var i = index + 1; i < FlatItems.Count; i++)
        {
            if (!removedIds.Contains(FlatItems[i].Id))
                return FlatItems[i].Id;
        }

        for (var i = index - 1; i >= 0; i--)
        {
            if (!removedIds.Contains(FlatItems[i].Id))
                return FlatItems[i].Id;
        }

        return null;
    }

    private static void CollectDescendantIds(BaseNode node, ISet<string> ids)
    {
        foreach (var child in node.Children)
        {
            ids.Add(child.Id);
            if (child.Children.Count > 0)
                CollectDescendantIds(child, ids);
        }
    }

    private static void CollectExpandedIds(IEnumerable<BaseNode> nodes, ISet<string> ids)
    {
        foreach (var node in nodes)
        {
            if (node.IsGroup && node.IsExpanded)
                ids.Add(node.Id);
            if (node.Children.Count > 0)
                CollectExpandedIds(node.Children, ids);
        }
    }

    private static void ApplyExpandedIds(IEnumerable<BaseNode> nodes, ISet<string> ids)
    {
        foreach (var node in nodes)
        {
            if (node.IsGroup && ids.Contains(node.Id))
                node.IsExpanded = true;
            if (node.Children.Count > 0)
                ApplyExpandedIds(node.Children, ids);
        }
    }

    public void ToggleGroup(BaseNode group)
    {
        if (!group.IsGroup) return;

        // While narrowed (search / favorites-only), visibility ignores IsExpanded — only remember the flag.
        if (!DisplayAsTree || IsViewNarrowed)
        {
            group.IsExpanded = !group.IsExpanded;
            return;
        }

        var index = FlatItems.IndexOf(group);
        if (index < 0)
        {
            group.IsExpanded = !group.IsExpanded;
            RebuildFlat(keepSelection: true);
            return;
        }

        if (group.IsExpanded)
        {
            group.IsExpanded = false;
            if (Selected != null && IsDescendant(group, Selected))
                Selected = group;
            RemoveVisibleDescendants(index);
        }
        else
        {
            group.IsExpanded = true;
            InsertVisibleChildren(group, index);
        }
    }

    private void RemoveVisibleDescendants(int groupIndex)
    {
        var depth = FlatItems[groupIndex].Depth;
        var i = groupIndex + 1;
        while (i < FlatItems.Count && FlatItems[i].Depth > depth)
            FlatItems.RemoveAt(i);
    }

    private void InsertVisibleChildren(BaseNode group, int groupIndex)
    {
        var insertAt = groupIndex + 1;
        foreach (var child in Ordered(group.Children))
            insertAt = InsertVisibleSubtree(child, group.Depth + 1, insertAt);
    }

    private int InsertVisibleSubtree(BaseNode node, int depth, int insertAt)
    {
        node.Depth = depth;
        FlatItems.Insert(insertAt, node);
        insertAt++;

        if (node.IsGroup && node.IsExpanded)
        {
            foreach (var child in Ordered(node.Children))
                insertAt = InsertVisibleSubtree(child, depth + 1, insertAt);
        }

        return insertAt;
    }

    private static bool IsDescendant(BaseNode ancestor, BaseNode node)
    {
        foreach (var child in ancestor.Children)
        {
            if (ReferenceEquals(child, node) || IsDescendant(child, node))
                return true;
        }

        return false;
    }

    private void SelectCurrentOrFirstMatch()
    {
        RebuildMatches();
        if (_matches.Count == 0)
        {
            _matchIndex = -1;
            if (Selected != null && FlatItems.All(x => x.Id != Selected.Id))
                Selected = FlatItems.FirstOrDefault();
            OnPropertyChanged(nameof(MatchStatus));
            CommandManager.InvalidateRequerySuggested();
            return;
        }

        if (Selected != null)
        {
            var idx = _matches.IndexOf(Selected);
            if (idx >= 0)
            {
                _matchIndex = idx;
                OnPropertyChanged(nameof(MatchStatus));
                CommandManager.InvalidateRequerySuggested();
                return;
            }
        }

        _matchIndex = 0;
        Selected = _matches[0];
        OnPropertyChanged(nameof(MatchStatus));
        CommandManager.InvalidateRequerySuggested();
    }

    private void RebuildMatches()
    {
        _matches.Clear();
        if (!IsSearchFiltering) return;
        foreach (var item in FlatItems)
        {
            if (!item.IsGroup && !item.IsRootHeader && MatchesSearchText(item))
                _matches.Add(item);
        }
    }

    private void RebuildFlat(bool keepSelection, string? preferredId = null)
    {
        var keepId = preferredId ?? (keepSelection ? (Selected?.Id ?? _lastSelectedId) : null);

        FlatItems.Clear();
        if (ShowRecentOnly)
            AppendRecentList();
        else if (!DisplayAsTree)
            AppendFlatList();
        else
        {
            foreach (var root in Ordered(Roots))
                AppendVisible(root, 0);
        }

        RebuildMatches();

        BaseNode? restored;
        if (keepId != null)
        {
            restored = FlatItems.FirstOrDefault(x =>
                           x.Id.Equals(keepId, StringComparison.OrdinalIgnoreCase))
                       ?? FirstSelectable();
        }
        else if (Selected != null && FlatItems.Any(x => x.Id == Selected.Id))
        {
            restored = Selected;
        }
        else if (keepSelection)
        {
            // Empty F8/F9 clears Selected; when the list is shown again, pick a row
            // so 1С / Конфигуратор / Изменить / Удалить do not stay disabled.
            restored = FirstSelectable();
        }
        else
        {
            restored = Selected;
        }

        if (!ReferenceEquals(Selected, restored))
            Selected = restored;

        OnPropertyChanged(nameof(MatchStatus));
        // Selection stays null only when the visible list has no row to select.
        if (!_isLaunching)
            UpdateStatusBar(Selected);
        CommandManager.InvalidateRequerySuggested();
        ListRebuilt?.Invoke();
    }

    private BaseNode? FirstSelectable()
        => FlatItems.FirstOrDefault(x => !x.IsGroup)
           ?? FlatItems.FirstOrDefault(x => !x.IsRootHeader);

    /// <summary>
    /// Flat list mode: all IBs across folders, then one global sort
    /// (favorites first — not only within each group).
    /// </summary>
    private void AppendFlatList()
    {
        var bases = new List<BaseNode>();
        CollectBases(Roots, bases);

        foreach (var node in Ordered(bases))
        {
            if (!LeafPassesFilters(node))
                continue;

            node.Depth = 0;
            FlatItems.Add(node);
        }
    }

    private static void CollectBases(IEnumerable<BaseNode> nodes, List<BaseNode> dest)
    {
        foreach (var node in nodes)
        {
            if (node.IsGroup || node.IsRootHeader)
                CollectBases(node.Children, dest);
            else
                dest.Add(node);
        }
    }

    private void AppendVisible(BaseNode node, int depth)
    {
        // Search / favorites-only: same pattern — keep ancestors of matching leaves.
        if (IsViewNarrowed && !ShouldShowNarrowed(node))
            return;

        node.Depth = depth;
        FlatItems.Add(node);

        var showChildren = node.IsGroup && (IsViewNarrowed
            ? HasPassingDescendant(node)
            : node.IsExpanded);

        if (showChildren)
        {
            foreach (var child in Ordered(node.Children))
                AppendVisible(child, depth + 1);
        }
    }

    private bool ShouldShowNarrowed(BaseNode node)
    {
        if (node.IsGroup || node.IsRootHeader)
            return HasPassingDescendant(node);
        return LeafPassesFilters(node);
    }

    private bool LeafPassesFilters(BaseNode node)
    {
        if (node.IsGroup || node.IsRootHeader)
            return false;
        if (ShowFavoritesOnly && !node.IsFavorite)
            return false;
        if (ShowRecentOnly && !IsRecentId(node.Id))
            return false;
        if (IsSearchFiltering && !MatchesSearchText(node))
            return false;
        return true;
    }

    /// <summary>Recent-only: flat MRU, last launch first. Tree/sort settings ignored.</summary>
    private void AppendRecentList()
    {
        if (_prefs.RecentIds is not { Count: > 0 })
            return;

        foreach (var id in _prefs.RecentIds)
        {
            if (!TryFindNode(Roots, id, out var node) || node is null)
                continue;
            if (node.IsGroup || node.IsRootHeader)
                continue;
            if (IsSearchFiltering && !MatchesSearchText(node))
                continue;

            node.Depth = 0;
            FlatItems.Add(node);
        }
    }

    private bool IsRecentId(string? id)
    {
        if (string.IsNullOrWhiteSpace(id) || _prefs.RecentIds is null)
            return false;
        return _prefs.RecentIds.Exists(x => x.Equals(id, StringComparison.OrdinalIgnoreCase));
    }

    private static bool TryFindNode(IEnumerable<BaseNode> nodes, string id, out BaseNode? found)
    {
        foreach (var node in nodes)
        {
            if (node.Id.Equals(id, StringComparison.OrdinalIgnoreCase))
            {
                found = node;
                return true;
            }

            if (TryFindNode(node.Children, id, out found))
                return true;
        }

        found = null;
        return false;
    }

    private bool MatchesSearchText(BaseNode node)
    {
        var q = SearchText.Trim();
        return KeyboardLayoutFold.Matches(node.Title, q)
               || KeyboardLayoutFold.Matches(node.ConnectString, q)
               || KeyboardLayoutFold.Matches(node.Comment, q);
    }

    private bool HasPassingDescendant(BaseNode node)
    {
        foreach (var child in node.Children)
        {
            if (child.IsGroup || child.IsRootHeader)
            {
                if (HasPassingDescendant(child))
                    return true;
            }
            else if (LeafPassesFilters(child))
            {
                return true;
            }
        }

        return false;
    }

    private IEnumerable<BaseNode> Ordered(IEnumerable<BaseNode> nodes)
    {
        var query = nodes.OrderByDescending(n => n.IsFavorite);
        if (_sortMode == ListSortMode.ByName)
            return query.ThenBy(n => n.Title, StringComparer.CurrentCultureIgnoreCase);

        // Manual: list mode uses OrderInList; tree uses OrderInTree.
        return DisplayAsTree
            ? query.ThenBy(n => n.OrderInTree)
                .ThenBy(n => n.OrderInList)
                .ThenBy(n => n.Title, StringComparer.CurrentCultureIgnoreCase)
            : query.ThenBy(n => n.OrderInList)
                .ThenBy(n => n.OrderInTree)
                .ThenBy(n => n.Title, StringComparer.CurrentCultureIgnoreCase);
    }

    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public sealed class RelayCommand : ICommand
{
    private readonly Action<object?> _execute;
    private readonly Func<object?, bool>? _can;

    public RelayCommand(Action<object?> execute, Func<object?, bool>? can = null)
    {
        _execute = execute;
        _can = can;
    }

    public bool CanExecute(object? parameter) => _can?.Invoke(parameter) ?? true;
    public void Execute(object? parameter) => _execute(parameter);
    public event EventHandler? CanExecuteChanged
    {
        add => CommandManager.RequerySuggested += value;
        remove => CommandManager.RequerySuggested -= value;
    }
}
