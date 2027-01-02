# FntvWin — 飞牛影视 Windows 客户端（v0.6.2）

Windows 原生桌面客户端（WPF + .NET 8 + libmpv）：直连飞牛影视（fnOS `trim.media`）媒体库，取**原画直链**在本地用 **GPU / CPU 解码**，NAS 只读文件、**零转码**；播放进度写回 NAS 飞牛影视。

- GitHub 仓库：<https://github.com/AdaJyao/FntvWin> · Releases：<https://github.com/AdaJyao/FntvWin/releases>
- 界面设计遵循 **BatteryHub 设计系统**（`05-项目/_设计参考/BatteryHub-Windows桌面设计系统.md`），落地与偏差记录见 [docs/设计系统-BatteryHub落地记录.md](docs/设计系统-BatteryHub落地记录.md)。

![海报墙（Onyx 主题）](docs/screenshots/library.png)

## 功能（v0.6.2）

### 修复（v0.6.2）
- **媒体库展示逻辑修复**：此前 `item/list` 未带类型过滤，剧集库/动漫库把 TV / Season / Episode 全部混排（例如剧集库显示 2323 条分集、动漫库显示 1471 条分集）。现在按飞牛影视官方 Web 的过滤约定，在请求体加 `tags: {type: [...]}` 由服务端过滤：**电影库** `["Movie"]`（603 部）、**剧集库** `["TV"]`（52 部剧集本体）、**动漫/混合库** `["Movie","TV","Video"]`（30 部：剧场版+番剧+PV 视频，不含分季/分集/目录）。列表总数与媒体库真实条目数一致，详情/选集/播放正常。
- **导航焦点样式**：去掉 WPF 默认虚线焦点框，改为 1px 主题色圆角描边（键盘/无障碍焦点可见）。

### 修复与改进（v0.6.1）
- **播放器鼠标响应修复**：播放窗口在前台、控件层未激活时，WPF 会把第一次点击用于激活窗口而吞掉（表现为点按钮/画面没反应）。现在鼠标移动/悬停到控件层、左键按下时都会主动激活控件层，全屏切换后也重新拿回激活，播放窗口在前台时首次点击即生效。同时调整列表/控件动效。
- **各主题下文字可读性**：强调色上的文字（主按钮、分段选中项、下拉选中项、播放键图标）改为在纯黑/纯白中自动选对比度更高者，修复 Slate / Plum / Ember / Neon / Sunset 等浅色 hot 上白字看不清；海报 4K/HDR 徽标文字改用主题 `light` 色，修复 Pearl 等浅色主题下白字不可见。
- **设置页布局**：内容区取消 900px 固定宽度，卡片与行随窗口铺满全宽，右侧不再大面积留白。
- **首选显卡改为列表选择**：不再手填文本框；下拉列出“自动（由 mpv 选择）”+ 注册表枚举到的显示适配器（本机：Intel(R) Graphics / NVIDIA GeForce RTX 5080 Laptop GPU / Todesk Virtual Display Adapter），选择即时保存；旧的手动值若不在列表会保留显示。

