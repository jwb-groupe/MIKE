using System.Diagnostics;
using System.Runtime.Versioning;

record LocalTool(string Name, int Processes, int Compared, double? CpuMs);
record LocalSample(DateTimeOffset At, long WindowMs, int Skipped, LocalTool[] Tools);

static class ActivityProbe
{
    // Private matching key, never exposed by the API.
    readonly record struct Key(int Pid, long Born, string Tool);
    record Reading(Dictionary<Key,long> Ticks,int Errors);
    static readonly string[] Names=["Claude Code","Codex","Claude","ChatGPT"];
    static readonly SemaphoreSlim Gate=new(1);
    static LocalSample? recent;
    // Access is serialized by Gate. Reuse classifications for one scan only.
    static Dictionary<(int,long),string> known=new();
    static string? Identify(string process,string? path)
    {
        if(process=="codex")return "Codex";
        if(process=="ChatGPT")return "ChatGPT";
        if(process!="claude" || string.IsNullOrWhiteSpace(path))return null;
        if(path.Contains(@"\claude-code\",StringComparison.OrdinalIgnoreCase))return "Claude Code";
        return path.EndsWith(@"\app\Claude.exe",StringComparison.OrdinalIgnoreCase) ? "Claude" : null;
    }

    [SupportedOSPlatform("windows")]
    static Reading Read()
    {
        using var self=Process.GetCurrentProcess();
        int session=self.SessionId, errors=0;
        var ticks=new Dictionary<Key,long>();
        Dictionary<(int,long),string> seen=new();
        foreach(var name in new[]{"claude","codex","ChatGPT"})
        {
            foreach(var p in Process.GetProcessesByName(name))
            {
                using(p)
                {
                    try
                    {
                        if(p.SessionId!=session)continue;
                        var identity=(p.Id,p.StartTime.ToUniversalTime().Ticks);
                        if(!known.TryGetValue(identity,out var tool))
                            tool=Identify(name,name=="claude"?p.MainModule?.FileName:null);
                        if(tool==null){errors++;continue;}
                        seen[identity]=tool;
                        var key=new Key(identity.Item1,identity.Item2,tool);
                        ticks[key]=p.TotalProcessorTime.Ticks;
                    }
                    catch(Exception ex) when(ex is InvalidOperationException or System.ComponentModel.Win32Exception
                        or NotSupportedException or UnauthorizedAccessException){errors++;}
                }
            }
        }
        known=seen;
        return new(ticks,errors);
    }

    static LocalSample Compare(Reading a,Reading b,long ms)
    {
        var tools=new List<LocalTool>();
        foreach(var name in Names)
        {
            int present=0, matched=0;
            long delta=0;
            foreach(var (key,end) in b.Ticks)
            {
                if(key.Tool!=name)continue;
                present++;
                if(!a.Ticks.TryGetValue(key,out var start)||end<start)continue;
                matched++;
                delta+=end-start;
            }
            tools.Add(new(name,present,matched,matched==0?null:Math.Round(TimeSpan.FromTicks(delta).TotalMilliseconds,1)));
        }
        return new(DateTimeOffset.UtcNow,ms,a.Errors+b.Errors,tools.ToArray());
    }

    internal static async Task<IResult> View(HttpRequest request)
    {
        if(request.Headers["X-Mike"]!="local")return Results.StatusCode(403);
        if(!OperatingSystem.IsWindows())return Results.StatusCode(501);
        await Gate.WaitAsync(request.HttpContext.RequestAborted);
        try
        {
            if(recent==null || recent.At<DateTimeOffset.UtcNow.AddSeconds(-4))
            {
                var a=Read();
                var clock=Stopwatch.StartNew();
                await Task.Delay(1000);
                var b=Read();
                recent=Compare(a,b,clock.ElapsedMilliseconds);
            }
            return Results.Json(recent);
        }
        catch(Exception){return Results.StatusCode(503);}
        finally{Gate.Release();}
    }

    internal static void Check()
    {
        var a=new Key(1,11,"Codex");
        var b=new Key(2,22,"Claude Code");
        var c=new Key(3,33,"Claude");
        var result=Compare(new(new(){[a]=10000,[b]=12000,[c]=20000},1),
            new(new(){[a]=30000,[b with {Born=44}]=80000,[c]=20000},0),1000);
        if(Identify("claude",@"C:\Example\claude-code\v1\claude.exe")!="Claude Code" ||
           Identify("claude",@"C:\Example\app\Claude.exe")!="Claude" || Identify("claude",null)!=null ||
           result.Tools[0].CpuMs!=null || result.Tools[0].Processes!=1 || result.Tools[1].CpuMs!=2 ||
           result.Tools[2].CpuMs!=0 || result.Tools[3].Processes!=0 || result.Skipped!=1)
            throw new Exception("Échantillon de processus");
        Console.WriteLine("Échantillonnage, absence et remplacement de processus vérifiés.");
    }
}
