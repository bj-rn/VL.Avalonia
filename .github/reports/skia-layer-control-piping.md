# Piping `AvaloniaLayer` Render & Notifications to `SkiaLayerControl`

Analysis of architectural options for bridging `AvaloniaLayer.Notify` / `SendNotification` (`VL.Avalonia.Skia/src/AvaloniaLayer.cs:144-155`) and `AvaloniaLayer.Render` (`VL.Avalonia.Skia/src/AvaloniaLayer.cs:157-169`) to the inner `ILayer` hosted in `SkiaLayerControl` / `SkiaLayerControlWrapper` (`VL.Avalonia/src/Controls/SkiaMediaControls.cs:172-191`, `VL.Avalonia/src/Skia/SkiaMediaControlBase.cs:66-105`).

Related issue: [`.github/issues/issue-skia-layer-control-caller-info.md`](../issues/issue-skia-layer-control-caller-info.md).

---

## 1. Current State & Pain Points

Today, `SkiaLayerControlWrapper` exposes manual `Notifications Source` (`IObservable<INotification>`) and `Caller Info` (`CallerInfo`) input pins (`VL.Avalonia/src/Controls/SkiaMediaControls.cs:122-170`), typically fed via a `CallerInfoHook` (`VL.Avalonia.Skia/src/CallerInfoHook.cs`) placed alongside `AvaloniaLayer` in an outer `VL.Skia` `Group`.

This has four major limitations:

1. **Patch boilerplate & poor composability:** Every interactive `SkiaLayerControl` requires side-channel cables routed outside the Avalonia visual tree, which does not scale to multiple controls, reusable components, `TabControl`s, or `DataTemplate`s.
2. **Bypasses Avalonia Z-order, clipping, popups, and focus:** Because `CallerInfoHook` sits upstream of `AvaloniaLayer`:
   - Clicking an Avalonia `Button`, `Flyout`, or `ComboBox` dropdown visually overlapping `SkiaLayerControl` still dispatches the click to the underlying `ILayer`.
   - `ScrollViewer` clipping and off-screen culling are ignored.
   - Typing in an Avalonia `TextBox` simultaneously feeds `KeyNotification`s into the `ILayer`.
   - `ILayer.Notify` returning `true` does not participate in Avalonia's `RoutedEventArgs.Handled` arbitration (e.g. preventing arrow keys from triggering Avalonia focus navigation).
3. **Mismatched `CallerInfo` geometry (`Transformation`, `ViewportBounds`, `Scaling`):**
   - `SkiaLayerDrawingOperation.Render` (`VL.Avalonia/src/Skia/SkiaMediaDrawingOperationBase.cs:177-261`) renders using `lease.SkCanvas.TotalMatrix` (which includes Avalonia layout offsets, `ScrollViewer` translation, `RenderTransform`, `RenderScaling`, and `AspectRatioUtils.FixAspectRatio`), while currently passing `ViewportBounds` in layer units instead of device pixels and omitting `Scaling`.
   - Meanwhile, `SkiaLayerControlWrapper` notifies `_layer` using `_callerInfo.Value ?? CallerInfo.Default` — completely unaware of the control's layout position, scaling, or aspect-ratio transform.
4. **Retained-mode invalidation gap for mutable `ILayer`s:**
   - In `SkiaLayerControlWrapper.SetLayer` (`VL.Avalonia/src/Controls/SkiaMediaControls.cs:175-191`), `_output.Layer = layer.Value` (which calls `InvalidateVisual()`) only runs when `_layer != layer`.
   - Stateful `VL.Skia` process nodes (`Camera`, `Group`, animated layers, VL.Fu roots) mutate in place and return the **same `ILayer` reference** every frame. Once Avalonia's retained compositor caches `SkiaLayerControl`'s display list after frame 1, `SkiaLayerDrawingOperation.Render` is not re-invoked on subsequent `AvaloniaLayer.Render(caller)` calls unless something invalidates the control.

---

## 2. Structural & Coordinate-Space Constraints

Any solution must account for four codebase constraints:

### 2.1 Assembly Boundary (`VL.Avalonia` vs `VL.Avalonia.Skia`)
- `AvaloniaLayer` and `GammaTopLevelImpl` live in **`VL.Avalonia.Skia`** (`net8.0-windows`, `UseWindowsForms=true`).
- `SkiaLayerControlWrapper`, `SkiaLayerControl`, and `SkiaLayerDrawingOperation` live in **`VL.Avalonia`** (`net8.0`, platform-agnostic).
- Neither `.csproj` currently references the other. `VL.Avalonia` (`net8.0`) **cannot** reference `VL.Avalonia.Skia` (`net8.0-windows`) without becoming Windows-only. Cross-project communication must either:
  - Rely purely on standard Avalonia APIs (`Control` input overrides, `RoutedEvents`, `TopLevel`, `ISkiaSharpApiLeaseFeature`), **or**
  - Define a host feature interface in `VL.Avalonia` exposed via `GammaTopLevelImpl.TryGetFeature(Type)` (`VL.Avalonia.Skia/src/GammaTopLevelImpl.cs:378-385`), with `VL.Avalonia.Skia` adding a `ProjectReference` to `VL.Avalonia`.