### 界面设计（BatteryHub 设计系统重构）
- **28 套主题色板**：14 暗 + 14 亮（Black Vanilla / Umber / Graphite / **Onyx**（默认暗）/ Slate / Pine / Ocean / Plum / Ember / Neon / Aurora / Sunset / Volt / Gray；**Pearl**（默认亮）/ Linen / Sage / Lilac / Snow / Vanilla / Sakura / Lagoon / Apricot / Matcha / Glacier / Cherry / Prism / Silver），每套 12 语义字段（back / surf / tile / stroke / muted / light / deep / control / hot / charge / tints / glow）。
- **主题模式**：跟随系统（读取 `AppsUseLightTheme`，监听系统明暗变化实时切换）/ 深色 / 浅色；暗色与亮色色板不混用。旧版 5 套主题设置自动迁移到 Onyx / Graphite / Umber / Aurora / Pearl。
- **无边框单窗口仪表盘**：自绘标题带可拖动；左侧 212px 图标导航（继续观看 / 媒体库 / 设置，选中 = tile 圆角条 + hot 图标 + Bold）；顶栏标题 + 副标题 + 搜索 + 排序 + 更新/刷新/最小化/最大化/关闭（Segoe Fluent Icons，虚线字形不可用时回退 Segoe MDL2 Assets）。
- **设置内嵌主窗口**（不再弹独立设置窗）：左侧“设置”进入同窗口页面；分组小标题 + 圆角 15 卡片 + 图标 chip 行 + 1px 分隔线；**改动即时保存并生效**，无“确定/取消/保存”按钮。
- **组件**：卡片圆角 15 / 嵌套 12、1px `stroke` 描边、无重阴影；按钮高 30–32 圆角 8；分段控件（主题模式）= 深底槽 + hot 选中 pill；细滚动条（10px 轨道内 6px 圆角滑块，跟随主题）；Chip 标签；进度条 4px 圆角。
- **字体**：Segoe UI Variable Text/Display（回退 Segoe UI）+ 微软雅黑 UI；图标 Segoe Fluent Icons（回退 MDL2 Assets）；整数像素字号。
- **窗口与后台约定**：单实例（再次启动 exe 唤起已有窗口）；窗口位置/大小/最大化状态记忆（DIP）；`×` 或 `Esc` 只隐藏到后台（正在播放的窗口保持独立；关闭播放窗且主窗隐藏时自动重新显示主窗）；真正退出用“设置 → 账号与关于 → 退出应用”；也可用任务栏/系统关闭，隐藏后再次运行 exe 即可唤起。
- **主题化范围**：主窗口、详情页、登录页、设置页全部随主题切换；播放器控件层叠加在视频上，固定使用 Onyx 深色底保证可读性，仅强调色（播放键/选中项）跟随主题。播放窗口与登录窗口保留系统标题栏（偏差说明见设计记录）。

### 媒体库与播放
- **自适应海报墙**：按可用宽度计算列数（约 192px/列，图片宽 120–260px），每行填满；窗口缩放 70ms 防抖重排。卡片带 4K / HDR 徽标、片名与信息，继续观看带进度条。
- **详情页**：宽幅 Hero 背景图 + 渐变遮罩；标题 + 元数据标签（年份、时长、分辨率、HDR/SDR、音频、评分）；海报、简介、播放/继续播放/从头播放、片源版本下拉、剧集选集。
- **搜索 / 排序**：顶栏搜索电影、剧集（过滤 Person）；媒体库排序：最近发行 / 评分最高 / 标题 A→Z。
- **本地直连播放**（libmpv 0.42 嵌入）：默认 D3D11VA 硬解（`vo=gpu-next`、`gpu-api=d3d11`、`hwdec=auto-safe`），解码出错自动切 CPU 软解重试；设置三档（自动 / 指定 GPU `d3d11va/nvdec/qsv/dxva2` / CPU 软解）。
- **播放器控件层**（独立透明窗口，绕过 airspace；mpv OSC 关闭）：顶栏仅返回箭头 + 片名；底部自绘进度条、上一集/下一集、播放/暂停、音量、音轨 / 字幕 / 倍速 弹出列表、全屏；3 秒无操作自动隐藏；键盘 `F11/F` 全屏、`Esc`、`空格`、`←/→` ±5s、`↑/↓` 音量、`A/S/M`、`PageUp/PageDown` 切集。
- **列表选择**：音轨列表（`语言 · 编解码 · 声道`，如 `英语 · EAC3 · 5.1`）；字幕列表（`关闭字幕` / 各字幕轨（外挂标注）/ `加载本地字幕文件…`）；倍速 9 档 `0.5x–3.0x`；选中项主题色 + ✓，再点同一按钮/点空白/`Esc` 收起，列表浮于控制条上方。
- **进度写回 NAS**（`POST /v/api/v1/play/record`）：play/seek/切集/暂停/关闭即时补报 + 10 秒心跳；本地 `pending-progress.json` 离线队列；补报前比较服务端 ts，不覆盖更靠后的记录。

