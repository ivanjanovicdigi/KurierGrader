// =====================================================================
//  KurierGrader  -  "Kuriér" exam A and B, Programovanie 1 (C#)
//
//  For every student's pasted code:
//    1. cleans the paste and builds it in memory; any compile error = 0 % (the rest is still tested, for the teacher)
//    2. reads the code structure (classes, property types, who calls what)
//    3. runs ~25 (B: ~33) isolated tests: each rubric function on its own, then the whole menu
//    4. scores the rubric parts (100 %) and writes feedback in Slovak
//
//  Output: output-<A|B>/  results.csv, report.html, feedback/<Name>.txt, logs/<Name>/, solution/
//
//  Run:  dotnet run -- A                    (grades ./submissions/A, then opens the report for comments)
//        dotnet run -- B                    (grades ./submissions/B)
//        dotnet run -- B C:\path\to\folder  (another folder, graded as variant B)
//        dotnet run -- A --no-serve         (only writes the files)
//        dotnet run -- selftest             (grades samples/A and samples/B, compares with samples/expected-*.txt)
//
//  What to change where:  Settings.cs = paths, limits, test runs   Rubric.cs = points and checks
// =====================================================================

using System.Diagnostics;
using System.Text;
using System.Text.Json;

// a test run of one student's program (see Probe.cs)
if (args.Length > 0 && args[0] == "--probe") return Probe.Run(args[1..]);

Console.OutputEncoding = Encoding.UTF8;
var options = args.Where(a => a.StartsWith("--")).ToHashSet();
var words   = args.Where(a => !a.StartsWith("--")).ToList();

if (words.FirstOrDefault()?.ToLowerInvariant() == "selftest") return SelfTest.Run();

var variant = words.FirstOrDefault()?.ToUpperInvariant();
if (variant is not ("A" or "B"))
{
    Console.WriteLine("Which exam? Run one of:");
    Console.WriteLine("  dotnet run -- A                  grades submissions/A (Kuriér A)");
    Console.WriteLine("  dotnet run -- B                  grades submissions/B (Kuriér B)");
    Console.WriteLine("  dotnet run -- B D:\\some\\folder   grades another folder as variant B");
    Console.WriteLine("  dotnet run -- selftest           checks the grader on the made-up samples");
    return 1;
}
Settings.Variant = variant[0];
var folder = words.Count > 1 ? words[1] : Settings.SubmissionsDir;
var full   = Path.GetFullPath(folder).TrimEnd('\\', '/');
Settings.OutDir = full == Path.GetFullPath(Settings.SubmissionsDir).TrimEnd('\\', '/')
    ? $"output-{variant}" : $"output-{variant}-{Path.GetFileName(full)}";

var results = Grader.Run(folder);
if (results is null) return 1;

// the report in the browser, with comments saved to comments/ (see Server.cs)
if (!options.Contains("--no-serve")) Server.Run(results, openBrowser: !options.Contains("--no-browser"));
return 0;


