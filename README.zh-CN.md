# 《战术破门巫师队》简体中文汉化补丁 (Tactical Breach Wizards)

[English](README.md) | **简体中文**

本仓库是一个基于 **BepInEx 5** 的非破坏性《战术破门巫师队》（*Tactical Breach Wizards*，Unity `2019.4.41f1` x64 Mono）**简体中文**汉化模组与完整翻译工具链。所有原版游戏二进制文件、Unity `.assets` 资源包与玩家存档均保持原样，不会被修改。

## 效果预览

- **主菜单（`BoldUI` 按钮字体 + `TacticalSans` CRT 终端字体）：**  
  ![主菜单预览](screenshots/main_menu.png)
- **剧情对话 — 打字机字体（`对话字体：打字机` / 霞鹜漫黑 Regular）：**  
  ![打字机对话预览](screenshots/dialogue_typewriter.png)
- **剧情对话 — 普通字体（`对话字体：普通` / 更纱黑体 UI SC SemiBold）：**  
  ![普通对话预览](screenshots/dialogue_plain.png)
- **战术战斗界面（技能栏、消耗徽标、悬停提示与回合阶段引导）：**  
  ![战斗界面预览](screenshots/combat_hud.png)
- **关卡通关结算界面（区域肃清标题、目标状态与统计面板）：**  
  ![结算界面预览](screenshots/level_end.png)
- **游戏设置（内置 `语言：简体中文` 与 `对话字体` 实时切换）：**  
  ![游戏设置预览](screenshots/gameplay_options.png)

## 主要特性

- **全量文本覆盖：**
  - **149 个 Ink 对话脚本**（共 `3,171` 条对白与选项片段），位于 `translations/ink/`
  - **3,115 条静态界面、玩法、技能、专长、状态、教学、开发者评注与关卡词条**（含 `\r\n`/`\r` 归一化共 `3,144` 个运行时键值），位于 `translations/strings.json`
  - **517 条有序 `.NET` 正则规则**（借助组合式说话人/富文本装饰处理，由 `608` 条精简去重而来，支持深度受限的递归捕获组翻译），用于动态拼接的战斗 HUD、悬停详情、事件日志、随机敌人名、设置项与目标文本，位于 `translations/patterns.json`
- **按原版风格角色匹配的中文字体系统（`fonts/`）：**
  - 内置 4 款采用 **SIL OFL 1.1** 协议的简体中文字体，与原版英文字体视觉角色一一对应，并渲染为 `72pt`（`8px` 边距）`SDFAA` 动态 `2048x2048` 多图集 `TMP_FontAsset`（同时保留 Windows 系统字体兜底，详情见 `fonts/LICENSE.txt`）：
    - **粗体界面（`theboldfont*` / `The Bold Font*`）：** `tbw_ui_bold.otf` — *未来荧黑 紧缩体 Bold (Glow Sans SC Condensed Bold v0.93)*
    - **重磅标题（`Archivo-Black*`）：** `tbw_display_heavy.otf` — *未来荧黑 常规体 Bold (Glow Sans SC Normal Bold v0.93)*
    - **打字机 / 档案文本（`atwriter*`、`Sitka*`）：** `tbw_typewriter.ttf` — *霞鹜漫黑 Regular (LXGW Marker Gothic Regular v1.012)*（`1.02x` 缩放）
    - **战术无衬线与普通对话字体（`Bahnschrift*`、`OpenSansRegular`、`LiberationSans` 及全局后备）：** `tbw_tactical_sans.ttf` — *更纱黑体 UI SC SemiBold (Sarasa UI SC SemiBold v1.0.44)*
  - 在动态图集分页与 `TMP_MaterialManager.GetFallbackMaterial` 回退材质中自动调整过滤采样（`FilterMode.Bilinear`、`anisoLevel = 4`）及各角色安全字重/膨胀上限（`_FaceDilate`、`_WeightBold`、`_Sharpness`、`UNDERLAY_ON`、`OUTLINE_ON`、`GLOW_ON`），支持游戏内 **`对话字体：打字机` ↔ `普通`** 实时切换，并兼容传统 `UnityEngine.UI.Text`。
