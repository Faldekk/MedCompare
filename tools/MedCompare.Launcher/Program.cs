using System.Diagnostics;
using System.Text.Json;

try { await Start(); }
catch (Exception error) { Console.Error.WriteLine(error.Message); Environment.ExitCode = 1; }

async Task Start()
{
    var mode = args.FirstOrDefault() ?? "Desktop";
    if (!new[]{"Desktop","Backend","BuildDesktop","BuildBackend","StopBackend","Status"}.Contains(mode)) throw new ArgumentException("Unknown launcher mode.");
    var rootArgument = Array.IndexOf(args,"--root");
    var root = Path.GetFullPath(rootArgument >= 0 && args.Length > rootArgument+1 ? args[rootArgument+1] : Environment.CurrentDirectory);
    if (!File.Exists(Path.Combine(root,"MedCompare.sln"))) throw new ArgumentException("Open the repository folder containing MedCompare.sln.");
    string Safe(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("Missing copy path in .local/launch.json.");
        var full=Path.GetFullPath(path,root);
        var active=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ClinicDaddy");
        if (full.Equals(active,StringComparison.OrdinalIgnoreCase)||full.StartsWith(active+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("Active user profile is forbidden. Select a separate copy.");
        FileSystemInfo? entry=File.Exists(full)?new FileInfo(full):new DirectoryInfo(full);
        while(entry is not null){if(entry.Exists&&(entry.Attributes&FileAttributes.ReparsePoint)!=0)throw new ArgumentException("Junction/symlink copy paths are forbidden.");entry=entry is FileInfo file?file.Directory:((DirectoryInfo)entry).Parent;}
        return full;
    }
    var configPath=Safe(".local/launch.json");
    if(!File.Exists(configPath))throw new FileNotFoundException("Create .local/launch.json from scripts/launch.example.json and select your database COPY. No empty database will be generated.");
    var config=JsonSerializer.Deserialize<LaunchConfig>(await File.ReadAllTextAsync(configPath))!;
    var localDotnet=Path.Combine(root,".dotnet","dotnet.exe");var dotnet=File.Exists(localDotnet)?localDotnet:"dotnet";
    async Task Run(string executable,IEnumerable<string> parameters,Dictionary<string,string>? environment=null)
    {
        var start=new ProcessStartInfo(executable){WorkingDirectory=root,UseShellExecute=false};
        foreach(var value in parameters)start.ArgumentList.Add(value);
        if(environment is not null)foreach(var (key,value) in environment)start.Environment[key]=value;
        using var process=Process.Start(start)??throw new IOException("Could not start "+executable);
        await process.WaitForExitAsync();if(process.ExitCode!=0)throw new IOException($"{executable}: exit {process.ExitCode}");
    }
    if(mode is "Desktop" or "BuildDesktop")
    {
        var profile=Safe(config.DesktopProfile);var app=Safe(config.DesktopBuild);var database=Safe(Path.Combine(profile,"data","medcompare.db"));
        RequireDatabase(database);
        if(Process.GetProcessesByName("MedCompare.App").Length>0){Console.WriteLine("MedCompare is already running. Use its window, or close it before starting another copy/build.");return;}
        if(mode=="BuildDesktop")await Run(dotnet,["build","src/MedCompare.App/MedCompare.App.csproj","-c","Release","-o",app,"-p:IncludeBundledDatabase=false","-p:IncludeLocalConfiguration=false"]);
        var exe=Path.Combine(app,"MedCompare.App.exe");if(!File.Exists(exe))throw new FileNotFoundException("Desktop build missing. Run the BuildDesktop VS Code task first.");
        var settings=Safe(Path.Combine(app,"appsettings.json"));
        if(!File.Exists(settings)&&mode=="BuildDesktop")await File.WriteAllTextAsync(settings,"""{"Database":{"Provider":"SQLite"},"ConnectionStrings":{"DefaultConnection":"Data Source=data/medcompare.db"},"Rag":{"AllowNeedsReview":true,"Ollama":{"Enabled":true},"Embeddings":{"Enabled":false}}}""");
        if(!File.Exists(settings))throw new FileNotFoundException("Desktop appsettings.json is required. Use BuildDesktop or the SQLite copy configuration in QUICKSTART.md.");
        using var json=JsonDocument.Parse(await File.ReadAllTextAsync(settings));
        if(json.RootElement.GetProperty("Database").GetProperty("Provider").GetString()!="SQLite" || json.RootElement.GetProperty("ConnectionStrings").GetProperty("DefaultConnection").GetString()?.Replace('\\','/')!="Data Source=data/medcompare.db")throw new InvalidDataException("Desktop must use the isolated SQLite profile connection.");
        var preferences=Safe(Path.Combine(profile,"user-settings.json"));
        if(File.Exists(preferences)){using var user=JsonDocument.Parse(await File.ReadAllTextAsync(preferences));if(user.RootElement.TryGetProperty("ConnectionStrings",out _))throw new InvalidDataException("Profile must not override database connection.");}
        var start=new ProcessStartInfo(exe){UseShellExecute=false,WorkingDirectory=app};start.Environment["CLINICDADDY_DATA_ROOT"]=profile;
        if(File.Exists(localDotnet))start.Environment["DOTNET_ROOT"]=Path.GetDirectoryName(localDotnet)!;
        var process=Process.Start(start)??throw new IOException("WPF process could not start.");
        Console.WriteLine($"MedCompare copy started, PID={process.Id}; profile={profile}");return;
    }
    var compose=new[]{"compose","-p","clinicdaddy","-f","deploy/docker/compose.backend.yaml"};
    if(mode=="Status"){await Run("docker",compose.Concat(["ps","-a"]));return;}
    if(mode=="StopBackend"){await Run("docker",compose.Concat(["stop","backend"]));return;}
    var snapshot=Safe(config.BackendSnapshot);RequireDatabase(snapshot);
    if(File.Exists(snapshot+"-wal")||File.Exists(snapshot+"-shm"))throw new IOException("Backend requires an exported standalone copy, not an open desktop database.");
    if(config.BackendPort is <1024 or >65535)throw new ArgumentException("Invalid backend port.");
    using var input=File.OpenRead(snapshot);var before=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(input));input.Close();
    var environment=new Dictionary<string,string>{{"SNAPSHOT_FILE",snapshot},{"BACKEND_PORT",config.BackendPort.ToString(System.Globalization.CultureInfo.InvariantCulture)}};
    var overlays=compose.Concat(["-f","deploy/docker/compose.snapshot.yaml"]).ToArray();
    if(mode=="BuildBackend")await Run("docker",overlays.Concat(["build","backend"]),environment);
    await Run("docker",overlays.Concat(["up","-d","--no-build","--pull","never","backend"]),environment);
    using var client=new HttpClient{Timeout=TimeSpan.FromSeconds(2)};var ready=false;
    for(var attempt=0;attempt<20;attempt++){try{using var response=await client.GetAsync($"http://127.0.0.1:{config.BackendPort}/readyz");if(response.IsSuccessStatusCode){ready=true;break;}}catch(HttpRequestException){}catch(TaskCanceledException){}await Task.Delay(500);}
    if(!ready)throw new IOException("Backend not ready. Check Docker Desktop logs for clinicdaddy/backend.");
    using var after=File.OpenRead(snapshot);if(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(after))!=before)throw new IOException("Snapshot changed unexpectedly.");
    Console.WriteLine($"Read-only backend ready: http://127.0.0.1:{config.BackendPort}/healthz; snapshot unchanged.");
}
static void RequireDatabase(string path){using var stream=File.OpenRead(path);Span<byte> header=stackalloc byte[16];if(stream.Length<1024||stream.Read(header)!=16||!header.SequenceEqual("SQLite format 3\0"u8))throw new InvalidDataException("Valid SQLite copy required; nothing was created.");}
sealed record LaunchConfig(string DesktopProfile,string DesktopBuild,string BackendSnapshot,int BackendPort=18080);
