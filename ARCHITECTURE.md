# 格格坞 · 架构与基础规范

> 面向后续开发/验收的“总纲”。功能清单与逐轮改动见 `README.md`；产品规划、版本边界与候选功能评估见 `PLAN.md`。
> 本文只记录**架构、边界、非功能要求与验收口径**。
> 适用于 `E:\OpenCode\GeGeWu` 当前代码（.NET Framework 3.5 / C# 5 / WinForms，单 exe）。

---

## 1. 产品定位

Windows 桌面效率套件，四大模块 + 便签：

| 模块 | 作用 | 主要源码 |
| --- | --- | --- |
| 格格桌面 | 桌面毛玻璃方格、拖放归类、皮肤、搜索、撤销、布局、空间体检 | `DesktopGrids.cs` |
| 格格传书 | 局域网即时通讯（好友/群聊/文件/远程协助/形象） | `ChuanShu.cs` |
| 格格极磁 | 下载器（HTTP/FTP 分片、BT/磁力、eD2K 电驴、HLS、浏览器接管） | `DownloadManager.cs` + `BtEngine.cs` + `Ed2kEngine.cs` |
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
| 用户资源 | `avatars/avatar.png`、`data/figure.png`、接收目录 | 自定义头像在 `%LOCALAPPDATA%\GeGeWu\avatars`（迁移包以 `profile/avatar.png` 收录）；`imported_packs.txt` 记录本机已导入的迁移包 ID（位于 `data` 外，不随导出包带走） |
| 内置资源 | `skins/**` | 编译期 `/resource` 内嵌（皮肤、头像精灵图、全身立绘、宝盒 HTML） |

> 原则：**能读的配置保持可读**；大数据/高频写入只进 `gege.db`；每次结构变更都要兼容旧数据（迁移 + 备份）。

### 2.4 关键 UI 基础件
- DPI：`Dpi.S()` 全量换算，配置存 96 DPI 逻辑坐标。
- 主题/皮肤：`Theme`（窗口/控件）+ `FQ`（传书）+ `ChatSkin`（聊天皮肤）；禁止在业务代码里硬编码颜色。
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
- 每个功能配可重复探针（`_test/**` 或工作区 `side_probe/**`）：构造真实窗口、`PrintWindow` 截图、断言输出 `PASS/FAIL`。
- 构建基线：`build.bat` 成功，除已知 `Native.POINT.X/Y` 两条 CS0649 外不新增警告。
- 提交前至少跑：本功能探针 + 受影响模块探针 + DPI 组合（如涉及布局）。
- 明确区分“已实测”与“未实测”，禁止把未运行写成通过。

### R9 版权与许可（2026-12-22 作者确认）
- **仓库与知识产权**：个人版与企业版分两个仓库管理；两版知识产权均不转让，归原作者张庆彬所有。
- **个人版**：完全开源免费，允许使用、复制、修改、二次开发与分发，无需事先授权。条件是：
  1. 衍生版本必须在「偏好设置 → 关于」面板显示原作者信息，不得移除或隐藏；
  2. 不得收费分发、付费推广或商业使用；
  3. 不得改作企业版或相似用途，否则须作者授权并按实际收益抽成。
- **企业版**：独立仓库，包含个人版完整功能，增加内网邮箱、内网OA、娱乐限制、企业铭牌、内网会议（广播）、皮肤、等级、徽章自由定制等；须作者授权，按实际收益分成，知识产权不转让。
- **落地要求**：许可为作者自定义源码开放许可（含署名与非商业限制，不等同 MIT/Apache 等 OSI 标准开源许可）。仓库根目录与 `_repo/GeGeWu` 需放 `LICENSE`，并同步更新 `使用协议.txt`、安装器内嵌协议和宣传稿，清理 MIT/“含商用”旧表述。
- **本次范围**：定制类内容本次不做（不制作定制皮肤/等级/徽章/铭牌/表情包，也不实现企业定制功能本身）；只声明规则，并支持加密定制包导入、导入后能生效；具体定制内容后期按用户要求再做。
- **企业版仓库**：当前本地仅有个人版仓库 `_repo/GeGeWu`；企业版仓库路径/命名待作者提供后建立，不与个人版混放。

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
- 许可证已确认（见 R9），尚需完成 `LICENSE`/EULA/安装器内嵌协议与宣传稿同步。

---

