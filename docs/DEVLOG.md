﻿# 桌面格子 GeGeWu 1.0.0 Beta

> 架构、非功能要求与验收口径见 **[ARCHITECTURE.md](ARCHITECTURE.md)**。

Windows 桌面整理工具：在桌面上放几个毛玻璃格子，把桌面文件、文件夹拖进去，桌面就干净了。
格子里的东西就是真实文件（每个格子对应 `%LOCALAPPDATA%\GeGeWu\data\<格子名>` 一个真实目录）。

## 文件说明

| 文件 | 作用 |
| --- | --- |
| `DesktopGrids.cs` | 主程序源码（格子窗口 / 托盘 / 搜索 / 热键 / 自启 / 内存回收） |
| `Setup.cs` | 安装程序源码（安装路径、开机自启默认勾选、协议勾选、静默安装 `/S`） |
| `Uninstall.cs` | 卸载程序源码（默认保留格子文件，静默卸载 `/S`） |
| `使用协议.txt` | 使用协议（安装程序会内嵌） |
| `使用说明.txt` | 面向使用者的说明 |
| `build.bat` | 一键编译（调用系统自带 .NET Framework 的 csc，无需 SDK） |
| `GeGeWu.exe` / `Uninstall.exe` / `安装程序.exe` | 已编译好的成品 |

## 编译

双击 `build.bat`，或在命令行执行：

```
build.bat
```

编译参数固定为 `/target:winexe /codepage:65001`，缺 `codepage` 会导致中文字面量乱码；
源码按 C# 5 语法编写（无字符串插值、无 `?.`），可在 .NET Framework 4.x 自带编译器下直接编译。

## 运行调试开关

| 参数 | 作用 |
| --- | --- |
| `--opaque` | 关闭半透明（排查渲染问题时用） |
| `--noparent` | 不做桌面层处理（默认即为顶层贴底模式，保留兼容） |
| `--search` | 只打开搜索窗口 |

## 关键实现说明

- **DPI**：进程调用 `SetProcessDPIAware()`，用 `GetDpiForSystem()` 取真实缩放比，所有像素常量经 `Dpi.S()` 换算，
  格子配置里保存的是 96 DPI 逻辑坐标，换缩放比例的机器不会跑位。
- **桌面层**：格子是顶层窗口，`WS_EX_TOOLWINDOW`（不进 Alt+Tab），在 `WM_WINDOWPOSCHANGING` 里把
  `hwndInsertAfter` 改成 **Progman（桌面壁纸宿主）**，窗口就插在“壁纸之上、所有普通窗口之下”。
  另有 2.5 秒一次的 `zWatch` 定时把格子重新插回这一档，防止资源管理器重启 / 切换分辨率后格子沉到壁纸下面而“消失”。
  **注意不能用 `HWND_BOTTOM`**——在 Win11 上它会把窗口压到 Progman 之下，表现就是格子完全看不见。
- **毛玻璃**：真正的壁纸模糊，不是单纯调透明度。`Frost` 类用 `SystemParametersInfo(SPI_GETDESKWALLPAPER)` 取壁纸，
  按“填充”映射把窗口所在的屏幕区域裁出来，缩小 1/30 再放大回去做高斯近似模糊，得到一张与屏幕对齐的底图；
  窗体、标题栏、内容区、每个图标格各自从这张底图上按自身屏幕坐标切一块绘制（`DrawFrost`），
  再叠一层深色（正文 alpha≈200、标题 alpha≈215）压暗保证文字对比度，最后加顶部高光与双层描边。
  窗口移动、拉伸结束后 `RebuildFrost()` 重新取图；换壁纸后拖动一下格子即可刷新。
- **标题**：默认居中；图标标签最多 3 行、`EllipsisCharacter` 截断。
- **拉伸把手**：右下角圆形半透明底 + 1-2-3 颗粒状三角点，比原来的斜纹更醒目，整块区域都可拖拽缩放。
- **搜索**：结果支持双击打开、右键「打开 / 在资源管理器中显示 / 复制完整路径」。
- **图标**：先取系统 256×256 大图标（`SHGetImageList` + `SHIL_JUMBO`），再缩到显示尺寸，避免 32px 放大发虚。
- **内存**：启动 4 秒后与每分钟各做一次 `GC.Collect` + `EmptyWorkingSet`，任务管理器工作集通常在 2MB 上下。

## 方格皮肤

内置皮肤共 28 套：12 生肖 + 12 星座 + **4 四君子（梅兰竹菊）**，外加 4 套国风纹样。

| 组 | 关键 | 预览图 | 网格底色 |
| --- | --- | --- | --- |
| 生肖 | `rat` … `pig` | `zodiac_<key>.png` | 生肖专属夜景 `zbg_<key>.jpg` |
| 星座 | `aries` … `pisces` | `con_<key>.png` | 星座夜景 `cbg_<key>.jpg` |
| 四君子 | `mei` `lan` `zhu` `ju` | `junzi_<key>.png` | 按植物配季节：梅=冬、兰=春、竹=夏、菊=秋 |

* 四君子与生肖同一套画法（暖米底 + 深褐粗描边 + 扁平马卡龙色 + 大眼腮红），
  由 `tools/junzi_skin.py` 程序化生成，输出 `skins/junzi/*.png`（256px）
* `tools/SkinDump.exe <exe> <out.png>`：从编译好的 exe 里遍历所有内置皮肤，
  验证资源是否真的内嵌、名字映射是否正确

## 二十四节气挂件插画

`skins/` 下每个画风一套 24 枚圆形徽章，运行时按 `widgetStyle` 读内嵌资源 `art_<style>_<key>.png`：

| 画风 | 关键 | 画法要点 |
| --- | --- | --- |
| 国风 | `guofeng` | 绢本暖底、墨线勾边、三层淡墨远山、铜镜金环 |
| 卡通 | `cartoon` | 近黑粗描边、糖果高光、天空柔光点、厚白边徽章 |
| 国漫 | `guoman` | 赛璐璐硬边暗部（偏蓝紫）、逆光轮廓、放射线与星屑 |
| 影视 | `film` | 无描边、景深虚化背景、镜头光斑、胶片颗粒、青橙调色 |
| 游戏 | `game` | 水果忍者 × 植物大战僵尸：草坪/砧板/冰面舞台 + 刀光切片 + 果汁飞溅 + 飞镖/炸弹/阳光币/僵尸手/割草机/种子包 |

四套手绘风由 `tools/termart/` 里的程序化插画引擎生成（题材几何只写一遍，
四种画风靠不同的上色/光照/背景/边框规则长出各自的样子）：

```
python tools/termart/render.py --style guofeng --all --outdir _art/guofeng --size 512 --shards 6 --shard 0
python tools/make_app_assets.py --size 160     # 512 母版 -> 160px 挂件资源（写回 skins/<style>/）
python tools/patch_build.py                    # 把 96 个 /resource 行写进 build.bat
python tools/make_sheets.py                    # 生成 style_*_preview.png 与 styles_all_preview.png
```

* `tools/termart/terms.py`：24 个节气的题材说明与语义配色（风格无关）
* `tools/termart/subjects.py`：24 个节气各自的主体构图（萌芽、麦穗、荷蓬、霜柿、冰凌……）
* `tools/gamestyle.py`：游戏风合成器（3D 水果渲染 + 舞台 + 刀光/道具 + 木框），
  输出到 `skins/pvz/`
* `tools/termart/style.py`：统一的体积光/边缘光/描边算法（Painter）
* `tools/termart/styles/*.py`：四种画风的背景、边框、调色与参数
* `tools/ArtDump.exe`：从编译好的 exe 里取图，验证资源是否真的生效

## 传书（聊天）好友面板：贴边自动隐藏

- **默认开启**：面板平时贴住屏幕最上沿；鼠标移开约 0.65 秒后自动滑上去，只在屏幕边留 6px
- 鼠标移到**屏幕最上沿**（面板左右各 80px 范围内）自动滑下来；鼠标在面板里时保持展开
- 开关：面板右上角「+」菜单 → **贴边自动隐藏（鼠标移到屏幕顶部唤出）**
- 状态存 `%LOCALAPPDATA%\GeGeWu\data\chuanshu\ui.txt`（`panAutoHide=1/0`）
- 动画 15ms 一步、按剩余距离的 1/3 逼近，收放都是匀速滑动，不闪
- 验证：`tools/AutoHideTest.exe GeGeWu.exe` —— 用真实鼠标坐标模拟「移进面板 / 移开 / 移到顶部」，
  打印三次窗口位置并截图 `auto_hide_hidden.png` / `auto_hide_shown.png`

## 聊天窗口：截图 / 粘贴入输入框、多图折叠显示

- 工具栏「截图」框选完成后**立即出现在输入框**（缩略图托盘），不再直接发送；可继续 Ctrl+V 粘贴、
  拖拽图片文件，或用「图片」按钮多选添加，每张右上角「×」可移除，最多 20 张。
- Ctrl+V 支持三类内容：剪贴板位图（自动存为 `data\chuanshu\shots\paste_*.png`）、
  从资源管理器复制的图片文件、纯文字（显式插入，保证一定能粘贴）。输入区提示随待发张数变化。
- 点「发送」才真正发出：文字与图片一起处理；本机在接收目录留一份副本，用于自己窗口的缩略图 / 看大图。
- **一次发送 ≥2 张图片时每次都弹窗征询发送方**：「是」合并成一条可展开 / 收起的折叠消息，
  「否」逐张独立显示；不设「不再询问」。
- 组标记编码在文件名前缀 `ig<组号>_<序号>_<原名>`；双方聊天窗各自把连续同组图片渲染成折叠气泡
  （「+ 展开 / - 收起 共 N 张图片」），展开后是缩略图网格，点击看大图、右键可复制 / 撤回 / 删除本机记录。
- 顺带修正：文件完成回执的 From/To 方向（此前收到的图片会被画成"自己发的"），
  以及完成回执被当成新消息重复渲染的问题；群聊图片会逐个成员投递。

## 格格极磁（下载模块）

- 原「下载管家」更名为**格格极磁**；偏好设置里是**单独的第 4 个页签**，
  页内「启用格格极磁（分片下载 / 断点续传 / 队列）」开关**默认开启**。
- 托盘右键**一级菜单**常驻「格格极磁」，点标题直接打开面板；下拉里还有打开、
  添加下载链接、全部开始、全部暂停。关闭开关后入口隐藏，已下载文件保留。
- 能力：HTTP/FTP 分片（最多 16 片）、断点续传、全局限速、队列并发数、计划任务时段、
  按扩展名自动分类；`data\dm.ini` 只存系统设置，下载任务与断点信息保存在 `data\gege.db` 的 `dm_tasks` 表。
- **BT / 磁力下载（`BtEngine.cs`）**：添加链接框可直接粘贴 `magnet:?xt=urn:btih:...`，
  引擎自写 BEncode、HTTP Tracker（多源并行）、ut_metadata 元数据获取（兼容标准与含 ed2k
  字段的非标准格式）、Peer Wire 协议、多 peer 分片请求与 SHA1 逐片校验；支持断点续传
  （已完成 piece 存 `gege.db` 任务记录的 btPieces）、peer 缓存（存 `bt_peers_<hash>.txt` 加速启动）。
  实测：Windows 11 ISO 磁力（9.26GB，infohash b73d13…）成功获取完整元数据（4418 片），
  分片下载 + SHA1 校验通过并落盘 E 盘（单次验证 2MB piece，477 次 block 请求全成功）。
- **浏览器视频嗅探**：MV3 扩展通过 webRequest 识别 m3u8 / mp4 等视频链接，仅记录不自动下载；
  在扩展弹窗「嗅探到的视频」列表里点「转发下载」才交给格格极磁（同样需双向同意 + 配对码）。
- **托盘进度面板**：托盘 → 格格极磁下拉顶部显示「N 项下载中 · 速度 · 进度」，仅在菜单打开时
  读取，无常驻轮询开销；点该条目直接打开面板。
- 功能思路参考开源项目 Mister Download Manager（GPL-3.0）；本模块为独立实现的
  C# / WinForms 版本，界面与下载引擎自行编写，未使用其源码、图标或界面素材。

## 我的资料：点击就地修改

- 弹窗（`ChuanShu.cs` 的 `CsProfileForm`）不再有底部整块编辑区，昵称、状态、签名都在顶部资料卡上直接点击修改并即时保存、广播给好友：
  - **昵称**：点击变单行输入框，Enter 保存、Esc 取消、失焦自动保存；空昵称不接受，自动恢复原值，最长 24 字。
  - **状态**：点击状态文字弹出 6 项状态菜单（在线 / 离开 / 忙碌 / 请勿打扰 / 隐身 / 离线，带彩色状态图标，当前项强调色加粗），选择立即生效并刷新头像状态点。
  - **签名**：点击变多行输入框（最多 150 字、可换行），Ctrl+Enter 保存、Enter 换行、Esc 取消、失焦自动保存；未设置时显示「点击添加个性签名」。
- 悬停可点击文字时变手型并显示下划线，附操作提示；窗口高度收紧为 400×338，底部仅留「完成」按钮（`AcceptButton`，Enter 关闭）。
- 状态菜单（`ContextMenuStrip`）关闭后保留实例，下次打开或窗体释放时再统一释放，避免关闭瞬间 `ToolStripManager` 访问已释放对象抛 `ObjectDisposedException`。

## 内置头像：三十六计 36 款

- 入口：偏好设置 → 格格传书 → 更换头像（`AvatarPickerForm`），也可从「我的资料」弹窗进入。
- 当前只保留一组 **三十六计 · 36 款**（水墨人物，按计名 1~36 排序，悬停显示「第 N 计 · 计名」），5 列网格可滚动，当前使用中的头像带强调色描边；现代 12 款已从选择器移除（`AvatarArt` 仅保留做旧配置兼容渲染），后续新增套系时再加回分组页签。
- 三十六计头像由 `tools/make_avatar36.py` 从母图（6×6 圆形肖像墙）生成：霍夫圆检测定位 36 个圆 → 按半径 90% 内缩裁切（避开彩色描边圆环、红色序号角标、下方计名与画面底部水印）→ 烘焙抗锯齿圆形 alpha → 排成 960×960 精灵图 → 128 色调色板量化为 `skins/avatar36/sheet.png`（~208KB）。
- 精灵图由 `build.bat` 以 `av36_sheet.png` 内嵌进 exe，运行时 `SgjArt.Get(key, size)` 按 6×6 格子裁切缩放（key 形如 `sgj01`~`sgj36`），不依赖外部文件，离线对端也能通过 base64 头像数据收到同一张图。
- 重新生成：`python tools/make_avatar36.py`（需要 opencv-python / Pillow），改母图后同步核对 `_test/avatar36_preview.png`。

