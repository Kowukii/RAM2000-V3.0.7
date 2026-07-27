# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/).

## [3.2.0] - 2026-04-15

### Added
- **IDialogService 对话框服务**（新增 `Services/IDialogService.cs` + `Services/DialogService.cs`）：
  - 提供 `ShowInfo`、`ShowWarning`、`ShowError`、`ShowConfirm` 四个语义化方法
  - 当前实现封装 `MessageBox`，未来可替换为自定义弹窗控件
  - 通过 DI 注入到 ViewModel，消除 ViewModel 对 `System.Windows.MessageBox` 的直接依赖

- **统一颜色资源字典**（App.xaml）：
  - 新增 20+ 命名颜色资源：`PrimaryColor`、`SuccessColor`、`DangerColor`、`ChannelRed` 等
  - 新增对应 `SolidColorBrush`：`PrimaryBrush`、`SuccessBrush`、`ChannelRedBrush` 等
  - 支持未来一键换肤/深色主题

### Changed
- **ViewModel 消除 MessageBox 耦合**：
  - `AutoRightWidgetViewModel`：9 处 `MessageBox.Show()` → `_dialogService.ShowInfo/ShowError/ShowWarning()`
  - `ManulControlViewModel`：5 处 `MessageBox.Show()` → `_dialogService.ShowError/ShowWarning()`
  - `ViewAViewModel`：导航确认改用 `_dialogService.ShowConfirm()`
  - 构造函数统一新增 `IDialogService` 参数注入
- **MainWindowViewModel 命名冲突解决**：
  - Prism 内置 `IDialogService` 与项目自定义 `IDialogService` 命名冲突
  - 使用 `using PrismDialogService = Prism.Services.Dialogs.IDialogService` 别名消除歧义
- **空 catch 块全部修复**：
  - `accDataViewModel.cs`：2 处空 catch → 添加 `_logger?.Warn()` 日志
  - `ManulControlViewModel.cs`：2 处空 catch → 添加 `_logger?.Warn()` 日志
  - `InternalSimulator.cs`：2 处空 catch → 添加 `_logger?.Warn()` 日志
- **AutoControlLogic 魔法数字提取为命名常量**（Utils/AutoControlLogic.cs）：
  - 强度增量阈值：`DIFF_THRESHOLD_HUGE/LARGE/MEDIUM/SMALL/TINY/MINUTE`
  - 对应步长：`STEP_HUGE/LARGE/MEDIUM/SMALL/TINY/MINUTE`
  - 传感器一致性阈值：`SENSOR_CONSISTENCY_THRESHOLD`
- **XAML 硬编码颜色替换为资源引用**：
  - `acceDataView.xaml`：通道颜色、文字颜色、背景色改用 `{StaticResource ...}`
  - `SplitMiddleView.xaml`、`ToolPage.xaml`：背景色改用 `BackgroundLightBrush`
- **数据库时间戳读取增强**（AccelerationRepository.cs）：
  - `ReadTimestampCompat` 改为 switch 表达式，覆盖 `double/long/float/decimal/string` 全类型
  - `ReadTimestampAsOADate` 同步增强
  - 修复旧数据（OADate 以 TEXT 存储）的时间解析问题
- **数据库写入参数类型修复**（DatabaseService.cs）：
  - `SqliteType.Text` → `SqliteType.Real`，新采集数据以 REAL 类型存储时间戳

### Fixed
- **配方操作页面卡死**：`RefreshPresets()` / `LoadPresetDetails()` 中的 `.GetAwaiter().GetResult()` 导致 UI 线程同步阻塞，改为 `async/await`
- **数据库页面时间戳显示 00:00:00**：写入参数类型不匹配 + 读取类型覆盖不全双重问题
- **加速度值显示宽度不足**：三位数加速度下小数点被截断，`Width` 从 70 调整为 80

