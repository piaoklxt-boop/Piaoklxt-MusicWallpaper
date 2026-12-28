# Changelog

## Unreleased — 1.7.16 candidate

- 切歌不再改写 Windows 两项菜单颜色，避免无关应用同步卡顿。保留窗口强调色、调色板、任务栏背景和歌词壁纸的更新。系统菜单颜色由 Windows 管理。

## 1.7.15 candidate

- 切歌仅改变强调色时，同步 Windows 配色并只通知任务栏与桌面宿主，避免要求全部应用重绘。只依赖完整主题刷新消息的第三方应用可能在下次自行刷新时才更新强调色。
- 应用明暗真正变化时，按顺序通知可见窗口。合并连续更新时保留明暗切换和原主题恢复请求。

## 1.7.14 candidate

- 任务栏下方使用音乐壁纸底部的实际背景色，保留任务栏透明度。只从现有播放器帧提取一个代表色，不复制歌词、进度或按钮，不影响主题取色。
- 暂时没有可靠背景色时保留本次捕获的上次有效值，首次等待时不绘制延伸色。

## 1.7.13 candidate

- 任务栏下方使用独立的纯色背景。移除底边采样深度，旧值不再生效，歌词、按钮和进度条不会被压缩到任务栏下方。
- 网易云优先使用歌词侧专辑配色。QQ 音乐使用深浅中性底色。任务栏主题和透明度仍独立设置。

## 1.7.12 candidate

- 普通应用、Word、Excel 和 PowerPoint 仅配色系统标题栏背景与边框。移除前景色层和正文区域探测，旧配置中的内容叠色开关不再生效。
- 自绘区域、正文、单元格和幻灯片保留原色。高对比度或系统不支持时跳过。关闭时尽量恢复原值，无法读取原值时恢复系统默认。

## 1.7.11 candidate

- 资源管理器地址栏、命令栏和任务栏直接在原生背景上配色，移除位于文字与图标上方的色层。导航和文件区启用亚克力时共享带色背景。
- 单色、渐变和炫彩复用播放器主题。原生组件不可用时不叠加颜色。普通应用和 Office 仍使用兼容显示层。

## 1.7.10 candidate

- 资源管理器顶部按实际明暗选择底色并限制亮度，深色文字保留实心笔画。顶部、导航和文件区减轻前景遮色，拖动期间仍保留亚克力。
- 普通应用、Office 和任务栏降低文字上方的叠色强度。炫彩通过更分明的色块保持动态效果。
- Windows 色板把播放器原色放回主强调色位置，分别校正浅色、深色强调文字的对比度。

- 控制器退出时停止接收新的后台控件读取，并为正在执行的访问留出最多 2.5 秒的收尾时间。

## 1.7.9 candidate

- QQ 音乐最小化时暂缓窗口操作，状态稳定后再恢复。窗口位置和样式不变时不再反复写入。
- 支持 QQ 音乐 22.92.3913.1215 的原生歌词高亮和明暗属性，保留 22.81 适配。首次打开歌词详情前若属性缺失，沿用上次确认值。
- 歌词页识别优先复核控件路径，失效时重新查找。主题通知按窗口线程分组发送，减少等待无响应窗口的时间。
- 新增候选版验证参数 --verify-capture，启动时跳过资源管理器插件加载和开机启动项写入，减少连续试装对桌面进程的干扰。

## 1.7.8 candidate

- 资源管理器拖动和缩放时保留亚克力模糊、透明度和主题配色。

## 1.7.7 candidate

- 文件资源管理器的顶部和导航栏在起拖和松手时保持配色，消除等待下一次动画刷新造成的原色闪现。

## 1.7.6 candidate

- 拖动或缩放文件资源管理器时，顶部和导航栏在窗口内部继续显示主题色与流动配色，松手后恢复原外观。

## 1.7.5 candidate

- 切换至已最小化的 QQ 音乐时，先恢复原窗口以取得首帧，切离时还原最小化状态。
- 首帧超时会正常退出。异步设置采集边框时，已经关闭的会话也可安全释放。

## 1.7.4 candidate