// ================= GRADING ONE FOLDER =================
static class Grader
{
    public static List<StudentResult>? Run(string submissionsDir)
    {
        if (!Directory.Exists(submissionsDir))
        {
            Console.WriteLine($"No submissions folder at '{Path.GetFullPath(submissionsDir)}'.");
            Console.WriteLine("Put one file per student there: <Name>.txt (the pasted code) or <Name>.cs.");
            return null;
        }
        Directory.CreateDirectory(Settings.OutDir);

        // One file per student; a folder per student also works (all its .cs/.txt files together).
        var submissions = Directory.GetFiles(submissionsDir)
            .Where(f => Path.GetExtension(f).ToLowerInvariant() is ".txt" or ".cs")
            .Select(f => (Name: Path.GetFileNameWithoutExtension(f), Code: File.ReadAllText(f)))
            .Concat(Directory.GetDirectories(submissionsDir).Select(d => (Name: Path.GetFileName(d),
                Code: string.Join("\n", Directory.GetFiles(d, "*.*", SearchOption.AllDirectories)
                    .Where(f => Path.GetExtension(f).ToLowerInvariant() is ".txt" or ".cs" && !f.Contains("\\obj\\") && !f.Contains("\\bin\\"))
                    .OrderBy(f => f).Select(File.ReadAllText)))))
            .OrderBy(s => s.Name, StringComparer.Create(new System.Globalization.CultureInfo("sk-SK"), true))
            .ToList();

        if (submissions.Count == 0) { Console.WriteLine($"No .txt or .cs files in {Path.GetFullPath(submissionsDir)}."); return null; }

        Console.WriteLine($"{Settings.ExamName}: {submissions.Count} submissions from {Path.GetFullPath(submissionsDir)}");
        var graderDll = typeof(Probe).Assembly.Location;
        var results   = new List<StudentResult>();
        var watch     = Stopwatch.StartNew();
        int sampleLines = Match.Lines(Settings.SampleRun).Count;

        foreach (var (name, rawCode) in submissions)
        {
            Console.Write($"{name,-28}");
            var notes = new List<string>();
            var code  = Analysis.CleanPaste(rawCode, notes);
            var facts = Analysis.Inspect(code);
            var build = Analysis.Compile(code, Path.GetFullPath(Path.Combine(Settings.WorkDir, Paths.Safe(name), "Student.dll")));
            notes.AddRange(build.Notes);
            if (facts.Aliases.Count > 0)
                notes.Add("Funkcie s iným názvom (bez zrážky bodov): " + string.Join(", ", facts.Aliases.Select(kv => $"{kv.Key} = {kv.Value}")) + ".");

            // ---------- run every test in its own process, a few at a time ----------
            var probes = new Dictionary<string, ProbeResult>();
            if (build.Dll != null)
            {
                var runs = Settings.Probes.AsParallel().WithDegreeOfParallelism(Settings.Parallel)
                    .Select(kv => (kv.Key, Result: RunProbe(graderDll, build.Dll, kv.Value, facts.Aliases))).ToList();
                foreach (var (key, r) in runs) probes[key] = r;
            }
            SaveLogs(name, build, probes);

            // ---------- score the rubric ----------
            var ctx   = new Ctx(facts, build, probes);
            var parts = Rubric.Parts.Select(part => new PartResult(part, part.Criteria.Select(cr =>
            {
                Eval e;
                try { e = cr.Check(ctx); }
                catch (Exception ex) { e = new Eval(0, $"(grader: {ex.GetType().Name} {ex.Message})", Review: true); }
                // each check in quarter points, so the checks shown in the feedback add up exactly to the section
                return new CriterionResult(cr, Math.Round(Math.Clamp(e.Share, 0, 1) * cr.Points * 4, MidpointRounding.AwayFromZero) / 4, e);
            }).ToList(),
            // a result written into the code instead of computed: the whole section is 0
            Rubric.PartFunction.TryGetValue(part.Name, out var function) ? Rubric.Hardcoded(ctx, function) : null)).ToList();

            // ---------- things the teacher should look at ----------
            var review = new List<string>();
            if (build.Status != "OK")
                review.Add($"kód sa nedá skompilovať → 0 %" + (build.Dll is null ? "" :
                    $" (inak by mal {Fmt(parts.Sum(p => p.Points))} %; nekompilujú: {string.Join(", ", build.Stubbed.DefaultIfEmpty("Main chýba"))})"));
            if (probes.Values.Any(p => p.Status == "timeout")) review.Add("niektorý test sa zacyklil");
            if (probes.Values.Any(p => p.Status == "crash"))   review.Add("program spadol celý proces (rekurzia?)");
            if (probes.Values.Any(p => p.ConsoleCall))         review.Add("Console.ReadKey/Clear – overiť ručne");
            review.AddRange(parts.SelectMany(p => p.Criteria).Where(c => c.Eval.Review && c.Eval.Feedback != null)
                .Select(c => c.Eval.Feedback!).Distinct());
            review.AddRange(parts.Where(p => p.Hardcoded != null).Select(p => $"napevno → {p.Part.Name} = 0 (overiť)"));

            var sample = Match.Diff(Match.Lines(Settings.SampleRun.Replace("\r", "")),
                                    Match.Lines(probes.GetValueOrDefault("main-sample")?.Output));

            var result = new StudentResult(name, rawCode, code, build, facts, probes, parts, notes, review, sample);
            results.Add(result);
            Console.WriteLine($"{build.Status,-16} {Fmt(result.Total),6} %   ukážka behu {sample.Same}/{sampleLines}" +
                              (result.Late ? $"   ({result.LateNote})" : ""));
        }

        // ---------- similarity between submissions (and to the model solution) ----------
        var prints = results.ToDictionary(r => r.Name, r => Analysis.Fingerprint(r.Code));
        HashSet<int>? reference = File.Exists(Settings.ReferenceFile) ? Analysis.Fingerprint(File.ReadAllText(Settings.ReferenceFile)) : null;
        foreach (var r in results)
        {
            r.MostSimilar = results.Where(o => o != r).Select(o => (o.Name, Analysis.Jaccard(prints[r.Name], prints[o.Name])))
                                   .DefaultIfEmpty(("", 0)).MaxBy(x => x.Item2);
            r.ReferenceSimilarity = reference is null ? null : Analysis.Jaccard(prints[r.Name], reference);
            if (r.MostSimilar.Score >= Settings.SimilarityWarning)
                r.Review.Add($"veľmi podobné riešeniu {r.MostSimilar.Name} ({r.MostSimilar.Score:P0})");
        }

        // ---------- save ----------
        Report.WriteCsv(Settings.ResultsFile, results);
        Report.WriteHtml(Settings.ReportFile, results);
        foreach (var r in results) Report.WriteFeedback(r);
        SolutionExport.Write(results);   // solution/Submissions.sln: every student's code as a project for Rider

        Console.WriteLine();
        Console.WriteLine($"{results.Count} submissions in {watch.Elapsed.TotalSeconds:0} s -> {Path.GetFullPath(Settings.OutDir)}");
        Console.WriteLine($"For Rider: {Path.GetFullPath(Path.Combine(Settings.SolutionDir, "Submissions.sln"))}");
        var flagged = results.Where(r => r.Review.Count > 0).Select(r => r.Name).ToList();
        if (flagged.Count > 0) Console.WriteLine($"To review by hand: {string.Join(", ", flagged)}");
        return results;
    }