### Architecture
- **MVVM 严格度提升**：ViewModel 不再直接引用 `MessageBox`（改前 3 个文件 → 改后 0 个）
- **可维护性提升**：空 catch 块清零，所有异常至少有日志记录
- **主题支持基础**：统一颜色资源字典为未来换肤功能奠定基础
- **代码可读性提升**：AutoControlLogic 魔法数字全部常量化，含义一目了然

## [3.1.0] - 2026-04-13

### Added
- **IMotorControlService 接口扩展**（MotorControlService.cs）：
  - 新增 `MinFrequency` / `MaxFrequency` / `MinIntensity` / `MaxIntensity` 硬件限制属性
  - 新增 `ValidateFrequency()` / `ValidateIntensity()` 参数校验方法
  - 新增 `SendRawCommand(string)` 原始串口指令方法，支持自定义电机协议透传
- **预设文件管理服务**（新增 `Services/IPresetService.cs` + `Services/PresetService.cs`）：
  - 将 JSON 预设文件的加载、保存、列表、删除逻辑从 ViewModel 提取为独立服务
  - ViewModel 不再直接依赖 `Newtonsoft.Json` 和 `System.IO` 进行文件操作
- **加速度数据仓储层**（新增 `Services/IAccelerationRepository.cs` + `Services/AccelerationRepository.cs`）：
  - 将 SQLite 查询逻辑从 `DatabaseReaderViewModel` 提取为只读仓储
  - 提供 `GetSequencesAsync`、`GetPagedDataAsync`、`GetSampledDataAsync`、`GetDataCountAsync` 接口
  - ViewModel 不再直接引用 `Microsoft.Data.Sqlite`
- **SequenceModel 模型归位**（新增 `Models/SequenceModel.cs`）：
  - 从 `DatabaseReaderViewModel` 内部类提取为独立模型文件，供 ViewModel 和 Repository 共享

### Changed
- **AutoRightWidgetViewModel 架构重构**：
  - 移除从未使用的 `SerialPort mySerialPort` 字段及 `DestroyMoter()` 方法
  - 移除硬编码常量 `freqMin / freqMax / powerMin / powerMax`，改用 `IMotorControlService` 的硬件限制属性
  - 预设文件管理改为通过 `IPresetService` 服务调用，消除 ViewModel 中的文件 I/O 耦合
  - 移除无用的 `using System.IO.Ports`、`using System.Management`、`using Newtonsoft.Json` 引用
- **ManulControlViewModel 硬件解耦**：
  - 从无参构造函数改为依赖注入：`IMotorControlService` + `ILogService`
  - 移除所有直接 `SerialPort` 操作（`InitMoter` / `DestroyMoter` / `SerialDataReceived` / `GetComPortFromDisplayName`）
  - `StartMoter()` / `StopMoter()` 通过 `_motorService.SendRawCommand()` 发送自定义电机指令，保留原有电机协议
  - 保留 TCP 数据采集代码（采集卡硬件通信，与电机串口无关）
- **DatabaseReaderViewModel 数据层分离**：
  - 所有 SQL 查询操作迁移至 `IAccelerationRepository`，ViewModel 仅负责 UI 状态与图表处理
  - 代码量从 602 行减少至 410 行
- **ManulControl.xaml.cs 视图适配**：
  - 移除手动 `new ManulControlViewModel()` 调用，改为 Prism DI 自动注入 ViewModel
  - 图表更新回调改为从 `DataContext` 获取 ViewModel 实例
- **DI 容器注册更新**（App.xaml.cs）：
  - 注册 `IPresetService → PresetService`（单例）
  - 注册 `IAccelerationRepository → AccelerationRepository`
  - `ManulControl` 和 `DatabaseReaderView` 改为显式指定 ViewModel 类型注册

### Removed
- AutoRightWidgetViewModel 中无用的 `mySerialPort?.Dispose()` 调用
- ManulControlViewModel 中的 `using System.IO.Ports` 引用（不再直接操作串口）
- DatabaseReaderViewModel 中内联的 `SequenceModel` 类定义（已迁移至 Models 目录）
- DatabaseReaderViewModel 中的 `using Microsoft.Data.Sqlite` 引用（已迁移至 Repository 层）

