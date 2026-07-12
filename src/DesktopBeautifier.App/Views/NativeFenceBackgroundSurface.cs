using System.Windows;
using System.Windows.Media;
using DesktopBeautifier.Services;
using MediaBrush = System.Windows.Media.Brush;

namespace DesktopBeautifier.Views;

public sealed class NativeFenceBackgroundSurface : FrameworkElement
{
    public static readonly DependencyProperty SurfaceBrushProperty = DependencyProperty.Register(
        nameof(SurfaceBrush),
        typeof(MediaBrush),
        typeof(NativeFenceBackgroundSurface),
        new FrameworkPropertyMetadata(System.Windows.Media.Brushes.Transparent, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty HolesProperty = DependencyProperty.Register(
        nameof(Holes),
        typeof(IReadOnlyList<FenceBounds>),
        typeof(NativeFenceBackgroundSurface),
        new FrameworkPropertyMetadata(Array.Empty<FenceBounds>(), FrameworkPropertyMetadataOptions.AffectsRender));

    public MediaBrush SurfaceBrush
    {
        get => (MediaBrush)GetValue(SurfaceBrushProperty);
        set => SetValue(SurfaceBrushProperty, value);
    }

    public IReadOnlyList<FenceBounds> Holes
    {
        get => (IReadOnlyList<FenceBounds>)GetValue(HolesProperty);
        set => SetValue(HolesProperty, value);
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        base.OnRender(drawingContext);
        Geometry visible = new RectangleGeometry(new Rect(0, 0, ActualWidth, ActualHeight));
        foreach (var hole in Holes)
        {
            var clipped = Rect.Intersect(
                new Rect(0, 0, ActualWidth, ActualHeight),
                new Rect(hole.X, hole.Y, Math.Max(0, hole.Width), Math.Max(0, hole.Height)));
            if (!clipped.IsEmpty)
            {
                visible = Geometry.Combine(
                    visible,
                    new RectangleGeometry(clipped),
                    GeometryCombineMode.Exclude,
                    null);
            }
        }

        drawingContext.DrawGeometry(SurfaceBrush, null, visible);
    }
}