## 聊天皮肤：经典 / 五行 / 纯色

- 入口：格格传书主窗右上角小衣服按钮（点击弹出换肤浮层），或偏好设置 → 格格传书 → 聊天皮肤。选中即保存并实时应用到已打开的好友列表与聊天窗，无需重启。
- **经典 5 套**：云白、青柠、雾蓝、樱粉、暖沙（原有配色）。
- **五行 5 套**（国风主题，参考 QQ 聊天皮肤做了整窗装饰，不是纯色块）：金（鎏金光带 + 铜钱暗纹 + 回纹 / 星芒）、木（竹枝新叶 + 飘叶）、水（底部三层水波 + 右上涟漪 + 水滴）、火（底部火舌 + 飘逸火线 + 火星）、土（远山近山 + 暖阳 + 祥云 + 梯田）。
  - 每套都有专属聊天区壁纸（`ElementArt.PaintBackdrop`，280px 一屏平铺、随消息滚动）、渐变标题条 + 底部饰带 + 「金/木/水/火/土」小印章；
  - 气泡改为一角收尖的 QQ 式非对称圆角：自己为同色系深浅渐变 + 顶部高光 + 白色印章水印，对方为白色到淡主题色渐变 + 主题色描边 + 淡印章；
  - 输入卡为淡主题色渐变底 + 渐变描边与外发光（聚焦加粗）+ 顶部渐变短饰条与小印章；「发送」为圆角渐变按钮；时间药丸为同色系圆角胶囊；
  - 换肤选择器里的五行缩略图是迷你主题场景（底纹 + 双方迷你气泡 + 印章），选中带角标，不再是矩形色块。
- **纯色皮肤（参考飞秋）**：内置 5 个主色（靛蓝 / 松绿 / 琥珀 / 朱砂 / 紫檀），只用一种主色按同色系淡化生成整窗配色；末尾「自选」打开系统取色框，任意颜色即时生成整套皮肤并保存（`settings.ini` 的 `csSkinCustom=r,g,b` 与 `csSkin=custom`）。
- 换肤按钮图标为 22×22 按钮内约 2/3 的小衣服（`CsMainForm.PaintSkinButton`），顶栏比例不再撑满。

## 改动清单（本轮）

| # | 内容 | 主要文件 | 验证方式 |
| --- | --- | --- | --- |
| 1 | 传书好友面板：贴边自动隐藏（默认开，鼠标移到屏幕顶部唤出，移开 0.65s 收起） | `ChuanShu.cs`（`CsMainForm.SetAutoHide`）/ `CsStore.SaveUi` | `tools/AutoHideTest.exe` 模拟鼠标移动 |
| 2 | 方格皮肤新增四君子：梅 / 兰 / 竹 / 菊（与生肖同一套画法） | `skins/junzi/*.png`、`Skin.JunziKeys`、`build.bat` | `tools/SkinDump.exe` 从 exe 导出全部皮肤 |
| 3 | 游戏风节气重做：水果忍者 × 植物大战僵尸（草坪/砧板/冰面 + 刀光切片 + 8 个 PvZ 角色 + 星级 HUD） | `tools/gamestyle.py`、`skins/pvz/*.png` | `tools/ArtDump.exe game` |
| 4 | 四套插画风节气（国风/卡通/国漫/影视）24 枚重制 + 12 个节气的动作化重排 | `tools/termart/**`、`skins/<style>/*.png` | `tools/ArtDump.exe <style>` + `style_*_preview.png` |
| 5 | 构建拆分：`build_art_only.bat`（跳过未落地的资源）、验证工具三个 | `tools/` | `build.bat` 全量通过 |
| 6 | 内置头像新增三十六计 36 款（选中高亮 + 悬停计名 + 圆形透明裁切）；选择器移除现代 12 款，只保留三十六计一组 | `ChuanShu.cs`（`SgjArt` / `AvatarPickerForm`）、`tools/make_avatar36.py`、`skins/avatar36/sheet.png` | 探针截图 + `SelfAvatarData` base64 |
| 7 | 格格极磁工具条按钮按文字实测宽度定宽（修复「清除已完成 / 全部开始 / 全部暂停 / 计划任务」截字），最小窗口宽 760→880 | `DownloadManager.cs`（`Tool()` / `DmForm`） | 同源探针逐按钮量 slack + 截图 |
| 8 | 聊天皮肤：新增五行（金木水火土）5 套 + 纯色皮肤（5 预设 + 自选取色）；换肤图标缩小（按钮 26→22，图形缩至约 2/3） | `ChuanShu.cs`（`ChatSkin` / `CsMainForm.PaintSkinButton` / `PickSkin`）、`DesktopGrids.cs`（`SkinPicker` / `AppData.CsSkinCustom` / 设置卡片） | 探针渲染皮肤面板 + 聊天窗换肤 + 主窗顶栏截图 |
| 9 | 我的资料改为顶部就地修改：昵称（单行）/ 状态（菜单）/ 签名（多行）点击即编辑并即时保存，移除底部整块编辑区与保存/取消按钮 | `ChuanShu.cs`（`CsProfileForm`） | 同源探针：编辑态、空昵称保护、提交保存、状态菜单与 6 项渲染截图 |
| 10 | 好友管理器底部「移动」栏整体右移 190px：分组下拉框不再被左侧分组栏遮住左半截，连带露出「移动选中好友到」标签与「移动」按钮 | `ChuanShu.cs`（`CsFriendManagerForm`） | 同源探针定位 + 截图 |
| 11 | 偏好设置页签「边框与皮肤」→「格格桌面」；托盘二级菜单「桌面方格」→「格格桌面」；下载模块与偏好设置页签「格格疾磁」统一更名「格格极磁」（含面板标题、提示与托盘入口） | `DesktopGrids.cs`（`I18n` / `TrayApp` / `SettingsForm`）、`DownloadManager.cs` | 探针导航文字 + 截图；exe 中文字符串核对 |
| 12 | 五行聊天皮肤国风重做：专属壁纸底纹、QQ 式渐变尖角气泡与印章、渐变标题条、输入卡饰条与发光描边、渐变发送按钮、圆角时间药丸；选择器五行缩略图改为迷你主题场景 | `ChuanShu.cs`（`ElementArt` / `RowPanel` / `SkinRowsPanel` / `SkinHeaderPanel` / `PillLabel` / `SkinSendButton` / `BubblePanel` / `InputCard`）、`DesktopGrids.cs`（`SkinPicker`） | 探针逐套截图（金木水火土 + 聚焦态 + 长会话滚动 + 经典回退）+ 选择器面板截图 |

重新生成素材的完整顺序：

```
python tools/junzi_skin.py                                   # 四君子皮肤
python tools/gamestyle.py --outdir _game --size 512          # 游戏风节气
python -m tools.termart.render --style guofeng --all --outdir _art\guofeng --size 512   # 其余四套（cartoon/guoman/film 同理）
python tools/make_app_assets.py --size 160                   # 512 母版 -> 160 挂件资源
python tools/make_sheets.py                                  # 预览大图
python tools/patch_build.py                                  # 把 96 条 art_ 资源行写进 build.bat
build.bat                                                    # 编译
```

## 安装 / 卸载

- 安装：运行 `安装程序.exe`，默认装到 `%LOCALAPPDATA%\GeGeWu`，默认勾选开机自启。
- 卸载：Windows 设置 → 应用，或安装目录里的 `Uninstall.exe`，或托盘菜单 → 卸载。
- 卸载默认保留 `data` 目录里的文件与 `grids.ini`。

## 格格极磁：接管浏览器默认下载（浏览器扩展）

- 路径：**偏好设置 → 格格极磁 → 浏览器扩展** 卡片。先勾选「同意由格格极磁接管浏览器默认下载」，再点「安装步骤」按引导安装扩展。
- 扩展位于程序目录 `browser-extension\gege-magnet`（安装程序会自动释放到 `%LOCALAPPDATA%\GeGeWu\browser-extension\gege-magnet`），MV3 规范，Chrome / Edge 通用：
  1. 打开 `chrome://extensions`（Edge 为 `edge://extensions`），打开「开发者模式」；
  2. 点「加载已解压的扩展程序」，选择上面的 `gege-magnet` 目录；
  3. 点扩展图标，粘贴设置页显示的 8 位配对码，勾选同意并启用。
- **双向同意才生效**：应用侧勾选只是开门，扩展弹窗里还要单独勾选同意；任一侧取消或清空配对码，浏览器就恢复原生下载。
- 本机回环桥 `DmBrowserBridge` 用 `TcpListener` 只监听 `127.0.0.1:48620`（.NET 3.5 下 `HttpListener` 不可用），手写极简 HTTP/1.1：
  - `GET /ping` 返回是否启用；`GET /verify` 校验 `X-GGW-Key` 配对码；
  - `POST /add` 校验配对码 + `Origin`（只允许 `chrome-extension://` / `moz-extension://`）+ URL 协议（仅 http/https/ftp），入队后由主程序下载，文件名经 `Path.GetFileName` 净化；
  - 扩展侧先取消浏览器自带下载再转发；转发失败会 `chrome.downloads.resume` 回退到浏览器原生下载，避免丢文件。
- 默认关闭（`browserOn=false`），配置保存在 `data\settings.ini`（`browserPort` / `browserKey`）。

## 英文界面（English UI）

- 托盘菜单、偏好设置全部页签（General / GeGe Desktop / GeGe Messenger / GeGe Magnet / About）、格格传书主窗与聊天窗、格格极磁面板与全部对话框、好友管理器、我的资料、头像选择器（三十六计 36 款附英文短名）、联系人选择器、远程控制提示，切换语言后即时刷新，无需重启。
- 聊天文本换行按英文单词边界回退，不再把单词劈开；英文日期用 `InvariantCulture` 的 `MMM d HH:mm`。
- I18n 键集中在 `DesktopGrids.cs` 的 `I18n.Rows`（`键, 简体中文, English`），代码里统一 `I18n.T("key")` / `I18n.F("key", args)`。

## 消息头徽章（五行 / 动物主题）

- 去掉了此前外凸的「前缘尾巴」造型；五行图标改为气泡内第一行文字前的圆形徽章（`ElementArt.PaintBubbleMark` + `DrawMarkGlyph`）：淡色圆底 + 同色系描边 + 线描图标，与第一行文字同高、不另起一行，多行气泡不会变粗。
- 气泡左上角收尖，与徽章共同构成「消息头」；自己与对方气泡都保持该朝向，形状统一，仅配色区分。
- 动物主题扩展位：`CrestKind("animal_cat" / "cat" / "animal_dog" / "dog")` 已映射，`DrawMarkGlyph` 内已画好猫耳 / 垂耳圆脸剪影，新增皮肤只需补 `ChatSkin.All` 与 `BubbleColors`。

## 本轮（英文 + 扩展 + 徽章）改动清单

| # | 内容 | 主要文件 | 验证方式 |
| --- | --- | --- | --- |
| 1 | 英文界面全覆盖：批量替换 ChatMain / 聊天窗 / 历史 / 好友管理器 / 资料 / 头像 / 联系人 / 远程 / 极磁面板文案；换肤标题与表情包名称走本地化 | `ChuanShu.cs`、`DownloadManager.cs`、`DesktopGrids.cs`（`I18n.Rows`） | `_test/EnProbe.cs` 英文态逐窗收集控件文本：main/chat/profile/picker/avatar CN 均为 none；`_test/LangExtShot.cs` 设置页与极磁面板 CN none |
| 2 | 英文排版修复：EmojiLabel 英文按词换行；好友管理器顶栏遮挡与底栏按钮重叠；更换头像按钮按文字定宽；扩展卡片按钮自适应宽度 | `ChuanShu.cs`、`DesktopGrids.cs` | 探针截图 `shot_en_*.png` |
| 3 | 英文模式细节：默认昵称 `GeGe+IP尾段`、默认分组名显示映射 `My friends / Colleagues / Other`、三十六计英文短名、默认快捷短语英文化 | `ChuanShu.cs`、`DesktopGrids.cs` | 同上 |
| 4 | 浏览器扩展 `gege-magnet`（MV3）+ 本地回环桥 `DmBrowserBridge` + 设置页「浏览器扩展」卡片，安装程序内嵌扩展文件 | `browser-extension/gege-magnet/*`、`DownloadManager.cs`、`DesktopGrids.cs`、`Setup.cs`、`build.bat` | `_test/LangExtShot.cs` 实测 `/ping`、`/verify`（200/403）、`/add`（200 / 错误配对码 403 / 非法 Origin 403），任务入队成功 |
| 5 | 气泡前缘外凸尾巴改回气泡内「消息头徽章」：圆形淡底 + 五行线描图标，猫狗耳朵剪影预留 | `ChuanShu.cs`（`ElementArt`） | `_test/BubbleShot.cs` 五套皮肤单行/双行渲染 `_test/shot_bubble_new.png` |


## 状态自动离开（格格传书）

- 已登录（格格传书服务在运行）且状态为「在线」时，超过 5 分钟没有任何键盘 / 鼠标操作，自动把状态改为「离开」，并同步广播给好友、刷新主窗列表与「我的资料」头部。
- 自动离开后，一旦有键鼠操作（12 秒轮询窗口内检测到输入），立即自动回到「在线」。
- 这两种切换只发生在「在线」与自动「离开」之间：忙碌 / 请勿打扰 / 隐身 / 离线，以及用户自己手动选的「离开」，都不会被空闲检测改动。
- 用户在托盘菜单、好友面板或设置页手动改状态时，会清掉自动离开标记 `csAutoAway`；配置项 `csStatus` / `csAutoAway` 保存在 `data\settings.ini`。
- 实现：`CsService` 在 5 秒心跳里调用 `CheckIdle()`（`GetLastInputInfo` 取系统最后输入时间），只做状态迁移与重播，不额外增加轮询线程。
- 自测探针 `_test/IdleProbe.cs`：在线 4 分钟不动保持 online；5 分钟 → away 且 auto=True；有操作 → online；手动 busy / away 后空闲再久也不变；手动 online 后再次空闲会再次自动离开；保存读回一致。

