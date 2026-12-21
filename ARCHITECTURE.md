# 格格坞 · 架构与基础规范

> 面向后续开发/验收的“总纲”。项目介绍见 `README.md`；逐轮改动记录见 `docs/DEVLOG.md`。
> 本文只记录**架构、边界、非功能要求与验收口径**。
> 适用于本仓库当前代码（.NET Framework 3.5 / C# 5 / WinForms，单 exe）。

---

## 1. 产品定位

Windows 桌面效率套件，四大模块 + 便签：

| 模块 | 作用 | 主要源码 |
| --- | --- | --- |
| 格格桌面 | 桌面毛玻璃方格、拖放归类、皮肤、搜索、撤销、布局、空间体检 | `DesktopGrids.cs` |
| 格格传书 | 局域网即时通讯（好友/群聊/文件/远程协助/形象） | `ChuanShu.cs` |
| 格格极磁 | 下载器（HTTP/FTP 分片、BT/磁力、HLS、浏览器接管） | `DownloadManager.cs` + `BtEngine.cs` |
| 格格宝盒 | 工具/开发者站点快捷入口 + 离线本地工具箱 | `DesktopGrids.cs`（BoxData/BoxForm/BoxTools） |
| 桌面便签 | 便签、便签中心、壁纸挂件入口 | `Notes.cs` |

附属：`GgDb.cs`（嵌入式文件数据库）、`QrCode.cs`（二维码）、`Logo.cs`（品牌）、`Setup.cs` / `Uninstall.cs`（安装卸载）。

---

## 2. 技术架构

### 2.1 进程与形态
- **单进程、单 exe、零第三方 DLL**；`/target:winexe`，系统自带 `csc` 编译（`build.bat`），兼容 .NET 3.5 / Win7 及以上。
- 托盘常驻：`TrayApp : ApplicationContext`；主窗口按需创建，关闭按用户选择隐藏或退出（`AppData.CsCloseAction`）。
- 单实例：命名事件 + `data/cli.txt` 轮询（400ms，由托盘定时器取走），支持 `--dl / --send-to / --cssend / --search / --settings / --chuanshu`。
- 桌面方格是**分层窗口**（`UpdateLayeredWindow`），插在 Progman 之上、普通窗口之下；2.5s `zWatch` 防沉底。

### 2.2 模块边界
- 模块之间只通过公开静态方法/事件协作（如 `ChuanShu.OpenChat`、`DmEngine.Enqueue`、`TrayApp.OpenBox`），不直接互相操纵控件。
- 跨模块共享入口统一走 `TrayApp`，偏好设置统一走 `SettingsForm`。
- UI 线程规则：网络/下载在后台线程，回到 UI 用 `BeginInvoke`；禁止后台线程直接改控件。

### 2.3 数据分层
| 类型 | 位置 | 说明 |
| --- | --- | --- |
| 系统配置 | `data/settings.ini` | 低频、可读、可手工改；键值式 |
| 方格布局 | `data/grids.ini` | 96 DPI 逻辑坐标，导入前自动备份 |
| 面板/UI 状态 | `data/ui.txt`、`data/hidden_folders.txt` | 轻量状态 |
| 业务数据 | `data/gege.db`（GgDb） | 好友/群/历史/离线/下载任务/便签/书签/搜索历史；追加日志 + CRC32 + 压缩 |
| 用户资源 | `data/avatars`、`data/figure.png`、接收目录 | 头像与个人形象分开存放 |
| 内置资源 | `skins/**` | 编译期 `/resource` 内嵌（皮肤、头像精灵图、全身立绘、宝盒 HTML） |

> 原则：**能读的配置保持可读**；大数据/高频写入只进 `gege.db`；每次结构变更都要兼容旧数据（迁移 + 备份）。

