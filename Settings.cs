// =====================================================================
//  SETTINGS: variant, paths, time limits, how strictly texts are compared, and the test runs.
//  The rubric itself (parts, points, what each check looks at) is in Rubric.cs.
// =====================================================================

using System.Text.RegularExpressions;

static class Settings
{
    // ================= VARIANT =================
    // A = the same scope as Filmotéka. B = A plus the class Zakaznik (Prijemca of each package)
    // and the functions VypisDoMesta and VypisNajtazsi. Chosen on the command line: dotnet run -- B
    public static char Variant { get; set; } = 'A';
    public static bool IsB => Variant == 'B';
    public static string ExamName => $"Kuriér {Variant}";

    // ================= PATHS =================
    public static string SubmissionsDir => Path.Combine("submissions", Variant.ToString()); // <Name>.txt or <Name>.cs per student
    public static string ReferenceFile  => Path.Combine("reference", $"Kurier-{Variant}.cs"); // model solution, for the similarity column
    public const int    ServePort      = 5050;                  // the report with comments: http://localhost:5050

    // Where the results go: output-A/ for submissions/A, output-A-<folder>/ for any other folder,
    // so a test run never overwrites real results.
    public static string OutDir { get; set; } = "output-A";
    public static string ResultsFile => Path.Combine(OutDir, "results.csv");   // one row per student, opens in Excel
    public static string ReportFile  => Path.Combine(OutDir, "report.html");   // everything, for the teacher
    public static string FeedbackDir => Path.Combine(OutDir, "feedback");      // <Name>.txt: Slovak feedback for the student
    public static string LogsDir     => Path.Combine(OutDir, "logs");          // <Name>/<test>.log: what each run printed
    public static string WorkDir     => Path.Combine(OutDir, "work");          // compiled student programs
    public static string CommentsDir => Path.Combine(OutDir, "comments");      // <Name>.json: the teacher's comments
    public static string SolutionDir => Path.Combine(OutDir, "solution");      // Submissions.sln: every student's code for Rider

    // ================= LATE SUBMISSIONS =================
    // A file (or folder) whose name ends with "Late" was handed in late, e.g. "Jan Novak Late.txt"
    // or "JanNovakLate.txt": it gets LateFactor of the points it earned. The feedback shows the
    // name without "Late".
    public const double LateFactor = 0.8;
    static readonly Regex LateSuffix = new(@"[\s_.\-]*late\s*$", RegexOptions.IgnoreCase);
    public static bool   IsLate(string name)      => LateSuffix.IsMatch(name);
    public static string WithoutLate(string name) => LateSuffix.Replace(name, "");

    // ================= LIMITS =================
    public static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(5); // one test run; then it counts as a loop
    public static readonly int Parallel = Math.Max(2, Environment.ProcessorCount - 1);

    // ================= TEXT STRICTNESS =================
    // Share of a check's points for a printed text that is ... (see Matching.cs)
    public const double Exact   = 1.00;  // exactly as in the assignment
    public const double Near    = 0.75;  // only case / diacritics / spaces / punctuation differ
    public const double Content = 0.50;  // right values, different wording or format
    public const double Partial = 0.25;  // some of the values

    // A menu branch for a command that exists but is empty or doesn't work still earns at least
    // this many points. A: All/Pending 1.5, Load/Deliver 2.  B: All/Pending 1, the others 1.5.
    public static double MenuBranchPoints => IsB ? 0.5 : 1.0;

    // Pairs of submissions at least this similar are flagged for review (0-1). Information only.
    public const double SimilarityWarning = 0.60;

    // ================= TEST RUNS =================
    // Each run is a separate process. Datasets A, X, W are in Probe.cs:
    //   A = P1 4 kg doručený, P2 12 kg, P3 7 kg (the assignment's data; in B with the recipients)
    //   X = R4 15 kg doručený, R5 9 kg, R6 5 kg, R7 6 kg     W = P1 4 kg, R8 10 kg (both delivered)
//   No sum in X or W is 19, the assignment's answer: 19 for other packages means hardcoded.
    // "info A 0" = VypisInfo of the dataset's first package.
    // "main" runs the whole program; the following words are typed in, one per line.
    public static Dictionary<string, string[]> Probes => IsB ? ProbesB : ProbesA;

    static readonly Dictionary<string, string[]> ProbesA = Build(false);
    static readonly Dictionary<string, string[]> ProbesB = Build(true);