    // Starts one test in a new process and reads its JSON result. Kills it after ProbeTimeout.
    static ProbeResult RunProbe(string graderDll, string studentDll, string[] probeArgs, Dictionary<string, string> aliases)
    {
        var psi = new ProcessStartInfo("dotnet")
        {
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            UseShellExecute = false, CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
        };
        psi.ArgumentList.Add(graderDll);
        psi.ArgumentList.Add("--probe");
        psi.ArgumentList.Add(studentDll);
        foreach (var a in probeArgs) psi.ArgumentList.Add(a);
        psi.Environment["GRADER_ALIASES"] = string.Join(";", aliases.Select(kv => $"{kv.Key}={kv.Value}"));
        psi.Environment["GRADER_VARIANT"] = Settings.Variant.ToString();

        using var p = Process.Start(psi)!;
        p.StandardInput.Close();
        var stdout = p.StandardOutput.ReadToEndAsync();
        var stderr = p.StandardError.ReadToEndAsync();   // the student's output, mirrored live

        if (!p.WaitForExit(Settings.ProbeTimeout))
        {
            try { p.Kill(entireProcessTree: true); } catch { }
            p.WaitForExit();
            stderr.Wait(2000);
            return new ProbeResult { Status = "timeout", Output = stderr.IsCompleted ? stderr.Result : "" };
        }
        p.WaitForExit();

        var json = stdout.Result.Split('\n').LastOrDefault(l => l.StartsWith('{'));
        if (json != null)
            try { return JsonSerializer.Deserialize<ProbeResult>(json)!; } catch { }

        return new ProbeResult
        {
            Status = "crash",
            Output = stderr.Result,
            Error  = p.ExitCode == -1073741571
                ? "program spadol na pretečení zásobníka – nekonečná rekurzia (napr. vlastnosť, ktorá vracia sama seba)"
                : $"program ukončil celý proces (kód {p.ExitCode})",
        };
    }

    static void SaveLogs(string name, CompileResult build, Dictionary<string, ProbeResult> probes)
    {
        var dir = Path.Combine(Settings.LogsDir, Paths.Safe(name));
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "build.log"),
            $"{build.Status}\n\n{string.Join("\n", build.Errors)}\n\nStubbed: {string.Join(", ", build.Stubbed)}\n");
        foreach (var (key, r) in probes)
            File.WriteAllText(Path.Combine(dir, key + ".log"),
                $"typed: {string.Join(" | ", Settings.Probes[key])}\nstatus: {r.Status} {r.Note} {r.Error}\n" +
                $"function: {r.Method}  returned: {r.Returned}\n\n{r.Output}");
    }

    public static string Fmt(double v) => v.ToString("0.##", System.Globalization.CultureInfo.GetCultureInfo("sk-SK"));
}


