using System;
using System.Globalization;
using System.Windows.Data;

namespace GhostBoard
{
    public class KeyLabelConverter : IMultiValueConverter
    {
        public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
        {
            if (parameter is not string paramStr) return string.Empty;

            bool isShift = values.Length > 0 && values[0] is bool b0 && b0;
            bool isCaps = values.Length > 1 && values[1] is bool b1 && b1;
            bool isFn = values.Length > 2 && values[2] is bool b2 && b2;

            string[] parts = paramStr.Split('|');
            if (parts.Length == 0) return string.Empty;

            // If Fn is active and an Fn label exists (3rd part), return it
            if (isFn && parts.Length >= 3 && !string.IsNullOrEmpty(parts[2]))
            {
                return parts[2];
            }

            // If Shift/Caps rules apply (2nd part exists)
            if (parts.Length >= 2)
            {
                string normal = parts[0];
                string shifted = parts[1];

                // Determine if alphabetical (both are letters and length 1)
                bool isAlphabetical = normal.Length == 1 && char.IsLetter(normal[0]) &&
                                      shifted.Length == 1 && char.IsLetter(shifted[0]);

                bool useShifted = isAlphabetical ? (isShift ^ isCaps) : isShift;
                return useShifted ? shifted : normal;
            }

            return parts[0];
        }

        public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }
}
