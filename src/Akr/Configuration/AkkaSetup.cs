using Akka.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Terp.Hosting;

namespace Akr.Configuration;

/// <summary>
/// Registers the one actor system of the host. Terp.Akka's <c>ActorSystemSetup</c> is not used: the package pulls in
/// Akka.Cluster.Sharding (Akka.Cluster, Akka.Remote, Akka.DistributedData), whose trim warnings (IL2104) fail the native AOT publish.
/// </summary>
public sealed class AkkaSetup : ISetup<IServiceCollection>
{
    private const string ActorSystemName = "akr";

    public void Setup(IServiceCollection services, SetupContext context)
    {
        services.AddAkka(ActorSystemName, (_, _) => { });
    }
}
