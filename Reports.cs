using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

record Report(string Node, long Epoch, int Tasks, int Running, int Check, int? AlertTasks)
{
    internal static Report From(Snapshot s,string alias) => new Report(alias,s.At.ToUnixTimeSeconds(),
        s.Tasks.Count,s.Tasks.Count(x=>x.State=="running"),s.Tasks.Count(x=>x.State=="check"),
        s.History.Status=="ok" && s.History.Skipped==0 && s.Skipped==0
        ? s.History.Rows.Values.Count(entries=>entries.Any(x=>x.Alert)) : null);
    internal bool Valid() => Node!=null && Regex.IsMatch(Node,@"\A[a-z0-9][a-z0-9_-]{0,31}\z")
        && Epoch is >0 and <253402300800 && Tasks is >=0 and <=1000000
        && Running>=0 && Check>=0 && Running<=Tasks && Check<=Tasks-Running
        && (AlertTasks==null || AlertTasks>=0 && AlertTasks<=Tasks);
}

static class Reports
{
    internal const string Table = """
        CREATE TABLE IF NOT EXISTS mike_reports (
            node VARCHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
            epoch BIGINT NOT NULL,
            tasks INT UNSIGNED NOT NULL,
            running INT UNSIGNED NOT NULL,
            to_check INT UNSIGNED NOT NULL,
            alert_tasks INT UNSIGNED NULL,
            PRIMARY KEY(node,epoch), INDEX by_epoch(epoch)
        ) ENGINE=InnoDB;
        """;
    static string Insert(Report r)
    {
        if(!r.Valid())throw new FormatException("Invalid report");
        string n=r.AlertTasks?.ToString(CultureInfo.InvariantCulture)??"NULL";
        return FormattableString.Invariant($"INSERT INTO mike_reports (node,epoch,tasks,running,to_check,alert_tasks) VALUES ('{r.Node}',{r.Epoch},{r.Tasks},{r.Running},{r.Check},{n});");
    }
    const string Recent = """
        SELECT node,epoch,tasks,running,to_check,alert_tasks FROM mike_reports
        ORDER BY epoch DESC,node LIMIT 100;
        """;
    static Report Parse(string row)
    {
        var c=row.TrimEnd('\r').Split('\t');
        var r=new Report(c[0],long.Parse(c[1]),int.Parse(c[2]),int.Parse(c[3]),int.Parse(c[4]),
            c[5]=="NULL"?null:int.Parse(c[5]));
        if(!r.Valid())throw new FormatException();
        return r;
    }
    static string Arg(string[] args,string flag)
    {
        var n=Array.IndexOf(args,flag);
        if(n<0||n+1>=args.Length)throw new ArgumentException(flag);
        return args[n+1];
    }
    // The table's only unique key is (node,epoch). Fail closed on any other error.
    static bool IsDuplicate(string diagnostic) =>
        Regex.IsMatch(diagnostic, @"(?m)^ERROR 1062 \(23000\)(?: |:)");

    static async Task<string> Query(string[] args,string sql,bool insert=false)
    {
        string client=Arg(args,"--maria-client"),options=Arg(args,"--database-file");
        if(!Path.IsPathFullyQualified(client)||!Path.IsPathFullyQualified(options)||!File.Exists(options))
            throw new ArgumentException("Paths");
        var info=new ProcessStartInfo(client){
            UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,
            RedirectStandardOutput=true,RedirectStandardError=true
        };
        info.ArgumentList.Add("--defaults-file="+options);
        foreach(var arg in new[]{"--batch","--skip-column-names","--connect-timeout=5","--local-infile=0"})
            info.ArgumentList.Add(arg);
        using var child=Process.Start(info)!;
        using var timeout=new CancellationTokenSource(12000);
        var output=child.StandardOutput.ReadToEndAsync();
        var errors=child.StandardError.ReadToEndAsync();
        try
        {
            await child.StandardInput.WriteLineAsync(sql);
            child.StandardInput.Close();
            await child.WaitForExitAsync(timeout.Token);
            var diagnostic=await errors;
            if(child.ExitCode!=0)
            {
                if(insert && IsDuplicate(diagnostic))return "duplicate";
                throw new InvalidOperationException();
            }
            return await output;
        }
        finally { if(!child.HasExited)child.Kill(); }
    }
    internal static async Task<bool> Handle(string[] args)
    {
        try
        {
            if(args.Contains("--export"))
            {
                if(!OperatingSystem.IsWindows())throw new PlatformNotSupportedException();
                var report=Report.From(Jobs.Read(),Arg(args,"--export"));
                if(!report.Valid())throw new ArgumentException();
                Console.WriteLine(JsonSerializer.Serialize(report));
                return true;
            }
            if(args.Contains("--init-db")) {await Query(args,Table);Console.WriteLine("Table prête.");return true;}
            if(args.Contains("--import"))
            {
                var file=Arg(args,"--import");
                if(new FileInfo(file).Length>4096)throw new FormatException();
                var report=JsonSerializer.Deserialize<Report>(File.ReadAllText(file),new JsonSerializerOptions{
                    RespectRequiredConstructorParameters=true,
                    UnmappedMemberHandling=System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow
                })!;
                var result=await Query(args,Insert(report),insert:true);
                Console.WriteLine(result=="duplicate"?"Doublon ignoré. Première mesure conservée.":"Relevé ajouté.");
                return true;
            }
            return false;
        }
        catch(Exception)
        {
            Console.Error.WriteLine("Opération abandonnée. Vérifiez le format des compteurs, le client MariaDB, les chemins et les droits.");
            Environment.ExitCode=1;return true;
        }
    }
    static readonly SemaphoreSlim Gate=new(1);
    internal static async Task<IResult> View(string[] args,HttpRequest req)
    {
        if(req.Headers["X-Mike"]!="local")return Results.StatusCode(403);
        if(!await Gate.WaitAsync(0))return Results.StatusCode(429);
        try{
            var raw=await Query(args,Recent);
            return Results.Json(raw.Split('\n',StringSplitOptions.RemoveEmptyEntries).Select(Parse).ToArray());
        }
        catch(Exception){return Results.StatusCode(503);}
        finally{Gate.Release();}
    }
    internal static void Check()
    {
        var r=Parse("poste-1\t123\t10\t2\t1\tNULL");
        if(!IsDuplicate("ERROR 1062 (23000) at line 1: duplicate")||
           IsDuplicate("ERROR 1142 (42000) at line 1: denied")||
           IsDuplicate("ERROR 1062 (HY000): other")||Insert(r).Contains("UPDATE")||
           !Insert(r).Contains("NULL")||(r with {Node="a'b"}).Valid()||
           (r with {Check=9}).Valid()||(r with {AlertTasks=11}).Valid()||
           !Parse("test\t123\t0\t0\t0\t0").Valid())throw new Exception("Compteurs");
        Console.WriteLine("Format des compteurs et contrôles de saisie réussis.");
    }
}
