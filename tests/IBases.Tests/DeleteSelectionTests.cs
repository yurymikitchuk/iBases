using System.Collections.ObjectModel;
using IBases.Models;
using IBases.Services;
using IBases.ViewModels;
using Xunit;

namespace IBases.Tests;

public class DeleteSelectionTests
{
    [Fact]
    public void Neighbor_after_delete_prefers_next_then_previous()
    {
        var a = Node("a", "A");
        var b = Node("b", "B");
        var c = Node("c", "C");
        var vm = new MainWindowViewModel(new ObservableCollection<BaseNode> { a, b, c }, new UiPrefs());

        Assert.Equal("c", vm.GetNeighborIdAfterRemoval(b));
        Assert.Equal("b", vm.GetNeighborIdAfterRemoval(c));
        Assert.Equal("b", vm.GetNeighborIdAfterRemoval(a));
    }

    [Fact]
    public void Neighbor_after_group_delete_skips_nested_children()
    {
        var child = Node("child", "Child");
        var group = new BaseNode
        {
            Id = "group",
            Title = "Group",
            Kind = BaseNodeKind.Group,
            IsExpanded = true
        };
        group.Children.Add(child);
        var after = Node("after", "After");
        var vm = new MainWindowViewModel(new ObservableCollection<BaseNode> { group, after }, new UiPrefs());

        Assert.Equal("after", vm.GetNeighborIdAfterRemoval(group));
    }

    [Fact]
    public void After_delete_neighbor_still_exists_in_reloaded_tree()
    {
        var path = Path.Combine(Path.GetTempPath(), "ibases-sel-" + Guid.NewGuid().ToString("N") + ".v8i");
        try
        {
            File.Copy(
                Path.Combine(AppContext.BaseDirectory, "Fixtures", "ibases.minimal.v8i"),
                path,
                overwrite: true);

            // Prefer a local (External=0) base — Cyrillic order otherwise picks External first.
            const string demoId = "cccccccc-cccc-cccc-cccc-cccccccccccc";
            var prefs = new UiPrefs { LastLaunchedId = demoId };
            var vm = new MainWindowViewModel(BaseListService.LoadLocalTree(path, prefs), prefs);
            Assert.NotNull(vm.Selected);
            Assert.Equal(demoId, vm.Selected!.Id);
            Assert.False(vm.Selected.IsExternal);
            Assert.Contains(vm.Selected, vm.FlatItems);

            var deletedId = vm.Selected.Id;
            var neighbor = vm.GetNeighborIdAfterRemoval(vm.Selected);
            Assert.False(string.IsNullOrEmpty(neighbor));
            Assert.NotEqual(deletedId, neighbor);

            Assert.True(IbasesStore.TryRemove(deletedId, path));

            var reloaded = BaseListService.LoadLocalTree(path, prefs);
            Assert.NotNull(FindById(reloaded, neighbor!));
            Assert.Null(FindById(reloaded, deletedId));
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    private static BaseNode Node(string id, string title) => new()
    {
        Id = id,
        Title = title,
        Kind = BaseNodeKind.InfoBase,
        ConnectString = "File=\"D:\\X\";"
    };

    private static BaseNode? FindById(IEnumerable<BaseNode> nodes, string id)
    {
        foreach (var n in nodes)
        {
            if (n.Id.Equals(id, StringComparison.OrdinalIgnoreCase))
                return n;
            var nested = FindById(n.Children, id);
            if (nested != null) return nested;
        }
        return null;
    }
}
