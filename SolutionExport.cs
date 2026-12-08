// =====================================================================
//  SolutionExport: solution/Submissions.sln with one console project per student, to open,
//  build and run their programs in Rider (or Visual Studio).
//
//    solution/Submissions.sln
//    solution/NovakJan/NovakJan.csproj
//    solution/NovakJan/NovakJanProgram.cs      <- the student's code
//
//  The code is the paste as graded: the same lines, with only Classroom's paste artifacts fixed
//  (typographic quotes, a sentence before the code), so what built for the grader builds here too.
//  Each run rewrites these files: changes made in Rider are overwritten.
// =====================================================================

using System.Security.Cryptography;
using System.Text;

static class SolutionExport
{
    const string CSharpProject = "FAE04EC0-301F-11D3-BF4B-00C04F79EFBC";   // project type of a C# project in .sln

    public static void Write(List<StudentResult> results)
    {
        Directory.CreateDirectory(Settings.SolutionDir);
        var projects = new List<(string Name, string Guid)>();

        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var r in results)
        {
            var name = ProjectName(r.Name);
            for (int i = 2; !used.Add(name); i++) name = ProjectName(r.Name) + i;   // two students, same project name
            var dir  = Path.Combine(Settings.SolutionDir, name);
            Directory.CreateDirectory(dir);

            // like a new Console App in Rider/Visual Studio, for the .NET the grader compiles with
            File.WriteAllText(Path.Combine(dir, name + ".csproj"), $"""
                <Project Sdk="Microsoft.NET.Sdk">

                  <PropertyGroup>
                    <OutputType>Exe</OutputType>
                    <TargetFramework>net{Environment.Version.Major}.0</TargetFramework>
                    <ImplicitUsings>enable</ImplicitUsings>
                    <Nullable>disable</Nullable>
                    <RootNamespace>{name}</RootNamespace>
                  </PropertyGroup>

                </Project>

                """.Replace("\n", "\r\n"), new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(dir, name + "Program.cs"), r.Code.Replace("\r", "").Replace("\n", "\r\n"), new UTF8Encoding(true));
            projects.Add((name, StableGuid(name)));
        }

        var sln = new StringBuilder();
        sln.AppendLine();
        sln.AppendLine("Microsoft Visual Studio Solution File, Format Version 12.00");
        sln.AppendLine("# Visual Studio Version 17");
        sln.AppendLine("VisualStudioVersion = 17.0.31903.59");
        sln.AppendLine("MinimumVisualStudioVersion = 10.0.40219.1");
        foreach (var (name, guid) in projects)
        {
            sln.AppendLine($"Project(\"{{{CSharpProject}}}\") = \"{name}\", \"{name}\\{name}.csproj\", \"{{{guid}}}\"");
            sln.AppendLine("EndProject");
        }
        sln.AppendLine("Global");
        sln.AppendLine("\tGlobalSection(SolutionConfigurationPlatforms) = preSolution");
        sln.AppendLine("\t\tDebug|Any CPU = Debug|Any CPU");
        sln.AppendLine("\t\tRelease|Any CPU = Release|Any CPU");
        sln.AppendLine("\tEndGlobalSection");
        sln.AppendLine("\tGlobalSection(ProjectConfigurationPlatforms) = postSolution");
        foreach (var (_, guid) in projects)
            foreach (var cfg in new[] { "Debug", "Release" })
            {
                sln.AppendLine($"\t\t{{{guid}}}.{cfg}|Any CPU.ActiveCfg = {cfg}|Any CPU");
                sln.AppendLine($"\t\t{{{guid}}}.{cfg}|Any CPU.Build.0 = {cfg}|Any CPU");
            }
        sln.AppendLine("\tEndGlobalSection");
        sln.AppendLine("\tGlobalSection(SolutionProperties) = preSolution");
        sln.AppendLine("\t\tHideSolutionNode = FALSE");
        sln.AppendLine("\tEndGlobalSection");
        sln.AppendLine("EndGlobal");
        File.WriteAllText(Path.Combine(Settings.SolutionDir, "Submissions.sln"),
                          sln.ToString().Replace("\r", "").Replace("\n", "\r\n"), new UTF8Encoding(true));
    }

    // A file name usable as a project and namespace name: "Novák Ján" -> "NovakJan"
    static string ProjectName(string student)
    {
        var name = string.Concat(student.Normalize(NormalizationForm.FormD).Where(ch => char.IsAsciiLetterOrDigit(ch) || ch == '_'));
        if (name == "") name = "Student";
        return char.IsDigit(name[0]) ? "_" + name : name;
    }

    // the same student always gets the same project id, so reruns don't reshuffle Rider
    static string StableGuid(string name) =>
        new Guid(MD5.HashData(Encoding.UTF8.GetBytes("KurierGrader/" + Settings.Variant + "/" + name))).ToString().ToUpperInvariant();
}
