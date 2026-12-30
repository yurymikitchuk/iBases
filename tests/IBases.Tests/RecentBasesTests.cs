using System.Collections.ObjectModel;
using IBases.Models;
using IBases.Services;
using IBases.ViewModels;
using Xunit;

namespace IBases.Tests;

public class RecentBasesTests
{
    [Fact]
    public void Remember_inserts_mru_and_trims_to_count()
    {
        var prefs = new UiPrefs { RememberRecentCount = 2 };
        RecentBases.Remember(prefs, "a");
        RecentBases.Remember(prefs, "b");
        RecentBases.Remember(prefs, "c");

        Assert.Equal(["c", "b"], prefs.RecentIds);
    }

    [Fact]
    public void Remember_moves_existing_id_to_front()
    {
        var prefs = new UiPrefs { RememberRecentCount = 4 };
        RecentBases.Remember(prefs, "a");
        RecentBases.Remember(prefs, "b");
        RecentBases.Remember(prefs, "a");

        Assert.Equal(["a", "b"], prefs.RecentIds);
    }

    [Fact]
    public void Normalize_does_not_reseed_after_explicit_empty_list()
    {
        var prefs = new UiPrefs
        {
            RememberRecentCount = 4,
            LastLaunchedId = "a",
            RecentIds = []
        };
        RecentBases.Normalize(prefs);
        Assert.Empty(prefs.RecentIds);
    }

    [Fact]
    public void Count_zero_does_not_remember()
    {
        var prefs = new UiPrefs { RememberRecentCount = 0, RecentIds = ["old"] };
        RecentBases.Trim(prefs);
        RecentBases.Remember(prefs, "a");

        Assert.Empty(prefs.RecentIds!);
        Assert.False(RecentBases.HasRemembered(prefs));
    }

    [Fact]
    public void ShowRecentOnly_flat_mru_ignores_tree_and_name_sort()
    {
        var older = Base("old", "Zulu");
        var newer = Base("new", "Alpha");
        var other = Base("skip", "Skip");
        var group = Group("g", "G", older, newer, other);
        var prefs = new UiPrefs
        {
            DisplayAsTree = true,
            SortMode = ListSortMode.ByName,
            RememberRecentCount = 4,
            RecentIds = ["new", "old"]
        };
        var vm = new MainWindowViewModel(new ObservableCollection<BaseNode> { group }, prefs);

        vm.ShowRecentOnly = true;

        Assert.Equal(2, vm.FlatItems.Count);
        Assert.Equal("new", vm.FlatItems[0].Id);
        Assert.Equal("old", vm.FlatItems[1].Id);
        Assert.DoesNotContain(vm.FlatItems, n => n.Id == "g");
        Assert.DoesNotContain(vm.FlatItems, n => n.Id == "skip");
    }

    [Fact]
    public void ShowRecentOnly_and_favorites_are_mutually_exclusive()
    {
        var a = Base("a", "A", favorite: true);
        var prefs = new UiPrefs
        {
            DisplayAsTree = false,
            RememberRecentCount = 4,
            RecentIds = ["a"],
            FavoriteIds = ["a"]
        };
        var vm = new MainWindowViewModel(new ObservableCollection<BaseNode> { a }, prefs);

        vm.ShowFavoritesOnly = true;
        vm.ShowRecentOnly = true;

        Assert.True(vm.ShowRecentOnly);
        Assert.False(vm.ShowFavoritesOnly);

        vm.ShowFavoritesOnly = true;
        Assert.True(vm.ShowFavoritesOnly);
        Assert.False(vm.ShowRecentOnly);
    }

    [Fact]
    public void ShowRecentOnly_empty_sets_status()
    {
        var other = Base("n1", "Other");
        var prefs = new UiPrefs
        {
            DisplayAsTree = true,
            RememberRecentCount = 4,
            RecentIds = ["missing"]
        };
        var vm = new MainWindowViewModel(new ObservableCollection<BaseNode> { other }, prefs);

        vm.ShowRecentOnly = true;

        Assert.Empty(vm.FlatItems);
        Assert.Equal("Нет последних выбранных", vm.StatusConnect);
    }

