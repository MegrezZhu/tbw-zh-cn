# 《战术破门巫师队》(Tactical Breach Wizards) 简体中文翻译词汇表与规范

## 一、 核心译名表 (Terminology Glossary)

### 游戏与核心概念
- Tactical Breach Wizards -> 战术破门巫师队
- Breach -> 破门（语境为动作时可译“破门突袭”/“破门”）
- Rewind -> 回溯
- Foresight / Foresee -> 预见
- Predictive Turn -> 预演回合
- Confidence Goal -> 信心目标
- Anxiety Dream -> 焦虑梦境
- Proving Grounds -> 试炼场
- Story Mode -> 剧情模式
- Skirmish / Encounter -> 遭遇战
- Defenestrate / Defenestration -> 推窗坠落 / 窗杀（动词：推窗扔出 / 推下窗户；统计项保留幽默感，如“窗杀数”/“推窗破敌”）
- Knockback -> 击退
- Knockback Damage -> 碰撞伤害 / 击退伤害
- Mana -> 法力
- Action Point / Action -> 行动点
- Movement -> 移动力 / 移动
- Overwatch -> 监视射击（或“警戒”）
- Armour / Armor -> 护甲
- Shield -> 护盾
- Health -> 生命值
- Stability -> 稳固度 / 抗击退
- Perk -> 专长
- Perk Point -> 专长点
- Attunement -> 调谐（专长系统别名如有出现按语境翻译）
- Turn -> 回合
- End Turn -> 结束回合
- Execute / Commit -> 执行 / 确认行动

### 主要角色与职业 (Characters & Classes)
- Zan Vesker -> 赞恩·维斯克（简称：赞恩）
- Navy Seer -> 海军先知
- Jen Kellen -> 珍·凯伦（简称：珍）
- Witch Cop -> 女巫警探
- Storm Witch -> 风暴女巫
- Banks -> 班克斯
- Necromedic -> 死灵医官
- Dall -> 达尔
- Riot Priest -> 防暴牧师
- Rion -> 莱昂
- Druid Hitman -> 德鲁伊杀手
- Liv Kennedy -> 丽芙·肯尼迪（简称：丽芙）
- Moss -> 莫斯
- Bori -> 博里
- Sabin -> 萨宾
- Jida -> 吉达
- Kalan -> 卡兰（地名/章节名）

### 阵营、地点与敌方单位 (Factions, Places & Enemies)
- Navy -> 海军
- DSR (Democratic Socialist Republic) -> 民主社会共和国（对话简称可保留 DSR 或译“民社国”，视语境自然流畅）
- Medil -> 梅迪尔
- Medilan -> 梅迪尔人 / 梅迪尔的
- Reactor / Blade Reactor -> 反应堆 / 利刃反应堆
- Church of the Traffic Warlock / Traffic Warlock -> 交通术士教会 / 交通术士
- Chronomancer -> 时间法师
- Pyromancer -> 烈焰法师
- Siege Cleric -> 攻城牧师
- False Prophet -> 伪先知
- Rushwater -> 急水市
- Fort Osprey -> 鱼鹰堡
- Villa Medil -> 梅迪尔庄园
- Stone Table -> 石桌议会 / 石桌
- Craft Coffin -> 工艺棺材（专有名词直译带出荒诞感）
- Superheavy -> 超重甲兵
- Riot Block -> 防暴盾块
- Turret -> 炮塔
- Neutraliser Field -> 中和力场
- Stun Coffin -> 眩晕棺

### 技能与状态 (Abilities & Statuses)
- Witch Bolt -> 女巫箭
- Chain Bolt -> 连锁闪电
- Gale Grenade -> 狂风手雷
- Static -> 静电
- Swap -> 换位
- Predictive Shot / Snap Shot -> 预判射击 / 瞬射
- Time Boost -> 时间加速
- Supporting Fire -> 火力支援
- Mildfire -> 温火
- Brittle -> 脆弱
- Stunned -> 眩晕
- Rabid -> 狂暴
- Poisoned -> 中毒
- Hacked -> 被黑入
- Transfer / Transference -> 转移

### UI 与设置项 (UI & Options)
- Continue -> 继续游戏
- New Game -> 新游戏
- Jump to Stage -> 跳转关卡
- Options -> 设置 / 选项
- Gameplay Options -> 游戏设置
- Controls -> 控制设置
- Video / Audio -> 视频 / 音频
- Quit -> 退出
- Back -> 返回
- Resume -> 继续
- Restart Level -> 重开本关
- Screenshake -> 屏幕震动
- Laser sights -> 激光瞄准线
- Dialog font -> 对话字体
- Gameplay UI -> 游戏界面缩放
- Developer Commentary -> 开发者解说

## 二、 翻译格式与质量规范 (Formatting & Style Rules)

1. **严格保留所有富文本与占位符标签**：
   - 原样保留 `<color=...>`, `</color>`, `<i>`, `</i>`, `<b>`, `</b>`, `<br>`, `<sprite=...>`, `<sprite name="..." color="...">`, `<alpha=...>`, `<s>`, `</s>`, `NewLine`, `\n`, `\r\n`, `{0}`, `{1}`, `{2}` 等所有标签与格式占位符。
   - 若原字符串首尾带有刻意保留的空格（例如 `"Gameplay UI: "`、`" to spend"`、`"+1 "`），译文也需在对应位置保持合理空格或标点衔接，避免拼接后粘连。
2. **对白风格与标点**：
   - 保持原作《战术破门巫师队》幽默、毒舌、干练的战术喜剧对白风格，角色口吻鲜明：赞恩偏军旅冷面吐槽，珍活泼话多，班克斯古怪热情，达尔沉稳带点狠劲，莱昂桀骜不驯。
   - 对话中使用规范简体中文全角标点（`，。！？：；……“”（）`）。不要使用机翻腔（如过度的“哦，我的天哪”或生硬的“你确定你要做这件事吗”）。
3. **UI 与按钮简洁性**：
   - 菜单按钮、HUD 提示、状态名和技能标签必须简练紧凑，避免超出文本框边界导致截断或重叠。
4. **专有名词一致性**：
   - 严格遵循上方词汇表，全文本 149 个对话脚本与 UI/技能/专长文本保持完全一致的译名。
