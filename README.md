# FntvWin — 飞牛影视 Windows 客户端（v0.5.2）

Windows 原生桌面客户端（WPF + .NET 8 + libmpv）：直连飞牛影视（fnOS `trim.media`）媒体库，取**原画直链**在本地用 **GPU / CPU 解码**，NAS 只读文件、**零转码**；播放进度写回 NAS 飞牛影视。

- GitHub 仓库：<https://github.com/AdaJyao/FntvWin> · Releases：<https://github.com/AdaJyao/FntvWin/releases>

![海报墙（午夜蓝主题）](docs/screenshots/library.png)

## 功能（v0.5.2）

### 自动更新（v0.5.2）
- **启动静默检查**：主窗口加载后查询 GitHub 最新版本——优先读取最新 Release 资产 `update.json`（`https://github.com/AdaJyao/FntvWin/releases/latest/download/update.json`，不消耗 GitHub API 配额），失败时回退 `api.github.com/repos/AdaJyao/FntvWin/releases/latest`。有新版本时顶栏出现主题色按钮 `发现新版本 vX.Y.Z`，点击进入设置窗口的“更新”分区；检查失败静默忽略。
- **设置 → 更新**：显示当前版本，“检查更新”展示最新版本与更新说明（`update.json` 的 `notes`），“打开发布页面”在浏览器打开发布页。
- **一键下载并安装（单文件 exe）**：下载 `FntvWin-<版本>-win-x64.exe`（显示百分比进度）→ 校验 SHA256 与签名证书指纹（`02CEB091…F7ECC`，`CN=AdaJyao`）→ 由独立 PowerShell 安装脚本（`%TEMP%\FntvWin-update\v<版本>\install-update.ps1`）在当前进程退出后把旧 exe 改名为 `.old`、移入新 exe、启动新版本并清理 `.old` → 应用自动退出重启。数据目录（`%LOCALAPPDATA%\FntvWin` 或便携 `data\`）保持不变。
- **目录版 / 便携文件夹**：更新分区提示自动安装仅支持单文件 exe，请点“打开发布页面”下载新版压缩包。
- **更新清单 `update.json`**（仓库根目录 + 每个 Release 作为资产上传）：`{version, tag, name, exe_url, size, sha256, release_url, notes}`。发新版本时同步更新它并上传到 Release。

### 代码签名（v0.5.1）
- 发布的两个 exe（单文件版与目录版 `FntvWin.exe`）均已做 Authenticode 签名：**CN=AdaJyao, O=AdaJyao**，SHA256 + DigiCert RFC3161 时间戳，证书指纹 `02CEB09167769BD7DD26FEE7F915D8B48DAF7ECC`，有效期至 2037-01-01。
- 证书为**自签名**（本机生成，非公共 CA 签发）：公钥证书 `signing/FntvWin-CodeSigning.cer` 随仓库公开；PFX 私钥与密码只存本机（`07-密码本\certs\`），不入仓库。
- 本机（及其他想信任它的 Windows 机器）：管理员 PowerShell 运行 `pwsh tools\trust-signing-cert.ps1`（把证书装入本地计算机的“受信任的根证书颁发机构”和“受信任的发布者”），或双击 `.cer` → 安装证书 → 本地计算机 → 受信任的根证书颁发机构。安装后运行 exe 不再出现“未知发布者 / 打开文件-安全警告”。
- 验证签名：`Get-AuthenticodeSignature .\FntvWin-0.5.1-win-x64.exe` → `Status : Valid`，`SignerCertificate.Subject : CN=AdaJyao, O=AdaJyao`。
- 说明：自签名证书**未安装到其他机器时**，Windows 仍会显示未知发布者（SmartScreen 也不因自签名提升信誉）。要让所有用户开箱即用，需要公共 CA 签发的 OV/EV 证书或 Azure Trusted Signing。

### 图标与品牌
- **飞牛影视原版图标**：exe 图标、窗口图标、主界面顶栏 Logo、登录页 Logo 全部使用飞牛影视原版图标——取自 NAS `trim.media` 应用自带的 `/usr/local/apps/@appcenter/trim.media/ui/images/icon_256.png`；多尺寸 `app.ico`（16/24/32/48/64/128/256）由 `tools/make_icon.py` 生成，`app-icon.png` 用于界面。

### 界面与主题
- **5 套主题**：午夜蓝、曜石黑、暖咖、极光、晨光白（浅色）。设置里切换，**保存后立即换肤**（已打开的窗口与标题栏同步更新），写入设置并在下次启动时恢复。
- **顶栏**：Logo + 应用名、服务器地址状态芯片、全局搜索框（回车或点“搜索”）、刷新 / 设置 / 切换账号。
- **侧栏导航**：继续观看、媒体库（电影 / 剧集 / 动漫），当前项带主题色指示条。
- **自适应海报墙**：按窗口可用宽度计算列数（目标列宽约 192px，图片宽 120–260px），每行填满、不再右侧留白；窗口缩放时 70ms 防抖自动重排，继续观看进度条随卡片缩放。
- **海报卡片**：圆角卡片 + 4K / HDR 徽标、片名与信息；继续观看卡片底部有主题色进度条和百分比；悬停高亮。
- **细滚动条**：全局 10px 宽、6px 圆角半透明滑块（由次级文字色派生，跟随主题深浅），无箭头按钮，悬停/拖动加深。
- **详情页**：宽幅 Hero 背景图（来自 `backdrops`）+ 渐变遮罩；标题 + 元数据标签（年份、时长、分辨率、HDR/SDR、音频、评分等）；海报、简介、播放入口；剧集为“选集”区（选季 + 分集按钮）。
- **排序**：媒体库支持“最近发行 / 评分最高 / 标题 A→Z”。
- **全局搜索**：顶栏搜索电影、剧集（自动过滤 Person 类型结果），结果以海报墙展示。
- **多片源版本**：电影详情页读取 `stream/list`，有多个文件时出现“片源版本”下拉框（例如《野兽座驾》的 `4K · SDR · HEVC` 与 `4K · HDR10 · HEVC · 10bit`），播放时使用所选版本的 `media_guid`。
- 窗口标题栏跟随深色/浅色主题（DWM Immersive Dark Mode）。

![搜索](docs/screenshots/search.webp)

### 播放与控件（v0.3.0 重构）
- **本地直连播放**（libmpv 0.42 嵌入）：
  - 默认 GPU 硬解：`vo=gpu-next`、`gpu-api=d3d11`、`hwdec=auto-safe`；状态行实时显示 `hwdec-current`、`vo`、编码、分辨率、fps、丢帧数、片源类型（局域网原画 / 云盘直链）。
  - 设置三档：自动 / 指定 GPU（`d3d11va` / `nvdec` / `qsv` / `dxva2`，可填首选显卡匹配名）/ CPU 软解（`hwdec=no`）。
  - 解码/播放出错自动切 CPU 软解并从当前位置重试一次；指定 GPU 但硬解未生效时状态行给出提示（mpv 已用 CPU 软解）。
  - 内封字幕（SRT/ASS/PGS 等）与多音轨由 mpv 直接渲染/切换；**可加载本地字幕文件**（`.srt/.ass/.ssa/.sub/.vtt`）。
- **自绘控件层**（`PlayerOverlay`，独立透明窗口覆盖在视频画面上，绕过 WindowsFormsHost/WPF 的 airspace 限制；mpv 自带 OSC 与内建键鼠处理已关闭，避免双层控件）：
  - 顶部（v0.4.1 精简）：左上返回/关闭箭头 + 片名。技术状态行、`硬解 · D3D11VA` 徽标与右上 ✕ 关闭按钮已按要求移除；`Esc` 仍可关闭。
  - 底部：自定义进度条（圆角轨道、主题色进度、悬停/拖动时间气泡、松手提交 seek）、`上一集`/`下一集`（多集才启用）、圆形播放/暂停、音量图标（静音切换）+ 音量条、`音轨`、`字幕`、`倍速`、全屏切换。
  - **列表选择（v0.5.0）**：音轨 / 字幕 / 倍速三个 pill 改为点开**弹出列表**选择（原独立的“字幕文件”按钮已并入字幕列表底部）：
    - 音轨列表：列出全部音轨，如 `英语 · EAC3 · 5.1`（标题/语言名 · 编解码 · 声道）。
    - 字幕列表：首项“关闭字幕”，其后各字幕轨（如 `简英 · SUBRIP`、`简英 · ASS · 外挂`），末项“加载本地字幕文件…”。
    - 倍速列表：`0.5x / 0.75x / 1.0x / 1.25x / 1.5x / 1.75x / 2.0x / 2.5x / 3.0x` 九档。
    - 选中项文字与 ✓ 用主题色高亮（`AutomationProperties.HelpText=已选中`）；列表浮在控制条上方（右对齐锚点按钮）；再点同一按钮 / 点画面空白处 / `Esc` 收起；列表展开时控件不自动隐藏；pill 文字后带下拉箭头。
  - **图标重设计（v0.4.0）**：统一 24 网格、圆角线性风格——播放=圆角三角、暂停=圆头胶囊竖条、上一集/下一集=圆头竖条+圆角三角、音量=描边喇叭+声波（静音为叉）、全屏/退出=圆角四角框、返回/关闭=圆头线条；音轨/字幕/字幕文件/倍速 pill 增加小图标（均衡器条 / 圆角字幕框 / 字幕框+加号 / 仪表盘），标签过长时省略并保留 ToolTip 全文；播放器窗口最小宽度 900。
  - 交互：播放中 **3 秒无操作自动淡出控件并隐藏鼠标**（拖动进度/音量时不隐藏）；鼠标移动/点击/按键即重新显示；单击画面播放/暂停，双击画面全屏，滚轮调节音量。
  - 键盘：`F11/F` 全屏、`Esc` 退出全屏（非全屏时关闭）、`空格` 暂停、`←/→` ±5s、`↑/↓` 音量、`A` 音轨、`S` 字幕、`M` 静音、`PageUp/PageDown` 上一集/下一集。
  - 控件层实时跟随播放窗口的移动、缩放、最大化、最小化、全屏切换（Win32 `ClientToScreen` + `SetWindowPos`）。
  - 电影详情支持“播放 / 继续播放 mm:ss / 从头播放”；剧集整季连播、播完自动下一集、`上一集/下一集` 手动切换。
- **进度写回 NAS 飞牛影视**（`POST /v/api/v1/play/record`）：
  - 播放开始即上报，之后约每 10 秒心跳；暂停、拖动 seek、切集、关闭窗口、播放结束立即补报（退出最多等 1.5 秒）。
  - 每次上报前先写入本地 `pending-progress.json`，成功后移除；断网/失败进入队列，恢复或下次启动时补报。
  - 补报前读服务端进度：服务端 `ts` 已更靠后（别的设备看得更远）则放弃旧补报，**不覆盖更新记录**。
  - 进度保存在飞牛影视自己的库里，官方 Web / 手机 / TV 的“继续观看”同步可见并可从同一位置续播。

### 设置
- **外观**：界面主题（保存后立即生效）。
- **播放与解码**：解码模式、GPU 硬解方式、渲染后端、首选显卡、缓存上限（MiB）、默认音量。

![设置](docs/screenshots/settings.png)

## 运行

1. **单文件 exe**（推荐）：下载 `FntvWin-0.5.2-win-x64.exe`（约 116 MB，自包含 .NET 8 运行时与 libmpv，已签名），双击即可运行，无需解压其他文件；首次启动会先把内置文件解压到 `%TEMP%\.net\FntvWin\`（数秒）。默认数据目录为 `%LOCALAPPDATA%\FntvWin`；在 exe 同目录放一个空的 `portable.flag` 即切换为便携模式（数据写入 exe 旁的 `data\`）。
2. **完整压缩包**：解压 `FntvWin-0.5.2-win-x64.zip`，运行 `FntvWin.exe`（已签名；目录内含 `portable.flag`，默认便携模式）；或直接运行 `dist\FntvWin\FntvWin.exe`。
3. 系统要求：Windows 10 22H2（19045）及以上 / Windows 11，x64；**自带 .NET 8 运行时**。
4. 登录：服务器地址默认 `http://192.168.31.97:8005`（飞牛影视 `trim.media` 端口，**不是 8056**）；用户名/密码为飞牛影视（fnOS）账号。首次登录后令牌以 DPAPI 加密保存，密码不落盘。

