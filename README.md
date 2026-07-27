# RAM100 PRISM 2

## 项目简介

RAM100 PRISM 2 是一款基于 WPF 和 .NET 6.0 开发的振动测试控制系统。该系统用于控制和监控 RAM100 振动测试设备，提供手动控制、自动运行、预设管理、数据采集和日志分析等功能。

## 技术栈

- **框架**: .NET 6.0-windows
- **UI 框架**: WPF (Windows Presentation Foundation)
- **MVVM 框架**: Prism.DryIoc 8.1.97
- **UI 库**: MaterialDesignThemes 5.1.0
- **数据可视化**: ScottPlot.WPF 4.1.28
- **3D 可视化**: HelixToolkit.Wpf 3.1.2
- **数据库**: SQLite (Microsoft.Data.Sqlite 9.0.3)
- **硬件接口**:
  - National Instruments DAQmx
  - 串口通信 (System.IO.Ports 8.0.0)
- **其他依赖**:
  - Newtonsoft.Json 13.0.3 (JSON 序列化)
  - NLog 5.2.8 (日志框架)
  - KeyBoard.WPF 2.0.2 (虚拟键盘支持)

## 项目结构

```
RAM100_PRISM_2/
├── Base/               # 基础类和命令实现
├── Converters/         # WPF 数据转换器（6 个）
├── Events/             # 事件定义
├── Models/             # 数据模型（5 个）
├── Services/           # 业务服务（16 个文件）
│   ├── DatabaseService.cs              # 数据库服务
│   ├── DataAcquisitionService.cs       # 数据采集服务
│   ├── LogService.cs                   # 日志服务（NLog）
│   ├── MotorControlService.cs          # 电机控制服务
│   ├── SensorConfig.cs                 # 传感器配置
│   ├── DialogService.cs / IDialogService.cs       # 对话框服务
│   ├── PresetService.cs / IPresetService.cs       # 预设文件管理服务
│   ├── AccelerationRepository.cs / IAccelerationRepository.cs  # 加速度数据仓储层
│   ├── FrequencyPollingService.cs      # 频率轮询服务
│   ├── LanguageService.cs              # 多语言服务
│   ├── EmergencyLogger.cs              # 紧急日志服务
│   └── InternalSimulator.cs            # 内部模拟器
├── Utils/              # 工具类
│   ├── AutoControlLogic.cs             # 自动控制逻辑
│   └── IEmergencyStoppable.cs          # 紧急停止接口
├── ViewModels/         # 视图模型（15 个）
├── Views/              # 视图（20 个 XAML）
├── images/             # 图片资源
├── texts/              # 文档资源
└── Configs/            # 配置文件目录
```

## 主要功能

### 1. 手动控制模式
- 实时调节振动频率和强度
- 手启停控制
- 实时数据显示和监控

### 2. 自动运行模式
- 基于预设方案自动执行测试
- 多时间段自动切换
- 完整的测试流程控制

### 3. 预设管理
- 创建、编辑、删除测试预设
- 支持多时间段配置
- 预设的保存和加载
- JSON 格式存储

### 4. 数据采集与存储
- 4 通道加速度数据采集
- 实时数据监控和图表显示
- SQLite 数据库持久化存储
- 可配置采样间隔

### 5. 日志系统
- 基于 NLog 框架的分级日志记录（INFO, WARN, ERROR, DEBUG）
- 按天自动分割日志文件（保留 30 天归档）
- 10MB 自动分卷
- 完整的系统事件追踪

### 6. 数据库管理
- 测试序列管理
- 加速度数据存储
- 系统日志记录
- 数据库查看和导出功能

## 环境要求

### 开发环境
- Visual Studio 2019 或更高版本
- .NET 6.0 SDK
- Windows 10 或更高版本

### 运行时依赖
- .NET 6.0 Desktop Runtime
- NI-DAQmx Runtime (National Instruments 数据采集驱动)
- 相关硬件设备（RAM100 控制器）

## 构建和运行

### 构建项目
```bash
dotnet build RAM100_PRISM_2.csproj
```

### 运行项目
```bash
dotnet run
```

### 运行测试
```bash
dotnet test RAM100_PRISM_2.Tests
```

## 架构设计