    [Fact]
    public void ShowRecentOnly_available_when_history_cleared()
    {
        var a = Base("a", "A");
        var prefs = new UiPrefs
        {
            RememberRecentCount = 4,
            RecentIds = []
        };
        var vm = new MainWindowViewModel(new ObservableCollection<BaseNode> { a }, prefs);

        Assert.True(vm.CanShowRecentOnly);
        vm.ToggleRecentOnly();
        Assert.True(vm.ShowRecentOnly);
        Assert.Empty(vm.FlatItems);
        Assert.Equal("Нет последних выбранных", vm.StatusConnect);
    }

    [Fact]
    public void Empty_recent_filter_then_off_restores_selection_and_launch()
    {
        var a = Base("a", "A");
        var prefs = new UiPrefs
        {
            DisplayAsTree = false,
            RememberRecentCount = 4,
            RecentIds = []
        };
        var vm = new MainWindowViewModel(new ObservableCollection<BaseNode> { a }, prefs);
        vm.Selected = a;
        Assert.True(vm.CanLaunch);

        vm.ToggleRecentOnly();
        Assert.True(vm.ShowRecentOnly);
        Assert.Empty(vm.FlatItems);
        Assert.Null(vm.Selected);
        Assert.False(vm.CanLaunch);

        vm.ToggleRecentOnly();
        Assert.False(vm.ShowRecentOnly);
        Assert.Contains(vm.FlatItems, n => n.Id == "a");
        Assert.Equal("a", vm.Selected?.Id);
        Assert.True(vm.CanLaunch);
        Assert.True(vm.CanEdit);
    }

    [Fact]
    public void Empty_recent_filter_then_favorites_selects_visible_base()
    {
        var fav = Base("f", "Fav", favorite: true);
        var other = Base("n", "Other");
        var prefs = new UiPrefs
        {
            DisplayAsTree = false,
            RememberRecentCount = 4,
            RecentIds = [],
            FavoriteIds = ["f"]
        };
        var vm = new MainWindowViewModel(new ObservableCollection<BaseNode> { fav, other }, prefs);
        vm.Selected = other;

        vm.ToggleRecentOnly();
        Assert.Null(vm.Selected);
        Assert.False(vm.CanLaunch);

        vm.ToggleFavoritesOnly();
        Assert.True(vm.ShowFavoritesOnly);
        Assert.False(vm.ShowRecentOnly);
        Assert.Equal("f", vm.Selected?.Id);
        Assert.True(vm.CanLaunch);
    }

    [Fact]
    public void ShowRecentOnly_disabled_when_count_zero()
    {
        var a = Base("a", "A");
        var prefs = new UiPrefs
        {
            RememberRecentCount = 0,
            RecentIds = ["a"]
        };
        var vm = new MainWindowViewModel(new ObservableCollection<BaseNode> { a }, prefs);

        Assert.False(vm.CanShowRecentOnly);
        vm.ShowRecentOnly = true;
        Assert.False(vm.ShowRecentOnly);
    }

    [Fact]
    public void CanShowRecentOnly_true_when_history_present()
    {
        var a = Base("a", "A");
        var prefs = new UiPrefs { RememberRecentCount = 4, RecentIds = ["a"] };
        var vm = new MainWindowViewModel(new ObservableCollection<BaseNode> { a }, prefs);

        Assert.True(vm.CanShowRecentOnly);
        vm.ToggleRecentOnly();
        Assert.True(vm.ShowRecentOnly);
        Assert.Single(vm.FlatItems);
    }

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

    private static BaseNode Base(string id, string title, bool favorite = false) => new()
    {
        Id = id,
        Title = title,
        Kind = BaseNodeKind.InfoBase,
        ConnectString = $"File=\"D:\\{title}\";",
        IsFavorite = favorite,
        Folder = "/"
    };
}
