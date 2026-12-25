using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.VisualBasic.FileIO;

record RecordLine(string Project,string Mission,string Lane,string At,string Stage,
    string Summary,string Source,string Digest);
record Evidence(string Day,string Lane,string Kind,string Text,string Source,string Integrity);
record Route(string Project,string Id,string Owner,string State,List<Evidence> Steps);
record Tracking(Route[] Routes,int InvalidRows,int Unlinked,int Unavailable,int ExtraComments);
record Settings(Dictionary<string,string> Registers, RecordLine[] Events);

sealed class Tracker
{
    readonly Dictionary<(string,string),List<Mission>> index=new();
    readonly Dictionary<(string,string),Route> routes=new();
    readonly List<(string Project,string File,Dictionary<string,string> Fields)> notes=new();
    readonly HashSet<string> pinned=new(StringComparer.OrdinalIgnoreCase);
    int invalid,unlinked,unavailable,extraComments;

    public void Add(string project, Mission? m,string file,Dictionary<string,string> fields)
    {
        if(m!=null && m.Id!="—")
        {
            var key=(project,m.Id);
            if(!index.ContainsKey(key))index[key]=new();
            index[key].Add(m);
        }
        else if(fields.GetValueOrDefault("type") is "rapport" or "controle" or "note_recette"
            or "recette" or "livrable" or "livraison" or "note_analyse")
            notes.Add((project,file,fields));
    }

    bool Link(string project,string mission,Evidence step)
    {
        var key=(project,Catalog.Id(mission));
        if(!index.TryGetValue(key,out var found)||found.Count!=1)return false;
        var m=found[0];
        if(mission!=m.Id&&mission!=m.Key)return false;
        if(!routes.TryGetValue(key,out var route))
            routes[key]=route=new(project,m.Id,m.Lane,m.State,new());
        if(!route.Steps.Contains(step))route.Steps.Add(step);
        return true;
    }
    static bool DateOk(string? date)=>DateOnly.TryParseExact(date,"yyyy-MM-dd",
        CultureInfo.InvariantCulture,DateTimeStyles.None,out _);
    static bool ValidLane(string? lane)=>lane!=null&&Regex.IsMatch(lane,@"\A\d{3}_(CL|BN)_[A-Z0-9_]+\z");
    static bool Local(string path)=>Path.IsPathFullyQualified(path)&&!path.StartsWith(@"\\")&&!path.StartsWith("//");
    static string Integrity(string file,string expected)
    {
        try
        {
            using var stream=File.OpenRead(file);
            if(stream.Length>8*1024*1024)return "unavailable";
            return Convert.ToHexString(SHA256.HashData(stream)).Equals(expected,StringComparison.OrdinalIgnoreCase)
                ?"match":"changed";
        }
        catch(Exception){return "unavailable";}
    }

    void Record(RecordLine e)
    {
        if(e==null || !ValidLane(e.Lane) || !DateOk(e.At) ||
            e.Stage is not ("debut" or "constat" or "correctif" or "integration" or "controle" or "resultat")
            || string.IsNullOrWhiteSpace(e.Summary)||e.Summary.Length>400 ||
            string.IsNullOrEmpty(e.Project)||string.IsNullOrEmpty(e.Mission) ||
            e.Source==null || !Local(e.Source)|| !e.Source.EndsWith(".md",StringComparison.OrdinalIgnoreCase)
            || e.Digest==null || !Regex.IsMatch(e.Digest,@"\A[0-9a-fA-F]{64}\z"))
        {invalid++;return;}
        string state=Integrity(e.Source,e.Digest);
        var step=new Evidence(e.At,e.Lane,e.Stage,state=="match"?e.Summary:"",Path.GetFileName(e.Source),state);
        if(!Link(e.Project,e.Mission,step)){unlinked++;return;}
        pinned.Add(e.Project+"|"+Path.GetFullPath(e.Source));
    }

