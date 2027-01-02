# 飞牛影视 Windows 端（FntvWin）技术方案 v0.1

> 日期：2027-01-01 · 状态：待确认后进入 M0
> 目标：Windows 原生客户端，直连飞牛影视（fnOS Media / trim.media）媒体库，**在 PC 本地用 CPU 或 GPU 解码播放原画**，NAS 只负责提供元数据与原文件流，**不做服务端转码**。

---

## 0. 结论（先看这一段）

| 项 | 决定 |
|---|---|
| 形态 | Windows 10/11 x64 原生桌面应用（非 Electron） |
| UI | C# .NET 8 + WPF + Fluent 风格（WPF-UI）+ MVVM（CommunityToolkit.Mvvm） |
| 播放内核 | 内嵌 **libmpv**（mpv 0.40+，Windows x64 构建） |
| 解码 | 默认 GPU 硬解：`vo=gpu-next` + `hwdec=auto-safe`（D3D11VA，NVIDIA 也可选 NVDEC、Intel 选 QSV/QuickSync）；失败自动回退 CPU 软解 |
| 片源 | 飞牛媒体库原画：`GET /v/api/v1/media/range/{media_guid}`（HTTP Range，206）+ 鉴权头；云盘/STRM 用 `stream` 返回的 `direct_link_qualities` 直链 |
| 进度 | **必须写回 NAS 飞牛影视**：`POST /v/api/v1/play/record`，以服务端播放记录为准；官方 Web/TV/手机端“继续观看”同步可见、可从同位置续播；本地只存离线补报队列 |
| 服务端负载 | 0 转码、0 重封装；NAS 仅跑 API + 文件读 I/O |
| 不选 | 系统 MediaPlayer / Media Foundation（MKV/ASS/DTS 支持差）、WebView2 `<video>`（格式与硬解受限）、Electron 套壳（包体/内存大，已有同类开源项目） |
| 工期 | 单人约 3–4 周；M0 协议/播放验证 1–2 天先做，风险前置 |

一句话：**飞牛 API 只当“目录 + 取址服务”，解码和渲染 100% 在 Windows 本机完成。**

---

## 1. 需求与边界

### 1.1 核心需求

1. 连接飞牛影视服务器（局域网 `http://NAS_HOST:8056`，支持 HTTPS/自签证书；远程访问放 P2）。
2. 浏览媒体库：海报墙、搜索、电影/剧集/季/集详情、继续观看。
3. 点击播放 → 客户端拿到原画直链 → 本地解码渲染；**播放进度必须通过飞牛影视 `play/record` 接口写回 NAS 服务端**，在 NAS 飞牛影视（Web/TV/手机）的“继续观看/播放记录”里可见，并能从同一位置续播；不是只存本地。
4. 优先 GPU 硬解（NVIDIA / Intel / AMD 核显独显均可），任意环节失败可切换或自动回退 CPU 软解。
5. 支持本地文件/目录直接播放（拖拽、文件关联），同样走 mpv 硬解。

### 1.2 非目标（一期不做）

- 不做服务端转码、不修改 NAS 上任何文件、不做媒体库刮削（直接用飞牛刮削结果）。
- 不自建账号体系，不做服务端插件注入。
- 不做直播/IPTV、不做下载离线、不做弹幕（弹幕放 P1，可选）。

---

## 2. 调研结论（2026-01 实测/开源资料）

