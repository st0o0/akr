using Akr.Scanning;
using Akr.Source;
using Microsoft.Extensions.DependencyInjection;
using Terp.Hosting;

namespace Akr.Configuration;

public sealed class SourcesSetup : ISetup<IServiceCollection>
{
    public void Setup(IServiceCollection services, SetupContext context)
    {
        services.AddSingleton<ProjectScanner>();

        services.AddSingleton<SourceCache>();
        services.AddSingleton<VersionResolver>();
        services.AddSingleton<SourcePipeline>();

        services.AddHttpClient<SourceFetcher>(ConfigureGitHubClient);
        services.AddHttpClient<VersionResolver>(ConfigureGitHubClient);
    }

    private static void ConfigureGitHubClient(HttpClient client)
    {
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"akr/{VersionInfo.Version}");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
    }
}
