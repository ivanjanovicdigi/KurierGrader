// =====================================================================
//  Analysis: turns pasted text into a runnable program, and reads the code's structure.
//
//  Compile  - builds the code in memory with Roslyn (.NET 8, implicit usings like a new
//             Console App). When a function doesn't compile, its body is replaced by
//             "throw NotImplementedException" and the rest is built anyway, so one typo
//             costs only the parts that depend on that function.
//  Inspect  - syntax-only facts for the rubric (classes, property types, who calls what).
//             Works even when the code doesn't compile at all.
// =====================================================================

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Emit;

static class Analysis
{
    // The menu commands and the function each one calls. B adds City and Max.
    public static (string Command, string Function)[] Commands => Settings.IsB
        ? [("All", "VypisVsetky"), ("Pending", "VypisNedorucene"), ("Load", "ZostavajucaHmotnost"), ("Deliver", "Dorucit"),
           ("City", "VypisDoMesta"), ("Max", "VypisNajtazsi")]
        : [("All", "VypisVsetky"), ("Pending", "VypisNedorucene"), ("Load", "ZostavajucaHmotnost"), ("Deliver", "Dorucit")];

    // ================= CLEANING THE PASTE =================
    // Classroom / Docs pasting can bring typographic quotes, non-breaking spaces and ``` fences.
    // None of that is the student's mistake, so it is fixed and noted.
    public static string CleanPaste(string code, List<string> notes)
    {
        var original = code;
        code = code.Replace('“', '"').Replace('”', '"').Replace('„', '"')
                   .Replace('‘', '\'').Replace('’', '\'').Replace(' ', ' ')
                   .Replace("​", "").Replace("﻿", "");
        code = Regex.Replace(code, @"^[ \t]*```[a-zA-Z#]*[ \t]*$", "", RegexOptions.Multiline);
        if (code != original) notes.Add("Grader opravil znaky z vkladania (úvodzovky, medzery alebo ```).");

        // a sentence before or after the code ("Tu je môj kód:") is not part of the program.
        // The lines are blanked, not removed, so line numbers still match the paste.
        var lines = code.Replace("\r", "").Split('\n');
        bool Prose(string l) => l.Trim() != "" && !Regex.IsMatch(l, @"[;{}()=\[\]]|^\s*(//|/\*|\*|#|(using|namespace|class|public|internal|static|record|struct|enum)\b)");
        int removed = 0;
        for (int i = 0; i < lines.Length && (lines[i].Trim() == "" || Prose(lines[i])); i++)
            if (Prose(lines[i])) { lines[i] = ""; removed++; }
        for (int i = lines.Length - 1; i >= 0 && (lines[i].Trim() == "" || Prose(lines[i])); i--)
            if (Prose(lines[i])) { lines[i] = ""; removed++; }
        if (removed > 0)
        {
            notes.Add($"Grader vynechal {removed} riadok/riadky textu pred alebo za kódom.");
            code = string.Join("\n", lines);
        }
        return code;
    }

    // ================= COMPILING =================
    static readonly List<MetadataReference> References =
        ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Where(p => Path.GetDirectoryName(p) == Path.GetDirectoryName(typeof(object).Assembly.Location))
            .Select(p => (MetadataReference)MetadataReference.CreateFromFile(p))
            .ToList();

    static readonly SyntaxTree GlobalUsings = CSharpSyntaxTree.ParseText("""
        global using System;
        global using System.Collections.Generic;
        global using System.IO;
        global using System.Linq;
        global using System.Net.Http;
        global using System.Threading;
        global using System.Threading.Tasks;
        """, path: "GlobalUsings.cs", encoding: Encoding.UTF8);

    static readonly CSharpParseOptions ParseOptions = new(LanguageVersion.Latest);

