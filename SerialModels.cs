using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace SerialAssistant
{
    /// <summary>简单的属性变更通知基类。</summary>
    public class NotifyPropertyChanged : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;

        protected void OnPropertyChanged([CallerMemberName] string name = null)
        {
            var handler = PropertyChanged;
            if (handler != null) handler(this, new PropertyChangedEventArgs(name));
        }

        protected bool SetField<T>(ref T field, T value, [CallerMemberName] string name = null)
        {
            if (object.Equals(field, value)) return false;
            field = value;
            OnPropertyChanged(name);
            return true;
        }
    }

    /// <summary>一条串口收发记录。</summary>
    public class OneSerialDataClass
    {
        public string inOrOut { get; set; }
        public string buildTime { get; set; }
        public string hexData { get; set; }
        public string asciiData { get; set; }
    }

    /// <summary>循环发送表中的一行。</summary>
    public class clcSendDataClass : NotifyPropertyChanged
    {
        private bool _enable;
        private string _content;

        public bool enable
        {
            get { return _enable; }
            set { SetField(ref _enable, value); }
        }

        public string content
        {
            get { return _content; }
            set { SetField(ref _content, value); }
        }
    }

    /// <summary>条件发送表中的一行。</summary>
    public class conditionSendDataClass : NotifyPropertyChanged
    {
        private bool _enable;
        private string _reciveText;
        private string _sendText;

        public bool enable
        {
            get { return _enable; }
            set { SetField(ref _enable, value); }
        }

        public string reciveText
        {
            get { return _reciveText; }
            set { SetField(ref _reciveText, value); }
        }

        public string sendText
        {
            get { return _sendText; }
            set { SetField(ref _sendText, value); }
        }
    }
}
