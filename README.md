# 未央 · nondara

一款集时间管理、日程规划与生活记录于一体的 Windows 桌面软件。

**[下载未央 1.0.3 正式版（Windows 安装包 · EXE）](https://github.com/dongxiair/nondara/releases/download/v1.0.3/nondara-1.0.3-Setup.exe)** · [版本说明与校验值](https://github.com/dongxiair/nondara/releases/tag/v1.0.3)

Windows 10 / 11 · .NET Framework 4.8 · 作者 **冬夏ir**

[使用指南](docs/guide.md) · [课程表模板](docs/templates/course-template.xlsx) · [开发指南](docs/development.md) · [设计说明](docs/design.md) · [许可协议](LICENSE)

![未央的任务总览与桌面倒计时预览](docs/screenshots/preview.png)

## 功能一览

- 在[列表、卡片和甘特图](docs/guide.md#甘特图)之间切换，按优先级设置[任务提醒](docs/guide.md#任务与提醒)。
- 把课表导入[日历](docs/guide.md#日历与课程表)，对照上课时间和任务截止日期安排一周。
- 在桌面查看[星轨倒计时](docs/guide.md#叶子与星轨表盘)，收到叶子的提醒后可以直接完成任务或稍后再提醒。
- 用[日记](docs/guide.md#日记)记下生活，用[账本](docs/guide.md#记账)查看每月收支和分类占比。

## 开始使用

下载后双击 `nondara-1.0.3-Setup.exe` 即可安装。升级前请先从托盘退出旧版。自定义安装、数据位置与快捷键见[使用指南](docs/guide.md#运行与安装)。

从源码运行时，在项目根目录打开 PowerShell，执行以下命令。

```powershell
.\build.ps1
.\dist\nondara.exe
```

## 项目目录

| 目录 | 内容 |
| --- | --- |
| `src/` | 主程序，按功能拆分，详见[源码目录](docs/development.md#源码目录) |
| `assets/` | 品牌图标与叶子的动画原画 |
| `tools/` | 编译与资源生成工具 |
| `installer/` | 安装、升级和卸载 |
| `tests/` | [测试与预览脚本](docs/development.md#核心业务测试) |
| `docs/` | 使用与开发文档、截图、动图和课表模板 |

## 许可协议

未央采用 [PolyForm Noncommercial License 1.0.0](LICENSE)。你可以按协议出于非商业目的使用、修改和分发本软件。超出协议许可范围的商业用途需另行获得授权。再分发时请附上协议全文或[官方链接](https://polyformproject.org/licenses/noncommercial/1.0.0)。