### 数据目录
- 本发布包为便携模式（exe 同目录 `portable.flag`）：数据写入 `<exe目录>\data\`（`settings.json`、`token.dat`、`pending-progress.json`）。
- 该目录不可写时自动回退：`%LOCALAPPDATA%\FntvWin` → `%APPDATA%\FntvWin` → `%TEMP%\FntvWin`；可用环境变量 `FNTV_DATA_DIR` 覆盖。
- `token.dat` 为 DPAPI(CurrentUser) 加密，换用户/机器无法解密。

## 截图

| 详情页（Hero + 标签 + 片源版本） | 播放中（自绘控件层，v0.5.2 列表选择器） |
|---|---|
| ![电影详情](docs/screenshots/movie-detail.webp) | ![播放](docs/screenshots/player.png) |

**字幕列表展开（点“字幕”弹出：关闭字幕 / 各字幕轨 / 加载本地字幕文件…）：**
![弹出字幕列表](docs/screenshots/player-list.png)

**海报墙滚动到 35%（自适应列 + 细滚动条滑块随动）：**
![滚动后的海报墙](docs/screenshots/library-scrolled.png)

| 晨光白（浅色主题） | 设置（外观 / 播放与解码） |
|---|---|
| ![浅色主题](docs/screenshots/theme-light.webp) | ![设置](docs/screenshots/settings.png) |

## 协议要点（实测版本：飞牛影视 0.10.0 / mediasrv 0.8.46）

Base URL：`http://<NAS_IP>:8005`。

