using System;
using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;

namespace Lumen.App.Converters;

public sealed class KelvinOffsetConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is double offsetKelvin)
        {
            return offsetKelvin.ToString("+0;-0;0", culture) + "K";
        }
        return "0K";
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        Binding.DoNothing;
}
