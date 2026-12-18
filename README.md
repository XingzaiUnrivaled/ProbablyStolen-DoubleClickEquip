# 双击装备 · Double-Click to Equip

[![Steam Workshop](https://img.shields.io/badge/Steam%20Workshop-3849050859-1b2838?logo=steam&logoColor=white)](https://steamcommunity.com/sharedfiles/filedetails/?id=3849050859)
[![License: MIT](https://img.shields.io/badge/License-MIT-green.svg)](LICENSE)

《深空当铺：可能是偷的》(Probably Stolen) 的模组：**在物品上双击左键 = 装备**，替代原版的「使用／激活」。

![preview](Content/preview.png)

## 功能

- 双击左键物品，直接执行右键菜单里的「装备」（`ItemSelectHandler.TryEquipItem`），之后按原版规则点选目标。
- 右键菜单完全不变，「使用」「装备」都还在。
- 无法装备的物品自动回退到原版行为，不吞点击；箱子等带窗口的容器默认仍双击打开。
- 设置里有两个开关：`双击左键装备`、`容器仍保持双击打开`。
- 不申请任何 Capabilities：不联网、不读写文件、不开线程。

## 安装

**创意工坊（推荐）**：[订阅](https://steamcommunity.com/sharedfiles/filedetails/?id=3849050859) → 启动游戏 → 在主菜单的模组列表里启用并批准 → 若提示需要重启，重启一次。

**手动安装**：从 [Releases](https://github.com/XingzaiUnrivaled/ProbablyStolen-DoubleClickEquip/releases) 下载 zip，解压出 `DoubleClickEquip` 文件夹，放到 `<游戏目录>/Mods/`（与 `Probably Stolen.exe` 同级），启动游戏后启用。

## 设置

模组菜单 → 选中「双击装备」→ 齿轮。两个开关的文案是中英双语固定显示（游戏的设置窗口每个配置键只显示一条文案，不按语言切换）：

| 选项 | 默认 | 说明 |
| --- | --- | --- |
| 双击左键装备 / Double-click equips | 开 | 关闭后完全恢复原版的「使用／激活」。 |
| 容器仍双击打开 / Containers still open on double-click | 开 | 自身带窗口的物品（箱子、板条箱、包裹等）仍双击打开；关闭后它们也会被装备。 |

## 构建

需要 .NET SDK 6+（脚本优先使用 SDK 自带的 Roslyn，找不到时回退到 .NET Framework 4.x 的 `csc.exe`）。**不需要联网、不需要 NuGet**：编译直接引用游戏自带的 `Managed` 程序集。

```powershell
# 打包到 dist/
powershell -ExecutionPolicy Bypass -File .\build.ps1

# 打包并部署到游戏 Mods 目录
powershell -ExecutionPolicy Bypass -File .\build.ps1 -Deploy

# 指定游戏目录 / 覆写作者名
powershell -ExecutionPolicy Bypass -File .\build.ps1 -GameDir "<...>\Probably Stolen" -Author "你的名字"
```

产物：

- `dist/DoubleClickEquip/`：创意工坊 / 本地安装用的完整文件夹
- `dist/DoubleClickEquip_v<版本>.zip`：手动分发包

## 项目结构

```
manifest.xml                          模组清单
src/
  ModEntry.cs                         IMod 入口（Init / OnEnable / OnDisable）
  DoubleClickActionPatch.cs           Harmony Prefix：拦截双击入口
  EquipRouter.cs                      装备判定与回退
  ModSettings.cs                      设置项（中英双语文案）
  AssemblyInfo.cs
Content/
  preview.png                         512×512 预览图（tools/make-preview.py 生成）
  README.txt                          随包安装说明
  Workshop/zh-CN.txt、en.txt          创意工坊描述源文件（中文在前）
scripts/
  publish-workshop.ps1                生成 VDF 并用 steamcmd 上传
  check-workshop-item.ps1             用 Steam Web API 校验线上条目
  workshop_item.vdf.template          VDF 字段说明
tools/
  AsmDump/                            离线程序集 / IL 转储工具（改别的逻辑时用）
  compose-workshop-description.ps1    合成工坊描述（含 8000 字符告警）
  make-preview.py                     生成预览图
docs/
  modding-skill/SKILL.md              完整的 Probably Stolen 模组开发笔记（Agent Skill）
build.ps1                             编译 + 打包 + 可选部署
NuGet.config                          离线构建用（清空 NuGet 源）
```

## 实现原理

```
ItemMouseDoubleClickHandler.DoubleClickAction(GameItem newItem, Vector2 mousePosition)  ← Harmony Prefix
    └─ EquipRouter.TryEquip(item)
         ├─ 设置关闭 / 物品为空 / 需要保留容器双击 → 放行原方法
         ├─ ItemSelectHandler.current 不存在或未启用 → 放行原方法
         ├─ 复刻原版三道门：IsItemEffectivelyOwned / MaySelectSlotItem / CanSelectSlotItem
         ├─ ItemSelectHandler.TryEquipItem(item)   ← 与右键「装备」同一入口
         └─ 只有 IsEquipped 且 GetEquippedItem()==item 时才吞掉原方法
```

- 不重写原版逻辑，只换入口，冲突面小。
- 补丁由游戏 `ModLoader` 自动 `PatchAll`，禁用/卸载时自动 `UnpatchAll`。
- `Capabilities` 为空。

## 发布到创意工坊

先 `build.ps1`，再运行上传脚本。需要能交互输入密码和 Steam Guard 的终端；steamcmd 不在仓库里，脚本会自动在常见路径查找（`C:\steamcmd`、`D:\steamcmd`、`Steam\bin` 等），也可用 `-SteamCmd` 指定。

```powershell
# 首次发布（创建新条目）
powershell -ExecutionPolicy Bypass -File .\scripts\publish-workshop.ps1 `
  -Username <Steam账号> -SteamCmd "<path>\steamcmd.exe" -Visibility public

# 之后更新（复用条目 ID，必须带 -PublishedFileId，否则会新建第二个条目）
powershell -ExecutionPolicy Bypass -File .\scripts\publish-workshop.ps1 `
  -Username <Steam账号> -PublishedFileId 3849050859 -Changenote "改了什么"

# 只生成 VDF 检查，不上传
powershell -ExecutionPolicy Bypass -File .\scripts\publish-workshop.ps1 -Username demo -DryRun
```

踩过的坑（脚本已处理）：

- 新版 steamcmd 的工坊上传命令是 **`workshop_build_item`**，不是旧的 `workshop_builder`。
- Steam 客户端自带的 `Steam\bin\steamcmd.exe` 是 2013 年的引导器，其更新清单已 404，会一直报 "Steam needs to be online"；需要一份完整的 steamcmd。
- VDF（KeyValues）里 `\"` 会提前截断字符串、`\n` 会原样显示；描述里改用弯引号/单引号，换行直接写真实换行。
- Steam 描述上限 8000 字符，合成脚本会检查。
- SteamPipe 偶发 `Timeout uploading manifest`，脚本自动重试 3 次。

校验线上条目：

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\check-workshop-item.ps1 -ItemId 3849050859
```

## 开发笔记

这个模组用到了游戏原生模组 API 的几个关键点，完整的踩坑记录（反编译定位、离线编译、配置/本地化、工坊发布）在 [`docs/modding-skill/SKILL.md`](docs/modding-skill/SKILL.md)，它同时也是一个可以在 DSH / Codex / Claude Code 中使用的 Agent Skill。

其中两个最容易踩的：

- `ModHelper.GetLocalized(modId, key, args)` 的参数顺序是 `(modId, key)`；只放 `zh.csv` 而游戏的 locale code 是 `zh-Hans` 时会回退英文。
- 设置项文案不按语言切换，所以 `ModSettings.cs` 直接写中英双语。

## 兼容性

- 游戏版本：0.46D / 0.46。
- 只替换双击入口并复用游戏逻辑，与其他模组冲突的概率低；但如果别的模组也补丁了 `DoubleClickAction`，行为可能互相覆盖（Harmony 按补丁顺序执行）。
- 游戏内模组详情显示 `manifest.xml` 的 `Description` 原文（中文在前 + 英文），游戏没有按语言切换的钩子。

## 版本历史

- **1.1.1** — 设置界面改为中英双语固定文案，修复中文不显示；精简工坊描述为中文 + 英文。
- **1.1.0** — 创意工坊多语言描述（后精简）；设置文案本地化（后改为双语固定文案）。
- **1.0.0** — 首个版本：双击左键改为装备，带两项设置与安全回退。

## English

A mod for *Probably Stolen*: **left double-clicking an item performs the vanilla Equip action** instead of Use/Activate.

- The right-click menu is unchanged; items that cannot be equipped keep the vanilla action (clicks are never swallowed).
- Containers (boxes, crates…) still open on double-click by default. Both behaviours are switchable in the mod settings.
- The patch is one Harmony prefix on `ItemMouseDoubleClickHandler.DoubleClickAction`; the mod requests no capabilities.
- Install from the [Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3849050859), or copy the built folder into the game's `Mods/` directory.
- Build: `powershell -ExecutionPolicy Bypass -File .\build.ps1` with a .NET SDK installed (no network or NuGet needed).

## License

[MIT](LICENSE) © 2026 XingZai

## 声明 / Disclaimer

本项目与游戏开发者 Questing Goose Studio 及发行商 tinyBuild 无关，也未获其认可。
*Probably Stolen* 及其游戏资源归各自权利人所有；本仓库只包含第三方模组代码。
