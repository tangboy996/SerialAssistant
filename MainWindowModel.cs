using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO.Ports;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace SerialAssistant
{
    public class MainWindowModel : NotifyPropertyChanged
    {
        // ---- 与原程序保持一致的公开字段 ----
        public MainWindow mainWindow;
        public Thread th;
        public SerialPort serialPort;
        public DateTime lastTimeClcSend = DateTime.Now;
        public int clcSendIndex = 0;
        public bool stopThread = false;
        public ScrollViewer visualChild;

        public ObservableCollection<OneSerialDataClass> list_allData { get; set; }
        public ObservableCollection<clcSendDataClass> list_clcSend { get; set; }
        public ObservableCollection<conditionSendDataClass> list_conditionSend { get; set; }

        public ObservableCollection<string> commPortArr { get; set; }
        public List<checkBase> checkArr { get; set; }
        /// <summary>“自定义”校验方法的实例（参数在这里读写，并随配置保存）。</summary>
        public CustomCheck customCheck { get; private set; }
        public List<int> bandRateArr { get; set; }
        public List<int> dataBitsArr { get; set; }
        public List<string> verfyBitsArr { get; set; }
        public List<int> stopBitsArr { get; set; }

        public ICommand SendCommand { get; set; }
        public ICommand OpenCommCommand { get; set; }
        public ICommand addClcSendCommand { get; set; }
        public ICommand addConditionSendCommand { get; set; }

        public MainWindowModel(MainWindow mainWindow)
        {
            this.mainWindow = mainWindow;

            // 窗口放大/还原时滚动位置不会跟着走，靠几何判定会误认为“用户在看历史”而停止跟随；
            // 尺寸变化后按当前跟随意图重新贴底。
            mainWindow.SizeChanged += (s, e) =>
            {
                if (isPauseDisplay || !followTail) return;
                lastAutoScroll = DateTime.MinValue;
                scrollReciveToEnd();
            };

            //Title = "五味子串口调试助手1.0    BUG联系Tel：18888888888";
            Title = "五味子串口调试助手";

            checkArr = new List<checkBase>();
            checkArr.Add(new checkNoneCheck());
            checkArr.Add(new CheckSum16());
            checkArr.Add(new CheckSum32());
            checkArr.Add(new CheckSum8());
            checkArr.Add(new CRC16CCITT_NEG());
            checkArr.Add(new CRC16CCITT());
            checkArr.Add(new CRC16RTU());
            checkArr.Add(new CRC8());
            // 触摸屏：跳过 4 字节帧头后按 CRC16/MODBUS 计算。现在这套可以用“自定义”配置出来（跳 4 字节 + 8005/FFFF/反射），先注释掉
            // checkArr.Add(new TouchScreenCheck());
            customCheck = new CustomCheck();        // 自定义：参数在界面里配置
            checkArr.Add(customCheck);
            _checkMethod = checkArr[0];

            bandRateArr = new List<int> { 1000, 1200, 2400, 4800, 9600, 14400, 19200, 38400, 56000, 57600, 115200, 194000 };
            _bandRate = 4800;

            dataBitsArr = new List<int> { 5, 6, 7, 8 };
            _dataBits = 8;

            verfyBitsArr = new List<string> { "None", "Odd", "Even", "Mark", "Space" };
            _verfyBits = "None";

            stopBitsArr = new List<int> { 1, 2 };
            _stopBits = 1;

            commPortArr = new ObservableCollection<string>();
            refreshCommPortArr();

            list_allData = new ObservableCollection<OneSerialDataClass>();
            list_clcSend = new ObservableCollection<clcSendDataClass>();
            list_conditionSend = new ObservableCollection<conditionSendDataClass>();

            // 接收过滤只作用于显示：数据照常入表，过滤开启时视图只保留匹配行（与原程序一致）
            dataView = CollectionViewSource.GetDefaultView(list_allData);
            dataView.Filter = new Predicate<object>(dataViewFilter);

            _clcInterval = "0";

            loadSettings();

            SendCommand = new DelegateCommand(() => sendFromUi(_sendText));
            OpenCommCommand = new DelegateCommand(() =>
            {
                if (commIsOpen) closeComm();
                else openComm();
            });
            addClcSendCommand = new DelegateCommand(addClcSend);
            addConditionSendCommand = new DelegateCommand(addConditionSend);

            th = new Thread(clcSendThread);
            th.IsBackground = true;
            th.Start();
        }

        // ------------------- 属性 -------------------

        private string _title;
        public string Title
        {
            get { return _title; }
            set { SetField(ref _title, value); }
        }

        private string _commPort;
        public string commPort
        {
            get { return _commPort; }
            set { SetField(ref _commPort, value); }
        }

        private int _bandRate;
        public int bandRate
        {
            get { return _bandRate; }
            set { SetField(ref _bandRate, value); }
        }

        private int _dataBits;
        public int dataBits
        {
            get { return _dataBits; }
            set { SetField(ref _dataBits, value); }
        }

        private string _verfyBits;
        public string verfyBits
        {
            get { return _verfyBits; }
            set { SetField(ref _verfyBits, value); }
        }

        private int _stopBits;
        public int stopBits
        {
            get { return _stopBits; }
            set { SetField(ref _stopBits, value); }
        }

        private bool _commIsOpen;
        public bool commIsOpen
        {
            get { return _commIsOpen; }
            set
            {
                if (SetField(ref _commIsOpen, value))
                {
                    CommandManager.InvalidateRequerySuggested();
                }
            }
        }

        private bool _isSendHex = true;
        public bool isSendHex
        {
            get { return _isSendHex; }
            set
            {
                if (SetField(ref _isSendHex, value)) updateCheckText();
            }
        }

        private bool _isDisplayHex = true;
        public bool isDisplayHex
        {
            get { return _isDisplayHex; }
            set { SetField(ref _isDisplayHex, value); }
        }

        private bool _isDisplayAscii = false;
        public bool isDisplayAscii
        {
            get { return _isDisplayAscii; }
            set { SetField(ref _isDisplayAscii, value); }
        }

        /// <summary>时间列是否显示年月日（关闭时只显示时分秒，数据本身不受影响）。</summary>
        private bool _isShowTimeWithDate = true;
        public bool isShowTimeWithDate
        {
            get { return _isShowTimeWithDate; }
            set { SetField(ref _isShowTimeWithDate, value); }
        }

        /// <summary>
        /// 分帧超时（ms）：连续这么久读不到新字节就认为一条报文结束。默认 17ms（原程序值）。
        /// 通过数据区右键菜单修改；串口已打开时同步写回，立即对后续接收生效。
        /// </summary>
        private int _reciveTimeoutMs = 17;
        public int reciveTimeoutMs
        {
            get { return _reciveTimeoutMs; }
            set
            {
                int v = value < 1 ? 1 : (value > 1000 ? 1000 : value);
                if (!SetField(ref _reciveTimeoutMs, v)) return;
                SerialPort sp = serialPort;
                if (sp != null && commIsOpen)
                {
                    try { sp.ReadTimeout = v; } catch (Exception) { }
                }
            }
        }

        // ------- 多帧头识别（额外切分点，默认关闭；不影响无帧头报文的超时分帧） -------

        /// <summary>是否启用帧头识别。启用后帧头只作为“额外切分点”，不是成帧门槛。</summary>
        private volatile bool _enableFrameHeader = false;
        public bool enableFrameHeader
        {
            get { return _enableFrameHeader; }
            set
            {
                if (_enableFrameHeader == value) return;
                _enableFrameHeader = value;
                OnPropertyChanged("enableFrameHeader");
                // 切换模式时丢弃残留缓冲，避免半帧头跨模式拼接出错
                lock (frameBuffer) { frameBuffer.Clear(); stalledHeaderTimeouts = 0; }
            }
        }

        /// <summary>
        /// 帧头列表文本：每行一个帧头，HEX 形式（空格/逗号/0x 都忽略），如“EB 90 EB 90”。
        /// </summary>
        private string _frameHeadersText = "";
        public string frameHeadersText
        {
            get { return _frameHeadersText; }
            set
            {
                _frameHeadersText = value ?? "";
                OnPropertyChanged("frameHeadersText");
                parsedFrameHeaders = parseFrameHeaders(_frameHeadersText);
                lock (frameBuffer) { frameBuffer.Clear(); stalledHeaderTimeouts = 0; }
            }
        }

        /// <summary>解析后的帧头字节序列（不可变引用，整体替换，接收线程读引用无需加锁）。</summary>
        private volatile List<byte[]> parsedFrameHeaders = new List<byte[]>();

        /// <summary>接收线程跨 Read 保留的字节缓冲，用于帧头扫描与切分。</summary>
        private readonly List<byte> frameBuffer = new List<byte>();

        /// <summary>缓冲里滞留的半包帧头连续经历多少次超时仍无新字节（防止永远卡住）。</summary>
        private int stalledHeaderTimeouts = 0;
        private const int MaxStalledHeaderTimeouts = 3;

        /// <summary>把每行一个的 HEX 文本解析成帧头字节序列；空行/非法行忽略。</summary>
        private static List<byte[]> parseFrameHeaders(string text)
        {
            List<byte[]> result = new List<byte[]>();
            if (string.IsNullOrEmpty(text)) return result;

            string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            foreach (string line in lines)
            {
                StringBuilder hex = new StringBuilder();
                foreach (char c in line)
                {
                    if (Uri.IsHexDigit(c)) hex.Append(char.ToUpperInvariant(c));
                }
                if (hex.Length == 0 || hex.Length % 2 != 0) continue; // 空的或落单一位的帧头无效
                byte[] header = new byte[hex.Length / 2];
                for (int i = 0; i < header.Length; i++)
                    header[i] = Convert.ToByte(hex.ToString(i * 2, 2), 16);
                result.Add(header);
            }
            return result;
        }

        private int _sendMessageNum = 0;
        public int sendMessageNum
        {
            get { return _sendMessageNum; }
            set { SetField(ref _sendMessageNum, value); }
        }

        private int _sendBytesNum = 0;
        public int sendBytesNum
        {
            get { return _sendBytesNum; }
            set { SetField(ref _sendBytesNum, value); }
        }

        private int _reciveMessageNum = 0;
        public int reciveMessageNum
        {
            get { return _reciveMessageNum; }
            set { SetField(ref _reciveMessageNum, value); }
        }

        private int _reciveBytesNum = 0;
        public int reciveBytesNum
        {
            get { return _reciveBytesNum; }
            set { SetField(ref _reciveBytesNum, value); }
        }

        private string _sendText = "";
        public string sendText
        {
            get { return _sendText; }
            set
            {
                if (SetField(ref _sendText, value)) updateCheckText();
            }
        }

        private string _sendCheckText = "";
        public string sendCheckText
        {
            get { return _sendCheckText; }
            set { SetField(ref _sendCheckText, value); }
        }

        private volatile bool _enableClcSend = false;
        public bool enableClcSend
        {
            get { return _enableClcSend; }
            set
            {
                if (_enableClcSend == value) return;
                _enableClcSend = value;
                OnPropertyChanged("enableClcSend");
                if (!value)
                {
                    clcErrorNotified = false;
                    // 停止后立即清除当前行的 YellowGreen 高亮，避免看起来还在循环
                    highlightClcRow(null);
                    return;
                }

                // if (!commIsOpen)
                // {
                //     MessageBox.Show("请先打开串口（“串口配置”里的开关按钮），循环发送才会开始。", "提示");
                // }
                // else if (!hasClcContent() && string.IsNullOrEmpty(sendText))
                // {
                //     MessageBox.Show("循环发送表里没有可发送的内容：请点“添加”后填写内容，并勾选该行的“使能”。", "提示");
                // }
            }
        }

        private bool hasClcContent()
        {
            foreach (clcSendDataClass item in list_clcSend)
            {
                if (item.enable && !string.IsNullOrEmpty(item.content)) return true;
            }
            return false;
        }

        private string _clcInterval;
        public string clcInterval
        {
            get { return _clcInterval; }
            set { SetField(ref _clcInterval, value); }
        }

        private volatile bool _enableConditionSend = false;
        public bool enableConditionSend
        {
            get { return _enableConditionSend; }
            set
            {
                if (_enableConditionSend == value) return;
                _enableConditionSend = value;
                OnPropertyChanged("enableConditionSend");
            }
        }

        private bool _enableReciveFilter = false;
        public bool enableReciveFilter
        {
            get { return _enableReciveFilter; }
            set { SetField(ref _enableReciveFilter, value); }
        }

        private string _filterText = "";
        public string filterText
        {
            get { return _filterText; }
            set { SetField(ref _filterText, value); }
        }

        private string _helpFilterString = "如：b[0] = 0xEB && b[1] = 0x90 || b[5] = 0x55";
        public string helpFilterString
        {
            get { return _helpFilterString; }
            set { SetField(ref _helpFilterString, value); }
        }

        private bool _isPauseDisplay = false;
        public bool isPauseDisplay
        {
            get { return _isPauseDisplay; }
            set { SetField(ref _isPauseDisplay, value); }
        }

        private bool _isAutoScroll = true;
        public bool isAutoScroll
        {
            get { return _isAutoScroll; }
            set { SetField(ref _isAutoScroll, value); }
        }

        private checkBase _checkMethod;
        public checkBase checkMethod
        {
            get { return _checkMethod; }
            set
            {
                if (SetField(ref _checkMethod, value)) updateCheckText();
            }
        }

        // ------------------- 端口 -------------------

        public void refreshCommPortArr()
        {
            string[] ports;
            try { ports = SerialPort.GetPortNames(); }
            catch (Exception) { return; }

            if (ports == null) return;

            // 保持当前选择
            foreach (string p in ports)
            {
                if (!commPortArr.Contains(p)) commPortArr.Add(p);
            }
            for (int i = commPortArr.Count - 1; i >= 0; i--)
            {
                if (!ports.Contains(commPortArr[i]))
                {
                    if (commPortArr[i] == commPort) commPort = null;
                    commPortArr.RemoveAt(i);
                }
            }

            if (ports.Length > 0)
            {
                if (string.IsNullOrEmpty(commPort) || !ports.Contains(commPort)) commPort = ports[0];
            }
        }

        private void openComm()
        {
            if (string.IsNullOrEmpty(commPort))
            {
                MessageBox.Show("请选择串口。", "提示");
                return;
            }

            try
            {
                serialPort = new SerialPort(
                    commPort,
                    bandRate,
                    (Parity)Enum.Parse(typeof(Parity), verfyBits),
                    dataBits,
                    (StopBits)stopBits);
                // 读超时判定一条报文的结束（4800bps 下一个字节约 2ms）；值由数据区右键菜单配置，默认 17ms（原程序值）
                serialPort.ReadTimeout = reciveTimeoutMs;
                serialPort.WriteTimeout = 1000;
                serialPort.Open();
            }
            catch (UnauthorizedAccessException)
            {
                MessageBox.Show("对端口的访问被拒绝。", "错误");
                serialPort = null;
                return;
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "错误");
                serialPort = null;
                return;
            }

            commIsOpen = true;
            stopThread = false;
            Thread t = new Thread(reciveThread);
            t.IsBackground = true;
            t.Start(serialPort);
        }

        private void closeComm()
        {
            commIsOpen = false;
            try
            {
                if (serialPort != null && serialPort.IsOpen) serialPort.Close();
            }
            catch (Exception) { }
            serialPort = null;
        }

        public void closeAll()
        {
            stopThread = true;
            closeComm();
            if (th != null && th.IsAlive) th.Join(500);
            // 程序退出前关闭转存文件，保证最后的数据落盘
            if (reciveSaver != null)
            {
                try { reciveSaver.Stop(); } catch (Exception) { }
                reciveSaver = null;
            }
        }

        // ------------------- 接收 -------------------

        /// <summary>
        /// 接收线程：默认与原程序一致——阻塞读，把一次“连续到达”的字节攒起来，读到超时（帧间隔）才作为一帧入库。
        /// 开启帧头识别后改为：跨 Read 攒进 frameBuffer，扫到任一配置帧头就把之前攒的字节切成一行，
        /// 帧头保留在新行开头；读超时则把缓冲剩余作为一行提交（无帧头报文仍靠超时成行）。
        /// </summary>
        public void reciveThread(object obj)
        {
            // 传入本线程负责的端口实例：关闭/重开后端口对象会换掉，旧线程据此自然退出，避免两个线程抢读同一个端口
            SerialPort ownPort = obj as SerialPort;
            while (!stopThread && commIsOpen && serialPort == ownPort)
            {
                SerialPort sp = serialPort;
                if (sp == null) break;

                byte[] buffer = new byte[1024];
                int num = 0;
                bool timedOut = false;
                try
                {
                    int got;
                    while (num < buffer.Length && (got = sp.Read(buffer, num, buffer.Length - num)) != 0)
                    {
                        num += got;
                    }
                }
                catch (TimeoutException)
                {
                    // 读超时＝这一帧字节之间的间隔到了（分帧超时，默认 17ms），按一次接收结束处理
                    timedOut = true;
                }
                catch (Exception)
                {
                    if (!commIsOpen) break;
                    Thread.Sleep(30);
                }

                if (num > 0)
                {
                    if (enableFrameHeader) feedFrameHeaderMode(buffer, num);
                    else onRecive(buffer, num);
                }
                // 帧头模式下读超时：把缓冲剩余作为一行提交（无帧头报文靠它成行）
                if (enableFrameHeader && timedOut) flushFrameBufferOnTimeout();

                Thread.Sleep(10);
            }
        }

        /// <summary>
        /// 帧头模式：把新读到的字节并入 frameBuffer，边攒边找帧头。
        /// 找到帧头 → 把帧头之前攒的字节作为一行提交；帧头处开新行。
        /// 没找到 → 留在缓冲里等下一批（因此帧头跨两次 Read 也能拼起来）。
        /// </summary>
        private void feedFrameHeaderMode(byte[] buffer, int count)
        {
            List<byte[]> headers = parsedFrameHeaders;
            List<byte[]> rows = new List<byte[]>();

            // 缓冲只在接收线程内读写；配置变更时 UI 线程会清空它，故加锁
            lock (frameBuffer)
            {
                stalledHeaderTimeouts = 0; // 有新字节到达，滞留计数清零
                for (int i = 0; i < count; i++) frameBuffer.Add(buffer[i]);

                // 反复扫描：一批数据里可能有多个帧头，需要切出多行。
                // 多个帧头有包含关系时（如 EB 90 EB 90 与 EB 90），同一位置取最长匹配，
                // 命中后跳过整个帧头再找下一个，避免长帧头内部的短帧头把它拦腰切断。
                while (true)
                {
                    // 1) 找第一个帧头起点（最长匹配）
                    int first = -1, firstLen = 0;
                    for (int pos = 0; pos < frameBuffer.Count; pos++)
                    {
                        int len = longestHeaderAt(pos, headers);
                        if (len > 0) { first = pos; firstLen = len; break; }
                    }
                    if (first < 0) break; // 没有帧头，留在缓冲等超时或下一批

                    // 2) 帧头之前若有字节，先单独成行（帧头前的数据不丢弃）
                    if (first > 0)
                    {
                        byte[] before = new byte[first];
                        frameBuffer.CopyTo(0, before, 0, first);
                        frameBuffer.RemoveRange(0, first);
                        rows.Add(before);
                        continue; // 重新扫描，此时缓冲以帧头开头
                    }

                    // 3) 缓冲以帧头开头(first==0)：从帧头之后找下一个帧头，定位本帧结束
                    int cut = -1;
                    for (int pos = firstLen; pos < frameBuffer.Count; pos++)
                    {
                        if (longestHeaderAt(pos, headers) > 0) { cut = pos; break; }
                    }
                    if (cut < 0) break; // 下一个帧头还没到，整帧留在缓冲等下一批

                    byte[] row = new byte[cut];
                    frameBuffer.CopyTo(0, row, 0, cut);
                    frameBuffer.RemoveRange(0, cut);
                    rows.Add(row);
                }
            }

            // onRecive 放到锁外，避免持锁时做条件发送等耗时操作
            for (int i = 0; i < rows.Count; i++) onRecive(rows[i], rows[i].Length);
        }

        /// <summary>
        /// 读超时：把缓冲剩余提交为一行。若尾部恰好是某个帧头的前缀（半包帧头），
        /// 只提交前缀之前的部分，把前缀留在缓冲里等下一批拼完整——避免跨 Read 的帧头被拦腰切开。
        /// </summary>
        private void flushFrameBufferOnTimeout()
        {
            List<byte[]> headers = parsedFrameHeaders;
            byte[] row = null;
            lock (frameBuffer)
            {
                if (frameBuffer.Count == 0) return;

                int keep = partialHeaderSuffixLength(headers);  // 尾部半包帧头长度
                if (keep > 0)
                {
                    // 尾部是半包帧头：先留着等下一批拼完整；连续多次超时仍无新字节则强制提交，避免卡死
                    stalledHeaderTimeouts++;
                    if (stalledHeaderTimeouts >= MaxStalledHeaderTimeouts)
                    {
                        keep = 0;
                        stalledHeaderTimeouts = 0;
                    }
                }
                int emit = frameBuffer.Count - keep;
                if (emit > 0)
                {
                    row = new byte[emit];
                    frameBuffer.CopyTo(0, row, 0, emit);
                    frameBuffer.RemoveRange(0, emit);
                }
            }
            if (row != null) onRecive(row, row.Length);
        }

        /// <summary>
        /// frameBuffer 的 pos 位置开始命中的最长帧头长度（完整匹配）；0 表示没命中。
        /// 帧头有包含关系时取最长，例如 EB 90 EB 90 与 EB 90 在同一起点同时命中时返回 4。
        /// </summary>
        private int longestHeaderAt(int pos, List<byte[]> headers)
        {
            int best = 0;
            for (int h = 0; h < headers.Count; h++)
            {
                byte[] header = headers[h];
                if (header.Length <= best) continue;                 // 已有更长命中，短的跳过
                if (pos + header.Length > frameBuffer.Count) continue;
                bool same = true;
                for (int j = 0; j < header.Length; j++)
                {
                    if (frameBuffer[pos + j] != header[j]) { same = false; break; }
                }
                if (same) best = header.Length;
            }
            return best;
        }

        /// <summary>缓冲尾部是否是某个帧头的前缀（半包帧头）。返回前缀长度，0 表示不是。</summary>
        private int partialHeaderSuffixLength(List<byte[]> headers)
        {
            if (frameBuffer.Count == 0) return 0;
            int best = 0;
            for (int h = 0; h < headers.Count; h++)
            {
                byte[] header = headers[h];
                int max = Math.Min(header.Length - 1, frameBuffer.Count);
                for (int k = max; k > best; k--)
                {
                    bool same = true;
                    for (int j = 0; j < k; j++)
                    {
                        if (frameBuffer[frameBuffer.Count - k + j] != header[j]) { same = false; break; }
                    }
                    if (same) { best = k; break; }
                }
            }
            return best;
        }

        private void onRecive(byte[] buffer, int count)
        {
            reciveMessageNum = reciveMessageNum + 1;
            reciveBytesNum = reciveBytesNum + count;

            byte[] data = new byte[count];
            Array.Copy(buffer, data, count);

            // 与源码一致：暂停显示不丢数据，接收行照常入表，只由 reflushDataView 跳过自动滚动
            OneSerialDataClass row = new OneSerialDataClass();
            row.inOrOut = "IN";
            row.buildTime = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff");
            row.hexData = toHexString(data);
            row.asciiData = toAsciiString(data);

            addRow(row);

            // 条件发送放在记录之后：先入表“收到的那一帧”，再由它触发发送，
            // 数据区里发送（OUT）就排在触发它的接收（IN）下面，符合“先收后发”的时序
            if (enableConditionSend) checkConditionSend(data);
        }

        private void checkConditionSend(byte[] data)
        {
            foreach (conditionSendDataClass item in list_conditionSend.ToArray())
            {
                if (!item.enable) continue;
                if (string.IsNullOrEmpty(item.reciveText) || string.IsNullOrEmpty(item.sendText)) continue;

                // 与原程序一致：整帧完全相等才算匹配，ASCII 优先，其次按 HEX 比较
                int mode = getConditionMatchMode(item.reciveText, data);
                if (mode == 1) trySend(item.sendText, false, false, false);
                else if (mode == 2) trySend(item.sendText, false, true, false);
            }
        }

        /// <summary>条件发送匹配方式：0=不匹配，1=ASCII 整帧相等，2=HEX 整帧相等。</summary>
        public static int getConditionMatchMode(string reciveText, byte[] data)
        {
            if (string.IsNullOrEmpty(reciveText) || data == null) return 0;

            string ascii = Encoding.GetEncoding("gb2312").GetString(data);
            if (reciveText.Trim() == ascii.Trim()) return 1;

            string targetHex = reciveText.ToLower().Trim().Replace(" ", "");
            string dataHex = bytesToHexNoSpace(data);
            if (targetHex == dataHex) return 2;
            return 0;
        }

        private static string bytesToHexNoSpace(byte[] data)
        {
            if (data == null || data.Length == 0) return "";
            StringBuilder sb = new StringBuilder(data.Length * 2);
            for (int i = 0; i < data.Length; i++) sb.Append(data[i].ToString("X2"));
            return sb.ToString().ToLowerInvariant();
        }

        // ------------------- 数据区入库（攒批 + 节流滚动） -------------------

        /// <summary>待入表缓冲：接收线程随时写入，UI 定时器批量入库，避免每行一次布局失效。</summary>
        private readonly System.Collections.Generic.List<OneSerialDataClass> pendingRows = new System.Collections.Generic.List<OneSerialDataClass>();
        private readonly object pendingLock = new object();
        private System.Windows.Threading.DispatcherTimer flushTimer;

        /// <summary>超过此行数丢弃最早的行，防止长时间收发内存无上限（导出/转存按当前剩余数据走）。</summary>
        private const int maxRows = 20000;

        public void addRow(OneSerialDataClass row)
        {
            // 高频收发：先攒批，50ms 定时器统一入表。逐行 BeginInvoke 会让 UI 线程每秒失效布局上百次。
            lock (pendingLock)
            {
                pendingRows.Add(row);
                if (flushTimer == null && mainWindow != null)
                {
                    flushTimer = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Background, mainWindow.Dispatcher)
                    {
                        Interval = TimeSpan.FromMilliseconds(50)
                    };
                    flushTimer.Tick += (s, e) => flushPendingRows();
                    flushTimer.Start();
                }
            }

            // 实时转存：每收一条立即落盘（txt/csv 直接追加，xlsx 由后台定时刷新），不经过攒批
            var saver = reciveSaver;
            if (saver != null) saver.Append(row);
        }

        /// <summary>把缓冲的行批量入表并按需滚动。只在 UI 线程调用。</summary>
        private void flushPendingRows()
        {
            System.Collections.Generic.List<OneSerialDataClass> batch;
            lock (pendingLock)
            {
                if (pendingRows.Count == 0) return;
                batch = new System.Collections.Generic.List<OneSerialDataClass>(pendingRows);
                pendingRows.Clear();
            }

            // 过滤开启时必须逐行走视图过滤；此时也照常加入集合，由 CollectionView 过滤显示
            bool added = false;
            foreach (var r in batch)
            {
                list_allData.Add(r);
                added = true;
            }

            // 行数上限：丢弃最早的数据行，保持内存有界
            int overflow = list_allData.Count - maxRows;
            if (overflow > 0)
            {
                for (int i = 0; i < overflow; i++) list_allData.RemoveAt(0);
            }

            if (added) scrollReciveToEnd();
        }

        /// <summary>
        /// 节流滚动：50ms 最多滚一次；且只在“跟随末尾”时才自动跟随，
        /// 用户向上翻历史时不被强行拽回最后一行。
        /// </summary>
        private DateTime lastAutoScroll = DateTime.MinValue;

        /// <summary>
        /// 是否跟随末尾。不能每次都用几何位置判断：窗口放大/还原会让视口高度变化而滚动位置不变，
        /// 几何判定会误认为“用户在看历史”从而永久停止跟随，所以改为记住用户意图。
        /// </summary>
        private bool followTail = true;

        private void scrollReciveToEnd()
        {
            if (mainWindow == null || isPauseDisplay || !followTail) return;
            DataGrid grid = mainWindow.dataGrid_recive;
            if (grid == null || list_allData.Count == 0) return;
            FindScrollViewer(grid); // 确保 ScrollChanged 已挂上（跟随意图靠它维护）

            // 非虚拟化或低频场景下保持原行为；虚拟化+高频时 50ms 一次足矣
            if ((DateTime.Now - lastAutoScroll).TotalMilliseconds < 50) return;
            lastAutoScroll = DateTime.Now;
            try
            {
                OneSerialDataClass last = list_allData[list_allData.Count - 1];
                grid.ScrollIntoView(last);
            }
            catch (Exception) { }
        }

        private ScrollViewer cachedReciveScroll;
        private ScrollViewer FindScrollViewer(DataGrid grid)
        {
            if (cachedReciveScroll != null && cachedReciveScroll.IsLoaded) return cachedReciveScroll;
            ScrollViewer result = null;
            Action<System.Windows.DependencyObject> walk = null;
            walk = d =>
            {
                if (result != null) return;
                var s = d as ScrollViewer;
                if (s != null) { result = s; return; }
                int n = VisualTreeHelper.GetChildrenCount(d);
                for (int i = 0; i < n; i++) walk(VisualTreeHelper.GetChild(d, i));
            };
            walk(grid);
            cachedReciveScroll = result;
            if (result != null) result.ScrollChanged += reciveScrollChanged;
            return result;
        }

        /// <summary>
        /// 滚动状态跟踪：只有“用户往上翻”（位置向小变化）才退出跟随；滚到底部再恢复跟随。
        /// 不能用 ViewportHeightChange 判断窗口尺寸变化——表格是整行滚动模式，事件里报的变化量与
        /// ViewportHeight 单位不一致，会造成每帧都误判而把用户的手动滚动拽回底部。
        /// </summary>
        private void reciveScrollChanged(object sender, ScrollChangedEventArgs e)
        {
            var sv = sender as ScrollViewer;
            if (sv == null) return;

            if (e.VerticalChange < -0.5) { followTail = false; return; } // 往上翻＝看历史

            double gap = sv.ExtentHeight - sv.ViewportHeight - sv.VerticalOffset;
            if (gap < 2.0) followTail = true;
        }

        /// <summary>
        /// 强制滚动到最新行，绕过贴底检测（暂停显示期间视图停在原地，恢复显示时
        /// 已不贴底，若仍走常规跟随判定就永远追不回最新行）。
        /// </summary>
        public void forceScrollReciveToEnd()
        {
            if (mainWindow == null || list_allData.Count == 0) return;
            followTail = true;                  // 恢复显示＝重新跟随末尾
            lastAutoScroll = DateTime.MinValue; // 重置节流，允许立即滚
            try
            {
                FindScrollViewer(mainWindow.dataGrid_recive);
                OneSerialDataClass last = list_allData[list_allData.Count - 1];
                mainWindow.dataGrid_recive.ScrollIntoView(last);
            }
            catch (Exception) { }
        }

        /// <summary>接收区内容实时转存器；为 null 表示当前未转存。</summary>
        public ReciveFileSaver reciveSaver { get; set; }

        private ICollectionView dataView;

        /// <summary>视图过滤：过滤关闭返回全部；过滤开启时按表达式只显示匹配行（原有行重新判定）。</summary>
        private bool dataViewFilter(object item)
        {
            if (!enableReciveFilter) return true;
            if (string.IsNullOrEmpty(filterText)) return true;

            OneSerialDataClass row = item as OneSerialDataClass;
            if (row == null) return true;

            byte[] data = hexDataToBytes(row.hexData);
            if (data == null) return true;
            return isSatisfaction(data);
        }

        /// <summary>把表格里的 "EB 90 55" 十六进制文本转回字节数组（与发送模式无关）。</summary>
        private static byte[] hexDataToBytes(string hex)
        {
            if (string.IsNullOrEmpty(hex)) return new byte[0];

            StringBuilder sb = new StringBuilder(hex.Length);
            foreach (char c in hex)
            {
                if (Uri.IsHexDigit(c)) sb.Append(c);
            }
            if (sb.Length == 0) return new byte[0];
            if (sb.Length % 2 != 0) sb.Append('0');

            byte[] result = new byte[sb.Length / 2];
            for (int i = 0; i < result.Length; i++)
            {
                result[i] = (byte)int.Parse(sb.ToString(i * 2, 2), NumberStyles.HexNumber);
            }
            return result;
        }

        /// <summary>
        /// 刷新数据区显示。refreshFilter 仅在过滤条件变化时传 true（重估全部旧行，开销大）；
        /// 普通加行不传——ObservableCollection 加行时视图会自动对新行套用过滤器，逐行 Refresh 会以
        /// Normal 优先级淹没 UI 线程，导致循环发送时界面卡死。
        /// </summary>
        public void reflushDataView(bool refreshFilter = false)
        {
            if (refreshFilter)
            {
                try
                {
                    if (dataView != null) dataView.Refresh();
                }
                catch (Exception) { }
            }

            if (mainWindow == null) return;
            // 与源码一致：暂停显示只跳过自动滚动，数据行仍然照常加入和刷新
            if (isPauseDisplay) return;
            if (list_allData.Count == 0) return;
            try
            {
                OneSerialDataClass last = list_allData[list_allData.Count - 1];
                mainWindow.dataGrid_recive.ScrollIntoView(last);
            }
            catch (Exception) { }
        }

        // ------------------- 发送 -------------------

        private string lastSendError;
        private DateTime lastClcErrorShow = DateTime.MinValue;

        public void send(string text)
        {
            trySend(text, false);
        }

        public void sendFromUi(string text)
        {
            text = completeHexTail(text);
            trySend(text, true);
        }

        /// <summary>
        /// HEX 模式下若最后落单一个十六进制位，点击发送时把它补 0 并同步显示到输入框。
        /// 例如 "12 34 56 78 9E E1 1" => "12 34 56 78 9E E1 10"
        /// </summary>
        private string completeHexTail(string text)
        {
            string complete = padHexTail(text);
            if (complete != text) sendText = complete;
            return complete;
        }

        /// <summary>HEX 模式下末尾落单一位时补 0 并重新两两分组；不需要补时原样返回。</summary>
        private string padHexTail(string text)
        {
            if (!isSendHex) return text;
            if (string.IsNullOrEmpty(text) || text.Trim().Length == 0) return text;

            StringBuilder hex = new StringBuilder(text.Length);
            foreach (char c in text)
            {
                if (Uri.IsHexDigit(c)) hex.Append(char.ToUpperInvariant(c));
            }
            if (hex.Length == 0 || hex.Length % 2 == 0) return text;

            hex.Append('0');
            StringBuilder result = new StringBuilder(hex.Length + hex.Length / 2);
            for (int i = 0; i < hex.Length; i++)
            {
                if (i > 0 && i % 2 == 0) result.Append(' ');
                result.Append(hex[i]);
            }
            return result.ToString();
        }

        private bool trySend(string text, bool showMessage)
        {
            return trySend(text, showMessage, isSendHex, true);
        }

        private bool trySend(string text, bool showMessage, bool hexMode)
        {
            return trySend(text, showMessage, hexMode, true);
        }

        private bool trySend(string text, bool showMessage, bool hexMode, bool appendCheck)
        {
            if (!commIsOpen || serialPort == null)
            {
                lastSendError = "串口未打开";
                if (showMessage) MessageBox.Show("请先打开串口。", "提示");
                return false;
            }
            if (string.IsNullOrEmpty(text)) return true;

            byte[] body = parseTextToBytes(text, hexMode);
            if (body == null)
            {
                lastSendError = "HEX 数据格式不正确（" + text + "）";
                if (showMessage) MessageBox.Show("请输入正确的HEX数据。", "提示");
                return false;
            }
            // 与原程序一致：纯空格 / 空内容不发送、不记行
            if (body.Length == 0) return true;

            byte[] check = appendCheck ? checkMethod.GetCheckBytes(body) : new byte[0];
            byte[] all = new byte[body.Length + check.Length];
            Array.Copy(body, 0, all, 0, body.Length);
            Array.Copy(check, 0, all, body.Length, check.Length);

            try
            {
                serialPort.Write(all, 0, all.Length);
            }
            catch (Exception ex)
            {
                lastSendError = ex.Message;
                if (showMessage) MessageBox.Show(ex.Message, "错误");
                return false;
            }

            sendMessageNum = sendMessageNum + 1;
            sendBytesNum = sendBytesNum + all.Length;

            OneSerialDataClass row = new OneSerialDataClass();
            row.inOrOut = "OUT";
            row.buildTime = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff");
            row.hexData = toHexString(all);
            row.asciiData = toAsciiString(all);
            addRow(row);
            return true;
        }

        private void addClcSend()
        {
            clcSendDataClass item = new clcSendDataClass();
            // 循环发送开启后已禁止点“添加”，新行不会再在循环运行中被勾上，恢复默认勾选（与源码一致）
            item.enable = true;
            item.content = "";
            list_clcSend.Add(item);
        }

        private void addConditionSend()
        {
            conditionSendDataClass item = new conditionSendDataClass();
            // 条件发送开启后已禁止点“添加”，新行不会再在条件运行中被勾上，恢复默认勾选（与源码一致）
            item.enable = true;
            item.reciveText = "";
            item.sendText = "";
            list_conditionSend.Add(item);
        }

        // ------------------- 循环发送 / 条件发送 的 CSV 导入导出 -------------------

        /// <summary>循环发送 → CSV 文本（列：使能,内容）。</summary>
        public string clcSendToCsv()
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("使能,内容\r\n");
            foreach (clcSendDataClass item in list_clcSend)
            {
                sb.Append(CsvTableIO.BuildLine(item.enable ? "1" : "0", item.content));
                sb.Append("\r\n");
            }
            return sb.ToString();
        }

        /// <summary>CSV 文本 → 循环发送（覆盖当前列表），返回导入的行数。</summary>
        public int clcSendFromCsv(string text)
        {
            List<List<string>> rows = CsvTableIO.Parse(text);
            List<clcSendDataClass> parsed = new List<clcSendDataClass>();

            int startRow = 0;
            if (rows.Count > 0 && CsvTableIO.LooksLikeHeader(rows[0])) startRow = 1;
            for (int r = startRow; r < rows.Count; r++)
            {
                List<string> row = rows[r];
                if (CsvTableIO.IsBlankRow(row)) continue;

                string enableText = row.Count > 0 ? row[0] : "";
                string content = row.Count > 1 ? row[1] : "";
                content = content == null ? "" : content.Trim();

                clcSendDataClass item = new clcSendDataClass();
                item.content = content;
                item.enable = string.IsNullOrEmpty((enableText ?? "").Trim())
                    ? !string.IsNullOrEmpty(content)
                    : CsvTableIO.ParseBool(enableText, true);
                parsed.Add(item);
            }

            list_clcSend.Clear();
            foreach (clcSendDataClass item in parsed) list_clcSend.Add(item);
            return parsed.Count;
        }

        /// <summary>条件发送 → CSV 文本（列：使能,收到,发送）。</summary>
        public string conditionSendToCsv()
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("使能,收到,发送\r\n");
            foreach (conditionSendDataClass item in list_conditionSend)
            {
                sb.Append(CsvTableIO.BuildLine(item.enable ? "1" : "0", item.reciveText, item.sendText));
                sb.Append("\r\n");
            }
            return sb.ToString();
        }

        /// <summary>CSV 文本 → 条件发送（覆盖当前列表），返回导入的行数。</summary>
        public int conditionSendFromCsv(string text)
        {
            List<List<string>> rows = CsvTableIO.Parse(text);
            List<conditionSendDataClass> parsed = new List<conditionSendDataClass>();

            int startRow = 0;
            if (rows.Count > 0 && CsvTableIO.LooksLikeHeader(rows[0])) startRow = 1;
            for (int r = startRow; r < rows.Count; r++)
            {
                List<string> row = rows[r];
                if (CsvTableIO.IsBlankRow(row)) continue;

                string enableText = row.Count > 0 ? row[0] : "";
                string recive = row.Count > 1 ? row[1] : "";
                string send = row.Count > 2 ? row[2] : "";
                recive = recive == null ? "" : recive.Trim();
                send = send == null ? "" : send.Trim();

                conditionSendDataClass item = new conditionSendDataClass();
                item.reciveText = recive;
                item.sendText = send;
                item.enable = string.IsNullOrEmpty((enableText ?? "").Trim())
                    ? (!string.IsNullOrEmpty(recive) || !string.IsNullOrEmpty(send))
                    : CsvTableIO.ParseBool(enableText, true);
                parsed.Add(item);
            }

            list_conditionSend.Clear();
            foreach (conditionSendDataClass item in parsed) list_conditionSend.Add(item);
            return parsed.Count;
        }

        // ------------------- 循环发送 -------------------

        private void clcSendThread()
        {
            while (!stopThread)
            {
                try
                {
                    if (enableClcSend && commIsOpen)
                    {
                        int interval = normalizeClcInterval(clcInterval);
                        // 与原程序一致：循环周期下限 20ms，低于下限时回写为 20
                        if (interval == 20 && clcInterval != "20") setClcIntervalText("20");

                        if ((DateTime.Now - lastTimeClcSend).TotalMilliseconds >= interval)
                        {
                            lastTimeClcSend = DateTime.Now;
                            clcSendDataClass item = getOneClcSendData();
                            if (item != null)
                            {
                                // 取到行到真正发送之间用户可能已取消勾选，再确认一次
                                if (!enableClcSend) continue;
                                // 与原程序一致：当前发送行整行高亮 YellowGreen，其余行恢复白色
                                highlightClcRow(item);

                                // 循环行同样处理：末尾落单一位时自动补 0，并回写表格里的内容
                                string text = item.content;
                                string complete = padHexTail(text);
                                if (complete != text) updateClcRowContent(item, complete);
                                if (!trySend(complete, false, isSendHex, false)) notifyClcError();
                            }
                        }
                    }
                }
                catch (Exception) { }
                Thread.Sleep(5);
            }
        }

        private bool clcErrorNotified;

        /// <summary>后台线程回写循环行内容（封送到 UI 线程）。</summary>
        private void updateClcRowContent(clcSendDataClass item, string text)
        {
            Dispatcher dispatcher = mainWindow != null ? mainWindow.Dispatcher : Dispatcher.CurrentDispatcher;
            dispatcher.BeginInvoke(new Action(() =>
            {
                item.content = text;
            }), DispatcherPriority.Background);
        }

        /// <summary>周期低于下限时把 20 回写到周期输入框（封送到 UI 线程）。</summary>
        private void setClcIntervalText(string text)
        {
            if (clcInterval == text) return;
            Dispatcher dispatcher = mainWindow != null ? mainWindow.Dispatcher : Dispatcher.CurrentDispatcher;
            dispatcher.BeginInvoke(new Action(() =>
            {
                if (clcInterval != text) clcInterval = text;
            }), DispatcherPriority.Background);
        }

        /// <summary>解析循环周期，小于 20ms（或非法）时取下限 20ms。</summary>
        public static int normalizeClcInterval(string text)
        {
            int interval;
            if (!int.TryParse(text, out interval) || interval < 20) return 20;
            return interval;
        }

        /// <summary>把当前循环发送行高亮成 YellowGreen，其余行恢复白色（与源码行为一致）。</summary>
        private void highlightClcRow(clcSendDataClass active)
        {
            if (mainWindow == null) return;
            mainWindow.Dispatcher.BeginInvoke(new Action(() =>
            {
                DataGrid grid = mainWindow.clcSendDataGrid;
                if (grid == null) return;

                for (int i = 0; i < grid.Items.Count; i++)
                {
                    DataGridRow row = grid.ItemContainerGenerator.ContainerFromIndex(i) as DataGridRow;
                    if (row == null) continue;
                    row.Background = object.ReferenceEquals(grid.Items[i], active) ? Brushes.YellowGreen : Brushes.White;
                }
            }), DispatcherPriority.Normal);
        }

        /// <summary>循环发送失败时提示一次（每次开启循环发送只提示一次，避免反复弹框）。</summary>
        private void notifyClcError()
        {
            if (clcErrorNotified) return;
            if ((DateTime.Now - lastClcErrorShow).TotalSeconds < 2) return;
            lastClcErrorShow = DateTime.Now;
            clcErrorNotified = true;

            string message = "循环发送失败：" + (string.IsNullOrEmpty(lastSendError) ? "未知错误" : lastSendError);
            Dispatcher dispatcher = mainWindow != null ? mainWindow.Dispatcher : Dispatcher.CurrentDispatcher;
            dispatcher.BeginInvoke(new Action(() =>
            {
                MessageBox.Show(message, "提示");
            }), DispatcherPriority.Background);
        }

        public clcSendDataClass getOneClcSendData()
        {
            List<clcSendDataClass> enableList = new List<clcSendDataClass>();
            foreach (clcSendDataClass item in list_clcSend.ToArray())
            {
                if (item.enable && !string.IsNullOrEmpty(item.content)) enableList.Add(item);
            }
            if (enableList.Count == 0) return null;

            if (clcSendIndex >= enableList.Count) clcSendIndex = 0;
            clcSendDataClass result = enableList[clcSendIndex];
            clcSendIndex = (clcSendIndex + 1) % enableList.Count;
            return result;
        }

        // ------------------- 校验值显示 -------------------

        public void reflushCheckText()
        {
            updateCheckText();
        }

        private void updateCheckText()
        {
            byte[] body = parseTextToBytes(sendText);
            string text = "";
            if (body != null && body.Length > 0 && checkMethod != null)
            {
                byte[] check = checkMethod.GetCheckBytes(body);
                text = formatCheckText(check);
            }
            sendCheckText = text;
        }

        /// <summary>校验码显示格式（与原程序一致）：多字节按低字节在前、每字节后跟一个空格；单字节不加空格。</summary>
        private static string formatCheckText(byte[] check)
        {
            if (check == null || check.Length == 0) return "";
            if (check.Length == 1) return check[0].ToString("X2");

            StringBuilder sb = new StringBuilder(check.Length * 3);
            foreach (byte b in check)
            {
                sb.Append(b.ToString("X2"));
                sb.Append(' ');
            }
            return sb.ToString();
        }

        // ------------------- 过滤表达式 -------------------

        /// <summary>解析 "b[0] = 0xEB" 形式的单个条件。</summary>
        public bool parseFilter(string s, out int index, out byte value)
        {
            index = -1;
            value = 0;
            if (string.IsNullOrEmpty(s)) return false;

            Cursor c = new Cursor(s.Trim());
            return readCondition(c, out index, out value) && c.atEnd();
        }

        /// <summary>判断数据是否满足过滤表达式。</summary>
        public bool isSatisfaction(byte[] data)
        {
            return isSatisfaction(data, null);
        }

        public bool isSatisfaction(OneSerialDataClass oneData, Dictionary<int, byte> dic)
        {
            if (dic == null) return true;
            byte[] data = parseTextToBytes(oneData.hexData);
            if (data == null) return true;
            foreach (KeyValuePair<int, byte> pair in dic)
            {
                if (pair.Key < 0 || pair.Key >= data.Length) return false;
                if (data[pair.Key] != pair.Value) return false;
            }
            return true;
        }

        private bool isSatisfaction(byte[] data, object dummy)
        {
            if (string.IsNullOrEmpty(filterText)) return true;
            Cursor c = new Cursor(filterText);
            try
            {
                bool result = readOr(c, data);
                return result;
            }
            catch (Exception)
            {
                return true;
            }
        }

        private class Cursor
        {
            public string text;
            public int pos;

            public Cursor(string text)
            {
                this.text = text;
                this.pos = 0;
            }

            public bool atEnd()
            {
                skipSpace();
                return pos >= text.Length;
            }

            public void skipSpace()
            {
                while (pos < text.Length && (text[pos] == ' ' || text[pos] == '\t')) pos++;
            }

            public bool startsWith(string s)
            {
                skipSpace();
                return pos + s.Length <= text.Length && text.Substring(pos, s.Length) == s;
            }
        }

        private bool readOr(Cursor c, byte[] data)
        {
            bool result = readAnd(c, data);
            while (c.startsWith("||"))
            {
                c.pos += 2;
                bool right = readAnd(c, data);
                result = result || right;
            }
            return result;
        }

        private bool readAnd(Cursor c, byte[] data)
        {
            bool result = readFactor(c, data);
            while (c.startsWith("&&"))
            {
                c.pos += 2;
                bool right = readFactor(c, data);
                result = result && right;
            }
            return result;
        }

        private bool readFactor(Cursor c, byte[] data)
        {
            c.skipSpace();
            if (c.pos < c.text.Length && c.text[c.pos] == '(')
            {
                c.pos++;
                bool result = readOr(c, data);
                c.skipSpace();
                if (c.pos < c.text.Length && c.text[c.pos] == ')') c.pos++;
                return result;
            }

            int index;
            byte value;
            if (!readCondition(c, out index, out value)) return true;
            if (data == null || index < 0 || index >= data.Length) return false;
            return data[index] == value;
        }

        private bool readCondition(Cursor c, out int index, out byte value)
        {
            index = -1;
            value = 0;
            c.skipSpace();
            if (c.pos >= c.text.Length) return false;
            if (c.text[c.pos] != 'b' && c.text[c.pos] != 'B') return false;
            c.pos++;

            c.skipSpace();
            if (c.pos >= c.text.Length || c.text[c.pos] != '[') return false;
            c.pos++;

            c.skipSpace();
            int start = c.pos;
            while (c.pos < c.text.Length && char.IsDigit(c.text[c.pos])) c.pos++;
            if (c.pos == start) return false;
            index = int.Parse(c.text.Substring(start, c.pos - start));
            c.skipSpace();
            if (c.pos >= c.text.Length || c.text[c.pos] != ']') return false;
            c.pos++;

            c.skipSpace();
            if (c.startsWith("==")) c.pos += 2;
            else if (c.pos < c.text.Length && c.text[c.pos] == '=') c.pos++;
            else return false;

            c.skipSpace();
            if (c.startsWith("0x") || c.startsWith("0X")) c.pos += 2;
            start = c.pos;
            while (c.pos < c.text.Length && Uri.IsHexDigit(c.text[c.pos])) c.pos++;
            if (c.pos == start || c.pos - start > 2) return false;
            value = (byte)int.Parse(c.text.Substring(start, c.pos - start), NumberStyles.HexNumber);
            return true;
        }

        // ------------------- 数据转换 -------------------

        /// <summary>把输入框文本转成字节数组：HEX 模式按十六进制，ASCII 模式按 GB2312。</summary>
        public byte[] parseTextToBytes(string text)
        {
            return parseTextToBytes(text, isSendHex);
        }

        /// <summary>按指定的发送模式解析文本，条件发送会按匹配类型独立指定 ASCII/HEX。</summary>
        public byte[] parseTextToBytes(string text, bool hexMode)
        {
            if (string.IsNullOrEmpty(text)) return new byte[0];

            if (hexMode)
            {
                if (text.Trim().Length == 0) return new byte[0];

                // 与原程序一致：只保留十六进制字符，其余字符（空格、逗号、换行等）全部丢弃
                StringBuilder hex = new StringBuilder(text.Length);
                foreach (char c in text)
                {
                    if (Uri.IsHexDigit(c)) hex.Append(c);
                }
                string clean = hex.ToString();
                if (clean.Length == 0) clean = "0";
                // 奇数位时末尾补 0（原程序行为：123456789 => 12 34 56 78 90，34567 => 34 56 70）
                if (clean.Length % 2 != 0) clean += "0";

                List<byte> result = new List<byte>();
                for (int i = 0; i < clean.Length; i += 2)
                {
                    result.Add((byte)Convert.ToInt32(clean.Substring(i, 2), 16));
                }
                return result.ToArray();
            }

            return Encoding.GetEncoding("gb2312").GetBytes(text);
        }

        public string toHexString(byte[] data)
        {
            if (data == null || data.Length == 0) return "";
            StringBuilder sb = new StringBuilder(data.Length * 3);
            for (int i = 0; i < data.Length; i++)
            {
                if (i > 0) sb.Append(' ');
                sb.Append(data[i].ToString("X2"));
            }
            return sb.ToString();
        }

        public string toAsciiString(byte[] data)
        {
            if (data == null || data.Length == 0) return "";
            StringBuilder sb = new StringBuilder(data.Length);
            foreach (byte b in data)
            {
                if (b >= 32 && b <= 126) sb.Append((char)b);
                else sb.Append('.');
            }
            return sb.ToString();
        }

        // ------------------- 配置持久化 -------------------

        /// <summary>读取 user.config（%LOCALAPPDATA%\五味子串口调试助手\...\user.config）。</summary>
        private void loadSettings()
        {
            try
            {
                Dictionary<string, string> config = Properties.UserConfig.Load();

                string text = Get(config, "sendText");
                if (text != null) sendText = text;

                string interval = Get(config, "clcInterval");
                clcInterval = string.IsNullOrEmpty(interval) ? "0" : interval;

                // 时间列是否显示年月日：缺省（旧配置）时为 true，保持原有显示
                string showDate = Get(config, "isShowTimeWithDate");
                if (showDate != null) isShowTimeWithDate = showDate == "1";

                // 分帧超时：旧配置没有该键时保持默认 17ms（原程序值）
                string timeout = Get(config, "reciveTimeoutMs");
                int timeoutValue;
                if (!string.IsNullOrEmpty(timeout) && int.TryParse(timeout, out timeoutValue))
                    reciveTimeoutMs = timeoutValue;

                // 帧头识别：默认关闭；帧头列表每行一个，| 是分隔（与现有多行配置一致）
                string headerEnable = Get(config, "enableFrameHeader");
                enableFrameHeader = headerEnable == "1";
                string headers = Get(config, "frameHeaders");
                if (!string.IsNullOrEmpty(headers))
                    frameHeadersText = headers.Replace('|', '\n');

                string clc = Get(config, "clcSendText");
                if (!string.IsNullOrEmpty(clc))
                {
                    string clcEnable = Get(config, "clcSendEnable");
                    string[] enables = clcEnable == null ? null : clcEnable.Split('|');
                    int index = 0;
                    foreach (string item in clc.Split('|'))
                    {
                        clcSendDataClass row = new clcSendDataClass();
                        // 旧配置没有 clcSendEnable 时：有内容的行保持勾选，空行不再默认勾选
                        row.enable = enables == null ? !string.IsNullOrEmpty(item) : (index < enables.Length && enables[index] == "1");
                        row.content = item;
                        list_clcSend.Add(row);
                        index++;
                    }
                }

                string condition = Get(config, "conditionSendText");
                if (!string.IsNullOrEmpty(condition))
                {
                    string conditionEnable = Get(config, "conditionSendEnable");
                    string[] enables = conditionEnable == null ? null : conditionEnable.Split('|');
                    string[] parts = condition.Split('|');
                    int rowIndex = 0;
                    for (int i = 0; i < parts.Length; i += 2)
                    {
                        conditionSendDataClass row = new conditionSendDataClass();
                        string sendText = (i + 1 < parts.Length) ? parts[i + 1] : "";
                        // 旧配置没有 conditionSendEnable 时：有内容的行保持勾选，空行不再默认勾选
                        bool hasContent = !string.IsNullOrEmpty(parts[i]) || !string.IsNullOrEmpty(sendText);
                        row.enable = enables == null ? hasContent : (rowIndex < enables.Length && enables[rowIndex] == "1");
                        row.reciveText = parts[i];
                        row.sendText = sendText;
                        list_conditionSend.Add(row);
                        rowIndex++;
                    }
                }

                // 自定义校验参数
                string cw = Get(config, "customCheckWidth");
                if (!string.IsNullOrEmpty(cw)) customCheck.p.width = cw == "8" ? 8 : 16;
                string cp = Get(config, "customCheckPoly");
                if (!string.IsNullOrEmpty(cp)) customCheck.p.poly = Convert.ToInt32(cp, 16);
                string ci = Get(config, "customCheckInit");
                if (!string.IsNullOrEmpty(ci)) customCheck.p.init = Convert.ToInt32(ci, 16);
                string cx = Get(config, "customCheckXorout");
                if (!string.IsNullOrEmpty(cx)) customCheck.p.xorout = Convert.ToInt32(cx, 16);
                string crIn = Get(config, "customCheckRefin");
                if (!string.IsNullOrEmpty(crIn)) customCheck.p.refin = crIn == "1";
                string crOut = Get(config, "customCheckRefout");
                if (!string.IsNullOrEmpty(crOut)) customCheck.p.refout = crOut == "1";
                string cs = Get(config, "customCheckSkip");
                if (!string.IsNullOrEmpty(cs)) customCheck.p.skipBytes = int.Parse(cs);
                string cbe = Get(config, "customCheckBigEndian");
                if (!string.IsNullOrEmpty(cbe)) customCheck.p.bigEndian = cbe == "1";
            }
            catch (Exception) { }
        }

        private static string Get(Dictionary<string, string> config, string key)
        {
            return config.ContainsKey(key) ? config[key] : null;
        }

        /// <summary>写回 user.config，文本用 '|' 拼接（与原程序一致）。</summary>
        public void saveSettings()
        {
            try
            {
                Dictionary<string, string> config = new Dictionary<string, string>();

                config["sendText"] = sendText ?? "";
                config["clcInterval"] = clcInterval ?? "0";
                config["isShowTimeWithDate"] = isShowTimeWithDate ? "1" : "0";
                config["reciveTimeoutMs"] = reciveTimeoutMs.ToString();
                config["enableFrameHeader"] = enableFrameHeader ? "1" : "0";
                config["frameHeaders"] = (frameHeadersText ?? "").Replace("\r\n", "\n").Replace('\r', '\n').Replace('\n', '|');

                StringBuilder clc = new StringBuilder();
                StringBuilder clcEnable = new StringBuilder();
                for (int i = 0; i < list_clcSend.Count; i++)
                {
                    if (i > 0) clc.Append('|');
                    clc.Append(list_clcSend[i].content ?? "");
                    if (i > 0) clcEnable.Append('|');
                    clcEnable.Append(list_clcSend[i].enable ? "1" : "0");
                }
                config["clcSendText"] = clc.ToString();
                config["clcSendEnable"] = clcEnable.ToString();

                StringBuilder condition = new StringBuilder();
                StringBuilder conditionEnable = new StringBuilder();
                for (int i = 0; i < list_conditionSend.Count; i++)
                {
                    if (i > 0) condition.Append('|');
                    condition.Append(list_conditionSend[i].reciveText ?? "");
                    condition.Append('|');
                    condition.Append(list_conditionSend[i].sendText ?? "");
                    if (i > 0) conditionEnable.Append('|');
                    conditionEnable.Append(list_conditionSend[i].enable ? "1" : "0");
                }
                config["conditionSendText"] = condition.ToString();
                config["conditionSendEnable"] = conditionEnable.ToString();

                // 自定义校验参数
                config["customCheckWidth"] = customCheck.p.width == 8 ? "8" : "16";
                config["customCheckPoly"] = customCheck.p.poly.ToString("X4");
                config["customCheckInit"] = customCheck.p.init.ToString("X4");
                config["customCheckXorout"] = customCheck.p.xorout.ToString("X4");
                config["customCheckRefin"] = customCheck.p.refin ? "1" : "0";
                config["customCheckRefout"] = customCheck.p.refout ? "1" : "0";
                config["customCheckSkip"] = customCheck.p.skipBytes.ToString();
                config["customCheckBigEndian"] = customCheck.p.bigEndian ? "1" : "0";

                Properties.UserConfig.Save(config);
            }
            catch (Exception) { }
        }

        // ------------------- 其它界面动作 -------------------

        public void clearRecive()
        {
            // 清掉攒批缓冲，避免清空后缓冲里的旧行又渗回来
            lock (pendingLock) pendingRows.Clear();
            followTail = true;
            list_allData.Clear();
        }

        public void resetCounter()
        {
            sendMessageNum = 0;
            sendBytesNum = 0;
            reciveMessageNum = 0;
            reciveBytesNum = 0;
        }

        public string buildAllText()
        {
            StringBuilder sb = new StringBuilder();
            int i = 0;
            foreach (OneSerialDataClass row in list_allData)
            {
                if (i > 0) sb.Append("\r\n");
                // IN/OUT 定宽补齐，保证时间戳和数据列在 txt 中纵向对齐（时间戳为固定 23 字符）
                sb.Append(row.inOrOut.PadRight(3)).Append("  ").Append(row.buildTime).Append("  ");
                sb.Append(isDisplayHex ? row.hexData : row.asciiData);
                i++;
            }
            return sb.ToString();
        }

        // ------------------- 报文转存文件 -------------------

        /// <summary>
        /// 转存 TXT 的日志格式：每组为 “头部一行 + 数据一行 + 空一行”。
        /// 头部形如 [时间]# RECV HEX>；显示 HEX 时输出 HEX 数据，只显示 ASCII 时输出 ASCII 字符串。
        /// </summary>
        public string buildTxtLog()
        {
            StringBuilder sb = new StringBuilder();
            bool useAscii = !isDisplayHex && isDisplayAscii;
            string tag = useAscii ? "ASCII" : "HEX";

            foreach (OneSerialDataClass row in list_allData)
            {
                sb.Append('[').Append(row.buildTime).Append("]# ")
                  .Append(row.inOrOut == "IN" ? "RECV" : "SEND")
                  .Append(' ').Append(tag).Append('>').Append("\r\n");
                sb.Append(useAscii ? row.asciiData : bytesWithTrailingSpace(row.hexData)).Append("\r\n");
                sb.Append("\r\n");
            }
            return sb.ToString();
        }

        /// <summary>HEX 数据每字节后补一个空格（行尾也带），与样本日志保持一致。</summary>
        private static string bytesWithTrailingSpace(string hex)
        {
            if (string.IsNullOrEmpty(hex)) return "";
            return hex.TrimEnd() + " ";
        }

        /// <summary>转存 CSV：ASCII 列仅在勾选“显示ASCII”时输出。</summary>
        public string buildCsv()
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("方向,时间,HEX数据");
            if (isDisplayAscii) sb.Append(",ASCII数据");
            sb.Append("\r\n");
            sb.Append(buildCsvDataRowsOnly());
            return sb.ToString();
        }

        /// <summary>只输出 CSV 数据行（不含表头），供“追加”到已有文件时使用。</summary>
        public string buildCsvDataRowsOnly()
        {
            StringBuilder sb = new StringBuilder();
            bool withAscii = isDisplayAscii;

            foreach (OneSerialDataClass row in list_allData)
            {
                sb.Append(csvField(row.inOrOut == "IN" ? "RECV" : "SEND")).Append(',')
                  .Append(csvField(TimeText.ForCsv(row.buildTime))).Append(',')
                  .Append(csvField(row.hexData));
                if (withAscii) sb.Append(',').Append(csvField(row.asciiData));
                sb.Append("\r\n");
            }
            return sb.ToString();
        }

        /// <summary>CSV 字段转义：含逗号、双引号、换行时用双引号包裹，内部双引号翻倍。</summary>
        private static string csvField(string value)
        {
            if (value == null) return "";
            if (value.IndexOfAny(new[] { ',', '"', '\r', '\n' }) >= 0)
                return "\"" + value.Replace("\"", "\"\"") + "\"";
            return value;
        }

        /// <summary>转存 XLSX 的行数组（首行为表头），ASCII 列仅在勾选“显示ASCII”时输出。</summary>
        public System.Collections.Generic.List<string[]> buildXlsxRows()
        {
            var rows = new System.Collections.Generic.List<string[]>();
            bool withAscii = isDisplayAscii;

            rows.Add(withAscii
                ? new[] { "方向", "时间", "HEX数据", "ASCII数据" }
                : new[] { "方向", "时间", "HEX数据" });

            foreach (OneSerialDataClass row in list_allData)
            {
                string dir = row.inOrOut == "IN" ? "RECV" : "SEND";
                rows.Add(withAscii
                    ? new[] { dir, row.buildTime, row.hexData, row.asciiData }
                    : new[] { dir, row.buildTime, row.hexData });
            }
            return rows;
        }
    }
}
