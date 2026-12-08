# KurierGrader

Automatic grader for the **"Kuriér"** exam in Programming 1 (C#), variants **A** and **B**. Students paste their whole program as text into Google Classroom; the grader builds each paste, tests every rubric part on its own, scores it by the exam's rubric (100 %) and writes feedback in Slovak.

It works like [FilmotekaGrader](https://github.com/ivanjanovicdigi/FilmotekaGrader), with the Kuriér rubric and tests:

- **A**: same scope and weights as Filmotéka: `Balik`, `Dodavka`, 9 rubric parts.
- **B**: A plus the class `Zakaznik` (the recipient of each package) and the functions `VypisDoMesta(mesto)` and `VypisNajtazsi()`, 11 rubric parts.

The points are a **proposal for the teacher**, not a final mark.

For every student it produces, in `output-A/` or `output-B/`:

- **`results.csv`**: one row per student: points per rubric part, total, the sample run match, similarity, and what to review (opens in Excel).
- **`report.html`**: overview table plus a section per student with the grading **next to their code**, the student's **feedback ready to copy**, every check with its points and reason, the assignment's sample run as a diff, and every test's output. "riadok 30" in an error or a remark jumps to that line.
- **`feedback/<Name>.txt`**: Slovak feedback for the student, ready to paste into Classroom, including your comments.
- **`comments/<Name>.json`**: your comments, written from the report.
- **`solution/Submissions.sln`**: every student's code as its own console project, to open in Rider.
- **`logs/<Name>/`**: what every test run printed, and the build errors.

> **Student data never belongs in git.** `submissions/` and every `output-*/` folder are in `.gitignore`. `samples/` contains only made-up submissions.

---

## Setup

Requirements: [.NET 8 SDK](https://dotnet.microsoft.com/download) (check with `dotnet --version`).

```
cd KurierGrader
dotnet build
```

The Roslyn package (`Microsoft.CodeAnalysis.CSharp`) used to compile and read the students' code is restored automatically. `KurierGrader.csproj` contains a `DefaultItemExcludes` line, which must stay there: it stops the grader from compiling `submissions/`, `samples/`, `reference/` and the output folders as part of itself.

---

## Usage

1. Put each student's pasted code in the folder of their variant, one file per student, named after the student:
   `submissions/A/NovakJan.txt` or `submissions/B/NovakJan.txt` (`.cs` works too; a folder per student also works, all its `.cs`/`.txt` files are joined).
2. From the grader's folder (where `KurierGrader.csproj` is), run the variant you want to grade:

   ```
   dotnet run -- A
   dotnet run -- B
   ```

   Grading takes 2–4 seconds per student. Then the report opens in your browser at **http://localhost:5050**. Leave the terminal running while you work in the report, and press Ctrl+C when you're done. Grade A and B one after the other: each run has its own report and its own `output-A/` / `output-B/`.
3. Start with the **Na kontrolu** column, then go through the students. Adjust points in `results.csv` where you disagree.
4. To hand out the results, click **Kopírovať spätnú väzbu** next to a student's name and paste it into Classroom. **Kopírovať spätnú väzbu všetkých** copies everyone's feedback, separated by a line. A section without full points lists **every** check, with ✓ or ✗, its points and the reason, so the lines add up to the section's total. Each check is scored in quarter points.

**Late submissions:** if the file (or folder) name ends with `Late`, for example `NovakJanLate.txt` or `Novak Jan Late.txt`, the student gets **80 %** of the points they earned (`LateFactor` in `Settings.cs`). The total is rounded to two decimal places. The report, the console and the *Neskoro* column in `results.csv` show both totals. The feedback shows the name without `Late` and adds the line *Odovzdané po termíne: 80 % z dosiahnutých … %*.

Options: `--no-serve` only writes the files; `--no-browser` starts the server without opening the browser.
`dotnet run -- B D:\path\to\folder` grades another folder as variant B; its results go to `output-B-folder/`, so they never overwrite the results for `submissions/B`.

### Comments

In the report at http://localhost:5050:

- **Comment on a line:** click its line number in the code, type, then click *Uložiť* or press Ctrl+Enter. Click an existing comment to edit or delete it.
- **Note for the student:** type into *Poznámka pre študenta* above the rubric. It saves as you type.

Each save immediately updates `comments/<Name>.json`, the feedback shown on the page, `feedback/<Name>.txt` (under *Poznámky vyučujúceho*, with the commented line quoted), the *Poznámka vyučujúceho* column in `results.csv`, and `report.html`. The server accepts connections only from this computer. Opened directly as a file, `report.html` shows the comments but can't save new ones.

Re-running the grader regenerates `results.csv`, `report.html` and `feedback/` and puts your comments back in. Hand edits to those files are lost, so write your remarks as comments.

### Opening the code in Rider

Every run also writes `output-A/solution/Submissions.sln` (or `output-B/…`); the console prints its full path. It contains one .NET 8 console project per student, built the same way the grader compiled the code, with the same line numbers as the paste. So a student marked `OK` builds in Rider, and one marked `BUILD FAILED` shows the same errors. Every grader run rewrites these files, so **changes you make to students' code in Rider are overwritten**.

### Self-test

```
dotnet run -- selftest
```

grades the made-up submissions in `samples/A` and `samples/B` and compares each total with `samples/expected-A.txt` / `samples/expected-B.txt`. Run it after changing the rubric or the tests; it must end with `Self-test passed`. The samples cover:

| Sample | A | B | What it shows |
|---|---|---|---|
| `Vzor` | 100 | 100 | the model solution |
| `InyStylSpravne` | 100 | 100 | properties, constructors, `foreach`, `switch`, `$"…"` |
| `InePomenovanieVsetko` | 100 | | every class, property and function named differently |
| `Nekompiluje` | 0 | 0 | one compile error (the report still shows what it would get) |
| `Rozbite` | 0 | | an unfinished paste with a sentence before the code |
| `Napevno` | 74 | 76 | results written into functions and the `Load` command |
| `TypickeChyby` | 82.5 | 91.5 | typical mistakes, see the comment at the top of each file |
| `TypickeChybyLate` | 66 | 73.2 | the same code handed in late: 80 % of the points |
| `FormatVZoznamoch` | 90.5 | | `double` weight, lists printing their own format, no message for a missing package: each mistake costs once |
| `NovyObjektVMenu` | 98.5 | | `All`/`Load` call the function on `new Dodavka()` |
| `DorucitCitaVstup` | 99 | | `Dorucit()` without a parameter, reads the code itself |
| `BezExitTopLevel` | 99 | | top-level statements; `Exit` doesn't end the loop |
| `Rekurzia` | 32 | | a property that returns itself (stack overflow) |
| `PrazdneVetvy` | 17 | | a menu with empty branches, no `Dodavka` |
| `PrijemcaBezMena` | | 95 | `VypisInfo` prints the `Prijemca` object instead of its name and city |
| `BezZakaznika` | | 96.5 | no `Zakaznik` class; name and city are texts in `Balik` |

---

## How it grades

### 1. Building the paste

The paste is cleaned first (typographic quotes, non-breaking spaces, ``` fences, a sentence like "Tu je môj kód:" before or after the code); the report notes it. Then it's compiled in memory like a new .NET 8 Console App (implicit usings, top-level statements allowed).

**Code that doesn't compile scores 0.** The student's feedback then lists the compile errors with line numbers. For your information only, the grader still tests what it can (each function that doesn't compile is replaced by a stub), and *Na kontrolu* says what the student would otherwise have scored.

### 2. Testing each part on its own

Each test runs in a **separate process** with a 5-second limit, so a crash, an endless loop or `static` data can't affect another test.

- **Names never cost points.** Classes are recognised by name or by content (the package class by its properties, the van by its list of packages, the customer as the type of `Balik`'s recipient). Properties by stems: `KodBaliku`/`Oznacenie` = `Kod`, `Hmotnost`/`Vaha` = `HmotnostKg`, `JeDoruceny` = `Doruceny`, `Zakaznik`/`Adresat` = `Prijemca`, or by type when a class has only one text/number/bool. Functions by name, else by what they do: the function the `All`, `Pending`, `Load`, `Deliver`, `City` or `Max` branch of the menu calls, the van function that takes a `Balik`, the function `VypisVsetky` calls on each package. The report lists such names, e.g. `VypisVsetky = Zobraz`.
- The function tests put the packages **straight into the student's list**, so a broken `PridajBalik` doesn't fail `VypisVsetky` too.
- **A mistake costs points once.**
  - Package lines are compared both to the assignment and to the student's **own** `VypisInfo` output, so a wrong line format in `VypisInfo` is penalised only in `VypisInfo`.
  - A list function that prints the lines itself in its own format (e.g. `P1 4 True`) loses points for the format only in its check on the assignment's packages. Its check on other packages looks only at **which** packages it prints: a line with the package's values (code, kg and state; B: also surname and city) counts as that package's line.
  - A `Dorucit` that prints no message loses only that message's points. *Nič nezmení* still counts when the function works (it delivers P3), and *každá správa iba raz* only takes points off for a message that's repeated.
  - When there is no `Dorucit` at all, every `Dorucit` check is 0.
- Besides the assignment's packages (dataset **A**: P1 4 kg doručený, P2 12 kg, P3 7 kg; in B with Ján Kováč/Nitra, Eva Malá/Trnava, Igor Tóth/Nitra), tests use other packages (**X**: R4 15 kg doručený, R5 9 kg, R6 5 kg, R7 6 kg, recipients in Senec and Zvolen) and an all-delivered van (**W**: P1, R8 10 kg), so hard-coded answers fail. X starts with a delivered package that is also the heaviest, which catches `VypisNajtazsi` starting from `Baliky[0]`.
- Menu checks accept a command when its output looks right **or** its branch in the code calls the right function, so a function's own bugs are graded only in its own part. Two cases are the menu's own fault: the branch calls the function on a new, empty `new Dodavka()`, or the function works on its own and `Main` adds the packages, yet the menu shows a different result.
- **A correct declaration earns points on its own** (right class, return type and parameters; one thing off = half). **A menu branch that reacts to the right command earns at least 1 point (B: 0.5)**, even when it's empty. **Behaviour checks don't pay for doing nothing.**
- **A hardcoded result makes the whole section 0**, declaration points included: a function containing the assignment's data (codes P1, P2, P3, P9; B: Kováč, Tóth, Nitra, Trnava, Senec; the numbers 19 or 23), or a function showing the assignment's result for other packages (e.g. `ZostavajucaHmotnost` returning 19 for X, `VypisNajtazsi` printing P2 for X). In `Main`, only that command's check is affected. The student is flagged in *Na kontrolu* so you can confirm it.
- **Počiatočné údaje** are read from what `All` prints. A package the output never shows (e.g. because `All` itself is broken, which the menu part grades) counts when `Main`'s code has its code and kilograms (B: and its recipient).

### 3. Texts

The assignment says texts must match the sample run exactly. A printed line earns:

| Level | Example (expected `P1, 4 kg, doručený`) | Share |
|---|---|---|
| Exact | `P1, 4 kg, doručený` | 100 % |
| Near: only case, diacritics, spaces or punctuation differ | `P1 - 4 kg - dorucény` | 75 % |
| Content: right values, different wording | `Balík P1 (4 kg) je doručený` | 50 % |
| Partial: some values | `P1 4` | 25 % |

A message that's right but printed several times (e.g. "nenachádza" for every other package in the loop) counts as Content, and the separate "one message" check is lost. Change the shares in `Settings.cs`.

---

## The rubric

### Variant A (100 %)

| Part | Points | Checks |
|---|---|---|
| Triedy a vlastnosti | 10 | package class 1, van class separate from `Main` 1, `Kod: string` 2, `HmotnostKg`: a number (`int` or `double`) 2, `Doruceny: bool` 2, `Baliky: List<Balik>` in `Dodavka` 2 |
| `VypisInfo()` | 8 | declaration 2, delivered package line 3, undelivered package line 3 |
| `PridajBalik(balik)` | 7 | declaration 2, adds it 4, keeps earlier packages 1 |
| `VypisVsetky()` | 10 | declaration 2, assignment's packages 3, other packages (which ones, not the format) 2, calls `VypisInfo` 3 |
| `VypisNedorucene()` | 12 | declaration 2, shows undelivered 4, hides delivered 3, other packages (which ones, not the format) 2, all delivered → none 1 |
| `ZostavajucaHmotnost()` | 15 | declaration `int` 3, 19 for the assignment's packages 4, 20 and 0 for others 4, prints nothing 4 |
| `Dorucit(kod)` | 20 | declaration 2; undelivered: message 3 + delivers it 4; already delivered: message 3 + unchanged 1; missing: message 3 + nothing changes 1; no message repeated 3 |
| Počiatočné údaje v `Main` | 5 | `PridajBalik` called 3× 2, the three packages' data 3 |
| Menu v `Main` | 13 | repeats until Exit 4, `All` 1.5, `Pending` 1.5, `Load` 2, `Deliver` 2, `Exit` 1, unknown command (incl. `pending`) 1 |

### Variant B (100 %)

| Part | Points | Checks |
|---|---|---|
| Triedy a vlastnosti | 10 | package class 0.5, customer class 1, van class 0.5, `Kod` 1, `HmotnostKg` 1, `Doruceny` 1, `Prijemca: Zakaznik` in `Balik` 2, `Meno`, `Mesto: string` in `Zakaznik` 1, `Baliky: List<Balik>` 2 |
| `VypisInfo()` | 6 | declaration 1, delivered line 2.5, undelivered line 2.5 (with the recipient's name and city) |
| `PridajBalik(balik)` | 4 | declaration 1, adds it 2.5, keeps earlier 0.5 |
| `VypisVsetky()` | 6 | declaration 1, assignment's packages 2, other packages (which ones, not the format) 1, calls `VypisInfo` 2 |
| `VypisNedorucene()` | 8 | declaration 1, shows undelivered 3, hides delivered 2, other packages (which ones, not the format) 1.5, all delivered → none 0.5 |
| `ZostavajucaHmotnost()` | 10 | declaration 2, 19 for the assignment's packages 3, 20 and 0 for others 2.5, prints nothing 2.5 |
| `Dorucit(kod)` | 15 | declaration 1.5; undelivered: message 2 + delivers 3.5; already delivered: message 2 + unchanged 1; missing: message 2 + nothing changes 0.5; no message repeated 2.5 |
| `VypisDoMesta(mesto)` | 12 | declaration 2; Nitra: shows P3 3, hides P1 (delivered) and P2 (Trnava) 2; other packages (Senec: R5, R7; which ones, not the format) 2; Senec in the assignment's data: message 2; message only once and only when nothing was found 1 |
| `VypisNajtazsi()` | 12 | declaration 2; P2 for the assignment's data 3; R5 for other packages, not the heavier delivered R4 (which one, not the format) 3; all delivered: message 2; calls `VypisInfo` 1; prints only one package 1 |
| Počiatočné údaje v `Main` | 5 | `PridajBalik` called 3× 2, the packages' data with their recipients 3 (without the recipient: half) |
| Menu v `Main` | 12 | repeats until Exit 3, `All` 1, `Pending` 1, `Load` 1.5, `Deliver` 1.5, `City` 1.5, `Max` 1.5, `Exit` 0.5, unknown command (incl. `max`) 0.5 |

The header `Príkazy: …` and the prompt `Zadaj príkaz: ` are not graded. The prompts `Zadaj kód balíka: ` and `Zadaj mesto: ` are a quarter of the `Deliver` and `City` checks.

Every check is a short function in `Rubric.cs` (`b ? x : y` = points in B : points in A); the grader stops with an error when a part's checks don't add up to the part, or the parts to 100. The test runs and the expected sample runs are in `Settings.cs`, the test packages in `Probe.cs`.

---

## Na kontrolu (review by hand)

A student is flagged when the code doesn't compile (scored 0; shows what it would otherwise have scored), a test hung or crashed the whole process, the program calls `Console.ReadKey()`/`Console.Clear()`, a function returns text instead of printing it, a result looks hardcoded, or two submissions are very similar (≥ 60 % of 6-token sequences shared). The **Najpodobnejšie** column always shows the closest submission and the similarity to the model solution in `reference/`.

## Known limits

- The **no-AI / no-copying rules** can't be checked; similarity is only a hint.
- A paste that compiled in the student's Visual Studio only thanks to some other project setting would get 0 here. *Na kontrolu* shows the compile errors, so you can spot it.
- A function the menu never calls and whose name is unrecognisable is reported as missing, and so is a completely different design (e.g. packages in a `Dictionary`). Both need a manual look.
- Commands are compared case-sensitively, as in the sample run (`pending` / `max` must be unknown commands).
- In B, a student who keeps the recipient's name and city directly in `Balik` (no `Zakaznik` class) loses only the class points (3.5 %); the functions still work and are graded normally. That follows the rubric, where `Zakaznik` is part of *Triedy a vlastnosti*.