    static Dictionary<string, string[]> Build(bool b)
    {
        var p = new Dictionary<string, string[]>
        {
            ["info-delivered"]  = ["info", "A", "0"],
            ["info-pending"]    = ["info", "X", "1"],
            ["add"]             = ["add"],
            ["all-A"]           = ["all", "A"],
            ["all-X"]           = ["all", "X"],
            ["pending-A"]       = ["pending", "A"],
            ["pending-X"]       = ["pending", "X"],
            ["pending-W"]       = ["pending", "W"],
            ["load-A"]          = ["load", "A"],
            ["load-X"]          = ["load", "X"],
            ["load-W"]          = ["load", "W"],
            ["deliver-new"]     = ["deliver", "A", "P3"],
            ["deliver-again"]   = ["deliver", "A", "P1"],
            ["deliver-missing"] = ["deliver", "A", "P9"],
        };
        if (b)
        {
            p["city-A"]    = ["city", "A", "Nitra"];
            p["city-none"] = ["city", "A", "Senec"];
            p["city-X"]    = ["city", "X", "Senec"];
            p["max-A"]     = ["max", "A"];
            p["max-X"]     = ["max", "X"];
            p["max-W"]     = ["max", "W"];
        }
        p["main-all"]     = ["main", "All", "Exit"];
        p["main-loop"]    = ["main", "All", "Load", "Pending", "Exit"];
        p["main-pending"] = ["main", "Pending", "Exit"];
        p["main-load"]    = ["main", "Load", "Exit"];
        p["main-deliver"] = ["main", "Deliver", "P3", "Pending", "Exit"];
        if (b)
        {
            p["main-city"] = ["main", "City", "Nitra", "Exit"];
            p["main-max"]  = ["main", "Max", "Exit"];
        }
        p["main-exit"]    = ["main", "Exit"];
        p["main-unknown"] = ["main", "xyz", b ? "max" : "pending", "Exit"];
        // the sample run: everything typed after "Zadaj ...: "
        p["main-sample"]  = ["main", .. Regex.Matches(b ? SampleRunB : SampleRunA, @"^Zadaj [^:\n]+: (.*)$", RegexOptions.Multiline)
                                         .Select(m => m.Groups[1].Value.Trim())];
        return p;
    }

    // The assignment's sample run, with the typed text included (the grader echoes the input).
    // main-sample is compared to it line by line: shown in the report, no points of its own.
    public static string SampleRun => IsB ? SampleRunB : SampleRunA;

    const string SampleRunA = """
        Príkazy: All, Pending, Load, Deliver, Exit
        Zadaj príkaz: All
        P1, 4 kg, doručený
        P2, 12 kg, nedoručený
        P3, 7 kg, nedoručený
        Zadaj príkaz: Pending
        P2, 12 kg, nedoručený
        P3, 7 kg, nedoručený
        Zadaj príkaz: Load
        V dodávke zostáva: 19 kg
        Zadaj príkaz: Deliver
        Zadaj kód balíka: P3
        Balík P3 je doručený.
        Zadaj príkaz: Deliver
        Zadaj kód balíka: P1
        Balík P1 už bol doručený.
        Zadaj príkaz: Deliver
        Zadaj kód balíka: P9
        Balík P9 sa v dodávke nenachádza.
        Zadaj príkaz: Pending
        P2, 12 kg, nedoručený
        Zadaj príkaz: Load
        V dodávke zostáva: 12 kg
        Zadaj príkaz: pending
        Neznámy príkaz.
        Zadaj príkaz: Exit
        Koniec programu.
        """;

    const string SampleRunB = """
        Príkazy: All, Pending, Load, Deliver, City, Max, Exit
        Zadaj príkaz: All
        P1, 4 kg, doručený, Ján Kováč, Nitra
        P2, 12 kg, nedoručený, Eva Malá, Trnava
        P3, 7 kg, nedoručený, Igor Tóth, Nitra
        Zadaj príkaz: Pending
        P2, 12 kg, nedoručený, Eva Malá, Trnava
        P3, 7 kg, nedoručený, Igor Tóth, Nitra
        Zadaj príkaz: Load
        V dodávke zostáva: 19 kg
        Zadaj príkaz: City
        Zadaj mesto: Nitra
        P3, 7 kg, nedoručený, Igor Tóth, Nitra
        Zadaj príkaz: City
        Zadaj mesto: Senec
        Do mesta Senec nevezieme žiadny balík.
        Zadaj príkaz: Max
        P2, 12 kg, nedoručený, Eva Malá, Trnava
        Zadaj príkaz: Deliver
        Zadaj kód balíka: P2
        Balík P2 je doručený.
        Zadaj príkaz: Deliver
        Zadaj kód balíka: P1
        Balík P1 už bol doručený.
        Zadaj príkaz: Deliver
        Zadaj kód balíka: P9
        Balík P9 sa v dodávke nenachádza.
        Zadaj príkaz: Max
        P3, 7 kg, nedoručený, Igor Tóth, Nitra
        Zadaj príkaz: Deliver
        Zadaj kód balíka: P3
        Balík P3 je doručený.
        Zadaj príkaz: Max
        Všetky balíky sú doručené.
        Zadaj príkaz: Load
        V dodávke zostáva: 0 kg
        Zadaj príkaz: max
        Neznámy príkaz.
        Zadaj príkaz: Exit
        Koniec programu.
        """;
}
