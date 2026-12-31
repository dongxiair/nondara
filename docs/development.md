# 未央开发指南

[从源码构建](#从源码构建) · [核心业务测试](#核心业务测试) · [发布验收](design.md#发布验收)

## 源码目录

程序从 `src/Program.cs` 启动。版本信息和应用清单分别位于 `src/VersionInfo.cs` 与 `src/app.manifest`。`MainWindow` 的分部类按功能存放，修改课程页面时可以从 `src/Schedule/MainWindow.Courses.cs` 开始。

| 目录 | 内容 |
| --- | --- |
| `src/Core/` | 数据模型、存储与迁移、提醒规则、导入导出 |
| `src/Shell/` | 主窗口、导航、总览、设置、托盘菜单和启动动画 |
| `src/UI/` | 主题、字号、控件与动效，日期时间控件在 `DateTime/` |
| `src/Tasks/` | 任务编辑、详情、提醒编辑与甘特图 |
| `src/Schedule/` | 日历、课表、课程和学期设置 |
| `src/Journal/`、`src/Ledger/` | 日记与记账界面 |
| `src/Desktop/` | 桌面嵌入、窗口布局与鼠标交互，表盘绘制在 `Dials/` |
| `src/Companion/` | 叶子的动作、窗口、交互与提醒气泡 |
| `assets/` | `brand/` 存放应用图标，`companion/` 存放角色原画 |
| `tools/` | 应用编译参数、动画图集生成工具 |
| `installer/` | 安装器、安装与卸载脚本 |
| `tests/` | `core/` 核心逻辑、`ui/` 界面、`desktop/` 桌面实测、`preview/` 预览导出 |

`tools/GetAppInputs.ps1` 为主程序、界面测试和动画预览收集 `src/` 下的 C# 文件。核心测试单独编译 `src/Core/`，不需要启动桌面界面。

## 从源码构建

在 Windows PowerShell 中进入项目目录并运行以下命令。构建使用系统 .NET Framework 的 C# 编译器。

```powershell
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\build.ps1 -Setup
```

主程序为 `dist\nondara.exe`。`-Setup` 生成单文件安装包 `dist\nondara-1.0.3-Setup.exe`。使用 `-Package` 可同时生成安装包与包含安装脚本、示例入口及说明文档的 ZIP 包。
旧版仍在运行时，可使用 `-OutputDirectory` 指定独立的构建目录。

## 核心业务测试

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\tests\run.ps1
```

测试覆盖两级时间单位和进度边界、六级提醒预设与单项覆盖、旧数据迁移和分类标签联动、归档只读、课程周期与导入去重、事务失败及重启恢复、周期生成、免打扰和提醒去重、备份校验与恢复，以及 CSV、JSON、ICS、XLSX 导入导出。[实机验收清单](design.md#发布验收)另列多系统、显示器和长期运行检查。

构建后运行 `powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\tests\SetupSmoke.ps1 -Release .\dist`，可用独立临时文件、快捷方式和注册表项验证安装、升级与卸载。

检查甘特图、通知空状态、表盘与记账交互时，可给测试脚本附加 `-GanttOutput .\dist\gantt-check`，截图会保存到指定目录。测试优先使用副屏，只有一块屏幕时会使用主屏。

运行 `powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\tests\widgetclick.ps1` 可在副屏实测桌面完成按钮。脚本使用临时数据，会移动鼠标，仅在命中测试组件时点击。默认测试每日重复任务，重新打开管理中心并等到下一期开始。用 `-Mode normal` 检查普通任务，`-Mode direct` 检查快速移入点击。可选的 `-CaptureDirectory .\dist\display2\widget` 会保存测试组件区域的屏幕截图。

在可运行原生窗口的环境下，附加 `-Ui` 可验证整段输入、日期时间点选、滚动、拖动、撤销、保存、任务视图切换、日记、归档首次显示、删除与恢复、日历筛选、课表导入和冲突显示、教学周和节次、气泡操作和宠物拖动、只读归档、重启读取、预览联动、长列表滚动、动画设置、最大化和手动缩放。如需同时导出测试截图，可将环境变量 `NONDARA_UI_PREVIEWS` 设为单独的输出目录。

连接第二块显示器后，可运行 `powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\tests\display2.ps1` 检查桌宠。测试使用临时数据，在副屏依次显示管理中心和桌宠，检查普通窗口和最大化窗口关闭到托盘时的首帧位置、叶子图像与标题栏配色。截取的测试画面保存在 `dist\display2`。`-Mode default` 使用默认落点，`-Mode saved` 使用已保存落点，`-Mode normal` 使用普通模式的空白数据。附加 `-StartupOnly` 可只检查首次启动时的第一帧与桌面落点。附加 `-MenusOnly` 可快速检查叶子和托盘菜单的布局、动作与快捷操作。

使用 `powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\tests\brand.ps1` 可在 `dist\previews` 中导出并校验启动动画和课表模板。附加 `-TravelOnly` 可导出叶子踩星连跳、拖动和关窗的动图。附加 `-ControlsOnly` 可导出按钮与选择控件的交互动图。附加 `-ArtOnly` 可检查星轨和叶子的绘制效果，并逐帧检测连跳和日常动作的轮廓面积变化。导出动画预览时设置环境变量 `NONDARA_ANIMATE=1`。使用 `-ArtOnly` 时还可设置 `NONDARA_PLAY=1` 导出叶子的 30 秒动作演示，上排是陪伴动作，下排每 10 秒换一组日常动作。
