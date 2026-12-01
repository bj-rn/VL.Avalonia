# Issue: SkiaLayerControl hands layers a CallerInfo in the wrong space

Reported from: VL.Fu. A Fu root hosted in a `SkiaLayerControl` with a ratio size collapses to 1/100 of the control, and doesn't respond to the mouse.

Files:
- `VL.Avalonia/src/Skia/SkiaMediaDrawingOperationBase.cs`, `SkiaLayerDrawingOperation.Render`
- `VL.Avalonia/src/Skia/SkiaMediaControlBase.cs`, `SkiaLayerControl`
- `VL.Avalonia/src/Controls/SkiaMediaControls.cs`, `SkiaLayerControlWrapper.SetNotificationsSource` / `SetCallerInfo`

## VL.Skia contract

`CallerInfo.InRenderer(width, height, ...)` creates `Transformation = Identity` and `ViewportBounds = (0, 0, width, height)`:
- `ViewportBounds` is in **device pixels**;
- `Transformation` maps the current (layer) space to device pixels;
- a layer finds its visible area in its own space as `inverse(Transformation).MapRect(ViewportBounds)`. VL.Skia's space and camera nodes and Fu's root layout (`Renderable.CaptureViewportArea`) do this;
- notification positions are in device pixels and are mapped into a layer's space with the same `inverse(Transformation)`.

## Bug 1: `ViewportBounds` is in layer units

`SkiaLayerDrawingOperation.Render`:
1. `scale = targetBounds.Size / layerBounds.Size`;
2. sets the canvas to `Translate(target.XY) · Scale(scale) · Translate(−layerBounds.XY)` on top of Avalonia's matrix, and passes `canvas.TotalMatrix` as `Transformation`. **Correct**;
3. when `LayerBounds` (or `Layer.Bounds`) is set, it sets `ViewportBounds = layerBounds`, which is in **layer units**. **Wrong space.**
4. Without layer bounds, it sets `ViewportBounds = (0, 0, target.Width, target.Height)` through `InRenderer`. That ignores the control's offset in the window and Avalonia's render scaling. **Wrong too**, unless the control is at the origin with scaling 1.

### Repro (observed)

Control box ≈ (0, 0, 2560, 1377) px, `Mode = Size`, a Fu root with `SetSize (Ratio)` 1:

| LayerBounds | scale | Transformation | ViewportBounds passed | layer sees `inverse(T).MapRect(VB)` |
|---|---|---|---|---|
| 0, 0, 2560, 1377 | 1 | identity | 0, 0, 2560, 1377 | 2560 × 1377 ✓ (only by coincidence) |
| 0, 0, 25.6, 13.77 | 100 | Scale(100) | 0, 0, 25.6, 13.77 | **0.256 × 0.1377** ✗ (expected 25.6 × 13.77) |

### Fix

Map the layer area to device pixels with the matrix the layer is drawn with:

```csharp
var totalMatrix = canvas.TotalMatrix;
var layerRect = layerBounds.HasValue
    ? layerBounds.Value.ToRect().ToSKRect()
    : SKRect.Create(targetBounds.Width, targetBounds.Height);

var callerInfo = CallerInfo
    .InRenderer(layerRect.Width, layerRect.Height, canvas, lease.GrContext, Scaling)
    with
    {
        Transformation = totalMatrix,
        ViewportBounds = totalMatrix.MapRect(layerRect),
    };
```

- The layer then sees exactly `LayerBounds` as its area, or `(0, 0, target size)` without bounds.
- Also pass `Scaling` (the control's render scaling) to `InRenderer`, which resolves the existing `// TODO: Scaling`; today it falls back to `DIPHelpers.DIPFactor()`.
- Breaking impact: nothing changes when the scale is 1 and the control is at the origin with render scaling 1, the first row above. The change only matters in cases that are currently wrong for every layer that reads `ViewportBounds`.

## Bug 2: notifications use a different CallerInfo than rendering

`SkiaLayerControlWrapper.SetNotificationsSource` forwards each notification as `_layer.Value?.Notify(notification, _callerInfo.Value ?? CallerInfo.Default)`, with the Caller Info pin from the patch or the default.
- Rendering uses `canvas.TotalMatrix`, which includes the control's position, Avalonia's scaling and the `LayerBounds` → target scale; notify uses a caller info that knows none of these.
- So pointer positions are mapped into the wrong layer space and hits miss. It only works when the control fills the window, `LayerBounds` equals its pixel size, and the patch's Caller Info happens to be the renderer's.

### Fix

- `SkiaLayerDrawingOperation.Render` publishes the geometry it rendered with to its `SkiaLayerControl`:
  - publish `Transformation`, `ViewportBounds` and `Scaling` as a small immutable snapshot;
  - store it in a `volatile` field or with `Interlocked.Exchange`, because the draw operation may run on the render thread;
  - pass the control, or a callback, into the operation's constructor from `SkiaLayerControl.Render`.
- The wrapper notifies with that snapshot: `baseCaller with { Transformation = s.Transformation, ViewportBounds = s.ViewportBounds, Scaling = s.Scaling }`, where `baseCaller` is the Caller Info pin or `CallerInfo.Default`, for `Canvas`/`GRContext`.
- Before the first render there is no snapshot: skip positional input, or fall back to the current behaviour.
- **Host render offset:** `GammaTopLevelImpl.Notify` subtracts `_renderOffset`, the host viewport's origin, when `CompensateRenderOffset` is on, while `TotalMatrix` is relative to the Avalonia surface. The same offset has to be applied to the positions or folded into the snapshot. Otherwise a top level hosted at a non-zero viewport origin still misses. Full-window hosting is unaffected.

## Open decisions (for the VL.Avalonia owner)

1. **The Caller Info pin** once notify uses the snapshot:
   - (a) remove it;
   - (b) keep it as the base for non-geometry fields, with the snapshot overriding the geometry (suggested);
   - (c) keep it as a full override, as now.
2. **Render offset:** apply `CompensateRenderOffset` in the layer notify path too, or support full-window hosting only for now.

## Acceptance

- With `LayerBounds = (0, 0, 25.6, 13.77)` on a 2560 × 1377 px control, a layer computing `inverse(Transformation).MapRect(ViewportBounds)` gets `(0, 0, 25.6, 13.77)`.
- With `LayerBounds = (0, 0, 2560, 1377)`, the result is unchanged.
- With the control offset in the window and/or `RenderScaling ≠ 1`, the area still equals `LayerBounds`.
- A mouse down at the pixel centre of the control maps to the centre of `LayerBounds` in the layer's `Notify`, in all the cases above.
- A unit test in `VL.Avalonia.Tests` builds the caller info for a given target, layer bounds and base matrix, and checks the area and a mapped point. Factor the computation into a static helper so it's testable without a GPU lease.