    public static CompileResult Compile(string code, string outDll)
    {
        var tree    = CSharpSyntaxTree.ParseText(code, ParseOptions, path: "Program.cs", encoding: Encoding.UTF8);
        var kind    = OutputKind.ConsoleApplication;
        var stubbed = new List<string>();
        var firstErrors = new List<string>();
        var notes   = new List<string>();

        for (int round = 0; round < 8; round++)
        {
            var compilation = CSharpCompilation.Create("Student", [tree, GlobalUsings], References,
                new CSharpCompilationOptions(kind, optimizationLevel: OptimizationLevel.Debug));

            using var ms = new MemoryStream();
            var emit = compilation.Emit(ms, options: new EmitOptions(debugInformationFormat: DebugInformationFormat.Embedded));
            var errors = emit.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
            if (round == 0) firstErrors = errors.Select(Describe).Distinct().Take(15).ToList();

            if (emit.Success)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(outDll)!);
                File.WriteAllBytes(outDll, ms.ToArray());
                var status = stubbed.Count == 0 && kind == OutputKind.ConsoleApplication ? "OK" : "BUILD FAILED";
                return new(status, outDll, firstErrors, stubbed, notes);
            }

            // no Main anywhere: build a library, the function tests still run
            if (errors.Any(e => e.Id == "CS5001") && kind == OutputKind.ConsoleApplication)
            {
                kind = OutputKind.DynamicallyLinkedLibrary;
                notes.Add("Program nemá funkciu Main.");
                continue;
            }

            // replace the bodies of the functions that contain errors
            var root    = tree.GetRoot();
            var targets = new Dictionary<SyntaxNode, string>();
            bool stuck  = false;
            foreach (var e in errors.Where(e => e.Location.SourceTree == tree))
            {
                var node = root.FindNode(e.Location.SourceSpan, getInnermostNodeForTie: true);
                var member = node.AncestorsAndSelf().FirstOrDefault(n =>
                    n is BaseMethodDeclarationSyntax { Body: not null } or BaseMethodDeclarationSyntax { ExpressionBody: not null }
                      or AccessorDeclarationSyntax { Body: not null } or AccessorDeclarationSyntax { ExpressionBody: not null });
                if (member is null && node.AncestorsAndSelf().Any(n => n is GlobalStatementSyntax))
                    member = root;   // error in top-level statements: drop them, keep the classes
                if (member is null || stubbed.Contains(MemberName(member)) && member != root) { stuck = true; break; }
                targets.TryAdd(member, Describe(e));
            }
            if (stuck || targets.Count == 0) break;