### 自动更新
- 启动静默检查（读最新 Release 资产 `update.json`，不消耗 GitHub API 配额；API 仅作回退）；有新版本时顶栏出现 `发现新版本 vX.Y.Z`，点击进入“设置 → 更新”。
- “设置 → 更新”：当前版本、检查更新、更新说明、打开发布页面；单文件 exe 可“下载并安装”（进度条 → 校验 SHA256 与签名证书指纹 `CN=AdaJyao` → 独立 PowerShell 脚本在进程退出后替换 exe、清理 `.old` 并重启）。
- 目录版（便携文件夹）提示自动安装仅支持单文件 exe。
- 更新清单 `update.json`：`{version, tag, name, exe_url, size, sha256, release_url, notes}`。

### 代码签名
- 发布 exe（单文件版与目录版 `FntvWin.exe`）均已 Authenticode 签名：**CN=AdaJyao, O=AdaJyao**（自签名，RSA 3072 / SHA256，DigiCert RFC3161 时间戳，指纹 `02CEB09167769BD7DD26FEE7F915D8B48DAF7ECC`，至 2037-01-01）。
- 公钥证书 `signing/FntvWin-CodeSigning.cer` 随仓库公开；PFX 私钥与密码只存本机（`07-密码本\certs\`），不入仓库；本机已信任（受信任的根/发布者）。
- 其他机器：管理员运行 `pwsh tools\trust-signing-cert.ps1` 或双击 `.cer` 装到“受信任的根证书颁发机构”；未安装证书的机器仍会看到未知发布者提示（需 CA 证书才能对陌生机器开箱即用）。

### 图标与品牌
- 飞牛影视原版图标（来自 NAS `trim.media` 的 `icon_256.png`）用于 exe 图标、窗口图标、顶栏 Logo、登录页 Logo。

## 运行

1. **单文件 exe**（推荐）：下载 `FntvWin-0.6.2-win-x64.exe`（约 116 MB，自包含 .NET 8 运行时与 libmpv，已签名），双击运行；首次启动会将内置文件解压到 `%TEMP%\.net\FntvWin-0.6.2-win-x64\`（数秒）。默认数据目录 `%LOCALAPPDATA%\FntvWin`；在 exe 同目录放一个空的 `portable.flag` 即切换为便携模式（数据写入 exe 旁 `data\`）。
2. **完整压缩包**：解压 `FntvWin-0.6.2-win-x64.zip`，运行 `FntvWin.exe`（目录内含 `portable.flag`，默认便携模式）。
3. 系统要求：Windows 10 22H2（19045）及以上 / Windows 11，x64；自带 .NET 8 运行时。
4. 登录：服务器地址默认 `http://192.168.31.97:8005`（飞牛影视 `trim.media` 端口，不是 8056）；用户名/密码为飞牛影视（fnOS）账号。首次登录后令牌以 DPAPI 加密保存，密码不落盘。

### 数据目录
- 便携模式（exe 同目录 `portable.flag`）：数据写入 `<exe目录>\data\`（`settings.json`、`token.dat`、`pending-progress.json`）。
- 该目录不可写时自动回退：`%LOCALAPPDATA%\FntvWin` → `%APPDATA%\FntvWin` → `%TEMP%\FntvWin`；可用环境变量 `FNTV_DATA_DIR` 覆盖。
- `settings.json` 原子写入；`token.dat` 为 DPAPI(CurrentUser) 加密。

## 截图

| 剧集库（v0.6.2 过滤后） | 动漫库（v0.6.2 过滤后） |
|---|---|
| ![剧集库](docs/screenshots/library-tv.png) | ![动漫库](docs/screenshots/library-anime.png) |

| 主界面（Onyx · 默认暗色） | 主界面（Ocean · 14 套暗色之一） |
|---|---|
| ![主界面 Onyx](docs/screenshots/library.png) | ![主界面 Ocean](docs/screenshots/library-ocean.png) |

| 设置页（内嵌 · Onyx） | 设置页（Pearl · 浅色，跟随系统） |
|---|---|
| ![设置 Onyx](docs/screenshots/settings.png) | ![设置 Pearl](docs/screenshots/theme-light.png) |

| 详情页（Ocean · 最大化） | 登录页（Pearl） |
|---|---|
| ![详情](docs/screenshots/detail.png) | ![登录](docs/screenshots/login.png) |

| 播放中（控件层，Ocean 强调色） | 字幕列表展开 |
|---|---|
| ![播放](docs/screenshots/player.png) | ![字幕列表](docs/screenshots/player-list.png) |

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
| 更新检查 | `GET https://github.com/AdaJyao/FntvWin/releases/latest/download/update.json`（回退 `api.github.com/repos/AdaJyao/FntvWin/releases/latest`） |

