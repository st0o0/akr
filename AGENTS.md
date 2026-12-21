# akr

## Project

akr (Akka Reference) - MCP server providing structured, token-efficient access to Akka.NET
source code for AI agents. Replaces ILSpy decompilation with source intelligence: fetches
Akka.NET source from GitHub (latest by default), caches locally, and exposes type lookups,
config references, stream stages, and more via MCP tools. Hosting-first: always suggests
`Akka.Hosting` APIs before HOCON config.

## Conventions reference

Anvil (https://anvil.st0o0.net) is binding for all C# in this repository. It is a requirement, not background reading.

- Index of pages: https://anvil.st0o0.net/llms.txt (full text: https://anvil.st0o0.net/llms-full.txt)
- Look conventions and library docs up with the `snotra` MCP tools (`search_docs`, `read_page`, `list_pages`) before fetching URLs; the sources are listed in `.snotra.json`.
- Read the matching Anvil page before writing or changing code in an area. If the `anvil` Claude Code plugin is installed it hands the page over on the first edit per topic; otherwise read it yourself.
- When delegating C# work to a subagent, state in the prompt that Anvil is binding.
- Terp / Terp.Akka are the foundation library: use them before hand-rolling hosting, actor registration, actor lookup or backoff. Rules: https://anvil.st0o0.net/terp/usage, API index: https://terp.noneedconcept.org/llms.txt

Below are akr-specific extensions and overrides. When a rule here conflicts with Anvil, this file wins.

## Hard rules

These rules are binding and repeat the most-violated parts of Anvil. They are not the whole of Anvil: read the matching page (snotra `read_page`) before working in an area.

### Always

- Every new enum starts with `Unknown = 0`; every member of a persistence enum has an explicit `int` value that is never changed, reused or reordered.
- Convert between enum types only with an exhaustive `switch` expression whose `_ => throw new ArgumentOutOfRangeException(...)` arm covers `Unknown`; never `(Target)(int)source`.
- Never use `string` for a value from a known finite set and never call `.ToString()` on an enum in a response.
- Never modify `.editorconfig` (no custom style or naming rules, no severity changes), add `<NoWarn>` or `#pragma warning disable`; fix the code. The build stays at 0 warnings; run `dotnet format` after editing `.cs` files.
- Add and remove packages only with `dotnet add package` / `dotnet remove package`, never by editing `.csproj` or `Directory.Packages.props` by hand.
- No `async void`, `.Result` or `.Wait()`; pass a `CancellationToken` through wherever the signature allows one; inject `TimeProvider`, never read `DateTime.Now` / `DateTime.UtcNow`.
- Tests assert the exact value (never only "not null" or "did not throw"), never use `Thread.Sleep` / `Task.Delay`, and pass `TestContext.Current.CancellationToken`.

Details: `/csharp/coding-standards/`, `/csharp/async-patterns/`, `/csharp/type-design/`, `/csharp/enum-conventions/`, `/testing/philosophy/`, `/testing/assertions/`, `/getting-started/project-scaffolding/`.

### Akka.NET

- Domain state lives in its own `sealed class <Actor>State` (never as fields on the actor), mutated only through `Apply(...)` overloads; reply with `GetSnapshot()`, never the state object.
- Never pass `IActorRef` as a constructor parameter; resolve actors with `Context.GetActor<TMarker>()` or `IActorRegistry`, and create actors with DI dependencies via `resolver.Props<T>()` (children: `Context.ResolveChildActor<T>(name)`).
- Use `PipeTo(Self, success:, failure:)` with a project-owned `XxxFailed(Exception Cause)` record; never `ContinueWith`.
- Akka.Streams: check the built-in stages first (for asking an actor the `.Ask<T>(actor, timeout)` stage); write a custom `GraphStage` or `SelectAsync` + `actor.Ask` only when no built-in stage does the job.
- Akka.Streams: stage lambdas use only their parameters and injected services; never close over actor fields, `Context`, `Sender` or other mutable state. A stream continues after a failing element only via Terp's `.ResumeOnError(log)`; never a silent resume strategy.
- Persistence: snapshot only `_state.GetPersistenceState()` at an interval (`LastSequenceNr % SnapshotInterval == 0`), never unconditionally; persistence DTOs are extend-only records. Never call `Persist`/`PersistAll` inside a `DeferAsync` callback: the events are written, but commands are no longer stashed and the actor stops processing commands afterwards.
- A backoff supervisor is optional; if a persistent actor is wrapped, use `BackoffOnStop`, never `BackoffOnFailure`; shard and region entities are never wrapped.
- Actors log with `ILoggingAdapter` (`Context.GetLogger()`), never `ILogger`; test actors with `TestProbe`s and never mock actors.

Details: `/akka/actor-design/`, `/akka/state-management/`, `/akka/messaging/`, `/akka/persistence/`, `/akka/streams/`, `/akka/supervision/`, `/akka/cluster/`, `/testing/actor-testing/`, `/observability/logging/`.

### Terp

- Use Terp before hand-rolling hosting, actor registration, actor lookup or backoff; check `https://terp.noneedconcept.org/llms.txt` before adding a helper.
- Configure the host with one `XxxSetup : ISetup<TTarget>` per concern, listed explicitly via `builder.Setups().Add<T>()` / `app.Setups().Add<T>()`; no registrations dumped in `Program.cs`.
- One actor system per host: a single class deriving from `ActorSystemSetup`; libraries declare actors with `IActorRegistration` (`services.AddActorRegistration<T>()`), applied with `builder.ApplyRegistrations(serviceProvider)` in `BuildSystem`.
- Find actors with `Context.GetActor<TMarker>()`, create them with `ResolveActor<T>()` / `Context.ResolveChildActor<T>(name)`; for per-entity actors use `WithEntityRegion<TKey>` with `IWithEntityId`, not a custom child-per-entity parent.
- Servus and Servus.Akka are retired: never add them to a project.

Details: `/terp/usage/`.

## Language

All code, specs, docs, and communication in English.

## Solution structure

```
src/
  akr.slnx
  Akr/                            # Everything: MCP server, tools, GitHub client, registry
  Akr.Tests/                      # Unit tests (xUnit v3)
```

## Architecture guardrails

- **Single project.** Everything in one project - no unnecessary abstraction layers.
  `GitHubClient` handles fetching/caching, tools call it directly.
- **Hosting-first.** Tools and responses always prefer `Akka.Hosting` APIs over HOCON.
  HOCON is the fallback, not the default.
- **No Terp.Akka.** `AkkaSetup` implements `ISetup<IServiceCollection>` and calls `AddAkka` directly instead of
  deriving from `ActorSystemSetup`: Terp.Akka pulls in Akka.Cluster.Sharding, whose trim warnings (IL2104) fail the
  native AOT publish. This is the one deliberate exception to the Terp hard rule above.
- **Token-efficient.** Return signatures and summaries by default, full source on demand.
- **Latest-by-default.** No config needed - server resolves latest Akka versions automatically.
- **Distributed as dotnet tool.** `dotnet tool install --global Akr`. Explicit MCP tool
  registration (no assembly scanning).

## Build & test

All commands run from repo root (never cd into src/):

```powershell
dotnet build src/akr.slnx
dotnet format src/akr.slnx --verify-no-changes
```

Tests are xUnit v3 on Microsoft.Testing.Platform. Run the whole solution with
`dotnet test --solution akr.slnx` from `src/`; run a single test project with `dotnet run --project <path>`:

```powershell
dotnet run --project src/Akr.Tests/Akr.Tests.csproj
```

## Versioning

Version 0.x - breaking changes are fine without migration code or compatibility shims.
Managed by release-please; never edit `<Version>` in `src/Directory.Build.props`.

## Conventions

Central package management, `TreatWarningsAsErrors`, `.editorconfig` and Slopwatch rules follow Anvil.

- Versions only in `src/Directory.Packages.props`.
- Target framework: net10.0.
- **Slopwatch** runs as a PostToolUse hook on every edit (zero tolerance for new slop).

### NuGet version-band policy

Microsoft.Extensions.* and System.* packages follow runtime-band versioning.
Always match the package major.minor band to the project's TFM:

- **net10.0 → 10.0.x packages only** (e.g. Microsoft.Extensions.DependencyInjection 10.0.16)
- **net11.0 → 11.0.x packages** (or drop the PackageReference entirely — 9 Extensions
  packages moved into the shared framework in .NET 11)

Do not upgrade Microsoft.Extensions.* or System.* packages to 11.0.x while the project
targets net10.0, even if the package ships a net10.0 build. Mixing bands causes:

- CS1705 assembly version conflicts (11.0 assemblies override the ASP.NET Core shared framework)
- NU1605 downgrade warnings when transitive dependencies still reference 10.0.x

ASP.NET Core and EF Core packages are always TFM-locked (11.x = net11.0-only).

When Renovate proposes a cross-band bump, decline it and pin to the current band's
latest patch. Upgrade the band only together with the TFM.