### 2.2 Two Notification Entry Points on `AvaloniaLayer`
- **`AvaloniaLayer.Notify(INotification notification, CallerInfo caller)` (`AvaloniaLayer.cs:144-147`):**
  Used in 2D `VL.Skia` `Renderer` and `VL.Stride` `SkiaRenderer`. When `CompensateRenderOffset` is `true` (default), `GammaTopLevelImpl.Notify` subtracts `_renderOffset` (`caller.ViewportBounds.Position`) so Avalonia hit-tests in surface-local space starting at `(0, 0)`.
- **`AvaloniaLayer.SendNotification(INotification notification, Func<NotificationWithPosition, Vector2> getPosition)` (`AvaloniaLayer.cs:149-155`):**
  Used by `AvaloniaRenderer (Experimental)` in `VL.Avalonia.Stride.vl`, where `AvaloniaLayer` renders to a `RenderTexture` on a 3D quad. Here, `notification.Position` is in the 3D window's screen space, `getPosition(n)` computes the raycasted 2D pixel on the Avalonia surface, and **there is no outer `CallerInfo` on the input path**.

Because `VL.Skia` layers read `NotificationWithPosition.Position` directly and map it via `inverse(callerInfo.Transformation)`, **`notification.Position` and `callerInfo.Transformation` must be in the exact same Avalonia surface pixel space**. Forwarding a raw `INotification` without adjusting `Position` will miss whenever `_renderOffset != (0, 0)` or `SendNotification` is used.

### 2.3 Render Surface Coordinate Space
- Inside `SkiaLayerDrawingOperation.Render`, `ISkiaSharpApiLeaseFeature` provides `lease.SkCanvas` whose `TotalMatrix` maps layer coordinates directly into **Avalonia surface device pixels** `(0..SurfaceWidth, 0..SurfaceHeight)` — whether `GammaSkiaRenderTarget` owns an offscreen `SKSurface` (`_ownsSurface == true`, blitted later at `DeviceClipBounds.Left/Top` by `GammaSkiaGpuRenderSession.Dispose`) or wraps `CallerInfo.Surface` directly (`_ownsSurface == false` in vvvv 7.3+).
- Fixing `SkiaLayerDrawingOperation.Render` to compute:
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
  and publishing `(Transformation, ViewportBounds, Scaling)` as a thread-safe immutable snapshot on `SkiaLayerControl` guarantees exact alignment with Avalonia surface pixel coordinates.

---

## 3. Candidate Architectural Paths

### Path 1: Pure Avalonia Input Routing + Render Snapshot (`VL.Avalonia` only)

Let Avalonia's existing visual and input pipeline carry both render invalidation and input events to `SkiaLayerControl`:

- **Render path:**
  - `SkiaLayerDrawingOperation.Render` computes the corrected `CallerInfo`, calls `Layer.Render(callerInfo)`, and stores an immutable geometry snapshot (`Transformation`, `ViewportBounds`, `Scaling`) on `SkiaLayerControl` (via `Volatile.Write` / reference swap).
  - While `Layer != null` and attached to visual tree, `SkiaLayerControl` schedules per-frame `InvalidateVisual()` (e.g. via `TopLevel.RequestAnimationFrame`) so mutable `ILayer`s redraw on every `AvaloniaLayer.Render`.
- **Notify path:**
  - `AvaloniaLayer.Notify` / `SendNotification` already translates `INotification` into Avalonia `RawPointerEventArgs`, `RawMouseWheelEventArgs`, `RawKeyEventArgs`, and `RawTextInputEventArgs` inside `GammaTopLevelImpl`.
  - `SkiaLayerControl` overrides `OnPointerMoved`, `OnPointerPressed`, `OnPointerReleased`, `OnPointerWheelChanged`, `OnPointerExited`, `OnKeyDown`, `OnKeyUp`, `OnTextInput`, and `OnLostFocus`.
  - Using `e.GetPosition(topLevel) * renderScaling` (already in Avalonia surface device pixels!), `SkiaLayerControl` synthesizes the matching `VL.Lib.IO.Notifications.INotification` and calls `Layer.Notify(synthNotification, snapshotCallerInfo)`.
  - If `Layer.Notify` returns `true`, `SkiaLayerControl` sets `e.Handled = true` (and captures the pointer on press / focuses itself), propagating `Handled` back out through `GammaTopLevelImpl.HandleNotification` to `AvaloniaLayer.Notify` / `SendNotification`.

