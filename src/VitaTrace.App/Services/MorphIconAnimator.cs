using System.Windows.Controls;
using System.Windows.Media.Animation;
using Path = System.Windows.Shapes.Path;

namespace VitaTrace.App.Services;

/// <summary>
/// 延续原有 Morphicons 的点击回弹和刷新旋转。只对直接承载图标的按钮播放，
/// 旋转、缩放共用固定的图标中心，不递归查找模板中的装饰图形。
/// </summary>
public static class MorphIconAnimator
{
    private static bool _registered;

    public static void Register()
    {
        if (_registered)
        {
            return;
        }

        _registered = true;
        EventManager.RegisterClassHandler(
            typeof(Button), Button.ClickEvent, new RoutedEventHandler(OnIconClick));
    }

    private static void OnIconClick(object sender, RoutedEventArgs e)
    {
        if (!SystemParameters.ClientAreaAnimation || sender is not Button { Content: Path icon } button)
        {
            return;
        }

        // LineIcon 已将变换原点设在画布中心。连续点击也只保留一组动画。
        if (icon.RenderTransform is not TransformGroup transforms || transforms.IsFrozen ||
            transforms.Children.Count != 2 ||
            transforms.Children[0] is not ScaleTransform scale ||
            transforms.Children[1] is not RotateTransform rotation)
        {
            scale = new ScaleTransform();
            rotation = new RotateTransform();
            icon.RenderTransform = new TransformGroup { Children = { scale, rotation } };
        }

        var release = new DoubleAnimation(0.89, 1, TimeSpan.FromMilliseconds(190))
        {
            EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.32 },
            FillBehavior = FillBehavior.Stop
        };
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, release);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, release);

        if (button.Tag is "Refresh")
        {
            var spin = new DoubleAnimation(0, 360, TimeSpan.FromMilliseconds(460))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut },
                FillBehavior = FillBehavior.Stop
            };
            rotation.BeginAnimation(RotateTransform.AngleProperty, spin);
        }
    }
}
