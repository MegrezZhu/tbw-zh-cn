# 《战术破门巫师队》简体中文汉化补丁 (Tactical Breach Wizards)

[English](README.md) | **简体中文**

《战术破门巫师队》（*Tactical Breach Wizards*）的免费非破坏性简体中文汉化模组（基于 BepInEx 5）。**不修改**原版游戏文件、资源包或存档，支持随时按 **`F9`** 实时切换中英文、在游戏设置中切换对话字体，并覆盖全部剧情、界面、提示与 8 张结局剧情插图。

[安装教程](#安装教程) · [更新与卸载](#更新与卸载) · [常见问题](#常见问题) · [效果预览](#效果预览) · [开发者与源码构建](#开发者与源码构建)

---

## 安装教程

安装只需约 2 分钟，一共 **5 步**。首次安装需要先下载 **2 个压缩包**：

1. **BepInEx 5（前置框架）：** 前往 [BepInEx 发布页](https://github.com/BepInEx/BepInEx/releases)，下载最新的 **`BepInEx_win_x64_5.4.x.zip`**（例如 `BepInEx_win_x64_5.4.23.6.zip`）。
   > [!IMPORTANT]
   > 请务必选择 **5.4.x 的 `win_x64`** 版本，**不要**下载 `BepInEx 6` 或 `x86`。
2. **本汉化补丁：** 前往 [本仓库发布页](https://github.com/MegrezZhu/tbw-zh-cn/releases)，下载最新的 **`TBWSimplifiedChinese-v*.zip`**（**不要**下载 `Source code`）。

### 第 1 步：打开游戏根目录

在 Steam 库中右键《战术破门巫师队》（*Tactical Breach Wizards*）→ **管理** → **浏览本地文件**，打开的文件夹就是**游戏根目录**。

（Windows 默认路径通常为 `C:\Program Files (x86)\Steam\steamapps\common\Tactical Breach Wizards`，请以 Steam 实际打开的位置为准。）

### 第 2 步：安装 BepInEx 5，并先运行一次游戏生成配置

1. 将 `BepInEx_win_x64_5.4.x.zip` **直接解压**到游戏根目录。
   - 确认 `BepInEx` 文件夹和 `winhttp.dll` **直接**和 `Tactical Breach Wizards.exe` 在同一层，**不要**多套一层 `BepInEx_win_x64_xxx` 文件夹。
   - *Linux / Steam Deck 用户：* 还需在 Steam 右键游戏 → **属性** → **启动选项** 中填入 `WINEDLLOVERRIDES="winhttp=n,b" %command%`。
2. 通过 Steam **启动一次游戏**，看到主界面后再**退出**。
   - 这一步会自动生成 `BepInEx\config\BepInEx.cfg`（刚解压完时该文件还不存在）。

### 第 3 步：修改 `BepInEx.cfg`（必需，只改一个词）

1. 在游戏根目录中，依次打开 **`BepInEx` → `config`**，找到 **`BepInEx.cfg`**（如果 Windows 隐藏了文件扩展名，显示的名称就是 `BepInEx`）。
   > [!WARNING]
   > 请确认文件名正确：**不要**打开根目录的 `doorstop_config.ini`，也**不要**打开同目录的 `com.tbw.simplifiedchinese.cfg`。
2. **右键** `BepInEx.cfg` → **打开方式 → 记事本**。
3. 就在文件最开头（大约第 9–17 行；也可按 `Ctrl+F` 搜索**英文半角** `[Chainloader]` 或 `HideManagerGameObject`，注意**不要**用中文括号 `【】`），找到：
   ```ini
   [Chainloader]
   ...
   HideManagerGameObject = false
   ```
4. 将 `false` 改为 **`true`**：
   ```ini
   HideManagerGameObject = true
   ```
5. 按 **`Ctrl+S`** 保存，然后关闭记事本。

<details>
<summary>为什么要改这一项？（可选阅读）</summary>

游戏使用 Unity 2019 的 New Input System，BepInEx 会在首场景加载完成前初始化；开启 `HideManagerGameObject = true` 可防止 Unity 启动时过早销毁 BepInEx 管理器对象，确保插件的 `Start()`、`Update()` 与热键/场景刷新正常工作。

</details>

### 第 4 步：解压汉化补丁

将 `TBWSimplifiedChinese-v*.zip` **直接解压**到游戏根目录（与第 2 步相同；如系统提示合并或覆盖文件夹，选择**是**）。

完成后，正确的目录结构应如下所示：

```text
Tactical Breach Wizards/                 ← 游戏根目录
├── Tactical Breach Wizards.exe
├── winhttp.dll                          ← 必须直接在这里（不能多套一层文件夹）
├── doorstop_config.ini
└── BepInEx/
    ├── config/
    │   └── BepInEx.cfg                  ← 第 3 步用记事本修改这个文件
    ├── core/
    └── plugins/
        └── TBWSimplifiedChinese/        ← 汉化补丁在这里
            ├── TBWSimplifiedChinese.dll
            ├── fonts/
            └── translations/
```

### 第 5 步：启动游戏

通过 Steam 正常启动游戏即可，默认显示**简体中文**。

- **随时切换中英文：** 按 **`F9`** 键，或进入 **设置 → 游戏设置 → 语言：简体中文**（英文界面为 **Options → Gameplay Options → Language: English**）。
- **切换对话字体：** 在 **设置 → 游戏设置** 中可在 **打字机**（霞鹜漫黑）与 **普通**（更纱黑体）之间实时切换。

---

## 更新与卸载

- **更新汉化补丁：** 下载新版 `TBWSimplifiedChinese-v*.zip`，直接解压到游戏根目录覆盖 `BepInEx\plugins\TBWSimplifiedChinese\` 即可。无需重装 BepInEx，无需重新修改 `BepInEx.cfg`，也不会影响存档。
- **仅卸载汉化补丁：** 删除游戏根目录下的 `BepInEx\plugins\TBWSimplifiedChinese` 文件夹。
- **彻底卸载（含 BepInEx）：** 删除游戏根目录下的 `winhttp.dll`、`doorstop_config.ini`、`.doorstop_version`、`changelog.txt` 以及 `BepInEx` 文件夹。

---

## 常见问题

<details>
<summary><strong>1. 打开 <code>BepInEx</code> 后没有 <code>config</code> 文件夹或 <code>BepInEx.cfg</code>？</strong></summary>

最常见的原因有 4 个，请依次排查：
1. **解压多套了一层文件夹：** 打开游戏根目录，检查 `winhttp.dll` 是否与 `Tactical Breach Wizards.exe` 在同一层。如果它们被包在 `BepInEx_win_x64_xxx\` 里，请把里面的所有文件和文件夹剪贴出来放到游戏根目录。
2. **还没先启动一次游戏：** 必须先启动游戏到主界面再退出，BepInEx 才会生成 `config\BepInEx.cfg`。
3. **版本下错了：** 请确认下载的是 **BepInEx 5.4.x 的 `win_x64`**，不是 `BepInEx 6` 或 `x86`。
4. **Linux / Steam Deck 平台：** 请确认已在 Steam 启动选项中添加 `WINEDLLOVERRIDES="winhttp=n,b" %command%`。

</details>

<details>
<summary><strong>2. 打开了文件，但找不到 <code>[Chainloader]</code> 或 <code>HideManagerGameObject</code>？</strong></summary>

只要是正常 **BepInEx 5.4.x** 生成的 `BepInEx.cfg`，一定会在文件开头（约第 9–17 行）自带 `[Chainloader]`。找不到通常是：
1. **开错了文件：** 检查是不是打开了根目录的 `doorstop_config.ini`（里面是 `[General]` / `[UnityMono]`），或 `config` 里的 `com.tbw.simplifiedchinese.cfg`（里面是 `[General]` / `[Diagnostics]`）。
2. **搜错了括号：** 请用**英文半角** `[Chainloader]` 或直接搜 `HideManagerGameObject`，不要复制成中文全角 `【Chainloader】`。
3. **装了非 5.4.x 版本：** 请重新核对第 2 步下载的 BepInEx 压缩包文件名是否为 `BepInEx_win_x64_5.4.x.zip`。

</details>

<details>
<summary><strong>3. 双击 <code>BepInEx.cfg</code> 打不开，或者看不到 <code>.cfg</code> 后缀？</strong></summary>

- `.cfg` 是纯文本文件，请**右键 → 打开方式 → 记事本**（如果列表中没有，点“选择其他应用”找到记事本）。
- Windows 默认会隐藏文件扩展名，只要路径在 `BepInEx\config\` 下，看到名为 `BepInEx` 的文件就是它。

</details>

<details>
<summary><strong>4. 进游戏还是英文 / 翻译不全 / 按 <code>F9</code> 没反应？</strong></summary>

1. 回到 `BepInEx\config\BepInEx.cfg`，确认 `HideManagerGameObject = true` 已保存（没有漏按 `Ctrl+S`）。
2. 确认第 4 步下载的是 `TBWSimplifiedChinese-v*.zip`（而不是 `Source code`），且 `BepInEx\plugins\TBWSimplifiedChinese\` 内存在 `TBWSimplifiedChinese.dll`、`fonts\` 和 `translations\`。
3. 如发现个别漏翻需要反馈，可打开下方[插件配置](#插件配置进阶)中的 `LogUntranslated = true` 收集 `untranslated.log` 并提交 Issue。

</details>

<details>
<summary><strong>5. 会影响存档或 Steam 成就吗？</strong></summary>

不会修改任何原版 `.exe`、`.assets` 资源或存档文件，模组也不干预 Steam 成就逻辑；随时卸载即可恢复原版英文。

</details>

---

## 效果预览

- **主菜单（粗体界面字体 + 终端无衬线字体）：**  
  ![主菜单预览](screenshots/main_menu.png)
- **剧情对话 — 打字机字体（霞鹜漫黑 Regular）：**  
  ![打字机对话预览](screenshots/dialogue_typewriter.png)
- **剧情对话 — 普通字体（更纱黑体 UI SC SemiBold）：**  
  ![普通对话预览](screenshots/dialogue_plain.png)
- **战术战斗界面（技能栏、消耗徽标、悬停提示与回合阶段引导）：**  
  ![战斗界面预览](screenshots/combat_hud.png)
- **关卡通关结算界面（区域肃清标题、目标状态与统计面板）：**  
  ![结算界面预览](screenshots/level_end.png)
- **游戏设置（内置 `语言：简体中文` 与 `对话字体` 实时切换）：**  
  ![游戏设置预览](screenshots/gameplay_options.png)

---

## 主要特性

- **全量文本覆盖：** 包含全部 **149 个 Ink 对话脚本**（`3,171` 条对白与选项）、**3,115 条静态词条**（界面、技能、专长、状态、教学、开发者评注、拍立得与关卡）以及 **522 条动态正则规则**（战斗 HUD、悬停提示、事件日志、随机敌人名与目标等）。
- **风格匹配的内置中文字体：** 内置 4 款采用 **SIL OFL 1.1** 协议的简体中文字体（未来荧黑紧缩/常规、霞鹜漫黑、更纱黑体 UI SC），分别匹配原版标题、按钮、打字机/档案与正文风格，并支持游戏内实时切换对话字体。
- **中文逐字打字机动画：** 剧情对话气泡与 `WordByWordText` 按单个汉字节奏逐字显示，带中文标点停顿与平衡音效频率，无多余半角空格。
- **8 张结局剧情插图就地汉化：** 针对将英文直接绘制在 `Texture2D` 中的 8 张剧情结局插图，通过运行时程序化渐变遮罩与原生 `TextMeshProUGUI` 覆盖（不打包或分发任何原版游戏美术资源），同样支持 `F9` 实时切换。
- **排版与对齐适配：** 规范化中文标题字体行高基线以避免 `装扮` 面板重叠，并动态锚定阴谋板人物档案便利贴到对应中文短语位置。
- **实时中英切换：** 支持在 **设置 → 游戏设置** 或按 **`F9`** 键即时切换。

---

## 开发者与源码构建

本节面向希望调整配置、排查漏翻、查阅实现或从源码自行构建的贡献者。

### 插件配置（进阶）

插件配置文件位于 `<游戏目录>\BepInEx\config\com.tbw.simplifiedchinese.cfg`（与第 3 步修改的 `BepInEx.cfg` 是两个不同文件）：

```ini
[General]
Language = zh-CN
ToggleHotkey = F9

[Diagnostics]
LogUntranslated = false
```

将 `LogUntranslated = true` 临时开启后，当前可见界面中未匹配（`[MISS]`）或残留未译英文（`[PARTIAL]`）的字符串会记录到 `<游戏目录>\BepInEx\plugins\TBWSimplifiedChinese\untranslated.log`（启动时自动合并历史记录，不会清空先前会话）。

<details>
<summary><strong>技术规格、字体映射与架构说明</strong></summary>

- **目标运行环境：** *Tactical Breach Wizards*（Unity `2019.4.41f1` x64 Mono），C# 5.0 / BepInEx 5 / Harmony。
- **文本与覆盖范围：**
  - `translations/ink/`：**149** 个 Ink JSON 脚本（`3,171` 条对白与选项片段）。
  - `translations/strings.json`：**3,115** 条静态词条（含 `\r\n`/`\r` 归一化共 `3,144` 个运行时精确键值，0 大小写冲突）。
  - `translations/patterns.json`：**522** 条有序 `.NET` 正则规则（支持组合式说话人/富文本装饰剥离与深度受限的递归捕获组翻译）。
  - `src/CreditsImageOverlay.cs`：为 **8** 张剧情结局插图（`credits_rion_reactor`、`credits_rion_chapel`、`credits_dall_front`、`credits_dall_leader`、`credits_jen_agency`、`credits_jenBanks_agency`、`credits_banks_deathcare`、`credits_jen_search`）生成 **55** 个四角双线性渐变羽化贴片与 **3** 个带裁切线的圆形印章环，自动匹配 `preserveAspect` 矩形与 `CanvasGroup.alpha`，并为 `<s>` 预加载 `_` 字形。
- **内置字体角色（`fonts/`，详见 `fonts/LICENSE.txt`）：** 渲染为 `72pt`（`8px` 边距）`SDFAA` 动态 `2048x2048` 多图集 `TMP_FontAsset`（保留 Windows 系统字体兜底，并兼容传统 `UnityEngine.UI.Text`）：
  - **BoldUI（`theboldfont*` / `The Bold Font*`）：** `tbw_ui_bold.otf` — *Glow Sans SC Condensed Bold v0.93*（`0.90x`）
  - **HeavyDisplay（`Archivo-Black*`）：** `tbw_display_heavy.otf` — *Glow Sans SC Normal Bold v0.93*（`0.94x`）
  - **Typewriter（`atwriter*`、`Sitka*`）：** `tbw_typewriter.ttf` — *LXGW Marker Gothic Regular v1.012*（`1.02x`）
  - **TacticalSans（`Bahnschrift*`、`OpenSansRegular`、`LiberationSans` 及全局后备）：** `tbw_tactical_sans.ttf` — *Sarasa UI SC SemiBold v1.0.44*
  - 在动态图集分页与 `TMP_MaterialManager.GetFallbackMaterial` 中统一配置 `FilterMode.Bilinear`、`anisoLevel = 4` 与各角色字重/描边/阴影安全上限（`_FaceDilate`、`_WeightBold`、`_Sharpness`、`UNDERLAY_ON`、`OUTLINE_ON`、`GLOW_ON`）。
- **CJK 打字机：** `SpeechBubble` 与 `WordByWordText` 单字分词，间隔缩放 `0.56x`，支持中文标点停顿（`，；。！？：……`）、每两字一次音效节流与 `<alpha=#00>` 隐藏尾段标签剥离。
- 更多内部实现与贡献规范请参阅 [`docs/ARCHITECTURE.md`](docs/ARCHITECTURE.md)、[`docs/CONTRIBUTING.md`](docs/CONTRIBUTING.md) 与 [`GLOSSARY.md`](GLOSSARY.md)。

</details>

<details>
<summary><strong>仓库目录结构</strong></summary>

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
│   ├── ARCHITECTURE.md          # 插件 Hook、字体回退、覆写与 Ink/UI 架构设计
│   └── CONTRIBUTING.md          # 翻译校对与游戏更新后的维护指南
├── fonts/                       # 内置 SIL OFL 1.1 简体中文字体
│   ├── LICENSE.txt              # 字体来源与 SIL OFL 1.1 许可全文
│   ├── tbw_ui_bold.otf          # 未来荧黑 Condensed Bold
│   ├── tbw_display_heavy.otf    # 未来荧黑 Normal Bold
│   ├── tbw_typewriter.ttf       # 霞鹜漫黑 Regular
│   └── tbw_tactical_sans.ttf    # 更纱黑体 UI SC SemiBold
├── screenshots/                 # 项目预览截图
├── src/                         # C# 5.0 BepInEx/Harmony 插件源码
│   ├── Plugin.cs
│   ├── FontPatch.cs
│   ├── TranslationManager.cs
│   ├── TextAndInkPatches.cs
│   ├── OptionsUiPatch.cs
│   └── CreditsImageOverlay.cs   # 8 张结局剧情插图运行时程序化覆盖
├── scripts/                     # 提取、校验、覆盖率审计、组装与构建脚本
│   ├── build_plugin.ps1
│   ├── package_release.ps1
│   ├── validate_ink.ps1
│   ├── audit_coverage.ps1       # 真实 DLL 全量覆盖率与反射回归审计（591 项检查）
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

</details>

<details>
<summary><strong>从源码编译、校验与打包</strong></summary>

需要：
- 已安装正版 *Tactical Breach Wizards*（含 `BepInEx 5`）
- Windows .NET Framework 4.x `csc.exe`（`C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`）
- PowerShell 5.1+
- Python 3.8+（提取与组装脚本仅依赖标准库）

在仓库根目录运行：

```powershell
# 编译并部署到游戏目录（可选：-GameDir "<path>" 指定路径，-SkipDeploy 仅输出到 build\）
powershell -ExecutionPolicy Bypass -File .\scripts\build_plugin.ps1

# 校验 149 个 Ink 脚本、3,115 条静态词条（0 大小写冲突）与 522 条 .NET 正则规则
powershell -ExecutionPolicy Bypass -File .\scripts\validate_ink.ps1

# 对真实插件 DLL 运行全量覆盖率与反射审计（591 项检查）
powershell -ExecutionPolicy Bypass -File .\scripts\audit_coverage.ps1

# 一键构建、校验并打包 Release 压缩包（build\TBWSimplifiedChinese-v<version>.zip + .sha256）
powershell -ExecutionPolicy Bypass -File .\scripts\package_release.ps1
```

</details>

---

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
