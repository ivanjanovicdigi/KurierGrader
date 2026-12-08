// =====================================================================
//  RUBRIC: the parts of the assignment's rubric (100 %), each split into checks.
//  A: 9 parts, the same weights as Filmotéka.  B: 11 parts (+ Zakaznik, VypisDoMesta, VypisNajtazsi).
//
//  new(id, label, points, check)  - check returns Eval(share 0-1, feedback in Slovak, review flag)
//  "b ? x : y" = points in variant B : points in variant A.
//
//  Every part is tested on its own: the tests put packages straight into the student's list,
//  so a broken PridajBalik doesn't fail VypisVsetky too, and a wrong VypisInfo format is not
//  punished again in VypisVsetky (its lines are compared to the student's own VypisInfo).
//  Feedback is written for the student, in Slovak.
// =====================================================================

using System.Globalization;
using System.Text.RegularExpressions;
using static Match;

record Eval(double Share, string? Feedback = null, bool Review = false);
record Criterion(string Id, string Label, double Points, Func<Ctx, Eval> Check);
record Part(string Name, double Points, Criterion[] Criteria);

static class Rubric
{
    static readonly Eval Ok = new(1);

    public static Part[] Parts => Settings.IsB ? PartsB : PartsA;
    static readonly Part[] PartsA = Build(false);
    static readonly Part[] PartsB = Build(true);

    static Pkg Pk(string dataset, int index) => Probe.Datasets[dataset][index];

    static Part[] Build(bool b)
    {
        var parts = new List<Part>
        {
            new("Triedy a vlastnosti", 10, b ?
            [
                new("T1", "trieda pre balík", 0.5, ItemClass),
                new("T2", "trieda pre zákazníka", 1, CustClass),
                new("T3", "trieda pre dodávku", 0.5, LibClass),
                new("T4", "Kod: string", 1, c => Prop(c, "Kod", "string", StringShare)),
                new("T5", "HmotnostKg: číslo (int alebo double)", 1, c => Prop(c, "HmotnostKg", "int alebo double", NumberShare)),
                new("T6", "Doruceny: bool", 1, c => Prop(c, "Doruceny", "bool", BoolShare)),
                new("T7", "Prijemca: Zakaznik v Balik", 2, RecipientProp),
                new("T8", "Meno a Mesto: string v Zakaznik", 1, CustomerTexts),
                new("T9", "Baliky: List<Balik> v Dodavka", 2, ItemsProp),
            ] :
            [
                new("T1", "trieda pre balík", 1, ItemClass),
                new("T2", "trieda pre dodávku", 1, LibClass),
                new("T3", "Kod: string", 2, c => Prop(c, "Kod", "string", StringShare)),
                new("T4", "HmotnostKg: číslo (int alebo double)", 2, c => Prop(c, "HmotnostKg", "int alebo double", NumberShare)),
                new("T5", "Doruceny: bool", 2, c => Prop(c, "Doruceny", "bool", BoolShare)),
                new("T6", "Baliky: List<Balik> v Dodavka", 2, ItemsProp),
            ]),

            new("VypisInfo()", b ? 6 : 8,
            [
                new("V0", "deklarácia void VypisInfo() v Balik", b ? 1 : 2, c => Declaration(c, "VypisInfo", "void", [], "Balik")),
                new("V1", "doručený balík", b ? 2.5 : 3, c => InfoLine(c, "info-delivered", Pk("A", 0))),
                new("V2", "nedoručený balík", b ? 2.5 : 3, c => InfoLine(c, "info-pending", Pk("X", 1))),
            ]),

            new("PridajBalik(balik)", b ? 4 : 7,
            [
                new("A1", "deklarácia void PridajBalik(Balik balik)", b ? 1 : 2, c => Declaration(c, "PridajBalik", "void", ["Balik"], "Dodavka")),
                new("A2", "pridá balík do zoznamu", b ? 2.5 : 4, AddsIt),
                new("A3", "zachová predchádzajúce balíky", b ? 0.5 : 1, KeepsEarlier),
            ]),

            new("VypisVsetky()", b ? 6 : 10,
            [
                new("W0", "deklarácia void VypisVsetky()", b ? 1 : 2, c => Declaration(c, "VypisVsetky", "void", [], "Dodavka")),
                new("W1", "vypíše všetky balíky (údaje zo zadania)", b ? 2 : 3, c => ListCheck(c, "all-A", "VypisVsetky", "A", _ => true)),
                new("W2", "vypíše všetky balíky (iné balíky)", b ? 1 : 2, c => ListCheck(c, "all-X", "VypisVsetky", "X", _ => true, judgeFormat: false)),
                new("W3", "používa VypisInfo", b ? 2 : 3, c => UsesInfo(c, "VypisVsetky")),
            ]),

            new("VypisNedorucene()", b ? 8 : 12,
            [
                new("N0", "deklarácia void VypisNedorucene()", b ? 1 : 2, c => Declaration(c, "VypisNedorucene", "void", [], "Dodavka")),
                new("N1", "vypíše nedoručené balíky", b ? 3 : 4, c => ListCheck(c, "pending-A", "VypisNedorucene", "A", p => !p.Delivered, allowExtra: true)),
                new("N2", "nevypíše doručené balíky", b ? 2 : 3, c => HidesDelivered(c, "pending-A", "A")),
                new("N3", "iné balíky: správny výber", b ? 1.5 : 2, c => Both(
                    ListCheck(c, "pending-X", "VypisNedorucene", "X", p => !p.Delivered, allowExtra: true, judgeFormat: false), HidesDelivered(c, "pending-X", "X"))),
                new("N4", "všetko doručené: žiadny balík", b ? 0.5 : 1, c => HidesDelivered(c, "pending-W", "W")),
            ]),

            new("ZostavajucaHmotnost()", b ? 10 : 15,
            [
                new("Z1", "deklarácia int ZostavajucaHmotnost()", b ? 2 : 3, c => Declaration(c, "ZostavajucaHmotnost", "num", [], "Dodavka")),
                new("Z2", "údaje zo zadania: 19", b ? 3 : 4, c => LoadValue(c, "load-A", "A")),
                new("Z3", "iné balíky: 20, všetko doručené: 0", b ? 2.5 : 4, c => Avg(LoadValue(c, "load-X", "X"), LoadValue(c, "load-W", "W"))),
                new("Z4", "sama nič nevypisuje", b ? 2.5 : 4, LoadPrintsNothing),
            ]),

            new("Dorucit(kod)", b ? 15 : 20,
            [
                new("D0", "deklarácia void Dorucit(string kod)", b ? 1.5 : 2, c => Declaration(c, "Dorucit", "void", ["string"], "Dodavka")),
                new("D1", "nedoručený balík: správa", b ? 2 : 3, c => DeliverMessage(c, "deliver-new", DeliveredNow)),
                new("D2", "nedoručený balík: doručí ho", b ? 3.5 : 4, c => DeliverState(c, "deliver-new", "P3")),
                new("D3", "už doručený balík: správa", b ? 2 : 3, c => DeliverMessage(c, "deliver-again", AlreadyDelivered)),
                new("D4", "už doručený balík: nezmení ho", 1, c => DeliverState(c, "deliver-again", "P1")),
                new("D5", "balík nie je v dodávke: správa", b ? 2 : 3, c => DeliverMessage(c, "deliver-missing", NotInVan)),
                new("D6", "balík nie je v dodávke: nič nezmení", b ? 0.5 : 1, c => DeliverState(c, "deliver-missing", null)),
                new("D7", "každá správa iba raz", b ? 2.5 : 3, OneMessage),
            ]),
        };

        if (b)
        {
            parts.Add(new("VypisDoMesta(mesto)", 12,
            [
                new("C0", "deklarácia void VypisDoMesta(string mesto)", 2, c => Declaration(c, "VypisDoMesta", "void", ["string"], "Dodavka")),
                new("C1", "vypíše nedoručené balíky do mesta", 3, c => ListCheck(c, "city-A", "VypisDoMesta", "A", p => !p.Delivered && p.City == "Nitra", allowExtra: true)),
                new("C2", "nevypíše doručené ani do iných miest", 2, c => CityHides(c, "city-A", "A", "Nitra", "P3")),
                new("C3", "iné balíky: správny výber", 2, c => Both(
                    ListCheck(c, "city-X", "VypisDoMesta", "X", p => !p.Delivered && p.City == "Senec", allowExtra: true, judgeFormat: false),
                    CityHides(c, "city-X", "X", "Senec", "R5|R7"))),
                new("C4", "žiadny balík do mesta: správa", 2, CityNoneMessage),
                new("C5", "správa iba raz a iba keď nič nenašla", 1, CityMessageOnce),
            ]));
            parts.Add(new("VypisNajtazsi()", 12,
            [
                new("X0", "deklarácia void VypisNajtazsi()", 2, c => Declaration(c, "VypisNajtazsi", "void", [], "Dodavka")),
                new("X1", "údaje zo zadania: P2", 3, c => MaxCheck(c, "max-A", "A", "P2")),
                new("X2", "iné balíky: najťažší nedoručený", 3, c => MaxCheck(c, "max-X", "X", "R5", judgeFormat: false)),
                new("X3", "všetko doručené: správa", 2, MaxAllDelivered),
                new("X4", "používa VypisInfo", 1, c => UsesInfo(c, "VypisNajtazsi")),
                new("X5", "vypíše iba jeden balík", 1, MaxOneLine),
            ]));
        }

        parts.Add(new("Počiatočné údaje v Main", 5,
        [
            new("S1", "tri balíky cez PridajBalik", 2, AddCalls),
            new("S2", b ? "správne údaje balíkov a príjemcov" : "správne údaje troch balíkov", 3, StartData),
        ]));

        // the header "Príkazy: ..." and the prompt "Zadaj príkaz: " are not graded; their point is in M1
        var menu = new List<Criterion>
        {
            new("M1", "opakovane načítava príkazy", b ? 3 : 4, MenuLoop),
            new("M2", "All", b ? 1 : 1.5, c => Branch(c, "All", b ? 1 : 1.5, Dispatch(c, "main-all", "All", ["P1", "P2", "P3"], "all-A"))),
            new("M3", "Pending", b ? 1 : 1.5, c => Branch(c, "Pending", b ? 1 : 1.5, Dispatch(c, "main-pending", "Pending", ["P2", "P3"], "pending-A"))),
            new("M4", "Load", b ? 1.5 : 2, c => Branch(c, "Load", b ? 1.5 : 2, MenuLoad(c))),
            new("M5", "Deliver", b ? 1.5 : 2, c => Branch(c, "Deliver", b ? 1.5 : 2, MenuDeliver(c))),
        };
        if (b)
        {
            menu.Add(new("M6", "City", 1.5, c => Branch(c, "City", 1.5, MenuCity(c))));
            menu.Add(new("M7", "Max", 1.5, c => Branch(c, "Max", 1.5, Dispatch(c, "main-max", "Max", ["P2"], "max-A"))));
        }
        menu.Add(new(b ? "M8" : "M6", "Exit", b ? 0.5 : 1, MenuExit));
        menu.Add(new(b ? "M9" : "M7", "neznámy príkaz", b ? 0.5 : 1, MenuUnknown));
        parts.Add(new("Menu v Main", b ? 12 : 13, [.. menu]));

        // the points of each part must add up, and all parts to 100
        foreach (var p in parts)
            if (Math.Abs(p.Criteria.Sum(c => c.Points) - p.Points) > 1e-9)
                throw new InvalidOperationException($"Rubric {(b ? 'B' : 'A')}: checks of '{p.Name}' add up to {p.Criteria.Sum(c => c.Points)}, not {p.Points}.");
        if (Math.Abs(parts.Sum(p => p.Points) - 100) > 1e-9)
            throw new InvalidOperationException($"Rubric {(b ? 'B' : 'A')}: the parts add up to {parts.Sum(p => p.Points)}, not 100.");
        return [.. parts];
    }