**Pros:**
- Zero cross-project coupling (`VL.Avalonia` remains pure `net8.0`; no `.csproj` reference changes).
- Works identically across **all** hosts: `AvaloniaLayer` (2D Skia), `AvaloniaRenderer` (3D Stride `SendNotification`), ImGui sub-viewports (`CompensateRenderOffset`), and native desktop Avalonia `Window`s.
- Respects Avalonia Z-order, overlapping `Button`s/`Flyout`s/`ComboBox` popups, `ScrollViewer` clipping, pointer capture during off-control drags, `Focusable` keyboard routing, and `e.Handled` bubbling.

**Cons:**
- Round-trips `INotification → Avalonia RawInput → RoutedEventArgs → INotification`; requires maintaining a reverse mapper (`AvaloniaNotificationConverter`).
- Custom `INotification` subclasses cannot survive the round trip, and any lossy key mapping in `KeyUtils` (e.g. `Keys.ShiftKey` vs `Keys.LShiftKey`) must be kept symmetric.

---

### Path 2: Direct Host Registry via `ITopLevelImpl.TryGetFeature` (Bypass Avalonia Input)

Define a host service interface (e.g. `ISkiaLayerHost`) in `VL.Avalonia` and expose it from `GammaTopLevelImpl.TryGetFeature(Type)`:

- **Render path:**
  - `SkiaLayerControl` registers/unregisters with `ISkiaLayerHost` in `OnAttachedToVisualTree` / `OnDetachedFromVisualTree`.
  - `AvaloniaLayer.Render(caller)` → `GammaTopLevelImpl.Render(caller)` calls `InvalidateVisual()` on registered `SkiaLayerControl`s right before `Paint?.Invoke(bounds)`, while `SkiaLayerDrawingOperation` snapshots each control's rendered `CallerInfo` geometry.
- **Notify path:**
  - `GammaTopLevelImpl.Notify` / `SendNotification` directly forwards the incoming `INotification` (rewriting `Position` into surface pixel space when offset or 3D-projected) to all registered `SkiaLayerControl`s using their captured `CallerInfo` snapshots.

**Pros:**
- Preserves original `INotification` types and metadata when position is unshifted.
- Directly mirrors `CallerInfoHook` without manual patch wiring.

**Cons:**
- **Bypasses Avalonia UI semantics:** Overlapping Avalonia controls, open `Flyout`/`ComboBox` popups, `ScrollViewer` clips, and `TextBox` keyboard focus are ignored unless Avalonia hit-testing and focus arbitration are manually re-implemented on top.
- Does not work in native Avalonia `Window`s (only in `GammaTopLevelImpl`).
- Requires adding a `ProjectReference` from `VL.Avalonia.Skia` to `VL.Avalonia`.

---

### Path 3: Hybrid — Ambient Raw `INotification` Context + Avalonia Input Routing

Combine Path 1's Avalonia hit-testing, Z-order, capture, and focus with Path 2's lossless `INotification` delivery:

1. **Ambient context during dispatch:** In `GammaTopLevelImpl.HandleNotification`, immediately before invoking `input(rawEventArgs)` (which synchronously runs Avalonia's hit-testing and routed event dispatch), store `(INotification Raw, Point SurfacePixelPosition, CallerInfo? OuterCaller)` on an `IGammaNotificationFeature` exposed via `ITopLevelImpl.TryGetFeature`, clearing it in a `finally` block.
2. **Avalonia visual & focus routing:** Avalonia dispatches the event through the visual tree — respecting Z-order, popups, clipping, pointer capture, and keyboard focus — and invokes `SkiaLayerControl.OnPointer*` / `OnKey*` **only when `SkiaLayerControl` is the actual target**.
3. **Lossless delivery with fallback:**
   - If `IGammaNotificationFeature.Current` is present (hosted in `AvaloniaLayer`), `SkiaLayerControl` forwards the original `INotification` (cloning with `SurfacePixelPosition` only when `CompensateRenderOffset` or `SendNotification` shifted the position) alongside its rendered `CallerInfo` snapshot.
   - If `IGammaNotificationFeature` is absent (e.g. hosted in a native desktop Avalonia `Window`), `SkiaLayerControl` falls back to synthesizing the `INotification` from Avalonia's `EventArgs` (Path 1).
   - If `Layer.Notify` returns `true`, `SkiaLayerControl` marks `e.Handled = true`, which `GammaTopLevelImpl` returns from `AvaloniaLayer.Notify` / `SendNotification`.
4. **Lockstep render invalidation:** `GammaTopLevelImpl.Render(caller)` invalidates registered `SkiaLayerControl`s right before `Paint` (with `RequestAnimationFrame` fallback in native `Window`s).

**Pros:**
- Full Avalonia Z-order, popup occlusion, clipping, pointer capture, keyboard focus, and `e.Handled` propagation.
- Lossless `INotification` forwarding in `AvaloniaLayer` + automatic support for `SendNotification` (3D Stride) and native `Window`s.
- Eliminates `CallerInfoHook` for normal usage while keeping `Notifications Source` / `Caller Info` pins as an explicit override for global/unclipped input scenarios.

**Cons:**
- Slightly more moving parts than Path 1 alone: requires `VL.Avalonia.Skia` → `VL.Avalonia` `ProjectReference` for the feature interface, a position-rewriting helper for `NotificationWithPosition` when offset/3D-projected, and the fallback converter if native `Window` support is desired.

---

### Path 4: Patch-Level Piping (Outputs on `AvaloniaLayer`)

Expose `NotificationsSource` and `CallerInfo` output pins directly on `AvaloniaLayer` instead of `CallerInfoHook`, keeping patch-level wiring to `SkiaLayerControl`.

**Pros:**
- Explicit in patches; zero hidden routing.

**Cons:**
- Retains patch boilerplate, breaks on multiple/templated controls, ignores Avalonia Z-order/popups/focus, and does not solve per-control `CallerInfo` transforms without the render snapshot anyway.

---

## 4. Comparison Matrix

| Criterion | Path 1: Pure Avalonia Routing | Path 2: Direct Host Broadcast | Path 3: Hybrid (Ambient + Routing) | Path 4: Patch-Level Pins |
| :--- | :---: | :---: | :---: | :---: |
| **Zero patch boilerplate** | Yes | Yes | Yes | No |
| **Respects overlapping Buttons / Popups / ScrollViewer clip** | **Yes** | No | **Yes** | No |
| **Respects Keyboard Focus & `e.Handled` bubbling** | **Yes** | No | **Yes** | No |
| **Works with `SendNotification` (3D Stride `AvaloniaRenderer`)** | **Yes** | With pos rewrite | **Yes** (with pos rewrite) | No |
| **Works in native Avalonia `Window`** | **Yes** | No | **Yes** | No |
| **Preserves exact original `INotification` instance/fields** | Synthesized | **Yes** (when unshifted) | **Yes** (when unshifted) | **Yes** |
| **Keeps `VL.Avalonia` & `VL.Avalonia.Skia` `.csproj`s decoupled** | **Yes** | Needs `Skia` → `Avalonia` ref | Needs `Skia` → `Avalonia` ref | **Yes** |

---

## 5. Edge Cases & Design Decisions to Settle

1. **Per-frame render invalidation policy:**
   - Default `AutoInvalidate = true` on `SkiaLayerControl` when `Layer != null` so stateful/animated `VL.Skia` layers update every frame out of the box, with an optional pin to disable continuous invalidation for static layers.
2. **Pointer capture & off-control dragging:**
   - Capture the pointer (`e.Pointer.Capture(this)`) on `PointerPressed` so interactive Skia layers (like `Camera` pan/zoom or sliders) continue receiving `MouseMove` and `MouseUp` when dragged outside `SkiaLayerControl`'s bounds, releasing capture on `PointerReleased` / `PointerCaptureLost`.
3. **Keyboard focus acquisition:**
   - Default `Focusable = true` on `SkiaLayerControl` and call `Focus()` on `PointerPressed` so clicking inside the Skia region directs keyboard notifications to the `ILayer`, while clicking an Avalonia `TextBox` naturally moves focus away.
4. **Role of existing `Notifications Source` & `Caller Info` pins on `SkiaLayerControlWrapper`:**
   - Keep `Notifications Source` (optional/hidden by default) as an override when a patch explicitly wants global/unclipped notifications outside the control's hit-test area.
   - Keep `Caller Info` (optional/hidden) either as the base `CallerInfo` whose geometry fields (`Transformation`, `ViewportBounds`, `Scaling`) are overridden by the rendered snapshot, or deprecate it once built-in routing is active.

---

## 6. Recommended Direction

Start with **Path 1** as the foundation in `VL.Avalonia` (fixing `SkiaLayerDrawingOperation` `CallerInfo` + snapshot, continuous invalidation when `Layer != null`, and `SkiaLayerControl` pointer/key routing with pointer capture and focus), and optionally layer **Path 3's** `IGammaNotificationFeature` ambient pass-through in `VL.Avalonia.Skia` on top so `AvaloniaLayer`-hosted controls receive the exact original `INotification` without round-trip loss.
