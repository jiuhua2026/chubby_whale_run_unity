# 《大肥鱼快跑 / Chubby Whale Run》Unity 技术架构与数值规范

> **适用工程**：`ChubbyWhaleRun_Unity`（Unity `2022.3.62f3 LTS` · `Universal 2D / URP 14.0.12` · `Gamma` 色彩空间）

---

## 一、核心引擎规范与坐标系统

### 1. 世界尺度与像素网格
- **核心尺度**：`Pixels Per Unit (PPU) = 64`
  - **`1 Unity Unit = 64 px = 1 m`**，速度、重力、地形列宽与碰撞尺寸统一使用 Unity Units 标定。
- **坐标系与地面基准**：
  - Unity 2D 以 `+Y` 为向上方向，起跑地面基准高度为 `y = 0`，地形台阶层高以整数格（`1 u = 64 px`）递增/递减（地形数组层高约定与生成规则见 `TerrainPatterns` / `TerrainComposer`）。
- **相机与画布自适应**：
  - 目标设计视口 `1280 × 720`（`16:9`），主正交相机 `Orthographic Size = 720 / 64 / 2 = 5.625f`（视野宽 `20 u` × 高 `11.25 u`）。
  - UGUI 画布配合 `ResponsiveCanvasScaler`（参考分辨率 `1280 × 720`，按横竖屏比例自适应缩放）与 1280×720 居中舞台容器，保证像素 UI 清晰不畸变。

### 2. 纹理与音频导入管线（`Editor/TextureImportPostprocessor` & `AudioImportPostprocessor`）
- `Assets/_Project/Art/` 下像素精灵默认配置：
  - `SpritePixelsPerUnit = 64`
  - `FilterMode = FilterMode.Point`（最近邻采样，保留锐利像素边缘）
  - `MipmapEnabled = false`
  - `TextureCompression = TextureImporterCompression.Uncompressed`（防止深海暗色渐变出现色带）
- **中文字体方案**：使用 `ZCOOLKuaiLe-Regular`（站酷快乐体）为主显示字体、`LXGWMarkerGothic-Regular`（霞鹜漫黑）为回退字体，生成动态多图集 `TMP_FontAsset`（见 `Assets/_Project/Fonts/`）。

### 3. URP 2D Sorting Layer 分层约定
在 `ProjectSettings/TagManager.asset` 中配置了 10 层固定渲染顺序（从远到近）：
1. `Backdrop`（深海远景岩石层 + 3.5s 跨海域交叉淡入层 + 剪影层）
2. `AmbientBg`（背景鱼群、水母、海沟孢子/雪尘/余烬粒子）
3. `TerrainFill`（地块实心填充与深渊下延渐变）
4. `TerrainTop`（顶檐、拐角、断崖边缘贴图与跨海域 36px 羽化拼接）
5. `WorldProps`（水草拾取物 `PlantPickup`、擦身判定触发盒 `NearMissGate`）
6. `Hazards`（4 款低矮 + 4 款悬顶障碍，含 `over_01..04` 上延柱体）
7. `Player`（蓝鲸娘主角、HDR 冲刺描边残影 `DashAfterimagePool`、水泡护盾与像素粒子）
8. `ChaseBoss`（黑鲸娘追兵 `ChaserController`、`ChaserOutline.shader`、弹幕池 `BossProjectilePool`、水压暗幕 `DeathWallController`）
9. `VFXForeground`（全屏前景像素粒子与氛围特效）
10. `UI`（UGUI 跑酷 HUD、Boss 警告/狂暴血条、切区丝带、主菜单、鲸堡小店、换装、成就、设置与转场帘幕）

### 4. 程序集拆分
工程划分为 4 个独立程序集，消除循环依赖并隔离编辑器与测试代码：
- `ChubbyWhale.Runtime`（`Assets/_Project/Scripts/Runtime/`）：全部游戏核心运行时代码
- `ChubbyWhale.Editor`（`Assets/_Project/Scripts/Editor/`）：资产导入管线、场景搭建、图集与打包工具（仅限 Editor）
- `ChubbyWhale.Tests`（`Assets/_Project/Tests/`）：NUnit EditMode 单元测试
- `ChubbyWhale.PlayModeTests`（`Assets/_Project/Tests/PlayMode/`）：NUnit PlayMode 自动化耐力跑测与 UGUI 几何快照巡检

---

## 二、核心物理与海域数值基准

从 `GameConfigSO`、`DifficultyConfigSO` 与 `PlayerController` 提取的核心手感红线：