    // the three messages of Dorucit (P3 not delivered yet, P1 delivered, P9 not in the van)
    static readonly Expect DeliveredNow = new("Balík P3 je doručený.", ["P3", "doruc"], ["P3"],
        Not: ["uz|nenachadz|neexist|nie je|nenasiel|nenajden"]);
    static readonly Expect AlreadyDelivered = new("Balík P1 už bol doručený.", ["P1", "uz|bol"], ["P1"],
        Not: ["nenachadz|neexist|nie je|nenasiel|nenajden"]);
    static readonly Expect NotInVan = new("Balík P9 sa v dodávke nenachádza.", ["P9", "nenachadz|neexist|nie je|nenasiel|nenajden|chyba"], ["P9"]);


    // ================= DECLARATIONS =================
    // A function declared as the assignment asks earns these points even when its body is empty
    // or wrong: right class, return type and parameters = all, one of them off = half, more = 0.
    // Its name doesn't matter (see Analysis.Inspect: functions are also found by what they do).
    static Eval Declaration(Ctx c, string name, string returnType, string[] paramTypes, string home)
    {
        if (!c.Facts.Methods.TryGetValue(name, out var m)) return new(0, $"Chýba funkcia {name}.");
        var issues  = new List<string>();
        var homeCls = home == "Balik" ? c.Facts.ItemClass : c.Facts.LibClass;
        var actual  = (m.Parent as Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax)?.Identifier.Text;
        string Real(string t) => t == "Balik" ? c.Facts.ItemClass ?? "Balik" : t;

        if (homeCls != null && actual != homeCls) issues.Add($"je v triede {actual}, patrí do triedy {home}");
        var rt = Analysis.NormalizeType(m.ReturnType.ToString());
        if (returnType == "num" ? rt is not ("int" or "long" or "short" or "uint" or "double" or "float" or "decimal") : rt != returnType)
            issues.Add(returnType == "num" ? $"vracia {m.ReturnType}, má vracať číslo (int)" : $"vracia {m.ReturnType}, má byť {returnType}");
        var ps = m.ParameterList.Parameters.Select(p => Analysis.NormalizeType(p.Type?.ToString())).ToList();
        if (!ps.SequenceEqual(paramTypes.Select(Real)))
            issues.Add($"má parametre {m.ParameterList}, zadanie: ({string.Join(", ", paramTypes.Select(Real))})");

        var share = issues.Count switch { 0 => 1, 1 => 0.5, _ => 0 };
        return issues.Count == 0 ? Ok : new(share, $"Deklarácia {name}: {string.Join("; ", issues)}.");
    }


