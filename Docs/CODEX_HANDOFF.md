# 《大肥鱼快跑 / Chubby Whale Run》项目交接总册（Codex / GPT 接手指南）

> **更新时间**：2026-12-17
>
> **P7 进度**　四海域专属地形已接入本地工程，包含热泉 v16、刷新保底、Boss 互斥和开发验收场景。下文第四、五节记录接手时的设计稿，实际落地规则与测试边界见 [P7 特殊地形验收](P7_SPECIAL_TERRAIN.md)。尚未发布。
>
> **主工程目录**：`d:\jiuhua_games\ChubbyWhaleRun_Unity`  
> **外置伴生工具目录**：`d:\jiuhua_games\whale_run_tools`  
> **Git 仓库**：`https://github.com/jiuhua2026/chubby_whale_run_unity`（`main` 源码主分支 + `gh-pages` WebGL 静态部署分支）  
> **在线试玩地址**：[Cloudflare Pages（主站）](https://chubby-whale-run.pages.dev/) ｜ [GitHub Pages（镜像）](https://jiuhua2026.github.io/chubby_whale_run_unity/)  
> **配套架构文档**：[Docs/ARCHITECTURE.md](ARCHITECTURE.md)（包含引擎尺度、URP Sorting Layer 与基础物理红线，本文不重复罗列）

---

## 一、我们是一款什么样的 2D 跑酷游戏？

《大肥鱼快跑 / Chubby Whale Run》是一款从早期 Godot 原型完整重构迁移至 Unity 2D（URP）的**深海像素风横版跑酷 + 轻度模拟经营**游戏，具备**双核玩法循环**：

1. **核心动作循环：深海跑酷 × 黑鲸娘 Boss 追击**
   - **主角（蓝鲸娘）**：拥有可变高一段跳、**`0.34s` 360° 前空翻二段跳（配冰蓝水涡与残影）**、低姿态滑铲、空中速降、土狼时间（`0.10s`）、预输入缓冲（`0.12s`）、擦身积攒冲刺能量（无敌疾冲 + 撞碎障碍）与水泡护盾。
   - **追击压迫感（黑鲸娘 Boss）**：并非普通纯障碍躲避跑酷——身后有持续逼近的黑鲸娘追兵与深海水压暗幕；撞击普通障碍会触发 `40%` 减速导致黑鲸娘迫近，周期性触发 Boss 弹幕、突袭扑咬与狂暴阶段。
   - **四大深海海域循环**（每 `550 m` 袋式洗牌轮换，首段固定沉船蓝渊，Boss 狂暴/弹幕期锁定不切区）：
     1. `classic` — **沉船蓝渊**（深海沉船木梁、货桶与船骨）
     2. `bioluminescent` — **荧光藻海沟**（幽蓝荧光藻丛与深海菌脉）
     3. `glacial` — **冰晶极海**（寒冰晶柱与冰链悬障）
     4. `thermal` — **热泉熔脊**（紫黑玄武岩、金晶柱与炽热熔岩）
2. **外围养成循环：采集水草食材 × 「鲸堡小店」（老爹汉堡店风多工位经营）**
   - 跑酷途中采集水草食材（受保鲜兜容量限制）带回海底小店；
   - 在多工位「鲸堡小店」（点单台 / 料理台 / 出品服务）接待 9 位性格各异的深海顾客、制作 6 道海洋汉堡料理赚取金币；
   - 金币用于升级保鲜兜/小店/出航料理 Buff，以及解锁 6 套蓝鲸娘换装皮肤与 26 项成就。

---

## 二、项目框架与核心脚本地图

底层尺度（`PPU = 64`）、10 层 Sorting Layer 与核心数值见 [Docs/ARCHITECTURE.md](ARCHITECTURE.md)。下表按目录列出全部关键代码入口：

### 1. 运行时核心（`Assets/_Project/Scripts/Runtime/` → 程序集 `ChubbyWhale.Runtime`）
| 模块 | 核心脚本 | 职责摘要 |
| :--- | :--- | :--- |
| **`Core/`** | `GameFlowController.cs` | 全局总控：串联菜单、开场演出、跑酷开跑/结算、暂停、小店/换装/成就界面流转 |
| | `AutoPilotAgent.cs` | AI 自动跑酷代理：用于 PlayMode 自动化耐力跑测与新地形可通行性回归验证 |
| **`Player/`** | `PlayerController.cs` | 玩家刚体移动（`MoveAndSlide2D`）、一段跳/二段跳（`0.34s` 翻滚）、滑铲、速降、受击掉速、冲刺与水泡护盾 |
| | `WhaleAnimatorBridge.cs` / `WhaleSkinAnimationSO.cs` | 6 套角色皮肤帧动画驱动与冲刺/二段跳动作桥接 |
| | `DashAfterimagePool.cs` | HDR 冲刺残影、二段跳水涡残影与像素气泡对象池 |
| **`World/`** | `TerrainGenerator.cs` / `TerrainChunk.cs` | 流式区块对象池管理、地形 Mesh/顶檐/拐角/断崖暗幕构建（含跨海域 36px 羽化拼接） |
| | `TerrainSequencePlanner.cs` / `TerrainComposer.cs` / `TerrainPatterns.cs` | 节奏编排器、难度驱动的地形图案生成（平地、缓阶、高矮障碍、2 格高差断崖、安全起跑与 Boss 弹幕安全模式） |
| | `SolvabilityChecker.cs` | R1～R8 物理可解性硬门控（拦截不可跳跃/不可滑铲/死锁组合） |
| | `BiomeDeck.cs` / `BiomeBackdropController.cs` / `AmbientSeaFxController.cs` | 四海域确定性袋式洗牌、3.5s 跨海域背景交叉淡入与 6 种海域生态背景生物 |
| | `TerrainHazardTrigger.cs` / `NearMissGate.cs` / `PlantPickup.cs` | 低矮/高耸/悬顶障碍触发盒、擦身冲刺充能门、水草食材拾取物 |
| **`Chase/`** | `ChaseDirector.cs` / `ChaserController.cs` / `BossProjectilePool.cs` / `DeathWallController.cs` | 黑鲸娘追击导演、弹幕池、扑咬预警、狂暴血条与左侧死亡水压墙 |
| **`Camera/`** | `FollowCamera2D.cs` | 横版平滑跟随相机与镜头微震（后续热泉 `+765px` 登顶与新基准 Y 跟随核心改造点） |
| **`FX/`** | `PixelFxPlayer.cs` | 像素特效序列帧播放器（对接 `FxCatalogSO`） |
| **`Config/`** | `GameConfigSO.cs` / `DifficultyConfigSO.cs` / `BiomeConfigSO.cs` / `BiomeCatalogSO.cs` / `CoreCatalogs.cs` / `FxCatalogSO.cs` / `AudioCatalogSO.cs` / `UiSpriteCatalogSO.cs` | ScriptableObject 单一事实来源配置目录（实际资产在 `Assets/_Project/Configs/`） |
| **`Services/`** | `GameStateService.cs` / `SaveService.cs` / `AudioService.cs` | 全局状态/模式/事件总线、JSON 本地存档、12 声道 SFX 池与 BGM 淡入淡出/水下低通滤波 |
| **`UI/`** | `HudView.cs` / `MainMenuView.cs` / `ShopView.cs` / `PapaShopRecipes.cs` / `WardrobeView.cs` / `AchievementsView.cs` / `AchievementToastView.cs` / `SettingsView.cs` / `PauseView.cs` / `OpeningIntroView.cs` / `TransitionCurtain.cs` / `DeepSeaThemeFactory.cs` / `ResponsiveCanvasScaler.cs` / `ChaseVignetteFx.cs` | 全套 1280×720 像素风 UGUI 视图与老爹风多工位鲸堡小店交互 |

### 2. 编辑器工具（`Assets/_Project/Scripts/Editor/` → 程序集 `ChubbyWhale.Editor`）
- `TextureImportPostprocessor.cs` / `AudioImportPostprocessor.cs`：自动守护像素 `PPU=64 / Point / Uncompressed` 与音频压缩规范。
- `P1AssetCreator.cs` ～ `P5AssetCreator.cs`、`ProjectSetupUtility.cs`：分阶段批量生成 ScriptableObject 配置、SpriteAtlas 与 `Main.unity` 场景装配工具。
- `P6BuildTool.cs`：Windows / WebGL 命令行构建入口。

### 3. 自动化测试（`Assets/_Project/Tests/`）
- **EditMode (`ChubbyWhale.Tests`)**：`BiomeDeckTests.cs`、`ChaseDirectorTests.cs`、`DifficultyAndStateTests.cs`、`PlayerPhysicsTests.cs`、`SaveAndFlowTests.cs`、`TerrainSolvabilityTests.cs`（此前已达 `26/26` 全绿）。
- **PlayMode (`ChubbyWhale.PlayModeTests`)**：`AutoPilotEnduranceTests.cs`（AI 长时间耐力跑）、`MediaCaptureTests.cs`（宣传截屏）、`UiVisualAuditTests.cs`（UGUI 几何溢出巡检）。

---

## 三、外置伴生工具目录详解：`d:\jiuhua_games\whale_run_tools`

该目录位于 Unity 仓库外部，**不随游戏构建打包**，用于离线生成像素帧特效精灵表与管理音频原始母带：

| 路径 | 作用与内容 | Codex 使用注意事项 |
| :--- | :--- | :--- |
| `pixelfx/` | 基于 Node.js 的离线像素特效渲染引擎（`src/` 核心算法、`tools/lib/fxlib.mjs` 导图库、`gallery/` 样例、`skills/`、`package.json`） | 需要 Node.js 环境，依赖已安装在 `pixelfx/node_modules/` |
| `export_fx.mjs` | 一键批量渲染特效精灵表、生成 Contact Sheet 预览并刷新目录的脚本（467 行，含生态/动作/Boss/小店/UI 色板） | **重要排坑**：脚本第 13 行 `const GAME_ROOT = "D:\\jiuhua_games\\chubby_whale_run"` 仍指向历史 Godot 原型目录！若要在 Unity 中新增离线特效，请先修改导出路径或将导出的 PNG 手动复制到 `Assets/_Project/Art/fx/` 并登记到 `FxCatalogSO.asset` |
| `records/` | 28 张历史导出的特效 Contact Sheet 预览 PNG（如 `action_dash_shockwave_contact.png`、`chase_claw_swipe_contact.png`、`combat_tail_slash_contact.png`、`shop_coin_burst_contact.png` 等） | 查现有像素特效色板与帧节奏时的直观参考库 |
| `music/p0/` & `music/p1/` | BGM 候选曲与 SFX 原始音频库（含 `p0/00_试听清单与授权说明.md`、`bgm_01_menu`、`bgm_02_run`、`bgm_03_chase`、`sfx_selected` 以及 `p1/` 精修音效 11 个） | 均为 CC0/CC-BY 授权记录母带；实际进游戏使用的裁剪音频位于 Unity 工程 `Assets/_Project/Audio/` |

---

## 四、当前项目所处阶段与已完成里程碑

截至本次交接提交（`main` 分支已包含 `TerrainChunk.cs` 断崖黑边修复与干净工作区），项目已完成：
- ✅ **完整可玩闭环 + WebGL 线上发布**：从 Godot 迁移至 Unity 2022.3 LTS，完整落地跑酷主玩法、黑鲸娘追击 Boss、四大海域轮换、老爹风多工位鲸堡小店、换装/成就/存档与双站点 WebGL 在线版。
- ✅ **0.34s 前空翻二段跳系统**：一段跳最高约 `137 px (2.15 u)`，二段跳叠加最高约 `225 px (3.52 u)`，带 `0.34s` 360° 前空翻动画、冰蓝水涡特效与双残影。
- ✅ **二段跳适配地形与障碍体系**：实装各海域 `TallLow` 高耸陆障（需二段跳跨过）与普通低障原版 `1:1` 体型、2 格高差断崖地形，并修复 2 格高差断崖右侧黑边悬空 Bug（`TerrainChunk.cs` L574 `Mathf.Max`）。
- ✅ **四大海域差异化专属地形已完成全部玩法设计与视觉预览定稿**（详见下节，现已接入 P7）。

---

## 五、下一阶段核心任务交接：四大海域专属地形实装

> **立项背景**：针对跑酷玩法深度不足（面试反馈“地图变化仅停留在背景换皮”）的痛点，已为四大海域设计了**零重复模板、零违和生物造型、强结合二段跳与滑铲手感**的 4 套专属地形。  
> **归档资产位置**：已将 8 张去背清洁精灵与 7 张验收预览图/动态 GIF 打包进本仓库 `Docs/handoff_assets/`，Codex 可直接读取图片并导入 Unity！

### 1. 四大海域专属地形设计规范与归档资产表

| 海域 | 定稿状态 | 核心机制与精确数值红线（`PPU = 64`） | 归档精灵（`Docs/handoff_assets/sprites/`） | 视觉验收图（`Docs/handoff_assets/previews/`） |
| :--- | :--- | :--- | :--- | :--- |
| **1. 沉船蓝渊** (`classic`) | ✅ 已定稿，可直接实装 | **落地破腹古沉船（上下双路线，零断崖、零浮空）**：<br>• **上路（单向甲板）**：顶高 **`185 px` (`2.89 u`)**，一段跳（`137 px`）上不去，必须**二段跳**（`225 px`）登船跑甲板；<br>• **下路（穿舱滑铲）**：空心船腹宽 `235 px`，中间断桅杆穿过甲板下探留 **`91 px` (`1.42 u`)** 净空——站立（`104 px`）撞桅杆触发常规受击减速，滑铲（`54 px`）丝滑钻过；<br>• **明确不做**：不需要“船底延迟自动起身保护”，撞头直接走普通受击即可；上路不需要额外奖励物品，躲过去就行。 | `sprite_01_sleek_galleon_clean_v6.png` (`917×508`) | `preview_v4_01_classic_galleon.png` |
| **2. 荧光藻海沟** (`bioluminescent`) | ✅ 已定稿，可直接实装 | **实心海床荧光大水泡 × `+3` 格超高台（零断崖、无生物元素）**：<br>• 平地海床冒出巨型半透明荧光水泡，踩中瞬间「啵」地迸裂出青绿荧光水花，赋予 `vy = jumpVelocity * 1.18f` 弹射并**重置二段跳（`_airJumpsRemaining = 1`）**，高飞跃上前方 **`+3` 格（`192 px`）实心超高台**；<br>• 错过水泡仍可用极限二段跳（`225 px > 192 px`）容错登台；水泡 `0.6s` 后复生。 | `sprite_02_biolum_giant_bubble_clean_v1.png` (`112×98`) | `preview_v4_02_biolum_high_ledge.png` |
| **3. 冰晶极海** (`glacial`) | ✅ 已定稿，可直接实装 | **全场唯一断崖碎裂冰桥 + 冰面滑铲微加速**：<br>• 踩中冰桥板触发抖动与碎冰粒子，**`0.35s` 后向下倾斜崩塌**（关闭碰撞箱坠落），逼迫快速衔接起跳；<br>• 附带 `BiomeIds.Glacial` 下滑铲速度 **`1.15×`** 微加速手感加成。 | `sprite_04_glacial_bridge_clean_v2.png` (`160×50`) | `preview_v4_03_glacial_ice_bridge.png` |
| **4. 热泉熔脊** (`thermal`) | 🎨 玩法定稿；若需进一步精绘 3 张火山壁/地板图可由 GPT 生图升级，或直接复用 v12 精修资产 | **喷发火山口 × 双层物理锁链吊桥 × 完整 `+765 px` 登顶重置新地平线**：<br>• **过渡带**：左右两侧各铺约 `7.5` 格（`480 px`）冷↔热熔岩渐融地板（左右镜像复用）；<br>• **严格高度递进（完整版 `+765 px` ≈ 12 格）**：<br>  1) 左·3 阶极限单跳火山坡：每级 `+90 px`，共 **`+270 px`**（踩上触发喷发+震屏）；<br>  2) **1 号物理吊桥**：高于左坡顶 **`+165 px`**（累计 `+435 px`，**需二段跳**）；<br>  3) **2 号物理吊桥**：高于 1 号吊桥 **`+165 px`**（累计 `+600 px`，**需二段跳**）；<br>  4) **右·巍峨火山大高台**：高于 2 号吊桥 **`+165 px`**（累计 **`+765 px`**，**需二段跳**）；<br>• **吊桥物理手感**：挂接原版 `Assets/_Project/Art/biomes/thermal/hazard/over_04_ext.png` 粗铁链；待机缓慢左右微晃（`±2~3°`），踩中触发 `6~8 px` 弹簧下沉回弹 + **偏心物理倾斜**（踩左半边左倾、踩右半边右倾，限幅 `±6.5°` 防卡脚）；<br>• **三阶段岩浆漫顶淹没动效（掉入即死）**：<br>  ① 膛内蓄压急涨至左峰顶；② 漫峰触发发光熔岩瀑布沿左 3→2→1 阶倾泻，左低谷自下而上积涨淹没左阶梯（水下隐约透暗红剪影，杜绝悬空垂直液面）；③ 汇成全屏无缝沸腾熔岩海，依次吞没 1 号与 2 号吊桥（爆火星 + 白橙蒸汽柱、桥体泛焦红减速），最终停在右高台顶下 **`6 px`** 处；<br>• **登顶重置地形基准（关键架构要求！）**：登顶右侧大高台跑过冷却过渡带后，**禁止画蛇添足做人工下坡回原海床**——直接把高台高度确立为后续常规跑酷区块的**新基准地平线 Y**（配合 `FollowCamera2D` 平滑跟随与背景视差 Y 轴锚定）。 | • `sprite_05_thermal_lava_pool_clean_v1.png` (`256×106`)<br>• `sprite_08_thermal_bridge_clean_v1.png` (`196×47`)<br>• `sprite_10_thermal_long_transition_clean_v3.png` (`480×148`)<br>• `sprite_12_volcano_slope_l_3step_clean_v2.png` (`785×589`)<br>• `sprite_13_volcano_wall_r_tall_clean_v2.png` (`843×1122`) | • `preview_v12_thermal_fine_panorama.png`<br>• `preview_v12_thermal_flood_storyboard.png`<br>• `preview_v12_thermal_eruption_flood.gif`<br>• `preview_v12_thermal_sprites_audit.png` |

