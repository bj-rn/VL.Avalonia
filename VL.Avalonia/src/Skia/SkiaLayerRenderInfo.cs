using SkiaSharp;
using VL.Skia;

namespace VL.Avalonia.Skia
{
    /// <summary>
    /// The geometry a <see cref="SkiaLayerControl"/> last rendered its layer with, following the VL.Skia
    /// <see cref="CallerInfo"/> contract: <see cref="Transformation"/> maps layer space to device pixels,
    /// <see cref="ViewportBounds"/> is the layer's area in device pixels.
    /// </summary>
    public sealed record SkiaLayerRenderInfo(SKMatrix Transformation, SKRect ViewportBounds, float Scaling)
    {
        /// <param name="totalMatrix">The canvas matrix the layer is drawn with.</param>
        /// <param name="layerRect">The layer's area in layer space.</param>
        /// <param name="scaling">Device pixels per DIP.</param>
        public static SkiaLayerRenderInfo Create(SKMatrix totalMatrix, SKRect layerRect, float scaling)
            => new(totalMatrix, totalMatrix.MapRect(layerRect), scaling);

        public CallerInfo ApplyTo(CallerInfo caller)
            => caller with
            {
                Transformation = Transformation,
                ViewportBounds = ViewportBounds,
                Scaling = Scaling,
            };
    }
}
