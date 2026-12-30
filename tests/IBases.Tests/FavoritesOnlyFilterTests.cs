using System.Collections.ObjectModel;
using IBases.Models;
using IBases.Services;
using IBases.ViewModels;
using Xunit;

namespace IBases.Tests;

public class FavoritesOnlyFilterTests
{
    [Fact]
    public void ShowFavoritesOnly_defaults_off_and_is_session_only()
    {
        var fav = Base("f1", "Fav", favorite: true);
        var vm = new MainWindowViewModel(new ObservableCollection<BaseNode> { fav }, TreePrefs());
        Assert.False(vm.ShowFavoritesOnly);
    }

    [Fact]
    public void ShowFavoritesOnly_tree_keeps_ancestor_folder_and_hides_non_favorites()
    {
        var fav = Base("f1", "Fav", favorite: true, order: 100);
        var other = Base("n1", "Other", favorite: false, order: 200);
        var group = Group("g1", "Группа", fav, other);
        var vm = new MainWindowViewModel(new ObservableCollection<BaseNode> { group }, TreePrefs());

        Assert.Contains(vm.FlatItems, n => n.Id == "n1");

        vm.ShowFavoritesOnly = true;

        Assert.Contains(vm.FlatItems, n => n.Id == "g1");
        Assert.Contains(vm.FlatItems, n => n.Id == "f1");
        Assert.DoesNotContain(vm.FlatItems, n => n.Id == "n1");
    }

    [Fact]
    public void ShowFavoritesOnly_hides_folders_without_favorites()
    {
        var empty = Group("g-empty", "Пустая", Base("n1", "Other", favorite: false));
        var withFav = Group("g-fav", "С избранным", Base("f1", "Fav", favorite: true));
        var vm = new MainWindowViewModel(
            new ObservableCollection<BaseNode> { empty, withFav },
            TreePrefs());

        vm.ShowFavoritesOnly = true;

        Assert.DoesNotContain(vm.FlatItems, n => n.Id == "g-empty");
        Assert.DoesNotContain(vm.FlatItems, n => n.Id == "n1");
        Assert.Contains(vm.FlatItems, n => n.Id == "g-fav");
        Assert.Contains(vm.FlatItems, n => n.Id == "f1");
    }

    [Fact]
    public void ShowFavoritesOnly_list_mode_shows_only_favorite_bases()
    {
        var fav = Base("f1", "Fav", favorite: true, order: 100);
        var other = Base("n1", "Other", favorite: false, order: 200);
        var prefs = new UiPrefs
        {
            DisplayAsTree = false,
            SortMode = ListSortMode.Manual,
            FavoriteIds = [fav.Id]
        };
        var vm = new MainWindowViewModel(new ObservableCollection<BaseNode> { fav, other }, prefs);

        vm.ShowFavoritesOnly = true;

        Assert.Single(vm.FlatItems);
        Assert.Equal("f1", vm.FlatItems[0].Id);
    }

    [Fact]
    public void ShowFavoritesOnly_disables_reorder()
    {
        var a = Base("a", "A", favorite: true, order: 100);
        var b = Base("b", "B", favorite: true, order: 200);
        var prefs = new UiPrefs
        {
            DisplayAsTree = false,
            SortMode = ListSortMode.Manual,
            FavoriteIds = [a.Id, b.Id]
        };
        var vm = new MainWindowViewModel(new ObservableCollection<BaseNode> { a, b }, prefs);
        Assert.True(vm.CanReorder);

        vm.ShowFavoritesOnly = true;
        Assert.False(vm.CanReorder);
        Assert.False(vm.CanReorderRelative(a, b));
    }

    [Fact]
    public void ShowFavoritesOnly_combines_with_search()
    {
        var alpha = Base("a", "Alpha Fav", favorite: true);
        var beta = Base("b", "Beta Fav", favorite: true);
        var other = Base("n", "Alpha Other", favorite: false);
        var group = Group("g", "G", alpha, beta, other);
        var vm = new MainWindowViewModel(new ObservableCollection<BaseNode> { group }, TreePrefs());

        vm.ShowFavoritesOnly = true;
        vm.OpenSearch();
        vm.SearchText = "Alpha";

        Assert.Contains(vm.FlatItems, n => n.Id == "a");
        Assert.DoesNotContain(vm.FlatItems, n => n.Id == "b");
        Assert.DoesNotContain(vm.FlatItems, n => n.Id == "n");
    }

    [Fact]
    public void ShowFavoritesOnly_empty_sets_status_нет_избранных()
    {
        var other = Base("n1", "Other", favorite: false);
        var vm = new MainWindowViewModel(new ObservableCollection<BaseNode> { other }, TreePrefs());

        vm.ShowFavoritesOnly = true;

        Assert.DoesNotContain(vm.FlatItems, n => !n.IsGroup && !n.IsRootHeader);
        Assert.Equal("Нет избранных", vm.StatusConnect);
    }

    [Fact]
    public void WindowTitle_appends_favorites_and_recent_suffix()
    {
        var fav = Base("f1", "Fav", favorite: true);
        var prefs = new UiPrefs
        {
            DisplayAsTree = true,
            SortMode = ListSortMode.Manual,
            FavoriteIds = ["f1"],
            RememberRecentCount = 4,
            RecentIds = ["f1"]
        };
        var vm = new MainWindowViewModel(new ObservableCollection<BaseNode> { fav }, prefs);

        Assert.Equal(MainWindowViewModel.BaseWindowTitle, vm.WindowTitle);

        vm.ShowFavoritesOnly = true;
        Assert.Equal(MainWindowViewModel.BaseWindowTitle + " — избранные", vm.WindowTitle);

        vm.ShowRecentOnly = true;
        Assert.Equal(MainWindowViewModel.BaseWindowTitle + " — последние выбранные", vm.WindowTitle);

        vm.ShowRecentOnly = false;
        Assert.Equal(MainWindowViewModel.BaseWindowTitle, vm.WindowTitle);
    }

    private static UiPrefs TreePrefs() => new()
    {
        DisplayAsTree = true,
        SortMode = ListSortMode.Manual
    };

    private static BaseNode Group(string id, string title, params BaseNode[] children)
    {
        var g = new BaseNode
        {
            Id = id,
            Title = title,
            Kind = BaseNodeKind.Group,
            IsExpanded = true,
            Folder = "/",
            OrderInTree = 0
        };
        foreach (var child in children)
            g.Children.Add(child);
        return g;
    }

    private static BaseNode Base(string id, string title, bool favorite, int order = 0) => new()
    {
        Id = id,
        Title = title,
        Kind = BaseNodeKind.InfoBase,
        ConnectString = $"File=\"D:\\{title}\";",
        IsFavorite = favorite,
        OrderInList = order,
        OrderInTree = order,
        Folder = "/"
    };
}