### 2. Unity 实装推荐改造清单
1. **资产入库与配置扩展**：将上述精灵导入 `Assets/_Project/Art/biomes/<biome>/special/`（`PPU=64 / Point / Uncompressed`），在 `BiomeConfigSO.cs` 增补各海域专属地形精灵引用，并更新 4 个 `Biome_*.asset`。
2. **玩家与相机扩展**：
   - `PlayerController.cs`：在 `MoveAndSlide2D` 中增加**单向平台**（沉船甲板、碎裂冰桥、热泉物理吊桥：仅当 `dy <= 0` 且上一帧脚底 `>= surfaceY - 0.08f` 时踩住）与**倾斜桥面贴合跟随**；在 `BiomeIds.Glacial` 中接入 `1.15×` 冰面滑铲加速；提供公共接口给荧光水泡触发弹射与刷新 `_airJumpsRemaining = 1`、给热泉岩浆触发即死。
   - `FollowCamera2D.cs` & `BiomeBackdropController.cs`：确保角色攀爬热泉 `+765 px` 时相机 Y 轴平滑跟随不截顶，且背景视差在基准地平线抬升后无穿帮。
3. **程序化地形与可解性**：
   - `TerrainSequencePlanner.cs` / `TerrainComposer.cs` / `TerrainChunk.cs`：新增 `SpecialFeaturePlan` 结构挂载四海域特色段（在 `SafeStart`、`FlatOnly` 与 `BarrageSafeMode` 下禁止生成）；支持热泉登顶后动态抬升/重置后续区块生成的基准地平线 `baseHeightLevel`。
   - 新建独立组件脚本（如 `OneWayPlatform2D.cs`、`BiolumBounceBubble.cs`、`CrumblingIceBridge.cs`、`ThermalVolcanoEvent.cs`、`ThermalSuspensionBridge.cs`）。
   - `SolvabilityChecker.cs`、`AutoPilotAgent.cs` 与 `PlayerPhysicsTests.cs` / `TerrainSolvabilityTests.cs`：补齐四海域特色段的通行判定、AI 决策（特别是热泉 3 连二段跳上桥）与 EditMode 单元测试。

