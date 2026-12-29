# CleanC — 通用 Windows 清理工具

便携式清理工具，单个原生 exe（C# WinForms，.NET Framework 4.x，系统自带无需安装）。左侧导航 + 右侧内容，共六个页面：

| 页面 | 作用 |
| --- | --- |
| **垃圾清理** | 通用规则目录：125 条规则、9 个类别；按「安全 / 注意 / 谨慎」标注风险，默认只勾选安全项；支持搜索、按类别勾选、扫描体积、清理。支持**清理通用化**：工具栏下「文件年龄」下拉（不限 / 1 / 3 / 7 / 14 / 30 / 60 / 90 天前，只对 `clear` / `files` / `delete` 这类逐文件规则生效，选择会记住；改动后旧测量值清空，需要重新扫描）；「清理前创建系统还原点」复选框（本机系统保护未开启时置灰并说明不可用；勾选后清理前建还原点，创建失败只在日志与完成提示里注明，不中止清理）；「明细预览…」或双击某行在后台统计该规则此刻会删的文件（按大小倒序最多列出 500 条：大小 / 修改时间 / 路径，头部显示总数、合计大小与年龄筛选说明）；扫描与清理都在后台线程执行，窗口保持响应、进度条与状态栏实时刷新，清理期间禁用按钮与勾选防重入；清理日志记录 `[age] minAgeDays=…` 与 `[restore point]` 结果。 |
| **着色器缓存** | 独立板块：驱动着色器缓存（NVIDIA / AMD / Intel / D3DSCache）与游戏缓存。支持**清理**与**迁移**（复制 → 校验 → 改名 → 建 junction → 走一遍验证 → 删副本，任一步失败回滚）；扫描、清理与迁移都在后台线程执行，窗口不冻结。 |
| **软件与数据** | 识别本机已安装软件（卸载注册表 + 可选商店应用），列表与详情显示程序图标（注册表 `DisplayIcon` → 安装目录主程序 → 系统图标兜底）；匹配 `profiles.json` 中的软件档案。详情分「缓存清理 / 数据迁移」两个标签，工具栏可勾选「只看已迁移」筛选出数据目录已是 junction 的软件。迁移页支持**撤回迁移**：勾选已联接的数据目录或程序安装目录（如 `C:\Program Files\...`）后点「撤回迁移…」，会先把目标数据复制回原路径并校验，再用真实目录替换 junction，最后删除目标副本（任一步失败保留原迁移状态，不会丢数据）；目录内的嵌套符号链接会随迁移/撤回一起保留并在新位置重建。支持**卸载增强**：列表可按住 Ctrl / Shift 多选后「批量卸载…」（逐个运行卸载程序并汇总残留一次确认）；「卸载软件…」调用软件自带卸载程序，卸载前先记录快照（4 个卸载注册表视图的键集合 + AppData / ProgramData / 桌面 / 开始菜单等根目录子项，并把该软件的卸载登记项导出到 `backups\uninstall-<时间>-<名称>-key.reg`，快照 JSON 存 `backups\uninstall-snapshots\`），卸载结束后按规则 + 快照差分扫描残留——卸载前已有、卸载后仍在的目录与快捷方式标为「快照匹配」，与该软件登记在同一安装目录下的其它卸载项标为「同目录登记项」（默认不勾），由你勾选后清理（文件移入回收站，注册表项先备份到 `backups\` 再删除）。卸载程序缺失或损坏的软件可用「强制清理…」：不运行卸载程序，直接把它自己的卸载登记项与相关残留列出来确认清理。与垃圾清理页重复的通用缓存已在档案中用 `chromiumSkip` / 去除重复项处理，不会在两个页面重复清理。没有档案的软件走通用推断（按名称匹配 AppData/Documents 目录）。软件列表加载、缓存扫描与清理、迁移、撤回迁移、卸载（含批量卸载）与强制清理全部在后台线程执行，窗口保持响应、进度条实时刷新。 |
| **其他盘清理** | 选择非系统盘：查看顶层文件夹及大小；把 `category = otherdrive` 的通用规则模板（`@DRIVE@` 占位符）套用到所选盘；扫描与清理在后台线程执行，窗口不冻结。 |
| **驱动包管理** | 列出第三方（OEM）驱动包（`pnputil /enum-drivers`）：发布名 / 原始 INF / 提供程序 / 类别 / 版本 / 日期 / 大小 / 状态（使用中、有设备绑定（未启动）、未使用、启动关键类、旧版本），支持搜索与「只看未使用」（只选没有任何设备绑定的包）。勾选后可**导出备份**（`/export-driver`）或**删除**（`/delete-driver`，使用中或仍绑定设备的包需显式允许强制删除；默认先导出备份到 `backups\drivers\<时间戳>\`，备份失败的包不删；系统保护开启时默认删除前再用 `Checkpoint-Computer` 创建系统还原点）；**从备份恢复**（`/add-driver *.inf /install`）或**安装驱动**（任选一个 `.inf` 文件，`/add-driver <file.inf> /install`）。启动关键类（SCSIAdapter / HDC / Volume / VolumeSnapshot）禁止删除。旧的实验性 `sys-driverstore` 清理规则已移除，驱动包统一在此页管理。枚举、导出、删除、恢复与安装都在后台线程执行：切入页面先显示界面再后台填充列表，操作期间窗口保持响应、进度条逐包刷新。 |
| **设置** | 主题（跟随系统 / 浅色 / 深色）、显示已停用规则、包含商店应用、以管理员重启、打开日志与报告、关于；**自动清理计划任务**：状态行 +「计划任务…」对话框，可选频率（每天 / 每周一至周日）、时间、清理范围（仅安全默认项 / 安全 + 注意项 / 全部）、文件年龄，实时显示将写入任务的命令行；可创建 / 更新、删除、立即运行一次，并显示下次运行时间。任务名 `CleanC-AutoClean`，以当前用户最高权限运行（仅当前用户登录时），使用电池也执行、错过后开机补跑、4 小时上限，实际执行 `CleanC.exe -AutoClean -Tier N [-Age N]`。**更新检查与自动更新**：启动时自动检查 GitHub 最新 Release（可在设置关闭），发现新版本时在左侧栏显示可点击链接，也可在设置页手动「检查更新」。点击「立即更新」（或侧栏链接并确认）后会下载 `CleanC-<tag>-dist.zip`，校验大小与 GitHub 提供的 sha256 摘要后解压到临时目录，再由新版本 exe 以 `-ApplyUpdate` 模式等待旧进程退出、备份原目录到 `%LOCALAPPDATA%\CleanC\backup\`、覆盖程序文件并重启；`settings.json`、日志等用户文件保留，失败会回滚原版本。也可以在设置页打开 GitHub 发布页手动下载。 |

## 界面响应性

所有耗时操作都在后台线程执行，界面线程只负责绘制、弹确认框和回填结果，因此卸载、清理、迁移和驱动包操作期间窗口始终可以重绘、拖动和切换：

- `src\UiAsync.cs`：`UiAsync.Run(form, work, onError)` 在后台线程运行任务，`UiAsync.Post(form, action)` 用 `BeginInvoke` 把进度、状态与结果写回界面（窗体已销毁时静默丢弃）。
- 后台线程不直接访问控件：需要的值（列表项路径、规则对象、`a.Form.Handle` 等）先在界面线程取成局部变量再传入；完成后的刷新、弹窗、重建列表统一在 `Post` 的回调里做。
- 每页一个忙碌标志（清理页 `running`、软件页 `appBusy` / `appsLoading`、着色器页 `shaderBusy`、其他盘页 `driveBusy`、驱动包页 `busy`），由 `UpdateBusyState()` / `RefreshAppButtons()` / `UpdateShaderBusy()` / `UpdateDriveBusy()` / `SetBusy()` 统一计算按钮、列表与勾选的可用状态，防止操作进行中重入。
- 软件列表与驱动包枚举带代次号，过期结果自动丢弃；卸载后注册表项消失，再在后台等最多 8 秒稳定；卸载器等待在后台每 120 ms 轮询一次并结合子进程活动判定（上限 15 分钟）。
- 不再用 `Application.DoEvents()` 循环或界面线程 `Thread.Sleep` 轮询换取“响应性”（只有自检截图流程与软件页筛选切换保留 `DoEvents`）。

## 界面截图

![垃圾清理页面](screenshots/cleanup.png)

| 着色器缓存 | 软件与数据 |
| --- | --- |
| ![着色器缓存](screenshots/shader-cache.png) | ![软件与数据](screenshots/software.png) |

| 其他盘清理 | 驱动包管理 |
| --- | --- |
| ![其他盘清理](screenshots/other-drives.png) | ![驱动包管理](screenshots/driver-packages.png) |

| 设置 |
| --- |
| ![设置](screenshots/settings.png) |

> 深色主题，Windows 11 150% 缩放下的实际窗口截图（垃圾清理页点了「扫描」后的状态）。

## 快速开始

不想 clone 仓库的话，直接到 [Releases](https://github.com/shangyujingkun-a11y/CleanC/releases/latest) 下载 `CleanC-<version>-dist.zip`，解压即用。

从源码运行：双击 `dist\CleanC.exe`（会请求管理员权限），或双击项目根目录的 `CleanC-GUI.cmd`（内部就是启动 dist 里的 exe）。

启动耗时（本机实测，到窗口可见为止）：**约 1.1 秒**。同功能的旧 PowerShell 版（ps2exe 打包）是 3.5 秒——其中约 1.7 秒是 PowerShell 5.1 宿主装载，换成原生 C# 后这段消失。剩下的是系统本身的下限：GDI+/字体初始化约 0.26 s、WinForms 窗体创建约 0.2 s、控件显示与首帧约 0.2 s、读取并解析 JSON 约 0.06 s。exe 自检（`selftest.flag`）内部耗时约 134 ms（旧版约 1170 ms）。

命令行（PowerShell 实现，与 GUI 读取同一套规则 / 档案 / 着色器 JSON）：

```powershell
# 空跑：只统计默认（安全）项，不删除
powershell -NoProfile -ExecutionPolicy Bypass -File CleanC.ps1