- 网易云歌词控件读取不全时，重新核对此前可见的歌词列表，立即停用旧点击区域。进入评论等已识别页面时正常撤下壁纸。
- 从托盘接入网易云歌词后，切换播放器或锁屏会还原原先的隐藏状态。手动打开原窗口仍会显示播放器。
- QQ 音乐与网易云的渲染器在后台启动。等待首帧期间托盘可操作，渲染器提前退出时及时恢复源窗口并安排重试。

## 1.7.3 candidate

- 修复网易云歌词控件读取变慢时，桌面壁纸反复退出、重新显示的问题。已接入的渲染器单独验证歌词页，过期的控件位置仍会停止接收点击。

## 1.7.2 candidate

- 修复网易云仍在歌词页、主窗口已隐藏时壁纸一直等待的问题。启用壁纸时可从隐藏的歌词页恢复捕获，隐藏的普通页面保持原状。
- 日志增加网易云重新显示和释放捕获的原因，便于区分窗口隐藏、歌词读取超时和已离开歌词页。

## 1.7.1 candidate

- 五项全局播放快捷键均可在播放器页自定义并查看当前生效组合。默认键冲突时尝试 Ctrl+Alt+Shift 组合；自定义冲突时保留原设置。
- 壁纸使用 Windows 热键注册，每次按下只派发一次。暂停壁纸时释放快捷键。操作日志新增全局播放命令及目标播放器。

## 1.7.0 candidate

- 控制面板集中设置单色、渐变和炫彩。单色与渐变可跟随当前播放器，或指定 QQ 音乐、网易云为配色来源。
- 网易云从原生歌词页的专辑封面控件定位资源，单色使用歌词侧的右色，渐变使用封面左右两色。保留上次有效配色。
- 壁纸运行时，Ctrl+Alt 加空格控制播放暂停，A/D 控制上下首，W/S 控制当前播放器音量。播放器页可关闭快捷键。

## 1.6.18 candidate

- 网易云歌词页能读到歌曲信息时，拖动进度条期间如果切歌，松手会取消旧歌曲的跳转。点击歌词时间标签时也会核对歌曲信息。

## 1.6.17 candidate

- 网易云桌面进度条优先读取原控件的播放百分比，包括 0% 和 100%。点按或拖动松手时，如网易云向 Windows 提供可跳转的媒体会话，就通过该会话定位。其余情况下沿用已确认的原生轨道，先移到目标再点按，改善连续跳转后的进度回显。

## 1.6.16 candidate

- 网易云桌面歌词上的音量按钮、滚轮和滑块优先读写播放器自身的音量。面板标明「网易云」或「Windows」，分别对应播放器音量和应用混音器音量。

## 1.6.15 candidate

- 网易云普通页面藏到托盘后，恢复同一窗口会保留原页面。重新启动播放器时仍可自动展开当前歌曲的歌词。

## 1.6.14 candidate

- 修复网易云拖动进度条时停住数秒，工具栏自动收起后松手偶尔无法跳转的问题。松手后重新识别同一窗口的原进度条，再提交一次跳转。原生轨道较细时，拖动预览的圆点也能完整显示。
- 工具栏动画中若短暂读不到歌词或普通页面的标记，控制器会再核对一次页面，避免误关歌词壁纸。

## 1.6.13 candidate

- 网易云停在普通页面或壁纸暂停时，也可从托盘「打开网易云原窗口」。可以恢复最小化或隐藏的原窗口，继续查看原页面。

## 1.6.12 candidate

- 修复网易云歌词工具栏偶尔在鼠标移入后已经显示、桌面却仍无法识别播放键和进度条的问题。鼠标移入一次再停住，也能等到原生工具栏出现。

## 1.6.11 candidate

- 网易云歌词页连续两次只显示歌词列表时，降低后台控件扫描频率。移入工具栏、滚动歌词或打开面板时仍按交互事件刷新。

## 1.6.10 candidate

- 网易云可选取色插件更新到 1.1.0。歌词工具栏隐藏后，只要页面中仍有唯一的播放键，单色和渐变单色即可随它的填充色更新。填充透明或存在多个无法区分的按钮时沿用上次确认的颜色。
- 控制面板随所选播放器显示相应的单色来源和回退规则。

## 1.6.9 candidate

- 从壁纸的样式面板切到「黑胶」布局时，桌面恢复 Windows 壁纸，网易云原窗口显示仍打开的样式面板。选择带歌词的布局后恢复歌词壁纸。

