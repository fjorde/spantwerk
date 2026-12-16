"""Maakt referentie-uitkomsten (golden files) met de Python-versie van VakwerkFBD, voor de C#-tests.
Draai vanuit de map van de Python-versie:  python ../VakwerkFBD_CSharp/tools/maak_referentie.py
Schrijft tests/VakwerkFBD.Core.Tests/Referentie/*.json"""
import itertools
import json
import os
import sys

HIER = os.path.dirname(os.path.abspath(__file__))
PY = os.environ.get("VAKWERK_PY", os.path.join(HIER, "..", "..", "VakwerkFBD_v3.2"))
sys.path.insert(0, os.path.join(PY, "tests"))
sys.path.insert(0, os.path.join(PY, "src"))
import matplotlib  # noqa: E402
matplotlib.use("Agg")
from _fake_tk import load_gui  # noqa: E402
g = load_gui()
P = g.projecten
UIT = os.path.join(HIER, "..", "tests", "VakwerkFBD.Core.Tests", "Referentie")
os.makedirs(UIT, exist_ok=True)


def sjabloon_params(e):
    """Dezelfde keuze als project_sjabloon: eerste combinatie die aan de geometrie-eisen voldoet."""
    f = g.project_families(e, 2)[0]
    ruimte = dict(f["ruimte"])
    kand = [{k: v[len(v) // 2] for k, v in ruimte.items()}]
    kand += [dict(zip(ruimte, c)) for c in itertools.product(*ruimte.values())]
    for p in kand:
        try:
            t = f["bouw"](**p)
        except Exception:
            continue
        if P.geometrie_ok(t, e):
            return f["naam"], p, t
    raise RuntimeError("geen sjabloon")


def schrijf(naam, t, methode, extra=None):
    if methode == "fem":
        r = t.solve_fem()
    else:
        r = t.solve()
    d = dict(naam=naam, methode=methode, model=t.to_dict(),
             staafkrachten=[[a, b, f] for (a, b), f in r["forces"].items()],
             reacties=[[lab, v["waarde"]] for lab, v in r["reactions"].items()],
             bepaaldheid=t.determinacy()["s"])
    if getattr(t, "eisen", None):
        d["eisen_controle"] = [[c["naam"], c["ok"]] for c in P.controle(t, t.eisen)]
    d.update(extra or {})
    with open(os.path.join(UIT, naam + ".json"), "w", encoding="utf-8") as f:
        json.dump(d, f, indent=1, ensure_ascii=False)
    print(naam, methode, len(t.members), "staven")


schrijf("warren_12m", g.tpl_warren(12.0, 2.0, 4, 10.0), "evenwicht")
schrijf("pratt_6v", g.tpl_pratt(9.0, 1.5, 6, 5.0), "evenwicht")
schrijf("howe_4v", g.tpl_howe(8.0, 2.0, 4, 3.0), "evenwicht")
schrijf("warren_fem", g.tpl_warren(12.0, 2.0, 4, 10.0), "fem")
schrijf("kubo_4_benen_onbepaald", g.tpl_kubo_portaal(1.2, 1.0, 1.07, 1.2, 2, 70.0, 4), "fem")
t3, _ = g.spanten_naar_3d(g.tpl_warren(12.0, 2.0, 4, 10.0), 3, [4.0, 4.0])
schrijf("spanten_3d", t3, "evenwicht" if t3.determinacy()["s"] <= 0 else "fem")
for n in P.namen():
    e = P.standaard(n)
    fam, p, t = sjabloon_params(e)
    t.eisen = e
    t.title = e["titel"]
    schrijf(f"project_{n}", t, "fem" if t.determinacy()["s"] > 0 else "evenwicht",
            dict(sjabloon=dict(familie=fam, params=p)))
    # een fout model: knoop door de vrije ruimte en oplegging naast de grondplaat
    t.add_node("X1", 0.3 if n != "Mammoet" else 0.5, 0.2)
    t.add_node("X2", 0.7, 0.2)
    t.add_member("X1", "X2")
    d = dict(naam=f"eisen_fout_{n}", model=t.to_dict(), eisen_controle=[[c["naam"], c["ok"]] for c in P.controle(t, e)])
    with open(os.path.join(UIT, f"eisen_fout_{n}.json"), "w", encoding="utf-8") as f:
        json.dump(d, f, indent=1, ensure_ascii=False)


# --- 2D naar 3D (spanten) en STEP-export
import vwp_cad as cad  # noqa: E402
kb = P.standaard("KUBO")
_, _, tk = sjabloon_params(kb)
for naam, t2, n, st in (("spanten_warren", g.tpl_warren(12.0, 2.0, 4, 10.0), 3, [4.0, 4.0]),
                        ("spanten_kubo", tk, 2, [0.25]),
                        ("spanten_pratt_4", g.tpl_pratt(9.0, 1.5, 6, 5.0), 4, [3.0, 3.5, 3.0])):
    t3, info = g.spanten_naar_3d(t2, n, st)
    d = dict(naam=naam, bron=t2.to_dict(), aantal=n, stappen=st, model=t3.to_dict(),
             gordingen=info["gordingen"], verband=info["verband"], stabiel=bool(info["stabiel"]))
    with open(os.path.join(UIT, naam + ".json"), "w", encoding="utf-8") as f:
        json.dump(d, f, indent=1, ensure_ascii=False)
    print(naam, info["tekst"])
for naam, t in (("step_warren", g.tpl_warren(12.0, 2.0, 4, 10.0)), ("step_3d", g.spanten_naar_3d(g.tpl_warren(12.0, 2.0, 4, 10.0), 3, [4.0, 4.0])[0])):
    tekst = cad.step_tekst(cad.staven(t, []), t.title)
    with open(os.path.join(UIT, naam + ".step"), "w", encoding="utf-8", newline="\n") as f:
        f.write(tekst)
    with open(os.path.join(UIT, naam + ".vwp"), "w", encoding="utf-8") as f:
        json.dump(t.to_dict(), f, ensure_ascii=False)
    print(naam, len(tekst.splitlines()), "regels")

# --- profielen en profielkeuze (materiaaladvies, F6)
prof_dump = [dict(naam=p["naam"], fam=p["fam"], A=p["A"], Iy=p["Iy"], Iz=p["Iz"], Imin=p["Imin"], i=p["i"],
                  h=p["h"], b=p["b"], t=p["t"], Aeff=p.get("Aeff"), mat_key=p.get("mat_key"), vorm=p.get("vorm"),
                  ext=bool(p.get("ext")), project=bool(p.get("project")), strook=p.get("strook"))
             for p in g.PROFILES]
mats = {k: {x: v[x] for x in ("fy", "fu", "E", "rho", "alpha", "lam0")} for k, v in g.MATERIALS.items()}
with open(os.path.join(UIT, "profielen.json"), "w", encoding="utf-8") as f:
    json.dump(dict(profielen=prof_dump, materialen=mats), f, ensure_ascii=False)
print("profielen", len(prof_dump))
AL, ST = "Aluminium 1050A-H14 (project)", "Staal DC01 (project)"
gevallen = []
for mat in [m for m in g.MATERIALS if not g.MATERIALS[m].get("project")]:
    gevallen.append(("warren_12m", g.tpl_warren(12.0, 2.0, 4, 10.0), mat, None, False))
gevallen.append(("pratt_uitgebreid", g.tpl_pratt(9.0, 1.5, 6, 5.0), "S235 staal (koudgevormd)", None, True))
gevallen.append(("pratt_chs", g.tpl_pratt(9.0, 1.5, 6, 5.0), "Aluminium 6082-T6", ["CHS (ronde buis)"], False))
for n in P.namen():
    _, _, tp = sjabloon_params(P.standaard(n))
    for mat in (AL, ST):
        gevallen.append((f"{n}_koker", tp, mat, None, False))
        gevallen.append((f"{n}_alle", tp, mat, list(g.proj.FAMILIES_ALLE), False))
uit = []
for naam, t0, mat, fams, ext in gevallen:
    t = g.Truss()
    t.load_dict(t0.to_dict())
    t.profiles.clear()
    t.solve()
    adv = t.material_advice(mat, families=fams, uitgebreid=ext)
    uit.append(dict(naam=naam, model=t0.to_dict(), mat=mat, families=fams, uitgebreid=ext,
                    rijen=[dict(a=r["mem"][0], b=r["mem"][1], N=r["N"], profiel=(r["res"]["prof"]["naam"] if r["res"] else None),
                                util=(r["res"]["util"] if r["res"] else None), maatgevend=(r["res"]["maatgevend"] if r["res"] else None))
                           for r in adv["rows"]],
                    totaal=adv["totaal"], uniform=(adv["uniform"]["naam"] if adv["uniform"] else None), uniform_massa=adv["uniform_massa"]))
with open(os.path.join(UIT, "materiaaladvies.json"), "w", encoding="utf-8") as f:
    json.dump(uit, f, ensure_ascii=False, indent=0)
print("materiaaladvies", len(uit), "gevallen")
