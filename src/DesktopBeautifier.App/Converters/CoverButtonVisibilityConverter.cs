using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace DesktopBeautifier.Converters;

public sealed class CoverButtonVisibilityConverter : IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
    {
        var viewMode = values.Length > 0 ? values[0] as string : null;
        var isMouseOver = values.Length > 1 && values[1] is true;
        var isSelected = values.Length > 2 && values[2] is true;
        var isCardMode = viewMode is "cover-card" or "wide-card";

        return isCardMode && (isMouseOver || isSelected)
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}