## 1.6.8 candidate

- 点击网易云桌面歌词左上角的收起箭头，可返回原版客户端普通页面。重新打开当前歌曲的歌词后，桌面壁纸恢复。

## 1.6.7 candidate

- 网易云桌面歌词支持打开原生「播放器样式」，滚动浏览并点击可见样式卡片。点面板外侧可返回歌词。

## 1.6.6 candidate

- 在网易云桌面歌词上滚动后，可点原版显示的「▶ 分:秒」，从该时间开始播放。点击时重新核对按钮和时间，防止滚动过程中跳到另一句。

## 1.6.5 candidate

- 点击网易云桌面播放顺序按钮，可直接选择列表循环、单曲循环、随机或顺序播放。按住 Shift 点击仍可快切到下一种模式。已在原版客户端逐一读回四种模式。

## 1.6.4 candidate

- 网易云桌面队列支持双击可见歌曲行开始播放。原版客户端的活动行标记验证了指定歌曲确实开始播放，单击仍选择歌曲行。

## 1.6.3 candidate

- 托盘的「壁纸播放器」增加「打开网易云原窗口」，可使用原生队列选歌、歌词设置和客户端专有功能。回到其他窗口后继续显示歌词壁纸。
- 桌面队列只调用已确认的行选择动作。双击任意行直接播放在当前客户端未通过验收。

## 1.6.2 candidate

- 网易云桌面播放列表支持选择可见歌曲行和滚动。音质面板支持原版选项，更多菜单由原生窗口接收输入。
- 点击评论入口时恢复网易云窗口。在歌曲详情内滚到评论区或最小化时，按歌词列表在当前视口中的实际可见范围判断是否显示壁纸。

## 1.6.1 candidate

- 增加网易云最小化接管、页面结构变化通知、进度拖动松手提交与独立的播放键颜色缓存。
- 附带可选的按钮填充色插件，由用户在兼容的播放器插件宿主中启用。

## 1.6.0 candidate

- 控制面板和托盘可手动选择 QQ 音乐或网易云音乐。网易云退出时回到 Windows 桌面，重新打开后等待可识别的歌词详情页。
- 网易云歌词页通过原版客户端的无障碍控件识别。可从托盘使用无障碍参数打开已退出的网易云；所用控件、取色条件和实测范围见 [网易云音乐接入与验收](docs/netease-support.md)。
- 重复打开程序会显示现有控制面板。

## 1.5.3 candidate

- 关于作者、中英文说明和 Windows 文件属性统一显示 Piaoklxt。

- 浅色配色优先提亮原色，保留单色和炫彩的颜色差异。
- 控制面板改为左侧分类导航。QQ 音乐页新增默认开启的「仅在歌词界面配色」，同时控制普通窗口与桌面镜像。

## 1.5.2 candidate

- 修复 QQ 音乐普通主窗口没有配色的问题：兼容自绘边框及页面／皮肤切换后的窗口样式，仍排除工具窗口、子窗口和附属弹窗。
- 暂停桌面壁纸后，QQ 音乐普通窗口继续跟随统一主题；其他应用与系统配色照常恢复。关闭 QQ 配色、主题总开关或退出程序才清除 QQ 主窗口色层。

- QQ 音乐跟随统一主题：单色、暖色／冷色／全色炫彩、渐变及明暗与其他应用同步。控制面板保留独立开关和 0–45% 强度，默认 22%。
- 修正 1.5.0 本地候选版误将 QQ 音乐锁定为自身高亮色的问题。流动主题复用其他应用正在显示的同一张 64×40 颜色图，避免只取一个代表色或动画相位不同。
- 桌面色层使用 GPU 合成，不增加屏幕捕获或原生控件注入。色层覆盖封面与文字，不回写皮肤或控件属性；渲染器忙碌时有超时和重试间隔，保护外观工作线程。

- 修复桌面文件拖动期间仍向 QQ 音乐转发悬停移动的问题：按住鼠标键时，非播放器自有手势的移动与滚轮留给 Windows；松开后恢复悬停。保留播放器进度拖动和已接管的原生控件手势。
- 回归通过自有离屏窗口执行真实输入处理路径，不移动用户文件；桌面多文件实际拖放仍需用户实机确认。
- Keep Windows-owned file drags separate from QQ Music hover/wheel forwarding, while preserving owned seek and native gestures. Live multi-file drag acceptance is separate from offscreen regression coverage.

