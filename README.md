# 五味子串口调试助手1.0 —— 复刻版

原软件的 1:1 复刻实现：WPF + .NET Framework 4.8，**x64 单文件 exe，无任何第三方依赖**（只引用 .NET Framework 自带程序集）。

> 工程/解决方案名统一为 `SerialAssistant`（文件夹 `SerialAssistant`、`SerialAssistant.sln`、`SerialAssistant.csproj`），程序集名仍为 `五味子串口调试助手`，因此生成的 exe 依旧是 `五味子串口调试助手.exe`，窗口标题与配置目录也保持与原版一致。

## 打开与编译

- 用 Visual Studio 2022 打开 `SerialAssistant.sln`（配置为 `Release|x64` / `Debug|x64`），直接生成即可。
- 一键编译脚本 `build.bat`（自动找 MSBuild；本机缺 .NET Framework 4.8 targeting pack 时会先把引用程序集下载到 `tools\`，该目录已在 `.gitignore` 里）：

```
build.bat                    # Release|x64（命令行调用结束即退出）
build.bat Debug              # Debug|x64
build.bat Release rebuild    # 先清理再全量重编
```

- 双击运行时脚本会在结束处停住（提示“Press any key to close this window”），方便看编译结果和报错；从命令行/脚本调用则直接退出。需要双击也不停时加 `nopause` 参数，例如 `build.bat Release nopause`。

- 手动命令行编译（需要 .NET Framework 4.8 引用程序集；若本机缺 "targeting pack"，加 `TargetFrameworkRootPath` 指向引用程序集目录）：

```
MSBuild.exe SerialAssistant.csproj /p:Configuration=Release /p:Platform=x64 ^
  /p:TargetFrameworkRootPath=<引用程序集目录>\build
```

产物：`bin\Release\五味子串口调试助手.exe`（PE32+，Machine 0x8664，单文件，直接拷贝运行）。

## 复刻内容

- 界面：1200×640 主窗口、7:3 双列布局、串口配置(200 宽)/统计区/功能区/发送区/数据区，右侧循环发送区与条件发送区两个 GroupBox；字体 Microsoft YaHei UI 12；ON/OFF 拨动开关图、过滤框水印、IN 行绿色底、选中单元格浅绿等细节均按原程序还原。
- 端口下拉（Paras：端口/波特率/数据位/校验/停止位，鼠标移入刷新端口列表）。
- 收发数据表格：IN/OUT、时间、HEX 数据、ASCII 数据（HEX/ASCII 列按勾选切换显示）。
- 发送：HEX/ASCII 两种解析模式，8 种校验（无校验/校验和-16/-32/-8/放电仪/CRC16CCITT/CRC16RTU/CRC8），校验值随输入实时显示。校验码字节顺序按原程序：校验和与 CRC16CCITT/CRC16RTU 低字节在前，放电仪（CCITT 取反）高字节在前，CRC8 使用多项式 0x31；多字节校验码末尾带一个空格，显示框内文字居中。
- 接收过滤：支持 `b[0] = 0xEB && b[1] = 0x90 || b[5] = 0x55`，含括号与 &&/|| 优先级。过滤只作用于显示（与原程序一致）：数据照常入表，勾选“启用接收过滤”时立即把已有行一起按表达式筛选，取消勾选则全部恢复显示；过滤框的提示文字只在内容为空时显示，输入后被隐藏。
- 循环发送（周期 ms、表内轮询、使能开关）、条件发送（收到指定内容即发送指定内容）、统计计数（双击清零）、复制所有、清空显示、暂停/继续显示。循环行只有勾了“使能”才会被轮询发送（未勾的行跳过、内容留空的行也跳过）；条件发送行同样只对勾了“使能”的行生效。循环行在 HEX 模式下发送时若末尾落单一位，会自动补 0 并把补好的内容回写到表格里。
- 关闭窗口时结束收发线程并关闭串口。

## 配置持久化

关闭窗口时把 4 项用户配置写入 `user.config`，启动时读回，键名与格式与原程序一致：

- 位置：`%LOCALAPPDATA%\五味子串口调试助手\<exe文件名>_Url_<exe路径哈希>\<AssemblyVersion>\user.config`
- 键：`sendText`（发送框内容）、`clcInterval`（循环周期）、`clcSendText`（循环发送表内容，多行用 `|` 拼接）、`conditionSendText`（条件发送表，`如收到|则发送` 依次用 `|` 拼接）
- 因路径哈希取自 exe 完整路径，换目录或改名会生成一份新配置（与原程序行为一致）。
- 删除 `%LOCALAPPDATA%\五味子串口调试助手` 目录即恢复默认。

实现见 `Properties\UserConfig.cs`（自己读写同一格式的 XML，不依赖 `exe.config`，保证仍是单文件 exe）。

## 说明

- 原程序"放电仪"校验无公开算法，按 CRC16-CCITT 结果取反实现（`CRC16CCITT_NEG`）。
- 循环发送周期为 0 时按 1 ms 处理，避免线程空转占满 CPU。
- 循环发送只在串口已打开时发送：勾选"开启循环发送"时若串口未打开、或表内没有可发送内容且发送框为空，会弹提示说明原因。
- HEX 发送规则与原程序一致：只保留十六进制字符（空格、逗号、`0x`、换行等一律丢弃），位数为奇数时末尾补 `0`（如 `123456789` → `12 34 56 78 90`，`34567` → `34 56 70`），纯空格/空内容不发送；ASCII 模式按 GB2312 编码发送。
- 发送框在 HEX 模式下自动排版：边输入边把小写转大写、每 2 位插一个空格（`abcdef` → `AB CD EF`），光标位置随输入保持；切到发送 ASCII 模式则不干预输入。Delete/Backspace 遇到分隔空格会自动跳过、删掉相邻的数字，不会出现“删了空格又被排版补回来、看起来删不掉”的情况。发送框文字垂直居中显示。
- 右侧“循环发送区”的内容格、“条件发送区”的“如收到/则发送”同样自动排版（规则与发送框一致，仅 HEX 模式生效）。
- 点击“发送”时若最后还剩一位落单的十六进制数，会自动补 `0` 并回写到发送框（`12 34 56 78 9E E1 1` → `12 34 56 78 9E E1 10`），发送与显示保持一致。
- 条件发送表中的 `如收到`/`则发送` 用 `|` 成对存储；如果内容本身含 `|`，该编码会有歧义（原程序同样如此）。
