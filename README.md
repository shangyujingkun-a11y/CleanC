# CleanC — 便携版 C 盘清理（Windows）

脚本 + JSON 规则的清理工具，**整个文件夹拷到任何 Windows 电脑都能跑**：不装环境、不写注册表、不改系统设置。

```
portable\
├─ CleanC-GUI.cmd        ← 双击这个：图形界面
├─ app.ps1               图形界面逻辑（WinForms）
├─ CleanCEngine.ps1      引擎库：测量 / 安全校验 / 执行（GUI 调用它）
├─ CleanC.ps1            命令行前端（自包含，独立可用，功能等价）
├─ rules.default.json    通用规则：系统/显卡/浏览器/开发工具/游戏平台
├─ rules.local.json      本机专属规则：5E、QQEX、WeGame、直播伴侣、ACLOS 等
├─ discover.ps1          只读发现器：找出规则没覆盖的缓存目录，生成候选规则
├─ test-engine.ps1       只读自检：验证规则加载 + 安全校验 + 测量
├─ build-exe.ps1         打包：把 GUI 编译成 dist\CleanC.exe
├─ verify-exe.ps1        验证 exe（不开窗口，跑一次自检）
├─ check-project.ps1     项目自检：语法 / dist 一致性 / Riot 账本回归 / exe 新旧
├─ make-zip.ps1          生成干净的发版 zip（自动排除日志、设置等运行时产物）
├─ dist\                 打包产物：CleanC.exe + 它需要的文件（整个文件夹一起拷）
├─ 打包说明.md           PS2EXE 与 C#/.NET 两种打包方式的详细对比
├─ backups\              改动前的旧版备份
├─ ui-text.json          界面文字（中文放这里，脚本保持纯 ASCII）
├─ clean-dryrun.cmd      命令行预览（不删任何东西）
├─ clean-apply.cmd       命令行执行
└─ clean-log.txt         运行日志（自动生成）
```

## 一、最简单的用法：图形界面

双击 **`CleanC-GUI.cmd`** → 点「扫描」→ 勾选要清的项 → 点「清理选中项」。

- 列表显示每项的名称、大小、类型（清空目录 / 删除匹配文件 / 更新残留 / 回收站 / 组件库清理）
- 显示"管理员权限：无"时，点右边「以管理员身份重启」，或右键 `CleanC-GUI.cmd` →「以管理员身份运行」
- 默认只列第一档；勾「包含第二档」才会出现游戏着色器缓存等（会重新生成，有代价）
- 第二档里所有着色器缓存合并成一行「游戏 / 显卡 着色器缓存（点我展开）」，点一下展开看每个游戏/驱动的缓存；**默认全部不勾选**，勾哪个清哪个；勾整行等于全选
- 勾「显示默认关闭的项」可看到被刻意关掉的规则（第三档、Playwright 等）
- 每次清理都写进 `clean-log.txt`，「打开日志」按钮直接打开

**放到桌面（推荐）**：右键 `CleanC-GUI.cmd` →「发送到」→「桌面快捷方式」，再右键那个快捷方式 →「属性」→「高级」→ 勾选**「以管理员身份运行」**。以后双击桌面图标就行。

## 一·B、已经打好一个 exe 了：`dist\CleanC.exe`

双击即可（会弹 UAC 要求管理员权限，这是刻意的——系统目录必须提权）。**要拷给别人时，把整个 `dist` 文件夹一起拷**：exe 需要旁边的规则文件和引擎文件。

```powershell
# 改完代码重新打包（3 秒）
powershell -NoProfile -ExecutionPolicy Bypass -File build-exe.ps1
# 验证 exe 是否正常（不开窗口，跑一次自检并输出结果）
powershell -NoProfile -ExecutionPolicy Bypass -File verify-exe.ps1
```

打包原理、两种方案（PS2EXE / C# 重写）的详细区别见 **`打包说明.md`**。

## 一·C、日常维护：一条命令搞定（更新后自动整合进 dist）