## 6. 目录速查

```
DesktopGrids.cs     格格桌面 / 托盘 / 设置 / I18n / 皮肤 / 宝盒 / 等级
ChuanShu.cs         格格传书（网络、聊天窗、形象、头像、远程、收件箱）
Rewards.cs          梅花积分账本 / 奖励中心 / 加速账本 / .ggwr 加密奖励包 / 离线用户手册
DownloadManager.cs  格格极磁（任务、面板、浏览器桥、HLS）
BtEngine.cs         BT：BEncode / Tracker / DHT / Peer / 分片校验
Ed2kEngine.cs        eD2K：链接解析 / 服务器查源 / 客户端握手 / MD4 分片校验 / 断点续传
GgDb.cs             嵌入式文件数据库（gege.db）
Notes.cs            便签
Setup.cs / Uninstall.cs  安装 / 卸载
QrCode.cs           二维码生成（内置）
Logo.cs             品牌多尺寸图标
skins/**            皮肤、头像精灵图、全身立绘（编译期内嵌）
_test/**            历史探针（DPI/拖拽/DB/离线/安装等）
build.bat           一键构建（GeGeWu.exe / Uninstall.exe / Setup.exe）
README.md           功能与逐轮改动记录
```

---

## 7. 梅花积分、等级加速与 `.ggwr` 加密奖励包（2026-12-22）

### 7.1 账本与数据文件（均位于 `data\`）

| 文件 | 格式 | 作用 |
| --- | --- | --- |
| `rewards.ggdat` | `GGWU-RWD1` + UTF-8 行文本 + HMAC-SHA256；字段 `balance` / `earned` / `claimed` / `nonces` / `redemptions` / `records` | 积分余额、已领取里程碑、防重放 nonce、年度兑换额度、已导入/已兑奖励记录 |
| `bonus.ggdat` | `GGWU-BON1` + 同签名结构 | D 类等级加速记录；每条含 `id,tier,mult,days,start,end` |
| `install.id` | 32 位随机十六进制，首次使用自动生成 | 本机安装指纹；与 `Environment.MachineName.ToLowerInvariant()` 用 `|` 拼接成 `UidMaterial()` |
| `rewards\packs\<id>\<i>.png` | 原始 PNG | 导入的定制表情包图片（1–12 枚，每枚 ≤2MB） |

- 积分一次性结算：`Rewards.Refresh()` 幂等；新手引导 +20；等级里程碑共 11 档（按当前 `Level.Index()` 对所有已达成档位结算，不重复发）；好友 3/8/15/30 人 +30/+80/+150/+300（按 `CsStore.Peers` 的 RemoteUid 去重）；传书首次文字 +10、首次文件/截图 +20、首次建群/加群 +20、累计 100 条消息 +40；全部拿满 3440 分。
- 双旦活动 `2026-12-24`–`2027-01-03`：活动期内新达成里程碑按 ×1.2 四舍五入结算，过期后再以 ×1.0 结算剩余里程碑。
- 12 档：A1 180 / A2 360 / A3 600（定制表情包）；B1 120 / B2 260 / B3 420（传书皮肤）；C1 120 / C2 240 / C3 420（身份铭牌）；D1 60（×1.25 3 天）/ D2 150（×1.5 7 天）/ D3 300（×2.0 3 天）。A/B/C 每类每自然年限 1 批次；D 可重复，待激活，按 `NextStartDate` 顺延，多包同时生效封顶 ×2。
- 奖励中心 `RewardsForm` 只做规则说明：按 A/B/C/D 四个大类每次选 1 类展示，每类用 `Rewards.BestTierForPoints(cat)` 只显示当前积分可兑的最高档（不足时显示最低档与差额），不提供在线即时兑换按钮；原生滚动条替换为无轨道底色的 `ThinScrollBar`，去掉了白色横/竖滚动条。
- 真实兑换发生在导入 `.ggwr` 时：`RewardPack.Import` 解析包内 `tier` 对应的 `RewardTier`，依次校验格式/签名/防重放 → 年度额度 → 积分余额；积分不足返回失败码 `points` 并说明档位、所需分数、当前余额与差额，不扣分、不核销、不生效；校验全部通过后才在 `Rewards.ApplyImportRedemption` 扣分并写入 `redemptions`，随后统一 `Save()`。导入成功提示会附带「已自动兑换 X，扣除 N 分，剩余 M 分」。
- 等级显示：`Level.EffectiveDays() = max(0, LevelDays) + Rewards.BonusDays()`；加速天数取已生效自然日与封顶时长中较小者，按该包倍数四舍五入为额外天数。