### MVVM 模式
项目采用标准的 Model-View-ViewModel (MVVM) 架构：
- **Model**: 数据模型，如 `AccelerationData`, `PresetModels`, `SequenceModel`, `Ingredient`, `LogModel` 等
- **View**: XAML 界面定义
- **ViewModel**: 视图逻辑，通过 Prism 的 `BindableBase` 实现

### 依赖注入
使用 Prism 的 DryIoc 容器进行依赖注入：
- 核心服务注册为单例：`IDatabaseService`、`ILogService`、`IMotorControlService`、`IDataAcquisitionService`、`ILanguageService`、`IFrequencyPollingService`、`IDialogService`、`IPresetService`
- `IAccelerationRepository` 注册为 Transient
- View 和 ViewModel 通过 `RegisterForNavigation` 自动关联
- 区域导航管理

### 命令模式
- 自定义 `RelayCommand` 实现命令绑定
- 支持 `CanExecute` 逻辑
- 自动通知命令状态变化

## 配置说明

### 数据库
- 数据库文件位置: `Data/AccelerationData.db`
- 自动创建数据库表结构
- 支持序列、数据点、日志三类表
- 时间戳以 REAL（OADate）类型存储，支持高效范围查询
- SQLite ≥3.27 使用 INCLUDE 覆盖索引优化查询性能

### 日志
- 日志目录: `DebugLogs/`
- 文件命名格式: `Log_yyyyMMdd.txt`
- 自动按天分割

### 预设
- 预设目录: `presets/`
- 文件格式: JSON
- 命名格式: `{预设名称}.json`

## 测试

项目当前尚未建立独立的单元测试项目。所有 ViewModel 的外部依赖均通过接口注入（`IMotorControlService`、`IDatabaseService`、`ILogService`、`IDialogService`、`IPresetService`、`IAccelerationRepository` 等），可使用 xUnit + Moq 进行单元测试 Mock。

测试计划覆盖：
- `LogService`: 日志服务测试
- `RelayCommand`: 命令模式测试
- `MotorControlService`: 电机控制服务测试
- `DatabaseService`: 数据库服务测试
- ViewModel: 视图模型逻辑测试

## 开发规范

### 命名约定
- 命名空间: `RAM100_PRISM_2.{文件夹名}`
- 类名: PascalCase
- 方法名: PascalCase
- 属性名: PascalCase
- 私有字段: _camelCase

### 代码注释
- 所有公共类和方法使用 XML 文档注释
- 关键业务逻辑添加行内注释
- TODO/FIXME 标记待办事项（已清理）

## 版本历史

### [3.2.0] - 2026-04-15
- 新增 IDialogService 对话框服务，消除 ViewModel 对 MessageBox 的直接依赖
- 统一颜色资源字典，支持未来换肤功能
- 修复配方操作页面卡死、数据库时间戳显示、加速度值宽度等问题
- AutoControlLogic 魔法数字常量化、空 catch 块清零

### [3.1.0] - 2026-04-13
- 新增 IPresetService 预设管理服务、IAccelerationRepository 数据仓储层
- ViewModel 消除 SerialPort/SqliteConnection 直接操作
- DI 严格化，所有外部依赖通过接口注入

### [3.0.3] - 2026-04-06
- 修复数据采集主循环超时保护
- 修复启动时序问题

### [3.0.2] - 2026-04-04
- 接入 NLog 日志框架
- 数据库查询性能优化：时间戳改为 REAL（OADate）、覆盖索引、SQL 层采样

### [3.0.1] - 2026-04-04
- 首个 Release 版本发布
- 完整的手动/自动控制功能
- 数据采集与存储系统
- 数据库管理与导出功能

详见 [CHANGELOG.md](CHANGELOG.md)

## 贡献指南

1. Fork 项目
2. 创建功能分支 (`git checkout -b feature/AmazingFeature`)
3. 提交更改 (`git commit -m 'Add some AmazingFeature'`)
4. 推送到分支 (`git push origin feature/AmazingFeature`)
5. 开启 Pull Request

## 许可证

本项目基于 [MIT License](LICENSE) 开源许可。

## 联系方式

如有问题或建议，请通过以下方式联系：
- 项目 Issues: [GitHub Issues](https://github.com/your-repo/RAM100_PRISM_2/issues)
- 邮件: 请通过项目 Issues 提交反馈

## 致谢

- Prism 团队提供的优秀 MVVM 框架
- Material Design in XAML Toolkit
- National Instruments 提供的硬件支持
