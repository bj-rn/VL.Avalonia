using Avalonia;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using SkiaSharp;
using Stride.Core.Mathematics;
using VL.Avalonia.Extensions;
using VL.Lib.Mathematics;
using VL.Skia;
using Point = Avalonia.Point;
using SkiaExtensions = VL.Avalonia.Extensions.SkiaExtensions;

namespace VL.Avalonia.Skia
{
    public abstract class SkiaMediaDrawingOperationBase : ICustomDrawOperation
    {
        public Rect Bounds { get; }

        public bool Equals(ICustomDrawOperation? other) => false;

        public bool HitTest(Point p) => Bounds.Contains(p);

        public SizeMode Mode { get; }
        public RectangleAnchor Anchor { get; }

        public SkiaMediaDrawingOperationBase(Rect bounds, SizeMode mode, RectangleAnchor anchor)
        {
            Bounds = bounds;
            Mode = mode;
            Anchor = anchor;
        }

        public abstract void Render(ImmediateDrawingContext context);
        public abstract void Dispose();
    }

    public class SkiaImageDrawingOperation : SkiaMediaDrawingOperationBase
    {
        public SKImage? Image { get; }

        public SkiaImageDrawingOperation(
            SKImage? image,
            Rect bounds,
            SizeMode mode,
            RectangleAnchor anchor
        )
            : base(bounds, mode, anchor)
        {
            Image = image;
        }

        public override void Render(ImmediateDrawingContext context)
        {
            var leaseFeature = context.TryGetFeature<ISkiaSharpApiLeaseFeature>();
            if (leaseFeature != null)
            {
                using var lease = leaseFeature.Lease();
                var canvas = lease.SkCanvas;

                using var restore = new SKAutoCanvasRestore(canvas);

                if (Image != null)
                {
                    if (Image.IsDisposed())
                        return;

                    canvas.ClipRect(Bounds.ToSKRect());

                    var boundsRectangle = Bounds.FromRect();
                    var imageResolution = new Vector2(Image.Width, Image.Height);

                    AspectRatioUtils.FixAspectRatio(
                        ref boundsRectangle,
                        ref imageResolution,
                        Mode,
                        Anchor,
                        out RectangleF bounds
                    );

                    canvas.DrawImage(Image, bounds.ToRect().ToSKRect());
                }
            }
        }

        public override void Dispose()
        {
            // no op;
        }
    }

    public class SkiaPictureDrawingOperation : SkiaMediaDrawingOperationBase
    {
        public SKPicture? Picture { get; }

        public SkiaPictureDrawingOperation(
            SKPicture? picture,
            Rect bounds,
            SizeMode mode,
            RectangleAnchor anchor
        )
            : base(bounds, mode, anchor)
        {
            Picture = picture;
        }

        public override void Render(ImmediateDrawingContext context)
        {
            var leaseFeature = context.TryGetFeature<ISkiaSharpApiLeaseFeature>();
            if (leaseFeature != null)
            {
                using (var lease = leaseFeature.Lease())
                {
                    var canvas = lease.SkCanvas;

                    using var restore = new SKAutoCanvasRestore(canvas);

                    if (Picture != null)
                    {
                        canvas.ClipRect(Bounds.ToSKRect());

                        var boundsRectangle = Bounds.FromRect();
                        var pictureResolution = new Vector2(
                            Picture.CullRect.Width,
                            Picture.CullRect.Height
                        );

                        AspectRatioUtils.FixAspectRatio(
                            ref boundsRectangle,
                            ref pictureResolution,
                            Mode,
                            Anchor,
                            out RectangleF bounds
                        );

                        // TODO:
                        // Less hardcore way of doing this:
                        var matrix = SkiaExtensions.CreateMatrixFromPoints(
                            bounds.TopLeft,
                            bounds.TopRight,
                            bounds.BottomRight,
                            bounds.BottomLeft,
                            pictureResolution.X,
                            pictureResolution.Y
                        );

                        canvas.DrawPicture(Picture, ref matrix);
                    }
                }
            }
        }

        public override void Dispose()
        {
            // no op;
        }
    }

    public class SkiaLayerDrawingOperation : SkiaMediaDrawingOperationBase
    {
        public ILayer? Layer { get; }
        public RectangleF? LayerBounds { get; }
        public float Scaling { get; }

        private readonly Action<SkiaLayerRenderInfo>? _onRendered;

        /// <param name="onRendered">Receives the geometry the layer is rendered with, in the canvas' device pixels.</param>
        public SkiaLayerDrawingOperation(
            ILayer? layer,
            RectangleF? layerBounds,
            Rect bounds,
            SizeMode mode,
            RectangleAnchor anchor,
            float scaling,
            Action<SkiaLayerRenderInfo>? onRendered = null
        )
            : base(bounds, mode, anchor)
        {
            Layer = layer;
            LayerBounds = layerBounds;
            Scaling = scaling;
            _onRendered = onRendered;
        }

        public override void Render(ImmediateDrawingContext context)
        {
            var leaseFeature = context.TryGetFeature<ISkiaSharpApiLeaseFeature>();
            if (leaseFeature != null)
            {
                using (var lease = leaseFeature.Lease())
                {
                    var canvas = lease.SkCanvas;

                    // Restores even if the user layer throws, so Avalonia's own save stack stays intact.
                    using var restore = new SKAutoCanvasRestore(canvas);

                    if (Layer != null)
                    {
                        canvas.ClipRect(Bounds.ToSKRect());

                        var boundsRectangle = Bounds.FromRect();
                        RectangleF targetBounds = boundsRectangle;

                        var layerBounds = LayerBounds ?? Layer.Bounds;
                        SKRect layerRect;

                        if (layerBounds.HasValue)
                        {
                            var layerSize = new Vector2(
                                layerBounds.Value.Width,
                                layerBounds.Value.Height
                            );
                            AspectRatioUtils.FixAspectRatio(
                                ref boundsRectangle,
                                ref layerSize,
                                Mode,
                                Anchor,
                                out targetBounds
                            );

                            // Setup Matrix to map LayerBounds to TargetBounds
                            var scaleX = targetBounds.Width / layerSize.X;
                            var scaleY = targetBounds.Height / layerSize.Y;

                            canvas.Translate(targetBounds.X, targetBounds.Y);
                            canvas.Scale(scaleX, scaleY);
                            canvas.Translate(-layerBounds.Value.X, -layerBounds.Value.Y);

                            layerRect = layerBounds.Value.ToRect().ToSKRect();
                        }
                        else
                        {
                            // Assume generic layer draws at 0,0, so we move to target bounds
                            canvas.Translate(targetBounds.X, targetBounds.Y);

                            layerRect = SKRect.Create(targetBounds.Width, targetBounds.Height);
                        }

                        // IMPORTANT: VL.Skia layers (specifically TransformUpstream) rely on CallerInfo.Transformation
                        // to be the *current total* transformation (including Window/Avalonia transforms),
                        // and on ViewportBounds being in the same device pixels.
                        var renderInfo = SkiaLayerRenderInfo.Create(canvas.TotalMatrix, layerRect, Scaling);
                        _onRendered?.Invoke(renderInfo);

                        var callerInfo = renderInfo.ApplyTo(
                            CallerInfo.InRenderer(
                                layerRect.Width,
                                layerRect.Height,
                                canvas,
                                lease.GrContext,
                                Scaling
                            )
                        );

                        Layer.Render(callerInfo);
                    }
                }
            }
        }

        public override void Dispose()
        {
            // no op;
        }
    }
}
