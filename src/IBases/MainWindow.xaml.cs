using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using IBases.Models;
using IBases.Services;
using IBases.ViewModels;

namespace IBases;

public partial class MainWindow : Window
{
    private const string DragNodeIdFormat = "IBases.NodeId";

    private readonly MainWindowViewModel _vm;
    private readonly UiPrefs _prefs;
    private double _normalWidth;
    private double _normalHeight;
    private bool _searchFocusSelectAll = true;
    private Point _dragStartPoint;
    private BaseNode? _dragSource;
    private bool _dragStarted;

    public MainWindow()
    {
        _prefs = UiPrefs.Load();
        _vm = new MainWindowViewModel(_prefs);

        InitializeComponent();
        DataContext = _vm;
        ApplySavedSize(_prefs);
        DialogWindow.SuppressStartupFlash(this);

        _normalWidth = Width;
        _normalHeight = Height;

        SizeChanged += OnWindowSizeChanged;
        Closing += OnWindowClosing;
        Loaded += OnWindowLoaded;
        _vm.PropertyChanged += OnVmPropertyChanged;
        _vm.ListRebuilt += OnListRebuilt;
        PreviewTextInput += OnWindowPreviewTextInput;
    }

    private void ApplySavedSize(UiPrefs prefs)
    {
        if (prefs.WindowWidth is double w && w >= MinWidth)
            Width = w;
        if (prefs.WindowHeight is double h && h >= MinHeight)
            Height = h;
    }

    private void OnWindowSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (WindowState != WindowState.Normal)
            return;