## 英文界面：只翻译系统文案，不改用户数据

- 用户自己填的内容在英文界面下一律原样显示、不翻译：昵称（`CsNick`）、个性签名（`CsSign`）、好友备注、聊天消息与历史记录、用户自建 / 重命名的分组、用户改过的快捷短语、文件名 / 接收目录、自选皮肤基准色等。
- 只有系统提供的说明、按钮、标签、提示、列名、状态名、预置默认值才走 `I18n`：例如默认昵称（未设置时 `GeGe117`）、预置分组「我的好友 / 同事 / 其他」的显示名、三十六计预置头像名、段位名与等级提示、未改动时的默认快捷短语、日期格式。
- 自测探针 `_test/DataLangProbe.cs`：中文昵称 / 中英混合昵称 / 中文签名 / 自建分组 / 英文自建分组 / 用户改过的快捷短语全部原样保留；预置分组、默认昵称、段位名与等级提示在英文下无中文。

## 冒烟待修 / 待优化项清零（2026-12-15 第二轮）

| # | 项目 | 处理 | 验证 |
| --- | --- | --- | --- |
| 1 | 聊天气泡缩放不重排（窄窗 / 长链接溢出） | `LayoutRows` 检测到消息区可用宽度变化时，按新宽度重建气泡与行（`DisposeRows` / `RebuildRowsAtWidth`），最多 3 次迭代收敛滚动条显隐；同时释放被折叠 / 替换的旧展示行 | `_test/FixProbe.cs`：560 / 680 / 720 / 900 宽度及资料栏收放，气泡与内部内容溢出均为 0，最大气泡宽度随宽度变化（590→407→251） |
| 2 | 兼容与高级设置长标签截断 | `CsCompatForm` 标签列加宽（LX=22 / CX=284 / LW=254 / CW=212），超宽时悬停 ToolTip 显示全文；Note 自动换行 | `_test/FixProbe.cs` 五个分页 34 个标签逐一测量：0 溢出；截图 `_test/fix_compat_*.png` |
| 3 | 托盘 `TrayApp.miAuto` / `miThemeItems` 遗留字段 | 删除未使用字段、从未赋值的数组与 `SetTheme` 中的死循环 | `build.bat` 编译通过，CS0649 / CS0169 警告消失 |
| 4 | `EmojiLabel.Layout` 隐藏 `Control.Layout` 警告 | 重命名为 `LayoutText`（声明与 `Measure` / `Draw` 调用同步） | 编译 CS0108 警告消失 |
| 5 | I18n 孤立键 | 逐键核对动态键（`skin_*`、`emoji_*` 保留）后删除 17 个真正未引用键，键数 584 → 567 | `_test/FixProbe.cs` 反射核对 17 键均已移除；界面文本无缺失 |
| 6 | `DmOptionsForm` 底部提示固定高度 | 按 `TextRenderer.MeasureText`（WordBreak）实际行数自动加高窗体，提示不再压按钮 | 中文 480×372（提示 34/38px）、英文 480×387（51/55px），无截断无重叠 |

## 格格极磁设置页细节修正（2026-12-15）

- 下拉框补边框：`DmCombo` 改为 1px 描边容器包裹（浅色 172/178/188、深色 88/94/108），与输入框观感一致。
- 计划任务行不再裁切：时间输入行与「应用设置」整体上移，卡片高度按内部控件实际底部自适应（`setBottom + Dpi.S(34)`），高 DPI / 字体放大时底部留有安全边距。
- 移除页面底部关于开源项目与实现方式的说明卡片及 `dmInfo` 文案键。
- `_test/DownloadShot.cs` 探针：100% / 125% / 150% 及英文模式下卡片 3 高度 180、无裁切，截图 `_test/dl_shot_*.png`。

## 聊天窗口标题与输入框圆角修正（2026-12-15）

- 聊天窗口标题统一为「格格传书」/ `GeGe Messenger`，不再随会话对象 / 群名变化。
- 输入框边框改由 `InputCard` 自绘（填充与边框共用同一圆角路径，边框内缩 1px），去掉底板上的二次描边；`InputCard` 以圆角 `Region` 裁剪子控件，工具条不再盖住底角，四个圆角闭合完整，窗口缩放 / 聚焦重绘时无断线。
- `_test/ChatInputProbe.cs` 探针：默认 / 640×520 / 920×660 尺寸及聚焦态截图 `_test/input_probe_*.png`，标题中英文分别为「格格传书」「GeGe Messenger」。

## 2026-12-15 第二轮功能增强（只做“加功能”，未删减任何旧功能）

### 格格桌面
- 预览：格子、搜索窗口里按空格或右键「预览」查看图片 / 文本 / 文件信息，预览窗内 ←/→ 切换同目录文件、Esc 关闭（`PreviewForm`）。
- 撤销：移动回桌面、合并、整理、格子间拖动都记入撤销栈（最多 24 步），`Ctrl+Z` 或托盘「撤销上一步」恢复（`FileUndo`）。
- 布局导入导出：托盘「桌面 → 布局 → 导出/导入布局…」，导入前自动备份为 `grids.ini.bak_<时间戳>`。
- 修复：文件夹格刷新时把背景图文件误当成图标枚举的问题。
- 空格体检：托盘「桌面 → 空间体检：查找重复文件…」，递归扫描目录，按大小 + MD5 找完全相同的文件，默认勾选多余副本，可一键移到回收站（`SpaceCheckForm`）。
- 图标右键「传给传书好友」：直接从格子把文件/文件夹发给传书好友（`ChuanShu.SendPathsInteractive`）。

### 格格传书
- 离线消息暂存与上线补发：发给离线好友/离线群成员的文字落盘到 `data/gege.db` 的 `offline` 表（每会话最多 100 条、保留 7 天、最多重试 8 次），对方上线（Hello）或心跳检测到在线后自动补发，并在会话里留一条「已向对方补发 N 条离线消息」系统提示；入站按消息 Id 去重（`CsService.QueueOffline / FlushOfflineFor / CsOffline*`）。
- 图片/文件离线自动补发：对方离线时可直接发送图片、文件与文件夹，不再拦截；待发队列落盘到 `gege.db` 的 `cs_pending_files` 表（文件保留原路径，图片使用本机归档副本，保留 7 天），重启后自动恢复。对方上线（Hello 触发 `KickPendingFiles` 或心跳 `RetryPendingFiles` 检测到在线）后按顺序自动发 FileOffer 续传；在线但多次失败最多重试 5 次，文件被删/超过保留期则提示放弃（`SendNextOffer / DropPending`）。
- 好友重启身份衔接：好友关闭重开程序后进程号变化会得到新的 `IP:PID`，Hello 时按同 IP（同端口优先）归并到旧好友记录（`FindAliasPeer / CanonicalUid`），会话历史、离线消息与待发文件队列继续沿用旧 uid，避免重启后补发目标丢失。
- 跨设备文本快传（双向）：手机扫码网页收件箱新增「电脑发来的文字」卡片，自动每 2.5 秒拉取 `/pull`，显示电脑在「我的设备」发出的最近文字并可一键复制。
- 聊天记录导出：聊天窗口菜单「导出聊天记录」，补全群消息导出、跳过系统提示。
- 远程协助加固：陌生设备请求直接拒绝并写 `chuanshu/remote.log`；同意框 20 秒倒计时自动拒绝、默认按钮为拒绝、置顶显示（`RmConsentForm / KnownSender / RmLog`）。
- 手机扫码收件箱：局域网网页（48910–48919）发文字 / 传文件，一次性 token，文件落到接收目录并进入「我的设备」会话（`CsWebInbox`，二维码由内置 `QrCode.cs` 生成）。
- 聊天消息里带 `magnet:?` 时右键可直接「用格格极磁下载」。
- 文字气泡与群消息折叠等待沿用原有逻辑；新增提示文案均已中英双语。

### 格格极磁
- 下载完成后动作（托盘「格格极磁 → 下载完成后」）：完成气泡提示、完成后打开文件、生成 `.sha256` 校验文件、全部完成后关机（`shutdown /s /t 60`，执行一次后自动关闭开关，`shutdown /a` 可取消）、自动发给指定传书好友、下载期间阻止系统睡眠（`SetThreadExecutionState`）。
- 失败任务重试：托盘「重试失败任务」把所有 `error` 状态任务重新入队（`DmEngine.RetryFailed`）。
- BT 种子内文件选择：任务右键「选择种子内文件…」，只下载勾选文件（`BtClient.SelectedFiles`，按 piece 过滤，选择持久化到 `gege.db` 任务记录的 `selFiles=`）。
- 手机扫码投任务：托盘「手机扫码投任务」展示二维码（局域网 48920–48929），手机网页粘贴磁力 / HTTP(S) / FTP 链接即入队（`DmWebAdd / DmQrForm`）。
- 面板支持拖入链接文本或 `.torrent` 文件直接建任务；托盘「从剪贴板添加下载链接」。
- 任务右键「发送给传书好友…」把已完成文件发给好友。
- 浏览器扩展：新增右键菜单「用格格极磁下载」（链接 / 视频 / 音频），下载接管和嗅探转发携带 Referer / User-Agent。
- 命令行与多实例（写入 `data/cli.txt`，由主实例托盘定时器 400ms 内取走执行）：
  - `格格坞.exe --dl "<磁力或URL>"` 投递下载任务；
  - `格格坞.exe --send-to <好友uid> "<文件或文件夹路径>"` 直接发给指定好友（uid 形如 `192.168.1.23:1234`）；
  - `格格坞.exe --cssend "<路径>"` 保留原右键菜单走法（弹好友选择框）；
  - `格格坞.exe --chuanshu` 打开传书、`--search` 打开搜索、`--settings` 打开设置。

### 格格宝盒
- 新增「本地工具箱」按钮：内嵌单文件离线 HTML（`box_tools.html`，编译时以资源嵌入，运行时释放到 `data/box_tools.html` 用默认浏览器打开），包含 12 个完全离线的小工具，不联网、不上传：
  JSON 格式化/校验、Base64 与 URL 编解码、Unix 时间戳转换、进制转换、文本对比 Diff、正则测试、SHA-1/SHA-256 哈希（纯 JS 实现）、随机密码、字数统计、颜色转换、Properties↔YAML、Cron 解析与下次执行时间。
- 原有书签分类、搜索、添加/删除「我的书签」、打开宝盒入口全部保留。

### 本机探针（`_test/`，均输出 `RESULT=PASS`）
- `offlineprobe.bat`：离线消息入队落盘 → 对端上线补发 → 系统提示 → 队列清空。
- `offlinefileprobe.bat`：离线文件入队落盘 → 清空内存重载模拟重启 → 对方以新 IP:PID 上线归并旧好友 → 自动 FileOffer/FileAccept 续传 → 字节校验一致 → 队列清空。
- `doneprobe.bat`：`EnqueueExternal` 入队 HLS 任务 → 自动跑完 → `.sha256` 内容与实算一致。
- `dmwebprobe.bat`：手机投任务页面、错误 token 403、磁力提交入队、非法链接 400。
- `webinboxprobe.bat`：收件箱页面、token 校验、文字/文件上传落盘、`/pull` 返回电脑发出的文字且不回推手机消息。
- `qrprobe.bat`：二维码可被 zxing 解码回原地址。
- `hlsprobe.bat`：明文 / 主播放列表 / AES-128 加密 HLS 拼接收割一致。

### 暂未纳入本轮（后续进展）
- 已在「2026-12-15 第三轮功能增强」实现：极磁 UPnP 端口映射；传书远程协助多屏/画质档/剪贴板/黑屏、群公告与群文件、接收目录按发送人/日期归档；桌面暂存架、格内过滤排序、多屏适配、颜色标签与星标、剪贴板历史/截图。
- 仍未纳入：极磁 HTTP 代理、RSS 订阅（待用户拍板）；做种/上传与各类限速（按用户要求不做限速新功能）。

## 2026-12-15 数据存储分层：业务数据进轻量级文件数据库

- 新增 `GgDb.cs`：纯托管、零第三方依赖的嵌入式文件数据库（单文件 `data\gege.db`，多张表，
  追加日志 + 自动/手动合并压缩，每条记录带 CRC32，异常退出的半截记录加载时自动忽略）。
  不引入 SQLite/LiteDB 等外部 DLL，继续单 exe 分发，兼容 .NET 3.5 / Win7。
- 存入 `gege.db` 的用户/业务数据：
  - 格格传书：好友 `peers`、群 `groups`、好友分组 `friendgroups`、黑名单 `blocked`、
    最近会话 `recent`、聊天记录 `history`（键为「会话\u0001序号」）、离线消息队列 `offline`；
  - 格格极磁：下载任务与断点 `dm_tasks`（`dm.ini` 只保留 `[settings]` 系统配置）；
  - 桌面便签：索引 `notes` 与正文 `note_bodies`；
  - 搜索历史 `search_history`、搜索书签 `search_bookmarks`、宝盒个人书签 `box_bookmarks`。
- 继续保留为可读 ini/txt 的系统配置：`settings.ini`、`grids.ini`、`ui.txt`、
  `hidden_folders.txt`、每个格子目录的 `order.txt`、`dm.ini` 的 `[settings]` 段等。
- 旧数据自动迁移：首次启动检测到 `peers.txt / groups.txt / friendgroups.txt / blocked.txt /
  history\*.txt / offline.txt / notes.ini + notes\*.rtf / dm.ini [task] / search_history.txt /
  search_bookmarks.ini / box.ini` 时导入 `gege.db`，原文件改名为 `*.migrated` 留作备份。
- 探针：`dbprobe.bat`（增删改查、有序列表、前缀替换、压缩、重开持久化、坏尾容错）、
  `dbmigrateprobe.bat`（传书/便签/极磁旧数据迁移并回读）；`offlineprobe.bat` 改为断言 `offline` 表。