## 1.4.0 - 2026-11-15

### 新增与改进

- 自动将 QQ 音乐源窗口固定到所有虚拟桌面，播放器重开或窗口更换后重新检查；仍共用一套捕获与渲染。
- 集成文件夹大小组件，在资源管理器原生“大小”列显示结果，提供独立开关。单个低优先级线程后台计算并缓存，不在属性查询线程递归扫描。

- 播放／暂停、上一首、下一首优先直接调用 QQ 音乐媒体会话；语义按钮与菜单尝试原生 MSAA 动作。进度请求先检查媒体会话能力；不支持的功能明确记录并保留兼容路径，已发送但结果不确定的命令不补发点击。UIA 的“返回成功但实际无动作”路径不启用。
- 增加独立的原色／浅色／深色配色效果，可与全部单色、渐变及炫彩组合并提供预览，不强制改变 Windows 黑白主题。
- 默认将配色扩展到其他普通应用主窗口，提供独立开关和颜色强度。任务栏配色不再依赖亚克力开关；Office、资源管理器、任务栏和其他应用分别控制。
- 增强炫彩的饱和度、深浅对比和移动幅度，减少多色混合导致的灰色区域；资源管理器的流动色彩显示更明显。
- 增加“渐变单色”：以播放／暂停键为基色，保持同一色相，亮度在 30%–100% 间形成流动渐变。
- 控制面板分为主题配色、资源管理器、任务栏、Office 和其他应用；壁纸底边延伸及采样深度归入任务栏页。增加动态配色预览，修复大字体下控件重叠和百分比折行。
- 将桌面交互扩展到 QQ 音乐整窗内暴露的导航容器、列表项、链接和编辑框；点击与调用保留同一份控件快照，页面切换后主动刷新。
- 深层控件扫描增加节点预算，过滤不可见祖先下的旧页面和禁用控件。可编辑控件支持中文输入法和 Enter 提交，写入前重新核对控件身份；输入内容不进入操作日志。
- 普通页面弹窗仅在窗口归属和标题与触发控件一致时接入已有弹窗生命周期；不推测未知窗口。
- 控制面板增加任务栏亚克力开关、透明度、底边延伸及采样深度。底边延伸复用捕获纹理，上方画面比例与输入映射保持不变。
- 增加中性亚克力、暖色炫彩、冷色炫彩和全色炫彩配色；炫彩在同一区域内持续移动、融合多种颜色，系统强调色保持稳定。原有顶部、侧栏、文件区开关保持独立。
- 新增 Word、Excel、PowerPoint 显示取色与炫彩渲染；控制面板提供应用独立开关、界面／内容区域开关及颜色强度。显示层不修改文件内容、格式或打印颜色，暂停壁纸时移除。
- 单色与渐变单色直接读取 QQ 音乐歌词页共享高亮色属性；播放键隐藏时仍能同步配色，自动明暗依据歌词页原生文字配色判断。

### 修复

- 暂停或结束壁纸会话后，未完成的旧属性读取不再覆盖已确认颜色；磁盘保存放在会话锁外。颜色缓存临时写入失败后，即使颜色不变也会重试保存，并合并重复失败日志。
- 删除主题色同步中的截图、像素取色与淡出过滤，改为只读歌词页 `SV_HighlightColor` 属性。属性确认后保存并跨重启沿用；旧画面采样缓存不再使用。读取失败或 QQ 音乐版本未经验证时保留上次属性色，不回退到画面取色。

- 资源管理器拖动／缩放期间暂用同色不透明背景，结束后恢复当前亚克力设置；不再在移动过程中持续实时采样模糊背景。关闭外观或销毁窗口时解除拖动处理。