# 真正清理默认（安全）项
powershell -NoProfile -ExecutionPolicy Bypass -File CleanC.ps1 -Apply

# 加上「注意」和「谨慎」项
powershell -NoProfile -ExecutionPolicy Bypass -File CleanC.ps1 -Apply -All

# 只跑某些类别
powershell -NoProfile -ExecutionPolicy Bypass -File CleanC.ps1 -Apply -Category browser,dev

# 查看规则 / 着色器项
powershell -NoProfile -ExecutionPolicy Bypass -File CleanC.ps1 -List
powershell -NoProfile -ExecutionPolicy Bypass -File CleanC.ps1 -ListShaders
```

其他参数：`-Quiet`、`-Root <目录>`、`-Log <文件>`。
旧版 `-Tier 1 / 1,2 / 3` 仍然接受并映射：`1` = 安全默认，`2` = 再加「注意」，`3` = 再加「谨慎」。`clean-dryrun.cmd` / `clean-apply.cmd` 两个双击脚本就是简化的命令行入口。

`dist\CleanC.exe` 自身也支持无界面自动清理（计划任务调用的就是它）：

```text
CleanC.exe -AutoClean -Tier 2 -Age 7
```

`-Tier`：`1` = 仅安全默认项，`2` = 安全 + 注意项，`3` = 全部；`-Age N`（可选，N>0）只清理 N 天前的文件。结果追加到 `clean-log.txt`，并写一份 `reports\autoclean-<时间>.txt`；退出码 `0` 成功、`2` 异常、`3` 无可清理规则。

## 项目文件

| 文件 | 说明 |
| --- | --- |
| `src\*.cs` | **GUI 源码**（C# 5 / WinForms，用系统自带的 .NET Framework `csc.exe` 编译）：`Program.cs` 入口与自检、`App.cs` 主窗体（顶栏 / 侧边导航 / 状态栏 / 主题引擎 / 设置 / 更新检查调度）、`PageClean.cs` `PageShader.cs` `PageApps.cs` `PageDrives.cs` `PageDrivers.cs` `PageSettings.cs` 六个页面、`DriverStore.cs` 驱动包枚举/导出/删除/还原（pnputil 封装）、`Engine1.cs` + `Engine2.cs` + `Engine3.cs` 清理引擎（规则加载 / 安全校验 / 测量 / 清理 / 迁移与撤回 / 着色器 / 档案 / 已装软件 / 驱动器 / 卸载与残留清理）、`UpdateCheck.cs` GitHub Release 更新检查、`SelfUpdate.cs` 自动更新下载/校验/替换/回滚、`LeftoverDialog.cs` 卸载残留勾选对话框、`EngineAge.cs` 文件年龄过滤与明细枚举、`PreviewDialog.cs` 明细预览对话框、`ScheduleDialog.cs` + `SchedTask.cs` 计划任务对话框与 schtasks 封装、`AutoClean.cs` 无界面清理入口、`UiAsync.cs` 后台线程执行与回界面调度、`Model.cs` 数据类、`Json.cs` JSON 解析与写入、`Native.cs` Win32 互操作。编译进 `dist\CleanC.exe`。 |
| `CleanCEngine.ps1` | 命令行 `CleanC.ps1` 使用的共享库（点源使用）：规则加载/校验、测量、清理、回收站/DISM/事件日志/还原点、目录迁移、着色器项、软件档案、软件识别、其他盘展开。GUI 用 `src\` 里的 C# 移植版，不再加载本文件。 |
| `rules.default.json` | 通用规则表（schema 2）：125 条，9 类别。 |
| `rules.local.json` | 本机专属规则（同格式，同 id 覆盖默认规则）。 |
| `profiles.json` | 软件档案（schema 1）：36 个软件（Chrome/Edge/Firefox/Steam/Epic/Battle.net/Ubisoft/EA 等）。 |
| `shaders.json` | 着色器缓存项（schema 1）：20 项，14 项可迁移。 |
| `ui-text.json` | 全部界面文字（UTF-8）。`.ps1` 里不写中文，文案一律放这里。 |
| `settings.json` | 运行时设置（主题、显示停用项、包含商店应用、着色器迁移目标、启动时自动检查 GitHub 更新 `autoUpdateCheck`、清理年龄 `cleanAgeDays`、清理前还原点 `cleanRestorePt`、计划任务 `schedFreq` / `schedTime` / `schedTier` / `schedAgeDays`），可删，会自动重建。 |
| `discover.ps1` | 只读扫描本机，生成 `rules.suggested.json`（全部 `enabled:false`，`category: discovered`）。 |
| `test-engine.ps1` | 只读冒烟测试：规则/档案/着色器加载、软件扫描、样本测量、保护路径回归。 |
| `check-project.ps1` | 只读自检：`.ps1` 语法 + **纯 ASCII 检查**（`*.ps1` 与 `src\*.cs`）、`dist` 与源文件哈希一致、Riot 账本 guard、exe 是否比 `src\*.cs` 新、引擎与数据加载。 |
| `build-exe.ps1` | 用 .NET Framework 自带的 `csc.exe` 把 `src\*.cs` 编译成 `dist\CleanC.exe`（嵌入图标、`requireAdministrator` manifest、文件版本），并把 JSON / 脚本 / 图标拷到 `dist\`。 |
| `update.ps1` | 一键：build → check →（`-Zip`）打发布包 →（`-Push`）提交推送。 |
| `verify-exe.ps1` | 启动 `dist\CleanC.exe -SelfTest` 并等待 `selftest-result.txt`。 |
| `make-zip.ps1` | 生成干净的 `CleanC-<version>-dist.zip`（去掉日志/设置/报告）。 |
| `CleanC.ico` | 软件图标（蓝底白色圆角 C + 金色清洁星芒；多尺寸 16–256）。`build-exe.ps1` 自动把它嵌进 exe，并拷一份到 `dist\` 供窗口/任务栏图标使用。生成脚本和配色说明在 `icon-src\`。 |
| `logo64.png` | 顶栏 logo（64px PNG，从 `CleanC.ico` 导出）。直接加载 PNG 比每次解析多尺寸 ico 快约 90 ms。 |
| `icon-src\` | 图标源文件（`gen_icon.py` / `build_ico.py`）+ 2048px 预览。 |
| `screenshots\` | README 里用的六张界面截图（深色主题，1748×1129）。打包时会一起拷进 `dist\`。 |
| `version.txt` | 版本号（打包、exe 文件版本与窗口标题用）。 |

## 规则字段（`rules.default.json` / `rules.local.json`）

```json
{
  "id": "browser-edge-cache",
  "category": "browser",
  "type": "clear",
  "path": "%LOCALAPPDATA%\\Microsoft\\Edge\\User Data\\*\\Cache",
  "filter": "",
  "recurse": false,
  "keep": 1,
  "desc": "Edge 网页缓存（所有配置文件）",
  "detail": "说明文字（右侧详情面板显示）",
  "risk": "safe",
  "enabled": true,
  "defaultCheck": true,
  "allowJunction": false,
  "allowOtherDrives": false
}
```

- `category`：`system`、`browser`、`apps`、`dev`、`launcher`、`residual`、`maintenance`、`privacy`、`otherdrive`（外加 `discover.ps1` 生成的 `discovered`）。
- `type`：`clear`（清空目录内容，保留目录）、`delete`（删目录本身）、`files`（按 `filter` 删文件，`keep` 保留最新 N 个）、`keepnewest`（同 `files` 语义，保留目录下最新版本）、`updater-scan`（递归找 `*-updater` 等目录）、`dism`、`recyclebin`、`raw-dir`、`eventlogs`、`restorepoints`、`flushdns`、`reg-mru`。
- `risk`：`safe`（默认勾选）/ `notice` / `caution`；`defaultCheck` 通常等于 `risk == safe`，可手工覆盖。
- `paths`：一条规则写多个路径时用 `paths` 数组代替 `path`。
- `@DRIVE@`：只在「其他盘清理」中展开为所选盘符（如 `D:\$Recycle.Bin`）。
- 占位符：`%LOCALAPPDATA%` `%APPDATA%` `%PROGRAMDATA%` `%WINDIR%` `%USERPROFILE%` `%ProgramFiles%` `%ProgramFiles(x86)%`，路径中可用 `*` 通配。
- 同名 `id` 时 `rules.local.json` 覆盖 `rules.default.json`（可用来改 `enabled` 或参数）。
- `tier` 字段已彻底移除；新规则用 `risk` / `defaultCheck` 表达勾选策略。

## 软件档案字段（`profiles.json`）

```json
{
  "id": "chrome",
  "name": "Google Chrome",
  "match": ["google chrome"],
  "exe": ["chrome.exe"],
  "chromiumRoots": ["%LOCALAPPDATA%\\Google\\Chrome\\User Data\\*"],
  "chromiumSkip": ["Cache", "Code Cache", "GPUCache", "GrShaderCache", "ShaderCache", "DawnCache", "DawnGraphiteCache", "DawnWebGPUCache", "Service Worker", "Crashpad"],
  "migrate": [
    { "id": "userdata", "desc": "用户数据（书签 / 扩展 / 登录状态）",
      "path": "%LOCALAPPDATA%\\Google\\Chrome\\User Data", "name": "Chrome-UserData" }
  ]
}
```

- `match` / `notMatch` 按软件显示名、发布者、安装路径匹配；Steam 等用 `notMatch` 排除游戏目录（`steamapps\\common`、`steamapps\\downloading`、`steamapps\\workshop`）。
- `chromiumRoots` 命中的是 Chromium/Electron 用户数据根（可带 `*`），引擎会自动展开 12 个常见缓存子目录：`Cache`、`Code Cache`、`GPUCache`、`GrShaderCache`、`ShaderCache`、`DawnCache`、`DawnGraphiteCache`、`DawnWebGPUCache`、`Service Worker`、`logs`、`Crashpad`、`crash-reports`；不带通配符的根目录还会列为可迁移候选。
- `chromiumSkip`：可选，软件页不生成规则的缓存子目录名（大小写不敏感）。用于跳过已在 `rules.default.json` 中由「垃圾清理」页负责的通用缓存，避免同一目录被两个页面重复清理（如 Chrome/Edge 跳过上例中的 10 项，只保留 `logs`、`crash-reports`；VS Code 跳过 `Cache`、`logs`；Teams 跳过 `Cache`）。
- `extraClean`：可选，软件专属的额外清理规则（字段格式与 `rules.default.json` 相同）。只放垃圾清理页没有的目录；与垃圾清理页重复的项不要写在这里。
- `migrate` 中 `name` 是目标盘上的目录名（建议用 ASCII，避免路径问题）。
- 新装/新卸软件不需要改代码：软件列表每次从卸载注册表重新枚举；没有档案的软件自动走 `Get-CleanGenericAppInfo` 推断。

## 着色器缓存项字段（`shaders.json`）

```json
{
  "id": "nv-dxcache",
  "group": "driver",
  "name": "DXCache",
  "desc": "NVIDIA DirectX 着色器缓存",
  "type": "clear",
  "path": "%LOCALAPPDATA%\\NVIDIA\\DXCache",
  "migratable": true,
  "allowJunction": true,
  "allowOtherDrives": true,
  "detail": "NVIDIA 控制面板 / 系统设置的着色器缓存位置，可直接迁移到其他盘。",
  "enabled": true
}
```

`group` 为 `driver` 或 `game`。只有 `migratable: true` 的项才能迁移。

## 日常维护

```powershell
# 改完源码后：重新打包 exe、同步 dist、跑全部自检
powershell -NoProfile -ExecutionPolicy Bypass -File update.ps1