- **CJK 逐字打字机动画：** 针对 `SpeechBubble` 与 `WordByWordText` 实现中文单字逐字（每拍 1 字）分词显示，按英文阅读速度缩放字符间隔（`0.56x`）以保持总体节奏一致，支持中文标点停顿（`，；。！？：……`）、每两字一次的平衡音效节奏与隐藏尾段颜色标签剥离，同时避免在中文字符之间错误插入半角空格。
- **游戏内语言切换与热键：** 在 **设置 → 游戏设置**（`GameplayOptionsPanel`）中新增原生 `语言：简体中文` / `Language: English` 切换按钮，并支持随时按 `F9` 实时切换中英文。

## 仓库结构

```text
tbw-zh-cn/
├── LICENSE                      # 多协议适用范围与免责声明
├── LICENSES/
│   ├── MIT.txt                  # MIT 协议（插件源码与脚本工具）
│   └── CC-BY-NC-SA-4.0.txt      # CC BY-NC-SA 4.0（汉化文本与文档）
├── README.md
├── README.zh-CN.md              # 简体中文说明文档
├── GLOSSARY.md                  # 统一译名表与翻译风格规范
├── .gitignore
├── docs/
│   ├── ARCHITECTURE.md          # 插件 Hook、字体回退与 Ink/UI 架构设计
│   └── CONTRIBUTING.md          # 翻译校对与游戏更新后的维护指南
├── fonts/                       # 内置 SIL OFL 1.1 简体中文字体
│   ├── LICENSE.txt              # 字体来源与 SIL OFL 1.1 许可全文
│   ├── tbw_ui_bold.otf          # 未来荧黑 Condensed Bold
│   ├── tbw_display_heavy.otf    # 未来荧黑 Normal Bold
│   ├── tbw_typewriter.ttf       # 霞鹜漫黑 Regular
│   └── tbw_tactical_sans.ttf    # 更纱黑体 UI SC SemiBold
├── screenshots/                 # 项目预览截图（1920x804 PNG）
│   ├── main_menu.png
│   ├── dialogue_typewriter.png
│   ├── dialogue_plain.png
│   ├── combat_hud.png
│   ├── level_end.png
│   └── gameplay_options.png
├── src/                         # C# 5.0 BepInEx/Harmony 插件源码
│   ├── Plugin.cs
│   ├── FontPatch.cs
│   ├── TranslationManager.cs
│   ├── TextAndInkPatches.cs
│   └── OptionsUiPatch.cs
├── scripts/                     # 提取、校验、覆盖率审计、组装与构建脚本
│   ├── build_plugin.ps1
│   ├── package_release.ps1
│   ├── validate_ink.ps1
│   ├── audit_coverage.ps1       # 真实 DLL 全量覆盖率与管线回归审计（565 项检查）
│   ├── extract_assets.py
│   ├── extract_code_strings.ps1
│   ├── build_and_validate_translations.py
│   └── translate_workflow.py
├── translated/                  # 分块翻译源文件（Ink 与 UI/数据）
│   ├── ink_chunks/
│   └── ui_chunks/
└── translations/                # 随 DLL 部署的运行时翻译资源
    ├── strings.json
    ├── patterns.json
    └── ink/
```

## 环境要求

1. Steam 版 **Tactical Breach Wizards**（默认路径：`C:\Program Files (x86)\Steam\steamapps\common\Tactical Breach Wizards`）。
2. 将 **BepInEx 5 (win x64)** 解压至游戏根目录（`BepInEx_win_x64_5.4.23.6.zip`）。
   - 重要提示：请在 `<游戏目录>\BepInEx\config\BepInEx.cfg` 的 `[Chainloader]` 下将 `HideManagerGameObject = true` 设为开启，防止 Unity 2019 New Input System 启动时过早销毁 BepInEx 管理器对象，导致 `Start()`/`Update()` 无法执行。
3. **编译与校验工具（仅贡献者需要）：**
   - Windows .NET Framework 4.x `csc.exe`（`C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`）
   - PowerShell 5.1+
   - Python 3.8+（提取与组装脚本仅依赖标准库）

## 安装方式（下载预编译 Release）