            if (targets.ContainsKey(root))
            {
                var cu = (CompilationUnitSyntax)root;
                tree = Retree(cu.WithMembers(SyntaxFactory.List(cu.Members.Where(m => m is not GlobalStatementSyntax))));
                stubbed.Add("hlavný program (príkazy mimo tried)");
                kind = OutputKind.DynamicallyLinkedLibrary;
                continue;
            }
            stubbed.AddRange(targets.Keys.Select(MemberName));
            tree = Retree(root.ReplaceNodes(targets.Keys, (orig, _) => Stub(orig)));
        }
        return new("BUILD FAILED", null, firstErrors, stubbed, notes);
    }

    // a changed tree, re-parsed so that line numbers and debug info stay valid
    static SyntaxTree Retree(SyntaxNode root) =>
        CSharpSyntaxTree.ParseText(root.ToFullString(), ParseOptions, path: "Program.cs", encoding: Encoding.UTF8);

    static string Describe(Diagnostic d) =>
        $"riadok {d.Location.GetLineSpan().StartLinePosition.Line + 1}: {d.Id} {d.GetMessage(CultureInfo.InvariantCulture)}";

    // Unit tests get an exception naming the function; whole-program runs (Grader.Silent switch,
    // set by the probe) skip the function instead, so the menu can still be tested.
    static SyntaxNode Stub(SyntaxNode member)
    {
        if (member is ConstructorDeclarationSyntax c) return c.WithExpressionBody(null).WithSemicolonToken(default).WithBody(SyntaxFactory.Block());
        bool isVoid = member is MethodDeclarationSyntax { ReturnType: PredefinedTypeSyntax { Keyword.Text: "void" } }
                   || member is AccessorDeclarationSyntax a && !a.Keyword.IsKind(SyntaxKind.GetKeyword);
        var name = MemberName(member).Replace("\"", "");
        var body = SyntaxFactory.Block(
            SyntaxFactory.ParseStatement($"if (!System.AppContext.TryGetSwitch(\"Grader.Silent\", out var __graderSilent) || !__graderSilent) " +
                                         $"throw new System.NotImplementedException(\"GRADER: funkcia {name} sa nedala skompilovať\");"));
        if (!isVoid) body = body.AddStatements(SyntaxFactory.ParseStatement("return default;"));
        return member switch
        {
            BaseMethodDeclarationSyntax m => m.WithExpressionBody(null).WithSemicolonToken(default).WithBody(body),
            AccessorDeclarationSyntax ac  => ac.WithExpressionBody(null).WithSemicolonToken(default).WithBody(body),
            _ => member,
        };
    }

    static string MemberName(SyntaxNode n) => n switch
    {
        MethodDeclarationSyntax m      => m.Identifier.Text,
        ConstructorDeclarationSyntax c => c.Identifier.Text + " (konštruktor)",
        AccessorDeclarationSyntax a    => (a.Parent?.Parent as PropertyDeclarationSyntax)?.Identifier.Text + " " + a.Keyword.Text,
        _ => n.Kind().ToString(),
    };


    // ================= STATIC FACTS =================
    public static StaticFacts Inspect(string code)
    {
        var root = CSharpSyntaxTree.ParseText(code, ParseOptions).GetRoot();
        var classes = root.DescendantNodes().OfType<TypeDeclarationSyntax>().ToList();
        var f = new StaticFacts { SyntaxErrors = root.GetDiagnostics().Count(d => d.Severity == DiagnosticSeverity.Error) };

        f.Classes = classes.Select(c => c.Identifier.Text).ToList();
        var item = classes.FirstOrDefault(c => Names.IsItemClass(c.Identifier.Text))
                ?? classes.FirstOrDefault(c => Names.ItemRoles.Count(r => RoleMember(c, r).Name != null) >= 2);
        f.ItemClass = item?.Identifier.Text;

        var mainMethod = root.DescendantNodes().OfType<MethodDeclarationSyntax>().FirstOrDefault(m => m.Identifier.Text == "Main");
        f.MainClass = (mainMethod?.Parent as TypeDeclarationSyntax)?.Identifier.Text;
        var globals = root.ChildNodes().OfType<GlobalStatementSyntax>().ToList();
        f.MainNodes = mainMethod != null ? [mainMethod] : globals.Cast<SyntaxNode>().ToList();

        if (item != null)
            foreach (var role in Names.ItemRoles)
            {
                var (name, type, byName) = RoleMember(item, role);
                f.Members[role] = new MemberFact(name, type, item.Identifier.Text, byName);
            }

        // B: the customer class (Zakaznik), Balik's Prijemca, and the customer's Meno and Mesto
        if (Settings.IsB)
        {
            string BareType(string? t) => NormalizeType(t).TrimEnd('?');
            var cust = classes.FirstOrDefault(c => c != item && Names.IsCustomerClass(c.Identifier.Text))
                    ?? (item is null ? null : DataMembers(item).Select(m => classes.FirstOrDefault(c => c != item && c.Identifier.Text == BareType(m.Type)))
                                                              .FirstOrDefault(c => c != null))
                    ?? classes.FirstOrDefault(c => c != item && RoleMember(c, "Meno", false).Name != null && RoleMember(c, "Mesto", false).Name != null);
            f.CustClass = cust?.Identifier.Text;

            if (item != null)
            {
                var recip = DataMembers(item).FirstOrDefault(m => cust != null && BareType(m.Type) == cust.Identifier.Text);
                if (recip.Name is null) recip = DataMembers(item).FirstOrDefault(m => Names.IsRole("Prijemca", m.Name));
                if (recip.Name != null)
                    f.Members["Prijemca"] = new MemberFact(recip.Name, recip.Type, item.Identifier.Text, Names.IsRole("Prijemca", recip.Name));
            }
            foreach (var role in new[] { "Meno", "Mesto" })
            {
                // in Zakaznik, else (no customer class, or not there) in Balik
                var home = new[] { cust, item }.FirstOrDefault(c => c != null && RoleMember(c, role, false).Name != null);
                if (home is null) continue;
                var (name, type, _) = RoleMember(home, role, false);
                f.Members[role] = new MemberFact(name, type, home.Identifier.Text, true);
            }
            // Zakaznik with two texts named differently: the first is the name, the second the city
            if (cust != null && !f.Members.ContainsKey("Meno") && !f.Members.ContainsKey("Mesto")
                && DataMembers(cust).Where(m => NormalizeType(m.Type) == "string").ToList() is { Count: 2 } two)
            {
                f.Members["Meno"]  = new MemberFact(two[0].Name, two[0].Type, cust.Identifier.Text, false);
                f.Members["Mesto"] = new MemberFact(two[1].Name, two[1].Type, cust.Identifier.Text, false);
            }
        }

        // the class holding the list of packages
        bool HoldsItems(TypeDeclarationSyntax c) => DataMembers(c).Any(m => IsItemCollection(m.Type, item?.Identifier.Text));
        var lib = classes.FirstOrDefault(c => Names.IsLibClass(c.Identifier.Text))
               ?? classes.FirstOrDefault(c => c != item && HoldsItems(c))
               ?? classes.FirstOrDefault(c => c.Members.OfType<MethodDeclarationSyntax>().Any(m => Names.Norm(m.Identifier.Text) == "pridajbalik"));
        f.LibClass = lib?.Identifier.Text;

        // the list of packages: preferably in the van class, else anywhere (e.g. static in Program)
        var itemsMember = classes.OrderBy(c => c == lib ? 0 : 1)
            .SelectMany(c => DataMembers(c).Select(m => (Class: c, m.Name, m.Type)))
            .FirstOrDefault(x => IsItemCollection(x.Type, item?.Identifier.Text) || Names.Norm(x.Name) == "baliky");
        if (itemsMember.Name != null)
            f.Members["Baliky"] = new MemberFact(itemsMember.Name, itemsMember.Type, itemsMember.Class.Identifier.Text, Names.Norm(itemsMember.Name) == "baliky");

        // functions: first by name (case and diacritics ignored, longer/shorter variants allowed),
        // then by what they do, so any name works: the function a menu command calls, the one
        // taking a Balik, the one VypisVsetky calls on each package
        var methods = root.DescendantNodes().OfType<MethodDeclarationSyntax>().Where(m => m != mainMethod).ToList();
        var used    = new HashSet<MethodDeclarationSyntax>();

        MethodDeclarationSyntax? ByName(string name, TypeDeclarationSyntax? home)
        {
            var all = methods.Where(m => Names.Norm(m.Identifier.Text) == Names.Norm(name)).ToList();
            if (all.Count == 0)
                all = methods.Where(m => Names.Norm(m.Identifier.Text).StartsWith(Names.Norm(name))
                                      || m.Identifier.Text.Length >= 6 && Names.Norm(name).StartsWith(Names.Norm(m.Identifier.Text))).ToList();
            return all.FirstOrDefault(x => x.Parent == home) ?? all.FirstOrDefault();
        }

        // the first of the student's own functions called inside a piece of code
        MethodDeclarationSyntax? Called(SyntaxNode? node, TypeDeclarationSyntax? home)
        {
            var called = (node?.DescendantNodesAndSelf().OfType<InvocationExpressionSyntax>() ?? [])
                .Select(CalledName)
                .SelectMany(n => methods.Where(m => m.Identifier.Text == n && !used.Contains(m))).ToList();
            return called.FirstOrDefault(m => m.Parent == home) ?? called.FirstOrDefault();
        }

        MethodDeclarationSyntax? FromCommand(string command) =>
            CommandBranches(root, command).Select(b => Called(b, lib)).FirstOrDefault(m => m != null);

        void Resolve(string name, TypeDeclarationSyntax? home, Func<MethodDeclarationSyntax?> byRole)
        {
            var m = ByName(name, home) ?? byRole();
            if (m is null) return;
            f.Methods[name] = m;
            used.Add(m);
            if (Names.Norm(m.Identifier.Text) != Names.Norm(name)) f.Aliases[name] = m.Identifier.Text;
        }

        foreach (var (command, function) in Commands) Resolve(function, lib, () => FromCommand(command));
        Resolve("PridajBalik", lib, () =>
            methods.FirstOrDefault(m => m.Parent == lib && !used.Contains(m) && m.ParameterList.Parameters.Count == 1
                                        && m.ParameterList.Parameters[0].Type?.ToString() == item?.Identifier.Text)
            ?? f.MainNodes.SelectMany(n => n.DescendantNodesAndSelf().OfType<InvocationExpressionSyntax>())
                   .Select(CalledName).GroupBy(n => n).Where(g => g.Count() >= 3)
                   .SelectMany(g => methods.Where(m => m.Identifier.Text == g.Key && m.Parent == lib && !used.Contains(m)))
                   .FirstOrDefault());
        Resolve("VypisInfo", item, () =>
            Called(f.Body("VypisVsetky"), item) is { } m && m.Parent == item ? m
            : methods.Where(x => x.Parent == item && !used.Contains(x) && x.ReturnType.ToString() == "void"
                                 && x.ParameterList.Parameters.Count == 0).ToList() is { Count: 1 } one ? one[0] : null);

        // calls of PridajBalik in Main
        var addName   = f.NameOf("PridajBalik");
        var mainCalls = f.MainNodes.SelectMany(n => n.DescendantNodesAndSelf().OfType<InvocationExpressionSyntax>())
                                   .Where(c => CalledName(c) == addName).ToList();
        f.AddCallsInMain = mainCalls.Count;
        // the texts and numbers written in Main: the packages' data, when the output never shows a package
        var mainTokens = f.MainNodes.SelectMany(n => n.DescendantTokens()).ToList();
        f.MainStrings = mainTokens.Where(t => t.IsKind(SyntaxKind.StringLiteralToken)).Select(t => t.ValueText).ToList();
        f.MainNumbers = mainTokens.Where(t => t.IsKind(SyntaxKind.NumericLiteralToken))
                                  .Select(t => Convert.ToDouble(t.Value, CultureInfo.InvariantCulture)).ToList();
        foreach (var (command, method) in Commands)
        {
            var branches = CommandBranches(root, command);
            var calls = branches.SelectMany(b => b.DescendantNodesAndSelf().OfType<InvocationExpressionSyntax>())
                                .Where(c => Names.Norm(CalledName(c) ?? "") == Names.Norm(f.NameOf(method))).ToList();
            f.HasBranch[command]   = branches.Count > 0;
            // calling it on new Dodavka() reaches an empty van, not the one with the packages
            f.Dispatch[command]    = calls.Any(c => !OnNewObject(c));
            f.FreshObject[command] = calls.Count > 0 && calls.All(OnNewObject);
        }
        f.AddCallInLoop  = mainCalls.Any(c => c.Ancestors().Any(a => a is ForStatementSyntax or ForEachStatementSyntax or WhileStatementSyntax or DoStatementSyntax));
        // Main adds the packages to a van it keeps (a variable), not to throwaway new Dodavka() objects
        var shared = mainCalls.Where(c => !OnNewObject(c)).ToList();
        f.AddsItems = shared.Count >= 3 || shared.Any(c => c.Ancestors().Any(a => a is ForStatementSyntax or ForEachStatementSyntax or WhileStatementSyntax or DoStatementSyntax));

        // results written straight into the code: the assignment's packages, recipients or kilograms inside
        // a function, or inside the code of a menu command (Main itself may name them: it adds the packages)
        foreach (var (name, m) in f.Methods) f.Literals[name] = DataLiterals(m);
        foreach (var (cmd, _) in Commands)
            f.MenuLiterals[cmd] = CommandBranches(root, cmd).SelectMany(DataLiterals).Distinct().ToList();
        return f;
    }

    // The assignment's data: the package codes (P9 = the sample run's missing package), B's recipients'
    // surnames and cities, and the kilograms the sample run prints (19 left, 23 in all).
    static readonly Regex DataCodes = new(@"(?<![A-Za-z0-9])P[1239](?!\d)", RegexOptions.IgnoreCase);
    static readonly Regex DataNamesB = new(@"\b(kovac|toth|nitra|trnava|senec)\b");
    static readonly double[] DataNumbers = [19, 23];

    static List<string> DataLiterals(SyntaxNode node) =>
        node.DescendantTokens().Where(t =>
                t.IsKind(SyntaxKind.NumericLiteralToken)
                    ? DataNumbers.Contains(Convert.ToDouble(t.Value, CultureInfo.InvariantCulture))
                    : (t.IsKind(SyntaxKind.StringLiteralToken) || t.IsKind(SyntaxKind.InterpolatedStringTextToken))
                      && (DataCodes.IsMatch(t.ValueText)
                          || Settings.IsB && DataNamesB.IsMatch(Match.Simplify(t.ValueText))
                          || DataNumbers.Any(d => Regex.IsMatch(t.ValueText, $@"(?<![\d.,]){d}(?![\d]|[.,]\d)"))))
            .Select(t => t.Text.Length > 40 ? t.Text[..40] + "…" : t.Text).Distinct().ToList();

    static (string? Name, string? Type, bool ByName) RoleMember(TypeDeclarationSyntax c, string role, bool byType = true)
    {
        var members = DataMembers(c).ToList();
        var byName = members.Where(m => Names.IsRole(role, m.Name))
                            .OrderBy(m => Names.Norm(m.Name) == Names.Norm(role) ? 0 : 1).FirstOrDefault();
        if (byName.Name != null) return (byName.Name, byName.Type, true);
        if (!byType) return (null, null, false);
        var kind = role switch
        {
            "Kod"        => new[] { "string" },
            "HmotnostKg" => ["int", "long", "short", "double", "float", "decimal", "uint"],
            _            => ["bool"],
        };
        var byKind = members.Where(m => kind.Contains(NormalizeType(m.Type))).ToList();
        return byKind.Count == 1 ? (byKind[0].Name, byKind[0].Type, false) : (null, null, false);
    }

    static IEnumerable<(string Name, string Type)> DataMembers(TypeDeclarationSyntax c) =>
        c.Members.OfType<FieldDeclarationSyntax>()
            .SelectMany(fd => fd.Declaration.Variables.Select(v => (v.Identifier.Text, fd.Declaration.Type.ToString())))
            .Concat(c.Members.OfType<PropertyDeclarationSyntax>().Select(p => (p.Identifier.Text, p.Type.ToString())));

    static bool IsItemCollection(string type, string? itemClass)
    {
        if (itemClass is null) return false;
        var t = type.Replace(" ", "");
        return t == itemClass + "[]" || Regex.IsMatch(t, $@"^(System\.Collections\.Generic\.)?\w+<{Regex.Escape(itemClass)}>$");
    }

    // new Dodavka().VypisVsetky() / (new Dodavka()).VypisVsetky() / new().VypisVsetky()
    static bool OnNewObject(InvocationExpressionSyntax call) =>
        call.Expression is MemberAccessExpressionSyntax ma
        && (ma.Expression is BaseObjectCreationExpressionSyntax
            || ma.Expression is ParenthesizedExpressionSyntax { Expression: BaseObjectCreationExpressionSyntax });

    // The code that runs for a command:  case "All": ...  /  if (prikaz == "All") {...}  /  "All" => ...
    static List<SyntaxNode> CommandBranches(SyntaxNode root, string command)
    {
        var branches = new List<SyntaxNode>();
        foreach (var lit in root.DescendantNodes().OfType<LiteralExpressionSyntax>()
                     .Where(l => l.Token.ValueText.Trim().Equals(command, StringComparison.OrdinalIgnoreCase)))
            foreach (var anc in lit.Ancestors())
            {
                SyntaxNode? branch = anc switch
                {
                    SwitchSectionSyntax s         when s.Labels.Any(l => l.Span.Contains(lit.Span)) => s,
                    SwitchExpressionArmSyntax a   when a.Pattern.Span.Contains(lit.Span)            => a.Expression,
                    IfStatementSyntax i           when i.Condition.Span.Contains(lit.Span)          => i.Statement,
                    ConditionalExpressionSyntax c when c.Condition.Span.Contains(lit.Span)          => c.WhenTrue,
                    _ => null,
                };
                if (branch != null) { branches.Add(branch); break; }
            }
        return branches;
    }

    public static string NormalizeType(string? t) => (t ?? "").Replace(" ", "").Replace("System.", "") switch
    {
        "Int32" => "int", "Int64" => "long", "Int16" => "short", "Double" => "double", "Single" => "float",
        "Decimal" => "decimal", "String" => "string", "Boolean" => "bool", var x => x,
    };

    public static string? CalledName(InvocationExpressionSyntax call) => call.Expression switch
    {
        IdentifierNameSyntax id         => id.Identifier.Text,
        GenericNameSyntax g             => g.Identifier.Text,
        MemberAccessExpressionSyntax ma => ma.Name.Identifier.Text,
        _ => null,
    };

    public static bool Calls(SyntaxNode? node, string name) =>
        node != null && node.DescendantNodes().OfType<InvocationExpressionSyntax>().Any(c => Names.Norm(CalledName(c) ?? "") == Names.Norm(name));


    // ================= SIMILARITY =================
    // Overlap of 6-token sequences (Jaccard). Names are kept: a different order of the same
    // statements still scores high, renamed copies a bit lower. Only a hint for the teacher.
    public static HashSet<int> Fingerprint(string code)
    {
        var tokens = CSharpSyntaxTree.ParseText(code, ParseOptions).GetRoot().DescendantTokens()
            .Select(t => t.IsKind(SyntaxKind.IdentifierToken) ? t.Text.ToLowerInvariant() : t.Text).ToList();
        var set = new HashSet<int>();
        for (int i = 0; i + 6 <= tokens.Count; i++) set.Add(string.Join(" ", tokens.Skip(i).Take(6)).GetHashCode());
        return set;
    }

    public static double Jaccard(HashSet<int> a, HashSet<int> b) =>
        a.Count == 0 || b.Count == 0 ? 0 : (double)a.Intersect(b).Count() / a.Union(b).Count();
}