    void Register(string project,string path)
    {
        if(!Local(path)||new FileInfo(path).Length>4*1024*1024)throw new IOException();
        using var parser=new TextFieldParser(path);
        parser.SetDelimiters(";");
        var header=parser.ReadFields()??throw new InvalidDataException();
        string[] required=["lot","responsable","etat","missions_liees","mis_a_jour"];
        if(required.Any(name=>header.Count(c=>c==name)!=1))throw new InvalidDataException();
        while(!parser.EndOfData)
        {
            string[]? fields;
            try { fields=parser.ReadFields(); }
            catch(MalformedLineException){invalid++;continue;}
            if(fields==null||fields.Length<header.Length){invalid++;continue;}
            // Some exports leave semicolons unquoted inside the final, unused comment.
            // Never shift or reconstruct any of the columns we read.
            if(fields.Length>header.Length && !(header.Length==10 && header[9]=="par" &&
                header[8]=="mis_a_jour" && header[7]=="missions_liees" && header[0]=="lot" &&
                header[2]=="responsable" && header[3]=="etat" && DateOk(fields[8])))
            {invalid++;continue;}
            string Get(string name)=>fields[Array.IndexOf(header,name)];
            string lot=Get("lot"), lane=Get("responsable"),day=Get("mis_a_jour"),state=Get("etat");
            if(!Regex.IsMatch(lot,@"\A[A-Za-z0-9_.-]{1,60}\z") || !DateOk(day)
                || !Regex.IsMatch(state,@"\A[a-z_]{1,32}\z")
                || (lane!=""&&!ValidLane(lane)&&!Regex.IsMatch(lane,@"\A\d{3}_(BN|CL)\z")))
            {invalid++;continue;}
            if(fields.Length>header.Length)extraComments++;
            var ids=Get("missions_liees").Split(',',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
            var step=new Evidence(day,lane,"lot",lot+" · "+state.Replace('_',' '),Path.GetFileName(path),"registry");
            if(ids.Length==0)unlinked++;
            foreach(var id in ids.Distinct())if(!Link(project,id,step))unlinked++;
        }
    }

    public Tracking Finish(string config)
    {
        string path=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(config))!,"suivi.local.json");
        if(File.Exists(path))
        {
            try
            {
                if(new FileInfo(path).Length>2*1024*1024)throw new InvalidDataException();
                var settings=JsonSerializer.Deserialize<Settings>(File.ReadAllText(path))??throw new InvalidDataException();
                foreach(var e in settings.Events??[])Record(e);
                foreach(var (project,file) in settings.Registers??new())
                    try{Register(project,file);}catch(Exception){unavailable++;}
            }
            catch(Exception){unavailable++;}
        }
        foreach(var (project,file,h) in notes)
        {
            if(pinned.Contains(project+"|"+Path.GetFullPath(file)))continue;
            string lane=h.GetValueOrDefault("couloir")??h.GetValueOrDefault("conversation","");
            string day=h.GetValueOrDefault("date","").Split('T')[0];
            if(!DateOk(day)||!ValidLane(lane)||!h.TryGetValue("mission",out var id))continue;
            if(!Link(project,id,new(day,lane,"note",h["type"].Replace('_',' '),Path.GetFileName(file),"header")))
                unlinked++;
        }
        return new(routes.Values.ToArray(),invalid,unlinked,unavailable,extraComments);
    }

    public static void Check()
    {
        var t=new Tracker();
        var m=new Mission("EX_7","010_CL_TEST","en_cours",false,[],"EX_7_SUJET");
        t.Add("A",m,"",new());
        var e=new Evidence("2026-01-02","020_BN_TEST","controle","Essai","note.md","match");
        if(!t.Link("A","EX_7",e)||!t.Link("A","EX_7_SUJET",e)||t.Link("A","EX_7_AUTRE",e)
            ||t.Link("B","EX_7",e)||t.routes.Values.Single().Steps.Count!=1)throw new Exception("Rattachement");
        t.Add("A",m,"",new());
        if(t.Link("A","EX_7",e)||DateOk("2026-02-31")||ValidLane("020_TEST"))throw new Exception("Ambiguïté");
        Console.WriteLine("Rattachements, doublons et références ambiguës vérifiés.");
    }
}
