// =====================================================================
//  Probe: runs ONE test against a student's compiled program and prints the result as JSON.
//
//  The grader starts a fresh process for every test, so a crash, an endless loop or
//  static state in the student's code can never affect another test:
//      dotnet KurierGrader.dll --probe <student.dll> <test> [arguments]      (variant in GRADER_VARIANT)
//
//  Tests:  info <dataset> <index>                Balik.VypisInfo()
//          add                                   Dodavka.PridajBalik(balik)
//          all <dataset> / pending <dataset>     VypisVsetky() / VypisNedorucene()
//          load <dataset>                        ZostavajucaHmotnost()
//          deliver <dataset> <code>              Dorucit(kod)
//          city <dataset> <city>                 VypisDoMesta(mesto)          (B)
//          max <dataset>                         VypisNajtazsi()              (B)
//          main <typed line> <typed line> ...    the whole program, the lines are typed as input
//
//  Classes, properties and functions are found by name (case and diacritics ignored), with a
//  fallback by type, so a slightly different name still gets tested. Console output is captured
//  in memory, so Slovak letters arrive intact whatever the console encoding is.
// =====================================================================

using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.Json;

// A package of a test dataset. Name and City are its recipient (variant B only).
record Pkg(string Code, int Kg, bool Delivered, string Name, string City)
{
    public string Surname => Name.Split(' ')[^1];
}

static class Probe
{
    // The packages every test starts with. A = the assignment's data; X and W catch hard-coded answers.
    // X starts with a delivered package that is the heaviest, so "the first one is the heaviest" fails.
    public static readonly Dictionary<string, Pkg[]> Datasets = new()
    {
        ["A"] = [new("P1", 4, true, "Ján Kováč", "Nitra"), new("P2", 12, false, "Eva Malá", "Trnava"),
                 new("P3", 7, false, "Igor Tóth", "Nitra")],
        ["X"] = [new("R4", 15, true, "Peter Novák", "Senec"), new("R5", 9, false, "Lucia Hrubá", "Senec"),
                 new("R6", 5, false, "Tomáš Varga", "Zvolen"), new("R7", 6, false, "Marek Kollár", "Senec")],
        ["W"] = [new("P1", 4, true, "Ján Kováč", "Nitra"), new("R8", 10, true, "Zuzana Biela", "Senec")],  // all delivered
    };

    static readonly ProbeResult result = new();
    static Capture capture = null!;
    static Script? script;
    static Stream realOut = null!;
    static int finished;

    public static int Run(string[] args)
    {
        Settings.Variant = (Environment.GetEnvironmentVariable("GRADER_VARIANT") ?? "A")[0];
        realOut = Console.OpenStandardOutput();
        capture = new Capture(Console.OpenStandardError()); // mirrored live, so a timeout still shows output
        AppDomain.CurrentDomain.ProcessExit += (_, _) => Finish(); // the student called Environment.Exit
        Console.SetOut(capture);
        Console.SetError(capture);
        Console.SetIn(new Script([], capture));

        try
        {
            var asm  = Assembly.LoadFrom(Path.GetFullPath(args[0]));
            var test = args[1];
            var rest = args[2..];
            // Balik/Dodavka are looked up only for the function tests: running the whole program
            // must work even when the student has no Dodavka class
            var m    = test == "main" ? null! : new Model(asm);

            switch (test)
            {
                case "info":    Info(m, Datasets[rest[0]][int.Parse(rest[1])]); break;
                case "add":     Add(m); break;
                case "all":     ListTest(m, "VypisVsetky", rest[0]); break;
                case "pending": ListTest(m, "VypisNedorucene", rest[0]); break;
                case "load":    Load(m, rest[0]); break;
                case "deliver": WithText(m, "Dorucit", rest[0], rest[1]); break;
                case "city":    WithText(m, "VypisDoMesta", rest[0], rest[1]); break;
                case "max":     Max(m, rest[0]); break;
                case "main":    MainTest(asm, rest); break;
                default:        throw new ArgumentException($"unknown test {test}");
            }
        }
        catch (Exception e) { RecordError(e); }

        Finish();
        return 0;
    }