### Architecture
- **MVVM 分层改善**：ViewModel 不再直接持有 `SerialPort` 实例（改前 2 个文件 → 改后 0 个）
- **数据访问抽象**：ViewModel 不再直接操作 `SqliteConnection`（改前 1 个文件 → 改后 0 个）
- **服务层扩展**：新增 `IPresetService` 和 `IAccelerationRepository` 两个服务抽象
- **可测试性提升**：ViewModel 的所有外部依赖均通过接口注入，可进行单元测试 Mock

## [3.0.3] - 2026-04-06

### Fixed
- **数据采集主循环超时保护**（DataAcquisitionService.cs）：`ReadAsync` 加 5s 超时，硬件断线后可正常退出采集循环，避免永久阻塞。
- **启动时序**（MainWindowViewModel.cs / MainWindow.xaml.cs）：`StartSystem()` 移出构造函数，改由 `MainWindow.Loaded` 事件触发，确保 ViewModel 完全就绪后再启动硬件。

## [3.0.2] - 2026-04-04

### Added
- 接入 NLog 日志框架，替代原有手写 StreamWriter 实现。

### Changed
- **日志系统**：
  - NLog.config 配置异步写入、10MB 自动分卷、最多保留 30 天归档
  - 移除高频 DEBUG 日志输出（DataAcquisitionService.cs 中的 Ch4 调试日志已注释）
  - 构造函数显式加载 NLog.config，LogService 接口保持不变，调用方无需修改
- **数据库查询性能**（DatabaseReaderViewModel.cs）：
  - 时间戳存储格式由 TEXT 改为 REAL（OADate double），读取性能提升约 30 倍
  - 分页查询合并 COUNT 与数据为单条 SQL（窗口函数 COUNT(*) OVER()）
  - 图表数据加载消除二次采样，SQL 层统一采样至 5 万点直接渲染
  - 图表 X 轴数据直接使用 OADate double，无需 DateTime 转换
  - 兼容旧 TEXT 格式时间戳（ReadTimestampCompat / ReadTimestampAsOADate 自动识别）
- **数据库覆盖索引**（DatabaseService.cs）：
  - SQLite ≥3.27 使用 INCLUDE 覆盖索引，避免回表 IO
  - SQLite <3.27 回退为复合索引
  - 索引创建失败不再导致程序崩溃，改为记录 WARN 日志

### Dependencies
- .NET 6.0-windows
- NLog 5.2.8（新增）

## [3.0.1] - 2026-04-04

### Added
- 正式发布首个 Release 版本。
- 手动控制模式：实时调节振动频率和强度，启停控制，实时数据显示。
- 自动运行模式：基于预设方案自动执行测试，支持多时间段切换。
- 预设管理：创建、编辑、删除测试预设，JSON 格式存储。
- 数据采集与存储：4 通道加速度数据采集，SQLite 持久化存储。
- 日志系统：分级日志记录（INFO, WARN, ERROR, DEBUG），按天自动分割。
- 数据库管理：测试序列管理、加速度数据存储、系统日志记录与导出。
- 3D 模型可视化支持。
- 虚拟键盘输入支持。

### Changed
- 优化数据库查询性能：添加索引、消除 N+1 查询、大数据自动采样。
- 设置面板 UI 改进：Slider 替换为整数输入框，刷新间隔可配置（5 秒可调）。

### Fixed
- 修复齿轮图标 Path 渲染问题。
- 修复大数据量下图表内存占用过高问题。

### Dependencies
- .NET 6.0-windows
- Prism.DryIoc 8.1.97
- MaterialDesignThemes 5.1.0
- ScottPlot.WPF 4.1.28
- Microsoft.Data.Sqlite 9.0.3
- Newtonsoft.Json 13.0.3
- NLog 5.2.8
- HelixToolkit.Wpf 3.1.2
- National Instruments DAQmx
- System.IO.Ports 8.0.0