**每次改了规则或代码，跑这一条就够了：**

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File update.ps1
```

它做四件事：① 重新编译 `dist\CleanC.exe` 并把规则/引擎拷进 `dist\` ② 跑 `check-project.ps1` 自检（语法 / dist 与源码哈希一致 / Riot 账本保护 / exe 新旧）③ 加 `-Zip` 会刷新发版 zip ④ 加 `-Push` 会提交并推送到 GitHub。

| 场景 | 命令 |
|---|---|
| 只改了规则 JSON | `update.ps1`（规则是运行时读取的，其实直接改 `dist\rules.*.json` 也行） |
| 改了界面/引擎代码 | `update.ps1` |
| 要发新版 | `update.ps1 -Zip` |
| 发版 + 推 GitHub | `update.ps1 -Zip -Push -Message "规则更新"` |

**改了规则也可以不改源码**：GUI 和 exe 都是运行时读 `rules.*.json`，直接编辑 `dist\rules.local.json` 立刻生效。

## 一之二、着色器缓存的位置与迁移

工具栏「着色器位置…」打开缓存位置对话框：

- 列出 DXCache / GLCache / ComputeCache / D3DSCache 四项，显示「在 C 盘 / 已迁移 / 不存在」、真实大小和实际路径
- 缓存已经被搬到别的盘（目录联接 junction）时，测量会自动跟随联接，显示的是目标盘的真实路径和体积，不会因为"是联接"就跳过
- 要换位置：选目标文件夹 → 勾要迁移的项 → 开始迁移。流程是 复制 → 校验 → 原目录改名 → 建联接 → 写穿验证 → 删备份，任一步失败都回滚原状
- 目标文件夹里已经有内容时，勾「目标已有内容时合并」（默认勾选）会按较新文件优先合并，不会覆盖旧数据
- 迁移期间请关闭游戏、NVIDIA 覆盖层和资源管理器窗口，目录被占用时改名会失败（失败不会留下半成品）

## 二、命令行用法（等价功能）

```powershell
# 只清第一档（纯缓存，零副作用）
powershell -NoProfile -ExecutionPolicy Bypass -File CleanC.ps1 -Apply -Tier 1
# 第一档 + 第二档（游戏着色器缓存、开发缓存，会重新生成）
powershell -NoProfile -ExecutionPolicy Bypass -File CleanC.ps1 -Apply -Tier 1,2
# 预览
powershell -NoProfile -ExecutionPolicy Bypass -File CleanC.ps1 -Tier 1,2
```

## 换一台电脑怎么用（关键）

通用规则覆盖的是**标准位置**（Windows 临时目录、NVIDIA/AMD/Intel 着色器缓存、Edge/Chrome 缓存、Steam/Ubisoft/Battle.net/Riot/Epic 启动器缓存、npm/uv/pip 等）——这部分换机器直接能用，通常就能回收 8–20 GB。

**其他应用的缓存路径因机器而异**，所以要补一轮：

```powershell
# 1) 只读扫描，找出这台机器上的缓存目录（≥20MB 才报）
powershell -NoProfile -ExecutionPolicy Bypass -File discover.ps1 -MinMB 20

# 2) 打开生成的 rules.suggested.json，逐条看 desc/path，
#    确认是缓存的把 "enabled": false 改成 true；不确定的就别改。