### 7.2 `.ggwr` 容器二进制格式

```
偏移   长度        内容
0      5 ASCII     "GGWR1"
5      1 uint8     版本号 = 1
       7 × (uint16 LE 长度 + UTF-8 字节)：rewardId, type, name, uidHash, salt, nonce, expires
       int32 LE    密文字节数 payloadLen
       payloadLen  AES-256-CBC(PKCS7) 密文
32                   HMAC-SHA256 标签（对前面全部原始字节计算）
```

- 约束：文件 ≤30MB；`payloadLen` 1–25MB；`expires` 为空表示不过期，否则 `yyyy-MM-dd`（当天仍有效）。
- `salt` 为随机字节的 Base64；`nonce` 为 16 字节随机 IV 的 Base64，同时参与防重放键 `rewardId + "|" + nonce`。
- 密钥派生（Encrypt-then-MAC）：
  - `master = HMAC-SHA256(Secret, "GGWR-KEY|" + UidMaterial() + "|" + salt)`
  - `encKey = HMAC-SHA256(master, "enc")`，`macKey = HMAC-SHA256(master, "mac")`
  - `uidHash = HMAC-SHA256(Secret, "uid|" + UidMaterial())`，十六进制字符串写入包头。
- 解密后的明文为 UTF-8 `key=value` 行文本，`type` 必须与包头一致，`name` 可覆盖显示名。支持四类：
  - `sticker_pack`：`type=sticker_pack`、`tier=A1|A2|A3`（旧包缺省按 A1）、`count=1..12`、`img0=PNG的Base64`…；每枚校验 PNG 魔数 `89 50 4E 47`；落盘 `rewards\packs\<id>\<i>.png`，分配 `slot` 0–31（满则 `quota`），`CsEmoji` 生成动态包 `ggwr_<id>`；图标 PUA 码位 `0xE800 + slot*64 + idx`（`Span=64`，`slot` 0–31，`idx` 0–11）。
  - `skin`：`tier=B1|B2|B3`（旧包缺省按 B1）、`color=R,G,B`（0–255），动态键 `ggwr_<id>`；`ChatSkin.Get` 据此生成 `FromSolid(..., "imported")`，换肤面板显示在「定制皮肤」区。
  - `nameplate`：`tier=C1|C2|C3`（旧包缺省按 C1）、`text`（≤12 字，超出截断）与可选 `color=R,G,B`；在奖励中心佩戴或卸下，资料卡与关于页展示。
  - `boost`：`tier=D1|D2|D3`（必填）；导入后为待激活，激活写入 `bonus.ggdat`。
- 导入校验顺序与失败码：`io`（文件/读写异常）、`size`、`format`（扩展名非 `.ggwr`、魔数/版本/字段/载荷/类型/档位与类型不匹配/颜色/PNG 校验失败）、`expired`、`device`（`uidHash` 与本机不符）、`tamper`（HMAC 或解密失败）、`replayed`（nonce 已用）、`quota`（表情包槽位已满或 A/B/C 本自然年额度已用）、`points`（积分不足，附所需/余额/差额原因，不扣分不生效）。
- 入口：偏好设置 → 关于 → 高级 →「导入加密奖励包…」，文件对话框仅过滤 `*.ggwr`；拒绝普通 ZIP/JSON/改后缀文件。导入成功后：按 `tier` 自动扣分兑换；表情包立即进入聊天表情面板；皮肤可在换肤列表或奖励中心应用；铭牌可佩戴；加速包待激活。
- 安全边界：该机制用于防误改、防重放、绑定安装与设备，不是抗逆向的强 DRM——个人版完全开源，`Secret` 随客户端分发，签发工具仅由作者保留以控制发放流程。

### 7.3 内置表情包与手册

