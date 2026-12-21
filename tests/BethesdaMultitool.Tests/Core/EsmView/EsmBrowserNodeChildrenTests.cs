using System.Collections.ObjectModel;
using System.Collections.Specialized;
using Xunit;

namespace BethesdaMultitool.Tests.Core.EsmView;

public sealed class EsmBrowserNodeChildrenTests
{
    [Fact]
    public void ConcurrentFirstAccessPublishesOneLockIdentity()
    {
        var node = new EsmBrowserNode { NodeType = "RecordType", HasUnrealizedChildren = true };
        var collections = new ObservableCollection<EsmBrowserNode>[32];
        Parallel.For(0, collections.Length, i => collections[i] = node.Children);

        Assert.All(collections, collection => Assert.Same(node.Children, collection));
        Assert.Empty(node.Children);
    }

    [Fact]
    public void ChildCollectionsStayMutableIndependentAndObservable()
    {
        var first = new EsmBrowserNode { NodeType = "Category" };
        var second = new EsmBrowserNode { NodeType = "Category" };
        var record = new EsmBrowserNode { NodeType = "Record" };
        var actions = new List<NotifyCollectionChangedAction>();
        var children = first.Children;
        children.CollectionChanged += (_, args) => actions.Add(args.Action);

        first.Children.Add(record);
        Assert.Same(record, Assert.Single(children));
        Assert.Empty(second.Children);
        first.Children.Clear();

        Assert.Empty(children);
        Assert.Same(children, first.Children);
        Assert.NotSame(children, second.Children);
        Assert.Equal(new[] { NotifyCollectionChangedAction.Add, NotifyCollectionChangedAction.Reset }, actions);
    }
}
