using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Modding;
using Sts2SkinManager.Config;
using Sts2SkinManager.Discovery;
using Sts2SkinManager.Runtime;

namespace Sts2SkinManager;

[ModInitializer(nameof(Initialize))]
public partial class MainFile : Node
{
    public const string ModId = "Sts2SkinManager";

    public static MegaCrit.Sts2.Core.Logging.Logger Logger { get; }
        = new(ModId, MegaCrit.Sts2.Core.Logging.LogType.Generic);

    public static void Initialize()
    {
        try
        {
            ApplyHarmonyPatches();
            Run();
#if DEBUG
            Runtime.UiShotTest.ArmIfRequested();
#endif
        }
        catch (Exception ex)
        {
            Logger.Warn($"init failed: {ex}");
        }
    }

    private static void ApplyHarmonyPatches()
    {
        // Patch class by class instead of PatchAll: one target drifting on a new game branch (renamed
        // parameter, changed return type) must cost only that feature, not abort Initialize before
        // Run() — which is what silently disabled the whole mod on beta v0.113.
        var harmony = new Harmony(ModId);
        int ok = 0, failed = 0;
        foreach (var type in AccessTools.GetTypesFromAssembly(typeof(MainFile).Assembly))
        {
            if (!type.GetCustomAttributes(typeof(HarmonyPatch), true).Any()
                && !type.GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)
                        .Any(m => m.GetCustomAttributes(typeof(HarmonyPatch), true).Any()))
                continue;
            try
            {
                harmony.CreateClassProcessor(type).Patch();
                ok++;
            }
            catch (Exception ex)
            {
                failed++;
                Logger.Warn($"patch class {type.Name} failed (feature disabled, rest continues): {ex.GetBaseException().Message}");
            }
        }
        Logger.Info($"Harmony patches applied: {ok} classes ok, {failed} failed.");
    }

    // Given a workshop mod folder STS2 resolved via Steam
    // (…/workshop/content/<appId>/<itemId>[/sub…]), climb to the "content/<appId>" directory so the
    // scanner treats each <itemId> as a mod folder — matching how the local mods/ root is walked.
    // Returns null if <appId> is not an ancestor segment (unexpected layout → skip, don't guess).
    private static string? WorkshopContentRoot(string modFolder, string appId)
    {
        try
        {
            var dir = new DirectoryInfo(modFolder);
            while (dir?.Parent != null)
            {
                if (string.Equals(dir.Parent.Name, appId, StringComparison.Ordinal))
                    return dir.Parent.FullName;
                dir = dir.Parent;
            }
        }
        catch { }
        return null;
    }

    private static void Run()
    {
        var executablePath = OS.GetExecutablePath();
        var gameDir = Path.GetDirectoryName(executablePath)!;
        var modsDir = Path.Combine(gameDir, "mods");
        var userDataDir = OS.GetUserDataDir();
        var managerDataDir = Path.Combine(userDataDir, ModId);
        Directory.CreateDirectory(managerDataDir);

        // Scan roots, in priority order. modsDir (manual installs next to the executable) comes
        // first so that when a mod exists in BOTH the local mods/ folder and a Steam Workshop
        // subscription, the local copy wins — matching STS2's own ModManager, which disables the
        // Workshop version of a duplicate id.
        //
        // Steam Workshop subscriptions install OUTSIDE mods/: under
        // <library>/steamapps/workshop/content/<appId>/<itemId>/. STS2 resolves that path via the
        // Steam API (SteamUGC.GetItemInstallInfo) and loads both sources, so we must too — otherwise
        // workshop-subscribed skins never appear in the manager. Steam guarantees workshop content
        // lives in the SAME library as the game, so deriving it relative to gameDir
        // (steamapps/common/<game> → ../../workshop/content/<appId>) is robust with no Steam binding.
        // Safe to read from Steam's managed folder: SkinManager never mutates scanned mod folders —
        // mounting is in-memory via the LoadResourcePack intercept (see ManagedPckRegistry).
        const string steamWorkshopAppId = "2868840"; // Slay the Spire 2
        var modRoots = new List<string> { modsDir };

        // Primary, OS-agnostic source: STS2's own ModManager already resolved every subscribed
        // workshop mod's install folder via the Steam API (SteamUGC.GetItemInstallInfo → an ABSOLUTE
        // path). We read those back and climb to the shared "content/<appId>" root so the scanner
        // sees each <itemId> as a mod folder — exactly like the local mods/ root. By the time this
        // mod's initializer runs, ModManager has finished reading all mods (local + steam) but not
        // yet finished loading them, so ModManager.Mods is fully populated here.
        var workshopRoots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            foreach (var mod in ModManager.Mods)
            {
                if (mod == null || mod.modSource != ModSource.SteamWorkshop) continue;
                var root = WorkshopContentRoot(mod.path, steamWorkshopAppId);
                if (root != null) workshopRoots.Add(root);
            }
        }
        catch (Exception ex) { Logger.Warn($"could not read workshop roots from ModManager: {ex.Message}"); }

        // Fallback: relative derivation from the executable. This only holds on Windows/Linux, where
        // the executable lives directly in steamapps/common/<game>/. On macOS the executable is
        // buried in <game>.app/Contents/MacOS/, so ".." twice lands inside the .app bundle — which is
        // the bug this replaces. Kept only to cover the case where ModManager yielded nothing (e.g.
        // Steam not initialised, or a manual copy of workshop content).
        try
        {
            var derived = Path.GetFullPath(Path.Combine(gameDir, "..", "..", "workshop", "content", steamWorkshopAppId));
            if (Directory.Exists(derived)) workshopRoots.Add(derived);
        }
        catch (Exception ex) { Logger.Warn($"could not resolve steam workshop mods root: {ex.Message}"); }

        foreach (var root in workshopRoots)
        {
            if (string.Equals(root, Path.GetFullPath(modsDir), StringComparison.OrdinalIgnoreCase)) continue;
            modRoots.Add(root);
            Logger.Info($"steam workshop mods root: {root}");
        }

        var baseCharacters = SkinModScanner.ScanBaseCharacters(gameDir);
        Logger.Info($"base character roster ({baseCharacters.Count}): [{string.Join(", ", baseCharacters.OrderBy(x => x))}]");

        // Read existing DLL-skin assignments BEFORE scanning, so the scanner can inject
        // assignments-only mods (e.g. Hcxmmx_King_Skin) as Character variants even though their
        // pck has no animations/characters/{base}/ paths.
        var preliminaryChoicesPath = Path.Combine(managerDataDir, "skin_choices.json");

        // Entity-based rescue: prior versions may have auto-assigned content mods (Act4FinalAscent
        // pattern) as Defect skins via CharacterIdSuggester false positives. Run a metadata-level
        // type-graph check on each assigned mod's DLL and demote any that defines new MonsterModel/
        // EventModel/EncounterModel/CardModel/PowerModel/RelicModel/PotionModel subclasses. This
        // must run BEFORE the scanner reads _dll_skin_assignments — otherwise the demoted mod still
        // gets dll-blocked for the current session.
        var rescue = EntityBasedRescue.RunPreScan(modRoots, preliminaryChoicesPath, baseCharacters);

        var preliminaryChoices = SkinChoicesConfig.LoadOrEmpty(preliminaryChoicesPath);
        var preliminaryDllAssignments = preliminaryChoices.DllSkinAssignments;
        var preliminaryDllSkipped = preliminaryChoices.DllSkinSkipped;

        var detected = SkinModScanner.Scan(modRoots, baseCharacters, out var skippedCustom, preliminaryDllAssignments, preliminaryDllSkipped);
        var characterMods = detected.Where(d => d.Kind == SkinModKind.Character).ToList();
        var cardMods = detected.Where(d => d.Kind == SkinModKind.Cards).ToList();
        var eventArtMods = detected.Where(d => d.Kind == SkinModKind.EventArt).ToList();

        if (skippedCustom.Count > 0)
        {
            Logger.Info($"skipped {skippedCustom.Count} custom-character mod(s) — not in base roster, leaving auto-mount intact:");
            foreach (var s in skippedCustom) Logger.Info($"  [skip] {s.ModId} → [{string.Join(",", s.CharacterIds)}] {s.DomainsLabel}");
        }

        Logger.Info($"detected {characterMods.Count} character skin pck(s), {cardMods.Count} card pack pck(s), {eventArtMods.Count} event-art pck(s):");
        foreach (var d in characterMods)
        {
            ManagedPckRegistry.Manage(d.PckPath);
            var mixedTag = d.IsMixed ? " (mixed)" : "";
            Logger.Info($"  [char] {d.ModId} → [{string.Join(",", d.Characters)}]{mixedTag} {d.DomainsLabel}");
        }
        foreach (var d in cardMods)
        {
            var mixedTag = d.IsMixed ? " (mixed)" : "";
            Logger.Info($"  [cards] {d.ModId}{mixedTag} {d.DomainsLabel}");
        }
        foreach (var d in eventArtMods)
        {
            Logger.Info($"  [events] {d.ModId} {d.DomainsLabel}");
        }

        // Dedicated mixed-domain summary — collects every IsMixed mod across both Kinds so the
        // user can spot cross-domain mods at a glance. Mount routing is unchanged (each mod
        // still mounts per its Kind); this block is purely diagnostic visibility. A "mixed" mod
        // is one that touches both character-related (spine or char_select) AND card-related
        // (card_art or card_portraits) assets — these are most likely to visually conflict with
        // other mods targeting the same character.
        var mixedAll = detected.Where(d => d.IsMixed).ToList();
        if (mixedAll.Count > 0)
        {
            Logger.Info($"{mixedAll.Count} mixed mod(s) — touch both character and card asset domains:");
            foreach (var d in mixedAll)
            {
                var kind = d.Kind == SkinModKind.Character ? "char" : "cards";
                var charsTag = d.Characters.Count > 0 ? $" → [{string.Join(",", d.Characters)}]" : "";
                Logger.Info($"  [mixed] {d.ModId}{charsTag} {d.DomainsLabel} (mounted as {kind})");
            }
        }

        var byCharacter = new Dictionary<string, List<DetectedSkinMod>>();
        foreach (var d in characterMods)
        {
            foreach (var c in d.Characters)
            {
                if (!byCharacter.TryGetValue(c, out var list))
                {
                    list = new List<DetectedSkinMod>();
                    byCharacter[c] = list;
                }
                list.Add(d);
            }
        }

        var settings = Sts2SettingsWriter.FindAndLoad(userDataDir);
        // NOTE: the load-order self-bootstrap (deciding whether to reorder ahead of, or disable, the
        // skin mods we suppress) runs LATER — after `keepDllModIds` is computed — because we only
        // need to precede the skins we actually block, not the active pick. See below.

        var choicesPath = Path.Combine(managerDataDir, "skin_choices.json");

        // Modpack preset: a curator can ship `mods/Sts2SkinManager/modpack_preset.preset` alongside
        // their mod bundle. When a fresh install has no user-side choices yet, we seed from it so
        // the recipient just unzips and plays. After seeding, the user_data file becomes the truth
        // and every Save() mirrors back to the preset path — so re-zipping `mods/` always carries
        // the latest selection forward. Mod-update zips MUST NOT contain modpack_preset.preset or
        // they'll overwrite recipient selections.
        var selfDir = Path.GetDirectoryName(typeof(MainFile).Assembly.Location) ?? Path.Combine(modsDir, ModId);
        var presetPath = Path.Combine(selfDir, "modpack_preset.preset");
        // [NOTE] Migration block — remove from here...
        // v0.12.2: Renamed preset file from modpack_preset.json → modpack_preset.preset. STS2's
        // ModManager walks the entire mods/ tree and tries to deserialize every .json as a mod
        // manifest, so the old name produced a one-line error on every boot ("missing the 'id'
        // field"). The error was harmless — our DLL still loaded — but it spammed user logs.
        // The blocks below pick up any leftover .json copies and rename them, also covering the
        // pre-v0.11.6 hardcoded-path case (mods/Sts2SkinManager/modpack_preset.json) for users
        // whose DLL lives in a non-standard subdirectory. Safe to delete after a few releases.
        var legacyJsonCandidates = new[]
        {
            Path.Combine(selfDir, "modpack_preset.json"),
            Path.Combine(modsDir, ModId, "modpack_preset.json"),
        };
        foreach (var oldJson in legacyJsonCandidates)
        {
            if (!File.Exists(oldJson)) continue;
            if (string.Equals(oldJson, presetPath, StringComparison.OrdinalIgnoreCase)) continue;
            try
            {
                if (!File.Exists(presetPath)) File.Copy(oldJson, presetPath);
                File.Delete(oldJson);
                Logger.Info($"migrated legacy preset {oldJson} → {presetPath}");
            }
            catch (Exception ex) { Logger.Warn($"preset migrate failed ({oldJson}): {ex.Message}"); }
        }
        // ...to here. [/NOTE]
        if (!File.Exists(choicesPath) && File.Exists(presetPath))
        {
            try
            {
                File.Copy(presetPath, choicesPath);
                Logger.Info($"seeded skin_choices.json from modpack preset ({presetPath}).");
            }
            catch (Exception ex)
            {
                Logger.Warn($"preset seed failed: {ex.Message}");
            }
        }
        SkinChoicesConfig.PresetMirrorPath = presetPath;

        var choices = SkinChoicesConfig.LoadOrEmpty(choicesPath);
        foreach (var (character, variants) in byCharacter)
        {
            choices.SyncAvailableVariants(character, variants.Select(v => v.ModId));
        }
        choices.SyncCardPacks(cardMods.Select(c => c.ModId));

        // Mixed mods (character spine + card art bundled). Tracked separately from CardPacks so the
        // user can toggle them on top of the dropdown's main-spine choice with explicit priority.
        var mixedMods = characterMods.Where(m => m.IsMixed).ToList();
        choices.SyncMixedAddons(mixedMods.Select(m => m.ModId));

        // Only mixed mods that actually bundle a revertible body (ATA-style namespace scene/image
        // paths) can use the "Selected look / Mod look" toggle — others (e.g. AncientWaifus) would
        // get a no-op overlay, so they're excluded from the flag set and the toggle is hidden for them.
        var vanillaBodyEligible = mixedMods
            .Where(m => VanillaBodyOverlayBuilder.HasRevertibleBody(m.PckPath))
            .Select(m => m.ModId)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        choices.VanillaBodyMods.RemoveWhere(id => !vanillaBodyEligible.Contains(id));

        // Mirror axis: mixed mods that bundle revertible card art (e.g. raye) can use the
        // "Vanilla cards / Mod cards" toggle — keep the mod's body but revert its card art to stock.
        var vanillaCardsEligible = mixedMods
            .Where(m => VanillaCardsOverlayBuilder.HasRevertibleCards(m.PckPath))
            .Select(m => m.ModId)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        choices.VanillaCardsMods.RemoveWhere(id => !vanillaCardsEligible.Contains(id));
        Logger.Info($"toggle eligibility → mixed=[{string.Join(", ", mixedMods.Select(m => m.ModId))}] " +
                    $"vanillaBodyEligible=[{string.Join(", ", vanillaBodyEligible)}] " +
                    $"vanillaCardsEligible=[{string.Join(", ", vanillaCardsEligible)}]");

        // Drive the Harmony-level card revert (Patches.CardVanillaPortraitPatch). Map each flagged
        // mixed mod to the character pool(s) it reskins, so the getter prefix forces stock art for
        // those pools — this is what actually beats RitsuLib/ATA (a pck overlay can't; the framework
        // resolves the portrait path above the resource filesystem). Keyed by pool title (character).
        var vanillaCardPools = mixedMods
            .Where(m => choices.VanillaCardsMods.Contains(m.ModId))
            .SelectMany(m => m.Characters)
            .Select(c => c.ToLowerInvariant())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        Patches.CardVanillaPortraitPatch.SetVanillaPools(vanillaCardPools);
        if (vanillaCardPools.Count > 0)
            Logger.Info($"vanilla-cards (Harmony): forcing stock card art for pool(s) [{string.Join(", ", vanillaCardPools)}]");

        // Mod-cards (opposite axis): a direct-override mixed mod (raye-style) ships its card art as a
        // ".tres.remap" into the card atlas, which Godot ignores for a late-mounted pack, so the card
        // stays vanilla even though the mod is selected. But it ALSO ships the packed portrait png as a
        // direct ctex byte-override (the same mechanism that makes its BODY work). For each such mod
        // that is mounted (dropdown pick or enabled mixed addon) and NOT reverted to vanilla, redirect
        // its cards' PortraitPath to that packed png so the override wins. Keyed "{pool}/{entry}".
        bool IsMounted(DetectedSkinMod m)
        {
            if (choices.MixedAddons.Enabled.TryGetValue(m.ModId, out var en) && en) return true;
            foreach (var c in m.Characters)
                if (choices.Characters.TryGetValue(c, out var ch)
                    && string.Equals(ch.Active, m.ModId, StringComparison.OrdinalIgnoreCase))
                    return true;
            return false;
        }
        var modCardKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var m in mixedMods)
        {
            if (choices.VanillaCardsMods.Contains(m.ModId) || !IsMounted(m)) continue;
            foreach (var k in VanillaCardsOverlayBuilder.CollectPackedPortraitCardKeys(m.PckPath))
                modCardKeys.Add(k);
        }
        Patches.CardVanillaPortraitPatch.SetModCardKeys(modCardKeys);
        if (modCardKeys.Count > 0)
            Logger.Info($"mod-cards (Harmony): surfacing {modCardKeys.Count} direct-override card(s) via packed portrait [{string.Join(", ", modCardKeys.Take(12))}{(modCardKeys.Count > 12 ? ", …" : "")}]");

        choices.Save(choicesPath);
        Logger.Info($"skin_choices.json → {choicesPath}");
        Logger.Info($"card pack state: ordering=[{string.Join(", ", choices.CardPacks.Ordering)}], enabled={{ {string.Join(", ", choices.CardPacks.Enabled.Select(kv => $"{kv.Key}={kv.Value}"))} }}");
        if (mixedMods.Count > 0)
        {
            Logger.Info($"mixed addon state: ordering=[{string.Join(", ", choices.MixedAddons.Ordering)}], enabled={{ {string.Join(", ", choices.MixedAddons.Enabled.Select(kv => $"{kv.Key}={kv.Value}"))} }}");
        }

        // Mount order matters: ordering[0] is highest priority = mounted LAST = wins on overlapping
        // paths. (1) Mixed addons first (in reverse-ordering), then (2) the dropdown's main-spine
        // choice last — so the dropdown choice always overrides spine conflicts coming from mixed
        // mods, while non-conflicting paths from mixed mods (card art, events) stay applied.
        if (mixedMods.Count > 0)
        {
            var mixedById = mixedMods.ToDictionary(m => m.ModId, m => m, StringComparer.OrdinalIgnoreCase);
            foreach (var modId in choices.MixedAddons.Ordering.AsEnumerable().Reverse())
            {
                if (!choices.MixedAddons.Enabled.TryGetValue(modId, out var enabled) || !enabled) continue;
                if (!mixedById.TryGetValue(modId, out var mod)) continue;
                RuntimeMountService.MountVariantPck(mod.PckPath);
            }
        }

        foreach (var (character, variants) in byCharacter)
        {
            if (!choices.Characters.TryGetValue(character, out var choice)) continue;
            if (string.Equals(choice.Active, "default", StringComparison.OrdinalIgnoreCase)) continue;

            var variant = variants.FirstOrDefault(v => string.Equals(v.ModId, choice.Active, StringComparison.OrdinalIgnoreCase));
            if (variant == null)
            {
                Logger.Warn($"choices.json says character '{character}' active='{choice.Active}' but no such variant found.");
                continue;
            }
            RuntimeMountService.MountVariantPck(variant.PckPath);
        }

        // Block DLL loading for non-active character mods. Without this, mods like
        // Booba-Necrobinder-Mod register Harmony patches that force-scale every base
        // necrobinder instance regardless of which skin the user selected.
        // Only effective if SkinManager loaded first (i.e. fileReordered == false this boot).
        var keepDllModIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (character, _) in byCharacter)
        {
            if (!choices.Characters.TryGetValue(character, out var choice)) continue;
            if (string.IsNullOrEmpty(choice.Active)) continue;
            if (string.Equals(choice.Active, "default", StringComparison.OrdinalIgnoreCase)) continue;
            keepDllModIds.Add(choice.Active);
        }
        foreach (var m in mixedMods)
        {
            if (choices.MixedAddons.Enabled.TryGetValue(m.ModId, out var en) && en)
                keepDllModIds.Add(m.ModId);
        }
        // Vanilla-body mods keep their DLL loaded so their custom cards stay; the body is reverted
        // by the overlay mounted below, not by blocking the DLL.
        foreach (var modId in choices.VanillaBodyMods) keepDllModIds.Add(modId);
        // Vanilla-cards mods keep their DLL/pck loaded so their body stays; the card art is reverted
        // by a card overlay mounted below.
        foreach (var modId in choices.VanillaCardsMods) keepDllModIds.Add(modId);
        // Reverse-dependency guard. A blocked mod is "not loaded" as far as STS2's loader is
        // concerned, so every mod that declares it as a dependency fails with
        // MOD_ERROR.MISSING_DEPENDENCY and the player lands on the mod-error screen instead of the
        // menu (details in Discovery/ModDependencyIndex.cs). A skin with dependents therefore keeps
        // its DLL. Only the DLL — its pck stays managed, so the dropdown still switches bodies; all
        // we give up is suppressing whatever Harmony patches that skin registers, which is a
        // cosmetic leak rather than an unbootable game.
        var dependencyIndex = ModDependencyIndex.Build(modRoots);
        if (dependencyIndex.EdgeCount > 0)
            Logger.Info($"dependency index: {dependencyIndex.EdgeCount} declared dependency edge(s) among installed mods.");

        foreach (var d in characterMods)
        {
            if (keepDllModIds.Contains(d.ModId)) continue;

            var dependents = dependencyIndex.DependentsOf(d.ModId);
            if (dependents.Count > 0)
            {
                Logger.Warn($"  [dll-keep] {d.ModId} — declared as a dependency by [{string.Join(", ", dependents)}]; leaving its DLL loaded (blocking it would fail them at boot with MOD_ERROR.MISSING_DEPENDENCY).");
                continue;
            }

            ManagedDllRegistry.Manage(d.ModId);
            Logger.Info($"  [dll-block] {d.ModId}");
        }

        ApplyLoadOrderBootstrap(settings, characterMods, keepDllModIds, choices, choicesPath, managerDataDir, dependencyIndex);

        if (settings != null && cardMods.Count > 0)
        {
            var settingsChanged = CardPackApplier.ApplyToSettings(settings, choices.CardPacks, cardMods);
            var memoryChanged = CardPackApplier.ApplyToMemoryModList(choices.CardPacks);
            if (settingsChanged)
            {
                Sts2SettingsWriter.Save(settings);
                Logger.Info($"card pack settings.save updated (mem={memoryChanged}); takes full effect on next restart");
            }
        }

        _watcher = new ChoicesFileWatcher(choicesPath, managerDataDir, byCharacter, cardMods, choices);
        _watcher.Start();

        // Build the unified All Mods list. Spans every mod SkinManager is aware of: character
        // variants, card skins, mixed mods, user-skipped DLL mods, and pending DLL+pck mods.
        // Excludes SkinManager itself, BaseLib, Sts2* sister mods, and custom-character mods.
        var customCharacterIdsForPanel = skippedCustom.Select(s => s.ModId).ToList();
        var allMods = UnifiedModBuilder.Build(modRoots, detected, choices, customCharacterIdsForPanel, baseCharacters);
        if (allMods.Count > 0)
        {
            Logger.Info($"all mods: {allMods.Count} mod(s) tracked:");
            foreach (var m in allMods)
            {
                var categoryLabel = m.Category switch
                {
                    Discovery.UnifiedModCategory.CharacterSkin => $"char→{m.Character ?? "?"}",
                    Discovery.UnifiedModCategory.CardSkin => "card",
                    Discovery.UnifiedModCategory.Mixed => $"mixed→{m.Character ?? "?"}",
                    Discovery.UnifiedModCategory.EventArt => "events",
                    Discovery.UnifiedModCategory.NotManaged => "skipped",
                    _ => "pending",
                };
                var entityTag = m.DefinesContentEntities ? " [content-mod]" : "";
                Logger.Info($"  [all-mods] {m.ModId} → {categoryLabel}{entityTag}");
            }
        }

        // Read current mod_list enabled state so the "Other Mods" tab checkbox reflects the
        // game's actual per-mod is_enabled. Falls back to empty (defaults to true per row) if
        // settings.save is missing.
        var bootModEnabled = settings != null
            ? Sts2SettingsWriter.ReadModEnabledState(settings)
            : new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

        SkinSelectorOverlay.Configure(choicesPath, byCharacter, cardMods, mixedMods, allMods, baseCharacters, bootModEnabled, vanillaBodyEligible, skippedCustom, vanillaCardsEligible);
        SkinSelectorOverlay.SetWatcher(_watcher);

        // Defer ModConfig registration so the framework's own Initialize can run first.
        if (Engine.GetMainLoop() is SceneTree tree)
        {
            tree.CreateTimer(0.0).Timeout += ModConfigBridge.TryRegister;

            // Vanilla-body overlays for mixed mods set to "keep cards, vanilla body". Deferred:
            // SkinManager loads first in mod_list, so a target mod's own pck isn't mounted yet
            // during Run(). A next-frame timer fires after every mod has loaded, so the overlay
            // mounts AFTER the mod's pck and wins the overlapping character paths (card paths are
            // left untouched, so the mod's DLL keeps providing its custom card art).
            var vanillaBodyMods = characterMods.Where(m => choices.VanillaBodyMods.Contains(m.ModId)).ToList();
            if (vanillaBodyMods.Count > 0)
            {
                Logger.Info($"vanilla-body: {vanillaBodyMods.Count} mod(s) flagged [{string.Join(",", vanillaBodyMods.Select(m => m.ModId))}] — mounting vanilla-body overlay(s) after mod pcks load");
                var baseGamePck = Path.Combine(gameDir, "SlayTheSpire2.pck");
                var overlayDir = Path.Combine(managerDataDir, "overlays");
                tree.CreateTimer(0.0).Timeout += () =>
                {
                    foreach (var m in vanillaBodyMods)
                    {
                        try
                        {
                            var overlayPath = VanillaBodyOverlayBuilder.Build(m.PckPath, baseGamePck, overlayDir);
                            if (overlayPath != null) RuntimeMountService.MountVariantPck(overlayPath);
                        }
                        catch (Exception ex) { Logger.Warn($"vanilla-body overlay failed for {m.ModId}: {ex.Message}"); }
                    }
                };
            }

            // "Vanilla cards" is handled at the Harmony layer (Patches.CardVanillaPortraitPatch,
            // wired via SetVanillaPools above), NOT by a pck overlay: card-art frameworks (RitsuLib/
            // ATA) resolve the portrait path with their own prefix above the resource filesystem, so a
            // mounted base-game overlay never wins. Forcing the stock PortraitPath in a higher-priority
            // prefix is what actually reverts the art. (No deferred mount needed here.)

            // After all other mods finish their Harmony patches, sweep for DLL-driven character
            // skins (Hcxmmx_King_Skin pattern) — mods whose pck has no standard skin paths but
            // whose DLL patches CharacterModel / NCharacterSelectButton / spine types. Auto-suggests
            // a base character via byte-frequency, writes assignments to skin_choices.json, then
            // shows a single restart modal so v0.7.0 DLL block can take effect on next boot.
            var alreadyDetectedIds = detected.Select(d => d.ModId).ToList();
            // Pck-scanner found `animations/characters/{non_base}/` for these — they're custom-
            // character mods. Their DLLs may patch CharacterModel (abstract) for the new
            // character's spine setup, and may reference base-game audio/asset paths (e.g. STS1
            // ports that reuse Necrobinder SFX events). The byte-frequency suggester would
            // mis-attribute those references to a base character and auto-assign the mod as
            // that character's skin — which then strands the custom character via DLL-block
            // whenever the user picks "default" or another skin. Pass them through so the
            // detection service short-circuits before suggesting.
            var customCharacterIds = skippedCustom.Select(s => s.ModId).ToList();
            DllSkinDetectionService.ScheduleAfter(tree, modRoots, choicesPath, managerDataDir, baseCharacters, alreadyDetectedIds, customCharacterIds);
        }
    }

    // Keep SkinManager loading BEFORE the skin mods it suppresses (so its TryLoadMod prefix can
    // disable them at runtime), without fighting unrelated "force-first" mods.
    //
    // Strategy (the reorder step this used to describe is gone — see the v0.23.0 note in the body):
    //  1. Targets = character skins that contradict a choice the user actually made
    //     (ConflictsWithUserChoice) and that we haven't already resolved via persistent-disable.
    //     A character nobody has picked for is NOT a target — treating it as one is what made
    //     v0.27.1 and earlier disable a fresh install's entire skin collection (fixed in v0.27.2).
    //  2. A target sitting AHEAD of us in mod_list couldn't be intercepted this boot, so disable it
    //     via is_enabled=false. The game strips disabled mods before any mod loads, so the conflict
    //     ends deterministically in one restart with no mod_list reordering.
    //  3. Auto-heal: if the user later picks a skin we'd disabled (it's now a "keep"), re-enable it;
    //     re-enable anything disabled without a user decision behind it, or that another installed
    //     mod depends on; drop entries whose mod is gone.
    //  4. Never disable a mod another installed mod declares as a dependency — the game reports
    //     MOD_ERROR.MISSING_DEPENDENCY for the dependent and shows a mod-error screen at boot.
    //     Same guard as the dll-block loop in Run(); see Discovery/ModDependencyIndex.cs.
    private static void ApplyLoadOrderBootstrap(
        Sts2SettingsFile? settings,
        List<DetectedSkinMod> characterMods,
        HashSet<string> keepDllModIds,
        SkinChoicesConfig choices,
        string choicesPath,
        string managerDataDir,
        ModDependencyIndex dependencyIndex)
    {
        if (settings == null) return;

        var detectedCharIds = new HashSet<string>(characterMods.Select(d => d.ModId), StringComparer.OrdinalIgnoreCase);
        var modById = new Dictionary<string, DetectedSkinMod>(StringComparer.OrdinalIgnoreCase);
        foreach (var d in characterMods) modById[d.ModId] = d;

        // Does this mod contradict a choice the USER actually made? Only then is disabling it
        // justified.
        //
        // The old rule was "not the active pick" — but on a fresh install nobody has picked
        // anything, and SyncAvailableVariants seeds every detected character with the placeholder
        // Active="default". That read identically to "the user wants vanilla everywhere", so every
        // skin mod became a suppression target. Combined with the game appending newly-installed
        // mods to the END of mod_list (so SkinManager starts behind everything already installed),
        // the very first boot disabled the user's entire skin collection at once — reported from
        // the Workshop page, and the exact opposite of what installing a skin manager should do.
        //
        // CharacterSkinChoice.UserChosen separates the two: it is only set when the dropdown writes
        // a selection (including an explicit "default"). A character nobody has touched is left
        // alone, and an early-loading skin there just keeps doing what it did before SkinManager
        // existed — the status quo the user installed it for.
        //
        // A mod skinning several characters counts as conflicting if it contradicts ANY decided
        // one: that decision is real and the mod would override it. The undecided characters it
        // also covers lose their (unchosen) skin as collateral — acceptable, and the All Mods
        // checkbox re-enables it.
        bool ConflictsWithUserChoice(DetectedSkinMod d)
        {
            foreach (var c in d.Characters)
            {
                if (!choices.Characters.TryGetValue(c, out var choice)) continue;
                if (!choice.UserChosen) continue; // never decided → nothing to defend.
                if (string.Equals(choice.Active, d.ModId, StringComparison.OrdinalIgnoreCase)) continue;
                return true;
            }
            return false;
        }

        // Auto-heal the resolved-by-disable set. Re-enabling needs a restart (the game loads it next
        // boot); a stale entry (mod uninstalled) is just forgotten.
        var enableChanges = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        var restoredMods = new List<string>();
        foreach (var id in choices.LoadOrderResolvedByDisable.ToList())
        {
            if (keepDllModIds.Contains(id))
            {
                enableChanges[id] = true; // user actively wants this skin now — undo our disable.
                choices.LoadOrderResolvedByDisable.Remove(id);
            }
            else if (!detectedCharIds.Contains(id))
            {
                choices.LoadOrderResolvedByDisable.Remove(id); // mod gone; nothing to re-enable.
            }
            else if (dependencyIndex.DependentsOf(id).Count > 0)
            {
                // Retroactive repair for the boot-breaking case: we disabled this skin while
                // another installed mod declares it as a dependency, so every boot since has failed
                // that dependent with MOD_ERROR.MISSING_DEPENDENCY — for the user, "the game won't
                // start". Hand it back unconditionally (even when it still contradicts a pick: a
                // skin applying where it shouldn't is a cosmetic problem, an unbootable game is
                // not). The disable loop below refuses to re-disable it.
                enableChanges[id] = true;
                choices.LoadOrderResolvedByDisable.Remove(id);
                restoredMods.Add(id);
            }
            else if (modById.TryGetValue(id, out var d) && !ConflictsWithUserChoice(d))
            {
                // Retroactive repair for anyone already hit by the old rule: this mod was disabled
                // without a user decision behind it. Give it back. Pre-flag configs are handled by
                // LoadOrEmpty's inference, so a skin blocking a real pick still fails the check here
                // and stays disabled — only the ones disabled for no reason come back.
                enableChanges[id] = true;
                choices.LoadOrderResolvedByDisable.Remove(id);
                restoredMods.Add(id);
            }
        }

        // We only need to precede skins we suppress AND haven't already disabled (a disabled mod
        // never loads, so order is irrelevant for it).
        var loadOrderTargets = characterMods
            .Where(d => !keepDllModIds.Contains(d.ModId) && !choices.LoadOrderResolvedByDisable.Contains(d.ModId))
            .Where(ConflictsWithUserChoice)
            .Select(d => d.ModId)
            .ToList();

        // v0.23.0 — block skins that load BEFORE us by DISABLING them, never by reordering the
        // mod_list.
        //
        // Why not reorder: moving SkinManager ahead in settings.save's mod_list shifts the load
        // order of every mod between us and our earliest target. That changes the order in which
        // content/framework mods (RitsuLib & its custom-character mods) register their cards / relics
        // / epochs, which reshuffles the numeric ids in ModelIdSerializationCache. A progress.save
        // written under the old order then mis-maps under the new one and the player's data appears
        // "not loaded". The reorder also never reliably stuck (the game re-sorts the list), so it
        // re-armed the restart modal every boot.
        //
        // Disabling is both order-preserving (other mods keep their positions; the disabled one is
        // just skipped) and content-safe: a managed CharacterSkin is pure visuals — it defines no
        // ModelDb entities — so removing it leaves the content-id table identical. A skin that loads
        // AFTER us is still caught by the TryLoadMod intercept (no action needed); only the rare skin
        // AHEAD of us (which we couldn't intercept this boot) is disabled so it can't apply next
        // boot. The auto-heal above re-enables it the moment the user picks it as the active skin.
        // Resolution is deterministic — one restart — with no mod_list reordering.
        var targetsAhead = LoadOrderEnforcer.TargetsAheadOfSelf(settings, ModId, loadOrderTargets);

        // Hard guard: never auto-disable a content/framework mod. Targets are already detected skins,
        // but if one defines game-entity subclasses (a content mod) or is BaseLib / a sister mod, we
        // leave it LOADED-but-unblocked rather than risk corrupting its save data or breaking a
        // dependency chain. (Disabling RitsuLib via this path is exactly what we must never do.)
        var folderById = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var d in characterMods) folderById[d.ModId] = d.ModFolder;

        var disabledForConflict = new List<string>();
        var skippedContentTargets = new List<string>();
        var skippedDependedTargets = new List<string>();
        foreach (var id in targetsAhead)
        {
            if (IsContentOrFrameworkMod(id, folderById.TryGetValue(id, out var f) ? f : null))
            {
                skippedContentTargets.Add(id);
                continue;
            }

            // Second hard guard, the mirror of the one in Run()'s dll-block loop: is_enabled=false
            // strips the mod before any mod loads, which reads to the loader exactly like the mod
            // being absent — and strands every dependent on the mod-error screen.
            var dependents = dependencyIndex.DependentsOf(id);
            if (dependents.Count > 0)
            {
                skippedDependedTargets.Add($"{id} ← [{string.Join(", ", dependents)}]");
                continue;
            }

            enableChanges[id] = false;
            choices.LoadOrderResolvedByDisable.Add(id);
            disabledForConflict.Add(id);
        }

        var settingsChanged = false;
        if (enableChanges.Count > 0)
        {
            settingsChanged = Sts2SettingsWriter.ApplyModEnabledState(settings, enableChanges);
            Sts2SettingsWriter.MutateInMemoryModList(enableChanges);
        }

        // Reorder is removed; clear any legacy flag so an older config doesn't linger as a "war"
        // signal (the field is otherwise unused now).
        choices.LoadOrderReorderedLastBoot = false;
        choices.Save(choicesPath);
        if (settingsChanged) Sts2SettingsWriter.Save(settings);

        if (skippedContentTargets.Count > 0)
        {
            Logger.Warn($"load-order: {skippedContentTargets.Count} early-loading target(s) define content / are framework mods — left loaded (not disabled) to protect their data: [{string.Join(",", skippedContentTargets)}].");
        }

        if (skippedDependedTargets.Count > 0)
        {
            Logger.Warn($"load-order: {skippedDependedTargets.Count} early-loading target(s) are declared as a dependency by another installed mod — left enabled (not disabled) so the dependent still loads: [{string.Join("; ", skippedDependedTargets)}].");
        }

        // Restart prompts (auto-restart with a "restart later" option):
        if (disabledForConflict.Count > 0)
        {
            Logger.Warn($"load-order: blocked {disabledForConflict.Count} skin(s) that load before SkinManager by disabling them (no mod_list reorder — keeps content-mod save ids stable): [{string.Join(",", disabledForConflict)}]. *** RESTART STS2 ONCE *** to apply.");
            RestartCountdownModal.ShowOrReset(managerDataDir, 10, "load_order_conflict_title", "load_order_conflict_body");
        }
        else if (restoredMods.Count > 0)
        {
            // One-time repair: skins an earlier version disabled without a user decision behind it.
            // Its own modal, because the generic one says "to change the skin…" and the user did not
            // change anything — their mods are simply being handed back.
            Logger.Warn($"load-order: restored {restoredMods.Count} skin mod(s) disabled by an earlier version with no user choice behind it: [{string.Join(",", restoredMods)}]. *** RESTART STS2 ONCE *** to apply.");
            RestartCountdownModal.ShowOrReset(managerDataDir, 10, "load_order_restored_title", "load_order_restored_body");
        }
        else if (settingsChanged)
        {
            // Only re-enables happened (user re-picked a previously-disabled skin).
            Logger.Warn("load-order: re-enabled previously-disabled skin(s) for the active pick. *** RESTART STS2 ONCE *** to apply.");
            RestartCountdownModal.ShowOrReset(managerDataDir, 10, "modal_title", "modal_body");
        }
    }

    // True if a mod must never be auto-disabled by the load-order skin block: a framework / sister
    // mod (BaseLib, Sts2*) or any mod whose DLL defines game-entity subclasses (a content mod, not a
    // pure skin). Disabling such a mod could corrupt its save data or strand a dependent — so when a
    // target ahead of us trips this, we leave it loaded-but-unblocked instead.
    private static bool IsContentOrFrameworkMod(string modId, string? modFolder)
    {
        if (Discovery.UnifiedModBuilder.IsKnownNonSkin(modId)) return true; // BaseLib, Sts2*
        if (string.IsNullOrEmpty(modFolder)) return false;
        try
        {
            // Every assembly in the folder, not just `{modId}.dll` — that file is a loader stub in
            // multi-version packages and defines nothing (see Discovery/ModAssemblySet.cs).
            if (Discovery.EntityDefinitionDetector.InspectMod(modId, Discovery.ModAssemblySet.ForFolder(modFolder)) != null)
                return true;
        }
        catch { }
        return false;
    }

    private static ChoicesFileWatcher? _watcher;
}
