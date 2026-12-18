using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;

namespace HaCtrl.UI.Controls;

internal static class CardInteractionHelper
{
    public static bool IsFromInteractiveChild(object? originalSource, DependencyObject cardRoot)
    {
        var current = originalSource as DependencyObject;
        while (current is not null && !ReferenceEquals(current, cardRoot))
        {
            if (current is ButtonBase or CapsuleSlider)
                return true;
            current = VisualTreeHelper.GetParent(current);
        }
        return false;
    }
}