record CompileResult(string Status, string? Dll, List<string> Errors, List<string> Stubbed, List<string> Notes);
record MemberFact(string? Name, string? Type, string Class, bool ByName);

sealed class StaticFacts
{
    public int SyntaxErrors;
    public List<string> Classes = [];
    public string? ItemClass, CustClass, LibClass, MainClass;   // Balik, Zakaznik (B), Dodavka, the class with Main
    public List<SyntaxNode> MainNodes = [];
    public Dictionary<string, MemberFact> Members = [];
    public Dictionary<string, MethodDeclarationSyntax> Methods = [];
    public int AddCallsInMain;
    public bool AddCallInLoop;
    public List<string> MainStrings = [];   // string literals in Main
    public List<double> MainNumbers = [];   // number literals in Main
    public Dictionary<string, bool> Dispatch = [];     // menu command -> its branch calls the right function
    public Dictionary<string, bool> HasBranch = [];    // menu command -> the menu has a branch for it (maybe empty)
    public Dictionary<string, bool> FreshObject = [];  // menu command -> calls its function only on new Dodavka()
    public bool AddsItems;                             // Main adds packages via PridajBalik to a van it keeps
    public Dictionary<string, string> Aliases = [];    // assignment's function name -> the student's name, when different
    public Dictionary<string, List<string>> Literals = [];      // function -> the assignment's data written in it
    public Dictionary<string, List<string>> MenuLiterals = [];  // menu command -> the same inside its code

    public string NameOf(string function) => Methods.TryGetValue(function, out var m) ? m.Identifier.Text : function;

    public SyntaxNode? Body(string method) =>
        Methods.TryGetValue(method, out var m) ? (SyntaxNode?)m.Body ?? m.ExpressionBody : null;
}