### 2.4 关键 UI 基础件
- DPI：`Dpi.S()` 全量换算，配置存 96 DPI 逻辑坐标。
- 主题/皮肤：`Theme`（窗口/控件）+ `FQ`（传书）+ `ChatSkin`（聊天皮肤）；禁止在业务代码里硬编码颜色。
- 窗口外壳：`Chrome.Install()` 自动接管普通窗体——去掉系统标题栏/边框，改用 40px 自绘标题栏（徽标+标题+34×28 三键）、圆角 14、八向缩放（边 6 / 角 10）、Win11 DWM 圆角与随主题 1px 细边；固定尺寸窗体只留关闭键。
- 卡片弹窗：`MsgBox` 与输入框统一走 `CardForm`（无标题栏圆角卡片，主按钮暖橙、危险操作红色、主按钮在右）。
- 弹窗统一：`Ui.ApplyDialogStyle()` / `Ui.ApplyDialogBg()`；按钮统一 `Ui.ModernButton()`；标题栏图标统一 `CsUi.HideTitleIcon()` 或 `Ui.AppIcon()`。
- 文案：`I18n.T(key)` / `I18n.F(key,args)`，键集中在 `DesktopGrids.cs` 的 `I18n.Rows`（键, 简体中文, English）。
- 形状：`BubblePanel.RoundRect()` 圆角；卡片圆角/描边/阴影按皮肤 token 取。

---

## 3. 基础业务要求（非功能）

### R1 弹窗样式一致（MUST）
- 所有弹窗使用统一背景、圆角、边框、字号、按钮主次关系；主按钮在右、次按钮在左。
- 标题栏不重复写面板内已有的大标题（面板内有大标题时 `Text=""`，只留图标）。
- 不允许直接 `new Form()` 裸奔；至少 `Ui.ApplyDialogStyle` + `Font = Microsoft YaHei` + `Dpi.S` 布局。
- 关闭行为：涉及常驻模块的主窗，必须提供“到托盘/退出”选择，默认到托盘，可记住（`AppData.CsCloseAction`）。

### R2 性能：CPU / 内存占用低（MUST）
- **禁止忙轮询**：定时器只在必要时运行，且低频；不可见的窗口不重绘、不计算。
- 托盘进度等“打开才算”的数据，只在菜单展开时读取。
- 大图/模糊底/形象立绘必须缓存并可按版本失效（`Frost.BlurCrop`、`shapeBmp`、`lastShapeKey`）。
- 内存：启动 4s 与每分钟各一次 `GC.Collect + EmptyWorkingSet`（`Mem.Trim`）；工作集目标 2–10MB 量级。
- 新增功能须说明：新增了几个定时器、频率、可见性判断、缓存策略。

### R3 窗口缩放与 DPI：不错乱、不闪屏（MUST）
- 一律用 `Dpi.S()`；禁止写死像素；96 DPI 逻辑坐标存盘。
- 复杂窗口用手工布局（如 `CsChatForm.LayoutFrames/LayoutInfo`），不依赖 Dock 顺序碰运气。
- 开双缓冲/分层窗口；缩放时先算边界再重排，避免“滚动条互锁”“控件被输入区盖住”。
- 验收必须覆盖：100% / 125% / 150% / 175% × 中文/英文，检查截断、重叠、越界、闪屏。
- 最小尺寸要能容纳核心内容；窄窗时按优先级收起次要元素（如工具条图标从右往左隐藏）。

### R4 视觉与交互一致性（MUST）
- 颜色/圆角/间距/图标尺寸走主题 token；同一类控件在全软件观感一致。
- 头像与形象是**两套独立设置**：头像=半身圆图；形象=透明背景全身立绘，直接浮在资料栏，不垫底色。
- 离线只灰头像，个人形象不变色。
- 关键交互有明确默认值（如关闭默认到托盘、形象未设置时男女轮播且不显示“未设置”字样）。

### R5 国际化（MUST）
- 所有面向用户的文案走 `I18n`，新增文案必须同时补中英文。
- 用户数据（昵称、签名、备注、群名、自定义短语、文件名）不翻译。
- 数据键保持中文（如书签分类），英文只换显示。

### R6 隐私与安全（MUST）
- 原则上**本机执行、不联网、不上传、无统计/广告**；局域网通信仅限用户网段。
- 浏览器接管：仅回环 `127.0.0.1`、配对码 + 双向同意 + Origin/协议校验。
- 错误提示面向用户，不显示堆栈/内部路径；日志只落本地。
- 远程协助：陌生设备直接拒绝，同意框倒计时默认拒绝。