## 2026-12-15 皮肤背景重绘 + 新增 7 张水彩花卉背景

- 新增 7 张白花淡青水彩背景（来自用户提供的 7 张图片），作为内置皮肤追加到「偏好设置 → 外观 → 皮肤」直选卡：
  白花 `fl1`、铃兰 `fl2`、三叶草 `fl3`、白鸢尾 `fl4`、白樱 `fl5`、雏菊 `fl6`、绣球 `fl7`（英文 Blossom / Lily of the Valley / Clover / White Iris / Cherry Blossom / Daisy / Hydrangea）。
  资源位于 `skins/flower/fl1..fl7.jpg`，编译嵌入为 `flower_fl*.jpg`；`Skin.FlowerKeys / IsFlower / FlowerImage` 与 `BuiltinScenePreview`、`Skin.Paint` 均已接入，方格绘制按浅色皮肤使用淡冷绿薄纱（`flower ? 64 : ...`），保留淡青白花的通透感。
- 按同一色调重绘 12 生肖（`skins/zbg/rat..pig.jpg`）、12 星座（`skins/cbg/aries..pisces.jpg`）与梅兰竹菊（`skins/junzi/mei/lan/zhu/ju.png`）：
  统一为淡青绿/白水彩雾面画风，低对比、柔和留白；主体位于画面下半部，顶部预留约 28–30% 空白，避免方格标题栏与首行图标压住画面或影响标题显示。
  旧版皮肤完整备份在 `skins/_bak_20261215_refresh/`（不随安装包发布）。
- 输出规格保持原样：生肖 `512×512` JPG、星座 `640×640` JPG、四君子 `640×640` PNG；`build.bat` 资源清单与 `_test/pack.py` 的 `SKIN_KEEP` 已加入 `flower` 目录。
- 探针：`_test/SkinRefreshProbe.cs` + `skinsrefreshprobe.bat` 真实渲染方格（含标题与图标）并检查分类/名称/资源，`RESULT=PASS`，预览图 `_test/skinrefresh_out/skinrefresh_montage.png`。

## 2026-12-15 新品牌标识（白鸽衔橄榄枝）与 1.0.0 Beta

- 应用标识由旧版「橙色圆底 + 格字」更换为白鸽衔橄榄枝：极淡青白圆底、灰绿圆环、深灰蓝线稿与橄榄绿叶。
  同步替换的位置：窗口 / 托盘图标（含未读角标底层）`Ui.AppIcon / AppIconBitmap`、托盘右键「新建方格」菜单图标、
  `app.ico`（主程序 / 安装程序 / 卸载程序）、安装程序窗口品牌 logo（`Setup.cs`）、搜索栏、偏好设置与关于页 logo。
- 旧版橙色「格」字标识完整保留，可随时回退：`DesktopGrids.cs` 中的 `Ui.AppIconBitmapOrange`、
  `Setup.cs` 中的 `PaintOldLogo`、旧图标 `app_orange.ico`、旧生成脚本 `makeico_orange.cs`。
- 版本号暂定为 `1.0.0 Beta`：关于页、检查更新 UserAgent、安装程序界面与注册表 `DisplayVersion`、README 与使用说明同步；
  发布包改名为 `格格坞-1.0.0-Beta-Win7及以上.zip`（浏览器扩展 `manifest.json` 仍保持纯数字 `1.0.0` 以符合扩展格式要求）。
- `Logo.cs` 内嵌多尺寸 PNG（16/24/32/48/64/128/256），`BrandLogo.Render(size)` 按目标尺寸高质量缩放；
  小尺寸单独加粗线稿、放大眼睛与绿叶，保证托盘 16px 仍可辨认。原图存于 `logo_original.png`。
- 探针：`_test/LogoProbe.cs + logoprobe.bat`（各尺寸、圆外透明、绿叶与深色线稿、旧橙色保留、版本号、app.ico 7 个尺寸）`RESULT=PASS`；
  安装程序窗口截图 `_test/setup_logo_shot.png`。

## 2026-12-15 18:40 自测与拖拽修复（修复托盘闪退后回归）

- 全量回归：`logoprobe / dbprobe / dbmigrateprobe / offlineprobe / offlinefileprobe / upnpprobe / csfeatureprobe / dmwebprobe / webinboxprobe / doneprobe / hlsprobe / skinsrefreshprobe` 全部 PASS（`doneprobe` 与 `hlsprobe` 需本地 `http.server 18081` 托管 `_test/hls_srv`，并先删旧的 `_test/hls_out`）。
- 实测拖拽：普通格（研发工具）与桌面之间拖入/拖出正常，`[STAThread]` 修复后 OLE `RegisterDragDrop` / `DoDragDrop` 均生效。
- 修复聚合显示格的拖拽语义：
  - `桌面文件`格：接收文件拖入，移动到 `data\\桌面文件` 并按聚合列表继续显示（启动时不再把该目录文件释放回桌面）；拖出到桌面可正常取回；文件夹拖入显示禁止落点。
  - `文件夹`格：只接收文件夹；拖入的目录归入桌面顶层并加隐藏属性（集中由文件夹格显示，不再误移进 `data\\文件夹` 后消失）；从该格拖出时取消隐藏，回到桌面可见；文件拖入显示禁止落点。
  - `GridDropTarget.DragEnter/DragOver` 新增 `AcceptDropItems` 类型校验，托管兜底事件同步；`BodyDropCore` 增加兜底校验；新增 `AppData.HideDesktopFolder / UnhideDesktopFolder`。
- 新增探针 `_test/DragRulesProbe.cs + dragrulesprobe.bat`：验证各格接收类型、文件格落盘与聚合列表显示、隐藏/取消隐藏目录属性与记录，`RESULT=PASS`。

## 2026-12-15 19:40 安装/卸载真实流程测试、便签探针与修复

- 修复安装完成「立即体验」启动旧文件名 GeGeWu.exe（实际释放的是 格格坞.exe）导致点击无反应：改为启动 `Inst.MainExe` 并把工作目录设为安装目录；启动失败弹窗提示并保留窗口可重试。
- 安装程序：安装进行中拦截右上角关闭（避免进程退出留下半成品安装目录）；失败时把无权限 / 路径含无效字符 / 路径无效或磁盘不可写映射为中文可操作提示；开机启动与卸载登记改为 best-effort，受限策略下只记 `%TEMP%\GeGeWuSetup\setup.log`，不再中断主体安装。
- 卸载程序：延迟清理命令先 `cd /d` 到临时目录并设置 `WorkingDirectory`，避免当前目录仍在安装目录内时 `rmdir` 失败；保留数据模式额外清理 `格格坞.exe.config / Uninstall.exe.config / app.ico / browser-extension` 与卸载器自身，只保留 `data`；抽出 `Un.CleanupFiles(keepData, dir, selfPath)` 供探针直测。
- 格格极磁：补齐缺失的 I18n 键 `dmNetFail`（下载探测失败提示，中英文）；格格宝盒内置「文本对比 Diff」占位链接 `jianshu.com/p/?` 改为 `https://www.diffchecker.com/`；便签预览净化把 `\r\n` 折叠为一个空格。
- 新增探针：
  - `_test/NotesProbe.cs + notesprobe.bat`：旧 `notes.ini` / `notes\*.rtf` 迁移进 `gege.db`、保存重载往返、预览净化、`CreateAt` 屏幕内约束与打开窗口、`Restore` 只恢复有正文的便签、`Remove` 清正文、纸色映射，17 项 PASS。
  - `_test/InstallUninstallProbe.cs + installuninstallprobe.bat`：真实调用 `Inst.Install` 到含空格目录，校验进度 `3,12,24,48,68,82,93,100`、主程序/配置/卸载器/app.ico/扩展 9 文件与源构建一致、覆盖安装、非法路径中文提示、`CleanupFiles` 保留数据与整目录删除；结束后快照恢复注册表、快捷方式与原有应用。自动化沙箱中子进程被禁写注册表 / 开始菜单、目录删除受限时对应项自动 SKIP（PASS=14 SKIP=9）；普通命令行运行可完整校验。
- 回归：logoprobe / dbprobe / dbmigrateprobe / offlineprobe / offlinefileprobe / upnpprobe / csfeatureprobe / dmwebprobe / webinboxprobe / dragrulesprobe / doneprobe / hlsprobe / skinsrefreshprobe 全部 PASS；qrprobe OK；notesprobe / installuninstallprobe PASS。
- 未决与待实机项已登记到 `测试问题记录.xlsx` 序号 16–27（原先 15 行，新增 12 行；统计：已修复 21 / 待修复 0 / 待优化 1 / 待验证 5）。

## 2026-12-16 09:30 宝盒分类与便签界面接入 I18n（已知待优化项 26 修复）

- 格格宝盒：左侧 7 个分类显示名按当前语言映射（数据键仍为中文，已保存书签与筛选逻辑不受影响）；新增书签对话框的 URL 标签与校验提示接入 I18n。
- 便签窗口：标题、配色/置顶按钮与状态、字色/高亮/清除按钮、纸色名称、墨色与高亮色菜单、空白便签标题全部接入 I18n。
- 便签中心：窗口标题、新增/打开/删除按钮、底部提示、统计（暂无便签 / 共 N 条便签）、删除确认、空列表与行内状态文案全部接入 I18n；壁纸挂件右键「新增便签 / 查看便签」同步中英文。
- NotesProbe 增加英文模式断言（便签文案与纸色、统计格式化、便签中心标题/按钮、宝盒 7 分类本地化、英文分类筛选仍按中文数据键工作），总计 `PASS=22 FAIL=0`。
- 回归：logoprobe / dbprobe / dbmigrateprobe / offlineprobe / offlinefileprobe / upnpprobe / csfeatureprobe / dmwebprobe / webinboxprobe / dragrulesprobe / doneprobe / skinsrefreshprobe 全部 PASS。
- `测试问题记录.xlsx` 序号 26 状态改为「已修复」并追加备注，统计更新为 已修复 22 / 待修复 0 / 待优化 0 / 待验证 5 / 合计 27。


## 2026-12-16 10:40 待验证 5 项顺序复验、DPI/英文布局修复与托盘菜单整理

- 序号 14（浏览器扩展实机加载）：真实 Chrome 158 经 CDP `Extensions.loadUnpacked` 加载 `gege-magnet`，弹窗读 `/ping`、填入配对码并同意启用、`/verify` 通过写 `chrome.storage.local`；测试页下载被扩展取消并转发极磁 `/add`，任务 `test.bin` 状态 done、大小 524288，落盘文件 MD5 与源文件一致。状态改为「已修复」。
- 序号 15（兼容性覆盖）：新增 `_test/DpiProbe.cs + dpi.bat`（生成临时源码副本在构造期缩放字体，忠实模拟目标 DPI），覆盖 100%/125%/150%/175% × 中英文共 8 组、16 个窗口/对话框。修复 12 类真实布局缺陷：
  - `BoxForm` 顶栏按钮/说明与底栏三个按钮改为按实测文字宽度动态排布（英文 Add bookmark / Delete bookmark 不再截断，提示语按剩余宽度折行）；
  - `Settings.download` 的 UPnP 复选框与 BT 端口改独立行、应用设置按钮按文字定宽靠右、卡片高度自适应；`DmForm` 工具条按钮超宽自动折行且工具条高度随行数自适应（中文仍单行）；
  - `Settings.chuanshu` 提示音下拉框从复选框实际右边界起排、显示提示固定宽度折行（英文不再顶出卡片）；`BuildEnhance` 热键输入坐标修正与提示高度；
  - `LevelRulesForm` 底部说明、`CsMainForm`/`CsProfileForm`/`SearchForm` 标签、`Settings.general` 分段按钮内边距、`DmScheduleForm` 提示等按文字测量/加高，消除截断。
  - 8 组全部 `RESULT=PASS`；主程序连续运行 60 分钟私有内存 105.85→105.89 MB、句柄 1061 稳定。多显示器与两台机器真实收发因本机单屏单机未覆盖。
- 序号 24（安装/卸载）：解除沙箱后复跑 `installuninstallprobe.bat` 仍为 `registryWritable=False wshShell=False cmdDelete=False`，`PASS=14 FAIL=0 SKIP=9`；安装逻辑已真实执行，注册表/快捷方式/删除命令仍被策略拦截，需无策略环境补验。
- 序号 25（托盘与两格拖拽）：新增 `_test/TrayMenuProbe.cs`（`[STAThread]` 下真实构建并 `Show` 托盘菜单，PASS=8）与 `_test/GridUiDropProbe.cs`（真实 WinForms 窗口触发 `DragEnter`/`DragDrop`，PASS=8）；`_test/TrayRealProbe.cs` 在真实桌面枚举到程序 16 个窗口并确认 STA 消息循环正常，但跨进程鼠标注入/图标回调被策略拦截，实机点击与真实鼠标拖拽仍需人工。
- 序号 27（卸载登记旧版本）：受信任会话按 `Inst.Ver` 刷新 HKCU 卸载登记 8 个字段，`DisplayVersion=1.0.0 Beta`、`DisplayIcon` 改指 `格格坞.exe`，与关于页一致并核对文件存在，状态改为「已修复」。
- 按用户意见把「桌面小工具」从托盘一级菜单收进「格格桌面」二级菜单（暂存架 / 剪贴板历史 / 截图 / 找回跑出屏幕的方格 4 项完整），一级菜单由 9 项精简为 8 项。
- 回归：`build.bat` 编译 OK；DPI 中英文四档 8 组、traymenupro / griduidrop / dragrules / notes(22) / upnp / dmweb 全部 PASS；`pack.py` 部署备份 `20261216_103841`，新程序 PID 17848，部署哈希与源码编译一致。
- `测试问题记录.xlsx`：序号 14、27 转「已修复」，序号 15/24/25 保留「待验证」并追加复测结论与环境限制；统计 已修复 24 / 待修复 0 / 待优化 0 / 待验证 3 / 合计 27。

## 2026-12-16 12:30 等级徽记、佩戴选择、数据保险箱与徽章 logo