    // ================= TESTS =================
    static void Info(Model m, Pkg p)
    {
        var item   = m.NewItem(p);
        var method = m.Method(m.ItemType, "VypisInfo");
        Call(method, item, t => t == m.ItemType ? item : null);
    }

    static void Add(Model m)
    {
        var lib    = m.NewLib();
        var add    = m.Method(m.LibType, "PridajBalik");
        var before = m.Items(lib)?.Count ?? 0;
        var p1     = Datasets["X"][1];   // R5
        var p2     = Datasets["X"][0];   // R4
        var i1     = m.NewItem(p1);
        var i2     = m.NewItem(p2);
        result.Data["before"] = before.ToString();

        Call(add, lib, FillFor(m, i1, p1));
        var after1 = m.Items(lib) ?? throw new MissingException("V Dodávke sa nenašiel zoznam balíkov.");
        result.Data["after1"] = after1.Count.ToString();
        result.Data["has1"]   = after1.Any(x => ReferenceEquals(x, i1)) ? "same"
                              : after1.Any(x => m.CodeOf(x) == p1.Code) ? "code" : "no";

        Call(add, lib, FillFor(m, i2, p2));
        var after2 = m.Items(lib)!;
        result.Data["after2"] = after2.Count.ToString();
        var codes = after2.Select(m.CodeOf).ToList();
        int c1 = codes.LastIndexOf(p1.Code), c2 = codes.LastIndexOf(p2.Code);
        result.Data["both"] = c1 >= 0 && c2 > c1 ? "yes" : "no";
        result.Items = m.States(lib);
    }

    // VypisVsetky / VypisNedorucene. OwnLines = what the student's own VypisInfo prints for each package,
    // so a wrong VypisInfo format is not punished a second time here.
    static void ListTest(Model m, string methodName, string dataset)
    {
        var lib   = m.NewLib();
        var items = m.Seed(lib, Datasets[dataset], result);
        result.OwnLines = OwnLines(m, items);
        capture.Clear();
        Call(m.Method(m.LibType, methodName), lib, _ => null);
    }

    static void Load(Model m, string dataset)
    {
        var lib = m.NewLib();
        m.Seed(lib, Datasets[dataset], result);
        capture.Clear();
        Call(m.Method(m.LibType, "ZostavajucaHmotnost"), lib, _ => null);
    }

    // Dorucit(kod) / VypisDoMesta(mesto): a function that asks for the text itself (Console.ReadLine
    // instead of a parameter) gets it typed in; Segments then separate its question from its answer.
    static void WithText(Model m, string methodName, string dataset, string text)
    {
        var lib   = m.NewLib();
        var items = m.Seed(lib, Datasets[dataset], result);
        result.OwnLines = OwnLines(m, items);
        capture.Clear();
        script = new Script([text], capture);
        Console.SetIn(script);
        try { Call(m.Method(m.LibType, methodName), lib, t => t == typeof(string) ? text : null); }
        finally { result.Items = m.States(lib); }
    }

    // VypisNajtazsi. A function that returns the package instead of printing it: its code is noted.
    static void Max(Model m, string dataset)
    {
        var lib   = m.NewLib();
        var items = m.Seed(lib, Datasets[dataset], result);
        result.OwnLines = OwnLines(m, items);
        capture.Clear();
        var method = m.Method(m.LibType, "VypisNajtazsi");
        result.Method     = Model.Signature(method);
        result.ReturnType = method.ReturnType == typeof(void) ? "void" : Model.TypeName(method.ReturnType);
        var ret = Invoke(method, lib, _ => null);
        if (ret != null && m.ItemType.IsInstanceOfType(ret)) result.Data["returnedCode"] = m.CodeOf(ret) ?? "";
        else if (method.ReturnType != typeof(void)) result.Returned = ret?.ToString();
    }

    static void MainTest(Assembly asm, string[] inputs)
    {
        AppContext.SetSwitch("Grader.Silent", true);   // a function that didn't compile is skipped, not thrown
        script = new Script(inputs, capture);
        Console.SetIn(script);
        var entry = asm.EntryPoint ?? throw new MissingException("Program nemá funkciu Main.");
        result.Method = entry.Name;
        var ret = entry.Invoke(null, entry.GetParameters().Length == 0 ? null : [Array.Empty<string>()]);
        if (ret is Task task) task.GetAwaiter().GetResult();
        result.Ended = true;
    }
    // =========================================