- 系统主题通知改为合并后台发送，限制单个接收窗口等待时间；取色最多保留一个后台请求，慢渲染器不再占住设置锁或动画线程。重复应用相同颜色不再重复广播，日志记录外观应用阶段。
- 修复配色深浅同时强制系统明暗、开启强调色强制深色任务栏的耦合。自动明暗读取歌词页原生文字配色，不再依据炫彩代表色推断黑白主题。
- 任务栏色层在关闭亚克力后仍遵循透明度滑块，完全透明时正确隐藏。
- 修复拖动／缩放窗口时独立色层滞后：交互移动期间隐藏色层，结束后按新位置与区域恢复；位置事件立即撤下旧位置色框。
- 外观设置改为原地更新有变化的模块，不再每次卸载、重启整个外观运行时；仅改变底边延伸时不触发原生 XAML 重载。
- 修正资源管理器外观组件中 XAML 回调清理的对象生命周期：保留旧监听器至回调线程完成清理屏障，再释放并重新订阅。
- 设置应用期间检测桌面宿主丢失或替换，回滚本次配置并向控制面板报告失败，避免外观进程仍存活就误报成功。
- 修复 Explorer 重建桌面后，壁纸渲染进程仍存活但窗口已消失时无法恢复的问题。

### 验证边界

- 实机曾在点击歌词翻译“译”后发生 QQMusic.dll 访问冲突；恢复后未稳定复现，根因尚未确认，本版不声称已修复。
- 文件夹大小首次计算大目录可能较慢；内存缓存到期后先显示旧值并后台刷新，Explorer 重启会清空缓存。网络／可移动路径、目录链接和无法完整读取的目录有限制，详情见 `docs/desktop-pinning-and-folder-sizes.md`。
- 自动跨桌面固定使用能力探测的 Shell 接口，Windows 更新后仍需验证兼容性。原生歌词颜色读取仅支持已验证的 QQ 音乐模块版本，失败时保留最后确认的颜色。

- 控件覆盖取决于 QQ 音乐实际暴露的无障碍信息；未暴露的自绘控件、无法证实归属的弹窗不会被猜测点击。搜索提交依赖控件支持 MSAA 值写入。
- 任务栏扩展针对已有的主屏幕壁纸区域；亚克力依赖 Windows 11 的 XAML 任务栏。任务栏亚克力默认关闭，独立主题色层默认开启。
- 设置应用后的桌面健康观察为有界检查，不能证明所有第三方 XAML 路径永久稳定。
- Office 区域识别依赖实际窗口和无障碍信息；PowerPoint 另支持通过只读对象模型识别活动普通／幻灯片视图中的完整画布。无法确认区域时，单独渲染界面或内容的模式暂不着色；界面与内容同时开启不依赖区域识别。尚未验证所有 Office 版本、缩放和多屏组合。

### English

- Automatically pin replacement QQ Music source windows across virtual desktops while sharing one renderer.
- Display folder sizes in Explorer’s native Size column using a low-priority asynchronous worker and an independent switch.
- Prefer native media commands and read the lyric highlight property directly; preserve unsupported compatibility paths and never repeat uncertain commands.
- Add ordinary-app and Office tint, vivid palettes, single-hue gradients and independent tone controls; improve drag and theme-update responsiveness.
- Known issue: one QQMusic.dll access violation followed a lyric-translation click; the cause is unconfirmed and is not claimed fixed.

- Broaden semantic routing to exposed application navigation, list, link and edit controls; preserve hit snapshots and exclude inactive-page descendants.
- Add verified text editing and semantically identified owned dialogs without focusing the parked source.
- Add opt-in taskbar acrylic and GPU bottom-edge extension, plus shared neutral/warm/cool/full-spectrum accent palettes. Primary-monitor rendering and existing Explorer region switches remain in place.
- Coverage remains bounded by provider-exposed controls and verified popup ownership; this is not a claim of exhaustive QQ Music compatibility.

## 1.3.0 - 2026-11-09

本版汇总自 v1.2.1 以来的改动；此前 1.2.2–1.2.6 为开发候选版本，未单独发布。

### 新增

- 增加原生外观控制面板，可从托盘菜单或双击托盘图标打开；主题同步、任务栏配色及应用明暗使用明确的开关。
- 文件资源管理器支持外观总开关、亚克力透明度、底色亮度、独立的文件区域与左侧导航栏亚克力开关，以及顶部主题色／深灰／亚克力模式和主题色强度。设置后台应用并独立保存，升级组件后仍保留。
- 增加自动本地操作日志，记录面板打开、设置变更、桌面操作结果和耗时；后台有界写入，每份约 2 MiB，保留当前文件及两份旧文件，不自动上传。
- 托盘下方提供最近 32 次路由交互的手动诊断导出；仅包含控件类别、请求代次、耗时及结果代码。

