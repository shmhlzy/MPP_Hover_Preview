# MPP Hover Preview

在 Windows 资源管理器、桌面、标准文件对话框和 Everything 搜索结果中，将笔尖悬停在文件或文件夹上即可打开预览。当前版本为 1.0.0，程序文件名为 `SurfacePenPeek.exe`。 [下载最新版 Windows x64 便携包](https://github.com/shmhlzy/MPP_Hover_Preview/releases/latest)

## 使用

1. 使用便携 ZIP 时，先完整解压，再运行 `SurfacePenPeek.exe`。升级前先从托盘退出旧版。从源码构建后运行 `release\SurfacePenPeek.exe`。
2. 将笔尖停在文件列表或 Everything 搜索结果的文件、文件夹上。默认停留 450 毫秒后打开预览，可调为 150–2,000 毫秒。笔尖晃动的容许距离随当前显示器的缩放比例调整。
3. 在「自动收起预览」里分别选择笔抬出屏幕感应范围、笔尖接触屏幕和笔尖移出原文件或图标时是否收起。三个条件默认勾选。取消某项会保留窗口，随后仍会响应其他已勾选的条件。
4. 保留窗口后，可点预览右上角关闭，也可以从托盘菜单选「收起预览」。悬停在另一个可预览项目上，即使它被内置预览盖住，确认新项目后也会打开新预览并同时收起旧窗口。点按预览按钮或滚动条可以继续操作当前预览。无法确认新项目时，现有预览仍可继续查看。
5. 「保留的预览失去焦点时收起」默认关闭。开启后，保留预览期间切到另一个窗口或再次点击预览窗外，都会收起预览。

「笔尖移出原文件或图标」以原文件所在区域为准。保留窗口后，可以用笔翻页或滚动，再把笔移开。按侧键或切到橡皮擦会收起尚未保留的预览。

「触感反馈」可分别调整弹出和收起的力度，两项默认都是 85%。各自的「试振」使用该项的力度。0% 表示该项静音，总开关控制两项。切换到另一项预览时只发送新预览的弹出触感。配对笔的蓝牙 HID 支持发送 0–100% 的强度。用笔进入或点按本程序窗口可以绑定 Windows 备用控制器。如果设备使用固定力度，面板会显示提示。

关闭设置窗口后，程序在通知区域继续工作。点击托盘图标可重新打开设置，右键菜单可暂停悬停或退出。更改自动保存到 `%LOCALAPPDATA%\SurfacePenPeek\settings.txt`，已有的悬停时间和触感开关设置会继续使用。

在设置勾选「登录 Windows 后自动启动」，当前用户下次登录时会直接进入托盘。此选项默认关闭。请先把 EXE 放在准备长期使用的目录。如果自启动记录指向旧位置，取消勾选后重新勾选会更新路径。升级时用旧版托盘菜单退出程序，再运行新版。新版托盘图标提示带版本号，设置面板也可用「退出程序」完全退出。

## 系统文件对话框

在标准 Windows「打开文件」「另存为」和「选择文件夹」对话框中，笔尖悬停可预览右侧列表中尚未选中的现有文件或文件夹。悬停期间保留原选中项和对话框焦点。左侧导航、地址栏、文件名输入框和确认按钮继续用于本身的操作。

进入桌面、下载、文档、图片、音乐、视频或 OneDrive 账户根目录时，系统定位会通过 Windows Shell 核对路径，也支持已重定向到 OneDrive 的用户目录。个性化 OneDrive 名称可结合可见项目的云状态和修改日期核对。对话框刚打开时，程序会短暂等待右侧列表准备好。

文件对话框内分组和不分组的搜索结果都可悬停预览。程序优先用命中行的「文件夹」列核对实际路径，包括 Windows 显示的本地化目录名。只显示名称时，会在可安全枚举的本地搜索范围内确认唯一结果。递归核对最多考虑 4,096 个目录，时间预算为 850 毫秒。无法核实身份的项目会跳过。

资源管理器按日期、类型等属性分组时，程序用 Windows 提供的整个视图顺序核对笔尖所在行。在普通文件夹或搜索结果里，已选中和未选中的文件都可以悬停预览。选区保持原样，无法确认身份的项目会跳过。

## Everything 搜索结果

在 Everything 前台窗口中，悬停在文件名或图标所在行。结果列表能提供完整路径时，可直接预览未选中的文件。程序根据命中行核对文件名和目录，并保留原选区、窗口焦点和剪贴板。

建议在详情视图显示「名称」和「路径」列。旧版若只在状态栏提供完整路径，先开启「状态栏显示选中内容」，再选中单个文件并悬停在该行。预览前会再次核对该行，遇到路径冲突或结果变动时跳过该次悬停。出现权限提示时，检查两个程序的运行权限是否一致。

## 文档和文件读取状态

Visio 的 `.vsdx`、`.vsdm` 和模板 `.vstx`、`.vstm` 可预览图纸、页名、形状、连接线、文字和可读取的内嵌图片。空白模板会尝试显示内嵌缩略图或母版形状。`.vssx`、`.vssm` 模具支持分页查看母版，旧版 `.vst`、`.vsd`、`.vss` 可以查看文件自带的预览图。保留预览窗口后可以翻页。复杂形状、主题或背景页可能只显示一部分。

遇到读取问题时，预览会在同一窗口内显示「需要密码」「文件损坏」或「无法读取」，并在可用时保留文件详情和缩略图。只有读取器明确提示密码或文件结构提供了损坏证据时，才显示具体原因。需要密码时只显示提示；能直接读取的压缩包目录仍可预览。

在 OneDrive 等使用 Windows 按需文件机制的同步目录内，仅在线的文件会显示「文件仅存在于云端」，部分内容在本地的文件会显示「文件内容尚未完整下载」。两种情况都只显示类型图标和已知文件属性；预览不会请求下载正文、生成缩略图或调用 PowerToys Peek。完整保存在本地的同步文件可以打开内容预览。

- Word 显示带段落和字体样式的首页，再在同一窗口补上表格、行内图片和页眉页脚。复杂排版或超出读取上限的正文会使用节选或显示提示。
- Excel 显示首张可见工作表的前 60 行、12 列，保留常用数字格式、底色、边框、行高、列宽及可识别的合并单元格。保留窗口后可滚动和复制单元格。达到读取上限时会保留已解析的内容。
- PowerPoint 显示第一张可见幻灯片和演讲者备注。复杂对象、EMF 或 WMF 可能以缩略图或首页文字呈现。
- Word 模板 `.dot`、`.dotx`、`.dotm`，Excel 模板 `.xlt`、`.xltx`、`.xltm`，以及 PowerPoint 模板 `.pot`、`.potx`、`.potm` 使用相应文档的预览方式。空白模板可显示文件自带的缩略图。缺少示例幻灯片的新版 PowerPoint 模板还可以显示版式或母版。
- Office 97–2003 的 `.doc`、`.xls`、`.ppt` 和 `.pps` 支持基础排版预览。旧版 Excel 可显示已保存的公式结果。
- RTF 显示带基础样式的首页。HTML、HTM、MHT 和 MHTML 以离线静态方式预览正文、列表、表格及可读取的图片。

网页、RTF 和 Office 格式化预览有解析与排版上限。大型文件可能只显示正文节选、已读取的单元格或简化排版。

## CAD 图纸

- `.dwg` 和 `.dwt` 先显示可用的内嵌缩略图，再在同一个窗口更新高清图。高清图保留图纸比例，长边最多 1800 像素，短边最多 1200 像素。高清重绘适用于以普通权限运行时不超过 128 MiB 的图纸。以管理员身份运行时可查看内嵌缩略图或文件属性。
- `.dwg`、`.dwt` 和文本或二进制 `.dxf` 可以还原图纸保存的二维俯视范围和旋转。找不到可用的保存视图时，预览会尝试图纸布局或模型空间。模型空间缩放会避开少量特别远的小对象，便于看清主体。能读取到的页数和版面尺寸会显示在底栏。复杂图元或视口可能只显示一部分。
- `.dwf` 和 `.dwfx` 显示包内的图纸预览。保留窗口后可以翻页，底栏显示可读取的图纸尺寸和总页数。

## 手动切换到 PowerToys Peek

悬停先打开内置预览。检测到 PowerToys Peek 后，资源管理器或桌面中保留的普通文件或文件夹预览可以用「用 PowerToys Peek 预览」手动切换。点击后会将当前项目的路径交给 Peek。系统文件对话框、回收站以及已显示读取状态的项目使用内置预览。PowerToys 在 Windows 10 上要求 2004（内部版本 19041）或更新版本。 [Peek 命令行说明](https://learn.microsoft.com/en-us/windows/powertoys/peek#use-peek-from-the-command-line) · [PowerToys 系统要求](https://learn.microsoft.com/en-us/windows/powertoys/install#system-requirements)

## 设备兼容性

当前构建面向 Windows 11 和 Windows 10 22H2 的 x64 设备。Surface 和其他品牌的 MPP 设备都可以试用。程序要求驱动通过 Windows Raw Input 在后台提供内置笔 HID 报告（用法页 `0x0D`，用法 `0x02`），包含感应范围、笔尖接触状态和可映射到屏幕的 X/Y 坐标。即使系统能显示悬停光标，也请运行下方的「兼容性检查」确认后台报告。其他笔协议的设备可以用同样的方法核对。 [Windows 笔 HID 规范](https://learn.microsoft.com/en-us/windows-hardware/design/component-guidelines/required-hid-top-level-collections) · [Windows Raw Input](https://learn.microsoft.com/en-us/windows/win32/inputdev/about-raw-input)

无触感笔也可以使用悬停预览。触感反馈需要 Windows 11 和可用的笔触感接口，配对的 Surface Slim Pen 2 还可通过蓝牙 HID 触发振动。如果面板识别不到坐标或持续等待笔报告，请核对该机型的笔驱动。旧设备缺少抬笔事件时会使用无报告超时。 [Windows 笔触感说明](https://learn.microsoft.com/en-us/windows/apps/design/input/pen-haptics)

## 兼容性检查

从设置打开「兼容性检查」。让资源管理器处于前台，把笔尖离屏悬停并移动一下，再返回看结果。「已验证后台笔悬停」表示本次实际收到了可定位到屏幕的后台悬停报告。「已识别内置笔，等待报告」只表示 Windows 枚举到了内置数字化仪。

系统 `tar.exe` 和找到的 `7z.exe` 会各做一次启动测试。程序优先使用 EXE 旁边 `tools\7-Zip` 内通过 SHA-256 校验的 `7z.exe` 和 `7z.dll`，随后查找 Windows 标准安装目录。7-Zip 和 PowerToys Peek 在普通权限下可用。以管理员身份启动时，压缩包预览可使用 Windows 系统 `tar.exe`。将鼠标停在检查结果上可查看组件路径。点「刷新组件」可以重新检查。

- 7z、RAR 目录优先用 7-Zip，以保留 Unicode 文件名。未找到 7-Zip 时会尝试系统 `tar.exe`。TAR 等格式优先用系统 tar，读取失败时可尝试 7-Zip。可用工具都无法列目录时，预览会显示对应的文件读取状态和详情。ZIP 目录由程序直接读取。
- 没找到 PowerToys Peek 时，保留窗口省略手动切换按钮。已经找到但实际打开失败时，保留内置预览并提供重试。

## 首次验证

- 在资源管理器里把笔悬停在尚未选中的文件上，确认弹出的是该文件。再逐项切换三个条件并测试收起或保留。也可在桌面重复测试。
- 分别用笔点击弹出和收起行的「试振」，可用不同力度对照。蓝牙触感需要 Slim Pen 2 已配对且处于唤醒状态。面板显示的是发送结果，实际振动以手感为准。
- 如果面板长时间显示正在等待笔报告，或一直显示等待屏幕坐标映射，可记录面板的状态。若设备没有报告离开事件，程序会在尚未观测到可靠离开信号时，用 3 秒无报告作为收起的后备条件。

## 构建

在 Windows x64 上安装包含 `Windows.winmd` 的 Windows 11 SDK，在仓库根目录运行以下命令。脚本使用系统的 .NET Framework x64 C# 编译器。首次构建会从 NuGet 恢复固定版本的 CAD 依赖并核对 SHA-256。构建会生成 `release\SurfacePenPeek.exe`，将 CAD DLL 和授权声明放在同目录，并执行自动检查。

```powershell
.\build.ps1 -Tests
```

共用预览源码随仓库放在 `shared-preview`，基于 TrackpadForceClick 2.6.2 的预览模块。 [TrackpadForceClick 2.6.2](https://github.com/shmhlzy/MagicTrackPad_ForceClick_on_Windows/releases/tag/v2.6.2)

## 生成便携包

在 `tools\7-Zip` 放入 7-Zip 26.06 官方 x64 EXE 安装包中的 `7z.exe`、`7z.dll`、原始 `License.txt`，再加入完整 GNU LGPL 2.1 文本（保存为 `LGPL-2.1.txt`）和对应源码归档 `7z2606-src.7z`。运行 `.\package.ps1 -Tests`，ZIP 会生成在 `release`。也可通过 `-SevenZipDirectory` 指定这些文件所在的目录。 [7-Zip 26.06](https://github.com/ip7z/7zip/releases/tag/26.06) · [GNU LGPL 2.1](https://www.gnu.org/licenses/old-licenses/lgpl-2.1.html)

## 许可证

项目源码采用 MIT 许可证。 [LICENSE](LICENSE) · [第三方声明](THIRD-PARTY-NOTICES.txt) · [CAD 组件授权声明](CAD-DEPENDENCIES.txt)

触感实现参考了微软的开发文档和 Slim Pen Tool。 [Slim Pen 2 触感开发说明](https://learn.microsoft.com/en-us/surface/surface-slim-pen2-haptics-dev-notes) · [HID 笔触感规范](https://learn.microsoft.com/en-us/windows-hardware/design/component-guidelines/haptic-pen-implementation-guide) · [Slim Pen Tool](https://github.com/stephenlwaldron/windows-slim-pen-2-tool)