- 等级改按「实际使用天数」：仍为 22 级，但名称换成中国传统花名「群芳廿二品」（Lv.1 紫藤 → Lv.22 梅花，
  门槛沿用 0/2/10/26/…/3650 天表），不再有 LOL 段位与 I/II/III 小级；`Level.Keys/Names/NamesEn` 与
  `skins/levels_flower_v3/` 的 22 枚花形徽记一一对应。构建脚本换成 44 个资源项
  （`lvl_<key>.png` 用 96px 稿、`lvls_<key>.png` 用 32px 小稿），`pack.py` 的 `SKIN_KEEP` 同步。
- 徽章获得 / 佩戴：`Level.IsUnlocked(i)` 按门槛判定；`AppData.BadgeWorn=-1` 默认佩戴已获得的最高等级徽章，
  可在「偏好设置 → 通用 → 徽章与用户数据 → 选择佩戴徽章」打开徽章墙（`BadgeForm`），
  点击任意已解锁徽章即可佩戴，未解锁显示灰色与「未获得」；托盘提示、等级卡、传书资料卡、消息头徽章
  统一走 `Level.Badge()`（内部取 `WornIndex()`）。
- 防篡改：新增 `LevelVault`（`DesktopGrids.cs`）。天数账本 `data/level.ggdat` = 每日戳的 HMAC-SHA1 链 +
  整包签名，运行期拼装密钥；`AppData.LevelDays` 改为只读镜像（getter 取账本），`settings.ini` 的
  `levelDays` 只写不读，`GgDb` 里没有任何等级字段。改一个配置字段、改数据库一行 / 一条 SQL 都不能提升等级；
  账本被改则判为无效并从 1 天重新开始。旧版 `levelDays` 只在首次升级、账本不存在时按 `levelFirst` 的
  自然日跨度封顶迁移一次（本机实测 `levelDays=3 → 3 天`）。
- 用户数据导出 / 恢复：新增 `UserDataPack`，`.ggwu` 文本包收录 `data` 目录文件（每文件 SHA1、整包 HMAC），
  其中 `level.ggdat` 在落地前二次验签。「导出用户数据 / 导入 / 恢复」在偏好设置通用页；导入前自动备份到
  `%LOCALAPPDATA%\GeGeWu\data_backup_<时间戳>`（`Root` 下、与 `data` 同级，不会被下次导出收录），
  恢复后重载账本、`GgDb.Reload()` 与设置。
- 徽章作 logo：`AppData.LogoBadge` 默认关闭；开启后 `Ui.AppIconBitmap` 返回当前佩戴徽章，
  弹窗标题栏 / 面板 logo / 关于页 / 托盘 / 未读角标底层 / 右键菜单图标全部替换（`Ui.RefreshLogos` +
  `TrayApp.ApplyLogo` + `SyncAppIco`，原品牌 ico 备份为 `app_brand.ico` 可还原）。更换佩戴徽章会同步刷新。
- 文案：等级规则窗体、等级卡、传书资料卡、托盘提示改为「实际使用 N 天」并附当前佩戴花名；中英文同步。
- 探针：`_test/LevelVaultProbe.cs + levelvaultprobe.bat` 37 项全 PASS（账本验签、改配置/数据库字段无效、
  篡改签名与日期被拒、22 枚徽章资源、佩戴回退、logo 开关、导出验签、换机恢复、旧版迁移）；
  `_test/BadgeUiProbe.cs + badgeuiprobe.bat` PASS=2 并输出 `badge_ui_check.png` / `badge_logo_check.png`。
- 回归：`build.bat` OK；中英文 × 100/125/150/175% 共 8 组 DPI 全 PASS；dialogstyle / traymenupro /
  qrprobe / webinboxprobe / logoprobe / dbprobe / notesprobe(22) / dragrulesprobe 全 PASS；
  `pack.py` 部署备份 `20261216_122852`，新程序 PID 43992 正常启动并生成 `level.ggdat`。
  （`doneprobe` 因外部 HLS 播放列表服务未启动仍 FAIL，与本轮改动无关。）

## 2026-12-16 13:05 液态玻璃方格（甲·渐进改版）

拍板结果：① 右侧玻璃观感为目标方向，四个圆角再收小（方向预览 30px → **20px**）；② 走**甲·渐进改版**；
③ **保留全部现有皮肤与自定义背景图**。

- 新增 `AppData.Glass`（默认开启）与 `AppData.GlassRadius`（默认 20，范围 8..28），
  `settings.ini` 增 `glass` / `glassRadius`；「偏好设置 → 外观与皮肤 → 液态玻璃材质」提供开关与圆角滑条，
  关闭即完整回到经典半透明方格（经典圆角仍用 `CardRadius`）。
- 材质层与皮肤层解耦：`Skin.Paint` 改为总入口，原绘制分支原样保留为 `PaintSkin`。
  玻璃只在**无皮肤**时铺 `Frost.BlurCrop` 静态模糊底（壁纸降采样 12 倍再放大，按位置/尺寸/壁纸版本缓存，
  最多 12 张，`Frost.Reset` 时释放）；有生肖 / 星座 / 四君子 / 水彩花卉 / 自定义皮肤 / 单格背景图时
  **只叠加**渐变与高光且强度减半，图案不被覆盖。
- `Skin.GlassOverlay`：斜向 3 段半透明渐变 + 内侧 1px 高光边；`Skin.GlassShadow` 外阴影；
  `DrawGrid` 在玻璃模式下换用白色亮边 + 边框色淡彩底、独立圆角，hover 时整格上移 2px 并加深阴影（浮起）。
  沿用分层窗口 + `UpdateLayeredWindow` 与原有拖放/命中区，未做真折射、色散、流动高光或系统 Mica。
- 预览页 `_test/liquid_glass_preview.html`（由 `_test/make_liquid_preview.py` 生成）同步为「已拍板 · 甲已落地」，
  圆角改为 20px 并写明落地范围。
- 探针 `_test/GlassProbe.cs + glassprobe.bat` **26/26 PASS**：设置持久化、模糊底缓存与失效、
  14 组真实 `LayeredGrid` DIB 渲染、生肖/星座/四君子图案保留（亮度相关系数 0.856~0.866）、
  皮肤不被模糊底替换、自定义背景图仍可见、圆角参数生效；输出 `_test/glass_check.png` 对照总览。
- 回归：8 组 DPI（中英 × 100/125/150/175%）全 PASS；dialogstyle / traymenu / qr / webinbox / logo / db /
  notes / dragrules / griduidrop / skinsrefresh / levelvault(37) / badgeui 全 PASS。

## 2026-12-16 13:10 格格宝盒改为「图标 + 名称」卡片网格

按用户提供的程序员宝盒（baobox.com）界面样式改造：不再是「名称 + 网址」两列 `ListView`，改为
一行多枚的卡片网格（彩色圆角图标 + 粗体名称 + 灰色描述 + 外链箭头），**单击卡片即跳转**默认浏览器。

- 新增 `BoxMeta`（`DesktopGrids.cs`）：33 个内置站点各配「图标字符 + 品牌色 + 中/英描述 + 短名」，
  全部离线静态数据，**不抓取 favicon、不联网**；用户自建书签按名称首字 + 名称/网址哈希色兜底，
  描述显示域名而非完整链接。长名（如 `EJson · JSON 格式化`）在卡片上显示短名 `EJson`，
  搜索仍按完整名称匹配。
- 新增 `BoxCard : Control`（自绘 GDI+，双缓冲）：圆角卡片底、34px 彩色圆角图标、
  名称/描述单行省略、右上角外链箭头；hover 变色、选中高亮描边、手型指针，点击走 `OpenUrl`。
- `BoxForm` 主体改为 `FlowLayoutPanel`（`WrapContents` + `AutoScroll`）：按 6 个分类插入分组标题
  （`SetFlowBreak` 独占一行，标题带数量与蓝色小竖条），窗口缩放自动重排卡片与标题宽度。
  默认尺寸 940×520、最小 700×440；顶部加品牌 logo（`Tag=appLogo`，随「徽章作 logo」开关刷新），
  左侧 `ListBox` 改 `OwnerDrawFixed` 浅色胶囊 + 色条选中态，视觉贴近参考站。
- 保留全部既有能力：分类键仍是中文数据键（`box_bookmarks` / `box.ini` 不受影响）、
  搜索、添加/删除我的书签、本地工具箱、打开宝盒入口、中英文分类与提示；新增书签对话框补
  `Ui.ApplyDialogStyle`，与全系列弹窗样式一致。`boxTip` 改为「点击卡片打开 · 用默认浏览器访问」；
  Enter 键打开选中卡片；删除书签作用于当前选中卡片。
- 探针 `_test/BoxUiProbe.cs + boxuiprobe.bat` **19/19 PASS**：7 项分类、33 站点卡片数与分组数、
  图标/描述/品牌色各不重复、尺寸与手型指针、单击跳转对应网址、描述非链接、短名、
  分类筛选仍按中文键、搜索命中、自建书签卡片生成/点击/删除、英文描述与分类；
  输出 `_test/box_ui_check.png` 实际渲染截图。
- 回归：`build.bat` OK；中英 × 100/125/150/175% 共 8 组 DPI 全 PASS（`BoxForm` 每档审计 50 个控件无问题）；
  dialogstyle / traymenu / qr / webinbox / logo / db / notes / dragrules / griduidrop / skinsrefresh /
  glass / levelvault(37) / badgeui 全 PASS。

## 2026-12-16 13:20 按 10 篇参考文章优化方格布局与外观

用户补发此前参考的 10 篇公众号文章，逐篇读取后分类：**液态玻璃样例**（GlassBoard、Atrium Desktop、
rustyfiles 的 macOS Liquid Glass / 实验性玻璃 Dock、Lume Desktop、Rust 文件管理器的实验性玻璃背景）
与**布局/信息组织参考**（Files v4.3、File Pilot、Arke、Adobe Bridge 等）。可落地且不打乱「甲」路线的部分：

- **三档材质**（Atrium Desktop 的 Clear / Frosted / Tinted）：`AppData.GlassMaterial`（0/1/2，默认 1 磨砂），
  `Skin.MatBlur/MatTint/MatHi` 分别调模糊底浓度、冷色蒙版与高光强度；设置页「材质档位」三选一。
  清晰=少模糊亮边更强，加深=更浓蒙版适合浅壁纸。
- **边缘高光带 + 外圈软光晕**（Atrium「边框高光带渐变折射与软光晕」）：`Skin.GlassGlow` 两层递减宽亮边，
  `GlassOverlay` 顶部 1/4 区域竖向渐变高光带。**仅在无皮肤时生效**，避免改变生肖/星座/四君子/水彩花卉的
  图案亮度结构（相关系数仍 >0.60，实测 0.85 左右）。
- **按壁纸亮度智能反色**（Atrium 顶部菜单栏自适应反色）：`Frost.Luma` 复用 `BlurCrop` 的 1/12 降采样小图
  采样约 300 像素，按「位置+尺寸+壁纸版本」缓存；浅壁纸（亮度 >0.60）自动把标题与文件名改为深色 +
  白色描边阴影。`AppData.GlassAutoText` 默认开启，仅在玻璃+无皮肤时生效，不改变用户自定义标题色。
- **30px 网格磁吸**（Atrium 玻璃小组件磁吸 30px 网格、Lume 组件单独调位置）：`AppData.GlassSnap` 默认关闭；
  开启后在 `OnLUp` 松手时把 Left/Top 吸附到 `Dpi.S(30)` 网格再保存，拖动过程不变、现有布局不会被强制改动。
- **标题栏数量胶囊**（Atrium 运行指示点、Arke 卡片内磁盘占用信息）：`DrawCountBadge` 在标题栏左侧画
  品牌色状态点 + 格内条目数的圆角胶囊，提升信息密度，随智能反色切换配色。
- 设置项 `glassMaterial` / `glassAutoText` / `glassSnap` 写入 `settings.ini`；外观页「液态玻璃材质」卡片
  扩到 350px，新增材质三档与两个开关，I18n 同步中英文。

未采纳：真折射/D3D11 合成（Atrium 用 C++20 + DirectComposition，我们是 .NET 3.5 分层窗口 + GDI+）、
Dock / 灵动岛 / 控制中心 / 桌面小组件（属于另一类桌面美化产品，超出方格桌面范围）、双栏分屏与命令面板
（文件管理器功能，不属于方格外观）、点击波纹与实时缩略图（每帧自绘成本与分层窗口命中测试不匹配）。

- 探针 `_test/GlassProbe.cs` 扩到 **31/31 PASS**：新增三档参数递进、亮度缓存、三档真实 DIB 差异、
  智能反色随亮度判定、新设置持久化；输出 `_test/glass_check.png`（17 组对照，含三档材质）。
- 回归：8 组 DPI 全 PASS（`Settings.appearance` 每档审计 96 个控件）；dialogstyle / traymenu / qr /
  webinbox / logo / db / notes / dragrules / griduidrop / skinsrefresh / levelvault(37) / badgeui / boxui 全 PASS。

## 2026-12-16 13:52 我的资料新增联系方式就地编辑

- `CsProfileForm` 由 400×338 扩到 400×518，等级卡下方新增「联系方式」卡片（两列三行，6 格），
  标题 `csContactTitle`、右上 `csContactSync`（与偏好设置同步）；底部提示改为
  「点击昵称、状态、签名或联系方式即可修改，改完自动保存」。
- 新增 `CsContactCell : Panel`：与「兼容与高级设置 · 个人资料」共用同一组 AppData 字段
  （`email/mobile/office/home/qq/addr` → `CsEmail/CsMobile/CsOfficeTel/CsHomeTel/CsOther/CsAddress`）。
  `Sync()` 决定形态：有值显示 `Label`（手型 + 悬停下划线 + 全文 ToolTip），未设置直接显示
  `TextBox`（灰字占位 `csContactEmpty`）；`BeginEdit/Commit/Cancel/DropFocus` 实现
  点击就地编辑、Enter 保存、Esc 取消、失焦 `BeginInvoke(Commit)` 自动保存，清空后回到输入框。
  `Commit` 写 AppData + `SaveSettings` + `CsService.Reannounce` + `CsIpmsg.ReannounceInfo`
  （飞秋资料应答即时刷新）+ `ChuanShu.SyncSettingsContacts()`。
