using System.IO.Abstractions;
using Akr.Scanning;
using Microsoft.Extensions.DependencyInjection;
using Terp.Hosting;

namespace Akr.Configuration;

public sealed class CoreSetup : ISetup<IServiceCollection>
{
    public void Setup(IServiceCollection services, SetupContext context)
    {
        services.AddSingleton<IFileSystem>(new FileSystem());
        services.AddSingleton<FileService>();
        services.AddSingleton<SourceSearcher>();
        services.AddSingleton<TypeScanner>();
        services.AddSingleton<HoconScanner>();
        services.AddSingleton<DocsIndex>();
        services.AddSingleton(TimeProvider.System);
    }
}