> `qualities` 是**服务端转码档位**，本客户端**不使用**，不默认转码。
> 旧版（0.9.x）的 `MD5(nonce+timestamp+token)` 签名保留为兼容回退（`FnSigner.BuildLegacyAuthx`）。

## 实测记录

| 版本 | 验证项 | 结果 |
|---|---|---|
| v0.1 | 登录 / 媒体库 / 条目 / 分集 | 登录成功；电影 609、剧集 2323、动漫；《银翼杀手2099》第 1 季 8 集加载成功 |
| v0.1 | 原画直链 Range | `GET /v/api/v1/media/range/62d7df…` → **HTTP 206**，`Content-Range: bytes 0-1023/11702176209` |
| v0.1 | mpv 0.42 硬解（命令行） | `gpu-next` + `d3d11` + `auto-safe`：`Using hardware decoding (d3d11va)`，RTX 5080 Laptop，0 丢帧 |
| v0.1 | libmpv 嵌入播放 | `hwdec=d3d11va`、`vo=gpu-next`、HEVC 3840x1600 24fps、丢帧 0/0 |
| v0.1 | WPF 应用播放 + 关闭回传 | 关闭后服务端读回 `ts=29`；`pending-progress.json` 为空；还原 0 后从“继续观看”消失 |
| v0.2 | 全局搜索 / 主题 / 片源版本 | 搜索“银翼”→2 条；主题即时切换并持久化；多版本下拉切换并播放 HDR10 成功；关闭回传 ts=27 已还原 |
| v0.3 | 播放器控件层 | 独立透明控件层定位/全屏同步；自动隐藏；剧集第 2→3→2 集切换（进度已还原）；原版图标应用到 exe/窗口/顶栏/登录页 |
| v0.4 | 自适应海报墙 + 细滚动条 + 新图标 | 5 列填满整行；滚动到 35% 滑块随动；播放器全部新图标与 pill 小图标渲染正常；进度回传 ts=9 已还原 |
| v0.4.1 | 顶栏精简 | 只保留返回箭头与片名；`PlayerStatus` / `DecodeBadge` 不存在 |
| v0.5.0 | 列表选择 | 音轨列表 `英语 · EAC3 · 5.1`；字幕列表选关闭字幕→`字幕 · 关`、选 ASS→已选中、还原 SUBRIP；倍速 1.0x→1.25x→1.0x |
| v0.5.0 | 单文件 exe / GitHub | 单 exe 独立目录播放成功（ts=32 已还原）；`portable.flag` 便携模式验证通过；仓库与 Release 创建 |
| v0.5.1 | 代码签名 | 目录版与单文件 exe `Status=Valid`（CN=AdaJyao + DigiCert 时间戳）；本机 Root/TrustedPublisher 已安装；签名单 exe 播放成功 |
| v0.5.2 | 自动更新端到端 | v0.5.1 测试 exe 顶栏出现 `发现新版本 v0.5.2` → 设置 → 下载并安装 → 约 15s 完成校验、替换（`replaced=True`、`launched target`）并重启，哈希一致、签名 Valid；`update.json` 主通道与 API 回退 |
| v0.5.2 | 单文件启动修复 | 定位 `Low Mandatory Level` 导致无法在 `%TEMP%` 建解压目录；`icacls ... /setintegritylevel (OI)(CI)M /T` 后 dist 下单文件与目录版均可直接启动 |
| v0.6.0 | BatteryHub 主题系统 | 28 套色板（14 暗 + 14 亮）；主题模式分段（跟随系统/深色/浅色）即时生效；Pearl 浅色（`themeMode=light, themeLight=pearl`）与 Ocean 暗色（`themeMode=dark, themeDark=ocean`）截图确认；旧版 `theme=midnight` 自动迁移为 Onyx；设置原子写入 |
| v0.6.0 | 无边框单窗口 + 内嵌设置 | 无边框主窗口（自绘标题带、最小化/最大化/还原/关闭按钮）；左侧图标导航“设置”进入内嵌设置页（无独立设置窗、无确定/取消）；设置页隐藏搜索/排序；Esc 从设置返回浏览（标题恢复“电影 / 609 部 · 已显示 60”）；非法缓存值（9999）显示行内提示且不保存，恢复 768 后提示消失 |
| v0.6.0 | 窗口记忆 / 单实例 / 关闭隐藏 | 拖动缩放到 200,160 1650×1020 物理像素 → 保存 DIP 133,107,1100×680，重启还原；点关闭后进程保留且窗口隐藏；再次运行 exe → 第二实例退出、原窗口显示（单实例）；最大化 3850×2170（含 4DIP 内缩补偿）→ 还原精确回到原尺寸；重置位置回到居中 1400×880 DIP；“退出应用”后进程为 0 |
| v0.6.0 | 播放器 / 登录页 | 播放器控件层 Ocean 强调色 + 英语 · EAC3 / 字幕列表正常，关闭后服务端读回 ts=10 并还原 0；登录页 Pearl（跟随系统 AppsUseLightTheme=1）截图确认；Debug 0 error |