# 3) 合并进 rules.local.json（合并进去仍是 disabled，等你手动开）
powershell -NoProfile -ExecutionPolicy Bypass -File discover.ps1 -MinMB 20 -Merge
```

把 `rules.local.json` 换成目标机器自己的那份，引擎完全不用改。

## 安全模型

| 保护 | 说明 |
|---|---|
| 默认干跑 | 不加 `-Apply` 永远只测量、不删除 |
| 盘符限制 | 目标路径必须在 C: 上（除非规则显式写 `"allowOtherDrives": true`） |
| 目录深度 | 至少 3 层，防止规则写错把 `C:\Users` 之类清掉 |
| 保护名单 | `Windows`、`Program Files`、`ProgramData`、`Users`、`Windows\Installer`、`WinSxS`、桌面/文档/图片/下载… 一律拒绝 |
| junction 保护 | 软链接/junction 默认跳过——这正是"清 C 盘结果删了 D 盘数据"的根因 |
| **应用状态目录保护（硬编码）** | `%LOCALAPPDATA%\DLSS Swapper` 在保护名单里：这个目录里直接放着 `dlss_swapper.db`（设置、游戏库、装的 DLL 记录），**不是缓存**。之前清整个目录的症状是"每次清理完 DLSS Swapper 都像第一次打开"。现在只清它下面的 `image_cache` 和 `json` 两个真缓存子目录 |
| **启动器账本保护（硬编码）** | `C:\ProgramData\Riot Games\Metadata` 和 `RiotClientInstalls.json` 在引擎的硬保护名单里。它们记录"游戏装在哪、版本是什么"，**不是缓存**——删掉的症状是启动器要求重新安装/修复（游戏文件其实完好）。同类项还有 `ProgramData\Battle.net`、`ProgramData\Ubisoft`、`ProgramData\Epic`、`ProgramData\EA Desktop`，规则里都不碰 |
| 分级 | 第一档=纯缓存；第二档=会重新生成但有代价；第三档=不可逆，默认 `enabled:false` |
| 记账 | 每项都量"删前/删后"，被占用的文件单独报数，不做无依据的宣称 |

## 规则怎么写

```json
{ "id": "唯一标识", "tier": 1, "type": "clear",
  "path": "%LOCALAPPDATA%\\SomeApp\\Cache",
  "desc": "中文说明会出现在输出里" }
```

- **写规则前先看一眼目录里有什么**：如果根目录直接躺着 `*.db` / `settings.json` / `*.cfg`，那多半是应用状态而不是缓存，`clear` 会把软件重置。指向它的子目录（如 `Cache`、`image_cache`），或把根目录加进引擎的 `$script:CleanProtectedUser`
- `type`：`clear`（清空目录内容，保留目录）/ `delete`（整个目录删掉）/ `files`（按 `filter` 删文件，可 `"recurse": true`）/ `keepnewest`（只留最新 `keep` 个版本目录）/ `updater-scan`（扫 `*-updater` 目录）/ `dism`（组件库清理）/ `recyclebin`
- `path` 支持 `%LOCALAPPDATA%`、`%APPDATA%`、`%PROGRAMDATA%`、`%WINDIR%`、`%USERPROFILE%`、`%ProgramFiles(x86)%`，也支持 `*` 通配（用于中文目录名或所有浏览器配置文件）
- 同名 `id` 的规则：`rules.local.json` 覆盖 `rules.default.json`
- `"enabled": false` = 跳过

## 定时自动清理

建一个任务，每周跑一次第一档：

```powershell
schtasks /Create /TN "CleanC-Weekly" /TR "powershell -NoProfile -ExecutionPolicy Bypass -File \"D:\个人文件\AI\hermes\C盘清理\portable\CleanC.ps1\" -Apply -Tier 1 -Quiet" /SC WEEKLY /D MON /ST 12:00 /RL HIGHEST /F
schtasks /Delete /TN "CleanC-Weekly" /F
```

## 注意事项（改脚本前必读）

1. **`.ps1` 里不要写中文**。Windows PowerShell 5.1 把没有 BOM 的 .ps1 按 ANSI/GBK 读，中文字面量会变乱码，导致 `pnputil`/`robocopy` 之类的输出匹配不上。中文放在 JSON 和 markdown 里完全没问题（JSON 读取时显式指定了 UTF-8）。
2. **junction 一律别强行删**。规则里加 `"allowJunction": true` 才会动它，只有在确认链接指向的也是缓存时才这么做。
3. **正在运行的软件会占住文件**，日志里会标 `[!] N locked`，属正常，下次跑会收掉。
4. **`C:\Windows\Installer`、`WinSxS`、`WindowsApps`、驱动仓库**永远不要手工删，本工具也不碰。
