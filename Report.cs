// =====================================================================
//  Report: results.csv (Excel), report.html (teacher), feedback/<Name>.txt (student, Slovak)
//
//  report.html shows each student's grading next to their code. Opened through the local
//  server (Server.cs) it also takes comments: click a line number to comment on that line,
//  or write a note for the student above the rubric. Opened as a plain file it is read-only.
// =====================================================================

using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

static class Report
{
    static readonly CultureInfo Sk = CultureInfo.GetCultureInfo("sk-SK");
    static string N(double v) => v.ToString("0.##", Sk);
    static string E(string? s) => WebUtility.HtmlEncode(s ?? "");

    // ================= CSV =================
    // ";" and decimal commas, UTF-8 with BOM: opens correctly in Excel with Slovak settings.
    public static void WriteCsv(string path, List<StudentResult> results)
    {
        var sb = new StringBuilder();
        sb.AppendLine(string.Join(";", new[] { "Študent", "Kompilácia" }
            .Concat(Rubric.Parts.Select(p => $"{p.Name} ({N(p.Points)})"))
            .Concat(["Spolu (100)", "Neskoro", "Ukážka behu (riadky)", "Najpodobnejšie", "Podobnosť", "Podobnosť so vzorom",
                     "Na kontrolu", "Poznámka vyučujúceho"])));
        foreach (var r in results)
        {
            var c = Comments.Load(r.Name);
            var note = string.Join(" / ", c.General.Split('\n').Select(l => l.Trim()).Where(l => l != ""))
                     + (c.Lines.Count > 0 ? $" (+{c.Lines.Count} ku kódu)" : "");
            sb.AppendLine(string.Join(";", new[] { r.Name, r.Build.Status }
                .Concat(r.Parts.Select(p => N(r.Compiles ? p.Points : 0)))
                .Concat([N(r.Total), r.Late ? $"áno, {N(Settings.LateFactor * 100)} % z {N(r.Achieved)}" : "",
                         $"{r.Sample.Same}/{Match.Lines(Settings.SampleRun).Count}",
                         r.MostSimilar.Name, N(Math.Round(r.MostSimilar.Score * 100)) + " %",
                         r.ReferenceSimilarity is { } s ? N(Math.Round(s * 100)) + " %" : "",
                         string.Join(" | ", r.Review), note.Trim()])
                .Select(Cell)));
        }
        File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
    }