---

## 六、构建、测试与部署工作流

### 1. 日常代码编译（无需切进 Unity 等重编）
在 `d:\jiuhua_games\ChubbyWhaleRun_Unity` 下使用 PowerShell 5.1 调用 `MSBuild.exe`（完整命令见根目录 `AGENTS.md`）。

### 2. WebGL 线上更新流程（双站同步）
1. 在 Unity Editor 中打包 WebGL（目标输出目录见 `Builds/WebGL/` 或 `P6BuildTool.cs`）。
2. 将打包产物同步至 `gh-pages` 分支并推送 `origin/gh-pages`（GitHub Pages 与 Cloudflare Pages 会自动触发更新）。
3. 源码修改固定提交在 `main` 分支，严禁将 `Builds/` 打包产物误提交进 `main`。

---

## 七、历史踩坑与高危备忘录

1. **SDF 字体噪声**：每次在 Unity Editor 打开工程，TMP 常改动 `Assets/_Project/Fonts/{LXGWMarkerGothic,ZCOOLKuaiLe}-Regular SDF.asset`，提交前务必回退。
2. **热泉美术红线**：曾尝试用程序脚本在原生 `fill.png` 上画黄色发光网格代替手绘火山壁（v10），效果生硬像电路板被明确否决——必须保留手绘紫黑玄武岩与有机分支熔岩脉；且右侧大高台内部需要多层次地热渐变，避免“悬崖边贴一层熔岩、里面死黑”。
3. **热泉岩浆淹没动效红线**：当岩浆水位超过左侧 3 阶火山坡顶时，严禁在左半空出现垂直截断的空气墙液面——应通过「漫峰瀑布沿 3→2→1 阶倾泻 + 左低谷自下而上积涨追平峰顶 + 汇成全屏无缝沸腾熔岩海」实现自然过渡（参考 `Docs/handoff_assets/previews/preview_v12_thermal_eruption_flood.gif`）。
4. **Boss 追击期规则**：黑鲸娘弹幕/狂暴期间 `AllowBiomeSwitch = false` 且进入安全平地逻辑，所有新加特殊地形均须尊重此锁，避免与 Boss 弹幕叠加产生无解死局。
5. **外置脚本路径**：`d:\jiuhua_games\whale_run_tools\export_fx.mjs` 默认导出到旧 Godot 工程，使用前先改输出路径。

