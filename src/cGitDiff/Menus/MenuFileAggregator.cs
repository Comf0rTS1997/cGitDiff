using cGitDiff.Core.Repo;
using cGitDiff.Menus;

namespace cGitDiff.Menus;

/// <summary>Collects what every file menu contributor adds for one file, grouped and ordered, for the file lists that have no menu of their own.</summary>
public sealed class MenuFileAggregator
{
    private readonly IReadOnlyList<IMenuFileContributor> contributors;

    public MenuFileAggregator(IEnumerable<IMenuFileContributor> contributors)
    {
        this.contributors = contributors.ToList();
    }

    public IReadOnlyList<MenuItemModel> Build(RepoContext repo, string path, MenuFileSource source)
    {
        var context = new MenuFileContext(repo, [path], source);
        return MenuMerger.Merge(contributors.SelectMany(contributor => contributor.GetItems(context)));
    }
}