    // ================= PART 1: classes and properties =================
    static Eval ItemClass(Ctx c) =>
        c.Facts.ItemClass is null ? new(0, "Chýba trieda pre balík (kód, hmotnosť, doručený).") : Ok;

    static Eval CustClass(Ctx c) =>
        c.Facts.CustClass is null ? new(0, "Chýba trieda Zakaznik pre príjemcu balíka (meno a mesto).") : Ok;

    // class names don't matter, only that the classes exist and the list isn't in Program
    static Eval LibClass(Ctx c) =>
        c.Facts.LibClass is null ? new(0, "Chýba trieda Dodavka so zoznamom balíkov.")
        : c.Facts.LibClass == c.Facts.MainClass ? new(0.5, $"Zoznam a funkcie dodávky sú v triede {c.Facts.LibClass} spolu s Main; zadanie chce samostatnú triedu Dodavka.")
        : Ok;

    static double StringShare(string t) => t == "string" ? 1 : 0.25;
    // a weight may be a whole number or a decimal one
    static double NumberShare(string t) => t is "int" or "long" or "short" or "uint" or "double" or "float" or "decimal" ? 1 : 0.25;
    static double BoolShare(string t) => t == "bool" ? 1 : 0.25;

    // Only the type and the class count; the property's name doesn't (KodBaliku is as good as Kod).
    static Eval Prop(Ctx c, string role, string expectedType, Func<string, double> typeShare)
    {
        if (!c.Facts.Members.TryGetValue(role, out var m) || m.Name is null)
            return new(0, $"Trieda Balik nemá vlastnosť {role}.");
        var share = typeShare(Analysis.NormalizeType(m.Type));
        return share >= 1 ? Ok : new(share, $"{m.Name} má typ {m.Type}, vhodný je {expectedType}.");
    }

    // B: Balik knows its recipient as a Zakaznik object
    static Eval RecipientProp(Ctx c)
    {
        if (!c.Facts.Members.TryGetValue("Prijemca", out var m) || m.Name is null)
            return new(0, "Balik nemá vlastnosť Prijemca typu Zakaznik (príjemca balíka).");
        var t = Analysis.NormalizeType(m.Type).TrimEnd('?');
        return c.Facts.CustClass != null && t == c.Facts.CustClass ? Ok
            : new(0.25, $"{m.Name} má typ {m.Type}; príjemca má byť objekt triedy Zakaznik (s menom a mestom).");
    }

    // B: the customer's name and city, as texts, in the customer class
    static Eval CustomerTexts(Ctx c)
    {
        double share = 0;
        var notes = new List<string>();
        foreach (var role in new[] { "Meno", "Mesto" })
        {
            if (!c.Facts.Members.TryGetValue(role, out var m) || m.Name is null) { notes.Add($"chýba vlastnosť {role}"); continue; }
            double s = Analysis.NormalizeType(m.Type) == "string" ? 0.5 : 0.125;
            if (s < 0.5) notes.Add($"{m.Name} má typ {m.Type}, vhodný je string");
            if (m.Class != c.Facts.CustClass) { s /= 2; notes.Add($"{m.Name} je v triede {m.Class}, patrí do triedy Zakaznik"); }
            share += s;
        }
        return new(share, notes.Count == 0 ? null : "Zakaznik: " + string.Join("; ", notes) + ".");
    }

    static Eval ItemsProp(Ctx c)
    {
        if (!c.Facts.Members.TryGetValue("Baliky", out var m) || m.Name is null)
            return new(0, "Dodávka nemá zoznam balíkov Baliky.");
        var t = (m.Type ?? "").Replace(" ", "");
        var item = c.Facts.ItemClass ?? "Balik";
        var notes = new List<string>();
        double share = Regex.IsMatch(t, $@"^(System\.Collections\.Generic\.)?(List|IList|ICollection)<{item}>$") ? 1
                     : t == item + "[]" ? 0.5 : 0.25;
        if (share == 0.5) notes.Add($"Baliky je pole {t} s pevnou veľkosťou; na zoznam balíkov patrí List<{item}>.");
        else if (share < 1) notes.Add($"Baliky má typ {m.Type}, vhodný je List<{item}>.");
        if (m.Class != c.Facts.LibClass) { share *= 0.5; notes.Add($"Zoznam balíkov je v triede {m.Class}, patrí do triedy Dodavka."); }
        return new(share, notes.Count == 0 ? null : string.Join(" ", notes));
    }


    // ================= VypisInfo =================
    static Eval InfoLine(Ctx c, string key, Pkg p)
    {
        if (c.Failed(key, "VypisInfo") is { } f) return f;
        var e = PackageLine(p);
        var (text, returned) = c.PrintedOrReturned(key);
        var lines = Lines(text);
        if (lines.Count == 0) return new(0, "VypisInfo nič nevypísala.");

        var (level, line) = lines.Count == 1 ? (Line(lines[0], e), lines[0]) : Best(text, e);
        var notes = new List<string>();
        if (lines.Count > 1) { level = Min(level, Level.Content); notes.Add($"VypisInfo vypisuje {lines.Count} riadky, zadanie chce jeden riadok."); }
        if (returned)        { level = Min(level, Level.Near);    notes.Add("VypisInfo text iba vracia, balík ho má sám vypísať do konzoly."); }
        if (level < Level.Exact && lines.Count == 1) notes.Insert(0, $"Očakávané {Quote(e.Text)}, vypísané {Quote(line)}.");
        return new(Factor(level), notes.Count == 0 ? null : string.Join(" ", notes), Review: returned);
    }


    // ================= PridajBalik =================
    static Eval AddsIt(Ctx c)
    {
        if (c.Failed("add", "PridajBalik") is { } f) return f;
        var d = c.P("add").Data;
        if (d.GetValueOrDefault("has1") is not ("same" or "code")) return new(0, "Po zavolaní PridajBalik balík v zozname Baliky nie je.");
        return int.Parse(d["after1"]) == int.Parse(d["before"]) + 1 ? Ok
            : new(0.5, $"Po pridaní jedného balíka má zoznam {d["after1"]} balíkov namiesto {int.Parse(d["before"]) + 1}.");
    }

    static Eval KeepsEarlier(Ctx c) =>
        c.Failed("add", "PridajBalik") is { } f ? f
        : c.P("add").Data.GetValueOrDefault("both") == "yes" ? Ok
        : new(0, "Po pridaní druhého balíka sa prvý v zozname nenachádza (zoznam sa prepisuje?).");


