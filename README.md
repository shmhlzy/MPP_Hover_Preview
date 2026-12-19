# MPP Hover Preview

把笔尖悬在文件名或图标上方，停一小会儿，预览就会弹出来。移开笔尖，预览就收起。整个过程不用碰屏幕，也不会改变你选中的文件。

给邮件加附件时，如果几份 PDF 报价单的名字只差一个日期，就在「打开」窗口里挨个看一眼首页，找到要发的那份再点「打开」。

**[下载 1.0.3 便携版（Windows x64）](https://github.com/shmhlzy/MPP_Hover_Preview/releases/download/v1.0.3/SurfacePenPeek-1.0.3-Windows-x64.zip)** · [这版更新了什么](https://github.com/shmhlzy/MPP_Hover_Preview/releases/tag/v1.0.3) · [所有版本](https://github.com/shmhlzy/MPP_Hover_Preview/releases)

[怎么升级、移动或卸载？](#cleanup) · [旧文件夹已经删了怎么办？](#manual-cleanup)

## 1.0.3 更新了什么？

这个独立版同步了 [UnifiedPeek 0.5.5](https://github.com/shmhlzy/UnifiedPeek/releases/tag/v0.5.5) 的文件预览。仍然预览笔尖下的项目，不会为了预览改变选区。悬停等待时间、收起条件和笔触感设置继续沿用。

- **Office 文档**　改进 Wingdings 系列符号、复选框、下拉选项和项目符号的显示。本机缺字时，部分 Word 和 PowerPoint 文件可以使用文档内嵌字体，不会把字体装进系统。复杂表单仍可能简化。
- **大文件和图纸**　修复了 PowerPoint 细长图片的缩放问题，限制图片缓存和旧版 Excel 的重复读取。DWG 高清重绘会先核对组件。Visio 扩展图元交给单独的普通权限进程处理，失败时尽量保留已有的图片或文字。
- **日常操作**　减少预览展开、收起时的拖慢和抖动。改进网络文件、压缩包目录、搜索结果和文件选择框的等待与取消。遇到同名项目或列表变化时，无法核实目标就放弃这次预览。

### 怎么切换到 PowerToys Peek？

例如，取消勾选「笔抬出屏幕感应范围」，在文件上方悬停到预览出现，再把笔抬高。在资源管理器或桌面里，等内容加载完成，符合条件的窗口右下角会出现「用 PowerToys Peek 预览」。需要安装 PowerToys 并启用 Peek。

普通图片、文档、音视频、压缩包、没有扩展名的文件和文件夹都可以尝试。点击后会再次核对原来的目标。确认 Peek 显示了该项，内置窗口才会收起。打开失败或约 8 秒仍未确认，可以在原窗口重试。

只显示文件属性时也可以保留这个窗口。仅当普通属性窗口创建失败且来源和文件状态都能核实时，程序才尝试自动打开 Peek。系统文件选择框、Everything 搜索结果、虚拟项目、未完整下载的云文件，以及已知加密、损坏、超限或读取出错的项目，都不会交给 Peek。

**权限说明**　仍只提供普通登录自启。建议用普通权限运行。手动以管理员身份运行时，仍停用外部 Peek、7-Zip 和 DWG 高清重绘，可用系统 tar 查看部分压缩包，图纸则尽量显示自带缩略图。

## 第一次用

1. 把 ZIP **完整解压**到一个文件夹，双击 `SurfacePenPeek.exe`。请把同目录的配置文件、DLL 和 `tools` 文件夹一起保留。
2. 打开资源管理器，把笔尖靠近屏幕，悬在一张图片或一份 PDF 上方。默认停留 **450 毫秒**就会弹出预览。觉得太快或太慢，可以在设置里把「悬停触发时间」调到 150 至 2,000 毫秒之间。
3. 关掉设置窗口后，程序会留在系统托盘。单击托盘图标可重新打开设置，右键单击可暂停预览或退出程序。

**从旧版升级**时，先在托盘菜单里退出程序，再把新版完整解压到原目录。笔的设置保存在 `%LOCALAPPDATA%\SurfacePenPeek\settings.txt`，换文件夹也能沿用。启用过登录自启的话，换位置前请先[移除原来的启动项](#cleanup)。

## 我的笔能用吗？

这个工具适用于运行 Windows 11 或 Windows 10 22H2 的 x64 电脑。Surface 笔和其他品牌的 MPP 笔都可以试。能否使用，取决于驱动能否在程序退到后台后继续提供笔尖位置。

在设置里点「兼容性检查…」，切到资源管理器，把笔尖悬在屏幕上方移动几下，再回来看结果。出现 **「已验证后台笔悬停」**，就说明程序收到了笔尖的屏幕坐标。如果只看到「已识别内置笔，等待报告」，说明 Windows 识别到了设备，程序还在等笔传来数据。

没有振动功能的笔也能用。

## 在哪里可以预览？

- **资源管理器和桌面**　把笔尖停在文件名或图标上。即使文件按日期分组，或是从搜索结果里找到的，也可以直接预览。
- **「打开」「另存为」「选择文件夹」窗口**　在右侧列表里悬停。看完后，原来选中的项目和输入框里的内容都还在。
- **Everything**　先把 Everything 切到前台，在结果列表里悬停。建议显示「名称」和「路径」两列，这样即使有几个同名文件，也可以逐个预览。

## 想翻页，怎么让预览窗留在屏幕上？

在「自动收起预览」里取消勾选 **「笔抬出屏幕感应范围」**。等预览弹出来，把笔抬高到屏幕感应范围外，再把笔移到预览窗上方。现在就可以点「下一页」、拖滚动条，或者选中表格里的内容复制。

默认情况下，抬笔离开感应范围、笔尖碰到屏幕、笔尖移出原文件或图标，都会收起预览。三项可以分别设置。如果你想让笔尖贴近屏幕，从文件名直接移到预览窗，取消勾选「笔尖移出原文件或图标」就行。

保留窗口后，悬停在另一个文件上就能切换预览。即使预览窗挡住了下一个文件，程序也会尝试找到笔尖下的那一项。要收起窗口，可以点右上角的 ×，或在托盘菜单里选「收起预览」。想在切到别的窗口时自动收起，可以勾选「保留的预览失去焦点时收起」。

## 能看到哪些内容？

即使电脑上没装 Office、Visio 或 AutoCAD，也可以看这些文件。复杂排版、图表或图元可能只显示一部分。

| 文件 | 预览内容 |
| --- | --- |
| 图片、相机 RAW | 可以预览约 2 亿像素的照片。部分格式需要相应的 Windows 解码器。超限的 RAW 也可以尝试查看相机保存的内嵌图。 |
| PDF | 先看首页，保留窗口后可以翻页。 |
| Word、PowerPoint | Word 显示首页，PowerPoint 显示第一张可见幻灯片和演讲者备注。两者都支持模板和 Office 97–2003 文件。 |
| Excel | 显示首张可见工作表的前 60 行、12 列，可以选中并复制单元格。也支持模板和旧版 `.xls`。 |
| Visio 绘图、模板和模具 | 绘图和模板可以翻页，模具可以浏览母版形状。旧版文件可查看自带的预览图。 |
| CAD 图纸 | DWG、DWT 和 DXF 可预览二维图形。DWF 和 DWFx 可翻看文件中保存的各页预览图。 |
| TXT、日志、代码、RTF 和网页 | 查看文字或带基本排版的正文。HTML 和 MHTML 会离线显示可读取的图片。 |
| ZIP、7z、RAR、TAR 等压缩包 | 展开目录，查看里面有哪些文件。 |
| 文件夹和其他文件 | 查看缩略图、类型、大小、修改时间等信息。 |

<details>
<summary>照片多大能预览？「仅显示内嵌图」是什么意思？</summary>

单张图片最多 **2.56 亿像素**，文件大小最多 **100 MB（100,000,000 字节）**。例如 16,320 × 12,240 的照片约有 2 亿像素，只要文件在 100 MB 以内，就可以尝试预览。超过限制时，窗口会提示「图片过大」，并写明是像素太多还是文件太大。

不少相机会在 RAW 原片里另存一张 JPEG。即使原片超出限制，只要这张 JPEG 可以读取、大小不超过 24 MiB 且像素数不超过 8,000 万，预览窗仍能显示它。看到「仅显示内嵌图」时，底栏标出的原图尺寸指的是 RAW 原片。

</details>

<details>
<summary>支持哪些 Office 和 Visio 模板？</summary>

- Word 支持 `.dot`、`.dotx`、`.dotm`，Excel 支持 `.xlt`、`.xltx`、`.xltm`，PowerPoint 支持 `.pot`、`.potx`、`.potm`。空白模板会尝试显示内嵌预览图。新版 PowerPoint 模板里如果没有示例幻灯片，还可以看版式或母版。
- Visio 支持绘图 `.vsdx`、`.vsdm`，模板 `.vstx`、`.vstm`，以及模具 `.vssx`、`.vssm`。旧版 `.vsd`、`.vst`、`.vss` 的预览取决于文件里有没有保存缩略图。

</details>

<details>
<summary>为什么 DWG 刚弹出来时有点糊？</summary>

DWG 和 DWT 通常带一张小图。程序先显示这张小图，等重绘完成后，原窗口里的图就会变清楚。看到「保存视图」时，说明预览采用了画图时保存的二维取景范围和旋转角度。图纸保存在布局里时，会优先显示可读取的布局。

高清重绘适用于普通权限下不超过 128 MiB 的 DWG 和 DWT。图纸太大、重绘失败或以管理员身份运行时，仍可查看已有的缩略图或文件属性。

</details>

<a id="cleanup"></a>
## 升级、移动或卸载

**只想在原位置升级？** 先从托盘退出，把新版完整解压到原文件夹。只要 `SurfacePenPeek.exe` 的完整路径和文件名没变，普通登录自启就能沿用，不用每次移除。

**准备换目录或删掉程序？** 登录启动项存在 Windows 里，直接删除文件夹会把它留在原地。如果开过自启，建议按下面的顺序操作。

1. 单击托盘图标打开设置，点「登录 Windows 后自动启动」旁的 **移除启动项…**。没有连接手写笔也可以操作。
2. 核对弹窗里的程序路径。如果是要移走的那一份，点「是」。程序会移除当前账户中指向这个 EXE 的登录命令及配套启动状态，再复查一次。清理只影响登录启动。悬停时间、收起方式和振动设置都会保留。
3. 从托盘退出，再移动或删除文件夹。移动后从新位置打开程序。需要自启时，重新勾选「登录 Windows 后自动启动」，立即生效。

也可以按住 **Shift** 双击 `SurfacePenPeek.exe`，或在程序目录运行 `.\SurfacePenPeek.exe --cleanup`，直接进入移除流程。只检查当前这一份。其他目录的同名命令、无法识别的记录和单独留下的启动状态都不会自动删除。

旧版没有「移除启动项」按钮时，可以在原目录运行旧版，取消勾选「登录 Windows 后自动启动」，再从托盘退出。原程序已经删掉时，按下面的步骤手动核对。

<a id="manual-cleanup"></a>
### 旧文件夹已经删了，任务管理器还有一项？

`SurfacePenPeek` 只使用普通登录启动，不会创建管理员计划任务，也不会在 Program Files 里存放启动副本。只需核对以下两处。改注册表前，可以先选中相关键，用「文件」→「导出」备份。

1. 按 Win + R，输入 `regedit`。打开 `HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Run`。在右侧找 `SurfacePenPeek`，数据应类似 `"D:\旧目录\SurfacePenPeek.exe" --tray`。仅在确认路径已经不用时，删除右侧这一条值。**不要删除整个 Run 键，也不要动还在使用的路径。**
2. 如果对应的登录命令已经不存在，打开 `HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run`。有同名旧状态时，只删除右侧的 `SurfacePenPeek`。这条状态记录本身不会运行程序。
3. 重新打开任务管理器的「启动应用」核对。点「禁用」只会停用启动项。要是自己在 `shell:startup` 里放过快捷方式，再检查一次它指向的路径。

如果连悬停和振动偏好也想清掉，请在退出程序后打开 `%LOCALAPPDATA%\SurfacePenPeek`，备份或删除 `settings.txt`。同一个 Windows 账户里的多个版本共用这份设置。

## 常见问题

**搜索结果里只有个别文件弹不出来，怎么办？**

在 Windows 文件对话框中，切到「详细信息」视图，右键单击列标题，勾选「文件夹」。遇到同名文件时，程序会用这一列核对路径。无法确定笔尖指向哪一份时，就会跳过这次预览。

如果旧版 Everything 只能在状态栏显示完整路径，请打开「状态栏显示选中内容」，选中一个文件，再悬停在这一行。出现权限提示时，检查 Everything 和本程序的运行权限是否一致。

**悬停会下载 OneDrive 文件吗？**

对于仅在线或尚未下载完整的文件，程序只显示云端状态和已知属性，悬停不会触发下载。等文件完整保存在本地后，就能查看内容。

**能看共享文件夹里的文件吗？**

可以。SMB 共享和映射网络驱动器都支持。共享断开、读取超时或没有读取权限时，预览窗会显示相应提示。等待网络文件时，可以继续预览本地文件。

**怎么调整笔的振动？**

在「触感反馈」里可以单独调整弹出和收起的力度，默认都是 85%。点各自的「试振」就能比较手感，调到 0% 可以关掉其中一次振动。切换预览时只振一次。

触感反馈需要 Windows 11 和支持触感的笔。用 Surface Slim Pen 2 时，请确认笔已通过蓝牙配对并处于唤醒状态。也可以用笔点一下设置窗口，让程序尝试连接 Windows 的笔触感控制器。

**需要安装 PowerToys 或 7-Zip 吗？**

便携包已带 7-Zip，PowerToys 可以按需安装。在资源管理器或桌面保留预览后，如果看到了「用 PowerToys Peek 预览」，点它就能把当前文件或文件夹交给 Peek。以管理员身份运行时，压缩包预览可使用系统自带的 `tar.exe`，7-Zip 和 Peek 仅在普通权限下启用。

## 从源码构建

在 Windows x64 上准备好 .NET Framework 4.8 和包含 `Windows.winmd` 的 Windows 11 SDK。在仓库根目录打开 PowerShell，运行以下命令。

```powershell
.\build.ps1 -Tests
```

脚本使用系统自带的 64 位 C# 编译器，首次构建会从 NuGet 下载指定版本的 CAD 依赖并校验 SHA-256。检查通过后，运行 `release\SurfacePenPeek.exe`。

<details>
<summary>如何生成带 7-Zip 的便携包？</summary>

在 `tools\7-Zip` 下放好这五个文件。

- [7-Zip 26.06](https://github.com/ip7z/7zip/releases/tag/26.06) 官方 x64 EXE 安装包中的 `7z.exe`、`7z.dll` 和原始 `License.txt`。
- 同一版本的源码归档 `7z2606-src.7z`。
- [GNU LGPL 2.1 全文](https://www.gnu.org/licenses/old-licenses/lgpl-2.1.html)，保存为 `LGPL-2.1.txt`。

运行 `.\package.ps1 -Tests`，生成的 ZIP 在 `release` 目录中。如果这五个文件放在其他位置，使用 `-SevenZipDirectory` 指定目录。

</details>

## 许可证与致谢

项目采用 [MIT 许可证](LICENSE)。预览代码放在 [shared-preview](shared-preview)，已同步到 [UnifiedPeek 0.5.5](https://github.com/shmhlzy/UnifiedPeek/releases/tag/v0.5.5)。图像预览部分参考了 Microsoft PowerToys Peek。相关授权见[第三方声明](THIRD-PARTY-NOTICES.txt)和 [CAD 组件授权声明](CAD-DEPENDENCIES.txt)。

程序通过 [Windows Raw Input](https://learn.microsoft.com/en-us/windows/win32/inputdev/about-raw-input) 读取内置笔的悬停和触屏状态。触感实现参考了微软的 [Slim Pen 2 开发说明](https://learn.microsoft.com/en-us/surface/surface-slim-pen2-haptics-dev-notes)、[HID 笔触感规范](https://learn.microsoft.com/en-us/windows-hardware/design/component-guidelines/haptic-pen-implementation-guide)和 [Slim Pen Tool](https://github.com/stephenlwaldron/windows-slim-pen-2-tool)。