### 改进

- 合并启用／暂停动态壁纸与恢复 QQ 音乐窗口入口，移除手动交互恢复菜单；主题同步配置集中到控制面板。
- 原生弹窗与评论统一管理发现、呈现、输入边界和关闭。新点击、窗口变化或隐藏会取消过期请求；无法确认的窗口不接管。
- 文件区与预览区可使用较浅的中性灰亚克力；关闭侧栏亚克力时使用地址栏、命令栏的最终颜色。标签栏与右上角窗口按钮保留原生外观。

### 修复

- 修复隐藏翻译控件与伴唱入口共用位置时抢占点击，以及独立弹窗被错误投影到桌面空白区域的问题。
- 识别无标题伴唱面板及皮肤盒子，恢复其桌面呈现；复用面板与延迟布局采用有时限的位置校正，移动时同步输入边界，隐藏后不会重新显示。
- HQ 品质弹窗保留其与语义启动器之间的原生相对位置，避免箭头指向旁边的按钮。
- 弹窗定位后请求面板及子窗口重绘，处理窗口已可见但画面没有刷新的情况。
- 修复侧栏深色背景不响应亚克力开关、条目行透明度不一致，以及顶部背景遮住关闭／最小化／最大化按钮的问题。
- 控制面板再次打开时重新显示隐藏窗口，保留未应用的设置；首次显示也检查实际可见状态。
- 鼠标钩子异常时放行输入，错误延后记录；桌面图标命中改为后台读取控件边界，钩子只访问缓存。
- 源窗口缓存复核进程身份；进程退出或不可访问时安全跳过。滚轮映射或投递失败时放行原生输入。

### 验证与诊断

- 五套回归与播放模式契约检查通过，其中控制器回归 86 项；另有原生 GDI 颜色与透明度测试，覆盖文件区域和侧栏开关隔离。
- 操作日志采用有界后台队列与文件轮换，不在输入回调中同步写磁盘。操作日志和手动导出不记录歌曲、歌词、账号、窗口原文、路径或截图。
- 自动测试使用自有窗口及合成图像，不代替全部 QQ 音乐版本、皮肤和显示配置的实机验收。

### 已知问题

- 测试中收到整体退出及捕获启动失败的反馈，原因尚未定位，本版不包含该问题的专项修复。
- QQ 音乐更新或更换皮肤后，个别原生面板的识别规则仍可能需要调整；文件区域开关的新实机效果仍需继续验证。

### English

- Add a native appearance control panel with persistent theme, Explorer opacity, tint, independent file-area/navigation acrylic switches, and header settings.
- Consolidate wallpaper/restore tray actions and move manual diagnostic export to the lower menu group.
- Unify native popup and comment lifecycles; handle untitled accompaniment/style panels, shared panels and delayed layout without reopening dismissed windows.
- Preserve quality-popup alignment, repaint restored panels, and reject hidden shared-slot controls and stale window owners.
- Keep native caption controls visible, fix navigation alpha, and restore hidden control-panel windows on explicit open requests.
- Move desktop icon discovery off the input hook, contain callback failures, tolerate process exit, and release failed wheel forwarding.
- Persist bounded asynchronous operation logs locally, without content text or automatic uploads.
- Validate with five regression suites, 86 controller checks, the playback-mode contract and native GDI tests. A reported overall exit/capture-start failure remains unresolved; automated checks do not establish full live compatibility.

## 1.2.1 - 2026-11-01

### 修复

- 桌面进度条拖动时提供即时、鼠标穿透的视觉预览，仍在松手时只提交一次实际跳转。
- 拖动预览使用细轨道和小滑块，并从轨道周围重建当前皮肤背景，避免固定深色矩形遮挡与双滑块。
- 评论入口缓存未命中时进行有时限的后台语义核对，通用控件路径也会正确打开评论附件窗口；移动中产生的过期控件树不会发布。
- 评论入口的命中与调用统一选择当前播放栏，避免重复控件树仍把点击发往旧播放栏。
- 重复维护未移动的源窗口时保留控件缓存刷新计时；实际移动或恢复窗口时仍立即使缓存失效。
- 鼠标钩子已报告当前位置时，不再因维护轮询延迟而误判需要重装。其他回调缺口仍保留恢复机制；日志明确区分观测与未确认的超时原因。