    static List<string> OwnLines(Model m, List<object> items)
    {
        var lines = new List<string>();
        MethodInfo? info = null;
        try { info = m.Method(m.ItemType, "VypisInfo"); } catch (MissingException) { return lines; }
        foreach (var item in items)
        {
            capture.Clear();
            try
            {
                var ret = Invoke(info, item, t => t == m.ItemType ? item : null);
                var text = capture.Text.Trim();
                lines.Add(text != "" ? text : ret as string ?? "");
            }
            catch { lines.Add(""); }
        }
        capture.Clear();
        return lines;
    }

    // Fills PridajBalik's parameters: the package itself, or its values when the function takes them one by one.
    static Func<Type, object?> FillFor(Model m, object item, Pkg p) => t =>
        t == m.ItemType ? item
        : t == typeof(string) ? p.Code
        : t == typeof(bool) ? p.Delivered
        : Model.IsNumber(t) ? Convert.ChangeType(p.Kg, t, CultureInfo.InvariantCulture)
        : null;

    static void Call(MethodInfo method, object? target, Func<Type, object?> fill)
    {
        result.Method     = Model.Signature(method);
        result.ReturnType = method.ReturnType == typeof(void) ? "void" : Model.TypeName(method.ReturnType);
        var ret = Invoke(method, target, fill);
        if (method.ReturnType != typeof(void))
            result.Returned = ret is IFormattable f ? f.ToString(null, CultureInfo.InvariantCulture) : ret?.ToString();
    }

    static object? Invoke(MethodInfo method, object? target, Func<Type, object?> fill)
    {
        var args = method.GetParameters().Select(p => fill(p.ParameterType)
                       ?? (p.HasDefaultValue ? p.DefaultValue : p.ParameterType.IsValueType ? Activator.CreateInstance(p.ParameterType) : null))
                       .ToArray();
        return method.Invoke(method.IsStatic ? null : target, args);
    }

    static void RecordError(Exception e)
    {
        while (e is TargetInvocationException or AggregateException && e.InnerException != null) e = e.InnerException!;
        var text = e.ToString();
        result.ConsoleCall = text.Contains("ReadKey") || text.Contains("Console.Clear") || text.Contains("ConsolePal.Clear");

        switch (e)
        {
            case MissingException:        result.Status = "missing";   result.Note = e.Message; break;
            case InputExhaustedException: result.Status = "exhausted"; result.Note = "Program čítal ďalšie príkazy aj po Exit (vstup sa minul)."; break;
            case OutputLimitException:    result.Status = "limit";     result.Note = "Program vypisoval donekonečna (zacyklenie)."; break;
            default:
                result.Status = "error";
                // the first line of the student's own code in the stack trace ("riadok 42")
                var line = text.Split('\n').Select(l => l.Trim())
                    .FirstOrDefault(l => l.StartsWith("at ") && l.Contains(":line ") && !l.Contains(" Probe."));
                result.Error = $"{e.GetType().Name}: {e.Message}"
                    + (line is null ? "" : $" (riadok {line[(line.LastIndexOf(":line ") + 6)..].Trim()})");
                break;
        }
    }

    static void Finish()
    {
        if (Interlocked.Exchange(ref finished, 1) == 1) return;
        result.Output = capture.Text;
        if (script != null) result.Segments = script.Segments(result.Output);
        var json = JsonSerializer.SerializeToUtf8Bytes(result);
        realOut.Write(json);
        realOut.WriteByte((byte)'\n');
        realOut.Flush();
    }
}


// ================= FINDING THE STUDENT'S CLASSES BY REFLECTION =================
sealed class Model
{
    public readonly Type ItemType;             // Balik
    public readonly Type? CustType;            // Zakaznik (B)
    readonly Type? libType;                    // Dodavka: missing only matters to the tests that need it
    public Type LibType => libType ?? throw new MissingException("Nenašla sa trieda Dodavka.");
    readonly List<Type> types;
    readonly MemberInfo? codeM, kgM, deliveredM, itemsM;
    readonly MemberInfo? recipM, nameM, cityM;  // B: Balik.Prijemca, and Meno/Mesto in Zakaznik (or in Balik)