    // ================= list printing: VypisVsetky, VypisNedorucene, VypisDoMesta, VypisNajtazsi =================
    // Compared both to the assignment's lines and to what the student's own VypisInfo prints;
    // the better of the two counts.
    // The format of a package line is judged once per function, in its check on the assignment's
    // packages. Its check on other packages (judgeFormat: false) only looks at which packages it
    // prints: a line with the package's values (code, kg, state; B: also surname and city) counts
    // as that package's line, whatever its format. So a format mistake doesn't cost twice.
    static Eval ListCheck(Ctx c, string key, string method, string dataset, Func<Pkg, bool> pick, bool allowExtra = false, bool judgeFormat = true)
    {
        if (c.Failed(key, method) is { } f) return f;
        var p = c.P(key);
        if (Lines(p.Output).Count == 0) return new(0, $"{method} nič nevypísala.");

        var items     = Probe.Datasets[dataset];
        var canonical = items.Where(pick).Select(PackageLine).ToList();
        var raw       = Lines(p.Output);
        var lines     = judgeFormat ? raw : raw.Select(l => items.Select(PackageLine).FirstOrDefault(e => Line(l, e) >= Level.Content)?.Text ?? l).ToList();
        var result    = Block(string.Join("\n", lines), canonical, allowExtra);
        // quote what the student printed, not the line it stands for
        if (!judgeFormat && result.Problem is { } problem)
            result = result with { Problem = raw.Zip(lines).Where(x => x.First != x.Second)
                .Aggregate(problem, (t, x) => t.Replace(Quote(x.Second), Quote(x.First))) };

        if (p.OwnLines is { } own && own.Count == items.Length && own.All(l => l != "" && !l.Contains('\n')))
        {
            var ownExpected = items.Select((x, i) => (x, i)).Where(t => pick(t.x))
                .Select(t => new Expect(own[t.i], PackageLine(t.x).Content, [t.x.Code])).ToList();
            var ownResult = Block(p.Output, ownExpected, allowExtra);
            if (ownResult.Level >= result.Level) result = ownResult;
        }
        return new(Factor(result.Level), result.Problem is null ? null : $"{method}: {result.Problem}.");
    }

    // VypisNedorucene must not print delivered packages (nothing printed at all: N1 says so)
    static Eval HidesDelivered(Ctx c, string key, string dataset)
    {
        if (c.Failed(key, "VypisNedorucene") is { } f) return f;
        if (!Has(c.P("pending-A").Output, "P2|P3")) return new(0);
        var shown = Probe.Datasets[dataset].Where(x => x.Delivered && Has(c.P(key).Output, x.Code)).Select(x => x.Code).ToList();
        return shown.Count == 0 ? Ok : new(0, $"VypisNedorucene vypisuje aj doručený balík {string.Join(", ", shown)}.");
    }

    static Eval UsesInfo(Ctx c, string function) =>
        c.Facts.Body(function) is not { } body ? new(0, $"Chýba funkcia {function}.")
        : Analysis.Calls(body, c.Facts.NameOf("VypisInfo")) ? Ok
        : new(0, $"{function} má balík vypísať volaním jeho funkcie VypisInfo().");


    // ================= ZostavajucaHmotnost =================
    static Eval LoadValue(Ctx c, string key, string dataset)
    {
        if (c.Failed(key, "ZostavajucaHmotnost") is { } f) return f;
        var items     = Probe.Datasets[dataset];
        int expected  = items.Where(x => !x.Delivered).Sum(x => x.Kg);
        int all       = items.Sum(x => x.Kg);
        int delivered = items.Where(x => x.Delivered).Sum(x => x.Kg);
        var p = c.P(key);

        if (p.Returned is null)   // void: maybe it prints the right number
            return Has(p.Output, expected.ToString())
                ? new(0.5, $"Správny výsledok ({expected}) iba vypisuje, nevracia ho.")
                : new(0, $"Pre balíky {ItemList(items)} nevrátila ani nevypísala {expected}.");

        if (!double.TryParse(p.Returned, NumberStyles.Any, CultureInfo.InvariantCulture, out var v))
            return new(0, $"Vrátila {Quote(p.Returned)}, očakávané číslo {expected}.");
        if (Math.Abs(v - expected) < 1e-9) return Ok;
        var why = Math.Abs(v - all) < 1e-9 && all != expected ? " – sčítava aj doručené balíky"
                : Math.Abs(v - delivered) < 1e-9 && delivered != expected ? " – sčítava doručené namiesto nedoručených"
                : "";
        return new(0, $"Pre balíky {ItemList(items)} vrátila {p.Returned}, očakávané {expected}{why}.");
    }

    // an empty function returning 0 earns nothing for "prints nothing"
    static Eval LoadPrintsNothing(Ctx c)
    {
        if (c.Failed("load-A", "ZostavajucaHmotnost") is { } f) return f;
        var p = c.P("load-A");
        bool computes = double.TryParse(p.Returned, NumberStyles.Any, CultureInfo.InvariantCulture, out var v) && v != 0
                        || Regex.IsMatch(p.Output, @"\d");
        if (!computes) return new(0);
        return Lines(p.Output) is { Count: > 0 } l
            ? new(0, $"ZostavajucaHmotnost sama vypisuje {Quote(l[0])}; má iba vrátiť číslo, vypíše ho Main.")
            : Ok;
    }

    static string ItemList(Pkg[] items) =>
        string.Join(", ", items.Select(x => $"{x.Code} {x.Kg} kg{(x.Delivered ? " doručený" : "")}"));


    // ================= Dorucit =================
    static Eval DeliverMessage(Ctx c, string key, Expect e)
    {
        if (c.Failed(key, "Dorucit") is { } f) return f;
        var (text, returned) = c.PrintedOrReturned(key);
        var code = e.Content[0];
        if (Lines(text).Count == 0) return new(0, $"Pri balíku {code} Dorucit nič nevypísala (očakávané {Quote(e.Text)}).");
        var (level, line) = Best(text, e);
        if (returned) level = Min(level, Level.Near);
        var others = Lines(text).Count - 1;
        if (others > 0) level = Min(level, Level.Content);
        if (level == Level.Exact) return Ok;
        var msg = level == Level.Content && others > 0 && Line(line ?? "", e) == Level.Exact
            ? (Lines(text).FirstOrDefault(l => l != line) is { } other
                ? $"Pri balíku {code} vypíše správnu správu, ale aj ďalšie riadky ({Quote(other)})."
                : $"Pri balíku {code} vypíše správnu správu {others + 1}-krát.")
            : $"Očakávané {Quote(e.Text)}, vypísané {Quote(line ?? Lines(text)[0])}.";
        return new(Factor(level), msg + (returned ? " Správu iba vracia, nevypisuje." : ""), returned);
    }

    // target: the package that must end up delivered (P3 now, P1 already), null = P9, nothing changes
    static Eval DeliverState(Ctx c, string key, string? target)
    {
        // the state is still graded when Dorucit ran but then failed; never when there is no Dorucit
        if (c.Failed(key, "Dorucit", allowError: true) is { } f && (c.P(key).Status == "missing" || c.P(key).Items is not { Count: > 0 })) return f;
        var items = c.P(key).Items;
        if (items is not { Count: > 0 }) return new(0, "Zoznam balíkov sa po doručení nedal prečítať.", Review: true);
        // silent and nothing changed looks like an empty function: no points, unless it does deliver P3
        // (the missing message itself is graded in D3/D5 only)
        if (target != "P3" && Lines(c.PrintedOrReturned(key).Text).Count == 0
            && c.P("deliver-new").Items?.FirstOrDefault(x => x.Code == "P3")?.Delivered != true) return new(0);
        var expected = Probe.Datasets["A"].Select(x => (x.Code, Delivered: x.Delivered || x.Code == target)).ToList();

        if (items.Count != expected.Count)
            return new(0, $"Po Dorucit(\"{target ?? "P9"}\") má zoznam {items.Count} balíkov namiesto {expected.Count}.");
        if (target != null && items.FirstOrDefault(x => x.Code == target)?.Delivered != true)
            return new(0, target == "P1" ? "Už doručený balík sa zmenil na nedoručený." : $"Balík {target} sa neoznačil ako doručený.");
        var changed = expected.Where(x => items.FirstOrDefault(y => y.Code == x.Code)?.Delivered != x.Delivered).Select(x => x.Code).ToList();
        return changed.Count == 0 ? Ok
            : new(target == null ? 0 : 0.5, $"Zmenil sa aj stav iných balíkov: {string.Join(", ", changed)}.");
    }

