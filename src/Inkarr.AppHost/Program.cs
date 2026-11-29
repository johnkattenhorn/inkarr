var builder = DistributedApplication.CreateBuilder(args);

var repoRoot = Path.GetFullPath(Path.Combine(builder.AppHostDirectory, "..", ".."));
var dataDir = Path.Combine(repoRoot, "data");
var libraryDir = Path.Combine(dataDir, "ebooks");
Directory.CreateDirectory(libraryDir);

var api = builder.AddProject<Projects.Inkarr_Api>("api")
    .WithHttpHealthCheck("/health")
    .WithEnvironment("Inkarr__DataDir", dataDir)
    .WithEnvironment("Inkarr__LibraryDir", libraryDir);

builder.AddViteApp("web", "../../web")
    .WithReference(api)
    .WaitFor(api)
    .WithExternalHttpEndpoints();

await builder.Build().RunAsync();
