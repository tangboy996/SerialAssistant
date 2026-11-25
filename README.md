# 五味子串口调试助手3.0 —— 复刻版

原软件的 1:1 复刻实现：WPF + .NET Framework 4.8，**x64 单文件 exe，无任何第三方依赖**（只引用 .NET Framework 自带程序集）。

## 打开与编译

- 用 Visual Studio 2022 打开 `串口调试助手.sln`（配置为 `Release|x64` / `Debug|x64`），直接生成即可。
- 命令行编译（需要 .NET Framework 4.8 引用程序集；若本机缺 "targeting pack"，加 `TargetFrameworkRootPath` 指向引用程序集目录）：

```
MSBuild.exe 串口调试助手.csproj /p:Configuration=Release /p:Platform=x64 ^
  /p:TargetFrameworkRootPath=<引用程序集目录>\build
```

产物：`bin\Release\串口调试助手.exe`（PE32+，Machine 0x8664，单文件，直接拷贝运行）。

## 复刻内容

- 界面：1200×640 主窗口、7:3 双列布局、串口配置(200 宽)/统计区/功能区/发送区/数据区，右侧循环发送区与条件发送区两个 GroupBox；字体 Microsoft YaHei UI 12；ON/OFF 拨动开关图、过滤框水印、IN 行绿色底、选中单元格浅绿等细节均按原程序还原。
- 端口下拉（Paras：端口/波特率/数据位/校验/停止位，鼠标移入刷新端口列表）。
- 收发数据表格：IN/OUT、时间、HEX 数据、ASCII 数据（HEX/ASCII 列按勾选切换显示）。
- 发送：HEX/ASCII 两种解析模式，8 种校验（无校验/校验和-16/-32/-8/放电仪/CRC16CCITT/CRC16RTU/CRC8），校验值随输入实时显示。
- 接收过滤：支持 `b[0] = 0xEB && b[1] = 0x90 || b[5] = 0x55`，含括号与 &&/|| 优先级。
- 循环发送（周期 ms、表内轮询、使能开关）、条件发送（收到指定内容即发送指定内容）、统计计数（双击清零）、复制所有、清空显示、暂停/继续显示。
- 关闭窗口时结束收发线程并关闭串口。

## 说明

- 原程序"放电仪"校验无公开算法，按 CRC16-CCITT 结果取反实现（`CRC16CCITT_NEG`）。
- 循环发送周期为 0 时按 1 ms 处理，避免线程空转占满 CPU。