| v0.6.1 | 播放器鼠标首次点击 | 播放窗口置前台（控件层未激活）→ 光标移到“字幕”按钮单击一次 → 列表立即展开（关闭字幕 / 简英 · SUBRIP 已选中 / 简英 · ASS / 加载本地字幕文件…），前台切到“播放控件” |
| v0.6.1 | 主题对比度 | 28 套主题对比度计算：AccentForeground 改按对比度择优后，Slate/Plum/Ember/Neon/Sunset 的 hot 上文字由 1.8–2.6 提升为深色高对比（Neon 设置页截图确认选中分段深字清晰）；Pearl 主界面 4K 徽标深色字可见 |
| v0.6.1 | 设置页布局 + 显卡下拉 | 设置页卡片铺满内容区全宽（无右侧留白）；首选显卡下拉列出 4 项（自动 + 3 个适配器），选择即时保存 |
| v0.6.2 | 媒体库展示逻辑 | 请求体加 `tags.type` 服务端过滤：电影 `["Movie"]`→603 部；剧集 `["TV"]`→52 部（银翼杀手2099 / Radioactive Emergency / 年少有为…，不再混入 Season/Episode）；动漫 `["Movie","TV","Video"]`→30 部（斗破苍穹剧场版、星辰变、神印王座…）；剧集详情加载“共 8 集”与分集按钮正常 |
| v0.6.2 | 导航焦点 | 去掉虚线焦点框，改为 1px Accent 圆角描边（截图确认） |
## 工程结构

