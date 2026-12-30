// GeGeWu 2.0 —— 桌面格子（透明格 + 拖放 + 搜索 + 安装卸载）
// 纯 WinForms / .NET Framework 4.x，无第三方依赖
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace DesktopGrids
{
    // ---------------------------------------------------------------- DPI
    static class Dpi
    {
        public static float F = 1f;

        [DllImport("user32.dll")]
        static extern uint GetDpiForSystem();

        [DllImport("user32.dll")]
        static extern IntPtr GetDC(IntPtr hWnd);

        [DllImport("gdi32.dll")]
        static extern int GetDeviceCaps(IntPtr hdc, int index);

        public static void Init()
        {
            int dpi = 0;
            try { dpi = (int)GetDpiForSystem(); }
            catch { dpi = 0; }
            if (dpi <= 0)
            {
                try
                {
                    IntPtr dc = GetDC(IntPtr.Zero);
                    dpi = GetDeviceCaps(dc, 88);   // LOGPIXELSX
                }
                catch { dpi = 96; }
            }
            if (dpi <= 0) dpi = 96;
            F = dpi / 96f;
            if (F < 0.5f || F > 4f) F = 1f;
        }

        public static int S(int v) { return (int)Math.Round(v * F); }
        public static int U(int physical) { return (int)Math.Round(physical / F); }
    }

    // ---------------------------------------------------------------- 配置
    class GridCfg
    {
        public string Id;
        public string Name;
        public int X, Y, W, H;
        public bool Collapsed;
        public bool Locked;
        public string Kind = "normal";   // normal / folder / file
        public string Mode = "grid";     // grid=方格（已管理） / folder=普通文件夹（未管理）
        public string BgImage = "";      // 背景图文件名（位于格子文件夹），空=无
        public string BgFill = "stretch"; // tile 平铺 | stretch 拉伸
        public string BgKey = "";       // 内置背景键（生肖/国风），空=无；与 BgImage 二选一
        public bool Enabled = true;     // P0-4 方格启用开关（禁用=配置保留但不在桌面显示）
        public int Order = 0;           // P2-10 布局排序序号
        public string Label = "";       // 玻璃坞页签自定义标签（空=默认取名称前 2 字；常驻格不用）
    }

    static class AppData
    {
        public static string Root;          // %LOCALAPPDATA%\GeGeWu
        public static string DataRoot;      // 数据（格子文件夹）
        public static string CfgFile;
        public static string SetFile;
        public static string LogFile;
        public static List<GridCfg> Grids = new List<GridCfg>();
        public static int Transparency = 95;  // 格子透明度（%），默认 95：越大越透
        public static string ThemeName = "auto";   // auto / dark / light
        public static string Lang = "zh";          // zh 简体中文 / en English
        // 边框与皮肤
        public static string BorderStyle = "solid"; // solid / dash / pattern
        public static int BorderWidth = 2;          // 1..10 px
        public static string BorderColor = "auto";   // auto | red orange yellow green cyan blue purple | #RRGGBB
        public static string GridTitleColor = "orange"; // 方格标题颜色：red orange yellow green cyan blue purple black white，默认 orange
        public static string Skin = "none";         // none | image | custom
        public static string SkinKey = "rat";       // 内置图：12生肖 rat..pig 或国风 gf1..gf4
        public static string CustomSkin = "";       // 自定义皮肤图片路径（压缩后的内置副本）
        public static string CustomFill = "tile";   // tile 平铺 | stretch 拉伸
        public static string Animal = "rat";        // 兼容旧版：12生肖键
                public static bool ShowWallWidget = true;      // 桌面右上角壁纸挂件是否显示（默认显示）
        public static string WallMenuHidden = "";      // 壁纸挂件右键菜单隐藏项：skin,level,hide（逗号分隔；旧配置里的 wall 已废弃）
        public static int WidgetX = -1;              // 挂件位置，-1 表示默认右上角
        public static int WidgetY = -1;
        public static string WidgetIcon = "";        // 挂件图标：空=默认佩戴等级徽章，否则为节气键
        public static int SnapMs = 30;               // 挂件回弹复位时长（毫秒，10..100），默认 0.03 秒
        public static string SearchView = "list";   // 文件搜索视图：list 列表 | icon 图标
        public static string WidgetStyle = "guofeng"; // 挂件节气图标风格：guofeng 国风 | cartoon 卡通 | guoman 国漫 | film 影视 | game 游戏3D
        public static bool RemindActivity = true;     // 挂件·活动提醒（起身活动）开关
        public static int RemindActivityMin = 60;     // 活动提醒间隔（分钟，1..480）
        public static bool RemindWater = true;        // 挂件·喝水提醒开关
        public static int RemindWaterMin = 30;        // 喝水提醒间隔（分钟，1..480）
        public static int RemindWaterCups = 0;        // 今日已喝杯数（仅灵动岛待办页）
        public static string RemindWaterDay = "";     // 杯数所属日期 yyyy-MM-dd
        public static bool DesktopShortcut = false;   // 是否在桌面创建快捷方式（默认不勾选）

        // ===== 借鉴轻语桌面：外观 / 配置 / 特色增强（低占用：均为事件驱动或按需读取）=====
        public const string DefaultUpdateUrl = "https://gitee.com/api/v5/repos/Kissen/GeGeWu/releases/latest";
        public static string AppVersion = BuildVersion.AppVersion;   // 本地版本号（唯一来源 BuildVersion，关于页 / 检查更新比对）
        public static string AppBuild = BuildVersion.AppBuild;       // 本地构建日期，与 Gitee 发行版 tag 的日期后缀比对
        public static string UpdateUrl = DefaultUpdateUrl;      // 更新源：默认 Gitee 发行版 API；也兼容纯文本三行（版本号|更新日志|下载地址）
        public static bool AutoUpdate = true;                   // 自动更新：启动后及定时静默检查，发现新版本自动下载安装
        public static bool RememberWindowPos = true;            // 窗口位置/尺寸记忆开关
        public static int ChatWinX = -1, ChatWinY = -1, ChatWinW = -1, ChatWinH = -1; // 聊天窗上次位置
        public static int CardRadius = 12;                      // 经典材质卡片圆角（px，4..28）
        public static bool CardShadow = true;                   // 卡片阴影
        // 液态玻璃材质（甲·渐进改版）：只叠加材质层，不改分层窗口与拖放逻辑、不替换任何皮肤图
        public static bool Glass = true;                        // 默认开启；关掉即回到经典半透明方格
        public static int GlassRadius = 20;                     // 玻璃圆角（px，8..28）；预览 30px 再收小一点
        public static int GlassMaterial = 1;
        public static bool ShowClock = true;                    // 时间/农历组件开关
        public static bool ShowWeather = true;                  // 天气组件开关
        public static bool MusicEnabled = true;                 // 格格音乐开关
        public static int MusicVolume = 70;                     // 播放器音量 0..100
        public static int MusicPlayMode = 0;                    // 播放模式：0 顺序播放 / 1 随机播放 / 2 单曲循环
        public static bool EventsEnabled = true;                // 待办提醒开关
        public static bool GameDnd = true;                      // 游戏 / 全屏时免打扰：隐藏灵动岛与挂件，暂停气泡、提示音与待办提醒
        public static bool WeatherEnabled = true;               // 格格天气开关
        public static bool IntranetMode = false;                // 网络模式：false 外网模式 / true 内网模式（停用天气、外部消息提醒、检查更新）
        public static bool RailNotes = false;                   // 传书侧栏钉选：便签
        public static bool RailSearch = false;                  // 传书侧栏钉选：搜索
        public static bool FirstRunWidgets = false;             // 首装是否已自动显示右栏组件（仅一次）
        public static string WidgetSkin = "vermilion";          // 日历组件外观：vermilion/lilac/cloud/blue/sand/night/image
        public static string MusicSkin = "lilac";               // 音乐组件外观，默认浅紫
        public static string WidgetBg = "";                     // 组件自定义背景图
        public static bool WidgetGlass = true;                  // 组件液态玻璃底
        public static double CalSplit = 0.56;                   // 待办挂历：右侧详情/待办高度比例
        public static string HotkeyNew = "Ctrl+Alt+N";          // 新建方格热键（可自定义）
        public static string HotkeySearch = "Ctrl+Alt+S";       // 格格搜索热键（可自定义）
        public static bool DeskIconAutoAlign = true;            // 桌面图标自动对齐并避开方格（默认开）
        public static bool GridSlimMigrated = false;            // 方格瘦身（去背景图/边框/标题色）一次性迁移标记

        // ===== 格格传书（内网通信）=====
        public static bool CsEnabled = true;            // 偏好总开关，安装默认启用
        public static bool DmEnabled = true;            // 格格极磁模块开关，默认开启
        public static bool BoxEnabled = true;           // 格格宝盒模块开关，默认开启
        public static string CsNick = "";               // 昵称（空则用默认）
        public static string CsStatus = "online";      // online / away / busy / offline
        public static bool CsAutoAway = false;          // 当前「离开」是否由空闲自动切换（手动设置的离开为 false）
        public static string CsSign = "";               // 个性签名（最多 150 字，可换行）
        public static string CsIP = "";                 // 手动绑定 IP，空=自动取本机 IPv4
        public static string CsAvatar = "";             // 自定义头像路径（空=内置默认）
        public static string CsAvatarKey = "default";   // 内置头像键
        public static string CsAvatarGender = "male";   // 形象性别：male 男士 / female 女士
        public static string CsFigure = "";             // 已废弃：个人形象不再允许自定义图片（旧配置读入时清空）
        public static bool CsFigureSet = false;         // 是否明确设置过个人形象（未设置时男女轮播）
        public static string CsFigureOutfit = "";       // 季节穿搭：spring / summer / autumn / winter；空=默认跟随当前季节
        public static string CsCloseAction = "";        // 关闭传书主窗："" 每次询问 / tray 到托盘 / exit 退出应用
        public static bool CsAutoReceive = true;       // 自动接收文件
        public static string CsSavePath = "";           // 文件保存目录，空=程序目录\接收文件
        public static string CsArchive = "none";        // 接收文件归档：none / sender / date / both（发送人\日期）
        public static string CsSkin = "default";       // 内置皮肤键（经典 / 五行 / 纯色 / custom 自选）
        public static string CsSkinCustom = "";        // 自选纯色皮肤的基准色（"r,g,b"）
        public static string CsEmotePack = "default";   // 表情包包键
        public static bool CsNotify = true;            // 收到消息桌面通知
        public static bool CsSound = false;            // 消息提示音
        public static string CsSoundKey = "chime";     // 提示音：chime / drop / pop
        public static bool CsAvatarFlash = true;       // 收到消息头像闪动
        public static bool CsShakeFx = true;           // 抖一动窗口动效
        public static bool CsGroupAutoInvite = true;   // 新建群自动邀请在线好友
        public static bool CsReadReceipt = false;      // 允许好友查看消息已读状态（默认关闭，保护隐私）
        // —— 借鉴内网通、按传书特点新增 ——
        public static string CsArriveMode = "flash";   // 消息到达（会话窗未开时）：popup 自动弹出 | flash 任务栏闪烁 | silent 仅计未读
        public static string CsGroupSound = "mention"; // 群消息提示音：mention 仅@我 | all 每条都响 | off 关闭
        public static string CsFilePolicy = "";        // 接收文件："" 沿用旧 CsAutoReceive | auto 免确认 | confirm 需确认 | refuse 拒收
        public static bool CsAutoRefresh = true;       // 定时自动重扫在线好友
        public static int CsRefreshMin = 5;            // 自动重扫间隔（分钟）
        public static string CsHotkeyToggle = "Ctrl+Alt+I"; // 传书主窗显隐全局热键
        public static bool CsOnboarded = false;      // 新手引导是否已完成/跳过（仅首次打开传书弹一次）
        public static bool IslandEnabled = true;     // 灵动岛：常驻主入口（不可关闭；字段仅保留兼容旧配置，加载时强制为 true）
        public static string IslandPalette = "obsidian"; // 8 套双色胶囊配色：obsidian(默认)/pearl/sakura/mint/sky/amber/violet/cocoa
        public static string IslandAnchor = "tc";      // 停靠锚点：tc 顶部居中 / tl 顶部左 / tr 顶部右 / bc 底部居中
        public static int IslandScale = 100;           // 大小：80 / 100 / 140
        public static bool IslandPinned = false;       // 保持展开（图钉）
        public static string IslandBadgeMode = "num";  // 消息角标样式：num 数字（1–9，>9 显 9+） / dot 圆点
        public static string IslandMsgSources = "todo,wechat,ding,feishu,qq,wecom,chuanshu"; // 消息来源（顺序即优先级）
        public static string IslandTagRows = "";       // 每个标签的排数记忆："g:研发=2;desk=1"
        public static string IslandTagIcons = "";      // 标签图标覆盖："desk=doc;g:研发工具=code"
        public static string IslandActiveTag = "desk"; // 当前激活标签："desk" 或 "g:"+方格名
        public static int CsTcpPort = 0;               // 0=默认 2425
        public static int CsUdpPort = 0;                // 0=默认 2426
        public static int CliTcpPort = 0;               // 命令行临时端口覆盖（不落盘）
        public static int CliUdpPort = 0;
        public static string CsSubnet = "";            // 网段限制，空=不限
        public static string CsCustomStatus = "";      // 自定义状态短语
        public static string CsCustomPhrases = "我在开会;我在忙;请稍等"; // 快捷短语默认值（分号分隔）

        // ===== 借鉴飞秋的高级配置 / 与飞秋、内网通互通（IPMsg 协议）=====
        public static bool CsCompatEnabled = true;        // 兼容飞秋 / 内网通（UDP 2425）
        public static int CsCompatPort = 2425;            // 兼容端口（飞秋默认 2425）
        public static string CsBroadcastMode = "directed";// 好友广播模式：directed 定向 | broadcast 广播
        public static string CsGroupCast = "226.81.9.8";  // 群聊组播地址
        public static bool CsMacEncrypt = false;          // 广播包中加密本机 MAC（避免暴露真实 MAC）
        public static bool CsResumeEnabled = true;        // 文件断点续传
        public static int CsResumeKB = 1024;              // 文件大于该 KB 时才启用断点续传
        public static int CsSendBuf = 65536;              // 发送文件缓冲区（字节）
        public static int CsRecvBuf = 65536;              // 接收文件缓冲区（字节）
        public static int CsImageSeg = 512;               // UDP 发送图片分段大小（字节）
        public static int CsImageRetry = 10;              // UDP 图片发送重试次数
        public static int CsSpeedLimit = 0;               // 发送文件网速限制 0-10000，0=不限，值越大越慢
        public static bool CsShareInfo = false;           // 向好友共享以下个人资料
        public static string CsOfficeTel = "";            // 办公电话
        public static string CsHomeTel = "";              // 住宅电话
        public static string CsMobile = "";               // 手机
        public static string CsEmail = "";                // 邮箱
        public static string CsAddress = "";              // 地址
        public static string CsOther = "";                // 其他（如 QQ）
        public static bool CsShowIpInList = true;         // 主界面好友列表显示 IP
        public static bool CsHideHostOnRemark = true;     // 有备注名称时不显示主机名
        public static bool CsSaveChatSize = true;         // 保存聊天对话框大小
        public static bool CsDragDirectSend = false;      // 拖拽文件发送时无需点发送，直接发送
        public static bool CsChatInfoShow = true;         // 聊天窗右侧资料栏是否展开（可点细条收起）
        public static int CsChatInputH = 0;               // 聊天窗输入区高度（0=默认），拖动分隔条可调
        public static int CsMainListW = 0;                // 主窗左侧会话列表宽度（0=默认 296），拖动分隔条可调
        public static int CsHideWindowMs = 200;           // 截图时隐藏当前窗口等待时间（毫秒）
        public static int CsTipSeconds = 4;               // 信息提示停留时间（秒）
        public static bool CsOnlineNotify = false;        // 上线 / 下线通知提示
        public static string CsSegmentRanges = "";        // 多网段好友 IP 段：从-到;从-到
        public static int CsSegBatchIps = 255;            // 每次发送的 IP 数
        public static int CsSegInterval = 3;              // 每次发送间隔（秒）

        public static List<string> ScopeFavPaths = new List<string>();  // 搜索范围收藏目录

        // ===== 格格坞等级（按登录天数）=====
        public static string LevelFirst = "";          // 首次使用日期 yyyy-MM-dd（只读镜像）
        public static string LevelLast = "";           // 最近使用日期（只读镜像）
        // 实际使用天数的只读镜像：唯一权威来源是 LevelVault 的签名账本。
        // 赋值只供界面截图 / 布局探针在进程内伪造，绝不落盘、绝不进入导出包。
        public static int LevelDays
        {
            get { return LevelVault.Days; }
            set { LevelVault.OverrideForTest(value); }
        }
        public static int BadgeWorn = -1;              // 佩戴的徽章等级索引；-1=默认佩戴已获得的最高等级
        public static bool LogoBadge = false;          // 用佩戴的徽章作软件 logo；默认关闭

        // ===== 底部天气（缓存最近一次成功结果）=====
        public static string WeatherCity = "";
        public static string WeatherCityManual = "";   // 手动指定城市，空=按 IP 自动定位
        public static string WeatherText = "";
        public static string WeatherTemp = "";
        public static string WeatherGlyph = "";
        public static long WeatherStamp = 0;
        public static string WeatherHourly = "";   // 逐时缓存：yyyy-MM-ddTHH:mm,temp,code,precip;...
        public static string WeatherDaily = "";    // 7 天缓存：yyyy-MM-dd,code,lo,hi;...
        public static string WeatherUv = "";       // 当前紫外线指数（空=未知）
        public static string WeatherUvMax = "";    // 今日最高紫外线指数
        public static string WeatherAqi = "";      // 空气质量 US AQI
        public static string WeatherPm25 = "";     // PM2.5（μg/m³）

        public static void Init()
        {
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            Root = Path.Combine(local, "GeGeWu");
            DataRoot = Path.Combine(Root, "data");
            CfgFile = Path.Combine(DataRoot, "grids.ini");
            SetFile = Path.Combine(DataRoot, "settings.ini");
            LogFile = Path.Combine(Root, "app.log");
            Directory.CreateDirectory(DataRoot);
        }

        // 程序安装目录（默认 D:\GeGeWu）与用户数据目录（固定在用户目录，升级/重装不丢）
        public static string InstallDir
        {
            get
            {
                try { return Path.GetDirectoryName(Application.ExecutablePath); }
                catch { return AppDomain.CurrentDomain.BaseDirectory; }
            }
        }

        public static string InstallFile(string name)
        {
            try
            {
                string p = Path.Combine(InstallDir, name);
                if (File.Exists(p)) return p;
            }
            catch { }
            return Path.Combine(Root, name);
        }

        // 命令行端口覆盖（在 LoadSettings 之后调用，避免被配置文件的 0 覆盖）
        public static void ApplyCliPortOverrides()
        {
            foreach (string a in Environment.GetCommandLineArgs())
            {
                if (a.StartsWith("--cs-tcp=")) { int pv; if (int.TryParse(a.Substring(a.IndexOf('=') + 1), out pv) && pv > 0 && pv <= 65535) CliTcpPort = pv; }
                else if (a.StartsWith("--cs-udp=")) { int pv; if (int.TryParse(a.Substring(a.IndexOf('=') + 1), out pv) && pv > 0 && pv <= 65535) CliUdpPort = pv; }
            }
        }

        public static void LoadSettings()
        {
            Transparency = 95;
            ShowWallWidget = true;
            WallMenuHidden = "";
            bool savedWallWidget = true;
            bool sawWallWidgetDefaultOn = false;
            bool sawMsgSourcesRev = false;
            try
            {
                if (!File.Exists(SetFile)) return;
                foreach (string raw in File.ReadAllLines(SetFile, Encoding.UTF8))
                {
                    string[] p = raw.Split(new char[] { '=' }, 2);
                    if (p.Length != 2) continue;
                    string k = p[0].Trim();
                    if (k == "transparency")
                    {
                        int v;
                        if (int.TryParse(p[1].Trim(), out v)) Transparency = Math.Max(0, Math.Min(100, v));
                    }
                    else if (k == "opacity")   // 兼容上一版：opacity 是「不透明度」，换算成透明度
                    {
                        int v;
                        if (int.TryParse(p[1].Trim(), out v)) Transparency = Math.Max(0, Math.Min(100, 100 - v));
                    }
                    else if (k == "lang")
                    {
                        string lv = p[1].Trim().ToLowerInvariant();
                        if (lv == "en") Lang = "en"; else Lang = "zh";
                    }
                    // 主题三态：此前 Saved 却从不读取，导致用户选的深色/浅色重启后丢失
                    else if (k == "theme") { string v = p[1].Trim().ToLowerInvariant(); ThemeName = (v == "dark" || v == "light") ? v : "auto"; }
                    else if (k == "updateUrl") { string uv = p[1].Trim(); UpdateUrl = uv.Length > 0 ? uv : DefaultUpdateUrl; }
                    else if (k == "autoUpdate") AutoUpdate = p[1].Trim() != "0";
                    else if (k == "rememberWindowPos") RememberWindowPos = p[1].Trim() != "0";
                    else if (k == "chatWinX") { int v; if (int.TryParse(p[1].Trim(), out v)) ChatWinX = v; }
                    else if (k == "chatWinY") { int v; if (int.TryParse(p[1].Trim(), out v)) ChatWinY = v; }
                    else if (k == "chatWinW") { int v; if (int.TryParse(p[1].Trim(), out v)) ChatWinW = v; }
                    else if (k == "chatWinH") { int v; if (int.TryParse(p[1].Trim(), out v)) ChatWinH = v; }
                    else if (k == "cardRadius") { int v; if (int.TryParse(p[1].Trim(), out v)) CardRadius = Math.Max(4, Math.Min(28, v)); }
                    else if (k == "cardShadow") CardShadow = p[1].Trim() != "0";
                    else if (k == "glass") Glass = p[1].Trim() != "0";
                    else if (k == "glassRadius") { int v; if (int.TryParse(p[1].Trim(), out v)) GlassRadius = Math.Max(8, Math.Min(28, v)); }
                    else if (k == "glassMaterial") { int v; if (int.TryParse(p[1].Trim(), out v)) GlassMaterial = Math.Max(0, Math.Min(1, v)); }
                    else if (k == "gridSlimMigrated") GridSlimMigrated = p[1].Trim() == "1";
                    else if (k == "showClock") ShowClock = p[1].Trim() != "0";
                    else if (k == "showWeather") ShowWeather = p[1].Trim() != "0";
                    else if (k == "musicEnabled") MusicEnabled = p[1].Trim() != "0";
                    else if (k == "musicVolume") { int mv; if (int.TryParse(p[1].Trim(), out mv)) MusicVolume = Math.Max(0, Math.Min(100, mv)); }
                    else if (k == "musicPlayMode") { int mm; if (int.TryParse(p[1].Trim(), out mm)) MusicPlayMode = ((mm % 3) + 3) % 3; }
                    else if (k == "eventsEnabled") EventsEnabled = p[1].Trim() != "0";
                    else if (k == "gameDnd") GameDnd = p[1].Trim() != "0";
                    else if (k == "weatherEnabled") WeatherEnabled = p[1].Trim() != "0";
                    else if (k == "intranetMode") IntranetMode = p[1].Trim() == "1";
                    else if (k == "railNotes") RailNotes = p[1].Trim() == "1";
                    else if (k == "railSearch") RailSearch = p[1].Trim() == "1";
                    else if (k == "firstRunWidgets") FirstRunWidgets = p[1].Trim() == "1";
                    else if (k == "widgetSkin") WidgetSkin = p[1].Trim();
                    else if (k == "musicSkin") MusicSkin = p[1].Trim();
                    else if (k == "widgetBg") WidgetBg = p[1].Trim();
                    else if (k == "widgetGlass") WidgetGlass = p[1].Trim() != "0";
                    else if (k == "calSplit") { double cv; if (double.TryParse(p[1].Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out cv)) CalSplit = Math.Max(0.30, Math.Min(0.80, cv)); }
                    else if (k == "hotkeyNew") HotkeyNew = p[1].Trim();
                    else if (k == "hotkeySearch") HotkeySearch = p[1].Trim();
                    else if (k == "deskIconAlign") DeskIconAutoAlign = p[1].Trim() != "0";
                    else if (k == "borderStyle") { string v = p[1].Trim().ToLowerInvariant(); if (v == "dash" || v == "pattern" || v == "solid") BorderStyle = v; }
                    else if (k == "borderWidth") { int v; if (int.TryParse(p[1].Trim(), out v)) BorderWidth = Math.Max(1, Math.Min(10, v)); }
                    else if (k == "borderColor") BorderColor = p[1].Trim();
                    else if (k == "gridTitleColor") GridTitleColor = p[1].Trim();
                    else if (k == "skin") { string v = p[1].Trim().ToLowerInvariant(); if (v == "none" || v == "image" || v == "custom") Skin = v; else if (v == "animal" || v == "bubble") Skin = (v == "animal") ? "image" : "none"; }
                    else if (k == "customSkin") CustomSkin = p[1].Trim();
                    else if (k == "customFill") { string v = p[1].Trim().ToLowerInvariant(); if (v == "stretch") CustomFill = "stretch"; else CustomFill = "tile"; }
                                        else if (k == "skinKey")
                    {
                        string v = p[1].Trim().ToLowerInvariant();
                        if (Array.IndexOf(DesktopGrids.Skin.BuiltinKeys, v) >= 0) SkinKey = v;
                        else
                        {
                            // 旧版四张国风与弹窗背景重复，已下线；旧配置平滑映射到同序号星座，不突然退回生肖
                            int gi = Array.IndexOf(DesktopGrids.Skin.GuofengKeys, v);
                            if (gi >= 0) SkinKey = DesktopGrids.Skin.ConstellationKeys[gi];
                        }
                    }
                    else if (k == "animal") { string v = p[1].Trim().ToLowerInvariant(); if (Array.IndexOf(DesktopGrids.Skin.AnimalKeys, v) >= 0) { Animal = v; if (string.IsNullOrEmpty(SkinKey)) SkinKey = v; } }
                    else if (k == "wallWidget") savedWallWidget = p[1].Trim() != "0";
                    else if (k == "wallWidgetDefaultOn") sawWallWidgetDefaultOn = p[1].Trim() == "1";
                    else if (k == "wallMenuHidden") WallMenuHidden = p[1].Trim();
                    else if (k == "widgetX") { int v; if (int.TryParse(p[1].Trim(), out v)) WidgetX = v; }
                    else if (k == "widgetY") { int v; if (int.TryParse(p[1].Trim(), out v)) WidgetY = v; }
                    else if (k == "widgetIcon") WidgetIcon = p[1].Trim();
                    else if (k == "snapMs") { int v; if (int.TryParse(p[1].Trim(), out v)) SnapMs = Math.Max(10, Math.Min(100, v)); }
                    else if (k == "searchView") { string v = p[1].Trim().ToLowerInvariant(); SearchView = v == "icon" ? "icon" : "list"; }
                    else if (k == "widgetStyle") { string v = p[1].Trim().ToLowerInvariant(); if (v == "pvz") v = "game"; WidgetStyle = (v == "cartoon" || v == "guoman" || v == "film" || v == "game") ? v : "guofeng"; }
                    else if (k == "remindActivity") RemindActivity = p[1].Trim() != "0";
                    else if (k == "remindActivityMin") { int v; if (int.TryParse(p[1].Trim(), out v)) RemindActivityMin = Math.Max(1, Math.Min(480, v)); }
                    else if (k == "remindWater") RemindWater = p[1].Trim() != "0";
                    else if (k == "remindWaterMin") { int v; if (int.TryParse(p[1].Trim(), out v)) RemindWaterMin = Math.Max(1, Math.Min(480, v)); }
                    else if (k == "remindWaterCups") { int v; if (int.TryParse(p[1].Trim(), out v)) RemindWaterCups = Math.Max(0, Math.Min(99, v)); }
                    else if (k == "remindWaterDay") RemindWaterDay = p[1].Trim();
                    else if (k == "desktopShortcut") DesktopShortcut = p[1].Trim() == "1";
                    else if (k == "csEnabled") CsEnabled = p[1].Trim() != "0";
                    else if (k == "dmEnabled") DmEnabled = p[1].Trim() == "1";
                    else if (k == "boxEnabled") BoxEnabled = p[1].Trim() != "0";
                    else if (k == "csNick") CsNick = CsUi.ClipNick(p[1].Trim());
                    else if (k == "csStatus") CsStatus = p[1].Trim();
                    else if (k == "csAutoAway") CsAutoAway = p[1].Trim() == "1";
                    else if (k == "csSign") { CsSign = DecText(p[1].Trim()); if (CsSign.Length > 150) CsSign = CsSign.Substring(0, 150); }
                    else if (k == "csIP") CsIP = p[1].Trim();
                    else if (k == "csAvatar") CsAvatar = p[1].Trim();
                    else if (k == "csAvatarKey") CsAvatarKey = p[1].Trim();
                    else if (k == "csAvatarGender") CsAvatarGender = p[1].Trim();
                    else if (k == "csFigure") CsFigure = "";   // 旧版自定义形象路径不再使用
                    else if (k == "csFigureSet") CsFigureSet = p[1].Trim() != "0";
                    else if (k == "csFigureOutfit")
                    {
                        string fo = p[1].Trim();
                        CsFigureOutfit = (fo == "spring" || fo == "summer" || fo == "autumn" || fo == "winter") ? fo : "";
                    }
                    else if (k == "csCloseAction") CsCloseAction = p[1].Trim();
                    else if (k == "csAutoReceive") CsAutoReceive = p[1].Trim() != "0";
                    else if (k == "csSavePath") CsSavePath = p[1].Trim();
                    else if (k == "csArchive") CsArchive = p[1].Trim();
                    else if (k == "csSkin") CsSkin = p[1].Trim();
                    else if (k == "csSkinCustom") CsSkinCustom = p[1].Trim();
                    else if (k == "csEmotePack") CsEmotePack = p[1].Trim();
                    else if (k == "csNotify") CsNotify = p[1].Trim() != "0";
                    else if (k == "csSound") CsSound = p[1].Trim() != "0";
                    else if (k == "csSoundKey") CsSoundKey = p[1].Trim();
                    else if (k == "csArriveMode") CsArriveMode = p[1].Trim();
                    else if (k == "csGroupSound") CsGroupSound = p[1].Trim();
                    else if (k == "csFilePolicy") CsFilePolicy = p[1].Trim();
                    else if (k == "csAutoRefresh") CsAutoRefresh = p[1].Trim() != "0";
                    else if (k == "csRefreshMin") { int rm; if (int.TryParse(p[1].Trim(), out rm) && rm >= 1 && rm <= 120) CsRefreshMin = rm; }
                    else if (k == "csHotkeyToggle") CsHotkeyToggle = p[1].Trim();
                    else if (k == "csOnboarded") CsOnboarded = p[1].Trim() != "0";
                    else if (k == "islandEnabled") IslandEnabled = true;   // 旧配置里关闭过灵动岛也强制恢复常驻
                    else if (k == "islandPalette")
                    {
                        string pv = p[1].Trim();
                        if (global::IslandPalette.IsValid(pv)) IslandPalette = pv;   // 旧值 smoked 等自动失效，回落默认 obsidian
                    }
                    else if (k == "islandAnchor") { string a = p[1].Trim(); if (a == "tc" || a == "tl" || a == "tr" || a == "bc") IslandAnchor = a; }
                    else if (k == "islandScale") { int sv; if (int.TryParse(p[1].Trim(), out sv) && (sv == 80 || sv == 100 || sv == 140)) IslandScale = sv; }
                    else if (k == "islandPinned") IslandPinned = p[1].Trim() == "1";
                    else if (k == "islandBadgeMode") { string bv = p[1].Trim(); if (bv == "dot" || bv == "num") IslandBadgeMode = bv; }
                    else if (k == "islandMsgSources") IslandMsgSources = p[1].Trim();
                    else if (k == "islandMsgSourcesRev") sawMsgSourcesRev = p[1].Trim() == "1";
                    else if (k == "islandTagRows") IslandTagRows = p[1].Trim();
                    else if (k == "islandTagIcons") IslandTagIcons = p[1].Trim();
                    else if (k == "islandActiveTag") IslandActiveTag = p[1].Trim();
                    // islandPages / islandStrip 为旧版三页与常驻栏配置，已废弃不再读取
                    else if (k == "csAvatarFlash") CsAvatarFlash = p[1].Trim() != "0";
                    else if (k == "csShakeFx") CsShakeFx = p[1].Trim() != "0";
                    else if (k == "csGroupAutoInvite") CsGroupAutoInvite = p[1].Trim() != "0";
                    else if (k == "csReadReceipt") CsReadReceipt = p[1].Trim() != "0";
                    else if (k == "csTcpPort") { int pv; if (int.TryParse(p[1].Trim(), out pv)) CsTcpPort = pv; }
                    else if (k == "csUdpPort") { int pv; if (int.TryParse(p[1].Trim(), out pv)) CsUdpPort = pv; }
                    else if (k == "csSubnet") CsSubnet = p[1].Trim();
                    else if (k == "csCustomStatus") CsCustomStatus = p[1].Trim();
                    else if (k == "csCustomPhrases") CsCustomPhrases = p[1].Trim();
                    else if (k == "csCompatEnabled") CsCompatEnabled = p[1].Trim() != "0";
                    else if (k == "csCompatPort") { int pv; if (int.TryParse(p[1].Trim(), out pv) && pv > 0 && pv <= 65535) CsCompatPort = pv; }
                    else if (k == "csBroadcastMode") CsBroadcastMode = p[1].Trim() == "broadcast" ? "broadcast" : "directed";
                    else if (k == "csGroupCast") CsGroupCast = p[1].Trim();
                    else if (k == "csMacEncrypt") CsMacEncrypt = p[1].Trim() != "0";
                    else if (k == "csResumeEnabled") CsResumeEnabled = p[1].Trim() != "0";
                    else if (k == "csResumeKB") { int pv; if (int.TryParse(p[1].Trim(), out pv)) CsResumeKB = Math.Max(0, Math.Min(1024000, pv)); }
                    else if (k == "csSendBuf") { int pv; if (int.TryParse(p[1].Trim(), out pv)) CsSendBuf = Math.Max(1024, Math.Min(1048576, pv)); }
                    else if (k == "csRecvBuf") { int pv; if (int.TryParse(p[1].Trim(), out pv)) CsRecvBuf = Math.Max(1024, Math.Min(1048576, pv)); }
                    else if (k == "csImageSeg") { int pv; if (int.TryParse(p[1].Trim(), out pv)) CsImageSeg = Math.Max(64, Math.Min(8192, pv)); }
                    else if (k == "csImageRetry") { int pv; if (int.TryParse(p[1].Trim(), out pv)) CsImageRetry = Math.Max(0, Math.Min(100, pv)); }
                    else if (k == "csSpeedLimit") { int pv; if (int.TryParse(p[1].Trim(), out pv)) CsSpeedLimit = Math.Max(0, Math.Min(10000, pv)); }
                    else if (k == "csShareInfo") CsShareInfo = p[1].Trim() != "0";
                    else if (k == "csOfficeTel") CsOfficeTel = p[1].Trim();
                    else if (k == "csHomeTel") CsHomeTel = p[1].Trim();
                    else if (k == "csMobile") CsMobile = p[1].Trim();
                    else if (k == "csEmail") CsEmail = p[1].Trim();
                    else if (k == "csAddress") CsAddress = p[1].Trim();
                    else if (k == "csOther") CsOther = p[1].Trim();
                    else if (k == "csShowIpInList") CsShowIpInList = p[1].Trim() != "0";
                    else if (k == "csHideHostOnRemark") CsHideHostOnRemark = p[1].Trim() != "0";
                    else if (k == "csSaveChatSize") CsSaveChatSize = p[1].Trim() != "0";
                    else if (k == "csDragDirectSend") CsDragDirectSend = p[1].Trim() != "0";
                    else if (k == "csChatInfoShow") CsChatInfoShow = p[1].Trim() != "0";
                    else if (k == "csChatInputH") { int pv; if (int.TryParse(p[1].Trim(), out pv)) CsChatInputH = Math.Max(0, Math.Min(2000, pv)); }
                    else if (k == "csMainListW") { int pv; if (int.TryParse(p[1].Trim(), out pv)) CsMainListW = Math.Max(0, Math.Min(3000, pv)); }
                    else if (k == "csHideWindowMs") { int pv; if (int.TryParse(p[1].Trim(), out pv)) CsHideWindowMs = Math.Max(0, Math.Min(5000, pv)); }
                    else if (k == "csTipSeconds") { int pv; if (int.TryParse(p[1].Trim(), out pv)) CsTipSeconds = Math.Max(1, Math.Min(60, pv)); }
                    else if (k == "csOnlineNotify") CsOnlineNotify = p[1].Trim() != "0";
                    else if (k == "csSegmentRanges") CsSegmentRanges = p[1].Trim();
                    else if (k == "csSegBatchIps") { int pv; if (int.TryParse(p[1].Trim(), out pv)) CsSegBatchIps = Math.Max(1, Math.Min(65535, pv)); }
                    else if (k == "csSegInterval") { int pv; if (int.TryParse(p[1].Trim(), out pv)) CsSegInterval = Math.Max(1, Math.Min(60, pv)); }
                    else if (k == "scopeFavPaths") { ScopeFavPaths.Clear(); foreach (string sv in p[1].Split(';')) { string v = sv.Trim(); if (v.Length > 0 && !ScopeFavPaths.Exists(delegate(string x) { return string.Equals(x, v, StringComparison.OrdinalIgnoreCase); })) ScopeFavPaths.Add(v); } }
                    else if (k == "levelFirst") LevelFirst = p[1].Trim();
                    else if (k == "levelLast") LevelLast = p[1].Trim();
                    // levelDays 只是展示镜像，故意不读取：改这一个字段不会影响等级
                    else if (k == "badgeWorn") { int bv; if (int.TryParse(p[1].Trim(), out bv)) BadgeWorn = (bv < -1 || bv >= 22) ? -1 : bv; }
                    else if (k == "logoBadge") LogoBadge = p[1].Trim() == "1";
                    else if (k == "weatherCity") WeatherCity = p[1].Trim();
                    else if (k == "weatherCityManual") WeatherCityManual = p[1].Trim();
                    else if (k == "weatherText") WeatherText = p[1].Trim();
                    else if (k == "weatherTemp") WeatherTemp = p[1].Trim();
                    else if (k == "weatherGlyph") WeatherGlyph = p[1].Trim();
                    else if (k == "weatherStamp") { long pv; if (long.TryParse(p[1].Trim(), out pv)) WeatherStamp = pv; }
                    else if (k == "weatherHourly") WeatherHourly = p[1].Trim();
                    else if (k == "weatherDaily") WeatherDaily = p[1].Trim();
                    else if (k == "weatherUv") WeatherUv = p[1].Trim();
                    else if (k == "weatherUvMax") WeatherUvMax = p[1].Trim();
                    else if (k == "weatherAqi") WeatherAqi = p[1].Trim();
                    else if (k == "weatherPm25") WeatherPm25 = p[1].Trim();
                }
            }
            catch { }
            if (!global::IslandPalette.IsValid(IslandPalette)) IslandPalette = "obsidian";
            IslandEnabled = true;   // 灵动岛为常驻主入口，旧配置 islandEnabled=0 一律忽略
            // 壁纸挂件恢复默认显示：旧配置没有新迁移标记时先恢复为显示一次，之后保留用户的手动开关选择
            ShowWallWidget = sawWallWidgetDefaultOn ? savedWallWidget : true;
            // 旧配置的该键为空串时补上默认快捷短语
            if (CsAutoAway && CsStatus != "away") CsAutoAway = false;
            if (string.IsNullOrEmpty(CsCustomPhrases)) CsCustomPhrases = "我在开会;我在忙;请稍等";
            // 老版本配置不含企业微信：首次升级时自动补进来源列表（之后尊重用户手动取消）
            if (!sawMsgSourcesRev && !ConfiguredMsgSource(IslandMsgSources, "wecom"))
            {
                List<string> srcList = new List<string>();
                foreach (string sx in (IslandMsgSources ?? "").Split(','))
                {
                    string st = sx.Trim();
                    if (st.Length > 0 && st != "wecom") srcList.Add(st);
                }
                int csPos = srcList.IndexOf("chuanshu");
                if (csPos >= 0) srcList.Insert(csPos, "wecom"); else srcList.Add("wecom");
                IslandMsgSources = string.Join(",", srcList.ToArray());
            }
            if (AppData.Lang == "en" && CsCustomPhrases == "我在开会;我在忙;请稍等") CsCustomPhrases = "In a meeting;Busy;Please wait";
        }

        static bool ConfiguredMsgSource(string list, string key)
        {
            foreach (string x in (list ?? "").Split(',')) if (x.Trim() == key) return true;
            return false;
        }

        public static void SaveSettings()
        {
            try { File.WriteAllText(SetFile,
                "transparency=" + Transparency + Environment.NewLine +
                "theme=" + ThemeName + Environment.NewLine +
                "lang=" + Lang + Environment.NewLine +
                "theme=" + ThemeName + Environment.NewLine +
                "updateUrl=" + UpdateUrl + Environment.NewLine +
                "autoUpdate=" + (AutoUpdate ? "1" : "0") + Environment.NewLine +
                "rememberWindowPos=" + (RememberWindowPos ? "1" : "0") + Environment.NewLine +
                "chatWinX=" + ChatWinX + Environment.NewLine +
                "chatWinY=" + ChatWinY + Environment.NewLine +
                "chatWinW=" + ChatWinW + Environment.NewLine +
                "chatWinH=" + ChatWinH + Environment.NewLine +
                "cardRadius=" + CardRadius + Environment.NewLine +
                "cardShadow=" + (CardShadow ? "1" : "0") + Environment.NewLine +
                "glass=" + (Glass ? "1" : "0") + Environment.NewLine +
                "glassRadius=" + GlassRadius + Environment.NewLine +
                "glassMaterial=" + GlassMaterial + Environment.NewLine +
                "gridSlimMigrated=" + (GridSlimMigrated ? "1" : "0") + Environment.NewLine +
                "showClock=" + (ShowClock ? "1" : "0") + Environment.NewLine +
                "showWeather=" + (ShowWeather ? "1" : "0") + Environment.NewLine +
                "musicEnabled=" + (MusicEnabled ? "1" : "0") + Environment.NewLine +
                "musicVolume=" + MusicVolume + Environment.NewLine +
                "musicPlayMode=" + MusicPlayMode + Environment.NewLine +
                "eventsEnabled=" + (EventsEnabled ? "1" : "0") + Environment.NewLine +
                "gameDnd=" + (GameDnd ? "1" : "0") + Environment.NewLine +
                "weatherEnabled=" + (WeatherEnabled ? "1" : "0") + Environment.NewLine +
                "intranetMode=" + (IntranetMode ? "1" : "0") + Environment.NewLine +
                "railNotes=" + (RailNotes ? "1" : "0") + Environment.NewLine +
                "railSearch=" + (RailSearch ? "1" : "0") + Environment.NewLine +
                "firstRunWidgets=" + (FirstRunWidgets ? "1" : "0") + Environment.NewLine +
                "widgetSkin=" + WidgetSkin + Environment.NewLine +
                "musicSkin=" + MusicSkin + Environment.NewLine +
                "widgetBg=" + WidgetBg + Environment.NewLine +
                "widgetGlass=" + (WidgetGlass ? "1" : "0") + Environment.NewLine +
                "calSplit=" + CalSplit.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + Environment.NewLine +
                "hotkeyNew=" + HotkeyNew + Environment.NewLine +
                "hotkeySearch=" + HotkeySearch + Environment.NewLine +
                "deskIconAlign=" + (DeskIconAutoAlign ? "1" : "0") + Environment.NewLine +
                "borderStyle=" + BorderStyle + Environment.NewLine +
                "borderWidth=" + BorderWidth + Environment.NewLine +
                "borderColor=" + BorderColor + Environment.NewLine +
                "gridTitleColor=" + GridTitleColor + Environment.NewLine +
                "skin=" + Skin + Environment.NewLine +
                "skinKey=" + SkinKey + Environment.NewLine +
                "customSkin=" + CustomSkin + Environment.NewLine +
                "customFill=" + CustomFill + Environment.NewLine +
                                "animal=" + Animal + Environment.NewLine +
                "wallWidget=" + (ShowWallWidget ? "1" : "0") + Environment.NewLine +
                "wallWidgetDefaultOn=1" + Environment.NewLine +
                "wallMenuHidden=" + WallMenuHidden + Environment.NewLine +
                "widgetX=" + WidgetX + Environment.NewLine +
                "widgetY=" + WidgetY + Environment.NewLine +
                "widgetIcon=" + WidgetIcon + Environment.NewLine +
                "snapMs=" + SnapMs + Environment.NewLine +
                "searchView=" + SearchView + Environment.NewLine +
                "widgetStyle=" + WidgetStyle + Environment.NewLine +
                "remindActivity=" + (RemindActivity ? "1" : "0") + Environment.NewLine +
                "remindActivityMin=" + RemindActivityMin + Environment.NewLine +
                "remindWater=" + (RemindWater ? "1" : "0") + Environment.NewLine +
                "remindWaterMin=" + RemindWaterMin + Environment.NewLine +
                "remindWaterCups=" + RemindWaterCups + Environment.NewLine +
                "remindWaterDay=" + RemindWaterDay + Environment.NewLine +
                "desktopShortcut=" + (DesktopShortcut ? "1" : "0") + Environment.NewLine +
                "csEnabled=" + (CsEnabled ? "1" : "0") + Environment.NewLine +
                "dmEnabled=" + (DmEnabled ? "1" : "0") + Environment.NewLine +
                "boxEnabled=" + (BoxEnabled ? "1" : "0") + Environment.NewLine +
                "csNick=" + CsNick + Environment.NewLine +
                "csStatus=" + CsStatus + Environment.NewLine +
                "csAutoAway=" + (CsAutoAway ? "1" : "0") + Environment.NewLine +
                "csSign=" + EncText(CsSign) + Environment.NewLine +
                "csIP=" + CsIP + Environment.NewLine +
                "csAvatar=" + CsAvatar + Environment.NewLine +
                "csAvatarKey=" + CsAvatarKey + Environment.NewLine +
                "csAvatarGender=" + CsAvatarGender + Environment.NewLine +
                "csFigure=" + Environment.NewLine +
                "csFigureSet=" + (CsFigureSet ? "1" : "0") + Environment.NewLine +
                "csFigureOutfit=" + (CsFigureOutfit ?? "") + Environment.NewLine +
                "csCloseAction=" + CsCloseAction + Environment.NewLine +
                "csAutoReceive=" + (CsAutoReceive ? "1" : "0") + Environment.NewLine +
                "csSavePath=" + CsSavePath + Environment.NewLine +
                "csArchive=" + (CsArchive ?? "none") + Environment.NewLine +
                "csSkin=" + CsSkin + Environment.NewLine +
                "csSkinCustom=" + CsSkinCustom + Environment.NewLine +
                "csEmotePack=" + CsEmotePack + Environment.NewLine +
                "csNotify=" + (CsNotify ? "1" : "0") + Environment.NewLine +
                "csSound=" + (CsSound ? "1" : "0") + Environment.NewLine +
                "csSoundKey=" + CsSoundKey + Environment.NewLine +
                "csArriveMode=" + (CsArriveMode ?? "flash") + Environment.NewLine +
                "csGroupSound=" + (CsGroupSound ?? "mention") + Environment.NewLine +
                "csFilePolicy=" + (CsFilePolicy ?? "") + Environment.NewLine +
                "csAutoRefresh=" + (CsAutoRefresh ? "1" : "0") + Environment.NewLine +
                "csRefreshMin=" + CsRefreshMin + Environment.NewLine +
                "csHotkeyToggle=" + (CsHotkeyToggle ?? "Ctrl+Alt+I") + Environment.NewLine +
                "csOnboarded=" + (CsOnboarded ? "1" : "0") + Environment.NewLine +
                "islandEnabled=1" + Environment.NewLine +
                "islandPalette=" + IslandPalette + Environment.NewLine +
                "islandAnchor=" + IslandAnchor + Environment.NewLine +
                "islandScale=" + IslandScale + Environment.NewLine +
                "islandPinned=" + (IslandPinned ? "1" : "0") + Environment.NewLine +
                "islandBadgeMode=" + IslandBadgeMode + Environment.NewLine +
                "islandMsgSources=" + IslandMsgSources + Environment.NewLine +
                "islandMsgSourcesRev=1" + Environment.NewLine +
                "islandTagRows=" + IslandTagRows + Environment.NewLine +
                "islandTagIcons=" + IslandTagIcons + Environment.NewLine +
                "islandActiveTag=" + IslandActiveTag + Environment.NewLine +
                "csAvatarFlash=" + (CsAvatarFlash ? "1" : "0") + Environment.NewLine +
                "csShakeFx=" + (CsShakeFx ? "1" : "0") + Environment.NewLine +
                "csGroupAutoInvite=" + (CsGroupAutoInvite ? "1" : "0") + Environment.NewLine +
                "csReadReceipt=" + (CsReadReceipt ? "1" : "0") + Environment.NewLine +
                "csTcpPort=" + CsTcpPort + Environment.NewLine +
                "csUdpPort=" + CsUdpPort + Environment.NewLine +
                "csSubnet=" + CsSubnet + Environment.NewLine +
                "csCustomStatus=" + CsCustomStatus + Environment.NewLine +
                "csCustomPhrases=" + CsCustomPhrases.Replace('\n', ';').Replace('\r', ';') + Environment.NewLine +
                "csCompatEnabled=" + (CsCompatEnabled ? "1" : "0") + Environment.NewLine +
                "csCompatPort=" + CsCompatPort + Environment.NewLine +
                "csBroadcastMode=" + CsBroadcastMode + Environment.NewLine +
                "csGroupCast=" + CsGroupCast + Environment.NewLine +
                "csMacEncrypt=" + (CsMacEncrypt ? "1" : "0") + Environment.NewLine +
                "csResumeEnabled=" + (CsResumeEnabled ? "1" : "0") + Environment.NewLine +
                "csResumeKB=" + CsResumeKB + Environment.NewLine +
                "csSendBuf=" + CsSendBuf + Environment.NewLine +
                "csRecvBuf=" + CsRecvBuf + Environment.NewLine +
                "csImageSeg=" + CsImageSeg + Environment.NewLine +
                "csImageRetry=" + CsImageRetry + Environment.NewLine +
                "csSpeedLimit=" + CsSpeedLimit + Environment.NewLine +
                "csShareInfo=" + (CsShareInfo ? "1" : "0") + Environment.NewLine +
                "csOfficeTel=" + CsOfficeTel + Environment.NewLine +
                "csHomeTel=" + CsHomeTel + Environment.NewLine +
                "csMobile=" + CsMobile + Environment.NewLine +
                "csEmail=" + CsEmail + Environment.NewLine +
                "csAddress=" + CsAddress + Environment.NewLine +
                "csOther=" + CsOther + Environment.NewLine +
                "csShowIpInList=" + (CsShowIpInList ? "1" : "0") + Environment.NewLine +
                "csHideHostOnRemark=" + (CsHideHostOnRemark ? "1" : "0") + Environment.NewLine +
                "csSaveChatSize=" + (CsSaveChatSize ? "1" : "0") + Environment.NewLine +
                "csDragDirectSend=" + (CsDragDirectSend ? "1" : "0") + Environment.NewLine +
                "csChatInfoShow=" + (CsChatInfoShow ? "1" : "0") + Environment.NewLine +
                "csChatInputH=" + CsChatInputH + Environment.NewLine +
                "csMainListW=" + CsMainListW + Environment.NewLine +
                "csHideWindowMs=" + CsHideWindowMs + Environment.NewLine +
                "csTipSeconds=" + CsTipSeconds + Environment.NewLine +
                "csOnlineNotify=" + (CsOnlineNotify ? "1" : "0") + Environment.NewLine +
                "csSegmentRanges=" + CsSegmentRanges + Environment.NewLine +
                "csSegBatchIps=" + CsSegBatchIps + Environment.NewLine +
                "csSegInterval=" + CsSegInterval + Environment.NewLine +
                "scopeFavPaths=" + string.Join(";", ScopeFavPaths.ToArray()) + Environment.NewLine +
                "levelFirst=" + LevelFirst + Environment.NewLine +
                "levelLast=" + LevelLast + Environment.NewLine +
                "levelDays=" + LevelDays + Environment.NewLine +
                "badgeWorn=" + BadgeWorn + Environment.NewLine +
                "logoBadge=" + (LogoBadge ? "1" : "0") + Environment.NewLine +
                "weatherCity=" + WeatherCity + Environment.NewLine +
                "weatherCityManual=" + WeatherCityManual + Environment.NewLine +
                "weatherText=" + WeatherText + Environment.NewLine +
                "weatherTemp=" + WeatherTemp + Environment.NewLine +
                "weatherGlyph=" + WeatherGlyph + Environment.NewLine +
                "weatherStamp=" + WeatherStamp + Environment.NewLine +
                "weatherHourly=" + WeatherHourly + Environment.NewLine +
                "weatherDaily=" + WeatherDaily + Environment.NewLine +
                "weatherUv=" + WeatherUv + Environment.NewLine +
                "weatherUvMax=" + WeatherUvMax + Environment.NewLine +
                "weatherAqi=" + WeatherAqi + Environment.NewLine +
                "weatherPm25=" + WeatherPm25 + Environment.NewLine, Encoding.UTF8); }
            catch { }
        }

        // 每天首次启动记一天；天数由签名账本 LevelVault 维护，settings.ini 只是展示镜像
        public static void TouchLogin()
        {
            LevelVault.Init();
            LevelFirst = LevelVault.First;
            LevelLast = LevelVault.Last;
        }

        public static Color GridTitleColorValue()
        {
            return TitleColorByKey(GridTitleColor);
        }

        public static Color TitleColorByKey(string key)
        {
            switch (key)
            {
                case "red": return Color.FromArgb(232, 68, 59);
                case "yellow": return Color.FromArgb(232, 184, 58);
                case "green": return Color.FromArgb(63, 166, 90);
                case "cyan": return Color.FromArgb(55, 169, 184);
                case "blue": return Color.FromArgb(62, 127, 232);
                case "purple": return Color.FromArgb(138, 95, 214);
                case "black": return Color.FromArgb(30, 30, 34);
                case "white": return Color.FromArgb(245, 248, 252);
                case "orange":
                default: return Color.FromArgb(242, 122, 46);
            }
        }

        public static void CopyDir(string src, string dst)
        {
            Directory.CreateDirectory(dst);
            foreach (string f in Directory.GetFiles(src)) File.Copy(f, Path.Combine(dst, Path.GetFileName(f)), true);
            foreach (string d in Directory.GetDirectories(src)) CopyDir(d, Path.Combine(dst, Path.GetFileName(d)));
        }

        // 多行文本写 ini：Base64 保存，避免换行/等号破坏键值结构
        public static string EncText(string s)
        {
            return "b64:" + Convert.ToBase64String(Encoding.UTF8.GetBytes(s == null ? "" : s));
        }

        public static string DecText(string s)
        {
            if (s != null && s.StartsWith("b64:", StringComparison.Ordinal))
            {
                try { return Encoding.UTF8.GetString(Convert.FromBase64String(s.Substring(4))); }
                catch { }
            }
            return s == null ? "" : s;
        }

        // 头像裁剪结果保存到程序目录；不可写时退回用户数据目录
        public static string StoreAvatar(Image img)
        {
            if (img == null) return "";
            string[] dirs = new string[] {
                Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), "avatars"),
                Path.Combine(Root, "avatars")
            };
            foreach (string dir in dirs)
            {
                try
                {
                    Directory.CreateDirectory(dir);
                    string path = Path.Combine(dir, "avatar.png");
                    string tmp = path + ".tmp";
                    using (Bitmap bmp = new Bitmap(256, 256, PixelFormat.Format32bppArgb))
                    {
                        using (Graphics g = Graphics.FromImage(bmp))
                        {
                            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                            g.SmoothingMode = SmoothingMode.AntiAlias;
                            g.DrawImage(img, 0, 0, 256, 256);
                        }
                        bmp.Save(tmp, ImageFormat.Png);
                    }
                    if (File.Exists(path)) File.Delete(path);
                    File.Move(tmp, path);
                    return path;
                }
                catch { }
            }
            return "";
        }

        // 检测文件是否被占用（如 Excel 已打开）：独占方式打不开即视为被锁
        public static bool IsFileLocked(string path)
        {
            if (!File.Exists(path)) return false;
            try
            {
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None)) { }
                return false;
            }
            catch (IOException) { return true; }
            catch { return false; }
        }

        public static void Log(string s)
        {
            try { File.AppendAllText(LogFile, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + s + Environment.NewLine, Encoding.UTF8); }
            catch { }
        }

        public static void Load()
        {
            Grids.Clear();
            if (!File.Exists(CfgFile)) return;
            foreach (string raw in File.ReadAllLines(CfgFile, Encoding.UTF8))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#")) continue;
                string[] p = line.Split('|');
                if (p.Length < 5) continue;
                GridCfg g = new GridCfg();
                g.Name = p[0];
                g.Id = FolderName(g.Name);
                int.TryParse(p[1], out g.X);
                int.TryParse(p[2], out g.Y);
                int.TryParse(p[3], out g.W);
                int.TryParse(p[4], out g.H);
                if (p.Length > 5) g.Collapsed = p[5] == "1";
                if (p.Length > 6) g.Locked = p[6] == "1";
                if (p.Length > 7) g.Kind = p[7];
                if (p.Length > 8) g.Mode = p[8];
                if (p.Length > 9) g.BgImage = p[9];
                if (p.Length > 10) g.BgFill = p[10] == "tile" ? "tile" : "stretch";
                if (p.Length > 11) g.BgKey = p[11];
                if (p.Length > 12) g.Enabled = p[12] != "0";
                if (p.Length > 13) { int ov; if (int.TryParse(p[13], out ov)) g.Order = ov; }
                if (p.Length > 14) g.Label = p[14];
                if (string.IsNullOrEmpty(g.Kind)) g.Kind = "normal";
                if (g.Mode != "folder") g.Mode = "grid";
                if (g.W < 160) g.W = 300;
                if (g.H < 100) g.H = 240;
                Grids.Add(g);
            }
        }

        // 把完全跑出屏幕的方格拉回最近显示器；分辨率变小导致放不下时收缩到工作区
        public static bool ClampToScreens()
        {
            bool moved = false;
            try
            {
                Screen[] ss = Screen.AllScreens;
                if (ss.Length == 0) return false;
                foreach (GridCfg g in Grids)
                {
                    if (!g.Enabled) continue;
                    Rectangle r = new Rectangle(Dpi.S(g.X), Dpi.S(g.Y), Math.Max(Dpi.S(120), Dpi.S(g.W)), Math.Max(Dpi.S(80), Dpi.S(g.H)));
                    bool visible = false;
                    foreach (Screen s in ss)
                        if (s.WorkingArea.IntersectsWith(r)) { visible = true; break; }
                    if (visible) continue;
                    Screen best = Screen.PrimaryScreen;
                    long bestD = long.MaxValue;
                    int cx = r.Left + r.Width / 2, cy = r.Top + r.Height / 2;
                    foreach (Screen s in ss)
                    {
                        long dx = cx - (s.WorkingArea.Left + s.WorkingArea.Width / 2);
                        long dy = cy - (s.WorkingArea.Top + s.WorkingArea.Height / 2);
                        long d = dx * dx + dy * dy;
                        if (d < bestD) { bestD = d; best = s; }
                    }
                    Rectangle wa = best.WorkingArea;
                    int nw = Math.Min(r.Width, Math.Max(Dpi.S(150), wa.Width - Dpi.S(48)));
                    int nh = Math.Min(r.Height, Math.Max(Dpi.S(100), wa.Height - Dpi.S(48)));
                    int nx = wa.Left + Dpi.S(24), ny = wa.Top + Dpi.S(24);
                    int k = 0;
                    foreach (GridCfg o in Grids)
                    {
                        if (o == g) continue;
                        if (Math.Abs(Dpi.S(o.X) - nx) < Dpi.S(30) && Math.Abs(Dpi.S(o.Y) - ny) < Dpi.S(30)) k++;
                    }
                    nx += k * Dpi.S(40); ny += k * Dpi.S(40);
                    if (nx + nw > wa.Right) nx = Math.Max(wa.Left, wa.Right - nw);
                    if (ny + nh > wa.Bottom) ny = Math.Max(wa.Top, wa.Bottom - nh);
                    g.X = Dpi.U(nx); g.Y = Dpi.U(ny); g.W = Dpi.U(nw); g.H = Dpi.U(nh);
                    moved = true;
                }
                if (moved) Save();
            }
            catch { }
            return moved;
        }

        public static void Save()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("# 桌面方格配置：名称|X|Y|宽|高|收起|锁定");
            foreach (GridCfg g in Grids)
                sb.AppendLine(string.Join("|", new string[] {
                    g.Name, g.X.ToString(), g.Y.ToString(), g.W.ToString(), g.H.ToString(),
                    g.Collapsed ? "1" : "0", g.Locked ? "1" : "0", g.Kind, g.Mode,
                    g.BgImage, g.BgFill, g.BgKey, g.Enabled ? "1" : "0", g.Order.ToString(), g.Label ?? "" }));
            try { File.WriteAllText(CfgFile, sb.ToString(), Encoding.UTF8); }
            catch (Exception ex) { Log("保存配置失败：" + ex.Message); }
        }

        public static string FolderName(string name)
        {
            string s = name.Trim();
            foreach (char c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
            if (s.Length == 0) s = "方格";
            return s;
        }

        public static string GridDir(GridCfg g)
        {
            string d = Path.Combine(DataRoot, FolderName(g.Name));
            Directory.CreateDirectory(d);
            return d;
        }

        public static string DesktopOverride = "";   // 仅自测：非空时把桌面重定向到临时目录，避免影响真实桌面

        public static string Desktop
        {
            get
            {
                return !string.IsNullOrEmpty(DesktopOverride)
                    ? DesktopOverride
                    : Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            }
        }

        // 旧版本会自动创建「文件夹」「桌面文件」常驻方格；现规则下安装后只有固定的「文档」标签，
        // 其他标签全部由用户自己新建。升级时清掉旧配置里内容为空的常驻方格；仍有用户文件时保留，
        // 退出时照常释放回桌面，避免误删数据。
        public static void PruneEmptyLegacyResidentGrids()
        {
            bool changed = false;
            for (int i = Grids.Count - 1; i >= 0; i--)
            {
                GridCfg g = Grids[i];
                if (g == null || (g.Kind != "folder" && g.Kind != "file")) continue;
                string dir = Path.Combine(DataRoot, FolderName(g.Name));
                bool empty = true;
                try
                {
                    if (Directory.Exists(dir))
                    {
                        foreach (string f in Directory.GetFiles(dir))
                        {
                            string nm = Path.GetFileName(f);
                            if (nm.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                            if (nm.Equals("order.txt", StringComparison.OrdinalIgnoreCase)) continue;
                            if (!string.IsNullOrEmpty(g.BgImage) && nm.Equals(g.BgImage, StringComparison.OrdinalIgnoreCase)) continue;
                            empty = false;
                            break;
                        }
                        if (empty && Directory.GetDirectories(dir).Length > 0) empty = false;
                    }
                }
                catch { empty = false; }
                if (!empty) continue;
                try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
                Grids.RemoveAt(i);
                changed = true;
            }
            if (changed) Save();
        }

        // 方格瘦身一次性迁移：清除每格背景图引用与边框/标题色旧配置，只执行一次
        public static void MigrateGridSlim()
        {
            if (GridSlimMigrated) return;
            GridSlimMigrated = true;
            BorderStyle = "solid"; BorderWidth = 2; BorderColor = "auto"; GridTitleColor = "orange";
            Skin = "none";   // 方格皮肤已下线：清除残留全局皮肤键，避免旧配置出现无图空底
            foreach (GridCfg g in Grids) { g.BgImage = ""; g.BgKey = ""; g.BgFill = "stretch"; }
            try { Save(); SaveSettings(); } catch { }
        }

        // 被收纳进文档标签的桌面文件/文件夹路径清单（沿用旧文件名，兼容已有配置与守护进程）
        static string HiddenFile { get { return Path.Combine(DataRoot, "hidden_folders.txt"); } }

        [System.Runtime.InteropServices.DllImport("shell32.dll")]
        static extern void SHChangeNotify(int e, int f, IntPtr i1, IntPtr i2);

        // 通知外壳刷新桌面，隐藏后的旧图标及时从桌面掉下去
        static void RefreshDesktop()
        {
            try { SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero); } catch { }
        }

        static bool HiddenListContains(List<string> hidden, string full)
        {
            for (int i = 0; i < hidden.Count; i++)
                if (string.Equals((hidden[i] ?? "").Trim(), full, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        public static HashSet<string> LoadHiddenPaths()
        {
            HashSet<string> set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (!File.Exists(HiddenFile)) return set;
                foreach (string raw in File.ReadAllLines(HiddenFile, Encoding.UTF8))
                {
                    string s = (raw ?? "").Trim().TrimEnd('\\', '/');
                    if (s.Length > 0) set.Add(s);
                }
            }
            catch { }
            return set;
        }

        // 把桌面顶层文件夹和普通文件（不含快捷方式、临时文件）统一收进文档标签：
        // 给它们加隐藏属性，桌面不再显示图标（标签仍按真实路径读取，文件位置不变）；
        // 所有纳入管理的路径都记入 hidden_folders.txt（文件名沿用旧名），退出/异常恢复时全部取消隐藏。
        public static void CollectDesktopItems()
        {
            List<string> hidden = new List<string>();
            try { if (File.Exists(HiddenFile)) hidden.AddRange(File.ReadAllLines(HiddenFile, Encoding.UTF8)); } catch { }
            try
            {
                string desktop = Desktop;
                if (!Directory.Exists(desktop)) return;
                bool changed = false;
                foreach (string d in Directory.GetDirectories(desktop))
                {
                    string full = d.TrimEnd('\\', '/');
                    try
                    {
                        bool listed = HiddenListContains(hidden, full);
                        FileAttributes attr = File.GetAttributes(full);
                        if ((attr & (FileAttributes.Hidden | FileAttributes.System)) != 0 && !listed) continue;
                        if ((attr & FileAttributes.Hidden) == 0)
                        {
                            File.SetAttributes(full, attr | FileAttributes.Hidden);
                            changed = true;
                        }
                        if (!listed) hidden.Add(full);
                    }
                    catch (Exception ex) { Log("收纳桌面文件夹失败：" + full + " " + ex.Message); }
                }
                foreach (string f in Directory.GetFiles(desktop))
                {
                    string nm = Path.GetFileName(f);
                    if (nm.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                    if (nm.Equals("Thumbs.db", StringComparison.OrdinalIgnoreCase)) continue;
                    if (nm.StartsWith("~$")) continue;
                    string ext = Path.GetExtension(nm).ToLowerInvariant();
                    if (ext == ".lnk" || ext == ".url" || ext == ".appref-ms") continue;
                    string full = f.TrimEnd('\\', '/');
                    try
                    {
                        bool listed = HiddenListContains(hidden, full);
                        FileAttributes attr = File.GetAttributes(full);
                        if ((attr & (FileAttributes.Hidden | FileAttributes.System)) != 0 && !listed) continue;
                        if ((attr & FileAttributes.Hidden) == 0)
                        {
                            File.SetAttributes(full, attr | FileAttributes.Hidden);
                            changed = true;
                        }
                        if (!listed) hidden.Add(full);
                    }
                    catch (Exception ex) { Log("收纳桌面文件失败：" + full + " " + ex.Message); }
                }
                try { File.WriteAllLines(HiddenFile, hidden.ToArray(), Encoding.UTF8); } catch { }
                // 用户正在资源管理器/文件框里查看时，刷新桌面收纳不能把刚放出的文件重新藏回去
                if (browseShown)
                {
                    try
                    {
                        List<string> again = RevealAllManagedDesktopItems();
                        if (again.Count > 0)
                        {
                            MergeBrowseRevealed(again);
                            changed = true;
                        }
                    }
                    catch { }
                }
                if (changed || hidden.Count > 0) RefreshDesktop();
            }
            catch (Exception ex) { Log("收集桌面文件和文件夹失败：" + ex.Message); }
        }

        // 兼容旧调用名：现已同时收纳桌面文件和文件夹
        public static void CollectDesktopFolders() { CollectDesktopItems(); }

        public static void NotifyDesktopChanged() { RefreshDesktop(); }

        // 把单个桌面顶层目录纳入「文件夹」格显示：隐藏桌面图标并记录（幂等）
        public static void HideDesktopFolder(string path)
        {
            if (string.IsNullOrEmpty(path) || !Directory.Exists(path)) return;
            try
            {
                string full = path.TrimEnd('\\', '/');
                List<string> hidden = new List<string>();
                try { if (File.Exists(HiddenFile)) hidden.AddRange(File.ReadAllLines(HiddenFile, Encoding.UTF8)); } catch { }
                FileAttributes attr = File.GetAttributes(full);
                if ((attr & FileAttributes.Hidden) == 0)
                {
                    File.SetAttributes(full, attr | FileAttributes.Hidden);
                    RefreshDesktop();
                }
                bool exists = false;
                for (int i = 0; i < hidden.Count; i++)
                    if (string.Equals((hidden[i] ?? "").Trim(), full, StringComparison.OrdinalIgnoreCase)) { exists = true; break; }
                if (!exists)
                {
                    hidden.Add(full);
                    File.WriteAllLines(HiddenFile, hidden.ToArray(), Encoding.UTF8);
                }
            }
            catch (Exception ex) { Log("隐藏桌面文件夹失败：" + ex.Message); }
        }

        // 从「文件夹」格拖回桌面：取消隐藏，让图标重新显示在桌面上
        public static void UnhideDesktopFolder(string path)
        {
            if (string.IsNullOrEmpty(path) || !Directory.Exists(path)) return;
            try
            {
                string full = path.TrimEnd('\\', '/');
                FileAttributes attr = File.GetAttributes(full);
                if ((attr & FileAttributes.Hidden) != 0)
                {
                    File.SetAttributes(full, attr & ~FileAttributes.Hidden);
                    RefreshDesktop();
                }
                if (File.Exists(HiddenFile))
                {
                    List<string> hidden = new List<string>(File.ReadAllLines(HiddenFile, Encoding.UTF8));
                    int n = hidden.RemoveAll(delegate(string x) { return string.Equals((x ?? "").Trim(), full, StringComparison.OrdinalIgnoreCase); });
                    if (n > 0) File.WriteAllLines(HiddenFile, hidden.ToArray(), Encoding.UTF8);
                }
            }
            catch (Exception ex) { Log("取消隐藏桌面文件夹失败：" + ex.Message); }
        }

        // 文件对话框默认不显示隐藏文件：打开选择框前，临时取消“灵动岛文档”里符合条件的桌面文件隐藏属性，
        // 让它们能出现在桌面文件选择器中；不写 hidden_folders.txt、不刷新桌面，关闭对话框后立即恢复隐藏。
        public static List<string> TempRevealHiddenDesktopFiles(string[] exts)
        {
            List<string> touched = new List<string>();
            try
            {
                string desk = Path.GetFullPath(Desktop).TrimEnd('\\', '/');
                foreach (string raw in LoadHiddenPaths())
                {
                    string full = (raw ?? "").Trim().TrimEnd('\\', '/');
                    if (full.Length == 0 || !File.Exists(full)) continue;
                    string parent = "";
                    try { parent = Path.GetDirectoryName(full).TrimEnd('\\', '/'); } catch { }
                    if (!string.Equals(parent, desk, StringComparison.OrdinalIgnoreCase)) continue;
                    if (exts != null && exts.Length > 0)
                    {
                        string ext = Path.GetExtension(full).ToLowerInvariant();
                        bool ok = false;
                        foreach (string e in exts)
                        {
                            string ee = (e ?? "").Trim().ToLowerInvariant();
                            if (ee.Length > 0 && ee[0] != '.') ee = "." + ee;
                            if (ext == ee) { ok = true; break; }
                        }
                        if (!ok) continue;
                    }
                    try
                    {
                        FileAttributes a = File.GetAttributes(full);
                        if ((a & FileAttributes.Hidden) != 0)
                        {
                            File.SetAttributes(full, a & ~FileAttributes.Hidden);
                            touched.Add(full);
                        }
                    }
                    catch { }
                }
            }
            catch { }
            return touched;
        }

        public static void ReHideTempRevealedFiles(List<string> touched)
        {
            if (touched == null) return;
            HashSet<string> managed = LoadHiddenPaths();
            foreach (string full in touched)
            {
                try
                {
                    string key = (full ?? "").Trim().TrimEnd('\\', '/');
                    // 期间已被用户移回桌面/移出受管名单的项不再重新隐藏，避免“退回桌面”后又消失
                    if (key.Length == 0 || !managed.Contains(key)) continue;
                    if (!File.Exists(key) && !Directory.Exists(key)) continue;
                    FileAttributes a = File.GetAttributes(key);
                    if ((a & FileAttributes.Hidden) == 0) File.SetAttributes(key, a | FileAttributes.Hidden);
                }
                catch { }
            }
        }

        // ---- 资源管理器 / 系统文件对话框查看被收纳项 ----
        // 隐藏属性会让文档标签里的桌面文件在资源管理器/文件选择框里看不到。
        // 只跟踪用户主动打开/切到前台的“桌面”资源管理器窗口与「打开 / 选择」类系统文件对话框：
        // 窗口打开期间保持文件可见（即使焦点切回灵动岛），窗口关闭、最小化或切到别的目录后立即恢复隐藏。
        // 「另存为 / 保存 / 导出」不放出受管桌面项，避免保存文件时桌面文件和文件夹突然冒出来。
        [DllImport("user32.dll")]
        static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")]
        static extern IntPtr GetAncestor(IntPtr hWnd, uint flags);
        [DllImport("user32.dll")]
        static extern bool IsWindow(IntPtr hWnd);
        [DllImport("user32.dll")]
        static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll")]
        static extern bool IsIconic(IntPtr hWnd);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
        [DllImport("user32.dll")]
        static extern IntPtr GetDlgItem(IntPtr hDlg, int nIDDlgItem);
        [DllImport("user32.dll")]
        static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lParam);
        delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
        [DllImport("shell32.dll", EntryPoint = "SHChangeNotify", CharSet = CharSet.Unicode)]
        static extern void SHChangeNotifyPath(int wEventId, uint uFlags, string dwItem1, string dwItem2);

        static List<string> browseRevealed;
        static bool browseShown;
        static bool browseNotified;
        static DateTime pendingTrackUntil = DateTime.MinValue;
        static readonly HashSet<IntPtr> trackedBrowseWindows = new HashSet<IntPtr>();
        static readonly HashSet<IntPtr> baselineBrowseWindows = new HashSet<IntPtr>();

        static void NotifyDesktopDirectoryChanged()
        {
            try { SHChangeNotifyPath(0x00001000, 0x0005, Desktop, null); } catch { }
        }

        static void MergeBrowseRevealed(List<string> paths)
        {
            if (paths == null || paths.Count == 0) return;
            if (browseRevealed == null) browseRevealed = new List<string>();
            foreach (string p0 in paths)
            {
                bool seen = false;
                foreach (string q in browseRevealed)
                    if (string.Equals(q, p0, StringComparison.OrdinalIgnoreCase)) { seen = true; break; }
                if (!seen) browseRevealed.Add(p0);
            }
        }

        static string WindowClass(IntPtr h)
        {
            try
            {
                if (h == IntPtr.Zero) return "";
                StringBuilder cb = new StringBuilder(128);
                GetClassName(h, cb, cb.Capacity);
                return cb.ToString();
            }
            catch { return ""; }
        }

        static string WindowTextOf(IntPtr h)
        {
            try
            {
                if (h == IntPtr.Zero) return "";
                StringBuilder tb = new StringBuilder(256);
                GetWindowText(h, tb, tb.Capacity);
                return (tb.ToString() ?? "").Trim().ToLowerInvariant();
            }
            catch { return ""; }
        }

        static bool IsSaveActionText(string t)
        {
            if (string.IsNullOrEmpty(t)) return false;
            return t.Contains("另存为") || t.Contains("另存") || t.Contains("保存") || t.Contains("导出") || t.Contains("存储")
                || t.Contains("save") || t.Contains("export") || t.Contains("download");
        }

        static bool IsBrowseActionText(string t)
        {
            if (string.IsNullOrEmpty(t)) return false;
            return t.Contains("打开") || t.Contains("选择") || t.Contains("浏览") || t.Contains("上传") || t.Contains("导入")
                || t.Contains("open") || t.Contains("select") || t.Contains("choose") || t.Contains("browse")
                || t.Contains("upload") || t.Contains("import") || t.Contains("attach");
        }

        static bool IsSystemFileDialogWindow(IntPtr h)
        {
            try
            {
                if (h == IntPtr.Zero || !IsWindow(h) || !IsWindowVisible(h) || IsIconic(h)) return false;
                if (WindowClass(h) != "#32770") return false;
                string title = WindowTextOf(h);
                string ok = WindowTextOf(GetDlgItem(h, 1));   // IDOK：保存(S) / 打开(O) / Save / Open
                bool hasFileView = FindWindowEx(h, IntPtr.Zero, "DUIViewWndClassName", null) != IntPtr.Zero;
                if (!hasFileView && !IsBrowseActionText(title) && !IsBrowseActionText(ok)) return false;
                // 「另存为 / 保存 / 导出」只写文件，不需要把收纳的桌面文件和文件夹放出来
                if (IsSaveActionText(title) || IsSaveActionText(ok)) return false;
                // 只对明确用于打开/选择/浏览的文件框临时放出受管桌面项；无法判断时不放，避免误弹桌面图标
                return IsBrowseActionText(title) || IsBrowseActionText(ok);
            }
            catch { return false; }
        }

        static bool IsExplorerAtDesktopWindow(IntPtr h)
        {
            try
            {
                if (h == IntPtr.Zero || !IsWindow(h) || !IsWindowVisible(h) || IsIconic(h)) return false;
                string cls = WindowClass(h);
                if (cls != "CabinetWClass" && cls != "ExploreWClass") return false;
                string desk = Path.GetFullPath(Desktop).TrimEnd('\\', '/');
                Type t = Type.GetTypeFromProgID("Shell.Application");
                if (t != null)
                {
                    object shell = Activator.CreateInstance(t);
                    object wins = t.InvokeMember("Windows", System.Reflection.BindingFlags.InvokeMethod, null, shell, null);
                    int count = Convert.ToInt32(wins.GetType().InvokeMember("Count", System.Reflection.BindingFlags.GetProperty, null, wins, null));
                    for (int i = 0; i < count; i++)
                    {
                        try
                        {
                            object w = wins.GetType().InvokeMember("Item", System.Reflection.BindingFlags.InvokeMethod, null, wins, new object[] { i });
                            int hwnd = Convert.ToInt32(w.GetType().InvokeMember("HWND", System.Reflection.BindingFlags.GetProperty, null, w, null));
                            IntPtr wh = new IntPtr(hwnd);
                            if (wh != h && GetAncestor(wh, 2) != h) continue;
                            string url = Convert.ToString(w.GetType().InvokeMember("LocationURL", System.Reflection.BindingFlags.GetProperty, null, w, null));
                            string path = "";
                            if (!string.IsNullOrEmpty(url))
                            {
                                try { path = new Uri(url).LocalPath; } catch { path = url; }
                            }
                            return string.Equals(path.TrimEnd('\\', '/'), desk, StringComparison.OrdinalIgnoreCase);
                        }
                        catch { }
                    }
                }
            }
            catch { }
            // COM 取不到位置时按窗口标题兜底（中英文桌面窗口）
            try
            {
                StringBuilder tb = new StringBuilder(256);
                GetWindowText(h, tb, tb.Capacity);
                string title = (tb.ToString() ?? "").Trim().ToLowerInvariant();
                if (title == "桌面" || title == "desktop" || title.StartsWith("桌面 - ") || title.StartsWith("desktop - ")) return true;
            }
            catch { }
            return false;
        }

        static void SnapshotExplorerWindows()
        {
            baselineBrowseWindows.Clear();
            try
            {
                EnumWindows(delegate(IntPtr h, IntPtr l)
                {
                    try
                    {
                        if (!IsWindowVisible(h) || IsIconic(h)) return true;
                        string cls = WindowClass(h);
                        if (cls == "CabinetWClass" || cls == "ExploreWClass") baselineBrowseWindows.Add(h);
                    }
                    catch { }
                    return true;
                }, IntPtr.Zero);
            }
            catch { }
        }

        static void CollectPendingExplorerWindows()
        {
            try
            {
                EnumWindows(delegate(IntPtr h, IntPtr l)
                {
                    try
                    {
                        if (baselineBrowseWindows.Contains(h) || trackedBrowseWindows.Contains(h)) return true;
                        if (!IsWindowVisible(h) || IsIconic(h)) return true;
                        string cls = WindowClass(h);
                        if (cls != "CabinetWClass" && cls != "ExploreWClass") return true;
                        if (IsExplorerAtDesktopWindow(h)) trackedBrowseWindows.Add(h);
                    }
                    catch { }
                    return true;
                }, IntPtr.Zero);
            }
            catch { }
        }

        public static bool IsManagedDesktopPath(string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path)) return false;
                string full = Path.GetFullPath(path).TrimEnd('\\', '/');
                string parent = Path.GetDirectoryName(full).TrimEnd('\\', '/');
                string desk = Path.GetFullPath(Desktop).TrimEnd('\\', '/');
                if (!string.Equals(parent, desk, StringComparison.OrdinalIgnoreCase)) return false;
                return LoadHiddenPaths().Contains(full);
            }
            catch { return false; }
        }

        public static List<string> RevealAllManagedDesktopItems()
        {
            List<string> touched = new List<string>();
            try
            {
                string desk = Path.GetFullPath(Desktop).TrimEnd('\\', '/');
                foreach (string raw in LoadHiddenPaths())
                {
                    string full = (raw ?? "").Trim().TrimEnd('\\', '/');
                    if (full.Length == 0) continue;
                    string parent = "";
                    try { parent = Path.GetDirectoryName(full).TrimEnd('\\', '/'); } catch { }
                    if (!string.Equals(parent, desk, StringComparison.OrdinalIgnoreCase)) continue;
                    if (!File.Exists(full) && !Directory.Exists(full)) continue;
                    try
                    {
                        FileAttributes a = File.GetAttributes(full);
                        if ((a & FileAttributes.Hidden) != 0)
                        {
                            File.SetAttributes(full, a & ~FileAttributes.Hidden);
                            touched.Add(full);
                        }
                    }
                    catch { }
                }
            }
            catch { }
            return touched;
        }

        // 从灵动岛/格格搜索等主动打开“在资源管理器中显示”前调用：先放出文件并记录打开前的窗口快照，
        // 随后由 Poll 跟踪新打开的桌面资源管理器窗口，直到它关闭/最小化/切走才恢复隐藏。
        public static void PrepareDesktopExplorerReveal()
        {
            try
            {
                SnapshotExplorerWindows();
                pendingTrackUntil = DateTime.Now.AddMilliseconds(2500);
                if (!browseShown)
                {
                    browseShown = true;
                    browseNotified = false;
                    browseRevealed = RevealAllManagedDesktopItems();
                }
            }
            catch { }
        }

        public static void PollManagedDesktopReveal()
        {
            try
            {
                if (!File.Exists(HiddenFile))
                {
                    browseRevealed = null;
                    browseShown = false;
                    browseNotified = false;
                    pendingTrackUntil = DateTime.MinValue;
                    trackedBrowseWindows.Clear();
                    baselineBrowseWindows.Clear();
                    return;
                }
                DateTime now = DateTime.Now;
                IntPtr fg = GetForegroundWindow();
                bool fgExplorer = fg != IntPtr.Zero && IsExplorerAtDesktopWindow(fg);
                bool fgDialog = !fgExplorer && fg != IntPtr.Zero && IsSystemFileDialogWindow(fg);
                bool fgBrowse = fgExplorer || fgDialog;
                if (fgBrowse) trackedBrowseWindows.Add(fg);
                if (now < pendingTrackUntil) CollectPendingExplorerWindows();
                List<IntPtr> alive = new List<IntPtr>();
                foreach (IntPtr h in trackedBrowseWindows)
                {
                    bool ok = IsWindow(h) && IsWindowVisible(h) && !IsIconic(h)
                        && (IsExplorerAtDesktopWindow(h) || IsSystemFileDialogWindow(h));
                    if (ok) alive.Add(h);
                }
                trackedBrowseWindows.Clear();
                foreach (IntPtr h in alive) trackedBrowseWindows.Add(h);
                bool pending = now < pendingTrackUntil;
                if (!pending) baselineBrowseWindows.Clear();
                bool want = pending || trackedBrowseWindows.Count > 0;
                if (want)
                {
                    if (!browseShown)
                    {
                        browseShown = true;
                        browseNotified = false;
                        browseRevealed = RevealAllManagedDesktopItems();
                    }
                    else
                    {
                        // 收纳/刷新等路径可能重新加上 Hidden，轮询自愈，保持资源管理器里的文件可见
                        List<string> again = RevealAllManagedDesktopItems();
                        if (again.Count > 0)
                        {
                            MergeBrowseRevealed(again);
                            browseNotified = true;
                            NotifyDesktopDirectoryChanged();
                        }
                    }
                    if (fgBrowse && !browseNotified)
                    {
                        browseNotified = true;
                        if (browseRevealed != null && browseRevealed.Count > 0) NotifyDesktopDirectoryChanged();
                    }
                }
                else if (browseShown)
                {
                    browseShown = false;
                    browseNotified = false;
                    List<string> touched = browseRevealed;
                    browseRevealed = null;
                    ReHideTempRevealedFiles(touched);
                    if (touched != null && touched.Count > 0) NotifyDesktopDirectoryChanged();
                }
            }
            catch { }
        }

        public static void ShowInExplorer(string path)
        {
            try
            {
                bool exists = !string.IsNullOrEmpty(path) && (File.Exists(path) || Directory.Exists(path));
                if (!exists)
                {
                    OpenDesktopInExplorer();
                    return;
                }
                bool managed = IsManagedDesktopPath(path);
                if (managed) PrepareDesktopExplorerReveal();
                Process.Start("explorer.exe", "/select,\"" + path + "\"");
            }
            catch { }
        }

        public static void OpenDesktopInExplorer()
        {
            try
            {
                PrepareDesktopExplorerReveal();
                Process.Start("explorer.exe", "\"" + Desktop + "\"");
            }
            catch { }
        }

        // 从标签退回桌面的项目：清除隐藏属性并移出受管隐藏名单，确保桌面立即可见
        public static void UnhideMovedToDesktop(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                string full = Path.GetFullPath(path).TrimEnd('\\', '/');
                if (File.Exists(full) || Directory.Exists(full))
                {
                    FileAttributes attr = File.GetAttributes(full);
                    if ((attr & FileAttributes.Hidden) != 0)
                        File.SetAttributes(full, attr & ~FileAttributes.Hidden);
                }
                if (File.Exists(HiddenFile))
                {
                    List<string> hidden = new List<string>(File.ReadAllLines(HiddenFile, Encoding.UTF8));
                    int n = hidden.RemoveAll(delegate(string x) { return string.Equals((x ?? "").Trim().TrimEnd('\\', '/'), full, StringComparison.OrdinalIgnoreCase); });
                    if (n > 0) File.WriteAllLines(HiddenFile, hidden.ToArray(), Encoding.UTF8);
                }
            }
            catch { }
        }

        // 卸载/还原时取消隐藏我们处理过的文件夹和文件
        public static void RestoreDesktopFolders()
        {
            try
            {
                if (!File.Exists(HiddenFile)) return;
                foreach (string raw in File.ReadAllLines(HiddenFile, Encoding.UTF8))
                {
                    string p = (raw ?? "").Trim();
                    if (p.Length == 0) continue;
                    try
                    {
                        if (Directory.Exists(p) || File.Exists(p))
                        {
                            FileAttributes attr = File.GetAttributes(p);
                            if ((attr & FileAttributes.Hidden) != 0)
                                File.SetAttributes(p, attr & ~FileAttributes.Hidden);
                        }
                    }
                    catch { }
                }
                File.Delete(HiddenFile);
                RefreshDesktop();
            }
            catch { }
        }
    }

    // ---------------------------------------------------------------- Win32
    // Win11 暗色主题：让原生滚动条、菜单也变成深色，跟格子观感统一
    static class Ux
    {
        [DllImport("uxtheme.dll", EntryPoint = "#135")]
        static extern int SetPreferredAppMode(int mode);   // 2 = 强制深色
        [DllImport("uxtheme.dll", EntryPoint = "#136")]
        static extern void FlushMenuThemes();

        public static void Dark()
        {
            try { SetPreferredAppMode(2); FlushMenuThemes(); }
            catch { }
        }
    }

    static class Native
    {
        public const int GWL_EXSTYLE = -20;
        public const int WS_EX_TOOLWINDOW = 0x00000080;

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr FindWindow(string cls, string win);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string win);
        [DllImport("user32.dll")]
        public static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam, uint flags, uint timeout, out IntPtr result);
        [DllImport("user32.dll")]
        public static extern bool ReleaseCapture();
        [DllImport("user32.dll")]
        public static extern IntPtr SendMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

        // 开启 ListView 原生双缓冲扩展样式：EnableVisualStyles 下 comctl32 在频繁
        // 增删项/重建 ImageList 时会在 WndProc 回调里偶发 AccessViolationException，
        // LVS_EX_DOUBLEBUFFER 是社区与微软文档通用的规避手段（自测#19）。
        public const int LVM_SETEXTENDEDLISTVIEWSTYLE = 0x1036;
        public const int LVS_EX_DOUBLEBUFFER = 0x00010000;
        public static void EnableListViewDoubleBuffer(System.Windows.Forms.ListView lv)
        {
            try
            {
                if (lv == null) return;
                // 读取 Handle 会强制创建原生句柄，之后才能设置扩展样式
                IntPtr h = lv.Handle;
                SendMessage(h, LVM_SETEXTENDEDLISTVIEWSTYLE,
                    new IntPtr(LVS_EX_DOUBLEBUFFER), new IntPtr(LVS_EX_DOUBLEBUFFER));
            }
            catch { }
        }

        [DllImport("user32.dll")]
        public static extern bool ShowScrollBar(IntPtr hWnd, int wBar, bool bShow);
        [StructLayout(LayoutKind.Sequential)]
        public struct SCROLLINFO { public uint cbSize, fMask; public int nMin, nMax; public uint nPage; public int nPos, nTrackPos; }
        [DllImport("user32.dll")]
        public static extern bool GetScrollInfo(IntPtr hWnd, int nBar, ref SCROLLINFO si);
        [DllImport("user32.dll")]
        public static extern bool HideCaret(IntPtr hWnd);
        [DllImport("user32.dll")]
        public static extern bool GetCaretPos(out Point lpPoint);
        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool SetParent(IntPtr child, IntPtr newParent);
        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);

        [DllImport("user32.dll")]
        public static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll")]
        public static extern IntPtr GetParent(IntPtr hWnd);
        [DllImport("user32.dll")]
        public static extern bool IsIconic(IntPtr hWnd);
        [DllImport("user32.dll")]
        public static extern bool ShowWindow(IntPtr hWnd, int cmd);
        [DllImport("user32.dll")]
        static extern bool SetLayeredWindowAttributes(IntPtr hWnd, uint crKey, byte bAlpha, uint dwFlags);
        public static void SetWindowAlpha(IntPtr hwnd, byte alpha)
        {
            try { if (hwnd != IntPtr.Zero) SetLayeredWindowAttributes(hwnd, 0, alpha, 0x2); } catch { }
        }
        [DllImport("user32.dll")]
        static extern bool RedrawWindow(IntPtr hWnd, IntPtr rcUpdate, IntPtr hrgnUpdate, uint flags);
        public static void RedrawAll(IntPtr hWnd)
        {
            try { RedrawWindow(hWnd, IntPtr.Zero, IntPtr.Zero, 0x0001 | 0x0080 | 0x0100); } catch { }
        }

        [ComImport, Guid("56FDF344-FD6D-11d0-958A-006097C9A090")]
        class TaskbarListCoClass { }
        [ComImport, Guid("56FDF342-FD6D-11d0-958A-006097C9A090"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ITaskbarList
        {
            void HrInit();
            void AddTab(IntPtr hwnd);
            void DeleteTab(IntPtr hwnd);
            void ActivateTab(IntPtr hwnd);
            void SetActiveAlt(IntPtr hwnd);
        }
        static ITaskbarList taskbarList;
        public static void TaskbarTab(IntPtr hwnd, bool add)
        {
            try
            {
                if (hwnd == IntPtr.Zero) return;
                if (taskbarList == null)
                {
                    taskbarList = (ITaskbarList)new TaskbarListCoClass();
                    taskbarList.HrInit();
                }
                int ex = GetWindowLong(hwnd, GWL_EXSTYLE);
                if (add)
                {
                    // WS_EX_TOOLWINDOW 窗口不会被任务栏接收：打开时先摘掉它，AddTab 才会真正出现任务栏按钮
                    if ((ex & WS_EX_TOOLWINDOW) != 0) SetWindowLong(hwnd, GWL_EXSTYLE, ex & ~WS_EX_TOOLWINDOW);
                    taskbarList.AddTab(hwnd);
                }
                else
                {
                    taskbarList.DeleteTab(hwnd);
                    ex = GetWindowLong(hwnd, GWL_EXSTYLE);
                    if ((ex & WS_EX_TOOLWINDOW) == 0) SetWindowLong(hwnd, GWL_EXSTYLE, ex | WS_EX_TOOLWINDOW);
                }
            }
            catch { }
        }
        [DllImport("user32.dll")]
        public static extern bool EnumWindows(EnumProc cb, IntPtr lParam);
        public delegate bool EnumProc(IntPtr hWnd, IntPtr lParam);
        [DllImport("user32.dll")]
        public static extern bool IsWindow(IntPtr hWnd);
        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();
        [StructLayout(LayoutKind.Sequential)]
        public struct RECT { public int Left, Top, Right, Bottom; }
        [DllImport("user32.dll")]
        public static extern bool GetWindowRect(IntPtr hWnd, out RECT r);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetClassName(IntPtr h, StringBuilder s, int n);
        [DllImport("dwmapi.dll")]
        public static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out int pvAttribute, int cbAttribute);

        public static bool IsDesktopShell(IntPtr h)
        {
            if (h == IntPtr.Zero) return true;
            StringBuilder sb = new StringBuilder(256);
            GetClassName(h, sb, sb.Capacity);
            string c = sb.ToString();
            return c == "Progman" || c == "WorkerW" || c == "SHELLDLL_DefView" || c == "SysListView32";
        }

        static IntPtr desktopHost = IntPtr.Zero;
        [DllImport("user32.dll")]
        public static extern IntPtr WindowFromPoint(POINT p);
        public struct POINT { public int X, Y; }

        // Win11 桌面上真正显示图标的那层窗口：
        // 可能挂在 Progman 下，也可能挂在某个 WorkerW 下（换了壁纸/多显示器时）。
        // 格子必须插在「这一层」的上面，否则会被桌面盖住 —— 表现就是格子看不见、点不动。
        public static IntPtr IconHost()
        {
            IntPtr prog = FindWindow("Progman", null);
            IntPtr dv = FindWindowEx(prog, IntPtr.Zero, "SHELLDLL_DefView", null);
            if (dv != IntPtr.Zero) return prog;

            IntPtr found = IntPtr.Zero;
            EnumWindows(delegate(IntPtr h, IntPtr l)
            {
                IntPtr c = FindWindowEx(h, IntPtr.Zero, "SHELLDLL_DefView", null);
                if (c != IntPtr.Zero) { found = h; return false; }
                return true;
            }, IntPtr.Zero);
            return found != IntPtr.Zero ? found : prog;
        }

        // 桌面壁纸宿主（Progman），保留旧名字给其它逻辑用
        public static IntPtr DesktopHost()
        {
            if (desktopHost == IntPtr.Zero || !IsWindow(desktopHost))
                desktopHost = IconHost();
            return desktopHost;
        }

        [DllImport("user32.dll")]
        public static extern IntPtr GetWindow(IntPtr hWnd, uint cmd);

        // SetWindowPos 的 hwndInsertAfter 是「排在谁后面（也就是在谁下面）」，
        // 想插到桌面之上、普通窗口之下，就要传「桌面那一层上面紧挨着的窗口」。
        public static IntPtr WinAbove(IntPtr host)
        {
            if (host == IntPtr.Zero) return IntPtr.Zero;
            IntPtr prev = GetWindow(host, 3);   // GW_HWNDPREV = z 序里更靠上的那个
            return prev;                        // 0 表示没有更上的窗口，等同 HWND_TOP
        }
        [DllImport("user32.dll")]
        public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint mods, uint vk);
        [DllImport("user32.dll")]
        public static extern bool UnregisterHotKey(IntPtr hWnd, int id);
        [DllImport("user32.dll")]
        public static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")]
        public static extern int GetWindowLong(IntPtr hWnd, int index);
        [DllImport("user32.dll")]
        public static extern int SetWindowLong(IntPtr hWnd, int index, int value);
        [DllImport("gdi32.dll")]
        public static extern IntPtr CreateRectRgn(int x1, int y1, int x2, int y2);
        [DllImport("user32.dll")]
        public static extern bool SetWindowRgn(IntPtr hWnd, IntPtr hRgn, bool bRedraw);
        [DllImport("gdi32.dll")]
        public static extern bool DeleteObject(IntPtr hObj);

        public const int GWL_STYLE = -16;
        public const int WS_CHILD = 0x40000000;
        public const int WS_POPUP = unchecked((int)0x80000000);
        const int WS_EX_NOACTIVATE = 0x08000000;
        const int WS_EX_TRANSPARENT = 0x00000020;
        const int WS_EX_APPWINDOW = 0x00040000;
        // 全透明常驻预热期间让鼠标完全穿透窗口，避免挡住下面桌面/其他程序
        public static void SetClickThrough(IntPtr hwnd, bool on)
        {
            if (hwnd == IntPtr.Zero) return;
            try
            {
                int ex = GetWindowLong(hwnd, GWL_EXSTYLE);
                int nx = on ? (ex | WS_EX_TRANSPARENT) : (ex & ~WS_EX_TRANSPARENT);
                if (nx != ex) SetWindowLong(hwnd, GWL_EXSTYLE, nx);
            }
            catch { }
        }
        const uint SWP_NOACTIVATE = 0x0010;
        const uint SWP_FRAMECHANGED = 0x0020;
        const uint SWP_SHOWWINDOW = 0x0040;

        // 把窗口挂成桌面壁纸层（WorkerW/Progman）的子窗口：
        // SetParent 不会自动改窗口样式，必须手动去掉 WS_POPUP、加上 WS_CHILD，
        // 否则子窗口不参与桌面绘制，看起来就是「格子不见了」。
        public static void AttachToDesktop(IntPtr hwnd, IntPtr host, Rectangle bounds)
        {
            SetParent(hwnd, host);
            int style = GetWindowLong(hwnd, GWL_STYLE);
            style = (style | WS_CHILD) & ~WS_POPUP;
            SetWindowLong(hwnd, GWL_STYLE, style);
            int ex = GetWindowLong(hwnd, GWL_EXSTYLE);
            ex = (ex | WS_EX_NOACTIVATE) & ~WS_EX_APPWINDOW;
            SetWindowLong(hwnd, GWL_EXSTYLE, ex);
            SetWindowPos(hwnd, IntPtr.Zero, bounds.X, bounds.Y, bounds.Width, bounds.Height,
                SWP_NOACTIVATE | SWP_FRAMECHANGED | SWP_SHOWWINDOW);
        }

        public static IntPtr FindWallpaperHost()
        {
            IntPtr progman = FindWindow("Progman", null);
            IntPtr res;
            // 让 Progman 生成 WorkerW
            SendMessageTimeout(progman, 0x052C, IntPtr.Zero, IntPtr.Zero, 0, 800, out res);
            IntPtr worker = IntPtr.Zero;
            EnumWindows(delegate(IntPtr top, IntPtr p)
            {
                IntPtr def = FindWindowEx(top, IntPtr.Zero, "SHELLDLL_DefView", null);
                if (def != IntPtr.Zero)
                {
                    IntPtr w = FindWindowEx(IntPtr.Zero, top, "WorkerW", null);
                    if (w != IntPtr.Zero) worker = w;
                }
                return true;
            }, IntPtr.Zero);
            if (worker != IntPtr.Zero) return worker;
            // 少数环境：DefView 直接在 Progman 下
            IntPtr d2 = FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null);
            if (d2 != IntPtr.Zero)
            {
                IntPtr w2 = FindWindowEx(progman, IntPtr.Zero, "WorkerW", null);
                if (w2 != IntPtr.Zero) return w2;
                return progman;
            }
            return IntPtr.Zero;
        }
    }

    // ---------------------------------------------------------------- 桌面图标自动对齐
    // 桌面图标由 explorer.exe 的 SysListView32 绘制，格子是插在它上面的分层窗口。
    // 图标落在半透明方格下方时，图标与文字会和格内条目叠在一起（看起来「挤到一起」）。
    // 这里在格子变动后把桌面图标吸附到系统网格，并挪到方格之外的空位。
    // 只在事件驱动时机执行（启动、拖动/缩放结束、布局变更、菜单点击），无常驻轮询。
    static class DesktopIconAlign
    {
        const uint LVM_GETITEMCOUNT     = 0x1004;
        const uint LVM_GETITEMPOSITION  = 0x1010;
        const uint LVM_SETITEMPOSITION  = 0x100F;
        const int  LVS_AUTOARRANGE      = 0x0100;
        const uint PROCESS_VM_OPERATION = 0x0008;
        const uint PROCESS_VM_READ      = 0x0010;
        const uint PROCESS_VM_WRITE     = 0x0020;
        const uint MEM_COMMIT = 0x1000, MEM_RELEASE = 0x8000, PAGE_READWRITE = 0x04;
        const int SM_CXICONSPACING = 38, SM_CYICONSPACING = 39;

        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
        [DllImport("user32.dll")] static extern int GetSystemMetrics(int index);
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hWnd, out RECT r);
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
        [DllImport("kernel32.dll")] static extern IntPtr VirtualAllocEx(IntPtr h, IntPtr addr, uint size, uint type, uint protect);
        [DllImport("kernel32.dll")] static extern bool VirtualFreeEx(IntPtr h, IntPtr addr, uint size, uint type);
        [DllImport("kernel32.dll")] static extern bool ReadProcessMemory(IntPtr h, IntPtr addr, byte[] buf, uint size, out uint read);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);

        static System.Windows.Forms.Timer pending;

        public static int SpacingX { get { int v = GetSystemMetrics(SM_CXICONSPACING); return v >= 48 ? v : 76; } }
        public static int SpacingY { get { int v = GetSystemMetrics(SM_CYICONSPACING); return v >= 48 ? v : 76; } }

        // 找到真正画桌面图标的 ListView（Win11 / 多显示器下 DefView 可能挂在某个 WorkerW 下）
        public static IntPtr FindListView()
        {
            try
            {
                List<IntPtr> lvs = new List<IntPtr>();
                IntPtr prog = Native.FindWindow("Progman", null);
                AddDefView(lvs, prog);
                IntPtr host = Native.IconHost();
                if (host != prog) AddDefView(lvs, host);
                Native.EnumWindows(delegate(IntPtr h, IntPtr l) { AddDefView(lvs, h); return true; }, IntPtr.Zero);
                IntPtr fallback = IntPtr.Zero;
                IntPtr res;
                foreach (IntPtr lv in lvs)
                {
                    if (fallback == IntPtr.Zero) fallback = lv;
                    // 有图标的那层才是桌面图标视图；一律用超时发送，避免桌面无响应时拖住托盘
                    if (Native.SendMessageTimeout(lv, LVM_GETITEMCOUNT, IntPtr.Zero, IntPtr.Zero, 0, 150, out res) != IntPtr.Zero
                        && res.ToInt32() > 0) return lv;
                }
                return fallback;
            }
            catch { return IntPtr.Zero; }
        }

        static void AddDefView(List<IntPtr> lvs, IntPtr parent)
        {
            if (parent == IntPtr.Zero) return;
            IntPtr dv = Native.FindWindowEx(parent, IntPtr.Zero, "SHELLDLL_DefView", null);
            if (dv == IntPtr.Zero) return;
            IntPtr lv = Native.FindWindowEx(dv, IntPtr.Zero, "SysListView32", null);
            if (lv != IntPtr.Zero && !lvs.Contains(lv)) lvs.Add(lv);
        }

        // 当前屏幕上的灵动岛（物理像素），作为桌面图标对齐时的禁区。
        public static List<Rectangle> Blocks()
        {
            List<Rectangle> rs = new List<Rectangle>();
            try
            {
                IslandForm f = Island.Form;
                if (f != null && !f.IsDisposed && f.Visible)
                {
                    Rectangle r = f.Bounds;
                    if (r.Width > 0 && r.Height > 0) rs.Add(r);
                }
            }
            catch { }
            return rs;
        }

        // 纯算法：把每个图标放到离原位最近的可用网格点（可用 = 不与方格相交、不与已放置图标重合）。
        // 与真实桌面解耦，供探针直接断言：全部落在网格上、互不重合、避开方格、就近搬移。
        public static Point[] Plan(Rectangle area, int sx, int sy, List<Rectangle> blocks, Point[] cur)
        {
            if (cur == null) return new Point[0];
            if (sx < 24) sx = 76;
            if (sy < 24) sy = 76;
            int cols = Math.Max(1, area.Width / sx);
            int rows = Math.Max(1, area.Height / sy);
            bool[,] usable = new bool[cols, rows];
            bool[,] used = new bool[cols, rows];
            for (int c = 0; c < cols; c++)
                for (int r = 0; r < rows; r++)
                {
                    Rectangle cell = new Rectangle(area.X + c * sx, area.Y + r * sy, sx, sy);
                    bool ok = true;
                    if (blocks != null)
                        foreach (Rectangle b in blocks)
                            if (cell.IntersectsWith(b)) { ok = false; break; }
                    usable[c, r] = ok;
                }
            Point[] res = new Point[cur.Length];
            for (int i = 0; i < cur.Length; i++)
            {
                int bc = -1, br = -1;
                long best = long.MaxValue;
                for (int c = 0; c < cols; c++)
                    for (int r = 0; r < rows; r++)
                    {
                        if (!usable[c, r] || used[c, r]) continue;
                        long dx = (long)(area.X + c * sx) - cur[i].X;
                        long dy = (long)(area.Y + r * sy) - cur[i].Y;
                        long d = dx * dx + dy * dy;
                        if (d < best) { best = d; bc = c; br = r; }
                    }
                if (bc < 0) { res[i] = cur[i]; continue; }
                used[bc, br] = true;
                res[i] = new Point(area.X + bc * sx, area.Y + br * sy);
            }
            return res;
        }

        static string BackupFile { get { return Path.Combine(AppData.DataRoot, "deskicons.ini"); } }

        // 只保留第一次（最原始）的桌面布局，随时可以恢复
        static void SaveBackup(Point[] cur)
        {
            try
            {
                if (File.Exists(BackupFile)) return;
                StringBuilder sb = new StringBuilder();
                for (int i = 0; i < cur.Length; i++)
                    sb.Append(i).Append("=").Append(cur[i].X).Append(",").Append(cur[i].Y).Append(Environment.NewLine);
                File.WriteAllText(BackupFile, sb.ToString(), Encoding.UTF8);
            }
            catch { }
        }

        public static bool HasBackup { get { try { return File.Exists(BackupFile); } catch { return false; } } }

        // 恢复自动对齐前的桌面图标位置（按索引写回），成功则删除备份
        public static bool Restore()
        {
            return RestoreFrom(FindListView());
        }

        public static bool RestoreFrom(IntPtr lv)
        {
            if (lv == IntPtr.Zero || !HasBackup) return false;
            try
            {
                string[] lines = File.ReadAllLines(BackupFile, Encoding.UTF8);
                int n = 0;
                foreach (string ln in lines)
                {
                    string[] p = ln.Split('=');
                    if (p.Length != 2) continue;
                    string[] xy = p[1].Split(',');
                    int idx, x, y;
                    if (xy.Length != 2) continue;
                    if (!int.TryParse(p[0], out idx) || !int.TryParse(xy[0], out x) || !int.TryParse(xy[1], out y)) continue;
                    if (SetPos(lv, idx, x, y)) n++;
                }
                try { File.Delete(BackupFile); } catch { }
                return n > 0;
            }
            catch { return false; }
        }

        static bool SetPos(IntPtr lv, int idx, int x, int y)
        {
            // MAKELPARAM 的 x/y 是有符号 16 位；副屏位于主屏左侧时桌面坐标可能为负
            if (x < -32768 || x > 32767 || y < -32768 || y > 32767) return false;
            try
            {
                IntPtr res;
                return Native.SendMessageTimeout(lv, LVM_SETITEMPOSITION, new IntPtr(idx), new IntPtr(Pack(x, y)), 0, 300, out res) != IntPtr.Zero;
            }
            catch { return false; }
        }

        // LVM_SETITEMPOSITION 的 lParam = MAKELPARAM(x, y)：低 16 位 x、高 16 位 y
        public static int Pack(int x, int y) { return (y << 16) | (x & 0xFFFF); }

        // 执行一次自动对齐。返回移动的图标数；-1 表示桌面 ListView 不可用或权限不足。
        public static int Apply()
        {
            return ApplyTo(FindListView());
        }

        public static int ApplyTo(IntPtr lv)
        {
            if (lv == IntPtr.Zero) return -1;
            // 桌面「自动排列图标」开启时，系统会自己排成网格且覆盖手动位置；此时不介入
            try { if ((Native.GetWindowLong(lv, Native.GWL_STYLE) & LVS_AUTOARRANGE) != 0) return 0; }
            catch { return -1; }
            uint pid;
            GetWindowThreadProcessId(lv, out pid);
            IntPtr proc = OpenProcess(PROCESS_VM_OPERATION | PROCESS_VM_READ | PROCESS_VM_WRITE, false, pid);
            if (proc == IntPtr.Zero) return -1;
            IntPtr remote = VirtualAllocEx(proc, IntPtr.Zero, 8, MEM_COMMIT, PAGE_READWRITE);
            if (remote == IntPtr.Zero) { CloseHandle(proc); return -1; }
            try
            {
                IntPtr res;
                if (Native.SendMessageTimeout(lv, LVM_GETITEMCOUNT, IntPtr.Zero, IntPtr.Zero, 0, 600, out res) == IntPtr.Zero) return -1;
                int n = res.ToInt32();
                if (n <= 0 || n > 500) return 0;
                Point[] cur = new Point[n];
                byte[] buf = new byte[8];
                for (int i = 0; i < n; i++)
                {
                    buf[0] = buf[1] = buf[2] = buf[3] = buf[4] = buf[5] = buf[6] = buf[7] = 0;
                    if (Native.SendMessageTimeout(lv, LVM_GETITEMPOSITION, new IntPtr(i), remote, 0, 300, out res) == IntPtr.Zero) return -1;
                    uint read;
                    if (!ReadProcessMemory(proc, remote, buf, 8, out read) || read < 8) return -1;
                    cur[i] = new Point(BitConverter.ToInt32(buf, 0), BitConverter.ToInt32(buf, 4));
                }
                // LVM_* 的坐标是 ListView 客户区坐标（桌面视图覆盖整个虚拟屏幕），
                // 格子/任务栏是屏幕坐标，统一减掉视图窗口原点再算排布。
                RECT wr;
                if (!GetWindowRect(lv, out wr)) return -1;
                int ox = wr.Left, oy = wr.Top;
                Rectangle client = new Rectangle(0, 0, wr.Right - wr.Left, wr.Bottom - wr.Top);
                List<Rectangle> blocks = Blocks();
                for (int i = 0; i < blocks.Count; i++)
                {
                    Rectangle r = blocks[i];
                    blocks[i] = new Rectangle(r.X - ox, r.Y - oy, r.Width, r.Height);
                }
                Rectangle wa = Screen.PrimaryScreen.WorkingArea;
                if (wa.Bottom - oy < client.Bottom)
                    blocks.Add(new Rectangle(0, wa.Bottom - oy, client.Width, client.Bottom - (wa.Bottom - oy)));
                Point[] dst = Plan(client, SpacingX, SpacingY, blocks, cur);
                SaveBackup(cur);
                int moved = 0;
                for (int i = 0; i < n; i++)
                    if (dst[i] != cur[i] && SetPos(lv, i, dst[i].X, dst[i].Y)) moved++;
                if (moved > 0) AppData.Log("桌面图标自动对齐：共 " + n + " 个，移动 " + moved + " 个");
                return moved;
            }
            catch (Exception ex) { AppData.Log("桌面图标对齐失败：" + ex.Message); return -1; }
            finally
            {
                VirtualFreeEx(proc, remote, 0, MEM_RELEASE);
                CloseHandle(proc);
            }
        }

        // 合并短时间内的多次变动（拖动/缩放/布局预设），延时执行一次，无常驻轮询
        public static void Schedule(int ms)
        {
            if (!AppData.DeskIconAutoAlign) return;
            try
            {
                if (pending == null)
                {
                    pending = new System.Windows.Forms.Timer();
                    pending.Tick += delegate
                    {
                        if (pending != null) { pending.Stop(); pending.Dispose(); pending = null; }
                        Apply();
                    };
                }
                pending.Stop();
                pending.Interval = Math.Max(200, ms);
                pending.Start();
            }
            catch { }
        }
        public static void Schedule() { Schedule(700); }
    }

    // ---------------------------------------------------------------- 图标缓存
    static class Icons
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct SHFILEINFO
        {
            public IntPtr hIcon;
            public int iIcon;
            public uint dwAttributes;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szDisplayName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string szTypeName;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr SHGetFileInfo(string path, uint attr, ref SHFILEINFO info, uint size, uint flags);

        [DllImport("shell32.dll")]
        static extern IntPtr SHGetFileInfo(IntPtr pidl, uint attr, ref SHFILEINFO info, uint size, uint flags);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern int SHParseDisplayName(string pszName, IntPtr pbc, out IntPtr ppidl, uint sfgaoIn, out uint psfgaoOut);

        [DllImport("ole32.dll")]
        static extern void CoTaskMemFree(IntPtr pv);

        [DllImport("user32.dll")]
        internal static extern bool DestroyIcon(IntPtr h);

        [DllImport("shell32.dll")]
        static extern int SHGetImageList(int iImageList, ref Guid riid, out IImageList ppv);

        [ComImport, Guid("46EB5926-582E-4017-9FDF-E8998DAA0950"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IImageList
        {
            [PreserveSig] int Add(IntPtr hbmImage, IntPtr hbmMask, ref int pi);
            [PreserveSig] int ReplaceIcon(int i, IntPtr hicon, ref int pi);
            [PreserveSig] int SetOverlayImage(int iImage, int iOverlay);
            [PreserveSig] int Replace(int i, IntPtr hbmImage, IntPtr hbmMask);
            [PreserveSig] int AddMasked(IntPtr hbmImage, int crMask, ref int pi);
            [PreserveSig] int Draw(IntPtr pimldp);
            [PreserveSig] int Remove(int i);
            [PreserveSig] int GetIcon(int i, int flags, ref IntPtr picon);
        }

        const uint SHGFI_ICON = 0x100, SHGFI_PIDL = 0x8, SHGFI_LARGEICON = 0x0, SHGFI_SMALLICON = 0x1, SHGFI_SYSICONINDEX = 0x4000;
        const uint FILE_ATTRIBUTE_DIRECTORY = 0x10;
        const int SHIL_SMALL = 0, SHIL_EXTRALARGE = 0x2, SHIL_JUMBO = 0x4, ILD_TRANSPARENT = 0x1;

        static readonly object cacheLock = new object();
        static Dictionary<string, Bitmap> cache = new Dictionary<string, Bitmap>();
        // 系统图标索引相同（同一文件夹图标、同一扩展名文档图标等）的文件共享一张已处理位图，
        // 避免 200 个文件夹/文档逐一套 256px 图标再缩放导致搜索和翻页卡顿。
        static Dictionary<int, Bitmap> sysCache = new Dictionary<int, Bitmap>();
        static string PathKey(string path, bool folder) { return (folder ? "D:" : "F:") + path.ToLowerInvariant(); }
        // 搜索里成百上千个普通文件夹/同扩展名文档图标完全一致：按「文件夹 / 扩展名」分组复用，
        // 不再对每个路径都调用一次 Shell 查询；exe、快捷方式等可能带独立图标的仍按路径缓存。
        public static string GroupKey(string path, bool folder)
        {
            if (folder) return "D:*";
            string ext = "";
            try { ext = Path.GetExtension(path); } catch { }
            if (string.IsNullOrEmpty(ext)) return null;
            ext = ext.ToLowerInvariant();
            switch (ext)
            {
                case ".exe": case ".lnk": case ".url": case ".ico":
                case ".scr": case ".cpl": case ".com": case ".pif":
                case ".cur": case ".ani": case ".appref-ms": case ".msc":
                    return null;
            }
            return "X:" + ext;
        }
        public static bool TryGetCached(string path, bool folder, out Bitmap bmp)
        {
            string key = PathKey(path, folder);
            string gk = GroupKey(path, folder);
            lock (cacheLock)
            {
                if (cache.TryGetValue(key, out bmp)) return true;
                if (gk != null && cache.TryGetValue(gk, out bmp)) { cache[key] = bmp; return true; }
                return false;
            }
        }

        // ImageList 的尺寸与 64px 图标不同：每次 Images.Add 都会让 WinForms 现场做一次缩放（约 0.5~1ms/张），
// 这里按「分组/路径 + 像素尺寸」缓存已缩放好的位图，添加时直接命中精确尺寸，不再重复缩放。
        static Dictionary<string, Bitmap> sizedCache = new Dictionary<string, Bitmap>();
        static Dictionary<string, Bitmap> placeholderCache = new Dictionary<string, Bitmap>();
        static string SizedKey(string path, bool folder, int size)
        {
            string gk = GroupKey(path, folder);
            return (gk ?? PathKey(path, folder)) + "@" + size;
        }
        static Bitmap ResizeExact(Bitmap src, int size)
        {
            if (src.Width == size && src.Height == size) return src;
            Bitmap dst = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(dst))
            {
                g.Clear(Color.Transparent);
                g.InterpolationMode = size <= 24 ? InterpolationMode.HighQualityBilinear : InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.CompositingQuality = CompositingQuality.HighQuality;
                g.DrawImage(src, new Rectangle(0, 0, size, size));
            }
            return dst;
        }
        public static Bitmap GetSized(string path, bool folder, int size)
        {
            string sk = SizedKey(path, folder, size);
            lock (cacheLock) { Bitmap hit; if (sizedCache.TryGetValue(sk, out hit)) return hit; }
            Bitmap baseBmp = Get(path, folder);
            Bitmap sized = ResizeExact(baseBmp, size);
            lock (cacheLock)
            {
                Bitmap existing;
                if (sizedCache.TryGetValue(sk, out existing)) return existing;
                sizedCache[sk] = sized;
                return sized;
            }
        }
        public static bool TryGetSizedCached(string path, bool folder, int size, out Bitmap bmp)
        {
            lock (cacheLock) return sizedCache.TryGetValue(SizedKey(path, folder, size), out bmp);
        }
        // 未命中缓存的图标先用同尺寸简洁占位图，后台提取完成后再替换，保证翻页不卡住 UI 线程
        public static Bitmap Placeholder(bool folder, int size)
        {
            string pk = (folder ? "D@" : "F@") + size;
            lock (cacheLock) { Bitmap hit; if (placeholderCache.TryGetValue(pk, out hit)) return hit; }
            int target = size;
            Bitmap bmp = new Bitmap(target, target, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            using (SolidBrush body = new SolidBrush(folder ? Color.FromArgb(190, 230, 184, 74) : Color.FromArgb(180, 150, 163, 184)))
            using (SolidBrush light = new SolidBrush(folder ? Color.FromArgb(210, 245, 208, 116) : Color.FromArgb(205, 225, 231, 242)))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                float w = target, h = target;
                if (folder)
                {
                    using (GraphicsPath tab = RoundedPath(new RectangleF(w * 0.10f, h * 0.22f, w * 0.42f, h * 0.18f), w * 0.05f))
                        g.FillPath(body, tab);
                    using (GraphicsPath front = RoundedPath(new RectangleF(w * 0.10f, h * 0.30f, w * 0.80f, h * 0.48f), w * 0.06f))
                    {
                        g.FillPath(body, front);
                        using (GraphicsPath inner = RoundedPath(new RectangleF(w * 0.15f, h * 0.34f, w * 0.70f, h * 0.32f), w * 0.04f))
                            g.FillPath(light, inner);
                    }
                }
                else
                {
                    using (GraphicsPath page = RoundedPath(new RectangleF(w * 0.24f, h * 0.14f, w * 0.52f, h * 0.72f), w * 0.05f))
                        g.FillPath(body, page);
                    g.FillRectangle(light, w * 0.30f, h * 0.56f, w * 0.38f, h * 0.04f);
                    g.FillRectangle(light, w * 0.30f, h * 0.65f, w * 0.30f, h * 0.04f);
                }
            }
            lock (cacheLock)
            {
                Bitmap existing;
                if (placeholderCache.TryGetValue(pk, out existing)) return existing;
                placeholderCache[pk] = bmp;
                return bmp;
            }
        }
        static GraphicsPath RoundedPath(RectangleF r, float rad)
        {
            GraphicsPath p = new GraphicsPath();
            float d = rad * 2;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        // 取图标非透明像素的包围盒：有些程序的大图标把小 glyph 画在帧角落、四周大片透明留白，
        // 不裁剪直接整帧缩放会导致图标被缩成角标。
        static Rectangle GlyphBounds(Bitmap b)
        {
            int minX = b.Width, minY = b.Height, maxX = -1, maxY = -1;
            // 搜索列表要一次提取几十上百个 256px 图标：用 LockBits 直接扫 Alpha，
            // 比逐像素 GetPixel 快两个数量级，避免首次打开搜索窗时界面长时间卡顿/花屏。
            BitmapData bd = null;
            try
            {
                bd = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                int stride = Math.Abs(bd.Stride);
                byte[] data = new byte[stride * b.Height];
                Marshal.Copy(bd.Scan0, data, 0, data.Length);
                for (int y = 0; y < b.Height; y++)
                {
                    int row = y * stride;
                    for (int x = 0; x < b.Width; x++)
                    {
                        if (data[row + x * 4 + 3] > 10)
                        {
                            if (x < minX) minX = x; if (x > maxX) maxX = x;
                            if (y < minY) minY = y; if (y > maxY) maxY = y;
                        }
                    }
                }
            }
            catch
            {
                minX = b.Width; minY = b.Height; maxX = -1; maxY = -1;
                for (int y = 0; y < b.Height; y++)
                    for (int x = 0; x < b.Width; x++)
                    {
                        if (b.GetPixel(x, y).A > 10)
                        {
                            if (x < minX) minX = x; if (x > maxX) maxX = x;
                            if (y < minY) minY = y; if (y > maxY) maxY = y;
                        }
                    }
            }
            finally
            {
                if (bd != null) { try { b.UnlockBits(bd); } catch { } }
            }
            if (maxX < 0) return new Rectangle(0, 0, b.Width, b.Height);
            return new Rectangle(minX, minY, maxX - minX + 1, maxY - minY + 1);
        }

        static Bitmap FromHIcon(IntPtr hIcon, int target)
        {
            using (Icon ic = Icon.FromHandle(hIcon))
            using (Bitmap src = ic.ToBitmap())
            {
                Rectangle bbox = GlyphBounds(src);
                using (Bitmap glyph = src.Clone(bbox, PixelFormat.Format32bppArgb))
                {
                    Bitmap bmp = new Bitmap(target, target, PixelFormat.Format32bppArgb);
                    using (Graphics g = Graphics.FromImage(bmp))
                    {
                        g.Clear(Color.Transparent);
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        g.CompositingQuality = CompositingQuality.HighQuality;
                        float scale = Math.Min((target * 0.9f) / glyph.Width, (target * 0.9f) / glyph.Height);
                        int dw = (int)(glyph.Width * scale);
                        int dh = (int)(glyph.Height * scale);
                        int dx = (target - dw) / 2;
                        int dy = (target - dh) / 2;
                        g.DrawImage(glyph, dx, dy, dw, dh);
                    }
                    return bmp;
                }
            }
        }

        public static Bitmap Get(string path, bool folder)
        {
            string key = PathKey(path, folder);
            string gk = GroupKey(path, folder);
            Bitmap cached;
            lock (cacheLock)
            {
                if (cache.TryGetValue(key, out cached)) return cached;
                if (gk != null && cache.TryGetValue(gk, out cached)) { cache[key] = cached; return cached; }
            }
            Bitmap bmp = null;
            // 列表/图标视图最大显示 40px（含 HiDPI），44px 逻辑尺寸已经足够清晰，无需先渲染 2 倍再缩
            int target = Math.Max(64, Dpi.S(44));
            int sysIdx = -1;
            bool fromSysIndex = false;

            // 先取 256×256 的系统大图标，按系统图标索引复用；缩小后比 32px 放大清晰得多
            try
            {
                SHFILEINFO info = new SHFILEINFO();
                SHGetFileInfo(path, 0, ref info, (uint)Marshal.SizeOf(info), SHGFI_SYSICONINDEX);
                sysIdx = info.iIcon;
                if (sysIdx >= 0)
                {
                    lock (cacheLock) sysCache.TryGetValue(sysIdx, out bmp);
                    if (bmp != null) fromSysIndex = true;
                }
                if (bmp == null && sysIdx >= 0)
                {
                    Guid iid = new Guid("46EB5926-582E-4017-9FDF-E8998DAA0950");
                    IImageList list;
                    IntPtr hIcon = IntPtr.Zero;
                    int hr = SHGetImageList(SHIL_JUMBO, ref iid, out list);
                    if (hr == 0 && list != null) list.GetIcon(sysIdx, ILD_TRANSPARENT, ref hIcon);
                    if (hIcon == IntPtr.Zero)
                    {
                        hr = SHGetImageList(SHIL_EXTRALARGE, ref iid, out list);
                        if (hr == 0 && list != null) list.GetIcon(sysIdx, ILD_TRANSPARENT, ref hIcon);
                    }
                    if (hIcon != IntPtr.Zero)
                    {
                        bmp = FromHIcon(hIcon, target);
                        DestroyIcon(hIcon);
                        if (bmp != null) fromSysIndex = true;
                    }
                }
            }
            catch { }

            if (bmp == null)
            {
                try
                {
                    SHFILEINFO info = new SHFILEINFO();
                    IntPtr h = SHGetFileInfo(path, 0, ref info, (uint)Marshal.SizeOf(info), SHGFI_ICON | SHGFI_LARGEICON);
                    if (info.hIcon != IntPtr.Zero)
                    {
                        bmp = FromHIcon(info.hIcon, target);
                        DestroyIcon(info.hIcon);
                    }
                }
                catch { }
            }

            if (bmp == null)
            {
                try
                {
                    Icon ic = folder ? SystemIcons.WinLogo : SystemIcons.Application;
                    bmp = new Bitmap(target, target);
                    using (Graphics g = Graphics.FromImage(bmp)) g.DrawIcon(ic, new Rectangle(0, 0, target, target));
                }
                catch { bmp = new Bitmap(target, target); }
            }
            lock (cacheLock)
            {
                if (gk != null && cache.TryGetValue(gk, out cached))
                {
                    cache[key] = cached;
                    return cached;
                }
                if (fromSysIndex && sysIdx >= 0 && !sysCache.ContainsKey(sysIdx)) sysCache[sysIdx] = bmp;
                if (gk != null) cache[gk] = bmp;
                if (!cache.ContainsKey(key)) cache[key] = bmp;
                else return cache[key];
            }
            return bmp;
        }

        // 取系统自带 16px 小图标（资源管理器同款），失败返回 null
        public static Bitmap SmallIcon(string path, bool folder)
        {
            if (string.IsNullOrEmpty(path)) return null;
            IntPtr pidl = IntPtr.Zero;
            bool pidlMode = path.StartsWith("::", StringComparison.Ordinal);
            try
            {
                SHFILEINFO info = new SHFILEINFO();
                uint flags = SHGFI_ICON | SHGFI_SMALLICON;
                if (pidlMode)
                {
                    uint outF;
                    int hr = SHParseDisplayName(path, IntPtr.Zero, out pidl, 0, out outF);
                    if (hr == 0 && pidl != IntPtr.Zero)
                        SHGetFileInfo(pidl, 0, ref info, (uint)Marshal.SizeOf(info), SHGFI_PIDL | flags);
                }
                else
                {
                    SHGetFileInfo(path, folder ? FILE_ATTRIBUTE_DIRECTORY : 0, ref info,
                        (uint)Marshal.SizeOf(info), flags);
                }
                if (info.hIcon != IntPtr.Zero)
                {
                    Bitmap bmp = FromHIcon(info.hIcon, 16);
                    DestroyIcon(info.hIcon);
                    return bmp;
                }
                // 拿不到图标句柄时，走系统小图标图像列表（虚拟文件夹：此电脑等）
                int iIcon;
                if (pidlMode)
                {
                    SHGetFileInfo(pidl, 0, ref info, (uint)Marshal.SizeOf(info), SHGFI_PIDL | SHGFI_SYSICONINDEX);
                }
                else
                {
                    SHGetFileInfo(path, 0, ref info, (uint)Marshal.SizeOf(info), SHGFI_SYSICONINDEX);
                }
                iIcon = info.iIcon;
                if (iIcon >= 0)
                {
                    Guid iid = new Guid("46EB5926-582E-4017-9FDF-E8998DAA0950");
                    IImageList list;
                    int hr = SHGetImageList(SHIL_SMALL, ref iid, out list);
                    if (hr == 0 && list != null)
                    {
                        IntPtr hi = IntPtr.Zero;
                        list.GetIcon(iIcon, ILD_TRANSPARENT, ref hi);
                        if (hi != IntPtr.Zero)
                        {
                            Bitmap bmp = FromHIcon(hi, 16);
                            DestroyIcon(hi);
                            return bmp;
                        }
                    }
                }
            }
            catch { }
            finally
            {
                if (pidl != IntPtr.Zero) CoTaskMemFree(pidl);
            }
            return null;
        }
    }

    // ---------------------------------------------------------------- 壁纸毛玻璃
    // 格子贴在桌面层，背后就是壁纸。把对应区域的壁纸取出来做降采样模糊，
    // 再按控件位置切片绘制，就能得到真正的“毛玻璃”而不是单纯调透明度。
    // 主题：深色 / 浅色 / 跟随系统
    static class Theme
    {
        public static bool Light;

        public static void Apply()
        {
            string t = AppData.ThemeName;
            if (t == "light") Light = true;
            else if (t == "dark") Light = false;
            else
            {
                object v = Microsoft.Win32.Registry.GetValue(
                    @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                    "AppsUseLightTheme", 0);
                Light = (v is int && (int)v == 1);
            }
        }

        public static Color Panel { get { return Light ? Color.FromArgb(240, 241, 243) : Color.FromArgb(17, 22, 31); } }
        // 背景不透明度因子（0..1）：透明度滑杆越大越透，背景越淡；全局作用于所有方格背景
        public static double Opacity
        {
            get { return Math.Max(0, Math.Min(100, 100 - AppData.Transparency)) / 100.0; }
        }
        // 格子底色不透明度：随透明度滑块变化，越透底色越淡，保证桌面图标可读
        public static int BgAlpha { get { return (int)(230 * Opacity); } }
        // 弹窗遮罩不透明度：同样跟随透明度设置
        public static int VeilAlpha { get { int op = 100 - AppData.Transparency; return (int)(op / 100.0 * 210); } }
        public static Color Text { get { return Light ? Color.FromArgb(31, 35, 41) : Color.FromArgb(238, 243, 250); } }
        // 格子是叠加在壁纸上的透明层，标题/条目文字固定用浅色配黑投影，不随面板浅色主题变黑
        public static Color GridText { get { return Color.FromArgb(238, 243, 250); } }
        public static Color GridHint { get { return Color.FromArgb(174, 185, 204); } }
        public static Color WindowBg { get { return Light ? Color.FromArgb(245, 246, 247) : Color.FromArgb(24, 28, 37); } }
        public static Color BarBg { get { return Light ? Color.FromArgb(240, 241, 243) : Color.FromArgb(18, 22, 30); } }
        // 顶部标题条：比下方工具条略微加深，两行有色差区分
        public static Color TopBar { get { return Light ? Color.FromArgb(236, 238, 241) : Color.FromArgb(13, 17, 25); } }
        public static Color FieldBg { get { return Light ? Color.FromArgb(255, 255, 255) : Color.FromArgb(34, 37, 46); } }
        public static Color RowBg { get { return Light ? Color.FromArgb(252, 252, 254) : Color.FromArgb(30, 33, 42); } }
        public static Color Hint { get { return Light ? Color.FromArgb(138, 144, 153) : Color.FromArgb(128, 138, 156); } }
        public static Color Placeholder { get { return Light ? Color.FromArgb(110, 118, 134) : Color.FromArgb(182, 192, 208); } }
        // 强调色（琥珀金）与浅底、描边
        public static Color Accent { get { return Light ? Color.FromArgb(201, 150, 43) : Color.FromArgb(224, 180, 84); } }
        public static Color AccentLight { get { return Light ? Color.FromArgb(251, 243, 226) : Color.FromArgb(52, 44, 24); } }
        public static Color Border { get { return Light ? Color.FromArgb(229, 230, 235) : Color.FromArgb(56, 60, 70); } }
        // 透明键色：格内中间区域用它垫底并被 TransparencyKey 抠成全透明，直接透出真实壁纸
        public static readonly Color Key = Color.FromArgb(255, 0, 255);
    }

    // 格格坞等级：按「实际使用天数」，22 级「群芳廿二品」，每级一枚独立花名徽记。
    // 名次 22 → 1 对应 Lv.1 → Lv.22；门槛天数沿用原有 22 级表，等级数量不变，且不再分小级。
    static class Level
    {
        // 徽记资源键：与 skins\levels_flower_v3 下的文件一一对应，倒序即「由低到高」
        public static readonly string[] Keys = {
            "wisteria", "multiflora", "pomegranate", "pear", "peach", "apricot", "wintersweet", "cotton_rose",
            "crape_myrtle", "crabapple", "magnolia", "herb_peony", "narcissus", "osmanthus", "orchid",
            "camellia", "azalea", "rose", "lotus", "chrysanthemum", "peony", "plum"
        };
        public static readonly string[] Names = {
            "紫藤", "蔷薇", "石榴花", "梨花", "桃花", "杏花", "腊梅", "木芙蓉",
            "紫薇", "海棠", "玉兰", "芍药", "水仙", "桂花", "兰花",
            "茶花", "杜鹃", "月季", "荷花", "菊花", "牡丹", "梅花"
        };
        public static readonly string[] NamesEn = {
            "Wisteria", "Multiflora Rose", "Pomegranate", "Pear Blossom", "Peach Blossom", "Apricot Blossom",
            "Wintersweet", "Cotton Rose", "Crape Myrtle", "Crabapple", "Yulan Magnolia", "Herbaceous Peony",
            "Narcissus", "Osmanthus", "Orchid", "Camellia", "Azalea", "Chinese Rose", "Lotus",
            "Chrysanthemum", "Peony", "Plum Blossom"
        };
        // 花语：四字为主，等级规则表「花语」列完整显示
        public static readonly string[] Meanings = {
            "深情依恋", "浪漫思念", "富贵多福", "纯真守候", "良缘美满", "温柔幸福",
            "高洁坚韧", "纤细荣华", "好运长久", "雅致相思", "高洁报恩", "情有独钟",
            "清雅自尊", "吉祥丰收", "高洁雅致", "谦逊可爱", "思乡热忱", "热情常在",
            "清白和美", "高洁长寿", "富贵圆满", "傲雪迎春"
        };
        public static readonly string[] MeaningsEn = {
            "Devotion", "Romance", "Blessing", "Pure love", "True love", "Gentle joy",
            "Fortitude", "Grace", "Good fortune", "Yearning", "Integrity", "Affection",
            "Self-respect", "Harvest joy", "Elegance", "Humility", "Nostalgia", "Constant warmth",
            "Purity", "Longevity", "Prosperity", "Resilience"
        };

        // 每一级的门槛（累计实际使用天数）：Lv.1 紫藤 起始，Lv.22 梅花 需 3650 天（约 10 年）
        public static readonly int[] Days = {
            0, 2, 10,
            26, 52, 90,
            142, 210, 296,
            400, 526, 672,
            842, 1038, 1260,
            1508, 1786, 2094,
            2432, 2802, 3206,
            3650
        };

        public static int Count { get { return Days.Length; } }

        // 兼容旧调用：现在每一级即一个独立徽记，不再有段位 / 小级
        public static int TierOf(int i)
        {
            if (i < 0) i = 0;
            if (i >= Days.Length) i = Days.Length - 1;
            return i;
        }
        public static int SubOf(int i) { return -1; }

        // 约合时长：由门槛天数直接推算，避免手写与数据对不上
        public static string ApproxText(int i)
        {
            if (i < 0 || i >= Days.Length) i = 0;
            bool en = AppData.Lang == "en";
            int d = Days[i];
            if (i == 0) return en ? "Start" : "起始";
            if (d < 14) return en ? d + " days" : d + " 天";
            if (d < 60)
            {
                int w = (int)Math.Round(d / 7.0); if (w < 1) w = 1;
                return en ? "~" + w + " weeks" : "约 " + w + " 周";
            }
            if (d < 365)
            {
                int m = (int)Math.Round(d / 30.44); if (m < 1) m = 1;
                return en ? "~" + m + " months" : "约 " + m + " 个月";
            }
            double y = d / 365.25;
            string ys = y.ToString(y < 10 ? "0.#" : "0", System.Globalization.CultureInfo.InvariantCulture);
            return en ? "~" + ys + " years" : "约 " + ys + " 年";
        }

        public static int Need(int i) { return (i < 0 || i >= Days.Length) ? 0 : Days[i]; }

        public static int SpanTo(int i)
        {
            if (i <= 0 || i >= Days.Length) return 0;
            return Days[i] - Days[i - 1];
        }

        static Dictionary<string, Bitmap> _cache = new Dictionary<string, Bitmap>();
        static Dictionary<string, Bitmap> _cacheS = new Dictionary<string, Bitmap>();

        public static int IndexOf(int days)
        {
            int r = 0;
            for (int i = 0; i < Days.Length; i++) if (days >= Days[i]) r = i;
            return r;
        }

        // 等级唯一权威来源：签名账本里的实际使用天数（AppData.LevelDays 只是它的只读镜像）；
// 等级加速包产生的加成天数来自独立签名账本 bonus.ggdat，不修改 level.ggdat 原始天数。
        public static int Index() { return IndexOf(Math.Max(0, EffectiveDays())); }
        public static int EffectiveDays()
        {
            int bonus = 0;
            try { bonus = Rewards.BonusDays(); } catch { }
            return Math.Max(0, AppData.LevelDays) + bonus;
        }

        public static string Name(int i)
        {
            if (i < 0 || i >= Names.Length) i = 0;
            return AppData.Lang == "en" ? NamesEn[i] : Names[i];
        }

        public static string Meaning(int i)
        {
            if (i < 0 || i >= Meanings.Length) i = 0;
            return AppData.Lang == "en" ? MeaningsEn[i] : Meanings[i];
        }

        // 每一级一枚独立徽记
        public static string Key(int i)
        {
            if (i < 0 || i >= Keys.Length) i = 0;
            return Keys[i];
        }

        // 使用天数达到门槛即「获得」该级徽章
        public static bool IsUnlocked(int i) { return i >= 0 && i < Count && i <= Index(); }

        // 佩戴：默认佩戴已获得的最高等级徽章；BadgeWorn=-1 表示跟随最高等级
        public static int WornIndex()
        {
            int cur = Index();
            int w = AppData.BadgeWorn;
            if (w < 0 || w > cur || !IsUnlocked(w)) return cur;
            return w;
        }

        public static string WornName() { return Name(WornIndex()); }

        // Lv.3 水仙
        public static string Title()
        {
            int i = Index();
            return "Lv." + (i + 1) + " " + Name(i);
        }

        public static int DaysToNext()
        {
            int i = Index();
            if (i >= Days.Length - 1) return -1;
            return Math.Max(0, Days[i + 1] - EffectiveDays());
        }

        public static float Progress()
        {
            int i = Index();
            if (i >= Days.Length - 1) return 1f;
            int span = Math.Max(1, Days[i + 1] - Days[i]);
            float v = (EffectiveDays() - Days[i]) / (float)span;
            return Math.Max(0f, Math.Min(1f, v));
        }

        public static string NextName()
        {
            int i = Index();
            return i >= Days.Length - 1 ? "" : Name(i + 1);
        }

        public static string Tip()
        {
            int i = Index();
            int n = DaysToNext();
            bool en = AppData.Lang == "en";
            string worn = en ? "\nWearing: " + WornName() : "\n当前佩戴：" + WornName();
            int bonus = 0;
            try { bonus = Rewards.BonusDays(); } catch { }
            if (en)
            {
                string e = "GeGeWu " + Title() + " · " + AppData.LevelDays + " days used";
                if (bonus > 0) e += " + " + bonus + " boost days";
                if (n > 0) e += "\n" + n + " days to " + Name(i + 1);
                else if (n == 0) e += "\nPromotes to " + Name(i + 1) + " tomorrow";
                return e + worn;
            }
            string s = "格格坞 " + Title() + " · 实际使用 " + AppData.LevelDays + " 天";
            if (bonus > 0) s += " + 加速 " + bonus + " 天";
            if (n > 0) s += "\n距 " + Name(i + 1) + " 还需 " + n + " 天";
            else if (n == 0) s += "\n明天即可升到 " + Name(i + 1);
            return s + worn;
        }

        // 18-24px 小尺寸：直接用专门的小图资源，避免 96px 缩到 20px 糊掉
        public static Bitmap BadgeSmall(int size)
        {
            return BadgeSmallOf(WornIndex(), size);
        }

        public static Bitmap BadgeSmallOf(int i, int size)
        {
            string tk = Key(i);
            string key = tk + "_s" + size;
            Bitmap b;
            if (_cacheS.TryGetValue(key, out b)) return b;
            b = LoadBadge("lvls_" + tk + ".png", size);
            _cacheS[key] = b;
            return b;
        }

        public static Bitmap Badge(int size) { return BadgeOf(WornIndex(), size); }

        // 指定等级的徽章，用于升级规则表 / 徽章墙
        public static Bitmap BadgeOf(int i, int size)
        {
            if (i < 0 || i >= Days.Length) i = 0;
            string tk = Key(i);
            string key = tk + "_" + size;
            Bitmap b;
            if (_cache.TryGetValue(key, out b)) return b;
            b = LoadBadge("lvl_" + tk + ".png", size);
            _cache[key] = b;
            return b;
        }

        static Bitmap LoadBadge(string res, int size)
        {
            try
            {
                System.Reflection.Assembly asm = System.Reflection.Assembly.GetExecutingAssembly();
                using (Stream st = asm.GetManifestResourceStream(res))
                {
                    if (st == null) return null;
                    using (Bitmap src = new Bitmap(st))
                    {
                        Bitmap b = new Bitmap(size, size, PixelFormat.Format32bppArgb);
                        using (Graphics g = Graphics.FromImage(b))
                        {
                            g.Clear(Color.Transparent);
                            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                            g.SmoothingMode = SmoothingMode.AntiAlias;
                            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                            g.DrawImage(src, 0, 0, size, size);
                        }
                        return b;
                    }
                }
            }
            catch { return null; }
        }

        // 作为软件 logo 用：返回全新副本，调用方可以安全 Dispose
        public static Bitmap LogoBitmap(int size)
        {
            Bitmap src = BadgeOf(WornIndex(), size);
            if (src == null) return null;
            Bitmap b = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(b))
            {
                g.Clear(Color.Transparent);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(src, 0, 0, size, size);
            }
            return b;
        }
    }

    // 等级数据保险箱：等级只由「实际使用天数」决定。
    // 天数账本 = 每日戳的 HMAC 链 + 整包签名（data\level.ggdat），改 settings.ini 的 levelDays、
    // 改 gege.db 里某个字段或执行一条 SQL 都不会改变等级；换机 / 重装靠导出包里的账本恢复。
    static class LevelVault
    {
        const string Magic = "GGWU-LVL1";
        const string Seed = "GGWU-SEED-2026-OLIVE";
        static readonly List<string> dates = new List<string>();
        static readonly List<string> chain = new List<string>();
        public static int Days = 1;
        public static string First = "";
        public static string Last = "";
        static bool ready = false;
        static bool testMode = false;

        public static string FilePath { get { return Path.Combine(AppData.DataRoot, "level.ggdat"); } }

        // 运行期拼装密钥，避免以单个明文常量出现在文件 / 资源里
        static byte[] Secret()
        {
            byte[] k = new byte[32];
            for (int i = 0; i < k.Length; i++) k[i] = (byte)(0x5A ^ (i * 7));
            string[] parts = { "GeGeWu", "LevelVault", "BaiGe", "Olive", "2026", "0x5A3C", "QunFang" };
            foreach (string p in parts)
            {
                byte[] b = Encoding.UTF8.GetBytes(p);
                for (int j = 0; j < b.Length; j++) k[(j * 3 + b.Length) % k.Length] ^= (byte)(b[j] ^ (j * 13));
            }
            return k;
        }

        static string Hex(byte[] b)
        {
            StringBuilder sb = new StringBuilder(b.Length * 2);
            for (int i = 0; i < b.Length; i++) sb.Append(b[i].ToString("x2", System.Globalization.CultureInfo.InvariantCulture));
            return sb.ToString();
        }

        public static string Mac(string text)
        {
            using (HMACSHA1 h = new HMACSHA1(Secret()))
                return Hex(h.ComputeHash(Encoding.UTF8.GetBytes(text)));
        }

        public static string Sha(string text)
        {
            using (SHA1Managed h = new SHA1Managed())
                return Hex(h.ComputeHash(Encoding.UTF8.GetBytes(text)));
        }

        static string Token(string prev, string date) { return Mac(prev + "|" + date).Substring(0, 16); }

        static string DatesText() { return string.Join(";", dates.ToArray()); }
        static string ChainText() { return string.Join(";", chain.ToArray()); }

        static string Canonical(string first, string last, string ds, string cs)
        {
            return Magic + "\nfirst=" + first + "\nlast=" + last + "\ndates=" + ds + "\nchain=" + cs;
        }

        static string Blob(string first, string last, string ds, string cs, string sig)
        {
            return Magic + "\n" +
                   "first=" + first + "\n" +
                   "last=" + last + "\n" +
                   "dates=" + ds + "\n" +
                   "chain=" + cs + "\n" +
                   "sig=" + sig + "\n";
        }

        public static string CurrentBlob()
        {
            return Blob(First, Last, DatesText(), ChainText(), Mac(Canonical(First, Last, DatesText(), ChainText())));
        }

        // 校验一份账本（导出包里的 level.ggdat 在落地前先过这一关）
        public static bool ValidateBlob(string text, out int days)
        {
            days = 0;
            try
            {
                string[] lines = text.Replace("\r\n", "\n").Split('\n');
                if (lines.Length == 0 || lines[0] != Magic) return false;
                string first = "", last = "", ds = "", cs = "", sig = "";
                for (int i = 1; i < lines.Length; i++)
                {
                    string[] p = lines[i].Split(new char[] { '=' }, 2);
                    if (p.Length != 2) continue;
                    if (p[0] == "first") first = p[1];
                    else if (p[0] == "last") last = p[1];
                    else if (p[0] == "dates") ds = p[1];
                    else if (p[0] == "chain") cs = p[1];
                    else if (p[0] == "sig") sig = p[1];
                }
                if (sig.Length != 40 || Mac(Canonical(first, last, ds, cs)) != sig) return false;
                string[] dd = ds.Length == 0 ? new string[0] : ds.Split(';');
                string[] cc = cs.Length == 0 ? new string[0] : cs.Split(';');
                if (dd.Length == 0 || dd.Length != cc.Length) return false;
                DateTime firstD;
                if (!DateTime.TryParse(first, out firstD)) return false;
                if (last != dd[dd.Length - 1] || first != dd[0]) return false;
                string prev = Seed;
                string today = DateTime.Now.ToString("yyyy-MM-dd");
                for (int i = 0; i < dd.Length; i++)
                {
                    if (dd[i].Length != 10 || string.CompareOrdinal(dd[i], today) > 0) return false;
                    if (i > 0 && string.CompareOrdinal(dd[i], dd[i - 1]) <= 0) return false;
                    if (Token(prev, dd[i]) != cc[i]) return false;
                    prev = cc[i];
                }
                int cap = (DateTime.Now.Date - firstD.Date).Days + 1;
                if (cap < 1) cap = 1;
                days = Math.Min(dd.Length, cap);
                return true;
            }
            catch { return false; }
        }

        static bool LoadFile()
        {
            try
            {
                if (!File.Exists(FilePath)) return false;
                string text = File.ReadAllText(FilePath, Encoding.UTF8);
                string[] lines = text.Replace("\r\n", "\n").Split('\n');
                if (lines.Length == 0 || lines[0] != Magic) return false;
                string first = "", last = "", ds = "", cs = "", sig = "";
                for (int i = 1; i < lines.Length; i++)
                {
                    string[] p = lines[i].Split(new char[] { '=' }, 2);
                    if (p.Length != 2) continue;
                    if (p[0] == "first") first = p[1];
                    else if (p[0] == "last") last = p[1];
                    else if (p[0] == "dates") ds = p[1];
                    else if (p[0] == "chain") cs = p[1];
                    else if (p[0] == "sig") sig = p[1];
                }
                int d;
                if (!ValidateBlob(text, out d)) return false;
                First = first; Last = last;
                dates.Clear(); dates.AddRange(ds.Split(';'));
                chain.Clear(); chain.AddRange(cs.Split(';'));
                Days = d;
                return true;
            }
            catch { return false; }
        }

        static void SaveFile()
        {
            if (testMode) return;
            try
            {
                string dir = AppData.DataRoot;
                if (string.IsNullOrEmpty(dir)) return;
                Directory.CreateDirectory(dir);
                File.WriteAllText(FilePath, CurrentBlob(), Encoding.UTF8);
            }
            catch { }
        }

        // 每天首次启动记一天：不补记空白日，按「实际使用天数」计算
        static void Touch()
        {
            string today = DateTime.Now.ToString("yyyy-MM-dd");
            if (dates.Count == 0)
            {
                First = today; Last = today;
                dates.Add(today);
                chain.Add(Token(Seed, today));
            }
            else if (string.CompareOrdinal(today, Last) > 0)
            {
                dates.Add(today);
                chain.Add(Token(chain[chain.Count - 1], today));
                Last = today;
            }
            DateTime firstD;
            int cap = 1;
            if (DateTime.TryParse(First, out firstD)) cap = Math.Max(1, (DateTime.Now.Date - firstD.Date).Days + 1);
            Days = Math.Max(1, Math.Min(dates.Count, cap));
        }

        // 老版本 settings.ini 的 levelDays 只在「本机首次升级到带账本的版本、且账本不存在时」迁移一次。
        // 迁移值按 levelFirst ~ 今天的自然日数封顶；迁移后 levelDays 永久失效。
        static void MigrateLegacy()
        {
            try
            {
                string sf = AppData.SetFile;
                if (string.IsNullOrEmpty(sf) || !File.Exists(sf)) return;
                string first = "";
                int days = 0;
                foreach (string raw in File.ReadAllLines(sf, Encoding.UTF8))
                {
                    string[] p = raw.Split(new char[] { '=' }, 2);
                    if (p.Length != 2) continue;
                    if (p[0].Trim() == "levelFirst") first = p[1].Trim();
                    else if (p[0].Trim() == "levelDays") { int v; if (int.TryParse(p[1].Trim(), out v)) days = v; }
                }
                DateTime fd;
                if (days < 1 || !DateTime.TryParse(first, out fd)) return;
                int span = (DateTime.Now.Date - fd.Date).Days + 1;
                if (span < 1) span = 1;
                int n = Math.Min(days, span);
                if (n < 1) return;
                DateTime d0 = DateTime.Now.Date.AddDays(-(n - 1));
                First = d0.ToString("yyyy-MM-dd");
                Last = DateTime.Now.ToString("yyyy-MM-dd");
                string prev = Seed;
                for (int i = 0; i < n; i++)
                {
                    string date = d0.AddDays(i).ToString("yyyy-MM-dd");
                    string tok = Token(prev, date);
                    dates.Add(date); chain.Add(tok); prev = tok;
                }
                try { AppData.Log("等级账本迁移：levelDays=" + days + " → " + n + " 天"); } catch { }
            }
            catch { }
        }

        public static void Init()
        {
            if (ready || testMode) { if (ready && !testMode) { Touch(); SaveFile(); } return; }
            ready = true;
            dates.Clear(); chain.Clear();
            First = ""; Last = ""; Days = 1;
            if (!LoadFile() && !File.Exists(FilePath)) MigrateLegacy();   // 账本被改动 → 视为新用户，不再回退到 levelDays
            Touch();
            SaveFile();
        }

        // 导入用户数据后重新加载账本
        public static void Reload()
        {
            ready = false; testMode = false;
            Init();
        }

        // 仅供界面截图 / 布局探针在进程内伪造天数，绝不落盘
        public static void OverrideForTest(int d)
        {
            testMode = true; ready = false;
            Days = Math.Max(1, d);
        }
    }

    // 用户数据导出包 v2：data 目录 + 自定义头像 + 签名账本，口令加密（PBKDF2-HMAC-SHA256 → AES-256-CBC + HMAC-SHA256）
    // 包内每文件带 SHA1；导入必须输入导出时的口令，口令错误/篡改统一提示「口令错误或数据包无效」；
    // 导入成功后记录包 ID（Root\imported_packs.txt），同一数据包在本机不能重复导入。
    static class UserDataPack
    {
        const long MaxFile = 24L * 1024 * 1024;

        static bool Skip(string rel)
        {
            string n = Path.GetFileName(rel).ToLowerInvariant();
            if (n.EndsWith(".bak") || n.Contains(".bak_") || n.EndsWith(".tmp") || n.EndsWith(".log")) return true;
            if (n.StartsWith("~$")) return true;
            return false;
        }

        static UserDataFile MakeItem(string name, byte[] bytes)
        {
            UserDataFile it = new UserDataFile();
            it.Name = name;
            it.Base64 = Convert.ToBase64String(bytes);
            it.Sha1 = UserDataPackage.Sha1Hex(it.Base64);
            return it;
        }

        static List<UserDataFile> Collect(out int skipped)
        {
            List<UserDataFile> r = new List<UserDataFile>();
            skipped = 0;
            string root = AppData.DataRoot;
            if (!string.IsNullOrEmpty(root) && Directory.Exists(root))
            {
                string[] all = Directory.GetFiles(root, "*", SearchOption.AllDirectories);
                Array.Sort(all, StringComparer.OrdinalIgnoreCase);
                foreach (string full in all)
                {
                    string rel = full.Substring(root.Length).TrimStart('\\', '/').Replace('\\', '/');
                    if (Skip(rel) || !UserDataPackage.SafeName(rel)) { skipped++; continue; }
                    try
                    {
                        FileInfo fi = new FileInfo(full);
                        if (fi.Length > MaxFile) { skipped++; continue; }
                        r.Add(MakeItem(rel, File.ReadAllBytes(full)));
                    }
                    catch { skipped++; }
                }
            }
            // 账本必须来自运行时权威数据，避免导出到一半被并发改写
            bool hasLedger = false;
            byte[] ledger = Encoding.UTF8.GetBytes(LevelVault.CurrentBlob());
            for (int i = 0; i < r.Count; i++)
                if (r[i].Name == "level.ggdat") { r[i] = MakeItem("level.ggdat", ledger); hasLedger = true; break; }
            if (!hasLedger) r.Add(MakeItem("level.ggdat", ledger));

            // 自定义头像保存在安装目录或 Root\avatars，不在 data 里：导出为包内独立条目 profile/avatar.png
            try
            {
                string av = AppData.CsAvatar;
                if (!string.IsNullOrEmpty(av) && File.Exists(av))
                {
                    FileInfo afi = new FileInfo(av);
                    if (afi.Length <= MaxFile)
                    {
                        for (int i = r.Count - 1; i >= 0; i--) if (r[i].Name == UserDataApply.AvatarName) r.RemoveAt(i);
                        r.Add(MakeItem(UserDataApply.AvatarName, File.ReadAllBytes(av)));
                    }
                }
            }
            catch { skipped++; }
            return r;
        }

        public static string Export(string path, string password, out string summary)
        {
            if (string.IsNullOrEmpty(password) || password.Trim().Length < 4) throw new ArgumentException("迁移口令至少 4 位");
            int skipped;
            List<UserDataFile> items = Collect(out skipped);
            string id = UserDataPackage.NewId();
            string ts = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            string plain = UserDataPackage.Build(id, ts, items);
            string err;
            string text = UserDataCrypto.EncryptPackage(password.Trim(), plain, out err);
            if (text == null) throw new Exception("加密失败：" + err);
            File.WriteAllText(path, text, Encoding.UTF8);
            bool en = AppData.Lang == "en";
            summary = (en ? "Files: " : "文件数：") + items.Count
                    + (en ? " · Actual usage days: " : " · 实际使用天数：") + AppData.LevelDays
                    + (en ? " · Password encrypted" : " · 已启用迁移口令加密")
                    + (skipped > 0 ? (en ? " · Skipped: " : " · 跳过：") + skipped : "");
            return text;
        }

        public class Preview
        {
            public string Id = "";
            public string Time = "";
            public int Files = 0;
            public long Bytes = 0;
            public int Days = 0;
            public bool HasAvatar = false;
            public UserDataPackage Package;
        }

        public static bool IsLegacyFile(string path)
        {
            try
            {
                string head = "";
                using (StreamReader sr = new StreamReader(path, Encoding.UTF8, true))
                {
                    char[] buf = new char[32];
                    int n = sr.Read(buf, 0, buf.Length);
                    head = new string(buf, 0, n);
                }
                return head.Replace("\r\n", "\n").TrimStart('\uFEFF').StartsWith(UserDataCrypto.LegacyMagic);
            }
            catch { return false; }
        }

        // 口令解密并校验整包：错误/篡改统一返回「口令错误或数据包无效」
        public static Preview Parse(string path, string password, out string error)
        {
            error = "";
            try
            {
                string text = File.ReadAllText(path, Encoding.UTF8);
                if (UserDataCrypto.LooksLegacy(text)) { error = "旧版明文数据包已停用"; return null; }
                string derr;
                string plain = UserDataCrypto.DecryptPackage(password, text, out derr);
                if (plain == null) { error = UserDataCrypto.BadMessage; return null; }
                string perr;
                UserDataPackage pkg = UserDataPackage.Parse(plain, out perr);
                if (pkg == null) { error = UserDataCrypto.BadMessage; return null; }
                Preview pv = new Preview();
                pv.Id = pkg.Id; pv.Time = pkg.Time; pv.Package = pkg; pv.Files = pkg.Files.Count;
                bool hasLedger = false;
                foreach (UserDataFile f in pkg.Files)
                {
                    try { pv.Bytes += Convert.FromBase64String(f.Base64).Length; } catch { }
                    if (f.Name == UserDataApply.AvatarName) pv.HasAvatar = true;
                    if (f.Name == "level.ggdat")
                    {
                        string blob = Encoding.UTF8.GetString(Convert.FromBase64String(f.Base64));
                        int d;
                        if (!LevelVault.ValidateBlob(blob, out d)) { error = UserDataCrypto.BadMessage; return null; }
                        pv.Days = d;
                        hasLedger = true;
                    }
                }
                if (!hasLedger) { error = UserDataCrypto.BadMessage; return null; }
                return pv;
            }
            catch { error = UserDataCrypto.BadMessage; return null; }
        }

        public static bool IsUsed(Preview pv) { return pv != null && UserDataApply.IsUsed(AppData.Root, pv.Id); }

        public static void Apply(Preview pv, out string note)
        {
            bool en = AppData.Lang == "en";
            string backup = UserDataApply.Backup(AppData.Root, AppData.DataRoot);
            int failed; bool avatar;
            UserDataApply.ApplyFiles(pv.Package, AppData.Root, AppData.DataRoot, out failed, out avatar);
            if (failed == 0) UserDataApply.MarkUsed(AppData.Root, pv.Id);
            LevelVault.Reload();
            try { GgDb.Reload(); } catch { }
            try { AppData.LoadSettings(); } catch { }
            note = (en ? "Restored " : "已恢复 ") + pv.Files
                 + (en ? " files" : " 个文件")
                 + (en ? " · Actual usage days: " : " · 实际使用天数：") + AppData.LevelDays
                 + (avatar ? (en ? " · Custom avatar restored" : " · 自定义头像已恢复") : "");
            if (failed > 0) note += (en ? " · Failed: " : " · 失败：") + failed;
            if (!string.IsNullOrEmpty(backup)) note += (en ? "\nBackup: " : "\n原数据备份：") + backup;
        }
    }

    // 等级进度条：圆角底 + 段位色填充，通用页使用
    class LevelMeter : Control
    {
        public float Value;
        public LevelMeter()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
            Height = Dpi.S(8);
            BackColor = Color.Transparent;
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath bg = BubblePanel.RoundRect(r, Height / 2))
            using (SolidBrush b = new SolidBrush(Theme.Light ? Color.FromArgb(230, 232, 237) : Color.FromArgb(54, 59, 70)))
                g.FillPath(b, bg);
            int w = (int)Math.Round((Width - 1) * Math.Max(0f, Math.Min(1f, Value)));
            if (w > 2)
            {
                Rectangle fr = new Rectangle(0, 0, w, Height - 1);
                using (GraphicsPath fp = BubblePanel.RoundRect(fr, Height / 2))
                using (LinearGradientBrush lb = new LinearGradientBrush(fr, Theme.Accent, Color.FromArgb(255, 126, 92, 255), LinearGradientMode.Horizontal))
                    g.FillPath(lb, fp);
            }
        }
    }

    // 等级规则表：逐行画出 22 级（群芳廿二品）的花语、累计登录门槛与升级跨度
    class LevelRulesGrid : Control
    {
        const int RowH = 32;

        public LevelRulesGrid()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.UserPaint, true);
            BackColor = Theme.FieldBg;
        }

        // 四列左边界，表头与行共用，避免对不齐
        public static int[] Columns()
        {
            return new int[] { Dpi.S(12), Dpi.S(196), Dpi.S(324), Dpi.S(452) };
        }

        public static int ContentHeight() { return Dpi.S(RowH) * Level.Count + Dpi.S(2); }

        public static int RowPixelHeight() { return Dpi.S(RowH); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            bool en = AppData.Lang == "en";
            int rowH = Dpi.S(RowH);
            int[] cx = Columns();
            int cur = Level.Index();

            using (Font nf = new Font("Microsoft YaHei", 9.5f))
            using (Font nb = new Font("Microsoft YaHei", 9.5f, FontStyle.Bold))
            using (Font sf = new Font("Microsoft YaHei", 8.5f))
            {
                for (int row = 0; row < Level.Count; row++)
                {
                    int i = Level.Count - 1 - row;   // 等级由高到低：Lv.22 → Lv.1
                    int y = row * rowH;
                    bool on = i == cur;
                    bool tierTop = false;   // 22 级各自独立，不再分段位 / 小级

                    if (on)
                    {
                        using (SolidBrush bg = new SolidBrush(Theme.AccentLight))
                            g.FillRectangle(bg, 0, y, Width, rowH - Dpi.S(1));
                        using (SolidBrush bar = new SolidBrush(Theme.Accent))
                            g.FillRectangle(bar, 0, y, Dpi.S(3), rowH - Dpi.S(1));
                    }
                    else
                    {
                        // 每个段位一组，组首行上方加一条稍深的分隔线
                        using (Pen p = new Pen(tierTop ? Theme.Border : Theme.Border, tierTop ? 1.4f : 1f))
                            g.DrawLine(p, 0, y + rowH - Dpi.S(1), Width, y + rowH - Dpi.S(1));
                    }

                    Bitmap bmp = Level.BadgeOf(i, Dpi.S(22));
                    if (bmp != null) g.DrawImage(bmp, cx[0] + Dpi.S(2), y + Dpi.S(5), Dpi.S(22), Dpi.S(22));

                    using (SolidBrush tb = new SolidBrush(on ? Theme.Accent : Theme.Text))
                    using (SolidBrush hb = new SolidBrush(on ? Theme.Accent : Theme.Hint))
                    {
                        int indent = tierTop ? 0 : Dpi.S(10);
                        g.DrawString("Lv." + (i + 1) + " " + Level.Name(i), tierTop || on ? nb : nf, tb,
                            cx[0] + Dpi.S(30) + indent, y + Dpi.S(7));
                        g.DrawString(Level.Meaning(i), sf, tb, cx[1], y + Dpi.S(8));
                        g.DrawString(Level.Days[i] + (en ? " days" : " 天"), nf, tb, cx[2], y + Dpi.S(7));
                        string last = i == 0 ? (en ? "Starting level" : "起始等级")
                            : (en ? "+ " : "再登录 ") + Level.SpanTo(i) + (en ? " days" : " 天");
                        g.DrawString(last, sf, hb, cx[3], y + Dpi.S(8));
                    }
                }
            }
        }
    }

    // 规则表表头：固定在滚动区上方，滚动时不跟着走
    class LevelRulesHead : Control
    {
        public LevelRulesHead()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.UserPaint, true);
            BackColor = Theme.FieldBg;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            bool en = AppData.Lang == "en";
            int[] cx = LevelRulesGrid.Columns();
            using (Font hf = new Font("Microsoft YaHei", 9f, FontStyle.Bold))
            using (SolidBrush hb = new SolidBrush(Theme.Hint))
            {
                string[] heads = en
                    ? new string[] { "Level", "Meaning", "Total login", "To this level" }
                    : new string[] { "等级", "花语", "累计登录", "升到此级还需" };
                for (int c = 0; c < 4; c++) g.DrawString(heads[c], hf, hb, cx[c], Dpi.S(4));
            }
            using (Pen line = new Pen(Theme.Border, 1))
                g.DrawLine(line, 0, Height - Dpi.S(2), Width, Height - Dpi.S(2));
        }
    }

    // 偏好设置 → 通用 → 等级卡片「查看升级规则」弹出的规则说明
    // 徽章墙：22 枚花名徽记，使用天数达到门槛即获得，可自由佩戴已获得的任意一枚
    class BadgeForm : Form
    {
        const int Cols = 6;
        int cellW, cellH, gapX, gapY, leftPad, topPad;
        Panel canvas;
        Label info;

        public BadgeForm()
        {
            bool en = AppData.Lang == "en";
            Text = en ? "My badges" : "我的徽章";
            Icon = Ui.AppIcon();
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MinimizeBox = false; MaximizeBox = false; ShowInTaskbar = false;
            Font = new Font("Microsoft YaHei", 9f);
            Ui.ApplyDialogStyle(this);
            ForeColor = Theme.Text;
            ClientSize = new Size(Dpi.S(660), Dpi.S(640));

            cellW = Dpi.S(96); cellH = Dpi.S(108);
            gapX = Dpi.S(8); gapY = Dpi.S(8);
            leftPad = Dpi.S(20); topPad = Dpi.S(10);
            int rows = (Level.Count + Cols - 1) / Cols;

            Label title = new Label();
            title.Text = en ? "Unlocked by actual usage days · click an unlocked badge to wear it"
                            : "按实际使用天数解锁 · 点击已获得的徽章即可佩戴";
            title.ForeColor = Theme.Hint;
            title.Font = new Font("Microsoft YaHei", 9f);
            title.SetBounds(Dpi.S(20), Dpi.S(12), Dpi.S(620), Dpi.S(22));
            Controls.Add(title);

            canvas = new Panel();
            canvas.SetBounds(leftPad, Dpi.S(40), Cols * cellW + (Cols - 1) * gapX + Dpi.S(2),
                             rows * cellH + (rows - 1) * gapY + Dpi.S(2));
            canvas.BackColor = Color.Transparent;
            canvas.Paint += delegate(object s0, PaintEventArgs e) { PaintCells(e.Graphics); };
            canvas.MouseClick += delegate(object s0, MouseEventArgs e) { ClickCell(e.X, e.Y); };
            canvas.Cursor = Cursors.Hand;
            Controls.Add(canvas);

            int iy = canvas.Bottom + Dpi.S(10);
            info = new Label();
            info.ForeColor = Theme.Text;
            info.Font = new Font("Microsoft YaHei", 9.5f, FontStyle.Bold);
            info.SetBounds(Dpi.S(20), iy, Dpi.S(620), Dpi.S(24));
            Controls.Add(info);

            Label hint = new Label();
            hint.Text = en ? "Use the badge as the app logo (dialogs / panels / tray): toggle it in Settings > General."
                           : "想把佩戴的徽章用作软件 logo（弹窗 / 面板 / 托盘），请在「偏好设置 > 通用」里开启。";
            hint.ForeColor = Theme.Hint;
            hint.Font = new Font("Microsoft YaHei", 8.5f);
            hint.SetBounds(Dpi.S(20), iy + Dpi.S(28), Dpi.S(620), Dpi.S(22));
            Controls.Add(hint);

            Button def = Ui.ModernButton(en ? "Wear highest (default)" : "佩戴最高等级（默认）", false);
            def.SetBounds(Dpi.S(20), iy + Dpi.S(58), Dpi.S(210), Dpi.S(32));
            def.Click += delegate { Wear(-1); };
            Controls.Add(def);

            Button close = Ui.ModernButton(en ? "Close" : "关闭", true);
            close.SetBounds(ClientSize.Width - Dpi.S(110), iy + Dpi.S(58), Dpi.S(90), Dpi.S(32));
            close.Click += delegate { Close(); };
            Controls.Add(close);
            CancelButton = close;
            UpdateInfo();
        }

        void UpdateInfo()
        {
            bool en = AppData.Lang == "en";
            int got = Level.Index() + 1;
            info.Text = (en ? "Level: " : "当前等级：") + Level.Title()
                      + (en ? " · Unlocked: " : " · 已获得：") + got + "/" + Level.Count
                      + (en ? " · Wearing: " : " · 佩戴：") + Level.WornName();
        }

        Rectangle CellRect(int i)
        {
            int c = i % Cols, r = i / Cols;
            return new Rectangle(c * (cellW + gapX), r * (cellH + gapY), cellW, cellH);
        }

        void PaintCells(Graphics g)
        {
            bool en = AppData.Lang == "en";
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            int worn = Level.WornIndex();
            for (int i = 0; i < Level.Count; i++)
            {
                Rectangle r = CellRect(i);
                bool unlocked = Level.IsUnlocked(i);
                bool on = i == worn;
                GraphicsPath p = BubblePanel.RoundRect(new Rectangle(r.X, r.Y, r.Width - 1, r.Height - 1), Dpi.S(10));
                using (SolidBrush b = new SolidBrush(on ? Theme.AccentLight : Theme.FieldBg))
                    g.FillPath(b, p);
                using (Pen pen = new Pen(on ? Theme.Accent : Theme.Border, on ? 2f : 1f))
                    g.DrawPath(pen, p);
                p.Dispose();

                int bs = Dpi.S(52);
                Rectangle ir = new Rectangle(r.X + (r.Width - bs) / 2, r.Y + Dpi.S(4), bs, bs);
                Bitmap bmp = Level.BadgeOf(i, bs);
                if (bmp != null)
                {
                    if (unlocked) g.DrawImage(bmp, ir);
                    else DrawLocked(g, bmp, ir);
                }

                StringFormat sf = new StringFormat();
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                Rectangle t1 = new Rectangle(r.X, r.Y + Dpi.S(56), r.Width, Dpi.S(16));
                Rectangle t2 = new Rectangle(r.X, r.Y + Dpi.S(70), r.Width, Dpi.S(20));
                using (Font f1 = new Font("Microsoft YaHei", 8f))
                using (Font f2 = new Font("Microsoft YaHei", 10f, FontStyle.Bold))
                {
                    TextRenderer.DrawText(g, "Lv." + (i + 1), f1, t1, Theme.Hint,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                    TextRenderer.DrawText(g, Level.Name(i), f2, t2, unlocked ? Theme.Text : Theme.Hint,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                }
                if (on || !unlocked)
                {
                    string tag = on ? (en ? "WEARING" : "佩戴中") : (en ? "LOCKED" : "未获得");
                    Rectangle t3 = new Rectangle(r.X, r.Y + Dpi.S(90), r.Width, Dpi.S(16));
                    using (Font f3 = new Font("Microsoft YaHei", 7.5f))
                        TextRenderer.DrawText(g, tag, f3, t3, on ? Theme.Accent : Theme.Hint,
                            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                }
            }
        }

        static void DrawLocked(Graphics g, Image img, Rectangle r)
        {
            try
            {
                float[][] m = {
                    new float[] { 0.30f, 0.30f, 0.30f, 0, 0 },
                    new float[] { 0.59f, 0.59f, 0.59f, 0, 0 },
                    new float[] { 0.11f, 0.11f, 0.11f, 0, 0 },
                    new float[] { 0, 0, 0, 0.30f, 0 },
                    new float[] { 0, 0, 0, 0, 1 }
                };
                using (ImageAttributes ia = new ImageAttributes())
                {
                    ia.SetColorMatrix(new ColorMatrix(m));
                    g.DrawImage(img, r, 0, 0, img.Width, img.Height, GraphicsUnit.Pixel, ia);
                }
            }
            catch { }
        }

        void ClickCell(int x, int y)
        {
            int c = x / (cellW + gapX), r = y / (cellH + gapY);
            if (c < 0 || c >= Cols || r < 0) return;
            if (x - c * (cellW + gapX) > cellW || y - r * (cellH + gapY) > cellH) return;
            int i = r * Cols + c;
            if (i < 0 || i >= Level.Count) return;
            if (!Level.IsUnlocked(i))
            {
                bool en = AppData.Lang == "en";
                Ui.Alert(en ? "Badge locked" : "徽章未解锁",
                    (en ? "Use " : "实际使用满 ") + Level.Need(i) + (en ? " days to unlock " : " 天即可解锁 ") + Level.Name(i));
                return;
            }
            Wear(i);
        }

        void Wear(int i)
        {
            AppData.BadgeWorn = i;
            try { if (TrayApp.Current != null) TrayApp.Current.ApplyBadgeChange(); else AppData.SaveSettings(); } catch { }
            if (canvas != null) canvas.Invalidate();
            UpdateInfo();
        }
    }

    class LevelRulesForm : Form
    {
        Panel rulesScroll;
        LevelRulesGrid rulesGrid;
        ThinScrollBar rulesBar;

        void ScrollRulesTo(int y)
        {
            if (rulesBar == null || rulesGrid == null) return;
            rulesBar.Value = y;
            rulesGrid.Top = -rulesBar.Value;
        }

        public void ScrollRulesToForProbe(int y) { ScrollRulesTo(y); }
        public int RulesScrollMaxForProbe { get { return rulesBar == null ? 0 : rulesBar.MaxValue; } }
        public int RulesScrollValueForProbe { get { return rulesBar == null ? 0 : rulesBar.Value; } }
        public Rectangle RulesScrollThumbForProbe { get { return rulesBar == null ? Rectangle.Empty : rulesBar.ThumbRect; } }

        public LevelRulesForm()
        {
            bool en = AppData.Lang == "en";
            // 面板内已有大标题，标题栏只保留 logo，不再重复写一遍标题
            Text = "";
            Icon = Ui.AppIcon();
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MinimizeBox = false; MaximizeBox = false; ShowInTaskbar = false;
            Font = new Font("Microsoft YaHei", 9f);
            BackColor = Theme.WindowBg;
            Ui.ApplyDialogStyle(this);
            ForeColor = Theme.Text;
            ClientSize = new Size(Dpi.S(600), Dpi.S(596));

            Label title = new Label();
            title.Text = en ? "Upgrade rules" : "升级规则";
            title.Font = new Font("Microsoft YaHei", 14f, FontStyle.Bold);
            title.ForeColor = Theme.Text;
            title.SetBounds(Dpi.S(18), Dpi.S(14), Dpi.S(560), Dpi.S(28));
            Controls.Add(title);

            Label intro = new Label();
            intro.ForeColor = Theme.Hint;
            intro.Font = new Font("Microsoft YaHei", 9f);
            int introY = Dpi.S(44), introW = Dpi.S(564), introBaseH = Dpi.S(46);
            intro.SetBounds(Dpi.S(18), introY, introW, introBaseH);
            intro.Text = en
                ? "Levels accrue by actual usage days: first use each day counts as one day; same-day restarts do not count again. Thresholds unlock flower badges.\nAfter reaching Lv.22 Plum Blossom, the first 100 users to register with the author (in registration order) may receive one custom physical Plum Blossom medal."
                : "等级按实际使用天数累计：每天首次使用记 1 天，同日重启不重复计数；达标解锁花名徽章。\n达到 Lv.22 梅花后，前 100 名联系作者登记者（按登记先后）可获定制版梅花实体勋章。";
            Controls.Add(intro);

            // 说明文字随语言/DPI 可能多占一行：按实测行数把后续控件整体下移，避免裁切
            int introLineH = TextRenderer.MeasureText("测Ag", intro.Font, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding).Height;
            int introLines = 0;
            foreach (string ln in intro.Text.Replace("\r", "").Split('\n'))
            {
                int nw = TextRenderer.MeasureText(ln, intro.Font, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding).Width;
                introLines += nw <= introW + 2 ? 1 : (int)Math.Ceiling((double)nw / Math.Max(1, introW));
            }
            int introH = Math.Max(introBaseH, introLines * introLineH + Dpi.S(6));
            int introExtra = introH - introBaseH;
            if (introExtra > 0)
            {
                intro.Height = introH;
                ClientSize = new Size(ClientSize.Width, ClientSize.Height + introExtra);
            }
            int dy = introExtra;

            // 表头固定，下面 22 行可滚动
            LevelRulesHead head = new LevelRulesHead();
            head.SetBounds(Dpi.S(18), Dpi.S(94) + dy, Dpi.S(540), Dpi.S(26));
            Controls.Add(head);

            Panel scroll = new Panel();
            scroll.SetBounds(Dpi.S(18), Dpi.S(120) + dy, Dpi.S(564), Dpi.S(378));
            scroll.BackColor = Theme.FieldBg;
            Controls.Add(scroll);
            rulesScroll = scroll;

            LevelRulesGrid grid = new LevelRulesGrid();
            grid.SetBounds(0, 0, Dpi.S(538), LevelRulesGrid.ContentHeight());
            scroll.Controls.Add(grid);
            rulesGrid = grid;

            ThinScrollBar bar = new ThinScrollBar();
            bar.SetBounds(scroll.Width - Dpi.S(16), Dpi.S(4), Dpi.S(16), scroll.Height - Dpi.S(8));
            bar.SmallChange = LevelRulesGrid.RowPixelHeight();
            bar.LargeChange = scroll.Height;
            bar.Maximum = Math.Max(1, LevelRulesGrid.ContentHeight() - 1);
            bar.ValueChanged += delegate { grid.Top = -bar.Value; };
            scroll.Controls.Add(bar);
            bar.BringToFront();
            rulesBar = bar;

            MouseEventHandler rulesWheel = delegate(object s0, MouseEventArgs e0)
            {
                int step = Math.Max(Dpi.S(24), LevelRulesGrid.RowPixelHeight() * 3);
                ScrollRulesTo(bar.Value + (e0.Delta > 0 ? -step : step));
            };
            scroll.MouseWheel += rulesWheel;
            grid.MouseWheel += rulesWheel;
            scroll.Resize += delegate
            {
                bar.SetBounds(scroll.Width - Dpi.S(16), Dpi.S(4), Dpi.S(16), scroll.Height - Dpi.S(8));
                bar.LargeChange = Math.Max(1, scroll.Height);
                bar.Maximum = Math.Max(1, LevelRulesGrid.ContentHeight() - 1);
                grid.Top = -bar.Value;
            };

            // 直接滚到当前等级附近，省得用户自己找（表格由高到低排序，行号需倒置）
            int curRow = Level.Count - 1 - Level.Index();
            int showTop = Math.Max(0, (curRow - 2) * LevelRulesGrid.RowPixelHeight());
            Load += delegate { ScrollRulesTo(Math.Min(showTop, bar.MaxValue)); };

            Label now = new Label();
            now.ForeColor = Theme.Text;
            now.Font = new Font("Microsoft YaHei", 9.5f, FontStyle.Bold);
            now.SetBounds(Dpi.S(18), Dpi.S(506) + dy, Dpi.S(564), Dpi.S(24));
            int nd = Level.DaysToNext();
            string s = (en ? "Current: " : "当前：") + Level.Title()
                + (en ? " · Actual usage " : " · 实际使用 ") + AppData.LevelDays + (en ? " days" : " 天");
            int bonusNow = 0;
            try { bonusNow = Rewards.BonusDays(); } catch { }
            if (bonusNow > 0) s += (en ? " + boost " : " + 加速 ") + bonusNow + (en ? " days" : " 天");
            if (nd < 0) s += en ? " · Max tier" : " · 已达最高段位";
            else if (nd == 0) s += en ? " · Rank up tomorrow" : " · 明天即可升级";
            else s += (en ? " · " : " · 距 ") + Level.NextName() + (en ? " in " : " 还需 ") + nd + (en ? " days" : " 天");
            now.Text = s;
            Controls.Add(now);

            Button close = Ui.ModernButton(en ? "Close" : "关闭", true);
            close.SetBounds(ClientSize.Width - Dpi.S(108), Dpi.S(548) + dy, Dpi.S(90), Dpi.S(32));
            close.Click += delegate { Close(); };
            Controls.Add(close);
            CancelButton = close;
        }
    }

    // 输入框光标竖线颜色：运行时反射设置 CaretColor（.NET 4+），旧框架自动忽略
    static class CaretFx
    {
        public static readonly Color Orange = Theme.Accent;
        public static void Set(Control c)
        {
            try
            {
                System.Reflection.PropertyInfo p = typeof(TextBox).GetProperty("CaretColor");
                if (p != null && p.CanWrite) p.SetValue(c, Orange, null);
            }
            catch { }
        }
    }

    // 边框与皮肤：颜色/线型解析 + 内置花纹绘制
    static class Skin
    {
        public static readonly string[] ColorKeys = { "auto", "red", "orange", "yellow", "green", "cyan", "blue", "purple" };
        public static readonly string[] ColorNames = { "自动", "红", "橙", "黄", "绿", "青", "蓝", "紫" };
        public static readonly string[] AnimalKeys = { "rat", "ox", "tiger", "rabbit", "dragon", "snake", "horse", "goat", "monkey", "rooster", "dog", "pig" };
        public static readonly string[] AnimalGlyph = { "鼠", "牛", "虎", "兔", "龙", "蛇", "马", "羊", "猴", "鸡", "狗", "猪" };
        // 十二地支，与生肖一一对应
        public static readonly string[] AnimalBranch = { "子", "丑", "寅", "卯", "辰", "巳", "午", "未", "申", "酉", "戌", "亥" };
        public static readonly string[] GuofengKeys = { "gf1", "gf2", "gf3", "gf4" };
        public static readonly string[] GuofengNames = { "祥云", "山水", "梅枝", "团纹" };
        public static readonly string[] GuofengNamesEn = { "Clouds", "Landscape", "Plum Branch", "Rosette" };
        public static readonly string[] ConstellationKeys = { "aries", "taurus", "gemini", "cancer", "leo", "virgo", "libra", "scorpio", "sagittarius", "capricorn", "aquarius", "pisces" };
        public static readonly string[] ConstellationNames = { "白羊", "金牛", "双子", "巨蟹", "狮子", "处女", "天秤", "天蝎", "射手", "摩羯", "水瓶", "双鱼" };
        public static readonly string[] ConstellationNamesEn = { "Aries", "Taurus", "Gemini", "Cancer", "Leo", "Virgo", "Libra", "Scorpio", "Sagittarius", "Capricorn", "Aquarius", "Pisces" };
        // 四君子：梅兰竹菊（与生肖同一套画法）
        public static readonly string[] JunziKeys = { "mei", "lan", "zhu", "ju" };
        public static readonly string[] JunziNames = { "梅", "兰", "竹", "菊" };
        public static readonly string[] JunziNamesEn = { "Plum", "Orchid", "Bamboo", "Chrysanthemum" };
        // 水彩花卉：追加的 7 张白花淡青水彩背景
        public static readonly string[] FlowerKeys = { "fl1", "fl2", "fl3", "fl4", "fl5", "fl6", "fl7" };
        public static readonly string[] FlowerNames = { "白花", "铃兰", "三叶草", "白鸢尾", "白樱", "雏菊", "绣球" };
        public static readonly string[] FlowerNamesEn = { "Blossom", "Lily of the Valley", "Clover", "White Iris", "Cherry Blossom", "Daisy", "Hydrangea" };
        public static readonly string[] AnimalNamesEn = { "Rat", "Ox", "Tiger", "Rabbit", "Dragon", "Snake", "Horse", "Goat", "Monkey", "Rooster", "Dog", "Pig" };
        public static readonly string[] SeasonKeys = { "season1", "season2", "season3", "season4" };
        public static readonly string[] SeasonNames = { "春", "夏", "秋", "冬" };
        public static readonly string[] SeasonNamesEn = { "Spring", "Summer", "Autumn", "Winter" };
        // 二十四节气（挂件图标）
        public static readonly string[] TermKeys = { "lichun", "yushui", "jingzhe", "chunfen", "qingming", "guyu", "lixia", "xiaoman", "mangzhong", "xiazhi", "xiaoshu", "dashu", "liqiu", "chushu", "bailu", "qiufen", "hanlu", "shuangjiang", "lidong", "xiaoxue", "daxue", "dongzhi", "xiaohan", "dahan" };
        public static readonly string[] TermNames = { "立春", "雨水", "惊蛰", "春分", "清明", "谷雨", "立夏", "小满", "芒种", "夏至", "小暑", "大暑", "立秋", "处暑", "白露", "秋分", "寒露", "霜降", "立冬", "小雪", "大雪", "冬至", "小寒", "大寒" };
        public static readonly string[] TermNamesEn = { "Beginning of Spring", "Rain Water", "Awakening of Insects", "Spring Equinox", "Pure Brightness", "Grain Rain", "Beginning of Summer", "Grain Buds", "Grain in Ear", "Summer Solstice", "Minor Heat", "Major Heat", "Beginning of Autumn", "End of Heat", "White Dew", "Autumn Equinox", "Cold Dew", "Frost's Descent", "Beginning of Winter", "Minor Snow", "Major Snow", "Winter Solstice", "Minor Cold", "Major Cold" };
        public static readonly string[] BuiltinKeys = Concat(Concat(Concat(AnimalKeys, ConstellationKeys), JunziKeys), FlowerKeys);

        static string[] Concat(string[] a, string[] b)
        {
            string[] r = new string[a.Length + b.Length];
            Array.Copy(a, 0, r, 0, a.Length);
            Array.Copy(b, 0, r, a.Length, b.Length);
            return r;
        }

        public static bool IsZodiac(string key) { return Array.IndexOf(AnimalKeys, key) >= 0; }
        public static bool IsConstellation(string key) { return Array.IndexOf(ConstellationKeys, key) >= 0; }
        public static bool IsJunzi(string key) { return Array.IndexOf(JunziKeys, key) >= 0; }
        public static bool IsFlower(string key) { return Array.IndexOf(FlowerKeys, key) >= 0; }

        public static string BuiltinName(string key)
        {
            bool en = AppData.Lang == "en";
            int zi = Array.IndexOf(AnimalKeys, key);
            if (zi >= 0) return en ? AnimalNamesEn[zi] : AnimalBranch[zi] + AnimalGlyph[zi];
            int ci = Array.IndexOf(ConstellationKeys, key);
            if (ci >= 0) return en ? ConstellationNamesEn[ci] : ConstellationNames[ci];
            int ji = Array.IndexOf(JunziKeys, key);
            if (ji >= 0) return en ? JunziNamesEn[ji] : JunziNames[ji];
            int fi = Array.IndexOf(FlowerKeys, key);
            if (fi >= 0) return en ? FlowerNamesEn[fi] : FlowerNames[fi];
            int gi = Array.IndexOf(GuofengKeys, key);
            if (gi >= 0) return en ? GuofengNamesEn[gi] : GuofengNames[gi];
            return key;
        }

        public static string TermName(int i)
        {
            if (i < 0 || i >= TermNames.Length) return "";
            return AppData.Lang == "en" ? TermNamesEn[i] : TermNames[i];
        }

        public static string AnimalGlyphOf()
        {
            int i = Array.IndexOf(AnimalKeys, AppData.Animal);
            if (i < 0) i = 0;
            return AnimalGlyph[i];
        }

        // 自定义皮肤图片缓存：只解析一次，避免每次重绘都读大图
        private static Bitmap _cust;
        private static string _custPath;

        static Bitmap CustImage()
        {
            if (_cust != null && _custPath == AppData.CustomSkin) return _cust;
            if (_cust != null) { _cust.Dispose(); _cust = null; }
            _custPath = AppData.CustomSkin;
            if (!string.IsNullOrEmpty(_custPath) && File.Exists(_custPath))
            {
                try { _cust = new Bitmap(_custPath); } catch { _cust = null; }
            }
            return _cust;
        }

        public static Bitmap CustomImage() { return CustImage(); }

        // 上传图片：压缩到最长边 512px，存为内置 JPEG 副本，避免大图占用内存
        public static string ImportCustom(string source)
        {
            string dir = AppData.DataRoot;
            Directory.CreateDirectory(dir);
            string dst = Path.Combine(dir, "custom_skin.jpg");
            using (Image src = Image.FromFile(source))
            {
                double sc = Math.Min(1.0, (double)512 / Math.Max(src.Width, src.Height));
                int nw = Math.Max(1, (int)(src.Width * sc));
                int nh = Math.Max(1, (int)(src.Height * sc));
                using (Bitmap bmp = new Bitmap(nw, nh))
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.Clear(Color.White);
                    g.DrawImage(src, 0, 0, nw, nh);
                    SaveJpeg(bmp, dst, 82);
                }
            }
            return dst;
        }

        static void SaveJpeg(Bitmap bmp, string path, long quality)
        {
            ImageCodecInfo codec = null;
            foreach (ImageCodecInfo c in ImageCodecInfo.GetImageEncoders())
                if (c.MimeType == "image/jpeg") { codec = c; break; }
            EncoderParameters ep = new EncoderParameters(1);
            ep.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, quality);
            bmp.Save(path, codec, ep);
        }

        // 生肖平铺单元缓存：低透明度叠在浅底上，保证桌面图标可读
        private static Bitmap _zTile;
        private static string _zKey;

        // 内置图缩略图缓存（设置面板预览用，不降低透明度）
        private static readonly Dictionary<string, Bitmap> _prev = new Dictionary<string, Bitmap>();

        static string ResName(string key)
        {
            if (IsFlower(key)) return "flower_" + key + ".jpg";
            return (IsZodiac(key) ? "zodiac_" : IsConstellation(key) ? "con_"
                : IsJunzi(key) ? "junzi_" : "gf_") + key + ".png";
        }

        public static Bitmap BuiltinPreview(string key)
        {
            if (_prev.ContainsKey(key)) return _prev[key];
            Bitmap bmp = null;
            try
            {
                System.Reflection.Assembly asm = System.Reflection.Assembly.GetExecutingAssembly();
                Stream st = asm.GetManifestResourceStream(ResName(key));
                if (st != null)
                {
                    using (Image src = Image.FromStream(st))
                    using (Bitmap copy = new Bitmap(src))
                        bmp = new Bitmap(copy);
                }
            }
            catch { bmp = null; }
            _prev[key] = bmp;
            return bmp;
        }

        public static Bitmap ZodiacImage(string key) { return BuiltinPreview(key); }

        // 内置生肖/星座/四君子对应的底图预览；国风旧键仍回退四季，兼容老配置
        public static Bitmap BuiltinScenePreview(string key)
        {
            if (IsZodiac(key)) return ZbgImage(key);
            if (IsConstellation(key)) return CbgImage(key);
            if (IsJunzi(key)) return JunziImage(key);
            if (IsFlower(key)) return FlowerImage(key);
            return SeasonImage(SeasonFor(key));
        }

        // 四君子专属插图（内嵌资源 junzi_<key>.png）：梅兰竹菊各一张，直接当方格底图用
        private static readonly Dictionary<string, Bitmap> _junzi = new Dictionary<string, Bitmap>();
        public static Bitmap JunziImage(string key)
        {
            if (_junzi.ContainsKey(key)) return _junzi[key];
            Bitmap bmp = null;
            try
            {
                System.Reflection.Assembly asm = System.Reflection.Assembly.GetExecutingAssembly();
                Stream st = asm.GetManifestResourceStream("junzi_" + key + ".png");
                if (st != null)
                {
                    using (Image src = Image.FromStream(st)) bmp = new Bitmap(src);
                }
            }
            catch { bmp = null; }
            _junzi[key] = bmp;
            return bmp;
        }

        // 12 生肖专属暗色景色（内嵌资源 zbg_<key>.jpg）
        private static readonly Dictionary<string, Bitmap> _zbg = new Dictionary<string, Bitmap>();
        public static Bitmap ZbgImage(string key)
        {
            if (_zbg.ContainsKey(key)) return _zbg[key];
            Bitmap bmp = null;
            try
            {
                System.Reflection.Assembly asm = System.Reflection.Assembly.GetExecutingAssembly();
                Stream st = asm.GetManifestResourceStream("zbg_" + key + ".jpg");
                if (st != null)
                {
                    using (Image src = Image.FromStream(st)) bmp = new Bitmap(src);
                }
            }
            catch { bmp = null; }
            _zbg[key] = bmp;
            return bmp;
        }

        // 12 星座专属暗色景色（内嵌资源 cbg_<key>.jpg，与生肖同一套青灰月光色系）
        private static readonly Dictionary<string, Bitmap> _cbg = new Dictionary<string, Bitmap>();
        public static Bitmap CbgImage(string key)
        {
            if (_cbg.ContainsKey(key)) return _cbg[key];
            Bitmap bmp = null;
            try
            {
                System.Reflection.Assembly asm = System.Reflection.Assembly.GetExecutingAssembly();
                Stream st = asm.GetManifestResourceStream("cbg_" + key + ".jpg");
                if (st != null)
                {
                    using (Image src = Image.FromStream(st)) bmp = new Bitmap(src);
                }
            }
            catch { bmp = null; }
            _cbg[key] = bmp;
            return bmp;
        }

        // 水彩花卉背景（内嵌资源 flower_<key>.jpg）：7 张白花淡青水彩图
        private static readonly Dictionary<string, Bitmap> _flower = new Dictionary<string, Bitmap>();
        public static Bitmap FlowerImage(string key)
        {
            if (_flower.ContainsKey(key)) return _flower[key];
            Bitmap bmp = null;
            try
            {
                System.Reflection.Assembly asm = System.Reflection.Assembly.GetExecutingAssembly();
                Stream st = asm.GetManifestResourceStream("flower_" + key + ".jpg");
                if (st != null)
                {
                    using (Image src = Image.FromStream(st)) bmp = new Bitmap(src);
                }
            }
            catch { bmp = null; }
            _flower[key] = bmp;
            return bmp;
        }

        // 四季默认弹窗背景（内嵌资源）
        private static readonly Dictionary<string, Bitmap> _season = new Dictionary<string, Bitmap>();
        public static Bitmap SeasonImage(string key)
        {
            if (_season.ContainsKey(key)) return _season[key];
            Bitmap bmp = null;
            try
            {
                System.Reflection.Assembly asm = System.Reflection.Assembly.GetExecutingAssembly();
                Stream st = asm.GetManifestResourceStream(key + ".jpg");
                if (st != null)
                {
                    using (Image src = Image.FromStream(st))
                        bmp = new Bitmap(src);
                }
            }
            catch { bmp = null; }
            _season[key] = bmp;
            return bmp;
        }

        // 挂件图标缓存：key+尺寸
        private static readonly Dictionary<string, Bitmap> _widget = new Dictionary<string, Bitmap>();

        // PVZ 内置位图缓存（嵌入资源 pvz_<key>.png）
        private static readonly Dictionary<string, Bitmap> _pvz = new Dictionary<string, Bitmap>();
        static Bitmap PvzBitmap(string key)
        {
            if (_pvz.ContainsKey(key)) return _pvz[key];
            Bitmap bmp = null;
            try
            {
                System.Reflection.Assembly asm = System.Reflection.Assembly.GetExecutingAssembly();
                Stream st = asm.GetManifestResourceStream("pvz_" + key + ".png");
                if (st != null)
                {
                    using (Image src = Image.FromStream(st)) bmp = new Bitmap(src);
                }
            }
            catch { bmp = null; }
            _pvz[key] = bmp;
            return bmp;
        }

        // 二十四节气插画（四套画风，嵌入资源 art_<style>_<key>.png）
        private static readonly Dictionary<string, Bitmap> _art = new Dictionary<string, Bitmap>();
        static Bitmap ArtBitmap(string style, string key)
        {
            if (string.IsNullOrEmpty(style)) return null;
            string ck = style + "_" + key;
            if (_art.ContainsKey(ck)) return _art[ck];
            Bitmap bmp = null;
            try
            {
                System.Reflection.Assembly asm = System.Reflection.Assembly.GetExecutingAssembly();
                Stream st = asm.GetManifestResourceStream("art_" + ck + ".png");
                if (st != null)
                {
                    using (Image src = Image.FromStream(st)) bmp = new Bitmap(src);
                }
            }
            catch { bmp = null; }
            _art[ck] = bmp;
            return bmp;
        }

        // 国风动画配色：绢本底色 + 青绿/朱砂/藤黄/赭石/墨青
        static readonly Color Ink = Color.FromArgb(58, 50, 42);
        static readonly Color Gold = Color.FromArgb(196, 154, 88);

        static Color TermSkyTop(int s)
        {
            switch (s)
            {
                case 0: return Color.FromArgb(214, 228, 200);   // 春 绢绿
                case 1: return Color.FromArgb(196, 222, 214);   // 夏 石青碧
                case 2: return Color.FromArgb(236, 214, 176);   // 秋 赭金
                default: return Color.FromArgb(198, 216, 228);  // 冬 墨青灰
            }
        }

        static Color TermSkyBot(int s)
        {
            switch (s)
            {
                case 0: return Color.FromArgb(246, 240, 224);
                case 1: return Color.FromArgb(236, 242, 226);
                case 2: return Color.FromArgb(250, 238, 214);
                default: return Color.FromArgb(238, 242, 244);
            }
        }

        static Color TermHillFar(int s)
        {
            switch (s)
            {
                case 0: return Color.FromArgb(168, 196, 170);
                case 1: return Color.FromArgb(154, 196, 178);
                case 2: return Color.FromArgb(208, 176, 130);
                default: return Color.FromArgb(174, 198, 210);
            }
        }

        static Color TermHill(int s)
        {
            switch (s)
            {
                case 0: return Color.FromArgb(96, 140, 104);    // 春 青绿
                case 1: return Color.FromArgb(60, 126, 102);    // 夏 石绿
                case 2: return Color.FromArgb(150, 98, 58);    // 秋 赭石
                default: return Color.FromArgb(108, 138, 156);  // 冬 墨青
            }
        }

        static Color TermSun(int s)
        {
            switch (s)
            {
                case 0: return Color.FromArgb(250, 220, 138);
                case 1: return Color.FromArgb(246, 196, 74);
                case 2: return Color.FromArgb(246, 236, 206);
                default: return Color.FromArgb(232, 238, 242);
            }
        }

        static void Ellipse(Graphics g, Color col, int x, int y, int w, int h)
        {
            using (SolidBrush b = new SolidBrush(col)) g.FillEllipse(b, x, y, w, h);
        }

        // 墨线描边的椭圆填色（国风勾线）
        static void EllipseInk(Graphics g, Color fill, Color line, int x, int y, int w, int h, float lw)
        {
            using (SolidBrush b = new SolidBrush(fill)) g.FillEllipse(b, x, y, w, h);
            using (Pen p = new Pen(line, lw)) g.DrawEllipse(p, x, y, w, h);
        }

        static void TermMotif(Graphics g, int ti, int S, int s, int k)
        {
            int cx = S / 2, baseY = (int)(S * 0.80);
            Color leaf = s == 0 ? Color.FromArgb(116, 158, 92) : s == 1 ? Color.FromArgb(64, 128, 100)
                : s == 2 ? Color.FromArgb(166, 106, 58) : Color.FromArgb(86, 80, 72);
            Color accent = s == 0 ? Color.FromArgb(206, 92, 88) : s == 1 ? Color.FromArgb(232, 178, 70)
                : s == 2 ? Color.FromArgb(188, 84, 52) : Color.FromArgb(255, 255, 255);

            // 国风祥云：米白填 + 淡墨勾线
            Action<int, int, int> cloud = (ox, oy, w) =>
            {
                Color cloudFill = Color.FromArgb(248, 244, 232);
                Ellipse(g, cloudFill, ox, oy, w, (int)(w * 0.45));
                Ellipse(g, cloudFill, ox + w / 4, oy - (int)(w * 0.18), w / 2, (int)(w * 0.5));
                using (Pen cp = new Pen(Color.FromArgb(120, Ink.R, Ink.G, Ink.B), 1.4f))
                {
                    g.DrawArc(cp, ox, oy, w, (int)(w * 0.45), 180, 180);
                    g.DrawArc(cp, ox + w / 4, oy - (int)(w * 0.18), w / 2, (int)(w * 0.5), 180, 180);
                }
            };

            if (s == 0)
            {
                if (k == 0)   // 立春：新芽
                {
                    using (Pen p = new Pen(leaf, 3f)) g.DrawLine(p, cx, baseY, cx, baseY - 20);
                    EllipseInk(g, leaf, Ink, cx - 20, baseY - 26, 20, 12, 1.2f);
                    EllipseInk(g, leaf, Ink, cx, baseY - 26, 20, 12, 1.2f);
                }
                else if (k == 1) // 雨水：云 + 雨滴
                {
                    cloud(cx - 24, (int)(S * 0.34), 48);
                    for (int d = -1; d <= 1; d++) Ellipse(g, Color.FromArgb(120, 170, 210), cx + d * 14 - 3, (int)(S * 0.56), 6, 10);
                }
                else if (k == 2) // 惊蛰：土壤 + 小虫
                {
                    Ellipse(g, Color.FromArgb(150, 120, 86), cx - 22, baseY - 8, 44, 12);
                    Ellipse(g, Color.FromArgb(96, 120, 70), cx - 6, baseY - 18, 12, 10);
                    Ellipse(g, Color.FromArgb(70, 92, 54), cx - 2, baseY - 22, 6, 6);
                }
                else if (k == 3) // 春分：花
                {
                    for (int a = 0; a < 5; a++)
                    {
                        double ang = a * Math.PI * 2 / 5;
                        EllipseInk(g, accent, Ink, cx - 7 + (int)(Math.Cos(ang) * 12), (int)(S * 0.56) - 7 + (int)(Math.Sin(ang) * 12), 14, 14, 1.1f);
                    }
                    Ellipse(g, Color.FromArgb(246, 214, 110), cx - 6, (int)(S * 0.56) - 6, 12, 12);
                }
                else if (k == 4) // 清明：远山薄雾
                {
                    Ellipse(g, Color.FromArgb(210, 228, 206), (int)(S * 0.12), (int)(S * 0.58), (int)(S * 0.7), (int)(S * 0.4));
                    using (Pen p = new Pen(Color.FromArgb(200, 220, 200, 220), 3f))
                        g.DrawLine(p, S / 6, (int)(S * 0.52), S * 5 / 6, (int)(S * 0.52));
                }
                else           // 谷雨：幼苗 + 雨露（与立春新芽区分）
                {
                    using (Pen p = new Pen(leaf, 3f)) g.DrawLine(p, cx, baseY, cx, baseY - 16);
                    EllipseInk(g, leaf, Ink, cx - 18, baseY - 22, 16, 10, 1.1f);
                    EllipseInk(g, leaf, Ink, cx + 2, baseY - 18, 16, 10, 1.1f);
                    Ellipse(g, Color.FromArgb(120, 170, 210), cx + 16, baseY - 30, 6, 9);
                }
            }
            else if (s == 1)
            {
                if (k == 0)   // 立夏：叶子
                {
                    EllipseInk(g, leaf, Ink, cx - 16, (int)(S * 0.5), 32, 20, 1.2f);
                    using (Pen p = new Pen(Color.FromArgb(60, 110, 80), 2f)) g.DrawLine(p, cx - 14, (int)(S * 0.56), cx + 14, (int)(S * 0.5));
                }
                else if (k == 1) // 小满：双苗
                {
                    using (Pen p = new Pen(leaf, 3f))
                    {
                        g.DrawLine(p, cx - 8, baseY, cx - 12, baseY - 18);
                        g.DrawLine(p, cx + 8, baseY, cx + 12, baseY - 18);
                    }
                }
                else if (k == 2) // 芒种：麦穗
                {
                    using (Pen p = new Pen(Color.FromArgb(160, 126, 56), 3f)) g.DrawLine(p, cx, baseY, cx, baseY - 26);
                    for (int e = 0; e < 4; e++)
                    {
                        EllipseInk(g, Color.FromArgb(224, 186, 84), Ink, cx - 8, baseY - 26 + e * 6, 8, 7, 0.9f);
                        EllipseInk(g, Color.FromArgb(224, 186, 84), Ink, cx, baseY - 26 + e * 6, 8, 7, 0.9f);
                    }
                }
                else if (k == 3) // 夏至：烈日
                {
                    Ellipse(g, TermSun(1), cx - 16, (int)(S * 0.4), 32, 32);
                    using (Pen p = new Pen(Color.FromArgb(240, 200, 90), 2.5f))
                        for (int a = 0; a < 8; a++)
                        {
                            double ang = a * Math.PI / 4;
                            g.DrawLine(p, cx + (int)(Math.Cos(ang) * 20), (int)(S * 0.56) + (int)(Math.Sin(ang) * 20),
                                           cx + (int)(Math.Cos(ang) * 28), (int)(S * 0.56) + (int)(Math.Sin(ang) * 28));
                        }
                }
                else if (k == 4) // 小暑：云遮日
                {
                    Ellipse(g, TermSun(1), cx - 12, (int)(S * 0.32), 24, 24);
                    cloud(cx - 22, (int)(S * 0.42), 44);
                }
                else           // 大暑：雷雨云 + 闪电（与雨水区分）
                {
                    cloud(cx - 24, (int)(S * 0.34), 48);
                    for (int d = -1; d <= 1; d++) Ellipse(g, Color.FromArgb(70, 120, 176), cx + d * 14 - 3, (int)(S * 0.54), 6, 10);
                    Point[] bolt = {
                        new Point(cx + 3, (int)(S * 0.58)),
                        new Point(cx - 7, (int)(S * 0.72)),
                        new Point(cx + 1, (int)(S * 0.72)),
                        new Point(cx - 3, (int)(S * 0.84))
                    };
                    using (SolidBrush bb = new SolidBrush(Color.FromArgb(240, 196, 70))) g.FillPolygon(bb, bolt);
                }
            }
            else if (s == 2)
            {
                if (k == 0)   // 立秋：落叶
                {
                    EllipseInk(g, accent, Ink, cx - 14, (int)(S * 0.46), 28, 18, 1.2f);
                    using (Pen p = new Pen(Color.FromArgb(120, 60, 36), 2f)) g.DrawLine(p, cx - 12, (int)(S * 0.52), cx + 12, (int)(S * 0.46));
                }
                else if (k == 1) // 处暑：轻云
                {
                    cloud(cx - 26, (int)(S * 0.38), 52);
                }
                else if (k == 2) // 白露：草叶 + 露
                {
                    using (Pen p = new Pen(leaf, 3f))
                    {
                        g.DrawLine(p, cx - 10, baseY, cx - 14, baseY - 14);
                        g.DrawLine(p, cx + 10, baseY, cx + 14, baseY - 14);
                    }
                    Ellipse(g, Color.FromArgb(200, 230, 246), cx - 16, baseY - 18, 7, 7);
                    Ellipse(g, Color.FromArgb(200, 230, 246), cx + 10, baseY - 18, 7, 7);
                }
                else if (k == 3) // 秋分：圆月 + 麦
                {
                    Ellipse(g, Color.FromArgb(250, 236, 190), cx - 15, (int)(S * 0.32), 30, 30);
                    Ellipse(g, Color.FromArgb(206, 176, 90), cx - 4, baseY - 16, 6, 16);
                    Ellipse(g, Color.FromArgb(206, 176, 90), cx + 2, baseY - 16, 6, 16);
                }
                else if (k == 4) // 寒露：雾气
                {
                    using (Pen p = new Pen(Color.FromArgb(190, 200, 214, 220), 3f))
                        for (int m = 0; m < 3; m++) g.DrawLine(p, S / 6, (int)(S * (0.52 + m * 0.08)), S * 5 / 6, (int)(S * (0.52 + m * 0.08)));
                }
                else           // 霜降：霜点
                {
                    Ellipse(g, Color.FromArgb(226, 234, 238), cx - 24, baseY - 10, 48, 12);
                    for (int i = 0; i < 6; i++) Ellipse(g, Color.White, cx - 20 + i * 8, baseY - 14 - (i % 2) * 3, 4, 4);
                }
            }
            else
            {
                if (k == 0)   // 立冬：枯枝
                {
                    using (Pen p = new Pen(Color.FromArgb(120, 110, 100), 3f))
                    {
                        g.DrawLine(p, cx, baseY, cx, baseY - 22);
                        g.DrawLine(p, cx, baseY - 12, cx - 12, baseY - 20);
                        g.DrawLine(p, cx, baseY - 16, cx + 12, baseY - 24);
                    }
                }
                else if (k == 1) // 小雪：零星雪
                {
                    for (int i = 0; i < 5; i++) Ellipse(g, Color.White, cx - 20 + i * 10, (int)(S * 0.34) + (i % 2) * 14, 5, 5);
                }
                else if (k == 2) // 大雪：密雪
                {
                    for (int i = 0; i < 12; i++)
                    {
                        double ang = i * 2.4;
                        int x = cx + (int)(Math.Cos(ang) * S * 0.30);
                        int y = (int)(S * 0.42) + (int)(Math.Sin(ang) * S * 0.22);
                        Ellipse(g, Color.White, x - 3, y - 3, 6, 6);
                    }
                }
                else if (k == 3) // 冬至：雪月
                {
                    Ellipse(g, TermSun(3), cx - 14, (int)(S * 0.32), 28, 28);
                    Ellipse(g, Color.White, cx - 24, baseY - 6, 48, 12);
                }
                else if (k == 4) // 小寒：冰晶
                {
                    using (Pen p = new Pen(Color.FromArgb(150, 190, 224), 2.5f))
                        for (int a = 0; a < 6; a++)
                        {
                            double ang = a * Math.PI / 3;
                            g.DrawLine(p, cx, (int)(S * 0.56), cx + (int)(Math.Cos(ang) * 16), (int)(S * 0.56) + (int)(Math.Sin(ang) * 16));
                        }
                }
                else           // 大寒：雪花
                {
                    using (Pen p = new Pen(Color.White, 3f))
                        for (int a = 0; a < 3; a++)
                        {
                            double ang = a * Math.PI / 3;
                            g.DrawLine(p, cx, (int)(S * 0.56), cx + (int)(Math.Cos(ang) * 18), (int)(S * 0.56) + (int)(Math.Sin(ang) * 18));
                            g.DrawLine(p, cx, (int)(S * 0.56), cx - (int)(Math.Cos(ang) * 18), (int)(S * 0.56) - (int)(Math.Sin(ang) * 18));
                        }
                }
            }
        }

        // ---------------- 卡通（迪士尼风）挂件图标 ----------------
        static void CartoonCloud(Graphics g, int x, int y, int w)
        {
            Color fill = Color.FromArgb(255, 255, 255);
            Color line = Color.FromArgb(210, 224, 234);
            using (SolidBrush b = new SolidBrush(fill))
            {
                g.FillEllipse(b, x, y + w / 6, w, w / 2);
                g.FillEllipse(b, x + w / 4, y - w / 8, w / 2, w * 0.58f);
            }
            using (Pen p = new Pen(line, 2f))
            {
                g.DrawArc(p, x, y + w / 6, w, w / 2, 180, 180);
                g.DrawArc(p, x + w / 4, y - w / 8, w / 2, w * 0.58f, 180, 180);
            }
        }

        static void CartoonSun(Graphics g, int cx, int cy, int r, Color fill)
        {
            Color outline = Color.FromArgb(58, 58, 72);
            using (SolidBrush b = new SolidBrush(fill)) g.FillEllipse(b, cx - r, cy - r, r * 2, r * 2);
            using (Pen p = new Pen(outline, 2.5f)) g.DrawEllipse(p, cx - r, cy - r, r * 2, r * 2);
            // 腮红
            using (SolidBrush b = new SolidBrush(Color.FromArgb(255, 176, 168)))
            {
                g.FillEllipse(b, cx - (int)(r * 0.62), cy + (int)(r * 0.28), 7, 5);
                g.FillEllipse(b, cx + (int)(r * 0.32), cy + (int)(r * 0.28), 7, 5);
            }
        }

        static void CartoonEmblem(Graphics g, int S, int s, int k, Color accent)
        {
            int cx = S / 2, baseY = (int)(S * 0.80);
            Color outline = Color.FromArgb(58, 58, 72);
            if (s == 3)
            {
                // 冬：雪花
                using (Pen p = new Pen(Color.White, 3f))
                    for (int a = 0; a < 3; a++)
                    {
                        double ang = a * Math.PI / 3;
                        g.DrawLine(p, cx, baseY - 12, cx + (int)(Math.Cos(ang) * 16), baseY - 12 + (int)(Math.Sin(ang) * 16));
                        g.DrawLine(p, cx, baseY - 12, cx - (int)(Math.Cos(ang) * 16), baseY - 12 - (int)(Math.Sin(ang) * 16));
                    }
                return;
            }
            if (s == 2)
            {
                // 秋：一片圆润落叶
                using (SolidBrush b = new SolidBrush(accent)) g.FillEllipse(b, cx - 16, baseY - 26, 32, 22);
                using (Pen p = new Pen(outline, 2f)) g.DrawEllipse(p, cx - 16, baseY - 26, 32, 22);
                using (Pen v = new Pen(Color.FromArgb(120, 60, 36), 2f)) g.DrawLine(v, cx - 13, baseY - 19, cx + 13, baseY - 25);
                return;
            }
            // 春 / 夏：幼苗双叶
            using (Pen stem = new Pen(Color.FromArgb(70, 130, 90), 3f)) g.DrawLine(stem, cx, baseY, cx, baseY - 18);
            using (SolidBrush b = new SolidBrush(accent))
            {
                g.FillEllipse(b, cx - 20, baseY - 26, 20, 12);
                g.FillEllipse(b, cx, baseY - 22, 20, 12);
            }
            using (Pen p = new Pen(outline, 1.8f))
            {
                g.DrawEllipse(p, cx - 20, baseY - 26, 20, 12);
                g.DrawEllipse(p, cx, baseY - 22, 20, 12);
            }
        }

        static void TermCartoon(Graphics g, int ti, int S, int s, int k)
        {
            Color skyTop, skyBot, hillFar, hillNear, accent;
            switch (s)
            {
                case 0: skyTop = Color.FromArgb(186, 228, 196); skyBot = Color.FromArgb(236, 248, 224); hillFar = Color.FromArgb(176, 216, 178); hillNear = Color.FromArgb(110, 190, 128); accent = Color.FromArgb(120, 196, 116); break;
                case 1: skyTop = Color.FromArgb(178, 224, 246); skyBot = Color.FromArgb(234, 248, 255); hillFar = Color.FromArgb(160, 214, 196); hillNear = Color.FromArgb(88, 190, 150); accent = Color.FromArgb(255, 206, 84); break;
                case 2: skyTop = Color.FromArgb(252, 216, 168); skyBot = Color.FromArgb(255, 244, 224); hillFar = Color.FromArgb(232, 188, 138); hillNear = Color.FromArgb(222, 146, 86); accent = Color.FromArgb(232, 116, 60); break;
                default: skyTop = Color.FromArgb(196, 220, 238); skyBot = Color.FromArgb(238, 246, 250); hillFar = Color.FromArgb(180, 206, 222); hillNear = Color.FromArgb(140, 180, 206); accent = Color.FromArgb(255, 255, 255); break;
            }
            Rectangle rr = new Rectangle(6, 6, S - 12, S - 12);
            using (LinearGradientBrush bg = new LinearGradientBrush(rr, skyTop, skyBot, 90f)) g.FillRectangle(bg, rr);
            // 远景圆润山丘
            Ellipse(g, hillFar, (int)(S * 0.04), (int)(S * 0.46), S, (int)(S * 0.5));
            // 卡通云
            CartoonCloud(g, (int)(S * 0.14), (int)(S * 0.15), 44);
            // 大太阳 / 月亮，带腮红
            int scx = S / 2 - (int)(Math.Cos(k * 1.05) * S * 0.10), scy = (int)(S * 0.30), sr = (int)(S * 0.12);
            CartoonSun(g, scx, scy, sr, s == 3 ? Color.FromArgb(246, 248, 252) : Color.FromArgb(255, 216, 100));
            // 近景圆润山丘
            Ellipse(g, hillNear, (int)(S * 0.10), (int)(S * 0.60), S, (int)(S * 0.42));
            // 中央节气专属母题（每个节气独立图形，便于区分）
            TermMotif(g, ti, S, s, k);
        }

        // ---------------- 国漫风格挂件图标 ----------------
        static void TermGuoman(Graphics g, int ti, int S, int s, int k)
        {
            Color skyTop, skyBot, hillFar, hillNear, shade, accent, sunCol, outline;
            switch (s)
            {
                case 0: skyTop = Color.FromArgb(127, 201, 255); skyBot = Color.FromArgb(217, 246, 232); hillFar = Color.FromArgb(111, 191, 158); hillNear = Color.FromArgb(62, 158, 114); shade = Color.FromArgb(34, 116, 80); accent = Color.FromArgb(255, 143, 176); sunCol = Color.FromArgb(255, 211, 77); break;
                case 1: skyTop = Color.FromArgb(63, 169, 245); skyBot = Color.FromArgb(191, 239, 255); hillFar = Color.FromArgb(47, 168, 140); hillNear = Color.FromArgb(31, 142, 116); shade = Color.FromArgb(18, 104, 84); accent = Color.FromArgb(255, 225, 77); sunCol = Color.FromArgb(255, 198, 26); break;
                case 2: skyTop = Color.FromArgb(255, 178, 107); skyBot = Color.FromArgb(255, 232, 194); hillFar = Color.FromArgb(217, 138, 78); hillNear = Color.FromArgb(181, 101, 46); shade = Color.FromArgb(128, 68, 28); accent = Color.FromArgb(232, 90, 58); sunCol = Color.FromArgb(255, 154, 61); break;
                default: skyTop = Color.FromArgb(94, 127, 166); skyBot = Color.FromArgb(220, 233, 245); hillFar = Color.FromArgb(110, 143, 174); hillNear = Color.FromArgb(70, 104, 140); shade = Color.FromArgb(40, 66, 96); accent = Color.FromArgb(255, 255, 255); sunCol = Color.FromArgb(242, 246, 251); break;
            }
            outline = Color.FromArgb(38, 42, 52);
            Rectangle rr = new Rectangle(6, 6, S - 12, S - 12);
            using (LinearGradientBrush bg = new LinearGradientBrush(rr, skyTop, skyBot, 90f)) g.FillRectangle(bg, rr);

            int scx = S / 2 - (int)(Math.Cos(k * 1.05) * S * 0.10), scy = (int)(S * 0.30), sr = (int)(S * 0.13);
            // 漫画放射光线
            using (Pen ray = new Pen(Color.FromArgb(200, accent.R, accent.G, accent.B), 2.2f))
                for (int r = 0; r < 12; r++)
                {
                    double ang = r * Math.PI / 6;
                    g.DrawLine(ray, scx, scy, scx + (int)(Math.Cos(ang) * S * 0.42), scy + (int)(Math.Sin(ang) * S * 0.42));
                }
            // 太阳 / 月亮，粗描边赛璐璐块
            g.FillEllipse(new SolidBrush(sunCol), scx - sr, scy - sr, sr * 2, sr * 2);
            using (Pen p = new Pen(outline, 2.6f)) g.DrawEllipse(p, scx - sr, scy - sr, sr * 2, sr * 2);
            // 远景山（平涂 + 粗边）
            Ellipse(g, hillFar, (int)(S * 0.06), (int)(S * 0.44), S, (int)(S * 0.52));
            using (Pen p = new Pen(outline, 2f)) g.DrawEllipse(p, (int)(S * 0.06), (int)(S * 0.44), S, (int)(S * 0.52));
            // 近景山 + 赛璐璐暗部
            Ellipse(g, hillNear, (int)(S * 0.12), (int)(S * 0.62), S, (int)(S * 0.42));
            Ellipse(g, shade, (int)(S * 0.46), (int)(S * 0.66), S, (int)(S * 0.34));
            using (Pen p = new Pen(outline, 2.4f)) g.DrawEllipse(p, (int)(S * 0.12), (int)(S * 0.62), S, (int)(S * 0.42));
            // 中央漫画符号：每个节气独立母题，便于区分
            TermMotif(g, ti, S, s, k);
        }

        // ---------------- 影视风格挂件图标（电影剧照：通透分层、镜头光晕、轻遮幅） ----------------
        static void TermFilm(Graphics g, int ti, int S, int s, int k)
        {
            Color skyTop, skyBot, ridgeFar, ridgeMid, ridgeNear, shadow, glow;
            switch (s)
            {
                case 0: // 春：晨雾新绿
                    skyTop = Color.FromArgb(178, 219, 190); skyBot = Color.FromArgb(243, 240, 220);
                    ridgeFar = Color.FromArgb(160, 200, 170); ridgeMid = Color.FromArgb(112, 170, 130);
                    ridgeNear = Color.FromArgb(62, 128, 92); shadow = Color.FromArgb(40, 96, 70);
                    glow = Color.FromArgb(255, 236, 178); break;
                case 1: // 夏：葱郁晴光
                    skyTop = Color.FromArgb(150, 214, 232); skyBot = Color.FromArgb(232, 248, 228);
                    ridgeFar = Color.FromArgb(140, 206, 176); ridgeMid = Color.FromArgb(86, 178, 140);
                    ridgeNear = Color.FromArgb(38, 130, 100); shadow = Color.FromArgb(24, 92, 72);
                    glow = Color.FromArgb(255, 224, 130); break;
                case 2: // 秋：金色黄昏
                    skyTop = Color.FromArgb(244, 196, 130); skyBot = Color.FromArgb(252, 236, 202);
                    ridgeFar = Color.FromArgb(222, 166, 110); ridgeMid = Color.FromArgb(188, 124, 72);
                    ridgeNear = Color.FromArgb(138, 82, 44); shadow = Color.FromArgb(96, 54, 30);
                    glow = Color.FromArgb(255, 182, 104); break;
                default: // 冬：清透冷蓝
                    skyTop = Color.FromArgb(158, 192, 220); skyBot = Color.FromArgb(232, 242, 248);
                    ridgeFar = Color.FromArgb(150, 180, 204); ridgeMid = Color.FromArgb(108, 146, 178);
                    ridgeNear = Color.FromArgb(66, 104, 140); shadow = Color.FromArgb(44, 74, 104);
                    glow = Color.FromArgb(238, 246, 255); break;
            }
            Rectangle rr = new Rectangle(6, 6, S - 12, S - 12);
            using (LinearGradientBrush bg = new LinearGradientBrush(rr, skyTop, skyBot, 90f)) g.FillRectangle(bg, rr);

            int scx = S / 2 - (int)(Math.Cos(k * 1.05) * S * 0.10), scy = (int)(S * 0.30), sr = (int)(S * 0.12);

            // 镜头光晕：多层半透明同心圆
            for (int r = 3; r >= 1; r--)
            {
                int hr = sr + r * (int)(S * 0.06);
                using (SolidBrush b = new SolidBrush(Color.FromArgb(24 * r, glow.R, glow.G, glow.B)))
                    g.FillEllipse(b, scx - hr, scy - hr, hr * 2, hr * 2);
            }
            // 日 / 月
            g.FillEllipse(new SolidBrush(glow), scx - sr, scy - sr, sr * 2, sr * 2);
            using (Pen rim = new Pen(Color.FromArgb(120, 255, 255, 255), 1.5f))
                g.DrawEllipse(rim, scx - sr, scy - sr, sr * 2, sr * 2);

            // 三层山脊（大气透视：越远越淡越亮）
            Ellipse(g, ridgeFar, (int)(S * 0.04), (int)(S * 0.44), S, (int)(S * 0.52));
            Ellipse(g, ridgeMid, (int)(S * 0.10), (int)(S * 0.56), S, (int)(S * 0.44));
            Ellipse(g, ridgeNear, (int)(S * 0.16), (int)(S * 0.68), S, (int)(S * 0.36));
            // 近景山体暗部，增强体积感
            Ellipse(g, shadow, (int)(S * 0.44), (int)(S * 0.72), S, (int)(S * 0.28));

            // 节气专属母题（新芽 / 雨滴 / 麦穗 / 雪片等）
            TermMotif(g, ti, S, s, k);

            // 电影遮幅：上下轻暗条
            using (SolidBrush bar = new SolidBrush(Color.FromArgb(56, 0, 0, 0)))
            {
                g.FillRectangle(bar, rr.X, rr.Y, rr.Width, (int)(S * 0.08));
                g.FillRectangle(bar, rr.X, rr.Bottom - (int)(S * 0.08), rr.Width, (int)(S * 0.08));
            }
        }

        // 四季英雄胸像：春游侠 / 夏法师 / 秋剑士 / 冬冰法，作为游戏徽章主体
        static void TermHero(Graphics g, int S, int s, int k, Color core, Color rim, Color bright)
        {
            Color armor, gear, face, accent;
            switch (s)
            {
                case 0: // 春·游侠
                    armor = Color.FromArgb(53, 107, 70); gear = Color.FromArgb(94, 154, 106);
                    face = Color.FromArgb(234, 201, 166); accent = Color.FromArgb(155, 224, 138); break;
                case 1: // 夏·法师
                    armor = Color.FromArgb(42, 94, 120); gear = Color.FromArgb(62, 138, 166);
                    face = Color.FromArgb(232, 194, 158); accent = Color.FromArgb(191, 234, 245); break;
                case 2: // 秋·剑士
                    armor = Color.FromArgb(110, 70, 34); gear = Color.FromArgb(154, 102, 48);
                    face = Color.FromArgb(228, 188, 146); accent = Color.FromArgb(224, 146, 62); break;
                default: // 冬·冰法
                    armor = Color.FromArgb(56, 82, 118); gear = Color.FromArgb(86, 112, 152);
                    face = Color.FromArgb(234, 211, 190); accent = Color.FromArgb(220, 232, 245); break;
            }
            int cx = S / 2, headY = (int)(S * 0.44), hr = (int)(S * 0.17);

            // 肩甲
            Point[] shoulders = {
                new Point(cx - hr - 16, S - 18), new Point(cx - hr - 4, (int)(S * 0.66)),
                new Point(cx + hr + 4, (int)(S * 0.66)), new Point(cx + hr + 16, S - 18)
            };
            using (SolidBrush ab = new SolidBrush(armor)) g.FillPolygon(ab, shoulders);
            using (Pen sh = new Pen(Color.FromArgb(120, bright.R, bright.G, bright.B), 1.4f))
                g.DrawLine(sh, cx - hr, (int)(S * 0.70), cx + hr, (int)(S * 0.70));
            // 脖子
            Ellipse(g, Color.FromArgb(120, armor.R, armor.G, armor.B), cx - 7, headY + hr - 6, 14, 12);
            // 脸
            Ellipse(g, face, cx - hr, headY - hr, hr * 2, hr * 2);

            if (s == 0)
            {
                // 尖耳
                Point[] earL = { new Point(cx - hr, headY), new Point(cx - hr - 12, headY - 6), new Point(cx - hr, headY + 8) };
                Point[] earR = { new Point(cx + hr, headY), new Point(cx + hr + 12, headY - 6), new Point(cx + hr, headY + 8) };
                using (SolidBrush eb = new SolidBrush(face)) { g.FillPolygon(eb, earL); g.FillPolygon(eb, earR); }
                // 叶冠
                using (Pen cp = new Pen(gear, 3f))
                    g.DrawArc(cp, new Rectangle(cx - hr, headY - hr - 6, hr * 2, hr), 180, 180);
                Ellipse(g, accent, cx - hr + 4, headY - hr - 6, 10, 8);
                Ellipse(g, accent, cx + hr - 14, headY - hr - 6, 10, 8);
            }
            else if (s == 1)
            {
                // 兜帽（先画帽，再盖脸）
                Rectangle hood = new Rectangle(cx - hr - 4, headY - hr - 8, hr * 2 + 8, hr * 2 + 10);
                using (LinearGradientBrush hb = new LinearGradientBrush(hood, gear, armor, 90f))
                    g.FillEllipse(hb, hood);
                Ellipse(g, face, cx - hr, headY - hr, hr * 2, hr * 2);
                using (Pen hp = new Pen(accent, 1.6f))
                    g.DrawArc(hp, new Rectangle(cx - hr - 2, headY - hr - 4, hr * 2 + 4, hr * 2 + 6), 200, 140);
            }
            else if (s == 2)
            {
                // 头盔 + 盔缨
                Rectangle helm = new Rectangle(cx - hr - 2, headY - hr - 6, hr * 2 + 4, hr + 6);
                using (LinearGradientBrush hb = new LinearGradientBrush(helm, gear, armor, 90f))
                    g.FillEllipse(hb, helm);
                Ellipse(g, face, cx - hr, headY - hr + 4, hr * 2, hr * 2 - 4);
                Point[] plume = {
                    new Point(cx - 4, headY - hr - 4), new Point(cx + 10, headY - hr - 16), new Point(cx + 6, headY - hr + 2)
                };
                using (SolidBrush pb = new SolidBrush(accent)) g.FillPolygon(pb, plume);
                using (Pen vp = new Pen(armor, 2.4f)) g.DrawLine(vp, cx - hr + 3, headY + 2, cx + hr - 3, headY + 2);
            }
            else
            {
                // 毛领兜帽
                Rectangle hood = new Rectangle(cx - hr - 5, headY - hr - 8, hr * 2 + 10, hr * 2 + 12);
                using (LinearGradientBrush hb = new LinearGradientBrush(hood, gear, armor, 90f))
                    g.FillEllipse(hb, hood);
                Ellipse(g, face, cx - hr, headY - hr, hr * 2, hr * 2);
                using (Pen fp = new Pen(accent, 3f))
                    g.DrawArc(fp, new Rectangle(cx - hr - 3, headY - hr - 2, hr * 2 + 6, hr * 2 + 4), 30, 120);
            }

            // 眼睛
            Color eye = Color.FromArgb(40, 34, 30);
            Ellipse(g, eye, cx - 10, headY, 5, 5);
            Ellipse(g, eye, cx + 5, headY, 5, 5);
        }

        // ---------------- 游戏 3D 风格挂件图标（LOL / Dota 式 MOBA 技能徽章：暗场、放射辉光、金属边框、英雄胸像） ----------------
        static void TermGame(Graphics g, int ti, int S, int s, int k)
        {
            Color bgTop, bgBot, far, near, core, glow, rim, bright;
            switch (s)
            {
                case 0: // 春：翠玉森林
                    bgTop = Color.FromArgb(40, 74, 52); bgBot = Color.FromArgb(12, 26, 18);
                    far = Color.FromArgb(38, 80, 54); near = Color.FromArgb(22, 52, 34);
                    core = Color.FromArgb(28, 58, 38); glow = Color.FromArgb(132, 238, 160);
                    rim = Color.FromArgb(150, 206, 138); bright = Color.FromArgb(210, 255, 220); break;
                case 1: // 夏：青蓝风暴
                    bgTop = Color.FromArgb(34, 74, 92); bgBot = Color.FromArgb(10, 24, 34);
                    far = Color.FromArgb(32, 76, 94); near = Color.FromArgb(18, 50, 66);
                    core = Color.FromArgb(24, 54, 70); glow = Color.FromArgb(110, 220, 255);
                    rim = Color.FromArgb(132, 196, 220); bright = Color.FromArgb(220, 248, 255); break;
                case 2: // 秋：赤金荒原
                    bgTop = Color.FromArgb(78, 48, 24); bgBot = Color.FromArgb(26, 14, 8);
                    far = Color.FromArgb(86, 54, 26); near = Color.FromArgb(54, 32, 14);
                    core = Color.FromArgb(58, 36, 16); glow = Color.FromArgb(255, 180, 92);
                    rim = Color.FromArgb(214, 158, 92); bright = Color.FromArgb(255, 230, 190); break;
                default: // 冬：霜铁北境
                    bgTop = Color.FromArgb(36, 52, 80); bgBot = Color.FromArgb(12, 20, 36);
                    far = Color.FromArgb(40, 62, 94); near = Color.FromArgb(24, 40, 66);
                    core = Color.FromArgb(30, 46, 72); glow = Color.FromArgb(190, 222, 255);
                    rim = Color.FromArgb(138, 166, 206); bright = Color.FromArgb(236, 246, 255); break;
            }
            int cx = S / 2, cy = (int)(S * 0.56);
            Rectangle rr = new Rectangle(6, 6, S - 12, S - 12);
            using (LinearGradientBrush bg = new LinearGradientBrush(rr, bgTop, bgBot, 90f))
                g.FillRectangle(bg, rr);

            // 外圈暗金属框：先铺环带，再用内场渐变盖出中心
            Ellipse(g, Color.FromArgb(38, 32, 26), 8, 8, S - 16, S - 16);
            Rectangle inner = new Rectangle(18, 18, S - 36, S - 36);
            using (LinearGradientBrush ib = new LinearGradientBrush(inner, Color.FromArgb(20, 26, 22), bgBot, 90f))
                g.FillEllipse(ib, inner);

            // 中心放射光线
            using (Pen ray = new Pen(Color.FromArgb(24, glow.R, glow.G, glow.B), 2f))
                for (int r = 0; r < 12; r++)
                {
                    double a = r * Math.PI / 6;
                    g.DrawLine(ray, cx, cy, cx + (int)(Math.Cos(a) * S * 0.44), cy + (int)(Math.Sin(a) * S * 0.44));
                }
            // 中心辉光（多层半透明同心）
            for (int r = 3; r >= 1; r--)
            {
                int hr = (int)(S * 0.30) + r * (int)(S * 0.05);
                using (SolidBrush b = new SolidBrush(Color.FromArgb(20 * r, glow.R, glow.G, glow.B)))
                    g.FillEllipse(b, cx - hr, cy - hr, hr * 2, hr * 2);
            }

            // 两层圆润山脊剪影
            Ellipse(g, far, 6, (int)(S * 0.46), S, (int)(S * 0.56));
            Ellipse(g, near, 6, (int)(S * 0.62), S, (int)(S * 0.46));

            // 中央英雄胸像（四季各一个英雄原型）
            TermHero(g, S, s, k, core, rim, bright);

            // 节气专属母题（新芽 / 雨滴 / 麦穗 / 雪片等，退为点缀）
            TermMotif(g, ti, S, s, k);

            // 边框描边 + 左上高光 / 右下暗弧（压在场景边缘之上）
            using (Pen outer = new Pen(rim, 3f)) g.DrawEllipse(outer, 10, 10, S - 20, S - 20);
            using (Pen hl = new Pen(Color.FromArgb(180, bright.R, bright.G, bright.B), 2f))
                g.DrawArc(hl, 12, 12, S - 24, S - 24, 200, 120);
            using (Pen sh = new Pen(Color.FromArgb(70, 0, 0, 0), 2f))
                g.DrawArc(sh, 12, 12, S - 24, S - 24, 20, 120);
            using (Pen ir = new Pen(Color.FromArgb(90, rim.R, rim.G, rim.B), 1.4f))
                g.DrawEllipse(ir, inner);

            // 顶部冷光反光
            using (SolidBrush sheen = new SolidBrush(Color.FromArgb(24, 255, 255, 255)))
                g.FillEllipse(sheen, 22, 16, S - 44, (int)(S * 0.30));
        }

        // ---------------- 植物大战僵尸卡通风格：草坪条纹、大头植物、阳光币、粗描边 ----------------
        static void TermPvz(Graphics g, int ti, int S, int s, int k)
        {
            Color sky, grassA, grassB, body, leaf;
            switch (s)
            {
                case 0: // 春：嫩绿草坪
                    sky = Color.FromArgb(203, 239, 247); grassA = Color.FromArgb(134, 204, 95); grassB = Color.FromArgb(116, 189, 82);
                    body = Color.FromArgb(95, 184, 74); leaf = Color.FromArgb(67, 154, 60); break;
                case 1: // 夏：浓绿晴光
                    sky = Color.FromArgb(183, 230, 245); grassA = Color.FromArgb(111, 191, 88); grassB = Color.FromArgb(93, 175, 78);
                    body = Color.FromArgb(79, 168, 94); leaf = Color.FromArgb(60, 138, 72); break;
                case 2: // 秋：暖黄草地
                    sky = Color.FromArgb(247, 230, 184); grassA = Color.FromArgb(198, 169, 85); grassB = Color.FromArgb(179, 154, 72);
                    body = Color.FromArgb(201, 138, 62); leaf = Color.FromArgb(156, 106, 46); break;
                default: // 冬：霜白雪地
                    sky = Color.FromArgb(237, 245, 250); grassA = Color.FromArgb(211, 231, 240); grassB = Color.FromArgb(194, 220, 232);
                    body = Color.FromArgb(169, 203, 232); leaf = Color.FromArgb(127, 168, 204); break;
            }
            Rectangle rr = new Rectangle(6, 6, S - 12, S - 12);
            using (SolidBrush sb = new SolidBrush(sky)) g.FillRectangle(sb, rr);

            // 草坪横条纹
            int lawnY = (int)(S * 0.45), band = (int)(S * 0.112);
            for (int b = 0; b < 5; b++)
            {
                Color c = b % 2 == 0 ? grassA : grassB;
                using (SolidBrush gb = new SolidBrush(c))
                    g.FillRectangle(gb, rr.X, lawnY + b * band, rr.Width, band);
            }

            // 右上角阳光币
            int sunX = (int)(S * 0.80), sunY = (int)(S * 0.20), sr = 10;
            using (Pen rp = new Pen(Color.FromArgb(230, 150, 60), 2f))
                for (int r = 0; r < 8; r++)
                {
                    double a = r * Math.PI / 4;
                    g.DrawLine(rp, sunX, sunY, sunX + (int)(Math.Cos(a) * 15), sunY + (int)(Math.Sin(a) * 15));
                }
            EllipseInk(g, Color.FromArgb(255, 217, 74), Color.FromArgb(230, 150, 60), sunX - sr, sunY - sr, sr * 2, sr * 2, 2f);

            int cx = S / 2, cy = (int)(S * 0.56), hr = (int)(S * 0.22);
            int p = ti % 8; // 8 种经典单位轮换

            // 植物底叶（僵尸除外）
            if (p != 6)
            {
                Ellipse(g, leaf, cx - hr - 10, cy + hr - 6, 22, 14);
                Ellipse(g, leaf, cx + hr - 12, cy + hr - 6, 22, 14);
            }

            switch (p)
            {
                case 0: PvzPeashooter(g, cx, cy, hr, body, leaf, false); break;
                case 1: PvzSunflower(g, cx, cy, hr); break;
                case 2: PvzWallnut(g, cx, cy, hr); break;
                case 3: PvzPotatoMine(g, cx, cy, hr); break;
                case 4: PvzPeashooter(g, cx, cy, hr, Color.FromArgb(127, 184, 224), Color.FromArgb(80, 140, 180), true); break;
                case 5: PvzChomper(g, cx, cy, hr); break;
                case 6: PvzZombie(g, cx, cy, hr); break;
                default: PvzMushroom(g, cx, cy, hr, body); break;
            }
        }

        // PVZ 通用：大眼睛（白仁 + 黑瞳）
        static void PvzEyes(Graphics g, int cx, int cy, int hr)
        {
            int gap = hr / 2;
            Ellipse(g, Color.White, cx - gap - 8, cy - 9, 16, 18);
            Ellipse(g, Color.White, cx + gap - 8, cy - 9, 16, 18);
            Ellipse(g, Ink, cx - gap - 4, cy - 3, 7, 8);
            Ellipse(g, Ink, cx + gap - 4, cy - 3, 7, 8);
        }

        // 豌豆射手 / 寒冰射手
        static void PvzPeashooter(Graphics g, int cx, int cy, int hr, Color body, Color dark, bool snow)
        {
            // 头部
            Rectangle headR = new Rectangle(cx - hr, cy - hr, hr * 2, hr * 2);
            using (LinearGradientBrush hb = new LinearGradientBrush(headR, body, dark, 90f)) g.FillEllipse(hb, headR);
            using (Pen op = new Pen(Ink, 2.6f)) g.DrawEllipse(op, headR);
            // 右侧发射管
            Rectangle tube = new Rectangle(cx + hr - 8, cy - 9, 26, 18);
            using (SolidBrush tb = new SolidBrush(dark)) g.FillRectangle(tb, tube);
            Ellipse(g, Ink, cx + hr + 12, cy - 7, 10, 14);
            PvzEyes(g, cx, cy, hr);
            if (snow) Ellipse(g, Color.White, cx - hr + 4, cy - hr - 6, hr * 2 - 8, 12);
        }

        // 向日葵
        static void PvzSunflower(Graphics g, int cx, int cy, int hr)
        {
            Color petal = Color.FromArgb(255, 210, 63), face = Color.FromArgb(246, 227, 154);
            for (int r = 0; r < 8; r++)
            {
                double a = r * Math.PI / 4;
                int px = cx + (int)(Math.Cos(a) * (hr - 2));
                int py = cy + (int)(Math.Sin(a) * (hr - 2));
                Ellipse(g, petal, px - 6, py - 8, 12, 16);
            }
            EllipseInk(g, face, Ink, cx - hr + 5, cy - hr + 5, hr * 2 - 10, hr * 2 - 10, 2.4f);
            PvzEyes(g, cx, cy, hr);
            using (Pen mp = new Pen(Ink, 2.2f)) g.DrawArc(mp, new Rectangle(cx - 12, cy + 6, 24, 16), 10, 160);
        }

        // 坚果
        static void PvzWallnut(Graphics g, int cx, int cy, int hr)
        {
            Color nut = Color.FromArgb(185, 138, 78), dark = Color.FromArgb(138, 98, 50);
            Rectangle nutR = new Rectangle(cx - hr + 3, cy - hr - 4, hr * 2 - 6, hr * 2 + 8);
            using (LinearGradientBrush nb = new LinearGradientBrush(nutR, nut, dark, 90f)) g.FillEllipse(nb, nutR);
            using (Pen op = new Pen(Ink, 2.6f)) g.DrawEllipse(op, nutR);
            // 裂纹
            using (Pen cp = new Pen(dark, 2f))
            {
                g.DrawLine(cp, cx - 6, cy - hr + 4, cx, cy - 6);
                g.DrawLine(cp, cx, cy - 6, cx - 4, cy + 6);
            }
            PvzEyes(g, cx, cy, hr);
            using (Pen mp = new Pen(Ink, 2.2f)) g.DrawArc(mp, new Rectangle(cx - 10, cy + 8, 20, 14), 10, 160);
        }

        // 土豆地雷
        static void PvzPotatoMine(Graphics g, int cx, int cy, int hr)
        {
            Color potato = Color.FromArgb(169, 116, 63), dark = Color.FromArgb(122, 82, 44);
            Rectangle pR = new Rectangle(cx - hr - 2, cy - hr / 2, hr * 2 + 4, hr + 10);
            using (SolidBrush pb = new SolidBrush(potato)) g.FillEllipse(pb, pR);
            using (Pen op = new Pen(Ink, 2.6f)) g.DrawEllipse(op, pR);
            // 引信
            using (Pen fp = new Pen(dark, 2.4f)) g.DrawLine(fp, cx, cy - hr / 2, cx + 6, cy - hr - 8);
            EllipseInk(g, Color.FromArgb(224, 82, 74), Color.FromArgb(150, 40, 36), cx + 2, cy - hr - 14, 12, 12, 1.8f);
            PvzEyes(g, cx, cy + 2, hr);
        }

        // 大嘴花
        static void PvzChomper(Graphics g, int cx, int cy, int hr)
        {
            Color body = Color.FromArgb(138, 111, 184), mouth = Color.FromArgb(58, 42, 74);
            Rectangle headR = new Rectangle(cx - hr, cy - hr, hr * 2, hr * 2);
            using (LinearGradientBrush hb = new LinearGradientBrush(headR, body, Color.FromArgb(96, 76, 132), 90f)) g.FillEllipse(hb, headR);
            using (Pen op = new Pen(Ink, 2.6f)) g.DrawEllipse(op, headR);
            // 大嘴
            Ellipse(g, mouth, cx - hr + 6, cy + 2, hr * 2 - 12, hr - 2);
            // 牙齿
            Point[] t1 = { new Point(cx - hr + 8, cy + 2), new Point(cx - hr + 14, cy + 10), new Point(cx - hr + 18, cy + 2) };
            Point[] t2 = { new Point(cx + hr - 18, cy + 2), new Point(cx + hr - 14, cy + 10), new Point(cx + hr - 8, cy + 2) };
            using (SolidBrush tb = new SolidBrush(Color.White)) { g.FillPolygon(tb, t1); g.FillPolygon(tb, t2); }
            PvzEyes(g, cx, cy - 8, hr);
        }

        // 僵尸
        static void PvzZombie(Graphics g, int cx, int cy, int hr)
        {
            Color skin = Color.FromArgb(154, 168, 138), dark = Color.FromArgb(110, 122, 96);
            // 肩胸
            Point[] shoulders = {
                new Point(cx - hr - 12, cy + hr + 10), new Point(cx - hr - 2, cy + hr - 4),
                new Point(cx + hr + 2, cy + hr - 4), new Point(cx + hr + 12, cy + hr + 10)
            };
            using (SolidBrush sb = new SolidBrush(dark)) g.FillPolygon(sb, shoulders);
            Rectangle headR = new Rectangle(cx - hr, cy - hr, hr * 2, hr * 2);
            using (LinearGradientBrush hb = new LinearGradientBrush(headR, skin, dark, 90f)) g.FillEllipse(hb, headR);
            using (Pen op = new Pen(Ink, 2.6f)) g.DrawEllipse(op, headR);
            // 头顶乱发
            Ellipse(g, dark, cx - hr + 2, cy - hr - 6, 12, 10);
            Ellipse(g, dark, cx + hr - 14, cy - hr - 4, 12, 10);
            // 凹陷眼窝
            Ellipse(g, Color.White, cx - hr / 2 - 8, cy - 9, 16, 16);
            Ellipse(g, Color.White, cx + hr / 2 - 8, cy - 9, 16, 16);
            Ellipse(g, Ink, cx - hr / 2 - 3, cy - 3, 6, 7);
            Ellipse(g, Ink, cx + hr / 2 - 3, cy - 3, 6, 7);
            // 张嘴
            Ellipse(g, Ink, cx - 9, cy + 8, 18, 12);
        }

        // 蘑菇
        static void PvzMushroom(Graphics g, int cx, int cy, int hr, Color cap)
        {
            // 菌柄
            using (SolidBrush st = new SolidBrush(Color.FromArgb(237, 230, 214)))
                g.FillRectangle(st, cx - 9, cy - 2, 18, hr + 4);
            // 菌盖
            Rectangle capR = new Rectangle(cx - hr - 2, cy - hr - 4, hr * 2 + 4, hr + 10);
            using (LinearGradientBrush cb = new LinearGradientBrush(capR, cap, Color.FromArgb(cap.R * 70 / 100, cap.G * 70 / 100, cap.B * 70 / 100), 90f))
                g.FillEllipse(cb, capR);
            using (Pen op = new Pen(Ink, 2.6f)) g.DrawEllipse(op, capR);
            // 菌盖斑点
            Ellipse(g, Color.White, cx - 14, cy - hr, 7, 7);
            Ellipse(g, Color.White, cx + 6, cy - hr + 2, 8, 8);
            PvzEyes(g, cx, cy + 4, hr);
        }


        // 挂件默认图标：当前佩戴的等级徽章（未手动选择时即已获得的最高等级徽章）；资源异常时回退应用 Logo
        public static Bitmap WidgetDefaultBitmap(int size)
        {
            try
            {
                Bitmap b = Level.Badge(size);
                if (b != null) return b;
            }
            catch { }
            return Ui.AppIconBitmap(size);
        }

        public static Bitmap WidgetBitmap(string key, int size)
        {
            if (string.IsNullOrEmpty(key)) return WidgetDefaultBitmap(size);
            int ti = Array.IndexOf(TermKeys, key);
            if (ti < 0) return WidgetDefaultBitmap(size);
            string ck = key + "_" + size + "_" + AppData.WidgetStyle;
            if (_widget.ContainsKey(ck)) return _widget[ck];

            const int S = 128;
            bool gameStyle = (AppData.WidgetStyle == "game" || AppData.WidgetStyle == "pvz");
            // 优先用内嵌插画位图（五套画风统一走这条路），没有再退回程序化矢量绘制
            Bitmap art = gameStyle ? PvzBitmap(key) : ArtBitmap(AppData.WidgetStyle, key);
            if (art != null)
            {
                Bitmap artOut = new Bitmap(size, size);
                using (Graphics g2 = Graphics.FromImage(artOut))
                {
                    g2.SmoothingMode = SmoothingMode.AntiAlias;
                    g2.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g2.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g2.Clear(Color.Transparent);
                    int pad = gameStyle ? size / 16 : 0;
                    g2.DrawImage(art, pad, pad, size - pad * 2, size - pad * 2);
                }
                _widget[ck] = artOut;
                return artOut;
            }

            Bitmap hi = new Bitmap(S, S);
            using (Graphics g = Graphics.FromImage(hi))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                int s = ti / 6, k = ti % 6;
                Rectangle rr = new Rectangle(6, 6, S - 12, S - 12);
                {
                using (GraphicsPath clip = new GraphicsPath())
                {
                    clip.AddEllipse(rr);
                    g.SetClip(clip, CombineMode.Replace);
                    switch (AppData.WidgetStyle)
                    {
                        case "cartoon": TermCartoon(g, ti, S, s, k); break;
                        case "guoman": TermGuoman(g, ti, S, s, k); break;
                        case "film": TermFilm(g, ti, S, s, k); break;
                        default:
                            using (LinearGradientBrush bg = new LinearGradientBrush(rr, TermSkyTop(s), TermSkyBot(s), 90f))
                                g.FillRectangle(bg, rr);
                            // 远山（淡墨青）
                            Ellipse(g, TermHillFar(s), 0, (int)(S * 0.58), S, (int)(S * 0.5));
                            // 近山（青绿/赭石/墨青，墨线勾边）
                            EllipseInk(g, TermHill(s), Ink, (int)(S * 0.24), (int)(S * 0.66), (int)(S * 0.8), (int)(S * 0.5), 1.6f);
                            // 日 / 月，描金勾边
                            int scx = S / 2 + (int)(Math.Cos(k * 1.05) * S * 0.14), scy = (int)(S * 0.30), sr = (int)(S * 0.12);
                            EllipseInk(g, TermSun(s), Gold, scx - sr, scy - sr, sr * 2, sr * 2, 1.4f);
                            TermMotif(g, ti, S, s, k);
                            break;
                    }
                }
                g.ResetClip();
                using (GraphicsPath ring = new GraphicsPath())
                {
                    ring.AddEllipse(rr);
                    using (Pen rp = new Pen(Color.FromArgb(220, 196, 132), 2)) g.DrawPath(rp, ring);
                    Rectangle inner = new Rectangle(rr.X + 4, rr.Y + 4, rr.Width - 8, rr.Height - 8);
                    using (GraphicsPath ir = new GraphicsPath())
                    {
                        ir.AddEllipse(inner);
                        using (Pen ip = new Pen(Color.FromArgb(70, Ink.R, Ink.G, Ink.B), 1)) g.DrawPath(ip, ir);
                    }
                }
                }
            }

            Bitmap outb = hi;
            if (size != S)
            {
                outb = new Bitmap(size, size);
                using (Graphics g = Graphics.FromImage(outb))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.Clear(Color.Transparent);
                    g.DrawImage(hi, 0, 0, size, size);
                }
                hi.Dispose();
            }
            _widget[ck] = outb;
            return outb;
        }

        
        public static bool IsSeasonKey(string key) { return Array.IndexOf(SeasonKeys, key) >= 0; }

        // 程序化生成的石材（花岗岩质感）平铺单元，用于“纹理”边框
        private static Bitmap _stone;
        public static Bitmap StoneTile()
        {
            if (_stone != null) return _stone;
            int S = 64;
            _stone = new Bitmap(S, S);
            Random rnd = new Random(20261210);
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    int v = 196 + rnd.Next(-22, 22);
                    int g = v + rnd.Next(-6, 6);
                    _stone.SetPixel(x, y, Color.FromArgb(255, Math.Max(150, Math.Min(230, g)), Math.Max(150, Math.Min(230, g)), Math.Max(150, Math.Min(230, v))));
                }
            // 点缀大小不一的石粒斑点
            for (int i = 0; i < 90; i++)
            {
                int x = rnd.Next(S), y = rnd.Next(S), r = rnd.Next(1, 3);
                int shade = rnd.Next(150, 230);
                using (SolidBrush br = new SolidBrush(Color.FromArgb(shade, shade, shade)))
                    _stone.SetPixel(x, y, Color.FromArgb(shade, shade, shade));
            }
            return _stone;
        }


        static Bitmap BuiltinTile(string key)
        {
            if (_zTile != null && _zKey == key) return _zTile;
            if (_zTile != null) { _zTile.Dispose(); _zTile = null; }
            _zKey = key;
            try
            {
                System.Reflection.Assembly asm = System.Reflection.Assembly.GetExecutingAssembly();
                Stream st = asm.GetManifestResourceStream(ResName(key));
                if (st == null) return null;
                using (Image src = Image.FromStream(st))
                {
                    Bitmap tile = new Bitmap(256, 256);
                    using (Graphics g = Graphics.FromImage(tile))
                    {
                        g.Clear(Color.Transparent);
                        ImageAttributes ia = new ImageAttributes();
                        float[][] cm = {
                            new float[]{1,0,0,0,0},
                            new float[]{0,1,0,0,0},
                            new float[]{0,0,1,0,0},
                            new float[]{0,0,0,0.32f,0},
                            new float[]{0,0,0,0,1}
                        };
                        ia.SetColorMatrix(new ColorMatrix(cm));
                        g.DrawImage(src, new Rectangle(0, 0, 256, 256), 0, 0, src.Width, src.Height, GraphicsUnit.Pixel, ia);
                        ia.Dispose();
                    }
                    _zTile = tile;
                }
            }
            catch { _zTile = null; }
            return _zTile;
        }

        public static Color BaseColor(string key)
        {
            switch (key)
            {
                case "red": return Color.FromArgb(232, 68, 59);
                case "orange": return Color.FromArgb(242, 122, 46);
                case "yellow": return Color.FromArgb(232, 184, 58);
                case "green": return Color.FromArgb(63, 166, 90);
                case "cyan": return Color.FromArgb(55, 169, 184);
                case "blue": return Color.FromArgb(62, 127, 232);
                case "purple": return Color.FromArgb(138, 95, 214);
            }
            if (!string.IsNullOrEmpty(key) && key.StartsWith("#") && key.Length == 7)
            {
                try { return ColorTranslator.FromHtml(key); } catch { }
            }
            return Theme.Light ? Color.FromArgb(90, 100, 116) : Color.FromArgb(235, 240, 248);
        }

        public static Color BorderColor(int alpha)
        {
            Color c = BaseColor(AppData.BorderColor);
            return Color.FromArgb(alpha, c.R, c.G, c.B);
        }

        public static DashStyle Dash()
        {
            switch (AppData.BorderStyle)
            {
                case "dash": return DashStyle.Dash;
                case "pattern": return DashStyle.DashDotDot;
                default: return DashStyle.Solid;
            }
        }

        // 生肖/国风序号 → 对应四季自然景色
        static string SeasonFor(string key)
        {
            int zi = Array.IndexOf(AnimalKeys, key);
            if (zi >= 0) return SeasonKeys[zi % 4];
            int ci = Array.IndexOf(ConstellationKeys, key);
            if (ci >= 0) return SeasonKeys[ci % 4];
            int gi = Array.IndexOf(GuofengKeys, key);
            if (gi >= 0) return SeasonKeys[gi % 4];
            // 四君子按植物季节配景：梅冬、兰春、竹夏、菊秋
            int ji = Array.IndexOf(JunziKeys, key);
            if (ji >= 0) return SeasonKeys[(ji + 3) % 4];
            return SeasonKeys[0];
        }

        // 单幅封面裁剪铺入矩形，按指定透明度淡化
        static void DrawCoverAlpha(Graphics g, Bitmap src, Rectangle r, int alpha)
        {
            float sc = Math.Max((float)r.Width / src.Width, (float)r.Height / src.Height);
            int w = (int)(src.Width * sc), h = (int)(src.Height * sc);
            int x = r.X - (w - r.Width) / 2, y = r.Y - (h - r.Height) / 2;
            ImageAttributes ia = new ImageAttributes();
            float[][] cm = {
                new float[]{1,0,0,0,0},
                new float[]{0,1,0,0,0},
                new float[]{0,0,1,0,0},
                new float[]{0,0,0,alpha / 255f,0},
                new float[]{0,0,0,0,1}
            };
            ia.SetColorMatrix(new ColorMatrix(cm));
            g.DrawImage(src, new Rectangle(x, y, w, h), 0, 0, src.Width, src.Height, GraphicsUnit.Pixel, ia);
            ia.Dispose();
        }

        // 按全局不透明度因子生成图像透明度属性
        public static ImageAttributes AlphaAttr(double o)
        {
            ImageAttributes ia = new ImageAttributes();
            float[][] cm = {
                new float[]{1,0,0,0,0},
                new float[]{0,1,0,0,0},
                new float[]{0,0,1,0,0},
                new float[]{0,0,0,(float)o,0},
                new float[]{0,0,0,0,1}
            };
            ia.SetColorMatrix(new ColorMatrix(cm));
            return ia;
        }

        // ===== 液态玻璃材质（甲·渐进改版）=====
        // 只在原有皮肤层之外叠加：模糊底 / 纯色薄雾 / 内侧高光 / 外阴影 / hover 浮起。
        // 生肖·星座·四君子·水彩花卉·自定义皮肤与单格背景图的绘制分支一字未改，材质层按 image 降强度。
        public static float GlassStrength()
        {
            return 0.45f + 0.55f * (float)Theme.Opacity;
        }

        // 三档材质（参考 Atrium Desktop 的 Clear / Frosted / Tinted）：
        // 清晰=少模糊、亮边更强；磨砂=已拍板的默认观感；加深=更浓的冷色蒙版，适合浅壁纸。
        public static float MatBlur() { return AppData.GlassMaterial == 0 ? 0.44f : AppData.GlassMaterial == 2 ? 0.88f : 0.78f; }
        public static float MatTint() { return AppData.GlassMaterial == 0 ? 10f : AppData.GlassMaterial == 2 ? 78f : 30f; }
        public static float MatHi() { return AppData.GlassMaterial == 0 ? 1.32f : AppData.GlassMaterial == 2 ? 0.86f : 1f; }

        // 外圈软光晕：两层递减的宽亮边，呼应 Atrium 的「边框高光带渐变折射与软光晕」
        public static void GlassGlow(Graphics g, Rectangle r, bool hovered)
        {
            float m = GlassStrength() * MatHi() * (hovered ? 1.25f : 1f);
            for (int i = 0; i < 2; i++)
            {
                int infl = i == 0 ? Dpi.S(3) : Dpi.S(1);
                Rectangle rr = Rectangle.Inflate(r, infl, infl);
                int a = (int)((i == 0 ? 20 : 34) * m);
                using (GraphicsPath p = Frost.EdgePath(rr, Dpi.S(AppData.GlassRadius) + Dpi.S(2)))
                using (Pen pen = new Pen(Color.FromArgb(a, 236, 247, 255), Dpi.S(i == 0 ? 6 : 3)))
                    g.DrawPath(pen, p);
            }
        }

        // 外阴影：hover 时更深更宽，配合整格上移做出「浮起」
        public static void GlassShadow(Graphics g, Rectangle r, bool hovered)
        {
            float m = GlassStrength();
            int off = Dpi.S(hovered ? 7 : 4);
            int a = (int)((hovered ? 76 : 46) * m);
            Rectangle sr = new Rectangle(r.X, r.Y + off, r.Width, r.Height);
            using (GraphicsPath sp = Frost.EdgePath(sr, Dpi.S(AppData.GlassRadius)))
            using (Pen sh = new Pen(Color.FromArgb(a, 4, 8, 16), Dpi.S(hovered ? 9 : 6)))
                g.DrawPath(sh, sp);
        }

        // 静态毛玻璃底：仅「无皮肤」时使用；有皮肤时绝不覆盖图案
        static void GlassBase(Graphics g, GraphicsPath gp, Rectangle r, Rectangle screen)
        {
            if (screen.Width <= 0 || screen.Height <= 0) return;
            Bitmap blur = Frost.BlurCrop(screen);
            if (blur == null) return;
            float m = GlassStrength();
            Region old = g.Clip;
            using (Region clip = new Region(gp))
            using (ImageAttributes ia = AlphaAttr(Math.Max(0.1, MatBlur() * m)))
            {
                g.Clip = clip;
                g.DrawImage(blur, new Rectangle(0, 0, blur.Width, blur.Height), 0, 0, blur.Width, blur.Height, GraphicsUnit.Pixel, ia);
                g.Clip = old;
            }
            using (Brush tint = new SolidBrush(Color.FromArgb((int)(MatTint() * m), 18, 28, 44)))
                g.FillPath(tint, gp);
        }

        // 玻璃材质层：纯色半透明薄雾 + 内侧 1px 高光边（纯色液态玻璃，不做任何渐变）
        // 原先这里是 45° 斜向渐变 + 上缘竖向高光带；改为整块一层均匀实色，hover 略提亮。
        static void GlassOverlay(Graphics g, GraphicsPath gp, Rectangle r, bool hovered, bool image)
        {
            float m = GlassStrength() * (image ? 0.5f : 1f) * (hovered ? 1.12f : 1f) * MatHi();
            int a = (int)Math.Min(255, (hovered ? 44 : 32) * m);
            using (SolidBrush veil = new SolidBrush(Color.FromArgb(a, 255, 255, 255)))
                g.FillPath(veil, gp);
            Rectangle ir = new Rectangle(r.X + 1, r.Y + 1, r.Width - 2, r.Height - 2);
            using (GraphicsPath ip = Frost.EdgePath(ir, Math.Max(2, Dpi.S(AppData.GlassRadius) - 1)))
            using (Pen hi = new Pen(Color.FromArgb((int)Math.Min(255, (hovered ? 165 : 112) * m), 250, 253, 255), Math.Max(1, Dpi.S(1))))
                g.DrawPath(hi, ip);
        }

        // 材质总入口：原 PaintSkin 为既有皮肤绘制，玻璃层在其前后叠加，可随开关整体回退
        public static void Paint(Graphics g, GraphicsPath gp, Rectangle r, Color accent, Bitmap gridBg, string gridFill, bool hovered, Rectangle screen)
        {
            bool image = gridBg != null || AppData.Skin != "none";
            if (AppData.Glass && !image) GlassBase(g, gp, r, screen);
            PaintSkin(g, gp, r, accent, gridBg, gridFill);
            if (AppData.Glass) GlassOverlay(g, gp, r, hovered, image);
        }

        // 皮肤主体花纹：在路径裁剪内铺底，accent 取边框色做点缀；gridBg 为该格单独设置的背景图（优先，仅作用本格）
        static void PaintSkin(Graphics g, GraphicsPath gp, Rectangle r, Color accent, Bitmap gridBg, string gridFill)
        {
            double o = Theme.Opacity;

            // 方格单独设置的背景图优先，只影响本格，其他方格仍走全局皮肤
            if (gridBg != null)
            {
                Region oldClip = g.Clip;
                using (Region clip = new Region(gp))
                using (ImageAttributes ia = AlphaAttr(o))
                {
                    g.Clip = clip;
                    if (gridFill == "tile")
                    {
                        int tile = Dpi.S(180);
                        for (int y = r.Y; y < r.Bottom; y += tile)
                            for (int x = r.X; x < r.Right; x += tile)
                                g.DrawImage(gridBg, new Rectangle(x, y, tile, tile), 0, 0, gridBg.Width, gridBg.Height, GraphicsUnit.Pixel, ia);
                    }
                    else
                    {
                        g.DrawImage(gridBg, r, 0, 0, gridBg.Width, gridBg.Height, GraphicsUnit.Pixel, ia);
                    }
                    g.Clip = oldClip;
                }
                // 压一层暗色半透层，保证浅色图标/文字可读（与全局皮肤一致）
                int veilBg = Math.Max(6, (int)(150 * o));
                using (Brush body = new SolidBrush(Color.FromArgb(veilBg, 22, 27, 38)))
                    g.FillPath(body, gp);
                return;
            }

            string s = AppData.Skin;
            if (s == "none")
            {
                int a = Math.Max(6, Theme.BgAlpha);
                using (Brush body = new SolidBrush(Color.FromArgb(a, Theme.Panel)))
                    g.FillPath(body, gp);
                return;
            }

            if (s == "custom")
            {
                Bitmap img = CustImage();
                if (img == null) return;
                Region oldClip = g.Clip;
                using (Region clip = new Region(gp))
                using (ImageAttributes ia = AlphaAttr(o))
                {
                    g.Clip = clip;
                    if (AppData.CustomFill == "stretch")
                    {
                        g.DrawImage(img, r, 0, 0, img.Width, img.Height, GraphicsUnit.Pixel, ia);
                    }
                    else
                    {
                        int tile = Dpi.S(180);
                        for (int y = r.Y; y < r.Bottom; y += tile)
                            for (int x = r.X; x < r.Right; x += tile)
                                g.DrawImage(img, new Rectangle(x, y, tile, tile), 0, 0, img.Width, img.Height, GraphicsUnit.Pixel, ia);
                    }
                    g.Clip = oldClip;
                }
                return;
            }

            // 内置生肖/星座/四君子：单幅专属图，只铺一次、不重复平铺；图与暗色压层都按全局透明度淡化
            Region old = g.Clip;
            using (Region clip = new Region(gp))
            {
                g.Clip = clip;
                Bitmap sc = IsZodiac(AppData.SkinKey) ? ZbgImage(AppData.SkinKey)
                    : IsConstellation(AppData.SkinKey) ? CbgImage(AppData.SkinKey)
                    : IsJunzi(AppData.SkinKey) ? JunziImage(AppData.SkinKey)
                    : IsFlower(AppData.SkinKey) ? FlowerImage(AppData.SkinKey)
                    : SeasonImage(SeasonFor(AppData.SkinKey));
                if (sc != null) DrawCoverAlpha(g, sc, r, (int)(220 * o));
                g.Clip = old;
            }
            // 四君子是浅色纸面插图，压层换成更淡的暖色；水彩花卉同理用更轻的冷绿薄纱，保留淡青白花的通透感
            bool flower = IsFlower(AppData.SkinKey);
            bool light = IsJunzi(AppData.SkinKey) || flower;
            int veilA = Math.Max(6, (int)((flower ? 64 : light ? 84 : 150) * o));
            Color veilCol = flower ? Color.FromArgb(veilA, 24, 36, 32)
                : light ? Color.FromArgb(veilA, 30, 24, 18) : Color.FromArgb(veilA, 22, 27, 38);
            using (Brush body = new SolidBrush(veilCol))
                g.FillPath(body, gp);
        }
    }

    // 通用界面件：应用图标（与托盘一致）+ 现代扁平按钮
    static class Ui
    {
        static GraphicsPath AppIconPath(Rectangle r, int radius)
        {
            GraphicsPath p = new GraphicsPath();
            p.AddEllipse(r);
            return p;
        }

        // 应用图标总入口：默认白鸽衔橄榄枝（Logo.cs）；
        // 用户开启「用徽章作 logo」后，弹窗标题栏 / 面板 / 托盘 / 关于页全部改用当前佩戴徽章。
        public static Bitmap AppIconBitmap(int size)
        {
            if (AppData.LogoBadge)
            {
                try
                {
                    Bitmap b = Level.LogoBitmap(size);
                    if (b != null) return b;
                }
                catch { }
            }
            return BrandLogo.Render(size);
        }

        // 版本奖章（关于页 logo）：优先读取内嵌透明底奖章 PNG，缺失时回退应用图标
        public static Bitmap VersionMedalBitmap(int size)
        {
            try
            {
                using (Stream st = typeof(Ui).Assembly.GetManifestResourceStream("medal_personal.png"))
                {
                    if (st != null)
                    {
                        using (Bitmap src = new Bitmap(st))
                        {
                            if (size <= 0) size = src.Width;
                            Bitmap bmp = new Bitmap(size, size, PixelFormat.Format32bppPArgb);
                            using (Graphics g = Graphics.FromImage(bmp))
                            {
                                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                                g.SmoothingMode = SmoothingMode.AntiAlias;
                                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                                g.Clear(Color.Transparent);
                                using (ImageAttributes ia = new ImageAttributes())
                                {
                                    ia.SetWrapMode(WrapMode.TileFlipXY);
                                    g.DrawImage(src, new Rectangle(0, 0, size, size), 0, 0, src.Width, src.Height, GraphicsUnit.Pixel, ia);
                                }
                            }
                            return bmp;
                        }
                    }
                }
            }
            catch { }
            return AppIconBitmap(size);
        }

        // 旧版 logo（橙色圆底「格」字），保留备用：如需回退，把 AppIconBitmap 改为返回 AppIconBitmapOrange 即可
        public static Bitmap AppIconBitmapOrange(int size)
        {
            const int S = 128;
            Bitmap hi = new Bitmap(S, S);
            using (Graphics g = Graphics.FromImage(hi))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
                g.Clear(Color.Transparent);
                Rectangle rr = new Rectangle(8, 8, S - 16, S - 16);
                using (GraphicsPath p = AppIconPath(rr, 30))
                {
                    using (LinearGradientBrush br = new LinearGradientBrush(rr, Color.FromArgb(255, 182, 66), Color.FromArgb(255, 128, 22), 45f))
                        g.FillPath(br, p);
                    using (SolidBrush hl = new SolidBrush(Color.FromArgb(52, 255, 255, 255)))
                        g.FillPath(hl, p);
                    using (Pen edge = new Pen(Color.FromArgb(70, 196, 116, 22), 2))
                        g.DrawPath(edge, p);
                }
                StringFormat sf = new StringFormat();
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                using (Font f = new Font("Microsoft YaHei", 70f, FontStyle.Bold, GraphicsUnit.Pixel))
                using (Brush w = new SolidBrush(Color.FromArgb(38, 20, 4)))
                    g.DrawString("格", f, w, new RectangleF(0, 0, S, S), sf);
            }
            if (size == S) return hi;
            Bitmap outb = new Bitmap(size, size);
            using (Graphics g = Graphics.FromImage(outb))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                g.DrawImage(hi, 0, 0, size, size);
            }
            hi.Dispose();
            return outb;
        }

        static Icon taskbarIcon;
        // 所有显示在任务栏的窗口统一使用同一枚应用 logo
        public static void EnsureTaskbarIcons()
        {
            if (taskbarIcon == null)
            {
                try { taskbarIcon = AppIcon(); } catch { return; }
            }
            foreach (Form f in Application.OpenForms)
            {
                if (f == null || f.IsDisposed || !f.ShowInTaskbar) continue;
                if (!ReferenceEquals(f.Icon, taskbarIcon))
                {
                    try { f.Icon = taskbarIcon; } catch { }
                }
            }
        }

        [System.Runtime.InteropServices.DllImport("shell32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        static extern int SetCurrentProcessExplicitAppUserModelID(string appId);

        // 固定任务栏应用标识，避免不同窗口被拆成多个图标
        public static void SetAppIdentity()
        {
            try { SetCurrentProcessExplicitAppUserModelID("GeGeWu"); } catch { }
        }

        public static Icon AppIcon()
        {
            using (Bitmap bmp = AppIconBitmap(32))
            {
                IntPtr h = bmp.GetHicon();
                try { using (Icon tmp = Icon.FromHandle(h)) return (Icon)tmp.Clone(); }
                finally { Icons.DestroyIcon(h); }
            }
        }

        // 切换 logo / 徽章后，刷新所有已打开窗体的标题栏图标与标记过的应用 logo 图片框
        public static void RefreshLogos()
        {
            taskbarIcon = null;
            foreach (Form f in Application.OpenForms)
            {
                try { f.Icon = AppIcon(); } catch { }
                try { WalkLogos(f); } catch { }
            }
            EnsureTaskbarIcons();
        }

        static void WalkLogos(Control c)
        {
            PictureBox pb = c as PictureBox;
            if (pb != null && pb.Tag is string && (string)pb.Tag == "appLogo" && !pb.IsDisposed)
            {
                int sz = Math.Max(8, Math.Min(pb.Width, pb.Height));
                Image old = pb.Image;
                pb.Image = AppIconBitmap(sz);
                if (old != null) old.Dispose();
            }
            foreach (Control ch in c.Controls) WalkLogos(ch);
        }

        // 托盘/菜单左侧 16px 自绘小图标（QQ 风线性风格）
        public static Bitmap MenuIcon(string kind) { return MenuIcon(kind, Theme.Text); }
        public static Bitmap MenuIcon(string kind, Color c)
        {
            Bitmap bmp = new Bitmap(16, 16);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                using (Pen p = new Pen(c, 1.4f))
                using (SolidBrush b = new SolidBrush(c))
                {
                    switch (kind)
                    {
                        case "grid": g.DrawRectangle(p, 3, 3, 10, 10); break;
                        case "search":
                            g.DrawEllipse(p, 3, 3, 8, 8);
                            g.DrawLine(p, 10, 10, 13, 13);
                            break;
                        case "chat":
                            {
                                GraphicsPath bub = new GraphicsPath();
                                bub.AddArc(3, 3, 10, 10, 180, 90);
                                bub.AddArc(13, 3, 10, 10, 90, 90);
                                bub.AddArc(13, 10, 10, 10, 0, 90);
                                bub.AddArc(3, 10, 10, 10, 270, 90);
                                bub.CloseFigure();
                                g.FillPath(b, bub);
                                g.FillRectangle(b, 5, 12, 3, 2);
                            }
                            break;
                        case "rail": g.FillRectangle(b, 3, 3, 4, 10); g.DrawRectangle(p, 8, 3, 5, 10); break;
                        case "eye":
                            g.DrawEllipse(p, 2, 5, 12, 6);
                            g.FillEllipse(b, 7, 7, 2, 2);
                            break;
                        case "tidy":
                            g.DrawLine(p, 4, 12, 12, 4);
                            g.DrawLine(p, 4, 12, 6, 12);
                            break;
                        case "people":
                            g.DrawEllipse(p, 2, 4, 6, 6);
                            g.DrawEllipse(p, 8, 5, 5, 5);
                            g.DrawArc(p, 1, 9, 9, 6, 180, 180);
                            g.DrawArc(p, 7, 10, 8, 5, 180, 180);
                            break;
                        case "sound":
                            g.DrawRectangle(p, 2, 6, 3, 4);
                            g.DrawLine(p, 5, 6, 9, 3);
                            g.DrawLine(p, 9, 3, 9, 13);
                            g.DrawLine(p, 5, 10, 9, 13);
                            g.DrawArc(p, 7, 5, 6, 6, -50, 100);
                            break;
                        case "mute":
                            g.DrawRectangle(p, 2, 6, 3, 4);
                            g.DrawLine(p, 5, 6, 9, 3);
                            g.DrawLine(p, 9, 3, 9, 13);
                            g.DrawLine(p, 5, 10, 9, 13);
                            g.DrawLine(p, 11, 5, 15, 11);
                            g.DrawLine(p, 15, 5, 11, 11);
                            break;
                        case "lock":
                            g.DrawRectangle(p, 3, 7, 10, 7);
                            g.DrawArc(p, 4, 2, 8, 9, 180, 180);
                            break;
                        case "mini":
                            g.DrawRectangle(p, 2, 4, 12, 9);
                            g.DrawLine(p, 5, 11, 11, 11);
                            break;
                        case "gear":
                            g.DrawEllipse(p, 4, 4, 8, 8);
                            g.FillEllipse(b, 7, 7, 2, 2);
                            break;
                        case "down":      // 格格极磁：向下箭头 + 落点
                            g.DrawLine(p, 8, 2, 8, 10);
                            g.DrawLine(p, 4, 7, 8, 11);
                            g.DrawLine(p, 12, 7, 8, 11);
                            g.DrawLine(p, 3, 13, 13, 13);
                            break;
                        case "exit":
                            g.DrawEllipse(p, 4, 4, 8, 8);
                            g.DrawLine(p, 8, 2, 8, 6);
                            break;
                    }
                }
            }
            return bmp;
        }

        public static Button ModernButton(string text, bool primary)
        {
            Button btn = new Button();
            btn.Text = text;
            btn.FlatStyle = FlatStyle.Flat;
            btn.Font = new Font("Microsoft YaHei", 9.5f);
            btn.Cursor = Cursors.Hand;
            btn.Height = Dpi.S(32);
            btn.Padding = new Padding(8, 0, 8, 0);
            if (primary)
            {
                // 与自绘外壳同色系：暖橙底 + 深棕字（浅色主题白字），悬停/按下不再跑偏成蓝色
                btn.BackColor = Theme.Accent;
                btn.ForeColor = Theme.Light ? Color.White : Color.FromArgb(36, 25, 5);
                btn.FlatAppearance.BorderSize = 0;
                btn.FlatAppearance.MouseOverBackColor = Theme.Light ? Color.FromArgb(214, 162, 52) : Color.FromArgb(236, 194, 100);
                btn.FlatAppearance.MouseDownBackColor = Theme.Light ? Color.FromArgb(176, 128, 30) : Color.FromArgb(196, 152, 62);
            }
            else
            {
                btn.BackColor = Theme.FieldBg;
                btn.ForeColor = Theme.Text;
                btn.FlatAppearance.BorderSize = 1;
                btn.FlatAppearance.BorderColor = Theme.Border;
                btn.FlatAppearance.MouseOverBackColor = Theme.Panel;
                btn.FlatAppearance.MouseDownBackColor = Theme.BarBg;
            }
            return btn;
        }

        // 跟随全局主题的菜单配色（浅色主题白底，深色主题深底）
        sealed class MenuColorTable : ProfessionalColorTable
        {
            public override Color MenuItemSelected { get { return Theme.AccentLight; } }
            public override Color MenuItemSelectedGradientBegin { get { return Theme.AccentLight; } }
            public override Color MenuItemSelectedGradientEnd { get { return Theme.AccentLight; } }
            public override Color MenuItemPressedGradientBegin { get { return Theme.AccentLight; } }
            public override Color MenuItemPressedGradientEnd { get { return Theme.AccentLight; } }
            public override Color MenuItemBorder { get { return Theme.AccentLight; } }
            public override Color ToolStripDropDownBackground { get { return Theme.FieldBg; } }
            public override Color ToolStripBorder { get { return Theme.Border; } }
            public override Color MenuBorder { get { return Theme.Border; } }
            public override Color CheckBackground { get { return Theme.AccentLight; } }
            public override Color CheckPressedBackground { get { return Theme.AccentLight; } }
            public override Color CheckSelectedBackground { get { return Theme.AccentLight; } }
            public override Color ImageMarginGradientBegin { get { return Theme.FieldBg; } }
            public override Color ImageMarginGradientMiddle { get { return Theme.FieldBg; } }
            public override Color ImageMarginGradientEnd { get { return Theme.FieldBg; } }
            public override Color SeparatorDark { get { return Theme.Border; } }
            public override Color SeparatorLight { get { return Theme.Border; } }
            public override Color MenuStripGradientBegin { get { return Theme.FieldBg; } }
            public override Color MenuStripGradientEnd { get { return Theme.FieldBg; } }
        }

        // 固定浅色菜单配色：白底 + 深墨字 + 暖米色 hover（传书左下角菜单、托盘菜单及所有下级菜单使用）
        public static readonly Color LightMenuBg = Color.White;
        public static readonly Color LightMenuText = Color.FromArgb(31, 35, 41);
        public static readonly Color LightMenuHint = Color.FromArgb(148, 155, 166);
        public static readonly Color LightMenuHover = Color.FromArgb(247, 241, 230);
        public static readonly Color LightMenuPressed = Color.FromArgb(240, 232, 214);
        public static readonly Color LightMenuBorder = Color.FromArgb(226, 223, 217);
        public static readonly Color LightMenuSep = Color.FromArgb(235, 232, 226);
        public static readonly Color LightMenuIcon = Color.FromArgb(58, 67, 81);

        sealed class LightMenuColorTable : ProfessionalColorTable
        {
            public override Color MenuItemSelected { get { return Ui.LightMenuHover; } }
            public override Color MenuItemSelectedGradientBegin { get { return Ui.LightMenuHover; } }
            public override Color MenuItemSelectedGradientEnd { get { return Ui.LightMenuHover; } }
            public override Color MenuItemPressedGradientBegin { get { return Ui.LightMenuPressed; } }
            public override Color MenuItemPressedGradientEnd { get { return Ui.LightMenuPressed; } }
            public override Color MenuItemBorder { get { return Ui.LightMenuHover; } }
            public override Color ToolStripDropDownBackground { get { return Ui.LightMenuBg; } }
            public override Color ToolStripBorder { get { return Ui.LightMenuBorder; } }
            public override Color MenuBorder { get { return Ui.LightMenuBorder; } }
            public override Color CheckBackground { get { return Ui.LightMenuBg; } }
            public override Color CheckPressedBackground { get { return Ui.LightMenuHover; } }
            public override Color CheckSelectedBackground { get { return Ui.LightMenuHover; } }
            public override Color ImageMarginGradientBegin { get { return Ui.LightMenuBg; } }
            public override Color ImageMarginGradientMiddle { get { return Ui.LightMenuBg; } }
            public override Color ImageMarginGradientEnd { get { return Ui.LightMenuBg; } }
            public override Color SeparatorDark { get { return Ui.LightMenuSep; } }
            public override Color SeparatorLight { get { return Ui.LightMenuSep; } }
            public override Color MenuStripGradientBegin { get { return Ui.LightMenuBg; } }
            public override Color MenuStripGradientEnd { get { return Ui.LightMenuBg; } }
        }

        sealed class LightMenuRenderer : ToolStripProfessionalRenderer
        {
            public LightMenuRenderer() : base(new LightMenuColorTable()) { RoundedEdges = false; }
            protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
            {
                e.TextColor = e.Item.Enabled ? Ui.LightMenuText : Ui.LightMenuHint;
                base.OnRenderItemText(e);
            }
            protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
            {
                e.ArrowColor = e.Item.Enabled ? Ui.LightMenuText : Ui.LightMenuHint;
                base.OnRenderArrow(e);
            }
        }

        static readonly LightMenuRenderer LightMenuRendererInst = new LightMenuRenderer();

        static void StyleDropDown(ToolStripDropDown dd)
        {
            if (dd == null) return;
            if (dd.Font.Name != "Microsoft YaHei" || Math.Abs(dd.Font.SizeInPoints - 9f) > 0.05f)
                dd.Font = new Font("Microsoft YaHei", 9f);
            dd.BackColor = Theme.FieldBg;
            dd.ForeColor = Theme.Text;
            dd.Renderer = new ToolStripProfessionalRenderer(new MenuColorTable());
            foreach (ToolStripItem it in dd.Items)
            {
                ToolStripMenuItem mi = it as ToolStripMenuItem;
                if (mi == null) continue;
                StyleDropDown(mi.DropDown);
            }
        }

        public static void StyleMenu(ContextMenuStrip m)
        {
            StyleDropDown(m);
            // 菜单项可能在 Opening 中动态增删/创建二级菜单；每次弹出前递归刷新，保证二级下拉同样套用当前主题配色
            m.Opening += delegate { StyleDropDown(m); };
        }

        static void StyleLightDropDown(ToolStripDropDown dd)
        {
            if (dd == null) return;
            if (dd.Font.Name != "Microsoft YaHei" || Math.Abs(dd.Font.SizeInPoints - 9f) > 0.05f)
                dd.Font = new Font("Microsoft YaHei", 9f);
            dd.BackColor = LightMenuBg;
            dd.ForeColor = LightMenuText;
            dd.Renderer = LightMenuRendererInst;
            foreach (ToolStripItem it in dd.Items)
            {
                it.ForeColor = LightMenuText;
                ToolStripMenuItem mi = it as ToolStripMenuItem;
                if (mi != null && mi.DropDownItems.Count > 0) StyleLightDropDown(mi.DropDown);
            }
        }

        // 白底菜单样式：不受全局深色主题影响，动态二级菜单在每次 Opening 递归刷新
        public static void StyleMenuLight(ContextMenuStrip m)
        {
            StyleLightDropDown(m);
            m.Opening += delegate { StyleLightDropDown(m); };
        }

        // 常规弹窗统一样式入口：与 Ui.Alert 同一纯色底/前景（已下线旧弹窗背景图，统一跟随外壳）
        public static void ApplyDialogStyle(Form f)
        {
            WidgetPalette p = WidgetTheme.Get(AppData.WidgetSkin);
            Color body = Theme.Light ? p.ListBg : Color.FromArgb(34, 37, 46);
            f.BackColor = body;
            Chrome.SetBarColor(f, body);
            f.ForeColor = Theme.Text;
        }

        // 带应用 logo 的提示弹窗：标题栏与左上角图标均用任务栏图标
        public static void Alert(string title, string message)
        {
            Form f = new Form();
            f.FormBorderStyle = FormBorderStyle.FixedDialog;
            f.StartPosition = FormStartPosition.CenterScreen;
            f.Icon = AppIcon();
            f.Text = title;
            f.MinimizeBox = false;
            f.MaximizeBox = false;
            f.ShowInTaskbar = false;
            f.BackColor = WidgetTheme.Get(AppData.WidgetSkin).Bg1;
            f.ClientSize = new Size(Dpi.S(430), Dpi.S(190));

            PictureBox pb = new PictureBox();
            pb.Tag = "appLogo";
            pb.Image = AppIcon().ToBitmap();
            pb.SizeMode = PictureBoxSizeMode.Zoom;
            pb.Size = new Size(Dpi.S(52), Dpi.S(52));
            pb.Location = new Point(Dpi.S(26), Dpi.S(28));
            f.Controls.Add(pb);

            Label msg = new Label();
            msg.Text = message;
            msg.AutoSize = false;
            msg.BackColor = Color.Transparent;
            msg.Location = new Point(Dpi.S(96), Dpi.S(30));
            msg.Size = new Size(Dpi.S(310), Dpi.S(80));
            msg.Font = new Font("Microsoft YaHei", 10f);
            msg.ForeColor = Theme.Text;
            f.Controls.Add(msg);

            Button ok = ModernButton(I18n.T("done"), true);
            ok.Size = new Size(Dpi.S(110), Dpi.S(32));
            ok.Location = new Point(Dpi.S(160), Dpi.S(128));
            ok.Click += delegate { f.Close(); };
            f.Controls.Add(ok);

            f.ShowDialog();
        }
    }

    static class Frost
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern bool SystemParametersInfo(uint action, uint param, StringBuilder value, uint ini);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern bool SystemParametersInfo(uint action, uint param, string value, uint ini);
        [DllImport("user32.dll")]
        static extern int GetSysColor(int index);
        [DllImport("user32.dll")]
        static extern int GetSystemMetrics(int n);

        static Bitmap screenWall;
        static string cachedPath;
        static Size screenWallSize;
        static DateTime cachedWrite;
        static long cachedLen;

        static string WallPath()
        {
            try
            {
                StringBuilder sb = new StringBuilder(600);
                if (!SystemParametersInfo(0x0073, 600, sb, 0)) return null;
                string p = sb.ToString();
                if (string.IsNullOrEmpty(p) || !File.Exists(p)) return null;
                return p;
            }
            catch { return null; }
        }

        // 把壁纸按“填充”铺满整屏，缓存一张屏幕大小的底图；每个格子只做一次裁剪，拖拽时也跟得上
        public static string CurrentPath() { return WallPath(); }

        // 物理像素屏幕宽（与格子坐标同一坐标系）
        public static int ScreenWidth() { return GetSystemMetrics(0); }
        public static int ScreenHeight() { return GetSystemMetrics(1); }

        // 壁纸池目录：data\wallpapers，放入图片后挂件可左键切换
        public static string WallpaperDir()
        {
            string d = Path.Combine(AppData.DataRoot, "wallpapers");
            try { Directory.CreateDirectory(d); } catch { }
            return d;
        }

        public static string[] ListWallpapers()
        {
            try
            {
                string d = WallpaperDir();
                string[] exts = { ".jpg", ".jpeg", ".png", ".bmp", ".gif" };
                List<string> outl = new List<string>();
                foreach (string f in Directory.GetFiles(d))
                {
                    string ext = Path.GetExtension(f).ToLowerInvariant();
                    if (Array.IndexOf(exts, ext) >= 0) outl.Add(f);
                }
                outl.Sort();
                return outl.ToArray();
            }
            catch { return new string[0]; }
        }

        // 系统幻灯片轮播：从 Windows 转码缓存的 .meta 里还原原始图片路径，
        // 取其所在目录枚举整组图；缓存里我们自己壁纸池的旧记录不计入。
        static string SlideCacheDir()
        {
            try
            {
                string app = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                return Path.Combine(Path.Combine(Path.Combine(Path.Combine(app, "Microsoft"), "Windows"), "Themes"), "TranscodedWallpaperCache");
            }
            catch { return null; }
        }

        static bool IsOwnPool(string p)
        {
            try { return p.StartsWith(WallpaperDir(), StringComparison.OrdinalIgnoreCase); }
            catch { return false; }
        }

        static List<string> MetaOriginals()
        {
            List<string> res = new List<string>();
            string dir = SlideCacheDir();
            if (dir == null || !Directory.Exists(dir)) return res;
            try
            {
                foreach (string m in Directory.GetFiles(dir, "*.meta"))
                {
                    try
                    {
                        byte[] b = File.ReadAllBytes(m);
                        string u = Encoding.Unicode.GetString(b);
                        Match mt = Regex.Match(u, @"[A-Za-z]:\\[^\x00]+?\.(jpg|jpeg|png|bmp|gif)");
                        if (mt.Success)
                        {
                            string p = mt.Groups[0].Value;
                            if (File.Exists(p) && !IsOwnPool(p)) res.Add(p);
                        }
                    }
                    catch { }
                }
            }
            catch { }
            return res;
        }

        public static string[] ListSlideShow()
        {
            List<string> outl = new List<string>();
            string[] exts = { ".jpg", ".jpeg", ".png", ".bmp", ".gif" };
            try
            {
                List<string> originals = MetaOriginals();
                string folder = originals.Count > 0 ? Path.GetDirectoryName(originals[0]) : null;
                if (folder != null && Directory.Exists(folder))
                {
                    foreach (string f in Directory.GetFiles(folder))
                    {
                        string ext = Path.GetExtension(f).ToLowerInvariant();
                        if (Array.IndexOf(exts, ext) >= 0) outl.Add(f);
                    }
                }
                if (outl.Count == 0)
                {
                    // 兜底：直接用转码缓存里的图片本体
                    string dir = SlideCacheDir();
                    if (dir != null && Directory.Exists(dir))
                    {
                        foreach (string f in Directory.GetFiles(dir))
                        {
                            if (f.EndsWith(".meta", StringComparison.OrdinalIgnoreCase)) continue;
                            outl.Add(f);
                        }
                    }
                }
                HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                List<string> uniq = new List<string>();
                foreach (string f in outl)
                {
                    if (!seen.Contains(f)) { seen.Add(f); uniq.Add(f); }
                }
                uniq.Sort();
                return uniq.ToArray();
            }
            catch { return new string[0]; }
        }

        public static bool SetWallpaper(string path)
        {
            try
            {
                // SPI_SETDESKWALLPAPER=0x0014；SPIF_UPDATEINIFILE|SPIF_SENDCHANGE=3
                return SystemParametersInfo(0x0014, 0, path, 3);
            }
            catch { return false; }
        }
        public static Bitmap Wall() { return WallScreen(); }
        public static void Reset()
        {
            if (screenWall != null) { screenWall.Dispose(); screenWall = null; }
            screenWallSize = Size.Empty;
            cachedPath = null;
            cachedWrite = DateTime.MinValue;
            cachedLen = 0;
            foreach (KeyValuePair<string, Bitmap> kv in blurCache)
            { try { kv.Value.Dispose(); } catch { } }
            blurCache.Clear(); blurOrder.Clear(); lumaCache.Clear();
        }

        // 参考 Atrium Desktop「按壁纸亮度智能反色」：缓存每格覆盖区域的平均亮度（0..1），
        // 复用 BlurCrop 生成的 1/12 降采样小图，采样约 300 个像素，不增加每帧开销。
        static readonly Dictionary<string, double> lumaCache = new Dictionary<string, double>();

        static string BlurKey(Rectangle rc)
        {
            return rc.X + "," + rc.Y + "," + rc.Width + "," + rc.Height + "|" + cachedPath + "|" + cachedWrite.Ticks + "|" + cachedLen;
        }

        public static double Luma(Rectangle rc)
        {
            if (rc.Width <= 0 || rc.Height <= 0) return 0.5;
            string key = BlurKey(rc);
            double v;
            if (lumaCache.TryGetValue(key, out v)) return v;
            BlurCrop(rc);
            if (lumaCache.TryGetValue(key, out v)) return v;
            return 0.5;
        }

        // 静态毛玻璃底：把该格覆盖的壁纸区域降采样再放大，得到柔和模糊，缓存后拖动/重绘不再重算。
        // .NET 3.5 无高斯模糊 API，此近似每格一次、成本极低，且只在壁纸/位置/尺寸变化时失效。
        static readonly Dictionary<string, Bitmap> blurCache = new Dictionary<string, Bitmap>();
        static readonly List<string> blurOrder = new List<string>();

        public static Bitmap BlurCrop(Rectangle rc)
        {
            if (rc.Width <= 0 || rc.Height <= 0) return null;
            Bitmap w = WallScreen();
            if (w == null) return null;
            string key = BlurKey(rc);
            Bitmap hit;
            if (blurCache.TryGetValue(key, out hit)) return hit;
            try
            {
                Bitmap full = new Bitmap(rc.Width, rc.Height, PixelFormat.Format24bppRgb);
                using (Graphics g = Graphics.FromImage(full))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    Rectangle bounds = new Rectangle(0, 0, w.Width, w.Height);
                    Rectangle src = Rectangle.Intersect(rc, bounds);
                    if (src.Width > 0 && src.Height > 0)
                        g.DrawImage(w, new Rectangle(src.X - rc.X, src.Y - rc.Y, src.Width, src.Height), src, GraphicsUnit.Pixel);
                    else
                        g.Clear(Color.FromArgb(28, 34, 46));
                }
                int f = 12;
                int sw = Math.Max(2, rc.Width / f), sh = Math.Max(2, rc.Height / f);
                Bitmap small = new Bitmap(sw, sh, PixelFormat.Format24bppRgb);
                using (Graphics gs = Graphics.FromImage(small))
                {
                    gs.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    gs.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    gs.DrawImage(full, new Rectangle(0, 0, sw, sh));
                }
                Bitmap big = new Bitmap(rc.Width, rc.Height, PixelFormat.Format24bppRgb);
                using (Graphics gb = Graphics.FromImage(big))
                {
                    gb.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    gb.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    gb.DrawImage(small, new Rectangle(0, 0, rc.Width, rc.Height));
                }
                long sum = 0; int n = 0;
                for (int yy = 0; yy < sh; yy += 2)
                    for (int xx = 0; xx < sw; xx += 2)
                    {
                        Color c = small.GetPixel(xx, yy);
                        sum += (c.R * 299 + c.G * 587 + c.B * 114) / 1000;
                        n++;
                    }
                lumaCache[key] = n > 0 ? (sum / (double)n) / 255.0 : 0.5;
                small.Dispose(); full.Dispose();
                blurCache[key] = big; blurOrder.Add(key);
                while (blurOrder.Count > 12)
                {
                    string drop = blurOrder[0]; blurOrder.RemoveAt(0);
                    Bitmap b;
                    if (blurCache.TryGetValue(drop, out b)) { try { b.Dispose(); } catch { } blurCache.Remove(drop); }
                    lumaCache.Remove(drop);
                }
                return big;
            }
            catch { return null; }
        }

        static Bitmap WallScreen()
        {
            // GetSystemMetrics 返回物理像素；窗口坐标也是物理像素，裁剪才能对齐
            Rectangle scr = new Rectangle(0, 0, GetSystemMetrics(0), GetSystemMetrics(1));
            string p = WallPath();
            DateTime wt = DateTime.MinValue; long ln = 0;
            if (p != null)
            {
                try { FileInfo fi = new FileInfo(p); wt = fi.LastWriteTimeUtc; ln = fi.Length; } catch { }
            }
            // 缓存命中要同时看路径、文件修改时间、文件大小：壁纸被覆盖成同路径文件时（Transcoded_002）也能识别并刷新，避免残留旧图
            if (screenWall != null && screenWallSize == scr.Size && cachedPath == p && cachedWrite == wt && cachedLen == ln) return screenWall;
            if (screenWall != null) { screenWall.Dispose(); screenWall = null; }
            Bitmap canvas = new Bitmap(scr.Width, scr.Height, PixelFormat.Format24bppRgb);
            using (Graphics g = Graphics.FromImage(canvas))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                bool ok = false;
                if (p != null)
                {
                    try
                    {
                        using (Bitmap src = new Bitmap(p))
                        {
                            float scale = Math.Max((float)scr.Width / src.Width, (float)scr.Height / src.Height);
                            int w = (int)Math.Round(src.Width * scale);
                            int h = (int)Math.Round(src.Height * scale);
                            g.DrawImage(src, new Rectangle((scr.Width - w) / 2, (scr.Height - h) / 2, w, h));
                            ok = true;
                        }
                    }
                    catch { }
                }
                if (!ok)
                {
                    int c = GetSysColor(1);
                    g.Clear(Color.FromArgb(c & 0xFF, (c >> 8) & 0xFF, (c >> 16) & 0xFF));
                }
            }
            cachedPath = p;
            cachedWrite = wt;
            cachedLen = ln;
            screenWall = canvas;
            screenWallSize = scr.Size;
            return screenWall;
        }

        // 中间不做任何填充：直接取壁纸原样，看起来就是全透明；只在四边画 2~3px 毛玻璃描边
        public static Bitmap Build(Rectangle screenRect, Size size)
        {
            if (size.Width <= 0 || size.Height <= 0) return null;
            Bitmap big = null;
            try
            {
                Bitmap w = WallScreen();
                if (w == null) return null;
                big = new Bitmap(size.Width, size.Height);
                using (Graphics g = Graphics.FromImage(big))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    Rectangle src = new Rectangle(screenRect.X, screenRect.Y, screenRect.Width, screenRect.Height);
                    src.Intersect(new Rectangle(0, 0, w.Width, w.Height));
                    if (src.Width <= 0 || src.Height <= 0) { big.Dispose(); return null; }
                    g.DrawImage(w, new Rectangle(src.X - screenRect.X, src.Y - screenRect.Y, src.Width, src.Height), src, GraphicsUnit.Pixel);
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    DrawEdge(g, size);
                }
            }
            catch { if (big != null) { big.Dispose(); big = null; } }
            return big;
        }

        public static GraphicsPath EdgePath(Rectangle r, int radius)
        {
            GraphicsPath p = new GraphicsPath();
            int d = radius * 2;
            if (d <= 0 || r.Width < d || r.Height < d) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        // 2~3px 毛玻璃描边：外圈柔光托底 + 一根 2px 亮线，透明度滑条调浓淡
        static void DrawEdge(Graphics g, Size size)
        {
            float k = 0.55f + 0.45f * (AppData.Transparency / 100f);
            int inset = Dpi.S(3);
            Rectangle r = new Rectangle(inset, inset, size.Width - inset * 2, size.Height - inset * 2);
            using (GraphicsPath p = EdgePath(r, Dpi.S(14)))
            {
                using (Pen shadow = new Pen(Color.FromArgb((int)(36 * k), 0, 0, 0), Dpi.S(4)))
                    g.DrawPath(shadow, p);
                using (Pen line = new Pen(Color.FromArgb((int)(150 * k), 255, 255, 255), Dpi.S(2)))
                    g.DrawPath(line, p);
            }
        }

    }
    // ---------------------------------------------------------------- 多语言
    static class I18n
    {
        // 顺序：简体中文 / English
        static readonly string[,] Rows = new string[,]
        {
            { "appName",        "格格坞", "GeGeWu" },
            { "newGrid",        "新建方格    Ctrl+Alt+N", "New grid    Ctrl+Alt+N" },
            { "searchFile",     "格格搜索    Ctrl+Alt+S", "GeGe Search    Ctrl+Alt+S" },
            { "guide",          "使用指引", "Usage Guide" },
            { "hideAll",        "隐藏所有方格", "Hide all grids" },
            { "showAll",        "显示所有方格", "Show all grids" },
            { "tidyConfirm",    "把桌面上的文件和文件夹整理进「文档」标签？\n（原文件保留在原处，不会移动或删除；退出后自动恢复桌面显示）", "Collect desktop files and folders into Documents?\n(Files stay where they are; nothing is moved or deleted, and icons return on exit.)" },
            { "tidyDone",       "已归位 {0} 个文件", "Placed {0} files" },
            { "tidyDoneDesk",   "桌面文件和文件夹已整理到「文档」标签", "Desktop files and folders collected into Documents" },
            { "eulaMissing",    "找不到使用协议文件。", "License agreement file not found." },
            { "uninstallMissing", "找不到卸载程序，可手动删除：{0}", "Uninstaller not found; delete manually: {0}" },
            { "tidyDesktop",    "整理桌面到文档标签…", "Collect desktop into Documents…" },
            { "transparency",   "透明度…", "Transparency…" },
            { "autoStart",      "开机自启", "Start with Windows" },
            { "desktopShortcut", "创建桌面快捷方式", "Create desktop shortcut" },
            { "wallWidget",     "显示壁纸挂件", "Show wallpaper widget" },
            { "islandWidget",   "显示灵动岛", "Show dynamic island" },
            { "islandPaletteTitle", "胶囊配色", "Capsule palette" },
            { "islandPalette_smoked", "烟熏玻璃 · 金", "Smoked glass · Gold" },
            { "islandPalette_obsidian", "曜石黑 · 暖橙", "Obsidian (amber)" },
            { "islandPalette_pearl", "珍珠白", "Pearl white" },
            { "islandPalette_sakura", "樱花粉", "Sakura pink" },
            { "islandPalette_mint", "薄荷绿", "Mint green" },
            { "islandPalette_sky", "天青蓝", "Sky blue" },
            { "islandPalette_amber", "琥珀橙", "Amber orange" },
            { "islandPalette_violet", "星空紫", "Violet night" },
            { "islandPalette_cocoa", "可可棕", "Cocoa brown" },
            { "islandPagesTitle", "页面", "Pages" },
            { "islandPage_today", "今日（常驻）", "Today (fixed)" },
            { "islandPage_music", "音乐", "Music" },
            { "islandPage_tools", "工具", "Tools" },
            { "islandStripTitle", "收起态常驻栏", "Collapsed strip" },
            { "islandStrip_weather", "天气", "Weather" },
            { "islandStrip_music", "正在播放", "Now playing" },
            { "islandStrip_todo", "今日待办", "Today's todo" },
            { "islandStrip_chat", "传书未读", "Chat unread" },
            { "islandStrip_download", "下载进度", "Downloads" },
            { "islandAnchorTitle", "停靠位置", "Dock position" },
            { "islandAnchor_tc", "顶部 · 居中", "Top · center" },
            { "islandAnchor_tl", "顶部 · 左侧", "Top · left" },
            { "islandAnchor_tr", "顶部 · 右侧", "Top · right" },
            { "islandAnchor_bc", "底部 · 居中", "Bottom · center" },
            { "islandScaleTitle", "大小", "Size" },
            { "islandPinTitle", "保持展开（图钉）", "Keep expanded (pin)" },
            { "islandResetPos", "回到顶部居中", "Reset to top center" },
            { "islandResetMain", "重置到主屏", "Reset to main screen" },
                        { "islandIslandCard", "灵动岛", "Dynamic island" },
            { "islandBadgeTitle", "消息角标样式", "Message badge style" },
            { "islandBadge_num", "数字（1–9，>9 显 9+）", "Number (1–9, 9+)" },
            { "islandBadge_dot", "圆点", "Dot" },
            { "islandMsgSourcesTitle", "消息来源", "Message sources" },
            { "islandSrc_todo", "待办（活动 + 喝水）", "Todo (activity + water)" },
            { "islandSrc_wechat", "微信", "WeChat" },
            { "islandSrc_ding", "钉钉", "DingTalk" },
            { "islandSrc_feishu", "飞书", "Feishu" },
            { "islandSrc_qq", "QQ", "QQ" },
            { "islandSrc_wecom", "企业微信", "WeCom" },
            { "islandSrc_chuanshu", "格格传书", "GeGe Chat" },
            { "islandMsgCenter", "消息中心", "Messages" },
            { "islandMsgCenterSubFmt", "共 {0} 个来源 · {1} 条未读", "{0} sources · {1} unread" },
            { "islandMsgUnreadFmt", "{0} 条未读", "{0} unread" },
            { "islandMsgNewest", "最新", "Newest" },
            { "islandMsgBack", "返回方格", "Back" },
            { "islandMsgEmpty", "暂无新消息", "No new messages" },
            { "islandMsgRunningFmt", "检测到 {0} 个软件运行中", "{0} apps running" },
            { "islandMsgRunningState", "运行中 · 暂无未读", "Running · No unread" },
            { "islandMsgRunningShort", "运行中", "Running" },
            { "islandSrcHintIntra", "内网模式：微信 / 钉钉 / 飞书 / QQ / 企业微信 已停用", "Intranet mode: external alerts disabled" },
            { "netModeTitle", "网络模式", "Network mode" },
            { "netModeExt", "外网模式", "Internet" },
            { "netModeIntra", "内网模式", "Intranet" },
            { "netModeExtLine1", "外网模式：实时天气、微信 / 钉钉 / 飞书 / QQ / 企业微信 消息提醒、检查更新均可使用。", "Internet mode: live weather, WeChat / DingTalk / Feishu / QQ / WeCom alerts and update checks are available." },
            { "netModeExtLine2", "切到内网模式将停用所有外网依赖；本地组件与格格传书（局域网）不受影响。", "Intranet mode disables all internet dependencies; local widgets and LAN chat keep working." },
            { "netModeIntraHead", "内网模式已停用外网依赖，以下功能受限：", "Intranet mode: internet features are disabled:" },
            { "netModeIntraLines", "• 实时天气、今日时段 / 未来 7 天预报、桌面天气组件\n• 微信 / 钉钉 / 飞书 / QQ / 企业微信 消息提醒\n• 检查更新；本地待办、音乐、格格传书（局域网）仍可用", "• Live weather, hourly / 7-day forecast and desktop weather widgets\n• WeChat / DingTalk / Feishu / QQ / WeCom unread alerts\n• Update checks; local to-do, music and LAN chat still work" },
            { "netModeCheckUpdateBlocked", "内网模式已停用「检查更新」，请切回外网模式后重试。", "Update checks are disabled in intranet mode. Switch back to Internet mode and try again." },
            { "islandTagDesk", "文档", "Documents" },
            { "islandDeskFilterAll", "全部", "All" },
            { "islandDeskFilterFolder", "文件夹", "Folders" },
            { "islandDeskFilterDoc", "文档", "Documents" },
            { "islandDeskFilterImage", "图片", "Images" },
            { "islandDeskFilterVideo", "视频", "Videos" },
            { "islandDeskFilterAudio", "音频", "Audio" },
            { "islandDeskFilterArchive", "压缩包", "Archives" },
            { "islandDeskTypeEmpty", "此类型暂无文件", "No files of this type" },
            { "islandDeskSearchJump", "打开格格搜索", "Open GeGe Search" },
{ "islandRemindActivity", "活动", "Move" },
{ "islandRemindWater", "喝水", "Water" },
            { "islandRailMusic", "格格音乐", "GeGe Music" },
            { "islandRailMusicSub", "本地播放", "Local playback" },
            { "islandRailPlaying", "正在播放", "Now playing" },
            { "islandRailPaused", "已暂停", "Paused" },
            { "islandRailTodo", "格格提醒", "GeGe Reminders" },
            { "islandRailTodoFmt", "今日 {0} 项未完成", "{0} open to-dos today" },
            { "islandRailTodoNone", "今日暂无未完成待办", "No open to-dos today" },
            { "islandRailMagnet", "格格极磁", "GeGe Magnet" },
            { "islandRailMagnetFmt", "{0} 项下载中 · {1}% · {2}", "{0} downloading · {1}% · {2}" },
            { "islandRailMagnetIdle", "暂无下载任务", "No active downloads" },
            { "islandRailSearch", "格格搜索", "GeGe Search" },
            { "islandRailSearchSub", "快速搜索文件", "Search files fast" },
            { "islandRailChat", "格格传书", "GeGe Messenger" },
            { "islandRailChatFmt", "未读 {0} 条", "{0} unread" },
            { "islandRailChatNone", "暂无未读消息", "No unread messages" },
            { "islandRailBox", "格格宝盒", "GeGe Box" },
            { "islandRailBoxSub", "快捷入口与离线工具", "Quick links & offline tools" },
            { "islandRailWeather", "格格天气", "GeGe Weather" },
            { "islandRailWeatherOffline", "暂无天气数据", "No weather data" },
            { "islandTagAdd", "＋ 标签", "+ Tag" },
            { "islandRailGrid", "格格桌面", "GeGe Desktop" },
            { "islandRailGridSub", "桌面文件与文件夹", "Desktop files & folders" },
            { "islandTagIconTitle", "更换图标…", "Change icon…" },
            { "islandTagAddProgram", "添加程序…", "Add programs…" },
            { "islandTagRemoveProgram", "退回桌面", "Move to desktop" },
            { "islandTagRemoveProgramEmpty", "（暂无可退回项目）", "(Nothing to move back)" },
            { "islandTagAddProgramTitle", "选择要添加到「{0}」的程序或快捷方式", "Choose programs or shortcuts for \"{0}\"" },
            { "islandTagAddProgramFilter", "程序与快捷方式 (*.exe;*.lnk;*.url;*.appref-ms)|*.exe;*.lnk;*.url;*.appref-ms|所有文件 (*.*)|*.*", "Programs & shortcuts (*.exe;*.lnk;*.url;*.appref-ms)|*.exe;*.lnk;*.url;*.appref-ms|All files (*.*)|*.*" },
            { "islandProgAddTip", "批量添加程序或快捷方式", "Add programs or shortcuts" },
            { "islandProgDeleteTip", "批量退回桌面", "Move back to desktop" },
            { "islandProgDeleteEmptyTip", "暂无可退回的项目", "Nothing to move back" },
            { "islandProgDeleteHint", "点选图标", "Select icons" },
            { "islandProgDeleteSelFmt", "已选 {0} 项", "{0} selected" },
            { "islandProgDeleteOkTipFmt", "确认退回桌面（{0} 项）", "Move {0} back to desktop" },
            { "islandProgDeleteOkEmptyTip", "先点选要退回桌面的图标", "Select icons first" },
            { "islandProgDeleteCancelTip", "取消", "Cancel" },
            { "islandProgDeleteTitle", "退回桌面", "Move back to desktop" },
            { "islandProgDeleteConfirmFmt", "将选中的 {1} 项退回桌面显示？\n程序、文件夹和文件仅移回桌面，原文件保留。", "Move {1} selected items back to the desktop?\nPrograms, folders and files are moved back only; originals are kept." },
            { "islandTagIconPick", "选择标签图标", "Pick tag icon" },
            { "islandTagCountFmt", "{0} 项", "{0} items" },
            { "islandPageMusicSub", "本地播放", "Local playback" },
            { "islandPagePlaying", "♪ 正在播放", "♪ Now playing" },
            { "islandPagePaused", "已暂停", "Paused" },
            { "islandPageStopped", "已停止", "Stopped" },
            { "islandPageNoTrack", "未选择曲目", "No track selected" },
            { "islandPageNoTrackSub", "点击「＋ 添加」选择本地音乐", "Tap Add to pick local music" },
            { "islandPageQueue", "播放列表", "Playlist" },
            { "islandPageSongsFmt", "{0} 首", "{0} songs" },
            { "islandPageAdd", "＋ 添加", "+ Add" },
            { "islandPageFolder", "文件夹", "Folder" },
            { "islandPageEmptyQueue", "还没有歌曲，点「＋ 添加」或「文件夹」", "No songs yet — tap Add or Folder" },
            { "islandPageLocalNote", "未知歌手", "Unknown artist" },
            { "islandPageNoLyrics", "暂无歌词", "No lyrics" },
            { "islandMusicTipPrev", "上一首", "Previous" },
            { "islandMusicTipPlay", "播放", "Play" },
            { "islandMusicTipPause", "暂停", "Pause" },
            { "islandMusicTipNext", "下一首", "Next" },
            { "islandMusicTipModeSeq", "顺序播放（点击切换）", "Play in order (click to switch)" },
            { "islandMusicTipModeShuffle", "随机播放（点击切换）", "Shuffle (click to switch)" },
            { "islandMusicTipModeRepeat", "单曲循环（点击切换）", "Repeat one (click to switch)" },
            { "islandMusicTipAdd", "添加歌曲", "Add songs" },
            { "islandMusicTipFolder", "添加文件夹", "Add folder" },
            { "islandPageTodoTitle", "格格提醒", "GeGe Reminders" },
            { "islandPageTodoSub", "仅限喝水 · 活动提醒", "Water · Activity only" },
            { "islandPageEnabledFmt", "{0} 项已开启", "{0} enabled" },
            { "islandPageWater", "喝水提醒", "Water reminder" },
            { "islandPageMove", "活动提醒", "Activity reminder" },
            { "islandPageEveryFmt", "每 {0} 分钟", "Every {0} min" },
            { "islandPageCupsUnit", "/ 8 杯", "/ 8 cups" },
            { "islandPageNextFmt", "下次 {0}", "Next {0}" },
            { "islandPageNextInFmt", "下次提醒 · 还有 {0} 分钟", "Next in {0} min" },
            { "islandPageTodayWaterFmt", "今日已喝 {0} ml", "{0} ml today" },
            { "islandPageGoal", "目标 1600 ml", "Goal 1600 ml" },
            { "islandPageAddCup", "+1 杯", "+1 cup" },
            { "islandPageDoneMove", "已活动", "Moved" },
            { "islandPageSnooze", "稍后 10 分钟", "Snooze 10 min" },
            { "islandPageLastMoveFmt", "上次活动 {0}", "Last move {0}" },
            { "islandPageIntervalFmt", "间隔 {0} 分钟", "Every {0} min" },
            { "islandPageOff", "已关闭", "Off" },
            { "islandPageOn", "已开启", "On" },
            { "islandPageNoRemind", "未开启任何提醒，可在偏好设置中打开", "No reminders enabled — turn them on in Settings" },
            { "islandTodoCalendarTip", "打开日历", "Open calendar" },
            { "islandPageWeatherHour", "今日时段", "Today hourly" },
            { "islandPageWeatherDay", "未来 7 天", "Next 7 days" },
            { "islandPageWeatherNow", "现在", "Now" },
            { "islandPagePrecipFmt", "降水 {0}%", "Rain {0}%" },
            { "islandPageWeatherUpdatedFmt", "数据：Open-Meteo · {0} 更新", "Open-Meteo · updated {0}" },
            { "islandPageWeatherSwipe", "滚轮查看夜间时段", "Scroll for later hours" },
            { "islandPageWeatherBar", "温度区间条：左冷右暖", "Temp range: cool → warm" },
            { "islandPageWeatherDayTip", "点选日期查看着装建议", "Tap a day for outfit advice" },
            { "islandPageWeatherNo", "暂无天气预报数据", "No forecast data" },
            { "islandPageWeatherToday", "今天", "Today" },
            { "islandOutfitTitle", "着装建议", "Outfit" },
            { "islandAdviceUmbrellaTitle", "防护建议", "Protection" },
            { "islandAdviceUmbrellaRain", "带雨伞", "Rain umbrella" },
            { "islandAdviceUmbrellaSun", "遮阳帽/口罩", "Hat or mask" },
            { "islandAdviceUmbrellaNone", "无需防护", "No extra gear" },
            { "islandAdviceUmbrellaRainSub", "有雨", "Rain likely" },
            { "islandAdviceUmbrellaSunSub", "也可带太阳伞", "Umbrella works too" },
            { "islandAdviceUmbrellaNoneSub", "天气适宜", "No need" },
            { "islandAdviceUvTitle", "紫外线", "UV index" },
            { "islandAdviceUvValueFmt", "{0} · {1}", "{0} · {1}" },
            { "islandAdviceUvMaxFmt", "今日最高 {0}", "Today max {0}" },
            { "islandAdviceUv_low", "弱", "Low" },
            { "islandAdviceUv_moderate", "中等", "Moderate" },
            { "islandAdviceUv_high", "强", "High" },
            { "islandAdviceUv_veryhigh", "很强", "Very high" },
            { "islandAdviceUv_extreme", "极强", "Extreme" },
            { "islandAdviceAirTitle", "空气质量", "Air quality" },
            { "islandAdviceAqiValueFmt", "{0} · {1}", "{0} · {1}" },
            { "islandAdviceAqi_excellent", "优", "Good" },
            { "islandAdviceAqi_good", "良", "Moderate" },
            { "islandAdviceAqi_light", "轻度污染", "Poor" },
            { "islandAdviceAqi_moderate", "中度污染", "Bad" },
            { "islandAdviceAqi_heavy", "重度污染", "Very bad" },
            { "islandAdviceAqi_severe", "严重污染", "Hazardous" },
            { "islandAdvicePmFmt", "PM2.5 {0}", "PM2.5 {0}" },
            { "islandAdviceNoData", "暂无数据", "No data" },
            { "islandOutfitRainTip", "今日有雨，出门记得带伞", "Rain today — take an umbrella" },
            { "islandOutfitLabel_freezing", "严寒", "Freezing" },
            { "islandOutfitLabel_cold", "寒冷", "Very cold" },
            { "islandOutfitLabel_chilly", "冷", "Cold" },
            { "islandOutfitLabel_cool", "凉", "Chilly" },
            { "islandOutfitLabel_mild", "微凉", "Cool" },
            { "islandOutfitLabel_comfortable", "舒适", "Pleasant" },
            { "islandOutfitLabel_warm", "热", "Warm" },
            { "islandOutfitLabel_hot", "炎热", "Hot" },
            { "islandOutfitLine_freezing", "厚羽绒服 + 保暖裤 + 帽子围巾", "Heavy down + thermal pants + hat & scarf" },
            { "islandOutfitLine_cold", "羽绒服 + 毛衣 + 保暖裤", "Down coat + sweater + thermal pants" },
            { "islandOutfitLine_chilly", "羽绒服 + 毛衣 + 长裤", "Down coat + sweater + pants" },
            { "islandOutfitLine_cool", "夹克或风衣 + 长袖 + 长裤", "Jacket + long sleeve + pants" },
            { "islandOutfitLine_mild", "薄外套 + 长袖 + 长裤", "Light coat + long sleeve + pants" },
            { "islandOutfitLine_comfortable", "长袖薄衫 + 薄长裤", "Light shirt + thin pants" },
            { "islandOutfitLine_warm", "短袖 + 短裤/裙，清凉透气", "T-shirt + shorts/skirt, breathable" },
            { "islandOutfitLine_hot", "轻薄短袖 + 短裤，注意防晒", "Light tee + shorts, sun protection" },
            { "islandOutfitTip_freezing", "低于 0°C，头手保暖别忽视", "Below 0°C — cover head and hands" },
            { "islandOutfitTip_cold", "气温很低，出门戴围巾手套", "Very cold — scarf and gloves" },
            { "islandOutfitTip_chilly", "体感冷，风大时戴帽围巾", "Cold — add a hat and scarf" },
            { "islandOutfitTip_cool", "早晚偏凉，加条围巾更稳妥", "Cool mornings — bring a scarf" },
            { "islandOutfitTip_mild", "室内外温差大，方便穿脱", "Layers help with temperature swings" },
            { "islandOutfitTip_comfortable", "体感舒适，早晚备件薄外套", "Pleasant — keep a light layer handy" },
            { "islandOutfitTip_warm", "午后偏热，注意补水防晒", "Warm afternoon — hydrate and shade" },
            { "islandOutfitTip_hot", "高温天气，避免长时间暴晒", "Hot — avoid long sun exposure" },
            { "islandOutfitItem_tshirt", "短袖", "Tee" },
            { "islandOutfitItem_longsleeve", "长袖", "Long" },
            { "islandOutfitItem_shirt", "薄衫", "Shirt" },
            { "islandOutfitItem_thincoat", "薄外套", "Coat" },
            { "islandOutfitItem_jacket", "夹克", "Jacket" },
            { "islandOutfitItem_sweater", "毛衣", "Sweater" },
            { "islandOutfitItem_down", "羽绒服", "Down" },
            { "islandOutfitItem_pants", "长裤", "Pants" },
            { "islandOutfitItem_thermalpants", "保暖裤", "Thermal" },
            { "islandOutfitItem_shorts", "短裤", "Shorts" },
            { "islandOutfitItem_scarf", "围巾", "Scarf" },
            { "islandOutfitItem_hat", "针织帽", "Beanie" },
            { "islandOutfitItem_sunhat", "遮阳帽", "Sun hat" },
            { "islandOutfitItem_gloves", "手套", "Gloves" },
            { "islandOutfitItem_sunglasses", "墨镜", "Shades" },
            { "islandOutfitItem_umbrella", "雨伞", "Umbrella" },
            { "islandTagIcon_doc", "文档", "Document" },
            { "islandTagIcon_folder", "文件夹", "Folder" },
            { "islandTagIcon_code", "代码", "Code" },
            { "islandTagIcon_terminal", "终端", "Terminal" },
            { "islandTagIcon_chat", "聊天", "Chat" },
            { "islandTagIcon_mail", "邮件", "Mail" },
            { "islandTagIcon_music", "音乐", "Music" },
            { "islandTagIcon_image", "图片", "Image" },
            { "islandTagIcon_video", "视频", "Video" },
            { "islandTagIcon_star", "收藏", "Star" },
            { "islandTagIcon_heart", "喜欢", "Heart" },
            { "islandTagIcon_home", "首页", "Home" },
            { "islandTagIcon_settings", "设置", "Settings" },
            { "islandTagIcon_cloud", "云端", "Cloud" },
            { "islandTagIcon_download", "下载", "Download" },
            { "islandTagIcon_game", "游戏", "Game" },
            { "islandTagIcon_book", "阅读", "Book" },
            { "islandTagIcon_calendar", "日程", "Calendar" },
            { "islandTagNew", "新建标签", "New tag" },
            { "islandTagRename", "重命名标签", "Rename tag" },
            { "islandTagName", "标签名称", "Tag name" },
            { "islandTagUp", "上移", "Move up" },
            { "islandTagDown", "下移", "Move down" },
            { "islandTagDelete", "删除标签", "Delete tag" },
            { "islandTagDeleteConfirm", "删除标签「{0}」？\n其中的程序、文件夹和文件都会退回桌面。", "Delete tag \"{0}\"?\nIts programs, folders and files will be moved back to the desktop." },
            { "islandTagShowInExplorer", "在资源管理器中显示", "Show in Explorer" },
            { "islandDeskRefresh", "刷新文档", "Refresh documents" },
            { "islandDeskRefreshTip", "刷新文档 · 收纳桌面全部文件和文件夹", "Refresh documents · collect desktop files & folders" },
            { "islandItemOpen", "打开", "Open" },
            { "islandItemLocate", "打开所在位置", "Open file location" },
            { "islandItemRemove", "退回桌面（原文件保留）", "Move to desktop (keep file)" },
            { "islandItemCopy", "复制", "Copy" },
            { "islandItemCopyFmt", "复制（{0} 项）", "Copy ({0} items)" },
            { "islandItemMultiSelect", "多选", "Select multiple" },
            { "islandItemCancelMulti", "取消多选", "Cancel selection" },
            { "islandItemCopyTitle", "已复制", "Copied" },
            { "islandItemCopyDoneFmt", "已复制 {0} 个文件，可在目标软件中粘贴", "Copied {0} file(s). Paste into any app that accepts files." },
            { "islandItemCopyFail", "复制文件失败，请重试", "Couldn't copy files. Please try again." },
            { "islandRowOne", "一排", "1 row" },
            { "islandRowTwo", "两排", "2 rows" },
            { "islandMenuMsgTitle", "消息与组件来源", "Messages & widgets" },
            { "islandMenuOpen", "打开", "Open" },
            { "trayIsland", "灵动岛", "Dynamic island" },
            { "trayOrganize", "整理", "Organize" },
            { "trayLayout", "布局", "Layout" },
            { "trayTools", "小工具", "Tools" },
            { "wallWidgetPos",  "壁纸挂件位置", "Wallpaper widget position" },
            { "wallWidgetReset", "复位到右上角", "Reset to top-right" },
            { "remindSection",  "活动 / 喝水提醒", "Activity & water reminders" },
            { "remindActivity", "活动提醒", "Activity reminder" },
            { "remindWater",    "喝水提醒", "Water reminder" },
            { "remindInterval", "间隔（分钟）", "Interval (min)" },
            { "wallMenuSkin",   "更换挂件", "Change widget" },
            { "wallMenuLevel",  "等级规则", "Level rules" },
            { "wallMenuCustom", "右键菜单定制", "Customize context menu" },
            { "hideWidget",     "隐藏挂件", "Hide widget" },
            { "widgetIcon",     "挂件图标", "Widget icon" },
            { "widgetDefault",   "默认徽章", "Default badge" },
            { "snapSpeed",       "复位速度", "Snap-back speed" },
            { "snapSpeedLabel",  "{0} ms", "{0} ms" },
            { "theme",          "主题", "Theme" },
            { "themeSystem",    "跟随系统", "System" },
            { "themeDark",      "深色", "Dark" },
            { "themeLight",     "浅色", "Light" },
            { "uninstall",      "卸载", "Uninstall" },
            { "exit",           "退出", "Exit" },
            { "renameGrid",     "重命名方格", "Rename grid" },
            { "lockPos",        "锁定位置", "Lock position" },
            { "progGrid",       "程序方格", "Program grid" },
            { "normalGrid",     "普通方格", "Normal grid" },
            { "toGrid",         "转为方格", "Convert to grid" },
            { "toFolder",       "转为普通文件夹", "Convert to folder" },
            { "dissolveGrid",   "解散方格（文件移回桌面）", "Dissolve grid (move files to desktop)" },
            { "open",           "打开", "Open" },
            { "showInExplorer", "在资源管理器中显示", "Show in Explorer" },
            { "moveToDesktop",  "移回桌面", "Move to desktop" },
            { "cannotMove",     "移不动：", "Cannot move: " },
            { "cannotOpen",     "打不开：", "Cannot open: " },
            { "cannotRename",   "改名失败：", "Rename failed: " },
            { "ok",             "确定", "OK" },
            { "save",           "保存", "Save" },
            { "yes",            "是", "Yes" },
            { "no",             "否", "No" },
            { "retry",          "重试", "Retry" },
            { "abort",          "中止", "Abort" },
            { "ignore",         "忽略", "Ignore" },
            { "cancel",         "取消", "Cancel" },
            { "searchPlaceholder", "搜索文件…", "Search files…" },
            { "searchTitle",      "格格搜索", "File Search" },
            { "scopeThisPc",     "此电脑", "This PC" },
            { "thisPcReject",    "不支持「此电脑」全盘搜索，请选择具体盘符或目录后再搜索。", "Full-drive search is not supported. Please choose a specific drive or folder." },
            { "overLimitHint",   "已超过 200 个文件，请点击右下角分页查看更多。", "More than 200 files found. Use the pagination buttons at the bottom right to view more." },
            { "scopeDesktop",    "桌面", "Desktop" },
            { "scopeDownloads",  "下载", "Downloads" },
            { "scopeDocuments",  "文档", "Documents" },
            { "scopePictures",   "图片", "Pictures" },
            { "scopeMusic",      "音乐", "Music" },
            { "scopeVideos",     "视频", "Videos" },
            { "scopeGrids",      "方格目录", "Grid Folders" },
            { "scopePaste",      "粘贴路径…", "Paste path…" },
            { "scopeBrowse",     "选择文件夹…", "Choose folder…" },
            { "scopePasteBad",   "剪贴板中没有可访问的文件夹路径。", "No accessible folder path in the clipboard." },
            { "scopeFavAdd",     "收藏当前路径", "Favorite current path" },
            { "scopeFavEmpty",    "暂无收藏路径", "No favorite paths" },
            { "scopeFavDup",     "该路径已在收藏列表中。", "This path is already in your favorites." },
            { "viewList",        "列表", "List" },
            { "viewIcon",        "■ 图标", "■ Icons" },
            { "itemsCount",      "{0} 个项目", "{0} items" },
            { "searchSelectedCount", "已选 {0} 项", "{0} selected" },
            { "searchMultiHint", "Ctrl / Shift 多选", "Ctrl/Shift multi-select" },
            { "selectAll",       "全选", "Select all" },
            { "indexBusy",       "正在建立索引…", "Building index…" },
            { "menuList",        "列表显示", "List view" },
            { "menuIcon",        "图标显示", "Icon view" },
            { "searchJump",      "格格搜索", "File Search" },
            { "copyPath",        "复制完整路径", "Copy full path" },
            { "colName",         "文件名", "Name" },
            { "colLoc",          "文件地址", "Location" },
            { "colCreated",      "创建时间", "Created" },
            { "colModified",     "修改时间", "Modified" },
            { "colSize",        "大小", "Size" },
            { "catAll",         "全部", "All" },
            { "catImage",       "图片", "Images" },
            { "catDoc",         "文档", "Docs" },
            { "catVideo",       "视频", "Video" },
            { "catAudio",       "音频", "Audio" },
            { "catArchive",     "压缩包", "Archive" },
            { "catProgram",     "程序", "Programs" },
            { "catFolder",      "文件夹", "Folders" },
            { "optPath",        "匹配路径", "Match path" },
            { "optCase",        "区分大小写", "Match case" },
            { "optWhole",       "全字匹配", "Whole word" },
            { "optTitle",       "选项", "Options" },
            { "bmSave",         "保存当前搜索", "Save current search" },
            { "bmTitle",        "收藏", "Bookmarks" },
            { "histTitle",      "历史", "History" },
            { "bmPrompt",       "收藏名称：", "Bookmark name:" },
            { "bmEmpty",        "暂无收藏", "No bookmarks" },
            { "histEmpty",      "暂无历史", "No history" },
            { "searchEmpty",    "输入关键词开始搜索", "Type a keyword to start searching" },
            { "dissolveConfirm", "把「{0}」里的文件全部移回桌面，然后删除这个方格？", "Move all files in \"{0}\" back to the desktop and delete this grid?" },
            { "mergeConfirm",   "把「{0}」的全部图标合并到「{1}」？\n是：迁入并删除「{0}」；否：保持不变。", "Merge all icons of \"{0}\" into \"{1}\"?\nYes: move in and remove \"{0}\"; No: keep as is." },
            { "mergeTo",        "合并到另一格…", "Merge into another grid…" },
            { "mergeTitle",     "合并方格", "Merge grids" },
            { "noTarget",       "没有可合并的目标方格。", "No target grid to merge into." },
            { "hideFileSearch",  "隐藏文件搜索格", "Hide file search" },
            { "showFileSearch",  "展开文件搜索格", "Show file search" },
            { "hideToRail",      "隐藏到侧栏图标", "Collapse to side icon" },
            { "transparencyLabel", "透明度 {0}%", "Transparency {0}%" },
            { "transparencyHint",  "往左更实（0%），往右更透（100%）", "Left is more solid (0%), right is more transparent (100%)" },
            { "done",          "完成", "Done" },
            { "langMenu",       "语言", "Language" },
            { "transparencyTitle", "格格坞 · 透明度", "GeGeWu · Transparency" },
            { "settings",        "偏好设置", "Preferences" },
            { "pageGeneral",     "通用", "General" },
            { "pageAppearance",  "格格桌面", "GeGe Desktop" },
            { "pageAbout",       "关于", "About" },
            { "styleGuofeng",    "国风", "Ink" },
            { "styleCartoon",    "卡通", "Cartoon" },
            { "styleGuoman",     "国漫", "Anime" },
            { "styleFilm",       "影视", "Film" },
            { "styleGame",       "游戏", "Game" },
            { "aboutFeature",    "开源免费 · 安全可控 · 轻量节能", "Open source & free · Safe & controllable · Lightweight & energy-efficient" },
            { "aboutEditionPersonal", "个人版", "Personal" },
            { "aboutContact",    "联系作者", "Contact author" },
            { "aboutAdvanced",   "高级", "Advanced" },
            { "aboutAdvHint",    "联系作者 · 卸载", "Contact author · Uninstall" },
            { "aboutAuthorRole", "原创作者", "Author" },
            { "aboutAuthorName", "张庆彬", "Zhang Qingbin" },
            { "aboutAuthorEmailLabel", "邮箱", "Email" },
            { "aboutAuthorBlogLabel", "简书", "Blog" },
            { "aboutAuthorBlogText", "jianshu.com/u/0004b33328fe", "jianshu.com/u/0004b33328fe" },
            { "aboutShare",       "朋友圈分享", "Share to Moments" },
            { "aboutShareBtn",    "分享", "Share" },
            { "aboutShareHint",   "生成带二维码的海报，复制后发朋友圈", "Generate a poster with a QR code for Moments" },
            { "aboutReward",      "积分与奖励", "Points & Rewards" },
            { "aboutRewardHint",  "梅花积分 · 12 档兑换 · 奖励包导入生效", "Plum points · 12 reward tiers · imported reward packs" },
            { "aboutManual",      "用户手册", "User Manual" },
            { "aboutManualHint",  "3 分钟上手 · 灵动岛 · 格格传书 · 常见问题（离线内置）", "Quick start · Island · ChuanShu · FAQ (built in)" },
            { "aboutOpen",        "打开", "Open" },
            { "aboutImportPack",  "导入加密奖励包…", "Import encrypted reward pack…" },
            { "aboutImportTitle", "导入加密定制奖励包", "Import encrypted reward pack" },
            { "aboutImportFilter", "格格坞加密奖励包 (*.ggwr)|*.ggwr", "GeGeWu encrypted reward pack (*.ggwr)|*.ggwr" },
            { "emoji_zodiac",     "十二生肖", "Zodiac" },
            { "emoji_festive",    "双旦呈祥", "Festive" },
            { "shareTitle",       "分享到朋友圈", "Share to Moments" },
            { "shareDesc",        "已自动生成带二维码的海报，复制或保存后到朋友圈发布即可。", "A poster with a QR code is ready. Copy or save it and post it to Moments." },
            { "sharePosterCap",   "朋友圈分享海报", "Moments share poster" },
            { "shareQrTitle",     "扫码查看简书文章", "Scan to read on Jianshu" },
            { "shareQrSub",       "微信扫一扫", "Scan with WeChat" },
            { "shareCopyLabel",   "分享文案", "Share text" },
            { "shareCopyBtn",     "复制文案", "Copy text" },
            { "shareCopyPoster",  "复制海报", "Copy poster" },
            { "shareSavePoster",  "保存海报…", "Save poster…" },
            { "shareOpenArticle", "打开简书文章", "Open Jianshu article" },
            { "shareClose",       "关闭", "Close" },
            { "sharePosterCopied", "海报已复制，打开微信朋友圈粘贴发布即可。", "Poster copied. Paste it into WeChat Moments." },
            { "shareTextCopied",  "分享文案已复制。", "Share text copied." },
            { "shareCopyFail",    "复制失败：{0}", "Copy failed: {0}" },
            { "shareSaveTitle",   "保存朋友圈分享海报", "Save Moments poster" },
            { "shareSaveOk",      "海报已保存：", "Poster saved: " },
            { "shareWechatHint",  "微信电脑版暂不支持直接呼出朋友圈发布框；复制海报与文案后，到朋友圈粘贴发布即可。", "WeChat for Windows cannot open the Moments composer directly; copy the poster and text, then paste into Moments." },
            { "borderStyle",    "边框线型", "Border style" },
            { "solid",           "实线", "Solid" },
            { "dash",            "虚线", "Dashed" },
            { "pattern",        "纹理", "Pattern" },
            { "borderWidth",     "边框粗细", "Border width" },
            { "borderColor",     "边框颜色", "Border color" },
            { "gridTitleColor",  "方格标题颜色", "Grid title color" },
            { "skin",            "皮肤", "Skin" },
            { "skinNone",        "无", "None" },
            { "skinCustom",      "自定义", "Custom" },
            { "customSkin",      "选择图片…", "Choose image…" },
            { "fillTile",        "平铺", "Tile" },
            { "fillStretch",     "拉伸", "Stretch" },
            { "customSkinHint",  "上传的图片会自动优化处理", "Uploaded images are optimized automatically" },
            { "fileLocked",      "文件「{0}」正在被程序打开，请关闭后再拖入方格。", "File \"{0}\" is in use. Close it before dropping into a grid." },
            { "pickGridBg",      "选择背景图…", "Choose background image…" },
            { "globalSkin",      "全局皮肤设置…", "Global skin settings…" },
            { "clearBg",         "清除背景图", "Clear background" },
            { "glassTitle",      "液态玻璃材质", "Liquid glass" },
            { "glassOn",         "开启", "On" },
            { "glassOff",        "关闭（经典）", "Off (classic)" },
            { "glassRadius",     "玻璃圆角", "Glass corner radius" },
            { "glassHint",       "材质层叠加在原有皮肤之上，生肖 / 星座 / 四君子 / 水彩花卉与自定义背景图均保留；关闭即回到经典方格。", "Glass layer sits above existing skins; zodiac, constellation, Junzi, watercolor and custom images are preserved. Turn off to restore the classic grid." },
            { "dockMenu", "灵动岛玻璃坞（统一容器与页签）", "Dynamic island dock (one glass, tabs)" },
            { "dockEnable", "灵动岛玻璃坞：统一容器与页签（所有方格共用一块玻璃）", "Dynamic island dock: one glass container with tabs" },
            { "dockShortFolder", "文件", "Files" },
            { "dockShortDesk", "桌面", "Desk" },
            { "dockShortGrid", "方格", "Grid" },
            { "dockItemsN", "{0} 项", "{0} items" },
            { "hideGrid", "隐藏此方格", "Hide this grid" },
            { "dockRemoveTab", "删除页签（隐藏方格）", "Remove tab (hide grid)" },
            { "dockMoveUp", "页签上移", "Move tab up" },
            { "dockMoveDown", "页签下移", "Move tab down" },
            { "dockEditLabel", "编辑标签…", "Edit label…" },
            { "dockLabelTitle", "页签标签", "Tab label" },
            { "dockLabelHint", "页签上显示的短名，最多 8 个字；留空恢复默认（名称前 2 字）", "Short name shown on the tab, up to 8 characters; leave blank for the default" },
            { "dockLabelReset", "恢复默认", "Reset" },
            { "dockLabelResident", "桌面文件、文件夹是常驻页签，不能改标签", "Desktop files and Folders are resident tabs; their label can't be changed" },
            { "dockToday", "今日前台使用 {0}", "Today in front: {0}" },
            { "glassMatTitle",   "材质档位", "Material" },
            { "glassMatClear",   "轻", "Light" },
            { "glassMatFrosted", "标准", "Standard" },
            { "glassMatTinted",  "加深", "Tinted" },
            { "glassAutoText",   "浅壁纸自动改用深色文字", "Dark text on light wallpapers" },
            { "glassSnap",       "拖动后吸附到 30px 网格", "Snap to a 30px grid after dragging" },
            { "gridLookTitle",   "方格外观", "Grid look" },
            { "gridTitleAlways", "始终显示方格标题（默认悬停才显示）", "Always show grid titles (default: show on hover)" },
            { "gridUniformSize", "统一尺寸模式（靠右排列时所有方格规整为同一大小）", "Uniform size (grids normalized when right-aligned)" },
            { "gridLookHint",    "已移除每格背景图与自定义边框/标题色；方格统一为液态玻璃外观，标题悬停显示。", "Per-grid background and custom border/title color are removed; grids use a unified liquid-glass look, titles show on hover." },
            { "version",         "版本", "Version" },
            { "slogan",          "格物致知，律韵祺祥", "Truth in things, rhythm in harmony" },
            { "widthUnit",       "{0} px", "{0} px" },
            { "trayUnread",      "（{0} 条未读）", " ({0} unread)" },
            { "newGridName",     "新方格 {0}", "New grid {0}" },
            { "csMenuTooltip", "菜单", "Menu" },
            { "csWeatherTipSuffix", "（点击打开菜单）", " (click for menu)" },
            { "csInputHint", "输入消息，Enter 发送，Shift+Enter 换行", "Type a message · Enter to send · Shift+Enter for a new line" },
            { "csFoldYes", "「是」：合成一条可展开 / 收起的图片消息\n", "Yes: combine into a collapsible group\n" },
            { "csFoldNo", "「否」：逐张独立显示", "No: show each image separately" },
            { "csImgFilter", "图片|*.jpg;*.jpeg;*.png;*.gif;*.bmp;*.webp", "Images|*.jpg;*.jpeg;*.png;*.gif;*.bmp;*.webp" },
            { "csImgFilter2", "图片|*.png;*.jpg;*.jpeg;*.bmp", "Images|*.png;*.jpg;*.jpeg;*.bmp" },
            { "csPickContacts", "选择联系人", "Choose contacts" },
            { "csPickSendHint", "勾选要发送的好友", "Tick the friends to send to" },
            { "csPickGroupHint", "勾选要拉进群的好友", "Tick the friends to add to the group" },
            { "csPickSearch", "搜索联系人", "Search contacts" },
            { "csPickChosen", "已选联系人", "Selected" },
            { "csPickCount", "{0} 人", "{0} selected" },
            { "csPickRemoveHint", "双击可移出", "Double-click to remove" },
            { "csBtnSend", "发送", "Send" },
            { "csPickAtLeast", "请至少选择一位联系人", "Select at least one contact" },
            { "csRecentChats", "最近聊天", "Recent" },
            { "csBtnOk", "确定", "OK" },
            { "csBtnCancel", "取消", "Cancel" },
            { "csBtnSave", "保存", "Save" },
            { "csBtnClose", "关闭", "Close" },
            { "csBtnDone", "完成", "Done" },
            { "csAvatarTitle", "选择头像", "Choose avatar" },
            { "csAvatarSub", "挑选喜欢的内置头像，也可以上传自己的图片", "Pick a built-in avatar, or upload your own image" },
            { "csAvatarUpload", "上传图片", "Upload image" },
            { "csAvatarReset", "恢复默认", "Reset to default" },
            { "csAvatarTip", "第 {0} 计 · {1}", "#{0} · {1}" },
            { "csAvatarTipSys", "系统头像 · {0}", "System avatar · {0}" },
            { "csAvatarGroupSgj", "三十六计（36 款）", "36 Stratagems (36)" },
            { "csAvatarGroupSys", "系统头像（61 款）", "System Avatars (61)" },
            { "csAvatarGroupZod", "生肖头像（12 款）", "Zodiac (12)" },
            { "csAvatarGroupCon", "星座头像（12 款）", "Constellation (12)" },
            { "csAvatarFail", "头像保存失败，请检查程序目录权限。", "Could not save the avatar — check that the app folder is writable." },
            { "csProfileTitle", "我的资料", "My profile" },
            { "csEditNameTip", "点击修改昵称（最多 15 字，Enter 保存，Esc 取消）", "Click to edit nickname (max 15 characters; Enter to save, Esc to cancel)" },
            { "csNickLimit",    "最多 15 个字", "Max 15 characters" },
            { "csEditStatusTip", "点击切换状态", "Click to change status" },
            { "csEditSignTip", "点击修改个性签名（Ctrl+Enter 保存，Esc 取消）", "Click to edit signature (Ctrl+Enter to save, Esc to cancel)" },
            { "csProfileHint", "点击昵称、状态、签名或联系方式即可修改，改完自动保存", "Click to edit; changes save automatically" },
            { "csAddSign", "点击添加个性签名", "Click to add a signature" },
            { "csContactTitle", "联系方式", "Contact" },
            { "csContactSync", "与偏好设置同步", "Synced with preferences" },
            { "csContactEmpty", "点击填写", "Click to fill" },
            { "csContactTip", "点击修改，Enter 保存、Esc 取消", "Click to edit (Enter saves, Esc cancels)" },
            { "csContactEmail", "邮箱", "Email" },
            { "csContactMobile", "手机", "Mobile" },
            { "csContactOffice", "办公电话", "Office tel" },
            { "csContactHome", "住宅电话", "Home tel" },
            { "csContactQQ", "QQ / 其他", "QQ / Other" },
            { "csContactAddr", "地址", "Address" },
            { "csTopRank", "已达最高段位", "Top rank reached" },
            { "csNextDay", "明天即可升级", "Rank up tomorrow" },
            { "csRankGap", "距 {0} 还需 {1} 天", "{1} day(s) to {0}" },
            { "csLoginDays", "实际使用 {0} 天 · ", "{0} days used · " },
            { "csFriendMgrSub", "按分组整理内网好友 · 登录后自动出现", "Organize LAN friends by group — they appear after sign-in" },
            { "csGrpTitle", "分组", "Groups" },
            { "csGrpNew", "新建分组", "New group" },
            { "csGrpRename", "重命名", "Rename" },
            { "csGrpDel", "删除", "Delete" },
            { "csSearchFriend", "搜索昵称或 IP", "Search name or IP" },
            { "csColName", "昵称", "Name" },
            { "csColRemark", "备注", "Note" },
            { "csColStatus", "状态", "Status" },
            { "csColIp", "IP 地址", "IP address" },
            { "csColGroup", "分组", "Group" },
            { "csColPerm", "好友权限", "Access" },
            { "csColSign", "个性签名", "Signature" },
            { "csEditRemark", "编辑备注", "Edit note" },
            { "csOpenChat", "打开聊天", "Open chat" },
            { "csMoveTo", "移动到分组…", "Move to group…" },
            { "csMoveToCap", "移动选中好友到", "Move selected friends to" },
            { "csGrpMove", "移动", "Move" },
            { "csAllFriends", "全部好友", "All friends" },
            { "csPermAllow", "允许", "Allowed" },
            { "csFriendCount", "共 {0} 位好友", "{0} friends" },
            { "csPickFirst", "请先选择好友和目标分组。", "Select friends and a target group first." },
            { "csGroupName", "分组名称", "Group name" },
            { "csGroupExists", "分组已存在。", "That group already exists." },
            { "csPickGroupFirst", "请先在左侧选择一个分组。", "Select a group on the left first." },
            { "csPickGroupRename", "请先在左侧选择一个分组（不能重命名“全部好友”）。", "Select a group on the left first (All friends cannot be renamed)." },
            { "csRenameGroup", "重命名分组", "Rename group" },
            { "csNewGroupName", "新的分组名称", "New group name" },
            { "csDelGroupConfirm", "删除分组“{0}”？组内好友会移动到默认分组。", "Delete group “{0}”? Its friends move to the default group." },
            { "csRmPeerOffline", "对方不在线，无法发起远程协助", "Contact is offline; remote assistance unavailable" },
            { "csRmSentCtl", "已向 {0} 发送远程控制请求，等待对方同意…", "Remote control request sent to {0}; waiting for approval…" },
            { "csRmSentAssist", "已向 {0} 发出远程协助邀请，等待对方接受…", "Remote assistance invite sent to {0}; waiting for acceptance…" },
            { "csRmNoResp", "对方没有响应，远程协助已取消", "No response; remote assistance cancelled" },
            { "csRmPortFail", "无法启动远程端口：", "Cannot open remote port: " },
            { "csRmConnectFail", "连接对方失败，请确认双方在同一局域网且防火墙已放行", "Connection failed — make sure both PCs are on the same LAN and the firewall allows it" },
            { "csRmAssistEnd", "远程协助已结束", "Remote assistance ended" },
            { "csRmDisconnected", "远程连接已断开", "Remote connection closed" },
            { "csRmRejectedAssist", "对方拒绝了远程协助请求", "Contact declined the remote assistance request" },
            { "csRmSessionEnd", "远程会话已结束", "Remote session ended" },
            { "csRmPeerBusy", "对方正在另一个远程会话中", "Contact is in another remote session" },
            { "csRmReqCtlBody", "{0} 请求远程控制你的电脑。\n\n同意后，对方可以实时看到并操作你的屏幕。\n请确认对方身份后再同意。", "{0} wants to remotely control your PC.\n\nIf you agree, they can see and control your screen live.\nOnly accept if you trust this person." },
            { "csRmReqCtlTitle", "远程控制请求", "Remote control request" },
            { "csRmRejectedCtl", "对方拒绝了远程控制请求", "Contact declined remote control" },
            { "csRmCtlAccepted", "已同意远程控制，正在建立连接…", "Approved; connecting…" },
            { "csRmInviteBody", "{0} 邀请你远程协助他。\n\n接受后，你会看到并可以操作对方的屏幕。\n请确认对方身份后再接受。", "{0} invites you to assist them remotely.\n\nIf you accept, you can see and control their screen.\nOnly accept if you trust this person." },
            { "csRmInviteTitle", "远程协助邀请", "Remote assistance invite" },
            { "csRmRejectedInvite", "对方拒绝了远程协助邀请", "Contact declined the remote assistance invite" },
            { "csRmInviteAccepted", "已接受远程协助邀请，正在连接对方电脑…", "Invite accepted; connecting to their PC…" },
            { "csRmWaiting", "正在等待对方画面…", "Waiting for the remote screen…" },
            { "csRmWinTitle", "远程控制 - ", "Remote control - " },
            { "csRmWinTip", "正在控制 {0} 的电脑 · 对方可随时断开", "Controlling {0}'s PC · they can disconnect anytime" },
            { "csRmEndCtl", "结束控制", "End control" },
            { "csRmQuality", "画质", "Quality" },
            { "csRmQ0", "流畅", "Fast" },
            { "csRmQ1", "均衡", "Balanced" },
            { "csRmQ2", "清晰", "Sharp" },
            { "csRmScreen", "屏幕", "Screen" },
            { "csRmScreenAll", "全部屏幕", "All screens" },
            { "csRmScreenN", "屏幕 {0}", "Screen {0}" },
            { "csRmBlack", "黑屏", "Blackout" },
            { "csRmClipSend", "发剪贴板", "Send clipboard" },
            { "csRmClipGet", "取剪贴板", "Get clipboard" },
            { "csRmClipEmpty", "本机剪贴板没有文字", "Local clipboard has no text" },
            { "csRmClipSent", "已发送 {0} 字到对方剪贴板", "Sent {0} chars to their clipboard" },
            { "csRmClipGot", "已复制对方剪贴板（{0} 字）", "Copied their clipboard ({0} chars)" },
            { "csRmClipRecv", "对方发来了剪贴板内容", "Clipboard text received" },
            { "csRmBadgeTitle", "远程协助中", "Remote assistance" },
            { "csRmBadgeLine", "{0} 正在远程控制你的电脑", "{0} is controlling your PC" },
            { "csRmBadgeSub", "对方可以看到并操作你的屏幕，可随时断开", "They can see and control your screen; disconnect anytime" },
            { "csRmDisconnect", "断开连接", "Disconnect" },
            { "csRemarkPrefix", "备注：", "Note: " },
            { "csSelfLocal", " · 本机 ", " · This device " },
            { "csUserInfoName", "用户名：", "Username: " },
            { "csUserInfoGroup", "分组：", "Group: " },
            { "csThisDevice", "本机", "This device" },
            { "csUserInfoIp", "IP 地址：", "IP: " },
            { "csUserInfoLevel", "等级：", "Level: " },
            { "csNickRank", "格格坞 Lv.{0} · {1}（昵称颜色随等级提升）", "GeGeWu Lv.{0} · {1} (nickname color rises with level)" },
            { "csUserInfoStatus", "状态：", "Status: " },
            { "csMyShape", "我的形象", "My avatar art" },
            { "csOfflineSuffix", "（离线）", " (offline)" },
            { "csNoHistory", "还没有聊天记录，发条消息打个招呼吧", "No messages yet — say hello!" },
            { "csYouRecalled", "你撤回了一条消息", "You recalled a message" },
            { "csPeerRecalled", "对方撤回了一条消息", "The contact recalled a message" },
            { "csFileOfferFmt", "[文件] {0}（{1}）待接收", "[File] {0} ({1}) pending" },
            { "csFileSavedFmt", "[文件] {0} 已保存到 {1}", "[File] {0} saved to {1}" },
            { "csFileDoneFmt", "[文件] {0}（{1}）", "[File] {0} ({1})" },
            { "csFileDonePlainFmt", "[文件] {0}", "[File] {0}" },
            { "csOpenContainingFolder", "打开所在目录", "Open containing folder" },
            { "csFileOpenTip", "双击打开 · 右键打开所在目录", "Double-click to open · right-click for folder" },
            { "csFileMissing", "文件已移动或删除，无法打开", "The file has been moved or deleted" },
            { "csFileOpenFailed", "无法打开该文件", "Could not open the file" },
            { "csShakeTag", "（抖一抖）", "(Shake)" },
            { "csEmojiTag", "［表情］", "[Emoji]" },
            { "csMe", "我", "Me" },
            { "csRead", "已读", "Read" },
            { "csCopy", "复制", "Copy" },
            { "csCopyAll", "复制全文", "Copy all" },
            { "csMsgExpand", "展开全文", "Show more" },
            { "csMsgCollapse", "收起", "Collapse" },
            { "csRecall", "撤回", "Recall" },
            { "csRecallEdit", "撤回并重新编辑", "Recall & edit" },
            { "csDeleteLocal", "删除本机记录", "Delete local messages" },
            { "csMultiImgConfirm", "本次要发送 {0} 张图片，是否合并成一组折叠显示？\n\n「是」：合并成一个折叠组（点开可看全部）\n「否」：逐张独立显示", "Send {0} images as one collapsed group?\n\nYes: combine into a collapsible group\nNo: show each image separately" },
            { "csMultiImgTitle", "多张图片的显示方式", "How to show multiple images" },
            { "csNoMembers", "群里没有其他在线成员，消息只保存在本机", "No other members online; the message is stored locally only" },
            { "csPeerOfflineMsg", "对方当前离线，消息未送达（仅保存在本机）", "Contact is offline; message not delivered (saved locally)" },
            { "csPeerOfflineFile", "对方当前离线，文件已暂存，对方上线后自动补发", "Contact is offline; file queued and will be sent when they come online" },
            { "csOfflineFileQueued", "对方当前离线，文件已暂存，对方上线后自动补发", "Contact is offline; file queued and will be sent when they come online" },
            { "csOfflineFileQueuedFmt", "对方当前离线，{0} 已暂存，对方上线后自动补发", "Contact is offline; {0} queued and will be sent when they come online" },
            { "csFileExpiredFmt", "离线文件超过保留期，已取消补发：{0}", "Queued file expired before delivery: {0}" },
            { "csOfflineQueued", "对方当前离线，消息已暂存，对方上线后自动补发", "Contact is offline; message saved and will be delivered when they come online" },
            { "csOfflineDeliveredFmt", "已向对方补发 {0} 条离线消息", "Delivered {0} queued message(s)" },
            { "csOfflineDropFmt", "离线消息多次补发失败，已放弃：{0}", "Queued message could not be delivered and was dropped: {0}" },
            { "csFileFailFmt", "文件发送失败，已放弃：{0}", "File transfer failed, gave up: {0}" },
            { "csFileGoneFmt", "文件已不存在，已取消发送：{0}", "File no longer exists, cancelled: {0}" },
            { "csFolderSentFmt", "[文件夹] {0} 已发送", "[Folder] {0} sent" },
            { "csPickFolderDesc", "选择要发送的文件夹", "Choose a folder to send" },
            { "csRemotePc", "远程控制对方电脑", "Remote control their PC" },
            { "csRemoteAssist", "邀请对方远程协助", "Invite remote assistance" },
            { "csRemoteGroupNo", "群聊里不能发起远程控制", "Remote control is not available in groups" },
            { "csRemoteSelfNo", "不能对自己发起远程控制", "Cannot remote-control yourself" },
            { "csFileList", "文件传输列表", "File transfers" },
            { "csClearHistory", "删除聊天记录", "Delete chat history" },
            { "csClearHistoryConfirm", "确定删除本机这段聊天记录？\n（只删本机，不影响对方）", "Delete this chat history on this device?\n(Local only; the contact is unaffected)" },
            { "csDelFriend", "删除好友", "Remove friend" },
            { "csDelFriendConfirm", "确定把 {0} 从好友列表删除？", "Remove {0} from your friends list?" },
            { "csGroupDefault", "格格群聊", "GeGe Group" },
            { "csPhraseTitle", "快捷短语", "Quick phrases" },
            { "csAvatarSwitch", "默认形象", "Default figure" },
            { "csFigure", "个人形象", "Profile figure" },
            { "csFigureMale", "男", "Male" },
            { "csFigureFemale", "女", "Female" },
            { "csFigureGender", "性别", "Gender" },
            { "csFigureSpring", "春装", "Spring" },
            { "csFigureSummer", "夏装", "Summer" },
            { "csFigureAutumn", "秋装", "Autumn" },
            { "csFigureWinter", "冬装", "Winter" },
            { "csFigureSeasonHint", "默认当前季节穿搭，可随时切换 · 企业版规划支持定制穿搭", "Defaults to the current season · Custom outfits planned for Enterprise" },
            { "csPhraseGroupCommon", "常用", "Common" },
            { "csPhraseGroupGreet", "问候", "Greetings" },
            { "csPhraseGroupReply", "回复", "Replies" },
            { "csPhraseGroupWork", "工作", "Work" },
            { "csPhraseGroupWish", "祝福", "Wishes" },
            { "csPhrase01", "我在开会", "In a meeting" },
            { "csPhrase02", "马上回复", "Will reply shortly" },
            { "csPhrase03", "请稍等", "Please wait" },
            { "csPhrase04", "收到", "Got it" },
            { "csPhrase05", "好的", "OK" },
            { "csPhrase06", "谢谢", "Thank you" },
            { "csPhrase07", "不客气", "You're welcome" },
            { "csPhrase08", "抱歉", "Sorry" },
            { "csPhrase09", "没关系", "No problem" },
            { "csPhrase10", "辛苦了", "Thanks for your hard work" },
            { "csPhrase11", "明白了", "I see" },
            { "csPhrase12", "没问题", "No problem at all" },
            { "csPhrase13", "在吗", "Are you there?" },
            { "csPhrase14", "稍后联系", "I'll contact you later" },
            { "csPhrase15", "电话沟通", "Let's talk on the phone" },
            { "csPhrase16", "文件已发送", "File sent" },
            { "csPhrase17", "请查收", "Please check it" },
            { "csPhrase18", "回头聊", "Talk later" },
            { "csPhrase19", "先这样", "That's all for now" },
            { "csPhrase20", "早上好", "Good morning" },
            { "csPhrase21", "中午好", "Good afternoon" },
            { "csPhrase22", "晚上好", "Good evening" },
            { "csPhrase23", "再见", "Goodbye" },
            { "csPhrase24", "路上小心", "Take care on the way" },
            { "csPhrase25", "注意休息", "Get some rest" },
            { "csPhrase26", "加油", "Keep it up" },
            { "csPhrase27", "恭喜", "Congratulations" },
            { "csPhrase28", "生日快乐", "Happy birthday" },
            { "csPhrase29", "新年快乐", "Happy New Year" },
            { "csPhrase30", "祝好运", "Good luck" },
            { "csPhrase31", "哈哈", "Haha" },
            { "csPhrase32", "点赞", "Nice!" },
            { "csPhrase33", "我马上到", "I'll be there soon" },
            { "csPhrase34", "请你帮忙", "Could you help me?" },
            { "csPhrase35", "稍等，我看看", "Let me check" },
            { "csPhrase36", "已处理", "Done" },
            { "csShotFail", "截图失败", "Screenshot failed" },
            { "csPeerOfflineShake", "对方当前离线，抖动未送达", "Contact is offline; shake not delivered" },
            { "csHistoryTitle", "聊天记录 - {0}", "Chat history - {0}" },
            { "csSearchShort", "搜索", "Search" },
            { "csFilterAll", "全部", "All" },
            { "csFilterImage", "图片/视频", "Images/Video" },
            { "csFilterEmoji", "表情", "Stickers" },
            { "csFilterFile", "文件", "Files" },
            { "csFilterLink", "链接", "Links" },
            { "csCountFmt", "共 {0} 条记录", "{0} records" },
            { "csLocateHint", "双击记录可定位", "Double-click a record to jump to it" },
            { "csTimeAll", "全部时间", "All time" },
            { "csTime7", "最近 7 天", "Last 7 days" },
            { "csTime30", "最近 30 天", "Last 30 days" },
            { "csNoMsg", "暂无消息", "No messages" },
            { "csFilter", "筛选", "Filter" },
            { "csRemoteBusy", "已经有一个远程会话在进行中", "A remote session is already in progress" },
            { "csPendingTag", "待接收", "pending" },
            { "csMediaVideo", "[视频] ", "[Video] " },
            { "csMediaImage", "[图片] ", "[Image] " },
            { "csMediaFile", "[文件] ", "[File] " },
                                       { "csEmojiTitle", "表情", "Stickers" },
           { "csEmojiHoverHint", "悬停查看文案", "Hover for captions" },
           { "emoji_animal", "软萌动物", "Cute animals" },
           { "emoji_festival", "节日祝福", "Festivals" },
           { "emoji_mood", "心情日记", "Mood diary" },
           { "emoji_round", "圆脸萌", "Cute round" },
           { "emoji_emoji", "emoji", "Emoji" },
           { "emoji_classic", "经典", "Classic" },
           { "emoji_small", "小黄脸", "Yellow faces" },
           { "emoji_super", "超级表情", "Super" },
           { "skin_custom", "自选", "Custom" },
           { "skin_solid_plum", "紫檀", "Plum" },
           { "skin_solid_red", "朱砂", "Cinnabar" },
           { "skin_solid_amber", "琥珀", "Amber" },
           { "skin_solid_pine", "松绿", "Pine" },
           { "skin_solid_indigo", "靛蓝", "Indigo" },
           { "skin_tu", "土", "Earth" },
           { "skin_huo", "火", "Fire" },
           { "skin_shui", "水", "Water" },
           { "skin_mu", "木", "Wood" },
           { "skin_jin", "金", "Metal" },
           { "skin_sand", "暖沙", "Sand" },
           { "skin_sakura", "樱粉", "Sakura" },
           { "skin_mist", "雾蓝", "Mist" },
           { "skin_mint", "青柠", "Mint" },
           { "skin_cloud", "云白", "Cloud" },
           { "skinGroupSolid", "纯色皮肤 · 选色块或自选", "Solid colors · pick a swatch or custom" },
           { "skinGroupElement", "五行 · 金木水火土", "Five elements" },
           { "skinGroupClassic", "经典", "Classic" },
            { "csSearchConv", "搜索会话", "Search conversations" },
            { "csRootRecent", "最近消息", "Recent chats" },
            { "csMyFriends", "我的好友", "My friends" },
            { "csUngrouped", "未分组", "Ungrouped" },
            { "csSectionPinned",  "置顶", "Pinned" },
            { "csSectionSpecial", "特别关心", "Special" },
            { "csSectionCreated", "我创建的", "Created by me" },
            { "csSectionManaged", "我管理的", "Managed by me" },
            { "csSectionJoined",  "我加入的", "Joined" },
            { "csMenuPin",    "📌 置顶", "📌 Pin to top" },
            { "csMenuUnpin",  "📌 取消置顶", "📌 Unpin" },
            { "csMenuSpecial",   "⭐ 设为特别关心", "⭐ Mark special" },
            { "csMenuUnspecial", "⭐ 取消特别关心", "⭐ Unmark special" },
            { "csMeSuffix", "（我）", " (me)" },
            { "csGroupPrefix", "群｜", "Group | " },
            { "csBlacklist", "黑名单", "Blocked" },
            { "csNoGroups", "暂无群聊，点右上角 + 新建", "No groups yet — click + at top right" },
            { "csRescan", "重新检索局域网好友", "Rescan LAN friends" },
            { "csRescanning", "正在重新检索局域网好友…", "Rescanning LAN friends…" },
            { "csRescanDone", "检索完成：当前 {0} 位好友在线", "Scan complete: {0} friends online" },
            { "csCleanOffline", "清理离线历史好友", "Clean offline history" },
            { "csSendMsg", "发送消息", "Send message" },
            { "csBlockPerson", "屏蔽此人", "Block this person" },
            { "csOpenGroup", "打开群聊", "Open group chat" },
            { "csLeaveGroupChat", "退出群聊", "Leave group" },
            { "csInviteToGroup", "拉好友进群", "Invite friends" },
            { "csGroupRename",  "重命名群", "Rename group" },
            { "csGroupRenamed", "群名已改为「{0}」", "Group renamed to \"{0}\"" },
            { "csGroupAlbum",   "群相册", "Group album" },
            { "csGroupAlbumEmpty", "群里还没有图片", "No images in this group yet" },
            { "csGroupAlbumMissing", "图片不在本机，请让分享者重新发送", "Image is not on this device" },
            { "csGroupTools",   "群工具", "Group tools" },
            { "csGroupInvited", "{0} 邀请 {1} 加入群聊", "{0} invited {1}" },
            { "csPickFirst",    "请先选择至少一位好友", "Select at least one friend first" },
            { "csDismissGroupChat", "解散群聊", "Dismiss group" },
            { "csNoOffline", "当前没有离线的历史好友。", "No offline history contacts." },
            { "csCleanConfirm", "将清理 {0} 位离线的历史好友（聊天记录会保留）。\n是否继续？", "Remove {0} offline history contacts? Chat history is kept." },
            { "csCleaned", "已清理 {0} 位离线历史好友", "Removed {0} offline history contacts" },
            { "csCollapse", "再次合并", "Merge again" },
            { "csExpand", "点击展开显示", "Click to expand" },
            { "csImagesCount", "共 {0} 张图片", "{0} images" },
            { "csMergePhotosChk", "发送后合并展示照片", "Merge photos after sending" },
            { "csMergePhotosChkTip", "勾选后，本次多张图片会合并成一条折叠消息；聊天里点击可展开，展开后点「再次合并」可收回", "When checked, several photos are sent as one folded group; click in chat to expand and Merge again to fold" },
            { "csChatPrivate", "私聊", "Chat" },
            { "csChatGroup", "群聊", "Group chat" },
            { "csPendingTip", "点击预览；点「发送」发出：", "Click to preview; send with Send: " },
            { "csPendingDel", "移除这张图片", "Remove this image" },
            { "csPendingFileTip", "点击打开；点「发送」发出：", "Click to open; send with Send: " },
            { "csPendingDelFile", "移除这个文件", "Remove this file" },
            { "csPendingCap", "待发送 {0} 张 · 点「发送」发出（Ctrl+V 可继续粘贴）", "{0} to send · click Send (Ctrl+V to paste more)" },
            { "csPendingCapFile", "待发送 {0} 个文件 · 点「发送」发出（可继续拖入或粘贴）", "{0} file(s) to send · click Send (drag or paste more)" },
            { "csPendingCapMixed", "待发送 {0} 张图片、{1} 个文件 · 点「发送」发出", "{0} photos, {1} files to send · click Send" },
            { "csAddedImages", "已添加 {0} 张图片，点「发送」发出（Ctrl+V 可继续粘贴）", "Added {0} images; click Send (Ctrl+V to paste more)" },
            { "csAddedFiles", "已添加 {0} 个文件，点「发送」发出（可继续拖入或粘贴）", "Added {0} files; click Send (drag or paste more)" },
            { "csAddedMixed", "已添加 {0} 张图片、{1} 个文件，点「发送」发出", "Added {0} photos, {1} files; click Send" },
            { "csRemoteCtl", "远程控制", "Remote control" },
            { "csMore", "更多", "More" },
            { "csInfoCollapse", "点击收起资料栏", "Click to collapse profile panel" },
            { "csInfoExpand", "点击展开资料栏", "Click to expand profile panel" },
            { "csSideExpand", "展开联系人", "Show contacts" },
            { "csSideCollapse", "收起联系人", "Hide contacts" },
            { "csCloseTitle", "关闭格格传书", "Close GeGe Messenger" },
            { "csCloseBody", "要让格格传书留在托盘继续接收消息，还是退出整个应用？", "Keep GeGe Messenger in the tray to receive messages, or quit the app?" },
            { "csCloseTray", "到托盘", "Minimize to tray" },
            { "csCloseExit", "退出应用", "Quit app" },
            { "csCloseRemember", "记住我的选择", "Remember my choice" },
            { "csCloseTrayTip", "格格传书已最小化到托盘，双击托盘图标可重新打开", "GeGe Messenger is in the tray — double-click the icon to reopen" },
            { "csGroupMembers", "群成员", "Members" },
            { "csChatFiles", "聊天文件", "Chat files" },
            { "csOpenDir", "打开目录", "Open folder" },
            { "csPeerInfo", "对方资料", "Contact info" },
            { "csMyInfo", "我的资料", "My profile" },
            { "csPeerShape", "对方形象", "Contact avatar art" },
            { "csNoShapeSelf", "暂无形象", "No avatar art" },
            { "csNoShapePeer", "对方未设置形象", "Contact has not set avatar art" },
            { "csGripTip", "拖动调整输入框高度（双击在默认 / 加高之间切换）", "Drag to resize the input (double-click toggles)" },
            { "csListGripTip", "拖动调整会话列表宽度（双击恢复默认）", "Drag to resize the conversation list (double-click resets)" },
            { "csEmojiTip", "表情", "Stickers" },
            { "csShotTip", "截图", "Screenshot" },
            { "csImageTip", "图片", "Image" },
            { "csFileTip", "文件", "File" },
            { "csFolderTip", "文件夹", "Folder" },
            { "csShakeTip", "抖一抖", "Shake" },
            { "csHistoryTip", "聊天记录", "Chat history" },
            { "csPhraseTip", "快捷短语", "Quick phrases" },
            { "csCloseBtn", "关闭", "Close" },
            { "csSendBtn", "发送", "Send" },
            { "csGroupFmt", "群聊 · {0} 人", "Group chat · {0} members" },
            { "csGroupNoticeTitle", "群公告", "Group notice" },
            { "csGroupNoticeMenu", "查看/编辑群公告", "View / edit group notice" },
            { "csGroupNoticeEmpty", "群主还没有发布群公告", "No group notice yet" },
            { "csGroupNoticeEdit", "编辑群公告（仅群主可改）", "Edit group notice (owner only)" },
            { "csGroupNoticeSaved", "群公告已更新", "Group notice updated" },
            { "csGroupNoticeUpdated", "{0} 更新了群公告", "{0} updated the group notice" },
            { "csGroupFilesMenu", "群文件", "Group files" },
            { "csGroupFilesTitle", "群文件", "Group files" },
            { "csGroupFilesAdd", "添加文件…", "Add file…" },
            { "csGroupFilesOpen", "打开", "Open" },
            { "csGroupFilesDel", "移除记录", "Remove record" },
            { "csGroupFilesColName", "文件名", "Name" },
            { "csGroupFilesColSize", "大小", "Size" },
            { "csGroupFilesColBy", "分享人", "Shared by" },
            { "csGroupFilesColTime", "时间", "Time" },
            { "csGroupFileShared", "{0} 分享了群文件：{1}", "{0} shared a group file: {1}" },
            { "csGroupFileIncoming", "{0} 分享了群文件：{1}", "{0} shared a group file: {1}" },
            { "csGroupFileMissing", "本机还没有这个文件，请让分享人发给你", "File is not on this PC yet; ask the sharer to send it" },
            { "csMentionTag", "@了我", "@mentioned you" },
            { "csMentionAll", "所有人（@全体成员）", "Everyone (@all)" },
            { "csMentionAllName", "全体成员", "all" },
            { "csMentionNotify", "{0} 在群里@了你：{1}", "{0} mentioned you in a group: {1}" },
            { "csArchiveChk", "接收文件按「发送人/日期」归档", "Sort received files into sender/date folders" },
            { "csGroupNo", "群号：", "Group ID: " },
            { "csFileSentFmt", "[文件] {0} 已发送", "[File] {0} sent" },
            { "csPastedImg", "粘贴图片", "Pasted image" },
            { "csGroupNamePrompt", "群名称：", "Group name:" },
            { "csWeatherPrompt", "天气城市（留空则按 IP 自动定位）：", "Weather city (blank = auto by IP):" },
            { "csBroadcastPrompt", "广播内容：", "Broadcast message:" },
            { "csDragSelect", "拖拽选择截图区域 · Esc 取消", "Drag to select a region · Esc to cancel" },
            { "dmExtOn", "同意由格格极磁接管浏览器默认下载（需先安装扩展）", "Allow browser download takeover (extension)" },
            { "dmExtHint", "扩展端也需在弹窗里单独勾选同意；仅监听本机 127.0.0.1。", "The extension popup also asks for consent; localhost 127.0.0.1 only." },
            { "dmExtCode", "配对码：", "Pairing code: " },
            { "dmExtCopy", "复制配对码", "Copy code" },
            { "dmExtCopied", "配对码已复制，粘贴到浏览器扩展弹窗里即可。", "Pairing code copied. Paste it into the extension popup." },
            { "dmExtFolder", "打开扩展文件夹", "Extension folder" },
            { "dmExtGuide", "一键安装", "Install" },
            { "dmExtGuideText", "已复制扩展目录，并尝试打开浏览器扩展页（若没弹出，请手动打开 chrome://extensions 或 edge://extensions）：\n1. 打开右上角「开发者模式」\n2. 点「加载已解压的扩展程序」，在文件夹地址栏按 Ctrl+V 粘贴路径并回车：\n   {0}\n3. 卡片里已有旧版「格格极磁 · 下载接管」时，点卡片上的刷新按钮 ↻ 即可更新，无需重新添加\n4. 点工具栏扩展图标，粘贴配对码（左侧「复制配对码」），勾选同意并保存\n5. 回到本页勾选上面的「同意接管」\n\n说明：Chrome 已限制软件静默安装非商店扩展；要让用户像 DMD 一样全自动安装，需要把扩展上架 Chrome 应用商店（或 Edge 加载项商店）。", "Extension folder copied and browser extensions page opened (if not, open chrome://extensions or edge://extensions manually):\n1. Turn on Developer mode (top right)\n2. Click Load unpacked, press Ctrl+V in the folder address bar and select:\n   {0}\n3. If an older GeGe Magnet extension is already listed, click its Reload/refresh button instead of adding again\n4. Open the extension popup, paste the pairing code (use Copy code on the left), tick consent and save\n5. Tick the consent box above on this page\n\nNote: Chrome blocks silent install of non-store extensions; true one-click auto-install like DMD requires publishing the extension on the Chrome Web Store (or Edge Add-ons)." },
            { "dmExtMissing", "找不到扩展文件夹：\n{0}\n请重新安装或从发布包解压 browser-extension 目录。", "Extension folder not found:\n{0}\nReinstall or extract the browser-extension folder from the release package." },
            { "csImgSuffix", " 张", " imgs" },
            { "csFileSuffix", " 个", " files" },
            { "csViewLarge", "点击查看大图：", "Click to view: " },
            { "csImageTag", "[图片]", "[Image]" },
            { "csShellSend",    "发送到格格传书好友", "Send to GeGe Messenger friend" },
            { "csStartGroup",   "发起群聊", "Start group chat" },
            { "csQuickPhrases", "快捷短语", "Quick phrases" },
            { "pageChuanshu",  "格格传书", "GeGe Messenger" },
            { "pageDownload",  "格格极磁", "GeGe Magnet" },
            { "stOnline",       "在线", "Online" },
            { "stAway",         "离开", "Away" },
            { "stBusy",         "忙碌", "Busy" },
            { "stDnd",          "请勿打扰", "DND" },
            { "stInvisible",    "隐身", "Invisible" },
            { "stOffline",      "离线", "Offline" },
            { "stQme",          "Q我吧", "Call me" },
            { "csTools",        "传书工具", "Messenger Tools" },
            { "csScreenshot",   "截图发图", "Screenshot & Send" },
            { "csFlashFile",    "闪传文件", "Flash Send File" },
            { "csWebInbox",     "扫码传文件", "Scan to Send Files" },
            { "pageBox",        "格格宝盒", "GeGe Box" },
            { "boxAll",         "全部", "All" },
            { "boxSearch",      "搜索名称或网址", "Search name or URL" },
            { "boxOpenSite",    "打开宝盒", "Open Box" },
            { "boxAdvancedTitle", "宝盒高级选项", "Box advanced options" },
            { "boxAdvancedName", "按钮名称", "Button name" },
            { "boxAdvancedUrl", "跳转地址", "Target URL" },
            { "boxAdvancedHint", "自定义「打开宝盒」按钮的名称和跳转地址；按钮名称留空则使用默认名称，地址留空恢复默认。", "Customize the Open Box button name and URL; leave the name empty for the default label, or the URL empty for the default site." },
            { "boxAdvancedReset", "恢复默认", "Reset" },
            { "boxAdvancedBad", "请填写有效的 http:// 或 https:// 地址。", "Please enter a valid http:// or https:// URL." },
            { "boxAdvancedTip", "左键打开；右键或 Ctrl+左键可自定义按钮名称与跳转地址", "Left-click to open; right-click or Ctrl+click to customize the button name and URL" },
            { "boxIntro",       "常用在线工具与开发者站点快捷入口，也可以打开完全离线的本地工具箱。", "Quick links to online tools and developer sites, plus an offline toolbox." },
            { "boxEnable",      "启用格格宝盒（托盘显示入口）", "Enable GeGe Box (show in tray)" },
            { "boxEnableHint",  "关闭后托盘不再显示格格宝盒入口；已保存的书签与本地工具箱不受影响。", "When off, the tray entry is hidden; saved bookmarks and the offline toolbox are kept." },
            { "boxDataHint",    "书签保存在本地，本地工具箱离线可用", "Bookmarks are stored locally; the toolbox works offline" },
            { "boxCatMusic",    "音乐", "Music" },
            { "boxCatMap",      "地图", "Maps" },
            { "boxCatNews",     "新闻资讯", "News" },
            { "boxCatArt",      "艺术", "Arts" },
            { "boxCatSport",    "体育", "Sports" },
            { "boxCatParent",   "育儿", "Parenting" },
            { "boxCatMail",     "邮箱", "Mail" },
            { "musicTitle",     "音乐播放器", "Music player" },
            { "musicEnabled",   "启用格格音乐", "Enable GeGe Music" },
            { "musicNoTrack",   "未选择歌曲", "No track selected" },
            { "musicAddFiles",  "添加文件", "Add files" },
            { "musicAddFolder", "添加文件夹", "Add folder" },
            { "musicRemove",    "移除", "Remove" },
            { "musicClear",     "清空", "Clear" },
            { "musicVolume",    "音量", "Volume" },
            { "musicCannotPlay","无法播放（格式不支持或文件损坏）", "Cannot play (unsupported or damaged)" },
            { "eventTitle",     "待办提醒", "To-do reminders" },
            { "weatherTitle",   "天气", "Weather" },
            { "weatherEnabled", "启用格格天气", "Enable GeGe Weather" },
            { "eventEnabled",   "启用待办提醒", "Enable to-do reminders" },
            { "eventAdd",       "新增", "Add" },
            { "eventEdit",      "编辑", "Edit" },
            { "eventDelete",    "删除", "Delete" },
            { "eventTime",      "时间", "Time" },
            { "eventName",      "待办事项", "To-do" },
            { "eventRepeat",    "重复", "Repeat" },
            { "eventState",     "状态", "Status" },
            { "eventOn",        "启用", "On" },
            { "eventOff",       "已停用", "Off" },
            { "eventEnableChk", "启用该待办", "Enabled" },
            { "eventRepeatOnce","仅一次", "Once" },
            { "eventRepeatDaily","每天", "Daily" },
            { "eventRepeatWeekday","工作日", "Weekdays" },
            { "eventDeleteConfirm","删除这条待办？", "Delete this to-do?" },
            { "eventNeedTitle", "请填写待办事项", "Please enter a to-do" },
            { "eventDayCount",  "共 {0} 项", "{0} item(s)" },
            { "calSeal",        "记", "R" },
            { "calWeek",        "日|一|二|三|四|五|六", "S|M|T|W|T|F|S" },
            { "calMonthShort",  "月", "M" },
            { "calWeekShort",   "周", "W" },
            { "calWeekEmpty",   "本周暂无节日与提醒", "No festivals or reminders this week" },
            { "calEvents",      "节日 · 节气 · 纪念", "Festivals & dates" },
            { "calNoEvent",     "当天没有节日或纪念日", "No festival on this day" },
            { "calDetailAdvice","衣食住行", "Practical tips" },
            { "calDetailWeather","天气提示", "Weather" },
            { "calWeatherTitle", "天气预报", "Forecast" },
            { "calWeatherNoData", "暂无该日天气数据", "No forecast for this day" },
            { "calWeatherHourlyNoData", "暂无该日分时段预报", "No hourly forecast for this day" },
            { "calWeatherNow", "现在", "Now" },
            { "calWeatherUvMaxFmt", "最高 {0}", "Max {0}" },
            { "calWeatherHiLoFmt", "最高 {0} / 最低 {1}", "High {0} / Low {1}" },
            { "calHistory",     "历史上的今天", "This day in history" },
            { "calHistoryNone", "暂无收录", "No entries" },
            { "musicAdd",       "添加", "Add" },
            { "musicMenu",      "文件", "File" },
            { "musicNoLyrics",  "暂无歌词", "No lyrics" },
            { "musicFolderEmpty","该文件夹没有可播放的音频", "No playable audio in that folder" },
            { "skin_lilac",     "浅紫", "Lilac" },
            { "skin_vermilion", "朱砂红", "Cinnabar" },
            { "skin_cloud",     "云白", "Cloud" },
            { "skin_blue",      "雾蓝", "Mist" },
            { "skin_sand",      "暖沙", "Sand" },
            { "skin_night",     "深空", "Night" },
            { "eventCancel",    "取消", "Cancel" },
            { "eventMenu",      "操作", "Actions" },
            { "deskCompHint",   "关闭后托盘入口隐藏，不影响其它功能", "Turning off only hides the tray entry" },
            { "deskComponents", "桌面组件", "Desktop widgets" },
            { "widgetLook",     "组件外观", "Widget look" },
            { "widgetSkinCloud","云白", "Cloud" },
            { "widgetSkinBlue", "雾蓝", "Mist" },
            { "widgetSkinSand", "暖沙", "Sand" },
            { "widgetSkinNight","深空", "Night" },
            { "widgetPickBg",   "选择背景图", "Background image" },
            { "widgetClearBg",  "恢复默认", "Reset look" },
            { "widgetGlass",    "液态玻璃底", "Liquid glass" },
            { "widgetLookHint", "音乐播放器与待办提醒共用；选图后自动切换为自定义背景", "Shared by the music player and to-do reminders; picking an image switches to it" },
            { "boxAdd",         "添加书签", "Add bookmark" },
            { "boxDel",         "删除书签", "Delete bookmark" },
            { "boxColName",     "名称", "Name" },
            { "boxColUrl",      "网址", "URL" },
            { "boxTip",         "点击卡片打开 · 用默认浏览器访问", "Click a card to open in default browser" },
            { "boxCatTools",    "在线工具", "Online Tools" },
            { "boxCatDev",      "开发资源", "Developer Resources" },
            { "boxCatTransfer", "传输网盘", "Transfer & Storage" },
            { "boxCatImage",    "图片素材", "Image Assets" },
            { "boxCatAI",       "AI 工具", "AI Tools" },
            { "boxCatMine",     "我的书签", "My Bookmarks" },
            { "boxUrlLabel",    "网址 (https://...)", "URL (https://...)" },
            { "boxAddBad",      "请填写名称和 http(s) 开头的网址。", "Enter a name and an http(s) URL." },
            { "noteTitle",      "便签", "Notes" },
            { "notePaper",      "配色", "Color" },
            { "notePin",        "置顶", "Pin" },
            { "notePinned",     "已顶", "Pinned" },
            { "noteInk",        "字色", "Color" },
            { "noteHighlight",  "高亮", "Mark" },
            { "noteClear",      "清", "Clr" },
            { "noteBlank",      "空白便签", "Blank note" },
            { "noteAdd",        "＋ 新增便签", "＋ New note" },
            { "noteOpen",       "打开", "Open" },
            { "noteDelete",     "删除", "Delete" },
            { "noteHint",       "双击便签可在桌面打开；关闭便签窗口只是收起来，内容仍保留在这里。", "Double-click to open a note on desktop; closing it only hides it." },
            { "noteEmptyStat",  "暂无便签", "No notes" },
            { "noteCount",      "共 {0} 条便签", "{0} notes" },
            { "noteDeleteTitle", "删除便签", "Delete note" },
            { "noteEmptyList",  "还没有便签，点左上角「新增便签」写一张吧", "No notes yet. Click \"＋ New note\" at the top left to write one." },
            { "noteOpenedDesktop", "桌面已打开", "Open on desktop" },
            { "noteInHub",      "在便签中心", "Listed here" },
            { "notePaperYellow", "鹅黄", "Pale Yellow" },
            { "notePaperPink",  "樱粉", "Cherry Pink" },
            { "notePaperBlue",  "天蓝", "Sky Blue" },
            { "notePaperGreen", "薄荷", "Mint" },
            { "notePaperPurple", "藕荷", "Lilac" },
            { "notePaperGray",  "浅灰", "Light Gray" },
            { "noteInkDefault", "墨黑（默认）", "Ink Black (default)" },
            { "noteInkBlack",   "纯黑", "Pure Black" },
            { "noteInkRed",     "朱红", "Vermilion" },
            { "noteInkOrange",  "橙棕", "Orange Brown" },
            { "noteInkGreen",   "松绿", "Pine Green" },
            { "noteInkIndigo",  "靛蓝", "Indigo" },
            { "noteInkViolet",  "紫罗兰", "Violet" },
            { "noteInkWhite",   "白色", "White" },
            { "noteHlYellow",   "明黄", "Bright Yellow" },
            { "noteHlGreen",    "浅绿", "Light Green" },
            { "noteHlPink",     "粉红", "Pink" },
            { "noteHlBlue",     "天蓝", "Sky Blue" },
            { "noteHlOrange",   "杏橙", "Apricot" },
            { "noteHlPurple",   "淡紫", "Lavender" },
            { "noteHlNone",     "无高亮", "No highlight" },
            { "noteMenuAdd",    "新增便签", "New note" },
            { "noteMenuView",   "查看便签", "View notes" },
            { "noteMenuViewCount", "查看便签（{0}）", "View notes ({0})" },
            { "deskTools",      "桌面小工具", "Desktop tools" },
            { "trayFixScreens", "找回跑出屏幕的方格", "Bring off-screen grids back" },
            { "fixScreensDone", "已把跑出屏幕的方格移回可见区域", "Off-screen grids moved back on screen" },
            { "fixScreensNone", "所有方格都在屏幕内", "All grids are on screen" },
            { "shelfTitle",     "暂存架", "Shelf" },
            { "shelfMissing",   "（文件已不在）", " (missing)" },
            { "shelfOpenDir",   "打开所在位置", "Show in Explorer" },
            { "shelfRemove",    "移除", "Remove" },
            { "shelfClear",     "清空", "Clear all" },
            { "gridFilterMenu", "筛选 / 排序…", "Filter / sort…" },
            { "gridFilterClear", "清除筛选", "Clear filter" },
            { "gridFilterTag",  "筛选：", "filter: " },
            { "gridFilterTitle", "方格筛选与排序", "Grid filter and sort" },
            { "gridFilterText", "名称包含（留空显示全部）", "Name contains (empty = all)" },
            { "gridFilterSort", "排序方式", "Sort by" },
            { "gridSortDefault", "默认顺序", "Default order" },
            { "gridSortName",   "名称 A→Z", "Name A→Z" },
            { "gridSortNameDesc", "名称 Z→A", "Name Z→A" },
            { "gridSortSize",   "大小 小→大", "Size small→large" },
            { "gridSortSizeDesc", "大小 大→小", "Size large→small" },
            { "gridSortTime",   "修改时间 旧→新", "Modified old→new" },
            { "gridSortTimeDesc", "修改时间 新→旧", "Modified new→old" },
            { "gridSortType",   "类型 A→Z", "Type A→Z" },
            { "gridSortTypeDesc", "类型 Z→A", "Type Z→A" },
            { "markColor",      "颜色标签", "Color label" },
            { "markNone",       "无", "None" },
            { "markStar",       "加星标", "Add star" },
            { "markUnstar",     "取消星标", "Remove star" },
            { "mark_red",       "红", "Red" },
            { "mark_orange",    "橙", "Orange" },
            { "mark_yellow",    "黄", "Yellow" },
            { "mark_green",     "绿", "Green" },
            { "mark_blue",      "蓝", "Blue" },
            { "mark_purple",    "紫", "Purple" },
            { "clipHistTitle",  "剪贴板历史", "Clipboard history" },
            { "clipHistCopy",   "复制", "Copy" },
            { "clipHistDel",    "删除", "Delete" },
            { "clipHistClear",  "清空", "Clear" },
            { "shotTitle",      "截图", "Screenshot" },
            { "shotHint",       "拖动鼠标选择截图区域，按 Esc 取消（Ctrl+Alt+A 可再次截图）", "Drag to select an area; Esc to cancel (Ctrl+Alt+A to capture again)" },
            { "shotSaved",      "截图已保存并复制到剪贴板：{0}", "Screenshot saved and copied: {0}" },
            { "shotFail",       "截图保存失败：", "Screenshot failed: " },
            { "boxTools",       "本地工具箱", "Local toolbox" },
            { "dmFromDrag",      "来自拖放", "from drag & drop" },
            { "spaceCheck",      "空间体检：查找重复文件…", "Disk check: find duplicate files…" },
            { "spaceCheckTitle", "空间体检 · 重复文件", "Disk check · duplicate files" },
            { "spaceCheckDesc",  "扫描指定文件夹（默认桌面），找出内容完全相同的文件，按占用空间从大到小列出。", "Scan a folder (Desktop by default) for files with identical content, largest waste first." },
            { "spaceCheckPick",  "选择文件夹…", "Choose folder…" },
            { "spaceCheckScan",  "开始扫描", "Scan now" },
            { "spaceCheckStop",  "停止", "Stop" },
            { "spaceCheckDir",   "当前目录：", "Folder: " },
            { "spaceCheckBusy",  "正在扫描… 已处理 {0} 个文件，发现 {1} 组重复", "Scanning… {0} files checked, {1} duplicate group(s)" },
            { "spaceCheckDone",  "扫描完成：共 {0} 个文件，{1} 组重复，可释放约 {2}", "Done: {0} files, {1} duplicate group(s), about {2} reclaimable" },
            { "spaceCheckNone",  "没有发现重复文件", "No duplicate files found" },
            { "spaceCheckCol",   "重复组 / 文件", "Group / file" },
            { "spaceCheckCol2",  "大小", "Size" },
            { "spaceCheckOpen",  "打开所在位置", "Open location" },
            { "spaceCheckDelete","移到回收站", "Move to recycle bin" },
            { "spaceCheckDelAll","勾选副本移到回收站", "Recycle checked copies" },
            { "spaceCheckGroupFmt", "第 {0} 组 · {1} 个相同文件（已勾选的可清理副本）", "Group {0} · {1} identical files (extra copies checked)" },
            { "boxToolsDesc",   "JSON、Base64、时间戳、哈希等 12 个离线小工具，全部在本机浏览器内完成，不联网。", "12 offline tools such as JSON, Base64, timestamps and hashing; everything stays on this machine." },
            { "csExportHistory", "导出聊天记录", "Export chat history" },
            { "csExportOk",     "聊天记录已导出", "Chat history exported" },
            { "csExportFail",   "导出失败：", "Export failed: " },
            { "csSoundOff",     "关闭所有声音", "Mute all sounds" },
            { "csSoundOn",      "开启所有声音", "Enable all sounds" },
            { "csFlashOff",     "关闭头像闪动", "Disable avatar flashing" },
            { "csOnlineNotify", "用户上线提醒", "Online alerts" },
            { "csOnlineFmt",    "{0} 已上线", "{0} is online" },
            { "lockAllGrids",   "锁定所有方格", "Lock all grids" },
            { "railCollapsed",  "已收起", "Collapsed" },
            { "railExpanded",   "已展开", "Expanded" },
            { "gridHidden",     "已隐藏", "Hidden" },
            { "gridShown",      "显示中", "Shown" },
            { "dmOpenPanel",    "打开", "Open" },
            { "dmAddLink",      "添加下载链接", "Add download link" },
            { "dmResumeAll",    "全部开始", "Start all" },
            { "dmStopAll",      "全部暂停", "Pause all" },
            { "sndChime",       "清脆", "Chime" },
            { "sndDrop",        "水滴", "Drop" },
            { "sndPop",         "短促", "Pop" },
            { "csEnable",       "启用格格传书（内网通信）", "Enable GeGe Messenger (LAN messaging)" },
            { "csNickname",     "昵称", "Nickname" },
            { "csStatus",       "状态", "Status" },
            { "csSign",         "个性签名", "Signature" },
            { "csSignHint",     "最多 150 字，可换行 · {0}/150", "Up to 150 chars, multi-line · {0}/150" },
            { "csBindIp",       "绑定 IP", "Bind IP" },
            { "csAvatar",       "头像", "Avatar" },
            { "csAvatarImage",  "头像图片", "Avatar image" },
            { "csChangeAvatar", "更换头像", "Change avatar" },
            { "csResetDefault", "恢复默认", "Reset" },
            { "csAvatarHint",   "可挑选内置头像，或上传自定义图片", "Choose a built-in avatar, or upload your own" },
            { "csAutoReceive",  "自动接收文件和文件夹", "Auto-accept files and folders" },
            { "csSaveDir",      "保存目录", "Save folder" },
            { "dmBrowse",       "浏览", "Browse" },
            { "changeBtn",      "更改…", "Change…" },
            { "csNotify",       "收到消息桌面通知", "Desktop notifications for new messages" },
            { "csFilePolicyTitle", "接收文件", "Incoming files" },
            { "csFileAuto",     "免确认", "Auto-accept" },
            { "csFileConfirm",  "需确认", "Ask me" },
            { "csFileRefuse",   "拒收", "Refuse all" },
            { "csArriveTitle",  "新消息到达", "New message" },
            { "csArrivePopup",  "自动弹出", "Auto-open" },
            { "csArriveFlash",  "任务栏闪烁", "Blink taskbar" },
            { "csArriveSilent", "仅计未读", "Unread only" },
            { "csGroupSoundTitle", "群消息提示音", "Group sound" },
            { "csGsMention",    "仅@我", "Only @me" },
            { "csGsAll",        "每条都响", "Every message" },
            { "csGsOff",        "不响", "Silent" },
            { "csAutoRefresh",  "定时自动重扫在线好友", "Auto re-scan online friends" },
            { "csRefreshEvery", "重扫间隔", "Re-scan every" },
            { "csArchiveTitle", "接收文件归档", "File archiving" },
            { "csArchNone",     "不归档", "Off" },
            { "csArchSender",   "按发送者", "By sender" },
            { "csArchDate",     "按日期", "By date" },
            { "csArchBoth",     "发送者+日期", "Sender + date" },
            { "csHotkeyToggleTitle", "显示/隐藏传书主窗", "Show / hide Chuanshu" },
            { "csRoleOwner", "群主", "Owner" },
            { "csRoleAdmin", "管理员", "Admin" },
            { "csMemberMgr",  "成员管理", "Manage members" },
            { "csSetAdmin",   "设为管理员", "Set as admin" },
            { "csUnsetAdmin", "取消管理员", "Remove admin" },
            { "csKick",       "移出群聊", "Remove from group" },
            { "csKickConfirm", "确定把「{0}」移出群聊？", "Remove “{0}” from the group?" },
            { "csKickDone",   "已移出成员", "Member removed" },
            { "csKicked",     "你已被移出该群聊", "You were removed from this group" },
            { "csOwnerTransferred", "已转让群主", "Ownership transferred" },
            { "csYouAreOwner", "你已成为群主", "You are now the group owner" },
            { "csGroupMgr",   "群管理", "Group management" },
            { "csTransferOwner", "转让群主", "Transfer ownership" },
            { "csNoticeEdit", "编辑公告", "Edit notice" },
            { "csSoundChk",     "消息提示音", "Message sound" },
            { "csPreview",      "试听", "Preview" },
            { "csSoundHint",    "选择后可试听，勾选后新消息播放", "Preview a sound; plays on new messages when enabled" },
            { "csShake",        "抖一动窗口动效", "Window shake animation" },
            { "csGroupInvite",  "新建群自动邀请在线好友", "Auto-invite online friends to new groups" },
            { "csReadReceipt",  "允许好友查看消息已读状态（对所有好友和群聊生效，勾选后他们可见我是否已读）", "Let friends see my read receipts (applies to all contacts and group chats)" },
            { "csTcpPort",      "TCP 端口", "TCP port" },
            { "csUdpPort",      "UDP 端口", "UDP port" },
            { "csLocalIp",      "本机 IP", "Local IP" },
            { "csLanHint",      "仅局域网通信，不连接公网。", "LAN only; never connects to the internet." },
            { "csCompat",       "与飞秋 / 内网通 互通（IPMsg 协议，UDP 2425）", "Interop with FeiQiu / NeiWangTong (IPMsg, UDP 2425)" },
            { "csCompatRestart", "兼容开关将在重启格格坞后生效。", "Compatibility setting applies after restarting GeGeWu." },
            { "csCompatAdvanced", "兼容与高级设置…", "Compatibility & advanced…" },
            { "csCompatHint",   "个人资料 / 网络 / 显示 / 个性 / 网段好友 IP", "Profile / network / display / personalization / subnet peer IPs" },
            { "csChatSkin",     "聊天皮肤", "Chat skin" },
            { "csEmotePack",    "表情包", "Sticker pack" },
            { "csDisplayHint",  "皮肤切换后立即应用到格格传书窗口（经典 / 五行 / 纯色），表情包用于聊天输入栏。", "Skin applies instantly to chat windows (classic / five elements / solid); stickers appear in the input bar." },
            { "csSubnet",       "网段限制", "Subnet restriction" },
            { "csSubnetHint",   "例如 192.168.1.*，留空表示不限网段。", "e.g. 192.168.1.*; leave blank for no restriction." },
            { "csSubnetBad",    "网段格式不正确，例如 192.168.1.* 或 10.0.*.*，多个用分号分隔。", "Invalid subnet. Use 192.168.1.* or 10.0.*.*; separate multiple with semicolons." },
            { "csIpBad",        "绑定 IP 格式不正确，请使用 192.168.1.1 这样的四段格式。", "Invalid bind IP. Use a four-part address like 192.168.1.1." },
            { "csMyGroups",     "我的群聊", "My groups" },
            { "csLeaveGroup",   "退出群", "Leave group" },
            { "csDismissGroup", "解散群", "Dismiss group" },
            { "csBlocked",      "屏蔽名单", "Blocked list" },
            { "csBlockedEmpty", "（暂无屏蔽对象）", "(No blocked contacts)" },
            { "csUnblock",      "解除屏蔽", "Unblock" },
            { "dmEnable",       "启用格格极磁（分片下载 / 断点续传 / 队列）", "Enable GeGe Magnet (multi-part / resume / queue)" },
            { "dmOpenPanelBtn", "打开面板", "Open panel" },
            { "dmSaveDir",      "默认保存目录（按文件类型自动分文件夹）", "Default save folder (auto-sorted by file type)" },
            { "dmConn",         "每任务分片连接数", "Connections" },
            { "dmMaxTasks",     "同时下载任务数", "Concurrent" },
            { "dmLimit",        "全局限速 KB/s（0 = 不限）", "Speed limit KB/s (0=\u221e)" },
            { "dmUpnpChk",      "自动 UPnP 端口映射（路由器支持时 BT 更易连上节点）", "Auto UPnP port mapping for BT (when router supports it)" },
            { "dmBtPort",       "BT 监听端口", "BT listen port" },
            { "dmScheduleChk",  "启用计划任务（仅在设定时段内下载）", "Enable schedule (download only in set hours)" },
            { "dmTimeHint",     "开始 / 结束时间 HH:mm", "Start / End time HH:mm" },
            { "dmApply",        "应用设置", "Apply settings" },
            { "dmSaved",        "格格极磁设置已保存。", "GeGe Magnet settings saved." },
            { "dmTagline",      "分片下载 · 断点续传 · 队列与计划任务", "Multi-part download · Resume · Queue & schedule" },
            { "dmCatDocs",      "文档", "Docs" },
            { "dmCatArchive",   "压缩", "Archives" },
            { "dmCatMusic",     "音乐", "Music" },
            { "dmCatVideo",     "视频", "Video" },
            { "dmCatProgram",   "程序", "Programs" },
            { "dmCatOther",     "其它", "Other" },
            { "dmStatusRunning", "下载中", "Downloading" },
            { "dmStatusQueued",  "队列中", "Queued" },
            { "dmStatusPaused",  "已暂停", "Paused" },
            { "dmStatusDone",    "已完成", "Completed" },
            { "dmStatusError",   "出错", "Error" },
            { "dmNetFail",      "网络连接失败，未获取到下载内容，请检查网络或稍后重试", "Network error: no data received. Check your connection and try again." },
            { "dmSchedulePrefix", "计划任务：", "Schedule: " },
            { "dmScheduleOff",  "计划任务：关闭", "Schedule: Off" },
            { "dmRunning",      "（运行中）", " (running)" },
            { "dmWaiting",      "（等待中）", " (waiting)" },
            { "dmTreeTitle",    "任务视图", "Task view" },
            { "dmTreeType",     "按文件类型", "By file type" },
            { "dmTreeAll",      "所有下载", "All downloads" },
            { "dmTreeIncomplete", "未完成", "Incomplete" },
            { "dmTreeCompleted",  "已完成", "Completed" },
            { "dmTreeQueue",      "队列", "Queue" },
            { "dmHeadName",      "文件名", "Name" },
            { "dmHeadSize",      "大小", "Size" },
            { "dmHeadProgress",  "进度", "Progress" },
            { "dmHeadStatus",    "状态 / 速度", "Status / Speed" },
            { "dmHeadAvgTime",   "均速 / 用时", "Avg / Time" },
            { "dmHeadEta",       "剩余", "Remaining" },
            { "dmHeadAdded",     "添加时间", "Added" },
            { "dmEmpty",         "这里还没有任务，点「添加链接」开始下载", "No tasks yet. Click \"Add link\" to start a download" },
            { "dmLibLocal",      "本地", "Local" },
            { "dmSec",           " 秒", " s" },
            { "dmMin",           " 分", " min" },
            { "dmHour",          " 时 ", " h " },
            { "dmShortSec",      "秒", "s" },
            { "dmShortMin",      "分", "m" },
            { "dmShortHour",     "时", "h" },
            { "dmMenuResume",    "开始 / 继续", "Start / Resume" },
            { "dmMenuPause",     "暂停", "Pause" },
            { "dmMenuOpenFolder", "打开所在文件夹", "Open containing folder" },
            { "dmMenuCopyLink",  "复制链接", "Copy link" },
            { "dmMenuRemove",    "删除任务", "Remove task" },
            { "dmToolAdd",       "+ 添加链接", "+ Add link" },
            { "dmToolStart",     "开始", "Start" },
            { "dmToolPause",     "暂停", "Pause" },
            { "dmCancel",        "取消", "Cancel" },
            { "csTabGroups", "群聊", "Groups" },
            { "csTabFriends", "好友", "Friends" },
            { "csSearchGroup", "搜索群聊", "Search groups" },
            { "csSearch", "搜索好友", "Search friends" },
            { "csSearchAll", "搜索好友或群聊", "Search friends or groups" },
            { "csSearchNone", "没有匹配的好友或群", "No matching friends or groups" },
            { "csSkinTip", "换肤", "Change skin" },
            { "csSignEmpty", "编辑个性签名", "Edit signature" },
            { "csSignTip", "点击编辑个性签名", "Click to edit signature" },
            { "csExit", "退出传书", "Exit Messenger" },
            { "csNewGroup", "新建群聊", "New group chat" },
            { "csBroadcast", "广播消息", "Broadcast message" },
            { "csFriendMgr", "好友管理器", "Friend Manager" },
            { "csProfile", "个人信息", "Profile" },
            { "csAutoLoc", "自动定位", "Auto locate" },
            { "csWeatherCity", "天气城市：", "Weather city: " },
            { "csSkinMore", "更多皮肤设置…", "More skin settings…" },
            { "csSkinHint", "点击配色即时应用", "Click a palette to apply instantly" },
            { "csSkinTitle", "换肤", "Skin" },
            { "dmToolRemove",    "删除", "Remove" },
            { "dmToolClear",     "清除已完成", "Clear done" },
            { "dmToolClearAll",  "清空任务", "Clear tasks" },
            { "dmToolClearFiles", "清空文件", "Clear files" },
            { "dmClearTasksEmpty", "当前没有任务。", "There are no tasks." },
            { "dmClearTasksConfirm", "清空全部 {0} 个任务？\n\n任务列表将被清空，已下载的文件会保留；正在下载的任务会先停止。", "Clear all {0} task(s)?\n\nThe task list will be cleared; downloaded files are kept. Active downloads will be stopped first." },
            { "dmClearFilesConfirm", "清空已下载的文件？\n\n将永久删除 {0} 个任务对应的已下载文件和文件夹，删除后无法恢复；任务列表会保留。", "Clear downloaded files?\n\nThis will permanently delete the downloaded files and folders for {0} task(s). The task list will be kept." },
            { "dmClearFilesSkipRunning", "另有 {0} 个正在下载的任务会自动跳过。", "{0} active download(s) will be skipped." },
            { "dmClearFilesOnlyRunning", "正在下载的任务暂不清理，请先暂停或等待下载完成后再试。", "Active downloads are skipped; pause or finish them first." },
            { "dmNoDownloadedFiles", "当前没有可清理的已下载文件。", "There are no downloaded files to clear." },
            { "dmClearFilesFailed", "有 {0} 个任务对应的文件/文件夹删除失败：{1}\n请关闭占用它们的程序后重试。", "Failed to delete downloaded files/folders for {0} task(s): {1}\nClose any program using them and try again." },
            { "dmRemoveMultiConfirm", "删除选中的 {0} 个任务？\n（已下载的文件会保留）", "Remove the {0} selected task(s)?\n(Downloaded files are kept.)" },
            { "dmRemoveMultiChoice", "删除选中的 {0} 个任务？\n\n是：删除任务和已下载的文件\n否：仅移除任务，保留已下载文件\n取消：不操作", "Remove the {0} selected task(s)?\n\nYes: remove tasks and delete downloaded files\nNo: remove tasks only and keep downloaded files\nCancel: do nothing" },
            { "dmDeleteFailedMulti", "有 {0} 个任务删除失败：{1}", "Failed to remove {0} task(s): {1}" },
            { "dmSelectedFmt",   " · 已选 {0} 项", " · {0} selected" },
            { "dmToolQueue",     "队列", "Queue" },
            { "dmToolSchedule",  "计划任务", "Schedule" },
            { "dmToolSettings",  "设置", "Settings" },
            { "dmRemoveConfirm", "删除任务「{0}」？\n（已下载的文件会保留）", "Remove task \"{0}\"?\n(Downloaded files are kept.)" },
            { "dmRemoveChoice", "删除任务「{0}」？\n\n是：删除任务和已下载的{1}\n否：仅移除任务，保留已下载{1}\n取消：不操作", "Remove task \"{0}\"?\n\nYes: remove task and delete the downloaded {1}\nNo: remove task only and keep the downloaded {1}\nCancel: do nothing" },
            { "dmDeleteFailed", "已下载的文件/文件夹删除失败：{0}\n任务已保留，请关闭占用它的程序后重试。", "Failed to delete the downloaded file/folder: {0}\nThe task was kept; close any program using it and try again." },
            { "dmKindFile",     "文件", "file" },
            { "dmKindFolder",   "文件夹", "folder" },
            { "dmUrlSchemeBad",  "只支持 http / https / ftp 链接、magnet 磁力与 ed2k 电驴链接：\n{0}", "Only http / https / ftp links, magnet URIs and ed2k links are supported:\n{0}" },
            { "dmAddTitle",      "添加下载链接", "Add download link" },
            { "dmAddUrlLabel",   "下载链接（一行一个，可批量）", "Download links (one per line)" },
            { "dmAddSaveAs",     "保存为（留空自动按链接推断）", "Save as (blank = infer from link)" },
            { "dmAdd",           "添加", "Add" },
            { "dmAddEmpty",      "请填写下载链接。", "Please enter a download link." },
            { "dmSettingsTitle", "下载设置", "Download settings" },
            { "dmFieldConn",     "每个任务的分片连接数（1 - 16）", "Connections per task (1 - 16)" },
            { "dmFieldTasks",    "同时下载的任务数（1 - 8）", "Concurrent tasks (1 - 8)" },
            { "dmFieldLimit",    "全局限速 KB/s（0 = 不限速）", "Global speed limit KB/s (0 = unlimited)" },
            { "dmRangeHint",     "下载中断后可从已下载的部分继续，无需重新开始。", "Downloads resume from where they stopped after a pause or interruption." },
            { "dmSaveBtn",       "保存", "Save" },
            { "dmScheduleTitle", "计划任务", "Schedule" },
            { "dmScheduleEnable", "启用计划任务（只在设定时段内下载）", "Enable schedule (download only in set hours)" },
            { "dmSchedStart",    "开始时间 (HH:mm)", "Start time (HH:mm)" },
            { "dmSchedEnd",      "结束时间 (HH:mm)", "End time (HH:mm)" },
            { "dmSchedHint",     "窗口开始时自动恢复队列，窗口结束时暂停进行中的任务。", "Queue resumes at window start and pauses at window end." },
            { "dmTimeBad",       "时间格式请用 02:00 这样的 HH:mm。", "Use HH:mm time format, e.g. 02:00." },
            { "dmStatusFmt",     "共 {0} 个任务 · 下载中 {1} · 已完成 {2}", "{0} tasks · Downloading {1} · Completed {2}" },
            { "dmSpeedFmt",      " · 总速度 {0}/s", " · Total speed {0}/s" },
            { "dmQueueFmt",      " · 队列{0}", " · Queue {0}" },
            { "dmQueueOn",       "开", "On" },
            { "dmQueueOff",      "关", "Off" },
            { "dmLimitFmt",      " · 限速 {0} KB/s", " · Limit {0} KB/s" },
            { "dmNoTask",        "当前没有下载任务", "No active downloads" },
            { "dmDoneMenu",      "下载完成后", "When finished" },
            { "dmDoneKeepAwake", "下载时阻止系统睡眠", "Prevent sleep while downloading" },
            { "dmQrTitle",       "手机扫码投任务", "Add task by phone QR" },
            { "close",           "关闭", "Close" },
            { "dmQrHint",        "手机与电脑连接同一 Wi-Fi，扫码后在网页里粘贴磁力、ed2k 或下载链接即可添加到格格极磁。", "Connect your phone to the same Wi-Fi, scan the code and paste a magnet, ed2k or download link." },
            { "dmQrOpenFail",    "无法启动手机投任务服务（端口被占用）", "Cannot start phone task service (port in use)" },
            { "dmQrCountFmt",    "已通过手机添加 {0} 个任务", "{0} task(s) added from phone" },
            { "dmQrPageHint",    "粘贴磁力链接、ed2k 电驴链接、HTTP/HTTPS 或 FTP 下载地址，提交后任务会直接出现在电脑端的格格极磁里。", "Paste a magnet, ed2k, HTTP/HTTPS or FTP link; it will be added to GeGe Magnet on your PC." },
            { "dmQrSubmit",      "添加到格格极磁", "Add to GeGe Magnet" },
            { "dmQrEmpty",       "请先粘贴下载链接", "Please paste a link first" },
            { "dmQrOkPrefix",    "已添加：", "Added: " },
            { "dmQrBad",         "链接格式不正确", "Invalid link" },
            { "dmQrNetErr",      "提交失败，请确认与电脑在同一网络", "Submit failed; check that you are on the same network" },
            { "dmFromPhone",     "来自手机投任务", "from phone" },
            { "dmRetryFailed",   "重试失败任务", "Retry failed tasks" },
            { "dmMenuPickFiles", "选择种子内文件…", "Choose files in torrent…" },
            { "dmMenuSendCs",    "发送给传书好友…", "Send to Messenger friend…" },
            { "dmPickFilesTitle", "选择要下载的文件", "Choose files to download" },
            { "dmPickFilesHint", "取消勾选的文件不会被下载；已下载的分片会保留。", "Unchecked files will be skipped; finished pieces are kept." },
            { "dmPickFilesOnlyTorrent", "只有 .torrent 种子任务支持选择文件；磁力任务需要先获取到种子元数据。", "File selection is available for .torrent tasks only." },
            { "dmPickFilesNoMeta", "读取种子元数据失败，无法选择文件。", "Failed to read torrent metadata." },
            { "dmPickFilesAll",  "全选", "Select all" },
            { "dmPickFilesNone", "全不选", "Select none" },
            { "dmPickFilesEmpty","请至少勾选一个文件。", "Please select at least one file." },
            { "dmSendCsNotDone", "只有已完成的下载才能发送。", "Only finished downloads can be sent." },
            { "dmDoneNotify",    "弹出完成提示", "Show completion notification" },
            { "dmDoneOpen",      "完成后打开文件", "Open the file when finished" },
            { "dmDoneSha",       "生成 SHA256 校验文件", "Write SHA256 checksum file" },
            { "dmDonePower",     "全部完成后关机", "Shut down when all finish" },
            { "dmDoneAutoSend",  "自动传给传书好友…", "Auto-send to a Messenger friend…" },
            { "dmDoneAutoSendOff", "关闭自动发送", "Disable auto-send" },
            { "dmDoneAutoSendOnFmt", "自动发给：{0}（点击更改）", "Auto-send to: {0} (click to change)" },
            { "dmAddFromClip",   "从剪贴板添加下载链接", "Add download link from clipboard" },
            { "dmClipNone",      "剪贴板里没有可下载的链接", "No downloadable link in clipboard" },
            { "dmFromClipboard", "来自剪贴板", "from clipboard" },
            { "dmQueuedFmt",     "已添加到格格极磁：{0}", "Added to GeGe Magnet: {0}" },
            { "dmAddFail",       "添加下载任务失败", "Failed to add the download task" },
            { "dmDoneBalloonFmt","下载完成：{0}", "Download finished: {0}" },
            { "dmPowerOffTip",   "全部下载已完成，将在 60 秒后关机（shutdown /a 可取消）", "All downloads finished. Shutting down in 60 seconds (run shutdown /a to cancel)." },
            { "csSendToFriend",  "传给传书好友", "Send to Messenger friend" },
            { "csSendToDm",      "用格格极磁下载", "Download with GeGe Magnet" },
            { "csFromChuanshu",  "来自格格传书", "from GeGe Messenger" },
            // ===== 借鉴轻语桌面：外观 / 配置 / 特色增强 =====
            { "checkUpdate",     "检查更新", "Check for updates" },
            { "autoUpdate",      "自动更新", "Auto-update" },
            { "gameDnd",         "游戏 / 全屏时免打扰", "Do not disturb in games / full screen" },
            { "gameDndHint",     "全屏游戏时暂停气泡、提示音与待办提醒，灵动岛和壁纸挂件自动隐藏；退出后恢复。", "Pauses balloons, sounds, and reminders during full-screen games (the island and widget stay hidden); resumes after you exit." },
            { "aboutUpdateTitle", "软件更新", "Software update" },
            { "aboutUpdateHintFmt", "当前版本 v{0} · 默认检查 Gitee 发行版", "Current v{0} · checks Gitee releases by default" },
            { "aboutUpdateHintBetaFmt", "当前版本 v{0} · Gitee 发行版 · Beta 每天凌晨 3:00 自动更新", "Current v{0} · Gitee releases · Beta auto-updates daily at 3:00 AM" },
            { "updateChecking",  "正在检查…", "Checking…" },
            { "updateDownloading", "正在下载更新…", "Downloading update…" },
            { "updateDownloadingPct", "正在下载 {0}%…", "Downloading {0}%…" },
            { "updateApplying",  "正在安装更新…", "Installing update…" },
            { "updateBusy",      "正在检查或安装更新，请稍候。", "An update check or install is already in progress." },
            { "updateNoSrc",     "未配置更新源。可在偏好设置里填写版本地址。", "No update source configured. Set a version URL in preferences." },
            { "updateNoAsset",   "发行版中未找到安装包附件", "No installer asset found in this release" },
            { "updateBadResponse", "更新源返回的内容无法识别", "The update source returned an unrecognized response" },
            { "updateBadPackage", "下载的更新包无效", "The downloaded update package is invalid" },
            { "updateLatest",    "已是最新版本", "You are up to date" },
            { "updateFail",      "检查更新失败：{0}", "Update check failed: {0}" },
            { "updateInstallFail", "更新失败：{0}", "Update failed: {0}" },
            { "rememberPos",     "记住窗口位置与大小", "Remember window position & size" },
            { "appearanceEx",    "外观细节", "Appearance details" },
            { "cardRadius",      "卡片圆角", "Card corner radius" },
            { "cardShadow",      "卡片阴影", "Card shadow" },
            { "showClock",       "时间 / 农历组件", "Time / lunar component" },
            { "showWeather",     "天气组件", "Weather component" },
            { "selfHeal",        "窗口自愈", "Window self-heal" },
            { "selfHealTip",     "窗口异常关闭后会自动恢复", "Windows are restored automatically if they close unexpectedly" },
            { "hotkeyCustom",    "快捷键", "Hotkeys" },
            { "hotkeyNew",       "新建方格", "New grid" },
            { "hotkeySearch",    "格格搜索", "Search" },
            { "hotkeyTip",       "格式：Ctrl+Alt+N。改后需重启托盘生效。", "Format: Ctrl+Alt+N. Restart tray to apply." },
            { "layoutPreset",    "布局预设", "Layout preset" },
            { "layoutTidy",      "整齐排列", "Tidy arrangement" },
            { "layoutCompact",   "紧凑排列", "Compact arrangement" },
            { "layoutRight",     "靠右排列", "Align right" },
            { "layoutRightAuto", "启动时靠右排列", "Align right on startup" },
            { "deskIconAlign",   "桌面图标自动对齐", "Auto-align desktop icons" },
            { "deskIconAlignNow", "立即对齐桌面图标", "Align desktop icons now" },
            { "deskIconRestore",  "恢复桌面图标位置", "Restore desktop icon positions" },
            { "deskIconAligned",  "桌面图标已对齐", "Desktop icons aligned" },
            { "deskIconRestored", "桌面图标位置已恢复", "Desktop icon positions restored" },
            { "tidyAllGrids",    "一键收纳全部（靠右整齐）", "Tidy all grids (align right)" },
            { "tidyAfterNew",    "已新增方格，是否一键收纳整齐（靠右排列）？", "Grid added. Tidy all grids to the right now?" },
            { "layoutExport",    "导出布局…", "Export layout…" },
            { "layoutImport",    "导入布局…", "Import layout…" },
            { "layoutExportOk",  "布局已导出", "Layout exported" },
            { "layoutImportOk",  "布局已导入并应用", "Layout imported" },
            { "layoutImportBad", "所选文件不是有效的布局配置", "Invalid layout file" },
            { "layoutKeep",      "保持当前", "Keep current" },
            { "rulesEngine",     "条件联动", "Conditional rules" },
            { "rulesTip",        "格式：条件=值>动作;…  例：unread>3>闪动  多条件用分号隔开", "Format: condition=value>action;…  e.g. unread>3>flash" },
            { "rulesSaved",      "规则已保存", "Rules saved" },
            { "updateSource",    "更新源（默认 Gitee 发行版 API）", "Update source (default: Gitee releases API)" },
            { "preview",        "预览", "Preview" },
            { "previewTitle",   "预览", "Preview" },
            { "previewHint",    "← → 切换文件 · Esc 关闭", "← → switch file · Esc close" },
            { "previewNoFile",  "文件已不存在", "File no longer exists" },
            { "previewOpen",    "用默认程序打开", "Open with default app" },
            { "undoLast",       "撤销上一步", "Undo last step" },
            { "undoDone",       "已撤销上一步操作", "Undone the last operation" },
            { "undoEmpty",      "没有可撤销的操作", "Nothing to undo" },
            { "firstRunTitle",   "欢迎使用格格坞", "Welcome to GeGeWu" },
            { "firstRunBody",    "桌面方格整理、格格传书内网通信、文件极磁与便签都已就绪。右键托盘可随时打开功能。", "Desktop grids, LAN chat, file transfer and notes are ready. Right-click the tray anytime." },
        };

        public static string T(string key)
        {
            // 列顺序：0=键名，1=简体中文，2=English
            int col = AppData.Lang == "en" ? 2 : 1;
            for (int i = 0; i < Rows.GetLength(0); i++)
                if (Rows[i, 0] == key) return Rows[i, col];
            return key;
        }

        public static string F(string key, params object[] args)
        {
            return string.Format(T(key), args);
        }
    }

    // ---------------------------------------------------------------- 内存整理
    static class Mem
    {
        public static bool Opaque;   // 调试：关闭半透明
        public static string ParentMode = "none"; // none（顶层贴底，默认）/ worker / progman

        [DllImport("psapi.dll")]
        static extern bool EmptyWorkingSet(IntPtr hProcess);

        public static void Trim()
        {
            try
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
                EmptyWorkingSet(Process.GetCurrentProcess().Handle);
            }
            catch { }
        }

    }

    // ---------------------------------------------------------------- 搜索
    internal class BarRow : Panel
    {
        public void FireClick() { OnClick(EventArgs.Empty); }
    }

    // ---------------------------------------------------------------- 撤销栈
    // 记录可逆的“移动”操作（文件/文件夹从一个路径移到另一个路径），供 Ctrl+Z 还原。
    // 只保存路径字符串，最多 24 条，内存可忽略；复制兜底、Shell 拖出到桌面等不可控操作不记录。
    static class FileUndo
    {
        class Op { public string From, To; public bool IsDir; }
        public static string UniqueFile(string p)
        {
            if (!File.Exists(p)) return p;
            string d = Path.GetDirectoryName(p), n = Path.GetFileNameWithoutExtension(p), e = Path.GetExtension(p);
            for (int i = 2; i < 999; i++)
            {
                string c = Path.Combine(d, n + " (" + i + ")" + e);
                if (!File.Exists(c)) return c;
            }
            return p;
        }

        public static string UniqueDir(string p)
        {
            if (!Directory.Exists(p)) return p;
            string d = Path.GetDirectoryName(p), n = Path.GetFileName(p);
            for (int i = 2; i < 999; i++)
            {
                string c = Path.Combine(d, n + " (" + i + ")");
                if (!Directory.Exists(c)) return c;
            }
            return p;
        }

        static readonly List<Op> stack = new List<Op>();
        static readonly object sync = new object();
        const int Max = 24;

        public static void RecordMove(string from, string to, bool isDir)
        {
            if (string.IsNullOrEmpty(from) || string.IsNullOrEmpty(to)) return;
            if (string.Equals(from, to, StringComparison.OrdinalIgnoreCase)) return;
            lock (sync)
            {
                stack.Add(new Op { From = from, To = to, IsDir = isDir });
                if (stack.Count > Max) stack.RemoveAt(0);
            }
        }

        public static bool CanUndo { get { lock (sync) return stack.Count > 0; } }

        public static void Clear() { lock (sync) stack.Clear(); }

        public static bool UndoLast()
        {
            Op op = null;
            lock (sync)
            {
                if (stack.Count == 0) return false;
                op = stack[stack.Count - 1];
                stack.RemoveAt(stack.Count - 1);
            }
            try
            {
                if (op.IsDir)
                {
                    if (!Directory.Exists(op.To)) return UndoLast();
                    string parent = Path.GetDirectoryName(op.From);
                    if (!string.IsNullOrEmpty(parent) && !Directory.Exists(parent)) Directory.CreateDirectory(parent);
                    string dst = Directory.Exists(op.From) ? FileUndo.UniqueDir(op.From) : op.From;
                    Directory.Move(op.To, dst);
                }
                else
                {
                    if (!File.Exists(op.To)) return UndoLast();
                    string parent = Path.GetDirectoryName(op.From);
                    if (!string.IsNullOrEmpty(parent) && !Directory.Exists(parent)) Directory.CreateDirectory(parent);
                    string dst = File.Exists(op.From) ? FileUndo.UniqueFile(op.From) : op.From;
                    File.Move(op.To, dst);
                }
                return true;
            }
            catch (Exception ex)
            {
                AppData.Log("撤销失败：" + op.To + " -> " + op.From + " " + ex.Message);
                return false;
            }
        }
    }

    // ---------------------------------------------------------------- 空格快速预览
    // 轻量预览窗：图片按比例缩放显示，文本类读取前 200KB，其余显示图标与文件信息。
    // 不启动外部进程、不常驻，关闭即释放位图。
    class PreviewForm : Form
    {
        List<string> paths = new List<string>();
        int idx;
        Panel content;
        Label nameLab, infoLab, hintLab;
        Button openBtn;
        Bitmap curImage;
        static PreviewForm active;

        static readonly string[] TextExt = new string[] {
            ".txt",".md",".log",".ini",".cfg",".conf",".json",".xml",".csv",".tsv",".yml",".yaml",".toml",
            ".cs",".js",".ts",".jsx",".tsx",".html",".htm",".css",".scss",".less",".py",".java",".c",".cpp",".h",".hpp",
            ".go",".rs",".php",".rb",".sql",".bat",".cmd",".ps1",".sh",".reg",".url",".properties",".srt",".ass"
        };

        public static void Show(string path) { Show(path, null, 0); }

        public static void Show(string path, List<string> siblings, int index)
        {
            try
            {
                if (string.IsNullOrEmpty(path)) return;
                List<string> list = new List<string>();
                if (siblings != null && siblings.Count > 0) list.AddRange(siblings);
                else list.Add(path);
                int i = list.FindIndex(delegate(string p) { return string.Equals(p, path, StringComparison.OrdinalIgnoreCase); });
                if (i < 0) { list.Insert(0, path); i = 0; }
                if (active != null && !active.IsDisposed) { try { active.Close(); } catch { } }
                PreviewForm f = new PreviewForm(list, i);
                active = f;
                f.Show();
                f.Activate();
            }
            catch (Exception ex) { AppData.Log("预览失败：" + ex.Message); }
        }

        public PreviewForm(List<string> list, int start)
        {
            paths = list; idx = start;
            AutoScaleMode = AutoScaleMode.None;
            Icon = Ui.AppIcon();
            Text = I18n.T("previewTitle");
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.Sizable;
            ShowInTaskbar = false;
            TopMost = true;
            MinimizeBox = false;
            MaximizeBox = true;
            ClientSize = new Size(Dpi.S(860), Dpi.S(640));
            MinimumSize = new Size(Dpi.S(480), Dpi.S(360));
            BackColor = Theme.WindowBg;
            Ui.ApplyDialogStyle(this);
            ForeColor = Theme.Text;
            Font = new Font("Microsoft YaHei", 9f);
            KeyPreview = true;

            nameLab = new Label();
            nameLab.AutoEllipsis = true;
            nameLab.Font = new Font("Microsoft YaHei", 10.5f, FontStyle.Bold);
            nameLab.ForeColor = Theme.Text;
            nameLab.SetBounds(Dpi.S(14), Dpi.S(10), ClientSize.Width - Dpi.S(150), Dpi.S(24));
            nameLab.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

            infoLab = new Label();
            infoLab.AutoEllipsis = true;
            infoLab.ForeColor = Theme.Hint;
            infoLab.SetBounds(Dpi.S(14), Dpi.S(34), ClientSize.Width - Dpi.S(150), Dpi.S(20));
            infoLab.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

            openBtn = Ui.ModernButton(I18n.T("previewOpen"), false);
            openBtn.SetBounds(ClientSize.Width - Dpi.S(134), Dpi.S(12), Dpi.S(120), Dpi.S(30));
            openBtn.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            openBtn.Click += delegate { OpenCurrent(); };

            content = new Panel();
            content.BackColor = Theme.FieldBg;
            content.SetBounds(Dpi.S(12), Dpi.S(62), ClientSize.Width - Dpi.S(24), ClientSize.Height - Dpi.S(100));
            content.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;

            hintLab = new Label();
            hintLab.Text = I18n.T("previewHint");
            hintLab.ForeColor = Theme.Hint;
            hintLab.TextAlign = ContentAlignment.MiddleCenter;
            hintLab.SetBounds(Dpi.S(12), ClientSize.Height - Dpi.S(32), ClientSize.Width - Dpi.S(24), Dpi.S(22));
            hintLab.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;

            Controls.Add(nameLab); Controls.Add(infoLab); Controls.Add(openBtn);
            Controls.Add(content); Controls.Add(hintLab);

            KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Escape) { Close(); return; }
                if (e.KeyCode == Keys.Left && paths.Count > 1) { SwitchItem(-1); e.Handled = true; }
                else if (e.KeyCode == Keys.Right && paths.Count > 1) { SwitchItem(1); e.Handled = true; }
            };
            FormClosed += delegate
            {
                DisposeContent();
                if (active == this) active = null;
            };
            LoadItem();
        }

        void SwitchItem(int d)
        {
            if (paths.Count == 0) return;
            idx = (idx + d + paths.Count) % paths.Count;
            LoadItem();
        }

        void OpenCurrent()
        {
            if (idx < 0 || idx >= paths.Count) return;
            try { Process.Start(paths[idx]); } catch (Exception ex) { MsgBox.Show(I18n.T("cannotOpen") + ex.Message); }
        }

        void DisposeContent()
        {
            content.Controls.Clear();
            if (curImage != null) { try { curImage.Dispose(); } catch { } curImage = null; }
        }

        void LoadItem()
        {
            DisposeContent();
            if (idx < 0 || idx >= paths.Count) return;
            string path = paths[idx];
            string name = Path.GetFileName(path);
            nameLab.Text = name;
            Text = I18n.T("previewTitle") + " - " + name;

            if (!File.Exists(path) && !Directory.Exists(path))
            {
                infoLab.Text = "";
                Label miss = new Label();
                miss.Text = I18n.T("previewNoFile");
                miss.Dock = DockStyle.Fill;
                miss.TextAlign = ContentAlignment.MiddleCenter;
                miss.ForeColor = Theme.Hint;
                content.Controls.Add(miss);
                return;
            }

            if (Directory.Exists(path))
            {
                infoLab.Text = "";
                ShowFallback(path, true);
                return;
            }

            FileInfo fi = new FileInfo(path);
            infoLab.Text = FormatSize(fi.Length) + "  ·  " + fi.LastWriteTime.ToString("yyyy-MM-dd HH:mm:ss");
            string ext = fi.Extension.ToLowerInvariant();

            if (IsImageExt(ext))
            {
                try
                {
                    using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    using (Image src = Image.FromStream(fs))
                    {
                        curImage = new Bitmap(src);
                    }
                    PictureBox pb = new PictureBox();
                    pb.Dock = DockStyle.Fill;
                    pb.BackColor = Theme.FieldBg;
                    pb.SizeMode = PictureBoxSizeMode.Zoom;
                    pb.Image = curImage;
                    content.Controls.Add(pb);
                    return;
                }
                catch
                {
                    // 解码失败（损坏/不支持的格式）退回图标 + 信息
                }
            }

            if (IsTextExt(ext) && fi.Length <= 1024 * 1024)
            {
                TextBox tb = new TextBox();
                tb.Multiline = true;
                tb.ReadOnly = true;
                tb.ScrollBars = ScrollBars.None;
                tb.WordWrap = true;
                tb.BorderStyle = BorderStyle.None;
                tb.BackColor = Theme.FieldBg;
                tb.ForeColor = Theme.Text;
                tb.Font = new Font("Consolas", 9.5f);
                tb.Dock = DockStyle.Fill;
                try
                {
                    int take = (int)Math.Min(fi.Length, 200 * 1024);
                    using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    {
                        byte[] buf = new byte[take];
                        int n = fs.Read(buf, 0, take);
                        string txt = Encoding.UTF8.GetString(buf, 0, n);
                        if (txt.Length > 0 && txt[0] == '\uFEFF') txt = txt.Substring(1);
                        tb.Text = txt.Replace("\r\n", "\n").Replace("\n", "\r\n");
                        tb.Select(0, 0);
                    }
                }
                catch (Exception ex) { tb.Text = ex.Message; }
                content.Controls.Add(tb);
                ThinTextScroll.Attach(tb);
                return;
            }

            ShowFallback(path, false);
        }

        void ShowFallback(string path, bool isDir)
        {
            Panel wrap = new Panel();
            wrap.Dock = DockStyle.Fill;
            wrap.BackColor = Theme.FieldBg;
            PictureBox pb = new PictureBox();
            pb.SizeMode = PictureBoxSizeMode.CenterImage;
            pb.BackColor = Theme.FieldBg;
            try
            {
                Icon ic = Icon.ExtractAssociatedIcon(path);
                if (ic != null)
                {
                    Bitmap bmp = new Bitmap(Dpi.S(72), Dpi.S(72));
                    using (Graphics g = Graphics.FromImage(bmp))
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.DrawIcon(ic, new Rectangle(0, 0, bmp.Width, bmp.Height));
                    }
                    pb.Image = bmp;
                    ic.Dispose();
                }
            }
            catch { }
            pb.SetBounds(Dpi.S(24), Dpi.S(24), Dpi.S(72), Dpi.S(72));
            Label tip = new Label();
            tip.AutoSize = false;
            tip.ForeColor = Theme.Hint;
            tip.Text = isDir ? (AppData.Lang == "en" ? "Folder" : "文件夹") : (Path.GetExtension(path).ToUpperInvariant() + (AppData.Lang == "en" ? " file (no built-in preview)" : " 文件（暂无内置预览）"));
            tip.SetBounds(Dpi.S(112), Dpi.S(48), wrap.Width - Dpi.S(130), Dpi.S(24));
            tip.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            wrap.Controls.Add(pb); wrap.Controls.Add(tip);
            content.Controls.Add(wrap);
        }

        static bool IsImageExt(string ext)
        {
            return ext == ".png" || ext == ".jpg" || ext == ".jpeg" || ext == ".bmp" || ext == ".gif" || ext == ".tif" || ext == ".tiff" || ext == ".ico";
        }

        static bool IsTextExt(string ext)
        {
            foreach (string e in TextExt) if (e == ext) return true;
            return false;
        }

        static string FormatSize(long n)
        {
            if (n < 1024) return n + " B";
            if (n < 1024 * 1024) return (n / 1024.0).ToString("0.0") + " KB";
            if (n < 1024L * 1024 * 1024) return (n / 1024.0 / 1024.0).ToString("0.00") + " MB";
            return (n / 1024.0 / 1024.0 / 1024.0).ToString("0.00") + " GB";
        }
    }

    // 不创建原生 WS_VSCROLL / WS_HSCROLL 的 ListView：翻页重建 200 项时系统滚动条不会闪现；
    // 程序化 TopItem 滚动与滚轮滚动仍由 ListView 内部维护，竖向外形统一由 ThinScrollBar 绘制。
    class NoNativeScrollListView : ListView
    {
        const int WM_STYLECHANGING = 0x007C, WM_STYLECHANGED = 0x007D;
        const int GWL_STYLE = -16, WS_HSCROLL = 0x00100000, WS_VSCROLL = 0x00200000;
        [StructLayout(LayoutKind.Sequential)]
        struct StyleStruct { public int styleOld; public int styleNew; }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.Style &= ~(WS_HSCROLL | WS_VSCROLL);
                return cp;
            }
        }

        // comctl32 在重建/重绘列表时会绕过 CreateParams 再次调用 ShowScrollBar 把原生滚动条挂回来，
        // 因此在样式生效前拦截并剥掉 WS_VSCROLL / WS_HSCROLL；任何时刻都不显示系统白条。
        protected override void WndProc(ref Message m)
        {
            if ((m.Msg == WM_STYLECHANGING || m.Msg == WM_STYLECHANGED) && m.WParam.ToInt32() == GWL_STYLE && m.LParam != IntPtr.Zero)
            {
                StyleStruct ss = (StyleStruct)Marshal.PtrToStructure(m.LParam, typeof(StyleStruct));
                ss.styleNew &= ~(WS_HSCROLL | WS_VSCROLL);
                Marshal.StructureToPtr(ss, m.LParam, false);
            }
            base.WndProc(ref m);
            if (m.Msg == WM_STYLECHANGED && m.WParam.ToInt32() == GWL_STYLE)
                Native.ShowScrollBar(Handle, 3, false); // SB_BOTH
        }
    }

    class SearchForm : Form, IMessageFilter
    {
        TextBox box;
        Label status;
        Panel statusBar;
        Panel listHost;
        ListView list;
        ImageList smallIcons, largeIcons;
        Dictionary<string, int> iconIdx = new Dictionary<string, int>();
        class PendingIcon { public string SlotKey; public string Path; public bool IsDir; public int Version; }
        List<PendingIcon> pendingIcons = new List<PendingIcon>();
        Dictionary<string, int> pendingByKey = new Dictionary<string, int>();
        Dictionary<string, bool> pageDirFlags = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        int phFolderIdx = -1, phFileIdx = -1;
        int iconListVersion;
        List<FileRec> results = new List<FileRec>();
        int page;
        int sortCol = 0;
        bool sortAsc = true;
        string warnedQuery = "";
        string statusBaseText = "";
        string category = "all";
        bool matchPath, matchCase, wholeWord;
        List<string> history = new List<string>();
        List<Bookmark> bookmarks = new List<Bookmark>();
        Control catButton, optButton, bmButton, histButton;
        class Bookmark { public string Name, Term, Scope, Category; }
        Button prevBtn, nextBtn;
        Label pageLabel;
        TextBox pageBox;
        Panel pageWrap;
        ThinScrollBar listScroll;
        System.Windows.Forms.Timer listScrollTimer;
        bool syncingListScroll;
        int wheelAccum;
        bool boxFocused;
        int totalPages = 1;
        bool jumpingPage = false;
        const int PageSize = 200;
        const int IconCols = 12;          // 图标视图：横排最多 12 个
        const int IconRows = 6;           // 图标视图：竖排最多 6 行
        const int LVM_SETICONSPACING = 0x1035;   // LVM_FIRST + 53（此前误写成 0x102D，切图标视图时发错消息导致 comctl32 访问冲突闪退）
        List<FileRec> index = new List<FileRec>();
        HashSet<string> indexSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        readonly object indexLock = new object();
        List<FileSystemWatcher> watchers = new List<FileSystemWatcher>();
        volatile int indexVersion;
        volatile int iconPrefetchVersion;
        bool disposed;
        bool prepared, openedOnce, needsRefresh, realClose;
        bool showing, offscreenWarmed, needsRepaintOnOpen;
        List<string> pendingWatchers;
        System.Windows.Forms.Timer deb;
        Button scopeButton;
        PictureBox scopeIconPic;
        Bitmap scopeIconBmp;
        Control viewToggle;
        Label closeLabel;
        Label minLabel, maxLabel;
        Label titleLabel;
        bool maximized;
        Rectangle restoreBounds;
        Panel bar;
        Panel toolBar;
        Panel scopeMenu;
        string selectedScope = "shell:Desktop";
        List<string> scopeOptions = new List<string>();
        List<Label> menuLabels = new List<Label>();
        bool searching;
        int animFrame;
        System.Windows.Forms.Timer animTimer;
        Panel mag;
        Panel boxWrap;
        Panel caretLine;
        Label phLabel;
        Label emptyLab;
        bool caretOn;
        System.Windows.Forms.Timer caretTimer;
        bool resizing;
        Point dragStart;
        Point dragCursor, dragWin;
        bool dragging;
        Size startSize;
        Label grip;
        const int MaxFiles = 2000;
        const int MaxDepth = 10;
        static readonly string[] SkipDirs = { "windows", "program files", "program files (x86)", "$recycle.bin", "system volume information", "programdata", "recovery", "perflogs", "recovery", "application data", "appdata", "node_modules" };

        class FileRec
        {
            public string Path;
            public bool IsDir;
            public string Name;
            public DateTime Created;
            public DateTime Modified;
            public long Size;
        }

        public SearchForm()
        {
            Text = I18n.T("searchTitle");
            Icon = Ui.AppIcon();
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = new Size(Dpi.S(1040), Dpi.S(704));
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.None;
            MaximizeBox = false;
            MinimizeBox = false;
            // 预热阶段把窗体在最终位置以全透明（Alpha=0）常驻，先完成布局和全部绘制；
            // 真正打开时只把窗口透明度切回不透明，DWM 直接呈现已经画好的完整一帧，不会再出现逐块马赛克。
            // 窗体保留 ShowInTaskbar=true 以便拥有正常的任务栏身份；预热/收起时经 ITaskbarList 删除任务栏按钮并加 WS_EX_TOOLWINDOW。
            ShowInTaskbar = true;
            Font = new Font("Microsoft YaHei", 9f);
            BackColor = Theme.WindowBg;
            ForeColor = Theme.Text;
            TopMost = true;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true);
            KeyPreview = true;
            KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Escape) { Close(); return; }
                if (e.KeyCode == Keys.Space && list != null && list.Focused && list.SelectedItems.Count == 1)
                {
                    string sp = list.SelectedItems[0].Tag as string;
                    if (!string.IsNullOrEmpty(sp)) { PreviewForm.Show(sp); e.Handled = true; }
                }
            };
            FormClosed += delegate
            {
                Application.RemoveMessageFilter(this);
                if (caretTimer != null) caretTimer.Stop();
                if (animTimer != null) animTimer.Stop();
                if (deb != null) deb.Stop();
                if (listScrollTimer != null) listScrollTimer.Stop();
            };

            // 标题栏：logo + 标题
            bar = new Panel();
            bar.SetBounds(0, 0, ClientSize.Width, Dpi.S(40));
            bar.BackColor = Theme.TopBar;
            EnableDoubleBuffer(bar);
            MouseEventHandler dragDown = delegate(object s, MouseEventArgs e)
            {
                if (e.Button != MouseButtons.Left) return;
                dragging = true; dragCursor = Cursor.Position; dragWin = Location;
            };
            MouseEventHandler dragMove = delegate(object s, MouseEventArgs e)
            {
                if (!dragging) return;
                Point p = Cursor.Position;
                Location = new Point(dragWin.X + (p.X - dragCursor.X), dragWin.Y + (p.Y - dragCursor.Y));
            };
            MouseEventHandler dragUp = delegate(object s, MouseEventArgs e) { dragging = false; };
            bar.MouseDown += dragDown; bar.MouseMove += dragMove; bar.MouseUp += dragUp;
            Controls.Add(bar);

            toolBar = new Panel();
            toolBar.SetBounds(0, Dpi.S(40), ClientSize.Width, Dpi.S(36));
            toolBar.BackColor = Theme.BarBg;
            EnableDoubleBuffer(toolBar);
            Controls.Add(toolBar);

            PictureBox logo = new PictureBox();
            logo.Tag = "appLogo";
            logo.Image = Ui.AppIconBitmap(Dpi.S(20));
            logo.SizeMode = PictureBoxSizeMode.Zoom;
            logo.Size = new Size(Dpi.S(20), Dpi.S(20));
            logo.Location = new Point(Dpi.S(16), Dpi.S(10));
            logo.MouseDown += dragDown; logo.MouseMove += dragMove; logo.MouseUp += dragUp;
            bar.Controls.Add(logo);

            titleLabel = new Label();
            titleLabel.Text = I18n.T("searchTitle");
            titleLabel.Font = new Font("Microsoft YaHei", 10.5f, FontStyle.Bold);
            titleLabel.ForeColor = Theme.Text;
            titleLabel.BackColor = Color.Transparent;
            titleLabel.TextAlign = ContentAlignment.MiddleLeft;
            titleLabel.Location = new Point(Dpi.S(44), 0);
            titleLabel.Size = new Size(Dpi.S(220), bar.Height);
            titleLabel.MouseDown += dragDown; titleLabel.MouseMove += dragMove; titleLabel.MouseUp += dragUp;
            bar.Controls.Add(titleLabel);

            closeLabel = new Label();
            closeLabel.Text = "";
            closeLabel.TextAlign = ContentAlignment.MiddleCenter;
            closeLabel.ForeColor = Theme.Hint;
            closeLabel.BackColor = Theme.TopBar;
            closeLabel.SetBounds(ClientSize.Width - Dpi.S(40), Dpi.S(6), Dpi.S(28), Dpi.S(28));
            closeLabel.Cursor = Cursors.Hand;
            closeLabel.Paint += delegate(object s, PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                int sz = Dpi.S(10);
                int x = (closeLabel.Width - sz) / 2, y = (closeLabel.Height - sz) / 2;
                using (Pen p = new Pen(closeLabel.ForeColor, Dpi.S(1)))
                {
                    g.DrawLine(p, x, y, x + sz, y + sz);
                    g.DrawLine(p, x + sz, y, x, y + sz);
                }
            };
            closeLabel.Click += delegate { Close(); };
            closeLabel.MouseEnter += delegate { closeLabel.ForeColor = Theme.Text; closeLabel.Invalidate(); };
            closeLabel.MouseLeave += delegate { closeLabel.ForeColor = Theme.Hint; closeLabel.Invalidate(); };
            bar.Controls.Add(closeLabel);

            maxLabel = new Label();
            maxLabel.Text = "";
            maxLabel.TextAlign = ContentAlignment.MiddleCenter;
            maxLabel.ForeColor = Theme.Hint;
            maxLabel.BackColor = Theme.TopBar;
            maxLabel.SetBounds(ClientSize.Width - Dpi.S(74), Dpi.S(6), Dpi.S(28), Dpi.S(28));
            maxLabel.Cursor = Cursors.Hand;
            maxLabel.Paint += delegate(object s, PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                int sz = Dpi.S(11);
                int x = (maxLabel.Width - sz) / 2, y = (maxLabel.Height - sz) / 2;
                using (Pen p = new Pen(maxLabel.ForeColor, Dpi.S(1)))
                {
                    if (!maximized)
                        g.DrawRectangle(p, x, y, sz, sz);
                    else
                    {
                        g.DrawRectangle(p, x, y + Dpi.S(2), sz - Dpi.S(2), sz - Dpi.S(2));
                        g.DrawRectangle(p, x + Dpi.S(2), y, sz - Dpi.S(2), sz - Dpi.S(2));
                    }
                }
            };
            maxLabel.Click += delegate { ToggleMaximize(); };
            maxLabel.MouseEnter += delegate { maxLabel.ForeColor = Theme.Text; maxLabel.Invalidate(); };
            maxLabel.MouseLeave += delegate { maxLabel.ForeColor = Theme.Hint; maxLabel.Invalidate(); };
            bar.Controls.Add(maxLabel);

            minLabel = new Label();
            minLabel.Text = "";
            minLabel.ForeColor = Theme.Hint;
            minLabel.BackColor = Theme.TopBar;
            minLabel.SetBounds(ClientSize.Width - Dpi.S(108), Dpi.S(6), Dpi.S(28), Dpi.S(28));
            minLabel.Cursor = Cursors.Hand;
            minLabel.Paint += delegate(object s, PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                int w = Dpi.S(10), h = Dpi.S(1);
                int x = (minLabel.Width - w) / 2, y = (minLabel.Height - h) / 2;
                using (Pen p = new Pen(minLabel.ForeColor, h))
                    g.DrawLine(p, x, y, x + w, y);
            };
            minLabel.Click += delegate { WindowState = FormWindowState.Minimized; };
            minLabel.MouseEnter += delegate { minLabel.ForeColor = Theme.Text; minLabel.Invalidate(); };
            minLabel.MouseLeave += delegate { minLabel.ForeColor = Theme.Hint; minLabel.Invalidate(); };
            bar.Controls.Add(minLabel);

            InitToolbar();

            // 范围选项：此电脑（根节点，选中时提示较慢）→ 桌面/常用目录 → 单个盘符
            scopeOptions.Add("thisPc");
            scopeOptions.Add("shell:Desktop");
            scopeOptions.Add("shell:Downloads");
            scopeOptions.Add("shell:Documents");
            scopeOptions.Add("shell:Pictures");
            scopeOptions.Add("shell:Music");
            scopeOptions.Add("shell:Videos");
            try
            {
                foreach (DriveInfo dr in DriveInfo.GetDrives())
                {
                    if (dr.DriveType == DriveType.Fixed && dr.IsReady)
                        scopeOptions.Add(dr.Name);
                }
            }
            catch { }

            // 范围按钮（自定义下拉，避免原生下拉在无边框窗里打不开）
            scopeButton = new Button();
            scopeButton.FlatStyle = FlatStyle.Flat;
            scopeButton.FlatAppearance.BorderSize = 1;
            scopeButton.FlatAppearance.BorderColor = Theme.Border;
            scopeButton.FlatAppearance.MouseOverBackColor = Theme.RowBg;
            scopeButton.BackColor = Theme.FieldBg;
            scopeButton.ForeColor = Theme.Text;
            scopeButton.Cursor = Cursors.Hand;
            scopeButton.Font = new Font("Microsoft YaHei", 9f);
            scopeButton.TextAlign = ContentAlignment.MiddleLeft;
            scopeButton.Padding = new Padding(Dpi.S(28), 0, Dpi.S(10), 0);
            scopeButton.SetBounds(Dpi.S(16), Dpi.S(84), Dpi.S(160), Dpi.S(34));
            scopeButton.Text = ScopeLabel(selectedScope) + "  ▼";
            scopeButton.Click += delegate { ToggleScopeMenu(); };
            Controls.Add(scopeButton);
            scopeIconPic = new PictureBox();
            scopeIconPic.BackColor = Color.Transparent;
            scopeIconPic.SizeMode = PictureBoxSizeMode.Zoom;
            int scopeIco = Dpi.S(16);
            scopeIconPic.Size = new Size(scopeIco, scopeIco);
            scopeIconPic.Location = new Point(Dpi.S(8), (scopeButton.Height - scopeIco) / 2);
            scopeButton.Controls.Add(scopeIconPic);
            RefreshScopeIcon();
            MouseDown += delegate(object s, MouseEventArgs e)
            {
                if (scopeMenu != null && scopeMenu.Visible)
                {
                    if (scopeMenu.Bounds.Contains(e.Location) || scopeButton.Bounds.Contains(e.Location)) return;
                    HideScopeMenu();
                }
            };

            // 搜索容器：主题底 + 细边框，聚焦时用琥珀色描边
            boxWrap = new Panel();
            boxWrap.BackColor = Theme.FieldBg;
            boxWrap.SetBounds(Dpi.S(184), Dpi.S(84), ClientSize.Width - Dpi.S(200), Dpi.S(34));
            EnableDoubleBuffer(boxWrap);
            boxWrap.Paint += delegate(object s, PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                Color bc = boxFocused ? Theme.Accent : Theme.Border;
                using (Pen p = new Pen(bc, 1f))
                {
                    g.DrawRectangle(p, new Rectangle(0, 0, boxWrap.Width - 1, boxWrap.Height - 1));
                }
            };
            Controls.Add(boxWrap);

            // 左侧图标：主题琥珀色放大镜，搜索中手柄旋转动画
            mag = new Panel();
            mag.BackColor = Color.Transparent;
            mag.SetBounds(Dpi.S(4), 0, Dpi.S(26), boxWrap.Height);
            mag.Paint += delegate(object s, PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                if (searching) DrawSearchMagnifier(g, animFrame);
                else DrawMagnifier(g);
            };
            boxWrap.Controls.Add(mag);

            box = new TextBox();
            box.Font = new Font("Microsoft YaHei", 10.5f);
            box.BackColor = Theme.FieldBg;
            box.ForeColor = Theme.Text;
            box.BorderStyle = BorderStyle.None;
            box.SetBounds(Dpi.S(32), Dpi.S(8), boxWrap.Width - Dpi.S(38), boxWrap.Height - Dpi.S(16));
            CaretFx.Set(box);
            // .NET 2.0 运行时原生不支持 CaretColor，隐藏系统光标后自绘主题色光标线
            try { Native.HideCaret(box.Handle); } catch { }
            caretLine = new Panel();
            caretLine.BackColor = Theme.Accent;
            caretLine.Width = Dpi.S(2);
            caretLine.Visible = false;
            box.Controls.Add(caretLine);
            caretTimer = new System.Windows.Forms.Timer();
            caretTimer.Interval = 500;
            caretTimer.Tick += delegate { caretOn = !caretOn; UpdateCaretPos(); };
            box.TextChanged += delegate { page = 0; deb.Stop(); deb.Start(); UpdateCaretPos(); RefreshPlaceholder(); };
            box.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Control && e.KeyCode == Keys.K) { box.Text = ""; e.SuppressKeyPress = true; return; }
                if (e.Control && e.KeyCode == Keys.F) { box.Focus(); e.SuppressKeyPress = true; return; }
                if (e.Control && e.KeyCode == Keys.Enter) { ShowInExplorer(); e.SuppressKeyPress = true; return; }
                if (e.Control && e.Shift && (e.KeyCode == Keys.NumPad6 || e.KeyCode == Keys.D6)) { ApplyView(AppData.SearchView == "icon" ? "list" : "icon"); e.SuppressKeyPress = true; return; }
                if (e.KeyCode == Keys.Enter) { PushHistory(box.Text); OpenSelected(); }
            };
            box.KeyUp += delegate { UpdateCaretPos(); };
            box.MouseClick += delegate { UpdateCaretPos(); };
            box.GotFocus += delegate { HideScopeMenu(); boxFocused = true; boxWrap.Invalidate(); caretOn = true; try { Native.HideCaret(box.Handle); } catch { } caretTimer.Start(); UpdateCaretPos(); RefreshPlaceholder(); };
            box.LostFocus += delegate { boxFocused = false; boxWrap.Invalidate(); caretTimer.Stop(); if (caretLine != null) caretLine.Visible = false; RefreshPlaceholder(); };
            boxWrap.Controls.Add(box);

            phLabel = new Label();
            phLabel.Text = I18n.T("searchPlaceholder");
            phLabel.ForeColor = Theme.Placeholder;
            phLabel.BackColor = Color.Transparent;
            phLabel.Font = box.Font;
            phLabel.TextAlign = ContentAlignment.MiddleLeft;
            phLabel.Cursor = Cursors.IBeam;
            phLabel.SetBounds(box.Left, box.Top, box.Width, box.Height);
            phLabel.Click += delegate { box.Focus(); };
            boxWrap.Controls.Add(phLabel);
            RefreshPlaceholder();

            // 列表放进裁切宿主：ListView 比宿主宽 64px（超出部分被父容器裁掉），
            // 高 DPI 下系统滚动条比 24px 更宽，翻页/拖动时即使 comctl32 把原生滚动条挂回来，
            // 也完全落在宿主裁剪区之外，永远不会露出系统白条。
            listHost = new Panel();
            listHost.BackColor = Theme.RowBg;
            listHost.SetBounds(Dpi.S(16), Dpi.S(126), ClientSize.Width - Dpi.S(48), ClientSize.Height - Dpi.S(154));
            EnableDoubleBuffer(listHost);
            Controls.Add(listHost);
            list = new NoNativeScrollListView();
            list.SetBounds(0, 0, listHost.Width + Dpi.S(64), listHost.Height);
            EnableDoubleBuffer(list);
            Native.EnableListViewDoubleBuffer(list);
            list.BackColor = Theme.RowBg;
            list.ForeColor = Theme.Text;
            list.BorderStyle = BorderStyle.None;
            list.Font = new Font("Microsoft YaHei", 9.5f);
            list.View = AppData.SearchView == "icon" ? View.LargeIcon : View.Details;
            // 图标视图由系统原生绘制（不启用 OwnerDraw，避免大图标自绘异常）；仅列表视图自绘深色表头
            list.OwnerDraw = AppData.SearchView != "icon";
            list.FullRowSelect = true;
            list.HeaderStyle = ColumnHeaderStyle.Clickable;
            list.MultiSelect = true;
            list.HideSelection = false;
            list.LabelWrap = true;
            list.AutoArrange = true;
            list.ShowItemToolTips = true;
            list.Columns.Add(I18n.T("colName"), Dpi.S(220));
            list.Columns.Add(I18n.T("colLoc"), Dpi.S(300));
            list.Columns.Add(I18n.T("colCreated"), Dpi.S(140));
            list.Columns.Add(I18n.T("colModified"), Dpi.S(140));
            list.Columns.Add(I18n.T("colSize"), Dpi.S(90));
            foreach (ColumnHeader ch in list.Columns) ch.ImageIndex = -1;
            // 表头跟随主题自绘（去掉深色模式下的系统白表头）；列表行仍走系统默认绘制
            list.DrawItem += delegate(object s, DrawListViewItemEventArgs e) { e.DrawDefault = true; };
            list.DrawSubItem += delegate(object s, DrawListViewSubItemEventArgs e) { e.DrawDefault = true; };
            list.DrawColumnHeader += delegate(object s, DrawListViewColumnHeaderEventArgs e)
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (SolidBrush bg = new SolidBrush(Theme.BarBg)) g.FillRectangle(bg, e.Bounds);
                using (Pen sep = new Pen(Theme.Border, 1f))
                {
                    g.DrawLine(sep, e.Bounds.Right - 1, e.Bounds.Y + Dpi.S(7), e.Bounds.Right - 1, e.Bounds.Bottom - Dpi.S(7));
                    g.DrawLine(sep, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
                }
                using (Font hf = new Font("Microsoft YaHei", 9f, FontStyle.Bold))
                {
                    Rectangle tr = new Rectangle(e.Bounds.X + Dpi.S(10), e.Bounds.Y, e.Bounds.Width - Dpi.S(22), e.Bounds.Height - 1);
                    TextRenderer.DrawText(g, e.Header.Text, hf, tr, Theme.Text,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
                    if (e.ColumnIndex == sortCol)
                    {
                        int tw = TextRenderer.MeasureText(g, e.Header.Text, hf, new Size(1000, 100), TextFormatFlags.NoPadding).Width;
                        int ax = Math.Min(e.Bounds.Right - Dpi.S(12), e.Bounds.X + Dpi.S(10) + tw + Dpi.S(5));
                        float cy = e.Bounds.Y + (e.Bounds.Height - 1) / 2f;
                        float r = Dpi.S(4);
                        PointF[] tri = sortAsc
                            ? new PointF[] { new PointF(ax, cy + r * 0.6f), new PointF(ax + r * 2, cy + r * 0.6f), new PointF(ax + r, cy - r * 0.8f) }
                            : new PointF[] { new PointF(ax, cy - r * 0.6f), new PointF(ax + r * 2, cy - r * 0.6f), new PointF(ax + r, cy + r * 0.8f) };
                        using (SolidBrush ab = new SolidBrush(Theme.Accent)) g.FillPolygon(ab, tri);
                    }
                }
            };
            list.ColumnClick += delegate(object s, ColumnClickEventArgs e)
            {
                if (sortCol == e.Column) sortAsc = !sortAsc;
                else { sortCol = e.Column; sortAsc = true; }
                RefreshHeaderArrows();
                ApplyFilter();
            };
            list.GotFocus += delegate { HideScopeMenu(); };
            smallIcons = new ImageList();
            smallIcons.ImageSize = new Size(Dpi.S(16), Dpi.S(16));
            smallIcons.ColorDepth = ColorDepth.Depth32Bit;
            largeIcons = new ImageList();
            largeIcons.ImageSize = new Size(Dpi.S(40), Dpi.S(40));
            largeIcons.ColorDepth = ColorDepth.Depth32Bit;
            list.SmallImageList = smallIcons;
            list.LargeImageList = largeIcons;
            // 0/1 当前列升/降序箭头，2 未排序列中性上箭头，文件图标从第 3 位起追加
            AddHeaderArrowSlots();
            RefreshHeaderArrows();
            emptyLab = new Label();
            emptyLab.Text = I18n.T("searchEmpty");
            emptyLab.ForeColor = Theme.Hint;
            emptyLab.Font = new Font("Microsoft YaHei", 10f);
            emptyLab.AutoSize = false;
            emptyLab.TextAlign = ContentAlignment.MiddleCenter;
            emptyLab.Visible = false;
            Controls.Add(emptyLab);
            list.SelectedIndexChanged += delegate { UpdateStatusSelection(); };
            list.ItemSelectionChanged += delegate { UpdateStatusSelection(); };
            list.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter)
                {
                    OpenSelected();
                    e.SuppressKeyPress = true;
                    e.Handled = true;
                }
            };
            list.MouseDoubleClick += delegate(object s, MouseEventArgs e)
            {
                if (e.Button != MouseButtons.Left) return;
                ListViewItem hit = list.GetItemAt(e.X, e.Y);
                if (hit == null) return;
                if (list.SelectedItems.Count != 1 || !hit.Selected)
                {
                    list.SelectedItems.Clear();
                    hit.Selected = true;
                }
                OpenPath(hit.Tag as string);
            };
            list.MouseUp += delegate(object s, MouseEventArgs e)
            {
                if (e.Button != MouseButtons.Right) return;
                ListViewItem hit = list.GetItemAt(e.X, e.Y);
                if (hit == null) return;
                if (!hit.Selected)
                {
                    list.SelectedItems.Clear();
                    hit.Selected = true;
                }
                List<string> selPaths = GetSelectedPaths();
                string path = selPaths.Count > 0 ? selPaths[0] : (hit.Tag as string);
                ContextMenuStrip cm = new ContextMenuStrip();
                Ui.StyleMenu(cm);
                cm.Items.Add(I18n.T("open"), null, delegate { OpenSelected(); });
                ToolStripItem previewItem = cm.Items.Add(I18n.T("preview"), null, delegate
                {
                    if (selPaths.Count == 1) PreviewForm.Show(path);
                });
                previewItem.Enabled = selPaths.Count == 1;
                cm.Items.Add(I18n.T("showInExplorer"), null, delegate { ShowInExplorer(); });
                cm.Items.Add(I18n.T("copyPath"), null, delegate { CopySelectedPaths(); });
                cm.Items.Add(new ToolStripSeparator());
                cm.Items.Add(I18n.T("selectAll"), null, delegate { SelectAllOnPage(); });
                cm.Show(list, e.Location);
            };
            listHost.Controls.Add(list);

            // 主题细滑条：隐藏原生白色滚动条，滑条控件自身透明（只画胶囊滑块，不带任何轨道底色）
            listScroll = new ThinScrollBar();
            listScroll.BackColor = Color.Transparent;
            listScroll.Visible = false;
            listScroll.ValueChanged += delegate
            {
                if (syncingListScroll) return;
                if (list != null && list.View == View.LargeIcon) ScrollIconViewTo(listScroll.Value);
                else ScrollListToTop(listScroll.Value);
            };
            Controls.Add(listScroll);
            listScroll.BringToFront();
            list.MouseWheel += delegate { if (listScrollTimer != null) { listScrollTimer.Stop(); listScrollTimer.Start(); } };
            listScrollTimer = new System.Windows.Forms.Timer();
            listScrollTimer.Interval = 120;
            listScrollTimer.Tick += delegate { SyncListScroll(); };
            listScrollTimer.Start();
            Application.AddMessageFilter(this);
            LayoutListScroll();

            // 底部状态栏
            statusBar = new Panel();
            statusBar.BackColor = Theme.BarBg;
            statusBar.SetBounds(0, ClientSize.Height - Dpi.S(28), ClientSize.Width, Dpi.S(28));
            EnableDoubleBuffer(statusBar);
            Controls.Add(statusBar);

            status = new Label();
            status.ForeColor = Theme.Hint;
            status.Font = new Font("Microsoft YaHei", 9f);
            status.BackColor = Color.Transparent;
            status.TextAlign = ContentAlignment.MiddleLeft;
            status.SetBounds(Dpi.S(14), 0, ClientSize.Width - Dpi.S(230), Dpi.S(28));
            statusBar.Controls.Add(status);

            prevBtn = new Button();
            prevBtn.Text = "<";
            prevBtn.FlatStyle = FlatStyle.Flat;
            prevBtn.FlatAppearance.BorderSize = 0;
            prevBtn.FlatAppearance.MouseOverBackColor = Theme.AccentLight;
            prevBtn.ForeColor = Theme.Hint;
            prevBtn.BackColor = Color.Transparent;
            prevBtn.Cursor = Cursors.Hand;
            prevBtn.Font = new Font("Microsoft YaHei", 10f);
            prevBtn.SetBounds(ClientSize.Width - Dpi.S(126), 0, Dpi.S(28), Dpi.S(28));
            prevBtn.Click += delegate { FlipPage(-1); };
            prevBtn.MouseEnter += delegate { if (prevBtn.Enabled) prevBtn.ForeColor = Theme.Accent; };
            prevBtn.MouseLeave += delegate { prevBtn.ForeColor = prevBtn.Enabled ? Theme.Text : Theme.Hint; };
            statusBar.Controls.Add(prevBtn);

            pageLabel = new Label();
            pageLabel.ForeColor = Theme.Hint;
            pageLabel.Font = new Font("Microsoft YaHei", 9f);
            pageLabel.BackColor = Color.Transparent;
            pageLabel.TextAlign = ContentAlignment.MiddleCenter;
            pageLabel.SetBounds(ClientSize.Width - Dpi.S(94), 0, Dpi.S(48), Dpi.S(28));
            statusBar.Controls.Add(pageLabel);

            nextBtn = new Button();
            nextBtn.Text = ">";
            nextBtn.FlatStyle = FlatStyle.Flat;
            nextBtn.FlatAppearance.BorderSize = 0;
            nextBtn.FlatAppearance.MouseOverBackColor = Theme.AccentLight;
            nextBtn.ForeColor = Theme.Hint;
            nextBtn.BackColor = Color.Transparent;
            nextBtn.Cursor = Cursors.Hand;
            nextBtn.Font = new Font("Microsoft YaHei", 10f);
            nextBtn.SetBounds(ClientSize.Width - Dpi.S(42), 0, Dpi.S(28), Dpi.S(28));
            nextBtn.Click += delegate { FlipPage(1); };
            nextBtn.MouseEnter += delegate { if (nextBtn.Enabled) nextBtn.ForeColor = Theme.Accent; };
            nextBtn.MouseLeave += delegate { nextBtn.ForeColor = nextBtn.Enabled ? Theme.Text : Theme.Hint; };
            statusBar.Controls.Add(nextBtn);

            pageWrap = new Panel();
            pageWrap.BackColor = Theme.FieldBg;
            pageWrap.SetBounds(ClientSize.Width - Dpi.S(180), Dpi.S(5), Dpi.S(44), Dpi.S(18));
            EnableDoubleBuffer(pageWrap);
            pageWrap.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen p = new Pen(pageBox != null && pageBox.Focused ? Theme.Accent : Theme.Border, 1f))
                    e.Graphics.DrawRectangle(p, 0, 0, pageWrap.Width - 1, pageWrap.Height - 1);
            };
            statusBar.Controls.Add(pageWrap);

            pageBox = new TextBox();
            pageBox.Font = new Font("Microsoft YaHei", 8.5f);
            pageBox.TextAlign = HorizontalAlignment.Center;
            pageBox.BorderStyle = BorderStyle.None;
            pageBox.BackColor = Theme.FieldBg;
            pageBox.ForeColor = Theme.Text;
            pageBox.MaxLength = 6;
            pageBox.SetBounds(2, 2, pageWrap.Width - 5, pageWrap.Height - 5);
            pageWrap.Controls.Add(pageBox);
            pageBox.KeyDown += delegate(object s, KeyEventArgs k)
            {
                if (k.KeyCode == Keys.Enter) { JumpToPage(); k.SuppressKeyPress = true; }
            };
            pageBox.GotFocus += delegate { pageWrap.Invalidate(); };
            pageBox.LostFocus += delegate { pageWrap.Invalidate(); };
            pageBox.Leave += delegate { JumpToPage(); };
            prevBtn.Visible = nextBtn.Visible = pageLabel.Visible = false;
            pageWrap.Visible = false;
            // 按钮置顶，避免页码标签在其上层遮挡点击区域
            prevBtn.BringToFront();
            nextBtn.BringToFront();

            deb = new System.Windows.Forms.Timer();
            deb.Interval = 220;
            deb.Tick += delegate { deb.Stop(); DoSearch(); };

            animTimer = new System.Windows.Forms.Timer();
            animTimer.Interval = 120;
            animTimer.Tick += delegate { animFrame++; if (mag != null) mag.Invalidate(); };

            MinimumSize = new Size(Dpi.S(640), Dpi.S(460));
            grip = new Label();
            grip.Cursor = Cursors.SizeNWSE;
            grip.SetBounds(ClientSize.Width - Dpi.S(22), ClientSize.Height - Dpi.S(22), Dpi.S(18), Dpi.S(18));
            grip.MouseDown += delegate(object s, MouseEventArgs e)
            {
                if (e.Button != MouseButtons.Left) return;
                resizing = true;
                dragStart = e.Location;
                startSize = ClientSize;
                grip.Capture = true;
                // 拖动缩放期间挂起重绘，避免每帧擦除/闪烁
                Native.SendMessage(Handle, 0x000B, IntPtr.Zero, IntPtr.Zero);
                if (list != null && list.IsHandleCreated)
                    Native.SendMessage(list.Handle, 0x000B, IntPtr.Zero, IntPtr.Zero);
            };
            grip.MouseMove += delegate(object s, MouseEventArgs e)
            {
                if (!resizing) return;
                int nw = Math.Max(MinimumSize.Width, startSize.Width + e.X - dragStart.X);
                int nh = Math.Max(MinimumSize.Height, startSize.Height + e.Y - dragStart.Y);
                Size = new Size(nw, nh);
            };
            grip.MouseUp += delegate
            {
                resizing = false;
                if (list != null && list.IsHandleCreated)
                    Native.SendMessage(list.Handle, 0x000B, new IntPtr(1), IntPtr.Zero);
                Native.SendMessage(Handle, 0x000B, new IntPtr(1), IntPtr.Zero);
                Invalidate(true);
            };
            Controls.Add(grip);
            ApplyFilter();
        }

        static void EnableDoubleBuffer(Control c)
        {
            try
            {
                typeof(Control).GetProperty("DoubleBuffered", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                    .SetValue(c, true, null);
            }
            catch { }
        }

        void ApplyView(string view)
        {
            bool icon = view == "icon";
            // 先切 OwnerDraw 再切 View：图标视图走原生图标绘制，列表视图才启用主题表头自绘
            if (list.OwnerDraw == icon) list.OwnerDraw = !icon;
            list.View = icon ? View.LargeIcon : View.Details;
            AppData.SearchView = icon ? "icon" : "list";
            AppData.SaveSettings();
            RefreshViewButton();
            if (!icon)
            {
                ApplyColumnWidths();
                RefreshHeaderArrows();
            }
            ApplyIconSpacing();
            SyncListScroll();
            try { list.Invalidate(); } catch { }
        }

        // 图标视图按 12 列 × 6 行自适应排布：列宽/行高按客户区均摊，保证 12 列不超出宽度、底部不出现横向滑条
        void ApplyIconSpacing()
        {
            if (list == null || list.View != View.LargeIcon || !list.IsHandleCreated) return;
            int w = listHost != null ? listHost.ClientSize.Width : list.ClientSize.Width;
            int h = listHost != null ? listHost.ClientSize.Height : list.ClientSize.Height;
            if (w <= 0 || h <= 0) return;
            int cx = Math.Max(Dpi.S(60), w / IconCols);
            int cy = Math.Max(Dpi.S(76), h / IconRows);
            int lparam = (cy << 16) | (cx & 0xFFFF);
            Native.SendMessage(list.Handle, LVM_SETICONSPACING, IntPtr.Zero, new IntPtr(lparam));
            // 始终去掉底部横向滑条，纵向超出仍走竖向滚动
            Native.ShowScrollBar(list.Handle, 0, false);
        }

        static readonly string[] CatKeys = { "all", "image", "doc", "video", "audio", "archive", "program", "folder" };
        static readonly string[] CatLabels = { "catAll", "catImage", "catDoc", "catVideo", "catAudio", "catArchive", "catProgram", "catFolder" };

        // 自绘工具栏图标：几何居中，不依赖字体符号字形重心
        static void DrawBarIcon(Graphics g, string glyph, Rectangle r, Color color)
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            float cx = r.Left + r.Width / 2f, cy = r.Top + r.Height / 2f;
            float size = Math.Min(r.Width, r.Height) - Dpi.S(8);
            float half = size / 2f;
            using (Pen p = new Pen(color, 1.6f))
            using (SolidBrush br = new SolidBrush(color))
            {
                switch (glyph)
                {
                    case "■":
                        g.FillRectangle(br, cx - half, cy - half, size, size);
                        break;
                    case "□":
                        g.DrawRectangle(p, cx - half, cy - half, size, size);
                        break;
                    case "○":
                        g.DrawEllipse(p, cx - half, cy - half, size, size);
                        break;
                    case "◆":
                        g.FillPolygon(br, new[] {
                            new PointF(cx, cy - half), new PointF(cx + half, cy),
                            new PointF(cx, cy + half), new PointF(cx - half, cy) });
                        break;
                    case "★":
                        g.FillPolygon(br, StarPoints(cx, cy, half, half * 0.45f));
                        break;
                    case "list":
                        using (Pen tp = new Pen(color, 1.2f))
                        {
                            int bg = Dpi.S(4);
                            for (int li = 0; li < 3; li++)
                            {
                                float ly = cy - bg + li * bg;
                                g.DrawLine(tp, cx - half, ly, cx + half, ly);
                            }
                        }
                        break;
                    case "grid":
                        float off = half * 0.5f, gs = half * 0.6f;
                        g.FillRectangle(br, cx - off - gs / 2, cy - off - gs / 2, gs, gs);
                        g.FillRectangle(br, cx + off - gs / 2, cy - off - gs / 2, gs, gs);
                        g.FillRectangle(br, cx - off - gs / 2, cy + off - gs / 2, gs, gs);
                        g.FillRectangle(br, cx + off - gs / 2, cy + off - gs / 2, gs, gs);
                        break;
                }
            }
        }

        static PointF[] StarPoints(float cx, float cy, float outer, float inner)
        {
            PointF[] pts = new PointF[10];
            for (int i = 0; i < 10; i++)
            {
                float r = (i % 2 == 0) ? outer : inner;
                double a = -Math.PI / 2 + i * Math.PI / 5;
                pts[i] = new PointF(cx + r * (float)Math.Cos(a), cy + r * (float)Math.Sin(a));
            }
            return pts;
        }

        Control MakeBarButton(string glyph, string text, int x)
        {
            BarRow row = new BarRow();
            row.BackColor = Theme.Panel;
            row.Cursor = Cursors.Hand;
            row.Height = Dpi.S(28);
            int pad = Dpi.S(6), gap = 0;

            Panel ip = new Panel();
            int iw = Dpi.S(18);
            ip.Size = new Size(iw, row.Height);
            ip.BackColor = Color.Transparent;
            ip.Tag = glyph;
            ip.ForeColor = Theme.Text;
            ip.Paint += delegate(object s, PaintEventArgs e) { DrawBarIcon(e.Graphics, (string)ip.Tag, ip.ClientRectangle, ip.ForeColor); };

            Label tl = new Label();
            tl.Text = text;
            tl.Font = new Font("Microsoft YaHei", 9f);
            tl.ForeColor = Theme.Text;
            tl.BackColor = Color.Transparent;
            tl.AutoSize = false;
            tl.TextAlign = ContentAlignment.MiddleLeft;

            row.Controls.Add(ip);
            row.Controls.Add(tl);
            tl.Width = tl.PreferredSize.Width;
            tl.Height = row.Height;
            int contentW = ip.Width + gap + tl.Width;
            row.Width = contentW + 2 * pad;
            ip.Location = new Point(pad, 0);
            tl.Location = new Point(ip.Right + gap - Dpi.S(2), 0);
            row.Tag = tl;

            EventHandler enter = delegate
            {
                row.BackColor = Theme.AccentLight; ip.BackColor = Theme.AccentLight; tl.BackColor = Theme.AccentLight;
                ip.ForeColor = Theme.Accent; tl.ForeColor = Theme.Accent;
                ip.Invalidate();
            };
            EventHandler leave = delegate
            {
                row.BackColor = Theme.Panel; ip.BackColor = Theme.Panel; tl.BackColor = Theme.Panel;
                ip.ForeColor = Theme.Text; tl.ForeColor = Theme.Text;
                ip.Invalidate();
            };
            row.MouseEnter += enter; ip.MouseEnter += enter; tl.MouseEnter += enter;
            row.MouseLeave += leave; ip.MouseLeave += leave; tl.MouseLeave += leave;

            EventHandler clickFwd = delegate { row.FireClick(); };
            ip.Click += clickFwd; tl.Click += clickFwd;

            row.SetBounds(x, Dpi.S(5), row.Width, row.Height);
            toolBar.Controls.Add(row);
            return row;
        }

        static void SetBarIcon(Control row, string glyph)
        {
            Control ip = row.Controls[0];
            ip.Tag = glyph;
            ip.Invalidate();
        }

        static void BarSetText(Control row, string text)
        {
            Panel p = (Panel)row;
            Control ip = p.Controls[0];
            Label tl = (Label)p.Controls[1];
            tl.Text = text;
            tl.Width = tl.PreferredSize.Width;
            tl.Height = p.Height;
            int pad = Dpi.S(6), gap = 0;
            p.Width = pad + ip.Width + gap + tl.Width + pad;
            ip.Location = new Point(pad, 0);
            tl.Location = new Point(ip.Right + gap - Dpi.S(2), 0);
        }

        Bitmap ArrowBmp(bool up, bool active)
        {
            int sz = Dpi.S(14);
            Bitmap bmp = new Bitmap(sz, sz, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                Color c = active ? Theme.Accent : Theme.Hint;
                using (SolidBrush br = new SolidBrush(c))
                {
                    float cx = sz / 2f;
                    float top = Dpi.S(4), bot = Dpi.S(10), half = Dpi.S(3);
                    PointF[] pts;
                    if (up)
                        pts = new[] { new PointF(cx, top), new PointF(cx - half, bot), new PointF(cx + half, bot) };
                    else
                        pts = new[] { new PointF(cx, bot), new PointF(cx - half, top), new PointF(cx + half, top) };
                    g.FillPolygon(br, pts);
                }
            }
            return bmp;
        }

        void RefreshHeaderArrows()
        {
            if (list == null || list.View != View.Details) return;
            // 可排序列：名称/创建时间/修改时间/大小；位置列不可排序
            bool[] sortable = { true, false, true, true, true };
            for (int i = 0; i < list.Columns.Count; i++)
            {
                ColumnHeader ch = list.Columns[i];
                if (i == sortCol)
                    ch.ImageIndex = sortAsc ? 0 : 1;
                else if (i < sortable.Length && sortable[i])
                    ch.ImageIndex = 2;   // 未排序列默认带出中性上箭头
                else
                    ch.ImageIndex = -1;
            }
        }

        void InitToolbar()
        {
            int gap = Dpi.S(2);         // 按钮间隔 2px
            int x = Dpi.S(16);
            catButton = MakeBarButton("□", CatLabel(), x);
            x += catButton.Width + gap;
            optButton = MakeBarButton("◆", I18n.T("optTitle"), x);
            x += optButton.Width + gap;
            bmButton = MakeBarButton("★", I18n.T("bmTitle"), x);
            x += bmButton.Width + gap;
            histButton = MakeBarButton("○", I18n.T("histTitle"), x);
            x += histButton.Width + gap;

            catButton.Click += delegate { ShowCatMenu(); };
            optButton.Click += delegate { ShowOptMenu(); };
            bmButton.Click += delegate { ShowBmMenu(); };
            histButton.Click += delegate { ShowHistMenu(); };

            // 视图切换与其余按钮一起靠左排列，宽度随文字自适应
            string vtText = AppData.SearchView == "icon"
                ? I18n.T("viewList") : I18n.T("viewIcon").TrimStart('■', ' ');
            viewToggle = MakeBarButton(AppData.SearchView == "icon" ? "list" : "grid", vtText, x);
            viewToggle.Click += delegate { ApplyView(AppData.SearchView == "icon" ? "list" : "icon"); };
        }

        string CatLabel()
        {
            for (int i = 0; i < CatKeys.Length; i++)
                if (CatKeys[i] == category) return I18n.T(CatLabels[i]);
            return I18n.T("catAll");
        }

        void ShowCatMenu()
        {
            ContextMenuStrip m = new ContextMenuStrip();
            Ui.StyleMenu(m);
            for (int i = 0; i < CatKeys.Length; i++)
            {
                string key = CatKeys[i];
                string label = I18n.T(CatLabels[i]);
                ToolStripMenuItem it = new ToolStripMenuItem((category == key ? "● " : "   ") + label);
                it.Click += delegate
                {
                    category = key;
                    BarSetText(catButton, CatLabel());
                    page = 0;
                    ApplyFilter();
                };
                m.Items.Add(it);
            }
            m.Show(catButton, 0, catButton.Height);
        }

        void ShowOptMenu()
        {
            ContextMenuStrip m = new ContextMenuStrip();
            Ui.StyleMenu(m);
            ToolStripMenuItem p = new ToolStripMenuItem(I18n.T("optPath")) { Checked = matchPath };
            p.Click += delegate { matchPath = !matchPath; p.Checked = matchPath; page = 0; ApplyFilter(); };
            ToolStripMenuItem c = new ToolStripMenuItem(I18n.T("optCase")) { Checked = matchCase };
            c.Click += delegate { matchCase = !matchCase; c.Checked = matchCase; page = 0; ApplyFilter(); };
            ToolStripMenuItem w = new ToolStripMenuItem(I18n.T("optWhole")) { Checked = wholeWord };
            w.Click += delegate { wholeWord = !wholeWord; w.Checked = wholeWord; page = 0; ApplyFilter(); };
            m.Items.Add(p); m.Items.Add(c); m.Items.Add(w);
            m.Show(optButton, 0, optButton.Height);
        }

        void ShowBmMenu()
        {
            ContextMenuStrip m = new ContextMenuStrip();
            Ui.StyleMenu(m);
            if (bookmarks.Count == 0)
            {
                ToolStripMenuItem none = new ToolStripMenuItem(I18n.T("bmEmpty")) { Enabled = false };
                m.Items.Add(none);
            }
            foreach (Bookmark b in bookmarks)
            {
                Bookmark bb = b;
                ToolStripMenuItem it = new ToolStripMenuItem(bb.Name);
                it.Click += delegate
                {
                    box.Text = bb.Term;
                    selectedScope = bb.Scope;
                    category = bb.Category;
                    scopeButton.Text = ScopeLabel(bb.Scope) + "   ▼";
                    RefreshScopeIcon();
                    BarSetText(catButton, CatLabel());
                    page = 0;
                    RebuildCache();
                };
                m.Items.Add(it);
            }
            m.Items.Add(new ToolStripSeparator());
            ToolStripMenuItem save = new ToolStripMenuItem(I18n.T("bmSave"));
            save.Click += delegate
            {
                string name = PromptName(I18n.T("bmPrompt"));
                if (name == null || name.Trim().Length == 0) return;
                bookmarks.Add(new Bookmark { Name = name.Trim(), Term = box.Text.Trim(), Scope = selectedScope, Category = category });
                SaveBookmarks();
            };
            m.Items.Add(save);
            m.Show(bmButton, 0, bmButton.Height);
        }

        void ShowHistMenu()
        {
            ContextMenuStrip m = new ContextMenuStrip();
            Ui.StyleMenu(m);
            if (history.Count == 0)
            {
                ToolStripMenuItem none = new ToolStripMenuItem(I18n.T("histEmpty")) { Enabled = false };
                m.Items.Add(none);
            }
            foreach (string t in history)
            {
                string tt = t;
                ToolStripMenuItem it = new ToolStripMenuItem(tt);
                it.Click += delegate { box.Text = tt; page = 0; ApplyFilter(); box.Focus(); };
                m.Items.Add(it);
            }
            m.Show(histButton, 0, histButton.Height);
        }

        string PromptName(string prompt)
        {
            using (Form dlg = new Form())
            {
                dlg.Icon = Ui.AppIcon();
                dlg.Text = I18n.T("searchTitle");
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.MaximizeBox = false; dlg.MinimizeBox = false;
                dlg.ShowInTaskbar = false;
                dlg.ClientSize = new Size(Dpi.S(300), Dpi.S(128));
                dlg.BackColor = Theme.WindowBg;
                dlg.ForeColor = Theme.Text;
                dlg.Font = new Font("Microsoft YaHei", 9f);
                Label lb = new Label() { Text = prompt, Left = Dpi.S(16), Top = Dpi.S(14), Width = Dpi.S(268) };
                TextBox tb = new TextBox() { Left = Dpi.S(16), Top = Dpi.S(40), Width = Dpi.S(268), BackColor = Theme.FieldBg, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle };
                Button cancel = Ui.ModernButton(I18n.T("cancel"), false);
                cancel.SetBounds(Dpi.S(16), Dpi.S(80), Dpi.S(96), Dpi.S(32));
                Button ok = Ui.ModernButton(I18n.T("ok"), true);
                ok.SetBounds(Dpi.S(172), Dpi.S(80), Dpi.S(96), Dpi.S(32));
                cancel.DialogResult = DialogResult.Cancel;
                ok.DialogResult = DialogResult.OK;
                dlg.Controls.Add(lb); dlg.Controls.Add(tb); dlg.Controls.Add(ok); dlg.Controls.Add(cancel);
                dlg.AcceptButton = ok; dlg.CancelButton = cancel;
                tb.SelectAll();
                return dlg.ShowDialog(this) == DialogResult.OK ? tb.Text : null;
            }
        }

        void RefreshViewButton()
        {
            if (viewToggle == null) return;
            bool icon = AppData.SearchView == "icon";
            SetBarIcon(viewToggle, icon ? "list" : "grid");
            string t = icon ? I18n.T("viewList") : I18n.T("viewIcon").TrimStart('■', ' ');
            BarSetText(viewToggle, t);
            viewToggle.BackColor = Theme.Panel;
        }

        void ToggleScopeMenu()
        {
            if (scopeMenu != null && scopeMenu.Visible) { HideScopeMenu(); return; }
            ShowScopeMenu();
        }

        void HideScopeMenu()
        {
            if (scopeMenu != null) scopeMenu.Visible = false;
        }

        void ShowScopeMenu()
        {
            if (scopeMenu != null) { Controls.Remove(scopeMenu); scopeMenu.Dispose(); scopeMenu = null; }
            menuLabels.Clear();
            scopeMenu = new Panel();
            scopeMenu.BackColor = Theme.FieldBg;
            scopeMenu.BorderStyle = BorderStyle.FixedSingle;

            int rowH = Dpi.S(32);
            int y = 0;
            int rowIndex = 0;

            // 预设范围
            foreach (string opt in scopeOptions)
            {
                string o = opt;
                Panel row = MakeScopeRow(o, ScopeLabel(o), rowIndex == 0, delegate { PickScope(o); }, false);
                row.SetBounds(0, y, scopeButton.Width, rowH);
                y += rowH;
                scopeMenu.Controls.Add(row);
                rowIndex++;
            }

            // 选择文件夹：系统原生浏览对话框（和其他 Windows 程序一致）
            Panel browseRow = MakeActionRow(I18n.T("scopeBrowse"), delegate
            {
                using (FolderBrowserDialog d = new FolderBrowserDialog())
                {
                    try { if (IsAbsDirScope(selectedScope)) d.SelectedPath = selectedScope; } catch { }
                    if (d.ShowDialog(this) == DialogResult.OK && !string.IsNullOrEmpty(d.SelectedPath))
                        PickScope(d.SelectedPath);
                }
            });
            browseRow.SetBounds(0, y, scopeButton.Width, rowH); y += rowH;
            scopeMenu.Controls.Add(browseRow);

            // 粘贴路径
            Panel pasteRow = MakeActionRow(I18n.T("scopePaste"), delegate { TryPasteScopePath(); });
            pasteRow.SetBounds(0, y, scopeButton.Width, rowH); y += rowH;
            scopeMenu.Controls.Add(pasteRow);

            // 分隔线
            Panel sep = new Panel();
            sep.BackColor = Theme.Hint;
            sep.SetBounds(0, y, scopeButton.Width, Dpi.S(1)); y += Dpi.S(1);
            scopeMenu.Controls.Add(sep);

            // 收藏当前路径（当前为可访问绝对目录时）
            if (IsAbsDirScope(selectedScope))
            {
                Panel favAdd = MakeActionRow(I18n.T("scopeFavAdd"), delegate { AddFavPath(selectedScope); });
                favAdd.SetBounds(0, y, scopeButton.Width, rowH); y += rowH;
                scopeMenu.Controls.Add(favAdd);
            }

            // 收藏路径（固定在菜单最下方）
            if (AppData.ScopeFavPaths.Count == 0)
            {
                Panel empty = MakeActionRow(I18n.T("scopeFavEmpty"), null);
                empty.SetBounds(0, y, scopeButton.Width, rowH); y += rowH;
                scopeMenu.Controls.Add(empty);
            }
            else
            {
                foreach (string fp in AppData.ScopeFavPaths)
                {
                    string f = fp;
                    Panel row = MakeScopeRow(f, ScopeLabel(f), false, delegate { PickScope(f); }, true);
                    row.SetBounds(0, y, scopeButton.Width, rowH); y += rowH;
                    string ff = f;
                    row.MouseClick += delegate(object s, MouseEventArgs e)
                    {
                        if (e.Button == MouseButtons.Right) { RemoveFavPath(ff); HideScopeMenu(); ShowScopeMenu(); }
                    };
                    scopeMenu.Controls.Add(row);
                }
            }

            Controls.Add(scopeMenu);
            scopeMenu.SetBounds(scopeButton.Left, scopeButton.Bottom + Dpi.S(4), scopeButton.Width, y);
            scopeMenu.Visible = true;
            scopeMenu.BringToFront();
        }

        Panel MakeScopeRow(string opt, string label, bool bold, Action onClick, bool fav)
        {
            Panel row = new Panel();
            row.Cursor = Cursors.Hand;
            int rowH = Dpi.S(32);
            int isz = Dpi.S(16);
            bool top = opt == "thisPc";
            int iconX = top ? Dpi.S(10) : Dpi.S(30);
            int labelX = iconX + isz + Dpi.S(2);
            PictureBox pic = new PictureBox();
            pic.BackColor = Color.Transparent;
            pic.SizeMode = PictureBoxSizeMode.Zoom;
            pic.Size = new Size(isz, isz);
            pic.Location = new Point(iconX, (rowH - isz) / 2);
            try
            {
                Bitmap bmp = Icons.SmallIcon(ScopeIconPath(opt), true);
                if (bmp != null) pic.Image = bmp;
            }
            catch { }
            Label mi = new Label();
            mi.Text = label;
            mi.Font = new Font("Microsoft YaHei", 9f, bold ? FontStyle.Bold : FontStyle.Regular);
            mi.ForeColor = Theme.Text;
            mi.TextAlign = ContentAlignment.MiddleLeft;
            mi.SetBounds(labelX, 0, row.Width - labelX, rowH);
            mi.Cursor = Cursors.Hand;
            EventHandler enter = delegate { row.BackColor = Theme.Panel; mi.BackColor = Theme.Panel; };
            EventHandler leave = delegate { row.BackColor = Theme.FieldBg; mi.BackColor = Theme.FieldBg; };
            row.MouseEnter += enter; mi.MouseEnter += enter; pic.MouseEnter += enter;
            row.MouseLeave += leave; mi.MouseLeave += leave; pic.MouseLeave += leave;
            EventHandler click = delegate { onClick(); };
            row.Click += click; mi.Click += click; pic.Click += click;
            row.Controls.Add(pic);
            row.Controls.Add(mi);
            if (!fav) menuLabels.Add(mi);
            return row;
        }

        Panel MakeActionRow(string label, Action onClick)
        {
            Panel row = new Panel();
            row.Cursor = onClick == null ? Cursors.Default : Cursors.Hand;
            int rowH = Dpi.S(30);
            Label mi = new Label();
            mi.Text = label;
            mi.Font = new Font("Microsoft YaHei", 9f);
            mi.ForeColor = Theme.Text;
            mi.TextAlign = ContentAlignment.MiddleLeft;
            mi.Padding = new Padding(Dpi.S(10), 0, 0, 0);
            mi.SetBounds(0, 0, row.Width, rowH);
            EventHandler enter = delegate { row.BackColor = Theme.Panel; mi.BackColor = Theme.Panel; };
            EventHandler leave = delegate { row.BackColor = Theme.FieldBg; mi.BackColor = Theme.FieldBg; };
            row.MouseEnter += enter; mi.MouseEnter += enter;
            row.MouseLeave += leave; mi.MouseLeave += leave;
            if (onClick != null)
            {
                EventHandler c = delegate { onClick(); };
                row.Click += c; mi.Click += c;
            }
            row.Controls.Add(mi);
            return row;
        }

        static bool IsAbsDirScope(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            if (s.StartsWith("shell:", StringComparison.Ordinal) || s == "thisPc") return false;
            return Directory.Exists(s);
        }

        void TryPasteScopePath()
        {
            string raw = "";
            try { raw = Clipboard.GetText(); } catch { }
            if (raw == null) raw = "";
            raw = raw.Trim().Trim('"').Trim();
            string full = "";
            try { full = Path.GetFullPath(raw); } catch { full = ""; }
            if (full.Length == 0 || !Directory.Exists(full))
            {
                MsgBox.Show(this, I18n.T("scopePasteBad"), I18n.T("searchTitle"),
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            PickScope(full);
        }

        void AddFavPath(string p)
        {
            string full = p;
            try { full = Path.GetFullPath(p); } catch { }
            if (!IsAbsDirScope(full)) return;
            if (AppData.ScopeFavPaths.Exists(delegate(string x) { return string.Equals(x, full, StringComparison.OrdinalIgnoreCase); }))
            {
                MsgBox.Show(this, I18n.T("scopeFavDup"), I18n.T("searchTitle"),
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            AppData.ScopeFavPaths.Add(full);
            AppData.SaveSettings();
            HideScopeMenu();
            ShowScopeMenu();
        }

        void RemoveFavPath(string p)
        {
            for (int i = AppData.ScopeFavPaths.Count - 1; i >= 0; i--)
                if (string.Equals(AppData.ScopeFavPaths[i], p, StringComparison.OrdinalIgnoreCase))
                    AppData.ScopeFavPaths.RemoveAt(i);
            AppData.SaveSettings();
        }

        void PickScope(string opt)
        {
            if (opt == "thisPc")
            {
                MsgBox.Show(this, I18n.T("thisPcReject"), I18n.T("searchTitle"),
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                HideScopeMenu();
                try { Activate(); } catch { }
                box.Focus();
                return;
            }
            page = 0;
            selectedScope = opt;
            scopeButton.Text = ScopeLabel(opt) + "   ▼";
            RefreshScopeIcon();
            HideScopeMenu();
            RebuildCache();
            try { Activate(); } catch { }
            box.Focus();
            box.Select();
        }

        static string IconSlotKey(string path, bool isDir)
        {
            string gk = Icons.GroupKey(path, isDir);
            return gk ?? ("\u0001" + path.ToLowerInvariant());
        }
        int GetPlaceholderSlot(bool isDir)
        {
            int ph = isDir ? phFolderIdx : phFileIdx;
            if (ph >= 0) return ph;
            int idx = smallIcons.Images.Count;
            Bitmap sb = Icons.Placeholder(isDir, smallIcons.ImageSize.Width);
            Bitmap lb = Icons.Placeholder(isDir, largeIcons.ImageSize.Width);
            try
            {
                smallIcons.Images.Add(sb);
                largeIcons.Images.Add(lb);
            }
            catch { }
            if (isDir) phFolderIdx = idx; else phFileIdx = idx;
            return idx;
        }
        int AddIconSlot(string slotKey, Bitmap sb, Bitmap lb)
        {
            int idx = smallIcons.Images.Count;
            try
            {
                smallIcons.Images.Add(sb);
                largeIcons.Images.Add(lb);
            }
            catch { return -1; }
            iconIdx[slotKey] = idx;
            return idx;
        }
        int AddIcon(string path, bool isDir)
        {
            // 文件夹 / 同扩展名文档共用一个图标槽；未提取完的图标也共用一张占位槽，翻页时不再往 ImageList 里塞图
            string slotKey = IconSlotKey(path, isDir);
            int idx;
            if (iconIdx.TryGetValue(slotKey, out idx)) return idx;
            if (pendingByKey.TryGetValue(slotKey, out idx)) return idx;
            // 真实图标槽统一由后台回调批量补进 ImageList；这里只返回共享占位槽，保证任何翻页都不做逐条加图
            int ph = GetPlaceholderSlot(isDir);
            pendingByKey[slotKey] = ph;
            pendingIcons.Add(new PendingIcon { SlotKey = slotKey, Path = path, IsDir = isDir, Version = iconListVersion });
            return ph;
        }

        // 范围内部用规范 id 存储，界面显示走本地化文案；字面路径原样显示
        static string ShellPath(string id)
        {
            string profile = Environment.GetEnvironmentVariable("USERPROFILE");
            switch (id)
            {
                case "shell:Desktop": return AppData.Desktop;
                case "shell:Downloads": return Path.Combine(profile, "Downloads");
                case "shell:Documents": return Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                case "shell:Pictures": return Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
                case "shell:Music": return Environment.GetFolderPath(Environment.SpecialFolder.MyMusic);
                case "shell:Videos": return Path.Combine(profile, "Videos");
                default: return null;
            }
        }

        void RefreshScopeIcon()
        {
            if (scopeIconPic == null) return;
            Bitmap bmp = Icons.SmallIcon(ScopeIconPath(selectedScope), true);
            if (bmp != null)
            {
                if (scopeIconBmp != null) scopeIconBmp.Dispose();
                scopeIconBmp = bmp;
                scopeIconPic.Image = bmp;
            }
        }

        static string ScopeLabel(string id)        {
            switch (id)
            {
                case "thisPc": return I18n.T("scopeThisPc");
                case "shell:Desktop": return I18n.T("scopeDesktop");
                case "shell:Downloads": return I18n.T("scopeDownloads");
                case "shell:Documents": return I18n.T("scopeDocuments");
                case "shell:Pictures": return I18n.T("scopePictures");
                case "shell:Music": return I18n.T("scopeMusic");
                case "shell:Videos": return I18n.T("scopeVideos");
                default:
                    if (id.EndsWith(":\\", StringComparison.Ordinal)) return id.TrimEnd('\\');
                    if (Directory.Exists(id))
                    {
                        string n = Path.GetFileName(id.TrimEnd('\\'));
                        return n.Length > 0 ? n : id;
                    }
                    return id;
            }
        }

        // 取系统图标所用的路径/CLSID
        static string ScopeIconPath(string id)
        {
            if (id == "thisPc") return "::{20D04FE0-3AEA-1069-A2D8-08002B30309D}";
            if (id.StartsWith("shell:", StringComparison.Ordinal)) return ShellPath(id);
            return id;
        }

        List<string> ResolveScopeRoots()
        {
            List<string> roots = new List<string>();
            string sel = selectedScope;
            if (sel == "thisPc")
            {
                try
                {
                    foreach (DriveInfo dr in DriveInfo.GetDrives())
                        if (dr.DriveType == DriveType.Fixed && dr.IsReady) roots.Add(dr.Name);
                }
                catch { }
                foreach (string sh in new[] { "shell:Desktop", "shell:Downloads", "shell:Documents", "shell:Pictures", "shell:Music", "shell:Videos" })
                {
                    string p = ShellPath(sh);
                    if (!string.IsNullOrEmpty(p) && Directory.Exists(p) && !roots.Contains(p)) roots.Add(p);
                }
            }
            else if (sel.StartsWith("shell:", StringComparison.Ordinal))
            {
                string p = ShellPath(sel);
                if (!string.IsNullOrEmpty(p) && Directory.Exists(p)) roots.Add(p);
            }
            else
            {
                string root = sel;
                if (root.Length == 2 && root[1] == ':') root += "\\";
                else if (root.EndsWith(":", StringComparison.Ordinal)) root += "\\";
                roots.Add(root);
            }
            // 无论当前范围如何，始终纳入各方格目录：拖进方格的文件也能被搜到
            foreach (GridCfg g in AppData.Grids)
            {
                string gd = AppData.GridDir(g);
                if (!roots.Contains(gd)) roots.Add(gd);
            }
            return roots;
        }

        void RebuildCache() { RebuildCache(true); }

        void RebuildCache(bool clearFirst)
        {
            if (disposed) return;
            StopWatchers();
            pendingWatchers = null;
            int v = ++indexVersion;
            if (clearFirst)
            {
                lock (indexLock) { index.Clear(); indexSet.Clear(); }
                // 切换范围先清空旧的文件列表，避免后台索引期间残留上一次结果误导用户
                if (list != null) list.Items.Clear();
                page = 0;
            }
            bool silent = !clearFirst && showing;
            if (!silent)
            {
                status.Text = I18n.T("indexBusy");
                SetSearching(true);
            }
            List<string> roots = ResolveScopeRoots();
            // 盘符 / 此电脑属于宽范围：浅层遍历且最多取前 PageSize 条，避免在大盘符上全盘长时间遍历；
            // 个人目录保留较大上限，保证结果超过一页时可以正常翻页
            bool broad = selectedScope == "thisPc"
                || (!selectedScope.StartsWith("shell:", StringComparison.Ordinal) && selectedScope.Length > 1 && selectedScope[1] == ':');
            int depthLimit = broad ? 3 : MaxDepth;
            int limit = broad ? PageSize : MaxFiles;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                List<FileRec> found = new List<FileRec>();
                foreach (string r in roots) Walk(r, found, 0, depthLimit, limit);
                if (disposed || v != indexVersion) return;
                bool sameIndex = false;
                lock (indexLock)
                {
                    // 静默刷新（如再次打开搜索窗）时若索引没变化，就不重建列表，
                    // 避免列表闪一下、图标重新塞 ImageList 造成可见卡顿。
                    if (!clearFirst && index.Count == found.Count)
                    {
                        sameIndex = true;
                        foreach (FileRec rec in found)
                            if (!indexSet.Contains(rec.Path)) { sameIndex = false; break; }
                    }
                    index.Clear();
                    indexSet.Clear();
                    foreach (FileRec rec in found) { index.Add(rec); indexSet.Add(rec.Path); }
                }
                try { BeginInvoke((MethodInvoker)delegate
                {
                    if (v != indexVersion || disposed) return;
                    if (showing) StartWatchers(roots);
                    else pendingWatchers = roots;
                    if (!sameIndex) ApplyFilter();
                    if (searching) SetSearching(false);
                    if (!sameIndex && offscreenWarmed && !showing) Native.RedrawAll(Handle);
                }); }
                catch { }
            });
        }

        static bool ShouldSkipDir(string dir)
        {
            string name = Path.GetFileName(dir.TrimEnd('\\')).ToLowerInvariant();
            foreach (string s in SkipDirs) if (name == s) return true;
            return false;
        }

        FileRec NewRec(string path, bool isDir)
        {
            FileRec r = new FileRec();
            r.Path = path;
            r.IsDir = isDir;
            r.Name = Path.GetFileName(path.TrimEnd('\\'));
            try
            {
                FileInfo fi = new FileInfo(path);
                r.Created = fi.CreationTime;
                r.Modified = fi.LastWriteTime;
                r.Size = isDir ? 0 : fi.Length;
            }
            catch
            {
                r.Created = DateTime.MinValue;
                r.Modified = DateTime.MinValue;
                r.Size = 0;
            }
            return r;
        }

        static readonly string[] ExtImage = { "jpg", "jpeg", "png", "gif", "bmp", "webp", "svg", "ico", "tif", "tiff", "png" };
        static readonly string[] ExtDoc = { "doc", "docx", "xls", "xlsx", "ppt", "pptx", "pdf", "txt", "rtf", "md", "csv", "wps", "et", "dps" };
        static readonly string[] ExtVideo = { "mp4", "avi", "mkv", "mov", "wmv", "flv", "webm", "mpeg", "mpg", "m4v" };
        static readonly string[] ExtAudio = { "mp3", "wav", "flac", "aac", "ogg", "wma", "m4a", "ape" };
        static readonly string[] ExtArchive = { "zip", "rar", "7z", "tar", "gz", "bz2", "iso", "cab" };
        static readonly string[] ExtProgram = { "exe", "msi", "dll", "bat", "cmd", "com" };

        static string ExtOf(string path)
        {
            string e = Path.GetExtension(path);
            return e.StartsWith(".") ? e.Substring(1).ToLowerInvariant() : e.ToLowerInvariant();
        }

        static string CategoryOf(FileRec rec)
        {
            if (rec.IsDir) return "folder";
            string e = ExtOf(rec.Path);
            if (Array.IndexOf(ExtImage, e) >= 0) return "image";
            if (Array.IndexOf(ExtDoc, e) >= 0) return "doc";
            if (Array.IndexOf(ExtVideo, e) >= 0) return "video";
            if (Array.IndexOf(ExtAudio, e) >= 0) return "audio";
            if (Array.IndexOf(ExtArchive, e) >= 0) return "archive";
            if (Array.IndexOf(ExtProgram, e) >= 0) return "program";
            return "file";
        }

        static string FormatSize(long n)
        {
            if (n <= 0) return "";
            string[] u = { "B", "KB", "MB", "GB" };
            double v = n; int i = 0;
            while (v >= 1024 && i < u.Length - 1) { v /= 1024; i++; }
            return v.ToString(i == 0 ? "0" : "0.##") + " " + u[i];
        }

        static string HistoryFile { get { return Path.Combine(AppData.DataRoot, "search_history.txt"); } }
        static string BookmarkFile { get { return Path.Combine(AppData.DataRoot, "search_bookmarks.ini"); } }

        void LoadHistory()
        {
            history.Clear();
            try
            {
                List<string> stored = GgDb.GetList("search_history");
                if (stored.Count == 0 && File.Exists(HistoryFile))
                {
                    // 旧 search_history.txt 首次启动迁入 gege.db
                    foreach (string l in File.ReadAllLines(HistoryFile, Encoding.UTF8)) { string t = l.Trim(); if (t.Length > 0 && !history.Contains(t)) history.Add(t); }
                    if (history.Count > 0) SaveHistory();
                    GgDb.ArchiveLegacy(HistoryFile);
                    return;
                }
                foreach (string l in stored) { string t = l.Trim(); if (t.Length > 0 && !history.Contains(t)) history.Add(t); }
            }
            catch { }
        }
        void SaveHistory()
        {
            try { GgDb.SetList("search_history", history); } catch { }
        }
        void PushHistory(string term)
        {
            term = (term ?? "").Trim();
            if (term.Length == 0) return;
            history.Remove(term);
            history.Insert(0, term);
            while (history.Count > 20) history.RemoveAt(history.Count - 1);
            SaveHistory();
        }
        void LoadBookmarks()
        {
            bookmarks.Clear();
            try
            {
                List<string> stored = GgDb.GetList("search_bookmarks");
                if (stored.Count == 0 && File.Exists(BookmarkFile))
                {
                    foreach (string l in File.ReadAllLines(BookmarkFile, Encoding.UTF8))
                    {
                        string[] p = l.Split('|');
                        if (p.Length >= 4) bookmarks.Add(new Bookmark { Name = p[0], Term = p[1], Scope = p[2], Category = p[3] });
                    }
                    if (bookmarks.Count > 0) SaveBookmarks();
                    GgDb.ArchiveLegacy(BookmarkFile);
                    return;
                }
                foreach (string l in stored)
                {
                    string[] p = l.Split('|');
                    if (p.Length >= 4) bookmarks.Add(new Bookmark { Name = p[0], Term = p[1], Scope = p[2], Category = p[3] });
                }
            }
            catch { }
        }
        void SaveBookmarks()
        {
            try
            {
                List<string> lines = new List<string>();
                foreach (Bookmark b in bookmarks) lines.Add(b.Name + "|" + b.Term + "|" + b.Scope + "|" + b.Category);
                GgDb.SetList("search_bookmarks", lines);
            }
            catch { }
        }

        void Walk(string root, List<FileRec> found, int depth, int maxDepth, int limit)
        {
            if (found.Count >= limit || depth > maxDepth || !Directory.Exists(root)) return;
            try
            {
                foreach (string f in Directory.GetFiles(root))
                {
                    if (IsHiddenPath(f) || IsShortcut(f)) continue;
                    found.Add(NewRec(f, false));
                    if (found.Count >= limit) return;
                }
                foreach (string d in Directory.GetDirectories(root))
                {
                    // 已收纳到桌面的文件夹被加了隐藏属性，但搜索仍需遍历其内容；仅跳过系统排除目录
                    if (ShouldSkipDir(d)) continue;
                    found.Add(NewRec(d, true));
                    if (found.Count >= limit) return;
                    Walk(d, found, depth + 1, maxDepth, limit);
                    if (found.Count >= limit) return;
                }
            }
            catch { }
        }

        void StopWatchers()
        {
            foreach (FileSystemWatcher w in watchers)
            {
                try
                {
                    w.EnableRaisingEvents = false;
                    w.Created -= OnWatched;
                    w.Deleted -= OnWatched;
                    w.Renamed -= OnRenamed;
                    w.Changed -= OnWatched;
                    w.Dispose();
                }
                catch { }
            }
            watchers.Clear();
        }

        void StartWatchers(List<string> roots)
        {
            StopWatchers();
            foreach (string root in roots)
            {
                if (!Directory.Exists(root)) continue;
                try
                {
                    FileSystemWatcher w = new FileSystemWatcher();
                    w.Path = root;
                    w.IncludeSubdirectories = true;
                    w.NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite;
                    w.Created += OnWatched;
                    w.Deleted += OnWatched;
                    w.Renamed += OnRenamed;
                    w.Changed += OnWatched;
                    w.EnableRaisingEvents = true;
                    watchers.Add(w);
                }
                catch { }
            }
        }

        void OnWatched(object sender, FileSystemEventArgs e)
        {
            if (disposed) return;
            try
            {
                if (e.ChangeType == WatcherChangeTypes.Created)
                {
                    bool isDir = Directory.Exists(e.FullPath);
                    if (ShouldSkipDir(e.FullPath)) return;
                    if (!isDir && (IsHiddenPath(e.FullPath) || IsShortcut(e.FullPath))) return;
                    lock (indexLock)
                    {
                        if (!indexSet.Contains(e.FullPath))
                        {
                            FileRec r = NewRec(e.FullPath, isDir);
                            index.Add(r);
                            indexSet.Add(r.Path);
                        }
                    }
                    RefreshAsync();
                }
                else if (e.ChangeType == WatcherChangeTypes.Deleted)
                {
                    lock (indexLock)
                    {
                        if (indexSet.Remove(e.FullPath))
                            index.RemoveAll(delegate(FileRec r) { return string.Equals(r.Path, e.FullPath, StringComparison.OrdinalIgnoreCase); });
                    }
                    RefreshAsync();
                }
            }
            catch { }
        }

        void OnRenamed(object sender, RenamedEventArgs e)
        {
            if (disposed) return;
            try
            {
                lock (indexLock)
                {
                    if (indexSet.Remove(e.OldFullPath))
                        index.RemoveAll(delegate(FileRec r) { return string.Equals(r.Path, e.OldFullPath, StringComparison.OrdinalIgnoreCase); });
                    bool newDir = Directory.Exists(e.FullPath);
                    bool hiddenFile = !newDir && IsHiddenPath(e.FullPath);
                    if (!ShouldSkipDir(e.FullPath) && !hiddenFile && (newDir || !IsShortcut(e.FullPath)))
                    {
                        if (!indexSet.Contains(e.FullPath))
                        {
                            FileRec r = NewRec(e.FullPath, newDir);
                            index.Add(r);
                            indexSet.Add(r.Path);
                        }
                    }
                }
                RefreshAsync();
            }
            catch { }
        }

        void RefreshAsync()
        {
            if (disposed) return;
            try { BeginInvoke((MethodInvoker)delegate { deb.Stop(); deb.Start(); }); }
            catch { }
        }

        void ToggleMaximize()
        {
            if (!maximized)
            {
                restoreBounds = Bounds;
                maximized = true;
                Screen scr = Screen.FromControl(this);
                Bounds = scr.WorkingArea;
            }
            else
            {
                maximized = false;
                Bounds = restoreBounds;
            }
            if (maxLabel != null) maxLabel.Invalidate();
        }

        void SetSearching(bool on)
        {
            if (searching == on) return;
            searching = on;
            if (animTimer != null) { if (on) animTimer.Start(); else animTimer.Stop(); }
            if (mag != null) mag.Invalidate();
        }

        // 占位提示词：空文本且未聚焦时显示，聚焦即清空
        void RefreshPlaceholder()
        {
            if (phLabel == null || box == null) return;
            phLabel.Visible = box.Text.Length == 0 && !box.Focused;
        }

        // 自绘橙色光标：跟随系统光标位置，聚焦时闪烁显示
        void UpdateCaretPos()
        {
            if (box == null || caretLine == null || box.IsDisposed || caretLine.IsDisposed) return;
            if (!box.Focused) { caretLine.Visible = false; return; }
            Point p;
            if (Native.GetCaretPos(out p))
            {
                int fh = box.Font.Height;
                caretLine.Height = fh;
                int cy = (box.Height - fh) / 2;
                caretLine.Location = new Point(p.X - caretLine.Width / 2, cy);
            }
            caretLine.Visible = caretOn;
        }

        // 空闲：主题强调色（柔和琥珀金）放大镜，按图标面板尺寸水平垂直居中
        void DrawMagnifier(Graphics g)
        {
            float cx = mag.Width / 2f, cy = mag.Height / 2f;
            float r = Math.Min(mag.Width, mag.Height) / 4.5f;
            using (Pen p = new Pen(Theme.Accent, 2.4f))
            {
                g.DrawEllipse(p, cx - r, cy - r, r * 2, r * 2);
                g.DrawLine(p, cx + r * 0.7f, cy + r * 0.7f, cx + r + 5f, cy + r + 5f);
            }
        }

        // 搜索中：整个放大镜一起呼吸缩放 + 上下浮动，外圈淡环脉动扩散，整体联动而非只动手柄
        void DrawSearchMagnifier(Graphics g, int frame)
        {
            float cx = mag.Width / 2f, cy = mag.Height / 2f;
            float baseR = Math.Min(mag.Width, mag.Height) / 4.5f;
            double ph = frame * 0.55;
            float scale = 1f + (float)Math.Sin(ph) * 0.14f;
            float bob = (float)Math.Sin(ph) * 1.5f;
            float r = baseR * scale;
            float y = cy + bob;
            // 外层淡环脉动扩散
            float ringR = r + 3f + (float)((Math.Sin(ph) + 1.0) / 2.0 * 4.0);
            using (Pen op = new Pen(Color.FromArgb(70, Theme.Accent.R, Theme.Accent.G, Theme.Accent.B), 1.5f))
                g.DrawEllipse(op, cx - ringR, y - ringR, ringR * 2, ringR * 2);
            using (Pen p = new Pen(Theme.Accent, 2.4f))
            {
                g.DrawEllipse(p, cx - r, y - r, r * 2, r * 2);
                g.DrawLine(p, cx + r * 0.7f, y + r * 0.7f, cx + r + 5f, y + r + 5f);
            }
        }

        void DoSearch() { ApplyFilter(); }

        static readonly char[] WordSep = { ' ', '.', '\\', '/', '_', '-', '(', ')', '[', ']', ',', ';', ':', '#', '@', '+', '~', '!' };

        bool MatchText(string target, string tok)
        {
            if (target == null || tok == null) return false;
            StringComparison cmp = matchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
            if (wholeWord)
            {
                foreach (string w in target.Split(WordSep))
                    if (w.Equals(tok, cmp)) return true;
                return false;
            }
            return target.IndexOf(tok, cmp) >= 0;
        }

        bool MatchRec(FileRec rec, List<string> include, List<string> exclude)
        {
            string target = matchPath ? rec.Path : rec.Name;
            foreach (string t in include) if (!MatchText(target, t)) return false;
            foreach (string t in exclude) if (MatchText(target, t)) return false;
            return true;
        }

        // 表头 3 个箭头占位同时写入小/大两个 ImageList，保证 AddIcon 分配的下标在两种视图里一致。
        // 图标视图若只在 largeIcons 放文件图标（从 0 开始），而 ListViewItem.ImageIndex 从 3 开始，
        // comctl32 按越界大图标下标取图会直接访问冲突崩溃（真机反馈「点图标模式直接崩」）。
        void AddHeaderArrowSlots()
        {
            smallIcons.Images.Add(ArrowBmp(true, true));
            smallIcons.Images.Add(ArrowBmp(false, true));
            smallIcons.Images.Add(ArrowBmp(true, false));
            largeIcons.Images.Add(ArrowBmp(true, true));
            largeIcons.Images.Add(ArrowBmp(false, true));
            largeIcons.Images.Add(ArrowBmp(true, false));
        }

        void ApplyFilter()
        {
            // 查询/范围/排序/过滤条件变化时才全量扫描并排序；翻页只切 results 的当前页切片。
            List<FileRec> snapshot;
            lock (indexLock) snapshot = new List<FileRec>(index);
            results.Clear();
            // 解析查询：空格分隔多词 AND，! 开头为排除词；支持匹配路径/大小写/全字
            List<string> include = new List<string>(), exclude = new List<string>();
            string raw = box == null ? "" : box.Text.Trim();
            foreach (string tok in raw.Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (tok.StartsWith("!")) { if (tok.Length > 1) exclude.Add(tok.Substring(1)); }
                else include.Add(tok);
            }
            foreach (FileRec rec in snapshot)
            {
                if (category != "all" && CategoryOf(rec) != category) continue;
                if (!MatchRec(rec, include, exclude)) continue;
                results.Add(rec);
            }
            // 排序：文件夹优先；再按当前点击的列（名称/地址/创建时间/修改时间）正序或倒序
            int dirSign = sortAsc ? 1 : -1;
            results.Sort(delegate(FileRec a, FileRec b)
            {
                int d = (b.IsDir ? 1 : 0) - (a.IsDir ? 1 : 0);
                if (d != 0) return d;
                int n;
                switch (sortCol)
                {
                    case 1:
                        n = string.Compare(a.Path, b.Path, StringComparison.OrdinalIgnoreCase);
                        break;
                    case 2:
                        n = a.Created.Ticks.CompareTo(b.Created.Ticks);
                        break;
                    case 3:
                        n = a.Modified.Ticks.CompareTo(b.Modified.Ticks);
                        break;
                    case 4:
                        n = a.Size.CompareTo(b.Size);
                        break;
                    default:
                        n = string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
                        if (n != 0) break;
                        n = string.Compare(Path.GetExtension(a.Path), Path.GetExtension(b.Path), StringComparison.OrdinalIgnoreCase);
                        break;
                }
                return n * dirSign;
            });
            RenderPage(true);
            StartIconPrefetch();
        }

        // 后台按页序预热所有结果的图标缓存，用户翻到后续页时不再在 UI 线程现场提取上百个图标
        void StartIconPrefetch()
        {
            int v = ++iconPrefetchVersion;
            int sw = smallIcons.ImageSize.Width, lw = largeIcons.ImageSize.Width;
            List<FileRec> snapshot = new List<FileRec>(results);
            if (snapshot.Count == 0) return;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    int total = snapshot.Count;
                    int pages = (total + PageSize - 1) / PageSize;
                    for (int p = 0; p < pages; p++)
                    {
                        if (disposed || v != iconPrefetchVersion) return;
                        int s = p * PageSize;
                        int e = Math.Min(total, s + PageSize);
                        int batchStart = s;
                        for (int i = s; i < e; i++)
                        {
                            if (disposed || v != iconPrefetchVersion) return;
                            FileRec rec = snapshot[i];
                            try
                            {
                                Icons.GetSized(rec.Path, rec.IsDir, sw);
                                Icons.GetSized(rec.Path, rec.IsDir, lw);
                            }
                            catch { }
                            if (((i - s) & 3) == 3)
                            {
                                QueuePrefetchBatch(v, snapshot, batchStart, i + 1);
                                batchStart = i + 1;
                            }
                        }
                        if (batchStart < e) QueuePrefetchBatch(v, snapshot, batchStart, e);
                    }
                }
                catch { }
            });
        }

        void ShowPage()
        {
            RenderPage(false);
        }

        void QueuePrefetchBatch(int v, List<FileRec> snapshot, int from, int to)
        {
            try
            {
                if (disposed || IsDisposed || !IsHandleCreated) return;
                BeginInvoke((MethodInvoker)delegate
                {
                    if (disposed || v != iconPrefetchVersion) return;
                    // 1) 当前页还在占位状态的图标就地替换成真实图标
                    RefreshLoadedIcons();
                    // 2) 后续页的图标趁用户看当前页时提前塞进 ImageList，翻页时只换列表条目、完全不用再加图
                    PreloadIcons(snapshot, from, to);
                });
            }
            catch { }
        }

        void PreloadIcons(List<FileRec> snapshot, int from, int to)
        {
            if (disposed || IsDisposed) return;
            int sw = smallIcons.ImageSize.Width, lw = largeIcons.ImageSize.Width;
            int end = Math.Min(to, snapshot.Count);
            bool added = false;
            for (int i = from; i < end; i++)
            {
                FileRec rec = snapshot[i];
                bool isDir = rec.IsDir;
                string slotKey = IconSlotKey(rec.Path, isDir);
                int existing;
                if (iconIdx.TryGetValue(slotKey, out existing)) continue;
                // 当前页正在等它的（占位槽）留给 RefreshLoadedIcons 统一解析
                if (pendingByKey.ContainsKey(slotKey)) continue;
                Bitmap sb = null, lb = null;
                if (!Icons.TryGetSizedCached(rec.Path, isDir, sw, out sb) || !Icons.TryGetSizedCached(rec.Path, isDir, lw, out lb)) continue;
                if (sb == null || lb == null) continue;
                if (AddIconSlot(slotKey, sb, lb) >= 0) added = true;
            }
            if (added && list != null && !disposed && !IsDisposed)
            {
                try { SyncCurrentPageIcons(); } catch { }
            }
        }

        // 后台把已提取好的真实图标追加到真实槽并更新当前页引用；占位槽本身不再改动，避免销毁 ListView 正在用的图像
        void SyncCurrentPageIcons()
        {
            if (list == null || list.IsDisposed) return;
            for (int i = 0; i < list.Items.Count; i++)
            {
                ListViewItem it = list.Items[i];
                string p = it.Tag as string;
                if (string.IsNullOrEmpty(p)) continue;
                bool isDir = false;
                pageDirFlags.TryGetValue(p, out isDir);
                int idx;
                if (iconIdx.TryGetValue(IconSlotKey(p, isDir), out idx))
                {
                    if (it.ImageIndex != idx) it.ImageIndex = idx;
                }
            }
        }

        void RefreshLoadedIcons()
        {
            if (pendingIcons.Count == 0) return;
            int sw = smallIcons.ImageSize.Width, lw = largeIcons.ImageSize.Width;
            bool changed = false;
            for (int i = pendingIcons.Count - 1; i >= 0; i--)
            {
                PendingIcon p = pendingIcons[i];
                if (p.Version != iconListVersion) { pendingIcons.RemoveAt(i); continue; }
                int idx;
                if (iconIdx.TryGetValue(p.SlotKey, out idx))
                {
                    pendingIcons.RemoveAt(i);
                    pendingByKey.Remove(p.SlotKey);
                    changed = true;
                    continue;
                }
                Bitmap sb = null, lb = null;
                if (Icons.TryGetSizedCached(p.Path, p.IsDir, sw, out sb) && Icons.TryGetSizedCached(p.Path, p.IsDir, lw, out lb) && sb != null && lb != null)
                {
                    if (AddIconSlot(p.SlotKey, sb, lb) >= 0)
                    {
                        pendingIcons.RemoveAt(i);
                        pendingByKey.Remove(p.SlotKey);
                        changed = true;
                    }
                }
            }
            if (changed && list != null && !disposed && !IsDisposed)
            {
                try { SyncCurrentPageIcons(); list.Invalidate(); } catch { }
            }
        }

        void RenderPage(bool resetIcons)
        {
            int total = results.Count;
            int pages = Math.Max(1, (total + PageSize - 1) / PageSize);
            if (page >= pages) page = pages - 1;
            if (page < 0) page = 0;
            int start = page * PageSize;
            int end = Math.Min(total, start + PageSize);
            // suspend 原生重绘，避免在清空/重建 ImageList 与列表项的过程中
            // comctl32 在 WndProc 里读到半更新状态而崩溃（自测#19）
            bool redrawOff = list.IsHandleCreated;
            if (redrawOff) Native.SendMessage(list.Handle, 0x000B, IntPtr.Zero, IntPtr.Zero); // WM_SETREDRAW=false
            HideNativeListScrollBars();
            list.BeginUpdate();
            try
            {
                if (resetIcons)
                {
                    list.Items.Clear();
                    iconIdx.Clear();
                    pendingIcons.Clear();
                    pendingByKey.Clear();
                    phFolderIdx = phFileIdx = -1;
                    iconListVersion++;
                    // 先在控件仍持有时解绑 ImageList，再清空/重建，最后绑定回去。
                    // 直接在绑定状态下 Clear 会让 comctl32 缓存的 HIMAGELIST 句柄失效，
                    // 重绘时按旧句柄取图触发原生 AccessViolation（自测#19 真机复现）。
                    list.SmallImageList = null;
                    list.LargeImageList = null;
                    smallIcons.Images.Clear();
                    largeIcons.Images.Clear();
                    AddHeaderArrowSlots();
                }
                else
                {
                    // 翻页只换当前页条目，保留已绑定的 ImageList 与已加载图标，避免每页重复清空重建
                    list.Items.Clear();
                }
                pageDirFlags.Clear();
                for (int i = start; i < end; i++)
                {
                    FileRec rec = results[i];
                    pageDirFlags[rec.Path] = rec.IsDir;
                    ListViewItem it = new ListViewItem(rec.Name);
                    it.SubItems.Add(rec.Path);
                    it.SubItems.Add(rec.Created == DateTime.MinValue ? "" : rec.Created.ToString("yyyy-MM-dd HH:mm"));
                    it.SubItems.Add(rec.Modified == DateTime.MinValue ? "" : rec.Modified.ToString("yyyy-MM-dd HH:mm"));
                    it.SubItems.Add(FormatSize(rec.Size));
                    it.ImageIndex = AddIcon(rec.Path, rec.IsDir);
                    it.Tag = rec.Path;
                    list.Items.Add(it);
                }
                if (resetIcons)
                {
                    list.SmallImageList = smallIcons;
                    list.LargeImageList = largeIcons;
                }
                HideNativeListScrollBars();
            }
            finally
            {
                list.EndUpdate();
                if (redrawOff)
                {
                    Native.SendMessage(list.Handle, 0x000B, new IntPtr(1), IntPtr.Zero); // WM_SETREDRAW=true
                    list.Invalidate();
                }
            }
            bool multi = pages > 1;
            prevBtn.Enabled = nextBtn.Enabled = multi;
            prevBtn.ForeColor = prevBtn.Enabled ? Theme.Text : Theme.Hint;
            nextBtn.ForeColor = nextBtn.Enabled ? Theme.Text : Theme.Hint;
            totalPages = pages;
            prevBtn.Visible = nextBtn.Visible = pageLabel.Visible = multi;
            pageLabel.Text = multi ? (page + 1) + "/" + pages : "";
            if (pageBox != null)
            {
                bool showBox = pages > 2;
                if (pageWrap != null) pageWrap.Visible = showBox;
                pageBox.Visible = showBox;
                pageBox.Text = multi ? (page + 1).ToString() : "";
            }
            string countText = I18n.F("itemsCount", total);
            if (multi) countText += AppData.Lang == "en" ? "  ·  Tab / ← → ↑ ↓ flip pages" : "  ·  Tab / ← → ↑ ↓ 翻页";
            status.Text = countText;
            if (resetIcons)
            {
                // 输入关键字且结果超过一页时，弹窗提示使用右下角分页（同一关键字只提示一次）
                string q = box == null ? "" : box.Text.Trim();
                if (q.Length > 0 && total > PageSize)
                {
                    if (warnedQuery != q)
                    {
                        warnedQuery = q;
                        MsgBox.Show(this, I18n.T("overLimitHint"), I18n.T("searchTitle"),
                            MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                }
                else
                {
                    warnedQuery = "";
                }
            }
            if (emptyLab != null)
            {
                emptyLab.Bounds = listHost != null ? listHost.Bounds : list.Bounds;
                emptyLab.Visible = list.Items.Count == 0;
                emptyLab.BringToFront();
            }
            if (list.Items.Count > 0) list.SelectedIndices.Add(0);
            UpdateStatusSelection();
            if (resetIcons)
            {
                ApplyColumnWidths();
                RefreshHeaderArrows();
                ApplyIconSpacing();
            }
            SyncListScroll();
        }

        void ApplyColumnWidths()
        {
            if (list == null || list.View != View.Details || list.Columns.Count < 5) return;
            int w = listHost != null ? listHost.ClientSize.Width : list.ClientSize.Width;
            if (w <= 0) w = list.Width;
            if (w <= 0) return;
            int avail = w;   // 列宽铺满宿主可见宽度，避免表头右侧露出 1px 白色余边
            int[] ratios = { 23, 34, 16, 17, 10 };
            int minW = Dpi.S(46);
            int used = 0;
            for (int i = 0; i < 4; i++)
            {
                int cw = Math.Max(minW, avail * ratios[i] / 100);
                list.Columns[i].Width = cw;
                used += cw;
            }
            list.Columns[4].Width = Math.Max(Dpi.S(52), avail - used);
        }

        void FlipPage(int delta)
        {
            if (totalPages <= 1 || delta == 0) return;
            int np = page + delta;
            if (np < 0) np = totalPages - 1;
            else if (np >= totalPages) np = 0;
            if (np == page) return;
            page = np;
            ShowPage();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            Keys code = keyData & Keys.KeyCode;
            Keys mods = keyData & Keys.Modifiers;
            bool shiftOnly = mods == Keys.Shift;
            bool noMod = mods == Keys.None;
            if (mods == Keys.Control && code == Keys.A && list != null && list.Focused)
            {
                SelectAllOnPage();
                return true;
            }
            if (totalPages > 1)
            {
                if ((noMod || shiftOnly) && code == Keys.Tab)
                {
                    FlipPage(shiftOnly ? -1 : 1);
                    return true;
                }
                if (noMod && (code == Keys.Down || code == Keys.Right))
                {
                    FlipPage(1);
                    return true;
                }
                if (noMod && (code == Keys.Up || code == Keys.Left))
                {
                    FlipPage(-1);
                    return true;
                }
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        void LayoutListScroll()
        {
            if (listHost != null && list != null)
            {
                listHost.SetBounds(Dpi.S(16), Dpi.S(126), ClientSize.Width - Dpi.S(48), ClientSize.Height - Dpi.S(154));
                listHost.BackColor = Theme.RowBg;
                list.SetBounds(0, 0, listHost.Width + Dpi.S(64), listHost.Height);
            }
            if (list == null || listScroll == null) return;
            listScroll.SetBounds(
                ClientSize.Width - Dpi.S(32),
                Dpi.S(126),
                Dpi.S(12),
                Math.Max(0, ClientSize.Height - Dpi.S(154)));
            listScroll.BackColor = Color.Transparent;
        }

        void HideNativeListScrollBars()
        {
            if (list == null || !list.IsHandleCreated) return;
            Native.ShowScrollBar(list.Handle, 0, false);
            Native.ShowScrollBar(list.Handle, 1, false);
        }

        void ScrollListToTop(int idx)
        {
            if (list == null || list.Items.Count == 0) return;
            if (idx < 0) idx = 0;
            if (idx >= list.Items.Count) idx = list.Items.Count - 1;
            try { list.TopItem = list.Items[idx]; } catch { }
            HideNativeListScrollBars();
        }

        // 图标视图（LargeIcon）不支持 TopItem，改用原生滚动位置：LVM_SCROLL 按像素增量滚动，
        // GetScrollInfo(SB_VERT) 读取/同步滚动范围与当前位置；滑条 Value 在此模式下即像素偏移。
        const int LVM_SCROLL = 0x1014;
        const int SB_VERT = 1;
        const uint SIF_RANGE = 0x1, SIF_PAGE = 0x2, SIF_POS = 0x4;

        bool GetIconScrollInfo(out Native.SCROLLINFO si, out int maxPos)
        {
            si = new Native.SCROLLINFO();
            si.cbSize = (uint)Marshal.SizeOf(typeof(Native.SCROLLINFO));
            si.fMask = SIF_RANGE | SIF_PAGE | SIF_POS;
            maxPos = 0;
            if (list == null || !list.IsHandleCreated) return false;
            if (!Native.GetScrollInfo(list.Handle, SB_VERT, ref si)) return false;
            maxPos = Math.Max(si.nMin, si.nMax - (int)si.nPage + 1);
            return true;
        }

        void ScrollIconViewTo(int pos)
        {
            Native.SCROLLINFO si; int maxPos;
            if (!GetIconScrollInfo(out si, out maxPos)) return;
            if (pos < si.nMin) pos = si.nMin;
            else if (pos > maxPos) pos = maxPos;
            int delta = pos - si.nPos;
            if (delta != 0) Native.SendMessage(list.Handle, LVM_SCROLL, IntPtr.Zero, new IntPtr(delta));
            HideNativeListScrollBars();
        }

        void SyncListScroll()
        {
            if (list == null || listScroll == null || disposed || IsDisposed) return;
            if (!list.IsHandleCreated) return;
            HideNativeListScrollBars();
            int total = list.Items.Count;
            if (total == 0)
            {
                if (listScroll.Visible) listScroll.Visible = false;
                return;
            }
            int perPage;
            if (list.View == View.Details)
            {
                perPage = (int)Native.SendMessage(list.Handle, 0x1028, IntPtr.Zero, IntPtr.Zero);
                if (perPage <= 0) perPage = Math.Max(1, (list.ClientSize.Height - Dpi.S(24)) / Math.Max(1, Dpi.S(24)));
                if (total <= perPage)
                {
                    if (listScroll.Visible) listScroll.Visible = false;
                    return;
                }
                LayoutListScroll();
                if (!listScroll.Visible)
                {
                    listScroll.Visible = true;
                    listScroll.BringToFront();
                }
                int top = 0;
                try { if (list.TopItem != null) top = list.TopItem.Index; } catch { top = 0; }
                int maxTop = Math.Max(0, total - perPage);
                if (top < 0) top = 0;
                else if (top > maxTop) top = maxTop;
                syncingListScroll = true;
                listScroll.Minimum = 0;
                listScroll.LargeChange = perPage;
                listScroll.Maximum = total - 1;
                listScroll.SetValueSilent(top);
                syncingListScroll = false;
                listScroll.Invalidate();
                return;
            }
            // 图标视图：滑条绑定原生像素滚动范围/位置（TopItem 在 LargeIcon 下会抛异常，不能用来滚动或同步）
            Native.SCROLLINFO si; int maxPos;
            if (!GetIconScrollInfo(out si, out maxPos))
            {
                if (listScroll.Visible) listScroll.Visible = false;
                return;
            }
            if (maxPos <= si.nMin)
            {
                if (listScroll.Visible) listScroll.Visible = false;
                return;
            }
            LayoutListScroll();
            if (!listScroll.Visible)
            {
                listScroll.Visible = true;
                listScroll.BringToFront();
            }
            int pos = Math.Max(si.nMin, Math.Min(maxPos, si.nPos));
            syncingListScroll = true;
            listScroll.Minimum = si.nMin;
            listScroll.LargeChange = Math.Max(1, (int)si.nPage);
            listScroll.Maximum = si.nMax;
            listScroll.SetValueSilent(pos);
            syncingListScroll = false;
            listScroll.Invalidate();
        }

        // ListView 去掉了原生 WS_VSCROLL，系统不再替它处理滚轮；这里统一拦截文件区域（列表 + 细滑条）上的滚轮消息，
// 不依赖焦点在哪（搜索框输入中也能直接滚列表），列表视图按行移动 TopItem，图标视图按行像素走 LVM_SCROLL。
        public bool PreFilterMessage(ref Message m)
        {
            if (m.Msg != 0x020A) return false;   // WM_MOUSEWHEEL
            if (disposed || IsDisposed || !showing || !Visible) return false;
            if (list == null || listHost == null || !list.IsHandleCreated) return false;
            try
            {
                long lp = m.LParam.ToInt64();
                Point sp = new Point((short)(lp & 0xFFFF), (short)((lp >> 16) & 0xFFFF));
                Rectangle hostScreen = listHost.RectangleToScreen(listHost.ClientRectangle);
                if (!hostScreen.Contains(sp))
                {
                    if (listScroll == null || !listScroll.Visible || !listScroll.RectangleToScreen(listScroll.ClientRectangle).Contains(sp))
                        return false;
                }
                int delta = (short)((long)m.WParam.ToInt64() >> 16);
                if (delta == 0) return false;
                if ((wheelAccum > 0 && delta < 0) || (wheelAccum < 0 && delta > 0)) wheelAccum = 0;
                wheelAccum += delta;
                int notches = wheelAccum / 120;
                if (notches == 0) return true;
                wheelAccum -= notches * 120;
                WheelScrollList(notches);
                return true;
            }
            catch { return false; }
        }

        void WheelScrollList(int notches)
        {
            if (list == null || list.Items.Count == 0 || notches == 0) return;
            int lines = SystemInformation.MouseWheelScrollLines;
            if (notches > 0)
            {
                // 滚轮向上：回到更靠前的内容
                if (list.View == View.LargeIcon)
                {
                    Native.SCROLLINFO si; int maxPos;
                    if (!GetIconScrollInfo(out si, out maxPos)) return;
                    int h = listHost != null ? listHost.ClientSize.Height : list.ClientSize.Height;
                    int cy = Math.Max(Dpi.S(76), h / Math.Max(1, IconRows));
                    int rows = lines <= 0 ? IconRows : Math.Max(1, Math.Min(IconRows, lines));
                    ScrollIconViewTo(si.nPos - notches * rows * cy);
                    SyncListScroll();
                }
                else
                {
                    int perPage = (int)Native.SendMessage(list.Handle, 0x1028, IntPtr.Zero, IntPtr.Zero);
                    if (perPage <= 0) perPage = Math.Max(1, (list.ClientSize.Height - Dpi.S(24)) / Math.Max(1, Dpi.S(24)));
                    int rows = lines <= 0 ? perPage : Math.Max(1, Math.Min(perPage, lines));
                    int top = 0;
                    try { if (list.TopItem != null) top = list.TopItem.Index; } catch { top = 0; }
                    ScrollListToTop(top - notches * rows);
                    SyncListScroll();
                }
                return;
            }
            int down = -notches;
            if (list.View == View.LargeIcon)
            {
                Native.SCROLLINFO si; int maxPos;
                if (!GetIconScrollInfo(out si, out maxPos)) return;
                int h = listHost != null ? listHost.ClientSize.Height : list.ClientSize.Height;
                int cy = Math.Max(Dpi.S(76), h / Math.Max(1, IconRows));
                int rows = lines <= 0 ? IconRows : Math.Max(1, Math.Min(IconRows, lines));
                ScrollIconViewTo(si.nPos + down * rows * cy);
                SyncListScroll();
            }
            else
            {
                int perPage = (int)Native.SendMessage(list.Handle, 0x1028, IntPtr.Zero, IntPtr.Zero);
                if (perPage <= 0) perPage = Math.Max(1, (list.ClientSize.Height - Dpi.S(24)) / Math.Max(1, Dpi.S(24)));
                int rows = lines <= 0 ? perPage : Math.Max(1, Math.Min(perPage, lines));
                int top = 0;
                try { if (list.TopItem != null) top = list.TopItem.Index; } catch { top = 0; }
                ScrollListToTop(top + down * rows);
                SyncListScroll();
            }
        }

        void JumpToPage()
        {
            if (pageBox == null || jumpingPage) return;
            int v;
            if (!int.TryParse(pageBox.Text.Trim(), out v)) { pageBox.Text = ""; return; }
            if (v < 1) v = 1;
            if (v > totalPages) v = totalPages;
            jumpingPage = true;
            page = v - 1;
            ShowPage();
            jumpingPage = false;
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            SuspendLayout();
            Region old = Region;
            using (GraphicsPath gp = Round(new Rectangle(0, 0, Width, Height), Dpi.S(16)))
                Region = new Region(gp);
            if (old != null) { old.Dispose(); old = null; }
            if (list != null)
            {
                LayoutListScroll();
                ApplyColumnWidths();
                ApplyIconSpacing();
            }
            if (emptyLab != null) emptyLab.Bounds = listHost != null ? listHost.Bounds : list.Bounds;
            if (boxWrap != null)
                boxWrap.SetBounds(Dpi.S(184), Dpi.S(84), ClientSize.Width - Dpi.S(200), Dpi.S(34));
            if (box != null)
                box.SetBounds(Dpi.S(32), Dpi.S(8), boxWrap.Width - Dpi.S(38), boxWrap.Height - Dpi.S(16));
            if (phLabel != null)
                phLabel.SetBounds(box.Left, box.Top, box.Width, box.Height);
            if (statusBar != null)
                statusBar.SetBounds(0, ClientSize.Height - Dpi.S(28), ClientSize.Width, Dpi.S(28));
            if (status != null)
                status.SetBounds(Dpi.S(14), 0, ClientSize.Width - Dpi.S(230), Dpi.S(28));
            if (prevBtn != null)
            {
                prevBtn.SetBounds(ClientSize.Width - Dpi.S(126), 0, Dpi.S(28), Dpi.S(28));
                pageLabel.SetBounds(ClientSize.Width - Dpi.S(94), 0, Dpi.S(48), Dpi.S(28));
                nextBtn.SetBounds(ClientSize.Width - Dpi.S(42), 0, Dpi.S(28), Dpi.S(28));
                if (pageWrap != null)
                    pageWrap.SetBounds(ClientSize.Width - Dpi.S(180), Dpi.S(5), Dpi.S(44), Dpi.S(18));
                if (pageBox != null && pageWrap != null)
                    pageBox.SetBounds(2, 2, pageWrap.Width - 5, pageWrap.Height - 5);
            }
            if (grip != null)
            {
                grip.SetBounds(ClientSize.Width - Dpi.S(22), ClientSize.Height - Dpi.S(22), Dpi.S(18), Dpi.S(18));
                grip.BringToFront();
            }
            if (bar != null)
                bar.SetBounds(0, 0, ClientSize.Width, Dpi.S(40));
            if (toolBar != null)
                toolBar.SetBounds(0, Dpi.S(40), ClientSize.Width, Dpi.S(36));
            if (closeLabel != null)
            {
                closeLabel.SetBounds(ClientSize.Width - Dpi.S(40), Dpi.S(6), Dpi.S(28), Dpi.S(28));
                closeLabel.BringToFront();
            }
            if (maxLabel != null)
            {
                maxLabel.SetBounds(ClientSize.Width - Dpi.S(74), Dpi.S(6), Dpi.S(28), Dpi.S(28));
                maxLabel.BringToFront();
            }
            if (minLabel != null)
            {
                minLabel.SetBounds(ClientSize.Width - Dpi.S(108), Dpi.S(6), Dpi.S(28), Dpi.S(28));
                minLabel.BringToFront();
            }
            ResumeLayout(true);
        }

        protected override void WndProc(ref Message m)
        {
            const int WM_ERASEBKGND = 0x14;
            if (m.Msg == WM_ERASEBKGND) { m.Result = (IntPtr)1; return; }
            base.WndProc(ref m);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath gp = Round(new Rectangle(0, 0, Width - 1, Height - 1), Dpi.S(16)))
            using (Pen pen = new Pen(Color.FromArgb(90, Theme.Hint.R, Theme.Hint.G, Theme.Hint.B), Math.Max(1f, Dpi.S(1))))
                e.Graphics.DrawPath(pen, gp);
        }

        public static GraphicsPath Round(Rectangle r, int rad)
        {
            GraphicsPath p = new GraphicsPath();
            int d = Math.Max(2, rad * 2);
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        static bool IsShortcut(string p)
        {
            string e = Path.GetExtension(p).ToLower();
            return e == ".lnk" || e == ".url";
        }

        static IEnumerable<string> SafeFiles(string root)
        {
            List<string> list = new List<string>();
            try
            {
                foreach (string f in Directory.GetFiles(root))
                    if (!IsHiddenPath(f)) list.Add(f);
                foreach (string d in Directory.GetDirectories(root))
                {
                    if (IsHiddenPath(d)) continue;
                    try { foreach (string f in Directory.GetFiles(d)) if (!IsHiddenPath(f)) list.Add(f); } catch { }
                }
            }
            catch { }
            return list;
        }

        static bool IsHiddenPath(string p)
        {
            try { return (File.GetAttributes(p) & FileAttributes.Hidden) != 0; } catch { return false; }
        }

        string Shorten(string p)
        {
            if (p.StartsWith(AppData.DataRoot, StringComparison.OrdinalIgnoreCase)) return I18n.T("scopeGrids") + ": " + p.Substring(AppData.DataRoot.Length).TrimStart('\\');
            if (p.StartsWith(AppData.Desktop, StringComparison.OrdinalIgnoreCase)) return I18n.T("scopeDesktop") + p.Substring(AppData.Desktop.Length);
            return p;
        }

        List<string> GetSelectedPaths()
        {
            List<string> paths = new List<string>();
            if (list == null) return paths;
            foreach (ListViewItem it in list.SelectedItems)
            {
                string p = it.Tag as string;
                if (!string.IsNullOrEmpty(p)) paths.Add(p);
            }
            return paths;
        }

        void OpenPath(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            try { Process.Start(path); } catch (Exception ex) { MsgBox.Show(I18n.T("cannotOpen") + ex.Message); }
        }

        void OpenSelected()
        {
            List<string> paths = GetSelectedPaths();
            for (int i = 0; i < paths.Count; i++) OpenPath(paths[i]);
        }

        void ShowInExplorer()
        {
            List<string> paths = GetSelectedPaths();
            if (paths.Count == 0) return;
            try { AppData.ShowInExplorer(paths[0]); } catch { }
        }

        void CopySelectedPaths()
        {
            List<string> paths = GetSelectedPaths();
            if (paths.Count == 0) return;
            try { Clipboard.SetText(string.Join("\r\n", paths.ToArray())); } catch { }
        }

        void SelectAllOnPage()
        {
            if (list == null || list.Items.Count == 0) return;
            list.BeginUpdate();
            try
            {
                foreach (ListViewItem it in list.Items) it.Selected = true;
            }
            finally { list.EndUpdate(); UpdateStatusSelection(); }
        }

        void UpdateStatusSelection()
        {
            if (status == null) return;
            int sel = list == null ? 0 : list.SelectedItems.Count;
            status.Text = sel > 1 ? statusBaseText + "  ·  " + I18n.F("searchSelectedCount", sel) : statusBaseText;
        }

        // 启动后在空闲时提前建好窗口与索引/图标缓存，并在最终位置以全透明状态完成首帧绘制；
        // 真正唤起时只把透明度切回 1，DWM 直接呈现画好的完整窗口，不再出现马赛克过渡。
        protected override bool ShowWithoutActivation { get { return offscreenWarmed; } }
        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                // WS_EX_LAYERED：常驻预热时透明显示，由 SetLayeredWindowAttributes 控制显隐
                cp.ExStyle |= 0x00080000;
                return cp;
            }
        }

        static Point CenterLocation(int w, int h)
        {
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            int cx = wa.X + (wa.Width - w) / 2;
            int cy = wa.Y + (wa.Height - h) / 2;
            return new Point(Math.Max(wa.X, cx), Math.Max(wa.Y, cy));
        }

        void ForceCreateControlTree()
        {
            try
            {
                System.Reflection.MethodInfo m = typeof(Control).GetMethod(
                    "CreateControl",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic,
                    null, new Type[] { typeof(bool) }, null);
                if (m != null) m.Invoke(this, new object[] { true });
                else CreateHandle();
            }
            catch
            {
                if (!IsHandleCreated) { try { CreateHandle(); } catch { } }
            }
        }

        public void PrepareForOpen()
        {
            if (disposed || IsDisposed) return;
            if (!IsHandleCreated) ForceCreateControlTree();
            EnsurePrepared();
            if (!offscreenWarmed)
            {
                offscreenWarmed = true;
                try
                {
                    StartPosition = FormStartPosition.Manual;
                    Location = CenterLocation(Width, Height);
                    if (IsHandleCreated) Native.SetWindowAlpha(Handle, 0);   // 全透明常驻最终位置，先把首帧完整画好
                    if (IsHandleCreated) Native.SetClickThrough(Handle, true);
                    Show();        // ShowWithoutActivation：不抢焦点、不激活、不进 Alt+Tab
                    if (IsHandleCreated)
                    {
                        Native.TaskbarTab(Handle, false);   // 预热期间从任务栏移除
                        Native.RedrawAll(Handle);
                    }
                }
                catch { }
            }
        }

        void EnsurePrepared()
        {
            if (prepared || disposed || IsDisposed) return;
            prepared = true;
            try { LoadHistory(); } catch { }
            try { LoadBookmarks(); } catch { }
            RebuildCache(false);
        }

        bool ResetForOpen()
        {
            bool rebuilt = false;
            if (deb != null) deb.Stop();
            if (box != null && box.Text.Length > 0)
            {
                box.Text = "";
                if (deb != null) deb.Stop();
                if (index.Count > 0) { ApplyFilter(); rebuilt = true; }
            }
            if (rebuilt) needsRepaintOnOpen = true;
            page = 0;
            RefreshPlaceholder();
            return rebuilt;
        }

        void PrepareForHide()
        {
            // 取消尚未完成的索引刷新，避免窗口隐藏后后台回调继续重建列表
            if (searching) { indexVersion++; SetSearching(false); }
            needsRefresh = true;
            if (caretTimer != null) caretTimer.Stop();
            if (animTimer != null) animTimer.Stop();
            if (deb != null) deb.Stop();
            if (listScrollTimer != null) listScrollTimer.Stop();
            StopWatchers();
            pendingWatchers = null;
            HideScopeMenu();
            if (caretLine != null) caretLine.Visible = false;
            boxFocused = false;
            showing = false;
            if (IsHandleCreated)
            {
                // 先切成全透明并鼠标穿透，再恢复最大化/最小化，所有重排重绘都发生在不可见状态
                Native.SetWindowAlpha(Handle, 0);
                Native.SetClickThrough(Handle, true);
                Native.TaskbarTab(Handle, false);
            }
            if (maximized) { try { ToggleMaximize(); } catch { } needsRepaintOnOpen = true; }
            if (WindowState == FormWindowState.Minimized)
            {
                WindowState = FormWindowState.Normal;
                needsRepaintOnOpen = true;
            }
            if (!offscreenWarmed)
            {
                Hide();
            }
        }

        // 复用同一个常驻最终位置的全透明已绘制窗口：每次唤起只是把透明度切回 1 + 前置，
        // 不再 new SearchForm、不移窗、也不会经历首次 Show 时控件逐块绘制的马赛克过程。
        public void OpenForSearch()
        {
            if (disposed || IsDisposed) return;
            try { PrepareForOpen(); } catch { }
            bool firstOpen = !openedOnce;
            openedOnce = true;
            showing = true;
            bool rebuilt = ResetForOpen();
            if (WindowState == FormWindowState.Minimized)
            {
                WindowState = FormWindowState.Normal;
                needsRepaintOnOpen = true;
            }
            if (offscreenWarmed)
            {
                Native.SetClickThrough(Handle, false);
                Native.TaskbarTab(Handle, true);
                // 只有在内容确实变过时，才趁全透明同步重画一遍；常规唤起零重绘，只切透明度
                if (needsRepaintOnOpen)
                {
                    needsRepaintOnOpen = false;
                    Native.RedrawAll(Handle);
                }
                Native.SetWindowAlpha(Handle, 255);
            }
            else if (!Visible)
            {
                Show();
            }
            if (pendingWatchers != null)
            {
                List<string> roots = pendingWatchers;
                pendingWatchers = null;
                try { StartWatchers(roots); } catch { }
            }
            if (listScrollTimer != null) listScrollTimer.Start();
            if (searching && animTimer != null) animTimer.Start();
            if (!firstOpen && needsRefresh && !searching)
            {
                needsRefresh = false;
                RebuildCache(false);
            }
            try { Activate(); } catch { }
            BringToFront();
            RefreshPlaceholder();
        }

        public void CloseForExit()
        {
            realClose = true;
            try { Close(); } catch { }
            if (!IsDisposed) { try { Dispose(); } catch { } }
        }

        public void Reload()
        {
            Theme.Apply();
            BackColor = Theme.WindowBg;
            ForeColor = Theme.Text;
            list.BackColor = Theme.RowBg;
            list.ForeColor = Theme.Text;
            box.BackColor = Theme.FieldBg;
            box.ForeColor = Theme.Text;
            if (caretLine != null) caretLine.BackColor = Theme.Accent;
            if (boxWrap != null) { boxWrap.BackColor = Theme.FieldBg; boxWrap.Invalidate(); }
            if (phLabel != null) { phLabel.ForeColor = Theme.Placeholder; RefreshPlaceholder(); }
            status.ForeColor = Theme.Hint;
            if (bar != null) bar.BackColor = Theme.TopBar;
            if (titleLabel != null) titleLabel.ForeColor = Theme.Text;
            if (toolBar != null) toolBar.BackColor = Theme.BarBg;
            if (statusBar != null) statusBar.BackColor = Theme.BarBg;
            if (status != null) status.BackColor = Color.Transparent;
            if (closeLabel != null) closeLabel.BackColor = Theme.TopBar;
            if (maxLabel != null) maxLabel.BackColor = Theme.TopBar;
            if (minLabel != null) minLabel.BackColor = Theme.TopBar;
            if (scopeButton != null)
            {
                scopeButton.BackColor = Theme.FieldBg;
                scopeButton.ForeColor = Theme.Text;
                scopeButton.FlatAppearance.BorderColor = Theme.Border;
                scopeButton.FlatAppearance.MouseOverBackColor = Theme.RowBg;
                scopeButton.Text = ScopeLabel(selectedScope) + "   ▼";
            }
            if (scopeMenu != null)
            {
                scopeMenu.BackColor = Theme.FieldBg;
                int mi = 0;
                foreach (Label lab in menuLabels)
                {
                    lab.ForeColor = Theme.Text;
                    if (mi < scopeOptions.Count) lab.Text = ScopeLabel(scopeOptions[mi]);
                    mi++;
                }
            }
            if (toolBar != null)
            {
                foreach (Control row in toolBar.Controls)
                {
                    if (row.Controls.Count < 2) continue;
                    Control ipc = row.Controls[0];
                    Control tlc = row.Controls[1];
                    row.BackColor = Theme.Panel;
                    ipc.BackColor = Theme.Panel;
                    ipc.ForeColor = Theme.Text;
                    tlc.BackColor = Theme.Panel;
                    tlc.ForeColor = Theme.Text;
                    ipc.Invalidate();
                }
            }
            if (prevBtn != null)
            {
                prevBtn.FlatAppearance.MouseOverBackColor = Theme.AccentLight;
                nextBtn.FlatAppearance.MouseOverBackColor = Theme.AccentLight;
                prevBtn.ForeColor = prevBtn.Enabled ? Theme.Text : Theme.Hint;
                nextBtn.ForeColor = nextBtn.Enabled ? Theme.Text : Theme.Hint;
            }
            if (pageLabel != null) pageLabel.ForeColor = Theme.Hint;
            if (pageWrap != null) { pageWrap.BackColor = Theme.FieldBg; pageWrap.Invalidate(); }
            if (pageBox != null) { pageBox.BackColor = Theme.FieldBg; pageBox.ForeColor = Theme.Text; }
            if (listHost != null) listHost.BackColor = Theme.RowBg;
            if (listScroll != null) listScroll.BackColor = Color.Transparent;
            if (emptyLab != null) emptyLab.ForeColor = Theme.Hint;
            RefreshViewButton();
            RefreshHeaderArrows();
            if (list.Columns.Count >= 5)
            {
                list.Columns[0].Text = I18n.T("colName");
                list.Columns[1].Text = I18n.T("colLoc");
                list.Columns[2].Text = I18n.T("colCreated");
                list.Columns[3].Text = I18n.T("colModified");
                list.Columns[4].Text = I18n.T("colSize");
            }
            DoSearch();
            Invalidate(true);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            // 点关闭按钮 / Esc / 探针 Close() 只隐藏并保留已建好的窗口和索引，下次唤起秒开；
            // 应用退出（ApplicationExitCall / WindowsShutDown / CloseForExit）才真正销毁。
            if (!realClose && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                PrepareForHide();
                return;
            }
            disposed = true;
            indexVersion++;
            StopWatchers();
            pendingWatchers = null;
            if (caretTimer != null) caretTimer.Stop();
            if (animTimer != null) animTimer.Stop();
            if (deb != null) deb.Stop();
            if (listScrollTimer != null) listScrollTimer.Stop();
            base.OnFormClosing(e);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (offscreenWarmed && !showing)
            {
                // 预热时的首次透明显示：不居中、不激活，只准备索引与占位提示
                EnsurePrepared();
                RefreshPlaceholder();
                return;
            }
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            int cx = wa.X + (wa.Width - Width) / 2;
            int cy = wa.Y + (wa.Height - Height) / 2;
            Location = new Point(Math.Max(wa.X, cx), Math.Max(wa.Y, cy));
            EnsurePrepared();
            RefreshPlaceholder();
        }
    }

    // ---------------------------------------------------------------- 托盘
    // ---------------------------------------------------------------- 格格宝盒（快捷入口 + 个人书签）
    // 把常用在线工具/开发者站点集中成一个轻量入口：所有链接用系统默认浏览器打开，不内嵌浏览器、
    // 不抓取第三方内容；支持用户自建书签（存在 data\gege.db 的 box_bookmarks 表）。
    static class BoxData
    {
        public static List<string[]> All = new List<string[]>();
        static bool loaded;
        public const string DefaultSiteUrl = "https://www.baoboxs.com/";
        public const string DefaultSiteName = "";
        public static string SiteName = DefaultSiteName;
        public static string SiteUrl = DefaultSiteUrl;
        static bool siteLoaded;

        public static string SiteLabel
        {
            get { return string.IsNullOrEmpty(SiteName) ? I18n.T("boxOpenSite") : SiteName; }
        }

        public static void EnsureSite()
        {
            if (siteLoaded) return;
            siteLoaded = true;
            try
            {
                string n = GgDb.Get("box_settings", "site_name");
                if (n != null) SiteName = n.Trim();
                string u = GgDb.Get("box_settings", "site_url");
                if (!string.IsNullOrEmpty(u))
                {
                    u = u.Trim();
                    if (u.StartsWith("http://") || u.StartsWith("https://")) SiteUrl = u;
                }
            }
            catch { }
        }

        public static void SaveSite(string name, string url)
        {
            SiteName = (name ?? "").Trim();
            string u = (url ?? "").Trim();
            if (u.Length == 0) u = DefaultSiteUrl;
            SiteUrl = u;
            try
            {
                GgDb.Put("box_settings", "site_name", SiteName);
                GgDb.Put("box_settings", "site_url", SiteUrl);
            }
            catch { }
        }

        static readonly string[,] Builtin = new string[,] {
            { "在线工具", "EJson · JSON 格式化", "https://www.ejson.com/" },
            { "在线工具", "BeJson · JSON 校验/转换", "https://www.bejson.com/" },
            { "在线工具", "正则表达式测试", "https://regex101.com/" },
            { "在线工具", "Unix 时间戳转换", "https://tool.chinaz.com/tools/unixtime.aspx" },
            { "在线工具", "文本对比 Diff", "https://www.diffchecker.com/" },
            { "在线工具", "字符编码/进制/颜色工具", "https://tool.oschina.net/" },
            { "在线工具", "Cron 表达式生成", "https://crontab.guru/" },
            { "在线工具", "curl 转代码", "https://curlconverter.com/" },
            { "在线工具", "草料二维码", "https://cli.im/" },
            { "开发资源", "GitHub", "https://github.com/" },
            { "开发资源", "BootCDN 免费 CDN", "https://www.bootcdn.cn/" },
            { "开发资源", "Stack Overflow", "https://stackoverflow.com/" },
            { "开发资源", "LeetCode 力扣", "https://leetcode.cn/" },
            { "开发资源", "掘金", "https://juejin.cn/" },
            { "开发资源", "博客园", "https://www.cnblogs.com/" },
            { "开发资源", "V2EX", "https://www.v2ex.com/" },
            { "开发资源", "OSCHINA 开源中国", "https://www.oschina.net/" },
            { "开发资源", "InfoQ", "https://www.infoq.cn/" },
            { "传输网盘", "LocalSend 局域网互传", "https://localsend.org/" },
            { "传输网盘", "PairDrop 网页互传", "https://pairdrop.net/" },
            { "传输网盘", "文叔叔", "https://www.wenshushu.cn/" },
            { "传输网盘", "百度网盘", "https://pan.baidu.com/" },
            { "传输网盘", "123 云盘", "https://www.123pan.com/" },
            { "图片素材", "Pexels", "https://www.pexels.com/" },
            { "图片素材", "Pixabay", "https://pixabay.com/" },
            { "图片素材", "Unsplash", "https://unsplash.com/" },
            { "图片素材", "阿里巴巴矢量图标库", "https://www.iconfont.cn/" },
            { "图片素材", "TinyPNG 图片压缩", "https://tinypng.com/" },
            { "AI 工具", "DeepSeek", "https://www.deepseek.com/" },
            { "AI 工具", "Kimi", "https://kimi.moonshot.cn/" },
            { "AI 工具", "豆包", "https://www.doubao.com/" },
            { "AI 工具", "通义千问", "https://tongyi.aliyun.com/" },
            { "AI 工具", "智谱清言", "https://chatglm.cn/" },
            { "音乐", "网易云音乐", "https://music.163.com/" },
            { "音乐", "QQ 音乐", "https://y.qq.com/" },
            { "音乐", "酷狗音乐", "https://www.kugou.com/" },
            { "音乐", "酷我音乐", "https://www.kuwo.cn/" },
            { "音乐", "Spotify", "https://open.spotify.com/" },
            { "音乐", "YouTube Music", "https://music.youtube.com/" },
            { "地图", "高德地图", "https://www.amap.com/" },
            { "地图", "百度地图", "https://map.baidu.com/" },
            { "地图", "腾讯地图", "https://map.qq.com/" },
            { "地图", "OpenStreetMap", "https://www.openstreetmap.org/" },
            { "新闻资讯", "今日头条", "https://www.toutiao.com/" },
            { "新闻资讯", "澎湃新闻", "https://www.thepaper.cn/" },
            { "新闻资讯", "新华网", "https://www.news.cn/" },
            { "新闻资讯", "人民网", "http://www.people.com.cn/" },
            { "新闻资讯", "中国新闻网", "https://www.chinanews.com.cn/" },
            { "艺术", "故宫博物院", "https://www.dpm.org.cn/" },
            { "艺术", "中国国家博物馆", "https://www.chnmuseum.cn/" },
            { "艺术", "Google Arts & Culture", "https://artsandculture.google.com/" },
            { "艺术", "站酷", "https://www.zcool.com.cn/" },
            { "艺术", "豆瓣", "https://www.douban.com/" },
            { "体育", "新浪体育", "https://sports.sina.com.cn/" },
            { "体育", "腾讯体育", "https://sports.qq.com/" },
            { "体育", "虎扑", "https://www.hupu.com/" },
            { "体育", "奥林匹克官网", "https://olympics.com/" },
            { "育儿", "宝宝树", "https://www.babytree.com/" },
            { "育儿", "妈妈网", "https://www.mama.cn/" },
            { "育儿", "育儿网", "https://www.ci123.com/" },
            { "育儿", "UNICEF 中国", "https://www.unicef.cn/" },
            { "邮箱", "QQ 邮箱", "https://mail.qq.com/" },
            { "邮箱", "163 邮箱", "https://mail.163.com/" },
            { "邮箱", "126 邮箱", "https://mail.126.com/" },
            { "邮箱", "Gmail", "https://mail.google.com/" },
            { "邮箱", "Outlook / Hotmail", "https://outlook.live.com/" },
            { "邮箱", "新浪邮箱", "https://mail.sina.com.cn/" },
            { "邮箱", "阿里云邮箱", "https://qiye.aliyun.com/" },
            { "邮箱", "移动云盘邮箱", "https://mail.139.com/" },
        };

        public static void Ensure()
        {
            EnsureSite();
            if (loaded) return;
            loaded = true;
            All.Clear();
            for (int i = 0; i < Builtin.GetLength(0); i++)
                All.Add(new string[] { Builtin[i, 0], Builtin[i, 1], Builtin[i, 2] });
            try
            {
                List<string> stored = GgDb.GetList("box_bookmarks");
                if (stored.Count == 0)
                {
                    string f = Path.Combine(AppData.DataRoot, "box.ini");
                    if (File.Exists(f))
                    {
                        foreach (string raw in File.ReadAllLines(f, Encoding.UTF8))
                        {
                            string[] a = raw.Split('|');
                            if (a.Length >= 3 && !string.IsNullOrEmpty(a[2])) All.Add(new string[] { "我的书签", a[0], a[2] });
                        }
                        SaveMine();
                        GgDb.ArchiveLegacy(f);
                    }
                }
                else
                {
                    foreach (string raw in stored)
                    {
                        string[] a = raw.Split('|');
                        if (a.Length >= 2 && !string.IsNullOrEmpty(a[1])) All.Add(new string[] { "我的书签", a[0], a[1] });
                    }
                }
            }
            catch { }
        }

        public static void SaveMine()
        {
            try
            {
                List<string> lines = new List<string>();
                foreach (string[] r in All)
                    if (r[0] == "我的书签") lines.Add(r[1].Replace('|', ' ') + "|" + r[2].Replace('|', ' '));
                GgDb.SetList("box_bookmarks", lines);
            }
            catch { }
        }
    }

    // 空间体检：按大小 + MD5 找出内容完全相同的文件，勾选后移到回收站
    class SpaceCheckForm : Form
    {
        TextBox dirBox;
        Label stat;
        ListView list;
        GlassButton btnScan;
        Button btnDel;
        volatile bool scanning;
        List<List<string>> groups = new List<List<string>>();

        public SpaceCheckForm()
        {
            // 面板内已有标题，标题栏不再重复（只留 logo）
            Text = "";
            Icon = Ui.AppIcon();
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.Sizable;
            MinimizeBox = true; MaximizeBox = true; ShowInTaskbar = true;
            ClientSize = new Size(Dpi.S(820), Dpi.S(540));
            MinimumSize = new Size(Dpi.S(640), Dpi.S(420));
            BackColor = Theme.WindowBg; ForeColor = Theme.Text;
            Ui.ApplyDialogStyle(this);
            Font = new Font("Microsoft YaHei", 9f);

            Label title = new Label();
            title.Text = I18n.T("spaceCheckTitle");
            title.Font = new Font("Microsoft YaHei", 11.5f, FontStyle.Bold);
            title.ForeColor = Theme.Text; title.AutoSize = true;
            title.Location = new Point(Dpi.S(16), Dpi.S(12));
            Controls.Add(title);

            Label desc = new Label();
            desc.Text = I18n.T("spaceCheckDesc");
            desc.ForeColor = Theme.Hint; desc.AutoSize = true;
            desc.Location = new Point(Dpi.S(16), Dpi.S(40));
            Controls.Add(desc);

            Label dl = new Label();
            dl.Text = I18n.T("spaceCheckDir");
            dl.ForeColor = Theme.Text; dl.AutoSize = true;
            dl.Location = new Point(Dpi.S(16), Dpi.S(72));
            Controls.Add(dl);

            dirBox = new TextBox();
            dirBox.BorderStyle = BorderStyle.FixedSingle;
            dirBox.BackColor = Theme.FieldBg; dirBox.ForeColor = Theme.Text;
            dirBox.SetBounds(Dpi.S(100), Dpi.S(68), Dpi.S(500), Dpi.S(26));
            dirBox.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            dirBox.Text = AppData.Desktop;
            Controls.Add(dirBox);

            GlassButton pick = new GlassButton(I18n.T("spaceCheckPick"), false);
            pick.Palette = WidgetTheme.Get(AppData.WidgetSkin);
            pick.TextColor = WidgetTheme.Get(AppData.WidgetSkin).ListText;
            pick.Pill = true;
            pick.Font = new Font("Microsoft YaHei", 8.8f);
            pick.SetBounds(Dpi.S(608), Dpi.S(65), Dpi.S(104), Dpi.S(32));
            pick.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            pick.Click += delegate
            {
                using (FolderBrowserDialog d = new FolderBrowserDialog())
                {
                    try { if (dirBox.Text.Trim().Length > 0) d.SelectedPath = dirBox.Text.Trim(); } catch { }
                    if (d.ShowDialog(this) == DialogResult.OK) dirBox.Text = d.SelectedPath;
                }
            };
            Controls.Add(pick);

            btnScan = new GlassButton(I18n.T("spaceCheckScan"), true);
            btnScan.Palette = WidgetTheme.Get(AppData.WidgetSkin);
            btnScan.PrimaryColor = WidgetTheme.Get(AppData.WidgetSkin).Highlight;
            btnScan.Pill = true;
            btnScan.Font = new Font("Microsoft YaHei", 8.8f);
            btnScan.SetBounds(Dpi.S(722), Dpi.S(65), Dpi.S(84), Dpi.S(32));
            btnScan.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnScan.Click += delegate { if (scanning) { scanning = false; } else { StartScan(); } };
            Controls.Add(btnScan);

            list = new ListView();
            list.View = View.Details;
            list.CheckBoxes = true;
            list.FullRowSelect = true;
            list.BorderStyle = BorderStyle.FixedSingle;
            list.BackColor = Theme.FieldBg; list.ForeColor = Theme.Text;
            list.SetBounds(Dpi.S(16), Dpi.S(108), Dpi.S(788), Dpi.S(360));
            list.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            list.Columns.Add(I18n.T("spaceCheckCol"), Dpi.S(600));
            list.Columns.Add(I18n.T("spaceCheckCol2"), Dpi.S(140));
            list.DoubleClick += delegate { OpenSelected(); };
            Controls.Add(list);

            btnDel = Ui.ModernButton(I18n.T("spaceCheckDelAll"), false);
            btnDel.SetBounds(Dpi.S(16), Dpi.S(484), Dpi.S(170), Dpi.S(34));
            btnDel.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            btnDel.Click += delegate { DeleteChecked(); };
            Controls.Add(btnDel);

            stat = new Label();
            stat.ForeColor = Theme.Hint;
            stat.AutoSize = false;
            stat.TextAlign = ContentAlignment.MiddleRight;
            stat.SetBounds(Dpi.S(200), Dpi.S(488), Dpi.S(604), Dpi.S(26));
            stat.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            Controls.Add(stat);
            Shown += delegate { StartScan(); };
        }

        void StartScan()
        {
            string dir = dirBox.Text.Trim();
            if (dir.Length == 0 || !Directory.Exists(dir)) { stat.Text = I18n.T("spaceCheckNone"); return; }
            scanning = true;
            btnScan.Text = I18n.T("spaceCheckStop");
            list.Items.Clear();
            groups.Clear();
            stat.Text = I18n.F("spaceCheckBusy", 0, 0);
            Thread th = new Thread(delegate() { Scan(dir); });
            th.IsBackground = true; th.Start();
        }

        void Scan(string dir)
        {
            Dictionary<long, List<string>> bySize = new Dictionary<long, List<string>>();
            int total = 0;
            try
            {
                Stack<string> st = new Stack<string>();
                st.Push(dir);
                while (st.Count > 0 && scanning)
                {
                    string cur = st.Pop();
                    string[] files = null, dirs = null;
                    try { files = Directory.GetFiles(cur); } catch { }
                    try { dirs = Directory.GetDirectories(cur); } catch { }
                    if (dirs != null)
                        foreach (string d in dirs)
                        {
                            try { if ((File.GetAttributes(d) & FileAttributes.ReparsePoint) != 0) continue; } catch { continue; }
                            st.Push(d);
                        }
                    if (files == null) continue;
                    foreach (string f in files)
                    {
                        if (!scanning) break;
                        long len = 0;
                        try { len = new FileInfo(f).Length; } catch { continue; }
                        total++;
                        if (len < 1024) continue;
                        List<string> l;
                        if (!bySize.TryGetValue(len, out l)) { l = new List<string>(); bySize[len] = l; }
                        l.Add(f);
                        if (total % 200 == 0) UpdateStat(total, groups.Count);
                    }
                }
                // 只对同尺寸出现多次的候选按内容 MD5 分组
                List<List<string>> found = new List<List<string>>();
                foreach (KeyValuePair<long, List<string>> kv in bySize)
                {
                    if (kv.Value.Count < 2) continue;
                    Dictionary<string, List<string>> byHash = new Dictionary<string, List<string>>();
                    foreach (string f in kv.Value)
                    {
                        if (!scanning) break;
                        string h = Md5(f);
                        if (h == null) continue;
                        List<string> l;
                        if (!byHash.TryGetValue(h, out l)) { l = new List<string>(); byHash[h] = l; }
                        l.Add(f);
                    }
                    foreach (KeyValuePair<string, List<string>> hk in byHash)
                        if (hk.Value.Count > 1) found.Add(hk.Value);
                }
                found.Sort(delegate(List<string> a, List<string> b)
                {
                    long sa = 0, sb = 0;
                    try { sa = new FileInfo(a[0]).Length * (a.Count - 1); } catch { }
                    try { sb = new FileInfo(b[0]).Length * (b.Count - 1); } catch { }
                    return sb.CompareTo(sa);
                });
                groups = found;
                if (!IsDisposed && IsHandleCreated) BeginInvoke((MethodInvoker)delegate { FillResults(total); });
            }
            catch { }
        }

        static string Md5(string file)
        {
            try
            {
                using (System.Security.Cryptography.MD5 md5 = System.Security.Cryptography.MD5.Create())
                using (FileStream fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    byte[] h = md5.ComputeHash(fs);
                    StringBuilder sb = new StringBuilder();
                    foreach (byte b in h) sb.Append(b.ToString("x2"));
                    return sb.ToString();
                }
            }
            catch { return null; }
        }

        void UpdateStat(int total, int found)
        {
            try
            {
                if (IsDisposed || !IsHandleCreated) return;
                BeginInvoke((MethodInvoker)delegate { if (scanning) stat.Text = I18n.F("spaceCheckBusy", total, found); });
            }
            catch { }
        }

        void FillResults(int total)
        {
            scanning = false;
            btnScan.Text = I18n.T("spaceCheckScan");
            list.BeginUpdate();
            list.Items.Clear();
            long reclaim = 0;
            int gi = 0;
            foreach (List<string> g in groups)
            {
                gi++;
                long len = 0;
                try { len = new FileInfo(g[0]).Length; } catch { }
                ListViewItem gItem = new ListViewItem(I18n.F("spaceCheckGroupFmt", gi, g.Count));
                gItem.SubItems.Add(FormatSize(len * (g.Count - 1)));
                gItem.Tag = null;
                gItem.ForeColor = Theme.Text;
                list.Items.Add(gItem);
                for (int i = 0; i < g.Count; i++)
                {
                    ListViewItem it = new ListViewItem("    " + g[i]);
                    it.SubItems.Add(FormatSize(len));
                    it.Tag = g[i];
                    it.Checked = i > 0;   // 默认保留第一份，其余勾选待清理
                    list.Items.Add(it);
                }
                reclaim += len * (g.Count - 1);
            }
            list.EndUpdate();
            if (groups.Count == 0) stat.Text = I18n.T("spaceCheckNone");
            else stat.Text = I18n.F("spaceCheckDone", total, groups.Count, FormatSize(reclaim));
        }

        static string FormatSize(long n)
        {
            if (n < 1024) return n + " B";
            if (n < 1024L * 1024) return (n / 1024.0).ToString("F1") + " KB";
            if (n < 1024L * 1024 * 1024) return (n / 1024.0 / 1024.0).ToString("F1") + " MB";
            return (n / 1024.0 / 1024.0 / 1024.0).ToString("F2") + " GB";
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct SHFILEOPSTRUCT
        {
            public IntPtr hwnd;
            public uint wFunc;
            public string pFrom;
            public string pTo;
            public ushort fFlags;
            public bool fAnyOperationsAborted;
            public IntPtr hNameMappings;
            public string lpszProgressTitle;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern int SHFileOperation(ref SHFILEOPSTRUCT FileOp);

        // 走 Shell 回收站，误删还能还原
        static bool RecycleFile(string path)
        {
            try
            {
                SHFILEOPSTRUCT fs = new SHFILEOPSTRUCT();
                fs.wFunc = 3;            // FO_DELETE
                fs.pFrom = path + "\0\0";
                fs.fFlags = 0x40 | 0x10; // FOF_ALLOWUNDO | FOF_NOCONFIRMATION
                return SHFileOperation(ref fs) == 0;
            }
            catch { return false; }
        }

        void OpenSelected()
        {
            if (list.SelectedItems.Count == 0) return;
            string p = list.SelectedItems[0].Tag as string;
            if (string.IsNullOrEmpty(p)) return;
            try { AppData.ShowInExplorer(p); } catch { }
        }

        void DeleteChecked()
        {
            List<string> dels = new List<string>();
            foreach (ListViewItem it in list.Items)
            {
                if (it.Tag is string && it.Checked) dels.Add((string)it.Tag);
            }
            if (dels.Count == 0) return;
            string confirm = AppData.Lang == "en"
                ? "Move " + dels.Count + " file(s) to the recycle bin?"
                : "将 " + dels.Count + " 个文件移到回收站？";
            if (MsgBox.Show(this, confirm, I18n.T("spaceCheckTitle"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            int ok = 0;
            foreach (string f in dels)
            {
                if (RecycleFile(f)) ok++;
            }
            stat.Text = (AppData.Lang == "en" ? "Moved " + ok + " file(s) to recycle bin." : "已移入回收站 " + ok + " 个文件。");
            StartScan();
        }
    }

    // 格格宝盒「本地工具箱」：内嵌单文件离线 HTML，首次使用时释放到 data/box_tools.html 并用默认浏览器打开
    static class BoxTools
    {
        public const string ResourceName = "box_tools.html";

        public static string EnsureHtml()
        {
            string path = Path.Combine(AppData.DataRoot, ResourceName);
            try
            {
                Directory.CreateDirectory(AppData.DataRoot);
                byte[] bytes = null;
                try
                {
                    using (Stream s = typeof(BoxTools).Assembly.GetManifestResourceStream(ResourceName))
                    {
                        if (s != null)
                        {
                            using (MemoryStream ms = new MemoryStream())
                            {
                                byte[] buf = new byte[65536]; int n;
                                while ((n = s.Read(buf, 0, buf.Length)) > 0) ms.Write(buf, 0, n);
                                bytes = ms.ToArray();
                            }
                        }
                    }
                }
                catch { }
                if (bytes != null && bytes.Length > 0)
                {
                    bool write = true;
                    if (File.Exists(path))
                    {
                        try
                        {
                            byte[] old = File.ReadAllBytes(path);
                            if (old.Length == bytes.Length)
                            {
                                write = false;
                                for (int i = 0; i < old.Length; i++) if (old[i] != bytes[i]) { write = true; break; }
                            }
                        }
                        catch { }
                    }
                    if (write) File.WriteAllBytes(path, bytes);
                }
                else if (!File.Exists(path))
                {
                    // 探针等未内嵌资源的构建：写一份占位页，保证入口不报错
                    File.WriteAllText(path, "<!DOCTYPE html><meta charset='utf-8'><title>GeGe Tools</title><p>Tools resource is not embedded in this build.</p>", Encoding.UTF8);
                }
            }
            catch { }
            return path;
        }

        public static void Open()
        {
            try
            {
                string p = EnsureHtml();
                if (File.Exists(p)) Process.Start(p);
            }
            catch { }
        }
    }

    // 宝盒卡片元数据：给每个内置站点配「图标字符 + 品牌色 + 一句话描述」。
    // 全部离线静态数据，不抓取 favicon、不联网；用户自建书签按名称首字 + 稳定色板兜底。
    static class BoxMeta
    {
        static readonly Dictionary<string, string> Glyphs = new Dictionary<string, string>();
        static readonly Dictionary<string, Color> Colors = new Dictionary<string, Color>();
        static readonly Dictionary<string, string[]> Descs = new Dictionary<string, string[]>();
        static readonly Dictionary<string, string> Shorts = new Dictionary<string, string>();
        static readonly Color[] Palette = {
            Color.FromArgb(0x2F,0x80,0xC1), Color.FromArgb(0x27,0xA5,0x8B), Color.FromArgb(0xE0,0x7A,0x5F),
            Color.FromArgb(0x7C,0x6F,0xC0), Color.FromArgb(0xD9,0x9A,0x3A), Color.FromArgb(0x4A,0x90,0xD9),
            Color.FromArgb(0xC0,0x5F,0x7A), Color.FromArgb(0x5B,0x8C,0x5A)
        };

        static void Add(string name, string glyph, Color c, string zh, string en)
        {
            Add(name, glyph, c, zh, en, null);
        }

        static void Add(string name, string glyph, Color c, string zh, string en, string shortName)
        {
            Glyphs[name] = glyph; Colors[name] = c; Descs[name] = new string[] { zh, en };
            if (!string.IsNullOrEmpty(shortName)) Shorts[name] = shortName;
        }

        static BoxMeta()
        {
            Add("EJson · JSON 格式化", "E", Color.FromArgb(0x18,0xA0,0x8A), "JSON 格式化", "JSON formatter", "EJson");
            Add("BeJson · JSON 校验/转换", "B", Color.FromArgb(0x34,0x7E,0xD8), "JSON 校验转换", "JSON converter", "BeJson");
            Add("正则表达式测试", ".*", Color.FromArgb(0xD6,0x4B,0x4B), "在线正则调试", "Regex tester", "正则测试");
            Add("Unix 时间戳转换", "时", Color.FromArgb(0x4A,0x86,0xC8), "时间戳日期互转", "Timestamp / date", "时间戳转换");
            Add("文本对比 Diff", "D", Color.FromArgb(0x4C,0x6E,0xB5), "文本差异比对", "Compare text", "文本对比");
            Add("字符编码/进制/颜色工具", "码", Color.FromArgb(0x3F,0x9B,0x86), "编码与进制转换", "Encoding tools", "编码进制工具");
            Add("Cron 表达式生成", "C", Color.FromArgb(0x6C,0x63,0xB5), "表达式生成解析", "Cron builder", "Cron 生成");
            Add("curl 转代码", "c", Color.FromArgb(0x3B,0x7C,0xA6), "命令转多语言代码", "curl to code");
            Add("草料二维码", "草", Color.FromArgb(0x2E,0xA8,0x6E), "二维码生成美化", "QR generator");
            Add("GitHub", "G", Color.FromArgb(0x24,0x29,0x2E), "代码托管平台", "Code hosting");
            Add("BootCDN 免费 CDN", "B", Color.FromArgb(0x2C,0xA0,0x75), "免费前端 CDN", "Frontend CDN", "BootCDN");
            Add("Stack Overflow", "S", Color.FromArgb(0xF0,0x80,0x24), "程序员问答", "Developer Q&A");
            Add("LeetCode 力扣", "L", Color.FromArgb(0xE3,0xA9,0x2B), "算法面试练习", "Coding practice", "LeetCode");
            Add("掘金", "掘", Color.FromArgb(0x1E,0x80,0xEF), "技术文章社区", "Tech articles");
            Add("博客园", "博", Color.FromArgb(0x33,0x96,0x63), "技术博客社区", "Dev blogging");
            Add("V2EX", "V", Color.FromArgb(0x33,0x47,0x7A), "创意工作者社区", "Creator community");
            Add("OSCHINA 开源中国", "O", Color.FromArgb(0x2E,0xA0,0x64), "开源技术社区", "Open source", "OSCHINA");
            Add("InfoQ", "Q", Color.FromArgb(0xC9,0x40,0x40), "技术媒体资讯", "Tech media");
            Add("LocalSend 局域网互传", "L", Color.FromArgb(0x36,0x8B,0xD6), "局域网互传", "LAN sharing", "LocalSend");
            Add("PairDrop 网页互传", "P", Color.FromArgb(0x4A,0x8F,0xD8), "网页隔空互传", "Web sharing", "PairDrop");
            Add("文叔叔", "文", Color.FromArgb(0xF2,0x8C,0x3C), "大文件传输", "Send big files");
            Add("百度网盘", "百", Color.FromArgb(0x2F,0x7E,0xE5), "云存储与分享", "Cloud storage");
            Add("123 云盘", "123", Color.FromArgb(0x3A,0x8E,0xDE), "高速云盘", "Fast cloud");
            Add("Pexels", "P", Color.FromArgb(0x2B,0xA9,0x72), "免费图片视频", "Free photos");
            Add("Pixabay", "P", Color.FromArgb(0x4E,0xA0,0x5C), "免费素材图库", "Free images");
            Add("Unsplash", "U", Color.FromArgb(0x2B,0x2B,0x2B), "高质量摄影图", "Quality photos");
            Add("阿里巴巴矢量图标库", "阿", Color.FromArgb(0xF0,0x7A,0x28), "SVG 图标素材", "SVG icons", "阿里图标库");
            Add("TinyPNG 图片压缩", "T", Color.FromArgb(0xE0,0x5A,0x5A), "图片智能压缩", "Image compress", "TinyPNG");
            Add("DeepSeek", "D", Color.FromArgb(0x4D,0x6B,0xFE), "大模型对话", "AI chat");
            Add("Kimi", "K", Color.FromArgb(0x1F,0x24,0x33), "长文本 AI 助手", "Long-context AI");
            Add("豆包", "豆", Color.FromArgb(0x3B,0x82,0xF6), "字节 AI 助手", "AI assistant");
            Add("通义千问", "通", Color.FromArgb(0x7B,0x5C,0xE6), "阿里云大模型", "Alibaba LLM");
            Add("智谱清言", "智", Color.FromArgb(0x38,0x74,0xE0), "智谱 AI 对话", "Zhipu AI chat");
            Add("网易云音乐", "网", Color.FromArgb(0xC8,0x3B,0x3B), "云音乐与歌单", "Music streaming", "网易云");
            Add("QQ 音乐", "Q", Color.FromArgb(0x1E,0xB5,0x5A), "曲库与推荐", "Music library", "QQ音乐");
            Add("酷狗音乐", "K", Color.FromArgb(0x2F,0x86,0xE0), "音乐与 MV", "Music & MV", "酷狗");
            Add("酷我音乐", "酷", Color.FromArgb(0xF2,0x8C,0x3C), "在线音乐电台", "Music & radio", "酷我");
            Add("Spotify", "S", Color.FromArgb(0x1D,0xB9,0x54), "全球音乐流媒体", "Global streaming");
            Add("YouTube Music", "Y", Color.FromArgb(0xE0,0x3A,0x3A), "音乐与现场版", "Music & live", "YT Music");
            Add("高德地图", "高", Color.FromArgb(0x2F,0x86,0xE0), "地图导航与路况", "Maps & traffic", "高德");
            Add("百度地图", "百", Color.FromArgb(0x2F,0x7E,0xE5), "地图与出行", "Maps & routes", "百度地图");
            Add("腾讯地图", "腾", Color.FromArgb(0x3B,0x82,0xF6), "地图与公交", "Maps & transit", "腾讯地图");
            Add("OpenStreetMap", "OSM", Color.FromArgb(0x6B,0x8E,0x23), "开源地图", "Open map");
            Add("今日头条", "头", Color.FromArgb(0xE0,0x3A,0x3A), "资讯聚合", "News feed", "头条");
            Add("澎湃新闻", "澎", Color.FromArgb(0xD9,0x53,0x4F), "时政与深度报道", "News & reports", "澎湃");
            Add("新华网", "新", Color.FromArgb(0xC9,0x30,0x2C), "国家通讯社网站", "News agency", "新华网");
            Add("人民网", "人", Color.FromArgb(0xB2,0x22,0x22), "权威新闻报道", "News portal", "人民网");
            Add("中国新闻网", "中", Color.FromArgb(0x1E,0x88,0xA8), "综合新闻资讯", "China news", "中新网");
            Add("故宫博物院", "宫", Color.FromArgb(0x9C,0x4A,0x3C), "馆藏与展览", "Palace museum", "故宫");
            Add("中国国家博物馆", "博", Color.FromArgb(0xA0,0x52,0x2D), "展览与藏品", "National museum", "国博");
            Add("Google Arts & Culture", "A", Color.FromArgb(0x42,0x85,0xF4), "全球艺术藏品", "Art collections", "Arts");
            Add("站酷", "Z", Color.FromArgb(0xE6,0xB4,0x22), "设计作品社区", "Design community");
            Add("豆瓣", "豆", Color.FromArgb(0x2E,0x8B,0x57), "书影音标记与评论", "Books, films & music", "豆瓣");
            Add("新浪体育", "体", Color.FromArgb(0xD4,0xA0,0x17), "体育新闻与赛事", "Sports news", "新浪体育");
            Add("腾讯体育", "育", Color.FromArgb(0x2E,0x86,0xC1), "赛事直播与资讯", "Sports & live", "腾讯体育");
            Add("虎扑", "虎", Color.FromArgb(0xC0,0x39,0x2B), "体育社区", "Sports community");
            Add("奥林匹克官网", "奥", Color.FromArgb(0x1F,0x4E,0x79), "奥运赛事与历史", "Olympics", "奥运");
            Add("宝宝树", "宝", Color.FromArgb(0xF2,0x8C,0x3C), "孕育与育儿知识", "Parenting", "宝宝树");
            Add("妈妈网", "妈", Color.FromArgb(0xE8,0x6A,0x8A), "母婴与家庭社区", "Family & baby", "妈妈网");
            Add("育儿网", "育", Color.FromArgb(0x5B,0xA8,0x5A), "育儿知识与工具", "Parenting tools", "育儿网");
            Add("UNICEF 中国", "U", Color.FromArgb(0x1C,0xAB,0xE2), "儿童权益与健康", "Child rights", "UNICEF");
        }

        static Color HashColor(string key)
        {
            int h = 0;
            foreach (char ch in key) h = (h * 31 + ch) & 0x7FFFFFFF;
            return Palette[h % Palette.Length];
        }

        static string FirstGlyph(string name)
        {
            if (string.IsNullOrEmpty(name)) return "•";
            string t = name.Trim();
            char c = t[0];
            if (c >= 'A' && c <= 'Z' || c >= 'a' && c <= 'z' || c >= '0' && c <= '9') return c.ToString().ToUpperInvariant();
            // 中文取首字；「·」等前缀取其后首字
            for (int i = 0; i < t.Length; i++)
                if (t[i] > 0x2E80) return t[i].ToString();
            return "•";
        }

        public static void Icon(string name, string url, out string glyph, out Color color)
        {
            if (name != null && Glyphs.TryGetValue(name, out glyph)) { color = Colors[name]; return; }
            glyph = FirstGlyph(name);
            color = HashColor((name ?? "") + "|" + (url ?? ""));
        }

        // 卡片上的短名：内置站的完整名称太长会省略，短名保证一行可读；搜索仍按完整名称匹配
        public static string Short(string name)
        {
            string v;
            if (name != null && Shorts.TryGetValue(name, out v)) return v;
            return name ?? "";
        }

        public static string Desc(string name, string url)
        {
            string[] d;
            if (name != null && Descs.TryGetValue(name, out d))
                return AppData.Lang == "en" ? d[1] : d[0];
            // 用户书签 / 未收录站点：显示域名，不显示完整链接
            try
            {
                Uri u = new Uri(url);
                string host = u.Host;
                if (host.StartsWith("www.")) host = host.Substring(4);
                return host;
            }
            catch { return AppData.Lang == "en" ? "Open in browser" : "在浏览器中打开"; }
        }
    }

    // 宝盒站点卡片：彩色圆角图标 + 粗体名称 + 灰色描述 + 外链箭头；单击即打开。
    // 用自绘 Control 而非 ListView 行，才能做到「程序员宝盒」那种卡片网格。
    class BoxCard : Control
    {
        public string[] Row;
        public string Glyph = "";
        public string Desc = "";
        public Color IconColor = Color.Gray;
        public bool Selected;
        public EventHandler CardClick;
        bool hover;

        public BoxCard(string[] row)
        {
            Row = row;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
            string gl; Color c;
            BoxMeta.Icon(row[1], row[2], out gl, out c);
            Glyph = gl; IconColor = c;
            Desc = BoxMeta.Desc(row[1], row[2]);
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnClick(EventArgs e) { if (CardClick != null) CardClick(this, e); base.OnClick(e); }

        static Color Mix(Color a, Color b, float k)
        {
            return Color.FromArgb((int)(a.R + (b.R - a.R) * k), (int)(a.G + (b.G - a.G) * k), (int)(a.B + (b.B - a.B) * k));
        }

        public static GraphicsPath Round(Rectangle r, int rad)
        {
            GraphicsPath p = new GraphicsPath();
            int d = Math.Max(2, Math.Min(rad, Math.Min(r.Width, r.Height) / 2)) * 2;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath p = Round(r, Dpi.S(9)))
            {
                Color bg = Theme.FieldBg;
                if (hover || Selected) bg = Mix(bg, Theme.AccentLight, Selected ? 0.85f : 0.5f);
                using (SolidBrush b = new SolidBrush(bg)) g.FillPath(b, p);
                using (Pen pen = new Pen(Selected ? Theme.Accent : (hover ? Mix(Theme.Border, Theme.Accent, 0.5f) : Theme.Border), Selected ? 1.6f : 1f))
                    g.DrawPath(pen, p);
            }

            int isz = Dpi.S(34);
            Rectangle ir = new Rectangle(Dpi.S(11), (Height - isz) / 2, isz, isz);
            using (GraphicsPath ip = Round(ir, Dpi.S(9)))
            using (SolidBrush ib = new SolidBrush(IconColor)) g.FillPath(ib, ip);
            using (Font gf = new Font("Microsoft YaHei", Glyph.Length > 1 ? (Glyph.Length > 2 ? 9f : 10.5f) : 13f, FontStyle.Bold))
            using (SolidBrush gb = new SolidBrush(Color.White))
            {
                StringFormat sf = new StringFormat();
                sf.Alignment = StringAlignment.Center; sf.LineAlignment = StringAlignment.Center;
                g.DrawString(Glyph, gf, gb, ir, sf);
            }

            int tx = ir.Right + Dpi.S(10);
            int tw = Math.Max(Dpi.S(30), Width - tx - Dpi.S(17));
            TextFormatFlags tf = TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine;
            using (Font nf = new Font("Microsoft YaHei", 9.5f, FontStyle.Bold))
                TextRenderer.DrawText(g, BoxMeta.Short(Row[1]), nf, new Rectangle(tx, Dpi.S(9), tw, Dpi.S(18)), Theme.Text, tf);
            using (Font df = new Font("Microsoft YaHei", 8.5f))
                TextRenderer.DrawText(g, Desc, df, new Rectangle(tx, Dpi.S(30), tw, Dpi.S(17)), Theme.Hint, tf);

            // 右上角外链小箭头，呼应卡片可跳转
            int ax = Width - Dpi.S(17), ay = Dpi.S(10), al = Dpi.S(6);
            using (Pen ap = new Pen(Theme.Hint, 1.3f))
            {
                g.DrawLine(ap, ax, ay + al, ax + al, ay);
                g.DrawLine(ap, ax + al, ay, ax + al - Dpi.S(3), ay);
                g.DrawLine(ap, ax + al, ay, ax + al, ay + Dpi.S(3));
            }
        }
    }

    class BoxForm : Form
    {
        class BoxCatRow : Control
        {
            public int Index;
            public bool Selected;
            public string Caption = "";
            bool hover;
            public BoxCatRow()
            {
                SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint
                    | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
                SetStyle(ControlStyles.Selectable, false);
                BackColor = Theme.FieldBg;
                Cursor = Cursors.Hand;
                TabStop = false;
            }
            protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
            protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (SolidBrush bb = new SolidBrush(Theme.FieldBg)) g.FillRectangle(bb, ClientRectangle);
                if (Selected)
                {
                    Rectangle pill = new Rectangle(Dpi.S(6), Dpi.S(3), Width - Dpi.S(12), Height - Dpi.S(6));
                    using (GraphicsPath pp = BoxCard.Round(pill, Dpi.S(7)))
                    using (SolidBrush pb = new SolidBrush(Theme.AccentLight)) g.FillPath(pb, pp);
                    using (SolidBrush bar = new SolidBrush(Theme.Accent))
                        g.FillRectangle(bar, new Rectangle(Dpi.S(6), Dpi.S(9), Dpi.S(3), Height - Dpi.S(18)));
                }
                else if (hover)
                {
                    Rectangle pill = new Rectangle(Dpi.S(6), Dpi.S(3), Width - Dpi.S(12), Height - Dpi.S(6));
                    using (GraphicsPath pp = BoxCard.Round(pill, Dpi.S(7)))
                    using (SolidBrush pb = new SolidBrush(Theme.Light ? Color.FromArgb(246, 241, 232) : Color.FromArgb(45, 46, 54))) g.FillPath(pb, pp);
                }
                using (Font cf = new Font("Microsoft YaHei", 10f, Selected ? FontStyle.Bold : FontStyle.Regular))
                    TextRenderer.DrawText(g, Caption, cf, new Rectangle(Dpi.S(18), 0, Width - Dpi.S(20), Height),
                        Selected ? Theme.Accent : Theme.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
            }
        }

        Panel catPanel, catContent;
        ThinScrollBar catBar;
        readonly List<BoxCatRow> catRows = new List<BoxCatRow>();
        int catIndex;
        FlowLayoutPanel cards;
        Panel cardsView;
        ThinScrollBar cardsBar;
        TextBox search;
        List<string[]> shown = new List<string[]>();
        string[] selected;
        Button siteBtn;
        EventHandler boxBottomLayout;

        // 界面截图 / 自动化探针用：抑制真正启动浏览器，只记录最后打开的网址
        public static bool SuppressOpen = false;
        public static string LastOpened = "";

        // 分类同时是 box_bookmarks / box.ini 的数据键，界面显示名按当前语言映射
        static readonly string[] CatKeys = { "在线工具", "开发资源", "传输网盘", "图片素材", "AI 工具", "音乐", "地图", "新闻资讯", "艺术", "体育", "育儿", "邮箱", "我的书签" };

        static string CatLabel(string key)
        {
            switch (key)
            {
                case "在线工具": return I18n.T("boxCatTools");
                case "开发资源": return I18n.T("boxCatDev");
                case "传输网盘": return I18n.T("boxCatTransfer");
                case "图片素材": return I18n.T("boxCatImage");
                case "AI 工具": return I18n.T("boxCatAI");
                case "音乐": return I18n.T("boxCatMusic");
                case "地图": return I18n.T("boxCatMap");
                case "新闻资讯": return I18n.T("boxCatNews");
                case "艺术": return I18n.T("boxCatArt");
                case "体育": return I18n.T("boxCatSport");
                case "育儿": return I18n.T("boxCatParent");
                case "邮箱": return I18n.T("boxCatMail");
                default: return I18n.T("boxCatMine");
            }
        }

        public BoxForm()
        {
            BoxData.Ensure();
            // 顶部栏已有 logo + 标题，标题栏不再重复
            Text = "";
            Icon = Ui.AppIcon();
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.Sizable;
            MinimizeBox = true; MaximizeBox = true;
            ShowInTaskbar = true;
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = new Size(Dpi.S(940), Dpi.S(520));
            MinimumSize = new Size(Dpi.S(700), Dpi.S(440));
            Font = new Font("Microsoft YaHei", 9.5f);
            BackColor = Theme.WindowBg; ForeColor = Theme.Text;
            Ui.ApplyDialogStyle(this);
            Shown += delegate { ActiveControl = null; };   // 保留搜索框占位提示，不自动聚焦

            Panel top = new Panel();
            top.Dock = DockStyle.Top; top.Height = Dpi.S(54); top.BackColor = Theme.BarBg;
            PictureBox logo = new PictureBox();
            logo.Tag = "appLogo";
            logo.Image = Ui.AppIconBitmap(Dpi.S(22));
            logo.SizeMode = PictureBoxSizeMode.Zoom;
            logo.SetBounds(Dpi.S(14), Dpi.S(15), Dpi.S(24), Dpi.S(24));
            top.Controls.Add(logo);
            Label title = new Label();
            title.Text = I18n.T("pageBox");
            title.Font = new Font("Microsoft YaHei", 11.5f, FontStyle.Bold);
            title.ForeColor = Theme.Text;
            title.SetBounds(Dpi.S(44), Dpi.S(14), Dpi.S(130), Dpi.S(26));
            top.Controls.Add(title);
            Panel searchHost = new Panel();
            searchHost.SetBounds(Dpi.S(180), Dpi.S(12), Dpi.S(260), Dpi.S(30));
            searchHost.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            searchHost.BackColor = Theme.Light ? Color.FromArgb(246, 247, 250) : Color.FromArgb(40, 44, 54);
            searchHost.Paint += delegate(object s0, PaintEventArgs e0)
            {
                Graphics sg = e0.Graphics;
                sg.SmoothingMode = SmoothingMode.AntiAlias;
                Rectangle sr = new Rectangle(0, 0, searchHost.Width - 1, searchHost.Height - 1);
                using (GraphicsPath sp = BoxCard.Round(sr, Dpi.S(15)))
                {
                    using (Pen pen = new Pen(Theme.Light ? Color.FromArgb(210, 216, 224) : Color.FromArgb(64, 70, 82))) sg.DrawPath(pen, sp);
                }
            };
            top.Controls.Add(searchHost);

            search = new TextBox();
            search.BorderStyle = BorderStyle.None;
            search.BackColor = searchHost.BackColor;
            search.ForeColor = Theme.Hint;
            search.Text = I18n.T("boxSearch");
            search.SetBounds(Dpi.S(12), Dpi.S(6), Dpi.S(236), Dpi.S(20));
            search.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            search.GotFocus += delegate { if (search.ForeColor == Theme.Hint) { search.Text = ""; search.ForeColor = Theme.Text; } };
            search.LostFocus += delegate { if (search.Text.Trim().Length == 0) { search.ForeColor = Theme.Hint; search.Text = I18n.T("boxSearch"); } };
            search.TextChanged += delegate { RefreshList(); };
            searchHost.Controls.Add(search);

            EventHandler boxSearchLayout = delegate
            {
                int sw = Math.Max(Dpi.S(160), top.ClientSize.Width - searchHost.Left - Dpi.S(16));
                if (searchHost.Width != sw) searchHost.Width = sw;
                search.Width = Math.Max(Dpi.S(80), searchHost.Width - Dpi.S(24));
                try
                {
                    using (GraphicsPath sp = BoxCard.Round(new Rectangle(0, 0, searchHost.Width, searchHost.Height), Dpi.S(15)))
                        searchHost.Region = new Region(sp);
                }
                catch { }
            };
            top.Resize += boxSearchLayout;
            top.HandleCreated += boxSearchLayout;
            Controls.Add(top);

            // 左侧分类：自绘胶囊行 + 极简滑条，替代带系统灰轨的原生 ListBox
            catPanel = new Panel();
            catPanel.Dock = DockStyle.Left;
            catPanel.Width = Dpi.S(150);
            catPanel.BackColor = Theme.FieldBg;
            catContent = new Panel();
            catContent.BackColor = Theme.FieldBg;
            catContent.Location = Point.Empty;
            catPanel.Controls.Add(catContent);
            catBar = new ThinScrollBar();
            catBar.Visible = false;
            catBar.SmallChange = Dpi.S(34);
            catBar.ValueChanged += delegate { if (catContent != null) catContent.Top = -catBar.Value; };
            catPanel.Controls.Add(catBar);
            catPanel.Resize += delegate { LayoutCats(); };
            catPanel.MouseWheel += delegate(object s0, MouseEventArgs e0) { CatWheel(e0.Delta); };
            catContent.MouseWheel += delegate(object s0, MouseEventArgs e0) { CatWheel(e0.Delta); };
            object[] catItems = new object[CatKeys.Length + 1];
            catItems[0] = I18n.T("boxAll");
            for (int ci = 0; ci < CatKeys.Length; ci++) catItems[ci + 1] = CatLabel(CatKeys[ci]);
            for (int ci = 0; ci < catItems.Length; ci++)
            {
                BoxCatRow row = new BoxCatRow();
                row.Index = ci;
                row.Caption = catItems[ci].ToString();
                row.MouseWheel += delegate(object s0, MouseEventArgs e0) { CatWheel(e0.Delta); };
                int idx = ci;
                row.Click += delegate { SelectCat(idx); };
                catRows.Add(row);
                catContent.Controls.Add(row);
            }
            catIndex = 0;
            catRows[0].Selected = true;
            Controls.Add(catPanel);

            Panel bottom = new Panel();
            bottom.Dock = DockStyle.Bottom; bottom.Height = Dpi.S(50); bottom.BackColor = Theme.BarBg;
            Button site = Ui.ModernButton(BoxData.SiteLabel, true);
            site.Click += delegate
            {
                if ((Control.ModifierKeys & Keys.Control) == Keys.Control) { ShowSiteAdvanced(); return; }
                OpenUrl(BoxData.SiteUrl);
            };
            site.MouseUp += delegate(object s0, MouseEventArgs e0) { if (e0.Button == MouseButtons.Right) ShowSiteAdvanced(); };
            ToolTip siteTip = new ToolTip();
            siteTip.SetToolTip(site, I18n.T("boxAdvancedTip"));
            siteBtn = site;
            bottom.Controls.Add(site);
            Button add = Ui.ModernButton(I18n.T("boxAdd"), false);
            add.Click += delegate { AddBookmark(); };
            bottom.Controls.Add(add);
            Button tools = Ui.ModernButton(I18n.T("boxTools"), true);
            tools.Click += delegate { BoxTools.Open(); };
            bottom.Controls.Add(tools);
            Button del = Ui.ModernButton(I18n.T("boxDel"), false);
            del.Click += delegate { DeleteBookmark(); };
            bottom.Controls.Add(del);
            Label tip = new Label();
            tip.Text = I18n.T("boxTip");
            tip.ForeColor = Theme.Hint;
            tip.AutoSize = false;
            tip.TextAlign = ContentAlignment.MiddleRight;
            bottom.Controls.Add(tip);
            // 底栏按钮按文案实测宽度依次排布，剩余宽度给提示语：英文按钮文案更长，固定坐标会互相覆盖
            boxBottomLayout = delegate
            {
                int bx = Dpi.S(12), gap = Dpi.S(8);
                Button[] bs = { site, add, tools, del };
                foreach (Button bb in bs)
                {
                    int bw = Math.Max(Dpi.S(100), TextRenderer.MeasureText(bb.Text, bb.Font, new Size(0, 0), TextFormatFlags.NoPadding).Width + Dpi.S(32));
                    bb.SetBounds(bx, Dpi.S(9), bw, Dpi.S(32));
                    bx += bw + gap;
                }
                int tipX = bx + gap;
                tip.SetBounds(tipX, Dpi.S(4), Math.Max(Dpi.S(80), bottom.ClientSize.Width - tipX - Dpi.S(12)), Dpi.S(40));
            };
            bottom.Resize += boxBottomLayout;
            bottom.HandleCreated += boxBottomLayout;
            Controls.Add(bottom);

            // 卡片网格：一行多枚「图标 + 名称 + 描述」，点击即打开；分组标题对应左侧分类
            // 外层视口 + 极简胶囊滑条，去掉 FlowLayoutPanel 系统灰轨滚动条
            cardsView = new Panel();
            cardsView.Dock = DockStyle.Fill;
            cardsView.BackColor = Theme.WindowBg;
            cards = new FlowLayoutPanel();
            cards.AutoScroll = false;
            cards.FlowDirection = FlowDirection.LeftToRight;
            cards.WrapContents = true;
            cards.BackColor = Theme.WindowBg;
            cards.Padding = new Padding(Dpi.S(16), Dpi.S(10), Dpi.S(16), Dpi.S(16));
            cards.Location = Point.Empty;
            cards.Resize += delegate { ResizeHeaders(); };
            cardsView.Controls.Add(cards);
            cardsBar = new ThinScrollBar();
            cardsBar.SmallChange = Dpi.S(48);
            cardsBar.Visible = false;
            cardsBar.ValueChanged += delegate { cards.Top = -cardsBar.Value; };
            cardsView.Controls.Add(cardsBar);
            cardsView.Resize += delegate { LayoutCardsScroll(); };
            cardsView.MouseWheel += delegate(object s0, MouseEventArgs e0) { CardsWheel(e0.Delta); };
            cards.MouseWheel += delegate(object s0, MouseEventArgs e0) { CardsWheel(e0.Delta); };
            Controls.Add(cardsView);
            cardsView.BringToFront();

            KeyPreview = true;
            KeyDown += delegate(object s0, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter && selected != null && ActiveControl != search)
                { OpenUrl(selected[2]); e.Handled = true; }
            };
            RefreshList();
            Shown += delegate { LayoutCats(); LayoutCardsScroll(); };
            MouseWheel += delegate(object s0, MouseEventArgs e0)
            {
                Point mp = Control.MousePosition;
                if (catPanel != null && catPanel.RectangleToScreen(catPanel.ClientRectangle).Contains(mp)) CatWheel(e0.Delta);
                else if (cardsView != null && cardsView.RectangleToScreen(cardsView.ClientRectangle).Contains(mp)) CardsWheel(e0.Delta);
            };
        }

        void SelectCat(int idx)
        {
            SelectCat(idx, true);
        }

        void SelectCat(int idx, bool notify)
        {
            if (idx < 0 || idx >= catRows.Count) return;
            if (catIndex == idx) return;
            catIndex = idx;
            foreach (BoxCatRow r in catRows)
            {
                bool on = r.Index == idx;
                if (r.Selected != on) { r.Selected = on; r.Invalidate(); }
            }
            if (notify) RefreshList();
        }

        void CatWheel(int delta)
        {
            if (catBar == null || catBar.MaxValue <= 0) return;
            int step = Dpi.S(34) * 2;
            catBar.Value = catBar.Value + (delta > 0 ? -step : step);
            catContent.Top = -catBar.Value;
        }

        void LayoutCats()
        {
            if (catPanel == null || catContent == null || catBar == null || catPanel.IsDisposed) return;
            int vw = Math.Max(1, catPanel.ClientSize.Width);
            int vh = Math.Max(1, catPanel.ClientSize.Height);
            int cw = Math.Max(Dpi.S(60), vw - Dpi.S(16));
            int rowH = Dpi.S(34), top = Dpi.S(8);
            int need = Math.Max(vh, top + catRows.Count * rowH + Dpi.S(10));
            for (int i = 0; i < catRows.Count; i++)
                catRows[i].SetBounds(0, top + i * rowH, cw, rowH);
            int keep = catBar.Value;
            catContent.SetBounds(0, 0, cw, need);
            catBar.SetBounds(vw - Dpi.S(16), Dpi.S(4), Dpi.S(16), Math.Max(1, vh - Dpi.S(8)));
            catBar.LargeChange = vh;
            catBar.Maximum = Math.Max(1, need - 1);
            catBar.SetValueSilent(Math.Min(keep, catBar.MaxValue));
            catBar.Visible = catBar.MaxValue > 0;
            catContent.Top = -catBar.Value;
            catBar.BringToFront();
        }

        void CardsWheel(int delta)
        {
            if (cardsBar == null || cardsBar.MaxValue <= 0) return;
            int step = Dpi.S(60);
            cardsBar.Value = cardsBar.Value + (delta > 0 ? -step : step);
            cards.Top = -cardsBar.Value;
        }

        void LayoutCardsScroll()
        {
            if (cardsView == null || cards == null || cardsBar == null || cardsView.IsDisposed) return;
            int vw = Math.Max(1, cardsView.ClientSize.Width);
            int vh = Math.Max(1, cardsView.ClientSize.Height);
            int keep = cardsBar.Value;
            cards.SuspendLayout();
            cards.Width = vw;
            cards.Left = 0;
            cards.Height = Math.Max(1, vh);
            cards.PerformLayout();
            int need = cards.GetPreferredSize(new Size(vw, 0)).Height;
            if (need < vh) need = vh;
            cards.SetBounds(0, 0, vw, need);
            cards.ResumeLayout(true);
            ResizeHeaders();
            cardsBar.SetBounds(vw - Dpi.S(16), Dpi.S(4), Dpi.S(16), Math.Max(1, vh - Dpi.S(8)));
            cardsBar.LargeChange = vh;
            cardsBar.Maximum = Math.Max(1, need - 1);
            cardsBar.SetValueSilent(Math.Min(keep, cardsBar.MaxValue));
            cardsBar.Visible = cardsBar.MaxValue > 0;
            cards.Top = -cardsBar.Value;
            cardsBar.BringToFront();
        }

        void ResizeHeaders()
        {
            int w = Math.Max(Dpi.S(120), cards.ClientSize.Width - cards.Padding.Horizontal - Dpi.S(8));
            foreach (Control c in cards.Controls)
                if (c.Tag is string && (string)c.Tag == "boxHeader" && c.Width != w) c.Width = w;
        }

        void AddHeader(string text, int count)
        {
            Label h = new Label();
            h.Tag = "boxHeader";
            h.AutoSize = false;
            h.Text = text + "  ·  " + count;
            h.Font = new Font("Microsoft YaHei", 10f, FontStyle.Bold);
            h.ForeColor = Theme.Text;
            h.BackColor = Color.Transparent;
            h.Height = Dpi.S(30);
            h.Width = Math.Max(Dpi.S(120), cards.ClientSize.Width - cards.Padding.Horizontal - Dpi.S(8));
            h.Margin = new Padding(0, Dpi.S(4), 0, Dpi.S(4));
            h.Paint += delegate(object s0, PaintEventArgs e)
            {
                using (SolidBrush b = new SolidBrush(Theme.Accent))
                    e.Graphics.FillRectangle(b, new Rectangle(Dpi.S(2), Dpi.S(7), Dpi.S(3), h.Height - Dpi.S(14)));
            };
            h.MouseWheel += delegate(object s0, MouseEventArgs e0) { CardsWheel(e0.Delta); };
            cards.Controls.Add(h);
            cards.SetFlowBreak(h, true);
        }

        void AddCard(string[] row)
        {
            string[] r = row;
            BoxCard c = new BoxCard(r);
            c.Size = new Size(Dpi.S(178), Dpi.S(62));
            c.Margin = new Padding(0, 0, Dpi.S(9), Dpi.S(9));
            c.CardClick += delegate(object s0, EventArgs e) { SelectCard(c); OpenUrl(r[2]); };
            c.MouseWheel += delegate(object s0, MouseEventArgs e0) { CardsWheel(e0.Delta); };
            cards.Controls.Add(c);
        }

        void SelectCard(BoxCard c)
        {
            selected = c.Row;
            foreach (Control x in cards.Controls)
            {
                BoxCard b = x as BoxCard;
                if (b == null) continue;
                bool on = b == c;
                if (b.Selected != on) { b.Selected = on; b.Invalidate(); }
            }
        }

        void RefreshList()
        {
            string cat = (catIndex > 0 && catIndex <= CatKeys.Length) ? CatKeys[catIndex - 1] : null;
            string q = search.ForeColor == Theme.Hint ? "" : search.Text.Trim().ToLowerInvariant();
            shown.Clear();
            List<string[]> rows = new List<string[]>();
            foreach (string[] r in BoxData.All)
            {
                if (cat != null && r[0] != cat) continue;
                if (q.Length > 0 && (r[1] + " " + r[2]).ToLowerInvariant().IndexOf(q) < 0) continue;
                rows.Add(r);
                shown.Add(r);
            }
            selected = null;
            cards.SuspendLayout();
            foreach (Control c in cards.Controls) c.Dispose();
            cards.Controls.Clear();
            foreach (string key in CatKeys)
            {
                if (cat != null && cat != key) continue;
                List<string[]> grp = rows.FindAll(delegate(string[] r) { return r[0] == key; });
                if (grp.Count == 0) continue;
                AddHeader(CatLabel(key), grp.Count);
                foreach (string[] r in grp) AddCard(r);
            }
            cards.ResumeLayout(true);
            LayoutCardsScroll();
        }

        void OpenUrl(string url)
        {
            LastOpened = url;
            if (SuppressOpen) return;
            try { Process.Start(url); } catch (Exception ex) { MsgBox.Show(this, ex.Message, I18n.T("pageBox")); }
        }

        void UpdateSiteButton()
        {
            if (siteBtn != null) siteBtn.Text = BoxData.SiteLabel;
            if (boxBottomLayout != null) boxBottomLayout(siteBtn, EventArgs.Empty);
        }

        // 隐式高级选项：不占可见按钮位；右键「打开宝盒」或 Ctrl+左键唤出，可改按钮名称与跳转地址
        void ShowSiteAdvanced()
        {
            BoxData.EnsureSite();
            using (Form d = new Form())
            {
                d.Text = I18n.T("boxAdvancedTitle"); d.Icon = Ui.AppIcon(); d.StartPosition = FormStartPosition.CenterParent;
                d.FormBorderStyle = FormBorderStyle.FixedDialog; d.MaximizeBox = false; d.MinimizeBox = false; d.ShowInTaskbar = false;
                d.AutoScaleMode = AutoScaleMode.None;
                d.ClientSize = new Size(Dpi.S(440), Dpi.S(232));
                d.BackColor = Theme.WindowBg; d.ForeColor = Theme.Text; d.Font = new Font("Microsoft YaHei", 9.5f);
                Ui.ApplyDialogStyle(d);
                Label l1 = new Label(); l1.Text = I18n.T("boxAdvancedName"); l1.SetBounds(Dpi.S(16), Dpi.S(14), Dpi.S(400), Dpi.S(20)); d.Controls.Add(l1);
                TextBox n = new TextBox(); n.BorderStyle = BorderStyle.FixedSingle; n.BackColor = Theme.FieldBg; n.ForeColor = Theme.Text;
                n.Text = BoxData.SiteName;
                n.SetBounds(Dpi.S(16), Dpi.S(36), Dpi.S(408), Dpi.S(28)); d.Controls.Add(n);
                Label l2 = new Label(); l2.Text = I18n.T("boxAdvancedUrl"); l2.SetBounds(Dpi.S(16), Dpi.S(74), Dpi.S(400), Dpi.S(20)); d.Controls.Add(l2);
                TextBox u = new TextBox(); u.BorderStyle = BorderStyle.FixedSingle; u.BackColor = Theme.FieldBg; u.ForeColor = Theme.Text;
                u.Text = BoxData.SiteUrl;
                u.SetBounds(Dpi.S(16), Dpi.S(96), Dpi.S(408), Dpi.S(28)); d.Controls.Add(u);
                Label hint = new Label();
                hint.Text = I18n.T("boxAdvancedHint");
                hint.ForeColor = Theme.Hint;
                hint.SetBounds(Dpi.S(16), Dpi.S(132), Dpi.S(408), Dpi.S(36));
                d.Controls.Add(hint);
                Button save = Ui.ModernButton(I18n.T("save"), true); save.SetBounds(Dpi.S(232), Dpi.S(180), Dpi.S(86), Dpi.S(34));
                save.Click += delegate
                {
                    string name = n.Text.Trim();
                    string url = u.Text.Trim();
                    if (url.Length == 0) url = BoxData.DefaultSiteUrl;
                    if (!(url.StartsWith("http://") || url.StartsWith("https://"))) url = "https://" + url;
                    try
                    {
                        Uri uri = new Uri(url);
                        if (string.IsNullOrEmpty(uri.Host)) throw new Exception();
                    }
                    catch
                    {
                        MsgBox.Show(d, I18n.T("boxAdvancedBad"), I18n.T("pageBox"));
                        return;
                    }
                    BoxData.SaveSite(name, url);
                    UpdateSiteButton();
                    d.DialogResult = DialogResult.OK;
                    d.Close();
                };
                d.Controls.Add(save);
                Button reset = Ui.ModernButton(I18n.T("boxAdvancedReset"), false); reset.SetBounds(Dpi.S(16), Dpi.S(180), Dpi.S(104), Dpi.S(34));
                reset.Click += delegate
                {
                    BoxData.SaveSite("", BoxData.DefaultSiteUrl);
                    UpdateSiteButton();
                    d.DialogResult = DialogResult.OK;
                    d.Close();
                };
                d.Controls.Add(reset);
                Button cancel = Ui.ModernButton(I18n.T("cancel"), false); cancel.SetBounds(Dpi.S(328), Dpi.S(180), Dpi.S(86), Dpi.S(34));
                cancel.Click += delegate { d.Close(); };
                d.Controls.Add(cancel);
                d.ShowDialog(this);
            }
        }

        void AddBookmark()
        {
            using (Form d = new Form())
            {
                d.Text = I18n.T("boxAdd"); d.Icon = Ui.AppIcon(); d.StartPosition = FormStartPosition.CenterParent;
                d.FormBorderStyle = FormBorderStyle.FixedDialog; d.MaximizeBox = false; d.MinimizeBox = false; d.ShowInTaskbar = false;
                d.AutoScaleMode = AutoScaleMode.None;
                d.ClientSize = new Size(Dpi.S(420), Dpi.S(210));
                d.BackColor = Theme.WindowBg; d.ForeColor = Theme.Text; d.Font = new Font("Microsoft YaHei", 9.5f);
                Ui.ApplyDialogStyle(d);
                Label l1 = new Label(); l1.Text = I18n.T("boxColName"); l1.SetBounds(Dpi.S(16), Dpi.S(14), Dpi.S(380), Dpi.S(20)); d.Controls.Add(l1);
                TextBox n = new TextBox(); n.BorderStyle = BorderStyle.FixedSingle; n.BackColor = Theme.FieldBg; n.ForeColor = Theme.Text;
                n.SetBounds(Dpi.S(16), Dpi.S(36), Dpi.S(388), Dpi.S(28)); d.Controls.Add(n);
                Label l2 = new Label(); l2.Text = I18n.T("boxUrlLabel"); l2.SetBounds(Dpi.S(16), Dpi.S(74), Dpi.S(380), Dpi.S(20)); d.Controls.Add(l2);
                TextBox u = new TextBox(); u.BorderStyle = BorderStyle.FixedSingle; u.BackColor = Theme.FieldBg; u.ForeColor = Theme.Text;
                u.SetBounds(Dpi.S(16), Dpi.S(96), Dpi.S(388), Dpi.S(28)); d.Controls.Add(u);
                Button ok = Ui.ModernButton(I18n.T("ok"), true); ok.SetBounds(Dpi.S(228), Dpi.S(154), Dpi.S(86), Dpi.S(34));
                ok.Click += delegate { d.DialogResult = DialogResult.OK; d.Close(); };
                d.Controls.Add(ok);
                Button cancel = Ui.ModernButton(I18n.T("cancel"), false); cancel.SetBounds(Dpi.S(322), Dpi.S(154), Dpi.S(86), Dpi.S(34));
                cancel.Click += delegate { d.Close(); }; d.Controls.Add(cancel);
                if (d.ShowDialog(this) != DialogResult.OK) return;
                string name = n.Text.Trim(), url = u.Text.Trim();
                if (name.Length == 0 || !(url.StartsWith("http://") || url.StartsWith("https://")))
                {
                    MsgBox.Show(this, I18n.T("boxAddBad"), I18n.T("pageBox"));
                    return;
                }
                BoxData.All.Add(new string[] { "我的书签", name, url });
                BoxData.SaveMine();
                SelectCat(catRows.Count - 1, false);
                RefreshList();
            }
        }

        void DeleteBookmark()
        {
            if (selected == null || selected[0] != "我的书签") return;
            BoxData.All.Remove(selected);
            BoxData.SaveMine();
            RefreshList();
        }
    }

    class TrayApp : ApplicationContext
    {
        public static TrayApp Current;
        public static int GameDndOverrideForProbe = -1;   // 探针：-1 自动 / 0 关闭 / 1 强制游戏免打扰
        // 游戏 / 全屏免打扰状态：全屏前台窗口 + 用户开关；后台线程（传书消息、提醒）也会读取
        public static bool IsGameDndActive
        {
            get
            {
                if (GameDndOverrideForProbe >= 0) return GameDndOverrideForProbe == 1;
                TrayApp cur = Current;
                return AppData.GameDnd && cur != null && cur.fullscreenNow;
            }
        }
        public void RefreshAll() { try { if (Island.Form != null) Island.Form.RefreshAll(true); } catch { } }

        NotifyIcon tray;
        ToolStripMenuItem miTidy, miUndo, miLock, csRoot, miCsToggle, dmRoot, miDmProgress, miBox, miMusic, miEvents, miWeather, miIsland, miIslandPalette;
        volatile bool fullscreenNow;
        System.Windows.Forms.Timer fullWatch;
        System.Windows.Forms.Timer autoUpdateTimer;
        ShelfForm shelfForm;
        ClipHistoryForm clipForm;
        volatile bool displayChanged;
        SettingsForm settingsForm;
        SearchForm searchForm;
        WallpaperWidget wallWidget;
        BoxForm boxForm;
        ReminderForm eventsForm;
        HotkeyWindow hk;
        IntPtr host;
        EventWaitHandle newGridEvent;
        volatile bool newGridQueued;
        EventWaitHandle settingsEvent;
        volatile bool settingsQueued;
        EventWaitHandle csSendEvent;
        volatile bool csSendQueued;
        DateTime csSendAt = DateTime.MinValue;
        DateTime cliCheckedAt = DateTime.MinValue;
        public bool SearchQueued;
        public bool CsQueued;
        public string CsSendPath = "";

        public TrayApp(EventWaitHandle newEv, EventWaitHandle settingsEv, EventWaitHandle csSendEv, bool wantNew, bool wantSettings)
        {
            Current = this;
            AppData.Init();
            AppData.Load();
            AppData.LoadSettings();
            AppData.TouchLogin();
            try { CsWeather.Prefetch(); } catch { }
            AppData.ApplyCliPortOverrides();
            AppData.SaveSettings();   // 首次生成 settings.ini，顺便把 theme=auto 写进去，方便用户自己改
            Theme.Apply();
            FQ.ApplySkin();
            // 安装后只保留固定的「文档」标签（虚拟标签，不写入 grids.ini）；不再自动创建文件夹/桌面文件等常驻方格，
            // 其他标签一律由用户自己新建。
            AppData.PruneEmptyLegacyResidentGrids();
            AppData.MigrateGridSlim();   // 去背景图/边框/标题色：一次性迁移旧配置
            SetDesktopShortcut(AppData.DesktopShortcut);   // 按设置对齐桌面快捷方式
            AppData.CollectDesktopItems();                 // 启动/重启时把桌面文件和文件夹全部收进灵动岛文档，保持桌面整洁
            RegisterShellMenu();
            CsShellMenu.Unregister();   // 清理上次异常退出残留的右键菜单；面板打开时再由 ChuanShu.Open() 注册
            newGridEvent = newEv;
            newGridQueued = wantNew;
            settingsEvent = settingsEv;
            settingsQueued = wantSettings;
            if (newGridEvent != null)
                ThreadPool.RegisterWaitForSingleObject(newGridEvent, delegate { newGridQueued = true; }, null, Timeout.Infinite, false);
            if (settingsEvent != null)
                ThreadPool.RegisterWaitForSingleObject(settingsEvent, delegate { settingsQueued = true; }, null, Timeout.Infinite, false);
            csSendEvent = csSendEv;
            if (csSendEvent != null)
                ThreadPool.RegisterWaitForSingleObject(csSendEvent, delegate { csSendQueued = true; csSendAt = DateTime.Now; }, null, Timeout.Infinite, false);
            if (Mem.ParentMode == "none") host = IntPtr.Zero;
            else if (Mem.ParentMode == "progman") host = Native.FindWindow("Progman", null);
            else host = Native.IconHost();
            AppData.Log("启动，壁纸层句柄=" + host);

            AppData.ClampToScreens();
            BuildTray();
            BuildGrids();
            try { SystemEvents.DisplaySettingsChanged += delegate { displayChanged = true; }; } catch { }
            BuildWallWidget();
            // 灵动岛 / 壁纸挂件：按配置显示；隐藏全部、全屏自动隐藏统一由 UpdateHubVisibility 处理
            try { StartFullWatch(); UpdateHubVisibility(); } catch (Exception ex) { AppData.Log("顶部枢纽启动失败：" + ex.Message); }
            try { ReminderEngine.Start(); } catch (Exception ex) { AppData.Log("提醒引擎启动失败：" + ex.Message); }
            // 天气 / 音乐 / 喝水与活动提醒均已并入灵动岛，不再在首装弹出独立组件窗口
            if (!AppData.FirstRunWidgets)
            {
                AppData.FirstRunWidgets = true;
                AppData.SaveSettings();
            }
            try { Notes.Load(); Notes.Restore(); } catch (Exception ex) { AppData.Log("便签初始化失败：" + ex.Message); }
            ChuanShu.EnsureStarted();
            try { Rewards.Refresh(); } catch { }
            DmData.Init();
            DmEngine.Init();
            RegisterHotkeys();

            // 无论正常退出、会话注销还是进程被结束，都兜底把图标/文件夹释放回桌面
            Application.ApplicationExit += delegate { ReleaseAll(); CsShellMenu.Unregister(); };
            AppDomain.CurrentDomain.ProcessExit += delegate { ReleaseAll(); CsShellMenu.Unregister(); };
            try { SystemEvents.SessionEnding += delegate { ReleaseAll(); CsShellMenu.Unregister(); }; } catch { }

            // 跨实例通知：后台事件触发后，由 UI 线程定时取出并执行（新建方格 / 打开设置）
            System.Windows.Forms.Timer tq = new System.Windows.Forms.Timer();
            tq.Interval = 300;
            tq.Tick += delegate
            {
                try { AppData.PollManagedDesktopReveal(); } catch { }
                if (newGridQueued) { newGridQueued = false; NewGrid(); }
                if (settingsQueued) { settingsQueued = false; OpenSettings(); }
                if (SearchQueued) { SearchQueued = false; Search(); }
                if (CsQueued) { CsQueued = false; ChuanShu.Open(); }
                if (!string.IsNullOrEmpty(CsSendPath)) { string p = CsSendPath; CsSendPath = ""; try { CsShellMenu.QueuePath(p); } catch { } csSendQueued = true; csSendAt = DateTime.Now; }
                // 多选文件时 shell 会启动多个短命进程，静默 350ms 后一次性取走，只弹一个好友选择框
                if (csSendQueued && (DateTime.Now - csSendAt).TotalMilliseconds >= 350)
                {
                    csSendQueued = false;
                    string[] ps = CsShellMenu.Drain();
                    if (ps.Length > 0) { try { ChuanShu.SendFromShell(ps); } catch { } }
                }
                if ((DateTime.Now - cliCheckedAt).TotalMilliseconds >= 400)
                {
                    cliCheckedAt = DateTime.Now;
                    DrainCliQueue();
                }
                if (displayChanged)
                {
                    displayChanged = false;
                    try { AppData.ClampToScreens(); } catch { }
                    DesktopIconAlign.Schedule(900);
                }
                RefreshTrayUnread();
            };
            tq.Start();

            System.Windows.Forms.Timer t0 = new System.Windows.Forms.Timer();
            t0.Interval = 4000;
            t0.Tick += delegate { t0.Stop(); t0.Dispose(); Mem.Trim(); };
            t0.Start();

            // 启动稳定后空闲预热格格搜索：提前建窗、扫描索引并缓存图标，灵动岛/热键唤起时秒开且首帧完整
            System.Windows.Forms.Timer tw = new System.Windows.Forms.Timer();
            tw.Interval = 1200;
            tw.Tick += delegate
            {
                tw.Stop(); tw.Dispose();
                try { PreloadSearch(); } catch (Exception ex) { AppData.Log("预热格格搜索失败：" + ex.Message); }
            };
            tw.Start();

            // 启动稳定后空闲预热传书主窗：提前建窗，首次从托盘打开也能立即完整显示
            System.Windows.Forms.Timer tcs = new System.Windows.Forms.Timer();
            tcs.Interval = 2200;
            tcs.Tick += delegate
            {
                tcs.Stop(); tcs.Dispose();
                try { ChuanShu.PrewarmMain(); } catch (Exception ex) { AppData.Log("预热传书主窗失败：" + ex.Message); }
            };
            tcs.Start();

            // 剪贴板历史：本机文本剪贴板变动后自动记一条（只在内存/本地 gege.db，不联网）
            System.Windows.Forms.Timer tc = new System.Windows.Forms.Timer();
            tc.Interval = 900;
            tc.Tick += delegate
            {
                ClipHistory.Poll();
                if (clipForm != null && !clipForm.IsDisposed && clipForm.Visible) clipForm.RefreshIfVisible();
            };
            tc.Start();

            // 每分钟把不用的内存还给系统，任务管理器里看着更轻
            System.Windows.Forms.Timer t1 = new System.Windows.Forms.Timer();
            t1.Interval = 60000;
            t1.Tick += delegate
            {
                Mem.Trim();
            };
            t1.Start();

            // 自动更新：Beta 默认每天凌晨 3:00 静默更新；正式版启动 15 秒后检查、之后每 6 小时一次；可在「设置 → 关于」关闭
            StartAutoUpdateTimer();
        }

        void StartAutoUpdateTimer()
        {
            autoUpdateTimer = new System.Windows.Forms.Timer();
            if (UpdateService.IsBetaBuild())
            {
                autoUpdateTimer.Interval = UpdateService.BetaDawnDelayMs(DateTime.Now, 15000);
                autoUpdateTimer.Tick += delegate
                {
                    try
                    {
                        DateTime now = DateTime.Now;
                        if (!UpdateService.IsBetaDawn(now))
                        {
                            autoUpdateTimer.Interval = UpdateService.BetaDawnDelayMs(now, 15000);
                            return;
                        }
                        if (IsGameDndActive)
                        {
                            autoUpdateTimer.Interval = 5 * 60 * 1000;   // 游戏免打扰中：仅凌晨时段内每 5 分钟重试
                            return;
                        }
                        UpdateService.AutoCheck();
                    }
                    catch (Exception ex) { AppData.Log("自动更新调度异常：" + ex.Message); }
                    autoUpdateTimer.Interval = UpdateService.BetaNextDayDelayMs(DateTime.Now);
                };
            }
            else
            {
                autoUpdateTimer.Interval = 15000;
                autoUpdateTimer.Tick += delegate
                {
                    if (IsGameDndActive)
                    {
                        autoUpdateTimer.Interval = 10 * 60 * 1000;
                        return;
                    }
                    autoUpdateTimer.Interval = 6 * 60 * 60 * 1000;
                    try { UpdateService.AutoCheck(); } catch (Exception ex) { AppData.Log("自动更新调度异常：" + ex.Message); }
                };
            }
            autoUpdateTimer.Start();
        }

        void RegisterHotkeys()
        {
            hk = new HotkeyWindow(this);
            hk.CreateHandle(new CreateParams());
            // P2-11 自定义热键：从配置解析 "Ctrl+Alt+N"，解析失败回退默认值，全程无轮询
            uint m1; Keys k1; ParseHotkey(AppData.HotkeyNew, "Ctrl+Alt+N", out m1, out k1);
            uint m2; Keys k2; ParseHotkey(AppData.HotkeySearch, "Ctrl+Alt+S", out m2, out k2);
            uint m3; Keys k3; ParseHotkey("Ctrl+Alt+Z", "Ctrl+Alt+Z", out m3, out k3);
            uint m4; Keys k4; ParseHotkey("Ctrl+Alt+A", "Ctrl+Alt+A", out m4, out k4);
            uint m5; Keys k5; ParseHotkey(AppData.CsHotkeyToggle, "Ctrl+Alt+I", out m5, out k5);
            Native.RegisterHotKey(hk.Handle, 1, m1, (uint)k1);
            Native.RegisterHotKey(hk.Handle, 2, m2, (uint)k2);
            Native.RegisterHotKey(hk.Handle, 3, m3, (uint)k3);
            Native.RegisterHotKey(hk.Handle, 4, m4, (uint)k4);
            Native.RegisterHotKey(hk.Handle, 5, m5, (uint)k5);   // E：传书主窗显隐
        }

        // 解析 "Ctrl+Alt+Shift+N" 为 Win32 修饰位 + 主键；无效则返回 fallback
        static void ParseHotkey(string spec, string fallback, out uint mods, out Keys key)
        {
            mods = 0; key = Keys.None;
            if (string.IsNullOrEmpty(spec)) spec = fallback;
            string[] parts = spec.Split('+');
            string keyName = parts[parts.Length - 1].Trim();
            for (int i = 0; i < parts.Length - 1; i++)
            {
                string p = parts[i].Trim().ToLowerInvariant();
                if (p == "ctrl" || p == "control") mods |= 0x0002;
                else if (p == "alt") mods |= 0x0001;
                else if (p == "shift") mods |= 0x0004;
                else if (p == "win") mods |= 0x0008;
            }
            try { key = (Keys)Enum.Parse(typeof(Keys), keyName, true); } catch { key = Keys.N; }
            if (key == Keys.None) key = Keys.N;
        }

        class HotkeyWindow : NativeWindow
        {
            TrayApp app;
            public HotkeyWindow(TrayApp a) { app = a; }
            protected override void WndProc(ref Message m)
            {
                if (m.Msg == 0x0312)
                {
                    int id = m.WParam.ToInt32();
                    if (id == 1) app.NewGrid();
                    else if (id == 2) app.Search();
                    else if (id == 3) app.UndoLast();
                    else if (id == 4) app.TakeScreenshot();
                    else if (id == 5) { try { ChuanShu.ToggleMain(); } catch { } }
                    return;
                }
            base.WndProc(ref m);
            }
        }

        Icon MakeIcon()
        {
            return Ui.AppIcon();
        }

        // 「用徽章作 logo」开关 / 更换佩戴徽章后：托盘、已打开弹窗、面板、右键菜单图标一并替换
        public void ApplyLogo()
        {
            try
            {
                if (tray != null)
                {
                    Icon old = tray.Icon;
                    lastTrayUnread = -1;
                    tray.Icon = MakeIcon();
                    if (old != null) old.Dispose();
                }
            }
            catch { }
            try { SyncAppIco(); } catch { }
            try { Ui.RefreshLogos(); } catch { }
            try { RegisterShellMenu(); } catch { }
        }

        void SyncAppIco()
        {
            string dir = AppData.InstallDir;
            if (string.IsNullOrEmpty(dir)) dir = AppData.Root;
            string ico = Path.Combine(dir, "app.ico");
            string brand = Path.Combine(dir, "app_brand.ico");
            if (AppData.LogoBadge)
            {
                try { if (!File.Exists(brand) && File.Exists(ico)) File.Copy(ico, brand, true); } catch { }
                try { using (Icon ic = Ui.AppIcon()) using (FileStream fs = File.Create(ico)) ic.Save(fs); } catch { }
            }
            else if (File.Exists(brand))
            {
                try { File.Copy(brand, ico, true); } catch { }
            }
        }

        // 佩戴变更：保存 → 刷新图标 → 重建设置页 / 传书资料页
        public void ApplyBadgeChange()
        {
            try { AppData.SaveSettings(); } catch { }
            ApplyLogo();
            try { RefreshWidgetIcon(); } catch { }   // 挂件默认图标跟随佩戴徽章联动
            try { if (settingsForm != null && !settingsForm.IsDisposed) settingsForm.RefreshLang(); } catch { }
            try { ChuanShu.RefreshProfile(); } catch { }
            RefreshAll();
        }

        // 托盘未读角标：在应用图标右下角画红色数字气泡（自测#18）
        Icon MakeBadgeIcon(int count)
        {
            try
            {
                using (Bitmap bmp = new Bitmap(32, 32))
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.Clear(Color.Transparent);
                    g.DrawIcon(MakeIcon(), new Rectangle(0, 0, 32, 32));
                    string text = count > 99 ? "99+" : count.ToString();
                    Rectangle badge = new Rectangle(15, 16, 17, 16);
                    using (GraphicsPath gp = BubblePanel.RoundRect(badge, 7))
                    {
                        using (SolidBrush br = new SolidBrush(Color.FromArgb(238, 231, 62, 55)))
                            g.FillPath(br, gp);
                        using (Pen pen = new Pen(Color.White, 1.5f))
                            g.DrawPath(pen, gp);
                    }
                    using (Font f = new Font("Microsoft YaHei", text.Length > 2 ? 8f : 10f, FontStyle.Bold))
                    using (StringFormat sf = new StringFormat())
                    {
                        sf.Alignment = StringAlignment.Center;
                        sf.LineAlignment = StringAlignment.Center;
                        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                        g.DrawString(text, f, Brushes.White, badge, sf);
                    }
                    IntPtr h = bmp.GetHicon();
                    try { using (Icon tmp = Icon.FromHandle(h)) return (Icon)tmp.Clone(); }
                    finally { Icons.DestroyIcon(h); }
                }
            }
            catch { return MakeIcon(); }
        }

        // 未读状态缓存：只在数值变化时重绘图标，避免定时器里反复重建 GDI 句柄
        int lastTrayUnread = -1;
        // 托盘下载进度：仅在托盘菜单打开时读取（事件驱动，无常驻轮询）
        void RefreshTrayDmProgress()
        {
            if (miDmProgress == null) return;
            try
            {
                string s = DmEngine.TraySummary();
                miDmProgress.Text = string.IsNullOrEmpty(s) ? I18n.T("dmNoTask") : s;
                miDmProgress.Enabled = !string.IsNullOrEmpty(s);
            }
            catch { miDmProgress.Text = I18n.T("dmNoTask"); miDmProgress.Enabled = false; }
        }

        void RefreshTrayUnread()
        {
            if (tray == null) return;
            int n = ChuanShu.TotalUnread();
            if (n == lastTrayUnread) return;
            lastTrayUnread = n;
            try
            {
                Icon old = tray.Icon;
                tray.Icon = n > 0 ? MakeBadgeIcon(n) : MakeIcon();
                if (old != null) old.Dispose();
                tray.Text = n > 0 ? I18n.T("appName") + I18n.F("trayUnread", n > 99 ? "99+" : n.ToString()) : I18n.T("appName");
            }
            catch { }
        }

        public void SetTheme(string v)
        {
            AppData.ThemeName = v;
            AppData.SaveSettings();
            Theme.Apply();
            if (searchForm != null && !searchForm.IsDisposed) searchForm.Reload();
        }

        public void SetLang(string v)
        {
            AppData.Lang = v;
            AppData.SaveSettings();
            BuildTray();   // 重建托盘菜单以刷新文案
            if (searchForm != null && !searchForm.IsDisposed) searchForm.Reload();
            if (settingsForm != null && !settingsForm.IsDisposed) settingsForm.RefreshLang();
            ChuanShu.RefreshLang();
            if (DmForm.IsOpen()) { DmForm.CloseAll(); DmForm.Open(); }
        }

        // 偏好面板切换「启用格格传书」后立即刷新托盘入口可见性
        public void RefreshCsEntry()
        {
            if (csRoot != null) csRoot.Visible = AppData.CsEnabled;
        }

        // 偏好面板切换「启用格格极磁」后立即刷新托盘入口可见性
        public void RefreshDmEntry()
        {
            if (dmRoot != null) dmRoot.Visible = AppData.DmEnabled;
        }

        // 偏好面板切换「启用格格宝盒」后立即刷新托盘入口可见性；关闭时一并收起已打开的宝盒
        public void RefreshBoxEntry()
        {
            if (miBox != null) { miBox.Available = AppData.BoxEnabled; miBox.Visible = AppData.BoxEnabled; }
            if (!AppData.BoxEnabled && boxForm != null && !boxForm.IsDisposed) boxForm.Close();
        }

        // 音乐播放器：关闭后托盘入口隐藏并停止播放
        public void RefreshMusicEntry()
        {
            if (miMusic != null) { miMusic.Available = AppData.MusicEnabled; miMusic.Visible = AppData.MusicEnabled; }
            Music.CloseIfDisabled();
            try { ChuanShu.RefreshWidgets(); } catch { }
        }

        public void OpenMusic()
        {
            if (!AppData.MusicEnabled) return;
            Music.Open();
        }

        public void RefreshWeatherEntry()
        {
            bool on = AppData.WeatherEnabled && !AppData.IntranetMode;
            if (miWeather != null) { miWeather.Available = on; miWeather.Visible = on; }
            Weather.CloseIfDisabled();
        }

        public void OpenWeather()
        {
            if (!AppData.WeatherEnabled || AppData.IntranetMode) return;
            Weather.Open();
        }

        // 切换外网 / 内网模式：保存配置，停用或恢复全部外网依赖，并同步所有界面入口
        public void ApplyNetworkMode()
        {
            AppData.SaveSettings();
            try { IslandMsgs.OnModeChanged(); } catch { }
            try { CsWeather.ApplyMode(); } catch { }
            RefreshWeatherEntry();
            try { ChuanShu.RefreshWidgets(); } catch { }
            try { if (Island.Form != null) Island.Form.NetworkModeChanged(); } catch { }
            try { BuildTray(); } catch { }
        }

        // 待办提醒：关闭后停止定时检查并收起窗口
        public void RefreshEventEntry()
        {
            if (miEvents != null) { miEvents.Available = AppData.EventsEnabled; miEvents.Visible = AppData.EventsEnabled; }
            if (AppData.EventsEnabled) { Reminders.Start(); ReminderEngine.Start(); }
            else
            {
                Reminders.Stop();
                ReminderEngine.Stop();
                ReminderEngine.ActiveKind = 0;
                if (eventsForm != null && !eventsForm.IsDisposed) eventsForm.Close();
            }
            try { ChuanShu.RefreshWidgets(); } catch { }
        }

        public void OpenEvents()
        {
            if (!AppData.EventsEnabled) return;
            Island.ShowModule("todo");
        }

        // 传书面板左栏/组件抽屉的「待办」：打开待办挂历（日历页），与灵动岛内喝水/活动提醒页区分开
        public void OpenCalendar()
        {
            if (!AppData.EventsEnabled) return;
            if (eventsForm == null || eventsForm.IsDisposed) eventsForm = new ReminderForm();
            eventsForm.Show();
            if (eventsForm.WindowState == FormWindowState.Minimized) eventsForm.WindowState = FormWindowState.Normal;
            eventsForm.BringToFront();
            eventsForm.Activate();
        }

        void ShowBalloon(int ms, string title, string text, ToolTipIcon icon)
        {
            try
            {
                if (tray == null || IsGameDndActive) return;
                tray.ShowBalloonTip(ms, title, text, icon);
            }
            catch { }
        }

        // 极磁状态气泡（下载完成等），不受「收到消息桌面通知」开关影响
        public void ShowDmBalloon(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            ShowBalloon(2500, I18n.T("pageDownload"), text, ToolTipIcon.Info);
        }

        void AddDmFromClipboard()
        {
            string text = "";
            try { text = Clipboard.GetText(); } catch { }
            text = (text ?? "").Trim();
            bool ok = text.StartsWith("magnet:?", StringComparison.OrdinalIgnoreCase)
                || text.StartsWith("ed2k://", StringComparison.OrdinalIgnoreCase)
                || text.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                || text.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                || text.StartsWith("ftp://", StringComparison.OrdinalIgnoreCase)
                || (text.EndsWith(".torrent", StringComparison.OrdinalIgnoreCase) && File.Exists(text));
            if (!ok) { ShowDmBalloon(I18n.T("dmClipNone")); return; }
            if (!AppData.DmEnabled) return;
            DmTask t = DmEngine.EnqueueExternal(text, "", I18n.T("dmFromClipboard"));
            if (t != null) ShowDmBalloon(I18n.F("dmQueuedFmt", t.FileName));
        }

        public void ToggleShelf()
        {
            if (shelfForm == null || shelfForm.IsDisposed)
            {
                shelfForm = new ShelfForm();
                shelfForm.FormClosed += delegate { shelfForm = null; };
                shelfForm.Show();
            }
            else if (shelfForm.Visible) shelfForm.Hide();
            else { shelfForm.Show(); shelfForm.Activate(); }
        }

        public void ShowClipHistory()
        {
            ClipHistory.Poll();
            if (clipForm == null || clipForm.IsDisposed)
            {
                clipForm = new ClipHistoryForm();
                clipForm.FormClosed += delegate { clipForm = null; };
                clipForm.Show();
            }
            else { clipForm.RefreshList(); clipForm.Show(); clipForm.Activate(); }
        }

        public void TakeScreenshot()
        {
            try { using (ShotForm f = new ShotForm()) f.ShowDialog(); }
            catch (Exception ex) { AppData.Log("截图失败：" + ex.Message); }
        }

        public void ShowToast(string title, string text)
        {
            ShowBalloon(Math.Max(1, Math.Min(60, AppData.CsTipSeconds)) * 1000, title, text, ToolTipIcon.Info);
        }

        // 按 uid / 昵称 / 备注（支持昵称包含匹配）找好友 uid
        public static string ResolvePeer(string key)
        {
            if (string.IsNullOrEmpty(key)) return "";
            key = key.Trim();
            lock (CsStore.Peers)
            {
                if (CsStore.Peers.ContainsKey(key)) return key;
                foreach (CsPeer p in CsStore.Peers.Values)
                {
                    if (string.Equals(p.Name, key, StringComparison.OrdinalIgnoreCase)) return p.Uid;
                    if (string.Equals(p.Remark, key, StringComparison.OrdinalIgnoreCase)) return p.Uid;
                }
                foreach (CsPeer p in CsStore.Peers.Values)
                {
                    if (!string.IsNullOrEmpty(p.Name) && p.Name.IndexOf(key, StringComparison.OrdinalIgnoreCase) >= 0) return p.Uid;
                    if (!string.IsNullOrEmpty(p.Remark) && p.Remark.IndexOf(key, StringComparison.OrdinalIgnoreCase) >= 0) return p.Uid;
                }
            }
            return "";
        }

        // 命令行/第二实例投递的请求：data/cli.txt 每行 DL|<url> / SEND|<uid>|<path> / SENDN|<好友名>|<path>
        public void DrainCliQueue()
        {
            try
            {
                string root = AppData.DataRoot;
                if (string.IsNullOrEmpty(root)) return;
                string f = Path.Combine(root, "cli.txt");
                if (!File.Exists(f)) return;
                string[] lines;
                try { lines = File.ReadAllLines(f, Encoding.UTF8); } catch { return; }
                try { File.Delete(f); } catch { }
                foreach (string raw in lines)
                {
                    string line = (raw ?? "").Trim();
                    if (line.Length == 0) continue;
                    if (line.StartsWith("DL|"))
                    {
                        string url = line.Substring(3).Trim();
                        if (url.Length == 0 || !AppData.DmEnabled) continue;
                        DmTask t = DmEngine.EnqueueExternal(url, "", I18n.T("dmFromClipboard"));
                        if (t != null) ShowDmBalloon(I18n.F("dmQueuedFmt", t.FileName));
                    }
                    else if (line.StartsWith("SEND|") || line.StartsWith("SENDN|"))
                    {
                        bool byName = line.StartsWith("SENDN|");
                        string[] a = line.Split(new char[] { '|' }, 3);
                        if (a.Length != 3 || a[1].Length == 0) continue;
                        if (!File.Exists(a[2]) && !Directory.Exists(a[2])) continue;
                        try
                        {
                            if (!AppData.CsEnabled) continue;
                            ChuanShu.EnsureStarted();
                            string targetUid = byName ? ResolvePeer(a[1]) : a[1];
                            if (targetUid.Length > 0) CsService.SendFile(targetUid, a[2]);
                        }
                        catch { }
                    }
                }
            }
            catch { }
        }

        // 桌面气泡提示：停留时间取「信息提示停留时间」配置
        public void ShowCsBalloon(string title, string text)
        {
            if (!AppData.CsNotify) return;
            ShowBalloon(Math.Max(1, Math.Min(60, AppData.CsTipSeconds)) * 1000, title, text, ToolTipIcon.Info);
        }

        // 用户上线提醒：由独立开关 CsOnlineNotify 控制，不受「收到消息桌面通知」限制。
        // 托盘折叠/主窗收起时也能看到好友上线，由 CsService 在状态从离线转在线时调用。
        public void ShowOnlineBalloon(string name)
        {
            if (!AppData.CsOnlineNotify || string.IsNullOrEmpty(name)) return;
            ShowBalloon(Math.Max(1, Math.Min(60, AppData.CsTipSeconds)) * 1000,
                I18n.T("pageChuanshu"), I18n.F("csOnlineFmt", name), ToolTipIcon.Info);
        }

        void BuildWallWidget()
        {
            if (wallWidget != null && !wallWidget.IsDisposed) return;
            if (!AppData.ShowWallWidget) return;
            try
            {
                // 只创建不直接显示：可见性统一交给 UpdateHubVisibility（开关 + 隐藏全部 + 全屏）
                wallWidget = new WallpaperWidget();
                wallWidget.Bounds = wallWidget.Desired;
            }
            catch (Exception ex) { AppData.Log("挂件创建失败: " + ex); }
        }

        public void SetWallWidget(bool show)
        {
            AppData.ShowWallWidget = show;
            AppData.SaveSettings();
            if (show) BuildWallWidget();
            else if (wallWidget != null && !wallWidget.IsDisposed)
            {
                wallWidget.Close();
                wallWidget = null;
            }
            UpdateHubVisibility();
        }

        // 全屏检测：统一覆盖灵动岛与壁纸挂件（此前只有灵动岛自己做）
        void StartFullWatch()
        {
            if (fullWatch != null) return;
            IntPtr startFg = Native.GetForegroundWindow();
            fullscreenNow = DetectFullscreen(startFg);
            IntPtr lastFg = startFg;
            fullWatch = new System.Windows.Forms.Timer();
            fullWatch.Interval = 200;   // 200ms 轮询：切回桌面 / 退出全屏后尽快恢复，避免接近 1 秒的延迟
            fullWatch.Tick += delegate
            {
                IntPtr fg = Native.GetForegroundWindow();
                bool now = DetectFullscreen(fg);
                bool fgChanged = fg != lastFg;
                lastFg = fg;
                if (now != fullscreenNow)
                {
                    fullscreenNow = now;
                    UpdateHubVisibility();
                }
                else if (fgChanged)
                {
                    // 切换到桌面 / 最小化窗口后立即重新避让，不让胶囊停在旧的避让位置或细线状态
                    try { Island.RefreshAvoidance(); } catch { }
                }
            };
            fullWatch.Start();
        }

        static bool IsShellFullscreenWindow(IntPtr fg)
        {
            if (fg == IntPtr.Zero || Native.IsDesktopShell(fg)) return true;
            StringBuilder sb = new StringBuilder(128);
            Native.GetClassName(fg, sb, sb.Capacity);
            string cls = sb.ToString();
            // 任务栏、托盘、开始菜单宿主、菜单与气泡类窗口即使铺满屏幕也不算全屏应用
            return cls == "Shell_TrayWnd" || cls == "Shell_SecondaryTrayWnd" || cls == "TrayNotifyWnd"
                || cls == "DV2ControlHost" || cls == "tooltips_class32" || cls == "#32768"
                || cls == "IME" || cls == "MSCTFIME UI";
        }

        static bool DetectFullscreen() { return DetectFullscreen(Native.GetForegroundWindow()); }

        static bool DetectFullscreen(IntPtr fg)
        {
            try
            {
                if (fg == IntPtr.Zero || !Native.IsWindow(fg) || !Native.IsWindowVisible(fg) || Native.IsIconic(fg)) return false;
                if (IsShellFullscreenWindow(fg)) return false;
                int cloaked = 0;
                try { if (Native.DwmGetWindowAttribute(fg, 14, out cloaked, sizeof(int)) == 0 && cloaked != 0) return false; } catch { }
                Native.RECT r;
                if (!Native.GetWindowRect(fg, out r)) return false;
                Screen sc = Screen.FromHandle(fg);
                Rectangle b = new Rectangle(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);
                // 覆盖整个显示器（含任务栏区）视为全屏 / 游戏；桌面 Progman/WorkerW 不算
                return b.Width >= sc.Bounds.Width && b.Height >= sc.Bounds.Height;
            }
            catch { return false; }
        }

        // 统一两枢纽（灵动岛 / 壁纸挂件）可见性：各自开关 + 隐藏全部 + 全屏自动隐藏
        public void UpdateHubVisibility()
        {
            try
            {
                bool show = !fullscreenNow;
                Island.SetVisible(show);   // 灵动岛常驻，不提供关闭开关；仅全屏/隐藏全部时临时收起
                if (wallWidget == null || wallWidget.IsDisposed) return;
                if (show && AppData.ShowWallWidget)
                {
                    if (!wallWidget.Visible) wallWidget.Show();
                    ArrangeWallWidget();
                }
                else if (wallWidget.Visible) wallWidget.Hide();
            }
            catch { }
        }

        public void RefreshIslandState()
        {
            if (miIsland != null) miIsland.Checked = true;
            UpdateHubVisibility();
        }

        public void RefreshIslandPaletteMenu()
        {
            if (miIslandPalette == null) return;
            for (int i = 0; i < miIslandPalette.DropDownItems.Count; i++)
            {
                ToolStripMenuItem it = miIslandPalette.DropDownItems[i] as ToolStripMenuItem;
                if (it != null) it.Checked = (string)it.Tag == AppData.IslandPalette;
            }
        }

        // 挂件避让：把顶部条（挂件高度范围）的禁放区间合并后，在空隙里选离当前位置最近的合法位
        // 禁放区间 = 灵动岛展开安全区 + 与顶部条垂直相交的可见方格
        public void ArrangeWallWidget()
        {
            if (wallWidget == null || wallWidget.IsDisposed || wallWidget.Dragging) return;
            int sw = Frost.ScreenWidth();
            // 用构造时算好的设计尺寸（Desired），不读 WinForms 的 Width/Height（首 Show 期间会临时失真）
            Rectangle des = wallWidget.Desired;
            int w = des.Width, h = des.Height;
            if (sw <= w) return;
            int cur = Math.Max(0, Math.Min(sw - w, wallWidget.Left));

            List<int[]> bans = new List<int[]>();
            // 灵动岛展开安全区：展开宽 468 逻辑，两侧各留 24 逻辑余量
            int zoneL = Math.Max(0, (sw - Dpi.S(468)) / 2 - Dpi.S(24));
            int zoneR = Math.Min(sw, zoneL + Dpi.S(468) + Dpi.S(48));
            if (zoneR > zoneL) bans.Add(new int[] { zoneL, zoneR });
            bans.Sort(delegate(int[] a, int[] b) { return a[0].CompareTo(b[0]); });

            int best = -1, bestDist = int.MaxValue;
            int pos = 0;
            for (int i = 0; i <= bans.Count; i++)
            {
                int segEnd = (i < bans.Count) ? Math.Min(sw, bans[i][0]) : sw;
                if (segEnd - pos >= w)
                {
                    int x = Math.Max(pos, Math.Min(segEnd - w, cur));
                    int dist = Math.Abs(x - cur);
                    if (dist < bestDist) { bestDist = dist; best = x; }
                }
                if (i < bans.Count) pos = Math.Max(pos, Math.Min(sw, bans[i][1]));
                if (pos >= sw) break;
            }
            if (best < 0) return;   // 屏幕顶部完全没有能放下的空隙：保持原位
            if (best != cur)
            {
                AppData.Log("挂件避让 " + cur + " -> " + best + " (sw=" + sw + " w=" + w + " h=" + h + " zone=" + zoneL + "-" + zoneR + " bans=" + bans.Count + ")");
                wallWidget.SetX(best);
            }
        }

        // 偏好设置「复位到右上角」：清掉记住的位置，回到默认右上（再按避让规则落到不压方格处）
        public void ResetWallWidgetPos()
        {
            AppData.WidgetX = -1;
            AppData.WidgetY = -1;
            AppData.SaveSettings();
            if (wallWidget == null || wallWidget.IsDisposed) return;
            int sw = Frost.ScreenWidth();
            wallWidget.SetX(sw - wallWidget.Width - Dpi.S(16));
            ArrangeWallWidget();
        }

        public void RefreshWidgetIcon()
        {
            if (wallWidget != null && !wallWidget.IsDisposed) wallWidget.RefreshIcon();
        }

        public void OpenBox()
        {
            if (!AppData.BoxEnabled) return;
            if (boxForm == null || boxForm.IsDisposed) boxForm = new BoxForm();
            boxForm.Show(); boxForm.Activate();
        }

        public void OpenSettings() { OpenSettings(null); }
        public void OpenWidgetSkin()
        {
            OpenSettings("general");
            if (settingsForm != null && !settingsForm.IsDisposed) settingsForm.ScrollToWidgetSkin();
        }
        public void ShowLevelRules()
        {
            using (LevelRulesForm f = new LevelRulesForm()) f.ShowDialog();
        }
        public void OpenSettings(string page)
        {
            if (settingsForm != null && !settingsForm.IsDisposed)
            {
                settingsForm.Text = I18n.T("settings");
                if (page != null) settingsForm.OpenPage(page);
                settingsForm.Activate();
                settingsForm.BringToFront();
                return;
            }
            settingsForm = new SettingsForm();
            settingsForm.FormClosed += delegate { settingsForm = null; };
            if (page != null) settingsForm.OpenPage(page);
            settingsForm.Show();
        }

        bool AllLocked()
        {
            if (AppData.Grids.Count == 0) return false;
            foreach (GridCfg g in AppData.Grids) if (!g.Locked) return false;
            return true;
        }

        static Bitmap StatusDot(string key)
        {
            Bitmap bmp = new Bitmap(16, 16);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                CsUi.DrawStatusIcon(g, key, 3, 3, 10);
            }
            return bmp;
        }

        static Bitmap TrayMenuIcon(string kind) { return Ui.MenuIcon(kind, Ui.LightMenuIcon); }

        // 以好友面板是否打开为准：服务常驻运行，不能拿 IsRunning() 判断，否则面板没开也显示“退出”
        string CsToggleText() { return ChuanShu.IsPanelOpen() ? I18n.T("exit") : I18n.T("open"); }

// 托盘（07-B 精简版）：一级 7 项不变；「格格桌面▸」→「灵动岛▸」，删新建方格/文件栏/显示隐藏方格/玻璃坞/修复屏幕外/
        // 音乐·活动·天气旧入口/极磁完成后动作/传书提示音·头像闪动·上线提醒；整理·布局·小工具并入灵动岛▸ 子菜单
        public void BuildTray()
        {
            // 先释放旧托盘图标与菜单，避免重复切换语言/主题后托盘出现多个图标
            if (tray != null)
            {
                tray.Visible = false;
                if (tray.ContextMenuStrip != null) tray.ContextMenuStrip.Dispose();
                tray.Dispose();
                tray = null;
            }
            ContextMenuStrip m = new ContextMenuStrip();

            // ---- 1. 格格传书 ▸ ----
            csRoot = new ToolStripMenuItem(I18n.T("pageChuanshu"), TrayMenuIcon("chat"));
            csRoot.Visible = AppData.CsEnabled;
            string[] sKeys = { "online", "away", "busy", "dnd", "invisible", "offline" };
            ToolStripMenuItem[] sItems = new ToolStripMenuItem[sKeys.Length];
            for (int si = 0; si < sKeys.Length; si++)
            {
                string k = sKeys[si];
                ToolStripMenuItem it = new ToolStripMenuItem(CsUi.StatusText(k), StatusDot(k));
                it.Checked = AppData.CsStatus == k;
                it.Click += delegate { ChuanShu.SetStatus(k); };
                sItems[si] = it;
                csRoot.DropDownItems.Add(it);
            }
            csRoot.DropDownItems.Add(new ToolStripSeparator());
            miCsToggle = new ToolStripMenuItem(CsToggleText(), TrayMenuIcon("chat"), delegate
            {
                if (ChuanShu.IsPanelOpen()) ChuanShu.ExitCs();
                else ChuanShu.Open();
                miCsToggle.Text = CsToggleText();
            });
            csRoot.DropDownItems.Add(miCsToggle);
            ToolStripMenuItem csTools = new ToolStripMenuItem(I18n.T("csTools"), TrayMenuIcon("mini"));
            csTools.DropDownItems.Add(new ToolStripMenuItem(I18n.T("csScreenshot"), TrayMenuIcon("mini"), delegate { ChuanShu.QuickCapture(); }));
            csTools.DropDownItems.Add(new ToolStripMenuItem(I18n.T("csFlashFile"), TrayMenuIcon("chat"), delegate { ChuanShu.QuickFlash(); }));
            csTools.DropDownItems.Add(new ToolStripMenuItem(I18n.T("csWebInbox"), TrayMenuIcon("mini"), delegate { ChuanShu.OpenWebInbox(); }));
            csRoot.DropDownItems.Add(csTools);

            // ---- 一级菜单顺序：灵动岛置顶，其次格格传书 ----
            miIsland = new ToolStripMenuItem(I18n.T("trayIsland"), TrayMenuIcon("mini"));
            miIsland.Checked = true;   // 常驻，不提供「显示灵动岛」关闭项

            miIslandPalette = new ToolStripMenuItem(I18n.T("islandPaletteTitle"));
            for (int ip = 0; ip < IslandPalette.Keys.Length; ip++)
            {
                string key = IslandPalette.Keys[ip];
                ToolStripMenuItem pit = new ToolStripMenuItem(IslandPalette.Name(key));
                pit.Tag = key;
                pit.Checked = AppData.IslandPalette == key;
                pit.Click += delegate { IslandPalette.Apply(key); };
                miIslandPalette.DropDownItems.Add(pit);
            }
            miIsland.DropDownItems.Add(miIslandPalette);

            ToolStripMenuItem msgRoot = new ToolStripMenuItem(I18n.T("islandMsgSourcesTitle"));
            for (int si2 = 0; si2 < IslandMsgs.Order.Length; si2++)
            {
                string mk = IslandMsgs.Order[si2];
                bool blocked = IslandMsgs.BlockedByIntranet(mk);
                ToolStripMenuItem msrc = CheckMenu(I18n.T("islandSrc_" + mk), !blocked && IslandMsgs.Configured(mk), delegate { IslandMsgs.Toggle(mk); TrayApp.Current.BuildTray(); });
                msrc.Enabled = !blocked;
                msgRoot.DropDownItems.Add(msrc);
            }
            miIsland.DropDownItems.Add(msgRoot);

            ToolStripMenuItem anchorRoot = new ToolStripMenuItem(I18n.T("islandAnchorTitle"));
            string[] aks = { "tc", "tl", "tr", "bc" };
            for (int ai = 0; ai < aks.Length; ai++)
            {
                string ak = aks[ai];
                anchorRoot.DropDownItems.Add(CheckMenu(I18n.T("islandAnchor_" + ak), AppData.IslandAnchor == ak, delegate
                {
                    AppData.IslandAnchor = ak; AppData.SaveSettings(); Island.Relayout();
                }));
            }
            anchorRoot.DropDownItems.Add(new ToolStripSeparator());
            anchorRoot.DropDownItems.Add(new ToolStripMenuItem(I18n.T("islandResetMain"), null, delegate
            {
                AppData.IslandAnchor = "tc"; AppData.SaveSettings(); Island.Relayout();
            }));
            miIsland.DropDownItems.Add(anchorRoot);

            ToolStripMenuItem scaleRoot = new ToolStripMenuItem(I18n.T("islandScaleTitle"));
            int[] scs = { 80, 100, 140 };
            for (int vi = 0; vi < scs.Length; vi++)
            {
                int vv = scs[vi];
                scaleRoot.DropDownItems.Add(CheckMenu(vv + "%", AppData.IslandScale == vv, delegate
                {
                    AppData.IslandScale = vv; AppData.SaveSettings(); Island.Relayout();
                }));
            }
            miIsland.DropDownItems.Add(scaleRoot);

            ToolStripMenuItem pinIt = CheckMenu(I18n.T("islandPinTitle"), AppData.IslandPinned, delegate
            {
                AppData.IslandPinned = !AppData.IslandPinned;
                AppData.SaveSettings();
                if (Island.Form != null) Island.Form.SyncPin(AppData.IslandPinned);
            });
            miIsland.DropDownItems.Add(pinIt);
            miIsland.DropDownItems.Add(new ToolStripSeparator());

            // 打开：天气 / 音乐 / 待办（旧「今日/音乐/工具」三页取消后保留的一行直达）
            ToolStripMenuItem openRoot = new ToolStripMenuItem(I18n.T("islandMenuOpen"));
            miWeather = new ToolStripMenuItem(I18n.T("weatherTitle"), TrayMenuIcon("mini"), delegate { OpenWeather(); });
            miWeather.Available = AppData.WeatherEnabled && !AppData.IntranetMode;
            miMusic = new ToolStripMenuItem(I18n.T("musicTitle"), TrayMenuIcon("mini"), delegate { OpenMusic(); });
            miMusic.Available = AppData.MusicEnabled;
            miEvents = new ToolStripMenuItem(I18n.T("eventTitle"), TrayMenuIcon("grid"), delegate { OpenEvents(); });
            miEvents.Available = AppData.EventsEnabled;
            openRoot.DropDownItems.Add(miWeather);
            openRoot.DropDownItems.Add(miMusic);
            openRoot.DropDownItems.Add(miEvents);
            miIsland.DropDownItems.Add(openRoot);

            // 整理 ▸
            ToolStripMenuItem orgRoot = new ToolStripMenuItem(I18n.T("trayOrganize"));
            miTidy = new ToolStripMenuItem(I18n.T("tidyDesktop"), TrayMenuIcon("tidy"), delegate { TidyDesktop(); });
            orgRoot.DropDownItems.Add(miTidy);
            miUndo = new ToolStripMenuItem(I18n.T("undoLast"), TrayMenuIcon("undo"), delegate { UndoLast(); });
            miUndo.ShortcutKeyDisplayString = "Ctrl+Alt+Z";
            orgRoot.DropDownItems.Add(miUndo);
            miLock = new ToolStripMenuItem(I18n.T("lockAllGrids"), TrayMenuIcon("lock"));
            miLock.Checked = AllLocked();
            miLock.Click += delegate
            {
                bool on = !AllLocked();
                foreach (GridCfg g in AppData.Grids) g.Locked = on;
                AppData.Save();
                miLock.Checked = on;
                Island.RefreshTags();
            };
            orgRoot.DropDownItems.Add(miLock);
            orgRoot.DropDownItems.Add(new ToolStripMenuItem(I18n.T("spaceCheck"), TrayMenuIcon("search"), delegate { using (SpaceCheckForm f = new SpaceCheckForm()) f.ShowDialog(); }));
            miIsland.DropDownItems.Add(orgRoot);

            // 小工具 ▸
            ToolStripMenuItem toolsRoot = new ToolStripMenuItem(I18n.T("trayTools"));
            toolsRoot.DropDownItems.Add(new ToolStripMenuItem(I18n.T("shelfTitle"), TrayMenuIcon("grid"), delegate { ToggleShelf(); }));
            toolsRoot.DropDownItems.Add(new ToolStripMenuItem(I18n.T("clipHistTitle"), TrayMenuIcon("grid"), delegate { ShowClipHistory(); }));
            toolsRoot.DropDownItems.Add(new ToolStripMenuItem(I18n.T("shotTitle"), TrayMenuIcon("search"), delegate { TakeScreenshot(); }));
            miIsland.DropDownItems.Add(toolsRoot);

            m.Items.Add(miIsland);
            m.Items.Add(csRoot);

            // ---- 3. 格格极磁 ▸（完成后动作 7 项已移入偏好设置 → 极磁）----
            dmRoot = new ToolStripMenuItem(I18n.T("pageDownload"), TrayMenuIcon("down"));
            dmRoot.Visible = AppData.DmEnabled;
            dmRoot.Click += delegate { DmForm.Open(); };
            miDmProgress = new ToolStripMenuItem(I18n.T("dmNoTask"), TrayMenuIcon("down"), delegate { DmForm.Open(); });
            dmRoot.DropDownItems.Add(miDmProgress);
            dmRoot.DropDownItems.Add(new ToolStripSeparator());
            dmRoot.DropDownItems.Add(new ToolStripMenuItem(I18n.T("dmOpenPanel"), TrayMenuIcon("mini"), delegate { DmForm.Open(); }));
            dmRoot.DropDownItems.Add(new ToolStripMenuItem(I18n.T("dmAddLink"), TrayMenuIcon("grid"), delegate { DmForm.Open(); }));
            dmRoot.DropDownItems.Add(new ToolStripMenuItem(I18n.T("dmAddFromClip"), TrayMenuIcon("down"), delegate { AddDmFromClipboard(); }));
            dmRoot.DropDownItems.Add(new ToolStripMenuItem(I18n.T("dmQrTitle"), TrayMenuIcon("grid"), delegate { using (DmQrForm f = new DmQrForm()) f.ShowDialog(); }));
            dmRoot.DropDownItems.Add(new ToolStripSeparator());
            dmRoot.DropDownItems.Add(new ToolStripMenuItem(I18n.T("dmResumeAll"), TrayMenuIcon("mini"), delegate { DmEngine.ResumeAll(); }));
            dmRoot.DropDownItems.Add(new ToolStripMenuItem(I18n.T("dmStopAll"), TrayMenuIcon("eye"), delegate { DmEngine.StopAll(); }));
            dmRoot.DropDownItems.Add(new ToolStripMenuItem(I18n.T("dmRetryFailed"), TrayMenuIcon("mini"), delegate { DmEngine.RetryFailed(); }));
            m.Items.Add(dmRoot);

            // ---- 4. 格格宝盒 ----
            miBox = new ToolStripMenuItem(I18n.T("pageBox"), TrayMenuIcon("grid"), delegate { OpenBox(); });
            miBox.Available = AppData.BoxEnabled;
            miBox.Visible = AppData.BoxEnabled;
            m.Items.Add(miBox);

            // ---- 5-7. 搜索 / 偏好设置 / 退出 ----
            string searchMenuLabel = I18n.T("searchFile");
            string curSearchHotkey = (AppData.HotkeySearch ?? "").Trim();
            if (curSearchHotkey.Length > 0) searchMenuLabel = searchMenuLabel.Replace("Ctrl+Alt+S", curSearchHotkey);
            m.Items.Add(new ToolStripMenuItem(searchMenuLabel, TrayMenuIcon("search"), delegate { Search(); }));
            m.Items.Add(new ToolStripMenuItem(I18n.T("settings"), TrayMenuIcon("gear"), delegate { OpenSettings(); }));
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(new ToolStripMenuItem(I18n.T("exit"), TrayMenuIcon("exit"), delegate { ExitApp(); }));
            // 全部菜单/子菜单建好后再递归套用固定白底配色（Opening 时还会再刷新一次，覆盖动态项）
            Ui.StyleMenuLight(m);

            tray = new NotifyIcon();
            tray.Icon = MakeIcon();
            tray.Text = I18n.T("appName");
            lastTrayUnread = -1;   // 托盘重建后强制刷新一次角标
            tray.ContextMenuStrip = m;
            m.Opening += delegate
            {
                if (csRoot != null) csRoot.Visible = AppData.CsEnabled;
                if (dmRoot != null) dmRoot.Visible = AppData.DmEnabled;
                if (miBox != null) { miBox.Available = AppData.BoxEnabled; miBox.Visible = AppData.BoxEnabled; }
                RefreshTrayDmProgress();
                CsShellMenu.Sync(AppData.CsEnabled && ChuanShu.IsPanelOpen());   // 兜底：右键菜单与面板开关保持一致
                if (miUndo != null) miUndo.Enabled = FileUndo.CanUndo;
                for (int si = 0; si < sKeys.Length; si++) sItems[si].Checked = AppData.CsStatus == sKeys[si];
                miCsToggle.Text = CsToggleText();
                miIsland.Checked = true;
                pinIt.Checked = AppData.IslandPinned;
                RefreshIslandPaletteMenu();
                foreach (ToolStripItem ti in anchorRoot.DropDownItems)
                {
                    ToolStripMenuItem mi = ti as ToolStripMenuItem;
                    if (mi != null && mi.Tag != null) mi.Checked = (string)mi.Tag == AppData.IslandAnchor;
                }
                foreach (ToolStripItem ti in scaleRoot.DropDownItems)
                {
                    ToolStripMenuItem mi = ti as ToolStripMenuItem;
                    if (mi != null && mi.Tag != null) mi.Checked = (string)mi.Tag == AppData.IslandScale.ToString();
                }
                for (int qi = 0; qi < msgRoot.DropDownItems.Count && qi < IslandMsgs.Order.Length; qi++)
                {
                    ToolStripMenuItem mi = msgRoot.DropDownItems[qi] as ToolStripMenuItem;
                    string mk2 = IslandMsgs.Order[qi];
                    bool blocked = IslandMsgs.BlockedByIntranet(mk2);
                    if (mi != null) { mi.Enabled = !blocked; mi.Checked = !blocked && IslandMsgs.Configured(mk2); }
                }
                miLock.Checked = AllLocked();
            };
            // 给锚点/缩放项打 Tag，供 Opening 回显勾选
            string[] akeys = { "tc", "tl", "tr", "bc" };
            for (int ai = 0; ai < akeys.Length && ai < anchorRoot.DropDownItems.Count; ai++)
            {
                ToolStripMenuItem mi = anchorRoot.DropDownItems[ai] as ToolStripMenuItem;
                if (mi != null) mi.Tag = akeys[ai];
            }
            int[] svals = { 80, 100, 140 };
            for (int vi = 0; vi < svals.Length && vi < scaleRoot.DropDownItems.Count; vi++)
            {
                ToolStripMenuItem mi = scaleRoot.DropDownItems[vi] as ToolStripMenuItem;
                if (mi != null) mi.Tag = svals[vi].ToString();
            }
            tray.Visible = true;
            tray.DoubleClick += delegate { ChuanShu.Open(); };
            try { if (AppData.EventsEnabled) Reminders.Start(); } catch { }
        }

        ToolStripMenuItem CheckMenu(string text, bool on, EventHandler click)
        {
            ToolStripMenuItem it = new ToolStripMenuItem(text);
            it.Checked = on;
            if (click != null) it.Click += click;
            return it;
        }

        // 桌面方格已并入灵动岛展开态：不创建独立窗口，只把桌面成员按 order.txt 收回方格目录并刷新标签。
        void BuildGrids()
        {
            try { IslandGrids.CollectOnStart(); } catch (Exception ex) { AppData.Log("收回方格成员失败：" + ex.Message); }
            DesktopIconAlign.Schedule(1600);
            Island.RefreshTags();
        }

        public void UndoLast()
        {
            bool ok = FileUndo.UndoLast();
            if (ok)
            {
                RefreshAll();
                ShowBalloon(1400, I18n.T("appName"), I18n.T("undoDone"), ToolTipIcon.Info);
            }
            else ShowBalloon(1400, I18n.T("appName"), I18n.T("undoEmpty"), ToolTipIcon.Info);
        }

        public void NewGrid()
        {
            try
            {
                string name = IslandGrids.PromptText(I18n.T("islandTagNew"), "", I18n.T("islandTagName"));
                if (string.IsNullOrEmpty(name)) return;
                IslandGrids.NewTag(name);
                if (Island.Form != null) Island.Form.RefreshAll(true);
            }
            catch (Exception ex) { AppData.Log("新建标签失败: " + ex.Message); }
        }

        void PreloadSearch()
        {
            if (searchForm != null && !searchForm.IsDisposed) return;
            searchForm = new SearchForm();
            searchForm.FormClosed += delegate { searchForm = null; };
            searchForm.PrepareForOpen();
        }

        public void Search()
        {
            if (searchForm == null || searchForm.IsDisposed)
            {
                searchForm = new SearchForm();
                searchForm.FormClosed += delegate { searchForm = null; };
                try { searchForm.PrepareForOpen(); } catch { }
            }
            searchForm.OpenForSearch();
        }

        public void TidyNow() { TidyDesktop(); }
        public void UninstallNow() { Uninstall(); }
        public void ExitNow() { ExitApp(); }

        void TidyDesktop()
        {
            if (MsgBox.Show(I18n.T("tidyConfirm"),
                I18n.T("appName"), MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            try { AppData.CollectDesktopItems(); } catch (Exception ex) { AppData.Log("整理桌面失败：" + ex.Message); }
            try { if (Island.Form != null) Island.Form.RefreshAll(true); } catch { }
            if (tray != null) ShowBalloon(1600, I18n.T("appName"), I18n.T("tidyDoneDesk"), ToolTipIcon.Info);
        }

        void ShowEula()
        {
            string p = AppData.InstallFile("使用协议.txt");
            if (File.Exists(p))
            {
                try
                {
                    string oldText = File.ReadAllText(p, Encoding.UTF8);
                    string newText = BuildVersion.NormalizeAgreement(oldText);
                    if (newText != oldText) File.WriteAllText(p, newText, new UTF8Encoding(false));
                }
                catch { }
                Process.Start("notepad.exe", "\"" + p + "\"");
            }
            else MsgBox.Show(I18n.T("eulaMissing"), I18n.T("appName"));
        }

        void Uninstall()
        {
            // 卸载前先把方格内图标/文件夹释放回桌面，再交给卸载程序清理
            ReleaseAllNow();
            string un = AppData.InstallFile("Uninstall.exe");
            if (File.Exists(un)) Process.Start(un);
            else MsgBox.Show(I18n.F("uninstallMissing", AppData.InstallDir), I18n.T("appName"));
        }

        void ExitApp()
        {
            ReleaseAll();
            try { if (searchForm != null && !searchForm.IsDisposed) searchForm.CloseForExit(); } catch { }
            try { Notes.SaveAll(); } catch { }
            try { DmEngine.SetEnabled(false); DmForm.CloseAll(); DmData.Save(); } catch { }
            AppData.Save();
            try { Native.UnregisterHotKey(hk.Handle, 1); } catch { }
            try { Native.UnregisterHotKey(hk.Handle, 2); } catch { }
            tray.Visible = false;
            Application.Exit();
            Environment.Exit(0);   // 确保进程整体退出，释放单实例互斥体，避免退出后从开始菜单再次唤起无响应
        }

        public void ReleaseAllNow() { ReleaseAll(); }

        bool released;

        // 退出前把各普通格的实体文件/文件夹释放回桌面，取消文件夹隐藏；幂等，任意退出路径都可安全调用
        void ReleaseAll()
        {
            if (released) return;
            released = true;
            try { CsService.Stop(); } catch { }
            try
            {
                IslandGrids.ReleaseOnExit();   // 无窗口版：把各标签方格里的文件移回桌面
                AppData.RestoreDesktopFolders();
            }
            catch (Exception ex) { AppData.Log("退出释放异常: " + ex); }
        }

        // ---------------- 自启 ----------------
        public static bool IsAutoStart()
        {
            return GeGeWuStartup.IsEnabled();
        }

        public static void SetAutoStart(bool on)
        {
            try
            {
                if (!GeGeWuStartup.SetEnabled(on, Application.ExecutablePath))
                    AppData.Log("自启设置失败：未能写入计划任务或注册表");
            }
            catch (Exception ex) { AppData.Log("自启设置失败：" + ex.Message); }
        }

        // ---------------- 桌面快捷方式 ----------------
        static string DesktopLnk
        {
            get
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                    "格格坞.lnk");
            }
        }

        public static bool IsDesktopShortcut()
        {
            try { return File.Exists(DesktopLnk); } catch { return false; }
        }

        public static void SetDesktopShortcut(bool on)
        {
            try
            {
                if (on)
                {
                    Type t = Type.GetTypeFromProgID("WScript.Shell");
                    object shell = Activator.CreateInstance(t);
                    object sc = t.InvokeMember("CreateShortcut", System.Reflection.BindingFlags.InvokeMethod, null, shell, new object[] { DesktopLnk });
                    Type st = sc.GetType();
                    st.InvokeMember("TargetPath", System.Reflection.BindingFlags.SetProperty, null, sc, new object[] { Application.ExecutablePath });
                    st.InvokeMember("WorkingDirectory", System.Reflection.BindingFlags.SetProperty, null, sc, new object[] { Path.GetDirectoryName(Application.ExecutablePath) });
                    st.InvokeMember("Description", System.Reflection.BindingFlags.SetProperty, null, sc, new object[] { "格格坞：桌面分区整理" });
                    st.InvokeMember("IconLocation", System.Reflection.BindingFlags.SetProperty, null, sc, new object[] { Application.ExecutablePath + ",0" });
                    st.InvokeMember("Save", System.Reflection.BindingFlags.InvokeMethod, null, sc, null);
                }
                else
                {
                    try { File.Delete(DesktopLnk); } catch { }
                }
            }
            catch (Exception ex) { AppData.Log("桌面快捷方式设置失败：" + ex.Message); }
        }

        // 挂到系统“右键 → 新建”子菜单：伪扩展名 + ShellNew 壳扩展
        const string ShellVerbKey = @"Software\Classes\Directory\Background\shell\GeGeWuNewGrid"; // 旧版顶层动词，卸载时清理
        const string ExtKey = @"Software\Classes\.ggwgrid";
        const string ProgIdName = "GeGeWuGridFile";

        public static void RegisterShellMenu()
        {
            try
            {
                string exe = Application.ExecutablePath;
                string cmd = "\"" + exe + "\" --newgrid";
                try { Registry.CurrentUser.DeleteSubKeyTree(ShellVerbKey); } catch { }

                // 新建菜单图标：优先用安装目录自带的多尺寸高清 app.ico，缺失时再用托盘运行时图标兜底
                string icoPath = Path.Combine(AppData.InstallDir, "app.ico");
                if (!File.Exists(icoPath)) icoPath = AppData.InstallFile("app.ico");
                if (!File.Exists(icoPath))
                {
                    try
                    {
                        using (Icon ic = Ui.AppIcon())
                        using (FileStream fs = File.Create(icoPath))
                            ic.Save(fs);
                    }
                    catch { icoPath = exe; }
                }

                using (RegistryKey ext = Registry.CurrentUser.CreateSubKey(ExtKey))
                {
                    ext.SetValue("", ProgIdName);
                    using (RegistryKey sn = ext.CreateSubKey("ShellNew"))
                        sn.SetValue("Command", cmd);
                }
                using (RegistryKey prog = Registry.CurrentUser.CreateSubKey(@"Software\Classes\" + ProgIdName))
                {
                    prog.SetValue("", "格格坞方格");
                    prog.SetValue("FriendlyTypeName", "格格坞方格");
                    using (RegistryKey ic = prog.CreateSubKey("DefaultIcon"))
                        ic.SetValue("", "\"" + icoPath + "\",0");
                    using (RegistryKey sn = prog.CreateSubKey("ShellNew"))
                        sn.SetValue("Command", cmd);
                }
            }
            catch (Exception ex) { AppData.Log("新建菜单注册失败：" + ex.Message); }
        }

        public static void UnregisterShellMenu()
        {
            try { Registry.CurrentUser.DeleteSubKeyTree(ShellVerbKey); } catch { }
            try { Registry.CurrentUser.DeleteSubKeyTree(ExtKey); } catch { }
            try { Registry.CurrentUser.DeleteSubKeyTree(@"Software\Classes\" + ProgIdName); } catch { }
        }
    }

    // ---------------- 使用指引向导（分步，可跳过，托盘菜单可再次打开） ----------------
    // 全屏可点穿的聚光灯叠加层：柔和压暗 + 手指指示 + 云朵气泡（真分层 ULW 渲染）
    // 顶部悬浮枢纽公共基类：统一无边框 / TopMost / 不抢焦点 / 圆角 Region / 定时器登记与随窗口释放
    class HubForm : Form
    {
        readonly List<System.Windows.Forms.Timer> hubTimers = new List<System.Windows.Forms.Timer>();

        public HubForm()
        {
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            MaximizeBox = false;
            MinimizeBox = false;
            TopMost = true;
            DoubleBuffered = true;
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected System.Windows.Forms.Timer NewTimer(int interval, EventHandler tick)
        {
            System.Windows.Forms.Timer t = new System.Windows.Forms.Timer();
            t.Interval = interval;
            if (tick != null) t.Tick += tick;
            hubTimers.Add(t);
            return t;
        }

        // 圆角 Region 裁剪：无边框窗口默认直角，按半径裁出圆角
        protected void SetRoundRegion(int rad)
        {
            try
            {
                if (Width <= 0 || Height <= 0) return;
                using (GraphicsPath gp = RoundedPath(new Rectangle(0, 0, Width, Height), rad))
                    Region = new Region(gp);
            }
            catch { }
        }

        public static GraphicsPath RoundedPath(Rectangle r, int rad)
        {
            GraphicsPath gp = new GraphicsPath();
            int d = rad * 2;
            if (d <= 0) { gp.AddRectangle(r); gp.CloseFigure(); return gp; }
            gp.AddArc(r.X, r.Y, d, d, 180, 90);
            gp.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            gp.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            gp.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            gp.CloseFigure();
            return gp;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                foreach (System.Windows.Forms.Timer t in hubTimers) { try { t.Stop(); t.Dispose(); } catch { } }
                hubTimers.Clear();
            }
            base.Dispose(disposing);
        }
    }

    // 活动 / 喝水提醒引擎：TrayApp 级常驻，不依赖壁纸挂件窗口；关闭挂件后提醒照常工作
    static class ReminderEngine
    {
        static System.Windows.Forms.Timer tick;
        static DateTime lastActivity = DateTime.Now, lastWater = DateTime.Now;
        public static int ActiveKind;   // 0 无 / 1 活动 / 2 喝水：灵动岛收起胶囊与待办页共用

        public static DateTime NextActivity { get { return lastActivity.AddMinutes(Math.Max(1, AppData.RemindActivityMin)); } }
        public static DateTime NextWater { get { return lastWater.AddMinutes(Math.Max(1, AppData.RemindWaterMin)); } }
        public static DateTime LastActivityAt { get { return lastActivity; } }
        public static DateTime LastWaterAt { get { return lastWater; } }
        public static double ActivityProgress
        {
            get
            {
                double iv = Math.Max(1, AppData.RemindActivityMin);
                return Math.Max(0, Math.Min(1, (DateTime.Now - lastActivity).TotalMinutes / iv));
            }
        }
        public static double WaterProgress
        {
            get
            {
                double iv = Math.Max(1, AppData.RemindWaterMin);
                return Math.Max(0, Math.Min(1, (DateTime.Now - lastWater).TotalMinutes / iv));
            }
        }

        public static int CupsToday()
        {
            EnsureWaterDay();
            return AppData.RemindWaterCups;
        }

        static void EnsureWaterDay()
        {
            string today = DateTime.Now.ToString("yyyy-MM-dd");
            if (AppData.RemindWaterDay != today)
            {
                AppData.RemindWaterDay = today;
                AppData.RemindWaterCups = 0;
            }
        }

        static void NotifyIsland()
        {
            try { if (Island.Form != null) { Island.Form.RefreshMsgs(); Island.Form.Invalidate(); } } catch { }
        }

        public static void DoneActivity()
        {
            lastActivity = DateTime.Now;
            if (ActiveKind == 1) ActiveKind = 0;
            NotifyIsland();
        }

        public static void AddWaterCup()
        {
            EnsureWaterDay();
            AppData.RemindWaterCups = Math.Min(99, AppData.RemindWaterCups + 1);
            lastWater = DateTime.Now;
            if (ActiveKind == 2) ActiveKind = 0;
            try { AppData.SaveSettings(); } catch { }
            NotifyIsland();
        }

        public static void Snooze(bool activity, int minutes)
        {
            minutes = Math.Max(1, Math.Min(120, minutes));
            int iv = Math.Max(1, activity ? AppData.RemindActivityMin : AppData.RemindWaterMin);
            DateTime last = DateTime.Now.AddMinutes(minutes - iv);
            if (activity) lastActivity = last; else lastWater = last;
            ActiveKind = 0;
            NotifyIsland();
        }

        public static void Start()
        {
            if (tick != null) return;
            lastActivity = DateTime.Now;
            lastWater = DateTime.Now;
            tick = new System.Windows.Forms.Timer();
            tick.Interval = 15000;
            tick.Tick += delegate { Check(); };
            tick.Start();
        }

        public static void Stop()
        {
            if (tick != null) { try { tick.Stop(); tick.Dispose(); } catch { } tick = null; }
        }

        static void Check()
        {
            if (!AppData.EventsEnabled) { ActiveKind = 0; return; }
            if (TrayApp.IsGameDndActive) return;   // 游戏 / 全屏免打扰：活动与喝水提醒顺延到退出后
            EnsureWaterDay();
            DateTime now = DateTime.Now;
            if (AppData.RemindActivity && (now - lastActivity).TotalMinutes >= AppData.RemindActivityMin)
            {
                lastActivity = now;
                Show(true);
            }
            else if (AppData.RemindWater && (now - lastWater).TotalMinutes >= AppData.RemindWaterMin)
            {
                lastWater = now;
                Show(false);
            }
        }

        public static void SetEnabled(bool activity, bool on)
        {
            if (activity) AppData.RemindActivity = on; else AppData.RemindWater = on;
            AppData.SaveSettings();
            Reset(activity);
        }

        public static void SetMin(bool activity, int v)
        {
            v = Math.Max(1, Math.Min(480, v));
            if (activity) AppData.RemindActivityMin = v; else AppData.RemindWaterMin = v;
            AppData.SaveSettings();
            Reset(activity);
        }

        public static void Reset(bool activity)
        {
            if (activity) lastActivity = DateTime.Now; else lastWater = DateTime.Now;
        }

        static void Show(bool activity)
        {
            if (!AppData.EventsEnabled) { ActiveKind = 0; return; }
            if (TrayApp.IsGameDndActive) { ActiveKind = 0; return; }
            // 提醒并入灵动岛：不再弹出独立 RemindToast 窗口
            ActiveKind = activity ? 1 : 2;
            NotifyIsland();
        }
    }

    // 桌面右上角壁纸挂件：圆形 logo + 细线，左键下拉换壁纸，可拖动位置并记住
    class WallpaperWidget : HubForm
    {
        int D, TopGap, MaxPull, PadX;
        // 回弹时长由设置项 SnapMs 决定（10..100 ms）
        Bitmap icon;
        Rectangle desired;
        ContextMenuStrip menu;
        public Rectangle Desired { get { return desired; } }
        public bool Dragging { get { return dragging; } }

        bool dragging;
        Point dragStart;
        Point winStart;
        int mode;                        // 0 未判定 / 1 自由拖动 / 2 下拉换壁纸
        int pull;                         // 当下下拉距离（px）
        System.Windows.Forms.Timer anim;
        System.Windows.Forms.Timer switchLater;
        double animT, animFrom;
        int animMs;

        public WallpaperWidget()
        {
            D = Dpi.S(40);
            TopGap = Dpi.S(12);
            MaxPull = Dpi.S(80);
            PadX = Dpi.S(16);
            MinimumSize = Size.Empty;
            Text = "壁纸挂件";
            Icon = Ui.AppIcon();
            TransparencyKey = Color.Magenta;
            BackColor = Color.Magenta;
            Cursor = Cursors.Hand;

            int w = D + PadX, h = TopGap + D + MaxPull;
            int sw = Frost.ScreenWidth();
            int x;
            if (AppData.WidgetX >= 0) x = AppData.WidgetX;
            else x = sw - w - Dpi.S(16);
            x = Math.Max(0, Math.Min(sw - w, x));
            int y = 0;   // 始终吸附顶部，只记住左右位置
            desired = new Rectangle(x, y, w, h);
            ClientSize = new Size(w, h);
            Location = desired.Location;
            icon = Skin.WidgetBitmap(AppData.WidgetIcon, D);

            anim = NewTimer(12, AnimTick);
            switchLater = NewTimer(30, delegate { switchLater.Stop(); SwitchNext(); });

            Paint += PaintWidget;
            MouseDown += MouseDownWidget;
            MouseMove += MouseMoveWidget;
            MouseUp += MouseUpWidget;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Bounds = desired;
            BringToFront();
        }

        // 由 TrayApp 在启动 / 方格排布 / 轮询时调用：把挂件推到不压方格也不压灵动岛的位置
        public void SetX(int x)
        {
            int sw = Frost.ScreenWidth();
            x = Math.Max(0, Math.Min(Math.Max(0, sw - Width), x));
            desired.X = x;
            if (x == Left) return;
            Location = new Point(x, 0);
        }

        void PaintWidget(object s, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Color.Magenta);
            int cx = Width / 2;
            int logoY = TopGap + pull;
            using (Pen line = new Pen(Theme.Hint, 1f))
                g.DrawLine(line, cx, 0, cx, logoY);
            g.DrawImage(icon, cx - D / 2, logoY, D, D);
        }

        void MouseDownWidget(object s, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            dragging = true;
            mode = 0;
            dragStart = Cursor.Position;
            winStart = Location;
            anim.Stop();
            Capture = true;
        }

        void MouseMoveWidget(object s, MouseEventArgs e)
        {
            if (!dragging) return;
            int dx = Cursor.Position.X - dragStart.X;
            int dy = Cursor.Position.Y - dragStart.Y;
            if (mode == 0)
            {
                if (Math.Abs(dx) < 4 && Math.Abs(dy) < 4) return;
                mode = Math.Abs(dy) >= Math.Abs(dx) ? 2 : 1;
            }
            if (mode == 1)
            {
                int sw = Frost.ScreenWidth();
                int nx = Math.Max(0, Math.Min(sw - Width, winStart.X + dx));
                Location = new Point(nx, 0);   // 垂直吸附顶部，仅左右移动
            }
            else
            {
                pull = Math.Max(0, Math.Min(MaxPull, dy));
                Invalidate();
            }
        }

        void MouseUpWidget(object s, MouseEventArgs e)
        {
            Capture = false;
            if (e.Button == MouseButtons.Right)
            {
                ShowMenu();
                return;
            }
            if (e.Button != MouseButtons.Left) return;
            dragging = false;
            if (mode == 1)
            {
                if (TrayApp.Current != null) TrayApp.Current.ArrangeWallWidget();
                AppData.WidgetX = Location.X;
                AppData.WidgetY = -1;
                Location = new Point(Location.X, 0);
                AppData.SaveSettings();
            }
            else
            {
                bool needSwitch = pull > 12;
                StartSnapBack();            // 先回弹复位，延迟一拍再切壁纸，避免复位被换壁纸阻塞
                if (needSwitch) { switchLater.Stop(); switchLater.Start(); }
            }
        }

        void StartSnapBack()
        {
            animFrom = pull;
            animT = 0;
            animMs = 0;
            anim.Start();
        }

        void AnimTick(object s, EventArgs e)
        {
            animMs += anim.Interval;
            int dur = Math.Max(10, Math.Min(100, AppData.SnapMs));
            animT = Math.Min(1, animMs / (double)dur);
            if (animT >= 1)
            {
                animT = 1;
                pull = 0;
                anim.Stop();
            }
            else
            {
                double k = 1 - Math.Pow(1 - animT, 3);   // ease-out
                pull = (int)(animFrom * (1 - k));
            }
            Invalidate();
        }

        public static bool WallMenuHidden(string key)
        {
            string h = AppData.WallMenuHidden ?? "";
            foreach (string t in h.Split(','))
                if (t.Trim() == key) return true;
            return false;
        }

        public static void SetWallMenuHidden(string key, bool hidden)
        {
            if (key != "skin" && key != "level" && key != "hide") return;
            List<string> keys = new List<string>();
            string h = AppData.WallMenuHidden ?? "";
            foreach (string t in h.Split(','))
            {
                string k = t.Trim();
                if (k.Length == 0 || k == "wall" || k == key || keys.Contains(k)) continue;
                if (k == "skin" || k == "level" || k == "hide") keys.Add(k);
            }
            if (hidden) keys.Add(key);
            AppData.WallMenuHidden = string.Join(",", keys.ToArray());
            AppData.SaveSettings();
        }

        // 壁纸挂件右键菜单：更换挂件 / 等级规则 / 隐藏挂件，支持右键菜单定制（勾选显隐，持久化到 settings.ini）
        void ShowMenu()
        {
            if (menu != null && !menu.IsDisposed) { try { menu.Dispose(); } catch { } }
            ContextMenuStrip cm = new ContextMenuStrip();
            Ui.StyleMenuLight(cm);
            bool any = false;
            if (!WallMenuHidden("skin"))
            {
                ToolStripMenuItem widget = new ToolStripMenuItem(I18n.T("wallMenuSkin"));
                widget.Click += delegate { if (TrayApp.Current != null) TrayApp.Current.OpenWidgetSkin(); };
                cm.Items.Add(widget); any = true;
            }
            if (!WallMenuHidden("level"))
            {
                ToolStripMenuItem level = new ToolStripMenuItem(I18n.T("wallMenuLevel"));
                level.Click += delegate { if (TrayApp.Current != null) TrayApp.Current.ShowLevelRules(); };
                cm.Items.Add(level); any = true;
            }
            if (!WallMenuHidden("hide"))
            {
                if (any) cm.Items.Add(new ToolStripSeparator());
                ToolStripMenuItem hide = new ToolStripMenuItem(I18n.T("hideWidget"));
                hide.Click += delegate { TrayApp.Current.SetWallWidget(false); };
                cm.Items.Add(hide); any = true;
            }
            if (any) cm.Items.Add(new ToolStripSeparator());
            ToolStripMenuItem custom = new ToolStripMenuItem(I18n.T("wallMenuCustom"));
            cm.Items.Add(custom);
            menu = cm;
            string[] optKeys = { "skin", "level", "hide" };
            string[] optLabels = { I18n.T("wallMenuSkin"), I18n.T("wallMenuLevel"), I18n.T("hideWidget") };
            for (int i = 0; i < optKeys.Length; i++)
            {
                string k = optKeys[i];
                ToolStripMenuItem sub = new ToolStripMenuItem(optLabels[i]);
                sub.Checked = !WallMenuHidden(k);
                sub.Click += delegate
                {
                    bool wasVisible = !WallMenuHidden(k);
                    SetWallMenuHidden(k, wasVisible);
                    sub.Checked = !wasVisible;
                };
                custom.DropDownItems.Add(sub);
            }
            cm.Show(this, new Point(Width / 2, Height / 2));
            BringToFront();
        }

        public void RefreshIcon()
        {
            icon = Skin.WidgetBitmap(AppData.WidgetIcon, D);
            Invalidate();
        }

        void SwitchNext()
        {
            string[] files = Frost.ListSlideShow();
            AppData.Log("挂件换壁纸：候选 " + files.Length);
            if (files.Length <= 1) return;   // 系统幻灯片不足两张不动作
            string cur = Frost.CurrentPath();
            string curName = cur == null ? "" : Path.GetFileName(cur).ToLowerInvariant();
            int idx = 0;
            for (int i = 0; i < files.Length; i++)
                if (Path.GetFileName(files[i]).ToLowerInvariant() == curName) { idx = i; break; }
            string next = files[(idx + 1) % files.Length];
            AppData.Log("切换到: " + next);
            if (!Frost.SetWallpaper(next)) { AppData.Log("设置壁纸失败"); return; }
            Frost.Reset();
            TrayApp.Current.RefreshAll();
        }
    }

    // 挂件提醒浮层：轻量卡片，10 秒自动消失，可点「知道了」或「关闭此类提醒」
    class RemindToast : Form
    {
        bool activity;
        System.Windows.Forms.Timer autoClose;

        public RemindToast(bool act, int minutes)
        {
            activity = act;
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            MaximizeBox = false; MinimizeBox = false;
            Text = act ? "活动提醒" : "喝水提醒";
            Ui.ApplyDialogStyle(this);   // 与格格坞其它弹窗共用同一底色 + 全局弹窗背景，不单独设计一套
            Font = new Font("Microsoft YaHei", 9.5f);
            DoubleBuffered = true;
            ClientSize = new Size(Dpi.S(268), Dpi.S(124));

            Label title = new Label();
            title.Text = act ? "该起来活动一下啦" : "该喝水啦";
            title.Font = new Font("Microsoft YaHei", 11f, FontStyle.Bold);
            title.ForeColor = Theme.Text;
            title.BackColor = Color.Transparent;
            title.SetBounds(Dpi.S(18), Dpi.S(14), Dpi.S(236), Dpi.S(26));
            Controls.Add(title);

            Label body = new Label();
            body.Text = act
                ? "已经 " + minutes + " 分钟了，站起来走动走动、远眺一会儿吧"
                : "已经 " + minutes + " 分钟了，喝杯水补充一下水分吧";
            body.ForeColor = Theme.Hint;
            body.Font = new Font("Microsoft YaHei", 9f);
            body.BackColor = Color.Transparent;
            body.SetBounds(Dpi.S(18), Dpi.S(44), Dpi.S(236), Dpi.S(40));
            Controls.Add(body);

            Label off = new Label();
            off.Text = "关闭此类提醒";
            off.ForeColor = Theme.Hint;
            off.BackColor = Color.Transparent;
            off.Font = new Font("Microsoft YaHei", 8.5f);
            off.Cursor = Cursors.Hand;
            off.SetBounds(Dpi.S(18), Dpi.S(92), Dpi.S(120), Dpi.S(22));
            off.Click += delegate
            {
                if (activity) AppData.RemindActivity = false; else AppData.RemindWater = false;
                AppData.SaveSettings();
                Close();
            };
            Controls.Add(off);

            Button ok = Ui.ModernButton("知道了", true);
            ok.SetBounds(Dpi.S(176), Dpi.S(88), Dpi.S(80), Dpi.S(28));
            ok.Click += delegate { Close(); };
            Controls.Add(ok);

            Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen p = new Pen(Theme.Border)) e.Graphics.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
            };
            Click += delegate { Close(); };

            autoClose = new System.Windows.Forms.Timer();
            autoClose.Interval = 10000;
            autoClose.Tick += delegate { Close(); };
            autoClose.Start();
            TopMost = true;
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override void Dispose(bool disposing)
        {
            if (disposing && autoClose != null) { autoClose.Stop(); autoClose.Dispose(); autoClose = null; }
            base.Dispose(disposing);
        }
    }

    // 暂存架 / 收件篮：临时放文件的悬浮小窗，支持拖入、拖出、双击打开，清单存 gege.db
    class ShelfForm : Form
    {
        ListBox list;
        List<string> items = new List<string>();
        bool dragging; Point dragOff;
        int dragFromIdx = -1; Point dragFromPoint;

        Button SmallBtn(string text, EventHandler onClick)
        {
            Button b = new Button();
            b.Text = text; b.FlatStyle = FlatStyle.Flat; b.Cursor = Cursors.Hand;
            b.BackColor = Theme.FieldBg; b.ForeColor = Theme.Text;
            b.FlatAppearance.BorderSize = 0;
            b.Font = new Font("Microsoft YaHei", 10f, FontStyle.Bold);
            b.Size = new Size(Dpi.S(26), Dpi.S(26));
            b.TabStop = false;
            b.Click += onClick;
            return b;
        }

        public ShelfForm()
        {
            Text = I18n.T("shelfTitle");
            Icon = Ui.AppIcon();
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            Size = new Size(Dpi.S(300), Dpi.S(360));
            MinimumSize = new Size(Dpi.S(220), Dpi.S(200));
            BackColor = Theme.WindowBg; ForeColor = Theme.Text;
            Ui.ApplyDialogStyle(this);
            Font = new Font("Microsoft YaHei", 9f);
            AutoScaleMode = AutoScaleMode.None;
            AllowDrop = true;
            DoubleBuffered = true;
            try { GgDb.Ensure(); items = GgDb.GetList("shelf_items"); } catch { }

            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            int x = wa.Right - Width - Dpi.S(24), y = wa.Top + Dpi.S(80);
            try
            {
                string pos = GgDb.Get("shelf_meta", "pos");
                if (!string.IsNullOrEmpty(pos))
                {
                    string[] a = pos.Split(',');
                    int px, py;
                    if (a.Length == 2 && int.TryParse(a[0], out px) && int.TryParse(a[1], out py))
                    {
                        Rectangle r = new Rectangle(px, py, Width, Height);
                        foreach (Screen sc in Screen.AllScreens) if (sc.WorkingArea.IntersectsWith(r)) { x = px; y = py; break; }
                    }
                }
            }
            catch { }
            Location = new Point(x, y);

            Panel top = new Panel();
            top.Dock = DockStyle.Top; top.Height = Dpi.S(36); top.BackColor = Theme.FieldBg;
            MouseEventHandler md = delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) { dragging = true; dragOff = e.Location; } };
            MouseEventHandler mm = delegate(object s, MouseEventArgs e) { if (dragging) Location = new Point(Left + e.X - dragOff.X, Top + e.Y - dragOff.Y); };
            top.MouseDown += md; top.MouseMove += mm;
            top.MouseUp += delegate { if (dragging) { dragging = false; SavePos(); } };
            Label title = new Label();
            title.Text = I18n.T("shelfTitle"); title.ForeColor = Theme.Text;
            title.Font = new Font("Microsoft YaHei", 9.5f, FontStyle.Bold);
            title.AutoSize = true; title.Location = new Point(Dpi.S(12), Dpi.S(9));
            title.MouseDown += md; title.MouseMove += mm;
            title.MouseUp += delegate { if (dragging) { dragging = false; SavePos(); } };
            top.Controls.Add(title);
            Button add = SmallBtn("＋", delegate { AddFiles(); });
            add.Location = new Point(Width - Dpi.S(86), Dpi.S(5));
            top.Controls.Add(add);
            Button clear = SmallBtn("清", delegate { items.Clear(); SaveItems(); RefreshList(); });
            clear.Location = new Point(Width - Dpi.S(58), Dpi.S(5));
            top.Controls.Add(clear);
            Button close = SmallBtn("×", delegate { Hide(); });
            close.Location = new Point(Width - Dpi.S(30), Dpi.S(5));
            top.Controls.Add(close);

            list = new ListBox();
            list.Dock = DockStyle.Fill;
            list.DrawMode = DrawMode.OwnerDrawFixed;
            list.ItemHeight = Dpi.S(34);
            list.BorderStyle = BorderStyle.None;
            list.BackColor = Theme.WindowBg; list.ForeColor = Theme.Text;
            list.IntegralHeight = false;
            list.AllowDrop = true;
            list.DrawItem += delegate(object s, DrawItemEventArgs e)
            {
                if (e.Index < 0 || e.Index >= items.Count) return;
                bool sel = (e.State & DrawItemState.Selected) != 0;
                using (SolidBrush bg = new SolidBrush(sel ? (Theme.Light ? Color.FromArgb(225, 235, 248) : Color.FromArgb(54, 62, 78)) : Theme.WindowBg))
                    e.Graphics.FillRectangle(bg, e.Bounds);
                string p = items[e.Index];
                bool isDir = false, exists = false;
                try { isDir = Directory.Exists(p); exists = isDir || File.Exists(p); } catch { }
                try
                {
                    Bitmap ic = Icons.Get(p, isDir);
                    if (ic != null) e.Graphics.DrawImage(ic, e.Bounds.X + Dpi.S(8), e.Bounds.Y + (e.Bounds.Height - Dpi.S(20)) / 2, Dpi.S(20), Dpi.S(20));
                }
                catch { }
                string nm = Path.GetFileName(p.TrimEnd('\\', '/'));
                if (!exists) nm += I18n.T("shelfMissing");
                using (Font f = new Font("Microsoft YaHei", 9f))
                using (SolidBrush tb = new SolidBrush(exists ? Theme.Text : Theme.Hint))
                using (StringFormat sf = new StringFormat())
                {
                    sf.LineAlignment = StringAlignment.Center;
                    sf.Trimming = StringTrimming.EllipsisCharacter;
                    sf.FormatFlags = StringFormatFlags.NoWrap;
                    e.Graphics.DrawString(nm, f, tb, new RectangleF(e.Bounds.X + Dpi.S(36), e.Bounds.Y, e.Bounds.Width - Dpi.S(42), e.Bounds.Height), sf);
                }
            };
            list.DoubleClick += delegate { OpenSelected(); };
            list.MouseDown += delegate(object s, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left)
                {
                    dragFromIdx = list.IndexFromPoint(e.Location);
                    dragFromPoint = e.Location;
                }
            };
            list.MouseMove += delegate(object s, MouseEventArgs e)
            {
                if (dragFromIdx >= 0 && e.Button == MouseButtons.Left &&
                    (Math.Abs(e.X - dragFromPoint.X) > 4 || Math.Abs(e.Y - dragFromPoint.Y) > 4))
                {
                    int idx = dragFromIdx;
                    dragFromIdx = -1;
                    if (idx >= 0 && idx < items.Count)
                    {
                        string p = items[idx];
                        if (File.Exists(p) || Directory.Exists(p))
                        {
                            DataObject data = new DataObject(DataFormats.FileDrop, new string[] { p });
                            DragDropEffects eff = DoDragDrop(data, DragDropEffects.Copy | DragDropEffects.Move);
                            if (eff == DragDropEffects.Move) { items.RemoveAt(idx); SaveItems(); RefreshList(); }
                        }
                    }
                }
            };
            list.MouseUp += delegate { dragFromIdx = -1; };
            list.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Escape) { Hide(); e.Handled = true; }
                else if (e.KeyCode == Keys.Delete) { RemoveSelected(); e.Handled = true; }
            };
            list.ContextMenuStrip = BuildMenu();
            list.AllowDrop = true;
            DragEventHandler de = delegate(object s, DragEventArgs e)
            {
                if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy | DragDropEffects.Move;
                else e.Effect = DragDropEffects.None;
            };
            list.DragEnter += de; list.DragOver += de;
            DragEventHandler dd = delegate(object s, DragEventArgs e)
            {
                try
                {
                    string[] ps = e.Data.GetData(DataFormats.FileDrop) as string[];
                    if (ps != null) AddPaths(ps);
                }
                catch { }
            };
            list.DragDrop += dd;
            DragEnter += de; DragOver += de; DragDrop += dd;
            Controls.Add(list);
            Controls.Add(top);
            RefreshList();
        }

        ContextMenuStrip BuildMenu()
        {
            ContextMenuStrip cm = new ContextMenuStrip();
            Ui.StyleMenu(cm);
            cm.Items.Add(I18n.T("open"), null, delegate { OpenSelected(); });
            cm.Items.Add(I18n.T("shelfOpenDir"), null, delegate
            {
                if (list.SelectedIndex < 0 || list.SelectedIndex >= items.Count) return;
                try { AppData.ShowInExplorer(items[list.SelectedIndex]); } catch { }
            });
            cm.Items.Add(new ToolStripSeparator());
            cm.Items.Add(I18n.T("shelfRemove"), null, delegate { RemoveSelected(); });
            cm.Items.Add(I18n.T("shelfClear"), null, delegate { items.Clear(); SaveItems(); RefreshList(); });
            return cm;
        }

        void SavePos()
        {
            try { GgDb.Put("shelf_meta", "pos", Left + "," + Top); } catch { }
        }

        void SaveItems()
        {
            try { GgDb.SetList("shelf_items", items); } catch { }
        }

        void RefreshList()
        {
            if (list == null || list.IsDisposed) return;
            list.BeginUpdate();
            list.Items.Clear();
            foreach (string p in items) list.Items.Add(p);
            list.EndUpdate();
        }

        public void AddPaths(string[] ps)
        {
            if (ps == null) return;
            bool changed = false;
            foreach (string p in ps)
            {
                if (string.IsNullOrEmpty(p)) continue;
                bool ex = false;
                try { ex = File.Exists(p) || Directory.Exists(p); } catch { }
                if (!ex) continue;
                bool dup = false;
                foreach (string o in items) if (string.Equals(o, p, StringComparison.OrdinalIgnoreCase)) { dup = true; break; }
                if (dup) continue;
                items.Insert(0, p);
                changed = true;
            }
            if (changed) { SaveItems(); RefreshList(); }
        }

        void AddFiles()
        {
            using (OpenFileDialog d = new OpenFileDialog())
            {
                d.Title = I18n.T("shelfTitle");
                d.Multiselect = true;
                if (d.ShowDialog(this) != DialogResult.OK) return;
                AddPaths(d.FileNames);
            }
        }

        void OpenSelected()
        {
            if (list.SelectedIndex < 0 || list.SelectedIndex >= items.Count) return;
            try { Process.Start(items[list.SelectedIndex]); } catch { }
        }

        void RemoveSelected()
        {
            if (list.SelectedIndex < 0 || list.SelectedIndex >= items.Count) return;
            items.RemoveAt(list.SelectedIndex);
            SaveItems();
            RefreshList();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
                return;
            }
            SavePos();
            base.OnFormClosing(e);
        }
    }

    // 剪贴板历史（只记文本，本机）
    static class ClipHistory
    {
        public static List<string> Items = new List<string>();
        public static int Version = 0;
        static string lastText = null;
        static bool loaded;

        static void Ensure()
        {
            if (loaded) return;
            loaded = true;
            try { GgDb.Ensure(); Items = GgDb.GetList("clip_history"); } catch { Items = new List<string>(); }
        }

        public static void Poll()
        {
            Ensure();
            try
            {
                if (!Clipboard.ContainsText()) return;
                string t = Clipboard.GetText();
                if (string.IsNullOrEmpty(t)) return;
                if (t.Length > 20000) t = t.Substring(0, 20000);
                if (t == lastText) return;
                lastText = t;
                Add(t);
            }
            catch { }
        }

        public static void Add(string t)
        {
            Ensure();
            if (string.IsNullOrEmpty(t) || t.Trim().Length == 0) return;
            int idx = Items.IndexOf(t);
            if (idx >= 0) Items.RemoveAt(idx);
            Items.Insert(0, t);
            while (Items.Count > 60) Items.RemoveAt(Items.Count - 1);
            Version++;
            Save();
        }

        public static void RemoveAt(int i)
        {
            Ensure();
            if (i >= 0 && i < Items.Count) { Items.RemoveAt(i); Version++; Save(); }
        }

        public static void Clear()
        {
            Ensure();
            Items.Clear(); Version++;
            Save();
        }

        public static void Save()
        {
            try { GgDb.SetList("clip_history", Items); } catch { }
        }
    }

    class ClipHistoryForm : Form
    {
        ListBox list;
        int seenVersion = -1;

        public ClipHistoryForm()
        {
            Text = I18n.T("clipHistTitle");
            Icon = Ui.AppIcon();
            AutoScaleMode = AutoScaleMode.None;
            StartPosition = FormStartPosition.CenterScreen;
            Size = new Size(Dpi.S(460), Dpi.S(420));
            BackColor = Theme.WindowBg; ForeColor = Theme.Text;
            Ui.ApplyDialogStyle(this);
            Font = new Font("Microsoft YaHei", 9f);
            Shown += delegate { CsUi.HideTitleIcon(this); RefreshList(); };
            list = new ListBox();
            list.Dock = DockStyle.Fill;
            list.DrawMode = DrawMode.OwnerDrawFixed;
            list.ItemHeight = Dpi.S(28);
            list.BorderStyle = BorderStyle.None;
            list.BackColor = Theme.WindowBg; list.ForeColor = Theme.Text;
            list.IntegralHeight = false;
            list.DrawItem += delegate(object s, DrawItemEventArgs e)
            {
                if (e.Index < 0 || e.Index >= ClipHistory.Items.Count) return;
                bool sel = (e.State & DrawItemState.Selected) != 0;
                using (SolidBrush bg = new SolidBrush(sel ? (Theme.Light ? Color.FromArgb(225, 235, 248) : Color.FromArgb(54, 62, 78)) : Theme.WindowBg))
                    e.Graphics.FillRectangle(bg, e.Bounds);
                string t = ClipHistory.Items[e.Index].Replace("\r", " ").Replace("\n", " ");
                if (t.Length > 70) t = t.Substring(0, 70) + "…";
                using (Font f = new Font("Microsoft YaHei", 9f))
                using (SolidBrush tb = new SolidBrush(Theme.Text))
                using (StringFormat sf = new StringFormat())
                {
                    sf.LineAlignment = StringAlignment.Center;
                    sf.Trimming = StringTrimming.EllipsisCharacter;
                    sf.FormatFlags = StringFormatFlags.NoWrap;
                    e.Graphics.DrawString(t, f, tb, new RectangleF(e.Bounds.X + Dpi.S(10), e.Bounds.Y, e.Bounds.Width - Dpi.S(16), e.Bounds.Height), sf);
                }
            };
            list.DoubleClick += delegate { CopySelected(); };
            Panel bar = new Panel(); bar.Dock = DockStyle.Top; bar.Height = Dpi.S(44); bar.BackColor = Theme.WindowBg;
            Button copy = Ui.ModernButton(I18n.T("clipHistCopy"), true);
            copy.SetBounds(Dpi.S(10), Dpi.S(8), Dpi.S(96), Dpi.S(28));
            copy.Click += delegate { CopySelected(); };
            Button del = Ui.ModernButton(I18n.T("clipHistDel"), false);
            del.SetBounds(Dpi.S(112), Dpi.S(8), Dpi.S(96), Dpi.S(28));
            del.Click += delegate { if (list.SelectedIndex >= 0) { ClipHistory.RemoveAt(list.SelectedIndex); RefreshList(); } };
            Button clr = Ui.ModernButton(I18n.T("clipHistClear"), false);
            clr.SetBounds(Dpi.S(214), Dpi.S(8), Dpi.S(96), Dpi.S(28));
            clr.Click += delegate { ClipHistory.Clear(); RefreshList(); };
            bar.Controls.Add(copy); bar.Controls.Add(del); bar.Controls.Add(clr);
            Controls.Add(list);
            Controls.Add(bar);
        }

        public void RefreshList()
        {
            if (list == null || list.IsDisposed) return;
            seenVersion = ClipHistory.Version;
            list.BeginUpdate();
            list.Items.Clear();
            foreach (string t in ClipHistory.Items) list.Items.Add(t.Replace("\r", " ").Replace("\n", " "));
            list.EndUpdate();
        }

        public void RefreshIfVisible()
        {
            if (Visible && ClipHistory.Version != seenVersion) RefreshList();
        }

        void CopySelected()
        {
            if (list.SelectedIndex < 0 || list.SelectedIndex >= ClipHistory.Items.Count) return;
            try { Clipboard.SetText(ClipHistory.Items[list.SelectedIndex]); } catch { }
        }
    }

    // 截图小工具：全屏冻结画面 → 拖动选区 → 保存 PNG 并复制到剪贴板
    class ShotForm : Form
    {
        Bitmap screen;
        Rectangle scrBounds;
        Point p0, p1;
        bool dragging;

        public ShotForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            KeyPreview = true;
            DoubleBuffered = true;
            Cursor = Cursors.Cross;
            Font = new Font("Microsoft YaHei", 10f);
            scrBounds = SystemInformation.VirtualScreen;
            Bounds = scrBounds;
            try
            {
                screen = new Bitmap(scrBounds.Width, scrBounds.Height);
                using (Graphics g = Graphics.FromImage(screen))
                    g.CopyFromScreen(scrBounds.Location, Point.Empty, scrBounds.Size);
            }
            catch { screen = null; }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (screen != null) e.Graphics.DrawImage(screen, 0, 0);
            else { using (SolidBrush b = new SolidBrush(Color.FromArgb(30, 32, 38))) e.Graphics.FillRectangle(b, ClientRectangle); }
            if (dragging)
            {
                Rectangle sel = SelectionRect();
                using (SolidBrush shade = new SolidBrush(Color.FromArgb(110, 0, 0, 0)))
                {
                    Region old = e.Graphics.Clip;
                    using (Region rg = new Region(ClientRectangle))
                    {
                        rg.Exclude(sel);
                        e.Graphics.Clip = rg;
                        e.Graphics.FillRectangle(shade, ClientRectangle);
                    }
                    e.Graphics.Clip = old;
                }
                using (Pen p = new Pen(Color.FromArgb(255, 122, 60), 2))
                    e.Graphics.DrawRectangle(p, sel.X, sel.Y, sel.Width - 1, sel.Height - 1);
                using (SolidBrush tb = new SolidBrush(Color.FromArgb(235, 255, 255, 255)))
                    e.Graphics.DrawString(sel.Width + " × " + sel.Height, Font, tb, sel.X + 4, Math.Max(4, sel.Y - 22));
            }
            else
            {
                using (SolidBrush tb = new SolidBrush(Color.FromArgb(240, 255, 255, 255)))
                using (StringFormat sf = new StringFormat())
                {
                    sf.Alignment = StringAlignment.Center;
                    e.Graphics.DrawString(I18n.T("shotHint"), Font, tb, new RectangleF(0, 24, Width, 30), sf);
                }
            }
        }

        Rectangle SelectionRect()
        {
            int x = Math.Min(p0.X, p1.X), y = Math.Min(p0.Y, p1.Y);
            int w = Math.Abs(p1.X - p0.X), h = Math.Abs(p1.Y - p0.Y);
            return new Rectangle(x, y, Math.Max(1, w), Math.Max(1, h));
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) { Close(); return; }
            dragging = true; p0 = p1 = e.Location; Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (dragging) { p1 = e.Location; Invalidate(); }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (!dragging) return;
            dragging = false;
            Rectangle sel = SelectionRect();
            if (sel.Width < 4 || sel.Height < 4) { Close(); return; }
            SaveShot(sel);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape) Close();
        }

        void SaveShot(Rectangle sel)
        {
            try
            {
                string pics = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
                string dir = string.IsNullOrEmpty(pics) ? Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "截图") : Path.Combine(pics, "格格截图");
                Directory.CreateDirectory(dir);
                string path = Path.Combine(dir, "格格截图_" + DateTime.Now.ToString("yyyyMMdd_HHmmss_fff") + ".png");
                using (Bitmap shot = new Bitmap(sel.Width, sel.Height))
                {
                    if (screen != null)
                    {
                        using (Graphics g = Graphics.FromImage(shot))
                            g.DrawImage(screen, new Rectangle(0, 0, sel.Width, sel.Height), sel, GraphicsUnit.Pixel);
                    }
                    else
                    {
                        using (Graphics g = Graphics.FromImage(shot))
                            g.CopyFromScreen(new Point(scrBounds.Left + sel.X, scrBounds.Top + sel.Y), Point.Empty, sel.Size);
                    }
                    shot.Save(path, ImageFormat.Png);
                    try { Clipboard.SetImage((Bitmap)shot.Clone()); } catch { }
                }
                if (TrayApp.Current != null) TrayApp.Current.ShowToast(I18n.T("shotTitle"), I18n.F("shotSaved", path));
            }
            catch (Exception ex)
            {
                try { MsgBox.Show(I18n.T("shotFail") + ex.Message, I18n.T("shotTitle")); } catch { }
            }
            Close();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            base.OnFormClosed(e);
            try { if (screen != null) { screen.Dispose(); screen = null; } } catch { }
        }
    }

    // 独立桌面守护进程：主进程无论正常退出、崩溃还是被强杀，守护都会把方格与隐藏文件夹恢复到桌面（无任何提示）
static class DesktopGuard
{
    const string GuardMutexName = "GeGeWu_DesktopGuard";

    public static void StartForCurrentProcess()
    {
        try
        {
            // 若上一轮守护正在收尾，先等它释放互斥体，避免新主进程的启动收回与恢复互相打架
            try
            {
                using (Mutex old = Mutex.OpenExisting(GuardMutexName))
                {
                    bool got = false;
                    try { got = old.WaitOne(8000); } catch { }
                    if (got) { try { old.ReleaseMutex(); } catch { } }
                }
            }
            catch { }

            string dir = Path.GetDirectoryName(Application.ExecutablePath);
            string exe = Path.Combine(dir ?? "", "GeGeWuGuard.exe");
            if (!File.Exists(exe)) return;
            ProcessStartInfo psi = new ProcessStartInfo(exe, Process.GetCurrentProcess().Id.ToString());
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.WindowStyle = ProcessWindowStyle.Hidden;
            psi.WorkingDirectory = dir ?? "";
            Process.Start(psi);
        }
        catch (Exception ex) { try { AppData.Log("启动桌面守护失败：" + ex.Message); } catch { } }
    }
}

    // 组件级异常隔离：天气 / 音乐 / 待办 / 日历 / 笔记 / 灵动岛绘制等小组件出错时，
    // 只做节流日志并忽略本次失败，不向 UI 消息循环或后台线程抛出，避免拖垮整个程序。
    static class FaultGuard
    {
        static readonly object sync = new object();
        static readonly Dictionary<string, long> lastLog = new Dictionary<string, long>();
        const long LogIntervalTicks = TimeSpan.TicksPerSecond * 30;

        public static void Run(string tag, Action action)
        {
            if (action == null) return;
            try { action(); }
            catch (Exception ex) { Report(tag, ex); }
        }

        public static bool TryRun(string tag, Action action)
        {
            if (action == null) return true;
            try { action(); return true; }
            catch (Exception ex) { Report(tag, ex); return false; }
        }

        public static T Get<T>(string tag, Func<T> func, T fallback)
        {
            if (func == null) return fallback;
            try { return func(); }
            catch (Exception ex) { Report(tag, ex); return fallback; }
        }

        public static void Report(string tag, Exception ex)
        {
            try
            {
                if (ex == null) return;
                string key = string.IsNullOrEmpty(tag) ? "component" : tag;
                long now = DateTime.Now.Ticks;
                lock (sync)
                {
                    long last;
                    if (lastLog.TryGetValue(key, out last) && now - last < LogIntervalTicks) return;
                    lastLog[key] = now;
                }
                string msg = "[组件异常已隔离][" + key + "] " + ex.GetType().Name + ": " + ex.Message;
                string trace = ex.StackTrace;
                if (!string.IsNullOrEmpty(trace))
                {
                    string[] lines = trace.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                    if (lines.Length > 0) msg += " @ " + lines[0].Trim();
                }
                AppData.Log(msg);
            }
            catch { }
        }
    }

    // ---------------------------------------------------------------- 入口
    static class Program
    {
        [STAThread]
        // 把命令行请求追加到 data/cli.txt，由主实例的托盘定时器取走执行
        internal static void AppendCli(string line)
        {
            if (string.IsNullOrEmpty(line)) return;
            try
            {
                if (string.IsNullOrEmpty(AppData.DataRoot)) AppData.Init();
                if (string.IsNullOrEmpty(AppData.DataRoot)) return;
                Directory.CreateDirectory(AppData.DataRoot);
                File.AppendAllText(Path.Combine(AppData.DataRoot, "cli.txt"), line + "\n", Encoding.UTF8);
            }
            catch { }
        }

        [STAThread]
        static void Main(string[] args)
        {
            AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs a)
            {
                FaultGuard.Report("fatal", a.ExceptionObject as Exception);
                try { if (TrayApp.Current != null) TrayApp.Current.ReleaseAllNow(); } catch { }
            };
            Application.ThreadException += delegate(object s, System.Threading.ThreadExceptionEventArgs a)
            {
                // UI 线程上的单次组件异常：记录并继续运行，不释放桌面、不退出程序
                FaultGuard.Report("ui", a.Exception);
            };
            try { Native.SetProcessDPIAware(); } catch { }
            Dpi.Init();
            try
            {
                System.IO.File.WriteAllText(
                    System.IO.Path.Combine(System.IO.Path.GetTempPath(), "dt_dpi.txt"),
                    "F=" + Dpi.F + " screen=" + SystemInformation.PrimaryMonitorSize);
            }
            catch { }
            try { Ux.Dark(); } catch { }
            Application.EnableVisualStyles();            Application.SetCompatibleTextRenderingDefault(false);
            // 捕获 UI 线程未处理异常，交由 ThreadException 记录并继续运行（不让系统弹崩溃对话框退出）
            try { Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException); } catch { }

            Mem.Opaque = Array.IndexOf(args, "--opaque") >= 0 || Environment.GetEnvironmentVariable("DT_OPAQUE") == "1";
            string pm = Environment.GetEnvironmentVariable("DT_PARENT");
            if (!string.IsNullOrEmpty(pm)) Mem.ParentMode = pm;
            foreach (string a in args)
            {
                if (a == "--noparent") Mem.ParentMode = "none";
                else if (a == "--parentprogman") Mem.ParentMode = "progman";
            }

            bool wantNew = Array.IndexOf(args, "--newgrid") >= 0;
            bool wantSettings = Array.IndexOf(args, "--settings") >= 0;   // 仅显式传 --settings 才默认进入设置面板
            bool wantSearch = Array.IndexOf(args, "--search") >= 0;
            bool multi = Array.IndexOf(args, "--multi") >= 0;              // 绕过单实例锁，用于本机双端口互发测试
            int csSendIdx = Array.IndexOf(args, "--cssend");                // 资源管理器右键「发送到格格传书好友」
            string csSendPath = (csSendIdx >= 0 && csSendIdx + 1 < args.Length) ? args[csSendIdx + 1] : "";
            int dlIdx = Array.IndexOf(args, "--dl");                        // 命令行投递下载任务
            string dlArg = (dlIdx >= 0 && dlIdx + 1 < args.Length) ? args[dlIdx + 1] : "";
            int stIdx = Array.IndexOf(args, "--send-to");                   // 命令行直接发给指定好友 uid
            string stUid = (stIdx >= 0 && stIdx + 1 < args.Length) ? args[stIdx + 1] : "";
            string stPath = (stIdx >= 0 && stIdx + 2 < args.Length) ? args[stIdx + 2] : "";
            int snIdx = Array.IndexOf(args, "--send");                      // 命令行按 好友昵称/备注/uid 发送
            string snTo = (snIdx >= 0 && snIdx + 1 < args.Length) ? args[snIdx + 1] : "";
            string snPath = (snIdx >= 0 && snIdx + 2 < args.Length) ? args[snIdx + 2] : "";
            const string EvName = "GeGeWu_NewGrid_Event";
            const string SetEvName = "GeGeWu_ShowSettings_Event";
            bool created = true;
            Mutex mtx = null;
            if (!multi)
            {
                mtx = new Mutex(true, "GeGeWu_SingleInstance", out created);
                if (!created)
                {
                    // 已有实例在运行：按需通知它新建方格 / 打开设置；普通唤起不做任何动作，然后退出
                    try
                    {
                        if (!string.IsNullOrEmpty(csSendPath)) CsShellMenu.QueuePath(csSendPath);
                        else if (!string.IsNullOrEmpty(dlArg)) AppendCli("DL|" + dlArg);
                        else if (!string.IsNullOrEmpty(stUid) && !string.IsNullOrEmpty(stPath)) AppendCli("SEND|" + stUid + "|" + stPath);
                        else if (!string.IsNullOrEmpty(snTo) && !string.IsNullOrEmpty(snPath)) AppendCli("SENDN|" + snTo + "|" + snPath);
                        else if (wantNew)
                            using (EventWaitHandle ev = EventWaitHandle.OpenExisting(EvName)) ev.Set();
                        else if (wantSettings)
                            using (EventWaitHandle ev = EventWaitHandle.OpenExisting(SetEvName)) ev.Set();
                    }
                    catch { }
                    return;
                }
            }
            // 开机自启/首启时先把桌面受管项藏起来，避免等 TrayApp 初始化完期间桌面图标先露出
            try { AppData.Init(); AppData.CollectDesktopItems(); } catch { }
            EventWaitHandle newEv = new EventWaitHandle(false, EventResetMode.AutoReset, EvName);
            EventWaitHandle setEv = new EventWaitHandle(false, EventResetMode.AutoReset, SetEvName);
            DesktopGuard.StartForCurrentProcess();   // 独立守护：异常退出/被强杀后也把桌面程序、文件夹和文档恢复到桌面

            EventWaitHandle csSendEv = new EventWaitHandle(false, EventResetMode.AutoReset, CsShellMenu.EventName);
            TrayApp app = new TrayApp(newEv, setEv, csSendEv, wantNew, wantSettings);
            if (!string.IsNullOrEmpty(dlArg)) AppendCli("DL|" + dlArg);
            if (!string.IsNullOrEmpty(stUid) && !string.IsNullOrEmpty(stPath)) AppendCli("SEND|" + stUid + "|" + stPath);
            if (!string.IsNullOrEmpty(snTo) && !string.IsNullOrEmpty(snPath)) AppendCli("SENDN|" + snTo + "|" + snPath);
            app.SearchQueued = wantSearch;
            app.CsQueued = Array.IndexOf(args, "--chuanshu") >= 0;
            app.CsSendPath = csSendPath;
            Chrome.Install();
            Ui.SetAppIdentity();
            Application.Idle += delegate { Ui.EnsureTaskbarIcons(); };
            try { Application.Run(app); }
            catch (Exception ex)
            {
                FaultGuard.Report("run", ex);
                try { if (TrayApp.Current != null) TrayApp.Current.ReleaseAllNow(); } catch { }
            }
            try { CsShellMenu.Unregister(); } catch { }
            GC.KeepAlive(mtx);
        }
    }

    // 微信式头像裁剪：拖动 + 滚轮缩放，方形取景框
    class AvatarCropCanvas : Control
    {
        public Bitmap Source;
        public float Zoom = 1f;
        float panX, panY, startX, startY, panStartX, panStartY;
        bool dragging;

        public AvatarCropCanvas()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
            Cursor = Cursors.Hand;
        }

        public Rectangle CropArea()
        {
            int s = Math.Min(Width, Height) - Dpi.S(44);
            if (s < Dpi.S(120)) s = Math.Min(Width, Height) - Dpi.S(8);
            return new Rectangle((Width - s) / 2, (Height - s) / 2, s, s);
        }

        float Scale()
        {
            if (Source == null) return 1f;
            Rectangle c = CropArea();
            return Math.Max((float)c.Width / Source.Width, (float)c.Height / Source.Height) * Zoom;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(27, 31, 39))) g.FillRectangle(bg, ClientRectangle);
            if (Source == null) return;
            Rectangle c = CropArea();
            float scale = Scale();
            float w = Source.Width * scale, h = Source.Height * scale;
            float left = c.X + (c.Width - w) / 2f + panX;
            float top = c.Y + (c.Height - h) / 2f + panY;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(Source, left, top, w, h);

            using (SolidBrush dim = new SolidBrush(Color.FromArgb(130, 0, 0, 0)))
            {
                g.FillRectangle(dim, 0, 0, Width, c.Top);
                g.FillRectangle(dim, 0, c.Bottom, Width, Height - c.Bottom);
                g.FillRectangle(dim, 0, c.Top, c.Left, c.Height);
                g.FillRectangle(dim, c.Right, c.Top, Width - c.Right, c.Height);
            }
            using (Pen pen = new Pen(Color.White, 2f)) g.DrawRectangle(pen, c.X, c.Y, c.Width - 1, c.Height - 1);
            using (Pen pen = new Pen(Color.FromArgb(100, 255, 255, 255), 1f))
            {
                for (int i = 1; i < 3; i++)
                {
                    int x = c.X + c.Width * i / 3, y = c.Y + c.Height * i / 3;
                    g.DrawLine(pen, x, c.Y, x, c.Bottom);
                    g.DrawLine(pen, c.X, y, c.Right, y);
                }
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                dragging = true; startX = e.X; startY = e.Y; panStartX = panX; panStartY = panY;
                Capture = true;
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (dragging)
            {
                panX = panStartX + (e.X - startX);
                panY = panStartY + (e.Y - startY);
                Invalidate();
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            dragging = false; Capture = false;
            base.OnMouseUp(e);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            Zoom = Math.Max(1f, Math.Min(3f, Zoom + (e.Delta > 0 ? 0.1f : -0.1f)));
            Invalidate();
            base.OnMouseWheel(e);
        }

        public Bitmap CropBitmap(int size)
        {
            if (Source == null) return null;
            Rectangle c = CropArea();
            float scale = Scale();
            float w = Source.Width * scale, h = Source.Height * scale;
            float left = c.X + (c.Width - w) / 2f + panX;
            float top = c.Y + (c.Height - h) / 2f + panY;
            float sx = (c.X - left) / scale, sy = (c.Y - top) / scale;
            float sw = c.Width / scale, sh = c.Height / scale;
            sx = Math.Max(0, Math.Min(Source.Width - sw, sx));
            sy = Math.Max(0, Math.Min(Source.Height - sh, sy));
            sw = Math.Min(sw, Source.Width - sx);
            sh = Math.Min(sh, Source.Height - sy);
            Bitmap bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.DrawImage(Source, new Rectangle(0, 0, size, size), sx, sy, sw, sh, GraphicsUnit.Pixel);
            }
            return bmp;
        }

        public void DisposeSource()
        {
            if (Source != null) { Source.Dispose(); Source = null; }
        }
    }

    class AvatarCropForm : Form
    {
        AvatarCropCanvas canvas;
        public Bitmap Result;
        string cropTip;

        public AvatarCropForm(string path) : this(path, "裁剪头像", "拖动图片调整位置，滚轮缩放；白色方框内为最终头像。") { }

        public AvatarCropForm(string path, string title, string tipText)
        {
            Text = title;
            cropTip = tipText;
            Icon = Ui.AppIcon();
            BackColor = Theme.WindowBg;
            Ui.ApplyDialogStyle(this);
            ForeColor = Theme.Text;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false; MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(Dpi.S(460), Dpi.S(540));
            ShowInTaskbar = false;

            canvas = new AvatarCropCanvas();
            canvas.SetBounds(Dpi.S(18), Dpi.S(18), Dpi.S(424), Dpi.S(424));
            canvas.BackColor = Color.FromArgb(27, 31, 39);
            canvas.TabStop = true;
            canvas.MouseEnter += delegate { if (!canvas.Focused) canvas.Focus(); };
            try
            {
                using (Image img = Image.FromFile(path))
                    canvas.Source = new Bitmap(img);
            }
            catch
            {
                MsgBox.Show("图片无法读取，请换一张试试。", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            Controls.Add(canvas);

            Label tip = new Label();
            tip.ForeColor = Theme.Hint;
            tip.AutoSize = true;
            tip.Font = new Font("Microsoft YaHei", 8.5f);
            tip.Location = new Point(Dpi.S(18), Dpi.S(452));
            tip.Text = cropTip;
            Controls.Add(tip);

            Button ok = new Button();
            ok.Text = "确定"; ok.FlatStyle = FlatStyle.Flat; ok.Cursor = Cursors.Hand;
            ok.BackColor = Theme.Accent; ok.ForeColor = Color.White;
            ok.FlatAppearance.BorderSize = 0;
            ok.SetBounds(Dpi.S(250), Dpi.S(486), Dpi.S(90), Dpi.S(32));
            ok.Click += delegate
            {
                Result = canvas.CropBitmap(256);
                DialogResult = DialogResult.OK;
                Close();
            };
            Controls.Add(ok);

            Button cancel = new Button();
            cancel.Text = "取消"; cancel.FlatStyle = FlatStyle.Flat; cancel.Cursor = Cursors.Hand;
            cancel.BackColor = Theme.FieldBg; cancel.ForeColor = Theme.Text;
            cancel.FlatAppearance.BorderColor = Theme.Border; cancel.FlatAppearance.BorderSize = 1;
            cancel.SetBounds(Dpi.S(350), Dpi.S(486), Dpi.S(90), Dpi.S(32));
            cancel.DialogResult = DialogResult.Cancel;
            Controls.Add(cancel);
            AcceptButton = ok; CancelButton = cancel;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (Result != null) { Result.Dispose(); Result = null; }
                if (canvas != null) canvas.DisposeSource();
            }
            base.Dispose(disposing);
        }
    }

    // 格格传书状态选择：与托盘状态项保持一致（含请勿打扰、隐身）
    class StatusPicker : Control
    {
        string selected = "online";
        public event EventHandler SelectedChanged;
        static readonly string[] Keys = { "online", "away", "busy", "dnd", "invisible", "offline" };

        public string Selected
        {
            get { return selected; }
            set { selected = value; Invalidate(); }
        }

        public StatusPicker()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
            Height = Dpi.S(54);
            BackColor = Theme.FieldBg;
            Cursor = Cursors.Hand;
        }

        int Hit(Point p)
        {
            int n = Keys.Length, gap = Dpi.S(n > 4 ? 3 : 5), w = (Width - gap * (n - 1)) / n;
            for (int i = 0; i < n; i++)
                if (new Rectangle(i * (w + gap), 0, w, Height).Contains(p)) return i;
            return -1;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            int i = Hit(e.Location);
            if (i >= 0 && Keys[i] != selected) { selected = Keys[i]; Invalidate(); if (SelectedChanged != null) SelectedChanged(this, EventArgs.Empty); }
            base.OnMouseDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (SolidBrush bg = new SolidBrush(BackColor)) g.FillRectangle(bg, ClientRectangle);
            int n = Keys.Length, gap = Dpi.S(n > 4 ? 3 : 5), w = (Width - gap * (n - 1)) / n, h = Math.Max(Dpi.S(44), Height - Dpi.S(2));
            for (int i = 0; i < n; i++)
            {
                bool on = Keys[i] == selected;
                Rectangle r = new Rectangle(i * (w + gap), 0, w, h);
                using (GraphicsPath p = BubblePanel.RoundRect(r, Dpi.S(7)))
                {
                    using (SolidBrush b = new SolidBrush(on ? Theme.AccentLight : Theme.FieldBg)) g.FillPath(b, p);
                    using (Pen pen = new Pen(on ? Theme.Accent : Theme.Border, on ? 1.6f : 1f)) g.DrawPath(pen, p);
                }
                bool compact = n > 4;
                int dot = Dpi.S(compact ? 11 : 13);
                int dotX = r.X + (r.Width - dot) / 2, dotY = r.Y + Dpi.S(compact ? 5 : 7);
                CsUi.DrawStatusIcon(g, Keys[i], dotX, dotY, dot);
                using (Font f = new Font("Microsoft YaHei", compact ? 7.5f : 8.5f, on ? FontStyle.Bold : FontStyle.Regular))
                using (SolidBrush b = new SolidBrush(on ? Theme.Accent : Theme.Text))
                    g.DrawString(CsUi.StatusText(Keys[i]), f, b, new RectangleF(r.X, r.Y + Dpi.S(compact ? 20 : 24), r.Width, Dpi.S(compact ? 18 : 20)), new StringFormat { Alignment = StringAlignment.Center });
            }
        }
    }

    // 聊天皮肤选择：经典 5 套 + 五行（金木水火土）+ 纯色皮肤（参考飞秋，预设色块 / 自选颜色）
    class SkinPicker : Control
    {
        static string SkinText(ChatSkin s)
        {
            string k = "skin_" + s.Key;
            string t = I18n.T(k);
            return t == k ? s.Name : t;
        }

        string selected = "cloud";
        public event EventHandler SelectedChanged;
        public bool ModalOpen;      // 打开系统取色框期间，避免外层换肤浮层误关闭

        public string Selected { get { return selected; } set { selected = value == null ? "" : value; Invalidate(); } }

        public SkinPicker()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
            Height = Dpi.S(204 + ImportedExtraUnits());
            BackColor = Theme.FieldBg;
            Cursor = Cursors.Hand;
        }

        public static int ImportedRows()
        {
            int n = 0;
            try { n = ChatSkin.Imported().Length; } catch { }
            return (n + 4) / 5;
        }

        public static int ImportedExtraUnits()
        {
            int rows = ImportedRows();
            return rows > 0 ? 22 + rows * 46 : 0;
        }
        public static int ExtraHeight() { return Dpi.S(ImportedExtraUnits()); }

        Rectangle ImportedCell(int j)
        {
            int row = j / 5, col = j % 5;
            return new Rectangle(col * (TileW + Gap), Dpi.S(222 + row * 46), TileW, Dpi.S(36));
        }

        int Gap { get { return Dpi.S(6); } }
        int TileW { get { return (Width - Gap * 4) / 5; } }

        Rectangle TileCard(int i)
        {
            int row = i / 5, col = i % 5;
            int top = Dpi.S(row == 0 ? 13 : 88);
            return new Rectangle(col * (TileW + Gap), top, TileW, Dpi.S(42));
        }

        Rectangle TileCell(int i)
        {
            Rectangle r = TileCard(i);
            return new Rectangle(r.X, r.Y, r.Width, Dpi.S(59));
        }

        int SolidW { get { return (Width - Gap * 5) / 6; } }

        Rectangle SolidCell(int j)
        {
            return new Rectangle(j * (SolidW + Gap), Dpi.S(165), SolidW, Dpi.S(36));
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                for (int i = 0; i < ChatSkin.All.Length; i++)
                {
                    if (!TileCell(i).Contains(e.Location)) continue;
                    Pick(ChatSkin.All[i].Key);
                    base.OnMouseDown(e);
                    return;
                }
                for (int j = 0; j < 6; j++)
                {
                    if (!SolidCell(j).Contains(e.Location)) continue;
                    if (j < ChatSkin.Solids.Length) Pick(ChatSkin.Solids[j].Key);
                    else PickCustom();
                    base.OnMouseDown(e);
                    return;
                }
                ChatSkin[] imp = ChatSkin.Imported();
                for (int k = 0; k < imp.Length; k++)
                {
                    if (!ImportedCell(k).Contains(e.Location)) continue;
                    Pick(imp[k].Key);
                    base.OnMouseDown(e);
                    return;
                }
            }
            base.OnMouseDown(e);
        }

        void Pick(string key)
        {
            if (key == selected) return;
            selected = key;
            Invalidate();
            if (SelectedChanged != null) SelectedChanged(this, EventArgs.Empty);
        }

        // 自选纯色：调系统取色框，结果存 settings.ini 并即时应用
        void PickCustom()
        {
            using (ColorDialog d = new ColorDialog())
            {
                d.FullOpen = true;
                d.Color = ChatSkin.CustomColor();
                Form owner = FindForm();
                ModalOpen = true;
                DialogResult dr = DialogResult.Cancel;
                try { dr = owner != null ? d.ShowDialog(owner) : d.ShowDialog(); }
                catch { }
                finally { ModalOpen = false; }
                if (dr != DialogResult.OK) return;
                AppData.CsSkinCustom = d.Color.R + "," + d.Color.G + "," + d.Color.B;
                selected = "custom";
                if (!IsDisposed) Invalidate();
                if (SelectedChanged != null) SelectedChanged(this, EventArgs.Empty);
            }
        }

        void DrawCaption(Graphics g, Font f, string text, int y)
        {
            TextRenderer.DrawText(g, text, f, new Rectangle(0, y, Width, Dpi.S(13)), Theme.Hint,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (SolidBrush bg = new SolidBrush(BackColor)) g.FillRectangle(bg, ClientRectangle);

            using (Font cap = new Font("Microsoft YaHei", 7.5f, FontStyle.Bold))
            {
                DrawCaption(g, cap, I18n.T("skinGroupClassic"), Dpi.S(0));
                DrawCaption(g, cap, I18n.T("skinGroupElement"), Dpi.S(75));
                DrawCaption(g, cap, I18n.T("skinGroupSolid"), Dpi.S(150));
            }

            // 经典 + 五行：卡片式缩略图（5 列 × 2 行）
            for (int i = 0; i < ChatSkin.All.Length; i++)
            {
                ChatSkin s = ChatSkin.All[i];
                bool on = s.Key == selected;
                bool el = ElementArt.Is(s.Key);
                Rectangle r = TileCard(i);
                if (el)
                {
                    // 五行：画成迷你主题场景（底纹 + 双方气泡 + 印章），不再是色块矩形
                    ElementArt.PaintPickerTile(g, r, s);
                    using (GraphicsPath p = BubblePanel.RoundRect(r, Dpi.S(7)))
                    using (Pen pen = new Pen(on ? s.Accent : Theme.Border, on ? 2f : 1f)) g.DrawPath(pen, p);
                    if (on)
                    {
                        int br = Dpi.S(7);
                        Rectangle badge = new Rectangle(r.Right - br - Dpi.S(2), r.Y + Dpi.S(2), br, br);
                        using (GraphicsPath bp = BubblePanel.RoundRect(badge, br / 2))
                        using (SolidBrush bb = new SolidBrush(s.Accent)) g.FillPath(bb, bp);
                        using (Pen cp = new Pen(Color.White, Math.Max(1.4f, Dpi.S(1) * 1.3f)))
                        {
                            int cx = badge.X + badge.Width / 2, cy = badge.Y + badge.Height / 2;
                            g.DrawLines(cp, new Point[] {
                                new Point(cx - br / 4, cy), new Point(cx - br / 12, cy + br / 5), new Point(cx + br / 4, cy - br / 5) });
                        }
                    }
                }
                else
                {
                    GraphicsState st = g.Save();
                    using (GraphicsPath p = BubblePanel.RoundRect(r, Dpi.S(7)))
                    {
                        using (SolidBrush b = new SolidBrush(s.Body)) g.FillPath(b, p);
                        g.SetClip(p, CombineMode.Intersect);
                        using (SolidBrush b = new SolidBrush(s.Card))
                            g.FillRectangle(b, r.X + Dpi.S(5), r.Y + Dpi.S(5), r.Width - Dpi.S(10), Dpi.S(13));
                        using (SolidBrush b = new SolidBrush(s.Accent))
                        {
                            g.FillRectangle(b, r.X + Dpi.S(7), r.Y + Dpi.S(23), Dpi.S(22), Dpi.S(6));
                            g.FillRectangle(b, r.X + Dpi.S(16), r.Y + Dpi.S(32), Dpi.S(22), Dpi.S(6));
                        }
                        g.Restore(st);
                        using (Pen pen = new Pen(on ? s.Accent : Theme.Border, on ? 2f : 1f)) g.DrawPath(pen, p);
                    }
                }
                using (Font f = new Font("Microsoft YaHei", 8f, on ? FontStyle.Bold : FontStyle.Regular))
                using (SolidBrush b = new SolidBrush(on ? s.Accent : (el ? ElementArt.Mix(s.Accent, Theme.Text, 0.30f) : Theme.Text)))
                    g.DrawString(SkinText(s), f, b, new RectangleF(r.X, r.Bottom + Dpi.S(1), r.Width, Dpi.S(15)),
                        new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center });
            }

            // 纯色皮肤：5 个预设色块 + 自选
            for (int j = 0; j < 6; j++)
            {
                bool custom = j >= ChatSkin.Solids.Length;
                ChatSkin s = custom ? ChatSkin.Custom : ChatSkin.Solids[j];
                bool on = custom ? selected == "custom" : s.Key == selected;
                Rectangle cell = SolidCell(j);
                int sw = Dpi.S(22);
                Rectangle sr = new Rectangle(cell.X + (cell.Width - sw) / 2, cell.Y + Dpi.S(1), sw, sw);
                using (GraphicsPath p = BubblePanel.RoundRect(sr, Dpi.S(6)))
                {
                    using (SolidBrush b = new SolidBrush(s.Accent)) g.FillPath(b, p);
                    if (custom)
                    {
                        int lum = (int)(0.299 * s.Accent.R + 0.587 * s.Accent.G + 0.114 * s.Accent.B);
                        using (Pen wp = new Pen(lum > 150 ? Color.FromArgb(60, 60, 60) : Color.White, 1.6f))
                        {
                            g.DrawLine(wp, sr.X + sw / 2, sr.Y + Dpi.S(6), sr.X + sw / 2, sr.Bottom - Dpi.S(6));
                            g.DrawLine(wp, sr.X + Dpi.S(6), sr.Y + sw / 2, sr.Right - Dpi.S(6), sr.Y + sw / 2);
                        }
                    }
                    using (Pen pen = new Pen(on ? s.Accent : Theme.Border, on ? 2f : 1f)) g.DrawPath(pen, p);
                }
                if (on)
                {
                    Rectangle ring = Rectangle.Inflate(sr, Dpi.S(3), Dpi.S(3));
                    using (GraphicsPath rp = BubblePanel.RoundRect(ring, Dpi.S(8)))
                    using (Pen pen = new Pen(s.Accent, 1.6f)) g.DrawPath(pen, rp);
                }
                string nm = SkinText(s);
                using (Font f = new Font("Microsoft YaHei", 7.5f, on ? FontStyle.Bold : FontStyle.Regular))
                using (SolidBrush b = new SolidBrush(on ? s.Accent : Theme.Text))
                    g.DrawString(nm, f, b, new RectangleF(cell.X, sr.Bottom + Dpi.S(1), cell.Width, Dpi.S(13)),
                        new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center });
            }

            // 通过 .ggwr 导入的定制皮肤
            ChatSkin[] imp = ChatSkin.Imported();
            if (imp.Length > 0)
            {
                using (Font cap = new Font("Microsoft YaHei", 7.5f, FontStyle.Bold))
                    DrawCaption(g, cap, AppData.Lang == "en" ? "Custom skins" : "定制皮肤（奖励包导入）", Dpi.S(204));
                for (int k = 0; k < imp.Length; k++)
                {
                    ChatSkin s = imp[k];
                    bool on = s.Key == selected;
                    Rectangle r = ImportedCell(k);
                    using (GraphicsPath p = BubblePanel.RoundRect(r, Dpi.S(7)))
                    {
                        using (SolidBrush b = new SolidBrush(s.Body)) g.FillPath(b, p);
                        using (SolidBrush b = new SolidBrush(s.Accent))
                        {
                            g.FillRectangle(b, r.X + Dpi.S(6), r.Y + Dpi.S(7), Dpi.S(20), Dpi.S(6));
                            g.FillRectangle(b, r.X + Dpi.S(15), r.Y + Dpi.S(16), Dpi.S(20), Dpi.S(6));
                        }
                        using (Pen pen = new Pen(on ? s.Accent : Theme.Border, on ? 2f : 1f)) g.DrawPath(pen, p);
                    }
                    using (Font f = new Font("Microsoft YaHei", 7.5f, on ? FontStyle.Bold : FontStyle.Regular))
                    using (SolidBrush b = new SolidBrush(on ? s.Accent : Theme.Text))
                        g.DrawString(SkinText(s), f, b, new RectangleF(r.X, r.Y + Dpi.S(22), r.Width, Dpi.S(13)),
                            new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center });
                }
            }
        }
    }

    // 表情包缩略图选择
    class EmotePackPicker : Control
    {
        string selected = "zodiac";
        public event EventHandler SelectedChanged;
        public string Selected { get { return selected; } set { selected = value; Invalidate(); } }

        public EmotePackPicker()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
            Height = Dpi.S(86) + ExtraHeight();
            BackColor = Theme.FieldBg;
            Cursor = Cursors.Hand;
        }

        public static int ExtraHeight()
        {
            int rows = (CsEmoji.Packs.Length + 4) / 5;
            return rows > 2 ? Dpi.S((rows - 2) * 40) : 0;
        }

        int Cols { get { return 5; } }
        int Rows { get { return (CsEmoji.Packs.Length + Cols - 1) / Cols; } }

        Rectangle Cell(int i)
        {
            int gap = Dpi.S(6), cols = Cols, rows = Rows;
            int w = (Width - gap * (cols - 1)) / cols;
            int h = (Height - gap * (rows - 1)) / rows;
            return new Rectangle((i % cols) * (w + gap), (i / cols) * (h + gap), w, h);
        }

        int Hit(Point p)
        {
            for (int i = 0; i < CsEmoji.Packs.Length; i++)
                if (Cell(i).Contains(p)) return i;
            return -1;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            int i = Hit(e.Location);
            if (i >= 0 && CsEmoji.Packs[i].Key != selected) { selected = CsEmoji.Packs[i].Key; Invalidate(); if (SelectedChanged != null) SelectedChanged(this, EventArgs.Empty); }
            base.OnMouseDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (SolidBrush bg = new SolidBrush(BackColor)) g.FillRectangle(bg, ClientRectangle);
            for (int i = 0; i < CsEmoji.Packs.Length; i++)
            {
                CsEmojiPack p = CsEmoji.Packs[i];
                bool on = p.Key == selected;
                Rectangle r = Cell(i);
                using (GraphicsPath path = BubblePanel.RoundRect(r, Dpi.S(6)))
                {
                    using (SolidBrush b = new SolidBrush(on ? Theme.AccentLight : Theme.FieldBg)) g.FillPath(b, path);
                    using (Pen pen = new Pen(on ? Theme.Accent : Theme.Border, on ? 1.8f : 1f)) g.DrawPath(pen, path);
                }
                using (Font f = new Font("Microsoft YaHei", 7.5f, on ? FontStyle.Bold : FontStyle.Regular))
                using (SolidBrush b = new SolidBrush(on ? Theme.Accent : Theme.Text))
                    g.DrawString(CsEmoji.Label(p), f, b, new RectangleF(r.X, r.Bottom - Dpi.S(17), r.Width, Dpi.S(15)), new StringFormat { Alignment = StringAlignment.Center });
                for (int j = 0; j < 2 && j < p.Items.Length; j++)
                    EmojiArt.DrawTokenStatic(g, p.Items[j], new Rectangle(
                        r.X + Dpi.S(7) + j * Dpi.S(21), r.Y + Dpi.S(2), Dpi.S(18), Dpi.S(18)));
            }
        }
    }

    // 检查更新：默认读取 Gitee 发行版 API，也兼容旧版纯文本三行更新源（版本|日志|下载地址）
    static class UpdateChecker
    {
        public const string GiteeReleaseApi = "https://gitee.com/api/v5/repos/Kissen/GeGeWu/releases/latest";
        public class Result
        {
            public bool Ok;
            public string Version;
            public string Notes;
            public string Url;
            public string AssetName;
            public string Error;
        }

        public delegate void Done(Result r);

        public static void Check(Done done)
        {
            if (AppData.IntranetMode) { if (done != null) done(new Result { Error = I18n.T("netModeCheckUpdateBlocked") }); return; }
            string url = (AppData.UpdateUrl ?? "").Trim();
            if (url.Length == 0) url = AppData.DefaultUpdateUrl;
            Thread t = new Thread(delegate()
            {
                Result r;
                try { r = CheckSync(url); }
                catch (Exception ex) { r = new Result { Error = ex.Message }; }
                if (done != null) done(r);
            });
            t.IsBackground = true;
            t.Start();
        }

        public static void EnableTls()
        {
            try { ServicePointManager.SecurityProtocol = ServicePointManager.SecurityProtocol | (SecurityProtocolType)3072; } catch { } // TLS 1.2（.NET 3.5 无枚举名，按数值启用）
            try { ServicePointManager.SecurityProtocol = ServicePointManager.SecurityProtocol | (SecurityProtocolType)768; } catch { }
        }

        public static Result CheckSync(string url)
        {
            EnableTls();
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Timeout = 8000; req.ReadWriteTimeout = 10000;
            req.UserAgent = "GeGeWu/" + AppData.AppVersion;
            req.Accept = "application/json, text/plain, */*";
            req.Proxy = null;
            string text;
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                text = sr.ReadToEnd();
            if (string.IsNullOrEmpty(text)) throw new Exception("empty");
            string trimmed = text.TrimStart();
            if (trimmed.StartsWith("{")) return ParseGiteeRelease(trimmed, IsWin7());
            if (trimmed.StartsWith("["))
            {
                string first = FirstJsonObject(trimmed);
                if (first != null) return ParseGiteeRelease(first, IsWin7());
            }
            // 兼容旧版纯文本更新源：三行（版本号、更新日志、下载地址）
            string[] lines = text.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            if (lines.Length == 0) throw new Exception("empty");
            Result r = new Result();
            r.Version = lines[0].Trim();
            r.Notes = lines.Length > 1 ? lines[1].Trim() : "";
            r.Url = lines.Length > 2 ? lines[2].Trim() : "";
            r.Ok = true;
            return r;
        }

        public static bool IsWin7()
        {
            try { Version v = Environment.OSVersion.Version; return v.Major == 6 && v.Minor == 1; }
            catch { return false; }
        }

        public static Result ParseGiteeRelease(string json, bool win7)
        {
            string tag = JsonField(json, "tag_name");
            string name = JsonField(json, "name");
            string body = JsonField(json, "body");
            string version = tag.Length > 0 ? tag : name;
            if (version.Length == 0) throw new Exception(I18n.T("updateBadResponse"));

            string assetName = "", assetUrl = "";
            List<string> objs = JsonAssetObjects(json);
            string[] prefs = win7
                ? new string[] { "GeGeWu-Win7.exe", "GeGeWu.exe" }
                : new string[] { "GeGeWu.exe", "GeGeWu-Win7.exe" };
            for (int pi = 0; pi < prefs.Length && assetUrl.Length == 0; pi++)
            {
                for (int i = 0; i < objs.Count; i++)
                {
                    string nm = JsonField(objs[i], "name");
                    string u = JsonField(objs[i], "browser_download_url");
                    if (nm.Length > 0 && u.Length > 0 && string.Equals(nm, prefs[pi], StringComparison.OrdinalIgnoreCase))
                    {
                        assetName = nm; assetUrl = u; break;
                    }
                }
            }
            if (assetUrl.Length == 0)
            {
                for (int i = 0; i < objs.Count; i++)
                {
                    string nm = JsonField(objs[i], "name");
                    string u = JsonField(objs[i], "browser_download_url");
                    if (nm.Length > 0 && u.Length > 0 && nm.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                        && nm.IndexOf("GeGeWu", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        assetName = nm; assetUrl = u; break;
                    }
                }
            }
            if (assetUrl.Length == 0) throw new Exception(I18n.T("updateNoAsset"));
            return new Result { Ok = true, Version = version, Notes = body, Url = assetUrl, AssetName = assetName };
        }

        static string FirstJsonObject(string s)
        {
            int start = s.IndexOf('{');
            if (start < 0) return null;
            int depth = 0; bool inStr = false, esc = false;
            for (int i = start; i < s.Length; i++)
            {
                char c = s[i];
                if (inStr) { if (esc) esc = false; else if (c == '\\') esc = true; else if (c == '"') inStr = false; }
                else
                {
                    if (c == '"') inStr = true;
                    else if (c == '{') depth++;
                    else if (c == '}') { depth--; if (depth == 0) return s.Substring(start, i - start + 1); }
                }
            }
            return null;
        }

        static string JsonField(string json, string key)
        {
            if (string.IsNullOrEmpty(json)) return "";
            string token = "\"" + key + "\"";
            int pos = 0;
            while (pos < json.Length)
            {
                int idx = json.IndexOf(token, pos, StringComparison.Ordinal);
                if (idx < 0) return "";
                int i = idx + token.Length;
                while (i < json.Length && char.IsWhiteSpace(json[i])) i++;
                if (i < json.Length && json[i] == ':')
                {
                    i++;
                    while (i < json.Length && char.IsWhiteSpace(json[i])) i++;
                    if (i < json.Length && json[i] == '"')
                    {
                        int end;
                        return ReadJsonString(json, i, out end);
                    }
                }
                pos = idx + token.Length;
            }
            return "";
        }

        static string ReadJsonString(string s, int quote, out int end)
        {
            StringBuilder sb = new StringBuilder();
            int i = quote + 1;
            while (i < s.Length)
            {
                char c = s[i++];
                if (c == '"') { end = i; return sb.ToString(); }
                if (c == '\\' && i < s.Length)
                {
                    char e = s[i++];
                    if (e == 'n') sb.Append('\n');
                    else if (e == 'r') sb.Append('\r');
                    else if (e == 't') sb.Append('\t');
                    else if (e == 'b') sb.Append('\b');
                    else if (e == 'f') sb.Append('\f');
                    else if (e == 'u' && i + 4 <= s.Length)
                    {
                        int code;
                        if (int.TryParse(s.Substring(i, 4), System.Globalization.NumberStyles.HexNumber,
                            System.Globalization.CultureInfo.InvariantCulture, out code))
                            sb.Append((char)code);
                        i += 4;
                    }
                    else sb.Append(e);
                }
                else sb.Append(c);
            }
            end = i;
            return sb.ToString();
        }

        static List<string> JsonAssetObjects(string json)
        {
            List<string> list = new List<string>();
            if (string.IsNullOrEmpty(json)) return list;
            string token = "\"assets\"";
            int pos = json.IndexOf(token, StringComparison.Ordinal);
            if (pos < 0) return list;
            int i = pos + token.Length;
            while (i < json.Length && char.IsWhiteSpace(json[i])) i++;
            if (i >= json.Length || json[i] != ':') return list;
            i++;
            while (i < json.Length && char.IsWhiteSpace(json[i])) i++;
            if (i >= json.Length || json[i] != '[') return list;
            int depth = 0, objStart = -1; bool inStr = false, esc = false;
            for (; i < json.Length; i++)
            {
                char c = json[i];
                if (inStr) { if (esc) esc = false; else if (c == '\\') esc = true; else if (c == '"') inStr = false; continue; }
                if (c == '"') { inStr = true; continue; }
                if (c == '[') { depth++; continue; }
                if (c == ']') { depth--; if (depth == 0) break; continue; }
                if (c == '{') { if (depth == 1) objStart = i; depth++; continue; }
                if (c == '}') { depth--; if (depth == 1 && objStart >= 0) { list.Add(json.Substring(objStart, i - objStart + 1)); objStart = -1; } continue; }
            }
            return list;
        }

        // 版本比较：前 3 段版本号 + 第 4 段构建日期（如 20261223）；remote > local 返回正数
        public static int CompareRelease(string remoteVersion, string localVersion, string localBuild)
        {
            int[] x = Parse(remoteVersion), y = Parse((localVersion ?? "") + "." + (localBuild ?? ""));
            for (int i = 0; i < 4; i++) { if (x[i] != y[i]) return x[i] - y[i]; }
            return 0;
        }

        public static int CompareWithLocal(string remoteVersion)
        {
            return CompareRelease(remoteVersion, AppData.AppVersion, AppData.AppBuild);
        }

        // 兼容旧探针：仅比前三段数字
        public static int Compare(string a, string b)
        {
            int[] x = Parse(a), y = Parse(b);
            for (int i = 0; i < 3; i++) { if (x[i] != y[i]) return x[i] - y[i]; }
            return 0;
        }

        static int[] Parse(string s)
        {
            int[] v = new int[4];
            if (string.IsNullOrEmpty(s)) return v;
            StringBuilder num = new StringBuilder();
            int k = 0;
            foreach (char c in s)
            {
                if (c >= '0' && c <= '9') num.Append(c);
                else
                {
                    if (num.Length > 0 && k < 4) { int.TryParse(num.ToString(), out v[k++]); num.Length = 0; }
                    if (k >= 4) break;
                }
            }
            if (num.Length > 0 && k < 4) int.TryParse(num.ToString(), out v[k]);
            return v;
        }
    }

    // 自动更新：下载 Gitee 发行包后调用安装包的 /S /UPDATE 静默原地更新，安装包只弹出更新结果
    static class UpdateService
    {
        // Beta 版默认自动更新窗口：每天凌晨 3:00–6:00，避免白天使用中突然重启
        public const int BetaDawnStartHour = 3;
        public const int BetaDawnEndHour = 6;
        static int busy = 0;
        public static Action<string, UpdateChecker.Result> ApplyHookForProbe;   // 探针用：拦截真实启动安装包
        public static bool TryBegin() { return Interlocked.CompareExchange(ref busy, 1, 0) == 0; }
        public static void End() { Interlocked.Exchange(ref busy, 0); }
        public static bool IsBusyForProbe { get { return Interlocked.CompareExchange(ref busy, 0, 0) != 0; } }

        public static bool IsBetaVersion(string version)
        {
            return !string.IsNullOrEmpty(version) && version.IndexOf("beta", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public static bool IsBetaBuild() { return IsBetaVersion(AppData.AppVersion); }

        public static bool IsBetaDawn(DateTime now)
        {
            return now.Hour >= BetaDawnStartHour && now.Hour < BetaDawnEndHour;
        }

        static int ClampDelay(DateTime now, DateTime target)
        {
            double ms = (target - now).TotalMilliseconds;
            if (ms < 1000) ms = 1000;
            if (ms > int.MaxValue) ms = int.MaxValue;
            return (int)ms;
        }

        // 凌晨窗口内返回 immediateMs（立即安排检查）；窗口外返回距离下一个凌晨 3:00 的毫秒数
        public static int BetaDawnDelayMs(DateTime now, int immediateMs)
        {
            if (IsBetaDawn(now)) return Math.Max(1, immediateMs);
            DateTime next = now.Date.AddHours(BetaDawnStartHour);
            if (next <= now) next = next.AddDays(1);
            return ClampDelay(now, next);
        }

        // 本次凌晨更新已触发后，下一次固定排在次日凌晨 3:00
        public static int BetaNextDayDelayMs(DateTime now)
        {
            DateTime next = now.Date.AddDays(1).AddHours(BetaDawnStartHour);
            return ClampDelay(now, next);
        }

        static string AttemptFile { get { return Path.Combine(Path.Combine(AppData.Root, "update"), "auto_attempt.txt"); } }

        static bool AutoAttemptRecent(string version)
        {
            try
            {
                if (!File.Exists(AttemptFile)) return false;
                string[] p = File.ReadAllLines(AttemptFile, Encoding.UTF8);
                if (p == null || p.Length < 2) return false;
                if (!string.Equals((p[0] ?? "").Trim(), (version ?? "").Trim(), StringComparison.OrdinalIgnoreCase)) return false;
                long ticks;
                if (!long.TryParse((p[1] ?? "").Trim(), out ticks)) return false;
                DateTime at = new DateTime(ticks, DateTimeKind.Utc);
                return (DateTime.UtcNow - at).TotalHours < 6;
            }
            catch { return false; }
        }

        static void MarkAutoAttempt(string version)
        {
            try
            {
                string f = AttemptFile;
                Directory.CreateDirectory(Path.GetDirectoryName(f));
                File.WriteAllText(f, (version ?? "") + "\r\n" + DateTime.UtcNow.Ticks, Encoding.UTF8);
            }
            catch { }
        }

        public static void AutoCheck()
        {
            if (!AppData.AutoUpdate || AppData.IntranetMode || TrayApp.IsGameDndActive) return;
            if (!TryBegin()) return;
            try
            {
                UpdateChecker.Check(delegate(UpdateChecker.Result r)
                {
                    if (r == null || !r.Ok)
                    {
                        End();
                        AppData.Log("自动更新检查失败：" + (r == null ? "unknown" : r.Error));
                        return;
                    }
                    if (UpdateChecker.CompareWithLocal(r.Version) <= 0) { End(); return; }
                    if (AutoAttemptRecent(r.Version)) { End(); return; }
                    MarkAutoAttempt(r.Version);
                    ApplyAsync(r, null, delegate(string err)
                    {
                        if (!string.IsNullOrEmpty(err))
                        {
                            End();
                            AppData.Log("自动更新失败：" + err);
                        }
                    });
                });
            }
            catch (Exception ex) { End(); AppData.Log("自动更新异常：" + ex.Message); }
        }

        public static string DownloadInstaller(UpdateChecker.Result r, Action<int> progress)
        {
            if (r == null || string.IsNullOrEmpty(r.Url)) throw new Exception(I18n.T("updateBadPackage"));
            string dir = Path.Combine(AppData.Root, "update");
            Directory.CreateDirectory(dir);
            string dest = Path.Combine(dir, "GeGeWu-update.exe");
            try { if (File.Exists(dest)) File.Delete(dest); }
            catch { dest = Path.Combine(dir, "GeGeWu-update-" + DateTime.Now.Ticks + ".exe"); }
            string tmp = dest + ".tmp";
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
            try
            {
                UpdateChecker.EnableTls();
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(r.Url);
                req.Timeout = 15000; req.ReadWriteTimeout = 30000;
                req.UserAgent = "GeGeWu/" + AppData.AppVersion;
                req.Proxy = null;
                req.AllowAutoRedirect = true;
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (Stream rs = resp.GetResponseStream())
                using (FileStream fs = new FileStream(tmp, FileMode.Create, FileAccess.Write))
                {
                    long total = resp.ContentLength;
                    byte[] buf = new byte[65536];
                    long got = 0; int lastPct = -5; int n;
                    while ((n = rs.Read(buf, 0, buf.Length)) > 0)
                    {
                        fs.Write(buf, 0, n);
                        got += n;
                        if (progress != null && total > 0)
                        {
                            int pct = (int)(got * 100 / total);
                            if (pct >= lastPct + 5) { lastPct = pct; try { progress(Math.Min(100, pct)); } catch { } }
                        }
                    }
                }
                FileInfo fi = new FileInfo(tmp);
                if (fi.Length < 100000) throw new Exception(I18n.T("updateBadPackage"));
                using (FileStream chk = new FileStream(tmp, FileMode.Open, FileAccess.Read))
                {
                    int b0 = chk.ReadByte(), b1 = chk.ReadByte();
                    if (b0 != 'M' || b1 != 'Z') throw new Exception(I18n.T("updateBadPackage"));
                }
                if (File.Exists(dest)) File.Delete(dest);
                File.Move(tmp, dest);
                if (progress != null) { try { progress(100); } catch { } }
                return dest;
            }
            catch
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                throw;
            }
        }

        public static string BuildUpdateSetupArguments(string installDir)
        {
            string args = "/S /UPDATE";
            string dir = (installDir ?? "").Trim();
            if (dir.Length == 0) return args;
            try { dir = Path.GetFullPath(dir); } catch { }
            dir = dir.Replace("\"", "");
            // 安装目录位于盘符/共享根目录时保留末尾反斜杠，并按 Windows 参数规则成对转义，避免 \" 被当成转义引号
            if (dir.EndsWith("\\")) dir += "\\";
            return args + " /DIR=\"" + dir + "\"";
        }

        static void StartUpdateSetup(string path)
        {
            // 传运行目录给安装器：优先于注册表，绿色版/移动过目录/卸载信息丢失也能原地更新
            ProcessStartInfo psi = new ProcessStartInfo(path, BuildUpdateSetupArguments(AppData.InstallDir));
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.WorkingDirectory = Path.GetDirectoryName(path) ?? "";
            Process.Start(psi);
        }

        // 调用方先 TryBegin()；成功启动安装包后保持 busy（主程序即将被安装包关闭），失败须 End()
        public static void ApplyAsync(UpdateChecker.Result r, Action<int> progress, Action<string> onDone)
        {
            Thread t = new Thread(delegate()
            {
                string err = null;
                try
                {
                    string path = DownloadInstaller(r, progress);
                    if (ApplyHookForProbe != null) ApplyHookForProbe(path, r);
                    else StartUpdateSetup(path);
                }
                catch (Exception ex) { err = ex.Message; }
                if (onDone != null) { try { onDone(err); } catch { } }
            });
            t.IsBackground = true;
            t.Start();
        }
    }

    // 设置页「胶囊配色」选项：直接画成该配色的迷你双色胶囊（左半强调色 + 右半底色，与真实胶囊同一套绘制），下方为名称；选中加主题色外环
    class CapsuleSwatch : Control
    {
        const int CapH = 34;   // 胶囊高（逻辑像素）
        readonly string key;
        bool hover;

        public CapsuleSwatch(string key, string label, bool selected)
        {
            this.key = key;
            Text = label;
            Selected = selected;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
            SetStyle(ControlStyles.Selectable, false);
            TabStop = false;
            Cursor = Cursors.Hand;
            BackColor = Color.Transparent;
        }

        public string Key { get { return key; } }
        public bool Selected { get; set; }

        // 胶囊矩形：左右各留 5px 给选中外环
        Rectangle CapRect
        {
            get
            {
                int pad = Dpi.S(5), h = Dpi.S(CapH);
                return new Rectangle(pad, pad, Width - pad * 2, h);
            }
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            IslandPalette.Spec sp = IslandPalette.Get(key);
            Rectangle cr = CapRect;
            int rad = cr.Height / 2;

            // 胶囊底：与真实胶囊同一套绘制（离屏 PArgb 位图 + TextureBrush 沿圆角路径抗锯齿填充）
            using (Bitmap tex = new Bitmap(cr.Width, cr.Height, PixelFormat.Format32bppPArgb))
            {
                using (Graphics cg = Graphics.FromImage(tex))
                    IslandPalette.PaintCapsule(cg, cr.Width, cr.Height, sp, Dpi.S(1));
                GraphicsState st = g.Save();
                g.TranslateTransform(cr.X, cr.Y);
                using (GraphicsPath gp = HubForm.RoundedPath(new Rectangle(0, 0, cr.Width, cr.Height), rad))
                using (TextureBrush tb = new TextureBrush(tex, WrapMode.Clamp))
                    g.FillPath(tb, gp);
                g.Restore(st);
            }

            // 内景与收起态一致：左半「天气」小字（无天气数据占位）+ 右半实时时间（HH:mm）
            int half = cr.Width / 2;
            float cy = cr.Y + cr.Height / 2f;
            using (Font fw = new Font("Microsoft YaHei", 8.5f, FontStyle.Bold))
            using (StringFormat sfw = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            using (SolidBrush bw = new SolidBrush(sp.OnAccent))
                g.DrawString(I18n.T("islandStrip_weather"), fw, bw, new RectangleF(cr.X, cr.Y - Dpi.S(1), half, cr.Height), sfw);
            using (Font f = new Font("Microsoft YaHei", 10f, FontStyle.Bold))
            using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            using (SolidBrush b = new SolidBrush(sp.Text))
                g.DrawString(DateTime.Now.ToString("HH:mm"), f, b, new RectangleF(cr.X + half, cr.Y - Dpi.S(1), cr.Width - half, cr.Height), sf);

            // 选中外环 / 悬停细环
            if (Selected || hover)
            {
                Rectangle rr = Rectangle.Inflate(cr, Dpi.S(3), Dpi.S(3));
                using (GraphicsPath rp = HubForm.RoundedPath(rr, rr.Height / 2))
                using (Pen pn = new Pen(Selected ? Theme.Accent : Theme.Hint, Math.Max(1f, Dpi.S(Selected ? 2 : 1))))
                    g.DrawPath(pn, rp);
            }

            // 名称
            using (Font f = new Font("Microsoft YaHei", 8.5f, Selected ? FontStyle.Bold : FontStyle.Regular))
            using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            using (SolidBrush b = new SolidBrush(Selected ? Theme.Accent : Theme.Text))
                g.DrawString(Text, f, b, new RectangleF(0, cr.Bottom + Dpi.S(5), Width, Dpi.S(16)), sf);
        }
    }

    // 偏好设置面板：左侧导航 + 右侧可滚动分组卡片
    class SettingsForm : Form
    {
        Panel viewport;   // 固定视口：裁剪页面 + 右侧自绘胶囊滑条（无轨道底色）
        Panel body;       // 页面内容容器：手动滚动（不再用系统 AutoScroll 的灰色滚动条）
        Panel sidebar;
        Button[] nav;
        string page = "general";
        System.Windows.Forms.Timer clockTimer;   // 胶囊预览实时时间：分钟变化时重绘
        string clockText = "";
        // 高级折叠：每页「高级 ▸」展开态（默认收起），同会话内记忆
        Dictionary<string, bool> adv = new Dictionary<string, bool>();
        FigureTile[] setSeasons = new FigureTile[4];   // 个人形象：春夏秋冬四季穿搭
        Button setMaleBtn, setFemaleBtn;               // 个人形象：男女切换
        Action refreshSelfAvatar;   // 切换形象后刷新本页头像预览
        const int ScrollReserve = 10;   // 右侧留给自绘滚动条的逻辑宽度
        const string AboutAuthorEmail = "zhangqb6326@sina.cn";
        const string AboutAuthorBlogUrl = "https://www.jianshu.com/u/0004b33328fe";
        // 简书文章正式链接：二维码、分享文案与「打开简书文章」统一引用这一处
        public const string AboutShareArticleUrl = "https://www.jianshu.com/p/65c55095b32b";
        public const string AboutRepoUrl = "https://gitee.com/Kissen/GeGeWu";
        Panel aboutContactChip, aboutAuthorPop;
        System.Windows.Forms.Timer aboutAuthorTimer;
        bool aboutAuthorPinned;
        int aboutAuthorHotLink;
        int widgetSkinTop = -1;   // 挂件图标/皮肤卡片位置，供壁纸挂件右键「换肤」定位滚动
        int scrollY = 0, maxScroll = 0, contentH = 0;
        Rectangle scrollThumbRect = Rectangle.Empty;
        bool scrollDrag = false, scrollHover = false;
        int scrollDragOff = 0;
        WheelFilter wheelFilter;

        // 拦截偏好设置窗口内的鼠标滚轮：滚轮滚动页面，不抢轨道条/下拉框本身的事件
        class WheelFilter : IMessageFilter
        {
            readonly SettingsForm owner;
            public WheelFilter(SettingsForm o) { owner = o; }
            public bool PreFilterMessage(ref Message m)
            {
                if (m.Msg != 0x020A) return false;   // WM_MOUSEWHEEL
                if (owner == null || owner.IsDisposed || !owner.Visible || !owner.ContainsFocus) return false;
                try { if (!owner.Bounds.Contains(Cursor.Position)) return false; } catch { return false; }
                int delta = (short)((long)m.WParam >> 16);
                owner.OnWheelDelta(delta);
                return true;
            }
        }


        // 另一处（我的资料 / 聊天窗）改了形象后同步到这里
        public void RefreshFigure()
        {
            bool female = AppData.CsAvatarGender == "female";
            string key = CsUi.FigureOutfitKey();
            if (setMaleBtn != null) StyleMiniSeg(setMaleBtn, !female);
            if (setFemaleBtn != null) StyleMiniSeg(setFemaleBtn, female);
            for (int i = 0; i < setSeasons.Length; i++)
            {
                FigureTile t = setSeasons[i];
                if (t == null) continue;
                t.Female = female;
                t.Selected = t.Outfit == key;
                t.Invalidate();
            }
            if (refreshSelfAvatar != null) refreshSelfAvatar();
        }

        // 探针：四季穿搭控件与当前选中状态
        public int FigureTileCountForProbe
        {
            get { int n = 0; foreach (FigureTile t in setSeasons) if (t != null) n++; return n; }
        }
        public string FigureTileOutfitsForProbe
        {
            get
            {
                StringBuilder sb = new StringBuilder();
                foreach (FigureTile t in setSeasons) if (t != null) { if (sb.Length > 0) sb.Append(","); sb.Append(t.Outfit); }
                return sb.ToString();
            }
        }
        public string FigureSelectedOutfitForProbe
        {
            get { foreach (FigureTile t in setSeasons) if (t != null && t.Selected) return t.Outfit; return ""; }
        }
        public string FigureOutfitForProbe { get { return CsUi.FigureOutfitKey(); } }
        public bool FigureAutoOutfitForProbe { get { return CsUi.IsAutoFigureOutfit(); } }

        public SettingsForm()
        {
            Text = I18n.T("settings");
            AutoScaleMode = AutoScaleMode.None;   // 所有坐标已由 Dpi.S 换算，禁止 WinForms 再按字体二次缩放控件
            Icon = Ui.AppIcon();
            BackColor = Theme.WindowBg;
            ForeColor = Theme.Text;
            Ui.ApplyDialogStyle(this);
            Font = new Font("Microsoft YaHei", 9f);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(Dpi.S(780), Dpi.S(600));
            ShowInTaskbar = false;

            viewport = new Panel();
            viewport.Dock = DockStyle.Fill;
            viewport.BackColor = Theme.WindowBg;
            viewport.Paint += OnViewportPaint;
            viewport.MouseDown += OnScrollMouseDown;
            viewport.MouseMove += OnScrollMouseMove;
            viewport.MouseUp += OnScrollMouseUp;
            viewport.MouseLeave += delegate { if (!scrollDrag) { scrollHover = false; viewport.Invalidate(); } };
            Controls.Add(viewport);

            body = new Panel();
            body.AutoScroll = false;
            body.BackColor = Theme.WindowBg;
            body.Location = Point.Empty;
            viewport.Controls.Add(body);

            sidebar = new Panel();
            sidebar.Dock = DockStyle.Left;
            sidebar.Width = Dpi.S(170);
            sidebar.BackColor = Theme.BarBg;
            Controls.Add(sidebar);
            PerformLayout();

            string[] titles = { I18n.T("pageGeneral"), I18n.T("pageAppearance"), I18n.T("pageChuanshu"), I18n.T("pageDownload"), I18n.T("pageAbout") };
            string[] keys = { "general", "appearance", "chuanshu", "download", "about" };
            nav = new Button[5];
            for (int i = 0; i < nav.Length; i++)
            {
                Button b = new Button();
                b.Text = "  " + titles[i];
                b.Tag = keys[i];
                b.TextAlign = ContentAlignment.MiddleLeft;
                b.FlatStyle = FlatStyle.Flat;
                b.FlatAppearance.BorderSize = 0;
                b.Font = new Font("Microsoft YaHei", 9.5f);
                b.ForeColor = Theme.Text;
                b.Cursor = Cursors.Hand;
                b.SetBounds(Dpi.S(12), Dpi.S(16) + i * Dpi.S(50), Dpi.S(146), Dpi.S(40));
                string key = keys[i];
                b.Click += delegate { Switch(key); };
                nav[i] = b;
                sidebar.Controls.Add(b);
            }
            Switch(page);
            clockText = DateTime.Now.ToString("HH:mm");
            clockTimer = new System.Windows.Forms.Timer();
            clockTimer.Interval = 1000;
            clockTimer.Tick += delegate
            {
                string now = DateTime.Now.ToString("HH:mm");
                if (now == clockText) return;
                clockText = now;
                body.Invalidate(true);
            };
            clockTimer.Start();
            Shown += delegate
            {
                LayoutPage();
                if (wheelFilter == null) { wheelFilter = new WheelFilter(this); Application.AddMessageFilter(wheelFilter); }
            };
            FormClosed += delegate
            {
                clockTimer.Stop(); clockTimer.Dispose();
                if (wheelFilter != null) { Application.RemoveMessageFilter(wheelFilter); wheelFilter = null; }
                if (aboutAuthorTimer != null) { try { aboutAuthorTimer.Stop(); aboutAuthorTimer.Dispose(); } catch { } aboutAuthorTimer = null; }
            };
        }

        public void RefreshLang()
        {
            Switch(page);
        }

        public void OpenPage(string p)
        {
            Activate();
            BringToFront();
            if (p != null && p != page) Switch(p);
        }

        void Switch(string p)
        {
            bool same = p == page;
            int oldY = same ? scrollY : 0;
            page = p;
            sidebar.BackColor = Theme.BarBg;
            viewport.BackColor = Theme.WindowBg;
            body.SuspendLayout();
            body.Controls.Clear();
            body.BackColor = Theme.WindowBg;
            int vw = viewport.ClientSize.Width;
            if (vw <= 0) vw = Math.Max(Dpi.S(200), ClientSize.Width - sidebar.Width);
            body.Width = Math.Max(1, vw - Dpi.S(ScrollReserve));
            body.Height = Math.Max(ClientSize.Height, Dpi.S(4000));
            body.Location = Point.Empty;
            for (int i = 0; i < nav.Length; i++)
            {
                bool sel = (string)nav[i].Tag == p;
                nav[i].BackColor = sel ? Theme.AccentLight : Color.Transparent;
                nav[i].ForeColor = sel ? Theme.Accent : Theme.Text;
                nav[i].Font = new Font("Microsoft YaHei", 9.5f, sel ? FontStyle.Bold : FontStyle.Regular);
            }
            if (p == "general") BuildGeneral();
            else if (p == "appearance") BuildAppearance();
            else if (p == "chuanshu") BuildChuanshu();
            else if (p == "download") BuildDownload();
            else BuildAbout();
            string[] navTitles = { I18n.T("pageGeneral"), I18n.T("pageAppearance"), I18n.T("pageChuanshu"), I18n.T("pageDownload"), I18n.T("pageAbout") };
            for (int i = 0; i < nav.Length; i++)
                nav[i].Text = "  " + navTitles[i];
            Text = I18n.T("settings");
            body.ResumeLayout();
            scrollY = same ? oldY : 0;
            LayoutPage();
        }

        // ---------------- 页面滚动：手动视口 + 右侧自绘胶囊滑条 ----------------
        static Color MixCol(Color a, Color b, float t)
        {
            t = Math.Max(0f, Math.Min(1f, t));
            return Color.FromArgb(255,
                (int)Math.Round(a.R + (b.R - a.R) * t),
                (int)Math.Round(a.G + (b.G - a.G) * t),
                (int)Math.Round(a.B + (b.B - a.B) * t));
        }

        int ViewHeight()
        {
            int h = viewport.ClientSize.Height;
            if (h <= 0) h = ClientSize.Height;
            return Math.Max(1, h);
        }

        void LayoutPage()
        {
            if (body == null || viewport == null) return;
            int vw = viewport.ClientSize.Width;
            if (vw <= 0) vw = Math.Max(Dpi.S(200), ClientSize.Width - sidebar.Width);
            int bodyW = Math.Max(1, vw - Dpi.S(ScrollReserve));
            if (body.Width != bodyW) body.Width = bodyW;
            int maxBottom = 0;
            foreach (Control c in body.Controls)
                if (c.Visible && c.Bottom > maxBottom) maxBottom = c.Bottom;
            contentH = Math.Max(ViewHeight(), maxBottom + Dpi.S(26));
            if (body.Height != contentH) body.Height = contentH;
            maxScroll = Math.Max(0, contentH - ViewHeight());
            SetScroll(scrollY);
        }

        void GetThumbMetrics(out int trackTop, out int trackH, out int thumbH)
        {
            int vh = ViewHeight();
            trackTop = Dpi.S(8);
            trackH = Math.Max(1, vh - Dpi.S(16));
            double frac = contentH > 0 ? (double)vh / contentH : 1.0;
            thumbH = (int)Math.Round(trackH * frac);
            int minH = Dpi.S(54);
            if (thumbH < minH) thumbH = minH;
            if (thumbH > trackH) thumbH = trackH;
        }

        void UpdateThumbRect()
        {
            if (maxScroll <= 0 || contentH <= 0 || viewport == null)
            {
                scrollThumbRect = Rectangle.Empty;
                return;
            }
            int top, trackH, thumbH;
            GetThumbMetrics(out top, out trackH, out thumbH);
            int maxY = Math.Max(0, trackH - thumbH);
            int ty = top + (maxY <= 0 || maxScroll <= 0 ? 0 : (int)Math.Round(maxY * (double)scrollY / maxScroll));
            int hitW = Dpi.S(14);
            int vw = Math.Max(1, viewport.ClientSize.Width);
            scrollThumbRect = new Rectangle(vw - hitW, ty, hitW, thumbH);
        }

        void SetScroll(int y)
        {
            if (y < 0) y = 0;
            if (y > maxScroll) y = maxScroll;
            scrollY = y;
            if (body != null && body.Top != -scrollY) body.Top = -scrollY;
            UpdateThumbRect();
            if (viewport != null) viewport.Invalidate();
        }

        void OnWheelDelta(int delta)
        {
            if (maxScroll <= 0) return;
            int dy = -(int)((long)delta * Dpi.S(64) / 120);
            if (dy == 0) dy = delta > 0 ? -Dpi.S(24) : Dpi.S(24);
            SetScroll(scrollY + dy);
        }

        // 滑条：无轨道底色（直接露出窗体同色背景），胶囊强调色竖条，右缘对齐
        void OnViewportPaint(object s, PaintEventArgs e)
        {
            if (maxScroll <= 0 || scrollThumbRect.Height <= 0) return;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            IslandPalette.Spec pal = IslandPalette.Current;
            bool active = scrollHover || scrollDrag;
            int w = Dpi.S(active ? 7 : 6);
            int x = viewport.ClientSize.Width - Dpi.S(3) - w;
            int y = scrollThumbRect.Y, h = scrollThumbRect.Height;
            if (h < 1) return;
            Rectangle tr = new Rectangle(x, y, w, h);
            int rad = Math.Max(1, w / 2);
            using (LinearGradientBrush lb = new LinearGradientBrush(new Rectangle(tr.X, tr.Y, tr.Width, tr.Height + 1), MixCol(pal.Accent, Color.White, 0.22f), pal.Accent, 90f))
            using (GraphicsPath gp = HubForm.RoundedPath(tr, rad))
            {
                g.FillPath(lb, gp);
                using (Pen bp = new Pen(Color.FromArgb(active ? 72 : 34, 255, 255, 255), Math.Max(1f, Dpi.S(1))))
                    g.DrawPath(bp, gp);
            }
        }

        void OnScrollMouseDown(object s, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left || maxScroll <= 0) return;
            if (scrollThumbRect.Contains(e.Location))
            {
                scrollDrag = true;
                scrollDragOff = e.Y - scrollThumbRect.Y;
                scrollHover = true;
                viewport.Invalidate();
                return;
            }
            if (e.X >= viewport.ClientSize.Width - Dpi.S(14))
            {
                int step = Math.Max(Dpi.S(80), ViewHeight() / 2);
                SetScroll(scrollY + (e.Y < scrollThumbRect.Y ? -step : step));
            }
        }

        void OnScrollMouseMove(object s, MouseEventArgs e)
        {
            if (scrollDrag)
            {
                int top, trackH, thumbH;
                GetThumbMetrics(out top, out trackH, out thumbH);
                int maxY = Math.Max(1, trackH - thumbH);
                int ty = Math.Max(top, Math.Min(top + maxY, e.Y - scrollDragOff));
                int target = (int)Math.Round(maxScroll * (double)(ty - top) / maxY);
                SetScroll(target);
                return;
            }
            bool hov = maxScroll > 0 && e.X >= viewport.ClientSize.Width - Dpi.S(14);
            if (hov != scrollHover)
            {
                scrollHover = hov;
                viewport.Cursor = hov ? Cursors.Hand : Cursors.Default;
                viewport.Invalidate();
            }
        }

        void OnScrollMouseUp(object s, MouseEventArgs e)
        {
            if (!scrollDrag) return;
            scrollDrag = false;
            scrollHover = scrollThumbRect.Contains(e.Location);
            viewport.Invalidate();
        }

        // 探针钩子
        public int ScrollForProbe { get { return scrollY; } }
        public int MaxScrollForProbe { get { return maxScroll; } }
        public int ContentHeightForProbe { get { return contentH; } }
        public Rectangle ScrollThumbForProbe { get { return scrollThumbRect; } }
        public Panel BodyForProbe { get { return body; } }
        public Panel ViewportForProbe { get { return viewport; } }
        public void ScrollToForProbe(int y) { SetScroll(y); }
        public void WheelForProbe(int delta) { OnWheelDelta(delta); }
        public bool AboutAuthorPopVisibleForProbe { get { return aboutAuthorPop != null && !aboutAuthorPop.IsDisposed && aboutAuthorPop.Visible; } }
        public string AboutAuthorInfoForProbe
        {
            get
            {
                return I18n.T("aboutAuthorRole") + "|" + I18n.T("aboutAuthorName") + "|" + AboutAuthorEmail + "|" + I18n.T("aboutAuthorBlogText");
            }
        }
        public void SetAboutAuthorHoverForProbe(bool on)
        {
            if (on) { AboutHoverAuthor(true); return; }
            if (aboutAuthorTimer != null) aboutAuthorTimer.Stop();
            if (!aboutAuthorPinned && aboutAuthorPop != null && !aboutAuthorPop.IsDisposed) aboutAuthorPop.Visible = false;
            if (aboutContactChip != null && !aboutContactChip.IsDisposed) aboutContactChip.Invalidate();
        }
        public void ToggleAboutAuthorForProbe() { AboutToggleAuthorPop(); }
        public bool AdvOnForProbe(string key) { return AdvOn(key); }
        public void ToggleAdvForProbe(string key)
        {
            bool v;
            if (!adv.TryGetValue(key, out v)) v = false;
            adv[key] = !v;
            Switch(page);
        }
        public void ScrollToWidgetSkin()
        {
            if (widgetSkinTop < 0) return;
            LayoutPage();
            SetScroll(Math.Max(0, widgetSkinTop - Dpi.S(12)));
        }

        void Save() { AppData.SaveSettings(); if (TrayApp.Current != null) TrayApp.Current.RefreshAll(); }

        void ExportUserData()
        {
            bool en = AppData.Lang == "en";
            try
            {
                using (SaveFileDialog d = new SaveFileDialog())
                {
                    d.Title = en ? "Export user data" : "导出用户数据";
                    d.Filter = "GeGeWu user data (*.ggwu)|*.ggwu";
                    d.FileName = (en ? "GeGeWu_Data_" : "格格坞用户数据_") + DateTime.Now.ToString("yyyyMMdd") + ".ggwu";
                    if (d.ShowDialog() != DialogResult.OK) return;
                    string pwd;
                    using (DataPackPassForm pf = new DataPackPassForm(
                        en ? "Set migration password" : "设置迁移口令",
                        en ? "4-64 characters. Required when restoring on another PC; keep it safe."
                           : "4~64 位，换机导入时需要输入同一口令，请牢记。",
                        en ? "Export" : "导出", Theme.Light))
                    {
                        if (pf.ShowDialog(this) != DialogResult.OK) return;
                        pwd = pf.Password;
                    }
                    string sum;
                    Cursor oldCur = Cursor;
                    Cursor = Cursors.WaitCursor;
                    try { UserDataPack.Export(d.FileName, pwd, out sum); }
                    finally { Cursor = oldCur; }
                    Ui.Alert(en ? "Export OK" : "导出成功",
                        (en ? "Saved:\n" : "已保存：\n") + d.FileName + "\n" + sum
                        + (en ? "\nRemember this password; it is required on the new PC."
                              : "\n请牢记迁移口令，新机导入时必须输入。"));
                }
            }
            catch (Exception ex) { Ui.Alert(en ? "Export failed" : "导出失败", ex.Message); }
        }

        void ImportUserData()
        {
            bool en = AppData.Lang == "en";
            try
            {
                using (OpenFileDialog d = new OpenFileDialog())
                {
                    d.Title = en ? "Restore user data" : "恢复用户数据";
                    d.Filter = "GeGeWu user data (*.ggwu)|*.ggwu|All files (*.*)|*.*";
                    if (d.ShowDialog() != DialogResult.OK) return;
                    if (UserDataPack.IsLegacyFile(d.FileName))
                    {
                        Ui.Alert(en ? "Restore failed" : "恢复失败",
                            en ? "Old plaintext packages are no longer accepted. Please upgrade and export again on the old PC."
                               : "旧版明文数据包已停用，请在旧机升级格格坞后重新导出加密数据包。");
                        return;
                    }
                    string pwd;
                    using (DataPackPassForm pf = new DataPackPassForm(
                        en ? "Enter migration password" : "输入迁移口令",
                        en ? "Enter the password set when exporting on the old PC."
                           : "请输入旧机导出数据包时设置的迁移口令。",
                        en ? "Next" : "下一步", Theme.Light))
                    {
                        if (pf.ShowDialog(this) != DialogResult.OK) return;
                        pwd = pf.Password;
                    }
                    string err;
                    UserDataPack.Preview pv;
                    Cursor oldCur = Cursor;
                    Cursor = Cursors.WaitCursor;
                    try { pv = UserDataPack.Parse(d.FileName, pwd, out err); }
                    finally { Cursor = oldCur; }
                    if (pv == null)
                    {
                        Ui.Alert(en ? "Restore failed" : "恢复失败",
                            en ? "Wrong password or invalid package." : UserDataCrypto.BadMessage);
                        return;
                    }
                    if (UserDataPack.IsUsed(pv))
                    {
                        Ui.Alert(en ? "Restore failed" : "恢复失败",
                            en ? "This package has already been imported on this PC and cannot be reused."
                               : "该数据包已在本机导入过，不能重复导入。");
                        return;
                    }
                    string ask = (en ? "Restore " : "将恢复 ") + pv.Files + (en ? " files, " : " 个文件，")
                        + (en ? "actual usage days: " : "实际使用天数：") + pv.Days
                        + (pv.HasAvatar ? (en ? "\nIncludes custom avatar" : "\n包含自定义头像") : "")
                        + (en ? "\nExported at: " : "\n导出时间：") + pv.Time
                        + (en ? "\n\nCurrent data will be backed up first. Continue?"
                              : "\n\n现有数据会先备份，是否继续？");
                    if (MsgBox.Show(this, ask, I18n.T("appName"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                    string note;
                    UserDataPack.Apply(pv, out note);
                    try { if (TrayApp.Current != null) TrayApp.Current.ApplyLogo(); } catch { }
                    BeginInvoke(new MethodInvoker(delegate { Switch("general"); }));
                    Ui.Alert(en ? "Restore OK" : "恢复成功", note);
                    AppData.Log("导入用户数据：" + d.FileName + " / " + note.Replace("\n", " "));
                }
            }
            catch (Exception ex) { Ui.Alert(en ? "Restore failed" : "恢复失败", ex.Message); }
        }

        Label Title(string text, int y)
        {
            Label l = new Label();
            l.Text = text;
            l.ForeColor = Theme.Hint;
            l.Font = new Font("Microsoft YaHei", 10f, FontStyle.Bold);
            l.Location = new Point(Dpi.S(46), y);
            l.AutoSize = true;
            body.Controls.Add(l);
            return l;
        }

        Panel Card(int y, int h)
        {
            Panel c = new Panel();
            c.Location = new Point(Dpi.S(24), y);
            c.Size = new Size(body.Width - Dpi.S(48), h + Dpi.S(24));
            c.BackColor = Theme.FieldBg;
            c.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen p = new Pen(Theme.Border, 1))
                    e.Graphics.DrawRectangle(p, 0, 0, c.Width - 1, c.Height - 1);
            };
            body.Controls.Add(c);
            return c;
        }

        bool AdvOn(string key)
        {
            bool v; return adv.TryGetValue(key, out v) && v;
        }

        // 可点击的「高级 ▸」折叠条：默认收起，点击翻转并重建整页（body 有 AutoScroll，高度自适应）。
        // 返回展开内容应起始的 top；调用方需自行 if (AdvOn(key)) 才构建被折叠的卡片。
        int AdvSection(int top, string key, string title, string hint)
        {
            bool open = AdvOn(key);
            Panel bar = new Panel();
            bar.Location = new Point(Dpi.S(24), top);
            bar.Size = new Size(body.Width - Dpi.S(48), Dpi.S(44));
            bar.BackColor = open ? Theme.AccentLight : Theme.BarBg;
            bar.Cursor = Cursors.Hand;
            bar.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen p = new Pen(Theme.Border, 1))
                    e.Graphics.DrawRectangle(p, 0, 0, bar.Width - 1, bar.Height - 1);
            };
            Label t = new Label();
            t.Text = (open ? "▾  " : "▸  ") + title;
            t.Font = new Font("Microsoft YaHei", 9.5f, FontStyle.Bold);
            t.ForeColor = open ? Theme.Accent : Theme.Text;
            t.BackColor = Color.Transparent;
            t.AutoSize = true;
            t.Cursor = Cursors.Hand;
            t.Location = new Point(Dpi.S(16), Dpi.S(12));
            bar.Controls.Add(t);
            if (!string.IsNullOrEmpty(hint))
            {
                Label h = new Label();
                h.Text = hint; h.Font = new Font("Microsoft YaHei", 8.5f);
                h.ForeColor = Theme.Hint; h.BackColor = Color.Transparent;
                h.AutoSize = false; h.Cursor = Cursors.Hand;
                h.TextAlign = ContentAlignment.MiddleRight;
                // 只占右半条带，避免透明 Label 盖住左侧的「▸ 高级」标题
                h.Location = new Point(bar.Width / 2, Dpi.S(13));
                h.Size = new Size(bar.Width - bar.Width / 2 - Dpi.S(18), Dpi.S(20));
                bar.Controls.Add(h);
                h.Click += delegate { adv[key] = !open; Switch(page); };
            }
            string k = key;
            bar.Click += delegate { adv[k] = !open; Switch(page); };
            t.Click += delegate { adv[k] = !open; Switch(page); };
            body.Controls.Add(bar);
            return top + Dpi.S(44) + Dpi.S(10);
        }

        // 卡片内分组标题
        Label CardLabel(Panel parent, string text, int x, int y)
        {
            Label l = new Label();
            l.Text = text;
            l.ForeColor = Theme.Text;
            l.Font = new Font("Microsoft YaHei", 9.5f);
            l.Location = new Point(Dpi.S(x), Dpi.S(y));
            l.AutoSize = true;
            parent.Controls.Add(l);
            return l;
        }

        // 分段选项按钮：选中橙色，未选中字段底描边；文字居中、留白统一
        Button SegButton(Panel parent, string text, bool sel, int x, int y, int w)
        {
            Button b = new Button();
            b.Text = text;
            b.FlatStyle = FlatStyle.Flat;
            b.Cursor = Cursors.Hand;
            b.Size = new Size(Dpi.S(w), Dpi.S(34));
            b.Location = new Point(Dpi.S(x), Dpi.S(y));
            b.Font = new Font("Microsoft YaHei", 9.5f);
            b.TextAlign = ContentAlignment.MiddleCenter;
            b.Padding = new Padding(Dpi.S(3), 0, Dpi.S(3), 0);
            b.FlatAppearance.BorderSize = 1;
            if (sel)
            {
                b.BackColor = Theme.Accent;
                b.ForeColor = Color.White;
                b.FlatAppearance.BorderColor = Theme.Accent;
                b.FlatAppearance.MouseOverBackColor = Color.FromArgb(56, 166, 255);
                b.FlatAppearance.MouseDownBackColor = Color.FromArgb(10, 130, 220);
            }
            else
            {
                b.BackColor = Theme.FieldBg;
                b.ForeColor = Theme.Text;
                b.FlatAppearance.BorderColor = Theme.Hint;
                b.FlatAppearance.MouseOverBackColor = Theme.Panel;
                b.FlatAppearance.MouseDownBackColor = Theme.BarBg;
            }
            parent.Controls.Add(b);
            return b;
        }

        Button MiniSeg(Panel parent, string text, bool sel, int x, int y, int w)
        {
            Button b = new Button();
            b.Text = text;
            b.FlatStyle = FlatStyle.Flat;
            b.Cursor = Cursors.Hand;
            b.Size = new Size(Dpi.S(w), Dpi.S(26));
            b.Location = new Point(x, y);
            b.Font = new Font("Microsoft YaHei", 8.5f);
            b.TextAlign = ContentAlignment.MiddleCenter;
            b.Padding = new Padding(0);
            b.FlatAppearance.BorderSize = 1;
            StyleMiniSeg(b, sel);
            parent.Controls.Add(b);
            return b;
        }

        void StyleMiniSeg(Button b, bool sel)
        {
            if (b == null || b.IsDisposed) return;
            if (sel)
            {
                b.BackColor = Theme.Accent;
                b.ForeColor = Color.White;
                b.FlatAppearance.BorderColor = Theme.Accent;
                b.FlatAppearance.MouseOverBackColor = Color.FromArgb(56, 166, 255);
                b.FlatAppearance.MouseDownBackColor = Color.FromArgb(10, 130, 220);
            }
            else
            {
                b.BackColor = Theme.FieldBg;
                b.ForeColor = Theme.Text;
                b.FlatAppearance.BorderColor = Theme.Border;
                b.FlatAppearance.MouseOverBackColor = Theme.Panel;
                b.FlatAppearance.MouseDownBackColor = Theme.BarBg;
            }
            b.Invalidate();
        }

        static StringFormat CenterFormat()
        {
            StringFormat sf = new StringFormat();
            sf.Alignment = StringAlignment.Center;
            sf.LineAlignment = StringAlignment.Center;
            return sf;
        }

        // ---------------- 通用 ----------------
        void BuildGeneral()
        {
            widgetSkinTop = -1;
            int y = Dpi.S(22);
            Title(I18n.T("pageGeneral"), y);

            // 主题（透明度滑条已随统一自绘外壳移除）
            Panel c1 = Card(y + Dpi.S(28), Dpi.S(104));
            CardLabel(c1, I18n.T("theme"), 22, 20);
            string[] thNames = { I18n.T("themeSystem"), I18n.T("themeDark"), I18n.T("themeLight") };
            string[] thVals = { "auto", "dark", "light" };
            for (int i = 0; i < 3; i++)
            {
                string val = thVals[i];
                Button b = SegButton(c1, thNames[i], AppData.ThemeName == val, 22 + i * 104, 52, 96);
                b.Click += delegate { TrayApp.Current.SetTheme(val); Switch("general"); };
            }

            // 网络模式：外网模式 / 内网模式（内网模式停用天气、外部消息提醒、检查更新）
            int nh = AppData.IntranetMode ? 172 : 132;
            Panel netCard = Card(c1.Top + c1.Height + Dpi.S(18), Dpi.S(nh));
            CardLabel(netCard, I18n.T("netModeTitle"), 22, 16);
            Button netExt = SegButton(netCard, I18n.T("netModeExt"), !AppData.IntranetMode, 22, 46, 110);
            Button netIntra = SegButton(netCard, I18n.T("netModeIntra"), AppData.IntranetMode, 142, 46, 110);
            Action<bool> setNetMode = delegate(bool intra)
            {
                if (AppData.IntranetMode == intra) return;
                AppData.IntranetMode = intra;
                if (TrayApp.Current != null) TrayApp.Current.ApplyNetworkMode();
                else { IslandMsgs.OnModeChanged(); AppData.SaveSettings(); }
                Switch("general");
            };
            netExt.Click += delegate { setNetMode(false); };
            netIntra.Click += delegate { setNetMode(true); };
            Label netHint = new Label();
            netHint.AutoSize = false;
            netHint.UseMnemonic = false;
            netHint.Font = new Font("Microsoft YaHei", 8.5f);
            netHint.TextAlign = ContentAlignment.TopLeft;
            netHint.Location = new Point(Dpi.S(22), Dpi.S(90));
            netHint.Size = new Size(netCard.Width - Dpi.S(44), Dpi.S(AppData.IntranetMode ? 84 : 46));
            if (AppData.IntranetMode)
            {
                netHint.Text = I18n.T("netModeIntraHead") + "\n" + I18n.T("netModeIntraLines");
                netHint.ForeColor = Color.FromArgb(255, 176, 66);
            }
            else
            {
                netHint.Text = I18n.T("netModeExtLine1") + "\n" + I18n.T("netModeExtLine2");
                netHint.ForeColor = Theme.Hint;
            }
            netCard.Controls.Add(netHint);

            // 格格坞等级：佩戴徽章 + 实际使用天数 + 当前花名 + 升级进度
            Panel lvCard = Card(netCard.Top + netCard.Height + Dpi.S(18), Dpi.S(118));
            CardLabel(lvCard, AppData.Lang == "en" ? "GeGeWu level" : "格格坞等级", 22, 16);

            LinkLabel rulesLink = new LinkLabel();
            rulesLink.Text = AppData.Lang == "en" ? "View level rules >" : "查看升级规则 >";
            rulesLink.Font = new Font("Microsoft YaHei", 9f);
            rulesLink.LinkColor = Theme.Accent;
            rulesLink.ActiveLinkColor = Theme.Accent;
            rulesLink.VisitedLinkColor = Theme.Accent;
            rulesLink.AutoSize = true;
            rulesLink.Location = new Point(Dpi.S(148), Dpi.S(16));
            rulesLink.LinkClicked += delegate
            {
                using (LevelRulesForm f = new LevelRulesForm()) f.ShowDialog(this);
            };
            lvCard.Controls.Add(rulesLink);

            PictureBox badge = new PictureBox();
            badge.Size = new Size(Dpi.S(74), Dpi.S(74));
            badge.Location = new Point(Dpi.S(24), Dpi.S(30));
            badge.SizeMode = PictureBoxSizeMode.Zoom;
            badge.BackColor = Color.Transparent;
            badge.Image = Level.Badge(Dpi.S(74));
            lvCard.Controls.Add(badge);

            Label lvName = new Label();
            lvName.Text = "Lv." + (Level.Index() + 1) + " " + Level.Name(Level.Index());
            lvName.ForeColor = Theme.Text;
            lvName.Font = new Font("Microsoft YaHei", 13f, FontStyle.Bold);
            lvName.Location = new Point(Dpi.S(112), Dpi.S(34));
            lvName.AutoSize = true;
            lvCard.Controls.Add(lvName);

            Label lvDays = new Label();
            lvDays.Text = (AppData.Lang == "en" ? "Actual usage " : "实际使用 ") + AppData.LevelDays + (AppData.Lang == "en" ? " days" : " 天");
            int lvBonus0 = 0;
            try { lvBonus0 = Rewards.BonusDays(); } catch { }
            if (lvBonus0 > 0) lvDays.Text += (AppData.Lang == "en" ? " + boost " : " + 加速 ") + lvBonus0 + (AppData.Lang == "en" ? " days" : " 天");
            lvDays.ForeColor = Theme.Hint;
            lvDays.TextAlign = ContentAlignment.MiddleRight;
            lvDays.Location = new Point(lvCard.Width - Dpi.S(190), Dpi.S(37));
            lvDays.Size = new Size(Dpi.S(166), Dpi.S(24));
            lvCard.Controls.Add(lvDays);

            LevelMeter meter = new LevelMeter();
            meter.Value = Level.Progress();
            meter.SetBounds(Dpi.S(112), Dpi.S(70), lvCard.Width - Dpi.S(136), Dpi.S(8));
            lvCard.Controls.Add(meter);

            Label lvNext = new Label();
            int nd = Level.DaysToNext();
            if (nd < 0) lvNext.Text = AppData.Lang == "en" ? "Max tier reached" : "已达最高段位";
            else if (nd == 0) lvNext.Text = (AppData.Lang == "en" ? "Rank up tomorrow: " : "明天即可升到 ") + Level.NextName();
            else lvNext.Text = (AppData.Lang == "en" ? nd + " days to " : "距 ") + Level.NextName() + (AppData.Lang == "en" ? "" : " 还需 " + nd + " 天");
            lvNext.ForeColor = Theme.Hint;
            lvNext.Font = new Font("Microsoft YaHei", 8.5f);
            lvNext.Location = new Point(Dpi.S(112), Dpi.S(84));
            lvNext.Size = new Size(lvCard.Width - Dpi.S(136), Dpi.S(20));
            lvCard.Controls.Add(lvNext);

            new ToolTip().SetToolTip(badge, Level.Tip());
            new ToolTip().SetToolTip(lvName, Level.Tip());

            // 徽章佩戴 / logo 开关 / 用户数据导出与恢复
            bool en0 = AppData.Lang == "en";
            Panel dataCard = Card(lvCard.Top + lvCard.Height + Dpi.S(18), Dpi.S(126));
            CardLabel(dataCard, en0 ? "Badges & user data" : "徽章与用户数据", 22, 16);

            Button pickBadge = Ui.ModernButton(en0 ? "Choose badge" : "选择佩戴徽章", false);
            pickBadge.SetBounds(Dpi.S(22), Dpi.S(44), Dpi.S(160), Dpi.S(32));
            pickBadge.Click += delegate
            {
                using (BadgeForm bf = new BadgeForm()) bf.ShowDialog(this);
                Switch("general");
            };
            dataCard.Controls.Add(pickBadge);

            Button expData = Ui.ModernButton(en0 ? "Export user data" : "导出用户数据", false);
            expData.SetBounds(Dpi.S(192), Dpi.S(44), Dpi.S(150), Dpi.S(32));
            expData.Click += delegate { ExportUserData(); };
            dataCard.Controls.Add(expData);

            Button impData = Ui.ModernButton(en0 ? "Restore / import" : "导入 / 恢复", false);
            impData.SetBounds(Dpi.S(352), Dpi.S(44), Dpi.S(140), Dpi.S(32));
            impData.Click += delegate { ImportUserData(); };
            dataCard.Controls.Add(impData);

            CheckBox logoBadge = new CheckBox();
            logoBadge.Text = en0 ? "Use the worn badge as app logo (dialogs / panels / tray)"
                                 : "用佩戴的徽章作软件 logo（弹窗 / 面板 / 托盘）";
            logoBadge.ForeColor = Theme.Text;
            logoBadge.BackColor = Color.Transparent;
            logoBadge.AutoSize = true;
            logoBadge.Checked = AppData.LogoBadge;
            logoBadge.Location = new Point(Dpi.S(22), Dpi.S(90));
            logoBadge.CheckedChanged += delegate
            {
                AppData.LogoBadge = logoBadge.Checked;
                Save();
                try { if (TrayApp.Current != null) TrayApp.Current.ApplyLogo(); } catch { }
            };
            dataCard.Controls.Add(logoBadge);

            // 语言
            Panel c2 = Card(dataCard.Top + dataCard.Height + Dpi.S(18), Dpi.S(98));
            CardLabel(c2, I18n.T("langMenu"), 22, 20);
            Button zh = SegButton(c2, "简体中文", AppData.Lang == "zh", 22, 52, 120);
            Button en = SegButton(c2, "English", AppData.Lang == "en", 152, 52, 120);
            zh.Click += delegate { TrayApp.Current.SetLang("zh"); Switch("general"); };
            en.Click += delegate { TrayApp.Current.SetLang("en"); Switch("general"); };

            // 选项：开机自启 / 桌面快捷方式 / 壁纸挂件（挂件关闭时收起复位与速度项）
            bool wallOn = AppData.ShowWallWidget;
            Panel c3 = Card(c2.Top + c2.Height + Dpi.S(18), Dpi.S(wallOn ? 250 : 104));
            CheckBox auto = new CheckBox();
            auto.Text = I18n.T("autoStart");
            auto.ForeColor = Theme.Text;
            auto.AutoSize = true;
            auto.Checked = TrayApp.IsAutoStart();
            auto.Location = new Point(Dpi.S(22), Dpi.S(22));
            auto.CheckedChanged += delegate { TrayApp.SetAutoStart(auto.Checked); };
            c3.Controls.Add(auto);

            CheckBox desk = new CheckBox();
            desk.Text = I18n.T("desktopShortcut");
            desk.ForeColor = Theme.Text;
            desk.AutoSize = true;
            desk.Checked = TrayApp.IsDesktopShortcut();
            desk.Location = new Point(Dpi.S(22), Dpi.S(58));
            desk.CheckedChanged += delegate
            {
                AppData.DesktopShortcut = desk.Checked;
                TrayApp.SetDesktopShortcut(desk.Checked);
                Save();
            };
            c3.Controls.Add(desk);

            CheckBox wchk = new CheckBox();
            wchk.Text = I18n.T("wallWidget");
            wchk.ForeColor = Theme.Text;
            wchk.AutoSize = true;
            wchk.Checked = AppData.ShowWallWidget;
            wchk.Location = new Point(Dpi.S(22), Dpi.S(94));
            wchk.CheckedChanged += delegate
            {
                if (TrayApp.Current != null) TrayApp.Current.SetWallWidget(wchk.Checked);
                else { AppData.ShowWallWidget = wchk.Checked; Save(); }
                // 同页重建：开启后立即露出挂件图标 / 复位项，关闭后立即收起；延迟到消息循环避免事件内销毁控件
                try
                {
                    if (IsHandleCreated) BeginInvoke(new MethodInvoker(delegate { if (!IsDisposed) Switch("general"); }));
                    else Switch("general");
                }
                catch { try { Switch("general"); } catch { } }
            };
            c3.Controls.Add(wchk);

            if (wallOn)
            {
                Button wallReset = Ui.ModernButton(I18n.T("wallWidgetReset"), false);
                wallReset.SetBounds(Dpi.S(22), Dpi.S(124), Dpi.S(132), Dpi.S(28));
                wallReset.Click += delegate { if (TrayApp.Current != null) TrayApp.Current.ResetWallWidgetPos(); };
                c3.Controls.Add(wallReset);

                // 复位速度（10..100 ms）：标签在滑条上方，数值在标签行最右
                Label snapName = new Label();
                snapName.Text = I18n.T("snapSpeed");
                snapName.ForeColor = Theme.Text;
                snapName.AutoSize = false;
                snapName.Location = new Point(Dpi.S(22), Dpi.S(174));
                snapName.Size = new Size(Dpi.S(120), Dpi.S(24));
                snapName.TextAlign = ContentAlignment.MiddleLeft;
                c3.Controls.Add(snapName);

                Label snapLab = new Label();
                snapLab.Text = I18n.F("snapSpeedLabel", AppData.SnapMs);
                snapLab.ForeColor = Theme.Hint;
                snapLab.Font = new Font("Microsoft YaHei", 9f);
                snapLab.Location = new Point(c3.Width - Dpi.S(132), Dpi.S(172));
                snapLab.Size = new Size(Dpi.S(120), Dpi.S(26));
                snapLab.TextAlign = ContentAlignment.MiddleRight;
                c3.Controls.Add(snapLab);
                ThinTrackSlider snap = new ThinTrackSlider();
                snap.AutoSize = false;
                snap.Minimum = 10; snap.Maximum = 100; snap.TickFrequency = 10;
                snap.SmallChange = 10; snap.LargeChange = 10; snap.Value = AppData.SnapMs;
                snap.SetBounds(Dpi.S(18), Dpi.S(202), c3.Width - Dpi.S(36), Dpi.S(32));
                snap.ValueChanged += delegate
                {
                    int v = (int)Math.Round(snap.Value / 10.0) * 10;
                    v = Math.Max(10, Math.Min(100, v));
                    if (snap.Value != v) snap.Value = v;
                    AppData.SnapMs = v;
                    snapLab.Text = I18n.F("snapSpeedLabel", v);
                    Save();
                };
                c3.Controls.Add(snap);
            }

            // 活动 / 喝水提醒：从壁纸挂件右键迁到设置页，关闭挂件不影响提醒
            Panel cRem = Card(c3.Top + c3.Height + Dpi.S(18), Dpi.S(116));
            CardLabel(cRem, I18n.T("remindSection"), 22, 16);

            CheckBox actOn = new CheckBox();
            actOn.Text = I18n.T("remindActivity");
            actOn.ForeColor = Theme.Text;
            actOn.BackColor = Color.Transparent;
            actOn.AutoSize = true;
            actOn.Location = new Point(Dpi.S(22), Dpi.S(46));
            actOn.Checked = AppData.RemindActivity;
            actOn.CheckedChanged += delegate { ReminderEngine.SetEnabled(true, actOn.Checked); };
            cRem.Controls.Add(actOn);

            Label actLab = new Label();
            actLab.Text = I18n.T("remindInterval");
            actLab.ForeColor = Theme.Hint;
            actLab.Font = new Font("Microsoft YaHei", 8.5f);
            actLab.Location = new Point(Dpi.S(150), Dpi.S(50));
            actLab.Size = new Size(Dpi.S(110), Dpi.S(20));
            cRem.Controls.Add(actLab);

            NumericUpDown actMin = new NumericUpDown();
            actMin.Minimum = 1; actMin.Maximum = 480;
            actMin.Value = Math.Max(1, Math.Min(480, AppData.RemindActivityMin));
            actMin.SetBounds(Dpi.S(264), Dpi.S(44), Dpi.S(64), Dpi.S(26));
            actMin.BackColor = Theme.FieldBg; actMin.ForeColor = Theme.Text;
            actMin.ValueChanged += delegate { ReminderEngine.SetMin(true, (int)actMin.Value); };
            cRem.Controls.Add(actMin);

            CheckBox watOn = new CheckBox();
            watOn.Text = I18n.T("remindWater");
            watOn.ForeColor = Theme.Text;
            watOn.BackColor = Color.Transparent;
            watOn.AutoSize = true;
            watOn.Location = new Point(Dpi.S(22), Dpi.S(82));
            watOn.Checked = AppData.RemindWater;
            watOn.CheckedChanged += delegate { ReminderEngine.SetEnabled(false, watOn.Checked); };
            cRem.Controls.Add(watOn);

            Label watLab = new Label();
            watLab.Text = I18n.T("remindInterval");
            watLab.ForeColor = Theme.Hint;
            watLab.Font = new Font("Microsoft YaHei", 8.5f);
            watLab.Location = new Point(Dpi.S(150), Dpi.S(86));
            watLab.Size = new Size(Dpi.S(110), Dpi.S(20));
            cRem.Controls.Add(watLab);

            NumericUpDown watMin = new NumericUpDown();
            watMin.Minimum = 1; watMin.Maximum = 480;
            watMin.Value = Math.Max(1, Math.Min(480, AppData.RemindWaterMin));
            watMin.SetBounds(Dpi.S(264), Dpi.S(80), Dpi.S(64), Dpi.S(26));
            watMin.BackColor = Theme.FieldBg; watMin.ForeColor = Theme.Text;
            watMin.ValueChanged += delegate { ReminderEngine.SetMin(false, (int)watMin.Value); };
            cRem.Controls.Add(watMin);

            // 游戏 / 全屏免打扰：全屏游戏时隐藏灵动岛与挂件，并暂停气泡、提示音和待办提醒
            Panel dndCard = Card(cRem.Top + cRem.Height + Dpi.S(18), Dpi.S(96));
            CheckBox gameDndCb = new CheckBox();
            gameDndCb.Name = "gameDndCheck";
            gameDndCb.Text = I18n.T("gameDnd");
            gameDndCb.ForeColor = Theme.Text;
            gameDndCb.BackColor = Color.Transparent;
            gameDndCb.AutoSize = true;
            gameDndCb.Checked = AppData.GameDnd;
            gameDndCb.Location = new Point(Dpi.S(22), Dpi.S(16));
            gameDndCb.CheckedChanged += delegate
            {
                AppData.GameDnd = gameDndCb.Checked;
                Save();
            };
            dndCard.Controls.Add(gameDndCb);
            Label gameDndHint = new Label();
            gameDndHint.Name = "gameDndHint";
            gameDndHint.Text = I18n.T("gameDndHint");
            gameDndHint.ForeColor = Theme.Hint;
            gameDndHint.Font = new Font("Microsoft YaHei", 8.5f, FontStyle.Regular);
            gameDndHint.AutoSize = false;
            gameDndHint.Location = new Point(Dpi.S(22), Dpi.S(44));
            gameDndHint.Size = new Size(dndCard.Width - Dpi.S(44), Dpi.S(40));
            dndCard.Controls.Add(gameDndHint);

            // 挂件图标：默认等级徽章 + 二十四节气（5 列 × 5 行）；仅在开启壁纸挂件后显示
            int advTop = dndCard.Top + dndCard.Height + Dpi.S(18);
            if (wallOn)
            {
                Panel c4 = Card(advTop, Dpi.S(660));
                widgetSkinTop = c4.Top;
                CardLabel(c4, I18n.T("widgetIcon"), 22, 20);
                // 图标风格切换：国风 / 卡通 / 国漫 / 影视 / 游戏（植物水果位图，不再单列“植物”）
                string[] styleKeys = { "guofeng", "cartoon", "guoman", "film", "game" };
                string[] styleLabels = { I18n.T("styleGuofeng"), I18n.T("styleCartoon"), I18n.T("styleGuoman"), I18n.T("styleFilm"), I18n.T("styleGame") };
                List<Button> styleBtns = new List<Button>();
                for (int i = 0; i < styleKeys.Length; i++)
                {
                    string key = styleKeys[i];
                    Button b = SegButton(c4, styleLabels[i], AppData.WidgetStyle == key, 22 + i * 84, 52, 78);
                    string k = key;
                    b.Click += delegate
                    {
                        AppData.WidgetStyle = k;
                        Save();
                        if (TrayApp.Current != null) TrayApp.Current.RefreshWidgetIcon();
                        for (int j = 0; j < styleKeys.Length; j++)
                        {
                            bool on = styleKeys[j] == k;
                            styleBtns[j].BackColor = on ? Theme.Accent : Theme.FieldBg;
                            styleBtns[j].ForeColor = on ? Color.White : Theme.Text;
                        }
                        RefreshItems(c4);
                    };
                    styleBtns.Add(b);
                }
                int cols = 5, tw = Dpi.S(88), th = Dpi.S(88), tg = Dpi.S(10);
                BuildWidgetItem(c4, Dpi.S(22), Dpi.S(96), "", I18n.T("widgetDefault"));
                for (int i = 0; i < Skin.TermKeys.Length; i++)
                {
                    int col = (i + 1) % cols, row = (i + 1) / cols;
                    BuildWidgetItem(c4, Dpi.S(22) + col * (tw + tg), Dpi.S(96) + row * (th + Dpi.S(18)), Skin.TermKeys[i], Skin.TermName(i));
                }
                advTop = c4.Top + c4.Height + Dpi.S(18);
            }

            // 已移除「弹窗背景图」（新外壳弹窗统一纯色，不再使用旧背景图资源）
            // 增强配置（时钟/天气/快捷键/更新源）低频专业，收进「高级 ▸」
            int enhTop = AdvSection(advTop, "general.adv",
                en0 ? "Advanced settings" : "高级设置",
                en0 ? "clock · weather · hotkeys · update source"
                    : "时钟 · 天气 · 快捷键 · 更新源");
            if (AdvOn("general.adv")) BuildEnhance(enhTop);
        }

        // ---- 借鉴轻语桌面的增强配置（外观细节 / 组件 / 自愈 / 快捷键 / 规则 / 更新源）----
        void BuildEnhance(int top)
        {
            Panel c = Card(top, Dpi.S(360));
            CardLabel(c, I18n.T("appearanceEx"), 22, 16);

            int cy = 46;
            // 时间/农历组件
            CheckBox cbClock = EnhCheck(c, I18n.T("showClock"), AppData.ShowClock, 22, cy);
            cbClock.CheckedChanged += delegate { AppData.ShowClock = cbClock.Checked; Save(); TrayApp.Current.RefreshWidgetIcon(); };
            cy += 30;
            // 天气组件
            CheckBox cbWeather = EnhCheck(c, I18n.T("showWeather"), AppData.ShowWeather, 22, cy);
            cbWeather.CheckedChanged += delegate { AppData.ShowWeather = cbWeather.Checked; Save(); TrayApp.Current.RefreshWidgetIcon(); };
            cy += 30;
            // 快捷键
            CardLabel(c, I18n.T("hotkeyCustom"), 22, cy);
            TextBox hkNew = EnhText(c, AppData.HotkeyNew, 22, cy + 24, Dpi.S(180));
            TextBox hkSearch = EnhText(c, AppData.HotkeySearch, 220, cy + 24, Dpi.S(180));
            hkNew.Leave += delegate { AppData.HotkeyNew = hkNew.Text.Trim(); Save(); };
            hkSearch.Leave += delegate { AppData.HotkeySearch = hkSearch.Text.Trim(); Save(); if (TrayApp.Current != null) TrayApp.Current.BuildTray(); };
            Label hkTip = new Label(); hkTip.Text = I18n.T("hotkeyTip") + "  " + I18n.T("hotkeyNew") + " / " + I18n.T("hotkeySearch");
            hkTip.ForeColor = Theme.Hint; hkTip.Location = new Point(Dpi.S(22), Dpi.S(cy + 54)); hkTip.Size = new Size(c.Width - Dpi.S(44), Dpi.S(24));
            c.Controls.Add(hkTip); cy += 80;

            // 更新源
            CardLabel(c, I18n.T("updateSource"), 22, cy);
            TextBox urlBox = EnhText(c, AppData.UpdateUrl, 22, cy + 24, c.Width - Dpi.S(44));
            urlBox.Leave += delegate { AppData.UpdateUrl = urlBox.Text.Trim(); Save(); };
            cy += 58;

        }

        CheckBox EnhCheck(Panel p, string text, bool on, int x, int y)
        {
            CheckBox cb = new CheckBox();
            cb.Text = text; cb.Checked = on; cb.ForeColor = Theme.Text;
            cb.FlatStyle = FlatStyle.Flat; cb.Cursor = Cursors.Hand;
            cb.SetBounds(Dpi.S(x), Dpi.S(y), p.Width - Dpi.S(40), Dpi.S(26));
            p.Controls.Add(cb); return cb;
        }

        TextBox EnhText(Panel p, string text, int x, int y, int w)
        {
            TextBox tb = new TextBox();
            tb.Text = text; tb.ForeColor = Theme.Text; tb.BackColor = Theme.FieldBg;
            tb.BorderStyle = BorderStyle.FixedSingle;
            tb.SetBounds(Dpi.S(x), Dpi.S(y), w, Dpi.S(26));
            p.Controls.Add(tb); return tb;
        }

        // 立即重绘同一组选择项：描边选中态要跟着最新点击走，不能只刷父面板
        static void RefreshItems(Panel parent)
        {
            if (parent == null) return;
            foreach (Control c in parent.Controls) c.Invalidate();
        }

        void BuildWidgetItem(Panel parent, int x, int y, string key, string label)
        {
            Panel p = new Panel();
            p.Size = new Size(Dpi.S(88), Dpi.S(104));
            p.Location = new Point(x, y);
            p.Cursor = Cursors.Hand;
            p.Paint += delegate(object s, PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                bool sel = key == "" ? string.IsNullOrEmpty(AppData.WidgetIcon) : AppData.WidgetIcon == key;
                int isz = Dpi.S(70);
                Rectangle r = new Rectangle(0, 0, Dpi.S(88), Dpi.S(88));
                Bitmap img = Skin.WidgetBitmap(key, isz);
                g.DrawImage(img, (r.Width - isz) / 2, (r.Height - isz) / 2, isz, isz);
                using (Pen pn = new Pen(sel ? Theme.Accent : Theme.Border, sel ? 2 : 1))
                    g.DrawEllipse(pn, (r.Width - isz) / 2 - 1, (r.Height - isz) / 2 - 1, isz + 2, isz + 2);
                using (Font f = new Font("Microsoft YaHei", 8.5f))
                    g.DrawString(label, f, new SolidBrush(Theme.Text), new Rectangle(0, r.Bottom + Dpi.S(2), r.Width, Dpi.S(16)), CenterFormat());
            };
            string k = key;
            p.Click += delegate { AppData.WidgetIcon = k; Save(); if (TrayApp.Current != null) TrayApp.Current.RefreshWidgetIcon(); RefreshItems(parent); };
            parent.Controls.Add(p);
        }

        // ---------------- 外观与皮肤 ----------------
        // 外观页（瘦身后）：灵动岛（配色/位置/缩放/图钉/消息来源） + 消息与组件来源
        // 已移除：消息角标样式（统一消息入口后不再使用）、组件外观整卡（日历皮肤/背景图/液态玻璃底）
        // 透明度滑条、重复喝水开关、新建群自动邀请等不再使用的配置入口也已清理
        void BuildAppearance()
        {
            bool en = AppData.Lang == "en";
            int y = Dpi.S(20);
            Title(I18n.T("pageAppearance"), y);

            // ---- 卡片 1：灵动岛 ----
            int c1h = Dpi.S(536);
            Panel c1 = Card(y + Dpi.S(28), c1h);
            CardLabel(c1, I18n.T("islandIslandCard"), 22, 16);

            // 胶囊配色 8 套（4 列 × 2 行，直接画成该配色的迷你胶囊 + 名称）
            CardLabel(c1, I18n.T("islandPaletteTitle"), 22, 52);
            for (int i = 0; i < IslandPalette.Keys.Length; i++)
            {
                string key = IslandPalette.Keys[i];
                int col = i % 4, row = i / 4;
                CapsuleSwatch sw = new CapsuleSwatch(key, IslandPalette.Name(key), AppData.IslandPalette == key);
                sw.Location = new Point(Dpi.S(17 + col * 130), Dpi.S(74 + row * 62));
                sw.Size = new Size(Dpi.S(130), Dpi.S(60));
                sw.Click += delegate { IslandPalette.Apply(key); Switch("appearance"); };
                c1.Controls.Add(sw);
            }

            // 停靠位置 4 选
            CardLabel(c1, I18n.T("islandAnchorTitle"), 22, 216);
            string[] aks = { "tc", "tl", "tr", "bc" };
            for (int i = 0; i < aks.Length; i++)
            {
                string ak = aks[i];
                Button b = SegButton(c1, I18n.T("islandAnchor_" + ak), AppData.IslandAnchor == ak, 22 + i * 126, 242, 120);
                b.Click += delegate
                {
                    AppData.IslandAnchor = ak; AppData.SaveSettings(); Island.Relayout(); Switch("appearance");
                };
            }

            // 大小 3 档 + 图钉
            CardLabel(c1, I18n.T("islandScaleTitle"), 22, 292);
            int[] scs = { 80, 100, 140 };
            for (int i = 0; i < scs.Length; i++)
            {
                int v = scs[i];
                Button b = SegButton(c1, v + "%", AppData.IslandScale == v, 22 + i * 96, 318, 90);
                b.Click += delegate { AppData.IslandScale = v; AppData.SaveSettings(); Island.Relayout(); Switch("appearance"); };
            }
            CheckBox pinCb = new CheckBox();
            pinCb.Text = I18n.T("islandPinTitle");
            pinCb.ForeColor = Theme.Text; pinCb.BackColor = Color.Transparent; pinCb.AutoSize = true;
            pinCb.Checked = AppData.IslandPinned;
            pinCb.Location = new Point(Dpi.S(330), Dpi.S(326));
            pinCb.CheckedChanged += delegate
            {
                AppData.IslandPinned = pinCb.Checked;
                AppData.SaveSettings();
                if (Island.Form != null) Island.Form.SyncPin(AppData.IslandPinned);
            };
            c1.Controls.Add(pinCb);

            // 消息来源 7 项（顺序即优先级：待办 › 微信 › 钉钉 › 飞书 › QQ › 企业微信 › 格格传书）
            CardLabel(c1, I18n.T("islandMsgSourcesTitle"), 22, 368);
            Label srcHint = new Label();
            srcHint.Text = AppData.IntranetMode
                ? I18n.T("islandSrcHintIntra")
                : (en ? "Priority follows this order; unified unread count is shown in the message entry"
                      : "按此顺序聚合到统一消息入口；最新消息来源图标闪烁，读完自动减少或消失");
            srcHint.ForeColor = Theme.Hint;
            srcHint.Font = new Font("Microsoft YaHei", 8f);
            srcHint.AutoSize = true;
            srcHint.Location = new Point(Dpi.S(130), Dpi.S(371));
            c1.Controls.Add(srcHint);
            for (int i = 0; i < IslandMsgs.Order.Length; i++)
            {
                string mk = IslandMsgs.Order[i];
                bool blocked = IslandMsgs.BlockedByIntranet(mk);
                CheckBox cb = new CheckBox();
                cb.Text = I18n.T("islandSrc_" + mk);
                cb.ForeColor = blocked ? Theme.Hint : Theme.Text;
                cb.BackColor = Color.Transparent; cb.AutoSize = true;
                cb.Checked = !blocked && IslandMsgs.Configured(mk);
                cb.Enabled = !blocked;
                cb.Location = new Point(Dpi.S(i % 2 == 0 ? 22 : 280), Dpi.S(398 + (i / 2) * 30));
                cb.CheckedChanged += delegate
                {
                    if (IslandMsgs.BlockedByIntranet(mk)) return;
                    if (IslandMsgs.Configured(mk) != cb.Checked) IslandMsgs.Toggle(mk);
                };
                c1.Controls.Add(cb);
            }
            // 消息角标样式已随统一消息入口移除（IslandBadgeMode 配置键仅做向后兼容，不再有 UI）

            // ---- 卡片 2：消息与组件来源（原宝盒页并入：组件/模块开关）----
            int top2 = c1.Top + c1.Height + Dpi.S(18);
            Panel c2 = Card(top2, Dpi.S(150));
            CardLabel(c2, I18n.T("islandMenuMsgTitle"), 22, 16);

            CheckBox evt = new CheckBox();
            evt.Text = I18n.T("eventEnabled");
            evt.ForeColor = Theme.Text; evt.BackColor = Color.Transparent; evt.AutoSize = true;
            evt.Checked = AppData.EventsEnabled;
            evt.Location = new Point(Dpi.S(22), Dpi.S(52));
            evt.CheckedChanged += delegate
            {
                AppData.EventsEnabled = evt.Checked;
                Save();
                if (TrayApp.Current != null) TrayApp.Current.RefreshEventEntry();
                if (Island.Form != null) Island.Form.RefreshMsgs();
            };
            c2.Controls.Add(evt);

            CheckBox mus = new CheckBox();
            mus.Text = I18n.T("musicEnabled");
            mus.ForeColor = Theme.Text; mus.BackColor = Color.Transparent; mus.AutoSize = true;
            mus.Checked = AppData.MusicEnabled;
            mus.Location = new Point(Dpi.S(280), Dpi.S(52));
            mus.CheckedChanged += delegate
            {
                AppData.MusicEnabled = mus.Checked;
                Save();
                if (TrayApp.Current != null) TrayApp.Current.RefreshMusicEntry();
            };
            c2.Controls.Add(mus);

            CheckBox wx = new CheckBox();
            wx.Text = I18n.T("weatherEnabled");
            wx.ForeColor = AppData.IntranetMode ? Theme.Hint : Theme.Text;
            wx.BackColor = Color.Transparent; wx.AutoSize = true;
            wx.Checked = !AppData.IntranetMode && AppData.WeatherEnabled;
            wx.Enabled = !AppData.IntranetMode;
            wx.Location = new Point(Dpi.S(22), Dpi.S(84));
            wx.CheckedChanged += delegate
            {
                if (AppData.IntranetMode) return;
                AppData.WeatherEnabled = wx.Checked;
                Save();
                if (TrayApp.Current != null) TrayApp.Current.RefreshWeatherEntry();
                ChuanShu.RefreshWidgets();
                if (Island.Form != null) Island.Form.RefreshMsgs();
            };
            c2.Controls.Add(wx);

            CheckBox boxCb = new CheckBox();
            boxCb.Text = I18n.T("pageBox");
            boxCb.ForeColor = Theme.Text; boxCb.BackColor = Color.Transparent; boxCb.AutoSize = true;
            boxCb.Checked = AppData.BoxEnabled;
            boxCb.Location = new Point(Dpi.S(280), Dpi.S(84));
            boxCb.CheckedChanged += delegate
            {
                AppData.BoxEnabled = boxCb.Checked;
                AppData.SaveSettings();
                if (TrayApp.Current != null) TrayApp.Current.BuildTray();
            };
            c2.Controls.Add(boxCb);

            // 喝水提醒只保留通用页「提醒」卡片中的一份；外观页重复开关已移除
            CheckBox csCb = new CheckBox();
            csCb.Text = I18n.T("islandSrc_chuanshu");
            csCb.ForeColor = Theme.Text; csCb.BackColor = Color.Transparent; csCb.AutoSize = true;
            csCb.Checked = AppData.CsEnabled;
            csCb.Location = new Point(Dpi.S(22), Dpi.S(116));
            csCb.CheckedChanged += delegate
            {
                AppData.CsEnabled = csCb.Checked;
                AppData.SaveSettings();
                if (TrayApp.Current != null) TrayApp.Current.BuildTray();
            };
            c2.Controls.Add(csCb);

            // 「组件外观」整卡（日历皮肤 / 自定义背景 / 液态玻璃底）已移除；对应配置键保留兼容
        }


        bool SkinSelected(string key)
        {
            return key == "" ? AppData.Skin == "none"
                 : key == "custom" ? AppData.Skin == "custom"
                 : AppData.Skin == "image" && AppData.SkinKey == key;
        }

        void BuildSkinItem(Panel parent, int x, int y, string key, string label)
        {
            Panel p = new Panel();
            p.Size = new Size(Dpi.S(80), Dpi.S(106));
            p.Location = new Point(x, y);
            p.Cursor = Cursors.Hand;
            p.Paint += delegate(object s, PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                bool sel = SkinSelected(key);
                Rectangle r = new Rectangle(0, 0, Dpi.S(80), Dpi.S(80));
                if (key == "")
                {
                    using (SolidBrush br = new SolidBrush(Theme.RowBg)) g.FillRectangle(br, r);
                }
                else if (key == "custom")
                {
                    Bitmap img = Skin.CustomImage();
                    if (img != null) g.DrawImage(img, r);
                    else
                    {
                        using (SolidBrush br = new SolidBrush(Theme.FieldBg)) g.FillRectangle(br, r);
                        g.DrawString("图", new Font("Microsoft YaHei", 12f), new SolidBrush(Theme.Hint), r, CenterFormat());
                    }
                }
                else
                {
                    Bitmap img = Skin.BuiltinScenePreview(key);
                    if (img != null)
                    {
                        float sc = Math.Max((float)r.Width / img.Width, (float)r.Height / img.Height);
                        int w = (int)(img.Width * sc), h = (int)(img.Height * sc);
                        g.DrawImage(img, r.X + (r.Width - w) / 2, r.Y + (r.Height - h) / 2, w, h);
                    }
                    else using (SolidBrush br = new SolidBrush(Theme.FieldBg)) g.FillRectangle(br, r);
                }
                using (Pen pn = new Pen(sel ? Theme.Accent : Theme.Border, sel ? 2 : 1))
                    g.DrawRectangle(pn, r.X, r.Y, r.Width - 1, r.Height - 1);
                using (Font f = new Font("Microsoft YaHei", 8.5f))
                    g.DrawString(label, f, new SolidBrush(Theme.Text), new Rectangle(0, r.Bottom + Dpi.S(4), r.Width, Dpi.S(18)), CenterFormat());
            };
            string k = key;
            p.Click += delegate
            {
                if (k == "") AppData.Skin = "none";
                else if (k == "custom") AppData.Skin = "custom";
                else { AppData.Skin = "image"; AppData.SkinKey = k; if (Skin.IsZodiac(k)) AppData.Animal = k; }
                Save();
                if (k == "custom") Switch("appearance"); else RefreshItems(parent);
            };
            parent.Controls.Add(p);
        }

        // ---------------- 格格传书（新版资料 / 可视化外观） ----------------
        // IPv4 校验/规范化：必须四段、每段 0-255；allowEmpty=true 时空串返回空
        static string NormIp(string text, bool allowEmpty)
        {
            string s = (text ?? "").Trim();
            if (s.Length == 0) return allowEmpty ? "" : null;
            string[] p = s.Split('.');
            if (p.Length != 4) return null;
            string[] np = new string[4];
            for (int i = 0; i < 4; i++)
            {
                string seg = p[i].Trim();
                int v;
                if (seg.Length == 0 || seg.Length > 3 || !int.TryParse(seg, out v) || v < 0 || v > 255) return null;
                np[i] = v.ToString();
            }
            return string.Join(".", np);
        }

        // 网段限制校验：192.168.1.* / 10.0.*.*，多个用分号或逗号分隔
        static string NormSubnet(string text)
        {
            string s = (text ?? "").Trim();
            if (s.Length == 0) return "";
            string[] parts = s.Split(new char[] { ';', ',', '，', '；', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries);
            List<string> result = new List<string>();
            foreach (string part in parts)
            {
                string[] p = part.Trim().Split('.');
                if (p.Length != 4) return null;
                string[] np = new string[4];
                for (int i = 0; i < 4; i++)
                {
                    string seg = p[i].Trim();
                    if (seg == "*") { np[i] = "*"; continue; }
                    int v;
                    if (seg.Length == 0 || seg.Length > 3 || !int.TryParse(seg, out v) || v < 0 || v > 255) return null;
                    np[i] = v.ToString();
                }
                result.Add(string.Join(".", np));
            }
            return string.Join(";", result.ToArray());
        }

        // ---------------- 格格极磁（借鉴开源功能思路、独立实现）----------------
        void BuildDownload()
        {
            Title(I18n.T("pageDownload"), Dpi.S(22));
            int y = Dpi.S(50);

            Panel cOn = Card(y, Dpi.S(76));
            CheckBox dmOn = new CheckBox();
            dmOn.Text = I18n.T("dmEnable");
            dmOn.ForeColor = Theme.Text;
            dmOn.Font = new Font("Microsoft YaHei", 10f, FontStyle.Bold);
            dmOn.AutoSize = true;
            dmOn.Checked = AppData.DmEnabled;
            dmOn.Location = new Point(Dpi.S(22), Dpi.S(22));
            dmOn.CheckedChanged += delegate
            {
                AppData.DmEnabled = dmOn.Checked;
                DmEngine.SetEnabled(dmOn.Checked);
                if (!dmOn.Checked) DmForm.CloseAll();
                Save();
                if (TrayApp.Current != null) TrayApp.Current.RefreshDmEntry();
            };
            cOn.Controls.Add(dmOn);
            Button openDm = Ui.ModernButton(I18n.T("dmOpenPanelBtn"), false);
            openDm.SetBounds(cOn.Width - Dpi.S(118), Dpi.S(20), Dpi.S(96), Dpi.S(32));
            openDm.Click += delegate { DmForm.Open(); };
            cOn.Controls.Add(openDm);
            y += Dpi.S(76 + 24 + 8);

            // 基础卡片：下载目录 + 默认并发（直显）
            Panel cSet = Card(y, Dpi.S(150));
            Action applyAll = null;   // 即时生效：所有控件改动后调用（下方赋值）
            CardLabel(cSet, I18n.T("dmSaveDir"), 22, 16);
            TextBox dir = DmTextBox(cSet, Dpi.S(22), Dpi.S(40), cSet.Width - Dpi.S(150), DmData.SaveDir);
            dir.ReadOnly = true;
            Button browse = Ui.ModernButton(I18n.T("changeBtn"), false);
            browse.SetBounds(cSet.Width - Dpi.S(120), Dpi.S(38), Dpi.S(96), Dpi.S(32));
            browse.Click += delegate
            {
                using (FolderBrowserDialog d = new FolderBrowserDialog())
                {
                    d.SelectedPath = dir.Text;
                    if (d.ShowDialog(this) == DialogResult.OK) { dir.Text = d.SelectedPath; if (applyAll != null) applyAll(); }
                }
            };
            cSet.Controls.Add(browse);
            CardLabel(cSet, I18n.T("dmMaxTasks"), 22, 84);
            ComboBox maxT = DmCombo(cSet, Dpi.S(22), Dpi.S(108), 1, 8, DmData.MaxTasks);
            maxT.SelectedIndexChanged += delegate { applyAll(); };
            y += Dpi.S(150 + 24 + 8);

            // 高级：连接数 / 限速 / 定时 / UPnP / BT 端口（低频专业，收进「高级 ▸」）
            bool dlAdv = AdvOn("download.adv");
            int advTop = AdvSection(y, "download.adv",
                AppData.Lang == "en" ? "Advanced" : "高级设置",
                AppData.Lang == "en" ? "connections · speed limit · schedule · UPnP · BT port"
                   : "连接数 · 限速 · 定时下载 · UPnP · BT 端口");
            Panel cAdv = new Panel();
            cAdv.BackColor = Theme.FieldBg;
            cAdv.SetBounds(Dpi.S(24), advTop, body.Width - Dpi.S(48), Dpi.S(300));
            cAdv.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen p = new Pen(Theme.Border, 1)) e.Graphics.DrawRectangle(p, 0, 0, cAdv.Width - 1, cAdv.Height - 1);
            };
            CardLabel(cAdv, I18n.T("dmConn"), 22, 16);
            ComboBox conn = DmCombo(cAdv, Dpi.S(22), Dpi.S(40), 1, 16, DmData.Connections);
            CardLabel(cAdv, I18n.T("dmLimit"), 190, 16);
            TextBox limit = DmTextBox(cAdv, Dpi.S(190), Dpi.S(40), Dpi.S(120), DmData.LimitKBs.ToString());

            CheckBox sched = new CheckBox();
            sched.Text = I18n.T("dmScheduleChk");
            sched.ForeColor = Theme.Text; sched.AutoSize = true;
            sched.Font = new Font("Microsoft YaHei", 9.5f);
            sched.Checked = DmData.ScheduleOn;
            sched.Location = new Point(Dpi.S(22), Dpi.S(84));
            cAdv.Controls.Add(sched);
            TextBox st = DmTextBox(cAdv, Dpi.S(22), Dpi.S(116), Dpi.S(70), DmData.SchedStart);
            Label dash = new Label(); dash.Text = "—"; dash.ForeColor = Theme.Hint;
            dash.SetBounds(Dpi.S(96), Dpi.S(118), Dpi.S(24), Dpi.S(24)); cAdv.Controls.Add(dash);
            TextBox enBox = DmTextBox(cAdv, Dpi.S(116), Dpi.S(116), Dpi.S(70), DmData.SchedEnd);
            Label tmHint = new Label(); tmHint.Text = I18n.T("dmTimeHint");
            tmHint.ForeColor = Theme.Hint; tmHint.Font = new Font("Microsoft YaHei", 8.5f);
            tmHint.SetBounds(Dpi.S(196), Dpi.S(120), Dpi.S(180), Dpi.S(20)); cAdv.Controls.Add(tmHint);

            CheckBox upnp = new CheckBox();
            upnp.Text = I18n.T("dmUpnpChk");
            upnp.ForeColor = Theme.Text; upnp.AutoSize = true;
            upnp.Font = new Font("Microsoft YaHei", 9.5f);
            upnp.Checked = DmData.UpnpOn;
            upnp.Location = new Point(Dpi.S(22), Dpi.S(152));
            cAdv.Controls.Add(upnp);
            CardLabel(cAdv, I18n.T("dmBtPort"), 22, 188);
            TextBox btPort = DmTextBox(cAdv, Dpi.S(22), Dpi.S(212), Dpi.S(120), DmData.BtPort.ToString());
            if (dlAdv) body.Controls.Add(cAdv);

            // 去掉「应用设置」按钮，改为任一控件改动即时保存生效
            applyAll = delegate
            {
                int c = conn.SelectedIndex + 1; if (c < 1) c = DmData.Connections;
                int mt = maxT.SelectedIndex + 1; if (mt < 1) mt = DmData.MaxTasks;
                int lb; if (!int.TryParse(limit.Text.Trim(), out lb) || lb < 0) lb = 0;
                DmData.SaveDir = dir.Text.Trim();
                DmData.Connections = c;
                DmData.MaxTasks = mt;
                DmData.LimitKBs = Math.Min(102400, lb);
                DmData.ScheduleOn = sched.Checked;
                DmData.SchedStart = st.Text.Trim();
                DmData.SchedEnd = enBox.Text.Trim();
                int bp; if (!int.TryParse(btPort.Text.Trim(), out bp) || bp < 1024 || bp > 65535) bp = DmData.BtPort;
                bool portChanged = bp != DmData.BtPort || upnp.Checked != DmData.UpnpOn;
                DmData.BtPort = bp;
                DmData.UpnpOn = upnp.Checked;
                if (portChanged) DmEngine.ReleaseUpnp();
                DmData.EnsureDirs();
                DmData.Save();
            };
            conn.SelectedIndexChanged += delegate { applyAll(); };
            limit.Leave += delegate { applyAll(); };
            sched.CheckedChanged += delegate { applyAll(); };
            st.Leave += delegate { applyAll(); };
            enBox.Leave += delegate { applyAll(); };
            upnp.CheckedChanged += delegate { applyAll(); };
            btPort.Leave += delegate { applyAll(); };
            y = advTop + (dlAdv ? Dpi.S(300) : 0) + Dpi.S(8);

            // 卡片：浏览器扩展接管（应用侧同意开关 + 配对码 + 安装入口；扩展侧另有独立同意）
            Panel cExt = Card(y, Dpi.S(156));
            CheckBox extOn = new CheckBox();
            extOn.Text = I18n.T("dmExtOn");
            extOn.ForeColor = Theme.Text;
            extOn.Font = new Font("Microsoft YaHei", 9.5f, FontStyle.Bold);
            extOn.AutoSize = false;
            extOn.Checked = DmData.BrowserOn;
            extOn.SetBounds(Dpi.S(22), Dpi.S(10), cExt.Width - Dpi.S(44), Dpi.S(38));
            extOn.CheckedChanged += delegate
            {
                DmData.BrowserOn = extOn.Checked;
                DmData.Save();
                DmBrowserBridge.Restart();
            };
            cExt.Controls.Add(extOn);

            Label extHint = new Label();
            extHint.Text = I18n.T("dmExtHint");
            extHint.ForeColor = Theme.Hint;
            extHint.Font = new Font("Microsoft YaHei", 8.5f);
            extHint.SetBounds(Dpi.S(22), Dpi.S(44), cExt.Width - Dpi.S(44), Dpi.S(30));
            cExt.Controls.Add(extHint);

            Label extCode = new Label();
            extCode.Text = I18n.T("dmExtCode") + DmData.BrowserKey;
            extCode.ForeColor = Theme.Text;
            extCode.Font = new Font("Microsoft YaHei", 10f, FontStyle.Bold);
            extCode.SetBounds(Dpi.S(22), Dpi.S(86), Dpi.S(200), Dpi.S(24));
            cExt.Controls.Add(extCode);

            Button extCopy = Ui.ModernButton(I18n.T("dmExtCopy"), false);
            int extCopyW = Math.Max(Dpi.S(100), TextRenderer.MeasureText(I18n.T("dmExtCopy"), extCopy.Font, new Size(0, 0), TextFormatFlags.NoPadding).Width + Dpi.S(34));
            extCopy.SetBounds(cExt.Width - Dpi.S(232) - extCopyW, Dpi.S(82), extCopyW, Dpi.S(30));
            extCopy.Click += delegate
            {
                try { Clipboard.SetText(DmData.BrowserKey); } catch { }
                MsgBox.Show(this, I18n.T("dmExtCopied"), I18n.T("pageDownload"), MessageBoxButtons.OK, MessageBoxIcon.Information);
            };
            cExt.Controls.Add(extCopy);

            Button extFolder = Ui.ModernButton(I18n.T("dmExtFolder"), false);
            int extFolderW = Math.Max(Dpi.S(132), TextRenderer.MeasureText(I18n.T("dmExtFolder"), extFolder.Font, new Size(0, 0), TextFormatFlags.NoPadding).Width + Dpi.S(34));
            extFolder.SetBounds(cExt.Width - Dpi.S(22) - extFolderW, Dpi.S(82), extFolderW, Dpi.S(30));
            extFolder.Click += delegate
            {
                string extDirPath = ExtensionDir();
                try
                {
                    if (!Directory.Exists(extDirPath))
                    {
                        MsgBox.Show(this, I18n.F("dmExtMissing", extDirPath), I18n.T("dmExtGuide"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }
                    Process.Start("explorer.exe", "\"" + extDirPath + "\"");
                }
                catch { }
            };
            cExt.Controls.Add(extFolder);

            Button extGuide = Ui.ModernButton(I18n.T("dmExtGuide"), false);
            int extGuideW = Math.Max(Dpi.S(120), TextRenderer.MeasureText(I18n.T("dmExtGuide"), extGuide.Font, new Size(0, 0), TextFormatFlags.NoPadding).Width + Dpi.S(34));
            extGuide.SetBounds(Dpi.S(22), Dpi.S(116), extGuideW, Dpi.S(30));
            extGuide.Click += delegate
            {
                string extDirPath = ExtensionDir();
                try { if (Directory.Exists(extDirPath)) Clipboard.SetText(extDirPath); } catch { }
                try
                {
                    string browserExe = FindChromiumExe();
                    if (!string.IsNullOrEmpty(browserExe))
                        Process.Start(browserExe, "chrome://extensions/");
                }
                catch { }
                MsgBox.Show(this, I18n.F("dmExtGuideText", extDirPath), I18n.T("dmExtGuide"), MessageBoxButtons.OK, MessageBoxIcon.Information);
            };
            cExt.Controls.Add(extGuide);
            y += Dpi.S(156 + 24 + 8);
        }

        // 找到本机 Chrome / Edge 主程序，用于一键打开扩展管理页
        static string FindChromiumExe()
        {
            string[] paths = new string[]
            {
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\chrome.exe",
                @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\App Paths\chrome.exe",
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\msedge.exe",
                @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\App Paths\msedge.exe"
            };
            foreach (string p in paths)
            {
                try
                {
                    object v = Registry.GetValue(@"HKEY_LOCAL_MACHINE\" + p, "", null);
                    if (v == null) v = Registry.GetValue(@"HKEY_CURRENT_USER\" + p, "", null);
                    string exe = Convert.ToString(v);
                    if (!string.IsNullOrEmpty(exe))
                    {
                        exe = exe.Trim().Trim('"');
                        if (File.Exists(exe)) return exe;
                    }
                }
                catch { }
            }
            string pf86 = Environment.GetEnvironmentVariable("ProgramFiles(x86)");
            if (string.IsNullOrEmpty(pf86)) pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            string[] fallback = new string[]
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Google\Chrome\Application\chrome.exe"),
                Path.Combine(pf86, @"Google\Chrome\Application\chrome.exe"),
                Path.Combine(pf86, @"Microsoft\Edge\Application\msedge.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Microsoft\Edge\Application\msedge.exe")
            };
            foreach (string exe in fallback) { try { if (File.Exists(exe)) return exe; } catch { } }
            return "";
        }

        static string ExtensionDir()
        {
            string d = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "browser-extension\\gege-magnet");
            if (Directory.Exists(d)) return d;
            string alt = Path.Combine(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GeGeWu"), "browser-extension\\gege-magnet");
            if (Directory.Exists(alt)) return alt;
            return d;
        }

        TextBox DmTextBox(Panel parent, int x, int y, int w, string v)
        {
            TextBox t = new TextBox();
            t.Text = v; t.BorderStyle = BorderStyle.FixedSingle;
            t.BackColor = Theme.FieldBg; t.ForeColor = Theme.Text;
            t.Font = new Font("Microsoft YaHei", 9f);
            t.SetBounds(x, y, w, Dpi.S(28));
            parent.Controls.Add(t);
            return t;
        }

        ComboBox DmCombo(Panel parent, int x, int y, int lo, int hi, int value)
        {
            ComboBox c = new ComboBox();
            c.DropDownStyle = ComboBoxStyle.DropDownList;
            c.FlatStyle = FlatStyle.Flat;
            c.BackColor = Theme.FieldBg; c.ForeColor = Theme.Text;
            c.Font = new Font("Microsoft YaHei", 9f);
            c.SetBounds(0, 0, Dpi.S(110), Dpi.S(28));
            for (int i = lo; i <= hi; i++) c.Items.Add(i.ToString());
            c.SelectedIndex = Math.Max(0, Math.Min(hi - lo, value - lo));

            // Flat 下拉框本身没有边框，外面套一层 1px 描边容器，观感与 FixedSingle 输入框一致
            int ch = c.Height;
            Panel wrap = new Panel();
            wrap.BackColor = Theme.Light ? Color.FromArgb(172, 178, 188) : Color.FromArgb(88, 94, 108);
            wrap.SetBounds(x, y, Dpi.S(110), ch + 2);
            c.SetBounds(1, 1, wrap.Width - 2, ch);
            wrap.Controls.Add(c);
            parent.Controls.Add(wrap);
            return c;
        }

        void BuildChuanshu()
        {
            Title(I18n.T("pageChuanshu"), Dpi.S(22));
            int y = Dpi.S(50);

            // 卡片 1：总开关
            Panel cOn = Card(y, Dpi.S(64));
            y += Dpi.S(64 + 24 + 8);
            CheckBox csOn = new CheckBox();
            csOn.Text = I18n.T("csEnable");
            csOn.ForeColor = Theme.Text;
            csOn.AutoSize = true;
            csOn.Font = new Font("Microsoft YaHei", 10f, FontStyle.Bold);
            csOn.Checked = AppData.CsEnabled;
            csOn.Location = new Point(Dpi.S(22), Dpi.S(22));
            csOn.CheckedChanged += delegate
            {
                AppData.CsEnabled = csOn.Checked;
                ChuanShu.SetEnabled(csOn.Checked);
                Save();
                if (TrayApp.Current != null) TrayApp.Current.RefreshCsEntry();
            };
            cOn.Controls.Add(csOn);

            // 卡片 2：个人资料
            Panel cMe = Card(y, Dpi.S(560));
            y += Dpi.S(560 + 24 + 8);
            CsLabel(cMe, I18n.T("csNickname"), 22);
            TextBox nick = CsBox(cMe, AppData.CsNick, 18);
            CsUi.HookNickBox(nick);
            Label nickLimit = new Label();
            nickLimit.Text = I18n.T("csNickLimit");
            nickLimit.ForeColor = Theme.Hint; nickLimit.AutoSize = true;
            nickLimit.Font = new Font("Microsoft YaHei", 8f);
            nickLimit.Location = new Point(Dpi.S(22), Dpi.S(44));
            cMe.Controls.Add(nickLimit);
            nick.Leave += delegate
            {
                AppData.CsNick = CsUi.ClipNick(nick.Text.Trim());
                nick.Text = AppData.CsNick;
                Save(); ChuanShu.RefreshProfile();
            };

            CsLabel(cMe, I18n.T("csStatus"), 70);
            StatusPicker status = new StatusPicker();
            status.Selected = AppData.CsStatus;
            status.SetBounds(Dpi.S(150), Dpi.S(56), Dpi.S(300), Dpi.S(54));
            status.SelectedChanged += delegate
            {
                AppData.CsAutoAway = false;
                ChuanShu.SetStatus(status.Selected);   // 内部会 Save + 重播 + 刷新，手动设置优先
            };
            cMe.Controls.Add(status);

            CsLabel(cMe, I18n.T("csSign"), 126);
            TextBox sign = new TextBox();
            sign.Multiline = true;
            sign.ScrollBars = ScrollBars.None;
            sign.MaxLength = 150;
            sign.Text = AppData.CsSign == null ? "" : AppData.CsSign;
            sign.BackColor = Theme.FieldBg; sign.ForeColor = Theme.Text;
            sign.BorderStyle = BorderStyle.FixedSingle;
            sign.Font = new Font("Microsoft YaHei", 9f);
            sign.SetBounds(Dpi.S(150), Dpi.S(112), Dpi.S(300), Dpi.S(64));
            cMe.Controls.Add(sign);
            ThinTextScroll.Attach(sign);
            Label signHint = new Label();
            signHint.ForeColor = Theme.Hint; signHint.AutoSize = true;
            signHint.Font = new Font("Microsoft YaHei", 8f);
            signHint.Location = new Point(Dpi.S(150), Dpi.S(178));
            signHint.Text = I18n.F("csSignHint", sign.TextLength);
            cMe.Controls.Add(signHint);
            sign.TextChanged += delegate { signHint.Text = I18n.F("csSignHint", sign.TextLength); };
            sign.Leave += delegate
            {
                AppData.CsSign = sign.Text.Trim();
                Save(); ChuanShu.RefreshProfile();
            };

            CsLabel(cMe, I18n.T("csBindIp"), 208);
            TextBox ip = CsBox(cMe, AppData.CsIP, 204);
            ip.Leave += delegate
            {
                string v = NormIp(ip.Text, true);
                if (v == null)
                {
                    MsgBox.Show(this, I18n.T("csIpBad"), I18n.T("pageChuanshu"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    ip.Text = AppData.CsIP;
                    return;
                }
                ip.Text = v;
                AppData.CsIP = v;
                Save();
            };

            CsLabel(cMe, I18n.T("csAvatar"), 250);
            PictureBox av = new PictureBox();
            av.SizeMode = PictureBoxSizeMode.Zoom;
            av.SetBounds(Dpi.S(150), Dpi.S(248), Dpi.S(88), Dpi.S(88));
            av.BackColor = Color.Transparent;
            cMe.Controls.Add(av);
            Action refreshAvatar = delegate
            {
                if (av.Image != null) { Image old = av.Image; av.Image = null; old.Dispose(); }
                av.Image = CsUi.AvatarByKey(CsNet.DisplayName(), AppData.CsAvatar, AppData.CsAvatarKey, Dpi.S(88));
            };
            refreshSelfAvatar = refreshAvatar;
            Button bAv = CsAction(cMe, I18n.T("csChangeAvatar"), 252, 252);
            bAv.Click += delegate
            {
                using (AvatarPickerForm p = new AvatarPickerForm())
                {
                    if (p.ShowDialog(this) != DialogResult.OK) return;
                    refreshAvatar(); ChuanShu.RefreshProfile();
                }
            };
            Button bReset = CsAction(cMe, I18n.T("csResetDefault"), 252, 288);
            bReset.Click += delegate
            {
                AppData.CsAvatar = ""; AppData.CsAvatarKey = "default";
                Save();
                try { CsService.Reannounce(); } catch { }
                refreshAvatar(); ChuanShu.RefreshProfile();
            };
            Label avHint = new Label();
            avHint.ForeColor = Theme.Hint; avHint.AutoSize = true;
            avHint.Font = new Font("Microsoft YaHei", 8f);
            avHint.Location = new Point(Dpi.S(252), Dpi.S(322));
            avHint.Text = I18n.T("csAvatarHint");
            cMe.Controls.Add(avHint);
            refreshAvatar();

            // 个人形象：内置春夏秋冬四季穿搭（禁止自定义图片），与「我的资料」保持一致
            Label figLab = new Label();
            figLab.Text = I18n.T("csFigure");
            figLab.ForeColor = Theme.Text;
            figLab.AutoSize = true;
            figLab.Font = new Font("Microsoft YaHei", 9f, FontStyle.Bold);
            figLab.Location = new Point(Dpi.S(24), Dpi.S(364));
            cMe.Controls.Add(figLab);

            int gx = cMe.Width - Dpi.S(24 + 112);
            setMaleBtn = MiniSeg(cMe, I18n.T("csFigureMale"), AppData.CsAvatarGender != "female", gx, Dpi.S(359), 52);
            setMaleBtn.Click += delegate { CsUi.SetSelfFigure(false); RefreshFigure(); };
            setFemaleBtn = MiniSeg(cMe, I18n.T("csFigureFemale"), AppData.CsAvatarGender == "female", gx + Dpi.S(56), Dpi.S(359), 52);
            setFemaleBtn.Click += delegate { CsUi.SetSelfFigure(true); RefreshFigure(); };

            Label figHint = new Label();
            figHint.Text = I18n.T("csFigureSeasonHint");
            figHint.ForeColor = Theme.Hint;
            figHint.BackColor = Color.Transparent;
            figHint.Font = new Font("Microsoft YaHei", 8f);
            figHint.AutoEllipsis = true;
            figHint.SetBounds(Dpi.S(24), Dpi.S(391), cMe.Width - Dpi.S(48), Dpi.S(20));
            cMe.Controls.Add(figHint);

            int innerW = cMe.Width - Dpi.S(48), gap = Dpi.S(10);
            int tileW = (innerW - gap * 3) / 4;
            for (int i = 0; i < 4; i++)
            {
                FigureTile tile = new FigureTile();
                tile.Outfit = FigureArt.Outfits[i];
                tile.Dark = !Theme.Light;
                tile.Caption = I18n.T(FigureArt.OutfitNameKey(tile.Outfit));
                tile.SetBounds(Dpi.S(24) + i * (tileW + gap), Dpi.S(416), tileW, Dpi.S(112));
                tile.Picked += delegate { CsUi.SetSelfFigureOutfit(tile.Outfit); RefreshFigure(); };
                setSeasons[i] = tile;
                cMe.Controls.Add(tile);
            }
            RefreshFigure();

            // 卡片 3：收发
            Panel cFile = Card(y, Dpi.S(150));
            y += Dpi.S(150 + 24 + 8);
            // C：接收文件三态（免确认 / 需确认 / 拒收）
            CardLabel(cFile, I18n.T("csFilePolicyTitle"), 22, 18);
            string fp = AppData.CsFilePolicy;
            if (string.IsNullOrEmpty(fp)) fp = AppData.CsAutoReceive ? "auto" : "confirm";
            string[] fpN = { I18n.T("csFileAuto"), I18n.T("csFileConfirm"), I18n.T("csFileRefuse") };
            string[] fpV = { "auto", "confirm", "refuse" };
            for (int fi = 0; fi < 3; fi++)
            {
                string val = fpV[fi];
                Button fb = SegButton(cFile, fpN[fi], fp == val, 22 + fi * 104, 44, 96);
                fb.Click += delegate { AppData.CsFilePolicy = val; Save(); Switch("chuanshu"); };
            }
            CsLabel(cFile, I18n.T("csSaveDir"), 96);
            TextBox dir = CsBox(cFile, string.IsNullOrEmpty(AppData.CsSavePath) ? CsNet.SaveDir() : AppData.CsSavePath, 92);
            dir.ReadOnly = true; dir.BackColor = Theme.FieldBg;   // 只读展示，避免手输错路径
            Button bDir = CsBrowse(cFile, I18n.T("changeBtn"), 470, 88);
            bDir.Click += delegate
            {
                FolderBrowserDialog f = new FolderBrowserDialog();
                if (dir.Text.Trim().Length > 0) f.SelectedPath = dir.Text.Trim();
                if (f.ShowDialog(this) == DialogResult.OK) { dir.Text = f.SelectedPath; AppData.CsSavePath = f.SelectedPath; Save(); }
            };

            // 卡片 4：功能
            Panel cFunc = Card(y, Dpi.S(250));
            y += Dpi.S(250 + 24 + 8);
            CheckBox notify = CsCheck(cFunc, I18n.T("csNotify"), AppData.CsNotify, 18);
            CheckBox sound = CsCheck(cFunc, I18n.T("csSoundChk"), AppData.CsSound, 48);
            ComboBox snd = new ComboBox();
            snd.DropDownStyle = ComboBoxStyle.DropDownList;
            foreach (string k in CsSound.Keys) snd.Items.Add(CsSound.Name(k));
            int si = Array.IndexOf(CsSound.Keys, AppData.CsSoundKey);
            snd.SelectedIndex = si >= 0 ? si : 0;
            // 提示音下拉框从复选框实际右边界起排：英文 "Message sound" 比中文宽，固定 150 会压到复选框
            int sndX = Math.Max(Dpi.S(150), sound.Right + Dpi.S(10));
            snd.SetBounds(sndX, Dpi.S(44), Dpi.S(130), Dpi.S(26));
            cFunc.Controls.Add(snd);
            Button listen = CsBrowse(cFunc, I18n.T("csPreview"), 290, 42);
            listen.Left = snd.Right + Dpi.S(10);
            Label sndHint = new Label();
            sndHint.ForeColor = Theme.Hint; sndHint.AutoSize = true;
            sndHint.Font = new Font("Microsoft YaHei", 8f);
            sndHint.Location = new Point(sndX, Dpi.S(70));
            sndHint.Text = I18n.T("csSoundHint");
            cFunc.Controls.Add(sndHint);
            // 窗口抖动动效改为默认开启，不再暴露开关（CsShakeFx 仍保留配置项）
            // 新建群自动邀请在线好友已移除；配置键 CsGroupAutoInvite 保留向后兼容
            CheckBox readReceipt = CsCheck(cFunc, I18n.T("csReadReceipt"), AppData.CsReadReceipt, 94);
            notify.CheckedChanged += delegate { AppData.CsNotify = notify.Checked; Save(); };
            readReceipt.CheckedChanged += delegate { AppData.CsReadReceipt = readReceipt.Checked; Save(); };
            sound.CheckedChanged += delegate { AppData.CsSound = sound.Checked; Save(); };
            snd.SelectedIndexChanged += delegate
            {
                if (snd.SelectedIndex < 0) return;
                AppData.CsSoundKey = CsSound.Keys[snd.SelectedIndex];
                Save();
            };
            listen.Click += delegate { CsSound.Preview(AppData.CsSoundKey); };

            // A：新消息到达方式（自动弹出 / 任务栏闪烁 / 仅计未读）
            CardLabel(cFunc, I18n.T("csArriveTitle"), 22, 150);
            string[] amN = { I18n.T("csArrivePopup"), I18n.T("csArriveFlash"), I18n.T("csArriveSilent") };
            string[] amV = { "popup", "flash", "silent" };
            for (int ai = 0; ai < 3; ai++)
            {
                string val = amV[ai];
                Button ab = SegButton(cFunc, amN[ai], (AppData.CsArriveMode ?? "flash") == val, 150 + ai * 104, 146, 96);
                ab.Click += delegate { AppData.CsArriveMode = val; Save(); Switch("chuanshu"); };
            }
            // B：群消息提示音策略（仅@我 / 每条都响 / 不响）
            CardLabel(cFunc, I18n.T("csGroupSoundTitle"), 22, 196);
            string[] gsN = { I18n.T("csGsMention"), I18n.T("csGsAll"), I18n.T("csGsOff") };
            string[] gsV = { "mention", "all", "off" };
            for (int gi = 0; gi < 3; gi++)
            {
                string val = gsV[gi];
                Button gb = SegButton(cFunc, gsN[gi], (AppData.CsGroupSound ?? "mention") == val, 150 + gi * 104, 192, 96);
                gb.Click += delegate { AppData.CsGroupSound = val; Save(); Switch("chuanshu"); };
            }

            // 卡片 6：显示（皮肤 / 表情包）
            int skinExtra = SkinPicker.ExtraHeight();
            int packExtra = EmotePackPicker.ExtraHeight();
            int dispExtra = skinExtra + packExtra;
            Panel cDisp = Card(y, Dpi.S(352 + dispExtra));
            y += Dpi.S(352 + dispExtra + 24 + 8);
            CsLabel(cDisp, I18n.T("csChatSkin"), 24);
            SkinPicker skin = new SkinPicker();
            skin.Selected = ChatSkin.Get(AppData.CsSkin).Key;
            skin.SetBounds(Dpi.S(150), Dpi.S(8), Dpi.S(300), Dpi.S(204 + skinExtra));
            skin.SelectedChanged += delegate
            {
                AppData.CsSkin = skin.Selected;
                Save(); ChuanShu.ApplySkin();
            };
            cDisp.Controls.Add(skin);
            CsLabel(cDisp, I18n.T("csEmotePack"), 254 + dispExtra);
            EmotePackPicker pack = new EmotePackPicker();
            pack.Selected = CsEmoji.Get(AppData.CsEmotePack).Key;
            pack.SetBounds(Dpi.S(150), Dpi.S(240 + dispExtra), Dpi.S(300), Dpi.S(86) + packExtra);
            pack.SelectedChanged += delegate
            {
                AppData.CsEmotePack = pack.Selected;
                Save();
            };
            cDisp.Controls.Add(pack);
            Label dispHint = new Label();
            dispHint.ForeColor = Theme.Hint; dispHint.AutoSize = false;
            dispHint.Font = new Font("Microsoft YaHei", 8f);
            // 固定宽度并允许折行：英文文案比中文长很多，AutoSize 会顶出卡片右边界
            dispHint.SetBounds(Dpi.S(22), Dpi.S(326 + dispExtra), Math.Max(Dpi.S(200), cDisp.Width - Dpi.S(44)), Dpi.S(40));
            dispHint.Text = I18n.T("csDisplayHint");
            cDisp.Controls.Add(dispHint);

            // 卡片 9：我的群聊
            Panel cGroup = Card(y, Dpi.S(150));
            y += Dpi.S(150 + 24 + 8);
            CsLabel(cGroup, I18n.T("csMyGroups"), 18);
            ListBox lbG = new ListBox();
            lbG.SetBounds(Dpi.S(22), Dpi.S(48), Dpi.S(330), Dpi.S(90));
            lbG.BackColor = Theme.FieldBg; lbG.ForeColor = Theme.Text;
            foreach (KeyValuePair<string, CsGroup> g in CsStore.Groups)
                lbG.Items.Add(g.Value.Name + "  (" + g.Key + ")");
            cGroup.Controls.Add(lbG);
            Button bLeave = CsAction(cGroup, I18n.T("csLeaveGroup"), 370, 48);
            Button bDismiss = CsAction(cGroup, I18n.T("csDismissGroup"), 370, 82);
            bLeave.Click += delegate
            {
                if (lbG.SelectedIndex < 0) return;
                string gid = lbG.SelectedItem.ToString().Split(' ')[1].Trim('(', ')');
                CsService.LeaveGroup(gid);
                Switch("chuanshu");
            };
            bDismiss.Click += delegate
            {
                if (lbG.SelectedIndex < 0) return;
                string gid = lbG.SelectedItem.ToString().Split(' ')[1].Trim('(', ')');
                CsService.DismissGroup(gid);
                Switch("chuanshu");
            };

            // 卡片 10：屏蔽名单
            Panel cBlock = Card(y, Dpi.S(150));
            CsLabel(cBlock, I18n.T("csBlocked"), 18);
            ListBox lbB = new ListBox();
            lbB.SetBounds(Dpi.S(22), Dpi.S(48), Dpi.S(330), Dpi.S(90));
            lbB.BackColor = Theme.FieldBg; lbB.ForeColor = Theme.Text;
            if (CsStore.Blocked.Count == 0)
            {
                lbB.Items.Add(I18n.T("csBlockedEmpty"));
                lbB.Enabled = false;
            }
            else foreach (string uid in CsStore.Blocked)
            {
                string nm = uid;
                CsPeer p;
                lock (CsStore.Peers) if (CsStore.Peers.TryGetValue(uid, out p)) nm = p.Name;
                lbB.Items.Add(nm + "  " + uid);
            }
            cBlock.Controls.Add(lbB);
            Button bUnblock = CsAction(cBlock, I18n.T("csUnblock"), 370, 48);
            bUnblock.Click += delegate
            {
                if (lbB.SelectedIndex < 0 || lbB.SelectedItem == null) return;
                string[] parts = lbB.SelectedItem.ToString().Split(' ');
                string uid = parts[parts.Length - 1];
                CsStore.Blocked.Remove(uid);
                CsStore.SaveBlocked();
                Switch("chuanshu");
            };

            // 高级：端口 / 本地 IP / IPMsg 兼容 / 网段限制（低频专业，收进「高级 ▸」）
            bool csAdv = AdvOn("chuanshu.adv");
            int csAdvTop = AdvSection(y, "chuanshu.adv",
                AppData.Lang == "en" ? "Advanced" : "高级设置",
                AppData.Lang == "en" ? "ports · IPMsg compat · subnet · auto-refresh · archiving · hotkey"
                                     : "端口 · IPMsg 兼容 · 网段 · 自动刷新 · 归档 · 热键");
            Panel cAdv = new Panel();
            cAdv.BackColor = Theme.FieldBg;
            cAdv.SetBounds(Dpi.S(24), csAdvTop, body.Width - Dpi.S(48), Dpi.S(470));
            cAdv.Paint += delegate(object s2, PaintEventArgs e2)
            {
                using (Pen p = new Pen(Theme.Border, 1)) e2.Graphics.DrawRectangle(p, 0, 0, cAdv.Width - 1, cAdv.Height - 1);
            };
            CsLabel(cAdv, I18n.T("csTcpPort"), 22);
            TextBox tcp = CsBox(cAdv, AppData.CsTcpPort > 0 ? AppData.CsTcpPort.ToString() : "2425", 18);
            tcp.Leave += delegate { int pv; AppData.CsTcpPort = (int.TryParse(tcp.Text.Trim(), out pv) && pv >= 1 && pv <= 65535) ? pv : 0; Save(); };
            CsLabel(cAdv, I18n.T("csUdpPort"), 58);
            TextBox udp = CsBox(cAdv, AppData.CsUdpPort > 0 ? AppData.CsUdpPort.ToString() : "2426", 54);
            udp.Leave += delegate { int pv; AppData.CsUdpPort = (int.TryParse(udp.Text.Trim(), out pv) && pv >= 1 && pv <= 65535) ? pv : 0; Save(); };
            CsLabel(cAdv, I18n.T("csLocalIp"), 94);
            TextBox lip = CsBox(cAdv, ChuanShu.CsNetLocalIp(), 90);
            lip.ReadOnly = true; lip.BackColor = Theme.BarBg;
            Label netHint = new Label();
            netHint.ForeColor = Theme.Hint; netHint.AutoSize = false; netHint.AutoEllipsis = true;
            netHint.SetBounds(Dpi.S(22), Dpi.S(118), Math.Max(Dpi.S(200), cAdv.Width - Dpi.S(44)), Dpi.S(22));
            netHint.Text = I18n.T("csLanHint") + "  " + CsService.HealthText();
            cAdv.Controls.Add(netHint);
            CheckBox compat = CsCheck(cAdv, I18n.T("csCompat"), AppData.CsCompatEnabled, 148);
            compat.CheckedChanged += delegate
            {
                AppData.CsCompatEnabled = compat.Checked; Save();
                MsgBox.Show(this, I18n.T("csCompatRestart"), I18n.T("pageChuanshu"), MessageBoxButtons.OK, MessageBoxIcon.Information);
            };
            Button bCompat = CsAction(cAdv, I18n.T("csCompatAdvanced"), 22, 176);
            int compatW = Math.Max(Dpi.S(150), TextRenderer.MeasureText(I18n.T("csCompatAdvanced"), bCompat.Font, new Size(0, 0), TextFormatFlags.NoPadding).Width + Dpi.S(24));
            bCompat.SetBounds(Dpi.S(22), Dpi.S(176), compatW, Dpi.S(28));
            bCompat.Click += delegate { using (CsCompatForm f = new CsCompatForm()) f.ShowDialog(this); };
            Label compatHint = new Label();
            compatHint.ForeColor = Theme.Hint; compatHint.AutoSize = false;
            int hintX = Dpi.S(22) + compatW + Dpi.S(12);
            compatHint.SetBounds(hintX, Dpi.S(170), Math.Max(Dpi.S(80), cAdv.Width - hintX - Dpi.S(22)), Dpi.S(36));
            compatHint.TextAlign = ContentAlignment.MiddleLeft;
            compatHint.Text = I18n.T("csCompatHint");
            cAdv.Controls.Add(compatHint);
            CsLabel(cAdv, I18n.T("csSubnet"), 210);
            TextBox sub = CsBox(cAdv, AppData.CsSubnet, 206);
            sub.Leave += delegate
            {
                string v = NormSubnet(sub.Text);
                if (v == null)
                {
                    MsgBox.Show(this, I18n.T("csSubnetBad"), I18n.T("pageChuanshu"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    sub.Text = AppData.CsSubnet;
                    return;
                }
                sub.Text = v;
                AppData.CsSubnet = v;
                Save();
            };
            // D：定时自动重扫在线好友 + 间隔
            CheckBox arf = CsCheck(cAdv, I18n.T("csAutoRefresh"), AppData.CsAutoRefresh, 248);
            arf.CheckedChanged += delegate { AppData.CsAutoRefresh = arf.Checked; Save(); };
            CardLabel(cAdv, I18n.T("csRefreshEvery"), 300, 250);
            ComboBox rmin = new ComboBox();
            rmin.DropDownStyle = ComboBoxStyle.DropDownList;
            rmin.FlatStyle = FlatStyle.Flat;
            rmin.BackColor = Theme.FieldBg; rmin.ForeColor = Theme.Text;
            string[] rmOpts = { "1", "2", "5", "10", "15", "30" };
            foreach (string o in rmOpts) rmin.Items.Add(o + (AppData.Lang == "en" ? " min" : " 分钟"));
            int rmi = Array.IndexOf(rmOpts, AppData.CsRefreshMin.ToString());
            rmin.SelectedIndex = rmi < 0 ? 2 : rmi;
            rmin.SetBounds(380, Dpi.S(246), Dpi.S(110), Dpi.S(26));
            rmin.SelectedIndexChanged += delegate
            {
                if (rmin.SelectedIndex < 0) return;
                int mv; if (int.TryParse(rmOpts[rmin.SelectedIndex], out mv)) { AppData.CsRefreshMin = mv; Save(); }
            };
            cAdv.Controls.Add(rmin);
            // 归档模式（none / sender / date / both）——「文件按发送者子目录」在此
            CardLabel(cAdv, I18n.T("csArchiveTitle"), 22, 288);
            string[] arN = { I18n.T("csArchNone"), I18n.T("csArchSender"), I18n.T("csArchDate"), I18n.T("csArchBoth") };
            string[] arV = { "none", "sender", "date", "both" };
            for (int ri = 0; ri < 4; ri++)
            {
                string val = arV[ri];
                Button rb = SegButton(cAdv, arN[ri], (AppData.CsArchive ?? "none") == val, 22 + ri * 104, 314, 96);
                rb.Click += delegate { AppData.CsArchive = val; Save(); Switch("chuanshu"); };
            }
            // E：主窗显隐全局热键
            CardLabel(cAdv, I18n.T("csHotkeyToggleTitle"), 22, 360);
            TextBox hk = CsBox(cAdv, string.IsNullOrEmpty(AppData.CsHotkeyToggle) ? "Ctrl+Alt+I" : AppData.CsHotkeyToggle, 386);
            hk.Leave += delegate
            {
                string v = hk.Text.Trim();
                if (v.Length == 0) { hk.Text = AppData.CsHotkeyToggle; return; }
                AppData.CsHotkeyToggle = v; Save();
                MsgBox.Show(this, I18n.T("csCompatRestart"), I18n.T("pageChuanshu"), MessageBoxButtons.OK, MessageBoxIcon.Information);
            };
            Label hkHint = new Label();
            hkHint.ForeColor = Theme.Hint; hkHint.AutoSize = true;
            hkHint.Font = new Font("Microsoft YaHei", 8f);
            hkHint.Location = new Point(Dpi.S(200), Dpi.S(392));
            hkHint.Text = AppData.Lang == "en" ? "Format: Ctrl+Alt+I (restart to take effect)" : "格式：Ctrl+Alt+I，改后重启生效";
            cAdv.Controls.Add(hkHint);
            if (csAdv) body.Controls.Add(cAdv);
        }

        // ---------------- 格格传书（旧版面板，保留兼容） ----------------
        void BuildChuanshuOld()
        {
            Title(I18n.T("pageChuanshu"), Dpi.S(22));

            // 卡片 1：总开关
            Panel cOn = Card(Dpi.S(50), Dpi.S(64));
            CheckBox csOn = new CheckBox();
            csOn.Text = I18n.T("csEnable");
            csOn.ForeColor = Theme.Text;
            csOn.AutoSize = true;
            csOn.Font = new Font("Microsoft YaHei", 10f, FontStyle.Bold);
            csOn.Checked = AppData.CsEnabled;
            csOn.Location = new Point(Dpi.S(22), Dpi.S(22));
            csOn.CheckedChanged += delegate
            {
                AppData.CsEnabled = csOn.Checked;
                ChuanShu.SetEnabled(csOn.Checked);
                Save();
                if (TrayApp.Current != null) TrayApp.Current.RefreshCsEntry();
            };
            cOn.Controls.Add(csOn);

            // 卡片 2：个人资料
            Panel cMe = Card(Dpi.S(132), Dpi.S(196));
            CsLabel(cMe, I18n.T("csNickname"), 22);
            TextBox nick = CsBox(cMe, AppData.CsNick, 50);
            CsUi.HookNickBox(nick);
            nick.Leave += delegate { AppData.CsNick = CsUi.ClipNick(nick.Text.Trim()); nick.Text = AppData.CsNick; Save(); };

            CsLabel(cMe, I18n.T("csStatus"), 86);
            ComboBox status = new ComboBox();
            status.DropDownStyle = ComboBoxStyle.DropDownList;
            status.Items.AddRange(new object[] { "online", "away", "busy", "dnd", "invisible", "offline" });
            status.Text = AppData.CsStatus;
            status.SetBounds(Dpi.S(150), Dpi.S(82), Dpi.S(170), Dpi.S(26));
            status.SelectedIndexChanged += delegate { AppData.CsAutoAway = false; AppData.CsStatus = status.Text; Save(); };
            cMe.Controls.Add(status);

            CsLabel(cMe, I18n.T("csSign"), 122);
            TextBox sign = CsBox(cMe, AppData.CsSign, 118);
            sign.Leave += delegate { AppData.CsSign = sign.Text.Trim(); Save(); };

            CsLabel(cMe, I18n.T("csBindIp"), 158);
            TextBox ip = CsBox(cMe, AppData.CsIP, 154);
            ip.Leave += delegate { AppData.CsIP = ip.Text.Trim(); Save(); };

            CsLabel(cMe, I18n.T("csAvatarImage"), 194);
            TextBox avatar = CsBox(cMe, AppData.CsAvatar, 190);
            avatar.Leave += delegate { AppData.CsAvatar = avatar.Text.Trim(); Save(); };
            Button bAv = CsBrowse(cMe, I18n.T("dmBrowse"), 470, 186);
            bAv.Click += delegate
            {
                OpenFileDialog d = new OpenFileDialog();
                d.Filter = "图片|*.jpg;*.jpeg;*.png;*.gif;*.bmp";
                if (d.ShowDialog(this) == DialogResult.OK) { avatar.Text = d.FileName; AppData.CsAvatar = d.FileName; Save(); }
            };

            // 卡片 3：收发
            Panel cFile = Card(Dpi.S(346), Dpi.S(124));
            CheckBox auto = CsCheck(cFile, I18n.T("csAutoReceive"), AppData.CsAutoReceive, 22);
            auto.CheckedChanged += delegate { AppData.CsAutoReceive = auto.Checked; Save(); };
            CsLabel(cFile, I18n.T("csSaveDir"), 58);
            TextBox dir = CsBox(cFile, string.IsNullOrEmpty(AppData.CsSavePath) ? CsNet.SaveDir() : AppData.CsSavePath, 54);
            dir.ReadOnly = true; dir.BackColor = Theme.FieldBg;   // 只读展示，避免手输错路径
            dir.Leave += delegate
            {
                if (dir.Text.Trim().Length == 0) dir.Text = CsNet.SaveDir();
                AppData.CsSavePath = dir.Text.Trim(); Save();
            };
            Button bDir = CsBrowse(cFile, I18n.T("changeBtn"), 470, 50);
            bDir.Click += delegate
            {
                FolderBrowserDialog f = new FolderBrowserDialog();
                if (dir.Text.Trim().Length > 0) f.SelectedPath = dir.Text.Trim();
                if (f.ShowDialog(this) == DialogResult.OK) { dir.Text = f.SelectedPath; AppData.CsSavePath = f.SelectedPath; Save(); }
            };
            CheckBox arch = CsCheck(cFile, I18n.T("csArchiveChk"), AppData.CsArchive == "both", 86);
            arch.CheckedChanged += delegate { AppData.CsArchive = arch.Checked ? "both" : "none"; Save(); };

            // 卡片 4：功能
            Panel cFunc = Card(Dpi.S(486), Dpi.S(116));
            CheckBox notify = CsCheck(cFunc, I18n.T("csNotify"), AppData.CsNotify, 18);
            CheckBox sound = CsCheck(cFunc, "消息提示音", AppData.CsSound, 46);
            CheckBox shakeFx = CsCheck(cFunc, "抖一动窗口动效", AppData.CsShakeFx, 74);
            CheckBox autoInv = CsCheck(cFunc, "新建群自动邀请在线好友", AppData.CsGroupAutoInvite, 102);
            notify.CheckedChanged += delegate { AppData.CsNotify = notify.Checked; Save(); };
            sound.CheckedChanged += delegate { AppData.CsSound = sound.Checked; Save(); };
            shakeFx.CheckedChanged += delegate { AppData.CsShakeFx = shakeFx.Checked; Save(); };
            autoInv.CheckedChanged += delegate { AppData.CsGroupAutoInvite = autoInv.Checked; Save(); };

            // 卡片 5：网络
            Panel cNet = Card(Dpi.S(618), Dpi.S(116));
            CsLabel(cNet, I18n.T("csTcpPort"), 22);
            TextBox tcp = CsBox(cNet, AppData.CsTcpPort > 0 ? AppData.CsTcpPort.ToString() : "2425", 18);
            tcp.Leave += delegate { int pv; AppData.CsTcpPort = (int.TryParse(tcp.Text.Trim(), out pv) && pv >= 1 && pv <= 65535) ? pv : 0; Save(); };
            CsLabel(cNet, I18n.T("csUdpPort"), 58);
            TextBox udp = CsBox(cNet, AppData.CsUdpPort > 0 ? AppData.CsUdpPort.ToString() : "2426", 54);
            udp.Leave += delegate { int pv; AppData.CsUdpPort = (int.TryParse(udp.Text.Trim(), out pv) && pv >= 1 && pv <= 65535) ? pv : 0; Save(); };
            CsLabel(cNet, I18n.T("csLocalIp"), 94);
            TextBox lip = CsBox(cNet, ChuanShu.CsNetLocalIp(), 90);
            lip.ReadOnly = true; lip.BackColor = Theme.BarBg;
            Label netHint = new Label();
            netHint.ForeColor = Theme.Hint; netHint.AutoSize = true;
            netHint.Location = new Point(Dpi.S(22), Dpi.S(120));
            netHint.Text = I18n.T("csLanHint");
            cNet.Controls.Add(netHint);

            // 卡片 6：显示
            Panel cDisp = Card(Dpi.S(748), Dpi.S(72));
            CsLabel(cDisp, "皮肤", 22);
            ComboBox skin = CsCombo(cDisp, new string[] { "default" }, AppData.CsSkin, 18);
            skin.SelectedIndexChanged += delegate { AppData.CsSkin = skin.Text; Save(); };
            CsLabel(cDisp, "表情包", 56);
            string[] packNames = new string[CsEmoji.Packs.Length];
            for (int pi0 = 0; pi0 < packNames.Length; pi0++) packNames[pi0] = CsEmoji.Label(CsEmoji.Packs[pi0]);
            ComboBox pack = CsCombo(cDisp, packNames, CsEmoji.Label(CsEmoji.Get(AppData.CsEmotePack)), 52);
            pack.SelectedIndexChanged += delegate
            {
                int pi = pack.SelectedIndex;
                if (pi >= 0 && pi < CsEmoji.Packs.Length) { AppData.CsEmotePack = CsEmoji.Packs[pi].Key; Save(); }
            };

            // 卡片 7：个性与网段
            Panel cPer = Card(Dpi.S(836), Dpi.S(120));
            CsLabel(cPer, "网段限制", 58);
            TextBox sub = CsBox(cPer, AppData.CsSubnet, 54);
            sub.Leave += delegate { AppData.CsSubnet = sub.Text.Trim(); Save(); };
            Label hint = new Label();
            hint.ForeColor = Theme.Hint; hint.AutoSize = true;
            hint.Location = new Point(Dpi.S(150), Dpi.S(88));
            hint.Text = I18n.T("csSubnetHint");
            cPer.Controls.Add(hint);

            // 卡片 9：我的群聊
            Panel cGroup = Card(Dpi.S(1140), Dpi.S(150));
            CsLabel(cGroup, I18n.T("csMyGroups"), 18);
            ListBox lbG = new ListBox();
            lbG.SetBounds(Dpi.S(22), Dpi.S(48), Dpi.S(330), Dpi.S(90));
            lbG.BackColor = Theme.FieldBg; lbG.ForeColor = Theme.Text;
            foreach (KeyValuePair<string, CsGroup> g in CsStore.Groups)
                lbG.Items.Add(g.Value.Name + "  (" + g.Key + ")");
            cGroup.Controls.Add(lbG);
            Button bLeave = CsAction(cGroup, I18n.T("csLeaveGroup"), 370, 48);
            Button bDismiss = CsAction(cGroup, I18n.T("csDismissGroup"), 370, 82);
            bLeave.Click += delegate
            {
                if (lbG.SelectedIndex < 0) return;
                string gid = lbG.SelectedItem.ToString().Split(' ')[1].Trim('(', ')');
                CsService.LeaveGroup(gid);
                Switch("chuanshu");
            };
            bDismiss.Click += delegate
            {
                if (lbG.SelectedIndex < 0) return;
                string gid = lbG.SelectedItem.ToString().Split(' ')[1].Trim('(', ')');
                CsService.DismissGroup(gid);
                Switch("chuanshu");
            };

            // 卡片 10：屏蔽名单
            Panel cBlock = Card(Dpi.S(1306), Dpi.S(150));
            CsLabel(cBlock, I18n.T("csBlocked"), 18);
            ListBox lbB = new ListBox();
            lbB.SetBounds(Dpi.S(22), Dpi.S(48), Dpi.S(330), Dpi.S(90));
            lbB.BackColor = Theme.FieldBg; lbB.ForeColor = Theme.Text;
            if (CsStore.Blocked.Count == 0)
            {
                lbB.Items.Add(I18n.T("csBlockedEmpty"));
                lbB.Enabled = false;
            }
            else foreach (string uid in CsStore.Blocked)
            {
                string nm = uid;
                CsPeer p;
                lock (CsStore.Peers) if (CsStore.Peers.TryGetValue(uid, out p)) nm = p.Name;
                lbB.Items.Add(nm + "  " + uid);
            }
            cBlock.Controls.Add(lbB);
            Button bUnblock = CsAction(cBlock, I18n.T("csUnblock"), 370, 48);
            bUnblock.Click += delegate
            {
                if (lbB.SelectedIndex < 0 || lbB.SelectedItem == null) return;
                string[] parts = lbB.SelectedItem.ToString().Split(' ');
                string uid = parts[parts.Length - 1];
                CsStore.Blocked.Remove(uid);
                CsStore.SaveBlocked();
                Switch("chuanshu");
            };
        }

        CheckBox CsCheck(Panel parent, string text, bool val, int y)
        {
            CheckBox c = new CheckBox();
            c.Text = text; c.ForeColor = Theme.Text; c.AutoSize = true;
            c.Location = new Point(Dpi.S(22), Dpi.S(y));
            c.Checked = val;
            parent.Controls.Add(c);
            return c;
        }

        ComboBox CsCombo(Panel parent, string[] items, string val, int y)
        {
            ComboBox c = new ComboBox();
            c.DropDownStyle = ComboBoxStyle.DropDownList;
            c.Items.AddRange(items);
            c.Text = val;
            c.SetBounds(Dpi.S(150), Dpi.S(y), Dpi.S(170), Dpi.S(26));
            parent.Controls.Add(c);
            return c;
        }

        Label CsLabel(Panel parent, string text, int y)
        {
            Label l = new Label();
            l.Text = text; l.ForeColor = Theme.Text; l.AutoSize = true;
            l.Location = new Point(Dpi.S(22), Dpi.S(y));
            parent.Controls.Add(l); return l;
        }

        TextBox CsBox(Panel parent, string val, int y)
        {
            TextBox t = new TextBox();
            t.Text = val;
            t.BackColor = Theme.FieldBg; t.ForeColor = Theme.Text;
            t.BorderStyle = BorderStyle.FixedSingle;
            t.SetBounds(Dpi.S(150), Dpi.S(y), Dpi.S(300), Dpi.S(26));
            parent.Controls.Add(t); return t;
        }

        Button CsBrowse(Panel parent, string text, int x, int y)
        {
            Button b = new Button();
            b.Text = text; b.FlatStyle = FlatStyle.Flat; b.Cursor = Cursors.Hand;
            b.ForeColor = Theme.Text; b.BackColor = Theme.FieldBg;
            b.FlatAppearance.BorderColor = Theme.Border; b.FlatAppearance.BorderSize = 1;
            b.SetBounds(Dpi.S(x), Dpi.S(y), Dpi.S(64), Dpi.S(26));
            parent.Controls.Add(b); return b;
        }

        Button CsAction(Panel parent, string text, int x, int y)
        {
            Button b = new Button();
            b.Text = text; b.FlatStyle = FlatStyle.Flat; b.Cursor = Cursors.Hand;
            b.ForeColor = Theme.Text; b.BackColor = Theme.FieldBg;
            b.FlatAppearance.BorderColor = Theme.Border; b.FlatAppearance.BorderSize = 1;
            b.SetBounds(Dpi.S(x), Dpi.S(y), Dpi.S(100), Dpi.S(26));
            parent.Controls.Add(b); return b;
        }

        // ---------------- 关于 ----------------
        void AboutHoverAuthor(bool on)
        {
            if (aboutAuthorPop == null || aboutAuthorPop.IsDisposed) return;
            if (on)
            {
                if (aboutAuthorTimer != null) aboutAuthorTimer.Stop();
                aboutAuthorPop.Visible = true;
                aboutAuthorPop.BringToFront();
            }
            else if (!aboutAuthorPinned)
            {
                if (aboutAuthorTimer != null) aboutAuthorTimer.Start();
            }
            if (aboutContactChip != null && !aboutContactChip.IsDisposed) aboutContactChip.Invalidate();
        }

        void AboutToggleAuthorPop()
        {
            if (aboutAuthorPop == null || aboutAuthorPop.IsDisposed) return;
            if (aboutAuthorPop.Visible && aboutAuthorPinned)
            {
                aboutAuthorPinned = false;
                aboutAuthorPop.Visible = false;
                if (aboutAuthorTimer != null) aboutAuthorTimer.Stop();
            }
            else
            {
                aboutAuthorPinned = true;
                if (aboutAuthorTimer != null) aboutAuthorTimer.Stop();
                aboutAuthorPop.Visible = true;
                aboutAuthorPop.BringToFront();
            }
            if (aboutContactChip != null && !aboutContactChip.IsDisposed) aboutContactChip.Invalidate();
        }

        Panel BuildAboutEntry(int top, string name, string titleKey, string hintKey, string btnName, EventHandler onClick)
        {
            Panel p = Card(top, Dpi.S(74));
            p.Name = name;
            Label title = new Label();
            title.Text = I18n.T(titleKey);
            title.Font = new Font("Microsoft YaHei", 10.5f, FontStyle.Bold);
            title.ForeColor = Theme.Text;
            title.AutoSize = true;
            title.Location = new Point(Dpi.S(22), Dpi.S(15));
            p.Controls.Add(title);
            Label hint = new Label();
            hint.Text = I18n.T(hintKey);
            hint.Font = new Font("Microsoft YaHei", 8.5f, FontStyle.Regular);
            hint.ForeColor = Theme.Hint;
            hint.AutoSize = true;
            hint.Location = new Point(Dpi.S(22), Dpi.S(42));
            p.Controls.Add(hint);
            Button btn = Ui.ModernButton(I18n.T("aboutOpen"), true);
            btn.Name = btnName;
            btn.Size = new Size(Dpi.S(104), Dpi.S(36));
            btn.Location = new Point(p.Width - Dpi.S(104) - Dpi.S(22), (p.Height - Dpi.S(36)) / 2);
            btn.Click += onClick;
            p.Controls.Add(btn);
            return p;
        }

        void BuildAbout()
        {
            if (aboutAuthorTimer != null) { try { aboutAuthorTimer.Stop(); aboutAuthorTimer.Dispose(); } catch { } aboutAuthorTimer = null; }
            aboutAuthorPinned = false; aboutAuthorHotLink = 0;
            aboutAuthorPop = null; aboutContactChip = null;

            Panel card = Card(Dpi.S(22), Dpi.S(176));

            // 版本奖章（个人版白鸽）作为关于页 logo；名称 + 个人版胶囊 + 版本号同一行
            int logoSize = Dpi.S(76), gap = Dpi.S(16), textW = Dpi.S(218);
            int groupW = logoSize + gap + textW;
            int startX = (card.Width - groupW) / 2;
            if (startX < Dpi.S(16)) startX = Dpi.S(16);
            PictureBox logo = new PictureBox();
            logo.Tag = "appLogo";
            logo.Image = Ui.VersionMedalBitmap(logoSize);
            logo.SizeMode = PictureBoxSizeMode.Zoom;
            logo.Size = new Size(logoSize, logoSize);
            logo.Location = new Point(startX, Dpi.S(32));
            card.Controls.Add(logo);

            int nameX = startX + logoSize + gap;
            string nameText = I18n.T("appName");
            Font nameFont = new Font("Microsoft YaHei", 20f, FontStyle.Bold);
            Label name = new Label();
            name.Text = nameText;
            name.Font = nameFont;
            name.AutoSize = true;
            name.ForeColor = Theme.Text;
            name.Location = new Point(nameX, Dpi.S(38));
            card.Controls.Add(name);
            Size nameSz = TextRenderer.MeasureText(nameText, nameFont, new Size(1000, 120), TextFormatFlags.NoPadding);

            Font edFont = new Font("Microsoft YaHei", 8.5f, FontStyle.Bold);
            string edText = I18n.T("aboutEditionPersonal");
            Size edSz = TextRenderer.MeasureText(edText, edFont, new Size(1000, 100), TextFormatFlags.NoPadding);
            int pillW = edSz.Width + Dpi.S(14), pillH = Dpi.S(20);
            Label edition = new Label();
            edition.Text = edText;
            edition.Font = edFont;
            edition.AutoSize = false;
            edition.TextAlign = ContentAlignment.MiddleCenter;
            edition.Size = new Size(pillW, pillH);
            edition.Location = new Point(nameX + nameSz.Width + Dpi.S(8), Dpi.S(43));
            edition.BackColor = Theme.AccentLight;
            edition.ForeColor = Theme.Accent;
            card.Controls.Add(edition);

            Label ver = new Label();
            ver.Name = "aboutVersion";
            ver.Text = "GeGeWu · " + I18n.T("version") + " " + AppData.AppVersion;
            ver.ForeColor = Theme.Hint;
            ver.Font = new Font("Microsoft YaHei", 9f, FontStyle.Regular);
            ver.TextAlign = ContentAlignment.MiddleLeft;
            ver.Location = new Point(nameX, Dpi.S(73));
            ver.Size = new Size(Math.Max(textW, Dpi.S(240)), Dpi.S(22));
            card.Controls.Add(ver);

            try { Rewards.Refresh(); } catch { }
            RewardRecord wornNp = null;
            try { wornNp = Rewards.WornNameplate(); } catch { }
            if (wornNp != null && !string.IsNullOrEmpty(wornNp.Text))
            {
                Label npl = new Label();
                npl.Name = "aboutNameplate";
                npl.Text = wornNp.Text;
                npl.Font = new Font("Microsoft YaHei", 8.5f, FontStyle.Bold);
                npl.ForeColor = Theme.Accent;
                npl.BackColor = Theme.AccentLight;
                npl.TextAlign = ContentAlignment.MiddleCenter;
                npl.AutoSize = false;
                int npw = Math.Min(Dpi.S(150), Math.Max(Dpi.S(72), TextRenderer.MeasureText(npl.Text, npl.Font, new Size(1000, 100), TextFormatFlags.NoPadding).Width + Dpi.S(20)));
                npl.Size = new Size(npw, Dpi.S(22));
                npl.Location = new Point(card.Width - npw - Dpi.S(18), Dpi.S(38));
                card.Controls.Add(npl);
            }

            Label sl = new Label();
            sl.Tag = "aboutBackLabel";
            sl.Text = I18n.T("slogan");
            sl.ForeColor = Theme.Accent;
            sl.Font = new Font("Microsoft YaHei", 10f, FontStyle.Regular);
            sl.TextAlign = ContentAlignment.MiddleCenter;
            sl.Location = new Point(0, Dpi.S(124));
            sl.Size = new Size(card.Width, Dpi.S(24));
            card.Controls.Add(sl);

            Label feat = new Label();
            feat.Tag = "aboutBackLabel";
            feat.Text = I18n.T("aboutFeature");
            feat.ForeColor = Theme.Hint;
            feat.Font = new Font("Microsoft YaHei", 9f, FontStyle.Regular);
            feat.TextAlign = ContentAlignment.MiddleCenter;
            feat.Location = new Point(0, Dpi.S(156));
            feat.Size = new Size(card.Width, Dpi.S(24));
            card.Controls.Add(feat);

            // 积分与奖励 / 用户手册：主卡片下常显入口
            int entryTop = card.Top + card.Height + Dpi.S(14);
            Panel rewardCard = BuildAboutEntry(entryTop, "aboutRewardCard", "aboutReward", "aboutRewardHint", "aboutRewardButton",
                delegate { using (RewardsForm rf = new RewardsForm()) rf.ShowDialog(this); });
            Panel manualCard = BuildAboutEntry(rewardCard.Top + rewardCard.Height + Dpi.S(14), "aboutManualCard", "aboutManual", "aboutManualHint", "aboutManualButton",
                delegate { using (UserManualForm mf = new UserManualForm()) mf.ShowDialog(this); });

            // 软件更新：手动检查/安装 + 自动更新开关（常显，不再折叠进高级）
            int updateTop = manualCard.Top + manualCard.Height + Dpi.S(14);
            Panel updateCard = Card(updateTop, Dpi.S(74));
            updateCard.Name = "aboutUpdateCard";
            Label upTitle = new Label();
            upTitle.Text = I18n.T("aboutUpdateTitle");
            upTitle.Font = new Font("Microsoft YaHei", 10.5f, FontStyle.Bold);
            upTitle.ForeColor = Theme.Text;
            upTitle.AutoSize = true;
            upTitle.Location = new Point(Dpi.S(22), Dpi.S(15));
            updateCard.Controls.Add(upTitle);
            Button chk = Ui.ModernButton(I18n.T("checkUpdate"), true);
            chk.Name = "aboutUpdateButton";
            chk.Size = new Size(Dpi.S(104), Dpi.S(36));
            chk.Location = new Point(updateCard.Width - Dpi.S(104) - Dpi.S(22), (updateCard.Height - Dpi.S(36)) / 2);
            updateCard.Controls.Add(chk);
            CheckBox autoChk = new CheckBox();
            autoChk.Name = "aboutAutoUpdateCheck";
            autoChk.Text = I18n.T("autoUpdate");
            autoChk.Checked = AppData.AutoUpdate;
            autoChk.AutoSize = false;
            autoChk.Size = new Size(Dpi.S(96), Dpi.S(24));
            autoChk.Font = new Font("Microsoft YaHei", 9f);
            autoChk.ForeColor = Theme.Text;
            autoChk.BackColor = Theme.FieldBg;
            autoChk.FlatStyle = FlatStyle.Flat;
            autoChk.Cursor = Cursors.Hand;
            autoChk.Location = new Point(chk.Left - Dpi.S(12) - Dpi.S(96), (updateCard.Height - Dpi.S(24)) / 2);
            autoChk.CheckedChanged += delegate { AppData.AutoUpdate = autoChk.Checked; AppData.SaveSettings(); };
            updateCard.Controls.Add(autoChk);
            Label upHint = new Label();
            upHint.Name = "aboutUpdateHint";
            upHint.Text = UpdateService.IsBetaBuild()
                ? I18n.F("aboutUpdateHintBetaFmt", AppData.AppVersion)
                : I18n.F("aboutUpdateHintFmt", AppData.AppVersion);
            upHint.Font = new Font("Microsoft YaHei", 8.5f, FontStyle.Regular);
            upHint.ForeColor = Theme.Hint;
            upHint.AutoSize = false;
            upHint.AutoEllipsis = true;
            upHint.Location = new Point(Dpi.S(22), Dpi.S(42));
            upHint.Size = new Size(Math.Max(Dpi.S(80), autoChk.Left - Dpi.S(30)), Dpi.S(22));
            updateCard.Controls.Add(upHint);
            chk.Click += delegate { StartManualUpdate(chk); };

            // 朋友圈分享：放在入口卡片下方常显（不折叠进高级），自动生成带简书文章二维码的海报
            int shareTop = updateCard.Top + updateCard.Height + Dpi.S(18);
            Panel shareCard = Card(shareTop, Dpi.S(74));
            shareCard.Name = "aboutShareCard";
            Label shareTitle = new Label();
            shareTitle.Text = I18n.T("aboutShare");
            shareTitle.Font = new Font("Microsoft YaHei", 10.5f, FontStyle.Bold);
            shareTitle.ForeColor = Theme.Text;
            shareTitle.AutoSize = true;
            shareTitle.Location = new Point(Dpi.S(22), Dpi.S(15));
            shareCard.Controls.Add(shareTitle);
            Label shareHint = new Label();
            shareHint.Text = I18n.T("aboutShareHint");
            shareHint.Font = new Font("Microsoft YaHei", 8.5f, FontStyle.Regular);
            shareHint.ForeColor = Theme.Hint;
            shareHint.AutoSize = true;
            shareHint.Location = new Point(Dpi.S(22), Dpi.S(42));
            shareCard.Controls.Add(shareHint);
            Button shareBtn = Ui.ModernButton(I18n.T("aboutShareBtn"), true);
            shareBtn.Name = "aboutShareButton";
            shareBtn.Size = new Size(Dpi.S(104), Dpi.S(36));
            shareBtn.Location = new Point(shareCard.Width - Dpi.S(104) - Dpi.S(22), (shareCard.Height - Dpi.S(36)) / 2);
            shareBtn.Click += delegate
            {
                using (ShareMomentForm f = new ShareMomentForm()) f.ShowDialog(this);
            };
            shareCard.Controls.Add(shareBtn);

            // 更新 / 联系作者 / 卸载收进「高级」折叠区，默认隐藏
            int advTop = shareCard.Top + shareCard.Height + Dpi.S(18);
            int actTop = AdvSection(advTop, "about.adv", I18n.T("aboutAdvanced"), I18n.T("aboutAdvHint"));
            if (AdvOn("about.adv"))
            {
            Panel actCard = Card(actTop, Dpi.S(160));

            // 入口行：联系作者（纯文字按钮，不加 logo）+ 卸载；作者署名默认隐藏，悬停/点击联系作者才显示
            int ctcW = Dpi.S(168), unW = Dpi.S(120), btnH = Dpi.S(36), btnGap = Dpi.S(12);
            int rowW = ctcW + btnGap + unW;
            int rowX = (actCard.Width - rowW) / 2;
            int rowY = Dpi.S(24);

            Panel contact = new Panel();
            aboutContactChip = contact;
            contact.Name = "aboutContactChip";
            contact.Size = new Size(ctcW, btnH);
            contact.Location = new Point(rowX, rowY);
            contact.BackColor = Theme.FieldBg;
            contact.Cursor = Cursors.Hand;
            bool contactHover = false;
            contact.Paint += delegate(object s, PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                bool act = aboutAuthorPop != null && !aboutAuthorPop.IsDisposed && aboutAuthorPop.Visible;
                Rectangle cr = new Rectangle(0, 0, contact.Width - 1, contact.Height - 1);
                using (GraphicsPath gp = HubForm.RoundedPath(cr, Dpi.S(10)))
                {
                    using (SolidBrush b = new SolidBrush(act || contactHover ? Theme.AccentLight : Theme.RowBg))
                        g.FillPath(b, gp);
                    using (Pen pen = new Pen(act || contactHover ? Theme.Accent : Theme.Border, Math.Max(1f, Dpi.F)))
                        g.DrawPath(pen, gp);
                }
                using (Font f = new Font("Microsoft YaHei", 9.5f, FontStyle.Bold))
                using (SolidBrush tb = new SolidBrush(act || contactHover ? Theme.Accent : Theme.Text))
                using (StringFormat sf = new StringFormat(StringFormat.GenericTypographic))
                {
                    sf.Alignment = StringAlignment.Center;
                    sf.LineAlignment = StringAlignment.Center;
                    string txt = I18n.T("aboutContact");
                    g.DrawString(txt, f, tb, new RectangleF(0, -Dpi.F * 0.4f, contact.Width, contact.Height), sf);
                }
            };
            contact.MouseEnter += delegate { contactHover = true; contact.Invalidate(); AboutHoverAuthor(true); };
            contact.MouseLeave += delegate { contactHover = false; contact.Invalidate(); AboutHoverAuthor(false); };
            contact.Click += delegate { AboutToggleAuthorPop(); };
            actCard.Controls.Add(contact);

            // 卸载按钮与联系作者同一行
            Button uninstall = Ui.ModernButton(I18n.T("uninstall"), false);
            uninstall.Size = new Size(unW, btnH);
            uninstall.Location = new Point(rowX + ctcW + btnGap, rowY);
            uninstall.Click += delegate { TrayApp.Current.UninstallNow(); };
            actCard.Controls.Add(uninstall);

            // 导入加密定制奖励包（.ggwr）：AES-256-CBC + HMAC-SHA256，绑定本机安装指纹，防重放
            Button impPack = Ui.ModernButton(I18n.T("aboutImportPack"), false);
            impPack.Name = "aboutImportPackButton";
            impPack.Size = new Size(Dpi.S(220), btnH);
            impPack.Location = new Point((actCard.Width - Dpi.S(220)) / 2, Dpi.S(78));
            impPack.Click += delegate
            {
                using (OpenFileDialog ofd = new OpenFileDialog())
                {
                    ofd.Title = I18n.T("aboutImportTitle");
                    ofd.Filter = I18n.T("aboutImportFilter");
                    if (ofd.ShowDialog(this) != DialogResult.OK) return;
                    RewardPackResult rr = RewardPack.Import(ofd.FileName);
                    try { RewardPack.ClearCache(); } catch { }
                    MsgBox.Show(this, rr.Message, I18n.T("aboutImportTitle"), MessageBoxButtons.OK,
                        rr.Ok ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
                }
            };
            actCard.Controls.Add(impPack);

            // 作者署名浮层：默认隐藏，出现在联系作者按钮下方（向上小箭头）；悬停/点击联系作者才出现
            int popW = Dpi.S(320), popH = Dpi.S(92), arrowH = Dpi.S(8);
            Panel pop = new Panel();
            pop.Name = "aboutAuthorPop";
            pop.BackColor = Theme.RowBg;
            pop.Size = new Size(popW, popH);
            int px = contact.Left + (contact.Width - popW) / 2;
            px = Math.Max(Dpi.S(8), Math.Min(actCard.Width - popW - Dpi.S(8), px));
            int py = contact.Bottom + Dpi.S(4);
            pop.Location = new Point(px, py);
            pop.Visible = false;
            aboutAuthorPop = pop;

            Action applyRegion = delegate
            {
                if (pop.IsDisposed) return;
                int w = pop.Width, h = pop.Height, bodyH = h - arrowH;
                using (GraphicsPath bp = HubForm.RoundedPath(new Rectangle(0, arrowH, w, bodyH), Dpi.S(12)))
                using (GraphicsPath all = new GraphicsPath())
                {
                    all.AddPath(bp, false);
                    all.AddPolygon(new Point[] {
                        new Point(w / 2 - Dpi.S(9), arrowH + Dpi.S(2)),
                        new Point(w / 2 + Dpi.S(9), arrowH + Dpi.S(2)),
                        new Point(w / 2, Dpi.S(1)) });
                    pop.Region = new Region(all);
                }
            };
            pop.SizeChanged += delegate { applyRegion(); };
            applyRegion();

            pop.Paint += delegate(object s, PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                int w = pop.Width, h = pop.Height, bodyH = h - arrowH;
                using (GraphicsPath bp = HubForm.RoundedPath(new Rectangle(0, arrowH, w - 1, bodyH - 1), Dpi.S(12)))
                {
                    using (SolidBrush bg = new SolidBrush(Theme.RowBg)) g.FillPath(bg, bp);
                    using (Pen pen = new Pen(Theme.Border, Math.Max(1f, Dpi.F))) g.DrawPath(pen, bp);
                }
                PointF[] tri = new PointF[] {
                    new PointF(w / 2f - Dpi.S(9), arrowH + Dpi.S(2)),
                    new PointF(w / 2f + Dpi.S(9), arrowH + Dpi.S(2)),
                    new PointF(w / 2f, Dpi.S(1)) };
                using (SolidBrush ab = new SolidBrush(Theme.RowBg)) g.FillPolygon(ab, tri);
                using (Pen ap = new Pen(Theme.Border, Math.Max(1f, Dpi.F)))
                {
                    g.DrawLine(ap, tri[0], tri[2]);
                    g.DrawLine(ap, tri[2], tri[1]);
                }

                int xL = Dpi.S(16), valX = Dpi.S(82);
                int[] popRowY = { arrowH + Dpi.S(9), arrowH + Dpi.S(32), arrowH + Dpi.S(55) };
                string[] labs = { I18n.T("aboutAuthorRole"), I18n.T("aboutAuthorEmailLabel"), I18n.T("aboutAuthorBlogLabel") };
                string[] vals = { I18n.T("aboutAuthorName"), AboutAuthorEmail, I18n.T("aboutAuthorBlogText") };
                using (Font fl = new Font("Microsoft YaHei", 8.5f, FontStyle.Bold))
                using (Font fv = new Font("Microsoft YaHei", 9.2f, FontStyle.Regular))
                using (Font fvb = new Font("Microsoft YaHei", 9.4f, FontStyle.Bold))
                {
                    for (int i = 0; i < 3; i++)
                    {
                        bool hot = i > 0 && aboutAuthorHotLink == i;
                        if (hot)
                        {
                            Rectangle hr = new Rectangle(Dpi.S(8), popRowY[i] - Dpi.S(2), w - Dpi.S(16), Dpi.S(21));
                            using (GraphicsPath hp = HubForm.RoundedPath(hr, Dpi.S(6)))
                            using (SolidBrush hb = new SolidBrush(Theme.AccentLight)) g.FillPath(hb, hp);
                        }
                        TextRenderer.DrawText(g, labs[i], fl, new Point(xL, popRowY[i]), Theme.Accent, TextFormatFlags.NoPadding);
                        Font fUse = i == 0 ? fvb : fv;
                        TextRenderer.DrawText(g, vals[i], fUse, new Point(valX, popRowY[i]), Theme.Text, TextFormatFlags.NoPadding);
                        if (hot)
                        {
                            Size vsz = TextRenderer.MeasureText(g, vals[i], fUse, new Size(1000, 100), TextFormatFlags.NoPadding);
                            using (Pen up = new Pen(Theme.Accent, Math.Max(1f, Dpi.F)))
                                g.DrawLine(up, valX, popRowY[i] + vsz.Height, valX + vsz.Width, popRowY[i] + vsz.Height);
                        }
                    }
                }
            };
            pop.MouseEnter += delegate { if (aboutAuthorTimer != null) aboutAuthorTimer.Stop(); };
            pop.MouseLeave += delegate
            {
                if (aboutAuthorHotLink != 0) { aboutAuthorHotLink = 0; pop.Cursor = Cursors.Default; pop.Invalidate(); }
                AboutHoverAuthor(false);
            };
            pop.MouseMove += delegate(object s, MouseEventArgs me)
            {
                int hot = 0;
                if (me.Y >= arrowH + Dpi.S(30) && me.Y < arrowH + Dpi.S(52)) hot = 1;
                else if (me.Y >= arrowH + Dpi.S(53) && me.Y < arrowH + Dpi.S(76)) hot = 2;
                if (hot != aboutAuthorHotLink)
                {
                    aboutAuthorHotLink = hot;
                    pop.Cursor = hot > 0 ? Cursors.Hand : Cursors.Default;
                    pop.Invalidate();
                }
            };
            pop.Click += delegate
            {
                try
                {
                    if (aboutAuthorHotLink == 1) Process.Start("mailto:" + AboutAuthorEmail);
                    else if (aboutAuthorHotLink == 2) Process.Start(AboutAuthorBlogUrl);
                }
                catch { }
            };
            actCard.Controls.Add(pop);
            pop.BringToFront();

            aboutAuthorTimer = new System.Windows.Forms.Timer();
            aboutAuthorTimer.Interval = 200;
            aboutAuthorTimer.Tick += delegate
            {
                if (aboutAuthorPinned || aboutAuthorPop == null || aboutAuthorPop.IsDisposed) { aboutAuthorTimer.Stop(); return; }
                Point cp = Cursor.Position;
                bool inChip = aboutContactChip != null && !aboutContactChip.IsDisposed &&
                    aboutContactChip.RectangleToScreen(aboutContactChip.ClientRectangle).Contains(cp);
                bool inPop = aboutAuthorPop.Visible && aboutAuthorPop.RectangleToScreen(aboutAuthorPop.ClientRectangle).Contains(cp);
                if (!inChip && !inPop)
                {
                    aboutAuthorPop.Visible = false;
                    aboutAuthorTimer.Stop();
                    if (aboutContactChip != null && !aboutContactChip.IsDisposed) aboutContactChip.Invalidate();
                }
            };
            }   // if (AdvOn("about.adv"))
        }

        // 手动检查更新：检查 → 下载 → 启动安装包 /S /UPDATE，最终只由安装包弹出更新结果
        void StartManualUpdate(Button chk)
        {
            if (chk == null || chk.IsDisposed) return;
            if (AppData.IntranetMode)
            {
                MsgBox.Show(this, I18n.T("netModeCheckUpdateBlocked"), I18n.T("appName"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (!UpdateService.TryBegin())
            {
                MsgBox.Show(this, I18n.T("updateBusy"), I18n.T("appName"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            chk.Enabled = false;
            chk.Text = I18n.T("updateChecking");
            try
            {
                UpdateChecker.Check(delegate(UpdateChecker.Result r)
                {
                    try
                    {
                        Action go = delegate { ContinueManualUpdate(chk, r); };
                        if (InvokeRequired) BeginInvoke(new MethodInvoker(go)); else go();
                    }
                    catch { UpdateService.End(); }
                });
            }
            catch { UpdateService.End(); ResetUpdateButton(chk); }
        }

        void ContinueManualUpdate(Button chk, UpdateChecker.Result r)
        {
            if (r == null || !r.Ok)
            {
                UpdateService.End();
                ResetUpdateButton(chk);
                MsgBox.Show(this, I18n.F("updateFail", r == null ? "" : r.Error), I18n.T("appName"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (UpdateChecker.CompareWithLocal(r.Version) <= 0)
            {
                UpdateService.End();
                ResetUpdateButton(chk);
                MsgBox.Show(this, I18n.T("updateLatest") + "  v" + AppData.AppVersion, I18n.T("appName"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (chk != null && !chk.IsDisposed) chk.Text = I18n.T("updateDownloading");
            UpdateService.ApplyAsync(r, delegate(int pct)
            {
                try
                {
                    if (IsDisposed) return;
                    Action setText = delegate { if (chk != null && !chk.IsDisposed) chk.Text = I18n.F("updateDownloadingPct", pct); };
                    if (InvokeRequired) BeginInvoke(new MethodInvoker(setText)); else setText();
                }
                catch { }
            }, delegate(string err)
            {
                if (!string.IsNullOrEmpty(err)) UpdateService.End();
                try
                {
                    if (IsDisposed) return;
                    Action done = delegate
                    {
                        if (!string.IsNullOrEmpty(err))
                        {
                            ResetUpdateButton(chk);
                            MsgBox.Show(this, I18n.F("updateInstallFail", err), I18n.T("appName"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        }
                        else if (chk != null && !chk.IsDisposed)
                        {
                            chk.Text = I18n.T("updateApplying");
                        }
                    };
                    if (InvokeRequired) BeginInvoke(new MethodInvoker(done)); else done();
                }
                catch { }
            });
        }

        void ResetUpdateButton(Button chk)
        {
            if (chk != null && !chk.IsDisposed) { chk.Enabled = true; chk.Text = I18n.T("checkUpdate"); }
        }
    }

    // 朋友圈分享：优先使用打包进 exe 的正式分享海报（share_poster.png），支持复制/保存海报与分享文案。
    // 正式海报缺失时回退到程序内实时绘制底图并叠加二维码。
    class ShareMomentForm : Form
    {
        Bitmap poster;
        string shareText;
        Label status;

        public ShareMomentForm()
        {
            Text = I18n.T("shareTitle");
            AutoScaleMode = AutoScaleMode.None;
            Icon = Ui.AppIcon();
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MinimizeBox = false;
            MaximizeBox = false;
            ShowInTaskbar = false;
            KeyPreview = true;
            ClientSize = new Size(Dpi.S(740), Dpi.S(560));
            BackColor = Theme.WindowBg;
            Ui.ApplyDialogStyle(this);
            ForeColor = Theme.Text;
            Font = new Font("Microsoft YaHei", 9f);

            poster = BuildSharePoster();
            shareText = BuildShareText();

            Label pcap = new Label();
            pcap.Text = I18n.T("sharePosterCap");
            pcap.Font = new Font("Microsoft YaHei", 10f, FontStyle.Bold);
            pcap.ForeColor = Theme.Text;
            pcap.AutoSize = true;
            pcap.Location = new Point(Dpi.S(24), Dpi.S(20));
            Controls.Add(pcap);

            Panel posterFrame = new Panel();
            posterFrame.BackColor = Theme.FieldBg;
            posterFrame.SetBounds(Dpi.S(24), Dpi.S(50), Dpi.S(300), Dpi.S(400));
            posterFrame.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen p = new Pen(Theme.Border, 1)) e.Graphics.DrawRectangle(p, 0, 0, posterFrame.Width - 1, posterFrame.Height - 1);
            };
            PictureBox preview = new PictureBox();
            preview.Name = "sharePosterPreview";
            preview.SizeMode = PictureBoxSizeMode.Zoom;
            preview.BackColor = Theme.FieldBg;
            preview.Image = poster;
            preview.SetBounds(1, 1, posterFrame.Width - 2, posterFrame.Height - 2);
            posterFrame.Controls.Add(preview);
            Controls.Add(posterFrame);

            Label pmeta = new Label();
            pmeta.Text = AppData.Lang == "en" ? "PNG · 1440 × 2160 · QR code included" : "PNG · 1440 × 2160 · 已自动附带二维码";
            pmeta.Font = new Font("Microsoft YaHei", 8.2f);
            pmeta.ForeColor = Theme.Hint;
            pmeta.AutoSize = false;
            pmeta.SetBounds(Dpi.S(24), Dpi.S(460), Dpi.S(300), Dpi.S(38));
            Controls.Add(pmeta);

            Label title = new Label();
            title.Text = I18n.T("shareTitle");
            title.Font = new Font("Microsoft YaHei", 13.5f, FontStyle.Bold);
            title.ForeColor = Theme.Text;
            title.AutoSize = true;
            title.Location = new Point(Dpi.S(344), Dpi.S(16));
            Controls.Add(title);

            Label desc = new Label();
            desc.Text = I18n.T("shareDesc");
            desc.Font = new Font("Microsoft YaHei", 8.8f);
            desc.ForeColor = Theme.Hint;
            desc.AutoSize = false;
            desc.SetBounds(Dpi.S(344), Dpi.S(48), Dpi.S(372), Dpi.S(46));
            Controls.Add(desc);

            Panel qrCard = new Panel();
            qrCard.BackColor = Theme.FieldBg;
            qrCard.SetBounds(Dpi.S(344), Dpi.S(104), Dpi.S(372), Dpi.S(142));
            qrCard.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen p = new Pen(Theme.Border, 1)) e.Graphics.DrawRectangle(p, 0, 0, qrCard.Width - 1, qrCard.Height - 1);
            };
            PictureBox qrBox = new PictureBox();
            qrBox.Name = "shareQr";
            qrBox.BackColor = Color.White;
            qrBox.SizeMode = PictureBoxSizeMode.Zoom;
            Bitmap qr = QrCode.Render(SettingsForm.AboutShareArticleUrl, 4, 2);
            if (qr != null) qrBox.Image = qr;
            qrBox.SetBounds(Dpi.S(16), Dpi.S(13), Dpi.S(116), Dpi.S(116));
            qrCard.Controls.Add(qrBox);

            Label qrT = new Label();
            qrT.Text = I18n.T("shareQrTitle");
            qrT.Font = new Font("Microsoft YaHei", 10.5f, FontStyle.Bold);
            qrT.ForeColor = Theme.Text;
            qrT.AutoSize = true;
            qrT.Location = new Point(Dpi.S(146), Dpi.S(18));
            qrCard.Controls.Add(qrT);

            Label qrSub = new Label();
            qrSub.Text = I18n.T("shareQrSub");
            qrSub.Font = new Font("Microsoft YaHei", 8.5f);
            qrSub.ForeColor = Theme.Hint;
            qrSub.AutoSize = true;
            qrSub.Location = new Point(Dpi.S(146), Dpi.S(44));
            qrCard.Controls.Add(qrSub);

            Label qrUrl = new Label();
            qrUrl.Text = SettingsForm.AboutShareArticleUrl.Replace("/p/", "/p/\n");
            qrUrl.Font = new Font("Microsoft YaHei", 8.5f);
            qrUrl.ForeColor = Theme.Accent;
            qrUrl.AutoSize = false;
            qrUrl.SetBounds(Dpi.S(146), Dpi.S(68), Dpi.S(216), Dpi.S(42));
            qrCard.Controls.Add(qrUrl);
            Controls.Add(qrCard);

            Label copyLab = new Label();
            copyLab.Text = I18n.T("shareCopyLabel");
            copyLab.Font = new Font("Microsoft YaHei", 9.5f, FontStyle.Bold);
            copyLab.ForeColor = Theme.Text;
            copyLab.AutoSize = true;
            copyLab.Location = new Point(Dpi.S(344), Dpi.S(258));
            Controls.Add(copyLab);

            TextBox shareBox = new TextBox();
            shareBox.Multiline = true;
            shareBox.ReadOnly = true;
            shareBox.ScrollBars = ScrollBars.None;
            shareBox.BackColor = Theme.FieldBg;
            shareBox.ForeColor = Theme.Text;
            shareBox.BorderStyle = BorderStyle.FixedSingle;
            shareBox.Font = new Font("Microsoft YaHei", 8.8f);
            shareBox.Text = shareText;
            shareBox.SetBounds(Dpi.S(344), Dpi.S(282), Dpi.S(372), Dpi.S(122));
            Controls.Add(shareBox);
            ThinTextScroll.Attach(shareBox);

            Button copyTextBtn = Ui.ModernButton(I18n.T("shareCopyBtn"), false);
            copyTextBtn.Name = "shareCopyTextButton";
            copyTextBtn.Size = new Size(Dpi.S(178), Dpi.S(32));
            copyTextBtn.Location = new Point(Dpi.S(344), Dpi.S(416));
            copyTextBtn.Click += delegate
            {
                try
                {
                    Clipboard.SetText(shareText);
                    SetStatus(I18n.T("shareTextCopied"), false);
                }
                catch (Exception ex) { SetStatus(I18n.F("shareCopyFail", ex.Message), true); }
            };
            Controls.Add(copyTextBtn);

            Button openBtn = Ui.ModernButton(I18n.T("shareOpenArticle"), false);
            openBtn.Name = "shareOpenArticleButton";
            openBtn.Size = new Size(Dpi.S(178), Dpi.S(32));
            openBtn.Location = new Point(Dpi.S(538), Dpi.S(416));
            openBtn.Click += delegate
            {
                try { Process.Start(SettingsForm.AboutShareArticleUrl); } catch { }
            };
            Controls.Add(openBtn);

            Label wechatHint = new Label();
            wechatHint.Text = I18n.T("shareWechatHint");
            wechatHint.Font = new Font("Microsoft YaHei", 8.2f);
            wechatHint.ForeColor = Theme.Hint;
            wechatHint.AutoSize = false;
            wechatHint.SetBounds(Dpi.S(344), Dpi.S(456), Dpi.S(372), Dpi.S(42));
            Controls.Add(wechatHint);

            Button saveBtn = Ui.ModernButton(I18n.T("shareSavePoster"), false);
            saveBtn.Name = "shareSavePosterButton";
            saveBtn.Size = new Size(Dpi.S(144), Dpi.S(34));
            saveBtn.Location = new Point(Dpi.S(24), Dpi.S(508));
            saveBtn.Click += delegate
            {
                using (SaveFileDialog d = new SaveFileDialog())
                {
                    d.Title = I18n.T("shareSaveTitle");
                    d.Filter = "PNG|*.png";
                    d.FileName = AppData.Lang == "en" ? "GeGeWu-Moments.png" : "GeGeWu-朋友圈分享.png";
                    d.RestoreDirectory = true;
                    if (d.ShowDialog(this) != DialogResult.OK) return;
                    try
                    {
                        poster.Save(d.FileName, ImageFormat.Png);
                        SetStatus(I18n.T("shareSaveOk") + d.FileName, false);
                    }
                    catch (Exception ex)
                    {
                        MsgBox.Show(this, I18n.F("shareCopyFail", ex.Message), I18n.T("appName"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                }
            };
            Controls.Add(saveBtn);

            Button copyPosterBtn = Ui.ModernButton(I18n.T("shareCopyPoster"), true);
            copyPosterBtn.Name = "shareCopyPosterButton";
            copyPosterBtn.Size = new Size(Dpi.S(144), Dpi.S(34));
            copyPosterBtn.Location = new Point(Dpi.S(180), Dpi.S(508));
            copyPosterBtn.Click += delegate
            {
                try
                {
                    Clipboard.SetImage(poster);
                    SetStatus(I18n.T("sharePosterCopied"), false);
                }
                catch (Exception ex) { SetStatus(I18n.F("shareCopyFail", ex.Message), true); }
            };
            Controls.Add(copyPosterBtn);

            status = new Label();
            status.Name = "shareStatus";
            status.Text = "";
            status.Font = new Font("Microsoft YaHei", 8.3f);
            status.ForeColor = Theme.Hint;
            status.AutoSize = false;
            status.AutoEllipsis = true;
            status.TextAlign = ContentAlignment.MiddleLeft;
            status.SetBounds(Dpi.S(344), Dpi.S(508), Dpi.S(264), Dpi.S(34));
            Controls.Add(status);

            Button closeBtn = Ui.ModernButton(I18n.T("shareClose"), false);
            closeBtn.Name = "shareCloseButton";
            closeBtn.Size = new Size(Dpi.S(92), Dpi.S(34));
            closeBtn.Location = new Point(Dpi.S(624), Dpi.S(508));
            closeBtn.Click += delegate { Close(); };
            Controls.Add(closeBtn);

            Shown += delegate
            {
                try { ActiveControl = copyPosterBtn; shareBox.Select(0, 0); } catch { }
            };
            KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Escape) Close();
            };
            FormClosed += delegate
            {
                try { preview.Image = null; poster.Dispose(); } catch { }
            };
        }

        void SetStatus(string text, bool error)
        {
            if (status == null || status.IsDisposed) return;
            status.Text = text;
            status.ForeColor = error ? Color.FromArgb(210, 78, 64) : Theme.Accent;
        }

        static Bitmap LoadResourceBitmap(string name)
        {
            try
            {
                using (Stream st = typeof(SettingsForm).Assembly.GetManifestResourceStream(name))
                {
                    if (st == null) return null;
                    using (Image img = Image.FromStream(st)) return new Bitmap(img);
                }
            }
            catch { return null; }
        }

        public static Bitmap BuildSharePosterForProbe()
        {
            return BuildSharePoster();
        }

        static Bitmap BuildSharePoster()
        {
            // 优先使用打包进 exe 的正式分享海报（1440×2160），保证安装包内展示与对外发布图一致
            Bitmap embedded = LoadResourceBitmap("share_poster.png");
            if (embedded != null) return embedded;

            // 2 倍图输出 1440×2160，保证朋友圈/保存后截图文字与界面线条清晰
            const int scale = 2;
            Bitmap bmp = new Bitmap(720 * scale, 1080 * scale, PixelFormat.Format32bppArgb);
            try
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.ScaleTransform(scale, scale);
                    DrawPosterBase(g);
                    DrawPosterQr(g);
                }
            }
            catch { }
            return bmp;
        }

        static void DrawPosterSection(Graphics g, int y, string no, string title, string right,
            Font fNo, Font fTitle, Font fHint, Brush ink, Brush orange, Brush hint)
        {
            using (SolidBrush bar = new SolidBrush(Color.FromArgb(232, 151, 44)))
            using (GraphicsPath bp = HubForm.RoundedPath(new Rectangle(48, y + 7, 3, 17), 1))
                g.FillPath(bar, bp);
            g.DrawString(no, fNo, orange, new PointF(58, y + 2));
            g.DrawString(title, fTitle, ink, new PointF(79, y - 2));
            using (StringFormat far = new StringFormat())
            {
                far.Alignment = StringAlignment.Far;
                g.DrawString(right, fHint, hint, new RectangleF(300, y + 3, 372, 18), far);
            }
        }

        static void DrawPosterShot(Graphics g, string resName, Rectangle rect, int radius, Color border)
        {
            Bitmap shot = LoadResourceBitmap(resName);
            if (shot == null) return;
            using (GraphicsPath clip = HubForm.RoundedPath(rect, radius))
            {
                GraphicsState st = g.Save();
                g.SetClip(clip);
                InterpolationMode oldIm = g.InterpolationMode;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(shot, rect);
                g.InterpolationMode = oldIm;
                g.Restore(st);
                using (Pen pen = new Pen(border, 1f)) g.DrawPath(pen, clip);
            }
            shot.Dispose();
        }

        static void DrawPosterBase(Graphics g)
        {
            // 暖象牙纸感底色，商务画册风：灵动岛四卡 + 格格传书真实界面（用户面板 / 群聊窗口）
            using (LinearGradientBrush bg = new LinearGradientBrush(new Rectangle(0, 0, 720, 1080),
                Color.FromArgb(251, 247, 239), Color.FromArgb(239, 225, 203), 90f))
                g.FillRectangle(bg, 0, 0, 720, 1080);
            using (SolidBrush glow1 = new SolidBrush(Color.FromArgb(36, 232, 151, 44))) g.FillEllipse(glow1, 505, -150, 360, 360);
            using (SolidBrush glow2 = new SolidBrush(Color.FromArgb(26, 206, 156, 78))) g.FillEllipse(glow2, -170, 840, 360, 360);
            using (SolidBrush glow3 = new SolidBrush(Color.FromArgb(26, 255, 255, 255))) g.FillEllipse(glow3, 430, 720, 260, 260);

            Color inkC = Color.FromArgb(24, 33, 47);
            Color subC = Color.FromArgb(82, 94, 111);
            Color hintC = Color.FromArgb(122, 112, 96);
            Color amberC = Color.FromArgb(190, 122, 30);
            Color orangeC = Color.FromArgb(232, 151, 44);
            Color lineC = Color.FromArgb(219, 204, 181);
            Color cardC = Color.FromArgb(255, 252, 246);
            Color cardLineC = Color.FromArgb(228, 214, 191);

            using (SolidBrush ink = new SolidBrush(inkC))
            using (SolidBrush sub = new SolidBrush(subC))
            using (SolidBrush hint = new SolidBrush(hintC))
            using (SolidBrush amber = new SolidBrush(amberC))
            using (SolidBrush orange = new SolidBrush(orangeC))
            {
                // 顶部品牌行
                using (SolidBrush brandBar = new SolidBrush(orangeC))
                using (GraphicsPath bp = HubForm.RoundedPath(new Rectangle(48, 27, 5, 22), 2))
                    g.FillPath(brandBar, bp);
                using (Font fBrand = new Font("Microsoft YaHei", 23f, FontStyle.Bold, GraphicsUnit.Pixel))
                    g.DrawString("GeGeWu 格格坞", fBrand, ink, new PointF(62, 22));
                using (Font fTag = new Font("Microsoft YaHei", 12.5f, FontStyle.Regular, GraphicsUnit.Pixel))
                using (StringFormat far = new StringFormat())
                {
                    far.Alignment = StringAlignment.Far;
                    g.DrawString("Windows 桌面效率与沟通中枢", fTag, amber, new RectangleF(360, 32, 312, 20), far);
                }
                using (Pen topLine = new Pen(lineC, 1f)) g.DrawLine(topLine, 48, 62, 672, 62);

                // 主标题
                using (Font fT1 = new Font("Microsoft YaHei", 35f, FontStyle.Bold, GraphicsUnit.Pixel))
                    g.DrawString("一个格格坞，", fT1, ink, new PointF(48, 68));
                using (Font fT2 = new Font("Microsoft YaHei", 38f, FontStyle.Bold, GraphicsUnit.Pixel))
                    g.DrawString("管好整台 Windows", fT2, ink, new PointF(48, 106));
                using (Font fSub = new Font("Microsoft YaHei", 16f, FontStyle.Regular, GraphicsUnit.Pixel))
                    g.DrawString("桌面收纳 · 文档/程序管理 · 天气待办 · 局域网隐私传书", fSub, sub, new PointF(48, 156));

                // 适用人群条
                Rectangle ab = new Rectangle(48, 177, 624, 23);
                using (GraphicsPath abp = HubForm.RoundedPath(ab, 11))
                {
                    using (SolidBrush abg = new SolidBrush(Color.FromArgb(250, 239, 221))) g.FillPath(abg, abp);
                    using (Pen abpen = new Pen(Color.FromArgb(226, 205, 173), 1f)) g.DrawPath(abpen, abp);
                }
                using (SolidBrush abar = new SolidBrush(orangeC))
                using (GraphicsPath abarp = HubForm.RoundedPath(new Rectangle(60, 184, 3, 10), 1))
                    g.FillPath(abar, abarp);
                using (Font fAudL = new Font("Microsoft YaHei", 11f, FontStyle.Bold, GraphicsUnit.Pixel))
                    g.DrawString("适用人群", fAudL, amber, new PointF(68, 183));
                using (Pen audSep = new Pen(Color.FromArgb(220, 200, 170), 1f)) g.DrawLine(audSep, 126, 183, 126, 195);
                using (Font fAud = new Font("Microsoft YaHei", 11.2f, FontStyle.Regular, GraphicsUnit.Pixel))
                    g.DrawString("企业内网团队 · 职场办公族 · 开发者 / 运维 · 学生党 · Win7 老电脑用户", fAud, sub, new PointF(134, 183));

                // 01 灵动岛（四卡紧凑展示）
                using (Font fSecNo = new Font("Microsoft YaHei", 10.5f, FontStyle.Bold, GraphicsUnit.Pixel))
                using (Font fSec = new Font("Microsoft YaHei", 17.5f, FontStyle.Bold, GraphicsUnit.Pixel))
                using (Font fSecHint = new Font("Microsoft YaHei", 11.5f, FontStyle.Regular, GraphicsUnit.Pixel))
                    DrawPosterSection(g, 204, "01", "灵动岛 · 一屏管理桌面", "文档 / 程序 / 天气 / 待办",
                        fSecNo, fSec, fSecHint, ink, orange, hint);

                string[] titles = { "文档管理", "程序管理", "格格天气", "待办提醒" };
                string[] tags = { "桌面收纳", "快捷启动", "7 日预报", "到点提醒" };
                string[] resNames = { "share_doc.png", "share_prog.png", "share_weather.png", "share_todo.png" };
                int cardW = 302, cardH = 106, gapX = 20, gapY = 8, gridX = 48, gridY = 230;
                using (Font fName = new Font("Microsoft YaHei", 15.5f, FontStyle.Bold, GraphicsUnit.Pixel))
                using (Font fTagC = new Font("Microsoft YaHei", 10.5f, FontStyle.Regular, GraphicsUnit.Pixel))
                using (StringFormat far = new StringFormat())
                {
                    far.Alignment = StringAlignment.Far;
                    for (int i = 0; i < 4; i++)
                    {
                        int col = i % 2, row = i / 2;
                        Rectangle cr = new Rectangle(gridX + col * (cardW + gapX), gridY + row * (cardH + gapY), cardW, cardH);
                        using (GraphicsPath shp = HubForm.RoundedPath(new Rectangle(cr.X + 1, cr.Y + 3, cr.Width, cr.Height), 14))
                        using (SolidBrush shb = new SolidBrush(Color.FromArgb(20, 80, 54, 24))) g.FillPath(shb, shp);
                        using (GraphicsPath cp = HubForm.RoundedPath(cr, 14))
                        {
                            using (SolidBrush cb = new SolidBrush(cardC)) g.FillPath(cb, cp);
                            using (Pen cpen = new Pen(cardLineC, 1f)) g.DrawPath(cpen, cp);
                        }
                        g.DrawString(titles[i], fName, ink, new PointF(cr.X + 14, cr.Y + 4));
                        g.DrawString(tags[i], fTagC, hint, new RectangleF(cr.Right - 114, cr.Y + 8, 100, 16), far);
                        DrawPosterShot(g, resNames[i], new Rectangle(cr.X + 21, cr.Y + 25, 260, 76), 8, cardLineC);
                    }
                }
                using (Font fCap = new Font("Microsoft YaHei", 11.3f, FontStyle.Regular, GraphicsUnit.Pixel))
                    g.DrawString("文件自动收纳与一键刷新 · 常用程序集中启动 · 7 日预报与穿衣建议 · 活动/喝水到点提醒", fCap, sub, new PointF(48, 450));

                // 02 格格传书（好友与群聊混排用户面板 + 群聊窗口）
                using (Font fSecNo = new Font("Microsoft YaHei", 10.5f, FontStyle.Bold, GraphicsUnit.Pixel))
                using (Font fSec = new Font("Microsoft YaHei", 17.5f, FontStyle.Bold, GraphicsUnit.Pixel))
                using (Font fSecHint = new Font("Microsoft YaHei", 11.5f, FontStyle.Regular, GraphicsUnit.Pixel))
                    DrawPosterSection(g, 474, "02", "格格传书 · 局域网隐私协作", "大文件 · 隐私聊天 · 兼容飞秋 / 内网通",
                        fSecNo, fSec, fSecHint, ink, orange, hint);

                Rectangle cc = new Rectangle(48, 498, 624, 358);
                using (GraphicsPath shp = HubForm.RoundedPath(new Rectangle(cc.X + 1, cc.Y + 4, cc.Width, cc.Height), 16))
                using (SolidBrush shb = new SolidBrush(Color.FromArgb(20, 80, 54, 24))) g.FillPath(shb, shp);
                using (GraphicsPath cp = HubForm.RoundedPath(cc, 16))
                {
                    using (SolidBrush cb = new SolidBrush(cardC)) g.FillPath(cb, cp);
                    using (Pen cpen = new Pen(cardLineC, 1f)) g.DrawPath(cpen, cp);
                }
                DrawPosterShot(g, "share_cs_users.png", new Rectangle(87, 510, 178, 334), 10, cardLineC);
                DrawPosterShot(g, "share_cs_chat.png", new Rectangle(273, 510, 361, 334), 10, cardLineC);

                // 传书亮点四胶囊
                string[] chips = { "大文件传输 · 断点续传", "隐私聊天 · 点对点直连", "保密性好 · 数据留在本地", "兼容飞秋 / 内网通" };
                int chipW = 151, chipH = 26, chipGap = 6, chipY = 864;
                using (Font fChip = new Font("Microsoft YaHei", 10.5f, FontStyle.Bold, GraphicsUnit.Pixel))
                using (SolidBrush chipTx = new SolidBrush(Color.FromArgb(46, 57, 73)))
                using (StringFormat cfmt = new StringFormat())
                {
                    cfmt.Alignment = StringAlignment.Center;
                    cfmt.LineAlignment = StringAlignment.Center;
                    for (int i = 0; i < chips.Length; i++)
                    {
                        Rectangle chipR = new Rectangle(48 + i * (chipW + chipGap), chipY, chipW, chipH);
                        using (GraphicsPath chp = HubForm.RoundedPath(chipR, 13))
                        {
                            using (SolidBrush chbg = new SolidBrush(Color.FromArgb(255, 250, 241))) g.FillPath(chbg, chp);
                            using (Pen chpen = new Pen(Color.FromArgb(228, 212, 188), 1f)) g.DrawPath(chpen, chp);
                        }
                        g.DrawString(chips[i], fChip, chipTx, new RectangleF(chipR.X, chipR.Y, chipR.Width, chipR.Height), cfmt);
                    }
                }

                using (Pen sep = new Pen(lineC, 1f)) g.DrawLine(sep, 48, 898, 672, 898);

                // 底部双码：Gitee 仓库 + 简书文章
                using (Font fQrTitle = new Font("Microsoft YaHei", 18.5f, FontStyle.Bold, GraphicsUnit.Pixel))
                    g.DrawString("扫码查看简书文章与 Gitee 仓库", fQrTitle, ink, new PointF(48, 900));
                using (SolidBrush accent = new SolidBrush(orangeC))
                using (GraphicsPath ap = HubForm.RoundedPath(new Rectangle(48, 932, 46, 4), 2))
                    g.FillPath(accent, ap);
                using (Font fQrSub = new Font("Microsoft YaHei", 12.2f, FontStyle.Regular, GraphicsUnit.Pixel))
                    g.DrawString("微信扫一扫，看文章 / 逛 Gitee 仓库", fQrSub, sub, new PointF(48, 940));

                using (SolidBrush dot = new SolidBrush(orangeC)) g.FillEllipse(dot, 48, 981, 7, 7);
                using (Font fOs = new Font("Microsoft YaHei", 15.5f, FontStyle.Bold, GraphicsUnit.Pixel))
                    g.DrawString("支持 Win7 及以上", fOs, ink, new PointF(64, 972));
                using (Font fSpec = new Font("Microsoft YaHei", 11.2f, FontStyle.Regular, GraphicsUnit.Pixel))
                    g.DrawString("32/64 位 · 单 exe · 零第三方 DLL · 本地优先 · 无广告 · 无统计", fSpec, sub, new PointF(48, 998));
                using (Font fRepoP = new Font("Microsoft YaHei", 11.2f, FontStyle.Bold, GraphicsUnit.Pixel))
                using (Font fRepoU = new Font("Microsoft YaHei", 11.2f, FontStyle.Regular, GraphicsUnit.Pixel))
                {
                    float rpx = 48;
                    g.DrawString("Gitee 仓库", fRepoP, amber, new PointF(rpx, 1020));
                    rpx += g.MeasureString("Gitee 仓库", fRepoP).Width + 8;
                    g.DrawString("gitee.com/Kissen/GeGeWu", fRepoU, ink, new PointF(rpx, 1020));
                }
                using (Font fFoot = new Font("Microsoft YaHei", 10.8f, FontStyle.Regular, GraphicsUnit.Pixel))
                    g.DrawString("更多组件：格格搜索 · 格格极磁 · 格格音乐 · 格格宝盒（详见简书文章）", fFoot, hint, new PointF(48, 1048));
            }
        }

        static void DrawPosterQrTile(Graphics g, string url, Rectangle tile, string label, string caption, Brush ink, Brush hint)
        {
            using (GraphicsPath shp = HubForm.RoundedPath(new Rectangle(tile.X + 1, tile.Y + 4, tile.Width, tile.Height), 12))
            using (SolidBrush shb = new SolidBrush(Color.FromArgb(26, 80, 54, 24))) g.FillPath(shb, shp);
            using (GraphicsPath gp = HubForm.RoundedPath(tile, 12))
            {
                using (SolidBrush white = new SolidBrush(Color.White)) g.FillPath(white, gp);
                using (Pen pen = new Pen(Color.FromArgb(201, 134, 43), 2f)) g.DrawPath(pen, gp);
            }
            Bitmap qr = QrCode.Render(url, 8, 2);
            if (qr != null)
            {
                int maxSide = tile.Width - 8;
                int dw = qr.Width, dh = qr.Height;
                if (dw > maxSide) { dh = Math.Max(1, dh * maxSide / dw); dw = maxSide; }
                if (dh > maxSide) { dw = Math.Max(1, dw * maxSide / dh); dh = maxSide; }
                int qx = tile.X + (tile.Width - dw) / 2;
                int qy = tile.Y + (tile.Height - dh) / 2;
                InterpolationMode oldIm = g.InterpolationMode;
                PixelOffsetMode oldPx = g.PixelOffsetMode;
                g.InterpolationMode = (dw == qr.Width && dh == qr.Height) ? InterpolationMode.NearestNeighbor : InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.DrawImage(qr, new Rectangle(qx, qy, dw, dh), 0, 0, qr.Width, qr.Height, GraphicsUnit.Pixel);
                g.InterpolationMode = oldIm;
                g.PixelOffsetMode = oldPx;
                qr.Dispose();
            }
            using (Font fTitle = new Font("Microsoft YaHei", 11.5f, FontStyle.Bold, GraphicsUnit.Pixel))
            using (Font fCap = new Font("Microsoft YaHei", 10f, FontStyle.Regular, GraphicsUnit.Pixel))
            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = StringAlignment.Center;
                g.DrawString(label, fTitle, ink, new RectangleF(tile.X - 6, tile.Bottom + 4, tile.Width + 12, 16), sf);
                g.DrawString(caption, fCap, hint, new RectangleF(tile.X - 6, tile.Bottom + 20, tile.Width + 12, 14), sf);
            }
        }

        static void DrawPosterQr(Graphics g)
        {
            using (SolidBrush ink = new SolidBrush(Color.FromArgb(24, 33, 47)))
            using (SolidBrush hint = new SolidBrush(Color.FromArgb(110, 101, 86)))
            {
                DrawPosterQrTile(g, SettingsForm.AboutRepoUrl, new Rectangle(428, 904, 114, 114), "Gitee 仓库", "微信扫一扫", ink, hint);
                DrawPosterQrTile(g, SettingsForm.AboutShareArticleUrl, new Rectangle(558, 904, 114, 114), "简书文章", "微信扫一扫", ink, hint);
            }
        }

        static string BuildShareText()
        {
            if (AppData.Lang == "en")
                return "Been using GeGeWu lately — one app with 8 handy tools for desktop organization, reminders, weather and LAN file transfer. Sending big files no longer means fighting cloud drives, chat history stays on my PC, and it runs on older Windows 7 machines. No ads, no sign-in — scan the QR code to learn more.";
            return "最近在用格格坞 GeGeWu，一个软件包含 8 个实用工具：桌面整理、提醒、天气和局域网传书这些常用的都有。传大文件不用折腾网盘，聊天记录留在自己电脑上，Win7 老机器也能跑。没广告、不登录，扫码就能看介绍。";
        }
    }

    // ===================== 借鉴飞秋的「兼容与高级设置」=====================
    // 五个分页与飞秋设置一一对应：个人资料 / 网络 / 显示 / 个性 / 网段好友 IP
    class CsCompatForm : Form
    {
        // 标签列加宽到 254（CX-LX-8），最长项「发送文件网速限制（0 不限，值越大越慢）」不再被截断
        const int LX = 22, CX = 284, CW = 212, LW = 254;
        TabControl tabs;
        ToolTip tips;
        class P
        {
            public TabPage T;
            public int Y;
            public P(TabControl tc, string name)
            {
                T = new TabPage(name);
                T.BackColor = Theme.FieldBg;
                T.AutoScroll = true;
                tc.TabPages.Add(T);
                Y = 16;   // 逻辑坐标，控件定位时统一 Dpi.S
            }
            public void Next(int step) { Y += step; }
        }

        public CsCompatForm()
        {
            Text = "兼容与高级设置";
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MinimizeBox = false; MaximizeBox = false; ShowInTaskbar = false;
            Font = new Font("Microsoft YaHei", 9f);
            BackColor = Theme.WindowBg;
            Ui.ApplyDialogStyle(this);
            ForeColor = Theme.Text;
            ClientSize = new Size(Dpi.S(660), Dpi.S(600));

            tabs = new TabControl();
            tabs.SetBounds(Dpi.S(12), Dpi.S(12), ClientSize.Width - Dpi.S(24), ClientSize.Height - Dpi.S(64));
            Controls.Add(tabs);

            BuildProfile();
            BuildNetwork();
            BuildDisplay();
            BuildPersonality();
            BuildSegments();
            BuildIpmsgStatus();

            Button ok = new Button();
            ok.Text = "确定"; ok.FlatStyle = FlatStyle.Flat; ok.Cursor = Cursors.Hand;
            ok.BackColor = Theme.FieldBg; ok.ForeColor = Theme.Text;
            ok.FlatAppearance.BorderColor = Theme.Border;
            ok.SetBounds(ClientSize.Width - Dpi.S(196), ClientSize.Height - Dpi.S(42), Dpi.S(84), Dpi.S(30));
            ok.Click += delegate { Apply(); DialogResult = DialogResult.OK; Close(); };
            Controls.Add(ok);
            Button cancel = new Button();
            cancel.Text = "取消"; cancel.FlatStyle = FlatStyle.Flat; cancel.Cursor = Cursors.Hand;
            cancel.BackColor = Theme.FieldBg; cancel.ForeColor = Theme.Text;
            cancel.FlatAppearance.BorderColor = Theme.Border;
            cancel.SetBounds(ClientSize.Width - Dpi.S(104), ClientSize.Height - Dpi.S(42), Dpi.S(84), Dpi.S(30));
            cancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            Controls.Add(cancel);
            Label hint = new Label();
            hint.AutoSize = true; hint.ForeColor = Theme.Hint;
            hint.Location = new Point(Dpi.S(14), ClientSize.Height - Dpi.S(36));
            hint.Text = "端口 / 兼容开关 / 组播地址修改后需重启格格坞生效，其余即时生效。";
            Controls.Add(hint);
            // 七个分页统一换成无轨道极简胶囊滑条，去掉 TabPage 原生灰轨
            foreach (TabPage tp in tabs.TabPages) ThinAutoScroll.Convert(tp);
        }

        // IPMsg 状态页：兼容开关 / 绑定端口 / 已发现对端 / 收包计数 / 自检广播
        void BuildIpmsgStatus()
        {
            P p = new P(tabs, "IPMsg 状态");
            Label status = new Label();
            status.AutoSize = false; status.ForeColor = Theme.Text;
            status.SetBounds(Dpi.S(LX), Dpi.S(p.Y), Dpi.S(600), Dpi.S(78));
            p.T.Controls.Add(status); p.Next(86);

            Label cap = new Label();
            cap.Text = "已发现的 IPMsg 对端（内网通 / 飞秋）：";
            cap.AutoSize = true; cap.ForeColor = Theme.Hint;
            cap.Location = new Point(Dpi.S(LX), Dpi.S(p.Y)); p.T.Controls.Add(cap); p.Next(24);

            ListBox lb = new ListBox();
            lb.SetBounds(Dpi.S(LX), Dpi.S(p.Y), Dpi.S(600), Dpi.S(200));
            lb.BackColor = Theme.FieldBg; lb.ForeColor = Theme.Text;
            lb.BorderStyle = BorderStyle.FixedSingle;
            p.T.Controls.Add(lb); p.Next(212);

            Action reload = delegate
            {
                bool en = AppData.CsCompatEnabled;
                string bind = !en
                    ? "兼容开关已关闭——开启后才能与内网通/飞秋互通。"
                    : (CsIpmsg.BoundOk
                        ? ("已绑定标准端口 " + CsIpmsg.Port + "，可向同网段内网通/飞秋发起握手。")
                        : ("2425 被占用，已降级到随机端口 " + CsIpmsg.BoundPort + "（同机独占时收不到其广播；建议两台设备实测）。"));
                status.Text = "兼容开关：" + (en ? "开" : "关") + "    运行：" + (CsIpmsg.Running ? "是" : "否")
                    + "    已收到 IPMsg 报文：" + CsIpmsg.RecvCount + " 个\r\n" + bind;
                lb.Items.Clear();
                foreach (string s in CsIpmsg.PeerStatus()) lb.Items.Add(s);
                if (lb.Items.Count == 0)
                    lb.Items.Add("（暂无对端。若本机内网通独占 2425，请在第二台设备运行内网通/飞秋后点「自检广播」再看。）");
            };

            Button refresh = new Button();
            refresh.Text = "刷新 / 自检广播"; refresh.FlatStyle = FlatStyle.Flat; refresh.Cursor = Cursors.Hand;
            refresh.BackColor = Theme.FieldBg; refresh.ForeColor = Theme.Text;
            refresh.FlatAppearance.BorderColor = Theme.Border;
            refresh.SetBounds(Dpi.S(LX), Dpi.S(p.Y), Dpi.S(160), Dpi.S(30));
            refresh.Click += delegate { try { CsIpmsg.AnnounceNow(); } catch { } reload(); };
            p.T.Controls.Add(refresh);

            reload();
            System.Windows.Forms.Timer tm = new System.Windows.Forms.Timer();
            tm.Interval = 3000;
            tm.Tick += delegate { if (tabs.SelectedTab == p.T) reload(); };
            tm.Start();
            FormClosed += delegate { try { tm.Stop(); tm.Dispose(); } catch { } };
        }

        // ---------- 控件助手 ----------
        Label Lb(P p, string text, int y, int x, int w)
        {
            Label l = new Label();
            l.Text = text; l.ForeColor = Theme.Text; l.AutoSize = false;
            l.SetBounds(Dpi.S(x), Dpi.S(y), Dpi.S(w), Dpi.S(24));
            l.TextAlign = ContentAlignment.MiddleLeft;
            p.T.Controls.Add(l);
            // 极端字体 / 高缩放下文字仍超出标签宽时，悬停可看完整文案
            Size need = TextRenderer.MeasureText(l.Text, l.Font, new Size(0, 0), TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
            if (need.Width > Dpi.S(w))
            {
                if (tips == null) tips = new ToolTip();
                tips.SetToolTip(l, l.Text);
            }
            return l;
        }
        Label Group(P p, string text)
        {
            Label l = new Label();
            l.Text = text; l.ForeColor = Theme.Accent; l.AutoSize = false;
            l.Font = new Font("Microsoft YaHei", 9f, FontStyle.Bold);
            l.SetBounds(Dpi.S(LX), Dpi.S(p.Y), Dpi.S(560), Dpi.S(24));
            p.T.Controls.Add(l);
            p.Next(30);
            return l;
        }
        TextBox Tb(P p, string label, string val, int y)
        {
            Lb(p, label, y + 3, LX, LW);
            TextBox t = new TextBox();
            t.Text = val ?? ""; t.BackColor = Theme.FieldBg; t.ForeColor = Theme.Text;
            t.BorderStyle = BorderStyle.FixedSingle;
            t.SetBounds(Dpi.S(CX), Dpi.S(y), Dpi.S(CW), Dpi.S(26));
            p.T.Controls.Add(t);
            p.Y = y + 34;
            return t;
        }
        NumericUpDown Num(P p, string label, int val, int min, int max, int y)
        {
            Lb(p, label, y + 3, LX, LW);
            NumericUpDown n = new NumericUpDown();
            n.Minimum = min; n.Maximum = max;
            n.Value = Math.Max(min, Math.Min(max, val));
            n.BackColor = Theme.FieldBg; n.ForeColor = Theme.Text;
            n.BorderStyle = BorderStyle.FixedSingle;
            n.SetBounds(Dpi.S(CX), Dpi.S(y), Dpi.S(120), Dpi.S(26));
            p.T.Controls.Add(n);
            p.Y = y + 34;
            return n;
        }
        CheckBox Ck(P p, string text, bool val, int y)
        {
            CheckBox c = new CheckBox();
            c.Text = text; c.ForeColor = Theme.Text; c.AutoSize = false; c.Checked = val;
            c.SetBounds(Dpi.S(LX), Dpi.S(y), Dpi.S(560), Dpi.S(24));
            p.T.Controls.Add(c);
            p.Y = y + 30;
            return c;
        }
        ComboBox Cb(P p, string label, string[] items, string val, int y)
        {
            Lb(p, label, y + 3, LX, LW);
            ComboBox c = new ComboBox();
            c.DropDownStyle = ComboBoxStyle.DropDownList;
            c.Items.AddRange(items);
            int idx = Array.IndexOf(items, val);
            c.SelectedIndex = idx >= 0 ? idx : 0;
            c.BackColor = Theme.FieldBg; c.ForeColor = Theme.Text;
            c.SetBounds(Dpi.S(CX), Dpi.S(y), Dpi.S(CW), Dpi.S(26));
            p.T.Controls.Add(c);
            p.Y = y + 34;
            return c;
        }
        Label Note(P p, string text)
        {
            Label l = new Label();
            l.Text = text; l.ForeColor = Theme.Hint; l.AutoSize = false;
            l.SetBounds(Dpi.S(LX), Dpi.S(p.Y), Dpi.S(560), Dpi.S(40));
            p.T.Controls.Add(l);
            p.Next(46);
            return l;
        }
        static int Yi(P p) { return p.Y; }

        // ---------- 五个分页 ----------
        CheckBox share;
        TextBox mobile, mail, addr, other;
        void BuildProfile()
        {
            P p = new P(tabs, "个人资料");
            Group(p, "以下个人信息共享（飞秋「查看用户信息资料」可见）");
            share = Ck(p, "向好友共享以下个人信息", AppData.CsShareInfo, Yi(p));
            int y = Yi(p) + 6;
            mobile = Tb(p, "手机", AppData.CsMobile, y); y = Yi(p);
            mail = Tb(p, "邮箱", AppData.CsEmail, y); y = Yi(p);
            addr = Tb(p, "地址", AppData.CsAddress, y); y = Yi(p);
            other = Tb(p, "QQ / 其他", AppData.CsOther, y);
            Note(p, "不勾选共享时，上述信息只保存在本机，不会随广播或资料应答外发。");
        }

        // 「我的资料」弹窗就地修改联系方式后，同步本页输入框（正在编辑的不覆盖）
        public void RefreshContacts()
        {
            if (mobile == null || mobile.IsDisposed) return;
            if (!mobile.Focused) mobile.Text = AppData.CsMobile ?? "";
            if (!mail.Focused) mail.Text = AppData.CsEmail ?? "";
            if (!addr.Focused) addr.Text = AppData.CsAddress ?? "";
            if (!other.Focused) other.Text = AppData.CsOther ?? "";
        }

        NumericUpDown compatPort, resumeKB, sendBuf, recvBuf, imageSeg, imageRetry, speedLimit;
        ComboBox bcMode;
        TextBox groupCast;
        CheckBox macEnc, resumeOn;
        void BuildNetwork()
        {
            P p = new P(tabs, "网络设置");
            Group(p, "自定义端口和群聊组播地址（重启程序后生效）");
            compatPort = Num(p, "兼容端口（飞秋默认 2425）", AppData.CsCompatPort, 1, 65535, Yi(p));
            bcMode = Cb(p, "获取好友广播模式", new string[] { "定向广播", "广播" },
                AppData.CsBroadcastMode == "broadcast" ? "广播" : "定向广播", Yi(p));
            groupCast = Tb(p, "群聊组播地址", AppData.CsGroupCast, Yi(p));
            macEnc = Ck(p, "广播包中隐藏本机主机名 / MAC，防止看到真实信息", AppData.CsMacEncrypt, Yi(p));
            Group(p, "文件断点续传与缓冲区");
            resumeOn = Ck(p, "启用文件断点续传功能", AppData.CsResumeEnabled, Yi(p));
            resumeKB = Num(p, "文件大于（KB）时启用", AppData.CsResumeKB, 0, 1024000, Yi(p));
            sendBuf = Num(p, "发送文件缓冲区（字节）", AppData.CsSendBuf, 1024, 1048576, Yi(p));
            recvBuf = Num(p, "接收文件缓冲区（字节）", AppData.CsRecvBuf, 1024, 1048576, Yi(p));
            Group(p, "UDP 发送图片时的分段与重试");
            imageSeg = Num(p, "图片分段大小（字节）", AppData.CsImageSeg, 64, 8192, Yi(p));
            imageRetry = Num(p, "通告重试次数", AppData.CsImageRetry, 0, 100, Yi(p));
            speedLimit = Num(p, "发送文件网速限制（0 不限，值越大越慢）", AppData.CsSpeedLimit, 0, 10000, Yi(p));
            Note(p, "飞秋 / 内网通采用 IP Messenger 协议：UDP 2425 发现与文字，文件走 TCP 直连；图片按附件文件互通。");
        }

        CheckBox showIp, hideHost, onlineNotify;
        NumericUpDown tipSec;
        void BuildDisplay()
        {
            P p = new P(tabs, "显示设置");
            Group(p, "主界面用户列表显示内容");
            showIp = Ck(p, "主界面用户列表中显示 IP 地址", AppData.CsShowIpInList, Yi(p));
            hideHost = Ck(p, "有备注名称时不显示主机名 / IP", AppData.CsHideHostOnRemark, Yi(p));
            Group(p, "信息提示停留时间设置（单位：秒）");
            tipSec = Num(p, "上线 / 下线 / 消息提示停留", AppData.CsTipSeconds, 1, 60, Yi(p));
            onlineNotify = Ck(p, "上线 / 下线通知提示", AppData.CsOnlineNotify, Yi(p));
            Note(p, "上线 / 消息提示与列表显示项按当前界面设定，修改后立即生效。");
        }

        CheckBox saveChat, dragDirect;
        NumericUpDown hideMs;
        void BuildPersonality()
        {
            P p = new P(tabs, "个性设置");
            Group(p, "聊天与文件常用行为");
            saveChat = Ck(p, "保存聊天对话框大小", AppData.CsSaveChatSize, Yi(p));
            dragDirect = Ck(p, "拖拽文件发送时，无需点发送按钮，直接发送", AppData.CsDragDirectSend, Yi(p));
            hideMs = Num(p, "截图时隐藏当前窗口等待时间（毫秒）", AppData.CsHideWindowMs, 0, 5000, Yi(p));
            Note(p, "未勾选直接发送时，拖入的文件路径会填入输入框，可编辑后再点发送。");
        }

        ListBox segList;
        TextBox segFrom, segTo;
        NumericUpDown segBatch, segInterval;
        void BuildSegments()
        {
            P p = new P(tabs, "网段好友 IP 设置");
            Group(p, "多网段、不同网关或广域网广播设置");
            Lb(p, "从", p.Y, LX, 40);
            segFrom = new TextBox();
            segFrom.Text = "0.0.0.0"; segFrom.BackColor = Theme.FieldBg; segFrom.ForeColor = Theme.Text;
            segFrom.BorderStyle = BorderStyle.FixedSingle;
            segFrom.SetBounds(Dpi.S(62), Dpi.S(p.Y), Dpi.S(140), Dpi.S(26));
            p.T.Controls.Add(segFrom);
            Lb(p, "到", p.Y, 210, 30);
            segTo = new TextBox();
            segTo.Text = "0.0.0.0"; segTo.BackColor = Theme.FieldBg; segTo.ForeColor = Theme.Text;
            segTo.BorderStyle = BorderStyle.FixedSingle;
            segTo.SetBounds(Dpi.S(240), Dpi.S(p.Y), Dpi.S(140), Dpi.S(26));
            p.T.Controls.Add(segTo);
            p.Next(34);

            segList = new ListBox();
            segList.BackColor = Theme.FieldBg; segList.ForeColor = Theme.Text;
            segList.BorderStyle = BorderStyle.FixedSingle;
            segList.SetBounds(Dpi.S(LX), Dpi.S(p.Y), Dpi.S(360), Dpi.S(150));
            foreach (string s in AppData.CsSegmentRanges.Split(';'))
                if (s.Trim().Length > 0) segList.Items.Add(s.Trim());
            p.T.Controls.Add(segList);
            int by = Dpi.S(p.Y);
            Button add = new Button();
            add.Text = "增加 >>"; add.FlatStyle = FlatStyle.Flat; add.Cursor = Cursors.Hand;
            add.BackColor = Theme.FieldBg; add.ForeColor = Theme.Text;
            add.FlatAppearance.BorderColor = Theme.Border;
            add.SetBounds(Dpi.S(396), by, Dpi.S(100), Dpi.S(28));
            add.Click += delegate
            {
                string s = segFrom.Text.Trim() + "-" + segTo.Text.Trim();
                System.Net.IPAddress a, b;
                if (!System.Net.IPAddress.TryParse(segFrom.Text.Trim(), out a) || !System.Net.IPAddress.TryParse(segTo.Text.Trim(), out b))
                { MsgBox.Show(this, "请输入合法的起止 IP（四个 0-255 号段，用点隔开）。", "网段好友 IP", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
                if (!segList.Items.Contains(s)) segList.Items.Add(s);
            };
            p.T.Controls.Add(add);
            Button del = new Button();
            del.Text = "移除 <<"; del.FlatStyle = FlatStyle.Flat; del.Cursor = Cursors.Hand;
            del.BackColor = Theme.FieldBg; del.ForeColor = Theme.Text;
            del.FlatAppearance.BorderColor = Theme.Border;
            del.SetBounds(Dpi.S(396), by + Dpi.S(36), Dpi.S(100), Dpi.S(28));
            del.Click += delegate { if (segList.SelectedIndex >= 0) segList.Items.RemoveAt(segList.SelectedIndex); };
            p.T.Controls.Add(del);
            Button clr = new Button();
            clr.Text = "清空"; clr.FlatStyle = FlatStyle.Flat; clr.Cursor = Cursors.Hand;
            clr.BackColor = Theme.FieldBg; clr.ForeColor = Theme.Text;
            clr.FlatAppearance.BorderColor = Theme.Border;
            clr.SetBounds(Dpi.S(396), by + Dpi.S(72), Dpi.S(100), Dpi.S(28));
            clr.Click += delegate { segList.Items.Clear(); };
            p.T.Controls.Add(clr);
            p.Next(164);

            segBatch = Num(p, "每次发送的 IP 数", AppData.CsSegBatchIps, 1, 65535, Yi(p));
            segInterval = Num(p, "每次发送间隔时间（秒）", AppData.CsSegInterval, 1, 60, Yi(p));
            Note(p, "留空列表时只向本网段广播；填写后按批次向其它网段定向发送上线通告，用于跨网段发现飞秋 / 内网通好友。");
        }

        void Apply()
        {
            AppData.CsShareInfo = share.Checked;
            AppData.CsMobile = mobile.Text.Trim();
            AppData.CsEmail = mail.Text.Trim();
            AppData.CsAddress = addr.Text.Trim();
            AppData.CsOther = other.Text.Trim();

            AppData.CsCompatPort = (int)compatPort.Value;
            AppData.CsBroadcastMode = bcMode.SelectedIndex == 1 ? "broadcast" : "directed";
            AppData.CsGroupCast = groupCast.Text.Trim();
            AppData.CsMacEncrypt = macEnc.Checked;
            AppData.CsResumeEnabled = resumeOn.Checked;
            AppData.CsResumeKB = (int)resumeKB.Value;
            AppData.CsSendBuf = (int)sendBuf.Value;
            AppData.CsRecvBuf = (int)recvBuf.Value;
            AppData.CsImageSeg = (int)imageSeg.Value;
            AppData.CsImageRetry = (int)imageRetry.Value;
            AppData.CsSpeedLimit = (int)speedLimit.Value;

            AppData.CsShowIpInList = showIp.Checked;
            AppData.CsHideHostOnRemark = hideHost.Checked;
            AppData.CsTipSeconds = (int)tipSec.Value;
            AppData.CsOnlineNotify = onlineNotify.Checked;

            AppData.CsSaveChatSize = saveChat.Checked;
            AppData.CsDragDirectSend = dragDirect.Checked;
            AppData.CsHideWindowMs = (int)hideMs.Value;

            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            foreach (object o in segList.Items)
            {
                if (sb.Length > 0) sb.Append(';');
                sb.Append(o.ToString());
            }
            AppData.CsSegmentRanges = sb.ToString();
            AppData.CsSegBatchIps = (int)segBatch.Value;
            AppData.CsSegInterval = (int)segInterval.Value;
            AppData.SaveSettings();
            try { ChuanShu.SyncProfileContacts(); } catch { }
        }
    }
}