    // Only repeated messages cost points here; a missing message is graded in D1/D3/D5 only.
    // A Dorucit that never prints anything gets nothing.
    static Eval OneMessage(Ctx c)
    {
        int printing = 0, once = 0;
        var notes = new List<string>();
        foreach (var (key, code) in new[] { ("deliver-new", "P3"), ("deliver-again", "P1"), ("deliver-missing", "P9") })
        {
            if (c.Failed(key, "Dorucit") != null) continue;
            var n = Lines(c.PrintedOrReturned(key).Text).Count;
            if (n == 0) continue;
            printing++;
            if (n == 1) once++;
            else notes.Add($"pri balíku {code} vypíše {n} riadky");
        }
        double share = printing == 0 ? 0 : (double)once / printing;
        return new(share, notes.Count == 0 ? null
            : $"Dorucit má vypísať jednu správu, ale {string.Join(", ", notes)} (správa sa opakuje v cykle pre každý balík?).");
    }


    // ================= B: VypisDoMesta =================
    static readonly string NoneTokens = "nevez|ziadn|nie je|nie su|nic|neexist|nenasiel|nenajden";

    // The city's undelivered packages only: no delivered package and none for another city.
    // Nothing printed at all for Nitra: C1 says so.
    static Eval CityHides(Ctx c, string key, string dataset, string city, string guard)
    {
        if (c.Failed(key, "VypisDoMesta") is { } f) return f;
        if (!Has(c.P(key).Output, guard)) return new(0);
        var hidden = Probe.Datasets[dataset].Where(x => x.Delivered || x.City != city).ToList();
        var shown  = hidden.Where(x => Has(c.P(key).Output, x.Code))
                           .Select(x => x.Delivered ? $"{x.Code} (doručený)" : $"{x.Code} ({x.City})").ToList();
        return shown.Count == 0 ? Ok
            : new(1 - (double)shown.Count / hidden.Count, $"Pre mesto {city} vypíše aj balík {string.Join(", ", shown)}.");
    }

    static Eval CityNoneMessage(Ctx c)
    {
        const string key = "city-none";   // Senec: no package goes there
        if (c.Failed(key, "VypisDoMesta") is { } f) return f;
        var e = new Expect("Do mesta Senec nevezieme žiadny balík.", ["Senec", NoneTokens], [NoneTokens]);
        var (text, returned) = c.PrintedOrReturned(key);
        if (Lines(text).Count == 0) return new(0, $"Pre mesto Senec, kam nejde žiadny balík, VypisDoMesta nič nevypísala (očakávané {Quote(e.Text)}).");
        var (level, line) = Best(text, e);
        if (returned) level = Min(level, Level.Near);
        int count = Lines(text).Count;
        if (count > 1 && level > Level.Content)   // the right message, but repeated or with other lines
            return new(Factor(Level.Content), $"Pre mesto Senec vypíše správnu správu, ale spolu {count} riadky; má vypísať iba jednu správu.");
        return level == Level.Exact ? Ok
            : new(Factor(level), $"Pre mesto Senec očakávané {Quote(e.Text)}, vypísané {Quote(line ?? Lines(text)[0])}."
                                 + (returned ? " Správu iba vracia, nevypisuje." : ""), returned);
    }

    // the message only when nothing was found (not next to P3 for Nitra), and only once for Senec
    static Eval CityMessageOnce(Ctx c)
    {
        double share = 0;
        var notes = new List<string>();
        if (c.Failed("city-A", "VypisDoMesta") is null && Has(c.P("city-A").Output, "P3"))
        {
            if (!Has(c.P("city-A").Output, NoneTokens)) share += 0.5;
            else notes.Add("pre Nitru vypíše balík P3 a k tomu aj správu, že do mesta nevezieme žiadny balík");
        }
        if (c.Failed("city-none", "VypisDoMesta") is null)
        {
            var n = Lines(c.PrintedOrReturned("city-none").Text).Count;
            if (n == 1) share += 0.5;
            else if (n > 1) notes.Add($"pre Senec vypíše {n} riadky namiesto jednej správy (správa sa opakuje v cykle pre každý balík?)");
        }
        return new(share, notes.Count == 0 ? null : "VypisDoMesta: " + string.Join("; ", notes) + ".");
    }


    // ================= B: VypisNajtazsi =================
    // the heaviest undelivered package: P2 for the assignment's data, R5 for X (R4 is heavier but delivered)
    static Eval MaxCheck(Ctx c, string key, string dataset, string code, bool judgeFormat = true)
    {
        if (c.Failed(key, "VypisNajtazsi") is { } f) return f;
        var p = c.P(key);
        if (Lines(p.Output).Count == 0 && p.Data.GetValueOrDefault("returnedCode") is { } ret)
            return ret == code ? new(0.5, $"VypisNajtazsi balík {code} vráti, ale nevypíše; má ho vypísať cez VypisInfo.")
                               : new(0, $"VypisNajtazsi vráti balík {ret}, najťažší nedoručený je {code}.");
        var wrong = Probe.Datasets[dataset].Where(x => x.Code != code && Has(p.Output, x.Code)).ToList();
        if (wrong.Count > 0 && !Has(p.Output, code))
            return new(0, $"VypisNajtazsi vypísala {string.Join(", ", wrong.Select(x => x.Code))}, najťažší nedoručený je {code}"
                          + (wrong.Any(x => x.Delivered) ? $" ({string.Join(", ", wrong.Where(x => x.Delivered).Select(x => x.Code))} je už doručený)." : "."));
        if (wrong.Any(x => x.Delivered))
            return new(0, $"VypisNajtazsi vypísala aj doručený balík {string.Join(", ", wrong.Where(x => x.Delivered).Select(x => x.Code))}.");
        return ListCheck(c, key, "VypisNajtazsi", dataset, x => x.Code == code, allowExtra: true, judgeFormat);
    }

    static Eval MaxAllDelivered(Ctx c)
    {
        const string key = "max-W";
        if (c.Failed(key, "VypisNajtazsi") is { } f) return f;
        var e = new Expect("Všetky balíky sú doručené.", ["vsetk|ziadn|nie je|nie su|nic|neexist", "doruc|nedoruc"], ["vsetk|ziadn"],
                           Not: ["P1|R8"]);
        var (text, returned) = c.PrintedOrReturned(key);
        if (Lines(text).Count == 0) return new(0, $"Keď sú všetky balíky doručené, VypisNajtazsi nič nevypísala (očakávané {Quote(e.Text)}).");
        if (Has(text, "P1|R8")) return new(0, $"Keď sú všetky balíky doručené, VypisNajtazsi vypísala doručený balík ({Quote(Lines(text)[0])}).");
        var (level, line) = Best(text, e);
        if (returned) level = Min(level, Level.Near);
        return level == Level.Exact ? Ok
            : new(Factor(level), $"Keď sú všetky balíky doručené, očakávané {Quote(e.Text)}, vypísané {Quote(line ?? Lines(text)[0])}.");
    }

