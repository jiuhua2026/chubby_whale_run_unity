# AGENTS.md — ChubbyWhaleRun_Unity（《大肥鱼快跑》）Codex / AI 协作规则

> 首次接手本仓库或开启新任务前，请优先阅读 [Docs/CODEX_HANDOFF.md](Docs/CODEX_HANDOFF.md) 与 [Docs/ARCHITECTURE.md](Docs/ARCHITECTURE.md)。

---

## 1. 项目基础规格（严禁破坏）
- **项目定位**：2D 横版深海像素跑酷 × 老爹风多工位汉堡经营（蓝鲸娘逃离黑鲸娘追击 + 四大海域轮换 + 鲸堡小店经营养成）。
- **引擎与管线**：`Unity 2022.3.62f3 LTS` · `Universal 2D (URP 14.0.12)` · `Gamma` 色彩空间。
- **核心尺度**：`Pixels Per Unit (PPU) = 64`（`1 Unity Unit = 64 px = 1 m`），设计视口 `1280 × 720`（`Orthographic Size = 5.625f`）。
- **四大程序集边界**：
  - `ChubbyWhale.Runtime`：`Assets/_Project/Scripts/Runtime/`（所有运行时游戏逻辑，严禁引用 `UnityEditor`）
  - `ChubbyWhale.Editor`：`Assets/_Project/Scripts/Editor/`（导入管线、配置创建器、打包工具）
  - `ChubbyWhale.Tests`：`Assets/_Project/Tests/*.cs`（NUnit EditMode 单元测试）
  - `ChubbyWhale.PlayModeTests`：`Assets/_Project/Tests/PlayMode/*.cs`（PlayMode 自动跑测与 UI 快照巡检）

---

## 2. 环境、编译与校验命令（Windows PowerShell 5.1）
- 本机终端为 **Windows PowerShell 5.1**（不要使用 bash 的 `&&` / `||`，改用 `;` 并检查 `$LASTEXITCODE`）。
- 修改任何 C# 脚本后，使用本机 MSBuild 验证全部 4 个工程零报错：
```powershell
$msbuild = "C:\Program Files\Microsoft Visual Studio\2022\Community\MSBuild\Current\Bin\MSBuild.exe"
& $msbuild "ChubbyWhale.Runtime.csproj" /t:Build /p:Configuration=Debug /nologo /v:minimal; if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
& $msbuild "ChubbyWhale.Editor.csproj" /t:Build /p:Configuration=Debug /nologo /v:minimal; if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
& $msbuild "ChubbyWhale.Tests.csproj" /t:Build /p:Configuration=Debug /nologo /v:minimal; if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
& $msbuild "ChubbyWhale.PlayModeTests.csproj" /t:Build /p:Configuration=Debug /nologo /v:minimal; if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
```
- 涉及跳跃/碰撞/地形生成改动时，必须同步更新 `SolvabilityChecker.cs`、`AutoPilotAgent.cs` 及 `Assets/_Project/Tests/PlayerPhysicsTests.cs` / `TerrainSolvabilityTests.cs`。

---

## 3. 资产、Git 与美术红线
1. **禁止提交 SDF 字体脏文件**：Unity Editor 打开场景后常自动修改 `Assets/_Project/Fonts/LXGWMarkerGothic-Regular SDF.asset` 与 `Assets/_Project/Fonts/ZCOOLKuaiLe-Regular SDF.asset`。提交前务必检查 `git status` 并用 `git checkout -- "Assets/_Project/Fonts/* SDF.asset"` 回退。
2. **像素纹理导入规范**：`Assets/_Project/Art/` 下像素精灵统一维持 `PPU = 64`、`FilterMode = Point`、`Mipmap = false`、`Compression = None`（由 `TextureImportPostprocessor.cs` 守护）。
3. **美术与关卡设计铁律**：
   - 障碍物与特殊地形**不要加入违和的生物/动物造型**（已明确剔除冰海生物悬顶障碍与水母垫，改用纯环境/物理元素）。
   - 四大海域特殊地形必须**玩法与视觉形态彻底区分**，禁止做成“四张图全是断崖+悬空矩形平台”。
   - 热泉熔脊火山壁**严禁使用程序硬画黄色网格/电路线条**，必须保持手绘紫黑玄武岩 + 自然分支金橙熔岩裂纹质感。
4. **外置工具目录注意**：伴生工具目录位于仓库外部 `d:\jiuhua_games\whale_run_tools`，其中的 `export_fx.mjs` 默认 `GAME_ROOT` 仍指向旧 Godot 工程，使用前请先阅读 `Docs/CODEX_HANDOFF.md` 第 3 节。

---

## 4. 沟通与协作偏好
- 默认使用**简体中文**沟通（代码、路径、命令与报错原文保持原样）。
- 当用户说明「当前阶段只讨论方案，不修改文件」时，严格保持只读，不改动任何工程文件。
- 涉及大改视觉/新地形美术时，先产出合成预览图确认比例与画风，再导入 Unity 实装。
- 仅在用户明确要求时执行 `git push` 或更新 WebGL `gh-pages` 分支。
