using System.Diagnostics.Eventing.Reader;
using System.Runtime.Versioning;
using System.Xml.Linq;

// Only metadata of visible tasks. Do not retain user names, commands or raw events.
record Entry(DateTimeOffset At, string Kind, string? Code, bool Alert, long? Id)
{
    // Match only the same Windows instance within one task. Never return the GUID.
    internal Guid? Instance { get; init; }
    internal int Type { get; init; }
}
record History(string Status, Dictionary<string,List<Entry>> Rows, int Skipped)
{
    internal static Entry? Parse(int type, DateTimeOffset at, long? id, string? raw)
    {
        uint? result = uint.TryParse(raw, out var u) ? u :
            int.TryParse(raw, out var i) ? unchecked((uint)i) : null;
        string? code = result.HasValue ? $"0x{result.Value:X8}" : null;
        Entry? entry = type switch
        {
            100 => new(at, "Démarrage", null, false, id),
            101 => new(at, "Démarrage impossible", code, true, id),
            102 => new(at, "Fin de tâche", null, false, id),
            111 => new(at, "Interruption", null, true, id),
            322 => new(at, "Départ ignoré · tâche déjà active", null, true, id),
            329 => new(at, "Délai dépassé", null, true, id),
            201 => new(at, "Fin d’action", code, result != 0, id),
            202 or 203 => new(at, "Erreur d’action", code, true, id),
            _ => null
        };
        return entry is null ? null : entry with {Type=type};
    }

    internal static void LinkTimeouts(List<Entry> events)
    {
        var timeouts=events.Where(e=>e.Type==329 && e.Instance.HasValue)
            .Select(e=>e.Instance!.Value).ToHashSet();
        if(timeouts.Count==0)return;
        for(int i=0;i<events.Count;i++)
        {
            var e=events[i];
            if(e.Type==201 && e.Code=="0x8007050B" && e.Instance is Guid key && timeouts.Contains(key))
                events[i]=e with {Kind="Fin d’action liée au délai dépassé", Alert=false};
        }
    }

    [SupportedOSPlatform("windows")]
    internal static History Read(List<Job> jobs)
    {
        const string log = "Microsoft-Windows-TaskScheduler/Operational";
        const string xpath = "*[System[(EventID=100 or EventID=101 or EventID=102 or EventID=111 or EventID=201 or EventID=202 or EventID=203 or EventID=322 or EventID=329) and TimeCreated[timediff(@SystemTime) <= 86400000]]]";
        var paths = jobs.Select(j=>j.Folder.TrimEnd('\\') + "\\" + j.Name)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToDictionary(x=>x,x=>new List<Entry>(),StringComparer.OrdinalIgnoreCase);
        int skipped = 0;
        try
        {
            using var config = new EventLogConfiguration(log);
            if (!config.IsEnabled) return new("disabled",paths,0);
            using var reader = new EventLogReader(new EventLogQuery(log,PathType.LogName,xpath)
                { ReverseDirection = true });
            for (int n=0; n<=15000; n++)
            {
                using var record = reader.ReadEvent();
                if (record == null) return new("ok",paths,skipped);
                if (n==15000) return new("limited",paths,skipped);
                try
                {
                    if (record.TimeCreated is not DateTime at) { skipped++; continue; }
                    var fields = XElement.Parse(record.ToXml()).Descendants()
                        .Where(x=>x.Name.LocalName=="Data").ToList();
                    string? Value(string name) => fields.FirstOrDefault(x=>(string?)x.Attribute("Name")==name)?.Value;
                    string? path = Value("TaskName");
                    if (path == null) { skipped++; continue; }
                    if (!paths.TryGetValue(path,out var events)) continue;
                    var item = Parse(record.Id,at,record.RecordId,Value("ResultCode"));
                    if(item!=null)
                    {
                        if(Guid.TryParse(Value("TaskInstanceId")??Value("InstanceId"),out var key) && key!=Guid.Empty)
                            item=item with {Instance=key};
                        events.Add(item);
                    }
                }
                catch (Exception) { skipped++; }
            }
        }
        catch (Exception) { return new("unavailable",paths,skipped); }
        finally { foreach(var events in paths.Values) LinkTimeouts(events); }
        return new("limited",paths,skipped);
    }
    internal static void Check()
    {
        var t = DateTimeOffset.Now;
        var first=Guid.NewGuid();
        var end=Parse(201,t,1,"2147943691")!;
        var timeout=Parse(329,t,2,null)!;
        List<Entry> sample=[end with {Instance=first},timeout with {Instance=first},
            end with {Instance=Guid.NewGuid()},end,timeout,Parse(201,t,4,"5")! with {Instance=first}];
        LinkTimeouts(sample);
        bool[] tests = [
            !sample[0].Alert, sample[0].Code=="0x8007050B", sample[1].Alert, sample[2].Alert,
            sample[3].Alert, sample[5].Alert, Parse(322,t,3,null)!.Alert,
            !System.Text.Json.JsonSerializer.Serialize(sample).Contains(first.ToString()),
            Parse(101,t,1,"1")!.Alert, !Parse(102,t,1,null)!.Alert,
            Parse(201,t,1,"2147943691")!.Code=="0x8007050B",
            Parse(201,t,1,"-1")!.Code=="0xFFFFFFFF",
            Parse(201,t,1,null)!.Alert, !Parse(201,t,1,"0")!.Alert,
            Parse(111,t,1,null)!.Alert, Parse(203,t,1,"5")!.Alert,
            Parse(100,t,1,null)!.Kind=="Démarrage", Parse(0,t,1,null)==null
        ];
        if (tests.Contains(false)) throw new InvalidOperationException("Vérifier le journal.");
        Console.WriteLine($"{tests.Length} contrôles du journal réussis.");
    }
}