- 双向同步：`ChuanShu.SyncSettingsContacts()` 刷新已打开的 `CsCompatForm.RefreshContacts()`；
  `CsCompatForm.Apply()` 末尾调 `ChuanShu.SyncProfileContacts()` 刷新已打开的
  `CsProfileForm.RefreshContacts()`；正在输入的格子/输入框不被覆盖。
  兼容设置里「其他（如 QQ）」标签统一为「QQ / 其他」，与资料卡一致。
- 新增 I18n 中英词条 `csContactTitle/Sync/Empty/Tip/Email/Mobile/Office/Home/QQ/Addr`；
  全 DPI 尺寸走 `Dpi.S`。
- 探针 `_test/CsContactProbe.cs + cscontactprobe.bat` **17/17 PASS**：6 格与键顺序、标签一致、
  空值输入框占位、有值文字、AppData 同源、点击编辑、Enter 保存写入 settings.ini、Esc 取消、
  清空回输入框、兼容设置同源与双向同步、中英文词条；输出 `_test/contact_profile_check.png`。
- 回归：`build.bat` OK；中英 × 100/125/150/175% 共 8 组 DPI 全 PASS；
  dialogstyle / traymenu / qr / webinbox / logo / db / notes / dragrules / griduidrop /
  skinsrefresh / levelvault(37) / badgeui / boxui / glass(31) / csfeature 全 PASS。

## 2026-12-16 14:08 升级规则文案与窗口标题整理

- `LevelRulesForm`：`Text = ""`（标题栏只留 logo，面板内已有「格格坞等级升级规则」大标题）；
  `intro` 中英表述改为与代码逻辑一致——每天首次使用记 1 天、同一天重复启动不重复计数、
  天数账本按自然日累计并校验（`LevelVault.ValidateBlob` 的自然日跨度封顶），22 级花名徽记、
  达到门槛即解锁（`IsUnlocked`）、默认佩戴已获得的最高等级且可自选任意已获得徽章（`WornIndex`）；
  去掉「群芳廿二品」营销化提法。删除 `foot` 标签（原「使用天数保存在签名账本，改 settings.ini 字段改不了等级」）。
  `intro` 高度仍按实测行数动态下移后续控件，DPI 审计无裁切/越界。
- 统一「面板内已有标题 → 标题栏不写冗余标题」：`SpaceCheckForm` / `BoxForm` / `AvatarPickerForm` /
  `CsFriendManagerForm` / `DmForm` / `DmQrForm` / `RmConsentForm` 均置 `Text = ""`，仅保留 `Icon`。
  无边框（`SearchForm` / `ShelfForm`）、主窗（`CsMainForm`）与仅有页内小标题的 `SettingsForm` / `NotesHub` 不变。
- 界面去除开发来源字样：`skinGroupSolid` →「纯色皮肤 · 选色块或自选」、`csCompatHint` 去掉「借鉴飞秋：」、
  `CsCompatForm.Text` →「兼容与高级设置」、`BuildDisplay` 的「对应飞秋显示设置…按格格坞现有界面做了取舍」
  改为功能说明。与飞秋 / 内网通互通、IPMsg 协议、端口等功能性说明保留。
- 新增 `_test/TitleProbe.cs + titleprobe.bat` **17/17 PASS**：标题栏空、面板大标题保留、表述与逻辑一致、
  无群芳廿二品/底部小字、文案无裁切与越界、8 个窗体标题栏清空、兼容设置标题与界面文案、I18n 无参考/借鉴字样；
  输出 `_test/level_rules_check.png`。
- 回归：`build.bat` OK；中英 × 100/125/150/175% 共 8 组 DPI 全 PASS；dialogstyle / traymenu / qr /
  webinbox / logo / db / notes / dragrules / griduidrop / skinsrefresh / levelvault(37) / badgeui /
  boxui(19) / glass(31) / csfeature / cscontact(17) 全 PASS。

## 气泡留白 · 默认动画形象 · 快捷短语（2026-12-16 第五轮）

| # | 项目 | 处理 | 验证 |
| --- | --- | --- | --- |
| 1 | 聊天气泡换行后右侧留白过大 | `EmojiLabel.MeasureAdvance` 用尾随哨兵相减取真实字符 advance；原单字符测量把 22 字符的 135px 算成 324px，导致英文按近两倍宽度提前换行 | `_test/BubblePadProbe.cs` 逐行宽度 384/430/418/250，截图 `_test/bubble_pad_760.png` |
| 2 | 未设头像时显示文字 / 首字母，不是默认男 / 女形象 | 新增 `FigureArt`（矢量男 / 女形象，呼吸、眨眼、星光动效）与 `AvatarView`；聊天标题、资料栏、消息头像默认显示动画形象，悬停左右侧出现小箭头切换；自身写入 `csAvatarGender`，对端写入好友记录 | `_test/FigurePhraseProbe.cs` 17 项全 PASS；截图 `_test/figure_male.png`、`figure_female.png`、`figure_arrow_zoom.png` |
| 3 | 快捷短语需确认发送、语言不切换、条目少 | 改为 36 条系统枚举短语（常用 / 回复 / 工作 / 问候 / 祝福 5 组），全部 I18n 中英文；点击直接发送，无需确认；移除偏好设置里的自定义短语输入框 | 探针验证中英文、数量、点击直发、输入框清空；`_test/figure_phrase_probe.txt` |

问题记录已同步写入根目录 `测试问题记录.xlsx`（新增序号 29–31，均为已修复；合计 31 条）。

## 系统内置头像 · 风景自然分组（2026-12-16 第六轮）

| # | 项目 | 处理 | 验证 |
| --- | --- | --- | --- |
| 1 | 从用户提供的 9 篇微信文章图片制作一组系统内置头像 | 抓取 9 篇文章共 85 张图，精选 22 张风景 / 山水 / 禅意 / 治愈系（剔除二维码、纯文字、猫和老鼠等商业卡通 IP）。按用户确认去掉「雪湖」「樱枝」两张相似款，保留 22 张；中心裁剪成正方形、圆形蒙版、压成 960×640 精灵图（6 列、153KB）`skins/sysavatars/sheet.jpg`，build.bat 以 `sys_sheet.jpg` 内嵌 | `_test/avatar_preview.png`（预览）、`_test/contact_sheet.png`（85 张原图拼图） |
| 2 | 与三十六计分开放置、作为独立内置分组 | 新增 `SysArt` 类（键前缀 `sc01`–`sc22`，独立于 `sgj` 系列）；头像选择器 `FillGrid` 重构为分区渲染，`AddGroupTitle` 画「三十六计（36 款）」「系统头像（22 款）」两个分区标题，`AddTiles` 复用于两组；`ApplyPick(string key)` 支持任意内置键 | `_test/SysAvatarProbe.cs` 28/28 PASS；真实窗体截图 `_test/sysav_picker.png`、`sysav_picker_sys.png` |
| 3 | 不允许用户删除 | 头像图作为程序内嵌资源（非用户可删的单张文件），选择器不提供系统头像的删除入口（界面不标注删除限制）。渲染三处（`AvatarByKey` / `SelfAvatarData` / `Avatar`）均加入 `SysArt` 分支，对端可收到头像数据 | 探针 `no-delete-method`、`embedded-resource`、`avatar-by-key`、`self-avatar-data` 均 PASS |
| 4 | 中英文与I18n | 新增 22 款中英文名称、`csAvatarTipSys`、`csAvatarGroupSgj`、`csAvatarGroupSys`；更新 `csAvatarSub`、`csAvatarHint`（内置 58 款 = 36+22） | 探针 label-zh / label-en / I18n 键 PASS |

交付：`build.bat` OK；部署 `%LOCALAPPDATA%\GeGeWu\格格坞.exe`（备份 `20261216_150747`），哈希 `fe1419f0…` 与源码编译一致；发布包 11,047,854B、源码包 39,449,232B。头像预览图 `_avatar_src/avatar_preview.png`。


## 界面文案清理（2026-12-16 第七轮）

审查全部 I18n 文案，把“像给 AI 的功能指令 / 内部实现说明”的文案改为正常产品文案。按用户拍板只处理 A 类 6 条，B、C 类保留。

| Key | 改前 | 改后 |
| --- | --- | --- |
| `csPhraseTitle` | 快捷短语 · 点击直接发送 | 快捷短语 |
| `csAvatarSub` | 内置头像，点击即用；三十六计按计名排序，系统头像为风景自然主题 | 挑选喜欢的内置头像，也可以上传自己的图片 |
| `csAvatarHint` | 内置头像 58 款（三十六计 36 + 系统头像 22），也可上传自定义 | 可挑选内置头像，或上传自定义图片 |
| `customSkinHint` | 图片已自动压缩到 512px，节省内存 | 上传的图片会自动优化处理 |
| `dmRangeHint` | …HTTP Range…退化为单连接…gege.db… | 下载中断后可从已下载的部分继续，无需重新开始。 |
| `selfHealTip` | 窗口被系统回收后自动重建（低频巡检，不常驻高开销） | 窗口异常关闭后会自动恢复 |

英文同步改写。残留关键词扫描为空；build OK；SysAvatarProbe 28/28 PASS；pack.py 重新部署（备份 20261216_151553），哈希 6a000d70… 与源码一致。

## 昵称等级颜色 / QQ 会员式标识（2026-12-16 第八轮）

复用已有 22 级「群芳廿二品」等级体系（按实际使用天数），新增昵称按等级着色，参考 QQ 会员「等级越高越醒目」的视觉层次。

| # | 项目 | 处理 | 验证 |
| --- | --- | --- | --- |
| 1 | 等级色阶 | `CsUi.RankTier/RankColor` 把 22 级映射到 6 档：低等级(1-3)不着色保持默认文字色，4-6 青绿、7-10 蓝、11-14 紫、15-18 橙金、19-22 绯红；明暗主题各一套配色保证对比度 | `_test/RankProbe.cs` 27/27 PASS（边界映射、单调性、5 档互异、明暗差异） |
| 2 | 会员式角标 | `CsUi.RankMark` 在中高等级昵称后拼一个 ◆（与昵称同色），随 15 字限制与 FitNick 省略一起处理，不增加控件、不破坏气泡定位 | 探针 mark-low-empty / mark-high-diamond PASS |
| 3 | 等级随协议传递 | `CsMessage` 加 `Level` 字段，`ToDict` 仅对本机发出且未显式设置的消息注入当前等级（转发/历史存盘保留原值）；Hello 到达时写入 `CsPeer.Level`；`peers.txt` 加第 10 字段并兼容旧数据 | 探针 dict-level-injected/roundtrip/preserve、peer-line-level、peer-parse-level/legacy 全 PASS |
| 4 | 着色位置 | 主窗顶栏 nameLab、我的资料弹窗 nameLab、聊天窗顶栏 topTitle、群聊气泡发送者 whoLab 均按等级着色；群名不着色；换肤后保持；昵称悬停 ToolTip 显示 `Lv.x 花名` | 真实窗体截图 `_test/rank_chat_5.png`（青绿）、`rank_chat_20.png`（绯红）；顶栏颜色断言 PASS |

I18n 新增 `csNickRank`（中英文）。部署 `%LOCALAPPDATA%\GeGeWu\格格坞.exe`（备份 20261216_152622），哈希 `4459aceac24bc93…` 与源码一致。

## 已读回执开关 · 双进程验收补完（2026-12-16 第九轮）

此前「已读状态对方可见开关」代码已实现（12-14），但只做过编译验证，缺双实例实机闭环。本轮补齐自动验收。

| # | 验证项 | 做法 | 结果 |
| --- | --- | --- | --- |
| 1 | 端到端收发 | `_test/ReadAckProbe.cs` 真实起两个进程（PID 区分身份、CliTcpPort/CliUdpPort 隔离端口、独立 DataRoot）。A 发消息 → B 按开关决定是否上报 ReadAck → A 侧标记已读并渲染气泡。用 info/go/result 文件握手协调 | 开关开：B `ackedIds=1`、A `read=1`、气泡显示「已读」；开关关：B `ackedIds=0`、A `read=0`、无标签 |
| 2 | 默认不可见 / 存盘 | 全新目录 `LoadSettings()` 保持 `CsReadReceipt=false`；勾选后 `SaveSettings()` 写入 `csReadReceipt=1`，复位再加载恢复 true | PASS |
| 3 | 中英文文案 | `csRead`=「已读」/「Read」；`csReadReceipt` 中英文均含已读语义 | PASS |

`_test/readack_run.py` 编排三场景（static/on/off），**13/13 全 PASS**；截图 `_test/readack_shared_on/readack_view.png`（有「已读」）、`readack_shared_off/readack_view.png`（无标签）。本轮为验证探针，未改产品源码；主程序 `build.bat` 正常，重新打包部署（备份 `20261216_153930`），哈希 `41b7e4d0…` 与源码一致。

## 2026-12-20 统一玻璃容器与页签 · 借鉴 PixelPerch 开源灵动岛

阅读公众号文章（PixelPerch，Rust / Win11，14 面板 + 玻璃 Dock）与其 README 后，对照发现格格坞已具备
音乐、搜索、剪贴板历史、置物架、便签、待办、天气、截图、宝盒、传书、下载、灵动岛、布局预设等能力，
差距不在功能数量，而在**容器形态**：PixelPerch 是一块玻璃承载多面板，格格坞是多个独立分层窗各画一遍
玻璃（每格独立圆角/描边/亮边/阴影/光晕），再由 `GridRightPlanner` 按 margin=20/gap=12 从上往下堆列，
观感碎且机械。本轮按用户拍板只做「统一玻璃容器与页签」，并补齐三组功能面板。