    static Eval MaxOneLine(Ctx c)
    {
        double share = 0;
        var notes = new List<string>();
        foreach (var key in new[] { "max-A", "max-X" })
        {
            if (c.Failed(key, "VypisNajtazsi") != null) continue;
            var n = Lines(c.P(key).Output).Count;
            if (n == 1) share += 0.5;
            else if (n > 1) notes.Add($"{(key == "max-A" ? "pre balíky zo zadania" : "pre iné balíky")} vypíše {n} riadky");
        }
        return new(share, notes.Count == 0 ? null : $"VypisNajtazsi má vypísať iba najťažší balík, ale {string.Join(", ", notes)}.");
    }


    // ================= Main: initial data =================
    static Eval AddCalls(Ctx c) =>
        c.Facts.AddCallsInMain >= 3 || c.Facts.AddCallInLoop ? Ok
        : c.Facts.AddCallsInMain > 0 ? new(0.5, $"Main volá PridajBalik iba {c.Facts.AddCallsInMain}-krát, balíky sú tri.")
        : new(0, "Main nepridáva balíky funkciou PridajBalik.");

    // after All: every package with its code, kilograms and state (B: and its recipient's surname and city).
    // A package the output never shows at all (e.g. All itself is broken, which the menu part grades)
    // counts when Main's code has its data: its code, its kilograms (B: its recipient's surname and city).
    static Eval StartData(Ctx c)
    {
        if (c.MainFailed("main-all") is { } f) return f;
        var lines = Lines(c.P("main-all").Output + "\n" + c.P("main-sample").Output);
        double share = 0;
        var bad = new List<string>();
        foreach (var x in Probe.Datasets["A"])
        {
            bool Base(string l) => Has(l, x.Code) && Has(l, x.Kg.ToString()) && Has(l, StateTokens(x.Delivered));
            bool InMain = c.Facts.MainStrings.Any(s => s.Trim() == x.Code) && c.Facts.MainNumbers.Contains(x.Kg)
                          && (!Settings.IsB || c.Facts.MainStrings.Any(s => Has(s, x.Surname)) && c.Facts.MainStrings.Any(s => Has(s, x.City)));
            if (lines.Any(l => Base(l) && (!Settings.IsB || Has(l, x.Surname) && Has(l, x.City)))) share += 1.0 / 3;
            // "shown" = a package line (its code with kilograms), not e.g. the message "Balík P1 už bol doručený."
            else if (!lines.Any(l => Has(l, x.Code) && (Has(l, "kg") || Has(l, x.Kg.ToString()))) && InMain) share += 1.0 / 3;
            else if (Settings.IsB && lines.Any(Base)) { share += 0.5 / 3; bad.Add($"{x.Code}: chýba príjemca {x.Name}, {x.City}"); }
            else bad.Add($"{x.Code} {x.Kg} kg {State(x.Delivered)}");
        }
        return bad.Count == 0 ? Ok : new(share, $"Po príkaze All chýba alebo nesedí balík: {string.Join("; ", bad)}.");
    }


    // ================= Main: the menu =================
    static Eval MenuLoop(Ctx c)
    {
        const string key = "main-loop";   // All, Load, Pending, Exit
        if (c.MainFailed(key) is { } f) return f;
        int reads = (c.P(key).Segments?.Count ?? 1) - 1;
        return reads >= 4 ? Ok
            : reads >= 2 ? new(0.5, $"Z príkazov All, Load, Pending, Exit program načítal iba {reads}." + c.MainError(key))
            : new(0, "Program načíta iba jeden príkaz; menu má príkazy načítavať opakovane, kým nepríde Exit." + c.MainError(key));
    }

    // The menu has a branch for the command (if (prikaz == "All") { ... }), even an empty, wrong or
    // hardcoded one: it reacts to the right command, so at least Settings.MenuBranchPoints for it.
    static Eval Branch(Ctx c, string command, double points, Eval e)
    {
        var floor = Math.Min(Settings.MenuBranchPoints, points);
        if (!c.Facts.HasBranch.GetValueOrDefault(command) || e.Share * points >= floor) return e;
        var note = $"Vetva pre príkaz {command} v menu existuje: {floor.ToString("0.##", CultureInfo.GetCultureInfo("sk-SK"))} b.";
        return e with { Share = floor / points, Feedback = e.Feedback is null ? note : $"{e.Feedback} {note}" };
    }

    // ownKey: the function's own test with the assignment's packages (all-A / pending-A / max-A)
    static Eval Dispatch(Ctx c, string key, string command, string[] codes, string ownKey)
    {
        if (MenuHardcoded(c, command) is { } h) return h;
        if (c.MainFailed(key) is { } f) return f;
        var seg = c.Seg(key, 0);
        int found = codes.Count(x => Has(seg, x));
        if (found == codes.Length) return Ok;
        // The branch calls the right function: a wrong result is the function's fault, graded in its own
        // part - unless the menu itself is at fault (new empty Dodavka, or the function works alone)
        var fault = MenuFault(c, command, codes.All(x => Has(c.P(ownKey).Output, x)));
        if (fault is null && c.Facts.Dispatch.GetValueOrDefault(command)) return Ok;
        return new(found > 0 ? 0.5 : 0, $"Po príkaze {command} sa nevypísali balíky {string.Join(", ", codes.Where(x => !Has(seg, x)))}."
                                        + (fault is null ? "" : " " + fault) + c.MainError(key));
    }

    // Why a wrong menu result is the menu's fault and not the function's, or null:
    //  - the branch calls the function on new Dodavka(), an empty van without the packages, or
    //  - the function works on its own, Main adds the packages and PridajBalik stores them, yet the
    //    menu's result is wrong: the menu doesn't use the van with the packages.
    static string? MenuFault(Ctx c, string command, bool worksAlone)
    {
        var fn = c.Facts.NameOf(Analysis.Commands.First(x => x.Command == command).Function);
        if (c.Facts.FreshObject.GetValueOrDefault(command))
            return $"Príkaz {command} volá {fn} na novej, prázdnej dodávke (new …), balíky z Main v nej nie sú.";
        bool addWorks = c.P("add").Data.GetValueOrDefault("has1") is "same" or "code";
        return worksAlone && c.Facts.AddsItems && addWorks
            ? $"Funkcia {fn} sama funguje, ale príkaz {command} v menu ju nevolá na dodávku, do ktorej Main pridal balíky."
            : null;
    }