# 验证 exe 能启动并通过自检（写 dist\selftest-result.txt）
powershell -NoProfile -ExecutionPolicy Bypass -File verify-exe.ps1

# 只读冒烟测试引擎
powershell -NoProfile -ExecutionPolicy Bypass -File test-engine.ps1

# 生成本机专属规则建议（默认全部禁用，人工复核后启用）
powershell -NoProfile -ExecutionPolicy Bypass -File discover.ps1 -MinMB 20
```

发布包：`update.ps1 -Zip`（或 `make-zip.ps1 -Build`），产物在项目上一级目录 `CleanC-<version>-dist.zip`。

新增清理项的三条路径：
1. **通用规则**：往 `rules.default.json` 加一条（或先跑 `discover.ps1` 看建议）。
2. **某软件专属**：往 `profiles.json` 加/改 profile。
3. **只在本机生效**：写进 `rules.local.json`（同 id 覆盖默认规则）。

## 注意事项

1. **`.ps1` 和 `src\*.cs` 里不要写中文**。Windows PowerShell 5.1 会把无 BOM 的 `.ps1` 按 GBK 读，中文会变乱码；C# 源文件也保持纯 ASCII，文字全部放 JSON（读取时显式 UTF-8）。`check-project.ps1` 会检查非 ASCII 字节。
2. **junction 一律别强行删**。只有规则显式带 `"allowJunction": true` 才会跨 junction 操作。
3. 正在运行的软件会占住文件：日志里标 `[!] N locked`，属正常现象。
4. **`C:\Windows\Installer`、`WinSxS`、`WindowsApps` 永远不要手工删**，清理规则也不碰驱动仓库（`Windows\System32\DriverStore`）；只有「驱动包管理」页在明确勾选并确认后才会经 `pnputil` 卸载驱动包（默认先导出备份、系统保护可用时创建还原点，可再从备份还原）。引擎另有保护清单（`System32`/`SysWOW64`、`$Recycle.Bin`、`Windows.old`、用户主目录关键文件夹、`%LOCALAPPDATA%\DLSS Swapper`、Riot 安装账本等），`check-project.ps1` 有 Riot 账本回归检查。
5. `dist\` 必须整份复制：`CleanC.exe` 运行时要从同目录读取各个 JSON、`logo64.png`（顶栏 logo）和 `CleanC.ico`；命令行 `CleanC.ps1` 还需要 `CleanCEngine.ps1`。少了数据文件 exe 起不来。
6. **界面线程不做耗时工作**。新增功能时，凡是可能超过几十毫秒的引擎调用（文件枚举、pnputil、robocopy、等卸载器）一律包进 `UiAsync.Run`，用 `UiAsync.Post` 回界面更新进度与结果；不要在界面线程 `Thread.Sleep`，也不要用 `Application.DoEvents()` 循环。有界面线程依赖的步骤（确认框、残留勾选框、`ShowMsg`）留在 `Post` 的回调里。后台线程里不能直接读控件（包括 `ListViewItem.SubItems`、`ComboBox.SelectedItem`）。