    public Model(Assembly asm)
    {
        Type?[] all;
        try { all = asm.GetTypes(); } catch (ReflectionTypeLoadException e) { all = e.Types; }
        types = all.OfType<Type>().Where(t => !t.Name.Contains('<')).ToList();

        ItemType = types.FirstOrDefault(t => Names.IsItemClass(t.Name))
                ?? types.FirstOrDefault(t => Names.ItemRoles.Count(r => FindRole(t, r) != null) >= 2)
                ?? throw new MissingException("Nenašla sa trieda Balik.");
        codeM      = FindRole(ItemType, "Kod");
        kgM        = FindRole(ItemType, "HmotnostKg");
        deliveredM = FindRole(ItemType, "Doruceny");

        if (Settings.IsB)
        {
            // the customer class: by name, else the class of one of Balik's members, else one with a name and a city
            CustType = types.FirstOrDefault(t => t != ItemType && Names.IsCustomerClass(t.Name))
                    ?? DataMembers(ItemType).Select(TypeOf).FirstOrDefault(t => t != ItemType && types.Contains(t))
                    ?? types.FirstOrDefault(t => t != ItemType && FindRole(t, "Meno", byType: false) != null && FindRole(t, "Mesto", byType: false) != null);
            recipM = (CustType is null ? null : DataMembers(ItemType).FirstOrDefault(x => TypeOf(x) == CustType))
                  ?? DataMembers(ItemType).FirstOrDefault(x => Names.IsRole("Prijemca", x.Name));
            var home = CustType ?? ItemType;
            nameM = FindRole(home, "Meno", byType: false);
            cityM = FindRole(home, "Mesto", byType: false);
            // Zakaznik with two texts named differently: the first is the name, the second the city
            var texts = DataMembers(home).Where(x => TypeOf(x) == typeof(string)).ToList();
            if (CustType != null && texts.Count == 2 && nameM is null && cityM is null) (nameM, cityM) = (texts[0], texts[1]);
        }

        libType = types.FirstOrDefault(t => Names.IsLibClass(t.Name))
               ?? types.FirstOrDefault(t => t != ItemType && ItemsMember(t) != null)
               ?? types.FirstOrDefault(t => t.GetMethods(Names.All).Any(x => Names.Norm(x.Name) == Names.Norm(Names.Actual("PridajBalik"))));
        itemsM = libType is null ? null : ItemsMember(libType);
    }

    // ---------- members ----------
    static IEnumerable<MemberInfo> DataMembers(Type t) =>
        t.GetFields(Names.All).Where(f => !f.Name.Contains('<')).Cast<MemberInfo>()
         .Concat(t.GetProperties(Names.All).Where(p => p.GetIndexParameters().Length == 0));

    public static Type TypeOf(MemberInfo mi) => mi is FieldInfo f ? f.FieldType : ((PropertyInfo)mi).PropertyType;

    MemberInfo? FindRole(Type t, string role, bool byType = true)
    {
        var members = DataMembers(t).ToList();
        // the exact name first, then any name with the role's stem
        var byName  = members.Where(x => Names.IsRole(role, x.Name))
                             .OrderBy(x => Names.Norm(x.Name) == Names.Norm(role) ? 0 : 1).FirstOrDefault();
        if (byName != null || !byType) return byName;
        // fallback by type: the only text / number / yes-no member of the class
        Func<Type, bool> kind = role switch
        {
            "Kod"        => x => x == typeof(string),
            "HmotnostKg" => IsNumber,
            _            => x => x == typeof(bool),
        };
        var byKind = members.Where(x => kind(TypeOf(x))).ToList();
        return byKind.Count == 1 ? byKind[0] : null;
    }

    MemberInfo? ItemsMember(Type t) => DataMembers(t).FirstOrDefault(x =>
    {
        var mt = TypeOf(x);
        return mt == ItemType?.MakeArrayType() || (ItemType != null && typeof(IEnumerable<>).MakeGenericType(ItemType).IsAssignableFrom(mt));
    });

