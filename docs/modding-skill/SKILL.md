---
name: probably-stolen-modding
description: Develop, build, debug and publish Steam Workshop mods for Probably Stolen (深空当铺：可能是偷的). Covers the game's Unity IMod + Harmony modding API, offline IL decompilation of Assembly-CSharp, compiling mods against the game's netstandard 2.1 assemblies without NuGet, mod settings/localization pitfalls, deploying to Mods/ and verifying through Player.log, and publishing with steamcmd's workshop_build_item including its KeyValues quirks.
whenToUse: Use when the user asks to create, change, debug or publish a mod for Probably Stolen / 深空当铺, or asks about its IMod API, item double-click / context menu behaviour, Harmony patching, mod config UI, or Steam Workshop upload for appid 4348910.
---

# Probably Stolen 模组开发

《深空当铺：可能是偷的》(Probably Stolen) 是 Unity 2021.3 + Mono 的单机游戏，官方自带模组加载器：
模组就是「一个文件夹 + manifest.xml + C# DLL」，DLL 内实现 `IMod` 即可，Harmony 补丁由加载器自动应用。

Steam AppID：**4348910**。工坊内容目录：`<SteamLibrary>/steamapps/workshop/content/4348910/<itemid>/`。

## 0. 快速清单

1. 找游戏目录与 `Managed` 程序集；确认 `Mods/` 与已订阅工坊模组（现成格式参考）。
2. 反编译 `Assembly-CSharp.dll` 定位要改的方法（见 §4），确认目标没有 `[ModRestricted]`。
3. 写 `IMod` 入口 + `[HarmonyPatch]` 补丁，复用游戏原逻辑，做好回退。
4. 用 `csc` 引用 netstandard 2.1 参考包 + 游戏程序集编译（见 §5），**不需要联网/NuGet**。
5. 复制到 `Mods/<名字>/`，重启游戏，读 `Player.log` 验证（见 §6）。
6. 打 `manifest.xml` + `preview.png` + 描述，用 `workshop_build_item` 上传（见 §8）。
7. 用 Steam Web API 核对线上条目（标题编码、可见性、文件大小）。

## 1. 环境侦察

```powershell
# 游戏安装目录（也可直接查 steamapps/appmanifest_4348910.acf 的 installdir）
Get-ChildItem 'C:\Program Files (x86)\Steam\steamapps\common','E:\SteamLibrary\steamapps\common' -Directory | Where-Object Name -match 'Probably'
```

关键路径：

