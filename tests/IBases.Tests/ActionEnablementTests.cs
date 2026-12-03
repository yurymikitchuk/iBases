using System.Collections.ObjectModel;
using IBases.Models;
using IBases.Services;
using IBases.ViewModels;
using Xunit;

namespace IBases.Tests;

public class ActionEnablementTests
{
    [Fact]
    public void CanLaunch_only_for_info_bases()
    {
        var group = Group("g", "G");
        var ib = Base("b", "B");
        var vm = new MainWindowViewModel(new ObservableCollection<BaseNode> { group, ib }, new UiPrefs());

        vm.Selected = group;
        Assert.False(vm.CanLaunch);
        Assert.False(vm.CanMaintain);
        Assert.True(vm.CanEdit);
        Assert.True(vm.CanDelete);

        vm.Selected = ib;
        Assert.True(vm.CanLaunch);
        Assert.True(vm.CanMaintain);
        Assert.True(vm.CanEdit);
        Assert.True(vm.CanDelete);
    }

    [Fact]
    public void External_base_blocks_edit_and_delete_but_allows_launch_and_maintain()
    {
        var ext = new BaseNode
        {
            Id = "e",
            Title = "Ext",
            Kind = BaseNodeKind.InfoBase,
            ConnectString = "File=\"D:\\X\";",
            IsExternal = true
        };
        var vm = new MainWindowViewModel(new ObservableCollection<BaseNode> { ext }, new UiPrefs());
        vm.Selected = ext;

        Assert.True(vm.CanLaunch);
        Assert.True(vm.CanMaintain);
        Assert.False(vm.CanEdit);
        Assert.False(vm.CanDelete);
    }

    [Fact]
    public void BuildEnterprise_rejects_group_BuildDesigner_rejects_web()
    {
        var group = Group("g", "G");
        var prefs = new UiPrefs();
        Assert.False(LaunchBuilder.BuildEnterprise(group, ClientAppMode.Auto, prefs).Ok);

        var web = new BaseNode
        {
            Id = "w",
            Title = "W",
            Kind = BaseNodeKind.InfoBase,
            ConnectString = "ws=\"https://example/base\""
        };
        Assert.False(LaunchBuilder.BuildDesigner(web, prefs).Ok);
    }

    [Fact]
    public void Menu_mode_tags_match_ResolveMode_overrides()
    {
        Assert.Equal(ClientAppMode.ThinClient,
            LaunchBuilder.ResolveMode(ClientAppMode.ThinClient, ClientAppMode.ThickClient));
        Assert.Equal(ClientAppMode.ThickClient,
            LaunchBuilder.ResolveMode(ClientAppMode.ThickClient, ClientAppMode.ThinClient));
        Assert.Equal(ClientAppMode.WebClient,
            LaunchBuilder.ResolveMode(ClientAppMode.WebClient, ClientAppMode.Auto));
    }

    private static BaseNode Group(string id, string title) => new()
    {
        Id = id,
        Title = title,
        Kind = BaseNodeKind.Group
    };

    private static BaseNode Base(string id, string title) => new()
    {
        Id = id,
        Title = title,
        Kind = BaseNodeKind.InfoBase,
        ConnectString = "File=\"D:\\X\";"
    };
}