- `CsEmoji.BuiltinPacks` 共 10 套；`default` 映射到 `zodiac`：「十二瑞兽 · 国风雅集」48 枚（12 生肖 × 拜年/比心/加油/晚安）；「雪梅迎春 · 双旦呈祥」30 枚（西式圣诞 15 枚 + 中式双旦/冬至年味 15 枚，见 `EmojiArt.FestiveCaptionText`），固定排在十二生肖之后。
- 十二生肖 48 枚与双旦 30 枚均为**内嵌 240×240 透明 PNG 插画贴纸**（十二生肖 `skins\zodiac_emoji\zd_00.png` ~ `zd_47.png`，索引 = 生肖序 × 4 + 动作序：拜年 0 / 比心 1 / 加油 2 / 晚安 3；双旦 `skins\festive_emoji\fd_00.png` ~ `fd_29.png`，索引顺序同 `FestiveCaptionText`），编译期经 `build.bat` 的 `/resource:` 内嵌，程序集资源名即 `zd_XX.png` / `fd_XX.png`；`EmojiArt.ZodiacBitmap(idx)` / `FestiveBitmap(idx)` 首次使用时解码为 `Format32bppArgb` 位图并分别按 `ZodiacBits[48]` / `FestiveBits[30]` 缓存，`DrawToken` 中 `pack == 8` 走 `DrawZodiacBitmap`、`pack == 9` 走 `DrawFestiveBitmap`（均用 `DrawStickerBitmap` 高质量双三次缩放绘制 64×64 逻辑画布），旧 `DrawZodiac` / `DrawFestive` 矢量仅作资源缺失兜底。
- 贴纸排版：`EmojiLabel.StickerSize`（消息气泡 `MakeTextContent` 设为 `Dpi.S(96)`），`LayoutText` 对 `EmojiArt.IsBigSticker(c)`（`IsZodiacSticker || IsFestiveSticker`）的 token 按 `stickerSize` 计算宽高并抬高所在行行高，文字行内垂直居中，普通表情仍为 `EmojiSize = Dpi.S(20)`；输入框 `EmojiTextBox.GlyphSize = Dpi.S(18)` 保持不变；表情面板 `PickEmoji` 切到 `zodiac` 或 `festive` 包时格子放大为 `Dpi.S(60)`、每行 8 列（十二生肖 6 行、双旦 4 行），其余表情包仍为 `Dpi.S(38)` / 10 列。
- 动效（12fps 轻骨骼纸偶循环，24 帧 / 2 秒无缝，不内嵌序列帧）：双旦 30 枚与十二生肖共用同一套 `zodiacAnimTimer` 时钟、`ZodiacAnimFrameForProbe` 探针帧号和 `DrawToken(g, token, rect)`（`animate=true`）入口。`FestiveMotionStyle[30]` 标记每枚的动作类别（0 站立弹跳 / 1 轻摆 / 2 漂浮 / 3 呼吸脉冲 / 4 小鹿轻跃 / 5 蜡烛摆焰 / 6 跨年烟花），`FestiveFxFamily[30]` 分配 5 类粒子（0 红金彩屑 / 1 飘雪星芒 / 2 暖食蒸汽爱心 / 3 星光环绕 / 4 跨年烟花，`DrawFestiveEffects(g, idx, p)`）。除 02 小鹿保留原轻跃（`FestiveMotionAt(4,p)`）和 04/10 走分层专属外，其余 24 枚均由 `DrawFestivePartAnimated(g, bmp, idx, frame, p)` 绘制：`FestivePartAnchorY[30]` / `FestivePartAnchorTop[30]` 为每枚指定站立底锚或悬挂顶锚（铃铛、花环、红灯笼、鞭炮、中国结、红围巾等顶部锚定），以 `wt = 0.18 + 0.82u` 把动画幅度按远离锚点的距离加权——锚点端只留约 18% 的轻微跟随动作，远端叠加摆动 / 二次回摆 / 弯曲放大到约 3~6 倍（样式 0 站立弹跳：底脚稳定、上半身两次拉伸回弹并逐渐加大侧摆；样式 1 轻摆：顶端/底端锚点轻跟、远端 9.5px 摆幅 + 二次回摆；样式 2 漂浮：重心端稳住、上半端上浮回弹；样式 3 呼吸脉冲：锚点轻鼓动、远端放大；样式 5 蜡烛：底座松枝稳定、烛身火苗大幅摇曳；样式 6 烟花：底部灯笼祥云仅 1.6px 微晃、上方烟花 12px 摆动 + 二次回弹 + 5% 伸展，并在 `FestiveFxFamily=4` 的粒子层叠加左右两簇错峰次级放射爆芒）；绘制时先绕锚点做整体柔和缩放，再按 3px 横向条带施加随 y 加权变化的水平位移（`WrapMode.TileFlipXY`），最后叠加粒子。其中 01 圣诞老人、04 圣诞礼盒、10 圣诞袜与 30 跨年烟花为**分层专属动效**：额外内嵌 `fd_00_base.png`（去掉招手手臂的身体底图）、`fd_00_arm.png`（抬起的手臂层）、`fd_29_base.png`（底部灯笼祥云与烟花筒底座）、`fd_29_burst1.png`（左侧大烟花层）、`fd_29_burst2.png`（右侧小烟花层）、`fd_03_base.png`（无热气雪人底图）、`fd_03_steam.png`（独立热气卷曲层）、 `fd_04_closed.png`（合盖）、`fd_04_openempty.png`（开盖空盒）、`fd_04_apple.png`（小平安果）、`fd_09_empty.png`（带袜口暗腔的空袜底图）、`fd_09_gifts.png`（袜口礼物组）、`fd_04_front.png`（盒前壁含盒口前沿遮挡层）、`fd_09_front.png`（袜口白毛绒前唇遮挡层）14 张 240×240 透明 PNG，由 `FestiveLayerBitmap(slot)` 懒加载到 `FestiveLayerBits[14]`；`DrawSnowmanHeatAndSnow` 保持 `fd_03_base.png` 雪人本体完全静止，在雪人后层绘制 6 枚六角雪晶沿左右两侧旋转下落 + 8 颗细雪粒飘落，前层用 `fd_03_steam.png`（从原图分离出的热气卷曲层）两股错相循环绕杯口 (86,135) 向上拉伸、左右回旋并淡入淡出，热气从杯中持续冒出；`DrawFireworkBurst` 保持底座静止（`fd_29_base.png` 仅保留灯笼与祥云，原图两条静止红色烟花筒已移除，避免看成柱子）：第 0~6 帧主火箭、1~8 帧副火箭沿二次贝塞尔曲线从底部升空（先画在底座后层，自祥云后方钻出），第 6 帧主爆、第 8 帧副爆依次点火，`Fw1*` / `Fw2*` 关键帧控制对应烟花层从 0.10 倍展开到 1.12 倍再回到 1.0 倍，叠加放射光点与星芒闪光；第 12~20 帧保持 1.0 倍定格只做星点闪烁（不再左右摇晃），第 19~23 帧平滑淡出回到纯底座，随后进入下一轮升空；`DrawSantaWave` 保持身体、表情、礼袋和双脚完全静止，只把手臂层绕肩部 (81,147) 按 `9.5°·sin(w)+2.5°·sin(2w+0.4)` 做两次左右招手，叠加 `DrawFestiveEffects` 粒子；`DrawGiftLayered` 保持盒身静止，按 24 帧关键帧（`FestiveKey`）先合盖静止，再合盖层淡出/空盒层淡入完成开盖；平安果绘制顺序为 空盒→平安果→前壁遮挡层→合盖层，出盒时平安果下半部被盒口前沿挡住，随上升逐步从盒口内露头、越过前沿后停在盒口上方（0.15→1.09→1.0 回弹并带环形小星芒），缩回时再次被前沿遮挡；`DrawSockLayered` 绘制顺序为 带暗腔底袜→`fd_09_gifts`→袜口前唇遮挡层：第 1~7 帧由 `DrawSockWriggleLayer` 对底袜与袜口前唇同步做从下到上的行波蠕动（`SockWriggleEnv` 波包络，按 3px 条带施加随 y 与帧相位变化的横向位移，并叠加围绕袜底锚点的轻微吞咽式纵向挤压，波峰自袜底上行到袜口），第 6~20 帧礼物组从袜口暗腔中升起（0.58→1.08→1.0 回弹）、下半部始终被同步蠕动的白毛绒前唇盖住、悬停轻晃后再缩回袜口内，第 21~23 帧恢复静止；两者仍走 12fps 时钟与 `DrawFestiveEffects` 环境粒子，资源缺失时回退到原有整体式动效；`IsAnimatedToken` / `ContainsAnimatedSticker` 同时识别十二生肖与双旦，`EmojiLabel` 与 `EmojiTile` 据此登记/注销动画定时器（聊天内双旦自动播放，表情面板仅悬停格播放，`DrawTokenStatic` 仍画静帧）。十二生肖部分：`EmojiArt.ZodiacMotionAt(action, p)` 给出绕脚底锚点 (120,222) 的旋转 / 缩放 / 平移 / 顶部切变参数——拜年两次作揖压身、比心左右轻摆、加油两次蹦跳（落地压扁 + 腾空拉伸）、晚安深呼吸摇篮；`DrawZodiacEffects` 用 GDI+ 现画动作粒子（拜年金屑红纸屑、比心粉心、加油火花、晚安月牙 + Zzz）；`DrawZodiacAnimated` 用仿射矩阵（`Matrix(m11,m12,m21,m22,dx,dy)` + `WrapMode.TileFlipXY`）绘制变形贴纸并叠加粒子，帧号由 `Environment.TickCount` 取 12fps 离散帧并按 `idx*5` 错开相位。`EmojiArt.RegisterAnimated(Control)` / `UnregisterAnimated(Control)` 以弱引用登记在屏控件，`System.Windows.Forms.Timer`（83ms）仅在有目标时运行，无目标自动停表；`EmojiLabel` 含生肖贴纸时首次绘制即登记并逐帧重绘，`EmojiTile` 仅鼠标悬停格子登记播放动效，其余格子、`EmojiTextBox` 小字形与 `EmotePackPicker` 预览走 `DrawTokenStatic` 画静帧第 0 帧。48×24 帧若做成序列帧内嵌会让 exe 增重 40MB+，故采用运行时实时变形方案；`ZodiacAnimFrameForProbe` 供探针固定帧号逐帧出图验证。
- 表情面板标题与翻页：包名简化为短名（`十二生肖`、`双旦呈祥`、`小黄脸`、`经典`、`emoji` 等，中文 I18n 与 `CsEmoji.BuiltinPacks` 同步），标题行只显示 `包名 (当前/总数)`，不再叠加「表情 ·」前缀与长副标题。左右 `<` `>` 箭头移除，改为右侧窄槽（12px）里的 `ThinScrollBar` 极简胶囊隐式滑条：`Minimum=0`、`Maximum=套数-1`、`LargeChange=1`，滑块位置对应当前表情包，可拖动/点轨翻页；`EmojiPickerWheelFilter`（`IMessageFilter`）在面板打开期间按光标是否位于面板内接管 `WM_MOUSEWHEEL`（上滚上一套、下滚下一套，首尾不循环），`dd.Closed`/`host.Disposed` 时移除过滤器。
- 表情面板悬停文案：`EmojiArt.ZodiacCaptionText[48]` 保存 12 生肖 × 4 动作的四字文案（索引同 `zd_XX.png`，如鼠拜年「穗穗平安」、虎加油「虎力全开」、猪晚安「猪你晚安」），`ZodiacCaption(idx)` / `ZodiacCaptionOfToken(token)` 查询；双旦 30 枚名称保存在 `EmojiArt.FestiveCaptionText`，由 `FestiveCaption(idx)` 查询（如圣诞老人、饺子、汤圆、跨年烟花）。`PickEmoji` 中 `zodiac` / `festive` 两个贴纸包在标题行包名右侧（实测间距 16px）显示文案 `Label cap`（YaHei 9.5pt Bold，强调色，面板高 408@96dpi、宽 508 = 8×60+16+12 滑条槽）：默认显示 `csEmojiHoverHint`（「悬停查看文案」）提示灰字，`EmojiTile` 设 `Tag=idx` 并在 `MouseEnter` 时以强调色显示该枚文案、`MouseLeave` 恢复提示；其余 8 套表情包隐藏该文案位。
- `CsEmoji.Packs` 动态合并内置 10 套 + 导入包 `ggwr_<id>`；`IndexOfKey` 替代 `Array.IndexOf` 以支持动态包选择。
- `UserManualForm`：内置离线图文手册，5 章 39 张步骤卡片（3 分钟上手 / 灵动岛技巧 / 格格传书技巧 / 组件与个性设置 / 梅花积分与奖励）；左侧 `ManualNav` 自绘章节目录，右侧 `ManualCanvas` 自绘「步骤配图 + 少量文字」卡片与无轨道细滑条（`ManualArt` 纯矢量配图，无原生滚动条），顶部搜索框按标题/正文/关键词过滤并保留章节切换；关于页「用户手册」卡片打开。