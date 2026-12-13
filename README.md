# 《大肥鱼快跑》/ Chubby Whale Run (Unity 2022.3 LTS · URP 2D)

**《大肥鱼快跑》** 是一款基于 **Unity 2022.3 LTS（Universal 2D / URP）** 打造的深海像素风 2D 横版动作跑酷 × **「老爹风」鲸堡小店经营**游戏：跳滑穿越四座动态轮换海域，攒满擦身势能破障破弹、迎战「红转黑」狂暴黑鲸娘；更可将沿途收集的深海食材带回全新重制的**老爹鲸堡小店**，体验快切备菜、3 人排队点单、双联煎炸与节奏叠菜上盘的完整后厨经营乐趣，更有赛前 Buff、6 套造型与 26 项成就等你收集解锁。

<p align="center">
  <img src="media/chase_preview.webp" alt="困难模式红转黑 Boss 战与破弹反击实机动图" width="760" />
  <br />
  <sub>困难模式实机：黑鲸娘红转黑锁血狂暴、三高度暗影弹幕与正面 Space 破弹反击</sub>
  <br />
  <b><a href="https://chubby-whale-run.pages.dev/">🌊 点击直接浏览器在线试玩（WebGL 16:9 版）</a></b> · <a href="https://jiuhua2026.github.io/chubby_whale_run_unity/">🔗 备用镜像（GitHub Pages）</a> · <a href="https://github.com/jiuhua2026/chubby_whale_run_unity/releases">📦 下载 Windows 桌面版</a>
</p>

| 主菜单 | 荧光海域与大水泡护盾 |
| :---: | :---: |
| ![主菜单](media/menu.png) | ![荧光海域与大水泡护盾](media/shield_biome.png) |

| 全新老爹鲸堡店 · 3 人透视排队点单 | 全新老爹鲸堡店 · 组装台叠层制作 |
| :---: | :---: |
| ![全新老爹鲸堡店 · 3 人透视排队点单](media/shop_preview.png) | ![全新老爹鲸堡店 · 组装台叠层制作](media/shop_build_preview.png) |

| 全新老爹鲸堡店 · 暖木托盘上菜与 3 维评分 | 深海换装衣橱 |
| :---: | :---: |
| ![全新老爹鲸堡店 · 暖木托盘上菜与 3 维评分](media/shop_serve_preview.png) | ![深海换装衣橱](media/wardrobe_preview.png) |

---

## 核心特色

- **深海高机动跑酷与破障冲刺**：
  - 围绕 `PPU = 64` 像素网格精调跳跃手感（土狼时间、预跳缓冲、松键截断与空中速降滑铲），搭配高光擦身触发器（`NearMissGate`）实时累积冲刺势能。
  - 攒满势能后按下 `Space` 发动无敌冲刺，正面撞碎高低沉船障碍、弹反暗影虚空弹并留下 HDR 发光残影；配合赛前料理护盾可稳妥容错推进。
- **压迫感追击与「红转黑」Boss 弹幕战**：
  - 撞障降速与滞留压力会唤来右侧**黑鲸娘**凌空迫近，以及左侧水压暗幕挤压生存空间。
  - 触发三高度暗影弹幕与正面冲刺破弹击退；进入二阶段后触发**红转黑锁血狂暴**，在震屏与低通水压特效中上演贴身攻防。
- **四大深海生态与袋式动态轮换**：
  - 每 `550m` 通过不重复袋式洗牌轮换 **沉船蓝渊**、**荧光藻海沟**、**冰晶极海** 与 **热泉熔脊** 四大海区，搭配 3.5 秒背景交叉淡入、36px 地形边缘羽化以及水母/孢子/冰尘/余烬前景环境粒子。
- **全新升级「老爹风」深海鲸堡小店 × 6 套造型 × 26 项成就**：
  - **四段式真实后厨工位**：跑酷拾取的海带、紫菜、海草与星光藻带回小店后，依次体验 **营业前 10 秒快切备菜**（亲手加工半成品享本轮 `+10%` 新鲜小费）→ **`[1] 点单台`**（可折叠双机位店长视角 + 左侧 3 人透视排队与后台推门铃铛提醒）→ **`[2] 煎炸台`**（双联黄铜炸锅看准金色区间拍出 `★金脆`）→ **`[3] 组装台`**（节奏下落叠叠乐、原地卷手卷与高脚杯注液，逐层完成 **6 道风味海味料理**）。
  - **暖木托盘上菜与老爹式 3 维评分**：端出专属暖木格纹快餐托盘与动态成品摆盘，由 **9 位表情灵动的海洋顾客**（含稀客与乔装黑鲸娘彩蛋）品尝并弹出人名气泡评语，结算**等待 / 火候 / 叠层**三项彩色评分进度条，赚取贝壳币升级小店或兑换赛前跑酷 Buff。
  - 累计通关与收集要素可解锁 **26 项成就图鉴**与 **6 套深海蓝鲸娘换装造型**（含独立序列帧与高清重绘店员制服/私服切换），支持常规 / 困难 / 练习 / 沙盒四种模式。