// ================= SELF-TEST =================
// Grades the made-up submissions in samples/A and samples/B and compares every total with
// samples/expected-A.txt / expected-B.txt ("Name  points" per line). Run after changing the rubric.
static class SelfTest
{
    public static int Run()
    {
        int failed = 0, total = 0;
        foreach (var v in "AB")
        {
            Settings.Variant = v;
            Settings.OutDir  = $"output-selftest-{v}";
            var expectedFile = Path.Combine("samples", $"expected-{v}.txt");
            var expected = File.ReadAllLines(expectedFile)
                .Select(l => l.Split('#')[0].Trim()).Where(l => l != "")
                .Select(l => l.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
                .ToDictionary(x => x[0], x => double.Parse(x[1].Replace(',', '.'), System.Globalization.CultureInfo.InvariantCulture));

            var results = Grader.Run(Path.Combine("samples", v.ToString())) ?? [];
            Console.WriteLine();
            foreach (var r in results)
            {
                total++;
                if (!expected.TryGetValue(r.Name, out var want)) { failed++; Console.WriteLine($"  ? {v}/{r.Name}: {Grader.Fmt(r.Total)} (not in {expectedFile})"); continue; }
                bool ok = Math.Abs(r.Total - want) < 0.001;
                if (!ok) failed++;
                Console.WriteLine($"  {(ok ? "ok  " : "FAIL")} {v}/{r.Name,-24} {Grader.Fmt(r.Total),6}  (expected {Grader.Fmt(want)})");
            }
            foreach (var missing in expected.Keys.Except(results.Select(r => r.Name)))
            {
                failed++; total++;
                Console.WriteLine($"  FAIL {v}/{missing}: listed in {expectedFile} but no such sample");
            }
            Console.WriteLine();
        }
        Console.WriteLine(failed == 0 ? $"Self-test passed: {total} samples." : $"Self-test FAILED: {failed} of {total} samples.");
        return failed == 0 ? 0 : 1;
    }
}


// ================= TYPES =================
record CriterionResult(Criterion Criterion, double Points, Eval Eval);

// Hardcoded: why the section is 0 because its result is written into the code (null = computed)
record PartResult(Part Part, List<CriterionResult> Criteria, string? Hardcoded = null)
{
    public double Checks => Criteria.Sum(c => c.Points);   // already quarter points each
    public double Points => Hardcoded != null ? 0 : Checks;
}

sealed class StudentResult(string name, string rawCode, string code, CompileResult build, StaticFacts facts,
                           Dictionary<string, ProbeResult> probes, List<PartResult> parts, List<string> notes,
                           List<string> review, (int Same, List<(char Kind, string Line)> Diff) sample)
{
    public string Name => name;
    public string RawCode => rawCode;
    public string Code => code;
    public CompileResult Build => build;
    public StaticFacts Facts => facts;
    public Dictionary<string, ProbeResult> Probes => probes;
    public List<PartResult> Parts => parts;
    public List<string> Notes => notes;
    public List<string> Review => review;
    public (int Same, List<(char Kind, string Line)> Diff) Sample => sample;
    // Code that doesn't compile scores 0. The parts are still tested where possible, for the teacher only.
    public bool Compiles => Build.Status == "OK";
    public double WouldBe => Parts.Sum(p => p.Points);
    public double Achieved => Compiles ? WouldBe : 0;      // before the late penalty
    // handed in late (the name ends with "Late"): LateFactor of the points earned
    public bool Late => Settings.IsLate(Name);
    public double Total => Late ? Math.Round(Achieved * Settings.LateFactor, 2) : Achieved;
    public string LateNote => Late ? $"odovzdané neskoro: {Grader.Fmt(Settings.LateFactor * 100)} % z {Grader.Fmt(Achieved)}" : "";
    public (string Name, double Score) MostSimilar { get; set; }
    public double? ReferenceSimilarity { get; set; }
}