        _normalWidth = Width;
        _normalHeight = Height;
    }

    private void OnWindowClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        _prefs.WindowWidth = _normalWidth;
        _prefs.WindowHeight = _normalHeight;
        _prefs.Save();
    }

    private void OnWindowLoaded(object sender, RoutedEventArgs e)
        => Dispatcher.BeginInvoke(FocusSelectedRow, DispatcherPriority.Input);

    private void OnVmPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainWindowViewModel.IsSearchOpen))
        {
            if (_vm.IsSearchOpen)
                Dispatcher.BeginInvoke(FocusSearchBox, DispatcherPriority.Input);
            else
                Dispatcher.BeginInvoke(FocusSelectedRow, DispatcherPriority.Input);
        }
        else if (e.PropertyName == nameof(MainWindowViewModel.Selected))
        {
            BringSelectedIntoView();
        }
    }

    private void OnListRebuilt()
    {
        // Full rebuild (search / favorites / mode) — ensure selection is visible.
        // Expand/collapse no longer rebuilds, so focus stays on the same ListBoxItem.
        Dispatcher.BeginInvoke(() =>
        {
            BringSelectedIntoView();
            if (!IsSearchBoxFocused())
                FocusSelectedRow();
        }, DispatcherPriority.Input);
    }

    private void BringSelectedIntoView()
    {
        if (_vm.Selected == null)
            return;

        // Avoid ScrollIntoView when the row is already fully visible — it causes a
        // 1px layout jitter that looks like the selected row changed height.
        if (BasesList.ItemContainerGenerator.ContainerFromItem(_vm.Selected) is ListBoxItem item
            && IsFullyVisibleInList(item))
            return;

        BasesList.ScrollIntoView(_vm.Selected);
    }

    private bool IsFullyVisibleInList(ListBoxItem item)
    {
        if (FindDescendant<ScrollViewer>(BasesList) is not { } viewer)
            return false;

        var topLeft = item.TranslatePoint(new Point(0, 0), viewer);
        var bottom = topLeft.Y + item.ActualHeight;
        return topLeft.Y >= 0 && bottom <= viewer.ViewportHeight;
    }

    private static T? FindDescendant<T>(DependencyObject root) where T : DependencyObject
    {
        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T match)
                return match;
            var nested = FindDescendant<T>(child);
            if (nested != null)
                return nested;
        }

        return null;
    }

    private void FocusSelectedRow()
    {
        if (IsSearchBoxFocused())
            return;

        BringSelectedIntoView();
        BasesList.Focus();

        if (_vm.Selected != null
            && BasesList.ItemContainerGenerator.ContainerFromItem(_vm.Selected) is ListBoxItem item)
        {
            item.Focus();
        }
    }

    private bool IsSearchBoxFocused()
        => _vm.IsSearchOpen && Keyboard.FocusedElement is TextBox;

    private void FocusSearchBox()
    {
        SearchBox.Focus();
        Keyboard.Focus(SearchBox);
        if (_searchFocusSelectAll)
            SearchBox.SelectAll();
        else
            SearchBox.CaretIndex = SearchBox.Text.Length;
        _searchFocusSelectAll = true;
    }

    private void OnWindowPreviewTextInput(object sender, TextCompositionEventArgs e)
    {
        if (_vm.IsSearchOpen) return;
        if (Keyboard.FocusedElement is TextBox) return;
        if (string.IsNullOrEmpty(e.Text) || char.IsControl(e.Text[0])) return;
        if ((Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Windows)) != 0)
            return;

        _searchFocusSelectAll = false;
        _vm.OpenSearch();
        _vm.SearchText = e.Text;
        e.Handled = true;
    }

    private void OnWindowPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (_vm.IsLaunching)
        {
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Escape)
        {
            // Find panel open → close it; otherwise stock-like exit.
            if (_vm.IsSearchOpen)
                _vm.CloseSearch();
            else
                Close();
            e.Handled = true;
            return;
        }

        // F8/F9 are not text — allow even when the find box is focused.
        if (Keyboard.Modifiers == ModifierKeys.None && e.Key == Key.F8)
        {
            _vm.ToggleFavoritesOnly();
            e.Handled = true;
            return;
        }

        if (Keyboard.Modifiers == ModifierKeys.None && e.Key == Key.F9)
        {
            _vm.ToggleRecentOnly();
            e.Handled = true;
            return;
        }

        if (IsSearchBoxFocused())
            return;

        if (e.Key == Key.Enter)
        {
            if (_vm.CanLaunch)
            {
                OnEnterpriseClick(sender, e);
                e.Handled = true;
            }
            else if (_vm.Selected is { IsGroup: true } group)
            {
                _vm.ToggleGroup(group);
                e.Handled = true;
            }
        }
        else if (e.Key == Key.Left && _vm.Selected is { IsGroup: true, IsExpanded: true } collapse)
        {
            _vm.ToggleGroup(collapse);
            e.Handled = true;
        }
        else if (e.Key == Key.Right && _vm.Selected is { IsGroup: true, IsExpanded: false } expand)
        {
            _vm.ToggleGroup(expand);
            e.Handled = true;
        }
        else if (e.Key == Key.F && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
        {
            _searchFocusSelectAll = true;
            if (_vm.IsSearchOpen)
            {
                FocusSearchBox();
                e.Handled = true;
            }
        }
        else if (e.Key == Key.F2 && _vm.CanEdit)
        {
            OnEditClick(sender, e);
            e.Handled = true;
        }
        else if (e.Key == Key.Delete
                 && (Keyboard.Modifiers & (ModifierKeys.Alt | ModifierKeys.Shift)) == (ModifierKeys.Alt | ModifierKeys.Shift)
                 && _vm.CanDelete)
        {
            OnDeleteClick(sender, e);
            e.Handled = true;
        }
        else if (_vm.CanReorder
                 && (Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Shift))
                 == (ModifierKeys.Control | ModifierKeys.Shift)
                 && (e.Key == Key.Up || e.Key == Key.Down))
        {
            if (e.Key == Key.Up)
                _vm.MoveSelected(-1);
            else
                _vm.MoveSelected(1);
            e.Handled = true;
        }
    }

    private void OnSearchBoxPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            // Ctrl+Enter — default action (как в 1С): запуск выбранной ИБ.
            // Enter / Shift+Enter — следующее / предыдущее совпадение.
            if ((Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
            {
                if (_vm.CanLaunch)
                    OnEnterpriseClick(sender, e);
            }
            else if ((Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift)
            {
                _vm.FindPrevious();
            }
            else
            {
                _vm.FindNext();
            }

            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            _vm.CloseSearch();
            e.Handled = true;
        }
    }

    private void OnBasesListPreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        var dep = e.OriginalSource as DependencyObject;
        while (dep != null && dep is not ListBoxItem)
            dep = VisualTreeHelper.GetParent(dep);

        if (dep is ListBoxItem item)
        {
            item.IsSelected = true;
            item.Focus();
        }
    }

    private void OnBasesListPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _dragStarted = false;
        _dragSource = null;
        _dragStartPoint = e.GetPosition(null);

        if (FindListBoxItem(e.OriginalSource as DependencyObject) is { DataContext: BaseNode node }
            && CanDragNode(node))
        {
            _dragSource = node;
        }
    }

    private void OnBasesListPreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _dragSource == null || _dragStarted)
            return;

        var pos = e.GetPosition(null);
        if (Math.Abs(pos.X - _dragStartPoint.X) < SystemParameters.MinimumHorizontalDragDistance
            && Math.Abs(pos.Y - _dragStartPoint.Y) < SystemParameters.MinimumVerticalDragDistance)
            return;

        _dragStarted = true;
        var data = new DataObject(DragNodeIdFormat, _dragSource.Id);
        DragDrop.DoDragDrop(BasesList, data, DragDropEffects.Move);
        _dragSource = null;
        _dragStarted = false;
    }

    private void OnBasesListDragOver(object sender, DragEventArgs e)
    {
        e.Effects = DragDropEffects.None;
        e.Handled = true;

        if (!TryGetDragSourceId(e, out var sourceId))
            return;

        var source = FindNodeById(sourceId);
        if (source == null || !CanDragNode(source))
            return;

        if (TryResolveDropAction(e, source, out _))
            e.Effects = DragDropEffects.Move;
    }

    private void OnBasesListGiveFeedback(object sender, GiveFeedbackEventArgs e)
    {
        // Keep default cursors; mark handled so ListBox does not suppress Move cursor.
        e.Handled = false;
    }

    private void OnBasesListDrop(object sender, DragEventArgs e)
    {
        e.Handled = true;
        if (!TryGetDragSourceId(e, out var sourceId))
            return;

        var source = FindNodeById(sourceId);
        if (source == null || !CanDragNode(source))
            return;

        if (!TryResolveDropAction(e, source, out var action))
            return;

        try
        {
            switch (action.Kind)
            {
                case DropKind.Reorder:
                    if (!_vm.TryReorderRelative(source, action.Target!, action.PlaceAfter))
                    {
                        // Favorite-block or peer mismatch — silent no-op is fine.
                        return;
                    }

                    break;

                case DropKind.MoveFolder:
                    if (!IbasesStore.TryMoveToFolder(source.Id, action.Folder))
                    {
                        AppMessageWindow.Show(this,
                            "Не удалось переместить: недопустимая группа или запись внешняя.",
                            Title);
                        return;
                    }

                    _vm.ReloadFromDisk(source.Id);

                    // Manual tree: place near the drop target inside the new folder when possible
                    // (no-op when that would cross the favorite / non-favorite block).
                    if (_vm.DisplayAsTree
                        && action.Target is { IsGroup: false } placeNear
                        && !source.IsGroup)
                    {
                        var moved = FindNodeById(source.Id);
                        var near = FindNodeById(placeNear.Id);
                        if (moved != null && near != null)
                            _vm.TryReorderRelative(moved, near, action.PlaceAfter);
                    }

                    break;
            }
        }
        catch (Exception ex)
        {
            AppMessageWindow.Show(this,
                "Ошибка записи ibases.v8i:\n" + ex.Message,
                Title);
        }
    }

    private bool CanDragNode(BaseNode node)
        => !_vm.IsLaunching && _vm.AllowEditInfoBaseList && !node.IsRootHeader && !node.IsExternal;

    private static bool TryGetDragSourceId(DragEventArgs e, out string id)
    {
        id = "";
        if (!e.Data.GetDataPresent(DragNodeIdFormat))
            return false;
        if (e.Data.GetData(DragNodeIdFormat) is not string value || string.IsNullOrWhiteSpace(value))
            return false;
        id = value;
        return true;
    }

    private BaseNode? FindNodeById(string id)
        => _vm.FlatItems.FirstOrDefault(n => n.Id.Equals(id, StringComparison.OrdinalIgnoreCase));

    private enum DropKind
    {
        Reorder,
        MoveFolder
    }

    private readonly struct DropAction
    {
        public DropKind Kind { get; init; }
        public string Folder { get; init; }
        public BaseNode? Target { get; init; }
        public bool PlaceAfter { get; init; }
    }

    private bool TryResolveDropAction(DragEventArgs e, BaseNode source, out DropAction action)
    {
        action = default;
        var targetItem = FindListBoxItem(e.OriginalSource as DependencyObject);
        var target = targetItem?.DataContext as BaseNode;
        var placeAfter = false;
        if (targetItem != null)
        {
            var y = e.GetPosition(targetItem).Y;
            placeAfter = y > targetItem.ActualHeight / 2;
        }

        // Flat list + manual sort: reorder among bases only (Folder unchanged).
        if (!_vm.DisplayAsTree)
        {
            if (target == null || target.IsGroup || target.IsRootHeader)
                return false;
            if (!_vm.CanReorderRelative(source, target))
                return false;

            action = new DropAction
            {
                Kind = DropKind.Reorder,
                Target = target,
                PlaceAfter = placeAfter
            };
            return true;
        }

        // Empty list area → move to root.
        if (target == null)
        {
            var current = string.IsNullOrWhiteSpace(source.Folder) ? "/" : source.Folder;
            if (current is "/" or "")
                return false;

            action = new DropAction { Kind = DropKind.MoveFolder, Folder = "/" };
            return true;
        }

        if (source.Id.Equals(target.Id, StringComparison.OrdinalIgnoreCase))
            return false;

        if (target.IsGroup)
        {
            if (string.IsNullOrWhiteSpace(target.GroupPath))
                return false;

            var into = target.GroupPath;
            if (source.IsGroup)
            {
                var sourcePath = string.IsNullOrWhiteSpace(source.GroupPath) ? "" : source.GroupPath;
                if (sourcePath.Length > 0
                    && (into.Equals(sourcePath, StringComparison.OrdinalIgnoreCase)
                        || into.StartsWith(sourcePath + "/", StringComparison.OrdinalIgnoreCase)))
                    return false;
            }

            var currentFolder = string.IsNullOrWhiteSpace(source.Folder) ? "/" : source.Folder;
            if (currentFolder.Equals(into, StringComparison.OrdinalIgnoreCase))
                return false;

            action = new DropAction { Kind = DropKind.MoveFolder, Folder = into, Target = target };
            return true;
        }

        var siblingFolder = string.IsNullOrWhiteSpace(target.Folder) ? "/" : target.Folder;
        var sourceFolder = string.IsNullOrWhiteSpace(source.Folder) ? "/" : source.Folder;

        if (source.IsGroup)
        {
            var sourcePath = string.IsNullOrWhiteSpace(source.GroupPath) ? "" : source.GroupPath;
            if (sourcePath.Length > 0
                && (siblingFolder.Equals(sourcePath, StringComparison.OrdinalIgnoreCase)
                    || siblingFolder.StartsWith(sourcePath + "/", StringComparison.OrdinalIgnoreCase)))
                return false;
        }

        if (sourceFolder.Equals(siblingFolder, StringComparison.OrdinalIgnoreCase))
        {
            if (!_vm.CanReorderRelative(source, target))
                return false;

            action = new DropAction
            {
                Kind = DropKind.Reorder,
                Target = target,
                PlaceAfter = placeAfter
            };
            return true;
        }

        action = new DropAction
        {
            Kind = DropKind.MoveFolder,
            Folder = siblingFolder,
            Target = target,
            PlaceAfter = placeAfter
        };
        return true;
    }

    private static ListBoxItem? FindListBoxItem(DependencyObject? dep)
    {
        while (dep != null && dep is not ListBoxItem)
            dep = VisualTreeHelper.GetParent(dep);
        return dep as ListBoxItem;
    }

    private void OnBasesContextMenuOpened(object sender, RoutedEventArgs e)
    {
        var configured = _vm.Selected is { IsGroup: false } n ? n.AppMode : ClientAppMode.Auto;
        foreach (var item in EnterpriseModeRoot.Items.OfType<MenuItem>())
        {
            var match = item.Tag is ClientAppMode mode && mode == configured;
            item.FontWeight = match ? FontWeights.SemiBold : FontWeights.Normal;
        }

        // ContextMenu + custom MenuItem template: set Visibility in code (binding is unreliable here).
        var editListVisibility = _vm.AllowEditInfoBaseList ? Visibility.Visible : Visibility.Collapsed;
        EditListMenuSeparatorBefore.Visibility = editListVisibility;
        AddMenuItem.Visibility = editListVisibility;
        EditMenuItem.Visibility = editListVisibility;
        DeleteMenuItem.Visibility = editListVisibility;
        AddFromLinkMenuItem.Visibility = editListVisibility;
        // Always keep the divider before favorites/save (and reorder), even if CRUD is hidden.
        EditListMenuSeparatorAfter.Visibility = Visibility.Visible;

        var moveVisibility = _vm.CanReorder ? Visibility.Visible : Visibility.Collapsed;
        MoveUpMenuItem.Visibility = moveVisibility;
        MoveDownMenuItem.Visibility = moveVisibility;
        // Avoid double separator when Move↑↓ are collapsed (e.g. favorites-only filter).
        FavoritesMenuSeparatorBefore.Visibility = moveVisibility;

    }

    private void OnEnterpriseClick(object sender, RoutedEventArgs e)
        => LaunchEnterprise(ClientAppMode.Auto);

    private void OnEnterpriseModeLaunchClick(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { Tag: ClientAppMode mode })
            LaunchEnterprise(mode);
    }

    private void LaunchEnterprise(ClientAppMode mode)
    {
        if (_vm.IsLaunching)
            return;
        if (_vm.Selected is not { IsGroup: false } node)
            return;

        _ = StartPlanAsync(LaunchBuilder.BuildEnterprise(node, mode, _prefs), node);
    }

    private void OnDesignerClick(object sender, RoutedEventArgs e)
    {
        if (_vm.IsLaunching)
            return;
        if (_vm.Selected is not { IsGroup: false } node)
            return;

        _ = StartPlanAsync(LaunchBuilder.BuildDesigner(node, _prefs), node);
    }

    private void OnLaunchWithParamsClick(object sender, RoutedEventArgs e)
    {
        if (_vm.IsLaunching)
            return;
        if (_vm.Selected is not { IsGroup: false, IsRootHeader: false } node)
            return;

        var oneShot = LaunchWithParamsWindow.Prompt(this, node);
        if (oneShot is null)
            return;

        _ = StartPlanAsync(
            LaunchBuilder.BuildEnterprise(node, ClientAppMode.Auto, _prefs, oneShotAdditional: oneShot),
            node);
    }

    private async Task StartPlanAsync(LaunchPlan plan, BaseNode? launched = null)
    {
        if (!plan.Ok)
        {
            AppMessageWindow.Show(this, plan.Error ?? "Не удалось подготовить запуск.", Title);
            return;
        }

        if (_vm.IsLaunching)
            return;

        var previousCursor = Cursor;
        var handedOff = false;
        _vm.BeginLaunch(launched?.Title ?? plan.Url ?? "");
        Cursor = Cursors.Wait;
        try
        {
            handedOff = await plan.StartAsync().ConfigureAwait(true);
            if (!handedOff)
            {
                AppMessageWindow.Show(this,
                    "Клиент 1С завершился сразу после запуска.\nПроверьте путь к платформе и параметры базы.",
                    Title);
                return;
            }

            if (launched != null)
                _vm.RememberLastLaunched(launched);
            if (plan.Platform != null)
            {
                PlatformLocator.Remember(_prefs, plan.Platform);
                _prefs.Save();
            }

            // Stock-like: close only after a live client handoff.
            Close();
        }
        catch (Exception ex)
        {
            AppMessageWindow.Show(this,
                "Не удалось запустить клиент 1С:\n" + ex.Message,
                Title);
        }
        finally
        {
            // Window stays open only on failure / fast-exit — restore UI then.
            if (!handedOff)
            {
                _vm.EndLaunch();
                Cursor = previousCursor;
            }
        }
    }

    private void OnAddClick(object sender, RoutedEventArgs e)
    {
        if (!_vm.AllowEditInfoBaseList)
            return;

        var folder = ResolveDefaultAddFolder(_vm.Selected);
        var dlg = new AddWizardWindow(_prefs, folder) { Owner = this };
        if (dlg.ShowDialog() == true && !string.IsNullOrEmpty(dlg.CreatedId))
            _vm.ReloadFromDisk(dlg.CreatedId);
    }

    private static string ResolveDefaultAddFolder(BaseNode? selected)
    {
        if (selected is null || selected.IsRootHeader)
            return "/";
        if (selected.IsGroup)
            return string.IsNullOrWhiteSpace(selected.GroupPath) ? "/" : selected.GroupPath;
        return string.IsNullOrWhiteSpace(selected.Folder) ? "/" : selected.Folder;
    }

    private void OnEditClick(object sender, RoutedEventArgs e)
    {
        if (_vm.Selected is not { IsExternal: false, IsRootHeader: false } node)
            return;

        if (node.IsGroup)
        {
            var groupDlg = new EditGroupWindow(node, _prefs) { Owner = this };
            if (groupDlg.ShowDialog() == true)
                _vm.ReloadFromDisk(node.Id);
            return;
        }

        var dlg = new EditBaseWindow(node, _prefs) { Owner = this };
        if (dlg.ShowDialog() == true)
            _vm.ReloadFromDisk(node.Id);
    }

    private void OnDeleteClick(object sender, RoutedEventArgs e)
    {
        if (_vm.Selected is not { IsRootHeader: false, IsExternal: false } node)
            return;

        // Stock 1cestart wording from 1cv8_ru.res
        var message = node.IsGroup
            ? $"Удалить группу \"{node.Title}\"?"
            : $"Удалить информационную базу \"{node.Title}\" из списка?";

        if (!AppConfirmWindow.Confirm(this, message, Title))
            return;

        var selectAfter = _vm.GetNeighborIdAfterRemoval(node);

        try
        {
            if (!IbasesStore.TryRemove(node.Id))
            {
                AppMessageWindow.Show(this,
                    "Не удалось удалить: запись не найдена или внешняя (External=1).",
                    Title);
                return;
            }

            if (_prefs.FavoriteIds != null)
                _prefs.FavoriteIds.RemoveAll(x => x.Equals(node.Id, StringComparison.OrdinalIgnoreCase));
            _prefs.Comments?.Remove(node.Id);
            _prefs.BaseIcons?.Remove(node.Id);
            if (string.Equals(_prefs.LastLaunchedId, node.Id, StringComparison.OrdinalIgnoreCase))
                _prefs.LastLaunchedId = null;
            _vm.ForgetRecent(node.Id);
            _prefs.Save();

            _vm.ReloadFromDisk(selectAfter);
        }
        catch (Exception ex)
        {
            AppMessageWindow.Show(this,
                "Ошибка записи ibases.v8i:\n" + ex.Message,
                Title);
        }
    }

    private void OnMaintenanceClick(object sender, RoutedEventArgs e)
    {
        if (_vm.Selected is not { IsGroup: false, IsRootHeader: false } node)
            return;
        MaintenanceWindow.Show(this, node, _prefs);
    }

    private void OnSaveLinkClick(object sender, RoutedEventArgs e)
    {
        if (_vm.Selected is not { IsGroup: false, IsRootHeader: false } node)
            return;

        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Сохранить ссылку в файл",
            Filter = "Список информационных баз (*.v8i)|*.v8i|Все файлы (*.*)|*.*",
            DefaultExt = ".v8i",
            AddExtension = true,
            FileName = SanitizeLinkFileName(node.Title) + ".v8i"
        };

        if (dlg.ShowDialog(this) != true)
            return;

        try
        {
            if (!_vm.TrySaveSelectedLink(dlg.FileName))
            {
                AppMessageWindow.Show(this,
                    "Не удалось сохранить ссылку: база не найдена в списке.",
                    Title);
                return;
            }
        }
        catch (Exception ex)
        {
            AppMessageWindow.Show(this,
                "Ошибка записи файла ссылки:\n" + ex.Message,
                Title);
        }
    }

    private void OnAddFromLinkClick(object sender, RoutedEventArgs e)
    {
        if (!_vm.AllowEditInfoBaseList)
            return;

        var folder = ResolveDefaultAddFolder(_vm.Selected);
        if (AddWizardWindow.TryImportFromLink(this, _prefs, folder, out var createdId)
            && !string.IsNullOrEmpty(createdId))
            _vm.ReloadFromDisk(createdId);
    }

    private static string SanitizeLinkFileName(string title)
    {
        var name = (title ?? "").Trim();
        if (name.Length == 0)
            return "ibase";

        foreach (var c in System.IO.Path.GetInvalidFileNameChars())
            name = name.Replace(c, '_');

        return name.Length == 0 ? "ibase" : name;
    }

    private void OnFollowLinkClick(object sender, MouseButtonEventArgs e)
    {
        var link = FollowLinkWindow.Prompt(this);
        if (string.IsNullOrEmpty(link))
            return;

        _ = StartPlanAsync(LaunchBuilder.BuildUrlNavigate(link, _prefs));
    }

    private void OnAboutClick(object sender, MouseButtonEventArgs e)
        => AboutWindow.Show(this);

    private void OnSettingsClick(object sender, RoutedEventArgs e)
    {
        if (!SettingsWindow.ShowDialog(this, _prefs))
        {
            _vm.SyncRecentFromPrefs();
            return;
        }

        _vm.ApplySettingsFromPrefs();
    }

    private void OnExitClick(object sender, RoutedEventArgs e) => Close();

    private void OnListDoubleClick(object sender, MouseButtonEventArgs e)
    {
        // Only the row under the cursor — empty list chrome must not launch/toggle Selected.
        if (FindListBoxItem(e.OriginalSource as DependencyObject) is not { DataContext: BaseNode node })
            return;

        if (node.IsGroup)
        {
            _vm.ToggleGroup(node);
            return;
        }

        if (_vm.CanLaunch && ReferenceEquals(_vm.Selected, node))
            OnEnterpriseClick(sender, e);
    }

}
