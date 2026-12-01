# VL.Avalonia Unit-Test Candidates & Code Review Report

This report surveys `VL.Avalonia`, `VL.Avalonia.CodeGen`, `VL.Avalonia.Custom`, `VL.Avalonia.Skia`, and `VL.Avalonia.Stride` (wrapping Avalonia 11.2.1 for vvvv/VL) to identify high-value unit-test candidates covering custom library logic rather than Avalonia's own property/control behaviour. Across 289 project and source files, we identified **20 concrete test candidates** spanning reactive `IChannel<T>` bindings, Roslyn incremental code generation, VL template regions and `TreeDataTemplate` child reconciliation, routed/standard event lifecycles, immutable style graphs, CSS selector parsing, Skia host input/DPI/multi-touch translation, control reparenting, attached-property sanitization, and math/color/animation conversions—alongside **21 high- and medium-confidence bugs** discovered during inspection. Most candidates (13 of 20) can run as fast, platform-free `Unit` tests (`AvaloniaObject`/`AvaloniaProperty` and `Channel<T>` work without a windowing backend), 6 require `Avalonia.Headless` (logical/visual tree realization, routed-event bubbling, `Application`/XAML loading, or template parts), and 1 uses Roslyn's `CSharpGeneratorDriver` (`Generator`).

