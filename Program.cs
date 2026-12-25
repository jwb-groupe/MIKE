using System.Diagnostics;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

if (args.Contains("--test"))
{
    Jobs.Check();
    History.Check();
    Catalog.Check();
    Tracker.Check();
    Reports.Check();
    ActivityProbe.Check();
    return;
}

if(await Reports.Handle(args))return;
bool reportsOnly=args.Contains("--reports-only");
int port = reportsOnly ? 51249 : args.Contains("--preview") ? 51248 : 51247;
string host = $"127.0.0.1:{port}";
string origin = "http://" + host;
var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions
{
    ContentRootPath = AppContext.BaseDirectory,
    Args = Array.Empty<string>()
});
builder.Configuration.Sources.Clear();
builder.Logging.ClearProviders();
builder.WebHost.ConfigureKestrel(k => { k.AddServerHeader = false; k.Listen(IPAddress.Loopback, port); });
var app = builder.Build();
using var reader = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("Mike.Page")!);
var page = reader.ReadToEnd().Replace("http://127.0.0.1:51247", origin);
app.Use(async (context, next) =>
{
    var req = context.Request;
    var headers = context.Response.Headers;
    headers.CacheControl = "no-store";
    headers["X-Content-Type-Options"] = "nosniff";
    headers["Content-Security-Policy"] = "default-src 'none'; script-src 'unsafe-inline'; style-src 'unsafe-inline'; connect-src 'self'; img-src data:; frame-ancestors 'none'; base-uri 'none'; form-action 'none'";
    if (req.Host.Value != host || (req.Headers.ContainsKey("Origin") && req.Headers.Origin != origin))
    {
        context.Response.StatusCode = 403;
        return;
    }
    await next();
});
app.MapGet("/", () => Results.Content(page, "text/html; charset=utf-8"));
if(reportsOnly)app.MapGet("/reports",(HttpRequest request)=>Reports.View(args,request));
else
{
app.MapGet("/activity",(HttpRequest request)=>ActivityProbe.View(request));
var gate = new SemaphoreSlim(1);
Snapshot? recent = null;
app.MapGet("/tasks", async (HttpRequest request) =>
{
    if (request.Headers["X-Mike"] != "local") return Results.StatusCode(403);
    if (!OperatingSystem.IsWindows()) return Results.StatusCode(501);
    await gate.WaitAsync(request.HttpContext.RequestAborted);
    try
    {
        if (recent is null || recent.At < DateTimeOffset.UtcNow.AddSeconds(-5))
            recent = Jobs.Read();
        return Results.Json(recent);
    }
    catch (Exception) { return Results.StatusCode(503); }
    finally { gate.Release(); }
});
var config = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Mike","sources.txt");
var opt = Array.IndexOf(args,"--sources");
if(opt>=0 && opt+1<args.Length)config=Path.GetFullPath(args[opt+1]);
var catalogGate = new SemaphoreSlim(1);
Overview? overview=null;
app.MapGet("/catalog",async (HttpRequest request)=>{
    if(request.Headers["X-Mike"]!="local")return Results.StatusCode(403);
    if(!File.Exists(config))return Results.StatusCode(404);
    await catalogGate.WaitAsync(request.HttpContext.RequestAborted);
    try
    {
        if(overview==null || overview.At<DateTime.UtcNow.AddSeconds(-15))
            overview=Catalog.Read(config);
        return Results.Json(overview);
    }
    catch(Exception){return Results.StatusCode(503);}
    finally{catalogGate.Release();}
});
}
try { await app.StartAsync(); }
catch (IOException)
{
    Console.Error.WriteLine($"Port local {port} indisponible. Vérifiez si une instance de Mike est déjà ouverte.");
    Environment.ExitCode = 1;
    return;
}
Console.WriteLine($"Mike 0.7.0 · {origin} · Ctrl+C pour quitter");
if (OperatingSystem.IsWindows() && !args.Contains("--no-browser"))
{
    try { Process.Start(new ProcessStartInfo(origin) { UseShellExecute = true }); }
    catch { Console.WriteLine("Ouvrez l’adresse locale ci-dessus dans votre navigateur."); }
}
await app.WaitForShutdownAsync();

record Job(string Name, string Folder, string State, DateTimeOffset? Last, DateTimeOffset? Next, string? Code);
record Snapshot(DateTimeOffset At, List<Job> Tasks, int Skipped, History History);

static class Jobs
{
    static DateTimeOffset? Stamp(DateTime t) => t.Year < 1901 ? null : new DateTimeOffset(t);
    static string State(int state, DateTimeOffset? last, uint code) => state switch
    {
        0 => "unknown",
        1 => "off",
        2 => "queued",
        4 => "running",
        _ when last == null || code == 0x41303 => "never",
        _ when code == 0 => "ok",
        _ => "check"
    };

    [SupportedOSPlatform("windows")]
    public static Snapshot Read()
    {
        var items = new List<Job>();
        int skipped = 0;
        var serviceType = Type.GetTypeFromProgID("Schedule.Service", true)!;
        dynamic svc = Activator.CreateInstance(serviceType)!;
        try
        {
            svc.Connect();
            Visit(svc.GetFolder(@"\"));
        }
        finally { Marshal.ReleaseComObject(svc); }
        var history = History.Read(items);
        return new(DateTimeOffset.UtcNow, items, skipped, history);

        void Visit(dynamic folder)
        {
            try
            {
                string path = folder.Path;
                if (path.Equals(@"\Microsoft\Windows", StringComparison.OrdinalIgnoreCase)) return;
                dynamic tasks = folder.GetTasks(0);
                try
                {
                    foreach (dynamic t in tasks)
                    {
                        try
                        {
                            var last = Stamp((DateTime)t.LastRunTime);
                            uint code = unchecked((uint)(int)t.LastTaskResult);
                            var status = State((int)t.State, last, code);
                            items.Add(new((string)t.Name, path, status, last,
                                status == "off" ? null : Stamp((DateTime)t.NextRunTime),
                                last == null || status is "running" or "never" ? null : $"0x{code:X8}"));
                        }
                        catch (Exception) { skipped++; }
                        finally { Marshal.ReleaseComObject(t); }
                    }
                }
                finally { Marshal.ReleaseComObject(tasks); }
                dynamic children = folder.GetFolders(0);
                try { foreach (dynamic child in children) Visit(child); }
                finally { Marshal.ReleaseComObject(children); }
            }
            catch (Exception) when (items.Count > 0 || (string)folder.Path != @"\") { skipped++; }
            finally { Marshal.ReleaseComObject(folder); }
        }
    }

    public static void Check()
    {
        var now = DateTimeOffset.Now;
        var checks = new bool[] {
            State(3,now,0)=="ok", State(3,now,1)=="check", State(1,now,1)=="off",
            State(4,null,0)=="running", State(3,null,0)=="never", State(2,now,1)=="queued",
            State(3,now,0x41303)=="never", State(0,now,0)=="unknown",
            Stamp(new DateTime(1899,12,30))==null, Stamp(DateTime.Now)!=null
        };
        if (checks.Contains(false)) throw new InvalidOperationException("Vérifier les statuts.");
        Console.WriteLine($"{checks.Length} contrôles réussis.");
    }
}