| 类别 | 原型基准 (`px` 制) | Unity 工程参数 (`PPU = 64` 制) | 设计说明 |
| :--- | :--- | :--- | :--- |
| **水平跑动** | 起速 `470 px/s`<br>距离增速 `0.010`<br>上限加成 `+185 px/s`<br>恢复加速度 `420 px/s²` | `runSpeedStart = 7.34375 u/s`<br>`runSpeedBonusMax = 2.890625 u/s`（满速 `10.234375 u/s`）<br>`accelNormal = 6.5625 u/s²` | 撞击掉速至 `40%` 后慢加速爬回，配合右侧追兵制造紧迫感 |
| **跳跃手感** | 起跳 `-760 px/s`<br>重力 `2100 px/s²`<br>松跳截断 `×0.42` | `jumpVelocity = 11.875 u/s`<br>`gravity = 32.8125 u/s²`<br>`jumpCutMult = 0.42`（最高点 `~2.15 u`） | 上升约 `0.362s` / 下落约 `0.353s`，保持清脆对称的跳跃手感 |
| **手感三件套** | 土狼时间 `0.10 s`<br>预跳缓冲 `0.12 s`<br>预滑铲缓冲 `0.12 s` | `coyoteTime = 0.10 s`<br>`jumpBuffer = 0.12 s`<br>空中预按滑铲同步缓存 | 确保起跳边缘与落地前滑铲零断档响应 |
| **碰撞与滑铲** | 角色缩放 `0.85`<br>站立盒 `44 × 104 px`<br>滑铲高度比 `0.52` | 站立盒 `0.6875 × 1.625 u`<br>滑铲高 `0.845 u`<br>`slideMinTime = 0.32 s` / `slideSpeedMult = 1.06` | 悬顶障碍底缘净空 `66 px (1.03125 u)` 严格位于站立与滑铲高度之间 |
| **空中速降** | 速降初速 `900 px/s` | `airFastfallBoost = 14.0625 u/s` | 空中按下滑快速落地衔接下一次跳跃或钻洞 |
| **地形安全裕度** | `pitSafety = 0.78`<br>`pitSafetyUp = 0.70` | 全部封装在 `DifficultyConfigSO` 与 `SolvabilityChecker` | 作为地形生成与 R1～R8 可解性门控的单一事实来源 |
| **海域轮换** | `ZoneSpanCols = 550` | 每 `550 m` 触发轮换 | 首段 `0~550m` 固定 `classic`，此后按确定性种子袋式洗牌轮换四海域；Boss 追击/弹幕期锁定 `AllowBiomeSwitch = false` 顺延切换 |

---

## 三、核心运行时模块架构

- **Config 与数据目录 (`Config/`)**：
  - `GameConfigSO`、`DifficultyConfigSO`、`BiomeConfigSO`（4 座海域独立配置资产）、`BiomeCatalogSO`、`FxCatalogSO`、`AudioCatalogSO`、`UiSpriteCatalogSO`、`CoreCatalogs`（6 道菜品、9 位顾客、3 条升级线、6 套造型与 26 项成就元数据）。
- **核心服务与事件总线 (`Services/`)**：
  - `GameStateService`：管理模式（常规 / 困难 / 练习 / 沙盒）、阶段（菜单 / Ready 开跑 / 跑酷 / 死亡结算）、保鲜兜容量（`3+0 / 3+1 / 5+1 / 5+2`）、Boss 血量/狂暴状态、出航料理 Buff 与 C# 事件广播。
  - `SaveService`：将玩家设置（`settings.json`）与进度/成就/小店库存（`progress.json`）持久化至 `Application.persistentDataPath`，并隔离练习/沙盒模式统计。
  - `AudioService`：12 声道对象池 SFX + 双轨 BGM 正弦交叉淡入淡出 + 暂停/死亡水下低通滤波（LPF）柔降。
- **地形与性能架构 (`World/` & `Player/`)**：
  - `TerrainGenerator` + `TerrainChunk`（`ObjectPool<TerrainChunk>` 复用）、`DashAfterimagePool`（世界空间残影与像素气泡对象池）、`SpriteAtlas` 分层图集（`TerrainAndBiomes` 仅合批障碍/水草，`ActorsAndFx` 与 `UiAndShop` 合批减少 DrawCall）。
- **UGUI 视图层 (`UI/`)**：
  - `DeepSeaThemeFactory` 统一构建深海石板九宫格控件与键帽；各界面（`MainMenuView`、`HudView`、`ShopView`、`WardrobeView`、`AchievementsView`、`AchievementToastView`、`SettingsView`、`PauseView`、`OpeningIntroView`、`TransitionCurtain`）通过 `GameFlowController` 集中协调状态流转。