### R7 兼容与分发（MUST）
- 单 exe、零第三方 DLL、系统自带编译器可构建；Win7+ / .NET 3.5 可用。
- 资源全部内嵌，不依赖安装目录外部文件（除用户数据）。
- 升级不破坏用户数据；卸载默认保留 `data`。

### R8 稳定性与可测试性（MUST）
- 每个功能建议配套可重复的自检探针（构造真实窗口、截图、断言输出 `PASS/FAIL`）；本仓库为保持精简不随源码分发探针脚本。
- 构建基线：`build.bat` 成功，除已知 `Native.POINT.X/Y` 两条 CS0649 外不新增警告。
- 提交前至少跑：本功能探针 + 受影响模块探针 + DPI 组合（如涉及布局）。
- 明确区分“已实测”与“未实测”，禁止把未运行写成通过。

### R9 开源许可
- 本仓库源码以 **MIT License** 发布（见 `LICENSE`）：允许自由使用、修改、分发与商用，需保留版权与许可声明。
- 随安装包分发的 `使用协议.txt`（安装器内嵌 `eula.txt`）是面向最终用户的安装使用协议；若二者不一致，以仓库 `LICENSE` 为准。
- 第三方参考：项目为独立实现，不引入第三方源码或二进制依赖；后续如引入，须在文档中登记来源与许可。

---

## 4. 验收清单（每次改动照此过）

1. **梳理**：明确改哪个模块、影响哪些入口（托盘/设置/聊天窗/桌面）。
2. **实现**：遵循 R1–R8；新增配置项要能落盘、能关闭、默认值合理。
3. **探针**：新增或更新探针，覆盖正常/异常/边界/权限（涉及权限时）。
4. **截图**：关键界面用 `PrintWindow` 截图，人工确认无截断/重叠/错位。
5. **回归**：左栏/形象/宝盒/设置/传书等受影响模块各跑一遍。
6. **构建**：`build.bat` 成功；覆盖成品前先备份（`backup_*` 目录）。
7. **交付**：文件放 `outputs`，截图与结果一并给出；说明未做项。

---

## 5. 已知债务 / 待办

- `_pkg\src` 构建快照未同步（用旧快照打包会缺新资源，如图片形象、系统头像）。
- 发布 zip（`格格坞-1.0.0-Beta-Win7及以上.zip`）未随每次改动重打。
- 安装器/卸载器内嵌协议未随协议变更更新。
- 仍有少量原生 `MessageBox` 兜底提示，未全部套用统一弹窗样式。
- 第二篇文章的 20 张候选头像未拍板；系统头像当前 41 款（22 原有 + 19 云栖）。

---

## 6. 目录速查

```
DesktopGrids.cs     格格桌面 / 托盘 / 设置 / I18n / 皮肤 / 宝盒 / 等级
ChuanShu.cs         格格传书（网络、聊天窗、形象、头像、远程、收件箱）
DownloadManager.cs  格格极磁（任务、面板、浏览器桥、HLS）
BtEngine.cs         BT：BEncode / Tracker / DHT / Peer / 分片校验
GgDb.cs             嵌入式文件数据库（gege.db）
Notes.cs            便签
MusicPlayer.cs      音乐播放器与灵动岛 Music 桥
Reminders.cs / CalendarData.cs / WeatherWidget.cs  提醒、日历节气、天气
Island.cs  灵动岛（双色胶囊 + 展开标签网格 + 消息区）
DayDetail.cs / Chrome.cs / MsgBox.cs / WidgetStyle.cs  屏幕时间、浏览器探测、统一弹窗、挂件风格
Setup.cs / Uninstall.cs  安装 / 卸载
QrCode.cs           二维码生成（内置）
Logo.cs             品牌多尺寸图标
skins/**            皮肤、头像精灵图、全身立绘（编译期内嵌）
res/**              内置音频资源（编译期内嵌）
browser-extension/  浏览器下载接管扩展
build.bat           一键构建（DesktopTidy.exe / Uninstall.exe / Setup.exe）
README.md           项目介绍与快速开始
docs/DEVLOG.md      逐轮改动记录
ARCHITECTURE.md     架构与基础规范（本文）
```