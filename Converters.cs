using System;
using System.Globalization;
using System.Windows.Data;
using System.Windows.Media.Imaging;

namespace SerialAssistant
{
    /// <summary>布尔取反。</summary>
    public class InvertConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            return !(value is bool && (bool)value);
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            return !(value is bool && (bool)value);
        }
    }

    /// <summary>根据串口开关状态返回 on/off 图片。</summary>
    public class OnOffPicSourceConverterConverter : IValueConverter
    {
        private static System.Windows.Media.Imaging.BitmapFrame _on;
        private static System.Windows.Media.Imaging.BitmapFrame _off;

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            bool isOpen = value is bool && (bool)value;
            if (isOpen)
            {
                if (_on == null) _on = ResourceHelper.LoadImage("resources/on.png");
                return _on;
            }
            if (_off == null) _off = ResourceHelper.LoadImage("resources/off.png");
            return _off;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }
}
