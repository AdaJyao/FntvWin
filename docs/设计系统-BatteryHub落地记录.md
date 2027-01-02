# FntvWin BatteryHub 设计系统落地记录（v0.6.0）

- 日期：2027-01-02
- 规范：`05-项目/_设计参考/BatteryHub-Windows桌面设计系统.md`（v1.0，2027-01-02）
- 参考实现：AudioRouter v0.8.1（单窗口仪表盘、内嵌设置页、圆角图标菜单、位置/主题记忆）

## 1. 已落地

| 设计系统要求 | FntvWin v0.6.0 实现 |
|---|---|
| 28 套主题色板（14 暗 + 14 亮），默认 Onyx / Pearl | `ThemeManager.Palettes` 28 套（12 语义字段：back/surf/tile/stroke/muted/light/deep/control/hot/charge/tints/glow）；默认暗色 Onyx、亮色 Pearl；亮色未给 deep 的按 `mix(back, white, 55%)` 派生，暗色 `deep = mix(back, black, 35%)` |
| 主题模式 system/light/dark + 实时生效 | 设置页分段“跟随系统 / 深色 / 浅色”；`AppsUseLightTheme` + `SystemEvents.UserPreferenceChanged` 实时跟随；暗/亮色板不混用；旧版 5 套主题自动迁移并按新字段持久化 |
| 所有控件从主题字段取色，禁止硬编码 | 旧 Brush 键名（WindowBg…）与新增语义键（Back/Surf/Tile/Stroke/Muted/Light/Deep/Control/Hot/Charge/HotSoft…）均由 `ThemeManager.ApplyPalette` 派生；滚动条滑块 = muted×alpha；Danger 按明暗取 #E07A7A / #B42318；Success = charge |
| 字体 Segoe UI Variable + 微软雅黑 UI；图标 Segoe Fluent Icons（MDL2 回退） | `UiFont` / `DisplayFont` / `IconFont` 资源；主窗口、登录页、播放器控件层全部应用；标题使用 Display 字体；字号整数像素 |
| 卡片圆角 15、1px 描边、内边距 16/15/14、无重阴影 | `SettingsCard` 圆角 15 + 1px `BorderDim`；详情海报嵌套 12；海报图圆角 10（沿用 v0.4 图片比例）；移除弹层阴影 |
| 按钮高 30–32 圆角 8；主要 = hot 底 + 对比色文字 | `PrimaryButton` / `GhostButton` / `RowButton` / `IconButton`（30×30 圆角 8）；`AccentForeground` 按 hot 亮度自动取深色/白色 |
| 分段控件 = 深底槽 + hot 选中 pill | `SegmentedRadio`：槽 deep + 1px stroke，选中 hot 底 + 对比色文字；用于主题模式 |
| 细滚动条 8–10px，跟随主题暗色 | 全局 ScrollBar 10px 轨道内 6px 圆角滑块（muted 33%/60% alpha），悬停/拖动加深 |
| 主窗口无边框自绘、左侧 196–220 图标导航、内容区顶部标题 + ×/↻ | `WindowStyle=None` + WPF WindowChrome（标题带 64、可拖动、6px 缩放边、Win11 DWM 圆角）；左侧 212px 图标导航（选中 = tile 圆角条 + hot 图标 + Bold）；标题带：标题/副标题 + 搜索 + 排序 + 更新/刷新/最小化/最大化/关闭图标按钮 |
| 设置内嵌同一窗口、无独立设置窗、改动即时保存生效、无确定/取消 | 删除 SettingsWindow；`MainWindow.Settings.cs` 内嵌“设置”页：外观（主题模式/主题色板/重置位置）、播放与解码（解码模式/GPU/渲染/显卡/缓存/音量）、更新、账号与关于（切换账号/退出应用）；下拉即时保存、文本框失焦/回车保存并校验，非法值行内提示且不保存；`settings.json` 原子写 |
| 单实例；再次启动唤起已有窗口 | 命名 Mutex `Local\FntvWin.SingleInstance` + 命名事件 `Local\FntvWin.ShowWindow`；第二实例退出并唤起已有窗口（显示/还原/置顶激活） |
| 主窗口 ×/Esc = 隐藏不退出；菜单“退出”才真正退出；位置/大小/主题/设置记忆 | 关闭按钮、Esc（非子页/非详情/非设置时）只隐藏；`PlayerWindow` 关闭时若主窗隐藏会自动重新显示主窗；“设置 → 退出应用”调用 `ExitApp()` 真正退出；窗口 X/Y/W/H/Max 以 DIP 记忆（保存于关闭与 800ms 防抖），启动校验屏幕范围后还原；重置位置按钮回居中 1400×880 |
| 悬停即时、其余 110–160ms 克制过渡 | 主题/页面/分段/开关即时切换；播放器控件显示 160ms、隐藏 140ms、列表弹出淡入 130ms；无弹跳/旋转加载 |
| 自动更新静默检查、手动才弹确认 | 启动静默检查 `update.json`（不打扰）；设置页“检查更新”显示结果与更新说明；“下载并安装”需用户点击确认后执行 |
| 不显示托盘图标 | 无托盘图标；入口 = 主窗口 + 再次运行 exe（单实例唤起） |
| 版本/链接在侧栏底部 | 侧栏底部：账号/服务器卡片、切换账号、`v0.6.0 · 本地硬解 · 进度写回 NAS` |
| 空态/错误态行内提示，不用模态打断 | 列表空态文案；设置校验行内提示；保存/重置用窗口内 Toast；Toast 圆角 12 + PanelBg + 1px 边 |