    static object? Get(MemberInfo mi, object? obj)
    {
        var target = IsStatic(mi) ? null : obj;
        return mi is FieldInfo f ? f.GetValue(target) : ((PropertyInfo)mi).GetValue(target);
    }

    static void Set(MemberInfo mi, object? obj, object? value)
    {
        var target = IsStatic(mi) ? null : obj;
        if (mi is FieldInfo f) { f.SetValue(target, value); return; }
        var p = (PropertyInfo)mi;
        var setter = p.GetSetMethod(true);
        if (setter != null) { setter.Invoke(target, [value]); return; }
        // get-only auto-property: write its hidden backing field
        p.DeclaringType!.GetField($"<{p.Name}>k__BackingField", Names.All)?.SetValue(target, value);
    }

    static bool IsStatic(MemberInfo mi) => mi is FieldInfo f ? f.IsStatic : ((PropertyInfo)mi).GetMethod?.IsStatic == true;

    public static bool IsNumber(Type t) =>
        t == typeof(int) || t == typeof(long) || t == typeof(short) || t == typeof(byte) || t == typeof(uint)
        || t == typeof(ulong) || t == typeof(ushort) || t == typeof(double) || t == typeof(float) || t == typeof(decimal);

    // Converts our value to whatever type the student chose (int / double / string / bool ...)
    static object? Convert2(object value, Type target)
    {
        if (target.IsInstanceOfType(value)) return value;
        if (value is bool b)
            return target == typeof(string) ? Match.State(b) : IsNumber(target) ? Convert.ChangeType(b ? 1 : 0, target) : null;
        if (target == typeof(string)) return Convert.ToString(value, CultureInfo.InvariantCulture);
        if (IsNumber(target)) return Convert.ChangeType(value, target, CultureInfo.InvariantCulture);
        return null;
    }

    // Creates an object with the first constructor that works: text parameters get the texts in
    // order, a number the weight, a yes/no the delivered flag, a Zakaznik the customer.
    static object? Construct(Type type, string[] texts, Pkg p, object? customer, Type? custType)
    {
        var ctors = type.GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                        .OrderBy(c => c.GetParameters().Length == 0 ? 0 : 1).ThenByDescending(c => c.GetParameters().Length);
        foreach (var c in ctors)
        {
            try
            {
                var ps   = c.GetParameters();
                var args = new object?[ps.Length];
                int text = 0;
                for (int i = 0; i < ps.Length; i++)
                {
                    var t = ps[i].ParameterType;
                    if (t == typeof(string))                args[i] = text < texts.Length ? texts[text++] : "";
                    else if (t == typeof(bool))             args[i] = p.Delivered;
                    else if (IsNumber(t))                   args[i] = Convert.ChangeType(p.Kg, t);
                    else if (custType != null && t == custType) args[i] = customer;
                }
                return c.Invoke(args);
            }
            catch (TargetInvocationException) { }
        }
        return type.IsValueType ? Activator.CreateInstance(type) : null;
    }

    // ---------- packages ----------
    public object NewItem(Pkg p)
    {
        object? customer = null;
        if (CustType != null)
        {
            customer = Construct(CustType, [p.Name, p.City], p, null, null)
                       ?? throw new MissingException("Objekt Zakaznik sa nedal vytvoriť.");
            foreach (var (mi, value) in new[] { (nameM, p.Name), (cityM, p.City) })
                if (mi != null && mi.ReflectedType == CustType) try { Set(mi, customer, value); } catch { }
        }

        var texts = Settings.IsB ? new[] { p.Code, p.Name, p.City } : [p.Code];
        var item  = Construct(ItemType, texts, p, customer, CustType) ?? throw new MissingException("Objekt Balik sa nedal vytvoriť.");

