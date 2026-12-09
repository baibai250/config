using JZNB.AOI.InitDB.Models;
using System;
using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;

namespace JZNB.AOI.InitDB.Converters
{
    public class StatusToBrushConverter : IValueConverter
    {
        private static readonly Brush PassBrush = CreateFrozenBrush(0x15, 0x80, 0x3D);
        private static readonly Brush WarnBrush = CreateFrozenBrush(0xB4, 0x53, 0x09);
        private static readonly Brush FailBrush = CreateFrozenBrush(0xB9, 0x1C, 0x1C);
        private static readonly Brush SkipBrush = CreateFrozenBrush(0x47, 0x55, 0x69);

        private static Brush CreateFrozenBrush(byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is DiagnosticStatus status)
            {
                return status switch
                {
                    DiagnosticStatus.Pass => PassBrush,
                    DiagnosticStatus.Warning => WarnBrush,
                    DiagnosticStatus.Fail => FailBrush,
                    _ => SkipBrush
                };
            }
            return SkipBrush;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => throw new NotSupportedException();
    }

    public class StatusToBackgroundConverter : IValueConverter
    {
        private static readonly Brush PassBg = CreateFrozenBrush(0xDC, 0xFC, 0xE7);
        private static readonly Brush WarnBg = CreateFrozenBrush(0xFE, 0xF3, 0xC7);
        private static readonly Brush FailBg = CreateFrozenBrush(0xFE, 0xE2, 0xE2);
        private static readonly Brush SkipBg = CreateFrozenBrush(0xF1, 0xF5, 0xF9);

        private static Brush CreateFrozenBrush(byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is DiagnosticStatus status)
            {
                return status switch
                {
                    DiagnosticStatus.Pass => PassBg,
                    DiagnosticStatus.Warning => WarnBg,
                    DiagnosticStatus.Fail => FailBg,
                    _ => SkipBg
                };
            }
            return SkipBg;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => throw new NotSupportedException();
    }

    public class EqualityToBoolConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value == null || parameter == null) return false;
            return string.Equals(value.ToString(), parameter.ToString(), StringComparison.OrdinalIgnoreCase);
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is bool b && b && parameter != null && int.TryParse(parameter.ToString(), out var idx))
                return idx;
            return Binding.DoNothing;
        }
    }
}