    static string Cell(string s) => s.Contains(';') || s.Contains('"') || s.Contains('\n') ? $"\"{s.Replace("\"", "\"\"")}\"" : s;


    // ================= FEEDBACK FOR THE STUDENT =================
    public static void WriteFeedback(StudentResult r)
    {
        Directory.CreateDirectory(Settings.FeedbackDir);
        File.WriteAllText(Path.Combine(Settings.FeedbackDir, Paths.Safe(r.Name) + ".txt"), Feedback(r), new UTF8Encoding(true));
    }

    public static string Feedback(StudentResult r)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Skúška {Settings.ExamName} – spätná väzba");
        sb.AppendLine(Settings.WithoutLate(r.Name));
        sb.AppendLine($"Návrh hodnotenia: {N(r.Total)} / 100 %");
        if (r.Late)
            sb.AppendLine($"Odovzdané po termíne: {N(Settings.LateFactor * 100)} % z dosiahnutých {N(r.Achieved)} %.");
        sb.AppendLine();
        if (!r.Compiles)
        {
            sb.AppendLine("Kód sa nedá skompilovať, preto je hodnotenie 0 %. Chyby kompilácie:");
            foreach (var e in r.Build.Errors.Take(8)) sb.AppendLine($"   • {e}");
            sb.AppendLine();
            foreach (var p in r.Parts) sb.AppendLine($"✗ {p.Part.Name}: 0 / {N(p.Part.Points)}");
            sb.AppendLine();
        }
        else
        {
            foreach (var p in r.Parts)
            {
                bool full = p.Points >= p.Part.Points - 0.001;
                sb.AppendLine($"{(full ? "✓" : "✗")} {p.Part.Name}: {N(p.Points)} / {N(p.Part.Points)}");
                if (p.Hardcoded != null) { sb.AppendLine($"   • {p.Hardcoded}"); continue; }
                if (full) continue;
                // every check with its points, so the lines add up to the section's total;
                // a remark that repeats the previous check's remark is written once
                string? previous = null;
                foreach (var c in p.Criteria)
                {
                    bool ok = c.Points >= c.Criterion.Points - 0.001;
                    var remark = c.Eval.Feedback != null && c.Eval.Feedback != previous ? $": {c.Eval.Feedback}" : "";
                    sb.AppendLine($"   {(ok ? "✓" : "✗")} {c.Criterion.Label} ({N(c.Points)}/{N(c.Criterion.Points)}){remark}");
                    previous = c.Eval.Feedback ?? previous;
                }
            }
            sb.AppendLine();
        }

        var comments = Comments.Load(r.Name);
        if (!comments.IsEmpty)
        {
            sb.AppendLine("Poznámky vyučujúceho:");
            if (comments.General != "") sb.AppendLine(comments.General);
            var code = CodeLines(r.RawCode);
            foreach (var (n, text) in comments.Lines.OrderBy(kv => kv.Key))
            {
                var line = n <= code.Length ? code[n - 1].Trim() : "";
                if (line.Length > 60) line = line[..60] + "…";
                sb.AppendLine($"   • riadok {n}{(line == "" ? "" : $" „{line}“")}: {text}");
            }
            sb.AppendLine();
        }
        sb.AppendLine("Návrh vznikol automatickým testovaním podľa rubriky. Konečné hodnotenie určuje vyučujúci.");
        return sb.ToString();
    }

    static string[] CodeLines(string code) => code.Replace("\r", "").Split('\n');


    // ================= HTML REPORT =================
    public static void WriteHtml(string path, List<StudentResult> results)
    {
        var h = new StringBuilder();
        int sampleLines = Match.Lines(Settings.SampleRun).Count;
        var comments = results.ToDictionary(r => r.Name, r => Comments.Load(r.Name));

        h.Append(Head.Replace("EXAM", Settings.ExamName));
        h.Append("""
            <h1 id="top">EXAM – návrh hodnotenia</h1>
            <p class="muted">Body sú návrh podľa rubriky; skontroluj najmä stĺpec „Na kontrolu“. Klikni na meno pre detail s kódom.</p>
            <p class="mode" id="mode"></p>
            <p><button type="button" class="copy" data-copy="all">Kopírovať spätnú väzbu všetkých</button>
               <span class="x">Spätná väzba každého študenta je aj pri jeho mene nižšie.</span></p>
            <div class="wrap"><table><thead><tr><th>Študent</th><th>Kompilácia</th>
            """.Replace("EXAM", Settings.ExamName));
        foreach (var p in Rubric.Parts) h.Append($"<th class=\"num\">{E(p.Name)}<div class=\"x\">{N(p.Points)}</div></th>");
        h.Append("<th class=\"num\">Spolu</th><th class=\"num\">Ukážka</th><th>Najpodobnejšie</th><th>Na kontrolu</th><th>Poznámky</th></tr></thead><tbody>");

        foreach (var r in results)
        {
            h.Append($"<tr><td><a href=\"#s-{Id(r.Name)}\">{E(r.Name)}</a></td><td class=\"{BuildCss(r)}\">{E(r.Build.Status)}</td>");
            foreach (var p in r.Parts)
                h.Append(r.Compiles ? $"<td class=\"num {Css(p.Points, p.Part.Points)}\">{N(p.Points)}</td>" : "<td class=\"num zero\">0</td>");
            h.Append($"<td class=\"num\"><b>{N(r.Total)}</b>{(r.Late ? $"<div class=\"x\">neskoro, z {N(r.Achieved)}</div>" : "")}</td>" +
                     $"<td class=\"num\">{r.Sample.Same}/{sampleLines}</td>");
            h.Append($"<td class=\"{(r.MostSimilar.Score >= Settings.SimilarityWarning ? "some" : "")}\">{E(r.MostSimilar.Name)} {N(Math.Round(r.MostSimilar.Score * 100))} %" +
                     (r.ReferenceSimilarity is { } rs ? $"<div class=\"x\">vzor {N(Math.Round(rs * 100))} %</div>" : "") + "</td>");
            h.Append($"<td>{(r.Review.Count == 0 ? "" : $"<span class=\"x\">{E(string.Join(" · ", r.Review))}</span>")}</td>");
            var c = comments[r.Name];
            h.Append($"<td class=\"x\">{(c.IsEmpty ? "" : (c.General != "" ? "poznámka" : "") + (c.General != "" && c.Lines.Count > 0 ? " + " : "") + (c.Lines.Count > 0 ? $"{c.Lines.Count}× ku kódu" : ""))}</td></tr>");
        }
        h.Append("</tbody></table></div>");

        for (int i = 0; i < results.Count; i++)
            StudentSection(h, results[i], i > 0 ? results[i - 1] : null, i + 1 < results.Count ? results[i + 1] : null, sampleLines);

        // the comments as they were when the page was generated; the server sends the current ones
        h.Append($"<script type=\"application/json\" id=\"comments-data\">{JsonSerializer.Serialize(comments, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase })}</script>");
        h.Append(Script);
        h.Append($"<p class=\"x\">Vygenerované {DateTime.Now:yyyy-MM-dd HH:mm}</p></body></html>");
        File.WriteAllText(path, h.ToString(), new UTF8Encoding(false));
    }

    static void StudentSection(StringBuilder h, StudentResult r, StudentResult? prev, StudentResult? next, int sampleLines)
    {
        var id = Id(r.Name);
        // "riadok 31" in errors and feedback jumps to that line of the code
        string Lines(string? text) => Regex.Replace(E(text), @"riadok (\d+)", m => $"<a class=\"lref\" href=\"#c-{id}-{m.Groups[1].Value}\">{m.Value}</a>");

        h.Append($"<section class=\"student\" id=\"s-{id}\" data-student=\"{E(r.Name)}\"><div class=\"sh\"><h2>{E(r.Name)} – {N(r.Total)} %" +
                 (r.Compiles ? "" : " <span class=\"x\">(kód sa nedá skompilovať)</span>") +
                 (r.Late ? $" <span class=\"x\">({E(r.LateNote)})</span>" : "") + "</h2><div class=\"acts\">" +
                 $"<button type=\"button\" class=\"copy\" data-copy=\"fb-{id}\">Kopírovať spätnú väzbu</button><nav class=\"x\">" +
                 (prev is null ? "" : $"<a href=\"#s-{Id(prev.Name)}\">← {E(prev.Name)}</a> · ") + "<a href=\"#top\">prehľad</a>" +
                 (next is null ? "" : $" · <a href=\"#s-{Id(next.Name)}\">{E(next.Name)} →</a>") + "</nav></div></div>");
        h.Append("<div class=\"cols\"><div class=\"left\">");

        if (r.Review.Count > 0) h.Append("<ul class=\"flags\">" + string.Concat(r.Review.Select(x => $"<li>{Lines(x)}</li>")) + "</ul>");
        if (r.Notes.Count > 0) h.Append($"<p class=\"x\">{E(string.Join(" ", r.Notes))}</p>");

        h.Append("<div class=\"general\"><label>Poznámka pre študenta <span class=\"x\">(pridá sa do spätnej väzby)</span> <span class=\"status x\"></span></label>" +
                 "<textarea class=\"gc\" rows=\"2\" placeholder=\"Napr. Pekne riešené menu, pozor na = a == v podmienke.\"></textarea></div>");

        // exactly what the student gets: points for each section, remarks and the teacher's comments
        h.Append("<details class=\"fb\" open><summary>Spätná väzba pre študenta <span class=\"x\">– body za každú časť, poznámky a tvoje komentáre; " +
                 $"tlačidlo „Kopírovať spätnú väzbu“ hore</span></summary><pre class=\"fbtext\" id=\"fb-{id}\">{E(Feedback(r))}</pre></details>");

        if (r.Build.Errors.Count > 0)
            h.Append($"<details open><summary>Chyby kompilácie ({r.Build.Errors.Count})</summary><pre>{Lines(string.Join("\n", r.Build.Errors))}</pre></details>");

        // rubric breakdown
        if (!r.Compiles)
            h.Append(r.Build.Dll is null
                ? "<p class=\"x\">Nič sa nedalo spustiť; body nižšie sú iba za štruktúru kódu a nezapočítavajú sa.</p>"
                : $"<p class=\"x\">Body nižšie sa nezapočítavajú (spolu by boli {N(r.WouldBe)} %). Funkcie, ktoré nekompilujú, boli pri testoch vynechané.</p>");
        h.Append("<div class=\"wrap\"><table><thead><tr><th>Časť</th><th>Kontrola</th><th class=\"num\">Body</th><th>Spätná väzba</th></tr></thead><tbody>");
        foreach (var p in r.Parts)
        {
            h.Append($"<tr><th colspan=\"2\">{E(p.Part.Name)}</th><th class=\"num {Css(p.Points, p.Part.Points)}\">{N(p.Points)} / {N(p.Part.Points)}</th>" +
                     $"<th class=\"zero-reason\">{E(p.Hardcoded)}</th></tr>");
            // a hardcoded section: the checks are shown greyed, for information only
            foreach (var c in p.Criteria)
                h.Append($"<tr{(p.Hardcoded != null ? " class=\"struck\"" : "")}><td class=\"x\">{c.Criterion.Id}</td><td>{E(c.Criterion.Label)}</td>" +
                         $"<td class=\"num {Css(c.Points, c.Criterion.Points)}\">{N(Math.Round(c.Points, 2))} / {N(c.Criterion.Points)}</td><td>{Lines(c.Eval.Feedback)}</td></tr>");
        }
        h.Append("</tbody></table></div>");

        // sample run
        h.Append($"<details><summary>Ukážka behu zo zadania: {r.Sample.Same}/{sampleLines} riadkov presne</summary>" +
                 "<p class=\"x\">Žltá = riadok zo zadania, ktorý chýba alebo sa líši; červená = čo program vypísal namiesto neho. Napísaný vstup je vložený za výzvy.</p><pre class=\"diff\">");
        foreach (var (kind, line) in r.Sample.Diff)
            h.Append(kind switch
            {
                '+' => $"<span class=\"add\">+ {E(line)}</span>",
                '-' => $"<span class=\"del\">− {E(line)}</span>",
                _   => $"<span>  {E(line)}</span>",
            });
        h.Append("</pre></details>");

        // every test run
        h.Append("<details><summary>Jednotlivé testy</summary>");
        foreach (var (key, input) in Settings.Probes)
        {
            if (!r.Probes.TryGetValue(key, out var p)) continue;
            var extra = string.Join("  ", new[] { p.Method is null ? null : $"funkcia: {p.Method}",
                                                 p.Returned is null ? null : $"vrátila: {p.Returned}",
                                                 p.Note, p.Error }.Where(x => x != null));
            h.Append($"<h3>{E(key)} <span class=\"x\">{E(string.Join(" · ", input.Skip(1)))} → {E(p.Status)}</span></h3>" +
                     (extra == "" ? "" : $"<div class=\"x\">{Lines(extra)}</div>") +
                     $"<pre>{E(Cut(p.Output))}</pre>");
        }
        h.Append("</details></div>");

        // the code, line by line; the line numbers take comments
        h.Append("<div class=\"right\"><div class=\"codehead\"><b>Odovzdaný kód</b> <span class=\"x hint\"></span> <span class=\"status x\"></span></div><div class=\"code\">");
        var code = CodeLines(r.RawCode);
        for (int i = 0; i < code.Length; i++)
            h.Append($"<div class=\"ln\" id=\"c-{id}-{i + 1}\" data-line=\"{i + 1}\"><span class=\"no\">{i + 1}</span><span class=\"tx\">{E(code[i])}</span></div>");
        h.Append("</div></div></div></section>");
    }

    static string Css(double got, double max) => got >= max - 0.001 ? "full" : got <= 0.001 ? "zero" : "some";
    static string BuildCss(StudentResult r) => r.Build.Status == "OK" ? "full" : r.Build.Dll != null ? "some" : "zero";
    static string Id(string name) => string.Concat(name.Where(char.IsLetterOrDigit));
    static string Cut(string s) => s.Length <= 6000 ? s : s[..6000] + "\n… (skrátené, celé v priečinku logs)";


    // ================= PAGE STYLE =================
    const string Head = """
        <!DOCTYPE html>
        <html lang="sk"><head><meta charset="utf-8">
        <meta name="viewport" content="width=device-width, initial-scale=1">
        <title>EXAM – hodnotenie</title>
        <style>
        :root { --bg:#fff; --fg:#1d1d1f; --muted:#6e6e73; --line:#d2d2d7; --head:#f5f5f7; --code:#fafafa; --accent:#0a66c2;
                --pass:#dcf5e3; --pass-fg:#13652b; --fail:#fde2df; --fail-fg:#a3221a; --warn:#fff2cc; --warn-fg:#7a5000; color-scheme:light; }
        @media (prefers-color-scheme: dark) {
          :root { --bg:#1c1c1e; --fg:#f2f2f7; --muted:#a1a1a6; --line:#3a3a3c; --head:#2c2c2e; --code:#111; --accent:#6cb6ff;
                  --pass:#173d22; --pass-fg:#86e3a0; --fail:#4a1c19; --fail-fg:#ff9b92; --warn:#463712; --warn-fg:#ffd36b; color-scheme:dark; } }
        body { margin:0; padding:16px; font:14px/1.45 system-ui, -apple-system, "Segoe UI", sans-serif; background:var(--bg); color:var(--fg); }
        h1 { font-size:20px; margin:0 0 4px; } h2 { font-size:17px; margin:0; } h3 { font-size:14px; margin:14px 0 4px; }
        .muted, .x { color:var(--muted); } .x { font-size:12px; }
        .mode { margin:4px 0 12px; padding:6px 10px; border-radius:6px; background:var(--head); font-size:13px; }
        .wrap { overflow:auto; border:1px solid var(--line); border-radius:6px; }
        table { border-collapse:separate; border-spacing:0; width:100%; }
        th, td { border-bottom:1px solid var(--line); padding:5px 8px; text-align:left; vertical-align:top; }
        thead th { position:sticky; top:0; background:var(--head); font-weight:600; font-size:12px; }
        td.num, th.num { text-align:right; white-space:nowrap; }
        .full { background:var(--pass); color:var(--pass-fg); } .zero { background:var(--fail); color:var(--fail-fg); } .some { background:var(--warn); color:var(--warn-fg); }
        .student { border:1px solid var(--line); border-radius:8px; padding:12px 14px; margin:20px 0; scroll-margin-top:8px; }
        .sh { display:flex; justify-content:space-between; align-items:baseline; gap:12px; flex-wrap:wrap; margin-bottom:8px; }
        .cols { display:grid; grid-template-columns:minmax(0, 1fr) minmax(0, 1fr); gap:16px; align-items:start; }
        .right { position:sticky; top:8px; }
        .codehead { margin-bottom:4px; }
        .code { position:relative; max-height:calc(100vh - 56px); overflow:auto; border:1px solid var(--line); border-radius:6px;
                background:var(--code); font:12px/1.5 ui-monospace, Consolas, monospace; }
        .ln { display:flex; }
        .ln .no { flex:0 0 3.4em; box-sizing:border-box; text-align:right; padding-right:8px; color:var(--muted); user-select:none; border-right:1px solid var(--line); }
        .ln .tx { flex:1; min-width:0; padding-left:8px; white-space:pre-wrap; word-break:break-word; tab-size:4; }
        .editable .ln .no { cursor:pointer; } .editable .ln .no:hover { background:var(--head); color:var(--fg); }
        .ln.has-comment .no { background:var(--warn); color:var(--warn-fg); font-weight:600; }
        .ln.flash { background:var(--warn); }
        .lc { margin:2px 8px 4px 3.8em; padding:4px 8px; border-left:3px solid var(--warn-fg); background:var(--warn); color:var(--warn-fg);
              border-radius:4px; font:13px/1.4 system-ui, sans-serif; white-space:pre-wrap; }
        .editable .lc { cursor:pointer; }
        .editor { margin:2px 8px 6px 3.8em; font:13px/1.4 system-ui, sans-serif; }
        textarea { width:100%; box-sizing:border-box; font:13px/1.4 system-ui, sans-serif; padding:6px; border:1px solid var(--line);
                   border-radius:4px; background:var(--bg); color:var(--fg); resize:vertical; }
        textarea[readonly] { background:var(--head); }
        .editor button { margin:4px 4px 0 0; font:inherit; font-size:12px; padding:3px 10px; border:1px solid var(--line); border-radius:4px;
                         background:var(--head); color:var(--fg); cursor:pointer; }
        .editor button.primary { background:var(--accent); border-color:var(--accent); color:#fff; }
        .general { margin:8px 0 10px; } .general label { display:block; font-weight:600; margin-bottom:3px; }
        summary { cursor:pointer; font-weight:600; padding:4px 0; }
        pre { white-space:pre-wrap; word-break:break-word; margin:4px 0; padding:8px; background:var(--code); border:1px solid var(--line);
              border-radius:4px; font:12px/1.4 ui-monospace, Consolas, monospace; max-height:420px; overflow:auto; }
        .diff span { display:block; } .diff .add { background:var(--fail); color:var(--fail-fg); } .diff .del { background:var(--warn); color:var(--warn-fg); }
        ul.flags { margin:0 0 6px; padding-left:20px; color:var(--warn-fg); }
        a { color:inherit; } a.lref { color:var(--accent); }
        .acts { display:flex; gap:12px; align-items:baseline; flex-wrap:wrap; }
        button.copy { font:inherit; font-size:12px; padding:3px 10px; border:1px solid var(--accent); border-radius:4px;
                      background:var(--accent); color:#fff; cursor:pointer; }
        .fb summary .x { font-weight:400; }
        pre.fbtext { max-height:360px; font:12.5px/1.45 ui-monospace, Consolas, monospace; }
        tr.struck td { opacity:.45; }
        th.zero-reason { font-weight:400; color:var(--fail-fg); }
        @media (max-width: 1100px) { .cols { grid-template-columns:1fr; } .right { position:static; } .code { max-height:70vh; } }
        </style></head><body>
        """;


    // ================= COMMENTS IN THE PAGE =================
    const string Script = """
        <script>
        const editable = location.protocol === 'http:' || location.protocol === 'https:';
        let data = JSON.parse(document.getElementById('comments-data').textContent || '{}');
        document.body.classList.toggle('editable', editable);
        document.getElementById('mode').textContent = editable
          ? 'Komentáre: klikni na číslo riadku v kóde, alebo píš do poľa „Poznámka pre študenta“. Ukladá sa automaticky a pridá sa do spätnej väzby (priečinok feedback).'
          : 'Iba na čítanie. Komentáre môžeš písať, keď spustíš „dotnet run“ a otvoríš adresu, ktorú vypíše (http://localhost:5050).';

        function entry(name) { return data[name] ??= { general: '', lines: {} }; }

        function button(text, cls) { const b = document.createElement('button'); b.type = 'button'; b.textContent = text; if (cls) b.className = cls; return b; }

        function renderLines(sec) {
          const c = entry(sec.dataset.student);
          sec.querySelectorAll('.lc').forEach(e => e.remove());
          sec.querySelectorAll('.ln').forEach(ln => {
            const text = c.lines[ln.dataset.line];
            ln.classList.toggle('has-comment', !!text);
            if (!text) return;
            const box = document.createElement('div');
            box.className = 'lc';
            box.textContent = text;
            if (editable) { box.title = 'Klikni pre úpravu'; box.addEventListener('click', () => openEditor(sec, ln)); }
            ln.after(box);
          });
        }

        function openEditor(sec, ln) {
          document.querySelectorAll('.editor').forEach(e => e.remove());
          const c = entry(sec.dataset.student), n = ln.dataset.line;
          const ed = document.createElement('div');
          ed.className = 'editor';
          const ta = document.createElement('textarea');
          ta.rows = 3;
          ta.value = c.lines[n] || '';
          ta.placeholder = 'Komentár k riadku ' + n + '  (Ctrl+Enter uloží, Esc zruší)';
          const save = button('Uložiť', 'primary'), cancel = button('Zrušiť'), del = button('Zmazať');
          save.onclick = () => { const t = ta.value.trim(); if (t) c.lines[n] = t; else delete c.lines[n]; ed.remove(); renderLines(sec); store(sec); };
          del.onclick = () => { delete c.lines[n]; ed.remove(); renderLines(sec); store(sec); };
          cancel.onclick = () => ed.remove();
          ta.addEventListener('keydown', e => {
            if (e.key === 'Enter' && (e.ctrlKey || e.metaKey)) save.click();
            if (e.key === 'Escape') cancel.click();
          });
          ed.append(ta, save, cancel);
          if (c.lines[n]) ed.append(del);
          const next = ln.nextElementSibling;
          (next && next.classList.contains('lc') ? next : ln).after(ed);
          ta.focus();
        }

        async function store(sec) {
          const name = sec.dataset.student, status = sec.querySelectorAll('.status');
          const show = t => status.forEach(s => s.textContent = t);
          show('Ukladám…');
          try {
            const r = await fetch('api/comments', { method: 'POST', headers: { 'Content-Type': 'application/json' },
                                                    body: JSON.stringify({ name, ...entry(name) }) });
            if (!r.ok) throw new Error('HTTP ' + r.status);
            show('Uložené ' + new Date().toLocaleTimeString('sk-SK'));
            // the student's feedback now includes the comment
            const f = await fetch('api/feedback?name=' + encodeURIComponent(name));
            if (f.ok) sec.querySelector('pre.fbtext').textContent = await f.text();
          } catch (e) {
            show('NEULOŽENÉ – beží ešte dotnet run? (' + e.message + ')');
          }
        }

        // copy one student's feedback, or everyone's separated by a line
        async function copyText(text) {
          try { await navigator.clipboard.writeText(text); return true; }
          catch {
            const ta = document.createElement('textarea');
            ta.value = text; ta.style.position = 'fixed'; ta.style.opacity = '0';
            document.body.append(ta); ta.select();
            const ok = document.execCommand('copy');
            ta.remove();
            return ok;
          }
        }
        document.addEventListener('click', async e => {
          const b = e.target.closest('button.copy');
          if (!b) return;
          const text = b.dataset.copy === 'all'
            ? [...document.querySelectorAll('pre.fbtext')].map(p => p.textContent.trim()).join('\n\n' + '='.repeat(60) + '\n\n')
            : document.getElementById(b.dataset.copy).textContent.trim();
          const label = b.textContent;
          b.textContent = (await copyText(text)) ? 'Skopírované ✓' : 'Nepodarilo sa skopírovať';
          setTimeout(() => b.textContent = label, 1500);
        });

        // "riadok 31" links: scroll only the code panel, not the page, and flash the line
        document.addEventListener('click', e => {
          const a = e.target.closest('a.lref');
          if (!a) return;
          const line = document.getElementById(a.getAttribute('href').slice(1));
          if (!line) return;
          e.preventDefault();
          const box = line.closest('.code');
          box.scrollTop = line.offsetTop - box.clientHeight / 3;
          line.classList.add('flash');
          setTimeout(() => line.classList.remove('flash'), 1500);
        });

        (async function init() {
          if (editable) { try { data = await (await fetch('api/comments')).json(); } catch { } }
          document.querySelectorAll('section.student').forEach(sec => {
            const c = entry(sec.dataset.student), ta = sec.querySelector('.gc');
            ta.value = c.general || '';
            ta.readOnly = !editable;
            sec.querySelector('.hint').textContent = editable ? '· klikni na číslo riadku pre komentár' : '';
            if (editable) {
              let timer;
              ta.addEventListener('input', () => { c.general = ta.value; clearTimeout(timer); timer = setTimeout(() => store(sec), 700); });
              sec.querySelectorAll('.ln .no').forEach(no => no.addEventListener('click', () => openEditor(sec, no.parentElement)));
            }
            renderLines(sec);
          });
        })();
        </script>
        """;
}