| # | 项目 | 处理 |
| --- | --- | --- |
| 1 | 统一玻璃容器 | 新增 `GlassDock` 静态类 + `DockForm : HubForm`。开启后所有启用方格共用一块玻璃与同一 Bounds，顶部 `DrawTabs` 页签带切换；同一时刻只有一个方格或功能面板可见。`PaintGlass` / `PaintTo` 供分层窗与验证截图共用 |
| 2 | 零风险布局 | **只改窗体 Bounds / Visible，不改 GridCfg 的 X/Y/W/H**；坞模式禁止拖动/缩放写回坐标；`BodyTop` 加页签高度、`OnLDown` 先做页签命中；启动时自动重排与 settle 定时器均加 `!AppData.GlassDock` 保护，关闭时 `ArrangeRight(false)` 原样恢复 |
| 3 | 功能面板 A | `QuickCtl`：静音 / 免打扰 / 夜间模式开关 + Wi-Fi / 蓝牙 / 通知直达 `ms-settings:`；页签带右侧未读角标（`GlassDock.Unread`） |
| 4 | 功能面板 B | `ScreenTimeData`：60s 采样前台进程写入 `data/screentime.txt`，今日 Top5 + 近 7 天柱状，只计前台；`NaturalReminder` 解析中英文时间表达式（明天/后天/周X/下周五/X分钟后/in 5 min/tomorrow 9:30…）并写入 `Reminders` |
| 5 | 功能面板 C | `AiEff`：8 个 AI 站点 https 入口；`DailyWallpaper` 从本地 skins 按 DayOfYear 取图调 `Frost.SetWallpaper`；`SpacePreview` 用 WH_KEYBOARD_LL + Shell.Application COM 取资源管理器选中项，`FilePreviewForm` 看图/看文本，Esc / 空格关闭 |
| 6 | 可读性 | 面板内容区半透明浅蒙版 + 固定深色文字（不依赖壁纸亮度判断），`TextRenderingHint=AntiAliasGridFit`；页签激活项用强调色底 + 深色字 |
| 7 | 配置与文案 | `AppData` 新增 `GlassDock/DockV2Seen/DockActive/DockMute/DockDnd/DockNight/DockDailyWallpaper/DockSpacePreview` 及 settings.ini 读写；I18n 新增 25 条中英文词条；托盘「桌面小工具」与外观页均提供开关 |

15:51 追加：玻璃坞默认开启，老配置首次升级时由 `DockV2Seen` 一次性迁移自动打开，用户之后可随时关闭；托盘/外观菜单改名为「灵动岛玻璃坞（统一容器与页签）」，避免看不到改造效果。

15:57 修复「改造看不到」的真正原因：`LayeredGrid.GrowToFit()` 在装载条目时无条件调用 `ArrangeRight()`，启动序列里它晚于 `GlassDock.Apply()`，把已切到统一容器的窗口又排回原坐标。现在玻璃坞模式下 `GrowToFit()` 只重排内容、不改尺寸也不触发靠右排布；安装版实测可见窗口从 6 个碎格收敛为 3 个（壁纸挂件、顶部灵动岛、`1389,91,420x820` 玻璃坞）。

15:59 追加：运行 10 分钟后 `zWatch` 的 `RestoreGrids()` 又把应用隐藏的非活动格全部 `ShowWindow` 回来，出现 4 个玻璃坞重叠。现在 `RestoreGrids()` 在玻璃坞模式下只恢复当前激活方格，非活动格保持隐藏；静默安装后等待多个 1.5s 巡检周期，可见窗口稳定为 3 个。

## 2026-12-20 16:00 灵动岛胶囊多配色
- 新增 `IslandPalette`（`Island.cs`）：8 套双色胶囊——经典黑曜 / 珍珠白 / 樱花粉 / 薄荷绿 / 天青蓝 / 琥珀橙 / 星空紫 / 可可棕，参考真实胶囊常见双色拼接；每套含渐变底色、文字、次要文字、描边、磁贴底与强调色，收起态与展开态共用。
- `AppData.IslandPalette` 持久化到 `settings.ini`；托盘「桌面小工具 → 胶囊配色」、灵动岛右键菜单、偏好设置「外观」下拉框三处可切换，切换即时重绘。
- 修复展开动画期间 `BuildTiles()` 用收起宽度定位导致前两枚磁贴（天气 / 音乐）跑出窗口的问题：改用最终 `expW` 定位。
- `_layout_probe/IslandProbe.cs + islandprobe.bat` **28/28 PASS**：8 套配色应用/词条/持久化、收起态截图、展开态 7 磁贴截图；输出 `island_palette_*.png`。

## 2026-12-20 16:10 灵动岛改为真药丸形 💊
- `IslandForm` 收起尺寸 `200×34 → 168×38`，构造函数即 `ApplyRegion()`；收起态用半高半径裁两端半圆，是真药丸而非扁长条。
- 绘制从整块 `FillRectangle` 改为沿 `RoundedPath`：`FillPath` 渐变底 + `SetClip` 内左端 `Accent` 实色块 + 中缝 + `DrawPath` 描边，模拟真实胶囊双色拼接；展开态沿用拼接（圆角 22、保留面板空间）。
- 文字与磁贴整体避开左端色块（`SplitWidth`），收起态时间/天气、展开态时间/日期/天气与 7 枚磁贴重新定位，无裁切。
- 16:15 修正胶囊比例：`SplitWidth` 收起态由固定 `Dpi.S(36)` 改为 `colW/2`（左右各半、中缝正中），`OnPaint` 中 `sw=expanded?SplitWidth:r.Width/2` 让收起动画期间中缝也居中。截图确认为标准双色胶囊。
- 16:18 两侧文字与配色：`IslandPalette.Spec` 新增 `OnAccent`（实色块上的文字色），8 套逐套指定——橙/琥珀/薄荷等亮底用深字，蓝/粉/紫/棕等深底用白字；收起态左半显示天气温度（无天气显示 `M/d` 日期）用 `OnAccent`、右半显示时间用 `Text`，各自居中于本半区，左右两侧都有文字且对比清晰。
- 16:20 展开态左端色块收窄：`SplitWidth` 展开态 `Dpi.S(44) → Dpi.S(22)`（缩小一半），时间/日期/磁贴相应左移、右侧更宽松；收起态左右各半不变。探针新增黑曜展开态截图 `island_palette_obsidian_expanded.png`。最终 exe hash `D79D610B…`。

## 2026-12-20 17:09 玻璃坞改为液态玻璃观感
- 用户截图反馈 AI 面板是「灰白实心方框 + 灰白方块按钮」，不像液态玻璃。根因：`PaintTo()` 内容区 `Color.FromArgb(142,244,247,251)` 灰白蒙版，`TileBg()` 磁贴 `FromArgb(120,232,238,246)` 灰白实心 + 白边。
- 新增 `GlassDock.LiquidCard(g,r,radius,accent,on,strength)`：通透上下渐变底（alpha 84→50，壁纸可透出）+ 整圈内高光边 + 顶部镜面反光带 + 激活态 accent 染色。替换内容区、页签 `DrawTabs`、快捷控制 `QuickCtl`、AI 站点与开关 `AiEff` 的灰白块绘制。
- 探针新增 AI 面板截图 `dock_ai_glass.png`；DockProbe 50/50 PASS；打包 `testzip=None`；静默安装 exe hash `31FDFE54…` 与构建一致，启动 3 窗口稳定、日志 0 错误。
- 重新构建 / 打包 / 静默安装：探针 28/28、压缩包 `testzip=None`、安装后 exe hash `146D97AB…` 与构建一致；启动后可见窗口稳定 3 个，顶部灵动岛窗口 `830,6,168x38`（药丸尺寸）。

## 2026-12-20 17:40 修复玻璃坞搜索框遮挡页签
- 用户截图反馈：玻璃坞里白色文件搜索框正好压住顶部类型切换按钮（页签带）。根因：`BodyTop` 已计入 `GlassDock.TabH`，但 `SearchBoxRect.Y` 仍是 `HeaderH+4`，落在页签带（42~80）上。
- 修复：`DesktopGrids.cs` 的 `SearchBoxRect` 在玻璃坞模式下 Y 加 `TabH`，搜索框落在页签带下方、列表 `BodyTop` 上方；非玻璃坞模式位置不变。绘制 / 点击命中 / 输入焦点共用该属性，一并修正。
- 新增 `_layout_probe/SearchBoxProbe.cs + searchboxprobe.bat` **4/4 PASS**：玻璃坞开启时 `sb.Top=84 >= HeaderH+TabH=80`、`sb.Bottom=110 <= BodyTop=110`，关闭时回到 `top=46`；输出布局标注图 `searchbox_fixed.png`。
- 回归：DockProbe 50/50、IslandProbe 28/28；压缩包 `testzip=None`；静默安装 exe hash `84D5CC21…` 与构建一致，启动 3 窗口稳定、日志 0 错误。

## 2026-12-20 17:50 玻璃坞整体观感改为深色高对比玻璃
- 用户三张截图反馈「整体观感不行，字看不清，灰蒙蒙」。根因：`Skin.Paint` 抓屏模糊亮壁纸 + `GlassOverlay` 白雾，内容区/磁贴/页签又层层叠 `LiquidCard` 白色渐变（alpha 84→50）越来越灰白；文字却是深色 `Text=(28,34,46)` / 中灰 `Sub=(82,92,108)`，压在花底上对比全丢，进度条也是暗灰 `Skin.BaseColor("auto")`。
- 改法（`GlassDock.cs`）：① `PaintGlass` 在 `Skin.Paint` 后叠深色烟熏染层 `FromArgb(148,16,21,32)`，压住壁纸花纹但保持半透明；② `LiquidCard` 换深蓝灰渐变（alpha 205→176 / on 224→200）保留内高光边 + 顶部镜面反光，内容区用 `strength=0.62`、磁贴用满值；③ `Text` 改 `(246,249,255)`、`Sub` 改 `(190,202,222)`、新增 `Bar=(128,176,236)` 亮蓝用于进度条/柱状图；④ 新增 `DrawText()` 两重载（偏移 1px 半透明深色打底），页签带、快捷控制、屏幕时间、AI 面板、底部状态行全部改走它。
- 探针新增屏幕时间面板截图 `dock_time_glass.png`；三张面板截图确认字清楚、深底稳定、壁纸隐约透出。
- 回归：DockProbe 50/50、IslandProbe 28/28、SearchBoxProbe 4/4、GridLayoutProbe 16/16；压缩包 `testzip=None`；静默安装 exe hash `DDC54AF1…` 与构建一致，启动 3 窗口稳定、日志 0 错误。

## 2026-12-20 22:00 玻璃坞按方案 B 重做（统一容器 + 可编辑页签）
- 依据用户拍板的 `_layout_probe/draft_B.png` + 「除了常驻，其他允许编辑」：
- `GlassDock.cs` 顶部约 1020 行重写：`DockTab` 增加 `Short/Icon`（2 字短名 + 矢量图标，中文前 2 字 / 英文前 4 字；file→桌面、folder→文件）；页签单行放不下自动改「图标上、短名下」堆叠；角标=方格条目数（金色）/快捷未读（红）；hover 页签下方画全名「名 · N 项」；超过 8 个页签两侧出箭头可滚轮/点击横向滚动，激活页签强制可见；去掉原 42px 空白带（`TabTop=10/TabH=40/CardGap=10/SidePad=18/CardPad=12/PanelPad=14/FooterH=44`）；`BodyRect/PanelBody/PanelContentH/PreferredHeight/Rect` 高度随页签内容自适应（夹 320..maxH，顶边锚定切页签不跳）；`Apply()` 统一安排激活格 Show+RaiseToFront / 其余隐藏 / 面板页签走 `DockForm` + `PinToDesktop`，带防重入；`Restore()` 还原；`SetCount/RegisterGrid/SyncSize`；页签编辑 `CanEdit`（常驻 file/folder 不可编辑；3 个功能面板固定；普通方格可编辑）→ `ShowTabMenu`：重命名 / 上移 / 下移 / 隐藏此方格 / 解散；`MoveTab` 先固化全部普通格 Order 再交换相邻普通格；`OnGridRemoved/OnGridRenamed` 维持 `dockKey`。
- `DockForm`：`TopMost=false`、`WS_EX_TOOLWINDOW`、`WM_WINDOWPOSCHANGING` 钉在桌面层（与 LayeredGrid 同层），右键页签→编辑菜单，页签行不触发面板点击，输入框改深色半透明放在内容卡底部。
- `DesktopGrids.cs`：新增 `DockMode/ContentBox/SearchBoxRect(坞内 12px 内缩 30 高)/DockBodyRect/DockCardPreferredHeight`；`DrawGrid/DrawList/DrawSearchBox` 坞内共用同一块烟熏玻璃 + 18px 内嵌内容卡 + 统一底部状态行 `HH:mm · 今日前台使用 X`，标题/计数胶囊/—⋯/grip/经典右键菜单在坞内不再绘制；`RefreshTiles` 出口 `SetCount + SyncSize`；滚动/夹取/滑条全走 `ContentBox`；`OnMouseMove/OnLDown/OnLDbl/OnRUp` 坞内分支（无 SizeAll 光标、无双击重命名、页签/箭头 Hand、搜索框 IBeam，`WM_MOUSELEAVE` 清 hover）；`PrepareForDock/LeaveDock` 修掉文件格 rail 乱跳与假「—」；`WM_MOUSELEAVE` 处理；`AppData.DockActiveKey`（`dockKey`）记住上次激活页签；`I18n` 新增 dockShort*/dockItemsN/hideGrid/dockMoveUp/dockMoveDown 中英成对；`TrayApp.FormOf`；`AttachNew/RestoreGrid/MergeGrids/TidyDesktop/ImportLayout/ToggleShow/ArrangeRight` 坞内接入（新建/恢复/合并/整理/导入布局后刷新页签；隐藏全部同时藏 DockForm；坞内 ArrangeRight 只记逻辑坐标不写回窗体 Bounds）；`WheelRouter` 坞内先走 `HandleDockWheel`。
- 探针：`DockProbe` 重写 **92/0**（含动态高度、溢出滚动、dockKey、CanEdit/MoveTab、DockForm 非 TopMost + 0x90080、快照 `dock_ui_check/dock_time_glass/dock_ai_glass/dock_tabs_badge_hover/dock_tabs_overflow/dock_screen_check.png`）；`DockGridViewProbe` 重写 **19/0**（真实 LayeredGrid 方格页签 420×324、内容区 360×196、文件格 rail 600ms 不乱跳、截图 `dock_grid_tab/dock_file_tab/dock_panel_tab.png`）；`SearchBoxProbe` 重写 **6/0**（坞内搜索框 (30,72,360,30)、经典不变，`searchbox_fixed.png`）。`build.bat` Build OK（GeGeWu.exe 10,915,840 字节）。