```
FntvWin/
  FntvWin.sln
  PLAN.md                       方案 + 实施记录（第 14–24 节）
  README.md
  docs/
    screenshots/                界面截图（library/library-ocean/settings/theme-light/detail/login/player/player-list）
    设计系统-BatteryHub落地记录.md  BatteryHub 设计系统落地与偏差说明
  src/
    FntvWin.Core/               协议模型、Authx 签名、FnApiClient、设置（主题模式/窗口记忆/原子写）、更新服务 UpdateService、DPAPI、进度上报与离线队列
    FntvWin.Player/             libmpv P/Invoke、MpvController
    FntvWin.App/                WPF：App（单实例/系统主题监听）/ ThemeManager（28 套 BatteryHub 色板）/ WindowChrome、
                                登录、主界面 MainWindow（无边框仪表盘）/ MainWindow.Settings.cs（内嵌设置页/更新/窗口记忆）、
                                播放器（PlayerWindow + PlayerOverlay + PlayerControls）、UpdateInstaller、Assets（app.ico / app-icon.png）
  tools/
    probe-mpv.ps1               M0 PowerShell 探测
    FntvProbe/                  控制台端到端探测（core / player / seed / tv）
    uia.ps1 / uia_info.ps1 / uia_dump.ps1   UIA 自动化验证辅助
    capture_region.py           桌面区域抓图（视频+控件合成效果）
    capture_window.ps1          PrintWindow 抓取窗口
    make_icon.py                由飞牛影视原版 PNG 生成 app.ico / app-icon.png
    fetch-mpv.ps1               下载 shinchiro mpv 构建到 libs/mpv/win-x64
    sign.ps1                    Authenticode 签名（signtool / SHA256 / DigiCert 时间戳，密码从本机密码本读取）
    trust-signing-cert.ps1      把 signing/FntvWin-CodeSigning.cer 装入本机受信任根/发布者
    fix-integrity.ps1           修复目录低完整性标签（单文件 exe 无法在 %TEMP% 解压时）
  signing/
    FntvWin-CodeSigning.cer     自签名代码签名证书公钥（CN=AdaJyao）
  update.json                   更新清单（每个 Release 作为资产上传）
  libs/mpv/win-x64/             mpv 0.42 / libmpv-2.dll（shinchiro 2026-12-10 构建）
  logs/                         mpv 探测日志
  tests/                        预留单元测试目录
  dist/
    FntvWin/                    Release 自包含输出（v0.6.0，目录版，exe 已签名）
    FntvWin-0.6.2-win-x64.zip   发布压缩包（便携目录版，已签名）
    FntvWin-0.6.2-win-x64.exe   单文件 exe（自包含 + 内嵌 libmpv，已签名）
```

### 构建

```powershell
# 需要 .NET 8 SDK（含 Windows Desktop 目标包）与 Windows x64
cd 05-项目\FntvWin
dotnet build src\FntvWin.App\FntvWin.App.csproj -c Debug
dotnet publish src\FntvWin.App\FntvWin.App.csproj -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=false -p:DebugType=none -o dist\FntvWin

# 单文件 exe（内嵌 libmpv-2.dll / d3dcompiler_43.dll，启动时自解压到 %TEMP%\.net\<exe名>）
dotnet publish src\FntvWin.App\FntvWin.App.csproj -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeAllContentForSelfExtract=true -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true -p:DebugType=none -o dist\single
```

首次构建前如 `libs/mpv/win-x64` 为空，运行 `pwsh tools\fetch-mpv.ps1` 下载 mpv 0.42 / libmpv（约 200 MB）。`.gitignore` 已排除 `bin/obj/dist/logs` 与 libs 二进制。