| 用途 | 路径 |
|---|---|
| 程序集 | `<Game>/Probably Stolen_Data/Managed/` |
| 本地模组 | `<Game>/Mods/<ModName>/` |
| 游戏日志 | `%USERPROFILE%\AppData\LocalLow\Questing Goose Studio\Probably Stolen\Player.log` |
| 工坊已装模组 | `<SteamLibrary>\steamapps\workshop\content\4348910\` |

已订阅的工坊模组是**最好的格式参考**：里面的 `manifest.xml`、DLL 的结构、`Localization/*.csv` 都是实际能用的写法。

## 2. 模组结构

```
MyMod/
  manifest.xml          必需，根节点 <Mod>（<Manifest>、<ModManifest> 也能解析）
  MyMod.dll             必需，<Assemblies> 里列出的才会加载
  preview.png           512×512，工坊与模组列表缩略图
  Localization/en.csv   可选，key,value，文件名即 locale
  Content/...           可选，贴图/声音等
```

`manifest.xml` 必需元素：`ID`、`Name`、`Author`、`ModVersion`、`GameVersions`、`Assemblies`、`Capabilities`。

- `ID`：1–64 字符，只允许字母数字 `_ - .`，不能以 `.` 开头。
- `Description`：游戏**原样显示**，没有按语言切换的机制（多语言只能写在一起，中文放前面）。
- `Capabilities`：**必须写**，没有权限就写 `<Capabilities />`；留空即不申请任何权限。
  已知值：`files` `network` `process` `dynamic-code` `native` `reflection-external` `steam` `steam-auth` `threads`；
  其中动态代码/原生/线程/外部反射等在新版会被拒绝或要求开发者验证，正常模组应保持为空。
- `GameVersions` 写 `<Version>0.46D</Version>` 与 `<Version>0.46</Version>`。

```xml
<?xml version="1.0" encoding="utf-8"?>
<Mod>
  <ID>author.mymod</ID>
  <Name>我的模组 / My Mod</Name>
  <Author>YourName</Author>
  <ModVersion>1.0.0</ModVersion>
  <Description>中文说明。English description.</Description>
  <GameVersions><Version>0.46D</Version><Version>0.46</Version></GameVersions>
  <Prerequisites />
  <Assemblies><Assembly>MyMod.dll</Assembly></Assemblies>
  <Capabilities />
</Mod>
```

## 3. 加载与 API 要点

加载流程（`ModLoader.LoadModDll`）：

1. `Assembly.LoadFrom(dll)`
2. 找到**第一个**实现 `IMod` 的类型，`Activator.CreateInstance`（**必须有 public 无参构造**）
3. `new Harmony("mod." + manifest.ID)` → `PatchAll(该程序集)` → 统计补丁数
4. `IMod.Init(ModManifest)` → `IMod.OnEnable()`
5. 出错则 `UnpatchAll`；禁用/卸载时加载器调用 `OnDisable()` 并 `UnpatchAll`

因此**不要自己管理 Harmony 生命周期**，也不要引用 `0Harmony` 之外的补丁框架。

```csharp
public sealed class ModEntry : IMod
{
    internal static ModLog Log;
    internal static bool Active;

    public void Init(ModManifest manifest) { Log = new ModLog(manifest); }
    public void OnEnable() { Active = true; Log.Log("enabled"); }
    public void OnDisable() { Active = false; }
}

[HarmonyPatch(typeof(ItemMouseDoubleClickHandler), "DoubleClickAction")]
internal static class Patch
{
    [HarmonyPrefix]
    private static bool Prefix(GameItem __0)
    {
        if (!ModEntry.Active) return true;          // 未启用 → 原方法
        if (SomeRouter.TryHandle(__0)) return false; // 已处理 → 跳过原方法
        return true;                                 // 处理不了 → 保持原版
    }
}
```

常用静态 API：

| API | 说明 |
|---|---|
| `ModHelper.GetConfig(modId)` | 取 `ModConfig`，`Define(...)` 注册设置项 |
| `ModHelper.GetLocalized(modId, key, args)` | **注意参数顺序是 (modId, key)**，不是 (key, fallback)；查不到会原样返回 key |
| `ModHelper.GetModFolder/ReadModFileText/...` | 访问模组自身文件 |
| `ModHelper.GetModData*/SetModData*` | 持久化存档数据 |
| `ModHook.OnGameLoadedNormal` 等 | 游戏生命周期事件（静态 `Action`） |
| `ModLog(manifest)` | `Log/Warning/Error` |

**设置项文案**：`ConfigEntry.Label/Tooltip` 是 `Func<string>`，每次打开设置窗口都会重新求值。
游戏设置窗口每个键只显示一条文案、不按语言切换，所以中英双语直接写死在标签里最稳：

```csharp
config.Define("equip_on_double_click", true, "操作 / Controls",
    () => "双击左键装备 / Double-click equips",
    () => "中文提示。 / English tooltip.", false);
