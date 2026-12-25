using System.Text.RegularExpressions;

record Mission(string Id, string Lane, string State, bool Blocked, string[] References,
    [property:System.Text.Json.Serialization.JsonIgnore] string Key);
record Project(string Name, string[] Lanes, Mission[] Missions, bool Tracked, int Errors);
record Overview(Project[] Projects, DateTime At,Tracking Tracking);

static class Catalog
{
    static readonly Regex Lane = new(@"^(?:\|\s*`|- \*\*)(\d{3}_[A-Z]{2}_[A-Z0-9_]+)",RegexOptions.CultureInvariant);
    static readonly Regex Code = new(@"^[A-Z]{1,10}\d*(?:_\d+)?(?=_|$)");
    static readonly Regex Ref = new(@"(?<![A-Z0-9])([A-Z]{1,10}\d+(?:_\d+)?)(?![A-Z0-9])");

    static Dictionary<string,HashSet<string>> Registry(IEnumerable<string> lines)
    {
        Dictionary<string,HashSet<string>> projects=new();
        string name="";
        foreach(var line in lines)
        {
            if(line.StartsWith("## ")) name=line[3..].Trim();
            var m=Lane.Match(line);
            if(!m.Success || !Regex.IsMatch(name,@"^[A-Z0-9_-]+$")) continue;
            if(!projects.ContainsKey(name)) projects[name]=new();
            projects[name].Add(m.Groups[1].Value);
        }
        return projects;
    }
internal static string Id(string key)=>Code.Match(key).Value;
    static Mission? Parse(IEnumerable<string> lines,Dictionary<string,string>? fields=null)
    {
        Dictionary<string,string> h=fields??new();
        int n=0;
        foreach(var l in lines.Take(48))
        {
            if(n++==0){ if(l.Trim()!="---") return null; continue; }
            if(l.Trim()=="---")break;
            int k=l.IndexOf(':');
            if(k>0) h[l[..k]]=l[(k+1)..].Trim().Trim('"','\'');
        }
        string Field(string k)=>h.GetValueOrDefault(k,"");
        if(Field("type")!="mission") return null;
        string id=Code.Match(Field("mission")).Value;
        if(!id.Any(char.IsDigit)) id="—";
        string state=Field("statut");
        if(state is not ("en_cours" or "a_recetter" or "a_faire" or "a_planifier" or "terminee" or "abandonnee"))return null;
        string lane=Field("conversation");
        if(!Regex.IsMatch(lane,@"^\d{3}_[A-Z]{2}_[A-Z0-9_]+$"))lane="";
        string wait=Field("bloque_par");
        return new(id,lane,state,wait is not ("" or "[]" or "null" or "~"),
            Ref.Matches(wait).Select(m=>m.Value).Where(x=>x!=id).Distinct().Take(40).ToArray(),Field("mission"));
    }
    public static Overview Read(string config)
    {
        // Explicit local configuration only. No path is accepted from an HTTP request.
        var lines=File.ReadAllLines(config).Where(x=>x.Trim()!=""&&!x.StartsWith('#')).ToArray();
        var registry=Registry(File.ReadLines(lines[0]));
        var projects=new List<Project>();
        var tracker=new Tracker();
        foreach(var (name,lanes) in registry)
        {
            var dirs=lines.Skip(1).Where(x=>x.StartsWith(name+"=",StringComparison.Ordinal)).ToArray();
            int errors=0;
            List<Mission> missions=new();
            foreach(var dir in dirs.Distinct())
            {
                try
                {
                    foreach(var f in Directory.EnumerateFiles(dir[(name.Length+1)..],"*.md"))
                    {
                        try
                        {
                            Dictionary<string,string> fields=new();
                            var m=Parse(File.ReadLines(f),fields);
                            tracker.Add(name,m,f,fields);
                            if(m!=null && m.State is not ("terminee" or "abandonnee"))missions.Add(m);
                        }
                        catch(IOException){errors++;}
                        catch(UnauthorizedAccessException){errors++;}
                    }
                }
                catch(Exception){errors++;}
            }
            projects.Add(new(name,lanes.Order().ToArray(),missions.ToArray(),dirs.Length>0,errors));
        }
        return new(projects.ToArray(),DateTime.UtcNow,tracker.Finish(config));
    }
    public static void Check()
    {
        var r=Registry(["## DEMO","- **010_BN_ANALYSE**","| `020_CL_TEST` |","## Notes","| `123`"]);
        string[] f=["---","type: mission","mission: EX_42_IMPORT","statut: en_cours","conversation: 020_CL_TEST","bloque_par: 'attente de AB12, EX_42'","---","statut: terminee"];
        var m=Parse(f)!;
        if(r.Count!=1 || r["DEMO"].Count!=2 || !m.Blocked || m.Id!="EX_42" ||
           m.Lane!="020_CL_TEST" || !m.References.SequenceEqual(["AB12"]) ||
           Parse(["---","type: mission","statut: terminee","---"])?.State!="terminee") throw new Exception("Inventaire");
        Console.WriteLine("Inventaire et missions vérifiés sur exemples synthétiques.");
    }
}
