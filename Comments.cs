// =====================================================================
//  Comments: the teacher's notes, one JSON file per student in comments/.
//  Written from the report page (Server.cs); added to the student's feedback and to the CSV.
//
//    { "general": "Pekne riešené menu.", "lines": { "31": "= namiesto ==" } }
// =====================================================================

using System.Text.Encodings.Web;
using System.Text.Json;

sealed class TeacherComments
{
    public string General { get; set; } = "";
    public Dictionary<int, string> Lines { get; set; } = [];   // line number in the pasted code -> comment

    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsEmpty => General.Trim() == "" && Lines.Count == 0;
}

static class Comments
{
    public static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy        = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented               = true,
        Encoder                     = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,  // readable Slovak in the files
    };

    static string PathOf(string student) => Path.Combine(Settings.CommentsDir, Paths.Safe(student) + ".json");

    public static TeacherComments Load(string student)
    {
        try
        {
            var path = PathOf(student);
            if (File.Exists(path)) return JsonSerializer.Deserialize<TeacherComments>(File.ReadAllText(path), Json) ?? new();
        }
        catch (Exception e) { Console.WriteLine($"  comments of {student} unreadable: {e.Message}"); }
        return new();
    }

    public static void Save(string student, TeacherComments c)
    {
        c.General = c.General.Trim();
        c.Lines   = c.Lines.Where(kv => kv.Key > 0 && kv.Value.Trim() != "").ToDictionary(kv => kv.Key, kv => kv.Value.Trim());
        var path  = PathOf(student);
        if (c.IsEmpty) { if (File.Exists(path)) File.Delete(path); return; }
        Directory.CreateDirectory(Settings.CommentsDir);
        File.WriteAllText(path, JsonSerializer.Serialize(c, Json));
    }
}

static class Paths
{
    // a student's name as a file name
    public static string Safe(string name) => string.Concat(name.Select(ch => Path.GetInvalidFileNameChars().Contains(ch) ? '_' : ch));
}