### 验证与诊断

- 新增使用测试进程自有屏幕外窗口的控制器回归，验证真实消息投递和窗口维护逻辑；测试不操作用户的 QQ 音乐或桌面。
- 新增鼠标钩子监测回归，并在 CI 打包前执行全部回归和播放模式契约检查。
- 五个测试项目覆盖输入策略、评论语义解析、窗口维护、钩子监测及进度预览；预览测试使用合成深浅背景验证样式，不操作真实播放器。
- `--diagnostics` 可每 30 秒记录本地输入回调计数、耗时及控件扫描次数，不记录光标坐标，不上传数据。

### English

- Show a non-activating, pointer-transparent timeline preview while dragging, while still committing one actual seek on release.
- Blend the slim preview track and smaller thumb into the current player skin by reconstructing the surrounding background instead of drawing a fixed dark panel.
- Resolve an initially missed comment click through a bounded semantic probe and cancel stale requests; reject control snapshots captured across source movement.
- Resolve comment hit testing and invocation through the same active player-bar selector.
- Preserve the accessibility refresh deadline during unchanged source maintenance, while invalidating after real movement or recovery.
- Avoid reinstalling a healthy mouse hook when a delayed poll observes an already-delivered cursor position. Other callback gaps retain recovery and neutral diagnostic wording.
- Add controller message-dispatch and source-maintenance regressions using process-owned offscreen windows, plus watchdog regressions, and run all suites before CI packaging.
- Add optional local `--diagnostics` summaries without recording cursor coordinates or sending telemetry.

## 1.2.0 - 2026-11-01

### 中文更新说明

#### 新增

- 支持在桌面单击或拖动进度条。轨道由 QQ 音乐公开的当前时长与总时长控件实时推导，拖动时真实光标保持可见且可移动，松手时只提交一次跳转。
- 支持点击歌词时间标签跳转到对应播放位置。
- 支持打开 QQ 音乐独立的原生评论窗口，并可在窗口内点击、滚动；点击桌面空白处会收起评论窗口，主播放器继续停留在桌面后方。
- 翻译、伴奏、皮肤、音质、音效、更多菜单、播放列表和评论入口统一通过 QQ 音乐公开的语义控件及其实时边界路由。
- 新增桌面输入策略回归测试，覆盖控件重叠、进度拖动、歌词跳转、弹窗归属、滚轮路由、关闭行为、重复控件树和缓存刷新。

#### 修复

- 修复播放键命中范围过大并覆盖进度条的问题；未发现语义控件时不再猜测固定屏幕位置。
- 修复进度拖动时光标冻结、音乐连续加速跳转、按下即跳转、松手后仍未到达目标等问题。
- 修复评论窗口弹到屏幕外、被主界面覆盖、触发任务栏提醒、无法滚动或点击空白处不能收起的问题。
- 修复评论、伴奏、音质、音效、皮肤、更多菜单和播放列表弹出缓慢或点击失效，以及滚动评论时误滚歌词的问题。
- 修复临时界面关闭逻辑向 QQ 音乐主表面发送 Escape，导致播放器返回首页的问题。
- 修复播放顺序入口与已展开菜单选项共用控件边界时选错目标的问题；随机、顺序、单曲循环和列表循环继续使用明确的原生模式值。
- 修复 QQ 音乐窗口恢复、最大化或移动后沿用旧控件映射的问题。
- 修复 QQ 音乐控件树同时保留两套底部播放栏时，旧播放栏抢占评论入口的问题。
- 降低主控件树重复扫描频率；原生弹窗打开期间直接复用其控件表面，减少交互迟钝。

### English

#### Added

- Click or drag the desktop timeline. Its bounds are derived from QQ Music's exposed current/total-time controls; the real cursor remains responsive and one seek is committed on release.
- Seek directly from exposed lyric timestamps.
- Open QQ Music's separate native comment window, interact and scroll inside it, then dismiss it with a blank desktop click while the main player remains behind the desktop.
- Route translation, accompaniment, player style, quality, effects, more-menu, playlist, and comment actions through exposed semantic controls and their live bounds.
- Add desktop-input regression coverage for overlap, progress dragging, lyric seeking, popup ownership, wheel routing, dismissal, duplicate accessibility trees, and cache refresh.