    static Eval MenuLoad(Ctx c)
    {
        if (MenuHardcoded(c, "Load") is { } h) return h;
        if (c.MainFailed("main-load") is { } f) return f;
        var lines = Lines(c.Seg("main-load", 0));
        Level LevelOf(string l) =>
            Regex.IsMatch(l, @"^V dodávke zostáva: -?\d+ kg$") ? Level.Exact
            : Regex.IsMatch(Canon(l), @"^vdodavkezostava-?\d+kg$") ? Level.Near
            : Regex.IsMatch(l, @"\d") ? Level.Content : Level.None;
        var best = lines.Select(l => (Level: LevelOf(l), Line: l)).DefaultIfEmpty((Level: Level.None, Line: "")).MaxBy(x => x.Level);

        // The number itself is graded in ZostavajucaHmotnost - except 0 kg while the function on its own
        // gives the assignment's packages a non-zero result: then the menu didn't use the packages.
        if (best.Level > Level.None && Regex.Match(best.Line, @"-?\d+").Value == "0"
            && c.P("load-A") is { Status: "ok" } own
            && (own.Returned ?? Regex.Match(own.Output, @"-?\d+").Value) is { Length: > 0 } ownValue && ownValue != "0"
            && MenuFault(c, "Load", worksAlone: true) is { } fault)
            return new(0, $"Príkaz Load vypísal {Quote(best.Line)}, ale funkcia {c.Facts.NameOf("ZostavajucaHmotnost")} pre balíky zo zadania dáva {ownValue}. {fault}");

        return best.Level == Level.Exact ? Ok
            : new(Factor(best.Level), best.Level == Level.None
                ? "Príkaz Load nevypísal, koľko kilogramov zostáva." + c.MainError("main-load")
                : $"Príkaz Load: očakávané {Quote("V dodávke zostáva: 19 kg")}, vypísané {Quote(best.Line)}.");
    }

    static Eval MenuDeliver(Ctx c)
    {
        const string key = "main-deliver";   // Deliver, P3, Pending, Exit
        if (MenuHardcoded(c, "Deliver") is { } h) return h;
        if (c.MainFailed(key) is { } f) return f;
        var prompt = c.Prompt(key, 1);
        var pLevel = Line(prompt, new("Zadaj kód balíka:", ["kod|balik"]));
        // delivered: a message about P3 that isn't "not found" or "already", or Pending no longer lists P3,
        // or the branch calls Dorucit on the van with the packages (not on new Dodavka())
        var after  = c.Seg(key, 1);
        var later  = c.Seg(key, 2);
        bool done  = Has(after, "P3") && !Has(after, "nenachadz|neexist|nie je|nenasiel|nenajden|uz bol")
                     || (Has(later, "P2") && !Has(later, "P3"))
                     || c.Facts.Dispatch.GetValueOrDefault("Deliver");
        var share  = 0.25 * Factor(pLevel) + 0.75 * (done ? 1 : 0);
        var notes  = new List<string>();
        if (pLevel < Level.Exact) notes.Add($"výzva má byť {Quote("Zadaj kód balíka: ")}, je {Quote(prompt)}");
        if (!done) notes.Add("balík P3 sa cez príkaz Deliver nedoručil");
        if (!done && MenuFault(c, "Deliver", worksAlone: false) is { } fault) notes.Add(fault.TrimEnd('.'));
        return new(share, notes.Count == 0 ? null : "Príkaz Deliver: " + string.Join("; ", notes) + "." + (done ? "" : c.MainError(key)));
    }

    static Eval MenuCity(Ctx c)
    {
        const string key = "main-city";   // City, Nitra, Exit
        if (MenuHardcoded(c, "City") is { } h) return h;
        if (c.MainFailed(key) is { } f) return f;
        var prompt = c.Prompt(key, 1);
        var pLevel = Line(prompt, new("Zadaj mesto:", ["mest"]));
        var after  = c.Seg(key, 1);
        bool shown = Has(after, "P3") && !Has(after, "P2") || c.Facts.Dispatch.GetValueOrDefault("City");
        var share  = 0.25 * Factor(pLevel) + 0.75 * (shown ? 1 : 0);
        var notes  = new List<string>();
        if (pLevel < Level.Exact) notes.Add($"výzva má byť {Quote("Zadaj mesto: ")}, je {Quote(prompt)}");
        if (!shown) notes.Add("pre Nitru sa nevypísal balík P3");
        if (!shown && MenuFault(c, "City", worksAlone: Has(c.P("city-A").Output, "P3")) is { } fault) notes.Add(fault.TrimEnd('.'));
        return new(share, notes.Count == 0 ? null : "Príkaz City: " + string.Join("; ", notes) + "." + (shown ? "" : c.MainError(key)));
    }

    static Eval MenuExit(Ctx c)
    {
        const string key = "main-exit";
        if (c.MainFailed(key) is { } f) return f;
        var p = c.P(key);
        var (level, line) = Best(c.Seg(key, 0), new("Koniec programu.", ["koniec"]));
        bool ended = p.Ended || (p.Status == "error" && p.ConsoleCall);
        if (!ended) return new(0, "Po príkaze Exit program neskončil, čítal ďalšie príkazy." + c.MainError(key));
        return level == Level.Exact ? Ok
            : new(Factor(level), $"Po Exit očakávané {Quote("Koniec programu.")}, vypísané {Quote(line ?? "nič")}.");
    }

    static Eval MenuUnknown(Ctx c)
    {
        const string key = "main-unknown";   // xyz, pending (B: max), Exit
        if (c.MainFailed(key) is { } f) return f;
        var lower = Settings.IsB ? "max" : "pending";
        var e = new Expect("Neznámy príkaz.", ["neznam|nepozn|neplatn|zly|nespravn"]);
        var (l1, line1) = Best(c.Seg(key, 0), e);
        var (l2, line2) = Best(c.Seg(key, 1), e);
        var notes = new List<string>();
        if (l1 < Level.Exact) notes.Add($"na „xyz“ očakávané {Quote(e.Text)}, vypísané {Quote(line1 ?? Lines(c.Seg(key, 0)).FirstOrDefault() ?? "nič")}");
        if (l2 < Level.Exact)
            notes.Add(Has(c.Seg(key, 1), "P1|P2|P3")
                ? $"„{lower}“ malými písmenami má byť neznámy príkaz (príkazy rozlišujú veľké a malé písmená)"
                : $"na „{lower}“ očakávané {Quote(e.Text)}, vypísané {Quote(line2 ?? Lines(c.Seg(key, 1)).FirstOrDefault() ?? "nič")}");
        return new(0.5 * Factor(l1) + 0.5 * Factor(l2), notes.Count == 0 ? null : "Neznámy príkaz: " + string.Join("; ", notes) + ".");
    }


    // ================= HARDCODED RESULTS =================
    // A result written into the code instead of computed makes the whole section 0 points.
    // Evidence: the assignment's packages/recipients/kilograms inside the function (or inside a menu
    // command's code), or the assignment's result for different packages although the answer differs.
    public static readonly Dictionary<string, string> PartFunction = new()
    {
        ["VypisInfo()"] = "VypisInfo", ["PridajBalik(balik)"] = "PridajBalik", ["VypisVsetky()"] = "VypisVsetky",
        ["VypisNedorucene()"] = "VypisNedorucene", ["ZostavajucaHmotnost()"] = "ZostavajucaHmotnost",
        ["Dorucit(kod)"] = "Dorucit", ["VypisDoMesta(mesto)"] = "VypisDoMesta", ["VypisNajtazsi()"] = "VypisNajtazsi",
    };

    // In the menu only the hardcoded command's own check loses its points, not the whole section;
    // its branch still reacts to the right command, so Branch() then gives it the branch points.
    static Eval? MenuHardcoded(Ctx c, string command) =>
        c.Facts.MenuLiterals.GetValueOrDefault(command) is { Count: > 0 } literals
            ? new(0, $"Príkaz {command} v menu má výsledok napevno v kóde ({string.Join(", ", literals.Take(3))}); " +
                     "výsledok nesmie byť napevno, preto je za príkaz iba bod za vetvu.", Review: true)
            : null;