| 用途 | 请求 |
|---|---|
| 登录 | `POST /v/api/v2/user/loginByPassword`，body `{username, password: sha256hex(password), app_name:"trimemedia-web"}` → `data.token` |
| 请求头 | `Authorization: <token>`、`authx: nonce=..&timestamp=..&sign=..`、`Accept: application/json` |
| Authx 签名（0.10 前端算法） | `sign = MD5(apiKey + "_" + path + "_" + nonce + "_" + timestamp + "_" + MD5(body 或排序后的 query) + "_" + appKey)`；GET 用 query 排序（空格 `%20`）→ decodeURIComponent → MD5；POST 用发送的 JSON 原文 MD5；apiKey/appKey 来自 Web 前端（见 `FnSigner.cs`） |
| 媒体库 / 条目 | `GET /v/api/v1/mediadb/list`；`POST /v/api/v1/item/list` `{ancestor_guid, exclude_grouped_video:1, sort_type, sort_column, page, page_size}`，`sort_column` 实测可用：`release_date` / `vote_average` / `title` |
| **搜索** | `GET /v/api/v1/search/list?q=<关键词>&page=1&page_size=100`（服务端一次返回全部匹配数组，含 `Person` 类型，客户端过滤与分页） |
| 季 / 集 | `GET /v/api/v1/season/list/{tv_guid}`；`GET /v/api/v1/episode/list/{season_guid}` |
| 播放信息 | `POST /v/api/v1/play/info` `{item_guid}` → `media_guid`、`video_guid`、`audio_guid`、`subtitle_guid`、`ts`、`item.duration`、`item.backdrops` |
| 流信息 | `POST /v/api/v1/stream` `{media_guid, ip: md5hex(username), header:{"User-Agent":["trim_player"]}, level:1}` → `file_stream`、`video_stream`、`audio_streams`、`subtitle_streams`、`qualities`、`direct_link_qualities`、`cloud_storage_info`、`header` |
| **多版本列表** | `GET /v/api/v1/stream/list/{item_guid}` → `files[]` 与 `video_streams[]`（`media_guid`、`resolution_type`、`color_range_type`、`codec_name`、`bit_depth`…） |
| **局域网原画直链** | `GET /v/api/v1/media/range/{media_guid}`，带 `Authorization` 头，支持 Range（实测 206） |
| **云盘 / STRM 直链** | `stream` 返回的 `direct_link_qualities[0].url`，带 `header.Cookie` / `header.User-Agent` |
| 进度上报 | `POST /v/api/v1/play/record` `{item_guid, media_guid, video_guid, audio_guid, subtitle_guid, play_link(主机名), ts, duration}` → `{code:0,data:true}` |
| 继续观看 | `GET /v/api/v1/play/list` |