---

## 下载与游玩

### 在线试玩（WebGL 网页版）
无需下载安装，电脑浏览器直接打开即可游玩（支持 `16:9` 自适应视口、全屏切换、`IndexedDB` 本地自动存档及键盘防滚屏）：
- **主站（Cloudflare Pages CDN 推荐）**：👉 **https://chubby-whale-run.pages.dev/**
- **备用镜像（GitHub Pages）**：https://jiuhua2026.github.io/chubby_whale_run_unity/

### 直接游玩（Windows 桌面版）
前往本仓库的 [Releases 页面](https://github.com/jiuhua2026/chubby_whale_run_unity/releases) 下载最新发布压缩包，解压后双击 `大肥鱼快跑.exe` 即可游玩（默认 `1280 × 720` 可缩放窗口，支持全屏切换）。

### 本地源码运行
1. 安装 **Unity `2022.3.62f3 LTS`**（或兼容的 `2022.3 LTS` 版本，需包含 Universal RP / 2D 模块）。
2. 克隆或下载本仓库源码：
   ```bash
   git clone https://github.com/jiuhua2026/chubby_whale_run_unity.git
   ```
3. 通过 Unity Hub 打开项目根目录，等待首次资产导入完成。
4. 打开主场景 [`Assets/_Project/Scenes/Main.unity`](Assets/_Project/Scenes/Main.unity) 点击 Play 即可运行；测试专用场景（`P2_GreyboxTest.unity`、`P3_BiomeTest.unity`、`P4_ChaseTest.unity`）位于同目录。

---

## 操作指南

### 跑酷阶段
| 操作 | 按键 | 说明 |
| :--- | :--- | :--- |
| **跳跃 / 变高跳** | `↑` / `W` | 越过贴地障碍、跨过断坑或跳上高台；松开按键可实时截断滞空高度 |
| **下滑 / 空中速降** | `↓` / `S` | 钻过悬顶障碍；空中按下触发快速下落 |
| **深海冲刺 / 破障破弹** | `Space` | 势能槽攒满后释放，获得短时加速、无敌、正面击碎障碍与弹反虚空弹能力 |
| **暂停 / 结算快捷** | `ESC` / `R` / `B` | 跑酷中按 `ESC` 暂停；结算面板支持 `R` / `Space` 快速重开、`B` 进小店、`ESC` 回主菜单 |

### 鲸堡小店经营（老爹多工位模式）
| 操作 | 按键 / 交互 | 说明 |
| :--- | :--- | :--- |
| **切换三大工位** | `1` / `2` / `3` | 在 `[1] 点单台`、`[2] 煎炸台`、`[3] 组装台` 之间秒切（也可点击底栏按钮或顶部订单夹） |
| **快切备菜 / 接单 / 起锅 / 叠菜** | `Space` / `鼠标点击` | 营业前快切原食材；点单台接待排头顾客；煎炸台看准金区拍出 `★金脆`；组装台卡准居中落层与出餐上菜 |
| **展开店长视角 / 换装** | 鼠标点击 | 点单台左上角可随时展开/收起蓝鲸娘「店长视角」，顶栏一键切换制服/私服 |
| **弹窗与退出** | `ESC` | 关闭二级弹窗或退出小店返回主菜单 |

---

## 本地构建与自动化测试

### 运行环境与包依赖
- **引擎版本**：Unity `2022.3.62f3 LTS`（`Universal 2D / URP 14.0.12` · `Gamma` 色彩空间）
- **核心包依赖**：`com.unity.feature.2d` (`2.0.1`)、`com.unity.ugui` (`1.0.0`)、`com.unity.textmeshpro` (`3.0.7`)、`com.unity.test-framework` (`1.1.33`)
- **默认分辨率**：`1280 × 720`（`Windowed` 可缩放窗口，`ResponsiveCanvasScaler` 动态适配宽高比）

### 编辑器菜单工具（`ChubbyWhale/`）
1. **`ChubbyWhale -> Setup -> Create P5 UiSpriteCatalog & Main Scene`**：生成字体回退配置、`UiSpriteCatalog.asset`、桌面默认显示参数并重建 `Main.unity`。
2. **`ChubbyWhale -> Setup -> Create P6 SpriteAtlas Assets`**：生成 `TerrainAndBiomes.spriteatlas`、`ActorsAndFx.spriteatlas` 与 `UiAndShop.spriteatlas`。
3. **`ChubbyWhale -> Build -> Build Windows x64 Desktop (1280x720)`**：导出 Windows 64 位桌面可执行文件至 `Builds/Windows/大肥鱼快跑/大肥鱼快跑.exe`。
4. **`ChubbyWhale -> Build -> Build WebGL`**：以 `Gzip` + 解压回退配置导出 WebGL 至 `Builds/WebGL`。

### 自动化测试套件（`Assets/_Project/Tests/`）
可在 Unity Editor 中通过 **Window -> General -> Test Runner** 运行，或在安装标准桌面版 Unity Hub / 激活离线许可证后使用 `-batchmode -runTests` 执行：
- **EditMode 单元测试（`ChubbyWhale.Tests`）**：
  - `BiomeDeckTests`、`DifficultyAndStateTests`、`PlayerPhysicsTests`、`TerrainSolvabilityTests`、`ChaseDirectorTests`、`SaveAndFlowTests`
- **PlayMode 集成测试（`ChubbyWhale.PlayModeTests`）**：
  - `AutoPilotEnduranceTests.AutoPilot_TraversesAllFourBiomesBeyond2500MetersWithoutStall`（驱动 `AutoPilotAgent` 在 `Main.unity` 物理帧中连续推进 ≥ 2500m 并跨越海域轮换）
  - `UiVisualAuditTests.AllUiScreens_PassGeometryAuditAndExportSnapshots`（校验全部 UGUI 面板排版、单行防换行与边界尺寸，导出快照至 `Builds/UiSnapshots/`）
  - `MediaCaptureTests`（标记 `[Explicit]`，按需导出 1280×720 宣传图与 Boss 追击连拍帧至 `Builds/MediaSnapshots/`）

---

## 工程目录结构

```text
├── Docs/
│   └── ARCHITECTURE.md                  # 技术架构规范、URP 2D 分层与数值基准
├── media/                               # README 展示动图与 1280×720 实机截图
├── Assets/
│   ├── WebGLTemplates/ChubbyWhale/      # 16:9 自适应深海 WebGL 网页模板
│   └── _Project/
│   ├── Art/                             # 像素精灵、皮肤序列帧、四海域背景与小店美术
│   ├── Audio/                           # BGM、跑酷与小店提示音效
│   ├── Data/                            # ScriptableObject 参数资产与 Atlas 配置
│   ├── Fonts/                           # ZCOOL KuaiLe / LXGW Marker Gothic 字体与 OFL 协议
│   ├── Scenes/                          # Main.unity 与 P2~P4 专项测试场景
│   ├── Scripts/
│   │   ├── Runtime/
│   │   │   ├── Config/                  # GameConfigSO、CoreCatalogs 等配置数据
│   │   │   ├── Services/                # GameStateService、SaveService、AudioService
│   │   │   ├── Player/                  # PlayerController、残影池、皮肤动画桥接
│   │   │   ├── World/                   # BiomeDeck、TerrainGenerator、可解性规划器、环境粒子
│   │   │   ├── Chase/                   # ChaseDirector、ChaserController、弹幕池与水压暗幕
│   │   │   ├── Camera/                  # FollowCamera2D
│   │   │   ├── UI/                      # 主菜单、HUD、小店、换装、成就与主题工厂
│   │   │   └── Core/                    # GameFlowController、AutoPilotAgent
│   │   └── Editor/                      # P1~P5 资产搭建器、导入后处理器与 P6BuildTool
│   └── Tests/                           # EditMode 单元测试与 PlayMode 耐力/UI 巡检测试
├── ProjectSettings/                     # Unity 工程、10 层 Sorting Layer 与构建设置
├── Packages/                            # UPM 包依赖清单
├── LICENSE                              # MIT 开源协议（代码部分）
└── README.md
```

---

## 开源许可与素材声明

- **源代码协议**：本项目全部 C# 源代码与工程脚本采用 [MIT License](LICENSE) 开源。
- **字体文件授权**：`Assets/_Project/Fonts/` 内含的 **ZCOOL KuaiLe（站酷快乐体）** 与 **LXGW Marker Gothic（霞鹜漫黑）** 均遵循各自开源字体许可（详见 [OFL.txt](Assets/_Project/Fonts/OFL.txt)）。
- **音画美术素材**：
  - 跑酷 / 追击 / 菜单配乐与部分 CC0 音效遵循 CC0 1.0 公共领域授权，小店音乐与合成提示音随项目附带分发。
  - 原创深海鲸娘角色、黑鲸娘 Boss、6 套换装造型、小店顾客及像素 UI 图像版权归原作者所有；学习与二次研究请保留署名，商业使用或独立再分发请先取得授权。
- **扩展参考**：早期 Godot 4.7.2 实验原型仓库见 [jiuhua2026/chubby_whale_run](https://github.com/jiuhua2026/chubby_whale_run)。
