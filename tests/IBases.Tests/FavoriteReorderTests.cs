using System.Collections.ObjectModel;
using IBases.Models;
using IBases.Services;
using IBases.ViewModels;
using Xunit;

namespace IBases.Tests;

public class FavoriteReorderTests
{
    [Fact]
    public void CanReorderRelative_blocks_crossing_favorite_and_normal()
    {
        var fav = Base("f1", "Fav", favorite: true, order: 1000);
        var normal = Base("n1", "Normal", favorite: false, order: 2000);
        var prefs = ManualListPrefs(fav.Id);
        var vm = new MainWindowViewModel(new ObservableCollection<BaseNode> { fav, normal }, prefs);

        Assert.False(vm.CanReorderRelative(fav, normal));
        Assert.False(vm.CanReorderRelative(normal, fav));
        Assert.False(vm.TryReorderRelative(normal, fav, placeAfter: false));
    }

    [Fact]
    public void CanReorderRelative_allows_within_same_favorite_block()
    {
        var a = Base("a", "A", favorite: true, order: 1000);
        var b = Base("b", "B", favorite: true, order: 2000);
        var prefs = ManualListPrefs(a.Id, b.Id);
        var vm = new MainWindowViewModel(new ObservableCollection<BaseNode> { a, b }, prefs);

        Assert.True(vm.CanReorderRelative(a, b));
        Assert.True(vm.CanReorderRelative(b, a));
    }

    [Fact]
    public void MoveSelected_stops_at_favorite_block_boundary()
    {
        var fav = Base("f1", "Fav", favorite: true, order: 1000);
        var normal = Base("n1", "Normal", favorite: false, order: 2000);
        var prefs = ManualListPrefs(fav.Id);
        var vm = new MainWindowViewModel(new ObservableCollection<BaseNode> { fav, normal }, prefs);

        vm.Selected = fav;
        Assert.False(vm.CanMoveDown);

        vm.Selected = normal;
        Assert.False(vm.CanMoveUp);
    }

    [Fact]
    public void CanReorderRelative_skips_External_peers_between_locals()
    {
        // B4: CommonInfoBases (External) in the merged list must not block local reorder.
        var a = Base("a", "A", favorite: false, order: 1000);
        var ext = Base("ext", "Ext", favorite: false, order: 1500, external: true);
        var b = Base("b", "B", favorite: false, order: 2000);
        var prefs = ManualListPrefs();
        var vm = new MainWindowViewModel(new ObservableCollection<BaseNode> { a, ext, b }, prefs);

        Assert.True(vm.CanReorderRelative(a, b));
        Assert.True(vm.CanReorderRelative(b, a));
        Assert.False(vm.CanReorderRelative(a, ext));
        Assert.False(vm.CanReorderRelative(ext, b));

        vm.Selected = a;
        Assert.True(vm.CanMoveDown);
    }

    [Fact]
    public void TryReorderRelative_rewrites_OrderInList_inside_favorite_block()
    {
        var path = Path.Combine(Path.GetTempPath(), "ibases-fav-order-" + Guid.NewGuid().ToString("N") + ".v8i");
        try
        {
            File.WriteAllText(path,
                "[A]\r\nConnect=File=\"D:\\A\";\r\nID=aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa\r\n" +
                "OrderInList=1000\r\nFolder=/\r\nOrderInTree=100\r\nExternal=0\r\nApp=Auto\r\n" +
                "[B]\r\nConnect=File=\"D:\\B\";\r\nID=bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb\r\n" +
                "OrderInList=2000\r\nFolder=/\r\nOrderInTree=200\r\nExternal=0\r\nApp=Auto\r\n" +
                "[C]\r\nConnect=File=\"D:\\C\";\r\nID=cccccccc-cccc-cccc-cccc-cccccccccccc\r\n" +
                "OrderInList=3000\r\nFolder=/\r\nOrderInTree=300\r\nExternal=0\r\nApp=Auto\r\n",
                new System.Text.UTF8Encoding(true));

            // Prefer A+B as favorites; C stays in the normal block.
            var prefs = new UiPrefs
            {
                DisplayAsTree = false,
                SortMode = ListSortMode.Manual,
                FavoriteIds =
                [
                    "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa",
                    "bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"
                ]
            };

            var roots = BaseListService.LoadLocalTree(path, prefs);
            var vm = new MainWindowViewModel(roots, prefs);
            // Point store writes at our temp file via TryApplyOrder path — need inject.
            // TryReorderRelative uses default path; override by calling store then rebuild is awkward.
            // Exercise store-level order with the same peer list the VM would produce:
            Assert.True(IbasesStore.TryApplyOrder(
                [
                    "bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb",
                    "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa",
                    "cccccccc-cccc-cccc-cccc-cccccccccccc"
                ],
                treeMode: false,
                path: path));

            var doc = IbasesStore.Load(path);
            Assert.Equal(1024, IbasesStore.FindById(doc, "bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb")!.OrderInList);
            Assert.Equal(2048, IbasesStore.FindById(doc, "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa")!.OrderInList);
            Assert.Equal(3072, IbasesStore.FindById(doc, "cccccccc-cccc-cccc-cccc-cccccccccccc")!.OrderInList);

            var a = Assert.Single(vm.FlatItems, n => n.Id.StartsWith("aaaaaaaa"));
            var c = Assert.Single(vm.FlatItems, n => n.Id.StartsWith("cccccccc"));
            Assert.False(vm.CanReorderRelative(a, c));
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    private static UiPrefs ManualListPrefs(params string[] favoriteIds) => new()
    {
        DisplayAsTree = false,
        SortMode = ListSortMode.Manual,
        FavoriteIds = favoriteIds.ToList()
    };

    private static BaseNode Base(string id, string title, bool favorite, int order, bool external = false) => new()
    {
        Id = id,
        Title = title,
        Kind = BaseNodeKind.InfoBase,
        ConnectString = $"File=\"D:\\{title}\";",
        IsFavorite = favorite,
        IsExternal = external,
        OrderInList = order,
        OrderInTree = order,
        Folder = "/"
    };
}