        // set the values directly too, whatever the constructor did with them
        var values = new List<(MemberInfo?, object?)> { (codeM, p.Code), (kgM, p.Kg), (deliveredM, p.Delivered) };
        if (recipM != null) values.Add((recipM, TypeOf(recipM) == CustType ? customer : TypeOf(recipM) == typeof(string) ? p.Name : null));
        if (CustType is null) { values.Add((nameM, p.Name)); values.Add((cityM, p.City)); }   // name and city kept in Balik itself
        foreach (var (mi, value) in values)
            if (mi != null && value != null && mi.ReflectedType == ItemType)
                try { Set(mi, item, Convert2(value, TypeOf(mi))); } catch { }
        return item;
    }

    public string? CodeOf(object item) => codeM is null ? null : Get(codeM, item)?.ToString();

    public bool? DeliveredOf(object item)
    {
        var v = deliveredM is null ? null : Get(deliveredM, item);
        return v switch
        {
            bool b   => b,
            string s => Names.Norm(s) is "doruceny" or "true" or "ano" or "dorucene" or "doruceno",
            null     => null,
            _        => Convert.ToDouble(v) != 0,
        };
    }

    // ---------- the delivery van ----------
    public object? NewLib()
    {
        if (LibType.IsAbstract && LibType.IsSealed) return null; // static class
        foreach (var c in LibType.GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                                 .OrderBy(c => c.GetParameters().Length))
        {
            try
            {
                return c.Invoke(c.GetParameters().Select(p =>
                    p.ParameterType == typeof(string) ? "Dodávka"
                    : IsNumber(p.ParameterType) ? Convert.ChangeType(10, p.ParameterType)
                    : p.ParameterType.IsAssignableFrom(typeof(List<>).MakeGenericType(ItemType)) ? Activator.CreateInstance(typeof(List<>).MakeGenericType(ItemType))
                    : p.ParameterType.IsArray ? Array.CreateInstance(ItemType, 10)
                    : null).ToArray());
            }
            catch (TargetInvocationException) { }
        }
        if (LibType.IsValueType) return Activator.CreateInstance(LibType);
        throw new MissingException("Objekt Dodavka sa nedal vytvoriť.");
    }

    public List<object>? Items(object? lib) =>
        itemsM is null ? null : (Get(itemsM, lib) as IEnumerable)?.Cast<object?>().OfType<object>().ToList() ?? [];

    public List<ItemState> States(object? lib) =>
        Items(lib)?.Select(x => new ItemState(CodeOf(x), DeliveredOf(x))).ToList() ?? [];

    // Puts the packages straight into the student's list, so the other tests don't depend on PridajBalik.
    // Falls back to PridajBalik only when the list can't be filled directly.
    public List<object> Seed(object? lib, Pkg[] data, ProbeResult r)
    {
        var items = data.Select(NewItem).ToList();
        if (itemsM != null)
        {
            var listType = typeof(List<>).MakeGenericType(ItemType);
            var current  = Get(itemsM, lib);
            if (current is IList { IsFixedSize: false } list)
            {
                list.Clear();
                foreach (var x in items) list.Add(x);
                r.Data["seed"] = "list";
                return items;
            }
            var mt = TypeOf(itemsM);
            if (current is null && mt.IsAssignableFrom(listType))
            {
                var fresh = (IList)Activator.CreateInstance(listType)!;
                foreach (var x in items) fresh.Add(x);
                Set(itemsM, lib, fresh);
                r.Data["seed"] = "list";
                return items;
            }
            if (mt.IsArray)
            {
                var arr = Array.CreateInstance(ItemType, items.Count);
                for (int i = 0; i < items.Count; i++) arr.SetValue(items[i], i);
                Set(itemsM, lib, arr);
                // a counter next to the array (pocet, count ...) must match
                foreach (var c in DataMembers(LibType).Where(x => TypeOf(x) == typeof(int)
                             && Names.Norm(x.Name) is var n && (n.Contains("pocet") || n.Contains("count"))))
                    Set(c, lib, items.Count);
                r.Data["seed"] = "array";
                return items;
            }
        }
        var add = Method(LibType, "PridajBalik");
        foreach (var x in items)
            add.Invoke(add.IsStatic ? null : lib, add.GetParameters().Select(p => p.ParameterType == ItemType ? x : null).ToArray());
        r.Data["seed"] = "PridajBalik";
        return items;
    }