## 2. 偏差与理由（按“偏离仅允许增量并注明理由”）

1. **不提供任务栏小组件与悬停卡片**：BatteryHub/AudioRouter 的小组件用于常驻数值监控（电量/电平）；FntvWin 是点播媒体客户端，没有持续变化的常驻指标，任务栏挂件无信息增量。入口改为“主窗口 + 再次运行 exe 唤起单实例”。悬停卡片（历史/预测图）同样无对应数据源，不实现。
2. **播放窗口与登录窗口保留系统标题栏**：播放窗口承载 mpv 视频宿主，全屏/多显示器/最小化行为沿用标准窗口更稳；播放器内部控件层（顶栏/底部控制条/弹出列表）为独立无边框透明窗口，已按设计系统重绘。登录窗口为一次性小窗，保留系统边框（字体/圆角/色板/描边/按钮已主题化）。
3. **播放器控件层固定 Onyx 深色底**：控件叠加在视频画面上，若用 Pearl 亮色底会遮挡画面且白字图标在亮底不可读；因此面板/胶囊/文字固定 Player* 深色 token（#F2111111 面板、26% 白胶囊、#F7F7F7 文字），强调色（播放键、选中项 ✓、进度）仍取主题 `hot`。这与 BatteryHub“任务栏挂件跟随任务栏明暗而非应用主题”的思路一致。
4. **播放器图标保留自绘矢量 Path**：v0.4.0 已按 24 网格圆角线性风格重绘（播放/暂停/上下集/音量/全屏/返回/关闭/pill 小图标），继续保留可避免字体字形缺失风险；主窗口导航、设置行、顶栏按钮改用 Segoe Fluent Icons。
5. **无 28 套主题的缩略预览图**：主题色板以“名称 · 深色/浅色”下拉呈现，选中即全局换肤，可直观看到效果；未做色块缩略图（28 项下拉已足够且不引入额外控件复杂度）。
6. **设置页主题色板随当前有效模式显示 14 套**：暗色模式下展示 14 套暗色、浅色模式下展示 14 套亮色（遵循“暗/亮不混用”），通过“主题模式”分段切换后再选对应模式色板。

## 3. 重构中检查并修复的异常

| 异常 | 处理 |
|---|---|
| 设置页/详情页顶部仍显示搜索框与“最近发行”排序下拉 | `SearchBoxWrap` 在设置页/详情页隐藏、返回浏览时恢复；`SortCombo` 仅在媒体库浏览可见 |
| 主题模式单选框原绑定 `Click`，UIA 无障碍选中/键盘选中只触发 `Checked`，程序化切换主题无效 | 改为 `Checked="ThemeMode_Click"` 并校验 `IsChecked==true`；UIA 切换浅色/深色验证通过 |
| 旧设置文件仅有 `theme=midnight`，新字段未落盘（迁移只在内存） | 启动时 `NormalizeTheme()` 后立即原子保存；`theme` 迁为 `themeDark=onyx, themeMode=dark` |
| 无边框窗口最大化后窗口矩形外扩约 5 物理像素，内容贴边被裁 | `Window_StateChanged` 中最大化时 `RootGrid.Margin=4`（DIP）内缩补偿；还原为 0；最大化/还原恢复正常 |
| 主窗口隐藏到后台时正在播放的播放窗口被 Owner 一起隐藏；关闭播放窗后主窗仍隐藏无入口 | 隐藏主窗前解除播放窗口 Owner；播放窗口关闭时若主窗仍隐藏则 `ShowOrActivate()` 重新显示 |
| 侧栏导航项内容为图标+文字 StackPanel，UIA/读屏 Name 为空 | `MakeNavItem` 设置 `AutomationProperties.Name`；顶栏图标按钮同样补 Name（刷新/最小化/最大化/关闭），最大化后 Name 随状态变为“还原” |
| 媒体库加载失败时 `BuildNav` 未执行，设置入口不可用 | 失败分支同样 `BuildNav()`，保证“设置”导航存在 |
| 独立设置窗口（模态，需保存按钮）与 BatteryHub“内嵌+即时生效”冲突 | 删除 SettingsWindow，逻辑迁入 `MainWindow.Settings.cs`；主题/解码即时保存，文本框校验失败仅行内提示不落盘 |
| `settings.json` 直接覆盖写入有中断损坏风险 | `SettingsStore.Save` 改为写 `.tmp` 后 `File.Move(..., overwrite: true)` 原子替换 |
| 详情/设置返回后页面标题与副标题未恢复 | 进入详情/设置前保存浏览标题与副标题；`Esc`/返回时恢复（已验证设置→Esc 回到“电影 / 609 部 · 已显示 60”） |

