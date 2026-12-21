# 格格坞 · GeGeWu

> 一款**轻量、私密、零依赖**的 Windows 桌面效率套件：桌面方格整理、局域网传书、下载器、离线工具箱、便签与灵动岛。
> 单个 exe 分发，支持 Win7 及以上；**不联网、不上传、无广告、无统计**——所有数据只留在你自己的电脑上。

[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](LICENSE)
[![Platform: Windows 7+](https://img.shields.io/badge/Platform-Windows%207%2B-success.svg)](#环境要求)
[![.NET Framework 3.5](https://img.shields.io/badge/.NET-3.5%20%2F%20C%235-512bd4.svg)](#构建)

---

## 它是什么

格格坞（项目代号 DesktopTidy）想解决一个很朴素的问题：**桌面太乱、好工具太臃肿**。
传统“桌面整理软件”要么捆绑弹窗，要么把数据传到云端；格格坞选择另一条路：

- **轻**：一个 exe，零第三方 DLL，系统自带 .NET Framework 即可运行；
- **净**：整理归整理，不夹带推广与弹窗；
- **私**：文件、聊天、下载记录、剪贴板历史全在本机，不经过任何服务器；
- **久**：从 Win7 到 Win11，中英文界面，DPI 100%–175% 逐项适配。

## 五大模块

| 模块 | 一句话 | 主要能力 |
| --- | --- | --- |
| **格格桌面** | 会呼吸的毛玻璃方格 | 真实目录映射（拖进去即移动）、按类型校验、皮肤系统、撤销栈、布局导入导出、空间体检（大小 + MD5 去重）、桌面文件搜索、玻璃坞统一容器与可自定义页签 |
| **格格传书** | 不依赖服务器的局域网协作 | 好友 / 群聊 / 文件与文件夹传输 / 撤回 / @ / 表情 / 截图；离线补发续传；远程协助；手机扫码收件箱；兼容飞秋 / IPMsg 协议 |
| **格格极磁** | 自研下载引擎 | HTTP / FTP 多线程分片断点续传、全局限速、计划下载；BT / 磁力（Tracker、DHT、多 Peer 校验）；HLS / m3u8；浏览器下载接管扩展 |
| **格格宝盒** | 离线导航与工具箱 | 图标卡片式站点导航 + 十余个完全离线的小工具（JSON、Base64、时间戳、Diff、正则、哈希、颜色、Cron 等） |
| **灵动岛 & 挂件** | 桌面常驻小助手 | 烟熏玻璃双色胶囊灵动岛（收起 / 展开三页 / 多配色 / 四锚点 / 避让细线），便签、节气壁纸挂件、活动与喝水提醒、剪贴板历史、暂存架、截图、音乐播放器 |

### 灵动岛（P0–P2）

- **收起态**：药丸形双色胶囊，左右各占一半；常驻栏按需显示时钟、天气、正在播放、待办数、传书未读、下载进度；
- **展开态**：468×196 玻璃面板，含「今日 / 音乐 / 工具」三页，支持滚轮翻页与页面开关；
- **可调**：9 套强调配色、80% / 100% / 140% 缩放、顶部居中 / 左上 / 右上 / 底部居中四锚点、被遮挡时收成 6px 细线避让、图钉固定；
- **渲染**：分层窗 per-pixel alpha，圆角与描边抗锯齿过渡，无锯齿硬边。

## 截图

| 格格桌面 · 毛玻璃方格 | 灵动岛 · 收起 / 展开 / 配色 / 缩放 |
| --- | --- |
| ![桌面方格](docs/screenshots/desktop-grids.jpg) | ![灵动岛](docs/screenshots/island.png) |
| **格格宝盒** | **格格传书** |
| ![宝盒](docs/screenshots/box.png) | ![传书](docs/screenshots/chuanshu.png) |

## 环境要求

- Windows 7 SP1 及以上（32 / 64 位）
- 系统自带 .NET Framework 3.5（Win7 默认自带；Win10/11 可在“启用或关闭 Windows 功能”中勾选，或直接运行 `Setup.exe` 按提示安装）
- 无需管理员权限即可运行个人版；安装 / 卸载程序会写入当前用户注册表（开机自启与卸载登记）

## 构建

仓库不含编译产物，克隆后一键编译：

```bat
build.bat
```

脚本调用系统自带的 `csc.exe`（.NET Framework 3.5）依次输出 `DesktopTidy.exe`、`Uninstall.exe`、`Setup.exe`。

- 编译参数固定 `/target:winexe /codepage:65001`，缺 `codepage` 会导致中文字面量乱码；
- 源码按 C# 5 语法编写（无字符串插值、无 `?.`），也无须安装 Visual Studio 或任何 SDK；
- 皮肤、头像、节气插画、宝盒离线页等资源在编译期通过 `/resource:` 内嵌进 exe（见 `build.bat`），运行时不依赖安装目录外部文件。

## 目录结构

```
DesktopGrids.cs      格格桌面主程序：方格窗口 / 托盘 / 搜索 / 设置 / I18n / 皮肤 / 宝盒 / 等级
ChuanShu.cs          格格传书：局域网协议、聊天窗、形象头像、远程协助、收件箱
DownloadManager.cs   格格极磁：HTTP/FTP 下载、任务面板、浏览器桥、HLS
BtEngine.cs          自研 BT 引擎：BEncode / Tracker / DHT / Peer / 分片校验
GgDb.cs              嵌入式文件数据库（data/gege.db）
Notes.cs             便签与便签中心
MusicPlayer.cs       音乐播放器与灵动岛 Music 桥
Reminders.cs         提醒 / 待办
CalendarData.cs      日历、节气与纪念日数据
WeatherWidget.cs     天气数据
WidgetStyle.cs       节气挂件风格
Island.cs            灵动岛：分层窗 per-pixel alpha 渲染、配色、三页、锚点、避让
GlassDock.cs         玻璃坞：统一玻璃容器、可编辑页签（常驻固定 + 自定义标签 / 删除 / 编辑）
DayDetail.cs         前台使用时长（屏幕时间）统计
Chrome.cs            浏览器探测与扩展引导
MsgBox.cs            统一弹窗样式
Logo.cs              品牌标识（白鸽衔橄榄枝）多尺寸图标
QrCode.cs            内置二维码生成
Setup.cs             安装程序（安装路径、开机自启、协议勾选、静默安装 /S）
Uninstall.cs         卸载程序（默认保留格子文件、静默卸载 /S）
build.bat            一键编译
skins/               编译期内嵌的皮肤 / 头像 / 立绘 / 节气插画
res/                 内置音频资源
browser-extension/   「格格极磁」浏览器下载接管扩展（Chrome / Edge Manifest V3）
docs/                开发记录（DEVLOG.md）与截图
ARCHITECTURE.md      架构、模块边界、非功能要求与验收口径
使用说明.txt          面向使用者的功能说明与快捷键
使用协议.txt          最终用户使用协议（安装程序内嵌 eula.txt）
```

## 一些“较真”的细节

- **零第三方 DLL**：界面、毛玻璃、数据库、二维码、BT 引擎、音乐解码全部用系统自带能力自研；
- **真壁纸毛玻璃**：从系统壁纸按窗口屏幕坐标裁切模糊，而非单纯调透明度；窗口贴在壁纸之上、普通窗口之下；
- **DPI 自适应**：所有像素常量经 `Dpi.S()` 换算，配置保存 96 DPI 逻辑坐标，换缩放比例的机器不跑位；
- **性能取向**：禁止忙轮询、不可见不重绘、事件驱动，定期回收工作集；
- **中英双语**：界面文案统一走 `I18n`，系统文案随语言切换、用户数据不翻译；
- **等级系统**：以“实际使用天数”晋升的中国传统花名徽记，配合本地账本；
- **隐私**：不联网、不上传、无统计、无广告；浏览器接管只走 `127.0.0.1` 回环 + 配对码 + 双向同意。

更细的设计取舍见 [ARCHITECTURE.md](ARCHITECTURE.md)，逐轮改动记录见 [docs/DEVLOG.md](docs/DEVLOG.md)。

## 参与贡献

- 欢迎提 Issue 反馈问题、提 Pull Request 改进代码；
- 提交前请先本地执行 `build.bat` 确认编译通过，并尽量说明改动涉及模块（格格桌面 / 传书 / 极磁 / 宝盒 / 灵动岛 / 安装器）；
- 代码保持 C# 5 语法与 .NET Framework 3.5 兼容，界面文案请同时补齐中英文。

## 开源协议

- 本仓库源码以 [MIT License](LICENSE) 发布，可自由使用、修改、分发（包括商用），请保留版权与许可声明。
- 随安装包分发的《使用协议.txt》是面向最终用户的安装使用协议；若两者存在不一致，以源码仓库的 MIT License 为准。

## 联系与关注

- 原创作者：**张庆彬**
- 邮箱：**zhangqb6326@sina.cn**
- 简书博客：<https://www.jianshu.com/u/0004b33328fe>