    public static string? Hardcoded(Ctx c, string function)
    {
        const string zero = "Výsledok nesmie byť napevno v kóde, preto je táto časť za 0 bodov.";
        var who = $"Funkcia {c.Facts.NameOf(function)}";
        var literals = c.Facts.Literals.GetValueOrDefault(function) ?? [];
        if (literals.Count > 0)
            return $"{who} má údaje zo zadania napevno v kóde ({string.Join(", ", literals.Take(3))}). {zero}";

        // The assignment's result shown for different packages: a package (or recipient) that isn't there,
        // or 19 kg when the answer is 20 or 0. Output that is merely the same every time is not enough.
        string? reason = function switch
        {
            "VypisInfo"           => Foreign(c, "info-pending", "X"),
            "VypisVsetky"         => Foreign(c, "all-X", "X"),
            "VypisNedorucene"     => Foreign(c, "pending-X", "X") ?? Foreign(c, "pending-W", "W"),
            "ZostavajucaHmotnost" => Answer19(c),
            "VypisDoMesta"        => Foreign(c, "city-X", "X"),
            "VypisNajtazsi"       => Foreign(c, "max-X", "X") ?? Foreign(c, "max-W", "W"),
            _ => null,
        };
        return reason is null ? null : $"{who} {reason}, takže výsledok je napevno. {zero}";
    }

    // the output for other packages names one of the assignment's packages (B: or recipients) that isn't there
    static string? Foreign(Ctx c, string key, string dataset)
    {
        if (c.P(key) is not { Status: "ok" } p) return null;
        var there   = Probe.Datasets[dataset];
        var foreign = Probe.Datasets["A"].Where(a => there.All(x => x.Code != a.Code))
            .SelectMany(a => Settings.IsB ? new[] { a.Code, a.Surname, a.City } : [a.Code])
            .Where(t => there.All(x => x.City != t) && Has(p.Output, t)).Distinct().ToList();
        return foreign.Count == 0 ? null : $"vypíše {string.Join(", ", foreign)} zo zadania, hoci taký balík v zozname nie je";
    }

    // ZostavajucaHmotnost giving the assignment's 19 for other packages (20 and 0 kg left)
    static string? Answer19(Ctx c)
    {
        foreach (var key in new[] { "load-X", "load-W" })
        {
            var p = c.P(key);
            if (p.Status != "ok") continue;
            if ((p.Returned ?? Regex.Match(p.Output, @"-?\d+").Value) == "19")
                return "vráti 19 (výsledok zo zadania) aj pre iné balíky";
        }
        return null;
    }


    // ================= SMALL HELPERS =================
    static Level Min(Level a, Level b) => a < b ? a : b;
    static Eval Avg(Eval a, Eval b) => new((a.Share + b.Share) / 2, Join(a.Feedback, b.Feedback), a.Review || b.Review);
    static Eval Both(Eval a, Eval b) => new(Math.Min(a.Share, b.Share), Join(a.Feedback, b.Feedback), a.Review || b.Review);
    static string? Join(string? a, string? b) => a is null ? b : b is null || b == a ? a : a + " " + b;
}


// ================= WHAT A CHECK CAN LOOK AT =================
sealed class Ctx(StaticFacts facts, CompileResult build, Dictionary<string, ProbeResult> probes)
{
    public StaticFacts Facts => facts;
    public CompileResult Build => build;
    public ProbeResult P(string key) => probes.TryGetValue(key, out var p) ? p : new ProbeResult { Status = "notrun" };

    // Feedback when a test couldn't run at all; null when it ran.
    public Eval? Failed(string key, string what, bool allowError = false)
    {
        var p = P(key);
        return p.Status switch
        {
            "ok" => null,
            "notrun"  => new(0, $"{what}: kód sa nedal skompilovať, nedalo sa to otestovať."),
            "missing" => new(0, p.Note),
            "timeout" => new(0, $"{what}: program sa zacyklil (neskončil do {Settings.ProbeTimeout.TotalSeconds:0} s)."),
            "limit"   => new(0, $"{what}: {p.Note}"),
            "crash"   => new(0, $"{what}: {p.Error}"),
            "error" when allowError => null,
            "error" when p.Error?.Contains("GRADER:") == true => new(0, $"{what}: táto funkcia sa nedala skompilovať (pozri chyby kompilácie)."),
            _ => new(0, $"{what}: program spadol – {p.Error}"),
        };
    }

    // Main runs: the output up to a crash or a missing Exit still counts.
    public Eval? MainFailed(string key)
    {
        var p = P(key);
        if (build.Stubbed.Any(s => s == "Main" || s.StartsWith("hlavný program")))
            return new(0, "Main sa nedala skompilovať (pozri chyby kompilácie).");
        if (p.Status is "ok" or "exhausted" or "error" && p.Segments != null) return null;
        return Failed(key, "Main") ?? new(0, $"Main: {p.Note ?? p.Error ?? p.Status}");
    }

    public string MainError(string key) =>
        P(key) is { Status: "error", ConsoleCall: false, Error: { } e } ? $" Program spadol: {e}." : "";

    // Printed output, or the returned text when the function returns text instead of printing it.
    // A function that asked for the code itself: only what it printed after the code was typed
    // (its own question "Zadaj kód…" is not one of its messages).
    public (string Text, bool Returned) PrintedOrReturned(string key)
    {
        var p = P(key);
        var output = p.Segments is { Count: > 1 } segs ? segs[^1] : p.Output;
        return Match.Lines(output).Count == 0 && p.ReturnType == "string" && !string.IsNullOrWhiteSpace(p.Returned)
            ? (p.Returned!, true) : (output, false);
    }

    // What the program printed right before typed line i is read, e.g. "Zadaj príkaz: " written with
    // Console.Write. Before the first command, a whole line (WriteLine) counts as the prompt only if
    // it is printed again before the second command; otherwise the program has no prompt and that
    // line is just the header "Príkazy: ...".
    public string Prompt(string key, int input)
    {
        var segs = P(key).Segments;
        if (segs is null || input >= segs.Count) return "";
        var s = segs[input].Replace("\r", "");
        var partial = s[(s.LastIndexOf('\n') + 1)..];
        if (partial.Trim() != "") return partial;
        var last = Match.Lines(s).LastOrDefault() ?? "";
        if (input > 0) return last;
        var again = segs.Count > 1 ? Match.Lines(segs[1].Replace("\r", "")).LastOrDefault() : null;
        return again == last ? last : "";
    }

    // What the program printed after typed line i (-1 = before the first input), without the next prompt.
    public string Seg(string key, int input)
    {
        var segs = P(key).Segments;
        if (segs is null || input + 1 >= segs.Count) return "";
        var s = segs[input + 1].Replace("\r", "");
        s = s[..(s.LastIndexOf('\n') + 1)];                       // drop "Zadaj príkaz: " written without a newline
        var menuPrompt = Match.Canon(Prompt(key, 0));
        var lines = s.Split('\n').ToList();
        while (lines.Count > 0 && lines[^1].Trim() == "") lines.RemoveAt(lines.Count - 1);
        if (input + 2 < segs.Count && lines.Count > 0 && menuPrompt != "" && Match.Canon(lines[^1]) == menuPrompt)
            lines.RemoveAt(lines.Count - 1);                      // ... or with WriteLine
        return string.Join("\n", lines);
    }
}
