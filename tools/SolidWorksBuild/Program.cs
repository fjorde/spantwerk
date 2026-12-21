// SolidWorksBuild <truss.vwp> <output folder> [drw | asmdrw]
// Builds the bolted model (sheet metal angles with a design table, M5 bolts, nuts, washers, mates) in SOLIDWORKS and checks it.
using SolidWorks.Interop.sldworks;
using VakwerkFBD.App;
using VakwerkFBD.Core.Design;
using VakwerkFBD.Core.IO;

if (args.Length < 2) { Console.WriteLine("usage: SolidWorksBuild <truss.vwp> <output folder> [drw]"); return 1; }
var t = VwpFile.Load(args[0]);
var cs = new ConnectionSettings { BoltDiameter = 5 };
var m = BoltedAssembly.Plan(t, new BoltSpec(), cs);
foreach (var p in m.Problems) Console.WriteLine("problem: " + p);
// a leg narrower than 2 x 1.2 d0 (or the washer) leaves too little material beside the hole: it can be modelled, but should not be made
var smal = new List<string>();
foreach (var naam in m.Members.Select(b => b.Profile).Distinct())
    if (VakwerkFBD.Core.Sterkte.Profielen.Zoek(naam) is { } pr && !Manufacture.FaceOk(pr, cs))
        smal.Add($"{naam} ({m.Members.Count(b => b.Profile == naam)}x): too narrow for M{cs.BoltDiameter} bolts (flat {Manufacture.BoltFace(pr):0.#} mm, needs {Manufacture.MinBoltFace(cs):0.#} mm = 2 x 1.2 d0)");
foreach (var s in smal) Console.WriteLine($"warning: {s}");
if (m.Problems.Count > 0 && m.Members.Count == 0) return 2;
Console.WriteLine($"{m.Members.Count} members, {m.Stacks.Count} bolts M{m.Bolt.D}x{m.Bolt.Length:0}, highest stack {m.Stacks.Max(s => s.Height):0.#} mm");

var sw = SolidWorksBuilder.Connect();
var sb = new SolidWorksBuilder(sw, t, m, args[1], t.Title, s => Console.WriteLine(DateTime.Now.ToString("HH:mm:ss ") + s));
if (args.Length > 3 && args[2] == "probetb") { sb.ProbeTitel(args[3]); return 0; }
if (args.Length > 2 && args[2] == "probe") { sb.ProbeBalloons(Path.Combine(args[1], VwpNaam(t.Title) + ".SLDDRW")); return 0; }
static string VwpNaam(string s) { foreach (var c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_'); return string.IsNullOrWhiteSpace(s) ? "Spant" : s.Trim(); }
var t0 = DateTime.Now;
sb.PartDrawings = !(args.Length > 2 && args[2] == "asmdrw");            // asmdrw: only the assembly drawing (quicker test)
try { sb.Build(drawings: args.Length > 2 && (args[2] == "drw" || args[2] == "asmdrw")); }
catch (InvalidOperationException ex) { Console.WriteLine("problem: " + ex.Message); return 4; }
Console.WriteLine($"built in {(DateTime.Now - t0).TotalSeconds:0} s: {sb.AssemblyPath}");

// checks: mate errors, under-defined components, every component at its planned place
var doc = (ModelDoc2)sw.ActiveDoc;
int n = 0, under = 0, bad = 0;
foreach (Component2 c in (object[])((AssemblyDoc)doc).GetComponents(true)) { n++; if (c.GetConstrainedStatus() != 3) under++; }
for (var f = (Feature)doc.FirstFeature(); f != null; f = (Feature)f.GetNextFeature())
    if (f.GetTypeName2() == "MateGroup")
        for (var sf = (Feature)f.GetFirstSubFeature(); sf != null; sf = (Feature)sf.GetNextSubFeature())
            if (sf.GetErrorCode2(out bool warn) != 0 || warn) bad++;
var v = sb.Verify();
Console.WriteLine($"components {n}, not fully defined {under}, mates with error/warning {bad} (builder: {sb.MateErrors})");
Console.WriteLine($"position check: max {v.mm:0.0000} mm, {v.deg:0.000} deg (worst {v.worst})");
foreach (var w in sb.Warnings) Console.WriteLine("warning: " + w);
foreach (var d in sb.DrawingPaths) Console.WriteLine("drawing: " + d);
return under == 0 && bad == 0 && sb.MateErrors == 0 && v.mm < 0.01 ? 0 : 3;