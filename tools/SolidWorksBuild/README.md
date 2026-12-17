# SolidWorksBuild (work in progress)

Builds the bolted SOLIDWORKS model of a 2D truss from a `.vwp` file: one M5 10.9 bolt (ISO 4017) with nut (ISO 4032) and two washers (ISO 7089) per node, all angles stacked flat on it.

- Planner: `src/VakwerkFBD.Core/IO/BoltedAssembly.cs` (layers per node, filler washers, notches in the standing legs, bolt length).
- Builder: `SolidWorksBuilder.cs` (needs SOLIDWORKS; HHS templates from the default-template settings).
  - Angles are sheet metal parts (base flange L, inner radius = t, flat pattern), one part per profile with a configuration per piece, driven by a SOLIDWORKS design table. Each configuration is checked (size, holes, notches, mate faces).
  - Assembly with mates (concentric on the bolt, coincident layers); checked: 0 mate errors, 0 under-defined, every component at its planned place.
  - Drawings: assembly drawing with BOM and balloons, a drawing per piece with flat pattern (being reworked).

```
dotnet run --project tools/SolidWorksBuild -- truss.vwp out [drw]
```

Not done yet: 3D (two trusses with cross members on folded tabs), checked drawings, a button in Spantwerk.