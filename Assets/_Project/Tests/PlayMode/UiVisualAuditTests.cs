using System;
using System.Collections;
using System.IO;
using ChubbyWhale.Chase;
using ChubbyWhale.Config;
using ChubbyWhale.Core;
using ChubbyWhale.Player;
using ChubbyWhale.Services;
using ChubbyWhale.UI;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace ChubbyWhale.PlayModeTests
{
    /// <summary>
    /// End-to-end PlayMode UGUI layout & visual invariant verification across all screens
    /// (MainMenu, Wardrobe, Shop, Achievements, Settings, HUD, Pause) + PNG snapshot export.
    /// </summary>
    public sealed class UiVisualAuditTests
    {
        [UnityTest]
        public IEnumerator AllUiScreens_PassGeometryAuditAndExportSnapshots()
        {
            AsyncOperation loadOp = SceneManager.LoadSceneAsync("Main", LoadSceneMode.Single);
            while (!loadOp.isDone) yield return null;
            yield return null;
            yield return null;

            GameFlowController flow = Object.FindObjectOfType<GameFlowController>(true);
            OpeningIntroView intro = Object.FindObjectOfType<OpeningIntroView>(true);
            MainMenuView mainMenu = Object.FindObjectOfType<MainMenuView>(true);
            WardrobeView wardrobe = Object.FindObjectOfType<WardrobeView>(true);
            ShopView shop = Object.FindObjectOfType<ShopView>(true);
            AchievementsView achievements = Object.FindObjectOfType<AchievementsView>(true);
            SettingsView settings = Object.FindObjectOfType<SettingsView>(true);
            PauseView pause = Object.FindObjectOfType<PauseView>(true);
            HudView hud = Object.FindObjectOfType<HudView>(true);
            PlayerController player = Object.FindObjectOfType<PlayerController>(true);
            ChaseDirector director = Object.FindObjectOfType<ChaseDirector>(true);

            Assert.IsNotNull(mainMenu);
            Assert.IsNotNull(wardrobe);
            Assert.IsNotNull(shop);
            Assert.IsNotNull(achievements);
            Assert.IsNotNull(settings);
            Assert.IsNotNull(pause);
            Assert.IsNotNull(hud);

            float prevTimeScale = Time.timeScale;
            if (flow != null) flow.enabled = false;
            if (intro != null) intro.gameObject.SetActive(false);

            string snapDir = Path.Combine(Directory.GetCurrentDirectory(), "Builds", "UiSnapshots");
            Directory.CreateDirectory(snapDir);

            try
            {
                // 0) Opening Intro (soft elliptical shadow, natural FgKelp height, and non-cropped Act 4 Splash)
                if (intro != null)
                {
                    intro.SeekForAudit(3.2f, false);
                    yield return WaitFrames(2);
                    var introRoot = intro.transform.Find("IntroRoot") as RectTransform;
                    var blueShadow = FindChild<Image>(intro.transform, "IntroRoot/ChaseStage/World/BlueShadow");
                    var blackShadow = FindChild<Image>(intro.transform, "IntroRoot/ChaseStage/World/BlackShadow");
                    var fgKelp = intro.transform.Find("IntroRoot/ChaseStage/FgKelp") as RectTransform;
                    Assert.IsNotNull(introRoot);
                    Assert.IsNotNull(blueShadow);
                    Assert.IsNotNull(blackShadow);
                    Assert.IsNotNull(fgKelp);
                    Assert.AreNotSame(DeepSeaThemeFactory.WhitePixelSprite, blueShadow.sprite, "BlueShadow must use soft ellipse sprite, not square pixel.");
                    Assert.AreNotSame(DeepSeaThemeFactory.WhitePixelSprite, blackShadow.sprite, "BlackShadow must use soft ellipse sprite, not square pixel.");
                    Assert.GreaterOrEqual(fgKelp.rect.height, 200f, "FgKelp should render at natural >=200px scaled height.");
                    yield return CaptureSnapshot(snapDir, "00_Intro_Chase.png");

                    intro.SeekForAudit(6.2f, false);
                    yield return WaitFrames(2);
                    var splashClip = intro.transform.Find("IntroRoot/SplashClip") as RectTransform;
                    var splashImg = intro.transform.Find("IntroRoot/SplashClip/SplashStage/SplashImg") as RectTransform;
                    Assert.IsNotNull(splashClip);
                    Assert.IsNotNull(splashImg);
                    Assert.LessOrEqual(splashClip.rect.height, introRoot.rect.height + 2f, "SplashClip stretched double height (1440px bug).");
                    Assert.LessOrEqual(splashImg.rect.width, introRoot.rect.width * 1.15f, "SplashImg zoomed 2x wider than viewport.");
                    Assert.LessOrEqual(splashImg.rect.height, introRoot.rect.height * 1.15f, "SplashImg zoomed 2x taller than viewport.");
                    yield return CaptureSnapshot(snapDir, "00_Intro_Splash.png");
                    intro.gameObject.SetActive(false);
                }

                // 1) Main Menu
                mainMenu.ShowMenu();
                mainMenu.SetIntroBlocking(false);
                yield return WaitFrames(2);
                var gameTitle = FindChild<TMP_Text>(mainMenu.transform, "MenuRoot/TopRightMenu/GameTitle");
                Assert.IsNotNull(gameTitle, "MainMenu GameTitle missing.");
                AssertSingleLine(gameTitle, "MainMenu GameTitle");
                yield return CaptureSnapshot(snapDir, "01_MainMenu.png");

                // 2) Wardrobe View (verify spotlight gradient, no ShopBackdrop, and no 100x100 Tag bug)
                wardrobe.Open();
                yield return WaitFrames(2);
                Transform stageBg = wardrobe.transform.Find("Panel/LeftColumn/Stage/StageBg");
                Assert.IsNotNull(stageBg, "Wardrobe StageBg missing.");
                Assert.IsNull(stageBg.Find("ShopBackdrop"), "ShopBackdrop must not appear inside Wardrobe Stage.");
                Assert.IsNotNull(stageBg.Find("Grad"), "Wardrobe deep-sea gradient missing.");
                Assert.IsNotNull(stageBg.Find("Spotlight"), "Wardrobe radial spotlight missing.");

                var miniRunner = stageBg.Find("MiniRunner") as RectTransform;
                Assert.IsNotNull(miniRunner);
                Assert.GreaterOrEqual(miniRunner.anchoredPosition.y, 37.5f, "MiniRunner must stand cleanly on top of 38px floor.");

                var stageBadge = stageBg.Find("BadgePanel") as RectTransform;
                Assert.IsNotNull(stageBadge);
                Assert.Less(stageBadge.rect.width, 180f, "Wardrobe stage badge width bloated.");
                Assert.LessOrEqual(stageBadge.rect.height, 28f, "Wardrobe stage badge height bloated.");

                for (int i = 0; i < 6; i++)
                {
                    var avBox = wardrobe.transform.Find($"Panel/RightGrid/Card_{i}/AvBox") as RectTransform;
                    var tagRt = avBox != null ? avBox.Find("Tag") as RectTransform : null;
                    Assert.IsNotNull(avBox, $"Card_{i} AvBox missing.");
                    Assert.IsNotNull(tagRt, $"Card_{i} Tag missing.");
                    Assert.Less(tagRt.rect.width, 90f, $"Card_{i} Tag bloated to {tagRt.rect.size} (100x100 regression).");
                    Assert.LessOrEqual(tagRt.rect.height, 24f, $"Card_{i} Tag height bloated to {tagRt.rect.size}.");
                    AssertInside(tagRt, avBox, 2f, $"Card_{i}/Tag inside AvBox");
                }
                yield return CaptureSnapshot(snapDir, "02_Wardrobe.png");
                wardrobe.Close(true);

                // 3) Shop View (verify TopBar single-line, IngredientsRow & DishGrid inside LeftMenuBox, Tray buttons single line)
                shop.Open();
                yield return WaitFrames(2);
                Transform stageBox = shop.transform.Find("ShopStageBox");
                Assert.IsNotNull(stageBox, "ShopStageBox missing.");
                var statusTxt = FindChild<TMP_Text>(stageBox, "TopBar/StatusSlot/Txt");
                var buffTxt = FindChild<TMP_Text>(stageBox, "TopBar/BuffSlot/Txt");
                AssertSingleLine(statusTxt, "Shop TopBar StatusSlot");
                AssertSingleLine(buffTxt, "Shop TopBar BuffSlot");

                var leftMenuBox = stageBox.Find("KitchenDeck/LeftMenuBox") as RectTransform;
                var ingRow = leftMenuBox != null ? leftMenuBox.Find("IngredientsRow") as RectTransform : null;
                var dishGrid = leftMenuBox != null ? leftMenuBox.Find("DishGrid") as RectTransform : null;
                Assert.IsNotNull(ingRow);
                Assert.IsNotNull(dishGrid);
                Assert.GreaterOrEqual(ingRow.rect.height, 24f, "Shop IngredientsRow crushed vertically.");
                AssertInside(ingRow, leftMenuBox, 2f, "Shop IngredientsRow inside LeftMenuBox");
                for (int i = 0; i < dishGrid.childCount; i++)
                {
                    var dc = dishGrid.GetChild(i) as RectTransform;
                    AssertInside(dc, leftMenuBox, 2f, $"Shop Dish_{i} inside LeftMenuBox");
                }

                for (int ti = 0; ti < 3; ti++)
                {
                    var eatLbl = FindChild<TMP_Text>(stageBox, $"KitchenDeck/RightTrayBox/TrayRow/TrayCol_{ti}/EatBuffBtn/Label");
                    AssertSingleLine(eatLbl, $"Shop EatBuffBtn_{ti}");
                }
                yield return CaptureSnapshot(snapDir, "03_Shop.png");
                shop.Close(true);

                // 4) Achievements View
                achievements.Open();
                yield return WaitFrames(2);
                var achContent = achievements.transform.Find("Panel/ScrollArea/Content") as RectTransform;
                Assert.IsNotNull(achContent);
                Assert.Greater(achContent.rect.height, 200f, "Achievements Scroll Content collapsed.");
                yield return CaptureSnapshot(snapDir, "04_Achievements.png");
                achievements.Close(true);

                // 5) Settings View
                settings.Open(true, true);
                yield return WaitFrames(2);
                var setPanel = settings.transform.Find("Panel") as RectTransform;
                Assert.IsNotNull(setPanel);
                Assert.Greater(setPanel.rect.height, 220f, "Settings Panel failed ContentSizeFitter rebuild.");
                yield return CaptureSnapshot(snapDir, "05_Settings.png");
                settings.Close();

                // 6) HUD View + Pause View
                mainMenu.HideImmediate();
                GameConfigSO cfg = Resources.FindObjectsOfTypeAll<GameConfigSO>().Length > 0
                    ? Resources.FindObjectsOfTypeAll<GameConfigSO>()[0]
                    : null;
                BiomeCatalogSO bioCfg = Resources.FindObjectsOfTypeAll<BiomeCatalogSO>().Length > 0
                    ? Resources.FindObjectsOfTypeAll<BiomeCatalogSO>()[0]
                    : null;
                UiSpriteCatalogSO uiCfg = Resources.FindObjectsOfTypeAll<UiSpriteCatalogSO>().Length > 0
                    ? Resources.FindObjectsOfTypeAll<UiSpriteCatalogSO>()[0]
                    : null;
                DifficultyConfigSO diffCfg = Resources.FindObjectsOfTypeAll<DifficultyConfigSO>().Length > 0
                    ? Resources.FindObjectsOfTypeAll<DifficultyConfigSO>()[0]
                    : null;
                WhaleSkinAnimationSO skinCfg = Resources.FindObjectsOfTypeAll<WhaleSkinAnimationSO>().Length > 0
                    ? Resources.FindObjectsOfTypeAll<WhaleSkinAnimationSO>()[0]
                    : null;

                Assert.IsNotNull(cfg, "GameConfigSO missing.");
                Assert.IsNotNull(diffCfg, "DifficultyConfigSO missing.");
                Assert.IsNotNull(skinCfg, "WhaleSkinAnimationSO missing.");
                Assert.IsNotNull(player);
                var previewState = new GameStateService(cfg);
                player.Initialize(cfg, diffCfg, previewState, null, skinCfg);
                previewState.StartRun(GameMode.Normal);
                previewState.AddDistanceUnits(54f);
                previewState.AddBonusScore(15);
                hud.Initialize(previewState, null, bioCfg, null, uiCfg);
                hud.UpdateLive(player, director);
                yield return WaitFrames(2);

                var distCap = FindChild<TMP_Text>(hud.transform, "HudTopLeft/RowMetrics/DistPair/DistCap");
                var scoreCap = FindChild<TMP_Text>(hud.transform, "HudTopLeft/RowMetrics/ScorePair/ScoreCap");
                var hudMode = FindChild<TMP_Text>(hud.transform, "HudModeTopRight");
                Assert.IsNotNull(distCap, "HUD DistCap ('距离') missing.");
                Assert.IsNotNull(scoreCap, "HUD ScoreCap ('得分') missing.");
                Assert.IsNotNull(hudMode, "HUD HudModeTopRight missing.");
                Assert.IsTrue(hudMode.gameObject.activeSelf);
                AssertSingleLine(hudMode, "HUD ModeTopRight");

                var hudModeRt = hudMode.rectTransform;
                var canvasRt = hud.GetComponent<RectTransform>();
                var modeCorners = new Vector3[4];
                var canvasCorners = new Vector3[4];
                hudModeRt.GetWorldCorners(modeCorners);
                canvasRt.GetWorldCorners(canvasCorners);
                float modeCenterX = (modeCorners[0].x + modeCorners[2].x) * 0.5f;
                float canvasCenterX = (canvasCorners[0].x + canvasCorners[2].x) * 0.5f;
                Assert.Greater(modeCenterX, canvasCenterX, "HudModeTopRight must be anchored on the right half of screen.");
                yield return CaptureSnapshot(snapDir, "06_Hud.png");

                pause.Initialize(previewState, null, uiCfg);
                pause.Open();
                yield return WaitFrames(2);
                var pausePanel = pause.transform.Find("Body/Panel") as RectTransform;
                Assert.IsNotNull(pausePanel);
                Assert.Greater(pausePanel.rect.height, 200f, "Pause Panel failed height rebuild.");
                yield return CaptureSnapshot(snapDir, "07_Pause.png");
                pause.ForceCloseWithoutResumeAudio();
            }
            finally
            {
                Time.timeScale = prevTimeScale;
            }
        }

        private static IEnumerator WaitFrames(int count)
        {
            for (int i = 0; i < count; i++) yield return null;
            Canvas.ForceUpdateCanvases();
        }

        private static T FindChild<T>(Transform root, string path) where T : Component
        {
            Transform tr = root != null ? root.Find(path) : null;
            return tr != null ? tr.GetComponent<T>() : null;
        }

        private static void AssertSingleLine(TMP_Text tmp, string label)
        {
            Assert.IsNotNull(tmp, $"{label} TMP_Text missing.");
            Canvas.ForceUpdateCanvases();
            tmp.ForceMeshUpdate(true, true);
            Assert.IsNotNull(tmp.font, $"{label} font is null.");
            Assert.LessOrEqual(tmp.textInfo.lineCount, 1, $"{label} wrapped unexpectedly: '{tmp.text}' ({tmp.textInfo.lineCount} lines).");
        }

        private static void AssertInside(RectTransform child, RectTransform parent, float tolPx, string label)
        {
            Assert.IsNotNull(child, $"{label} child missing.");
            Assert.IsNotNull(parent, $"{label} parent missing.");
            var cc = new Vector3[4];
            var pc = new Vector3[4];
            child.GetWorldCorners(cc);
            parent.GetWorldCorners(pc);

            float scaleTol = tolPx * (child.lossyScale.x > 0.01f ? child.lossyScale.x : 1f);
            Assert.GreaterOrEqual(cc[0].x, pc[0].x - scaleTol, $"{label} clipped left.");
            Assert.LessOrEqual(cc[2].x, pc[2].x + scaleTol, $"{label} clipped right.");
            Assert.GreaterOrEqual(cc[0].y, pc[0].y - scaleTol, $"{label} clipped bottom.");
            Assert.LessOrEqual(cc[2].y, pc[2].y + scaleTol, $"{label} clipped top.");
        }

        private static IEnumerator CaptureSnapshot(string dir, string fileName)
        {
            yield return new WaitForEndOfFrame();
            Texture2D tex = null;
            try
            {
                tex = ScreenCapture.CaptureScreenshotAsTexture();
                if (tex != null && tex.width > 16 && tex.height > 16)
                {
                    File.WriteAllBytes(Path.Combine(dir, fileName), tex.EncodeToPNG());
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[UiVisualAuditTests] Snapshot skipped for {fileName}: {ex.Message}");
            }
            finally
            {
                if (tex != null) Object.Destroy(tex);
            }
        }
    }
}