## 困难模式 · 蚀渊狂潮

最后一击触发 6.5 秒转场。原版四层水压在 2.1 秒时裂开，4 秒时退尽。4.5 秒起能量向后延伸，5.2 秒起黑紫色水压成墙。两条预警使用原猩红色 HUD，撕裂期间隐藏。转场后保留 0.9 秒近身追击，随后由狂潮接管。使用原追赶速度，波浪动画加快 20%。近身追击与弹幕期间，水压跟随实际位移且不致死。火山末级台阶至登顶之间由岩浆接管，前方火山预生成不会暂停狂潮。

在 P4_ChaseTest 场景的 Game 窗口按 V，进入困难平路自动演示，黑鲸娘剩一管血，角色进入攻击范围后自动冲刺。按 F 切换自动跑，按 R 重开。正式预警条在 Main 场景查看，P4 使用测试文字。转场调用现有弹幕安全路段生成逻辑，已出现的地形仍需操作。

## 音乐与测试 · 蚀渊狂潮

- 五首主题、六个 BGM 条目。菜单 -15 dB，跑酷 -9.2 dB，近身追击 -13.6 dB，鲸堡小店 -7.3 dB，狂暴前奏和循环均为 -12.3 dB。保留玩家的音量设置。
- C 版《终焉追猎》采用 CleytonKauffman 的 [Boss Battle Theme](https://opengameart.org/content/boss-battle-theme) 剪辑版，来源记录见外部工具目录 bgm_enrage 下的试听文档。Unity 只使用 intro 与 loop，演出音效独立播放。
- 每局内 run、chase、enrage 各自淡出后暂停。近身追击两阶段共用 chase。转场开始后 2.1 秒内追击曲淡出，第 5.071 秒开始一小节前奏，第 6.5 秒进入循环。残余追击结束、弹幕及海域切换均不重播前奏。新局重置进度。
- P4 测试按 V 自动触发，转场期间临时按 1 倍速播放。检查下一轮追击与退场的续播。在 Main 验收前奏中途暂停、恢复、退出和重开。冰裂测试检查 0.35 秒附近的重音，允许尾音长度变化。