1. 完成上方**环境要求第 1、2 步**（通过 Steam 安装游戏、将 **BepInEx 5 (win x64)** 解压到游戏根目录，并在 `<游戏目录>\BepInEx\config\BepInEx.cfg` 的 `[Chainloader]` 下设置 `HideManagerGameObject = true`）。
2. 前往 [GitHub Releases](https://github.com/MegrezZhu/tbw-zh-cn/releases) 下载最新的 `TBWSimplifiedChinese-v*.zip`。
3. 将压缩包直接解压到《战术破门巫师队》（*Tactical Breach Wizards*）游戏根目录，确认 `BepInEx\plugins\TBWSimplifiedChinese\TBWSimplifiedChinese.dll`、`translations\` 和 `fonts\` 位于 `BepInEx\plugins\` 下。
4. 通过 Steam 正常启动游戏即可（默认启用**简体中文 `zh-CN`**；随时可在 **设置 → 游戏设置** 中切换或按 **`F9`** 实时切换）。

## 编译与部署（从源码构建）

在仓库根目录（`E:\dev\tbw-zh-cn`）运行：

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\build_plugin.ps1
```

可选参数：
- `-GameDir "<path>"` — 指定自定义游戏安装路径。
- `-SkipDeploy` — 仅编译生成 `build\TBWSimplifiedChinese.dll`，不复制到游戏目录。

使用游戏自带的 `Ink-Libraries.dll` 校验全部 149 个 Ink 脚本，检查 `strings.json` 无大小写冲突，并在 `.NET` 中预编译与捕获组越界校验全部 517 条正则规则：

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\validate_ink.ps1
```

针对编译生成的真实插件 DLL 运行全量覆盖率审计（`565` 项检查，覆盖全部 `59` 个 `ConfidenceGoal` 类、`39` 个 `LevelObjective` 类、开发者评注、拍立得照片、可选闲聊、菜单/HUD/事件日志，以及翻译管线幂等性与富文本标签平衡检查）：

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\audit_coverage.ps1
```

一键构建、校验并打包可分发的 Release 压缩包（生成 `build\TBWSimplifiedChinese-v<version>.zip` 与 `.sha256` 校验文件）：

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\package_release.ps1
```

## 使用与配置

- 通过 Steam 正常启动 *Tactical Breach Wizards*，模组默认以 **简体中文（`zh-CN`）** 启动。
- 随时可通过 **设置 → 游戏设置 → 语言：简体中文**（或 **Options → Gameplay Options → Language: English**）切换语言，或直接按 **`F9`** 键即时切换。
- 配置文件保存在 `<游戏目录>\BepInEx\config\com.tbw.simplifiedchinese.cfg`：

```ini
[General]
Language = zh-CN
ToggleHotkey = F9

[Diagnostics]
LogUntranslated = false
```

将 `LogUntranslated = true` 临时开启后，当前可见界面中未匹配（`[MISS]`）或残留未译英文（`[PARTIAL]`）的字符串会记录到 `<游戏目录>\BepInEx\plugins\TBWSimplifiedChinese\untranslated.log`（启动时自动合并历史记录，不会清空先前会话），方便排查漏译。

## 卸载方式

如需恢复未修改的原版英文游戏，从游戏安装目录删除 `winhttp.dll`、`doorstop_config.ini`、`.doorstop_version`、`changelog.txt` 及 `BepInEx` 文件夹即可（若仅卸载本汉化插件，只删除 `BepInEx\plugins\TBWSimplifiedChinese` 目录即可）。

## 开源协议与免责声明

本仓库采用多协议分块授权（完整适用范围见根目录 [`LICENSE`](LICENSE)）：

| 内容类别 | 对应路径 | 适用协议 |
| :--- | :--- | :--- |
| **插件源码与工具脚本** | `src/`、`scripts/` | [MIT License](LICENSES/MIT.txt) |
| **原创汉化文本、译名表与文档** | `translations/`、`translated/`、`GLOSSARY.md`、`docs/`、`README*.md` | [CC BY-NC-SA 4.0](LICENSES/CC-BY-NC-SA-4.0.txt) |
| **内置中文字体文件** | `fonts/` | [SIL OFL 1.1](fonts/LICENSE.txt) |
| **原版游戏版权与素材** | 原版英文键/文本、Ink 脚本结构、`screenshots/` | All Rights Reserved (Suspicious Developments) |

- **未打包的外部运行依赖：** 本仓库不包含 BepInEx 5（LGPL-2.1）或 Harmony（MIT）二进制文件，请由用户按各自协议自行获取安装。
- **免责声明：** 本项目为《战术破门巫师队》（*Tactical Breach Wizards*）的非官方、非商业性质民间汉化模组，使用前需拥有正版游戏。《战术破门巫师队》及其所有原版文本、对话脚本、美术资源、商标与游戏截图的版权均归 **Suspicious Developments** 所有。本项目与原开发商无任何官方关联或背书；如权利方有任何异议或要求，维护者将第一时间配合处理。