mpv/libmpv 来自 [shinchiro/mpv-winbuild-cmake](https://github.com/shinchiro/mpv-winbuild-cmake) 的 `20261210` 构建（mpv v0.42.0-269-gafd386480）。

### 开发探测工具

```powershell
tools\FntvProbe\bin\Debug\net8.0-windows\FntvProbe.exe core --user <账号> --pass <密码> --write-progress
tools\FntvProbe\bin\Debug\net8.0-windows\FntvProbe.exe player --user <账号> --pass <密码> --seconds 14
tools\FntvProbe\bin\Debug\net8.0-windows\FntvProbe.exe seed --user <账号> --pass <密码>
```

## 已知限制（v0.6.2）

- 未实现：类型/地区/年份/分辨率筛选标签、弹幕、跳过片头片尾、多账户、远程 FN Connect、SQLite 元数据与图片磁盘缓存（当前为内存缓存）。
- 外挂字幕仅支持手动加载本地字幕文件；NAS 侧挂字幕文件与 STRM 侧挂字幕尚未接入。
- 多版本片源选择仅在电影/单集详情生效；通过“继续观看”续播时用 `play/info` 返回的默认版本，进度上报也按默认版本的 guid 记录。
- 搜索为服务端一次返回全部匹配（客户端每页 60 条分页）；`page/page_size` 在服务端未生效。
- 仅在本机 NVIDIA RTX 5080 Laptop 的 D3D11VA 上实测；AMD/Intel qsv、纯 CPU 软解、Win10、HDR 显示映射、DTS/TrueHD 直通需对应硬件复测；STRM/云盘直链代码路径存在但本 NAS 无样本，未实测。
- 控件层是独立透明窗口（WPF `AllowsTransparency`，依赖 DWM 合成），不属于播放器的其他窗口仍可能遮挡它。
- 代码签名为自签名：本机已信任；其他未安装 `signing/FntvWin-CodeSigning.cer` 的机器仍会显示未知发布者 / SmartScreen 提示。
- 自动替换 exe 仅支持单文件版；目录版（便携文件夹）更新时只提示并打开发布页。更新检查与下载依赖 GitHub 可达。
- 设计偏差（详见设计记录）：未提供任务栏小组件/托盘（FntvWin 非后台监控类软件）；播放器窗口与登录窗口保留系统标题栏；播放器控件层固定 Onyx 深色底（主题仅提供强调色）；音量/进度自绘控件保留原有矢量图标。
- 键盘 `A`/`S` 仍为循环切换音轨/字幕（按钮点击走列表选择）；`Esc` 在列表展开时优先收起列表。

### 故障排查
- **单文件 exe 双击没反应 / 立即退出（退出码 `-2147450720`）**：若提示 `Failed to create directory [...\.net\<exe名>\] for extracting bundled files`，说明 exe 所在目录带低完整性标签（`Low Mandatory Level`）。把 exe 复制到普通目录（桌面、D 盘新建文件夹）即可；或执行 `icacls "<目录>" /setintegritylevel "(OI)(CI)M" /T`（本项目可用 `pwsh tools\fix-integrity.ps1`）。
- **关闭窗口后程序不见了**：v0.6.0 起关闭/`Esc` 只隐藏到后台（BatteryHub 约定）；再次双击 exe 会唤起已有窗口（单实例），或在“设置 → 账号与关于 → 退出应用”彻底退出。
- **更新后自动重启失败**：查看 `%TEMP%\FntvWin-update\v<版本>\update.log`；目标目录无写权限时会自动从临时目录启动新 exe。
- 协议来自社区抓包与本机前端还原，非官方稳定 API；飞牛影视升级后可能需要适配。
- 自适应海报墙按目标列宽约 192px 计算列数（最少 2 列，图片宽 120–260px）；极窄窗口下信息行会省略。

## 许可

- 随包的 mpv / libmpv 来自 shinchiro 的 GPLv2+ 构建；对外分发时请随附 mpv 许可与源码获取方式。
- 参考的开源项目（fntv-electron、fnos-tv、fntv_danmu_all、fnos-external-player）仅用于协议观察，未复制其代码。

| v0.6.0 | 自动更新端到端 | 以 0.5.2 标识的单文件测试 exe 启动 → 顶栏 `发现新版本 v0.6.0` → 内嵌设置 → 更新显示 `发现新版本 v0.6.0（当前 v0.5.2）。` 与说明 → 下载并安装约 16 秒完成替换并重启；新 exe 哈希 `CDBA9701…` 与 Release 资产一致、版本 0.6.0、签名 `Valid` |


| v0.6.1 | 发布 | Release `v0.6.1` 附 `FntvWin-0.6.2-win-x64.exe`（116.1 MB，SHA256 `C5DF9BD7…BC0CF`）、`FntvWin-0.6.2-win-x64.zip`（118.1 MB，SHA256 `7AC537FE…2BEE2`）、`update.json`（latest 通道已指向 0.6.1） |


| v0.6.2 | 发布 | Release `v0.6.2` 附 `FntvWin-0.6.2-win-x64.exe`（116.1 MB，SHA256 `351A76C0…83918`）、`FntvWin-0.6.2-win-x64.zip`（118.1 MB，SHA256 `02FE64DF…FA960`）、`update.json`（latest 已指向 0.6.2） |