> `qualities` 是**服务端转码档位**，本客户端**不使用**，不默认转码。
> 旧版（0.9.x）的 `MD5(nonce+timestamp+token)` 签名保留为兼容回退（`FnSigner.BuildLegacyAuthx`）。

## 实测记录

| 版本 | 验证项 | 结果 |
|---|---|---|
| v0.1 | 登录 / 媒体库 / 条目 / 分集 | 登录成功；电影 609、剧集 2323、动漫；《银翼杀手2099》第 1 季 8 集加载成功 |
| v0.1 | 原画直链 Range | `GET /v/api/v1/media/range/62d7df…` → **HTTP 206**，`Content-Range: bytes 0-1023/11702176209` |
| v0.1 | mpv 0.42 硬解（命令行） | `gpu-next` + `d3d11` + `auto-safe`：`Using hardware decoding (d3d11va)`，RTX 5080 Laptop，0 丢帧 |
| v0.1 | libmpv 嵌入播放 | 47.38s：`hwdec=d3d11va`、`vo=gpu-next`、HEVC 3840x1600 24fps、丢帧 0/0 |
| v0.1 | WPF 应用播放 + 关闭回传 | 状态栏 `hwdec=d3d11va …`；关闭后服务端读回 `ts=29`；`pending-progress.json` 为空；还原 0 后从“继续观看”消失 |
| v0.2 | 全局搜索 | 输入“银翼” → `搜索：银翼 · 2 条结果`（名侦探柯南：银翼的魔术师 / 银翼杀手2099） |
| v0.2 | 主题即时切换 + 持久化 | 设置里选“晨光白 · 浅色”保存 → 主界面立即变浅色；重启后仍为浅色（settings.json `"theme":"light"`） |
| v0.2 | 片源版本下拉 | 《野兽座驾》显示 2 个版本；选择 `4K · HDR10 · HEVC 3840x1600 · 10bit` 播放成功，状态栏 `hwdec=d3d11va · vo=gpu-next · HEVC 3840x1600 24.0fps · 丢帧 0/0` |
| v0.2 | HDR10 版本播放的回传 | 关闭后服务端读回 `ts=27`，`pending-progress.json` 为空；随后 `--set-ts 0` 还原（继续观看不再包含该条目） |
| v0.2 | 新播放器顶栏 | 音轨 / 字幕 / 字幕文件 / 全屏 (F11) / 关闭 按钮均显示并可访问；单电影不显示上一集/下一集 |
| v0.2 | 新设置窗口 | 外观（主题）、播放与解码（模式、GPU、渲染、显卡、缓存、音量）分区显示正常 |
| v0.3 | 原版图标 | 顶栏 Logo、登录页 Logo、窗口标题栏与 exe 图标均为飞牛影视原版图标（`Assets/app.ico` 由 `icon_256.png` 生成） |
| v0.3 | 控件层定位 | 播放窗口客户区 1908×1094 @ (966,514)；控件层窗口同尺寸同位；全屏时两者均为 3840×2160，退出后精确还原 |
| v0.3 | 控件层状态 | 标题“野兽座驾”；状态 `hwdec=d3d11va · vo=gpu-next · H.265 / HEVC 3840x1600 24.0fps · 丢帧 0/0 · 局域网原画`；徽标“硬解 · D3D11VA”；音轨“音轨 · 英语 · EAC3”；字幕“字幕 · 简英” |
| v0.3 | 控件交互 | 倍速点击 `1.0x → 1.25x`；全屏/还原正常；电影播放关闭后服务端读回 `ts=108`（已还原 0，pending 为空） |
| v0.3 | 自动隐藏 | 播放 3 秒无操作后标题区域截图纯黑（控件隐藏）；UIA 暂停后标题/状态重新显示 |
| v0.3 | 剧集导航 | 第 2 集标题“第 2 集 世界缔造者”，上一集/下一集启用；点下一集→第 3 集（ts 读回 4），点上一集→第 2 集（关闭时 ts=37）；8 集进度已全部还原 0 |
| v0.3 | Release 启动 | 发布目录运行 `FntvWin.exe` → “飞牛影视 · 登录”窗口；exe/窗口图标为飞牛影视原版图标 |
| v0.4 | 自适应海报墙 | 1400 宽窗口下 5 列大卡片填满整行（图片宽约 202px，PrintWindow 2100×1320 截图确认无右侧留白），页脚 v0.4.0 |
| v0.4 | 细滚动条 | 通过 UIA ScrollPattern 将海报墙滚动到 35% 成功（VerticalViewSize≈15.1%），截图确认内容滚动、右侧半透明细滑块随动；滚动条样式全局生效 |
| v0.4 | 播放器新图标 | 合成截图中圆角播放三角、圆头上一集/下一集、描边喇叭+声波、圆角全屏框、圆角关闭/返回、带图标 pill（均衡器/字幕框/字幕文件+/仪表盘 1.0x）均渲染正常；UIA 标签仍为“音轨 · 英语 · EAC3”“字幕 · 简英” |
| v0.4 | 进度回传 | 播放暂停后关闭，服务端读回 ts=9，`pending-progress.json` 为空，已还原 0（继续观看不含该条目） |
| v0.4.1 | 顶栏精简 | 播放器顶栏只保留返回箭头与片名；技术状态行、“硬解 · D3D11VA”徽标、右上 ✕ 已移除（UIA 确认 PlayerStatus / DecodeBadge 不存在，合成截图确认） |
| v0.4.1 | 进度回传 | 暂停后点返回关闭，服务端读回 ts=9，`pending-progress.json` 为空，已还原 0 |
| v0.5.0 | 音轨列表 | 展开音轨列表显示 `英语 · EAC3 · 5.1`（已选中）；选轨走 `aid` 属性切换 |
| v0.5.0 | 字幕列表 | 列表项 `关闭字幕`、`简英 · SUBRIP`（已选中）、`简英 · ASS`、`加载本地字幕文件…`；选“关闭字幕”→ pill 变 `字幕 · 关`；选 ASS → 该轨已选中；再选回 SUBRIP 还原 |
| v0.5.0 | 倍速列表 | 九档 0.5x–3.0x，`1.0x` 已选中；选 `1.25x` 后该档已选中，已还原 `1.0x` |
| v0.5.0 | 进度回传 | 暂停后点返回关闭，服务端读回 ts=9，`pending-progress.json` 为空，已还原 0 |
| v0.5.0 | 单文件 exe | `dist\single\FntvWin.exe`（116.2 MB，目录内唯一文件）复制到独立临时目录：启动进入主界面，播放《野兽座驾》成功（mpv 嵌入式加载、音轨/字幕列表正常），关闭后服务端读回 ts=32 并已还原 0；同目录放 `portable.flag` 时数据写入 exe 旁 `data\`、`%LOCALAPPDATA%\FntvWin` 未生成；Debug 0 error |
| v0.5.0 | GitHub | 仓库 `AdaJyao/FntvWin`（源码，不含 dist/libs/logs），Release `v0.5.0` 附 `FntvWin-0.5.0-win-x64.zip` 与 `FntvWin-0.5.0-win-x64.exe` |
| v0.5.1 | 代码签名 | 自签名证书 CN=AdaJyao（10 年）签发目录版 `FntvWin.exe` 与单文件 exe；`Get-AuthenticodeSignature` 均 `Status=Valid`，时间戳为 DigiCert RFC3161；证书已装入本机 Root/TrustedPublisher |
| v0.5.1 | 签名单 exe | 复制到独立空临时目录（`Status=Valid`）→ 启动主界面、播放《野兽座驾》成功（`音轨 · 英语 · EAC3`、`字幕 · 简英`），关闭后服务端读回 ts=10、`pending-progress.json` 为空并已还原 0 |
| v0.5.1 | 发布 | Release `v0.5.1` 附签名的 `FntvWin-0.5.1-win-x64.exe`（116.2 MB）与 `FntvWin-0.5.1-win-x64.zip`（118.1 MB） |
| v0.5.2 | 自动更新（端到端） | 以 v0.5.1 标识的单文件 exe 放入独立空目录启动 → 顶栏出现 `发现新版本 v0.5.2`；打开设置 → 更新自动显示 `当前版本 v0.5.1`、`发现新版本 v0.5.2（当前 v0.5.1）`、更新说明与“下载并安装”；点击后约 15 秒完成下载、SHA256/签名校验、进程退出（pid 9784）→ 替换（`update.log`：`replaced=True`、`launched target`）→ 新进程（pid 78480）启动，exe 哈希与发布资产一致、版本 0.5.2、签名 `Valid`，`.old` 已清理 |
| v0.5.2 | 更新通道 | `releases/latest/download/update.json` 可直接返回清单（version/tag/exe_url/size/sha256/release_url/notes）；GitHub 未认证 API 限流时清单通道仍可用；API 作为回退 |
| v0.5.2 | 发布 | Release `v0.5.2` 附 `FntvWin-0.5.2-win-x64.exe`（116.1 MB）、`FntvWin-0.5.2-win-x64.zip`（118.1 MB）、`update.json` |
| v0.5.2 | 单文件启动修复 | 直接从 `dist\` 启动报 `Failed to create directory [...\.net\FntvWin-0.5.2-win-x64\] for extracting bundled files`（退出码 `-2147450720`）：根因是项目目录树继承 `Low Mandatory Level`，exe 以低完整性进程运行，无权在 `%TEMP%` 创建解压目录。对目录树执行 `icacls ... /setintegritylevel (OI)(CI)M /T` 后，`dist\FntvWin-0.5.2-win-x64.exe` 与 `dist\FntvWin\FntvWin.exe` 均可直接启动进入登录窗口；新构建/新建文件继承 `Medium Mandatory Level` |

## 工程结构

```
FntvWin/
  FntvWin.sln
  PLAN.md                       方案 + 实施记录（第 14/15/16/17/18/19/20/21/22 节）
  README.md
  docs/screenshots/             界面截图（library/library-scrolled/search/theme-light/movie-detail/player/player-list/settings）
  src/
    FntvWin.Core/               协议模型、Authx 签名、FnApiClient（含 search/多版本）、设置/DPAPI、进度上报与离线队列
    FntvWin.Player/             libmpv P/Invoke、MpvController
    FntvWin.App/                WPF：App/ThemeManager/WindowChrome、登录、主界面、播放器（PlayerWindow + PlayerOverlay + PlayerControls）、设置、Assets（app.ico / app-icon.png）
  tools/
    probe-mpv.ps1               M0 PowerShell 探测
    FntvProbe/                  控制台端到端探测（core / player / seed / tv）
    uia.ps1 / uia_info.ps1 / uia_dump.ps1   UIA 自动化验证辅助（点击控件 / 读取控件状态 / 列出控件与列表项）
    capture_region.py           桌面区域抓图（验证视频+控件合成效果）
    capture_window.ps1          PrintWindow 抓取窗口（主界面文档截图）
    make_icon.py                由飞牛影视原版 PNG 生成 app.ico / app-icon.png
    fetch-mpv.ps1               下载 shinchiro mpv 构建（libmpv-2.dll / d3dcompiler_43.dll）到 libs/mpv/win-x64
    uia_dump.ps1                按控件类型/名称列出控件与 HelpText
    sign.ps1                     Authenticode 签名（signtool / SHA256 / DigiCert 时间戳，密码从本机密码本读取）
    trust-signing-cert.ps1      把 signing/FntvWin-CodeSigning.cer 装入本机受信任根/发布者
  signing/
    FntvWin-CodeSigning.cer     自签名代码签名证书公钥（CN=AdaJyao，指纹 02CEB091…F7ECC）
  update.json                   更新清单（最新版本号、exe 地址、SHA256、更新说明；每个 Release 作为资产上传）
  libs/mpv/win-x64/             mpv 0.42 / libmpv-2.dll / 头文件（shinchiro 2026-12-10 构建）
  logs/                         mpv 探测日志
  tests/                        预留单元测试目录
  dist/
    FntvWin/                    Release 自包含输出（v0.5.2，目录版，exe 已签名）
    FntvWin-0.5.2-win-x64.zip   发布压缩包（便携目录版，已签名）
    FntvWin-0.5.2-win-x64.exe   单文件 exe（自包含 + 内嵌 libmpv，已签名）
