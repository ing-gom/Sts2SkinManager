#if DEBUG
using System;
using System.IO;
using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.Core.Nodes.Screens.CharacterSelect;
using MegaCrit.Sts2.Core.Nodes.Screens.MainMenu;

namespace Sts2SkinManager.Runtime;

/// <summary>
/// Debug-only visual check of the overlay. Armed by <c>selftest.ui.flag</c> next to the DLL: waits for the
/// main menu, opens the single-player character select, expands the panel, and saves screenshots
/// (<c>selftest.ui.*.png</c>) plus <c>selftest.ui.txt</c>, then quits. Never compiled into Release.
/// </summary>
internal static class UiShotTest
{
    private static string _dir = "";
    private static string _character = "";   // optional flag content: character id to select first

    public static void ArmIfRequested()
    {
        try
        {
            _dir = Path.GetDirectoryName(typeof(UiShotTest).Assembly.Location) ?? "";
            var flag = Path.Combine(_dir, "selftest.ui.flag");
            if (!File.Exists(flag)) return;
            _character = File.ReadAllText(flag).Trim();
            File.Delete(flag);
            MainFile.Logger.Info("UISHOT | armed");
            Callable.From(() => _ = Run()).CallDeferred();
        }
        catch (Exception ex) { MainFile.Logger.Warn($"UISHOT | arm failed: {ex}"); }
    }

    private static async Task Run()
    {
        var log = new System.Text.StringBuilder();
        void W(string s) { log.AppendLine(s); MainFile.Logger.Info("UISHOT | " + s); }
        bool ok = false;
        try
        {
            var tree = (SceneTree)Engine.GetMainLoop();
            NMainMenu? menu = null;
            for (int i = 0; i < 240 && menu == null; i++) { await Wait(tree, 0.5); menu = Find<NMainMenu>(tree.Root); }
            if (menu == null) { W("main menu never appeared"); return; }
            await Wait(tree, 2);
            var screen = menu.SubmenuStack.GetSubmenuType<NCharacterSelectScreen>();
            screen.InitializeSingleplayer();
            menu.SubmenuStack.Push(screen);
            W("character select pushed");
            await Wait(tree, 3);
            if (_character.Length > 0)
            {
                NCharacterSelectButton? pick = null;
                foreach (var b in FindAll<NCharacterSelectButton>(screen))
                    if (string.Equals(b.Character?.Id?.Entry, _character, StringComparison.OrdinalIgnoreCase)) pick = b;
                if (pick != null) { pick.Select(); W($"selected {_character}"); await Wait(tree, 3); }
                else W($"character {_character} not found");
            }
            await Shot(tree, "01_collapsed");
            string[] tabs = { "02_applied", "03_cards", "04_mixed", "05_other", "06_custom" };
            int[] keys = { 0, 1, 2, 3, 4 };
            for (int i = 0; i < tabs.Length; i++)
            {
                SkinSelectorOverlay.DebugShowTab(keys[i]);
                await Wait(tree, 1);
                await Shot(tree, tabs[i]);
            }
            SkinSelectorOverlay.DebugShowTab(0);
            SkinSelectorOverlay.DebugOpenDropdown();
            await Wait(tree, 1);
            await Shot(tree, "07_dropdown");
            SkinSelectorOverlay.DebugCloseDropdown();

            // Card-pack hover preview (first card art of the pack).
            SkinSelectorOverlay.DebugShowTab(1);
            SkinSelectorOverlay.DebugHoverCard("RegentCardsAnimeRework");
            await Wait(tree, 1.5);
            await Shot(tree, "08_card_preview");
            SkinSelectorOverlay.DebugEndHover();

            // Pick another skin (pending only) -> Save/Discard light up, the eye icon appears; hover it.
            W("select variant: " + (SkinSelectorOverlay.DebugSelectVariantWithPreview() ?? "none with preview"));
            await Wait(tree, 1);
            SkinSelectorOverlay.DebugHoverSkinPreview();
            await Wait(tree, 1.5);
            await Shot(tree, "09_skin_preview");
            SkinSelectorOverlay.DebugEndHover();

            // Restart prompt shown after Save (long countdown; we quit long before it could fire).
            // Real 10 s countdown so the caption reads naturally; we shoot at ~1 s and quit at once
            // (the finally block), well before it could fire.
            RestartCountdownModal.ShowOrReset("", 10);
            await Wait(tree, 1.2);
            await Shot(tree, "10_restart_modal");
            ok = true;
        }
        catch (Exception ex) { W("threw: " + ex); }
        finally
        {
            try { File.WriteAllText(Path.Combine(_dir, "selftest.ui.txt"), (ok ? "RESULT: OK\n" : "RESULT: FAIL\n") + log); } catch { }
            ((SceneTree)Engine.GetMainLoop()).Quit();
        }
    }

    private static async Task Wait(SceneTree tree, double s) => await tree.ToSignal(tree.CreateTimer(s), SceneTreeTimer.SignalName.Timeout);

    private static async Task Shot(SceneTree tree, string name)
    {
        await tree.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        var img = tree.Root.GetTexture()?.GetImage();
        img?.SavePng(Path.Combine(_dir, $"selftest.ui.{name}.png"));
    }

    private static System.Collections.Generic.List<T> FindAll<T>(Node n, System.Collections.Generic.List<T>? acc = null) where T : class
    {
        acc ??= new();
        if (n is T t) acc.Add(t);
        foreach (var c in n.GetChildren()) FindAll(c, acc);
        return acc;
    }

    private static T? Find<T>(Node n) where T : class
    {
        if (n is T t) return t;
        foreach (var c in n.GetChildren()) { var r = Find<T>(c); if (r != null) return r; }
        return null;
    }
}
#endif