#### Fixed

- Removed the oversized play target that covered the timeline; missing semantic controls no longer fall back to guessed fixed screen positions.
- Fixed frozen cursor movement, repeated audible seeks, seek-on-press, and incorrect release targets during progress dragging.
- Fixed comment windows appearing offscreen, losing z-order, flashing the taskbar, rejecting wheel input, or remaining open after a blank click.
- Fixed slow or inert native surfaces for comments, accompaniment, quality, effects, player style, more-menu, and playlist, including wheel events leaking into lyrics.
- Prevented transient dismissal on QQ Music's main surface from navigating back to the home page.
- Fixed playback-order launcher selection when expanded menu choices share accessibility bounds; shuffle, sequential, single-repeat, and list-repeat retain explicit native values.
- Invalidated cached control mappings after source-window recovery, maximization, or movement.
- Selected the active player bar when QQ Music retains duplicate bottom bars in its accessibility tree.
- Reduced repeated main-tree scans and reused the active popup control surface to remove interaction lag.

## 1.1.0 - 2026-10-20

### 中文更新说明

#### 主要更新

- 项目、程序、设置目录和发布包统一更名为 Piaoklxt-MusicWallpaper。
- QQ 音乐画面可持续渲染到桌面，同时保持桌面图标、左右键、文件重命名、拖动和歌词滚动可用。
- 新增稳定的桌面音量与播放顺序弹窗；播放顺序使用 QQ 音乐明确的原生模式值，一次操作只发送一次命令。
- 集成精简的文件资源管理器着色运行时，便携版无需单独安装 Windhawk。
- 新增系统配色保存与恢复、QQ 音乐自动查找和启动、单一托盘入口、检查更新与作者信息。
- 提供自包含 Windows x64 压缩包，完整解压后即可运行。

#### 次要限制

- 点击桌面歌词时间标签暂时不能跳转，但歌词滚动正常。
- 评论面板属于 QQ 音乐独立原生界面，桌面入口暂不启用。
- Windows 10 支持仍处于实验阶段；内置资源管理器着色主要面向 Windows 11。

### English

#### Main improvements

- Rename the project and repository to Piaoklxt-MusicWallpaper.
- Keep QQ Music rendered and interactive on the desktop while its source window remains outside the visible workspace.
- Preserve normal desktop use: icons, filename editing, left/right clicks, pointer movement, drag operations, and lyric scrolling continue to work.
- Add stable desktop overlays for volume and playback order. Playback-order choices now use QQ Music's explicit native mode values instead of repeated simulated clicks.
- Synchronize the taskbar, supported application chrome, and File Explorer accent colors without requiring a separate Windhawk installation.
- Save the user's Windows colors when rendering starts and restore them when rendering stops or the application exits.
- Detect and open QQ Music automatically, while retaining manual re-detection and executable selection.
- Ship as a self-contained Windows x64 ZIP with startup control, update checks, one tray icon, and author information.

#### Secondary limitations

- Clicking a lyric timestamp on the rendered desktop does not seek playback; ordinary lyric scrolling still works.
- QQ Music's native comment panel is disabled on the wallpaper because it is a separate surface that cannot be mirrored reliably.
- Windows 10 support remains experimental, and the bundled Explorer coloring targets Windows 11.

## 1.0.0 - 2026-10-18

### 中文

- 首次实现将 QQ 音乐主窗口镜像为可交互的 Windows 桌面壁纸。
- 保持桌面图标可用，并支持系统强调色与资源管理器顶部配色同步。
- 增加 QQ 音乐自动/手动检测、开机自启、GitHub 更新检查和便携式 Windows x64 发布包。

### English

- Mirror the QQ Music main window as an interactive Windows desktop wallpaper.
- Keep desktop icons usable while the wallpaper is active.
- Synchronize Windows accent and Explorer chrome colors with the current QQ Music page.
- Add automatic and manual QQ Music discovery.
- Add startup control, automatic GitHub release checks, and a manual update command in the tray menu.
- Store settings and logs under the current user's local application data folder.
- Ship a self-contained Windows x64 portable ZIP with Chinese and English UI text.
