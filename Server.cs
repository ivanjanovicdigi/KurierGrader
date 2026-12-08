// =====================================================================
//  Server: after grading, serves report.html on http://localhost:5050 so the teacher can write
//  comments in it. Each save goes to comments/<Name>.json and immediately updates
//  feedback/<Name>.txt, results.csv and report.html. Only this computer can connect.
//  Stop with Ctrl+C.  "dotnet run -- --no-serve" skips it, "--no-browser" doesn't open the browser.
// =====================================================================

using System.Diagnostics;
using System.Net;
using System.Text;
using System.Text.Json;

static class Server
{
    record SaveRequest(string? Name, string? General, Dictionary<int, string>? Lines);

    public static void Run(List<StudentResult> results, bool openBrowser = true)
    {
        HttpListener? listener = null;
        string url = "";
        for (int port = Settings.ServePort; port < Settings.ServePort + 10 && listener is null; port++)
        {
            var l = new HttpListener();
            url = $"http://localhost:{port}/";
            l.Prefixes.Add(url);
            try { l.Start(); listener = l; } catch (HttpListenerException) { l.Close(); }
        }
        if (listener is null) { Console.WriteLine("Could not start the comment server; report.html stays read-only."); return; }

        Console.WriteLine();
        Console.WriteLine($"Report with comments: {url}   (Ctrl+C to stop)");
        if (openBrowser) try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }

        var byName = results.ToDictionary(r => r.Name);
        while (true)
        {
            var ctx = listener.GetContext();
            try { Handle(ctx, results, byName, url); }
            catch (Exception e) { Send(ctx, 500, "text/plain", e.Message); }
        }
    }

    static void Handle(HttpListenerContext ctx, List<StudentResult> results, Dictionary<string, StudentResult> byName, string url)
    {
        var req  = ctx.Request;
        var path = req.Url!.AbsolutePath;

        if (req.HttpMethod == "GET" && path is "/" or "/report.html")
        {
            Send(ctx, 200, "text/html; charset=utf-8", File.ReadAllText(Settings.ReportFile));
            return;
        }
        // the student's feedback as it is now (the page refreshes it after saving a comment)
        if (req.HttpMethod == "GET" && path == "/api/feedback")
        {
            if (req.QueryString["name"] is { } n && byName.TryGetValue(n, out var student))
                Send(ctx, 200, "text/plain; charset=utf-8", Report.Feedback(student));
            else
                Send(ctx, 404, "text/plain", "unknown student");
            return;
        }
        if (path != "/api/comments") { Send(ctx, 404, "text/plain", "not found"); return; }

        if (req.HttpMethod == "GET")
        {
            Send(ctx, 200, "application/json", JsonSerializer.Serialize(results.ToDictionary(r => r.Name, r => Comments.Load(r.Name)), Comments.Json));
            return;
        }
        if (req.HttpMethod != "POST") { Send(ctx, 405, "text/plain", "method not allowed"); return; }

        // only the report page itself may save, not some other website open in the browser
        var origin = req.Headers["Origin"];
        if (origin != null && origin.TrimEnd('/') + "/" != url) { Send(ctx, 403, "text/plain", "forbidden"); return; }
        if (req.ContentLength64 > 1_000_000) { Send(ctx, 413, "text/plain", "too large"); return; }

        using var reader = new StreamReader(req.InputStream, Encoding.UTF8);
        var body = JsonSerializer.Deserialize<SaveRequest>(reader.ReadToEnd(), Comments.Json);
        if (body?.Name is null || !byName.TryGetValue(body.Name, out var r)) { Send(ctx, 404, "text/plain", "unknown student"); return; }

        Comments.Save(r.Name, new TeacherComments { General = body.General ?? "", Lines = body.Lines ?? [] });
        Report.WriteFeedback(r);
        Report.WriteCsv(Settings.ResultsFile, results);
        Report.WriteHtml(Settings.ReportFile, results);
        Console.WriteLine($"  saved comments: {r.Name}");
        Send(ctx, 200, "application/json", "{\"ok\":true}");
    }

    static void Send(HttpListenerContext ctx, int status, string type, string body)
    {
        var bytes = Encoding.UTF8.GetBytes(body);
        ctx.Response.StatusCode  = status;
        ctx.Response.ContentType = type;
        ctx.Response.Headers["Cache-Control"] = "no-store";
        ctx.Response.ContentLength64 = bytes.Length;
        ctx.Response.OutputStream.Write(bytes);
        ctx.Response.Close();
    }
}