```

> `Localization/*.csv` 仍然可用（文件名即 locale，如 `zh-Hans.csv`），但只有你自己调用 `GetLocalized` 时才生效，
> 且**简体中文的 locale code 是 `zh-Hans`**，只放 `zh.csv` 会回退英文。

## 4. 定位要改的逻辑（离线反编译）

`Assembly-CSharp.dll` 没有源码，用自制的元数据/IL 转储工具读（见 `tools/AsmDump`，net8 + System.Reflection.Metadata，离线）：

```powershell
# 类型索引 / 按名字搜索类型与成员
AsmDump types  Assembly-CSharp.dll 'Item.*Click'
AsmDump find   Assembly-CSharp.dll 'DoubleClick|Equip'
# 类型签名 + IL
AsmDump type   Assembly-CSharp.dll '^ItemMouseDoubleClickHandler$'
AsmDump il     Assembly-CSharp.dll '^ItemSelectHandler$::^(TryEquipItem|GetEquippedItem)$'
# 查特性（例如 [ModRestricted] 的禁用目标）
AsmDump attrs  Assembly-CSharp.dll 'ModRestricted'
```

已知的交互链路（改「双击左键」类需求时用得上）：

```
ItemMouseDoubleClickHandler.OnEventUpdate
  → DoubleClickAction(GameItem newItem, Vector2 mousePosition)   ← 双击入口，适合 Prefix
      → ClickAction(item, pos, singleClickInteract, activate)
          → 打开容器/检视窗口
          → ActivateSlotItem()        // 原版「使用/激活」
          → ItemSelectHandler.TrySelectItem / GameItem.ToggleSlotItem

ItemContextHandler.TriggerButton  // 右键菜单
  buttonUse    → ItemSelectHandler.TrySelectItem    // 「使用」
  buttonEquip  → ItemSelectHandler.TryEquipItem     // 「装备」  ← 想复用原版装备就调它
  buttonActivate → GameItem.ActivateSlotItem
  buttonToggle → GameItem.ToggleSlotItem
```

**做法原则**：不要重写原版逻辑，调用游戏入口（如 `TryEquipItem`）并保留回退；
进入前复刻它的守卫（`GeneralHelper.IsItemEffectivelyOwned`、`MaySelectSlotItem`、`CanSelectSlotItem`），
调用后确认状态真的变了（`IsEquipped && GetEquippedItem() == item`）才吞掉原方法。

改之前先确认目标没有 `[ModRestricted]`（存档、加载器、信任列表相关方法受限，补丁会被扫描拒绝）。

## 5. 编译（离线、无 NuGet）

游戏是 .NET Standard 2.1 profile，能用的模组都只引用 `netstandard 2.1.0.0`。用 SDK 自带 Roslyn 直接编：

```powershell
$managed = '<Game>\Probably Stolen_Data\Managed'
$nsref   = 'C:\Program Files\dotnet\packs\NETStandard.Library.Ref\2.1.0\ref\netstandard2.1'
$csc     = 'C:\Program Files\dotnet\sdk\<ver>\Roslyn\bincore\csc.dll'

$env:DOTNET_CLI_HOME = '<Workspace>\.dotnet-home'   # 沙箱/无写入 home 时必需
dotnet $csc -nologo -nostdlib -optimize+ -target:library -out:MyMod.dll `
  -r:"$nsref\mscorlib.dll" -r:"$nsref\netstandard.dll" -r:"$nsref\System.dll" -r:"$nsref\System.Core.dll" `
  -r:"$managed\Assembly-CSharp.dll" -r:"$managed\0Harmony.dll" -r:"$managed\UnityEngine.CoreModule.dll" `
  src\*.cs
```

要点：

- 用**游戏自己的** `Assembly-CSharp.dll` / `0Harmony.dll` / `UnityEngine.*.dll`，不要从 NuGet 找。
- 编译产物引用里应只有 `netstandard 2.1.0.0`、`Assembly-CSharp`、`0Harmony`、`UnityEngine.CoreModule`。
- 想兼容老编译器可以用 .NET Framework 的 `csc.exe`，但仍要 `-r:` netstandard 2.1 参考包，否则报 `System.Object` 定义缺失。
- 完全离线：NuGet 不可达时用 `<NuGetAudit>false</NuGetAudit>` + 空的 `NuGet.config` 也能 `dotnet build` 工具项目。

## 6. 部署与验证

```powershell
Copy-Item .\dist\MyMod '<Game>\Mods\MyMod' -Recurse -Force   # 整个文件夹，manifest 在根
```

- 本地模组（无 Capabilities）会在启动时被自动识别；若提示 `Restart required`，再重启一次。
- **本地副本优先于工坊副本**（同名 ID 时日志会说 local copy wins），测试玩家体验时要删掉本地目录。
- Steam 未运行时游戏会自己退出，日志只写到 `[ModLoader] N mod(s) enabled`，别误判为模组崩溃。

验证日志：

```powershell
$log = "$env:USERPROFILE\AppData\LocalLow\Questing Goose Studio\Probably Stolen\Player.log"
Select-String $log -Pattern 'Found \d+ mod folder|Loading: MyMod|Harmony: \d+ method|Initialized: My Mod|error|Exception' |
  ForEach-Object Line
```

健康信号：`Found 1 mod folder(s)` → `Loading: MyMod.dll` → `Harmony: 1 method(s) patched` → `Initialized: ... v1.0.0`。
`[ModConfig] Label or tooltip callback threw` 说明设置项回调抛异常；`Localization key '...' not found for mod '...'` 说明参数传反了。

## 7. 创意工坊发布

### 7.1 steamcmd

- **不要用 Steam 客户端自带的 `Steam\bin\steamcmd.exe`**：那是 2013 年的引导器，
  它请求的更新清单已 404，永远报 `Steam needs to be online to update`（日志 `Download failed: http error 404`）。
- 正确做法是拿一份完整安装。若 `steamcmd.zip` 引导器也更新失败，可以按清单手工装配：

```text
清单： https://client-update.akamai.steamstatic.com/steam_cmd_win32      （或 steam_cmd_win64）
包：   https://media.steampowered.com/client/<清单里的 file>
        steamcmd_public_all / steamcmd_bins_win32 / steamcmd_steamservice_win32 /
        steamcmd_steamerrorreporter_win32 / steamcmd_siteserverui_win32 / steamcmd_win32
解压到同一目录，并把清单原文存成 package\steam_cmd_win32.installed
```

（Windows 上 `curl --ssl-no-revoke` 可绕过吊销检查下载；`Expand-Archive` 解压 `.zip.<sha>` 前先改后缀。）

### 7.2 上传命令

新版 steamcmd 的命令是 **`workshop_build_item`**（旧的 `workshop_builder` 已移除）：

```powershell
steamcmd.exe +login <账号> +workshop_build_item <vdf> +quit
```

VDF 格式（根节点 `workshopitem`）：

```vdf
"workshopitem"
{
    "appid"           "4348910"
    "publishedfileid" "0"            // 0=新建，否则更新该条目
    "contentfolder"   "D:\\...\\dist\\MyMod"
    "previewfile"     "D:\\...\\Content\\preview.png"
    "visibility"      "0"            // 0 public, 1 friends, 2 private, 3 unlisted
    "title"           "标题"
    "description"     "..."
    "changenote"      "更新说明"
}
```

### 7.3 KeyValues 的坑（会直接导致上传失败）

| 坑 | 症状 | 处理 |
|---|---|---|
| 值里出现 `\"` | `key name too long (N chars)` / `got empty keyname` | KeyValues **不支持** `\"`，引号会截断值；用中文引号「」或单引号 |
| 把 `\n` 写成转义 | 工坊页显示字面 `\n` | 直接写**真实换行**（引号内的多行是合法的） |
| 描述超长 | 上传被拒 | Steam 上限 8000 字符，中英双语一般 1–2k 就够 |
| 编码 | 中文变乱码 | VDF 用 UTF-8（无 BOM 通常即可） |

### 7.4 校验

```powershell
curl.exe -sS --ssl-no-revoke -X POST `
  -d "itemcount=1&publishedfileids[0]=<id>" `
  https://api.steampowered.com/ISteamRemoteStorage/GetPublishedFileDetails/v1/
```

看 `title`（中文是否正常）、`visibility`、`banned`、`file_size`、`time_updated`，
以及描述里换行是不是真的换行。

### 7.5 更新与维护

- 更新**必须**带 `-PublishedFileId <id>`，否则会再建一个新条目。
- 网页上直接改描述，下次上传会被 VDF 内容覆盖；长期文案要改 `Content/Workshop/*.txt` 再重新生成。
- SteamPipe 偶尔 `Timeout uploading manifest`，重试即可（脚本应做 2–3 次自动重试）。

## 8. 常见坑速查

| 现象 | 原因 |
|---|---|
| 模组不加载、日志 0 folders | Mods 目录放错层级；manifest 不在模组文件夹根目录 |
| `No class ... implements IMod` | 入口类没有 public 无参构造，或不在 `<Assemblies>` 列的 DLL 里 |
| 补丁没生效但 Harmony 显示已打 | 补丁类在别的程序集；或 Prefix 提前返回 true |
| 设置项显示英文/键名 | `GetLocalized` 参数顺序错；或只放了 `zh.csv` 而游戏是 `zh-Hans` |
| 双击装备后玩家角色卡住 | 没做回退，吞掉了不可装备物品的原方法 |
| 工坊上传 `Command not found` | 用了 `workshop_builder`，应改 `workshop_build_item` |
| 工坊上传 `Steam needs to be online` | 用的是 Steam 客户端里的旧引导器 |

## 9. 参考实现

本仓库（ProbablyStolen-DoubleClickEquip）就是这个流程的参考实现：

- `src/`：`IMod` 入口、Harmony Prefix、装备路由与回退、中英双语设置项
- `build.ps1`：离线编译 + 打包 `dist/` + 可选部署到 `Mods/`
- `manifest.xml`、`Content/preview.png`、`Content/Workshop/*.txt`（工坊描述源文件）
- `scripts/publish-workshop.ps1`：生成 VDF、调用 `workshop_build_item`、抓取条目 ID、失败重试
- `scripts/check-workshop-item.ps1`：用 Steam Web API 校验线上条目
- `tools/AsmDump`：离线程序集/IL 转储工具（改别的模组逻辑时直接复用）