## 4. 验证摘要（UIA + PrintWindow + PIL 区域抓图）

- 主界面 Onyx / Ocean：无边框、212px 左侧图标导航、选中 tile 条 + hot 图标、顶栏图标按钮、细滚动条、卡片圆角，截图确认无字形缺失。
- 设置页 Onyx / Pearl：分段主题模式（深色/浅色选中态 hot）、色板下拉（Onyx · 深色 / Pearl · 浅色 → Ocean · 深色 切换后 `themeDark=ocean`）、即时保存、无“保存/取消”。
- 设置校验：缓存上限输入 9999 → 行内提示“缓存上限需为 64–4096 的整数，该项未保存”，`cacheMb` 保持 768；改回 768 提示消失。
- 窗口记忆：移到 (200,160) 1650×1020 物理像素 → `mainWinX=133, mainWinY=107, mainWinW=1100, mainWinH=680`；重启后回到该位置；重置位置回居中 2100×1320 物理像素。
- 单实例/隐藏/退出：点关闭按钮后进程仍在、窗口不可见；再次启动 exe，第二实例退出、原窗口显示；`退出应用` 后进程为 0。
- Esc：设置页 Esc → 回到电影浏览页（标题/副标题恢复）；浏览页 Esc → 隐藏。
- 登录页：Pearl（系统 `AppsUseLightTheme=1` 时默认跟随系统），默认 `themeMode=system / themeDark=onyx / themeLight=pearl`。
- 播放：Ocean 主题下控件层强调色随主题；字幕列表 `关闭字幕 / 简英 · SUBRIP（已选中）/ 简英 · ASS / 加载本地字幕文件…`；关闭后服务端读回 `ts=10`、队列为空并还原 0。
- 构建：Debug 0 error（仅既有 WFAC010 manifest DPI 提示）。

## 5. 未在自动化中验证的部分

- 真实鼠标拖动标题带移动窗口、双击标题带最大化、边缘拖拽缩放（通过 Win32 `SetWindowPos` 验证了位置/大小保存与还原；WindowChrome 负责拖动/缩放手势）。
- 真实系统明暗切换事件（以注册表值 + 手动切换模式验证了主题解析与持久化）。
- 托盘/任务栏小组件未实现，无需验证。

---

## 6. v0.6.1 修复记录（2027-01-02）

| 问题 | 原因 | 修复 |
|---|---|---|
| 播放器交互不响应鼠标 | 控件层 `ShowActivated=False`；播放窗口在前台时控件层未激活，WPF 忽略首次点击（只用于激活窗口） | `PlayerOverlay` 挂钩自身窗口消息：`WM_MOUSEMOVE/WM_NCHITTEST/WM_MOUSEACTIVATE` 时异步 `Activate()`，`WM_LBUTTONDOWN` 时同步激活；`PlayerWindow.ToggleFullscreen` 后调用 `EnsureActive()`。实测播放窗口在前台时单击“字幕”按钮一次即展开列表 |
| 部分主题字体看不见 | `AccentForeground` 原按亮度阈值 0.55 选黑白，Slate/Plum/Ember/Neon/Sunset 的 hot 为浅色但亮度<0.55 → 白字对比度仅 1.8–2.6；海报徽标硬编码白字在浅色主题 BadgeBg 上不可见 | `AccentForeground` 改为在 #0B0B0B / #FFFFFF 中取对比度更高者（WCAG 计算）；徽标文字改用 `TextPrimary` 资源。实测 Neon 选中分段深色字清晰、Pearl 4K 徽标可见 |
| 设置页右侧过于空旷 | 设置内容容器固定 `Width=900`、左对齐 | 去掉固定宽度与 MaxWidth，卡片与行随窗口铺满全宽 |
| 首选显卡需手填 | 原为 TextBox | 改为 ComboBox：`自动（由 mpv 选择）` + 注册表 `Control\Class\{4d36e968…}` 下各 `DriverDesc`；`SelectionChanged` 即时保存 `PreferredGpu`，旧手动值不在列表时追加保留 |

---

## 7. v0.6.2 列表过滤修复（2027-01-02）

- 媒体库列表请求 `item/list` 增加 `tags: {type:[...]}` 服务端过滤：电影 `["Movie"]`、剧集 `["TV"]`、动漫/混合 `["Movie","TV","Video"]`（不含 Season/Episode/Directory）。与官方 Web `tagsParams` 约定一致；混合库不取 Directory 是本客户端不支持目录导航的增量偏差。
- 实测：电影 603 / 剧集 52 / 动漫 30；剧集详情与 8 集选集正常；截图 `library-tv.png`、`library-anime.png`。
- 导航项焦点改为 1px Accent 圆角描边，去掉默认虚线焦点框。