    // ---------- functions ----------
    // By name, ignoring case and diacritics; prefers the expected class, then any class.
    public MethodInfo Method(Type preferred, string name)
    {
        var target = Names.Norm(Names.Actual(name));
        var pool = new[] { preferred }.Concat(types.Where(t => t != preferred))
            .SelectMany(t => t.GetMethods(Names.All | BindingFlags.DeclaredOnly))
            .Where(x => !x.IsSpecialName && !x.Name.Contains('<') && !x.IsAbstract)
            .ToList();
        return pool.FirstOrDefault(x => Names.Norm(x.Name) == target)
            ?? pool.FirstOrDefault(x => Names.Norm(x.Name).StartsWith(target) || (x.Name.Length >= 6 && target.StartsWith(Names.Norm(x.Name))))
            ?? throw new MissingException($"Nenašla sa funkcia {name}.");
    }

    public static string TypeName(Type t) =>
        t.IsGenericType ? $"{t.Name[..t.Name.IndexOf('`')]}<{string.Join(", ", t.GetGenericArguments().Select(TypeName))}>"
        : t == typeof(int) ? "int" : t == typeof(string) ? "string" : t == typeof(bool) ? "bool" : t == typeof(double) ? "double"
        : t == typeof(void) ? "void" : t.Name;

    public static string Signature(MethodInfo m) =>
        $"{TypeName(m.ReturnType)} {m.DeclaringType?.Name}.{m.Name}({string.Join(", ", m.GetParameters().Select(p => TypeName(p.ParameterType)))})";
}


// ================= CONSOLE REPLACEMENTS =================
// Collects everything the student's program prints. Stops an endless printing loop at 200 000 characters.
#pragma warning disable CS8765 // NewLine setter: nullability differs from TextWriter, harmless
sealed class Capture(Stream mirror) : TextWriter
{
    readonly StringBuilder sb = new();
    public override Encoding Encoding => Encoding.UTF8;
    public override string NewLine { get => "\n"; set { } }
    public string Text { get { lock (sb) return sb.ToString(); } }
    public int Length { get { lock (sb) return sb.Length; } }
    public void Clear() { lock (sb) sb.Clear(); }

    public override void Write(char value) => Append(value.ToString());
    public override void Write(string? value) { if (value != null) Append(value); }
    public override void Write(char[] buffer, int index, int count) => Append(new string(buffer, index, count));
    public override void WriteLine(string? value) => Append((value ?? "") + "\n");
    public override void WriteLine() => Append("\n");

    public void Append(string s)
    {
        lock (sb)
        {
            if (sb.Length > 200_000) throw new OutputLimitException();
            sb.Append(s);
        }
        try { var b = Encoding.UTF8.GetBytes(s); mirror.Write(b); mirror.Flush(); } catch { }
    }
}

// Types the test's input lines into the program, and echoes them into the output the way a
// console would show them. After the input runs out it answers null 3 times, then stops the
// program: one that ignores Exit would otherwise ask for commands forever.
sealed class Script(string[] inputs, Capture echo) : TextReader
{
    readonly Queue<string> lines = new(inputs);
    readonly List<(int Before, int After)> reads = [];
    int nulls;
    string? pending;   // rest of the current line for Console.Read()

    public override string? ReadLine()
    {
        if (pending != null) { var rest = pending.TrimEnd('\n'); pending = null; return rest; }
        return Next();
    }

    public override int Read()
    {
        if (pending == null) { var l = Next(); if (l == null) return -1; pending = l + "\n"; }
        var c = pending[0];
        pending = pending.Length > 1 ? pending[1..] : null;
        return c;
    }

    public override int Peek() => pending?[0] ?? (lines.Count > 0 ? (lines.Peek() + "\n")[0] : -1);

    string? Next()
    {
        if (lines.Count == 0)
        {
            if (++nulls > 3) throw new InputExhaustedException();
            return null;
        }
        var line   = lines.Dequeue();
        var before = echo.Length;
        echo.Append(line + "\n");
        reads.Add((before, echo.Length));
        return line;
    }

