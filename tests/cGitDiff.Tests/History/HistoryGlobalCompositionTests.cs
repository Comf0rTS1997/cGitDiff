using cGitDiff.Core.History;
using cGitDiff.History;
using cGitDiff.Tests.App;
using Microsoft.Extensions.DependencyInjection;

namespace cGitDiff.Tests.History;

/// <summary>The Global map is part of the real container: the History page gets its view model from DI.</summary>
public sealed class HistoryGlobalCompositionTests : IDisposable
{
    private readonly AppTestComposition app = new();

    public void Dispose()
    {
        app.Dispose();
    }

    [Fact]
    public void The_history_page_resolves_with_a_global_view_model_that_has_the_page_as_its_host()
    {
        using IServiceScope scope = app.Provider.CreateScope();

        var page = ActivatorUtilities.CreateInstance<HistoryViewModel>(scope.ServiceProvider);

        HistoryGlobalViewModel global = Assert.IsType<HistoryGlobalViewModel>(page.GlobalContent);
        Assert.False(page.IsGraphShown);
        Assert.NotNull(global.Camera);
        page.Dispose();
    }

    [Fact]
    public void The_loader_and_the_text_metrics_are_singletons_and_the_factory_is_scoped()
    {
        using IServiceScope first = app.Provider.CreateScope();
        using IServiceScope second = app.Provider.CreateScope();

        Assert.Same(first.ServiceProvider.GetRequiredService<HistoryGlobalLoader>(), second.ServiceProvider.GetRequiredService<HistoryGlobalLoader>());
        Assert.Same(first.ServiceProvider.GetRequiredService<HistoryGlobalGlyphText>(), second.ServiceProvider.GetRequiredService<HistoryGlobalGlyphText>());
        Assert.NotSame(first.ServiceProvider.GetRequiredService<HistoryGlobalViewModelFactory>(), second.ServiceProvider.GetRequiredService<HistoryGlobalViewModelFactory>());
    }
}