> **Status:** all 21 bugs have been triaged and resolved (#121–#139); see [Suspicious code found — status](#suspicious-code-found--status). Writing tests for the critical candidates (1, 4, 10, 12) found three more bugs (22–24). The test candidates are still open, apart from the partial coverage listed under [Already covered](#already-covered).

---

## Already covered

The following files already have tests implemented or planned and are excluded from the proposals below:

- `VL.Avalonia\src\Helpers\ItemsReconciler.cs` — in-place diff/reconciliation of an `AvaloniaList<T>` against a new `IReadOnlyList<T>`.
- `VL.Avalonia\src\Helpers\ItemsSourceSync.cs` — synchronization from `IChannel<IReadOnlyList<T>>` or `Spread<T>` to `ItemsControl.ItemsSource` via a persistent `AvaloniaList<T>`.

Partly covered by the regression tests added while fixing the [suspicious code](#suspicious-code-found--status), and by the tests for the critical candidates (1, 4, 10, 12). These don't cover each candidate's full test list:

| Candidate | Tests |
|-----------|-------|
| 1 Binding engine | `BindingNameNodeTests`, `BindingInitialValueTests`, `BindingEngineTests` |
| 2 Typed bindings | `DefaultBindingConverterTests` |
| 3 Source generators | `SourceGeneratorTests` |
| 4 DataTemplates | `DataTemplateNodeTests`, `TreeDataTemplateNodeTests` |
| 5 Event listeners | `RoutedEventListenerTests` |
| 6 Styles | `StyleSettersTests` |
| 7 Skia TopLevel input | `GammaTopLevelInputModifierTests` |
| 8 Channel helpers | `ChannelCommandTests` |
| 9 Reparenting | `ReparentingHelperTests` |
| 10 Selector parser | `SelectorHelperTests` |
| 11 Multi-selection | `ListBoxSelectedItemsHandlerTests` |
| 12 Attached properties | `AttachedPropertyNodeTests`, `NodeDisposalTests` (AttachedFlyout), `FlexValueHelperTests` |
| 13 Animations | `EasingsTests`, `CompositePageTransitionTests` |
| 14 Transforms & color | `RenderTransformTests`, `ColorExtensionsTests`, `DropShadowDirectionEffectTests` |
| 15 Control node disposal | `NodeDisposalTests` |
| 17 Key translation | `KeyUtilsTests` |
| 18 Skia draw operations | `SkiaDrawingOperationTests` |
| 19 Gamma dispatcher | `GammaDispatcherTests` |

No tests yet: 16 (custom value controls), 20 (introspection).

The "Suspicious" notes inside the detailed candidates below are resolved; see the status table.

---

## Summary Table

| # | Priority | Area | File(s) with line numbers | Harness | Why (bug risk) |
|---|----------|------|---------------------------|---------|----------------|
| 1 | High | Data / Reactive Channel–Property Engine | `VL.Avalonia\src\Data\BindingHelpers.cs:20-352`, `VL.Avalonia\src\Data\BindingNode.cs:11-165`, `VL.Avalonia\src\Data\BindingNameNode.cs:11-80` | Unit | Complex mode/priority/initial-value matrix, re-entrancy guards, converter exceptions, and stale `_property` bug on name/input change. |
| 2 | High | Data / Typed Node Bindings & Commands | `VL.Avalonia\src\Data\TwoWayBinding.cs:7-86`, `VL.Avalonia\src\Data\OneWayBinding.cs:13-66`, `VL.Avalonia\src\Data\CommandBinding.cs:10-90` | Unit | Used by nearly every input/menu/button node; `Convert.ChangeType` crashes on `Nullable<T>` and culture-sensitive numbers. |
| 3 | High | Roslyn Source Generators | `VL.Avalonia.CodeGen\AvaloniaSourceGenerator.cs:12-120`, `PropertyAttributeHandler.cs:11-253`, `ProcessNodeHandler.cs:9-79`, `Forwards\RoutedEventGenerator.cs:12-254`, `Forwards\RoutedEventArgsGenerator.cs:11-104`, `AvaloniaReflectionGenerator.cs:8-33` | Generator | Generates hundreds of `Set*` pins and event forwards; generic hint-name collisions (`Foo.g.cs`), nullable converter branches, silent catch-all. |
| 4 | High | DataTemplates & `TreeDataTemplate` Regions | `VL.Avalonia\src\Controls\DataTemplate\TemplateRegionBase.cs:15-102`, `DataTemplateNode.cs:14-106`, `TreeDataTemplateNode.cs:15-258`, `DataTemplateSelectorNode.cs:18-108` | Headless | Stateful `IRegion` inlay lifetimes, `DetachedFromLogicalTree` cleanup, `ChildrenSource` reference diffing, and `DropIfIdle` eviction. |
| 5 | High | Interactivity / Event Listeners | `VL.Avalonia\src\Interactivity\RoutedEventListener.cs:14-208`, `VL.Avalonia\src\Interactivity\StandardEventListenerBase.cs:8-50` | Headless | Closure bug on `Event` leaks old handlers or throws `ArgumentNullException` when switching/clearing events; string `"Owner.Event"` lookup. |
| 6 | High | Immutable Styles & Multi-Pin Setters | `VL.Avalonia\src\Styles\ImmutableStyle.cs:17-57`, `ImmutableSelector.cs:6-34`, `StyleExtensions.cs:6-33`, `StyleSetterBase.cs:17-454`, `Styles.cs:124-162, 381-383, 592-610` | Unit | Upstream/downstream setter deduplication, per-owner transition building, zero-value vs unset bugs, and 5 dead `StyleSetterBase<T>` nodes. |
| 7 | High | Skia Host TopLevel Input, DPI & Multi-Touch | `VL.Avalonia.Skia\src\GammaTopLevelImpl.cs:22-405`, `VL.Avalonia.Skia\src\AvaloniaLayer.cs:22-170` | Headless | Custom `ITopLevelImpl` handling DPI scaling, render-offset compensation, XOR mouse-modifier bug, key/mouse modifier clobbering, and touch ID remapping. |
| 8 | High | Legacy Channel & Command Helpers | `VL.Avalonia\src\Helpers\ChannelTwoWayBinding.cs:10-172`, `ChannelOptionalBinding.cs:9-76`, `ChannelCommandBinding.cs:8-56`, `CommandToChannel.cs:10-61` | Unit | Disposes caller-owned channels, leaks initial internal channel, throws `NotImplementedException` in `CanExecute`, lacks initial channel replay. |
| 9 | High | Control Reparenting & Warning Lifecycle | `VL.Avalonia\src\Helpers\ReparentingHelper.cs:13-69`, `PanelNodeBase.cs:31-45`, `ContentControlNodeBase.cs:29-48`, `DecoratorNodeBase.cs:28-47` | Headless | Detaches controls across 6 parent types and schedules 9s async warning disposal; crashes if previous parent is an `ItemsControl` using `ItemsSource`. |
| 10 | Medium | Reflection CSS Selector Parser | `VL.Avalonia\src\Helpers\SelectorHelper.cs:17-160`, `VL.Avalonia\src\Styles\StyleSelector.cs:12-71` | Unit | Reflects into internal `Avalonia.Markup.Parsers.SelectorParser`; caches parser by resolver reference and resolves short control names across assemblies. |
| 11 | Medium | Multi-Selection & `TreeView` Expansion | `VL.Avalonia\src\Controls\Base\Collections\SelectingItemsControlSelectedItemsHandler.cs:10-55`, `ListBoxSelectedItemsHandler.cs:9-23`, `TreeViewSelectedItemsHandler.cs:11-57`, `TreeViewNode.cs:20-83` | Headless | Missing `IDisposable` interface leaks `SelectionChanged`; stale `_output` on input swap; recursive `AutoExpand` on `ContainerPrepared`. |
| 12 | Medium | Attached Properties & `FlexValueHelper` | `VL.Avalonia\src\Controls\Base\AttachedProperty\AttachedPropertyBase.cs:7-24`, `FlexPanelAttachedProperties.cs:11-244`, `GridAttachedProperties.cs:9-196`, `AttachedFlyout.cs:11-76`, `ToolTip.cs:17-338` | Unit | `NaN`/negative/`Infinity` sanitization in `FlexValueHelper`; stale attached values when `_input` changes; leaked channel subscriptions in `AttachedFlyout`. |
| 13 | Medium | Animations, Transitions & Easings | `VL.Avalonia\src\Animation\Easings.cs:10-106`, `TransitionBaseWrapper.cs:10-83`, `CompositePageTransition.cs:9-40`, `ControlNodeBase.cs:18-63` | Unit | 18 `*EaseOut`/`*EaseInOut` wrappers instantiate `*EaseIn`; `CompositePageTransition` never caches `_pageTransitions`; shared mutable `TransitionBase`. |
| 14 | Medium | Transform Decomposition, Angles & Color Math | `VL.Avalonia\src\Helpers\TransformOperationsHelper.cs:9-26`, `ControlNodeBase.cs:156-184`, `ColorExtensions.cs:8-36`, `MathExtensions.cs:9-111`, `Media\Effects.cs:78-103` | Unit | 57.3× radians-vs-degrees bug in `SetRenderTransform`; infinite recursion in `Color?.ToColor()`; inverted `_direction.HasValue` check in `DropShadowDirectionEffect`. |
| 15 | Medium | Control Node Disposal, Converters & `Grid` Definitions | `VL.Avalonia\src\Controls\Inputs\Values\NumericUpDownNode.cs:15-169`, `NumberFieldNode.cs:16-153`, `DatePickerNode.cs:16-123`, `AutoCompleteBoxNode.cs:20-192`, `MenuItemNodeBase.cs:17-114`, `SplitButtonNode.cs:14-60`, `GridNodeBase.cs:14-89` | Unit | Leaked bindings in `AutoCompleteBoxNode.Dispose` and `MenuItemNodeBase`; wrong `Button.*Property` owners on `SplitButton`; `decimal?`↔`TValue` fallbacks. |
| 16 | Medium | Custom Value Controls (`NumberField`, `EditableSlider`) | `VL.Avalonia.Custom\src\Controls\Value\NumberField.cs:9-171`, `EditableSlider.cs:8-132`, `ResourceLoader.cs:9-52` | Headless | Drag-to-scrub vs middle-click inline-edit state machines, `Enter`/`Escape` rollback, `TopLevel` tunnel/bubble click-outside handlers, idempotent XAML loading. |
| 17 | Low | Input Key/Modifier Translation & Gestures | `VL.Avalonia.Skia\src\KeyUtils.cs:9-758`, `VL.Avalonia\src\Input\KeyGesture.cs:8-66`, `KeyGestureExtensions.cs:6-13`, `CursorNode.cs:8-35` | Unit | Large WinForms `Keys` → Avalonia `Key`/`PhysicalKey`/`KeySymbol` tables (missing generic `ShiftKey`/`ControlKey`/`Menu` in `ToKey`), gesture parsing. |
| 18 | Low | Skia Custom Draw Operations & Notification Bridge | `VL.Avalonia\src\Skia\SkiaMediaDrawingOperationBase.cs:16-268`, `SkiaExtensions.cs:10-46`, `SkiaUtils.cs:6-15`, `SkiaMediaControls.cs:115-219`, `CallerInfoHook.cs:10-58` | Unit | Aspect-ratio/viewport matrix math, `[UnsafeAccessor]` `SKNativeObject.IsDisposed`, unbalanced `SKCanvas.Save()` on disposed image, notification forwarding. |
| 19 | Low | Gamma Dispatcher Clock/Timer & Runtime Fluent Theme | `VL.Avalonia.Skia\src\GammaDispatcherImpl.cs:7-57`, `VL.Avalonia.Skia\src\FluentThemeHelper.cs:9-74` | Unit / Headless | `Now` truncates seconds to `long` before `* 1000` (1s timer quantization); XAML namespace injection and `ColorPaletteResources` extraction. |
| 20 | Low | Property/Event/Resource Introspection & Classes | `VL.Avalonia\src\PropertyInsprctor.cs:12-79`, `RoutedEventInspector.cs:10-47`, `TryGetResource.cs:11-56`, `StyledElementExtensions.cs:8-27` | Unit | Stale outputs when `Optional` input becomes `NoValue`; comma/whitespace CSS class splitting; registry introspection formatting. |

---

## Detailed Candidates (Ordered by Priority)

### 1. Core Reactive Channel–Property Binding Engine (`BindingHelpers`, `BindingNode`, `BindingNameNode`)
- **Priority:** High | **Harness:** `Unit`
- **What it does:** `BindingHelpers.Bind` (`VL.Avalonia\src\Data\BindingHelpers.cs:20-264`) and its `BindingNode` / `BindingNameNode` wrappers (`VL.Avalonia\src\Data\BindingNode.cs:11-165`, `VL.Avalonia\src\Data\BindingNameNode.cs:11-80`) bridge `IChannel<TValue>` and `AvaloniaProperty` across `OneWay`, `TwoWay`, `OneTime`, `OneWayToSource`, and `Default` modes with `BindingPriority`, `SupprotedBindingInitialValueHandling`, converter callbacks, and re-entrancy (`isBusy`) protection. `TryConvertValue` (`BindingHelpers.cs:270-352`) adapts channel/property values using custom converters, `DefaultValueConverter.Instance`, or `AvaloniaProperty.UnsetValue` / `BindingNotification(BindingErrorType.Error)`.
- **Concrete test cases:**
  - `BindingMode.Default` resolution (`BindingHelpers.cs:54-56`): resolves to `TwoWay` when `property.GetMetadata(target.GetType()).DefaultBindingMode` is `TwoWay` (e.g., `TextBox.TextProperty`) and `OneWay` otherwise (e.g., `TextBlock.TextProperty`).
  - `OneTime` initial handoff (`BindingHelpers.cs:108-117`): `ChannelToControl` writes `channel.Value` once and returns `Disposable.Empty` (subsequent channel or control mutations do not propagate); `ControlToChannel` copies `target.GetValue(property)` into `channel`.
  - Suspicious `SupprotedBindingInitialValueHandling.None` (`BindingNode.cs:17`, `BindingHelpers.cs:111-141`): verify current behaviour where `None` is ignored—`OneTime` falls into `else PushToProperty()`, and `OneWay`/`TwoWay` still `.StartWith(channel.Value)`, overwriting the control's initial value.
  - `ControlToChannel` in `TwoWay` mode (`BindingHelpers.cs:129-142`): copies control value to channel first, then binds `source` with `.StartWith(channel.Value)` at `BindingPriority.LocalValue`—verify round-trip fidelity and whether lossy converters cause a value shift on initial bind.
  - Converter failure isolation (`BindingHelpers.cs:66-93, 270-352`): throwing converter in `ToPropertyObject` returns `new BindingNotification(ex, BindingErrorType.Error)` without crashing; throwing converter in `PushToChannel` leaves channel untouched; `null` for non-nullable value-type `StyledProperty<int>` returns `AvaloniaProperty.UnsetValue` rather than `0`, whereas for `DirectProperty` (`IsDirect == true`, line 292) it falls through to `0`.
  - Feedback-loop / re-entrancy suppression (`BindingHelpers.cs:72-105, 138`): mutating `channel.Value` in `TwoWay` mode updates property once without ping-ponging, and frame-by-frame identical channel pushes are filtered by `.DistinctUntilChanged()`.
  - Suspicious `BindingNameAdvancedNode` stale `_property` bug (`BindingNameNode.cs:28-65`): bind `"Text"` on a `TextBox`, then call `SetInput(new Border())` or `SetProperty("NonExistent")` or `SetProperty(null)`—`ResolveProperty()` returns `false` without clearing `_property`, leaving `TextBox.TextProperty` bound onto `Border` or keeping the old subscription active.
- **Test seam needed:** None (`VL.Avalonia.csproj:29` already declares `<InternalsVisibleTo Include="VL.Avalonia.Tests" />`, and `BindingHelpers`, `BindingNode`, `BindingNameNode` are `public`). Plain `AvaloniaObject` subclasses or `TextBox`/`Border` instances work without `Avalonia.Headless`.

---

### 2. Typed Node Bindings & Commands (`TwoWayBinding`, `OneWayBinding`, `CommandBinding`)
- **Priority:** High | **Harness:** `Unit`
- **What it does:** `TwoWayBinding<TValue, TProperty>` (`VL.Avalonia\src\Data\TwoWayBinding.cs:7-86`), `OneWayBinding<TValue, TProperty>` (`VL.Avalonia\src\Data\OneWayBinding.cs:13-66`), and `CommandBinding` / `UnitCommandBinding` (`VL.Avalonia\src\Data\CommandBinding.cs:10-90`) are the standard per-pin reactive helpers embedded inside almost all control wrappers (`Slider`, `TextBox`, `CheckBox`, `ComboBox`, `Button`, `ScrollViewer`, `MenuItem`, etc.).
- **Concrete test cases:**
  - `TwoWayBinding.Bind` initial priority (`TwoWayBinding.cs:49-71`): skips initial control emission (`.Skip(1)`) and `.StartWith(channel.Value)` so channel wins on attach via `SetCurrentValue`, while subsequent control changes push back through `channel.EnsureValue(value)`.
  - Rebinding and disposal (`TwoWayBinding.cs:39-79`, `OneWayBinding.cs:39-64`): calling `Bind` with the same `IChannel` reference is a no-op; calling `Bind` with a second channel disposes the first subscription so mutations on channel 1 no longer touch the control; `Bind(null)` and `Dispose()` detach cleanly.
  - `OneWayBinding` read-only direction (`OneWayBinding.cs:47-55`): immediately pushes current control property value on `Bind` (`GetObservable` initial replay) and updates channel on control changes, while external writes to `channel` do not write back to `_control`.
  - Suspicious `Nullable<T>` default converter crash (`TwoWayBinding.cs:28-37`, `OneWayBinding.cs:29-31`): instantiating `new TwoWayBinding<float?, double?>(control, prop)` without custom lambdas calls `Convert.ChangeType(1.5f, typeof(double?))`, which throws `InvalidCastException` because `Nullable<double>` does not implement `IConvertible`.
  - Culture invariance check (`TwoWayBinding.cs:31, 36`): under a comma-decimal `CurrentCulture` (e.g., `de-DE`), default `string` ↔ `double` conversion uses `Convert.ChangeType` without `CultureInfo.InvariantCulture`.
  - `CommandBinding.Execute` & `UnitCommandBinding` (`CommandBinding.cs:29-56, 70-89`): `Bind(channel)` assigns `_control.SetValue(_commandProperty, this)`; `Execute(param)` pushes typed `T` (or `default!` when `parameter is not T`) to channel; `Bind(null)` or `Dispose()` calls `_control.ClearValue(_commandProperty)` and stops forwarding `Execute`.
- **Test seam needed:** None (`public` classes; `Channel.Create<T>()` from `VL.Lib.Reactive` and a minimal `AvaloniaObject` test double with `StyledProperty` suffice).

---

### 3. `[ImplementProperty]` & RoutedEvent Source Generators (`VL.Avalonia.CodeGen`)
- **Priority:** High | **Harness:** `Generator`
- **What it does:** `AvaloniaSourceGenerator` (`VL.Avalonia.CodeGen\AvaloniaSourceGenerator.cs:12-120`) is an `IIncrementalGenerator` that scans `partial` `[ProcessNode]` classes (`ProcessNodeHandler.cs:9-79`) for fields annotated with `[ImplementProperty]` (`PropertyAttributeHandler.cs:11-253`) and emits `Set<Prop>(Optional<T>)` fragment methods with optional converters, nullable casts, pin visibility/order, and inherited Avalonia XML docs. `AvaloniaReflectionGenerator` (`AvaloniaReflectionGenerator.cs:8-33`) runs `RoutedEventGenerator` (`Forwards\RoutedEventGenerator.cs:12-254`) and `RoutedEventArgsGenerator` (`Forwards\RoutedEventArgsGenerator.cs:11-104`) to scan referenced `Avalonia.*` assemblies and emit `*EventListener` nodes and `[assembly: ImportType]` forwards.
- **Concrete test cases:**
  - String vs `typeof` constructor forms (`PropertyAttributeHandler.cs:27-46, 133-147`): `[ImplementProperty("Control.TagProperty")]` vs `[ImplementProperty(typeof(Control), nameof(Control.TagProperty))]` vs generic `[ImplementProperty<float, double>(...)]` emit valid C# that compiles with zero diagnostics.
  - Value converter and nullable-return converter branches (`PropertyAttributeHandler.cs:48-63, 212-235`): `Converter = nameof(ConvertFn)` where `ConvertFn` returns `double` vs `double?` (e.g., `FlexValueHelper`) emits the `__converted.HasValue` branch vs direct `_output.SetValue` / `ClearValue`.
  - Base-class converter lookup (`PropertyAttributeHandler.cs:50-58`): converter method declared on an abstract generic base class rather than the derived partial class is still discovered and nullable-checked.
  - Generic class declarations (`ProcessNodeHandler.cs:25-78`): preserves generic type parameters (`<TControl, TValue>`) and `where` constraints on generated `partial class`.
  - Suspicious hint-name collision (`AvaloniaSourceGenerator.cs:113-115`): two partial classes named `Foo<T>` and `Foo<T1, T2>` (or `Foo` in two namespaces) both call `context.AddSource("Foo.g.cs", ...)`, triggering Roslyn `ArgumentException` for duplicate `hintName`.
  - Suspicious attribute syntax matching (`ProcessNodeHandler.cs:15-20`, `AvaloniaSourceGenerator.cs:31-35`): `[VL.Core.Import.ProcessNode]` (namespace-qualified) fails `attr.Name.ToString().StartsWith("ProcessNode")` and silently skips code generation.
  - XML documentation extraction & sanitization (`PropertyAttributeHandler.cs:91-123, 148-209`): `<param>`, `<summary>`, and `<inheritdoc/>` auto-fetching `<see cref="P:Avalonia..."/>` tags strip XML tags and newlines without breaking C# comments; test malformed XML edge cases.
  - `RoutedEventGenerator` & `RoutedEventArgsGenerator` (`RoutedEventGenerator.cs:23-189`, `RoutedEventArgsGenerator.cs:20-76`): skips `[Obsolete]` types/fields, deduplicates `(ownerType, eventName)` pairs, maps `Field.Name` stripping `"Event"` suffix, and skips internal/obsolete `RoutedEventArgs` subclasses.
- **Test seam needed:** Reference `Microsoft.CodeAnalysis.CSharp` in the test project and add a project reference (or `<InternalsVisibleTo Include="VL.Avalonia.Tests" />` in `VL.Avalonia.CodeGen\VL.Avalonia.CodeGen.csproj`) so `CSharpGeneratorDriver.Create(new AvaloniaSourceGenerator(), new AvaloniaReflectionGenerator())` can drive synthetic compilations referencing `Avalonia.Base`, `Avalonia.Controls`, and `VL.Core`.

---

### 4. Template Regions, `TreeDataTemplate`, & `ChildrenSource` Lifetime (`Controls\DataTemplate\*`)
- **Priority:** High | **Harness:** `Headless`
- **What it does:** `TemplateRegionBase<TInlay, TItem>` (`VL.Avalonia\src\Controls\DataTemplate\TemplateRegionBase.cs:15-102`), `DataTemplateNode` (`DataTemplateNode.cs:14-106`), `TreeDataTemplateNodeBase<T, TChild>` (`TreeDataTemplateNode.cs:15-258`), and `DataTemplateSelectorNode` (`DataTemplateSelectorNode.cs:18-108`) implement VL's region-based `IDataTemplate` / `ITreeDataTemplate` system. Each materialized control owns a per-instance inlay (`Func<TInlay>`), disposes that inlay on `DetachedFromLogicalTree` or `Invalidate()`/`Dispose()`, and in `TreeDataTemplateNodeBase` manages per-item `ChildrenSource` observables (`TreeDataTemplateNode.cs:135-208`) keyed by data item.
- **Concrete test cases:**
  - `Match(object? data)` (`DataTemplateNode.cs:40`, `TreeDataTemplateNode.cs:212`): returns `true` only when `data is T` (and `false` for `null` even when `T` is a reference type).
  - Build + detach lifecycle (`TemplateRegionBase.cs:26-49, 86-101`): building a control for item `x` invokes `inlayFactory` once; attaching the built control to a `StackPanel` or `ItemsControl` and then removing it fires `DetachedFromLogicalTree`, disposing the inlay exactly once and removing the instance from `_instances`.
  - Experimental per-frame `UpdateInstances()` vs standard `Update(invalidate)` (`DataTemplateNode.cs:76-106`, `TreeDataTemplateNode.cs:65-80, 234-258`): standard node runs inlay only on `Build` until `invalidate: true` clears `_instances` and increments `_version` (recreating `Template`); experimental node re-invokes `Update` on all live inlays every frame while keeping the original `Control` instance.
  - `TreeDataTemplateNodeBase.ChildrenSource` pass-through vs reconciled list (`TreeDataTemplateNode.cs:154-180`): when `children` implements `IList` and `INotifyCollectionChanged` (e.g., `AvaloniaList<TChild>`), `Push` forwards it directly and clears `_list`; when `children` is an immutable `Spread<TChild>`, `Push` reconciles `_list` in place via `ItemsReconciler.Sync` and skips `OnNext` on subsequent updates because `ReferenceEquals(current, Current)` stays true (mutations propagate via `_list.CollectionChanged`).
  - Reference-equality short-circuit (`TreeDataTemplateNode.cs:156-157`): passing the exact same `IReadOnlyList<TChild>` reference twice is a no-op; passing a newly allocated list with updated children updates `_list` in place.
  - `SelectItems` before `Build` and `DropIfIdle` cleanup (`TreeDataTemplateNode.cs:82-133, 182-207`): if Avalonia queries `ItemsSelector(item)` before `Build(item)` runs, `GetOrCreateSource` creates a `ChildrenSource` that replays `_list` on `Subscribe` and later receives children when `Build` calls `Push`; once both `Built <= 0` (detached) and all observers unsubscribe, `DropIfIdle` removes the key from `_childrenSources` (preventing memory leaks across collapsed/removed tree nodes).
  - Duplicate data items in a tree (`TreeDataTemplateNode.cs:43-63, 148-150`): two controls built for the same `item` increment `source.Built` to `2`; detaching one decrements `Built` to `1` and keeps `ChildrenSource` alive until the second control also detaches.
  - `DataTemplateSelectorNode` (`DataTemplateSelectorNode.cs:24-108`): first matching non-null template wins; `Fallback` used only when none match; `Holds` (`lines 58-69`) detects structural changes in `Spread<IDataTemplate?>` by reference equality; `ItemsSelector` (`lines 99-107`) delegates when the matched template is an `ITreeDataTemplate` and returns `null` otherwise.
- **Test seam needed:** Implement lightweight test doubles for `IDataTemplateInlay<T>` and `ITreeDataTemplateInlay<T, TChild>` (public interfaces at `DataTemplateNode.cs:9-12` and `TreeDataTemplateNode.cs:9-13`) and call `SetPatchInlayFactory` directly. `Avalonia.Headless` ensures `TreeView`/`ItemsControl` logical-tree attach/detach and `InstancedBinding` subscriptions behave identically to production.

---

### 5. Routed & Standard Event Listeners (`RoutedEventListener`, `StandardEventListenerBase`)
- **Priority:** High | **Harness:** `Headless`
- **What it does:** `RoutedEventListener<TControl, TArgs>` (`VL.Avalonia\src\Interactivity\RoutedEventListener.cs:14-137`), `RoutedEventListener<T>` (`lines 144-159`), and `RoutedEventListenerName<TArgs>` (`lines 166-208`) subscribe to Avalonia `RoutedEvent`s with configurable `RoutingStrategies` (`Direct`, `Bubble`, `Tunnel`) and `HandledEventsToo`, invoking a VL `Func<TControl, TArgs, bool>` callback that sets `args.Handled = true` when returning `true`. `StandardEventListenerBase<TControl, TArgs>` (`VL.Avalonia\src\Interactivity\StandardEventListenerBase.cs:8-50`) manages standard CLR event subscriptions across input changes and disposal.
- **Concrete test cases:**
  - Tunnel/Bubble/Direct routing & `Handled` propagation (`RoutedEventListener.cs:96-125`): raising a routed event on a child `Button` inside a `Border` invokes listener on `Border` during `Bubble`/`Tunnel`, sets `e.Handled = true` when `Handler` returns `true`, and only reaches a downstream listener if `handledEventsToo` is `true`.
  - Sender/args type filtering (`RoutedEventListener.cs:101-115`): if `args` is not `TArgs` or `sender` is not `TControl`, `Handler` is not called and no cast exception occurs.
  - Suspicious `Event` closure bug on `SetRoutedEvent` (`RoutedEventListener.cs:127-130, 151-158`): subscribe to `EventA` on `button`, then call `SetRoutedEvent(EventB)`—because `Event` is mutated *before* `_subscription.Disposable = Disposable.Empty` runs `target.RemoveHandler(Event, ...)`, `RemoveHandler` removes `EventB` instead of `EventA`, leaking `EventA`'s handler so raising `EventA` still fires!
  - Suspicious `ArgumentNullException` when clearing event (`RoutedEventListener.cs:129, 155-156, 177-184`): subscribe to `"Button.Click"` in `RoutedEventListenerName<RoutedEventArgs>`, then call `SetRoutedEvent(null)` or `SetRoutedEvent("NonExistent.Event")`—`Event` becomes `null`, and `_subscription` cleanup calls `target.RemoveHandler(null!, ...)`, throwing `ArgumentNullException`.
  - `"Owner.Name"` resolution (`RoutedEventListener.cs:188-207`): resolves `"Button.Click"` and `"Avalonia.Controls.Button.Click"` (`parts[^2]` and `parts[^1]`), returns `null` for `"Click"` (no dot) or whitespace, and verify ambiguity when two owners in different namespaces share `OwnerType.Name`.
  - `StandardEventListenerBase` target switching & disposal (`StandardEventListenerBase.cs:14-49`): switching `SetInput(control1)` → `SetInput(control2)` unsubscribes `control1` and subscribes `control2`; `Dispose()` unsubscribes `control2` and sets `_input = null`.
- **Test seam needed:** None (`RoutedEventListener<T>`, `RoutedEventListenerName<TArgs>`, and generated subclasses of `StandardEventListenerBase` are `public`). `Avalonia.Headless` provides visual/logical parent chains for tunnel/bubble routing.

---

### 6. Immutable Style Graph, Multi-Pin Style Setters, & Style Extensions (`Styles\*`)
- **Priority:** High | **Harness:** `Unit`
- **What it does:** `ImmutableSetter<T>` (`VL.Avalonia\src\Styles\ImmutableStyle.cs:17-57`), `ImmutableSelector` (`ImmutableSelector.cs:6-34`), `StyleExtensions` (`StyleExtensions.cs:6-33`), and `StyleSetterBase.cs` (`VL.Avalonia\src\Styles\StyleSetterBase.cs:17-454`) build chained immutable VL style descriptors (`IAvaloniaStyle`) and materialize them into `Avalonia.Styling.Style` instances via `StyledElement.TryUpdateStyles` (`VL.Avalonia\src\Extensions\StyledElementExtensions.cs:29-46`).
- **Concrete test cases:**
  - Downstream-wins setter deduplication (`ImmutableStyle.cs:23-56`, `StyleExtensions.cs:8-32`): chaining upstream `SetBackground(Red)` → downstream `SetBackground(Blue)` builds a `Style` from outer (downstream) to inner (upstream), and `TryAddSetter` (`StyleExtensions.cs:24-25`) skips duplicate `AvaloniaProperty` entries so `Blue` wins and `style.Setters.Count == 1`.
  - Per-owner `Transitions` materialization (`ImmutableStyle.cs:29-49`): an `ImmutableSetter<Spread<IAvaloniaTransition>>` builds a fresh `Avalonia.Animation.Transitions` collection per `StyledElement` owner and resolves property names against `owner.GetType()`.
  - `ImmutableSelector` wrapping (`ImmutableSelector.cs:13-33`): wraps upstream setters inside a child `Style(x => Selector)` added to `parentStyle.Children`; when `Selector` is `null`, attaches child style without selector.
  - Unknown property diagnostic (`StyleExtensions.cs:15-21`): `TryAddSetter` with an unregistered `propertyName` for `owner.GetType()` returns `false` without throwing.
  - Multi-pin setter partial defaults (`StyleSetterBase.cs:186-291`): `StyleSetterThicknessHV` with `horizontal = 10f, vertical = NoValue` produces `Thickness(10, 0, 10, 0)`; `StyleSetterCornerRadiusTLTRBRBL` with only `topLeft = 4f` produces `CornerRadius(4, 0, 0, 0)`.
  - Suspicious multi-pin "clear all pins" behaviour (`StyleSetterBase.cs:125-291`): setting `horizontal = 10f` on `StyleSetterThicknessHV` and then resetting `horizontal = NoValue` (with `vertical = NoValue`) sets `StyleValue = new Thickness(0, 0, 0, 0)` (`HasValue == true`) instead of `StyleValue = default` (`NoValue`), actively overriding theme padding/margin to `0` rather than removing the setter! Same issue in `StyleSetterSRT` (`lines 150-171`, sets identity transform instead of `NoValue`), `StyleSetterThicknessLTRB`, `StyleSetterCornerRadiusTB`, and `StyleSetterCornerRadiusTLTRBRBL`.
  - Suspicious 5 dead `StyleSetterBase<T>` classes in `Styles.cs`: verify `SetRenderTransformOrigin` (`Styles.cs:151`), `SetZIndex` (`Styles.cs:158`), `SetBorderThickness` (`Styles.cs:381`), `SetItemsSource<T>` (`Styles.cs:592`), and `SetDisplayMemberBinding` (`Styles.cs:607`) inherit `StyleSetterBase<T>` instead of `StyleSetter<T>`, meaning they expose **no `SetValue` method** and always leave `StyleValue == NoValue`.
- **Test seam needed:** None (`public` types; `new Button()` or `new Border()` works as `StyledElement` owner in plain `Unit` tests without `Headless`).

---

### 7. Skia Host TopLevel Input Routing, DPI Scaling, & Multi-Touch (`GammaTopLevelImpl`, `AvaloniaLayer`)
- **Priority:** High | **Harness:** `Headless`
- **What it does:** `GammaTopLevelImpl` (`VL.Avalonia.Skia\src\GammaTopLevelImpl.cs:22-405`) and `AvaloniaLayer` (`VL.Avalonia.Skia\src\AvaloniaLayer.cs:22-170`) implement Avalonia's `ITopLevelImpl` for vvvv's Skia renderer—translating VL mouse, keyboard, focus-lost, and multi-touch notifications into `RawInputEventArgs`, scaling client coordinates by DPI, compensating sub-viewport render offsets, and remapping recycled Stride touch IDs.
- **Concrete test cases:**
  - DPI scaling & client-size recalculation (`GammaTopLevelImpl.cs:44-72`, `AvaloniaLayer.cs:91-111`): `SetClientSize(new Size(800, 600))` followed by `SetScaling(2.0f)` fires `ScalingChanged(2.0)` and `Resized(new Size(400, 300), ...)`; `SetScaling(0.0f)` throws `ArgumentOutOfRangeException`; test negative/`NaN` scaling edge cases.
  - Render-offset compensation (`GammaTopLevelImpl.cs:93-122, 385-390`, `AvaloniaLayer.cs:124-134`): when rendered at viewport `(100, 50)` with `CompensateRenderOffset = true` (default), `Notify` subtracts `(100, 50)` before dividing by `_scaling`; when `CompensateRenderOffset = false` or using `SendNotification`, custom/raw coordinates pass through without subtracting `_renderOffset`.
  - Suspicious XOR mouse button modifier bug (`GammaTopLevelImpl.cs:191-197`): sending `MouseUpNotification(MouseButtons.Left)` *without* a prior `MouseDownNotification` (e.g., drag started outside the layer and released inside) executes `_inputModifiers ^= LeftMouseButton`, **setting** `LeftMouseButton` to `1` on all subsequent mouse-move events!
  - Suspicious key/mouse modifier clobbering (`GammaTopLevelImpl.cs:257-260`): holding `MouseButtons.Left` (`_inputModifiers == LeftMouseButton`) and pressing `Keys.ShiftKey | Keys.Shift` executes `_inputModifiers = keyCode.KeyData.ToModifier()`, wiping out `LeftMouseButton` mid-drag.
  - Multi-touch session ID remapping & synthetic mouse suppression (`GammaTopLevelImpl.cs:158-159, 186-187, 307-361`): recycled Stride touch ID `0` across two sequential `TouchDown`→`TouchUp` gestures receives distinct `RawPointerId`s (`1`, then `2`); while `_activeTouchIds.Count > 0`, `MouseDownNotification` and `LostFocusNotification` are suppressed and `notification.Handled` is set to `true`.
  - Suspicious stuck touch state on `TouchCancel` (`GammaTopLevelImpl.cs:322-336`, `KeyUtils.cs:62-75`): if a touch ends with a kind mapped to `RawPointerEventType.TouchCancel` (anything other than `TouchDown`/`TouchUp`/`TouchMove`), `switch (notification.Kind)` hits `default:` without removing `notification.Id` from `_activeTouchIds`, permanently muting all mouse input for the rest of the session.
- **Test seam needed:** Add `<InternalsVisibleTo Include="VL.Avalonia.Tests" />` to `VL.Avalonia.Skia\src\VL.Avalonia.Skia.csproj` because `GammaTopLevelImpl` is `sealed class` (internal) and `Notify`/`SendNotification`/`HandleNotification` are `internal`. Use `Avalonia.Headless` (or `AvaloniaInitializer.Init()`) to obtain a valid `Compositor` and `EmbeddableControlRoot`.

---

### 8. Legacy/Helper Channel Bindings & Command Glue (`ChannelTwoWayBinding`, `ChannelOptionalBinding`, `ChannelCommandBinding`, `CommandToChannel`)
- **Priority:** High | **Harness:** `Unit`
- **What it does:** `ChannelTwoWayBinding` (`VL.Avalonia\src\Helpers\ChannelTwoWayBinding.cs:10-172`), `ChannelOptionalBinding<T>` (`VL.Avalonia\src\Helpers\ChannelOptionalBinding.cs:9-76`), `ChannelCommandBindingBase<T>` (`VL.Avalonia\src\Helpers\ChannelCommandBinding.cs:8-56`), and `TChannelCommand<T>` (`VL.Avalonia\src\Helpers\CommandToChannel.cs:10-61`) provide older/alternative channel-to-Avalonia binding and `ICommand` adapters still public in `VL.Avalonia.Helpers`.
- **Concrete test cases:**
  - Suspicious external channel disposal & internal channel leak in `ChannelCommandBindingBase<T>` (`ChannelCommandBinding.cs:14, 21-27, 36-39`): constructor allocates `ChannelHelpers.CreateChannelOfType<T>()` (`_commandChannel`); calling `SetCommandChannel(externalChannel)` overwrites `_commandChannel` without disposing the constructor-allocated channel, and calling `Dispose()` calls `_commandChannel?.Dispose()`, **disposing the caller's external `IChannel<T>`**!
  - Suspicious `NotImplementedException` in `TChannelCommand<T>.CanExecute` (`CommandToChannel.cs:54-56`): assigning `TChannelCommand<T>` to `Button.Command` immediately crashes Avalonia with `NotImplementedException` when `Button` queries `CanExecute`; `Execute(null)` (`line 60`) also performs an unguarded `(T)parameter` cast.
  - Suspicious missing initial value replay & stale `IsBound` in `ChannelOptionalBinding<T>` (`ChannelOptionalBinding.cs:15, 60-75`): `SetChannel(channel)` calls `_control.Bind(_property, _channel)` without `.StartWith(_channel.Value)` (plain VL `Channel<T>` does not replay on subscribe, so `_control` ignores `channel.Value` until the next `OnNext`), and `Dispose()` disposes `_subscription` without setting `_subscription = null`, leaving `IsBound == true` after disposal!
  - `ChannelOptionalBinding` precedence (`ChannelOptionalBinding.cs:28-69`): `SetOptionalValue` writes only when `!IsBound`; detaching channel (`SetChannel(null)`) restores `_lastOptionalValue` if `HasValue` or calls `ClearValue`.
  - `ChannelTwoWayBinding` custom converter round-trip (`ChannelTwoWayBinding.cs:47-115`): verify two-way propagation with lossy float↔double converters does not enter an infinite `OnNext` ↔ `SetCurrentValue` oscillation (no `isBusy` guard, relies solely on `.DistinctUntilChanged()` and `!Equals`).
- **Test seam needed:** None (`ChannelTwoWayBinding`, `ChannelOptionalBinding<T>`, `ChannelCommandBindingUnit`, `ChannelCommandBinding<T>` are `public`; `TChannelCommand<T>` is `internal` and already accessible via `VL.Avalonia.csproj:29` `InternalsVisibleTo`).

---

### 9. Visual/Logical Control Reparenting & Runtime Warning Lifecycle (`ReparentingHelper` + Call Sites)
- **Priority:** High | **Harness:** `Headless`
- **What it does:** `ReparentingHelper.DetachFromParent` (`VL.Avalonia\src\Helpers\ReparentingHelper.cs:13-69`) is invoked whenever a `Control` is placed into a `Panel` (`PanelNodeBase.cs:37-40`), `ContentControl` (`ContentControlNodeBase.cs:36-38`), `Decorator` (`DecoratorNodeBase.cs:35-38`), or `ToolTip` (`ToolTip.cs:139-142`) to prevent Avalonia's `"Control already has a visual parent"` crash, while posting a 9-second auto-expiring persistent warning to `NodeContext`.
- **Concrete test cases:**
  - Parent-type switch coverage (`ReparentingHelper.cs:27-49`): detaches `control` cleanly when its current `Parent` is a `Panel` (`StackPanel`), `ContentControl` (`Button`), `ContentPresenter`, `Decorator` (`Border`), `Viewbox`, or direct-items `ItemsControl`, leaving `control.Parent == null` so adding it to a new parent succeeds.
  - Non-matching `ContentControl` / `Decorator` guard (`ReparentingHelper.cs:32-42`): if `parent` is a `ContentControl` whose `Content` is no longer `control`, `Content` is not nulled out.
  - Unparented fast path (`ReparentingHelper.cs:23-25`): when `control.Parent is null`, returns immediately without calling `AddPersistentMessage`.
  - Suspicious crash when previous parent is an `ItemsControl` bound via `ItemsSource` (`ReparentingHelper.cs:44-46`): when `control` was placed inside an `ItemsControl` whose `ItemsSource` is set (e.g., via `ItemsSourceSync`), `itemsControl.Items.Remove(control)` throws `InvalidOperationException` because `ItemCollection` is read-only while `ItemsSource` is active!
  - Warning disposal (`ReparentingHelper.cs:54-68`): `EnqueueReparentWarning` calls `nodeContext.AddPersistentMessage(MessageSeverity.Warning, ...)` and disposes the returned `IDisposable` after `MessageLifetime` (verify behaviour with `NodeContext.Default` when running outside vvvv editor).
- **Test seam needed:** Make `MessageLifetime` configurable or `internal` (or extract a `TimeSpan` overload on `DetachFromParent`) so unit tests do not have to wait 9 real seconds to verify `message.Dispose()`. Pass `NodeContext.Default` in tests (`Avalonia.Headless` ensures `ContentPresenter` / visual-logical parent pointers match runtime).

---

### 10. CSS-Like Selector String Parser (`SelectorHelper`, `StyleSelector`)
- **Priority:** Medium | **Harness:** `Unit`
- **What it does:** `SelectorHelper` (`VL.Avalonia\src\Helpers\SelectorHelper.cs:17-160`) uses reflection to instantiate Avalonia's internal `Avalonia.Markup.Parsers.SelectorParser` (`lines 74-93`) with a custom `(xmlns, typeName) => Type` resolver (`lines 30-68`), caching the parser instance per resolver reference (`lines 114-131`), and powers `StyleSelector` (`VL.Avalonia\src\Styles\StyleSelector.cs:12-71`).
- **Concrete test cases:**
  - Standard selector expressions (`SelectorHelper.cs:139-160`): parses `"Button"`, `"Button.primary:pointerover"`, `"Border > TextBlock#title"`, and `"ListBoxItem:selected /template/ ContentPresenter"` into non-null `Avalonia.Styling.Selector` objects.
  - Built-in `_defaultTypeResolver` namespace coverage (`SelectorHelper.cs:30-68`): resolves types across `Avalonia.Controls` (`Button`), `Avalonia.Controls.Primitives` (`ToggleButton`, `TemplatedControl`), `Avalonia.Controls.Shapes` (`Rectangle`), and `Avalonia.Controls.Presenters` (`ContentPresenter`).
  - Unknown type / invalid selector error propagation (`SelectorHelper.cs:65-67, 152`): passing `"NonExistentControl"` or malformed syntax (`"Button["`) wraps exceptions in `TargetInvocationException` via `_parseMethod.Invoke` (`line 152`)—verify `StyleSelector.SetSelector` (`StyleSelector.cs:25-51`) behaviour (currently unguarded!).
  - Custom & global type resolvers (`SelectorHelper.cs:99-131`): per-call `typeResolver` overrides `RegisterTypeResolver`, and changing resolver invalidates `_parserInstance`; `RegisterTypeResolver(null!)` throws `ArgumentNullException`.
  - Assembly pre-load edge case (`SelectorHelper.cs:83-86`): if `Avalonia.Markup` assembly has not yet been loaded into `AppDomain.CurrentDomain` before first `ParseSelector` call, `.First(a => a.GetName().Name == "Avalonia.Markup")` throws `InvalidOperationException` ("Sequence contains no matching element")!
- **Test seam needed:** Ensure a public `Avalonia.Markup` type is referenced in test setup (or test cold-start assembly load explicitly); add an internal reset helper if testing `RegisterTypeResolver` global state across tests.

---

### 11. Multi-Selection Synchronization & Tree Container Expansion (`SelectingItemsControlSelectedItemsHandler`, `TreeViewSelectedItemsHandler`, `TreeViewNodeBase`)
- **Priority:** Medium | **Harness:** `Headless`
- **What it does:** `SelectingItemsControlSelectedItemsHandler<TControl, TValue>` (`VL.Avalonia\src\Controls\Base\Collections\SelectingItemsControlSelectedItemsHandler.cs:10-55`), `ListBoxSelectedItemsHandler<T>` (`VL.Avalonia\src\Controls\Collections\ListBoxSelectedItemsHandler.cs:9-23`), and `TreeViewSelectedItemsHandler<T>` (`VL.Avalonia\src\Controls\Collections\TreeViewSelectedItemsHandler.cs:11-57`) project multi-selection changes from `ListBox` and `TreeView` into VL `Spread<T>` outputs. `TreeViewNodeBase<TControl, TValue>` (`VL.Avalonia\src\Controls\Collections\TreeViewNode.cs:20-83`) also manages `SelectedItemChannel`, `SelectedItemsChannel`, and recursive `AutoExpand` on `ContainerPrepared`.
- **Concrete test cases:**
  - Multi-select delta tracking (`ListBoxSelectedItemsHandler.cs:13-22`, `TreeViewSelectedItemsHandler.cs:46-55`): selecting `[A, B]` then deselecting `A` updates `Output` spread to `[B]`; non-`T` items in heterogeneous lists are filtered by `OfType<T>()`.
  - Suspicious missing `IDisposable` interface (`SelectingItemsControlSelectedItemsHandler.cs:10, 41-45`, `TreeViewSelectedItemsHandler.cs:11, 39-43`): both classes define `public virtual void Dispose()` **without `: IDisposable`**, so VL runtime never disposes them on node deletion, leaking `SelectionChanged` handlers on long-lived controls!
  - Suspicious stale `_output` & missed pre-selection on `SetInput` (`SelectingItemsControlSelectedItemsHandler.cs:21-38`, `TreeViewSelectedItemsHandler.cs:21-37`): if `listBox1` has `[A]` selected and `SetInput(null)` or `SetInput(emptyListBox2)` is called, `Output` continues returning `[A]`; conversely, if `listBox1` already had `SelectedItems = [A]` *before* `SetInput(listBox1)` was called, `Output` stays `Spread<T>.Empty` until the next `SelectionChanged` event!
  - `TreeViewNodeBase.SetAutoExpand` (`TreeViewNode.cs:45-64`): when `autoExpand = true`, already-realized `TreeViewItem` containers and nested child `TreeViewItem`s expand recursively as `ContainerPrepared` fires; toggling `autoExpand` to `false` detaches `OnContainerPrepared` so newly materialized items remain collapsed.
  - `TreeViewNodeBase.SetSelectedItemsChannel` (`TreeViewNode.cs:41-42`): verify `OneWayBinding<IList>` behaviour on `TreeView.SelectedItemsProperty` (which mutates the same `AvaloniaList` instance in place rather than replacing the `IList` property reference!).
- **Test seam needed:** `Avalonia.Headless` so `ListBox` and `TreeView` realize item containers (`ContainerPrepared`) and fire `SelectionChanged`.

---

### 12. Attached Property Nodes & `FlexValueHelper` Sanitization (`AttachedPropertyBase`, `*AttachedProperties`, `AttachedFlyout`, `ToolTip`)
- **Priority:** Medium | **Harness:** `Unit`
- **What it does:** `AttachedPropertyBase<T>` (`VL.Avalonia\src\Controls\Base\AttachedProperty\AttachedPropertyBase.cs:7-24`) and concrete wrappers in `FlexPanelAttachedProperties.cs` (`lines 11-244`), `GridAttachedProperties.cs` (`lines 9-196`), `DockPanelAttachedProperties.cs`, `CanvasAttachedProperties.cs`, `RelativePanelAttachedProperties.cs`, `AttachedFlyout.cs` (`lines 11-76`), and `ToolTip.cs` (`lines 17-338`) attach layout/flyout/tooltip properties to an upstream `Control` and sanitize invalid floats (notably `FlexValueHelper` at `FlexPanelAttachedProperties.cs:217-244`).
- **Concrete test cases:**
  - `FlexValueHelper` sanitization (`FlexPanelAttachedProperties.cs:217-244`):
    - `ConvertNonNegative`: returns `0.0` for negative values (`-5f`), `null` for `NaN`/`PositiveInfinity`/`NegativeInfinity` (triggering `ClearValue` in generated setter!), and exact `double` for valid floats.
    - `ConvertShrink`: returns `1.0` (CSS flex-shrink default) for `NaN`/infinite, `0.0` for negative, and `(double)value` otherwise.
    - `ConvertBasis`: returns `FlexBasis.Auto` when `kind` is `NoValue` or `FlexBasisKind.Auto`, or when `value` is `NoValue`/`NaN`/infinite; clamps negative `value` to `0.0` for `Absolute` and `Relative`.
  - Suspicious stale attached properties when `_input` switches (`AttachedPropertyBase.cs:12-20`, `AttachedFlyout.cs:17-25`, `ToolTip.cs:33-48`): setting `Grid.Row = 2` on `controlA` and then calling `SetInput(controlB)` updates `controlB` to row `2` **without clearing `Grid.RowProperty` on `controlA`**; in `ToolTipWrapper`, `SetInput(controlB)` clears `ToolTip.TipProperty` on `controlA` (`line 37`) but leaves `Placement`, `HorizontalOffset`, `VerticalOffset`, `ShowDelay`, `BetweenShowDelay`, and `ShowOnDisabled` dirty on `controlA`.
  - Suspicious `Optional<Control>` with `null` value (`GridAttachedProperties.cs:36-41`, `RelativePanelAttachedProperties.cs:35-40`): passing `new Optional<Control>(null!)` (`HasValue == true`, `Value == null`) bypasses `if (_input.HasNoValue) return;` and throws `NullReferenceException` / `ArgumentNullException` on `_input.Value.ClearValue(...)` or `Grid.SetRow(null!, ...)`.
  - Suspicious `AttachedFlyoutWrapper` leaked channel subscription (`AttachedFlyout.cs:44-61`): `SetShowAttachedFlyoutChannel` calls `_showAttachedFlyoutChannel.Subscribe(...)` (`line 52`) without storing or disposing the `IDisposable`, and `AttachedFlyoutWrapper` does not implement `IDisposable`—switching channels or deleting the node leaks subscriptions permanently.
- **Test seam needed:** `FlexValueHelper` is `internal static` (`FlexPanelAttachedProperties.cs:217`), already accessible to `VL.Avalonia.Tests` via `InternalsVisibleTo`. Pass `NodeContext.Default` when testing `ToolTipWrapper`.

---

### 13. Animation Wrappers: Easing Curves, Runtime Property Transitions, & Page Transitions (`Easings`, `TransitionBaseWrapper`, `CompositePageTransition`, `AnimatableNodeBase`)
- **Priority:** Medium | **Harness:** `Unit`
- **What it does:** `Easings.cs` (`VL.Avalonia\src\Animation\Easings.cs:10-106`) wraps 28 Avalonia `Easing` curves; `TransitionBaseNodeBase<T>` (`VL.Avalonia\src\Animation\Transitions\TransitionBaseWrapper.cs:10-83`) resolves a target `AvaloniaProperty` by string name against each control owner (`AnimatableNodeBase.SetTransitions`, `ControlNodeBase.cs:34-61`); `CompositePageTransitionWrapper` (`VL.Avalonia\src\Animation\PageTransitions\CompositePageTransition.cs:9-40`) combines multiple `IPageTransition` instances.
- **Concrete test cases:**
  - Suspicious copy-paste bug across **18 easing wrappers** (`Easings.cs:18-105`): verify `Output.GetType()` (and `Output.Ease(0.25)` vs `0.75`) for every wrapper in `Easings.cs`—currently **all 18** `*EaseInOutWrapper` and `*EaseOutWrapper` classes (`Back`, `Bounce`, `Circular`, `Cubic`, `Elastic`, `Exponential`, `Quadratic`, `Quartic`, `Quintic`, `Sine`) inherit `EasingWrapperBase<*EaseIn>` instead of `<*EaseInOut>` / `<*EaseOut>`!
  - `TransitionBaseNodeBase.TryBuildTransition` (`TransitionBaseWrapper.cs:62-82`): resolves `"Opacity"` on a `Border` to `Visual.OpacityProperty` and returns `true`; returns `false` when `Property` is `NoValue`, empty, or not registered on `owner.GetType()`.
  - Suspicious shared mutable `TransitionBase` instance (`TransitionBaseWrapper.cs:29, 77-80`): attaching the same `DoubleTransitionWrapper` (`Property = "Width"`) to two controls or mutating `Duration`/`Property` mutates the single `_output` instance in place; if two controls resolve `"Background"` to different owner properties (`Border.BackgroundProperty` vs `Panel.BackgroundProperty`), the second `TryBuildTransition` overwrites `_output`'s `PropertyProperty` for the first control!
  - Suspicious missing field assignment in `CompositePageTransitionWrapper.SetPageTransitions` (`CompositePageTransition.cs:20-39`): `_pageTransitions` is never assigned (`_pageTransitions = pageTransitions;` is missing), so calling `SetPageTransitions` with the same `Spread<IPageTransition>` on two consecutive frames reallocates a new `List<IPageTransition>` every single frame!
- **Test seam needed:** None (`public` classes; `Border` and `Panel` instances work without `Headless`).

---

### 14. Transform Decomposition, Angle Units, & Math/Color Conversions (`TransformOperationsHelper`, `ControlNodeBase.SetRenderTransform`, `ColorExtensions`, `MathExtensions`, `Effects`)
- **Priority:** Medium | **Harness:** `Unit`
- **What it does:** `TransformOperationsHelper` (`VL.Avalonia\src\Helpers\TransformOperationsHelper.cs:9-26`), `VisualNodeBase.SetRenderTransform` (`VL.Avalonia\src\Controls\Base\Control\ControlNodeBase.cs:162-183`), `SetRenderTransformAnimatable` (`Styles.cs:124-145`), `ColorExtensions` (`VL.Avalonia\src\Extensions\ColorExtensions.cs:8-36`), `MathExtensions` (`VL.Avalonia\src\Extensions\MathExtensions.cs:9-111`), and `DropShadowDirectionEffectWrapper` (`VL.Avalonia\src\Media\Effects.cs:78-103`) convert Stride/VL math types (`Matrix`, cycles `float`, `Color4`, `Vector2`, `RectangleF`) into Avalonia primitives.
- **Concrete test cases:**
  - Suspicious 57.3× rotation unit mismatch (`ControlNodeBase.cs:168-175` vs `Styles.cs:129-138` vs `TransformOperationsHelper.cs:19-20`): `TransformOperations.Builder.AppendRotate(double)` expects **radians**. Passing a 90° (`π/2` rad) Z-rotation matrix into `VisualNodeBase.SetRenderTransform` calls `MathUtil.RadiansToDegrees(roll)` (`90.0`) and passes `90.0` *radians* (~5156.6°) to `AppendRotate`, whereas `SetRenderTransformAnimatable` (`Styles.cs:135`) passes `roll` (`π/2` rad) directly!
  - `TransformSRT` cycle conversion (`TransformOperationsHelper.cs:11-25`): `rotation = 0.25f` (quarter turn in VL cycles) produces `π/2` radians (`AppendRotate(Math.PI / 2)`), `scale = (2, 3)` scales X/Y, `translation = (10, -20)` translates X/Y, and all-`NoValue` produces identity.
  - Suspicious infinite recursion in `ColorExtensions.ToColor(this Color? color)` (`ColorExtensions.cs:33-34`): calling `((Avalonia.Media.Color?)Colors.Red).ToColor()` calls `color.ToColor()` on `Color?` instead of `color.Value.ToColor()`, immediately crashing with **`StackOverflowException`**!
  - Out-of-range HDR `Color4` clamping (`ColorExtensions.cs:10-20`): passing `new Color4(1.5f, -0.2f, 0.5f, 1.0f)` into `ToColor()` performs unchecked `(byte)(channel * 255)` casts (`(byte)382 == 126`, `(byte)-51 == 205`) instead of clamping to `[0, 255]`.
  - Suspicious inverted `_direction.HasValue` check in `DropShadowDirectionEffectWrapper.SetDirection` (`Media\Effects.cs:83-101`): calling `SetDirection(0.25f)` on a fresh node checks `if (_direction.HasValue)` (which is `false` because `_direction` hasn't been assigned yet!), enters `else`, and calls `ClearValue` instead of setting `90.0`—and calling `SetDirection(0.25f)` on frame 2 hits `_direction != direction == false`, so `Direction` **can never be set on first connection**! Conversely, clearing `SetDirection(NoValue)` after a value was set enters `if (_direction.HasValue)` and sets `0.0` instead of calling `ClearValue`!
  - `MathExtensions` conversions (`MathExtensions.cs:11-110`): `FromRect`/`ToRect`, `ToThickness` uniform vs H/V vs L/T/R/B order, `ToCornerRadius`, and `ToRelativePoint`/`ToRelativeRect`.
- **Test seam needed:** Pass `NodeContext.Default` to instantiate a concrete `ControlNodeBase` subclass (e.g., `BorderNode` or dummy subclass) when testing `VisualNodeBase.SetRenderTransform`.

---

### 15. Control Wrapper Disposal, Type-Converting Input Nodes, & `Grid` Definitions (`NumericUpDownNode`, `NumberFieldNode`, `DatePickerNode`, `AutoCompleteBoxNode`, `MenuItemNodeBase`, `SplitButtonNode`, `GridNodeBase`)
- **Priority:** Medium | **Harness:** `Unit`
- **What it does:** Specialized control wrappers add custom value conversions (`float`/`int`/`TValue` ↔ `decimal?` in `NumericUpDownNode.cs:15-169` and `NumberFieldNode.cs:16-153`; `DateTimeOffset?` in `DatePickerNode.cs:16-123`), own multiple channel bindings requiring deterministic `Dispose()` (`AutoCompleteBoxNode.cs:20-192`, `MenuItemNodeBase.cs:17-114`), wire `SplitButton` properties (`SplitButtonNode.cs:14-60`), and synchronize `Grid` row/column definitions (`GridNodeBase.cs:14-89`).
- **Concrete test cases:**
  - `NumericUpDown` / `NumberField` numeric conversions (`NumericUpDownNode.cs:83-168`, `NumberFieldNode.cs:36-153`): `null` `decimal?` maps to `0f` / `0` in non-nullable Float/Int nodes; `Math.Round` rounds `2.6m` to `3` in Integer node; `NumberFieldAdvancedExperimentalNode<TValue>` default converters handle `double`, `int?`, non-convertible custom structs (returning `default` / `null` without throwing), and `Decimal.MaxValue` overflow into `int` (catching `OverflowException`).
  - Suspicious `AutoCompleteBoxNodeBase.Dispose` leak (`AutoCompleteBoxNode.cs:33-53, 183-191`): `Dispose()` disposes `_textBinding`, `_selectedItemBinding`, and `_itemsSync`, **omitting `_isDropDownOpenBinding.Dispose()`**—verify `IsDropDownOpen` changes on `_output` after `node.Dispose()` still push to `isDropDownOpenChannel`.
  - Suspicious `MenuItemNodeBase` completely missing `Dispose()` override (`MenuItemNodeBase.cs:17-36`): `MenuItemNodeBase<T>` creates `_commandBinding`, `_isSelectedBinding`, `_isSubMenuOpenBinding`, and `_isCheckedBinding`, declares `: IDisposable`, and never overrides `Dispose()`, leaking all 4 bindings!
  - Suspicious wrong `AvaloniaProperty` owner on `SplitButtonNodeBase` (`SplitButtonNode.cs:45-60` vs `SplitButtonExtensions.cs:38-58`): `SplitButtonNodeBase` uses `[ImplementProperty(typeof(Button), nameof(Button.HotKeyProperty))]` and `[ImplementProperty(typeof(Button), nameof(Button.FlyoutProperty))]`, but `SplitButton` inherits `ContentControl` (not `Button`) and registers its own `SplitButton.FlyoutProperty` / `SplitButton.HotKeyProperty`—calling `SetFlyout` sets `Button.FlyoutProperty` while `node.Output.Flyout` remains `null`!
  - `GridNodeBase` row/column definition sync (`GridNodeBase.cs:19-88`, `ColumnDefinitionNode.cs:8-63`, `RowDefinitionNode.cs:8-63`): updating `SetColumnDefinitions` / `SetRowDefinitions` replaces definitions cleanly, skips `null` entries, clears definitions when spread is `null`, and parses `GridLength` (`Auto`, `Star`, `Pixel`).
- **Test seam needed:** Pass `NodeContext.Default` to node constructors; all classes are `public`.

---

### 16. Custom Value Controls Interaction State Machines (`NumberField`, `EditableSlider`, `ResourceLoader`)
- **Priority:** Medium | **Harness:** `Headless`
- **What it does:** `NumberField` (`VL.Avalonia.Custom\src\Controls\Value\NumberField.cs:9-171`) and `EditableSlider` (`VL.Avalonia.Custom\src\Controls\Value\EditableSlider.cs:8-132`) are custom templated controls supporting drag-to-scrub (`NumberField`) and middle-click-to-type inline editing (`IsEditing`) with `Enter` commit, `Escape` rollback, and `TopLevel` pointer-outside dismissal, styled via `ResourceLoader.IncludeCustomResources` (`VL.Avalonia.Custom\src\Resources\ResourceLoader.cs:9-52`).
- **Concrete test cases:**
  - `ResourceLoader.IncludeCustomResources` (`ResourceLoader.cs:13-51`): throws `ArgumentNullException` on `null` app; loads `Resources.axaml` and `Styles.axaml` into `app.Resources.MergedDictionaries` and `app.Styles`; second call is idempotent (`_isLoaded` guard—note static `_isLoaded` means a *second* `Application` instance in tests won't receive resources!).
  - `NumberField` horizontal drag scrubbing (`NumberField.cs:41-77`): left-pressing `PART_ValueButton` and moving pointer `+100px` in X increments `Value` by `1.0m` (`offset.X * 0.01`); when `Value` starts as `null`, `Convert.ToDecimal(null)` starts from `0m`; while `IsEditing == true`, drag is ignored.
  - Middle-click edit mode, `Enter` commit & `Escape` rollback (`NumberField.cs:111-124, 155-170`, `EditableSlider.cs:68-81, 97-111, 128-131`): middle-button release enters `IsEditing = true` and records `oldValue`; pressing `Escape` restores `oldValue` (`NumberField.Value = oldValue`; `EditableSlider` sets `InputValue.Text = oldValue.ToString()`, note culture sensitivity and missing `oldValue` capture in `EditableSlider.Button_OnPointerReleased` at `line 104`!); pressing `Enter` exits `IsEditing`.
  - Click-outside dismissal (`NumberField.cs:79-99, 126-153`, `EditableSlider.cs:36-56, 83-95, 113-126`): exiting `PART_TextBox` while `IsEditing` attaches `TopLevel` tunnel/bubble pointer handlers so clicking outside exits edit mode and marks `e.Handled = true`, while re-entering `PART_TextBox` removes the `TopLevel` handlers.
  - Template re-application (`NumberField.cs:11-39`, `EditableSlider.cs:10-31`): verify missing null-checks on `PART_ValueButton` / `PART_MainBorder` if a custom minimal template omits a part, and duplicate handler registration if `OnApplyTemplate` runs twice.
- **Test seam needed:** Add `<InternalsVisibleTo Include="VL.Avalonia.Tests" />` to `VL.Avalonia.Custom\src\VL.Avalonia.Custom.csproj` if inspecting internal state, and run under `Avalonia.Headless` with `ResourceLoader.IncludeCustomResources(Application.Current!)` inside a headless `Window` (`TopLevel`).

---

### 17. WinForms/Stride Key & Modifier Translation (`KeyUtils`, `KeyGesture`, `CursorNode`)
- **Priority:** Low | **Harness:** `Unit`
- **What it does:** `KeyUtils` (`VL.Avalonia.Skia\src\KeyUtils.cs:9-758`) translates WinForms/VL `Keys`, `MouseButtons`, and `TouchNotificationKind` enums into Avalonia `Key`, `PhysicalKey`, `RawInputModifiers`, `RawPointerEventType`, and key symbols; `KeyGestureNodes` (`VL.Avalonia\src\Input\KeyGesture.cs:8-66`), `KeyGestureExtensions` (`KeyGestureExtensions.cs:6-13`), and `CursorNode` (`CursorNode.cs:8-35`) wrap Avalonia input gestures and cursors.
- **Concrete test cases:**
  - Modifier stripping (`KeyUtils.cs:11-21, 77-80, 408-410`): `(Keys.C | Keys.Control | Keys.Shift)` produces `RawInputModifiers.Control | RawInputModifiers.Shift`, `ToKey() == Key.C`, and `ToPhysicalKey() == PhysicalKey.C`.
  - Suspicious missing generic modifier keys in `KeyUtils.ToKey` (`KeyUtils.cs:77-406` vs `469-483`): WinForms/Stride key events report `Keys.ShiftKey`, `Keys.ControlKey`, and `Keys.Menu` when pressing Shift/Ctrl/Alt—`ToPhysicalKey()` maps them to `ShiftLeft`/`ControlLeft`/`AltLeft`, but `ToKey()` omits all three (only handling `LShiftKey`/`RShiftKey`/`LControlKey`/`RControlKey`/`LMenu`/`RMenu`), returning `Key.None`!
  - `MouseButtons.ToEventType` (`KeyUtils.cs:39-60`): maps single buttons for `isUp = false/true`, and falls back to `RawPointerEventType.Move` when multiple mouse buttons are combined (`MouseButtons.Left | MouseButtons.Right`)—verify multi-button press/release behaviour!
  - `KeyGesture.Parse` & `ToKeyModifiers` (`KeyGesture.cs:8-65`, `KeyGestureExtensions.cs:8-12`): `"Ctrl+Shift+S"` parses and splits back into `(Key.S, KeyModifiers.Control | KeyModifiers.Shift)`; invalid gesture string throws `FormatException`; `RawInputModifiers` masks out mouse-button flags via `(KeyModifiers)(modifiers & RawInputModifiers.KeyboardMask)`.
- **Test seam needed:** `KeyUtils` is `internal static` in `VL.Avalonia.Skia`—covered once `<InternalsVisibleTo Include="VL.Avalonia.Tests" />` is added to `VL.Avalonia.Skia.csproj`.

---

### 18. Skia Custom Draw Operations, Aspect Ratio Mapping, & Notification Bridge (`SkiaMediaDrawingOperationBase`, `SkiaExtensions`, `SkiaUtils`, `SkiaMediaControls`, `CallerInfoHook`)
- **Priority:** Low | **Harness:** `Unit`
- **What it does:** `SkiaImageDrawingOperation`, `SkiaPictureDrawingOperation`, and `SkiaLayerDrawingOperation` (`VL.Avalonia\src\Skia\SkiaMediaDrawingOperationBase.cs:16-268`) render `SKImage`, `SKPicture`, and `VL.Skia.ILayer` into Avalonia's `ISkiaSharpApiLeaseFeature` canvas using `AspectRatioUtils.FixAspectRatio`, `SkiaExtensions.CreateMatrixFromPoints` (`VL.Avalonia\src\Extensions\SkiaExtensions.cs:10-46`), and `SkiaUtils.IsDisposed` (`VL.Avalonia\src\Skia\SkiaUtils.cs:6-15`), while `SkiaLayerControlWrapper` (`VL.Avalonia\src\Controls\SkiaMediaControls.cs:115-219`) and `CallerInfoHook` (`VL.Avalonia.Skia\src\CallerInfoHook.cs:10-58`) forward input notifications.
- **Concrete test cases:**
  - `SkiaUtils.IsDisposed` `[UnsafeAccessor]` (`SkiaUtils.cs:8-14`): returns `false` on a live `SKBitmap`/`SKImage` and `true` after `.Dispose()` without throwing `MissingMethodException` against SkiaSharp 2.88.8.
  - Suspicious unbalanced `canvas.Save()` on disposed `SKImage` (`SkiaMediaDrawingOperationBase.cs:61-83`): when `Image` is non-null and `Image.IsDisposed()` is `true`, `Render` calls `canvas.Save()` (`line 61`) and then `return;` (`line 66`) **before `canvas.Restore()`** (`line 82`), corrupting `SKCanvas.SaveCount`!
  - `CreateMatrixFromPoints` (`SkiaExtensions.cs:27-44`): maps `(0, 0)–(w, h)` to target quad `(TopLeft, TopRight, BottomLeft)`; test zero `width` or `height` (`0f` produces `NaN`/`Infinity` matrix scale).
  - `SkiaLayerDrawingOperation` viewport/transform setup (`SkiaMediaDrawingOperationBase.cs:196-256`): with explicit `LayerBounds` vs `Layer.Bounds` vs `null` bounds, translates/scales canvas and passes `CallerInfo` with `TotalMatrix` and `ViewportBounds` to `Layer.Render`; test `layerSize.X == 0` division-by-zero edge case (`lines 213-214`).
  - `SkiaLayerControlWrapper.SetNotificationsSource` & `CallerInfoHook` (`SkiaMediaControls.cs:126-150, 215-218`, `CallerInfoHook.cs:32-57`): forwards `INotification` with `_callerInfo.Value ?? CallerInfo.Default` to `_layer`, unsubscribes when `notificationsSource` becomes `NoValue` or on `Dispose()` (note `SkiaLayerControlWrapper.Dispose` at `line 215` hides `ControlNodeBase.Dispose` instead of `override` and omits `base.Dispose()`!).
- **Test seam needed:** Create a 15-line test fake implementing `ISkiaSharpApiLeaseFeature` / `ISkiaSharpApiLease` backed by `SKSurface.Create(new SKImageInfo(100, 100))` so `Render` can be unit-tested deterministically without `Avalonia.Headless`.

---

### 19. Gamma Dispatcher Clock/Timer & Runtime XAML Fluent Palette Loader (`GammaDispatcherImpl`, `FluentThemeHelper`)
- **Priority:** Low | **Harness:** `Unit` (`GammaDispatcherImpl`) / `Headless` (`FluentThemeHelper`)
- **What it does:** `GammaDispatcherImpl` (`VL.Avalonia.Skia\src\GammaDispatcherImpl.cs:7-57`) implements Avalonia's `IDispatcherImpl` on top of VL's `IClock`, `SynchronizationContext`, and `System.Threading.Timer`; `FluentThemeHelper.LoadFluentEditorTheme` (`VL.Avalonia.Skia\src\FluentThemeHelper.cs:9-74`) parses raw XAML `<FluentTheme>` snippets from the Fluent Theme Editor, injects missing XML namespaces, extracts `Light`/`Dark` `ColorPaletteResources`, and adds the configured `FluentTheme` to `Application.Styles`.
- **Concrete test cases:**
  - Suspicious 1-second clock truncation bug in `GammaDispatcherImpl.Now` (`GammaDispatcherImpl.cs:18`): `_clock.Time.Seconds` is a `double` (e.g., `1.750` seconds), and `(long)_clock.Time.Seconds * 1000` casts to `long` *before* multiplying by `1000`, returning `1000` instead of `1750`! Verify `Now` and `UpdateTimer(dueTimeInMs)` interval clamping (`lines 41-48`).
  - Thread affinity & signaling (`GammaDispatcherImpl.cs:20, 50-56`): `CurrentThreadIsLoopThread` is `true` only on `mainThread`; `Signal()` posts `Signaled` invocation through `SynchronizationContext.Post`.
  - `FluentThemeHelper.LoadFluentEditorTheme` (`FluentThemeHelper.cs:11-73`): parses `<FluentTheme>` both with and without `xmlns=` attributes, populates `fluentTheme.Palettes[ThemeVariant.Light]` and `[ThemeVariant.Dark]` while ignoring unknown `x:Key` values, and wraps malformed XML in `InvalidOperationException`.
- **Test seam needed:** `InternalsVisibleTo` on `VL.Avalonia.Skia.csproj` for `GammaDispatcherImpl` (`internal class`) with a fake `IClock` and recording `SynchronizationContext`; `Avalonia.Headless` for `FluentThemeHelper` (`AvaloniaRuntimeXamlLoader.Parse<ColorPaletteResources>`).

---

### 20. Property/Event/Resource Introspection & `StyledElement` Class Parsing (`PropertyInspector`, `RoutedEventInspector`, `TryGetResource`, `StyledElementExtensions`)
- **Priority:** Low | **Harness:** `Unit`
- **What it does:** `PropertyInspector` (`VL.Avalonia\src\PropertyInsprctor.cs:12-79`), `RoutedEventInspector` (`VL.Avalonia\src\RoutedEventInspector.cs:10-47`), and `TryGetResource` (`VL.Avalonia\src\TryGetResource.cs:11-56`) inspect registered `AvaloniaProperty` values, `RoutedEvent` metadata, and control/application resource dictionaries; `StyledElementExtensions.TryUpdateClasses` (`VL.Avalonia\src\Extensions\StyledElementExtensions.cs:8-27`) parses space/comma-delimited CSS class strings onto controls.
- **Concrete test cases:**
  - `TryUpdateClasses` parsing & reset (`StyledElementExtensions.cs:10-27`): `"primary, large  accent"` populates `["primary", "large", "accent"]`; updating to `"secondary"` clears previous classes first; `null` or `""` clears `element.Classes`.
  - `PropertyInspector` & `RoutedEventInspector` (`PropertyInsprctor.cs:19-40`, `RoutedEventInspector.cs:17-37`): returns sorted property/event descriptors for a `Button` (`IncludeInherited` / registered properties and routed events).
  - Suspicious stale output on disconnected `Optional` input (`PropertyInsprctor.cs:19-39`, `TryGetResource.cs:22-50`): when `input` transitions from `HasValue` back to `NoValue` (or `input.Value == null` in `PropertyInspector`), `_output` (and `IsFound` in `TryGetResource`) is **not reset**, continuing to output stale values from the previous control/key!
  - `TryGetResource` type filtering (`TryGetResource.cs:29-46`): returns `(IsFound = true, Output = brush)` when resource matches `T`, and `(IsFound = false, Output = default)` when key exists with an incompatible type or is absent.
- **Test seam needed:** None (`public` classes; testing `Application.Current` fallback in `TryGetResource` line 29 can set a minimal `Application` or run under `Headless`).

---

## Suspicious code found — status

All 21 items were verified against the source. Real bugs were fixed one PR each, with regression tests that fail on the original code. Items 22–24 were found later, while writing tests for the critical candidates.

| # | Area | Status | PR | Tests |
|---|------|--------|----|-------|
| 1 | `Easings.cs` EaseOut/EaseInOut wrappers derive from EaseIn | Fixed (20 wrappers, not 18) | #121 | `EasingsTests` |
| 2 | `ColorExtensions` `Color?.ToColor()` infinite recursion | Fixed | #122 | `ColorExtensionsTests` |
| 3 | `DropShadowDirectionEffectWrapper.SetDirection` checks the old value | Fixed | #123 | `DropShadowDirectionEffectTests` |
| 4 | Style setters derived from `StyleSetterBase<T>` have no value pin | Partly real: 3 of 5 nodes fixed (`SetItemsSource`/`SetDisplayMemberBinding` are commented out) | #125 | `StyleSettersTests` |
| 5 | `SplitButton` binds `Button.*Property` | False positive: `SplitButton` properties are `AddOwner` of `Button`'s | — | — |
| 6 | `SetRenderTransform` passes degrees to `AppendRotate` | Fixed | #124 | `RenderTransformTests` |
| 7 | `RoutedEventListener` removes the new event instead of the old one | Fixed | #126 | `RoutedEventListenerTests` |
| 8 | Channel command helpers: leaked/disposed channels, `CanExecute` throws | Fixed (classes are unused; deletion still open) | #127 | `ChannelCommandTests` |
| 9 | `BindingNameAdvancedNode` keeps a stale `_property` | Fixed | #128 | `BindingNameNodeTests` |
| 10 | `BindingHelpers` ignores `InitialValueHandling.None` | Fixed (also the control→channel side) | #129 | `BindingInitialValueTests` |
| 11 | Default `Convert.ChangeType` converters fail for `Nullable<T>` / culture | Fixed | #130 | `DefaultBindingConverterTests` |
| 12 | Selected-items handlers don't implement `IDisposable` | Half real: ListBox/selecting base fixed, TreeView handler was already correct | #131 | `ListBoxSelectedItemsHandlerTests` |
| 13 | Binding/subscription leaks in `MenuItemNodeBase`, `AutoCompleteBoxNode`, `AttachedFlyout` | Fixed | #132 | `NodeDisposalTests` |
| 14 | `CompositePageTransition` never caches its input | Fixed (null spread now clears too) | #133 | `CompositePageTransitionTests` |
| 15 | Skia input: (a) MouseUp XOR, (b) key handler wipes mouse buttons, (c) touch cancel | (a)+(b) fixed. (c) can't be fixed here: VL's `TouchNotificationKind` has no cancel, reported to VL.StandardLibs | #134 | `GammaTopLevelInputModifierTests` |
| 16 | `GammaDispatcherImpl.Now` truncates to whole seconds | Fixed | #125 | `GammaDispatcherTests` |
| 17 | `canvas.Save()` without `Restore()` on early return / exception | Fixed (`SKAutoCanvasRestore` in image, picture and layer ops) | #135 | `SkiaDrawingOperationTests` |
| 18 | `ReparentingHelper` throws for an `ItemsControl` using `ItemsSource` | Fixed | #136 | `ReparentingHelperTests` |
| 19 | CodeGen hint-name collisions, empty catch in the reflection generator | Fixed (unique hint names, `VLAGEN001` build error) | #137 | `SourceGeneratorTests` |
| 20 | Attached properties left on the previous input, `Optional` holding null throws | Fixed (all 31 attached-property nodes and ToolTip) | #138 | `AttachedPropertyNodeTests` |
| 21 | Multi-pin style setters send 0 instead of no value; `KeyUtils.ToKey` misses generic modifier keys | Fixed (two separate bugs) | #139 | `StyleSettersTests`, `KeyUtilsTests` |
| 22 | `SelectorHelper` throws until `Avalonia.Markup` happens to be loaded (`.First()` over loaded assemblies, init flag never set); parse errors arrive wrapped in `TargetInvocationException` | Fixed | — | `SelectorHelperTests` |
| 23 | `BindingHelpers` replays the channel value from bind time: a lower-priority binding that Avalonia subscribes later (e.g. `Style` under a local value) shows a stale value | Fixed (`Observable.Defer`) | — | `BindingEngineTests` |
| 24 | Disposing a two-way binding writes the property's reset value (`null`) into the channel | Fixed (reverse subscription disposed first) | — | `BindingEngineTests` |
| 25 | `TwoWayBinding` pushes control values the channel can't hold: a `Channel<TreeViewItem>` on an `object` SelectedItem pin (or a `(T)y` converter on TreeView (Advanced)) throws `InvalidCastException` on a plain-object selection, which kills the binding and surfaces in `ItemsReconciler` `InsertRange` | Fixed (value dropped, channel keeps its value) | — | `SelectedItemChannelTests` |
| 26 | Clicking a tree item throws `InvalidCastException` when another expanded item's children are a typed list (TreeViewItem (Advanced), TreeView (Advanced), TreeDataTemplate children): `TreeView.TreeContainerFromItem` asks every list for the item and `AvaloniaList<T>`'s `IList.IndexOf/Contains/Remove` cast it to `T` | Fixed (`ItemsList<T>` doesn't find items of another type) | — | `ItemsListLookupTests`, `TreeDataTemplateNodeTests` |
| 27 | `SkiaLayerControl`: drawn offset twice (parent-relative `Bounds`) and unclipped over sibling panes; layer `CallerInfo` gets surface-space `ViewportBounds` and a hard-coded `Scaling`; notifications forwarded with an unrelated `CallerInfo` (needed `CallerInfoHook`) | Fixed (Phase 1: local rect, clip, `SkiaLayerRenderInfo` snapshot used for render and notify, `PointToScreen` in host pixels; Caller Info pin removed) | — | `SkiaLayerControlTests`, `GammaTopLevelScreenPointTests` |
| 28 | `SkiaLayerControl` gets no input of its own: the layer only sees host notifications piped in through the Notifications Source pin, including clicks on panes and popups over it, and held buttons/touches never end when the control is hidden, detached or the layer is replaced | Fixed (Phase 2: the control's own Avalonia pointer/wheel/key/text/focus input goes to the layer in surface pixels with the render geometry and a sender that maps `PositionInWorldSpace` into layer space; held input ends on capture loss, hide, detach and layer change; Notifications Source pin removed, `CallerInfoHook` obsolete) | — | `SkiaLayerControlInputTests` |


Open follow-ups:

- #8: delete the unused channel command classes.
- #15: re-read Shift/Ctrl/Alt state from each key event; handle a touch cancel once VL.StandardLibs adds one.
- #19: the generator still doesn't support nested `[ProcessNode]` classes.
- #20: attached values stay on the control when the node is deleted (the nodes aren't disposable).
- `BindingHelpers` `isBusy` guard: no test can catch its removal, because a VL channel doesn't republish values set from inside its own notification. Keep it as a safeguard; it isn't covered.
---

## Skipped

The following areas were reviewed and deliberately skipped because they are thin pass-through wrappers over Avalonia properties/constructors already covered by Avalonia's own test suite:

- **Generated & Pass-Through Extension Methods (`*Extensions.cs`):** All fluent `Set*` extension files (`ButtonExtensions.cs`, `MenuExtensions.cs`, `MenuItemExtensions.cs`, `ContextMenuExtensions.cs`, `FlyoutBaseExtensions.cs`, `PopupFlyoutBaseExtensions.cs`, `MenuFlyoutExtensions.cs`, `SplitButtonExtensions.cs`) that only call `SetValue`/`ClearValue`.
- **Thin `[ImplementProperty]` Control Wrappers:** Simple control nodes with no custom state, conversions, or subscriptions—such as `Border`, `Viewbox`, `Decorator`, `Expander`, `StackPanel`, `WrapPanel`, `DockPanel`, `UniformGrid`, `Canvas`, `RelativePanel`, `FlexPanelNode`, `TextBlock`, `Label`, `SelectableTextBlock`, `MaskedTextBox`, `Calendar`, `CalendarDatePicker`, `ProgressBar`, `ButtonSpinner`, `RepeatButton`, `FlyoutNodes`, `Separator`, `PathIcon`, `Shapes` (`Rectangle`, `Ellipse`, `Line`, `Path`, `Polygon`, `Polyline`), `ScrollViewer` (beyond `TwoWayBinding` covered in Candidate #2), and `TabControl` (beyond `SelectingItemsControlNodeBase` covered in `ItemsSourceSync` / Candidate #11).
- **Thin Media & Brush Property Wrappers:** `BrushWrapperBase`, `SolidColorBrush`, `LinearGradientBrush`, `RadialGradientBrush`, `ConicGradientBrush`, `TileBrushWrapperBase`, `GradientStop`, `CombinedGeometry`, `EllipseGeometry`, `LineGeometry`, `RectangleGeometry`, `GeometryGroup`, `Transitions.cs` concrete subclasses, `PageSlideBaseWrapper`, `TextDecoration`, and `Custom\Controls\Value\Color*Wrapper.cs` (`ColorPickerWrapper`, `ColorViewWrapper`, `ColorSliderWrapper`, `ColorSpectrumWrapper`, `ColorPreviewerWrapper`, `TemplatedSlider`).
- **Boilerplate Platform Wiring & Empty Projects:** `VL.Avalonia.Stride\src\Properties\AssemblyInfo.cs`, `VL.Avalonia\src\Properties\AssemblyInfo.cs`, `Sandbox` patches/files, and thin WinForms/clipboard/cursor/settings forwarding stubs in `VL.Avalonia.Skia` (`PointUtils.cs`, `GammaRenderTimer.cs`, `GammaPlatformSettings.cs`, `GammaPlatformClipboard.cs`, `GammaDevices.cs`).
