# PolygonRuntime

### Introduction

`PolygonRuntime` can be used to draw an outline of any number of sides. Polygons can be concave or convex. Closed polygons repeat their first point, but open paths can be created by not repeating the first point at the end.

### Fill

Set `IsFilled = true` to paint the inside with `FillColor` (opaque white by default). The outline keeps drawing on top in `Color`.

```csharp
var polygon = new PolygonRuntime();
polygon.SetPoints(new[] { new Vector2(0, 0), new Vector2(16, 8), new Vector2(0, 16), new Vector2(0, 0) });
polygon.IsFilled = true;
polygon.FillColor = Color.Orange;
polygon.AddToRoot();
```

On MonoGame, KNI, and FNA, the fill needs the shape support package (see [Shapes](shapes-apos.shapes.md)); without it only the outline draws.