    // Output split at the typed lines: [0] before the first input, [i] after input i-1.
    public List<string> Segments(string text)
    {
        var result = new List<string>();
        int start = 0;
        foreach (var (before, after) in reads)
        {
            result.Add(text[Math.Min(start, text.Length)..Math.Min(before, text.Length)]);
            start = after;
        }
        result.Add(text[Math.Min(start, text.Length)..]);
        return result;
    }
}


// ================= SHARED TYPES =================
sealed class ProbeResult
{
    public string Status { get; set; } = "ok";   // ok | missing | error | exhausted | limit | timeout | crash
    public string? Note { get; set; }
    public string? Error { get; set; }
    public string? Method { get; set; }
    public string? ReturnType { get; set; }
    public string? Returned { get; set; }
    public bool ConsoleCall { get; set; }
    public bool Ended { get; set; }
    public string Output { get; set; } = "";
    public List<string>? Segments { get; set; }
    public List<string>? OwnLines { get; set; }
    public List<ItemState>? Items { get; set; }
    public Dictionary<string, string> Data { get; set; } = [];
}

record ItemState(string? Code, bool? Delivered);

class MissingException(string message) : Exception(message);
class InputExhaustedException() : Exception("input exhausted");
class OutputLimitException() : Exception("output limit");

// Names the assignment uses, plus a few obvious variants. Compared lower case, without diacritics.
static class Names
{
    public const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    // A member plays a role when its name contains one of these stems (lower case, no diacritics):
    // KodBaliku, Oznacenie -> Kod;  Hmotnost, Vaha, Kg -> HmotnostKg;  JeDoruceny -> Doruceny;
    // Zakaznik, Adresat -> Prijemca;  MenoPrijemcu -> Meno;  MestoZakaznika -> Mesto.
    // Names starting with "ne" (Nedoruceny) don't count: they mean the opposite.
    public static readonly Dictionary<string, string[]> Roles = new()
    {
        ["Kod"]        = ["kod", "code", "cislo", "oznac"],
        ["HmotnostKg"] = ["hmotn", "vaha", "kg", "kil", "weight", "tiaz"],
        ["Doruceny"]   = ["doruc", "deliver"],
        ["Prijemca"]   = ["prijemc", "zakaznik", "adresat", "customer", "recipient", "klient", "odberatel"],
        ["Meno"]       = ["meno", "name", "priezv"],
        ["Mesto"]      = ["mest", "city", "obec"],
    };
    public static readonly string[] ItemRoles = ["Kod", "HmotnostKg", "Doruceny"];

    public static bool IsItemClass(string name)     => Norm(name) is var n && new[] { "balik", "balicek", "zasielk", "package", "parcel" }.Any(n.StartsWith);
    public static bool IsCustomerClass(string name) => Norm(name) is var n && new[] { "zakaznik", "prijemc", "adresat", "klient", "customer", "recipient", "odberatel", "osoba" }.Any(n.StartsWith);
    public static bool IsLibClass(string name)      => Norm(name) is var n && new[] { "dodavk", "dodavka" }.Any(n.StartsWith);

    // The student's names for the assignment's functions, found by the grader ("VypisVsetky=Zobraz;...")
    public static readonly Dictionary<string, string> Aliases =
        (Environment.GetEnvironmentVariable("GRADER_ALIASES") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries)
            .Select(x => x.Split('=', 2)).Where(x => x.Length == 2).ToDictionary(x => x[0], x => x[1]);

    public static string Actual(string function) => Aliases.GetValueOrDefault(function, function);

    public static bool IsRole(string role, string name)
    {
        var n = Norm(name);
        if (n.StartsWith("ne") || !Roles[role].Any(n.Contains)) return false;
        // MenoPrijemcu / MestoZakaznika are the recipient's name or city, not the recipient
        if (role == "Prijemca" && (IsRole("Meno", name) || IsRole("Mesto", name))) return false;
        return true;
    }

    // "HmotnosťKg" -> "hmotnostkg"
    public static string Norm(string s) =>
        new string(s.Normalize(NormalizationForm.FormD)
            .Where(ch => CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark && char.IsLetterOrDigit(ch))
            .ToArray()).ToLowerInvariant();
}