## 2026-12-21 09:25 玻璃坞精简：去掉 3 个功能面板，页签只留方格（常驻固定 + 其余可自定义标签 / 删除 / 编辑）
- 用户反馈「屏幕时间、快捷控制、AI 与效率太乱了，可以去掉；除了桌面文件夹和桌面文件是固定的，其他都允许用户自定义标签和删除编辑」。
- `GlassDock.cs` 精简（1566 行 → 约 810 行）：删除 `DockForm` 面板宿主窗与 `QuickCtl` / `NaturalReminder` / `AiEff` / `DailyWallpaper` / `SpacePreview` / `FilePreviewForm`；`DockTab` 去掉 `Panel`，`Ensure()` 只建启用方格页签；`ScreenTimeData` 只保留计时/格式化给底部状态行「今日前台使用 X」（删掉 Draw）。`GlassDock.Unread` / `PanelClick` / `PanelBody` / `PanelContentH` / `PaintTo` 里的面板绘制一并去掉。
- 页签模型：常驻格（`kind=="file"` 桌面文件、`kind=="folder"` 文件夹）**固定排在页签最前、不可编辑/不可移动**；普通方格按 `Order` 排在后面，全部可编辑。`HasEditableNeighbor` 只认普通方格，`MoveTab` 只在普通方格间交换；并修复旧版 `MoveTab` 只 `SaveSettings()` 没把 `Order` 写回 `grids.ini`（重启顺序还原）的 bug，改为 `AppData.Save()`。
- 自定义标签：`GridCfg.Label`（`grids.ini` 第 15 列；旧 14 列读成空字符串）。`GlassDock.ShortFor` 优先用 Label，空则默认（中文名称前 2 字 / 英文前 4 字母）；`LayeredGrid.EditLabelFromTab → ShowLabelDialog → CommitLabel`（最多 8 字、去掉 `|` 与换行、写回 `grids.ini`、`GlassDock.OnGridLabelChanged` 重建短名；常驻格调用不生效；留空/「恢复默认」清空 Label）。
- 页签右键菜单（仅普通方格）：**编辑标签…**（粗体）/ 重命名方格 / ── / 页签上移 / 页签下移 / ── / 删除页签（隐藏方格，可从托盘「显示隐藏方格」恢复）/ 解散方格（文件移回桌面）。新 I18n 词条：`dockEditLabel` / `dockLabelTitle` / `dockLabelHint` / `dockLabelReset` / `dockLabelResident` / `dockRemoveTab`；删除面板词条（dockQuick/dockTime/dockAi/dockShortQuick…/dockMute…/dockAiHint 等）。
- 其它：`AppData` 去掉 `DockMute/DockDnd/DockNight/DockDailyWallpaper/DockSpacePreview` 及读写行；启动处去掉 `SpacePreview.Sync()` / `DailyWallpaper.Apply()`；`ToggleShow` 去掉 `GlassDock.HideForm()`；zWatch 去掉 `ActiveIsPanel`；旧配置 `dockKey=p:*` 回退到第一个页签；`I18n` `dockKey` 注释同步。长标签在窄页签里自动改「图标上、文字下」并省略号。
- 探针：`DockProbe` 重写 **87/0**（只有方格页签、常驻置顶、可编辑权限、自定义标签/持久化/旧配置兼容/重命名保留、上移下移写回 grids.ini、隐藏后 key 对齐、溢出滚动、面板类型已移除，快照 `dock_tabs_badge_hover.png`、`dock_tabs_label.png`、`dock_tabs_overflow.png`、`dock_ui_check.png`）；`DockGridViewProbe` 重写 **27/0**（真实 LayeredGrid：4 页签 文件/桌面/研发/运维、高 324、CommitLabel 真实路径与 `dock_grid_label.png`、常驻标签不可改、文件格 rail 不乱跳，快照 `dock_grid_tab.png`、`dock_grid_label.png`、`dock_file_tab.png`）；`SearchBoxProbe` **6/0**；`IslandProbe` 回归通过。已删除过时的面板快照（dock_panel_tab / dock_time_glass / dock_ai_glass / dock_screen_check）。`build.bat` Build OK（GeGeWu.exe 10,895,360 字节，MD5 DEECE897…）。

`_layout_probe/DockProbe.cs + dockprobe.bat` **50/50 PASS**：默认开启、一次性迁移、settings 往返、页签清单与 Order、
越界夹取、容器矩形、玻璃底/页签绘制与命中、三档面板绘制、开关点击分派、自然语言 7 组用例、
时长格式化、AI 站点、25 词条中英、宿主窗显隐与释放、**统一容器不写回 GridCfg 坐标**；
输出 `_layout_probe/dock_ui_check.png`（真实绘制路径截图）、`dock_screen_check.png`。
回归：`build.bat` OK；`GridLayoutProbe` 16/16 PASS、`IslandProbe` 7/7 PASS。

## 2026-12-20 15:36 新手引导左侧栏收窄

- `CsOnboardForm.LayoutOnboard()` 左侧宽 `lw` 由 `Dpi.S(300)` 改为 `Dpi.S(260)`，占宽比 35%→30%，右侧内容区由 560 增到 600。纯等比缩放，四步面板坐标不变。
- 新增 `_layout_probe/OnboardProbe.cs + onboardprobe.bat`：DPI 100/125/150/175% × 中英，验证左侧占比约 30%、左右栏无重叠且铺满、标题文字无裁切/越界，**20/20 PASS**；输出 `onboard_zh_check.png` / `onboard_en_check.png`。

## 2026-12-20 15:40 新手引导个人形象改为全身立绘

- `CsOnboardForm.StepProfile()` 把旧的 `Ui.ModernButton(男/女/自定义…)` + `设置照片…` 按钮块，替换为 3 张 `FigureTile` 全身立绘卡片（男/女/自定义加号），并加 `tileMale/tileFemale/tileCustom` 字段与 `RefreshFigureTiles()` 选中态刷新；`RenderStep()` 清空面板时置空字段避免刷到失效控件。形象逻辑与 `CsProfileForm` / `SettingsForm` 完全共用 `CsUi.SetSelfFigure` / `PickCustomFigure`。
- 全身立绘资源 `skins/figures/*_full.png` 已内嵌（`fig_male_full.png` / `fig_female_full.png`），探针 bat 同步带资源，截图可验证真实全身效果。
- `_layout_probe/OnboardProbe.cs + onboardprobe.bat` 扩展断言：3 张 FigureTile 卡片、男/女恰一选中，DPI 100/125/150/175% × 中英 **28/28 PASS**；截图 `onboard_zh_check.png` / `onboard_en_check.png`。

## 2026-12-21 09:50 灵动岛 P0–P2 实现（烟熏玻璃 / 常驻栏 + 三页 / 四锚点 + 缩放 + 避让 + 图钉）

- `Island.cs` 全量重写：
  - P0：`IslandPalette.Keys` 改为 9 套强调色（首项 `smoked` 烟熏·金，默认）；烟熏玻璃渐变 `PaintGlass` + 自绘线性矢量图标 `DrawIcon`（24×24 设计框，替代 Emoji）；宽高由同一个 15ms 定时器 ×0.30 缓动向目标尺寸靠拢，每帧重设 Region；单击胶囊 / 空白 = 固定展开（`IslandPinned`），再点取消；en 日期用 `en-US` 文化输出 `Dec 21 Mon`。
  - P1：收起态常驻栏 `PaintStrip`（状态点固定在左，天气 / 正在播放+均衡器 / 待办 N / 传书未读红标 / 下载 % / 时间，内容整体靠右；只显示有内容的项，宽度 `Max(168, 内容宽)`）；展开态 468×196 = 3 页（今日 / 音乐 / 工具），底部圆点 + ‹ › 箭头 + 滚轮（`IslandWheelFilter` 应用级 WM_MOUSEWHEEL，不抢焦点）翻页；右键菜单「页面」（今日固定，音乐/工具开关）「常驻栏」（5 项开关）。数据源：`CsWeather.Current`、`Music`（MusicPlayer 静态桥）、`Reminders.Items/TodayOpenCount`、`ChuanShu.TotalUnread`、`DmData.Tasks`、`ScreenTimeData`。
  - P2：四锚点 tc/tl/tr/bc（`Island.NearestAnchor` 拖动松手吸附，写 `islandAnchor`）；80/100/140% 缩放（`IslandScale`）；图钉按钮（展开态右上角）+ 右键开关（`islandPinned`）；被前台窗口压住时 `Island.CoveredByWindow`（WindowFromPoint 根窗口非桌面/任务栏/自身）+ `UpdateAvoidance` 收 160×6 细线，鼠标靠近细线或窗口让开恢复。新增设置行 `islandAnchor / islandScale / islandPinned / islandPages / islandStrip`（Load/Save 带校验）。
  - 探针：`IslandProbe` 重写为 61 项断言（默认值、收起尺寸、9 套配色、三页、页面开关、Music 桥变宽、图钉、四锚点、80/140% 缩放、细线避让、en 日期、配置持久化），**61 PASS / 0 FAIL**；产物 `island_palette_*.png`、`island_page_today/music_empty/music_playing/tools.png`、`island_strip_music.png`、`island_pinned_today.png`、`island_scale80/140*.png`、`island_thin.png`、`island_en_today.png`、`island_contact*.png`。
- 回归：`build.bat` OK（GeGeWu.exe 10,928,128 字节，MD5 1D7555B915A76471CB4FAF28EE3DB68A）；DockProbe 87/0、DockGridViewProbe 27/0、SearchBoxProbe 6/0。
- 已安装版 `%LOCALAPPDATA%\GeGeWu\格格坞.exe` 已同步为同一 MD5。

## 2026-12-21 10:05 灵动岛圆角抗锯齿修复（分层窗 per-pixel alpha）

- 根因：`IslandForm` 走普通窗体 + `HubForm.SetRoundRegion`（GDI Region 硬裁剪），圆角无过渡像素 → 台阶锯齿。
- 改法（`Island.cs`）：窗体加 `WS_EX_LAYERED`，新增 `EnsureDib / Present / Snapshot / Render`：每帧画进 32bpp DIB（`CreateDIBSection`）再 `UpdateLayeredWindow`（ULW_ALPHA）整窗贴出；删掉 `ApplyRegion` 与 `SetRoundRegion` 调用，圆角/描边由 GDI+ 抗锯齿 + 每像素 alpha 决定；文字在分层窗上改用 `TextRenderingHint.AntiAlias`；透明区域点击自动穿透，点击/拖拽/悬停逻辑不变；DIB 缓存只在尺寸变化时重建，`Dispose` 时释放。
- 探针（`IslandProbe`）：`Shot` 对 `IslandForm` 改走 `Snapshot()`（ULW 窗 PrintWindow 不可靠，Palette 截图现为带 alpha 的 PNG）；新增第 12 节 9 项断言（无 Region、四角 alpha=0、中心 alpha=255、展开圆角 59 / 胶囊圆角 41 个半透明过渡像素）→ **70 PASS / 0 FAIL**；`_layout_probe/island_corner_fix.png` 为放大前后对比图（`make_corner_fix.ps1` 生成）。
- 回归：`build.bat` OK（GeGeWu.exe 10,932,224 字节，MD5 FA5A8DE44B0E716741C31183AEE0B44F）；DockProbe 87/0、DockGridViewProbe 27/0、SearchBoxProbe 6/0；已安装版已同步同 MD5。
## 2026-12-22 移机用户数据包 v2：口令加密 + 防重放 + 头像迁移 + 安装器导入

- 方案 1+2+3+5（按用户要求“有密码但不繁琐”）：新增公共源码 `UserDataCodec.cs`，同时编译进 `GeGeWu.exe` 与 `Setup.exe`。
  - ① 导出时单输入框设置迁移口令（4~64 位，可勾选显示，不要求重复输入 / 二次确认）：PBKDF2-HMAC-SHA256（50,000 次）派生 32B 加密密钥 + 32B MAC 密钥，AES-256-CBC（随机 16B salt/IV）+ HMAC-SHA256（Encrypt-then-MAC）；外壳 `GGWU-DATA2` 仅含算法头、salt、iv、密文、mac，内层 `GGWU-PAY1` 明文清单含随机 32 位包 ID、导出时间、逐文件 SHA1。
  - ② 导入时单输入框输入口令；错口令 / 篡改 / 非合法包统一提示「口令错误或数据包无效」（不区分原因）；旧版无口令明文 `GGWU-DATA1` 明确停用并提示旧机升级后重新导出。
  - ③ 导入成功后把包 ID 写入 `%LOCALAPPDATA%\GeGeWu\imported_packs.txt`（在 `data` 外，不会被下次导出带走）；同机重复导入直接拒绝（主程序与安装器共用同一记录文件）。
  - ⑤ 自定义头像（`Root\avatars\avatar.png` 或历史安装目录头像）以 `profile/avatar.png` 收进包内；导入落地到新机 `Root\avatars\avatar.png` 并改写 `settings.ini` 的 `csAvatar` 路径；`Setup.exe` 安装完成页新增「导入旧机数据」按钮（与「立即体验」并排，选 `.ggwu` → 输口令 → 恢复，备份与校验逻辑共用 `UserDataCodec.cs`）。
- 迁移包仍是 24MB/文件上限，跳过 `.bak/.log/.tmp/~$`；`level.ggdat` 仍由 `LevelVault.ValidateBlob` 二次验签后才落地；导入前仍自动备份 `data_backup_<时间戳>`。
- 探针 `_test/UserDataProbe.cs`：**41 PASS / 0 FAIL**（PBKDF2-SHA256 标准向量、无明文泄漏、短口令拒绝、错口令/空口令/改密文/改 MAC/改迭代次数全拒、旧明文包识别并拒绝、正确口令解析、头像与中文子目录恢复、settings.ini 路径改写、备份、包 ID 防重放、二次导出不带 imported_packs、连续点号文件名保留、路径穿越仍拒绝、安装器共用 helper、口令框可实例化）；`_test/SetupProbe.cs` 渲染完成页与口令框并断言「立即体验」488px + 「导入旧机数据」176px 并排不重叠、取消按钮隐藏。
- 文档同步：`README.md`、`ARCHITECTURE.md`、`使用说明.txt`、`docs/DEVLOG.md`；`build.bat` 与 `_test/pack.py` 源文件清单加入 `UserDataCodec.cs`。