```

### 构建

```powershell
# 需要 .NET 8 SDK（含 Windows Desktop 目标包）与 Windows x64
cd 05-项目\FntvWin
dotnet build src\FntvWin.App\FntvWin.App.csproj -c Debug
dotnet publish src\FntvWin.App\FntvWin.App.csproj -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=false -p:DebugType=none -o dist\FntvWin

# 单文件 exe（内嵌 libmpv-2.dll / d3dcompiler_43.dll，启动时自解压到 %TEMP%\.net\FntvWin）
dotnet publish src\FntvWin.App\FntvWin.App.csproj -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeAllContentForSelfExtract=true -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true -p:DebugType=none -o dist\single
```

首次构建前如 `libs/mpv/win-x64` 为空，运行 `pwsh tools\fetch-mpv.ps1` 下载 mpv 0.42 / libmpv（约 200 MB 下载）。`.gitignore` 已排除 `bin/obj/dist/logs/libs` 中的二进制。

mpv/libmpv 来自 [shinchiro/mpv-winbuild-cmake](https://github.com/shinchiro/mpv-winbuild-cmake) 的 `20261210` 构建（mpv v0.42.0-269-gafd386480）。

### 开发探测工具

```powershell
tools\FntvProbe\bin\Debug\net8.0-windows\FntvProbe.exe core --user <账号> --pass <密码> --write-progress
tools\FntvProbe\bin\Debug\net8.0-windows\FntvProbe.exe player --user <账号> --pass <密码> --seconds 14
tools\FntvProbe\bin\Debug\net8.0-windows\FntvProbe.exe seed --user <账号> --pass <密码>
```

## 已知限制（v0.5.2）

- 未实现：类型/地区/年份/分辨率筛选标签、弹幕、跳过片头片尾、多账户、远程 FN Connect、自动更新、SQLite 元数据与图片磁盘缓存（当前为内存缓存）。
- 外挂字幕目前仅支持手动加载本地字幕文件；NAS 侧挂字幕文件与 STRM 侧挂字幕尚未接入。
- 多版本片源选择仅在电影/单集详情生效；通过“继续观看”续播时用 `play/info` 返回的默认版本，进度上报也按默认版本的 guid 记录。
- 搜索为服务端一次返回全部匹配（客户端每页 60 条分页）；`page/page_size` 在服务端未生效。
- 仅在本机 NVIDIA RTX 5080 Laptop 的 D3D11VA 上实测；AMD/Intel 的 d3d11va/qsv、纯 CPU 软解、Win10、HDR 显示映射、DTS/TrueHD 直通需对应硬件复测；STRM/云盘直链代码路径存在但本 NAS 无样本，未实测。
- 控件层是独立透明窗口（WPF `AllowsTransparency`，依赖 DWM 合成），不属于播放器的其他窗口仍可能遮挡它；控件层随播放窗口移动/缩放/全屏实时对齐。
- 正在拖动进度条/音量条时不会自动隐藏；暂停时控件保持显示；播放且 3 秒无鼠标移动/按键后自动隐藏。
- 代码签名为**自签名**：本机已信任（不再提示未知发布者）；其他未安装 `signing/FntvWin-CodeSigning.cer` 的机器仍会显示未知发布者 / SmartScreen 提示，直至用户信任该证书或改用 CA 签发证书。单文件 exe 的签名在自解压前校验，解压出的临时文件不单独签名。
- 自动替换 exe 仅支持单文件版；目录版（便携文件夹）更新时只提示并打开发布页。更新检查与下载依赖 GitHub 可达；启动检查失败静默忽略，可在设置里手动重试。自签名证书用于校验更新包签名者指纹（不依赖本机信任链）。

### 故障排查
- **单文件 exe 双击没反应 / 立即退出（退出码 `-2147450720` 或 `-2147450720` 相关）**：若命令行/事件中看到 `Failure processing application bundle. Failed to create directory [...\.net\<exe名>\] for extracting bundled files`，说明 exe 所在目录被标记为低完整性（`Low Mandatory Level`，常见于从沙箱/低完整性工作区直接运行）。解决：把 exe 复制到普通目录（桌面、D 盘新建文件夹）即可；或在该目录执行 `icacls "<目录>" /setintegritylevel "(OI)(CI)M" /T`（本项目可用 `pwsh tools\fix-integrity.ps1` 修复整个项目目录树），然后重新运行。
- **更新后自动重启失败**：查看 `%TEMP%\FntvWin-update\v<版本>\update.log`；目标目录无写权限时会自动从临时目录启动新 exe。手工覆盖失败可删除同目录残留的 `FntvWin.exe.old` 后重试。
- 协议来自社区抓包与本机前端还原，非官方稳定 API；飞牛影视升级后可能需要适配。
- 主题切换基于 WPF `DynamicResource`；个别系统标题栏在浅色主题下可能显示为系统强调色（取决于 Windows 版本/设置）。
- 自适应海报墙按目标列宽约 192px 计算列数（最少 2 列，图片宽 120–260px）；极窄窗口下卡片仍可正常显示但信息行会省略。
- 键盘快捷键 `A`/`S` 仍走原有的循环切换音轨/字幕逻辑（按钮点击走列表选择）；`Esc` 在列表展开时优先收起列表。

## 许可

- 随包的 mpv / libmpv 来自 shinchiro 的 GPLv2+ 构建；对外分发时请随附 mpv 许可与源码获取方式。
- 参考的开源项目（fntv-electron、fnos-tv、fntv_danmu_all、fnos-external-player）仅用于协议观察，未复制其代码。