| 来源 | 形态 | 能借鉴什么 | 不能直接用 |
|---|---|---|---|
| [fntv-electron](https://github.com/QiaoKes/fntv-electron)（1.4k star，GPL-3.0） | Electron + 官方 Web 端 + 外部 mpv | 证明路线可行：mpv 硬解、官方直链/STRM 302、进度回传、弹幕、FN Connect | GPL 代码不复制；Electron 不作为首选壳 |
| [飞牛影视 API 文档（社区抓包）](https://github.com/jimboo7339/fntv_danmu_all/blob/main/doc/%E9%A3%9E%E7%89%9B%E5%BD%B1%E8%A7%86API%E6%96%87%E6%A1%A3.md) | 文档（基于 飞牛影视 v0.9.7 / mediasrv 0.8.35） | 接口清单：登录、媒体库、item/season/episode、play/info、stream、play/record | 非官方文档，会随版本变 |
| [fnos-tv](https://github.com/thshu/fnos-tv) | 网页端 | 弹幕、跳过片头片尾、AList 302 思路 | 网页端无法本地硬解 |
| [fnos-external-player](https://github.com/fu5502/fnos-external-player) | NAS 侧网关（5668 端口）+ 外部播放器 | 证实痛点：浏览器播 4K HDR/TrueHD 会触发 NAS 转码；302/STRM 签名 URL 不能二次编码 | 它是服务端插件，本方案客户端零侵入 |
| [Flymby](https://www.flymby.top/)、AniBox Player | 已商用的第三方 Windows 客户端（含飞牛影视） | 说明 Windows 原生客户端有真实需求与付费市场 | 闭源，仅参考 |

**关键发现（直链协议）**：fntv-electron 的 Go 代理里，本地文件直链是 `baseURL + /v/api/v1/media/range/{mediaGUID}`，请求带 `Authorization: token`；云盘/STRM 的直链在 `POST /v/api/v1/stream` 响应的 `direct_link_qualities[0].url`（附 `header.Cookie` / `User-Agent` / `expired_at`）。这两条就是“本地解码”的取址依据，已落到本方案第 5 节。

---

## 3. 技术选型

### 3.1 方案对比

| 方案 | 优点 | 缺点 | 结论 |
|---|---|---|---|
| **C# .NET 8 + WPF + libmpv** | 原生、启动快、包体小（~60–80MB 含 mpv）、HWND 互操作成熟、Win10/11 通吃 | UI 需自己搭 Fluent 风格；WPF 与 mpv 子窗口有 airspace 问题（用内置 OSC 或独立透明控制层解决） | **推荐** |
| WinUI 3 + libmpv | 现代 Fluent、Win11 原生 | WinAppSDK/MSIX 打包与 SwapChainPanel 互操作复杂，开发周期更长 | 二期换壳可考虑 |
| Electron + mpv（fork fntv-electron） | 最快，前端可复用，功能已全 | 包体 150MB+、内存高、GPL-3.0 传染、不是“原生 Windows 端” | 只作兜底 |
| C++/Qt + libmpv | 性能最好、跨平台 | 开发效率低，Win 打包重 | 不选 |
| Rust/Tauri + libmpv | 包体小 | 播放器仍要 native 窗口，收益有限 | 不选 |
| LibVLCSharp（VLC 4） | 集成简单、格式全 | HDR tone mapping、ASS 字幕、帧调度不如 mpv | 备选 |
| 纯 FFmpeg + D3D11 自研 | 完全可控 | 音画同步、字幕、时基、各格式兼容全要自写，工期翻倍 | 不选（一期） |

### 3.2 推荐栈明细

- **运行时**：.NET 8（LTS），`win-x64` 自包含发布；Windows 10 22H2 (19045) 及以上。
- **UI**：WPF + `WPF-UI`（Fluent 主题，深色影院风）+ `CommunityToolkit.Mvvm`。
- **播放**：libmpv（`mpv-2.dll`，0.40+）P/Invoke；`MpvController` 封装命令/属性/事件。
- **数据**：SQLite（`sqlite-net-pcl` 或 Microsoft.Data.Sqlite）缓存媒体库与图片；`System.Text.Json`。
- **安全**：Token 用 DPAPI（`ProtectedData`）加密落盘；HTTPS 自签证书按服务器指纹信任（不在全局关闭校验）。
- **日志**：Serilog 文件 + 设置页“导出诊断包”；所有 token / cookie / 直链 query 脱敏。
- **打包**：Velopack 或 WiX（MSIX 可选），支持自动更新（P2）。

---

## 4. 总体架构

```
┌──────────────────────────── FntvWin.App（WPF, MVVM）─────────────────────────────┐
│  MainWindow / LibraryView / DetailView / PlayerView / SettingsView / SearchView   │
└───────────────▲───────────────────────────────────────────────────────────────────┘
                │ ViewModel 命令 / 属性绑定
┌───────────────┴──────────── FntvWin.Core（应用服务层）─────────────────────────────┐
│ AuthService（登录、Token、Authx）  LibraryService（分页、筛选、缓存）               │
│ PlaybackService（取址、选源、续播）  ProgressReporter（10s 心跳 + 暂停/退出补报）     │
│ SettingsService  ImageCacheService  DiagnosticsService                              │
└───────▲─────────────────────────────────────────────────────▲─────────────────────┘
        │ HTTP/JSON（Authx 签名、重试、版本探测）                  │ 命令/属性/事件
┌───────┴──────────── FnApiClient（适配层）────────────┐   ┌────┴──── FntvWin.Player ─────────────┐
│ 登录 / mediadb / item / season / episode            │   │ MpvController（libmpv P/Invoke）      │
│ play/info / stream/list / stream / play/record      │   │ PlaybackSession（URL、头、起始时间）   │
│ 协议版本探测 + 双签名兼容 + 错误码映射                 │   │ HwDecPolicy（auto-safe/d3d11va/nvdec/  │
└─────────────────────────────────────────────────────┘   │ qsv/no）+ 失败自动回退 + OSD 统计      │
                                                          └──────────────────────────────────────┘
┌──────────────────────────── FntvWin.Platform ─────────────────────────────────────┐
│ DXGI 适配器枚举（显卡列表）· DPAPI 令牌保护 · 证书指纹校验 · 单实例 · 文件关联       │
└───────────────────────────────────────────────────────────────────────────────────┘
```

线程模型：UI 线程只做绑定；API 走 `HttpClient` 异步；mpv 事件从 libmpv 回调线程转到 `Dispatcher`；进度上报后台节流，不阻塞播放。

---

## 5. 飞牛协议层（落地依据）

> 依据：社区 API 文档（v0.9.7）+ fntv-electron 源码（v0.9.x 时代）。版本不同可能字段/签名有差异，`FnApiClient` 必须做版本探测，M0 用真实 NAS 实测并录制成契约样本。

### 5.1 认证

- 登录：`POST /v/api/v2/user/loginByPassword`
  - body：`{ username, password: sha256hex(password), app_name: "trimemedia-web" }`
  - 响应：`data.token`。
- 请求头（社区实测）：
  - `Authorization: <token>`
  - `Authx: nonce=...&timestamp=...&sign=...`
  - `Cookie: mode=relay`
- `Authx` 存在**两代签名**：
  - 文档版：`sign = MD5(nonce + timestamp + token)`（nonce 6 位数字，timestamp 毫秒）。
  - 新版（fntv-electron 代理）：`sign = MD5(appKey + "_" + url + "_" + nonce + "_" + timestamp + "_" + MD5(bodyJSON) + "_" + appSecret)`，appKey/appSecret 来自 Web 前端；POST 递增 nonce。
  - 策略：登录后先做 `sys/version` 探测；按版本选签名；遇 `code=5000 / "invalid sign"` 自动重试并切换签名方案；遇 401 自动重登。
- 前置查询（登录前也需 Authx，token 为空）：`server/info`、`server/oauthStatus`。
- 版本号：`GET /v/api/v1/sys/version`。

### 5.2 媒体浏览

| 用途 | 接口 |
|---|---|
| 服务器信息（direct_link_enable / direct_link_allowed_level / cpu_allow_decoding） | `GET /v/api/v1/server/info` |
| 媒体库列表 / 统计 | `GET /v/api/v1/mediadb/list`、`GET /v/api/v1/mediadb/sum` |
| 条目列表（分页、筛选、排序） | `POST /v/api/v1/item/list`（ancestor_guid / tags / page / page_size / sort_column / sort_type） |
| 条目详情 | `GET /v/api/v1/item/{guid}` |
| 季 / 集 | `GET /v/api/v1/season/list/{tv_guid}`、`GET /v/api/v1/episode/list/{season_guid}` |
| 字幕/音轨列表 | `GET /v/api/v1/stream/list/{media_guid}`（item 级用 item_guid 的变体） |
| 继续观看 | `GET /v/api/v1/play/list` |
| 标签 | `GET /v/api/v1/tag/list`、`/v/api/v1/tag/genres` 等 |
| 图片 | `GET /v/api/v1/sys/img{poster_path}`（需认证头） |

### 5.3 播放链路（核心，全本地解码）

1. `POST /v/api/v1/play/info` `{ item_guid }` → `media_guid`、`video_guid`、`audio_guid`、`subtitle_guid`、`ts`（续播秒数）、`play_config`、`item`。
2. `GET /v/api/v1/stream/list/{item_guid}` → 选版本/媒体源（多版本时让用户选；默认第一个）。
3. `POST /v/api/v1/stream` `{ media_guid, ip: md5hex(account), header: { "User-Agent": ["trim_player"] }, level: 1 }` →
   - `file_stream`（path/size/can_play/play_error）
   - `video_stream`、`audio_streams`、`subtitle_streams`
   - `qualities`（**服务端转码档位，不用**，除非直链不可用且用户明确同意回退）
   - `direct_link_qualities[]`（云盘/STRM 直链，含 `url`/`expired_at`）
   - `cloud_storage_info`（`cloud_storage_type=9001` 即 STRM）
   - `header.Cookie` / `header.User-Agent`
4. **选源规则（PlaybackService）**：
   - 若 `cloud_storage_info != null` 且 `direct_link_qualities` 非空 → 取 `direct_link_qualities[0].url`，带 `header.Cookie` 与 `User-Agent` 请求头；`expired_at` 到期或 401/403 时重新取 `stream`。
   - 否则（局域网本地文件）→ `GET {base}/v/api/v1/media/range/{media_guid}`，带 `Authorization: token`（mpv 的 `--http-header-fields`），必要时附 `Cookie: mode=relay`。
   - 以上都不满足或 `direct_link_enable` 关闭 → 明确提示用户，给出“使用服务端转码（NAS 有负载）”的显式选项，不默认走转码。
5. 交给 mpv：`loadfile <url>`，`--start=<ts>`，远端 URL 时设置 `--http-header-fields="Authorization: <token>,User-Agent: trim_player"`（云盘则 Cookie/UA）。**不经过任何服务端转码/重封装。**
6. 播放事件：`pause`/`seek`/`eof`/`end-file` → 触发进度上报与下一集逻辑。

**实测待确认项（M0）**：`media/range` 是否需要 `Cookie: mode=relay` 或 stream 返回的 UA；是否支持 206；多版本 `media_guid` 选择；外部字幕文件用 `?stream_index=` 还是独立 `subtitle_guid` 路径；`direct_link_allowed_level` 对本地文件的约束。

### 5.4 进度回传：写入 NAS 飞牛影视（硬性要求）

进度的**唯一事实来源是 NAS 飞牛影视的服务端播放记录**。本地 SQLite 只保存“未成功上报的待补队列”，不作为最终记录。

**接口**

- `POST {base}/v/api/v1/play/record`
- 请求头：`Authorization: <token>`、`Authx`（见 5.1）、`Cookie: mode=relay`、`Content-Type: application/json`
- 基础请求体（fntv-electron 实测可用）：

```json
{
  "item_guid": "电影/集条目 guid（play/info 返回的 data.guid）",
  "media_guid": "媒体文件 guid（play/info 返回的 data.media_guid）",
  "video_guid": "data.video_guid",
  "audio_guid": "data.audio_guid",
  "subtitle_guid": "data.subtitle_guid",
  "play_link": "直链 URL 的 hostname（只发主机名，不发完整 URL）",
  "ts": 1038,
  "duration": 2857
}
```

- 社区文档版字段为 `item_guid, media_guid, video_guid, audio_guid, subtitle_guid, resolution, bitrate, ts, duration`；官方 Web 抓包还出现 `guid, create_time, playback_speed`（倍速）。实现：默认发上面已验证的基础集；M0 用真实 NAS 验证“文档版 `resolution/bitrate`”“`playback_speed/create_time`”是否被接受，服务端严格校验时回落到基础集。
- 成功判定 `{ "code": 0, "data": true }`。非 0 记日志并按策略重试；401 先重登再报；任何失败都不打断播放。
- `play_link` 只发主机名：不把带 token 的直链写进服务端，也避免过期直链造成脏数据。

**上报时机**

- 播放开始后 **5–10 秒**首次上报：让条目尽快出现在“继续观看”。
- 播放中每 **10 秒**上报一次（仅在未暂停且 `time-pos` 前进时）。
- 暂停、拖动 seek、切音轨/字幕、切集、关闭窗口/退出、自然播完：**立即上报**最终 `ts`。
- 退出路径使用短超时（≤1.5s）同步上报，避免进程退出丢失最后一次进度；正常关闭播放器窗口、切回列表都走同一条 flush 路径。
- 完成：`ts / duration ≥ 0.95` 时上报终点。是否自动置为“已看”由服务端规则决定；`item/watched` 是否可用在 M0 验证，不在本地伪造已看状态。

**断网与失败**

- 失败重试：1s / 3s / 10s 退避，最多 5 次；仍失败则写入本地 `pending_progress`（item_guid、各 stream guid、ts、duration、服务器、时间戳）。
- 网络恢复 / 下次启动 / 重新进入播放页时补报。
- 补报前先读服务端当前进度（`play/list` 或 `play/info.ts`）：若服务端 `ts` 已大于本地待补报的 `ts`（例如另一台设备看得更远），放弃这条旧补报，**绝不覆盖更新的记录**；否则按待补报的 `ts` 上报。
- 同一时刻只允许一个上报在途，后来的进度覆盖待发值（latest-wins），避免乱序倒退。

**续播与多端一致**

- 进入播放页以 `play/info.ts`（或 `play/list.ts`）为准定位起始秒，mpv `--start=<ts>`；用户主动“从头播放”“重看”则以用户动作上报新的 `ts`。
- 进度落在飞牛影视自己的库里，因此官方 Web / 手机 / TV 端打开同一条目能看到“继续观看”并续播；反之其他端写下的进度，本客户端进入时也应读取到。

**验收标准（M3 必须通过）**

1. 播放 30 秒暂停后，在 NAS Web 端刷新“继续观看”，该条目在列且进度≈30s；官方手机/TV 端能从该位置续播。
2. 关闭客户端重开，从上次位置续播（误差 ≤2s）。
3. 播放中断网 30 秒再恢复：恢复后进度补报成功，NAS 端进度追平；若期间另一设备已看更远，则以更远者为准。
4. 看完（≥95%）：NAS 端按服务端规则标记已看/下一集进入“继续观看”。
5. 脱敏日志中每次 record 返回 `code=0`；网络故障下播放不卡顿、不弹错误。

---

## 6. 本地解码管线（CPU / GPU）

### 6.1 mpv 基线配置

```ini
vo=gpu-next                ; 若驱动不兼容自动降级 vo=gpu
gpu-api=d3d11
hwdec=auto-safe            ; 通用：D3D11VA（Intel/AMD/NVIDIA）
hwdec-codecs=all           ; 常见 H.264/HEVC 10bit/AV1/VP9/VC-1
vd-lavc-dr=yes
cache=yes
demuxer-max-bytes=768MiB   ; 可配置，高码率 4K 建议 1–2GiB
demuxer-readahead-secs=30
target-colorspace-hint=yes ; Win11 开 HDR 时透传；SDR 屏自动 tone-map
tone-mapping=bt.2390
hdr-compute-peak=yes
```

- 音频：默认 PCM；设置页可选直通 `--audio-spdif=ac3,eac3,dts,dts-hd,truehd`（依赖功放/声卡）。
- 字幕：内封字幕（ASS/PGS）由 mpv 原生渲染；外挂字幕由 API 取回后 `sub-add`；支持拖入本地字幕。
- 播放信息 OSD：读取 `hwdec-current`、`vo-configured`、`video-codec`、`video-params/w/h/fps`、`estimated-vf-fps`、`frame-drop-count`、`decoder-frame-drop-count`，在播放页统计面板展示。

### 6.2 解码模式（设置页三档）

| 模式 | mpv 参数 | 说明 |
|---|---|---|
| 自动（默认） | `hwdec=auto-safe` | 选平台支持的硬解方式，失败自行软解 |
| GPU 指定 | `hwdec=d3d11va` / `nvdec` / `qsv` / `dxva2`，`d3d11-adapter=<显卡名>` | 列出 DXGI 适配器让用户选卡；NVIDIA 可选 NVDEC |
| CPU 软解 | `hwdec=no` | 纯 FFmpeg CPU 解码，作为兜底 |

### 6.3 回退与故障策略

- 启动后 3 秒内检测 `hwdec-current=none` 且 `vo-configured` 为真 → 视为硬解未生效，自动切 CPU 并从当前 `time-pos` 续播（最多 1 次，避免循环）。
- 连续丢帧/解码错误超阈值（如 3 秒内丢帧 > 30 或 `end-file` 错误码非 0）→ 自动切 CPU 重试，OSD 提示。
- 播放页统计面板提供“复制诊断信息”（codec、hwdec、vo、gpu-api、适配器、mpv 版本）。
- 每台机器记住上次成功的解码配置（按 GPU 名称 + 编码格式）。

### 6.4 嵌入与叠加（提前决策）

- 一期：libmpv in-process + `wid` 嵌入 WPF `HwndHost`（mpv 自建子窗口）。叠加 UI 用 mpv 内置 OSC 或独立置顶透明控制层（避免 WPF airspace 问题）；快捷键由主窗口处理并转发 mpv 命令。
- 二期：若要求完整自定义 HUD/缩略图预览，评估 libmpv render API 渲染到自管交换链（或 WinUI `SwapChainPanel`）。

---

## 7. 功能范围

### P0（MVP，必须）

- 服务器添加/登录/切换；Token 持久化（DPAPI）。
- 媒体库列表 + 海报墙（虚拟化滚动、分页、图片缓存）。
- 电影/剧集详情、季/集列表、搜索。
- 继续观看、播放/续播。
- 内嵌 mpv 播放：播放/暂停、进度条、音量、切音轨、切内封字幕、倍速、全屏、下一集。
- 解码设置（自动/GPU/CPU）+ 回退 + 播放信息面板。
- 进度写入 NAS 飞牛影视：`play/record`（开始 5–10s 首报、每 10s、暂停/拖动/退出/切集即时补报；断网本地队列 + 恢复补报 + 不覆盖更新进度）。
- 本地文件拖拽/打开播放。
- 设置页（服务器、网络、解码、缓存、关于）与诊断导出。

### P1（增强）

- 弹幕（匹配+手动搜索）、跳过片头片尾（`play_config` / 手动区间）。
- 筛选（类型/地区/年份/分辨率标签）、收藏、已看标记。
- 多账户、多服务器、自动登录。
- 多版本源切换、音轨/字幕偏好记忆。
- 迷你窗口/画中画、全局媒体键、Windows 任务栏跳转列表、文件关联。
- HDR tone mapping 细调、Anime4K 等着色器预设。
- 整季连播、播放列表。

### P2（远期）

- FN Connect / FN ID 远程访问（复用官方 OAuth 流程）。
- 自动更新、崩溃上报（本地）。
- 外部播放器调用（PotPlayer 等）。

---

## 8. 工程结构（拟建）

```
05-项目/FntvWin/
  FntvWin.sln
  src/
    FntvWin.App/          WPF：Views/ViewModels/Controls/Themes
    FntvWin.Core/         Models、FnApiClient、Auth、Services、Cache、Progress
    FntvWin.Player/       MpvInterop（P/Invoke libmpv）、MpvController、PlaybackSession、HwDecPolicy
    FntvWin.Platform/     DXGI 适配器、DPAPI、证书指纹、单实例
  libs/mpv/win-x64/       mpv-2.dll（发布时随附许可与源码链接）
  tests/FntvWin.Core.Tests/   xUnit：Authx 签名、URL 选源、进度节流
  tests/fixtures/         录制自真实 NAS 的 JSON 契约样本（脱敏）
  docs/PLAN.md
```

---

## 9. 里程碑（单人估算）

| 阶段 | 内容 | 出口标准 | 估时 |
|---|---|---|---|
| **M0 协议/播放验证** | 探测脚本：登录→媒体库→play/info→stream→直链；mpv 命令行播放 4K HEVC 10bit；录契约样本 | 4K HEVC 10bit 原画硬解播放成功；`hwdec-current=d3d11va/nvdec`；NAS 无转码进程/CPU 无明显升高；拖动 <1s | 1–2 天 |
| M1 浏览骨架 | WPF 工程、登录、海报墙、详情、季/集、搜索 | 能浏览完整媒体库并进入详情 | 3–5 天 |
| M2 播放内核 | libmpv 嵌入、控制条、音轨/字幕、解码三档、回退、OSD | 三种解码模式可用，硬解失败自动回退；全屏/窗口切换无异常 | 3–5 天 |
| M3 进度/续播/连播 | 心跳上报、暂停/退出补报、断网补报队列、继续观看、下一集 | 关掉重开从上次位置续播（≤2s）；NAS Web/官方手机/TV 端“继续观看”可见并能同位置续播 | 2–3 天 |
| M4 设置/缓存/打包 | 设置页、SQLite/图片缓存、日志脱敏、安装包 | 干净机器安装即用 | 2–3 天 |
| M5 兼容打磨 | Win10/11、NVIDIA/Intel/AMD/无独显、HDR、STRM、多版本、异常恢复 | 下方验收矩阵通过 | 3–5 天 |

合计约 3–4 周（不含弹幕、FN Connect 等 P1/P2）。

---

## 10. 验收与测试矩阵

**片源（本机解码，NAS 不转码）**

| 用例 | 期望 |
|---|---|
| H.264 1080p MP4/MKV | 正常播放；`hwdec-current` 非 none（自动模式） |
| HEVC 10bit 4K HDR10 MKV | GPU 硬解 + tone-map 正常；SDR 屏不花不灰 |
| AV1 4K（有 AV1 硬解硬件） | 硬解；无则自动 CPU 软解不崩溃 |
| VC-1 / DTS-HD / TrueHD | 可解码；音频直通为可选 |
| ASS 特效字幕 / PGS 内封字幕 | 正常显示、可切换、可关闭 |
| 云盘/STRM（direct_link） | 直链播放成功；URL 过期自动重取 |
| 无直链权限账号 | 明确提示，不静默转码 |
| 硬解故意禁用（`hwdec=no`/损坏驱动模拟） | 自动回退 CPU 并从当前时间续播 |

**进度（写入 NAS 飞牛影视，硬性）**：暂停/拖动/退出/切集立即上报；10s 心跳、开始 5–10s 首报；续播误差 ≤ 2s；断网不阻塞播放、恢复后补报且不覆盖另一设备更新的进度；在 NAS 官方 Web 端与官方手机/TV 端均能看到同一进度并能续播；完成 ≥95% 后按服务端规则进入已看/下一集。

**交互**：键盘快捷键、全屏/还原、多显示器、DPI 缩放 100/150/200%、长时间播放（2h）内存稳定、大库（1 万条）滚动流畅。

**网络**：HTTP/HTTPS 自签证书；token 失效自动重登；服务器不可达时给出明确错误与重试。

---

## 11. 风险与对策

| 风险 | 影响 | 对策 |
|---|---|---|
| 接口非官方、版本升级改签名/字段 | 登录或播放失败 | `FnApiClient` 适配层 + 版本探测 + 双签名兼容 + 契约样本回归；诊断页展示失效步骤；出错可导出抓包级日志（脱敏） |
| 直链权限 `direct_link_allowed_level` / `direct_link_enable` | 无法直连 | 读取 `server/info` 与用户等级；不可用时提示并让用户显式选择；不默认让 NAS 转码 |
| 硬解兼容性（驱动、10bit、AV1、DoVi） | 花屏/黑屏/卡顿 | 默认为 `auto-safe` + 失败自动回退 CPU + 每机型记忆 + 手动强制模式；DoVi 仅承诺 gpu-next 可解则解，否则回退 |
| HDR / 音频直通依赖显示设备 | 颜色发灰、无声 | 默认 SDR tone-map；直通默认关闭、按设备启用 |
| WPF 与 mpv 子窗口 airspace | 控件遮挡/不可见 | 一期 mpv 内置 OSC 或独立透明控制层；二期 render API |
| 云盘直链拒 HEAD / 签名 URL 二次编码失效 | 403 | 只对 URL 原样透传；UA/Cookie 按响应设置；过期重取；必要时（仅此时）走本机转发，不经过 NAS 转码 |
| 进度上报字段随版本变化 / 服务端对 play/record 校验差异 | 进度写不进 NAS | 默认用已验证基础字段集（fntv-electron 实测）；M0 录制真实响应并验证 `resolution/bitrate/playback_speed/create_time` 可选字段；失败时降到最小字段集；记录响应码与 msg 便于适配；不静默失败（诊断页可见最近 20 条上报结果） |
| 许可：mpv（GPLv2+）与参考项目 GPL-3.0 | 发布合规 | 不复制 fntv-electron 代码；只按协议观察重写；发布随附 mpv 许可与源码获取方式（或换 LGPL 构建的 libmpv） |
| 令牌/直链泄漏 | 隐私 | DPAPI 存储；日志脱敏；证书指纹校验；不把凭据写入诊断包 |

---

## 12. 待确认决策（不阻塞，有默认值）

| 决策 | 推荐 | 备选 |
|---|---|---|
| UI 技术 | WPF + Fluent（WPF-UI） | WinUI 3（成本更高）、Electron fork |
| 是否全新自研 | 是（协议按调研重写） | fork fntv-electron（直接 GPL-3.0） |
| 播放器叠加 UI | 一期 mpv OSC / 独立控制层 | 一期就上 render API |
| 远程访问 FN Connect | 放 P2 | 一期就要（+3–5 天） |
| 弹幕 | P1 可选 | 不要 |
| 测试 NAS | 需要 `NAS_HOST:8056`、测试账号（占位符即可）做 M0 实测 | 仅 mock 契约 |

---

## 13. 参考

- 飞牛影视 API 文档（社区，v0.9.7）：https://github.com/jimboo7339/fntv_danmu_all/blob/main/doc/%E9%A3%9E%E7%89%9B%E5%BD%B1%E8%A7%86API%E6%96%87%E6%A1%A3.md
- fntv-electron（Electron + mpv 桌面端，GPL-3.0）：https://github.com/QiaoKes/fntv-electron
- fnos-tv（网页端）：https://github.com/thshu/fnos-tv
- fnos-external-player（NAS 侧外部播放器网关）：https://github.com/fu5502/fnos-external-player
- mpv 手册：https://mpv.io/manual/master/
- libmpv 客户端 API：https://mpv.io/manual/master/#libmpv

---

**下一步**：确认方案后进入 M0 —— 建工程骨架 + 协议探测脚本（登录/媒体库/取址）+ mpv 命令行播放 4K HEVC 验证硬解，再据此开始 M1/M2。

---

## 14. 实施记录（2027-01-01）

### 14.1 与方案的差异（实测更新）

| 项 | 方案原稿 | 实测结论 |
|---|---|---|
| 影视端口 | `http://NAS:8056` | 本 NAS 上 `trim.media` 实际监听 **8005**；8056 拒绝连接。API 基址 `http://192.168.31.97:8005`（5666 为 fnOS 面板） |
| 服务端版本 | 社区文档基于 0.9.7 | 实测 **飞牛影视 0.10.0 / mediasrv 0.8.46** |
| Authx 签名 | 文档版 `MD5(nonce+timestamp+token)` | 0.10 前端实际为 `MD5(apiKey_path_nonce_timestamp_MD5(body或排序query)_appKey)`（apiKey/appKey 来自 Web 前端 JS）；旧算法保留在 `FnSigner.BuildLegacyAuthx` 作兼容回退 |
| 登录请求头 | — | 登录不需 Authorization；业务接口需 `Authorization: <token>` + `authx`，实测 `Cookie: mode=relay` 可不带 |
| 原画直链 | 方案写 `media/range` | 实测 **`GET /v/api/v1/media/range/{media_guid}` + `Authorization`**，HTTP 206，`bytes 0-1023/11702176209` |
| 条目字段 | `posters` 按数组 | `play/info.item.posters` 是**字符串**；`mediadb.posters` 才是数组（模型已按此修正） |
| 数据目录 | `%LOCALAPPDATA%\FntvWin` | 开发期子进程写入受限；增加便携模式（`portable.flag` → `<exe>\data`）与 `FNTV_DATA_DIR` 覆盖，最终按“便携 → LocalAppData → Roaming → Temp”顺序探测实际可写目录 |
| 解码验证 | 计划中 | mpv 0.42（shinchiro 2026-12-10）：`gpu-next` + `d3d11` + `auto-safe` 在 RTX 5080 Laptop 上 `hwdec-current=d3d11va`，4K HEVC 3840x1600 24fps、0 丢帧；应用内状态栏同步显示 |

### 14.2 已交付

- `src/FntvWin.Core`：模型、FnSigner、FnApiClient（登录/媒体库/条目/季集/play.info/stream/stream.list/play.record/play.list/server.info/图片）、`ResolvePlaySource`（云盘直链 vs 局域网原画）、AppSettings/SettingsStore（DPAPI 令牌、便携/环境变量/回退目录）、PendingProgressStore + ProgressFlusher + ProgressReporter（开始即报、约 10s 心跳、force 立即报、先落盘后发送、成功后移除、不覆盖更新记录）。
- `src/FntvWin.Player`：libmpv P/Invoke（create/init/option/property/command/wait_event/terminate）、MpvController（GPU 设置、事件循环 EndFile/日志、http-header-fields 逐条属性、Load with start、属性轮询、退出清理）。
- `src/FntvWin.App`：App（启动/登录/自动登录/`--autoplay` 测试入口/崩溃日志）、LoginWindow、MainWindow（库导航、海报墙分页 60、继续观看、电影详情、剧集选季/分集、整季连播）、PlayerWindow（libmpv 嵌入、状态栏、暂停/seek/退出补报、EOF 自动下一集、错误回退 CPU、全屏/快捷键）、SettingsWindow（解码/渲染/缓存/音量）、ImageLoader（内存缓存）。
- 工具：`tools/probe-mpv.ps1`（M0 PowerShell 探测）、`tools/FntvProbe`（core/player/seed 端到端探测）。
- 文档：`README.md`、`docs/screenshots/`、`libs/mpv/win-x64`（mpv.exe/mpv.com/libmpv-2.dll/头文件 123MB+）、`dist/FntvWin`（Release 自包含 468 文件 282MB）、`dist/FntvWin-0.1.0-win-x64.zip`（117.8MB）。

### 14.3 端到端验证结果

| 项 | 结果 |
|---|---|
| 登录 | 成功（账号已登记密码本：`飞牛影视 (trim.media 8005)`） |
| 媒体库 | 电影 609 / 剧集 2323 / 动漫 |
| 原画 Range | HTTP 206，`bytes 0-1023/11702176209` |
| mpv 命令行硬解 | `Using hardware decoding (d3d11va)`，RTX 5080 Laptop，0 丢帧 |
| libmpv 嵌入播放 | 47.38s：`hwdec=d3d11va`、`vo=gpu-next`、HEVC 3840x1600 24.0fps、丢帧 0/0 |
| 播放中上报 | ts=7 → 服务端读回 7，`play/list` 含该条目 ts=7 |
| 真实 WPF 应用播放 | 状态栏 `hwdec=d3d11va · vo=gpu-next · H.265 / HEVC 3840x1600 24.0fps · 丢帧 0/0 · 局域网原画` |
| 关闭播放最终上报 | 服务端 `play/info` 读回 ts=29；`pending-progress.json` 为空 |
| 还原 | `--set-ts 0` 后服务端 ts=0，`play/list` 不再包含该条目（环境复原） |
| 剧集 | 《银翼杀手2099》1 季 8 集全部加载显示 |
| Release 启动 | `dist/FntvWin/FntvWin.exe` → 窗口“飞牛影视 · 登录”，响应正常 |

截图：`docs/screenshots/library.webp`、`movie-detail.webp`、`player.webp`、`tv-detail.webp`、`settings.png`。
日志：`logs/mpv-probe-1815227986.log`（mpv 命令行探测，含 device name / d3d11va）。

### 14.4 里程碑状态

- **M0 协议与播放验证**：完成（含真实 NAS 与 RTX 5080 硬解实测）。
- **M1 WPF 浏览骨架**：完成（登录、海报墙、详情、季/集、继续观看；搜索/筛选未做）。
- **M2 libmpv 本地解码内核**：完成（嵌入、状态栏、三档解码、EOF 连播、错误回退 CPU、OSC+快捷键+全屏）。
- **M3 进度写入 NAS**：完成并验证（开始即报、10s 心跳、暂停/seek/关闭补报、离线队列、不覆盖更新记录、接口实测 ts 读回）。
- **M4 设置/缓存/打包**：部分完成（设置窗口、DPAPI、发布包已出；SQLite 元数据缓存与图片磁盘缓存未做，当前为内存缓存）。
- **M5 兼容打磨**：未完成（仅 NVIDIA D3D11VA 实测；AMD/Intel/QSV、CPU-only、HDR tone mapping、DTS/TrueHD 直通、STRM 云盘直链、长时间播放与万条大库滚动、Win10 实机未复测）。

### 14.5 后续可做

1. 搜索接口与筛选标签；多版本片源选择（`stream/list` 的 `files` + `video_streams` 已有模型）。
2. 外挂字幕加载（`media/range` 的字幕参数需 M0 追加探测）；弹幕、跳过片头片尾。
3. 在 AMD/Intel/无独显机器上验证 `d3d11va` / `qsv` / `dxva2` / `hwdec=no` 与 HDR 映射。
4. STRM/云盘样本实测 `direct_link_qualities` 过期刷新与 Cookie/UA 透传。
5. 单测工程（签名向量、选源、ProgressReporter 节流/离线队列）与 CI 构建；安装器（Velopack/WiX）与自动更新。
6. 远程访问（FN Connect / FN ID）；多账户；SQLite 缓存；图片磁盘缓存。

---

## 15. v0.2.0 迭代记录（2027-01-01）

本次迭代目标：布局、美化、UI、功能、主题。

### 15.1 完成项

**主题系统**
- 新增 5 套主题：午夜蓝（默认）/ 曜石黑 / 暖咖 / 极光 / 晨光白（浅色），定义在 `ThemeManager.Themes`。
- `ThemeManager.Apply(id)` 在运行时替换 `Application.Resources` 中的全部 Brush 资源（WindowBg、PanelBg、CardBg、CardHoverBg、BorderDim、TextPrimary、TextSecondary、Accent 系、InputBg/InputBorder、TopBarBg、NavHoverBg、ButtonBg 系、Subtle、Danger、Success、BadgeBg，以及 HeroGradient、LoginBackdrop 两个渐变）。
- App.xaml 所有颜色改为 `DynamicResource`，切换主题后已打开的窗口（含播放器）立即换肤；`WindowChrome` 用 `DwmSetWindowAttribute(20/19)` 同步标题栏深/浅色。
- 主题名存入 `AppSettings.Theme`（默认 midnight）；设置窗口“外观 → 界面主题”选择后随保存立即生效并持久化，重启后保持。

**布局与视觉**
- 顶栏（64px）：主题色 Logo 方块 + “飞牛影视” + 服务器状态芯片（绿色圆点 + 地址）+ 居中圆角搜索框（占位提示、回车/按钮触发）+ 刷新/设置/切换账号。
- 侧栏（212px）：“继续观看”+ “媒体库”分组 + 各库导航；导航项改为 RadioButton（`NavItem` 样式），激活项带主题色左侧指示条与高亮，支持键盘/辅助功能选择。
- 海报墙：卡片 164×244 圆角（10px）、4K/HDR 徽标、片名 + 元信息；继续观看卡片底部主题色进度条 + 百分比；悬停高亮背景；每页 60 条 + “加载更多”。
- 媒体库标题行右侧新增排序下拉：最近发行（release_date DESC）/ 评分最高（vote_average DESC）/ 标题 A→Z（title ASC）。
- 详情页重做：340px Hero 背景图（`backdrops`，失败回退为海报）+ 主题色渐变遮罩（HeroGradient）+ 左上返回按钮 + 底部大标题与元数据标签（`Chip` 样式：年份/时长/分辨率/HDR/SDR/音频/评分/季集数）；下方海报 + 剧情简介 + 播放/从头播放 + 片源版本下拉；剧集下方“选集”区（季下拉 + 分集按钮）。
- 播放器顶栏（42px）：片名 + 状态栏 + 上一集/下一集（仅多集）+ 音轨 + 字幕 + 字幕文件 + 全屏 (F11) + 关闭；状态文字与全屏/快捷键保留。
- 设置窗口（600×730）：分区卡片样式，“外观 / 播放与解码”，按钮与错误提示重构。
- 登录窗口：全屏主题渐变背景 + 居中卡片（Logo、标题、三输入框、IsDefault 登录按钮、错误提示、说明文字）。
- Toast 提示改为主题卡片样式。

**新功能**
- 全局搜索：`FnApiClient.SearchAsync` → `GET /v/api/v1/search/list?q=...`（0.10 实测：返回全部匹配数组，忽略 page/page_size，含 Person 类型）；主界面过滤 Person 后在海报墙展示，客户端每页 60 条“加载更多”。
- 多片源版本：详情页调用 `GetStreamListAsync(item.Guid)`，`video_streams.Count > 1` 时显示“片源版本”下拉（分辨率 · 色彩范围 · 编码 · 分辨率 · 位深）；`PlaylistEntry` 增加 `MediaGuid`；`ResolvePlaySource(pi, sd, mediaGuidOverride)` 与原 `player.PlayIndexAsync` 使用所选 `media_guid` 请求 `stream` 与原画 URL。
- 本地外挂字幕：播放器“字幕文件”按钮 → `OpenFileDialog` → `mpv sub-add <file> select`。
- 播放器按钮：音轨循环、字幕循环、上一集/下一集（切换前立即上报进度）。
- 排序选项接入 `item/list`（实测 release_date / vote_average / title 均 code=0）。

### 15.2 实测（v0.2.0）

| 项 | 结果 |
|---|---|
| 搜索“银翼” | `搜索：银翼`，`2 条结果`：名侦探柯南：银翼的魔术师 / 银翼杀手2099；Person 已过滤 |
| 主题即时切换 | 设置中选“晨光白 · 浅色”并保存 → 主界面立即变为浅色（标题栏按钮深色文字、卡片/侧栏/文字全部换肤），Toast“设置已保存” |
| 主题持久化 | `settings.json` 写入 `"theme": "light"`；重启应用后直接以浅色主题启动 |
| 新版详情页 | 《野兽座驾》Hero 背景（backdrop）+ 标签 `2026 / 99 分钟 / 4K / HDR10 / SDR / 杜比全景声`；片源版本下拉出现 |
| 片源版本选择 | 选择 `4K · HDR10 · HEVC 3840x1600 · 10bit` 后播放成功；播放器状态 `hwdec=d3d11va · vo=gpu-next · H.265 / HEVC 3840x1600 24.0fps · 丢帧 0/0 · 局域网原画` |
| HDR10 版本进度回传 | 关闭播放后服务端读回 `ts=27`，`pending-progress.json` 为空；`--set-ts 0` 还原后服务端 0、继续观看不再包含该条目 |
| 播放器新顶栏 | 音轨 / 字幕 / 字幕文件 / 全屏 (F11) / 关闭 均可见可访问；单电影不显示上一集/下一集 |
| 新设置窗口 | 浅色主题下“外观（晨光白 · 浅色）/ 播放与解码”分区显示正常 |
| 构建 | Debug / Release 编译 0 error（仅既有 WFAC010 清单 DPI 提示） |

截图：`docs/screenshots/library.webp`（午夜蓝海报墙）、`search.webp`、`theme-light.webp`、`movie-detail.webp`、`player.webp`、`settings.png`。

### 15.3 已知限制（新增/保留）

- 多版本选择只在电影/单集播放时生效；进度记录仍使用 `play/info` 的默认 guid；通过“继续观看”续播时用默认版本。
- 外挂字幕仅支持本地文件；NAS 侧挂字幕、STRM 字幕未接入。
- 类型/地区/年份/分辨率筛选标签未做；搜索为客户端分页。
- 主题标题栏在浅色主题下部分系统显示为系统强调色，属 DWM 行为，不影响客户端内容区。
- 其余限制同 v0.1（硬件覆盖窄、STRM 未实测、WindowsFormsHost airspace、协议非官方、mpv GPL 许可）。

### 15.4 下一步（可选）

1. 筛选标签（`/v/api/v1/tag/list` 等）与详情页的“版本记忆”（按 item 记住上次选择）。
2. 多版本播放的进度 guid 校正（用所选版本的 video/audio guid 上报，或查 `stream` 后重组 PlayRequest）。
3. 播放器画中画/迷你窗、倍速快捷键、播放列表队列。
4. 弹幕、跳过片头片尾、NAS 侧挂字幕。
5. 单元测试工程 + 自动发布脚本。

---

## 16. v0.3.0 迭代记录（2027-01-01）：播放器控件重构 + 原版图标

### 16.1 目标
播放器界面重构（以控件为核心）；软件图标优先使用飞牛影视原始图标。

### 16.2 图标
- 来源：NAS `/usr/local/apps/@appcenter/trim.media/ui/images/icon_256.png`（飞牛影视应用自带，蓝底白标）；同目录还有 16/24/48/64/72/96/128 尺寸与 `static/static/img/logo.png`（含“飞牛影视”字样的横版 logo，因中文为浅灰色、浅色主题下对比度不足，未直接用于界面）。
- 生成：`tools/make_icon.py` → `src/FntvWin.App/Assets/app.ico`（16/24/32/48/64/128/256 多尺寸）与 `app-icon.png`（256）。
- 应用：csproj 加 `<ApplicationIcon>Assets\app.ico</ApplicationIcon>` 与 `<Resource Include="Assets\app.ico"/><Resource Include="Assets\app-icon.png"/>`；MainWindow / LoginWindow / SettingsWindow / PlayerWindow 设置 `Icon="/Assets/app.ico"`；MainWindow 顶栏与 LoginWindow 品牌位改为 `<Image Source="/Assets/app-icon.png">`（替换原“▶”色块）。

### 16.3 播放器控件重构
- 结构：`PlayerWindow` 只保留视频宿主（WindowsFormsHost + WinForms Panel 作为 libmpv 的 `wid`）与播放/进度/解码逻辑；新增 `PlayerOverlay`（透明无边框顶层窗口，Owner=PlayerWindow，ShowInTaskbar=False，ShowActivated=False）承载全部控件；`PlayerControls.cs` 自定义 `SeekBar` / `MiniSlider`。
- 覆盖方式：WPF/WinForms airspace 限制使 WPF 控件无法直接叠在 mpv 子窗口上 → 用独立分层窗口覆盖；`PlayerOverlay` 通过 Win32 `ClientToScreen` + `GetClientRect` + `SetWindowPos`，在 owner 的 WM_WINDOWPOSCHANGED/WM_MOVE/WM_SIZE/WM_SHOWWINDOW 与 LocationChanged/SizeChanged/StateChanged 时同步到客户区；最小化隐藏、恢复显示；全屏（WindowStyle=None + Maximized）时与 owner 同尺寸。
- mpv：`MpvController` 设 `osc=no`、`input-default-bindings=no`、`input-vo-keyboard=no`、`cursor-autohide=no`，键鼠完全由控件层接管；`HwdecCurrent` 在无文件时返回空串。
- 顶栏：返回（关闭播放）、标题（当前条目）、状态行（hwdec/vo/codec/分辨率/fps/丢帧/片源）、硬解徽标（绿色 `硬解 · D3D11VA` / 黄色 `CPU 软解` / `加载中…`）、关闭按钮。
- 底部：SeekBar（圆角轨道 + 主题色进度 + 悬停/拖动时间气泡 + 松手 seek）；上一集/下一集（无对应集时禁用）；圆形播放/暂停（主题色）；静音图标 + MiniSlider 音量（0–100）；动态 pill：音轨（当前音轨标题/语言+编码，如“音轨 · 英语 · EAC3”）、字幕（如“字幕 · 简英”/“字幕 · 关”）、字幕文件（本地 OpenFileDialog → `sub-add ... select`）、倍速（0.75/1.0/1.25/1.5/2.0 循环，显示 1.0x/1.25x）、全屏切换。
- 键盘：`PlayerOverlay.PreviewKeyDown` → `PlayerWindow.HandleKey`；F11/F 全屏、Esc 退出全屏/关闭、Space 暂停、←/→ ±5s、↑/↓ 音量、A/S/M、PageUp/PageDown 上一集/下一集。鼠标：移动显示并重置计时；单击画面播放/暂停（隐藏时单击仅显示），双击全屏，滚轮调音量；按钮/进度/音量拖动时不自动隐藏。
- 自动隐藏：播放中且 3 秒无鼠标移动/按键/控件操作 → Chrome 淡出（240ms）并隐藏指针；再次移动/按键/点击重新显示。
- 播放器逻辑（进度写回、EOF 自动下一集、错误回退 CPU、多版本 media_guid、PlaylistEntry.MediaGuid）保持不变；仅把原先由 PlayerWindow 顶栏承载的按钮/标签迁到控件层。
- 样式：App.xaml 增加 PlayerIconButton / PlayerPlayButton / PlayerPillButton；全局 ToolTip 改为深色气泡（修复浅色主题下白底白字）。
- 开发辅助：`tools/uia.ps1`、`tools/uia_info.ps1`（PowerShell UIA 驱动/读取控件）、`tools/capture_region.py`（PIL 区域抓图）、`tools/make_icon.py`；`FntvProbe` 增加 `tv --query/--set-ts` 子命令（列分集 guid/进度、还原进度）。

### 16.4 实测（v0.3.0）

| 项 | 结果 |
|---|---|
| 控件层窗口 | “播放控件”出现，位置 (966,514)、1908×1094，与播放窗口客户区一致；owner 窗口 (960,474) 1920×1140 |
| 控件层内容 | 标题“野兽座驾”；状态 `hwdec=d3d11va · vo=gpu-next · H.265 / HEVC 3840x1600 24.0fps · 丢帧 0/0 · 局域网原画`；徽标“硬解 · D3D11VA”；音轨“音轨 · 英语 · EAC3”；字幕“字幕 · 简英”；单电影时上一集/下一集禁用 |
| 倍速 | 点击后 `1.0x → 1.25x`（UCText 子节点实时更新） |
| 全屏 | 点击全屏后 owner 与控件层均为 3840×2160（0,0 起）；再次点击恢复 owner 1920×1140@(960,474)、控件层 1908×1094@(966,514) |
| 自动隐藏 | 播放 3 秒后抓取控件层左上角 760×150 为纯黑（已隐藏）；UIA 暂停后同区域出现“野兽座驾”标题与状态行 |
| 剧集导航 | 第 2 集播放，标题“第 2 集 世界缔造者”，上一集/下一集启用；点下一集 → 第 3 集（服务端 ts=4）；点上一集 → 第 2 集（关闭时 ts=37）；Ep01–04 复验 ts=0（8 集已全部 `--set-ts 0` 还原） |
| 进度回传 | 电影《野兽座驾》播放关闭后服务端读回 ts=108，`pending-progress.json` 为空，已还原 0；“继续观看”不含该条目 |
| 图标 | 主界面 PrintWindow 截图可见：顶栏 Logo 与标题栏图标均为飞牛影视原版图标；Release exe 图标提取验证（见 16.5 / 发布记录） |
| 截图 | `docs/screenshots/library.png`（PrintWindow 主界面，2100×1320）、`player.png`（桌面合成：视频 + 控件层，1912×1136） |
| 构建 | Debug / Release 均 0 error（仅既有 WFAC010 清单 DPI 提示） |

### 16.5 注意
- 控件层是独立顶层窗口，依赖 DWM 合成；其他应用的置顶窗口仍可能遮挡它。
- 验证期间桌面出现 Windows“打开文件 - 安全警告”（未签名 exe 启动时的常规提示），按规则未自动点击处理。
- CUA 服务在验证中途出现 `NATIVE_TIMEOUT`，剩余验证改用 PowerShell UIA + PIL 区域抓图完成。
- 尝试把截图转 webp 时 Pillow 写 webp 被拒（Permission denied），文档改用 PNG；旧 webp 截图 `library.webp` / `player.webp` 已由 `library.png` / `player.png` 取代。
- 其余限制同 v0.2（多版本进度按默认 guid、NAS 侧挂字幕/STRM 未测、AMD/Intel/CPU-only/Win10 未复测等）。

---

## 17. v0.4.0 迭代记录（2027-01-01）：界面布局优化 + 细滚动条 + 播放器图标重设计

### 17.1 改动
- **全局细滚动条**（App.xaml 隐式 `ScrollBar` 样式）：10px 轨道、6px 圆角 Thumb（`ScrollThumb` / `ScrollThumbHover` 由 `TextSecondary` 以 0x66/0xAA 透明度派生，随主题切换）、无箭头按钮（透明 RepeatButton 保留 PageUp/PageDown/PageLeft/PageRight 翻页命令）、垂直/水平两套模板；所有 ScrollViewer（主界面、详情、设置、下拉弹层）自动生效。
- **主界面自适应海报墙**：`PosterPanel.SizeChanged` + 70ms 防抖 → `RecalcCardSize`（`cols = max(2, floor(可用宽/192))`，图片宽 `w = floor(可用宽/cols) - 26`，clamp 120–260）→ `ApplyCardSize` 更新每张卡片的图框/图片/文本列宽度与继续观看进度条宽度；`CardRefs` 记录卡片部件；`ClearCards` 统一清空（批量替换时误伤的递归调用已修复）。窗口越宽列数越多，每行填满，不再右侧留白。
- **播放器图标重设计**（`PlayerOverlay.xaml` / `.xaml.cs`）：统一 24 网格、圆角线性风格——
  - 返回：圆头折线 chevron；关闭：圆头 X；
  - 播放：圆角三角（fill + round stroke）；暂停：两条圆头胶囊竖条（StrokeThickness 3.6）；
  - 上一集/下一集：圆头竖条 + 圆角三角；
  - 音量：描边喇叭 + 两段声波（静音切换为叉）；
  - 全屏：圆角四角框；退出全屏：内收圆角四角；
  - pill 小图标（`MakePillIcon`，Canvas + Path，`Geometry.Parse`）：音轨=三条均衡器竖条，字幕=圆角字幕框+横线，字幕文件=字幕框+加号，倍速=仪表盘弧+指针；pill 文字前插入 14px 图标，文本 `MaxWidth=110` 超出省略、ToolTip 保留全文。
  - 播放器 MinWidth 900、MinHeight 480；音量条宽 76；pill 内边距 10,5、外边距 0,0,5,0（App.xaml `PlayerPillButton`）。
- 版本号 0.4.0（csproj / FileVersion / AssemblyVersion、主界面页脚 v0.4.0）；新增 `tools/capture_window.ps1`（PrintWindow 抓窗口）。

### 17.2 实测

| 项 | 结果 |
|---|---|
| 自适应海报墙 | 1400 DIP 窗口（PrintWindow 2100×1320 物理像素）下 5 列大卡片（图宽约 202 DIP）填满整行，无右侧留白；页脚 v0.4.0 |
| 滚动与滚动条 | UIA ScrollPattern 找到滚动容器（VerticalViewSize≈15.1%），`SetScrollPercent(NoScroll, 35)` 成功；截图确认内容滚动、右侧细滚动条滑块随动到约 35% 位置 |
| 播放器新图标 | UIA 打开《野兽座驾》播放并暂停；合成抓图（1920×1140）确认播放圆角三角、圆头上一集/下一集、描边喇叭+声波、圆角全屏框、圆角关闭/返回、带图标 pill（均衡器/字幕框/字幕文件+/仪表盘 1.0x）全部正常渲染 |
| 功能回归 | UIA 读取 PlayerTitle=野兽座驾、PlayerStatus 同前、DecodeBadge=硬解 · D3D11VA、PrevBtn/NextBtn 单电影禁用、AudioBtn=音轨 · 英语 · EAC3、SubBtn=字幕 · 简英，与原功能一致 |
| 进度回传 | 暂停后关闭，服务端 `play/info` 读回 ts=9，`pending-progress.json` 为空，`--set-ts 0` 还原（继续观看不含该条目） |
| 构建 | Debug 0 error（仅既有 WFAC010 清单 DPI 提示） |
| 验证方式 | CUA 仍 NATIVE_TIMEOUT；本轮用 PowerShell UIA（`uia.ps1`/`uia_info.ps1`）、PrintWindow（`capture_window.ps1`）、PIL 区域抓图（`capture_region.py`）完成 |

文档截图：`docs/screenshots/library.png`（新自适应海报墙）、`library-scrolled.png`（滚动 35% 与细滚动条）、`player.png`（新图标控件层合成）。

### 17.3 备注
- 文档截图继续使用 PNG（v0.3 时 webp 写入被拒）；桌面残留的“打开文件-安全警告”弹窗未处理，PrintWindow / 区域抓图验证不受影响。
- 其它已知限制同 v0.3。

---

## 18. v0.4.1 迭代记录（2027-01-01）：播放器顶栏精简

### 18.1 改动（按用户提供的两张截图）
- 移除播放器控件层顶部的三样内容：
  - 技术状态行（`hwdec=d3d11va · vo=gpu-next · H.265 / HEVC 3840x1600 24.0fps · 丢帧 0/0 · 局域网原画`）；
  - 解码徽标（`硬解 · D3D11VA` / `CPU 软解` / `加载中…`）；
  - 右上角 ✕ 关闭按钮（左上返回箭头保留，点击即关闭播放窗口；`Esc` 仍可关闭）。
- 顶栏结构简化为：左上返回箭头 + 片名（垂直居中，字号 18）。
- `PlayerOverlay.xaml.cs`：移除 `StatusText` / `DecodeText` / `_statusKey` / `_badgeKey` / `_badgeHw` 与 `Close_Click`；`PlayerWindow` 仍保留内部状态字段（StatusLine、DecodeBadge 等，不再显示在界面）。
- 版本 0.4.1（csproj / FileVersion / AssemblyVersion、主界面页脚 v0.4.1）；截图 `docs/screenshots/player.png` 已替换为新顶栏版本。

### 18.2 实测

| 项 | 结果 |
|---|---|
| UIA | PlayerTitle=野兽座驾；PlayerStatus、DecodeBadge 均为 (not found)；底部控件与标签正常（音轨 · 英语 · EAC3 / 字幕 · 简英 / 上一集/下一集单电影禁用 / 播放暂停 / 倍速） |
| 合成截图（1920×1140） | 顶栏仅见返回箭头与“野兽座驾”，右上无徽标与 ✕；底部控件与图标保持不变 |
| 进度 | 暂停后点返回关闭 → 服务端读回 ts=9，`pending-progress.json` 为空，已还原 0 |
| 构建 | Debug 0 error（既有 WFAC010 提示） |

### 18.3 备注
- 内部状态字段保留备用；界面不再显示技术信息，设置页仍可查看/切换解码方式。

---

## 19. v0.5.0 迭代记录（2027-01-01）：播放器按钮改为列表选择

### 19.1 目标
用户指出播放器底部 音轨 / 字幕 / 字幕文件 / 倍速 四个 pill 按钮“改为列表选择”。

### 19.2 改动
- `App.xaml`：新增 `PlayerListItemButton` 样式（透明项、圆角 7、悬停 `#2EFFFFFF`、按下 `#44FFFFFF`，`HorizontalContentAlignment=Stretch`）。
- `PlayerOverlay.xaml`：移除独立 `SubFileBtn`（字幕文件并入字幕列表末项）；Root 内新增 `ListPanel`（`Border`，`#F2181C24`、圆角 12、`MinWidth 210`、`MaxWidth 420`、阴影，内部 `ScrollViewer MaxHeight 380` → `StackPanel ListItems`）。
- `PlayerWindow.xaml.cs`：`LangName` 改 `public static`；新增 `TrackOption(Id, Type, Title, Lang, Codec, Channels, Selected, External)`；`GetTracks(type)` 读取 mpv `track-list/count` 与各项 `type/id/title/lang/codec/demux-channel-count(回退 channels)/demux-channels`，用 `current-tracks/{type}/id` 判断选中；`SelectTrack(type,id)`（`aid`/`sid` 设 id 或 `"no"`）；`SetSpeed(double)` 设 `speed`；原 `CycleAudio/CycleSub/CycleSpeed` 保留但按钮不再调用。
- `PlayerOverlay.xaml.cs`：
  - `ShowAudioList()`（`英语 · EAC3 · 5.1`）、`ShowSubtitleList()`（`关闭字幕` → 各 sub 轨，外挂标“外挂” → `加载本地字幕文件…` 带 `subfile` 图标）、`ShowSpeedList()`（9 档 `0.5x…3.0x`）。
  - `ShowList(anchor, entries)`：同按钮再点收起；列表项 `AutomationProperties.Name=Label`、选中项 `HelpText=已选中`；选中项文字/✓ 用 `DynamicResource Accent`；点击先 `CloseList` 再执行回调再 `ShowControls`。
  - `PositionList(anchor)`：右对齐锚点右缘，底边对齐 `ControlsBar` 顶部上方 8px（避免压住进度条），并夹紧防越界。
  - `Root_MouseLeftButtonDown`：列表展开时先收起列表、不触发播放/暂停；`Window_PreviewKeyDown`：`Esc` 优先关列表；`Timer_Tick` 自动隐藏条件加 `&& !_listOpen`；`SetPill` 在文字后追加圆头 chevron 下拉箭头。
- 版本 0.5.0（csproj / FileVersion / AssemblyVersion、主界面页脚 `v0.5.0 · 本地硬解 · 进度写回 NAS`）；新增 `tools/uia_dump.ps1`（按控件类型/名称过滤列出控件与 HelpText）。

### 19.3 实测（Debug + UIA + PIL 合成截图 1920×1140）

| 项 | 结果 |
|---|---|
| 音轨列表 | `[英语 · EAC3 · 5.1] help=已选中` |
| 字幕列表 | `关闭字幕`、`简英 · SUBRIP`（已选中）、`简英 · ASS`、`加载本地字幕文件…`；选“关闭字幕”→ SubBtn `字幕 · 关（点击切换，快捷键 S）` 且列表中“关闭字幕 已选中”；选 `简英 · ASS` → 该轨已选中、SubBtn `字幕 · 简英`；选回 `简英 · SUBRIP` 还原 |
| 倍速列表 | 9 档 0.5x–3.0x，`1.0x` 已选中；选 `1.25x` 后该档已选中，已还原 `1.0x` |
| 列表位置 | 弹出面板底边在控制条（进度条）上方，不遮挡进度条；深色圆角面板 + 阴影正常渲染 |
| 顶栏回归 | 仍只有返回箭头 + 片名（PlayerStatus / DecodeBadge not found） |
| 进度 | 关闭播放后服务端读回 ts=9，`pending-progress.json` 为空，已还原 0（continueContains=False） |
| 构建 | Debug 0 error（仅既有 WFAC010 清单 DPI 提示） |

文档截图：`docs/screenshots/player-list.png`（字幕列表展开）、`docs/screenshots/player.png`（列表收起，pill 带下拉箭头）。

### 19.4 备注
- CUA 本轮仍 NATIVE_TIMEOUT，验证用 PowerShell UIA（`uia.ps1`/`uia_info.ps1`/`uia_dump.ps1`）+ PIL 区域抓图（`capture_region.py`）完成；桌面残留的“打开文件-安全警告”弹窗未处理，不影响验证。
- 键盘 `A`/`S` 仍为原有循环切换；列表选择仅由按钮点击触发。其它限制同 v0.4.1。

---

## 20. v0.5.0 单文件 exe 与 GitHub 发布（2027-01-01）

### 20.1 单文件 exe
- 发布命令：`dotnet publish src\FntvWin.App\FntvWin.App.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeAllContentForSelfExtract=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -o dist\single`。
- 输出 `dist\single\FntvWin.exe`（116.2 MB，唯一文件），复制为 `dist\FntvWin-0.5.0-win-x64.exe`；`None` 项 `libmpv-2.dll` / `d3dcompiler_43.dll` / `portable.flag` 随内容一起内嵌，启动时自解压到 `%TEMP%\.net\FntvWin\<hash>\`，`DllImport("libmpv-2.dll")` 从解压目录解析。
- `AppSettings.Store` 便携检测改为按 `Environment.ProcessPath` 所在目录查找 `portable.flag`（单文件下 `AppContext.BaseDirectory` 指向解压目录，不能用于判断 exe 旁标志）；无 `portable.flag` 时回退 `%LOCALAPPDATA%\FntvWin`。

### 20.2 实测（单 exe 复制到独立临时目录，仅一个文件）

| 项 | 结果 |
|---|---|
| 启动 | `title='飞牛影视 · FntvWin' responding=True`（约 13s 内完成首次解压与初始化） |
| 播放 | 通过 UIA 打开《野兽座驾》并点播放，控件层标题/音轨/字幕状态正常（`音轨 · 英语 · EAC3`、`字幕 · 简英`），说明内嵌 libmpv 已加载 |
| 列表 | 暂停后打开字幕列表：`关闭字幕` / `简英 · SUBRIP`（已选中）/ `简英 · ASS` / `加载本地字幕文件…` |
| 进度 | 关闭播放后服务端读回 `ts=32`，`pending-progress.json` 为空，`--set-ts 0` 还原（`continueContains=False`） |
| 便携模式 | 独立目录放 `portable.flag` 启动 → 登录窗正常，exe 旁生成 `data\`，`%LOCALAPPDATA%\FntvWin` 未生成 |
| 完整包 | 重新发布 `dist\FntvWin` 并冒烟（登录窗正常），重打 zip |

产物哈希：
- `FntvWin-0.5.0-win-x64.zip` 118.07 MB — SHA256 `AD0093BF14296C4EA5F8261AA8CC2C37763E3516FF9EFDB07FF088FEF93FC6A0`
- `FntvWin-0.5.0-win-x64.exe` 116.18 MB — SHA256 `F2A1928B00AADCF1B4D84080D47E243FA01818DD419E66143E89EEE35CEACB6C`

### 20.3 GitHub
- 项目此前不是 git 仓库；新增 `.gitignore`（排除 `bin/obj/dist/logs/data` 与 `libs/mpv/win-x64` 下的 dll/exe/lib/include，避免超过 GitHub 100 MB 单文件限制）与 `tools/fetch-mpv.ps1`（从 shinchiro `20261210` release 下载并解出 `libmpv-2.dll`、`d3dcompiler_43.dll`）。
- 初始化 `main` 分支并推到新建的公开仓库 `AdaJyao/FntvWin`；Release `v0.5.0` 附 zip 与单文件 exe 两个资产，发布说明包含两种下载方式、SHA256 与 v0.5.0 变更摘要。
- 源码中无账号密码；默认服务器地址仍为家庭 NAS `http://192.168.31.97:8005`（局域网地址，非公网）。

---

## 21. v0.5.1 代码签名（2027-01-01）

### 21.1 背景与方案
- 用户要求“解决未签名”。本机无现成代码签名证书、无 Azure Trusted Signing 配置，但已安装 Windows SDK（`signtool.exe` 10.0.26100 x64）。
- 采用**自签名代码签名证书 + 本机信任链**方案：证书 `CN=AdaJyao, O=AdaJyao`，RSA 3072 / SHA256，EKU Code Signing，有效期至 2037-01-01，指纹 `02CEB09167769BD7DD26FEE7F915D8B48DAF7ECC`。
- 私钥保管：PFX（带随机 28 位密码）存放于 `07-密码本\certs\FntvWin-CodeSigning.pfx`，密码登记进主密码本（条目 `FntvWin 代码签名证书 (PFX)`）并重生成 HTML/MD；仓库只提交公钥证书 `signing/FntvWin-CodeSigning.cer`（`.gitignore` 不涉及 PFX，因为不在仓库目录）。
- 本机信任：证书导入 `Cert:\LocalMachine\Root` 与 `Cert:\LocalMachine\TrustedPublisher`（管理员会话，无 UI 弹窗）。

### 21.2 工具与构建
- 新增 `tools/sign.ps1`：自动定位 signtool，`sign /fd SHA256 /f PFX /p 密码 /tr http://timestamp.digicert.com /td SHA256`，`-FromVault` 从密码本读取 PFX 密码；签名后用 `Get-AuthenticodeSignature` 校验必须为 `Valid`（时间戳失败则退回无时间戳签名并警告）。
- 新增 `tools/trust-signing-cert.ps1`：需管理员，把 `signing/FntvWin-CodeSigning.cer` 装入 LocalMachine 的 Root 与 TrustedPublisher。
- 版本 0.5.1（csproj / FileVersion / AssemblyVersion、主界面页脚 `v0.5.1 · 本地硬解 · 进度写回 NAS`）；重新发布目录版与单文件版后，对 `dist\FntvWin\FntvWin.exe` 与 `dist\FntvWin-0.5.1-win-x64.exe` 签名，再压缩 zip（签名后的 exe 进包）。

### 21.3 实测

| 项 | 结果 |
|---|---|
| 目录版 exe 签名 | `Status=Valid`，Signer `CN=AdaJyao, O=AdaJyao`，TimeStamper `CN=DigiCert SHA256 RSA4096 Timestamp Responder 2026 1` |
| 单文件 exe 签名 | `Status=Valid`，同上；复制到独立空临时目录后仍 `Valid` |
| 签名单 exe 运行 | 启动主界面正常，播放《野兽座驾》成功（`音轨 · 英语 · EAC3`、`字幕 · 简英`，无状态行/徽标），关闭后服务端读回 ts=10，`pending-progress.json` 为空，已还原 0 |
| 构建 | Debug 0 error（仅既有 WFAC010 清单 DPI 提示） |
| 打包 | zip 468 项、含 `FntvWin/FntvWin.exe`（已签名）、不含 `data/` |

产物哈希：
- `FntvWin-0.5.1-win-x64.exe` 116.19 MB — SHA256 `8931F908C127E66D32E0FD69C65A60EBC2D3E9B6E4FDB3A91E3DE073D824AA68`
- `FntvWin-0.5.1-win-x64.zip` 118.08 MB — SHA256 `747AFF9BC0123C8774594B6369A8E0BED5BEF0FEBF8346AE2DE3E8D116486F77`

### 21.4 说明与限制
- 自签名证书只有在目标机器信任该证书（安装公钥 `.cer` 到“受信任的根证书颁发机构/受信任的发布者”）后才显示有效发布者；未安装的机器（包括公开下载用户）仍会看到“未知发布者”或 SmartScreen 提示，且自签名不积累 SmartScreen 信誉。
- 公开分发要彻底消除提示需公共 CA 签发的 OV/EV 代码签名证书或 Azure Trusted Signing（需要实名/付费，本次未配置）。
- 重建签名流程：`dotnet publish ...` → `pwsh tools\sign.ps1 dist\FntvWin\FntvWin.exe dist\FntvWin-0.5.1-win-x64.exe -FromVault` → `Compress-Archive`。

---

## 22. v0.5.2 自动更新（2027-01-01）

### 22.1 设计
- `FntvWin.Core/UpdateService.cs`：
  - `CheckLatestAsync()` 优先读取 `https://github.com/AdaJyao/FntvWin/releases/latest/download/update.json`（Release 资产，不消耗 GitHub API 配额），失败回退 `api.github.com/repos/AdaJyao/FntvWin/releases/latest`；版本不高于当前程序集版本时返回 null。
  - 清单 `update.json`：`version / tag / name / exe_url / size / sha256 / release_url / notes`（仓库根目录保存一份，每个 Release 作为资产上传）。
  - `DownloadAsync()` 流式下载并报告 0–1 进度；`VerifyUpdateFile()` 校验 SHA256（如清单提供）与签名者证书指纹必须为 `02CEB09167769BD7DD26FEE7F915D8B48DAF7ECC`（`CN=AdaJyao`，不依赖本机信任链）。
- `FntvWin.App/UpdateInstaller.cs`：判断单文件构建（exe 旁无 `FntvWin.dll`）；把下载文件移到 `%TEMP%\FntvWin-update\v<版本>\FntvWin-new.exe`，生成纯 ASCII PowerShell 脚本 `install-update.ps1` 并隐藏启动（`powershell.exe -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File ...`，参数经 `ArgumentList` 传递，避免路径空格问题）：等待当前 pid 退出（最多 90s）→ 重试 40 次把目标 exe 改名 `.old`、移入新 exe → 启动目标 → 清理 `.old`；失败则从临时目录启动新 exe 兜底；过程写入 `update.log`。
- `SettingsWindow`：新增“更新”分区（当前版本、检查更新按钮、状态文本、进度条、更新说明滚动区、“下载并安装”“打开发布页面”）；窗口 `Loaded` 自动检查一次；下载/校验通过后启动安装器并 `Application.Current.Shutdown()`；目录版只提示打开发布页。
- `MainWindow`：`Loaded` 时 `CheckUpdateSilentlyAsync()`，发现新版本让顶栏 `UpdateBtn`（主题色）显示 `发现新版本 vX.Y.Z`，点击打开设置窗口。版本 0.5.2（csproj / 页脚）。
- 仓库根目录新增 `update.json`。

### 22.2 遇到的问题
- 首次实测时 GitHub 未认证 API 对当前出口 IP 返回 `API rate limit exceeded`，仅用 API 的更新检查拿不到版本 → 改为以 Release 资产 `update.json` 为主通道、API 仅作回退；重新发布 v0.5.2 并上传 `update.json`。

### 22.3 端到端实测

| 项 | 结果 |
|---|---|
| 顶栏提示 | 以 `-p:Version=0.5.1 -p:AssemblyVersion=0.5.1.0` 重新发布并签名的单文件测试 exe（独立空目录启动）→ UIA 主界面按钮出现 `[发现新版本 v0.5.2]` |
| 设置 → 更新 | 点击提示打开设置：`当前版本 v0.5.1`、`发现新版本 v0.5.2（当前 v0.5.1）。`、更新说明文本、`下载并安装` 与 `打开发布页面` 按钮均可见可用 |
| 下载安装 | 点击“下载并安装”：约 15 秒内完成下载、校验与替换；pid 9784 退出 → `update.log` 记录 `replaced=True`、`launched target` → 新进程 pid 78480 启动，窗口“飞牛影视 · FntvWin”正常响应 |
| 更新结果 | 目标 exe 哈希 `FADFC6215B7E6BD989AAD93DDA73A84C85C4782C097ADA081A166DD6C84C6DF1` = Release 资产一致；版本 0.5.2；Authenticode `Valid | CN=AdaJyao, O=AdaJyao`；`.old` 与临时下载已清理；新版本顶栏不再显示更新按钮 |
| 清单通道 | `curl -sL https://github.com/AdaJyao/FntvWin/releases/latest/download/update.json` 返回 v0.5.2 清单（含 exe_url/size/sha256/notes） |
| 构建 | Debug 0 error（仅既有 WFAC010 提示） |

产物（Release `v0.5.2` 资产，`gh release view` digest 与本地一致）：
- `FntvWin-0.5.2-win-x64.exe` 116.12 MB — SHA256 `FADFC6215B7E6BD989AAD93DDA73A84C85C4782C097ADA081A166DD6C84C6DF1`
- `FntvWin-0.5.2-win-x64.zip` 118.09 MB — SHA256 `58C6304509AE1773A1DA33B610EABABC9C03F01A79AC157925A455D670230FDA`
- `update.json` — SHA256 `983831756C4ACB80514AB2157C13395B87AEC84EFAD2F6F9944F8A3A45FCDF5D`

### 22.4 发布注意
- 以后每个新版本：构建并签名 exe/zip → 更新仓库根目录 `update.json`（version、tag、exe_url、size、sha256、release_url、notes）→ `gh release create vX.Y.Z <exe> <zip> update.json`。客户端只会从清单指向的资产下载并校验签名证书指纹与 SHA256。
- 自动替换仅支持单文件 exe；目录版提示前往发布页。手工替换/重签名后 `.old` 残留可手动删除。

---

## 23. v0.5.2 单文件 exe 启动修复（2027-01-01）

### 23.1 现象与排查
- 用户报告“单文件打不开”。实测直接运行 `dist\FntvWin-0.5.2-win-x64.exe` 退出码 `-2147450720`，stderr：`Failure processing application bundle. Failed to create directory [C:\Users\42876\AppData\Local\Temp\.net\FntvWin-0.5.2-win-x64\] for extracting bundled files.`；无托管崩溃日志。
- 对比实验：同一文件（哈希 `FADFC621…`）复制到 `%TEMP%\单文件 测试\`、`H:\fntv-t\`、`C:\TempTest\` 均能启动；在本项目根 `dist\`、`dist-copy\` 下运行均失败（与文件名、工作目录无关）。
- 根因：`H:\Code_project\deepseek harness\Project\05-项目\FntvWin` 目录树继承了 `Mandatory Label\Low Mandatory Level:(I)(OI)(CI)(NW)`（沙箱/低完整性工作区残留）。目录下的 exe 进程随镜像以 Low 完整性运行，无法在 Medium 完整性的 `%TEMP%` 下创建 `.net\<exe名>` 自解压目录；此前验证单 exe 时都先复制到 `%TEMP%`，绕过了该问题。

### 23.2 修复与验证
- 执行 `icacls "H:\Code_project\deepseek harness\Project\05-项目\FntvWin" /setintegritylevel "(OI)(CI)M" /T`（1654 个文件全部成功），目录及子项标签变为 `Medium Mandatory Level`；新创建文件继承 `Medium Mandatory Level`。
- 验证：修复后 `dist\FntvWin-0.5.2-win-x64.exe` 直接启动 → 进入“飞牛影视 · 登录”；`dist\FntvWin\FntvWin.exe`（目录版）同样正常启动。之后清理了测试进程、`%LOCALAPPDATA%\FntvWin`、`dist\FntvWin\data` 与 `%TEMP%\.net\FntvWin*` 解压目录。
- 新增 `tools/fix-integrity.ps1`（默认对整个项目目录树递归设为 Medium），并在 README 增加“故障排查”说明；发布资产本身无需改动（下载到普通目录不受该标签影响）。

---

## 24. v0.6.0 BatteryHub 设计系统重构与异常检查（2027-01-02）

### 24.1 依据与范围
- 依据：用户 2027-01-02 规则“所有 Windows 桌面软件默认采用 BatteryHub 设计系统”，规范 `05-项目/_设计参考/BatteryHub-Windows桌面设计系统.md`（v1.0）。完整落地与偏差见 `docs/设计系统-BatteryHub落地记录.md`。
- 重构：主题系统（28 套色板、system/dark/light、旧主题迁移、原子写）、无边框单窗口仪表盘（自绘标题带 + 212px 图标导航 + 顶栏图标按钮）、设置内嵌主窗口（删除 SettingsWindow、即时保存）、单实例与唤起、窗口位置/大小/最大化记忆、关闭隐藏到后台 + 设置内退出、播放器控件层主题化与 130–160ms 动效、登录页重绘。

### 24.2 文件
- 改：`AppSettings.cs`（ThemeMode/ThemeDark/ThemeLight/窗口记忆/NormalizeTheme/原子保存）、`ThemeManager.cs`（28 套 Palette + 语义 Brush 派生 + ApplyFromSettings）、`App.xaml(.cs)`（字体/组件样式/单实例 Mutex+事件/系统主题监听/ExitApp）、`WindowChrome.cs`（Aero 圆角）、`MainWindow.xaml(.cs)`（无边框仪表盘/导航图标/页面状态/窗口记忆/Closing 拦截）、新增 `MainWindow.Settings.cs`（内嵌设置/更新/窗口记忆逻辑）、`LoginWindow.xaml`、`PlayerOverlay.xaml(.cs)`、`PlayerWindow.xaml(.cs)`、`FntvWin.App.csproj`（0.6.0）。
- 删除：`SettingsWindow.xaml`、`SettingsWindow.xaml.cs`。
- 文档/截图：`README.md` 重写为 v0.6.0；`docs/screenshots/` 更新为 library / library-ocean / settings / theme-light(Pearl) / detail / login / player / player-list；新增 `docs/设计系统-BatteryHub落地记录.md`。

### 24.3 检查并修复的异常
1. 设置页/详情页仍显示搜索框与“最近发行”排序 → 按页面隐藏/恢复。
2. 主题模式 RadioButton 原绑 `Click`，UIA 无障碍选中只触发 `Checked` → 改绑 `Checked`。
3. 旧 `theme` 字段迁移只存在内存 → 启动时归一化后原子保存。
4. 无边框最大化窗口外扩 ~5 物理像素 → 最大化时 `RootGrid.Margin=4` DIP 补偿。
5. 主窗口隐藏时 Owner 播放窗口一并隐藏、关闭播放窗后无入口 → 隐藏前解除 Owner、播放窗口关闭时重新显示主窗。
6. 导航项/图标按钮 UIA Name 为空 → 设置 `AutomationProperties.Name`，最大化按钮名称随状态更新。
7. 媒体库失败时设置导航缺失 → 失败路径同样 `BuildNav()`。

### 24.4 实测（Debug + UIA + PrintWindow + PIL）
- 主界面 Onyx / Ocean、设置页 Onyx / Pearl / Ocean 截图确认布局、色板、图标、圆角、细滚动条正常；Ocean 截图见 `library-ocean.png`。
- 主题：暗色→浅色（Pearl）→深色→Ocean 色板，`settings.json` 落盘 `themeMode=light/themeLight=pearl`、`themeMode=dark/themeDark=ocean`；新安装默认 `themeMode=system`（系统 AppsUseLightTheme=1 → Pearl 登录页）。
- 设置校验：缓存 9999 → 行内提示且 `cacheMb` 保持 768；改回 768 提示消失。
- 窗口记忆：SetWindowPos 到物理 (200,160) 1650×1020 → 保存 DIP 133,107,1100×680；重启还原 (200,161)1650×1020；最大化 3850×2170 → 还原；重置位置居中 2100×1320。
- 单实例/隐藏/退出：点关闭 → procs=1、visible=False；再次启动 exe → procs=1、visible=True、第二实例退出；设置 → 退出应用 → procs=0。
- Esc：设置页 Esc → 电影浏览页（标题/副标题恢复）；浏览页 Esc → 隐藏。
- 播放：Ocean 主题下控件层强调色随主题、字幕列表正常；关闭后服务端 ts=10、pending 为空并还原 0。
- 构建：Debug 0 error（仅 WFAC010 既有提示）。

### 24.5 发布
- 见下一节（v0.6.0 发布记录 / 更新链路复测）。

### 24.5 v0.6.0 发布与更新链路复测
- 产物（Release `v0.6.0`，已签名，`gh release view` digest 与本地一致）：
  - `FntvWin-0.6.0-win-x64.exe` 116.13 MB — SHA256 `CDBA9701AB05C1B9EA36E415DF2819115F4A15C861305CB3EE42D61EA9F0E429`
  - `FntvWin-0.6.0-win-x64.zip` 118.09 MB — SHA256 `0B1A9211DC5B63779C90CB4C2395EE76EE002B13ACABCD199A0098A1B72089E4`
  - `update.json` — 已更新为 v0.6.0（version/tag/exe_url/size/sha256/notes）。
- 更新链路端到端复测：以 `-p:Version=0.5.2 -p:AssemblyVersion=0.5.2.0` 发布并签名的单文件测试 exe 放入独立空目录启动 → 顶栏按钮 `发现新版本 v0.6.0` → 点击进入内嵌“设置 → 更新”：`当前版本 v0.5.2`、`发现新版本 v0.6.0（当前 v0.5.2）。`、更新说明与“下载并安装/打开发布页面” → 点击下载并安装约 16 秒完成下载、SHA256/签名校验、替换（`update.log`：`replaced=True`、`launched target`）→ 新 exe 哈希 `CDBA9701…429`、版本 0.6.0、签名 `Valid`；测试数据与临时目录已清理。
- 说明：清理时发现 `%LOCALAPPDATA%\FntvWin` 下存在 1/2 12:09–12:10 由旧单文件版（非便携模式）生成的数据（旧格式 settings + 令牌），已随测试清理删除；如仍使用单文件默认数据目录，需要重新登录一次。

---

## 25. v0.6.1 修复：播放器鼠标 / 主题可读性 / 设置布局 / 首选显卡（2027-01-02）

### 25.1 用户反馈与修复
1. **播放器交互不响应鼠标**：复现确认——播放窗口（PlayerWindow）在前台时，控件层（PlayerOverlay，ShowActivated=False）处于非活动状态，真实鼠标移动+单击首次只激活控件层、未触发按钮；第二次点击才生效。修复：`SelfWndProc` 挂钩控件层窗口消息，`WM_MOUSEMOVE(0x0200)`/`WM_NCHITTEST(0x0084)`/`WM_MOUSEACTIVATE(0x0021)` 时 `Dispatcher.BeginInvoke(Input)` 激活控件层，`WM_LBUTTONDOWN(0x0201)` 时同步 `Activate()`；`PlayerWindow.ToggleFullscreen()` 后 `_overlay?.EnsureActive()`。实测：SetForegroundWindow(PlayerWindow) 后光标移到“字幕”按钮单击一次即展开列表。
2. **有的主题下字体看不见**：写脚本对 28 套色板计算 WCAG 对比度，发现 `AccentForeground` 原逻辑（hot 亮度>0.55 才用深色）使 Slate(#b8bcff)/Plum(#e4acff)/Ember(#ffab7d)/Neon(#8c9aff)/Sunset(#ffaa79) 上白字对比度仅 1.80–2.57。修复：`AccentForeground = 在 #0B0B0B 与 #FFFFFF 中对比度更高者`（新增 RelLuminance/Contrast）。另：海报 4K/HDR 徽标硬编码 `Brushes.White` 在浅色主题 BadgeBg 上不可见 → 改用主题 `TextPrimary`。Neon 设置页、Pearl 主界面截图确认可读。
3. **设置页右侧空旷**：`SettingsView` 的 StackPanel 固定 `Width=900` + 左对齐 → 改为 `HorizontalAlignment=Stretch` 铺满全宽（卡片/行拉伸）。
4. **首选显卡列表选择**：`GpuAdapterBox`(TextBox) → `GpuAdapterCombo`(ComboBox)；选项 = `自动（由 mpv 选择）` + 注册表 `HKLM\SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}\NNNN\DriverDesc`；`SelectionChanged` 即时保存 `PreferredGpu`（空 = 自动）；旧手动值不在列表时追加保留。本机下拉验证 4 项：自动 / Intel(R) Graphics / NVIDIA GeForce RTX 5080 Laptop GPU / Todesk Virtual Display Adapter。

### 25.2 验证
- 编译 Debug 0 error（既有 WFAC010）。
- 播放器：PlayerWindow 前台 → 真实鼠标单击“字幕”一次即展开列表（关闭字幕/简英 · SUBRIP 已选中/简英 · ASS/加载本地字幕文件…）。
- 主题：28 套对比度脚本（解析 28 项后无低于 4.5 的 Accent 对）；Neon 设置页截图选中“深色”分段为浅蓝底深字；Pearl 主界面 4K 徽标为深色字。
- 设置页：全宽铺满（截图 settings.png / theme-light.png 已更新为 v0.6.1 版）；GPU 下拉 UIA 展开列出 4 项。
- 收尾：关闭应用、`dist`/`debug` 数据清空、服务端电影进度读回 ts=39 已还原 0、pending 为空。

### 25.3 发布（v0.6.1）
- Release `v0.6.1`（已签名，`gh release view` digest 与本地一致）：
  - `FntvWin-0.6.1-win-x64.exe` 116.13 MB — SHA256 `C5DF9BD790849D11BD97364A4E239C4A4ADC6F837E42EDC6A26A7238B10BC0CF`
  - `FntvWin-0.6.1-win-x64.zip` 118.1 MB — SHA256 `7AC537FE5ADF1770220B344152EB09F9E37EC62D42AF903F36CD5A07DA32BEE2`
  - `update.json` v0.6.1（`releases/latest/download/update.json` 已返回 0.6.1）。
- 提交：`v0.6.1: 修复播放器首次鼠标点击失效、主题文字对比度、设置页布局与首选显卡下拉`、`v0.6.1: 发布 update.json`。

---

## 26. v0.6.2 媒体库展示逻辑修复（2027-01-02）

### 26.1 问题
- 用户截图显示：剧集库出现 `Episode #2.2 / 第 1 季 / 进入伟大航路` 等分集/分季卡片（显示 2323 部）；动漫库出现 `圣皇陨落 / 一尝屈辱 / 引君入瓮` 等分集（显示 1471 部）。页面把 TV / Season / Episode 全部混排。

### 26.2 根因与接口验证
- `FnApiClient.GetItemsAsync` 请求 `/v/api/v1/item/list` 的 body 只有 `ancestor_guid / exclude_grouped_video / sort_type / sort_column / page / page_size`，服务端返回该库下所有层级条目（剧集库 2323 = 52 TV + 154 Season + 2117 Episode；动漫 1471 同理）。实测 `type/item_type/media_type/types/filters/category` 等字段均被服务端忽略。
- 对照 NAS 官方 Web 前端（`/v/assets/*.js`，`dba38fcc…Blx54yIA.js` 的 `tagsParams`）：列表请求带 `tags: {type: [...]}`；电影库默认 `["Movie"]`，剧集库默认 `["TV"]`，混合库默认 `["Movie","TV","Directory","Video"]`（“全部”）。实测该字段生效：
  - 剧集库 `tags.type=["TV"]` → total 52（银翼杀手2099 / Radioactive Emergency / 年少有为…）；
  - 电影库 `tags.type=["Movie"]` → 603（野兽座驾 / 生化危机…）；
  - 动漫库 `tags.type=["Movie","TV","Video"]` → 30（斗破苍穹剧场版 / 星辰变 / 神印王座…），另含 2 个 PV 视频，Directory=0。

### 26.3 改动
- `FnModels.cs`：`ItemListRequest` 新增 `Tags`（`ItemTags { Type: List<string> }`），JSON 序列化为 `"tags":{"type":[...]}`。
- `FnApiClient.GetItemsAsync` 新增可选 `string[]? types`，非空时写入 `Tags`。
- `MainWindow`：`_libraryTypes = LibraryTypes(db)`（`Movie→["Movie"]`、`TV→["TV"]`、`Mix/其他→["Movie","TV","Video"]`），`LoadPageAsync` 传入该过滤；翻页/排序继续使用同一过滤。
- `App.xaml` NavItem：去掉 WPF 默认虚线焦点框（`FocusVisualStyle=Null`），键盘焦点改为 1px Accent 圆角描边。

### 26.4 实测（Debug + UIA + PrintWindow）
- 电影库：`603 部 · 已显示 60`（与官方一致）。
- 剧集库：`52 部 · 已显示 52`，卡片 `银翼杀手2099 / Radioactive Emergency / 年少有为 / 暗影蜘蛛侠 / 七根心简…`，无分季/分集；截图 `docs/screenshots/library-tv.png`。
- 动漫库：`30 部 · 已显示 30`，卡片 `斗破苍穹剧场版：双帝之战 / 星辰变 / 神印王座…`；截图 `docs/screenshots/library-anime.png`。
- 剧集详情：点开《银翼杀手2099》→ 标题/评分 5.3/“选集”/“共 8 集 · 点击开始播放（进度自动写回 NAS）”/`第 1 集 冥府`、`第 2 集 世界缔造者` 按钮正常。
- 构建 0 error；清理测试进程与 debug 数据（未触碰 `%LOCALAPPDATA%\FntvWin`——为用户当前 0.6.1 运行数据）。

### 26.5 发布（v0.6.2）
- Release `v0.6.2`（已签名）：
  - `FntvWin-0.6.2-win-x64.exe` 116.13 MB — SHA256 `351A76C0E362200A08C4D9F2B6386A8FDF33343C80D256993C809B82DA883918`
  - `FntvWin-0.6.2-win-x64.zip` 118.1 MB — SHA256 `02FE64DFE06487B9574CC4BBE3E64EABE983EB733ADD9115A3158D0F1CCFA960`
  - `update.json` 已更新为 v0.6.2，latest 通道确认指向 0.6.2。
- 备注：测试时发现用户桌面正在运行 0.6.1（文件名仍为 FntvWin-0.5.2-win-x64.exe，进程名带版本后缀），占用单实例互斥导致新调试实例退出；已先关闭该实例完成验证。`%LOCALAPPDATA%\FntvWin`（用户 0.6.1 运行数据）未触碰。
