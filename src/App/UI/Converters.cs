using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace VSEvolutionHelper.UI
{
    /// <summary>
    /// A card's widest: the list's width less the card's own right margin, so fixed-width cards in columns shrink to
    /// fit a narrow window instead of being cut off. Values: the list's ActualWidth, the card's Margin.
    /// </summary>
    public sealed class CardMaxWidth : IMultiValueConverter
    {
        public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
        {
            double width = values.Length > 0 && values[0] is double w && w > 0 ? w : double.PositiveInfinity;
            double right = values.Length > 1 && values[1] is Thickness m ? m.Right : 0;
            return Math.Max(0, width - right);
        }

        public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) => throw new NotSupportedException();
    }
}
