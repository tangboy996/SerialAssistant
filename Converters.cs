using System;
using System.Globalization;
using System.Windows.Data;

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

    /// <summary>
    /// 时间列显示格式：values[0]=完整时间（yyyy-MM-dd HH:mm:ss.fff），values[1]=是否显示年月日。
    /// 关闭时只去掉日期部分，仅保留时分秒，原始数据不变（导出仍写完整时间）。
    /// </summary>
    public class TimeDisplayConverter : IMultiValueConverter
    {
        public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
        {
            if (values == null || values.Length == 0) return "";
            string full = values[0] as string;
            if (string.IsNullOrEmpty(full)) return "";

            bool withDate = values.Length > 1 && values[1] is bool && (bool)values[1];
            if (withDate) return full;

            int space = full.IndexOf(' ');
            if (space < 0 || space + 1 >= full.Length) return full; // 没有日期部分（异常数据）就原样显示
            return full.Substring(space + 1);
        }

        public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }
}
