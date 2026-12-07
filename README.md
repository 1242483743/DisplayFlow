# DisplayFlow

<p align="center"><img src="docs/media/panel-light.png" width="285" alt="DisplayFlow 浅色快捷面板"> <img src="docs/media/panel-dark.png" width="285" alt="DisplayFlow 深色快捷面板"></p>

从系统托盘调节每块屏幕的亮度，也能一键切换 Windows 深浅色。

[下载安装版](https://github.com/1242483743/DisplayFlow/releases/download/v1.1.0/DisplayFlow-Setup-1.1.0.msi) · [下载便携版](https://github.com/1242483743/DisplayFlow/releases/download/v1.1.0/DisplayFlow.exe) · [所有下载](https://github.com/1242483743/DisplayFlow/releases/latest)

浅色与深色快捷面板。截图使用演示数据，硬件调光取决于显示设备。 · [查看亮度预设界面](docs/media/settings-presets.png)


DisplayFlow 是一款简体中文 Windows 托盘工具，用于调节显示器的硬件亮度、应用亮度预设和切换 Windows 主题。

## 开始使用

双击 [DisplayFlow 安装包](https://github.com/1242483743/DisplayFlow/releases/download/v1.1.0/DisplayFlow-Setup-1.1.0.msi)。安装仅面向当前 Windows 用户，默认选中「登录 Windows 时启动 DisplayFlow」。安装完成后，可从开始菜单打开设置，或在 Windows「已安装的应用」中卸载。支持 Windows 10 1903 及更新版本和 Windows 11，使用系统提供的 .NET Framework 4.8 或更高版本。安装和日常运行无需管理员权限或网络。

如果托盘中正在运行旧版，先从它的托盘菜单退出，再从开始菜单打开已安装的版本。首次打开设置时会显示使用引导。Windows 如果折叠了太阳图标，单击任务栏的托盘箭头即可找到它，也可以把它拖到常驻区域。

| 托盘操作 | 默认行为 |
| --- | --- |
| 悬停 | 查看各显示器的当前亮度 |
| 左键 | 打开快捷面板 |
| 右键 | 打开菜单，可进入设置或退出 |
| 中键 | 切换 Windows 深浅色 |
| 滚轮 | 所有可控显示器每格增减 5 个百分点 |
| Ctrl＋滚轮 | 只调节内置显示屏 |
| Shift＋滚轮 | 只调节外接显示器 |

滚轮步进和作用范围、中键动作可在「通用设置」中更改或禁用。快捷面板会在点击外部或按 Esc 时收起。亮度浮层使用单条进度条，多屏调节时显示所调屏幕的平均档位。浮层可关闭，也可调整位置与停留时长。

## 亮度与预设

- 拖动滑块，或单击百分比输入 0–100，按 Enter 提交。百分比是显示器报告的亮度档位。设备可能只接受离散档位，不同显示器使用同一档位时观感也可能不同。
- 「显示器」页面可查看型号和控制方式、重命名、排序或重新检测。这个页面的亮度滑块始终单独控制对应设备。
- 开启快捷面板中的「统一调节」后，面板滑块会联动可控显示器。到「显示器 → 联动方式」选择「同步增减」或「设为相同档位」。同步增减以各屏原有亮度为基础，到达边界后按 0% 或 100% 处理。
- 「亮度预设」可为不同显示器设定数值，也可设置其他显示器的默认值和 Windows 主题。留空可保留该项亮度。预设可新增、编辑、重命名和删除。

| 预设 | 默认亮度 | Windows 主题 |
| --- | ---: | --- |
| 白天 | 80% | 浅色 |
| 夜间 | 30% | 深色 |
| 办公 | 60% | 保持当前 |
| 游戏 | 100% | 保持当前 |

内置屏优先使用 WMI。外接屏优先使用 DDC/CI 的 VCP `0x10`，并尝试兼容的 Windows 高级亮度接口。如果外接屏无法调光，可检查显示器菜单中的 DDC/CI 开关，再在设置中重新检测。扩展坞、转接器、部分连接协议及远程会话可能限制硬件访问。

对无法硬件调光的扩展桌面，可逐屏启用「软件模拟调光」。透明浮层会降低视觉亮度，硬件背光保持原值。镜像显示器共用桌面区域时，软件模拟无法做到逐屏独立，请使用扩展桌面或显示器自身的亮度设置。

## Windows 主题与快捷键

「外观」可设置 Windows 浅色、深色或自定义模式。自定义时可分别选择系统界面和应用程序的颜色。更改写入当前用户的 Windows 个性化设置，并广播主题变更通知。此时任务栏、开始菜单、资源管理器和其他程序的刷新时机由 Windows 及程序自身决定。DisplayFlow 自身可跟随 Windows 应用颜色，也可固定为浅色或深色。动效可跟随系统或手动关闭。

| 默认快捷键 | 行为 |
| --- | --- |
| Ctrl＋Alt＋D | 切换 Windows 深浅色 |
| Ctrl＋Alt＋↑ / ↓ | 提高 / 降低所有可控显示器的亮度 |
| Ctrl＋Alt＋← / → | 降低 / 提高内置显示屏亮度 |
| Ctrl＋Alt＋B | 打开快捷面板 |

快捷键仅在 DisplayFlow 运行时生效。「快捷键」页面支持修改、禁用、恢复默认，并会标明重复组合或 Windows 注册冲突。

## 启动、数据与排查

- 「通用设置」提供登录时启动、启动时隐藏、关闭窗口时保留托盘和亮度记忆开关。启用「启动时恢复上次亮度」后，软件会在设备可控时应用记住的亮度。
- 本地设置保存于 `%LOCALAPPDATA%\DisplayFlow\settings.json`，上一份设置为 `settings.json.bak`，异常记录为 `DisplayFlow.log`。可从「关于」打开文件夹、重看引导或恢复默认设置。程序不联网，不收集或上传使用数据。
- 卸载会移除应用文件、开始菜单快捷方式和安装时创建的登录启动项。亮度预设和自定义名称保存在本地设置目录，可供重装后继续使用。
- 硬件通信超时后，应用会保留其他显示器的控制能力。在「显示器」页面可重新检测已连接设备。

## 构建和复测

将 WiX Toolset 3.14.1 的二进制工具解压后，运行 `powershell -ExecutionPolicy Bypass -File .\build-installer.ps1 -WixPath <WiX目录>` 生成安装包。脚本使用系统 .NET Framework 的 C# 编译器构建应用，再用 WiX 打包为当前用户安装的 MSI。界面使用 WPF，托盘和输入通过 Win32 接入，亮度 I/O 在后台按设备串行处理，并合并连续输入。[WiX 3.14.1](https://github.com/wixtoolset/wix3/releases/tag/wix3141rtm)

字体和排版由 [TypeScale.cs](src/TypeScale.cs) 统一管理。中文优先 Microsoft YaHei UI，英文字母和数字优先 Segoe UI，其他脚本按 Unicode 范围选用 Windows 自带字体。软件无需下载或分发字体文件。正文使用 13 DIP 常规字重和 21 DIP 行高，辅助文字为 11–12 DIP，内容标题使用中等字重。字距采用系统字体的字形度量和字偶间距，亮度读数统一启用等宽齐线数字。[WPF 排版与字体回退](https://learn.microsoft.com/en-us/dotnet/desktop/wpf/advanced/typography-in-wpf)

可用下面的命令检验控件居中、间距、滑块焦点样式和浮层，结果与截图保存在项目中。布局检查使用固定档位数据，内存探针只读取当前显示器。已有 DisplayFlow 实例可继续运行。

```powershell
& .\build.ps1 -UiChecks
& .\obj\DisplayFlow.UiChecks.exe .\verification\layout-1.1.0
& .\obj\DisplayFlow.UiChecks.exe .\verification\layout-1.1.0 --memory
```

[快捷面板](verification/layout-1.1.0/panel-live.png) · [显示器设置](verification/layout-1.1.0/settings-displays-live.png) · [亮度浮层样例](verification/layout-1.1.0/osd-mixed.png) · [验收记录](verification/README.md)
