# Changelog

All notable changes to Sts2SkinManager are documented here.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [0.28.0] - 2026-11-30

### Changed — the skin menu now looks like part of the game
- The character-select panel is restyled with the game's own art, read from `SlayTheSpire2.pck` at runtime (nothing is redistributed): the stone popup slab behind the header and tab panel, the confirm/cancel ribbons for **Save** and **Discard** (tinted with the same hue shift the game applies to its popups), the game's checkboxes and arrow, and the Kreon fonts the game uses for its own UI — so CJK text still renders through the game's localized font.
- Gold headers, dark slate rows with a soft strip behind each entry, gold-framed hover previews, and a dropdown whose selected skin is marked with a gold diamond.
- If any game asset cannot be loaded (a future game update moves it), the panel quietly falls back to the previous plain look instead of failing.

### Fixed
- Card-art and skin hover previews were drawn on top of the expanded panel once the wider game font was in use. They now open beside the panel, in a framed card.
- The restart prompt shown after **Save** could appear behind the expanded panel. It is now always on top.

### Verification
- Game v0.114.0, real boot, Regent selected, English: collapsed and expanded states, every tab (Applied / Cards / Mixed / Other / Custom), the open dropdown, card and skin hover previews, and the restart prompt were captured and checked by eye. The README screenshot and the Workshop thumbnail come from this run.

## [0.27.7] - 2026-11-16

### Fixed — every patch was applied twice
- The pinned `external/Sts2.ModKit` submodule sits inside the project directory, so the SDK's default `**/*.cs` glob compiled its sources into this DLL too — including the kit's template mod, whose `[ModInitializer] ModName.MainFile` made the game run a second `ModBootstrap.Run("ModName", <this assembly>)` and patch every class again under another Harmony id (boot log: `Calling initializer method of type ModName.MainFile for Sts2SkinManager`). The csproj now excludes `external/**`; the kit's code still comes from its ProjectReference. DLL 357 KB → 324 KB.
- Verified on v0.113.1: the `ModName.MainFile` initializer is gone from the boot log, `Harmony patches applied: 5 classes ok, 0 failed`.

## [0.27.6] - 2026-11-16

### Fixed — the whole mod did nothing on the public-beta branch (v0.113)
- Reported on the Workshop page (Chinese, several users): *"stopped working in the beta"*, *"can't detect the Fool's skins"*.
- v0.113 changed `NCharacterSelectScreen.SelectCharacter(NCharacterSelectButton, CharacterModel)` to `SelectCharacter(NCharacterSelectButton)`. Our postfix asked Harmony for the `characterModel` argument by name, so `PatchAll` threw while patching it — and because `PatchAll` aborts on the first failure, `Initialize` never reached `Run()`. Boot log: `init failed: HarmonyLib.HarmonyException: Patching exception in method … SelectCharacter(NCharacterSelectButton charSelectButton)`. No scan, no dropdown, no pck management.
- The postfix now takes the button and reads `charSelectButton.Character` — the exact value every build passes as the model — so it binds on both branches.
- Patches are now applied class by class: a single drifted target on a future game update disables only that feature and logs `patch class X failed`, instead of silently taking the whole mod down.
- The beta's new character **Fool** is recognised by the DLL-skin detector (`Characters.Fool`) and the manifest hinter (`fool` / `愚者` / `フール`). Pck-based skins were already picked up from the base game's roster, which is read from the game's own files.

### Verification
- Beta v0.113.1, real boot: shipped 0.27.5 → `init failed` (above). 0.27.6 → `Harmony patches applied: 5 classes ok, 0 failed`, `base character roster (6): [defect, fool, ironclad, necrobinder, regent, silent]`.
- Every game member the DLL references resolves against both the v0.113.1 and the v0.107.1 `sts2.dll` (MemberRef comparison, 33 refs, 0 missing).

## [0.27.5] - 2026-09-27

### Fixed — suppressing a skin another mod builds on left the game on the mod-error screen
- Reported on the Workshop page (Chinese): *"strangely, loading this mod on its own makes the game error out and I can't get in, but loading it together with another skin-switcher mod lets me in"*. Nothing about Skin Manager's own start-up is conditional on other mods — what changes with the other mod installed is **which skins end up suppressed**.
- Skin Manager suppresses a skin that is not the active pick in two ways, and STS2's loader reads **both** as "this mod did not load": the `TryLoadMod` intercept (`mod.state = Disabled`, the DLL never loads) and the load-order resolver (`is_enabled=false` in `settings.save`, stripped before any mod loads). `ModManager` then validates every mod's declared dependencies against `dependency.state == Loaded` and, on a miss, adds `MOD_ERROR.MISSING_DEPENDENCY`, sets the **dependent** to `Failed` and shows the mod-error screen. So suppressing one cosmetic skin could take down an unrelated mod that builds on it — and the player just sees a game that will not start.
- The existing guard only asked whether the *target itself* was a content or framework mod (`IsContentOrFrameworkMod`, added in 0.27.3 after ARAM: Mayhem). Nobody asked **who depends on the target**. A skin is a perfectly legitimate dependency: the author's own install has `STS2-OrchisNecrobinderSkinFix`, which declares the necrobinder skin `OrchisNecrobinderSkinMod` — a mod the boot log shows being `[dll-block]`ed whenever another necrobinder skin is picked.
- New `Discovery/ModDependencyIndex.cs` reads every installed manifest (local `mods/` **and** Workshop) and builds the reverse map "who declares X as a dependency". Both suppression paths now consult it: a skin with dependents keeps its DLL loaded and is never disabled in `settings.save`. Only the DLL — its pck stays managed, so the dropdown still switches bodies. What is given up is suppressing that one skin's Harmony patches: a cosmetic leak, against a game that would not boot.
- **Installs already broken repair themselves.** The load-order auto-heal now re-enables any skin we had disabled that another installed mod depends on, even when it still contradicts the user's pick — an unbootable game outranks a skin applying where it should not. One restart, and the usual "your mods were handed back" modal.
- Manifests are read as `JsonDocument`, not `JsonNode`, and every property access sits inside the same try: one installed mod (`CustomCardTextureLoaderSG`) declares `dependencies` twice, which `JsonNode` accepts at parse time and then throws on at the first indexer access — an exception that would have escaped into `Run`'s catch-all and taken the entire mod down to "init failed". Both copies of a duplicated key are read, since for a guard a missed edge is a broken boot while a spare edge merely leaves one skin loaded.

### Verification
- The index run against the dev machine's real install (local `mods/` + Workshop, 109 manifests): **19 dependency edges in 43 ms**, including the case this fixes — `OrchisNecrobinderSkinMod ← STS2-OrchisNecrobinderSkinFix` — plus the framework edges (`BaseLib`, `STS2-RitsuLib`, `FGOCore`, `ModConfig`, `Sts2ModTranslator`). Lookups are case-insensitive; unknown and empty ids return empty.
- The duplicate-key manifest is the regression case for the parser change: with `JsonNode` the scan threw `ArgumentException: An item with the same key has already been added. Key: dependencies`; with `JsonDocument` it yields its edge (`ModConfig ← CustomCardTextureLoaderSG`).
- Boot log on the real game: `OrchisNecrobinderSkinMod` moves from `[dll-block]` to `[dll-keep] … declared as a dependency by [STS2-OrchisNecrobinderSkinFix]`, and every other blocked skin is unchanged.

## [0.27.4] - 2026-08-28

### Fixed — a full Silent skin was filed as a card pack, and it held the body hostage
- Reported on the Workshop page (Chinese): **劣人TV之角色MOD** (`LieRenTVmod`, Workshop 3787753911) was not recognised as a skin or a mixed mod but as a card-art mod. It could not be switched from the character dropdown, the only way to turn it off was the Card Skins tab, and — the part that actually hurt — **while it stayed on, Silent could not be switched to any other skin**.
- The mod is a complete Silent reskin: body, char select, rest site, merchant, top-panel icon, multiplayer hands, plus ~130 card portraits. It scored **zero** on the one signal that assigns a character, `animations/characters/{char}/`, because it never writes there. It parks its spine in its own namespace (`res://LieRenTVmod/spine/silent/silent.skel`) and instead replaces the *shared* scene that aims at it, `res://scenes/creature_visuals/silent.tscn`. With no character id, the mod fell through to the card branch — which its 298 card-portrait hits matched — and mounted as `SkinModKind.Cards`.
- All three complaints follow from that one classification. Cards-kind mods are absent from the character dropdown and from the mixed tab, so the Card Skins tab was the only surface left. And Cards-kind pcks are never handed to `ManagedPckRegistry`, so choosing a different Silent skin did not unmount this one: its shared `creature_visuals` override outlived the switch and kept pointing the body at its own private spine. The other skin mounted and had nothing to say about the body.
- **A mod can own a body by owning the scene, not the spine.** `AssetDomainCatalog` now also reads character ids from the shared scenes that carry a body — `scenes/creature_visuals/{char}.tscn`, `scenes/rest_site/characters/{char}_rest_site`, `scenes/merchant/characters/{char}_merchant` — and `SkinModScanner` falls back to them when the spine regex finds nothing. `LieRenTVmod` is now `Character → [silent]` with `IsMixed`, which puts it in the Silent dropdown, in the mixed tab, under Skin Manager's mount control, and in reach of the "Vanilla cards / Mod cards" toggle.
- **Char-select assets are deliberately excluded from this signal.** `char_select_bg_{char}` is a card pack's normal companion restyle (the TheDefectCardArtMod pattern); reading it as body ownership would reclassify every such pack as a character skin.
- **Two guards keep the fallback from eating custom characters.** `scenes/creature_visuals/` also holds ~120 *monster* scenes, so only ids in the base player roster may promote a mod. And the existing custom-character checks run first: `ShinGetterMod` replaces `ironclad_merchant.tscn` while adding its own character, and promoting it to "Ironclad skin" would DLL-block that character whenever another Ironclad skin was active — the MzmChar failure mode.
- **The body-priority row no longer reports itself inert.** `SpineOverrideMode` counted a body as present only when spine leaves were found, so a mod like this one reported `None` — telling the user the priority slider does nothing, when for a shared-path override it is the only thing deciding the body. Presence now covers the scene override too, and the boot log gained a `body_scene:{n}` field.

### Verification
- Replayed the real classification path (`AssetDomainCatalog.ScanPaths` + the scanner's decision) over every pck installed on the dev machine, local `mods/` and Workshop: **31 pcks, exactly one verdict moves** — `LieRenTVmod`, `Cards → Character [silent] +mixed`, label `body_scene:6 char_select:12 card_portraits:298 card_mode:Mixed body_mode:SharedPath`.
- Nothing else shifts. The seven real skin mods keep their character verdicts (`ATA_IronClad`, `ATA_Silent`, `AncientWaifus`, `Mesugaki`, `regentSkin`, `ironcladSkin`, `Booba-Necrobinder-Mod`, `MuseDashSkin`, `raye`), and the two custom-character mods that touch shared body scenes — `ShinGetterMod` and `Ryoshu` — stay skipped.

## [0.27.3] - 2026-08-10

### Fixed — a 19 MB gameplay mod was filed as a Regent skin, and its expansion took the game down with it
- Reported on the Workshop page: **ARAM: Mayhem** (`HextechRunes`, Workshop 3747501308) showed up as `hextechrune` in the Regent dropdown, so picking any other Regent skin DLL-blocked it. Its expansion pack (`HextechRunesSponsorPack`) hard-references the base mod's assembly, so with the base blocked the game did not just lose a mod — it failed to launch, and the only way in was to disable the expansion.
- Two independent faults had to line up, and both are fixed here.
- **The mod was judged on a loader stub.** Multi-version packaging puts a thin loader at the mod's root `{modId}.dll` and the real implementation under `lib/<gameVersion>/{modId}.dll`; for this mod that is 25 KB of stub against 2.1 MB × 2 of payload. Every guard — Signal A (`EntityDefinitionDetector`, "defines content entities"), Signal B (`CosmeticUtilityDetector`) — resolved the mod to that one conventional path and read the stub, which defines nothing and references nothing. `CharacterIdSuggester` meanwhile walks the folder recursively and read the payload. The guards were looking at a different file than the heuristic they were supposed to overrule. All of them now inspect every assembly in the mod folder (`Discovery/ModAssemblySet.cs`), so a mod that defines 300+ relics is recognised as the content mod it is.
- **A sound cue counted as an asset override.** The byte-frequency suggester scored `characters/{id}/` anywhere in the bytes at +5 as "literal asset override path = certain hit". `event:/sfx/characters/regent/regent_sovereign_blade` is an FMOD event path — any mod that plays a base-game character sound carries one — and that single literal is the whole margin: regent 28 against 12 for every other character, clearing both the score floor and the 2× dominance ratio. `sfx/characters/{id}/` occurrences are now subtracted before the path bonus applies. The same misread had been hand-patched around twice before (the Watcher port, `SoundReplacer` filed as a defect skin); it is fixed at the source now.
- **Already-affected installs repair themselves.** `EntityBasedRescue` runs over existing `_dll_skin_assignments` at boot, and with Signal A now reading the real assemblies it demotes the stale `HextechRunes → regent` entry to `_dll_skin_skipped` on the next launch. Nobody has to hand-edit `skin_choices.json`; re-enable the expansion pack after one restart.

### Verification
- Reproduced against the installed Workshop copy of ARAM: Mayhem, and against a synthetic mod built to the same layout: pre-fix verdict `regent` (28 vs 12), post-fix ambiguous; Signal A `null` on the root stub, 1 entity across all assemblies.
- Regression sweep over every mod installed on the dev machine (local `mods/` + Workshop): all seven real character-skin mods keep their exact pre-fix character verdict. The only rows that move are content and loader-bundle mods — ARAM: Mayhem (regent → none, Signal A now fires), RitsuLib and Sts2DebtLoan (Signal A now fires, both already excluded as framework/sister mods), ShinGetterMod (Signal A already fired, so its verdict change is inert).

## [0.27.2] - 2026-08-03

### Fixed — a fresh install disabled every skin mod the user already had
- Reported on the Workshop page: on the first run, a modal announced that skin mods were loading ahead of Skin Manager, and then those skin mods were switched off in the mod list. The modal was ours (`load_order_conflict_body`) and so was the damage — this is the load-order conflict resolver firing on an install where there was no conflict to resolve.
- Two things had to line up. `SyncAvailableVariants` seeds every detected character with a placeholder `active: "default"`, and the disable rule read "not the active pick" as grounds for suppression — so a config nobody had touched yet parsed identically to "the user wants vanilla on every character". Meanwhile the game appends newly-installed mods to the **end** of `mod_list` (`SortModList` scores anything unlisted at `999999999`), so Skin Manager starts out *behind* everything already installed. Every skin mod was a target, and every target was ahead of us: the whole collection went off in one boot.
- The gate is now a user decision, not the absence of one. `CharacterSkinChoice.user_chosen` is set only where the dropdown writes a selection — including an explicit "default", since picking vanilla is a decision worth defending — and an early-loading skin is disabled only when it contradicts a character that has one. Characters nobody has picked for are left alone, and their skins keep doing exactly what they did before Skin Manager was installed.
- **Already-affected installs repair themselves.** Any mod in `_load_order_resolved_by_disable` that no longer has a user decision behind it is re-enabled on the next boot, with its own modal (`load_order_restored_*`, 16 languages) rather than the generic "to change the skin…" one — the user changed nothing, they are just getting their mods back.

### Migration — a non-default pick is proof of a decision
- Existing configs carry no `user_chosen` flag, so treating them all as undecided would have handed back conflicts that were correctly resolved. `LoadOrEmpty` instead infers the flag: `active` can only be non-default if it came from the dropdown (`SyncAvailableVariants` writes nothing but `"default"`), so a non-default pick sets it. `active: "default"` stays ambiguous and is left undecided — the direction that errs toward not disabling anything.
- Kept as a standing invariant rather than a one-shot migration, so it also holds for hand-edited files and shipped modpack presets.
- `SyncAvailableVariants` clears the flag when the picked skin is uninstalled: falling back to vanilla is our decision, not the user's, and would otherwise read as an explicit "I want vanilla here" on the next boot.

### Verification
- **The gate**, simulated against a live install (18 skin mods, 6 characters, 4 with real picks). Fresh-install scenario: the old rule marks all **18** mods for disabling, the new rule marks **0** — the reported bug, gone. With the real config: candidates narrow 9 → 7, the two dropped being `Hcxmmx_Touhou_Sakuya_Skin` and `Ryoshu`, whose characters (`silent`, `ryoshu`) sit at an untouched `"default"` — correct. The three mods already disabled on that install (`ClymandSaru_jasmine_q`, `ClymandSaru_zhubao_q`, `regentSkin`) all still contradict explicit picks and correctly **stay** disabled, so the migration causes no churn and no re-conflict.
- **The migration**, exercised directly against the compiled `SkinChoicesConfig` (10/10 assertions): a legacy non-default pick infers the flag while a placeholder `"default"` does not; a freshly seeded character is undecided; an explicit `"default"` pick survives save → load as *decided*; `false` is omitted from the JSON so the file shape is unchanged for anyone downgrading; and uninstalling the picked skin reverts the character to undecided.
- Debug + Release build clean. **Not confirmed in a live game boot** — the gate and the repair path are covered by the simulation and the config tests above, but nothing here has been observed end-to-end in a running game, and reproducing the repair needs an install that was actually hit.

## [0.27.1] - 2026-07-22

### Added — drag the whole menu anywhere on the screen (⋮⋮ grip)
- The overlay could only sit in one of two corners, and the anchor dropdown only swaps between them — which is no help when *another* mod parks its own menu bar in both. The collapsed header now starts with a **⋮⋮ grip**: drag it to move the entire overlay (dropdown row + hover preview + tab panel) as one unit; **double-click resets** it to the anchored corner. Tooltip localized in all 16 languages (`overlay_drag_tooltip`).
- The drag is a **screen-space delta on top of the anchor**, not a new positioning mode: every group is still anchored to its corner (`Left`/`Right` from the settings dropdown) and the same `(dx, dy)` is added to both horizontal offsets, which translates a right-anchored control — whose base offsets are negative — by exactly the same pixels as a left-anchored one. So one offset serves both anchors and the existing layout code is untouched apart from the `+ _dragOffset` term.
- Drag continues after the cursor slides off the grip. `_GuiInput` only fires while the pointer is inside the control, so it just starts/stops the drag; the motion itself is carried in `_Input`, which runs ahead of GUI routing. Without that split a fast drag "slips off" the handle and the menu stops following the mouse.
- **Persisted to its own file** (`overlay_layout.json`, next to `skin_choices.json`) rather than into `skin_choices.json`. That file is watched by `ChoicesFileWatcher` and any write to it pops the restart/countdown modal — moving a menu must not look like a skin change. Saved on drag end only, not per motion frame.
- The offset is clamped so the menu can never be lost off-screen: at least a 180 px horizontal sliver of the header stays visible, and vertically whichever element is lowest is kept on-screen. The clamp is re-applied once on attach, because a position saved at one resolution can land off-screen at another.

### Added — the panel opens upward when the menu is dragged into the bottom half
- Dragging the header below the screen's vertical midpoint would have made the expanded body grow straight off the bottom edge. Past that midpoint the accordion **flips**: the body is moved to be the first child and the group switches to bottom-anchored with `GrowVertical.Begin`, so it grows *up* from the header — and the dropdown row mirrors to just below the header. The header itself never moves, so the flip is invisible while collapsed.
- Child reordering (`MoveChild`) is the flip's only structural side effect and lives in one place (`ApplyAccordionOrder`), called both on the flip transition and once after the header row and body are built — the early call from `PositionAccordion` short-circuits while those children don't exist yet.

### Changed — settings registration moved to the shared ModKit bridge
- `ModConfigBridge` was ~110 lines of hand-rolled reflection against `ModConfig.ModConfigApi`. It now delegates to `Sts2.ModKit.Config.ModConfigBridge`, which registers through **either RitsuLib or ModConfig** (RitsuLib preferred) and no-ops with defaults when neither is installed — so the mod still has zero hard dependency, and users with only RitsuLib now get the overlay-position dropdown too. The local class name is kept so `MainFile`'s call site is unchanged.
- The build moved to `Sts2.ModKit.props` (shared references / publicizer / mods-folder copy), and an `AssemblyResolverBootstrap` module initializer registers the `AssemblyLoadContext.Resolving` hook the ModKit consumers need. **Build note:** the project now imports `..\Sts2.ModKit\build\Sts2.ModKit.props`, so building from a standalone clone of this repository requires the sibling `Sts2.ModKit` directory.

### Verification
- Release build clean and shipped to the Steam Workshop as 0.27.1 (item 3747513223). Both the drag/flip geometry and the clamp are analytic — computed from the anchors' base offsets and the viewport size rather than measured from the tree — so they hold at any resolution without a layout pass; in-game confirmation of the flip at low resolutions is still worth a look.

## [0.27.0] - 2026-07-16

### Fixed — the ⚠ marker never reached the mods that need it
- v0.26.0 marked card packs whose priority order is inert, but only in the **Cards** panel — and in practice every mod-private pack lives somewhere else. On a real install: `ATA_IronClad` and `ATA_Silent` are mixed mods (they ship a spine, so they route to the **Mixed** panel), and `FGOCore` / `ArtoriaCaster` are custom-character mods that are deliberately skipped from every panel. The Cards panel held only `RegentCardsAnimeRework` and `AliceDefectCard`, both shared-path — correctly unmarked. The result: the marker was unreachable on that install. The Mixed panel now carries the same marker.
- The data existed but never reached the badge: the boot log's `card_mode:` comes straight from the path scan, while the badge reads `DetectedSkinMod.CardOverrideMode`, which v0.26.0 only populated on the Cards branch. The Character branches (which feed the Mixed panel) left it at the default.

### Added — the Mixed panel's order is judged on the body too, not just the cards
- A mixed row's order is a single pck-mount lever governing every domain the mod ships, so the row is labelled from **body and cards combined**: both mod-private → ⚠ (the order does nothing at all), one of each → ◐ (it moves part of the mod), both shared → unmarked.
- Measuring the body mattered, and overturned the obvious guess. The intuition was "the order still moves the body, just not the cards" — false for ATA: it namespaces its spine (`res://ATA_IronClad/animations/characters/…`) **and** its `creature_visuals` scene, so a DLL decides its body as well and the order governs neither. Verified across installed pcks: `animations` root (base-owned) for `AncientWaifus` / `raye` / `Ryoshu`, own-id root for `ATA_IronClad` / `ATA_Silent`. The path-root check also flags `NecrobinderOstyVaalmonicaMod` as a mod-private body.
- Path judging is now one pass over `res://{root}/{rest}` shared by both domains. Re-validated against the v0.26.0 card ground truth: **0 regressions** across all 9 packs.

### Fixed — long tooltips ran off the screen as one line
- Godot's stock tooltip is a `PopupPanel` + `Label` with autowrap **off**, so every explanation rendered as a single line — `blocked_mod_toggle_tooltip` is 242 characters. Autowrap is a property, not a theme item, so a `Theme` cannot fix it; `_MakeCustomTooltip` is the only hook, and it must be overridden on the concrete control. Added wrapping variants for the three control types carrying long tooltips (Label, Button, CheckBox) and applied them to all five: blocked-mod, custom-character and All Mods checkboxes, the 🧍/🃏 mixed toggles, and the new ⚠/◐ badges.
- The wrap width is a `CustomMinimumSize`, not decoration: an autowrapping Label reports its full single-line width as its minimum unless constrained, and the tooltip popup sizes to that minimum — so autowrap alone would still have rendered one line.

### Fixed — the hover preview rendered behind the panel
- The dropdown row, the preview and the tab panel are all children of the character-select screen and all sat at `ZIndex = 1000`. Godot breaks a Z tie by tree order, and the panel is attached last, so it drew over the preview image. The preview now sits at 3100 — above the panel, and above the drag indicator, whose `ZIndex = 2000` inside a row resolves to an effective 3000 through relative-Z inheritance.

### Verification
- ⚠ badge in the Mixed panel, wrapped tooltips and the preview z-order confirmed in-game by the user. Release build clean.
- Unchanged from v0.26.0: this marks the inert case, it does not make ordering work for mod-private mods. Still awaiting the reporter's log (`card_mode:` / `body_mode:` per mod) to decide whether driving RitsuLib's registry directly is worth it.

## [0.26.0] - 2026-07-16

### Added — Cards panel now says which rows the priority order can actually control
- A user reported that reordering card packs did nothing: four packs installed, some overlapping on the same card art, and "sometimes adjusting the priority in any order doesn't seem to affect anything". They were right, and it was not a bug in the ordering code — **priority is structurally inert for a whole class of card pack**, and the panel gave no hint of it.
- Card packs get their art in front of the player in one of two ways, and only one of them can be arbitrated by load order:
  - **Shared path** — the pack writes to a path other packs also write to (`res://images/packed/card_portraits/…` owned by the base game, or the shared `res://generated/assets/card_art/…` tooling convention). Two packs reskinning the same card land on the *same* resource path, so they genuinely collide and Godot's last-mount-wins picks the winner. mod_list order — exactly what this panel controls — decides. **Priority works.**
  - **Mod-private** — the pack keeps its art under its own namespace (`res://ATA_IronClad/images/card_portraits/…`) and injects it with a Harmony DLL. Nothing collides: every pack's art sits at its own distinct path, and the DLL decides what `CardModel.PortraitPath` returns. Mount order cannot reach that decision, so **priority is inert** — the arrows move the row and change nothing.
- Mod-private rows are now marked **⚠** with a greyed-out priority number and a tooltip explaining that ordering does not apply and to use the checkbox instead; packs that are half-and-half are marked **◐**. Localized in all 16 languages. The boot log gains a `card_mode:` field per pack so a "priority does nothing" report can be triaged from the log alone.
- Detection is by the **root segment of the card-art path** compared against the pack's own mod id: a pack that files its art under its own id cannot collide with anything, by construction. This reads where the mod puts its files rather than which framework it links, so it needs no per-framework knowledge.

### Fixed — a freshly installed card pack silently outranked every other pack
- `CardPackApplier` only rewrote mod_list entries the game had already written, skipping any pack absent from the list. But the game rebuilds mod_list at the *end* of `ModManager.Initialize`, one boot behind — and `SortModList` scores anything missing from mod_list at `999999999`, sorting it past every listed mod, so it mounts **last and wins every conflict**. Meanwhile `SyncCardPacks` appends newly detected packs at the *bottom* of the panel labelled lowest priority. The UI and reality were inverted until the next restart. Such packs are now materialized into mod_list at their correct position instead of being skipped.
- The synthesized entry carries the mod's real `source` (read from `ModManager.Mods`, falling back to the pck's location). This is load-bearing, not cosmetic: `ModSettings.IsModDisabled` matches on `(Id, Source, IsEnabled)`, so an entry with the wrong source would make the row's checkbox silently do nothing.

### Fixed — content mods with an embedded DLL were mis-listed as card packs
- The base-card-namespace pattern matched `MegaCrit.Sts2.Core.Models.Cards.` anywhere in a pck, but that string also appears in the **IL metadata** of any pck embedding a DLL that references base card types — nothing to do with card visuals. SlayTheUniverse (a content mod) carried 681 such strings (`…Cards.Mocks`, `…Cards.Abrasive+<OnPlay>d__7`) and was surfaced in the Cards panel, where reordering or disabling it could only confuse. The pattern now requires the `_card_art` / `_portrait` suffix that a real asset path has, dropping it to 0 hits while keeping the genuine packs (AliceDefectCard 736, RegentCardsAnimeRework 300).

### Verification
- Classification checked against every installed pack, using the shipped regexes: shared-path for `AliceDefectCard`, `RegentCardsAnimeRework` (root `generated`) and `AncientWaifus`, `Ryoshu`, `raye` (root `images`); mod-private for `FGOCore`, `ArtoriaCaster`, `ATA_IronClad`, `ATA_Silent` (root = own mod id). 9/9 as designed; SlayTheUniverse correctly drops out.
- The resolution rules were read from the decompiled sources rather than inferred: RitsuLib merges competing packs by a registration-order `WriteOrder` counter (per-character scope beats global regardless of order; re-registering re-issues a higher `WriteOrder`), and the game's `SortModList` applies the `999999999` rule above. Confirmed against live files that SkinManager's `settings.save` write is **not** clobbered by the game: `skin_choices` slot 1 (`AliceDefectCard`) correctly lands last in `mod_list` (index 48) and wins.
- Debug + Release build clean. **This release makes the inert case visible; it does not make ordering work for mod-private packs** — that is not fixable from mount order. A follow-up may drive RitsuLib's registry directly for the RitsuLib-family packs; packs that patch `PortraitPath` with their own Harmony patch have no general fix and remain checkbox-only.

## [0.25.0] - 2026-07-08

### Added — "Vanilla cards / Mod cards" toggle for mixed mods (choose the body and the card art independently)
- Mixed mods bundle a character reskin **and** custom card art in one pck. You could already keep the cards and revert the body (the 🧍 "Selected look / Mod look" toggle, v0.15.0). This adds the **card mirror**: a per-row **🃏 "Vanilla cards / Mod cards"** toggle in the Mixed panel. The two toggles are independent, so a mixed mod can be shown as any combination of {mod / vanilla} body × {mod / vanilla} cards.
- The toggle only appears for mixed mods that actually bundle card art (`VanillaCardsOverlayBuilder.HasRevertibleCards`); mods with none never show it.
- Persisted as `_vanilla_cards_mods` in `skin_choices.json`; surfaced in the Applied summary as a `(🃏 …)` tag. Labels + tooltips localized in all 14 languages.

### How it works — a Harmony prefix on `CardModel.PortraitPath`, not a pck overlay
- Card art in STS2 is resolved through a code path (`CardModel.PortraitPath`, a `virtual` getter that frameworks like RitsuLib/ATA already Harmony-patch), **above** the resource filesystem. So a mounted base-game overlay pck can never win — mounting is invisible to the resolver. Both directions of this toggle are therefore driven by our own higher-priority (`Priority.First`) prefix on that getter (`CardVanillaPortraitPatch`), which recomputes the path and short-circuits, beating any framework prefix and the original getter.
- **Vanilla cards** (revert to stock): for a flagged character's pool, force the stock atlas path `res://images/atlases/card_atlas.sprites/{pool}/{entry}.tres`. This reverts both direct-override skins **and** framework-injected (RitsuLib/ATA) card art, which a pck overlay could not touch.
- **Mod cards** (surface the mod's art): a direct-override mixed skin (e.g. `raye`) ships its card art as a card-atlas `.tres.remap`, which **Godot ignores for a late-mounted pack** — so the card stays vanilla even though the mod is selected. But it also ships the packed portrait png as a direct `.ctex` byte-override at the base path (the same mechanism that makes its **body** work). For each mounted, non-reverted mixed mod we collect those cards (`CollectPackedPortraitCardKeys`) and redirect their `PortraitPath` to `res://images/packed/card_portraits/{pool}/{entry}.png`, where the mod's ctex override wins — and which is also the exact path RitsuLib uses for card injection.

### Verification
- `raye` selected: log confirms `mod-cards (Harmony): surfacing … [ironclad/break]` and `vanilla-cards (Harmony): forcing stock card art [ironclad]` for the two directions. `raye` ships exactly one custom card (`break`; ctex 599 KB vs base 241 KB). Debug + Release build clean. **In-game visual confirmation of the mod-cards direction pending** (needs `break` in the deck).

## [0.24.0] - 2026-07-02

### Fixed — skins now load on macOS (Steam Workshop skins were invisible; character skins mis-classified)
- **Steam Workshop skins were never discovered on macOS.** SkinManager derived the workshop content root *relative to the executable* (`gameDir/../../workshop/content/<appId>`). That holds on Windows/Linux, where the executable sits directly in `steamapps/common/<game>/`, but on macOS the executable is buried in `SlayTheSpire2.app/Contents/MacOS/`, so climbing two levels lands **inside the .app bundle** — the workshop folder is never found and no workshop-subscribed skin appears in the manager. Fix: read each subscribed mod's install folder back from STS2's own `ModManager.Mods`, which the game resolves via the Steam API (`SteamUGC.GetItemInstallInfo`) as an **absolute path that is correct on every OS**, and climb to the shared `content/<appId>` root. The old relative derivation is kept only as a Windows/Linux fallback for when `ModManager` yields nothing (e.g. Steam not initialised).
- **Character skins were mis-classified on macOS because the base-character roster came up empty.** `ScanBaseCharacters` read `SlayTheSpire2.pck` from next to the executable; inside the macOS app bundle that resource lives in `Contents/Resources/` (STS2 itself probes the same `../Resources` path for `release_info.json`). With no base roster, every character skin failed the "skin for an existing character" test and was dropped. Fix: probe `Contents/Resources/SlayTheSpire2.pck` as well; first hit wins.
- **Auto-restart is now cross-platform.** The "apply → restart" helper only ever wrote a Windows `.bat`, so even a detected skin couldn't be applied on macOS/Linux. It now branches on OS: Windows keeps the batch script; macOS/Linux write a POSIX `sh` helper that waits for the game process to exit (by pid) and relaunches via Steam's URL handler (`open` on macOS, `xdg-open` on Linux).

### Why
- A macOS user reported that skin mods do not load. Root cause was OS-specific path handling, not the skins themselves: the game is packaged as a `.app` bundle on macOS, which invalidates every executable-relative path assumption made for Windows.

### Note
- All three changes are no-ops on Windows (same resolved path de-duplicated / first-candidate hit / OS-gated branch), so existing Windows behavior is unchanged. Compiles clean (Debug + Release). **Pending in-game verification on macOS** — developed and built on Windows; logic is grounded in the decompiled game's own macOS path handling but not yet confirmed on a real macOS install.

## [0.23.0] - 2026-07-01

### Changed — block early-loading skins by disabling them, never by reordering the mod list
- **SkinManager no longer reorders `settings.save`'s `mod_list`.** The load-order self-bootstrap previously moved SkinManager ahead of any managed skin that loaded before it. Moving our entry shifts the load order of every mod in between — including content/framework mods (RitsuLib and the custom characters built on it). That changes the order those mods register their cards/relics/epochs, which reshuffles the numeric ids in the game's `ModelIdSerializationCache`. A `progress.save` written under the old order then **mis-maps under the new order and the player's progress appears "not loaded."** The reorder also never reliably stuck (the game re-sorts the list on load), so it re-armed the restart modal on every boot.
- **New behavior: a skin that loads *before* SkinManager (so our `TryLoadMod` intercept can't catch it) is now blocked by disabling it (`is_enabled = false`) instead of reordering.** Disabling is **order-preserving** (every other mod keeps its position; the disabled mod is simply skipped) and **content-safe** (a managed character skin is pure visuals — it defines no `ModelDb` entities — so removing it leaves the content-id table identical). Skins that load *after* SkinManager are unaffected (still caught by the intercept). Resolution is deterministic: one restart, no reorder, no modal loop.
- **Hard guard — never auto-disable a content/framework mod.** Before disabling any early-loading target, SkinManager checks it isn't BaseLib, a `Sts2*` sister mod, or a mod whose DLL defines game-entity subclasses (a content mod). Such a target is left *loaded-but-unblocked* rather than risk corrupting its save data or breaking a dependency (e.g. RitsuLib must never be disabled by this path).
- The deprecated reorder helpers (`EnsureBeforeTargetsInModList` / in-memory reorder) and the `_load_order_reordered_last_boot` "war" flag are no longer used; the flag is force-cleared so legacy configs don't carry a stale signal.

### Why
- Reported in the wild: subscribing a RitsuLib-based custom character (WineFox) made SkinManager fire the load-order reorder, after which **save data stopped loading**. Root cause was the mod_list reorder destabilizing the shared progress save's content-id mapping — not the character mod itself. Custom characters never needed blocking (they add a new character, they don't override an existing one); only same-character *skins* need blocking, and that is preserved here via the disable path.

## [0.22.0] - 2026-07-01

### Fixed — library-based custom characters (RitsuLib, etc.) no longer mis-blocked as skins
- **A custom-character mod built on a general framework (e.g. RitsuLib) is now recognised as a new character, not auto-assigned as a base-character skin and DLL-blocked.** The trigger case: the *Hornet* mod (Hollow Knight: Silksong character, RitsuLib-based) never appeared in Character Select. SkinManager's byte-frequency suggester saw base-character byte references inside `HornetMod.dll` and wrote `_dll_skin_assignments: { "HornetMod": "silent" }`; because `silent`'s active pick was `default`, the `TryLoadMod` intercept blocked Hornet's DLL every boot, so the character was never registered.
- **Root cause:** the existing custom-character guard only knew BaseLib's conventions — a `BaseLib` manifest dependency, a `CustomCharacterModel` base class, or a root `characters.json`. RitsuLib characters carry none of these (they depend on `STS2-RitsuLib`, pack assets under mod-namespaced paths, and register via the RitsuLib content registry), so they slipped through every signal and fell to the unreliable byte-frequency suggester.
- **New framework-agnostic signal (`AssetDomainCatalog` → `CustomCharacterFrameworkDetector.IntroducesNonBaseCharacter`):** a mod that ships a character-select asset for an id **not in the base roster** (`hornet_char_select.png` → `hornet`) is adding a new playable character — skins reuse the base id, they never mint a new one. This reads the *character the mod ships* rather than the *library it links*, so it covers RitsuLib, BaseLib, and any future framework. Wired into the scanner's assignment auto-heal and custom-character routing, and into the pre-scan rescue so a stale bad assignment is demoted to `_dll_skin_skipped` on the next boot.
- **Manifest dependency parsing fix:** the BaseLib-dependency check now reads object-form dependencies (`{ "id": "BaseLib", "min_version": "…" }`), not just bare strings — previously an object-form dependency was stringified and never matched.

### Added — "Other Mods" fallback toggle to restore any DLL-blocked mod
- **Every mod SkinManager DLL-blocks now also appears in the Other Mods tab with a restore checkbox**, floated to the top of the list. If a mod is ever misclassified as a skin and blocked, you no longer have to hunt for the right character dropdown or hand-edit `skin_choices.json` — check the box and the mod is moved to `_dll_skin_skipped` (un-managed) on Save, so STS2 loads it normally next launch. Reuses the existing `skip` save path; the row shows ⛔ (blocked) / ⟳ (pending restore).

### Verified
- Compiles clean (Debug). Diagnosis confirmed end-to-end against the live `godot.log` (Hornet `[char] → [silent]` + `[dll-block]`) and `skin_choices.json`. **Pending in-game verification** that Hornet appears in Character Select after the change.

## [0.21.0] - 2026-06-30

### Changed — load-order self-bootstrap no longer fights other "force-first" mods
- **SkinManager now only ensures it loads *before the skin mods it manages*, not absolute-first in the mod list.** Previously it pulled itself to index 0 of `settings.save`'s `mod_list` on every boot where it wasn't already first. That meant any *other* mod that also forces itself to the front (a core-patch or UI framework) could trigger a tug-of-war: each boot one mod reorders ahead of the other, re-arming the restart modal indefinitely.
- The new rule (`LoadOrderEnforcer.EnsureBeforeTargetsInModList`) computes the earliest mod_list index among the detected character-skin mods and only moves SkinManager when it sits *at or behind* that target — placing it just ahead of the earliest skin mod. Unrelated front-runners are ignored: they can keep index 0 forever, because SkinManager only needs to precede the mods its `TryLoadMod` / `LoadResourcePack` prefixes manage. Since the game appends newly-installed mods to the **end** of the list (`SortModList` gives un-listed mods priority `999999999`), later additions land behind us automatically — no re-trigger.

### Added — deterministic auto-resolution of an unwinnable load-order war
- **The reorder target is now precise: only the character skins SkinManager actually *suppresses*** (every detected skin minus the active pick and minus any already resolved by disable). It no longer tries to precede the skin you actually chose — order is irrelevant for a mod it doesn't block. A side benefit: with no suppressed skins, SkinManager stops forcing a reorder/restart at all.
- **One-boot conflict detection.** A persisted `_load_order_reordered_last_boot` flag records whether we reordered. If we reordered last boot and are *still* behind a suppressed skin this boot, another "force-first" mod is overriding us — detected in a single restart instead of several.
- **Auto-resolve by persistent-disable instead of giving up.** On detection, the blocking skin mod(s) are disabled in `settings.save` (`is_enabled = false`). Because the game's `RemoveDisabledMods` strips disabled mods *before any mod loads*, the competing mod can't re-sort itself to the front — its code never runs. The conflict ends deterministically in one restart, with no user action. The visual result is identical (a suppressed skin doesn't apply either way); the mod simply shows as disabled in the game's own mod menu. Resolved ids are tracked in `_load_order_resolved_by_disable`.
- **Auto-heal.** If the user later picks a skin we'd disabled, it is re-enabled automatically (one restart); entries for uninstalled mods are dropped.
- A "conflict resolved" restart prompt (`load_order_conflict_title` / `load_order_conflict_body`) across all 16 languages.

### Fixed
- **Duplicate mod_list entries no longer trigger a spurious reorder.** Real `settings.save` files can list the same mod id more than once (observed: `Sts2SkinManager` at both index 0 and index 59). The position lookup now uses each id's FIRST occurrence, so a stray late duplicate of ourselves is no longer read as "behind the skin mods" and does not cause a needless reorder/restart on every boot.
- **No restart prompt during headless / automated boots.** `RestartCountdownModal` now no-ops when `DisplayServer.GetName() == "headless"` (or `--headless` is on the command line). The file mutations that warrant the restart already happened synchronously, so the next real launch picks them up — this just prevents a 10-second auto-restart from relaunching a headless process in a loop.

### Verified
- Pure load-order logic covered by an offline harness (19 cases incl. reorder index math, front-runner-ignore, duplicate lists).
- All four runtime paths exercised end-to-end via real `--headless` boots against the live mod set (13 skin mods): regression (no-op), first reorder, conflict escalation (disable), and auto-heal (re-enable) — each confirmed against the resulting `settings.save` / `skin_choices.json` and logs.

## [0.20.0] - 2026-06-19

### Added — Applied tab now shows each mod's *actual* load state
- **A new "Actual load state" section reads the game's real `ModManager` state**, not just the boot snapshot of `settings.save`. This is the authoritative answer to "which skin mod is actually active right now", and it resolves a confusing gap: a character-skin DLL that SkinManager blocks at runtime (because it isn't the picked variant) is suppressed via the `TryLoadMod` intercept, which never writes `is_enabled` — so the game's own mod menu kept showing it as **enabled** even though it wasn't loaded.
- **Per-mod badges make the source of each state explicit**: ✅ loaded · ⛔ blocked by Skin Manager (runtime DLL-block, not the active pick) · 🚫 disabled in the mod menu (`is_enabled = false`) · ❌ failed to load · ⟳ added at runtime (restart to apply) · ❔ not loaded. The ⛔/🚫 split tells you *why* a mod isn't active. The section is included in the 📋 Copy summary for bug reports.
- Display-only: no change to toggling, mounting, or blocking behaviour — purely restores visibility.

## [0.19.0] - 2026-06-19

### Added — manage Steam Workshop–subscribed skins
- **SkinManager now scans Steam Workshop subscriptions, not just the local `mods/` folder.** Workshop subscriptions install outside `mods/` — under `steamapps/workshop/content/2868840/{itemId}/` — which STS2 itself loads via the Steam API (`SteamUGC.GetItemInstallInfo`). Until now SkinManager only walked `mods/`, so a skin you subscribed to on the Workshop never appeared in the panel and couldn't be previewed, toggled, or layered.
- **The Workshop root is derived relative to the game install** (`steamapps/common/Slay the Spire 2` → `../../workshop/content/2868840`), so no Steam binding is needed — Steam guarantees workshop content lives in the same library as the game. The root is only added when the folder exists.
- **Local `mods/` wins over a Workshop duplicate.** When the same mod id is present in both locations, the local copy is kept — matching STS2's own loader, which disables the Workshop version of a duplicate id. Reading from Steam's managed folder is safe: SkinManager never modifies scanned mod files (mounting is in-memory via the `LoadResourcePack` intercept).

## [0.18.0] - 2026-06-12

### Added — detect ClymandSaru template-replacement skins
- **ClymandSaru-framework skins are now recognised and managed as character skins.** These mods (e.g. `ClymandSaru_jasmine_q` → Ironclad, `ClymandSaru_zhubao_q` → Defect) reskin an existing character but do **not** ship the standard `animations/characters/{char}/` spine paths — instead they carry flat `res://img/...` assets plus a sibling `{modId}_config.cfg` whose `template_replacements` map names the base character their DLL overwrites at runtime. Until now the pck-path scanner found 0 characters, so these mods were invisible: no dropdown variant and no DLL-block coordination with other skins for the same character.
- **New `ClymandSaruSkinReader`** reads the `template_replacements` block as the authoritative target. This also fixes a mis-assignment: every ClymandSaru DLL embeds the literal `ironclad` (the framework's default template) regardless of its real target, so the byte-frequency suggester would have assigned a Defect skin to Ironclad and DLL-blocked it under the wrong character.
- A ClymandSaru mod that targets no player character (a creature-only reskin, e.g. `reven_q` → `byrdpip`) declares no `true` entry, so it is left to the game's normal auto-mount instead of being force-assigned to a base character.

## [0.17.0] - 2026-06-06

### Added — "Custom Characters" tab: enable/disable extra characters
- **A new tab lists every custom character (BaseLib-style new-character mod) with an on/off checkbox.** Until now these mods were only *shown* read-only in the Applied tab — SkinManager intentionally doesn't manage them as skins (they auto-mount), so there was no way to turn one off from the panel. The new tab drives the same `settings.save` mod-list `is_enabled` toggle as the Other tab, so changes participate in Save / Discard and take effect after a restart. Framework/library mods (BaseLib, `Sts2*` sisters) are excluded; the tab only appears when at least one custom character is present.

### Fixed — texture/cosmetic utilities no longer mistaken for character skins
- **A mod that wholesale-retextures cards/relics/powers/potions (e.g. `CustomCardTextureLoaderSG`) is no longer detectable as a character skin.** Such mods Harmony-patch a whitelisted character-select type (`NCharacterSelectButton`) just to swap the select-screen button texture, which tripped the DLL-skin suspect heuristic — and a stale `_dll_skin_assignments` entry could then DLL-block the utility whenever a real skin for that character was active, silently breaking it.
- **New Signal B (`CosmeticUtilityDetector`)**: a DLL that references ≥ 2 base content-model types (`RelicModel` / `PowerModel` / `PotionModel`) **and has no per-character identity** is treated as a global cosmetic utility — auto-skipped, never managed as a skin. The "no per-character identity" guard (`HasCharacterSignal`: concrete-patch / byte-frequency / manifest keyword) protects a *themed* skin that also retextures content — it still names its character, so it stays managed. Stale assignments matching the signature are auto-healed (demoted to `_dll_skin_skipped`) on boot.

## [0.16.0] - 2026-06-01

### Changed — all four tab headers stay visible
- **Tab titles are now short** (`✅ 적용됨 / 🃏 카드 / 🧩 혼합 / 🚫 기타`, localised) and the tab bar no longer collapses overflowing tabs into a menu (`ClipTabs = false`), so all four tabs show at once across the panel width. Previously the long "Mixed mods (spine + extras)" title pushed tabs off the bar. The full descriptions still appear inside each tab and on tab hover. The whole panel still lives behind the single outer "Skin manager" toggle (collapsed by default), which is now always built so the Applied tab is reachable even for character-skin-only setups.

### Added — "Applied" tab: see exactly what's loaded right now
- **A new read-only first tab shows the actual loaded state**, not just what you've picked. Until now the dropdown / checkboxes showed your *selection*, but because skin changes only take effect after a restart, it was easy to lose track of whether what's on screen is your old skin or your new pick. The Applied tab reads the **boot snapshot** (what the game truly mounted at launch) and lists:
  - **🧍 Characters** — each character → the skin applied right now (or *Vanilla (default)*), with a `(DLL)` tag for Harmony-driven skins and 📦 for mixed mods. If your saved/selected skin differs and hasn't been applied yet, a yellow **`→ {skin} (after restart) ⟳`** line is shown beneath it.
  - **🆕 Custom characters** — BaseLib-style mods that add brand-new characters (e.g. Watcher, Ryoshu). SkinManager doesn't *manage* these (they stay auto-mounted), but they're now listed so you can see which extra characters are loaded, each with its character id(s). A disabled one drops to the Disabled-mods list instead.
  - **🃏 Card skins** — the enabled packs in priority order (top wins).
  - **🧩 Mixed mods** — the enabled mixed mods, each with its current body-look (`🧍 Selected look` / `Mod look`).
  - **🚫 Disabled mods** — anything you've toggled off (explains a missing character / feature at a glance).
- **A ⟳ marker on the Applied tab title and a banner line** appear whenever there are pending changes that need a restart.
- **Mount-integrity check.** A character's applied pck-based skin is flagged with **⚠** if its pck is managed but not actually mounted (a boot mount that silently failed — e.g. a load-order problem), so "I picked it but don't see it" becomes visible instead of mysterious. DLL-driven skins apply via their assembly and are never flagged.
- **📋 Copy button** copies the whole summary as plain text — paste it straight into a bug report instead of grepping the boot log.
- Localised in English and Korean; other languages fall back to English (full 16-language pass is a follow-up).

## [0.15.0] - 2026-05-27

### Added — in-game toggle for "use the selected look, keep this mod's cards" (mixed mods)
- **The 0.14.0 "keep cards, change the body" mechanism now has a UI** — a per-row **🧍 toggle** on each mixed-mod row in the Character Select → Skin Manager → mixed-mods panel. Previously this was config-only (you had to hand-edit `_vanilla_body_mods` in `skin_choices.json`), so users hit the all-or-nothing behaviour of the mixed checkbox — enabling a mod like [ATA IronClad](https://www.nexusmods.com/slaythespire2/mods/) forced *both* its body and its card art, with no way to keep just the cards. The toggle surfaces the feature where users actually look.
- **Clarified, more powerful semantics — the body follows your Character Select choice, not just vanilla.** The overlay re-points the mod's own (DLL-forced) character paths back to the *standard* character paths, so whatever you pick in the dropdown above wins the body:
  - toggle **on** → **🧍 Selected look**: the body/appearance follows your Character Select pick — vanilla when "default", or **another installed skin** when one is selected — while this mod's card art is kept (its DLL stays loaded). Verified in-game: ATA IronClad cards over a *different* Ironclad skin's body, or over vanilla.
  - toggle **off** → **🧍 Mod look**: the mod's own body + cards (unchanged full-skin behaviour).
- **The toggle only appears for mixed mods that actually bundle a revertible body** (ATA-style namespace scene/image paths, e.g. `…/scenes/creature_visuals/{char}.tscn.remap`, the top-panel icon / char-select / multiplayer-hand imports). Mixed mods with no such paths (e.g. AncientWaifus) would get a no-op overlay, so the toggle is hidden for them and they're excluded from the `_vanilla_body_mods` set.
- **Localised in all 16 languages** (label + tooltip).

### Changed — mixed / card-skin row layout polish
- The look toggle sits on a second line **directly beneath the mod name**; the row's other controls (checkbox, order number, rename, reorder arrows) are **vertically centred** against that two-line height instead of top-aligning.
- Order numbers lost their trailing `.` (`1.` → `1`) and gained a small gap before the name, in **both** the card-skin and mixed-mod panels.

### Fixed
- Toggling the look state now updates the shared **Save / Discard** buttons' enabled state and the dirty `*` marker (the toggle's change was previously not counted as a pending edit).

## [0.14.1] - 2026-05-27

### Performance — much faster game boot (no more full base-pack byte-scan at startup)
- **Base-character detection now reads the base game pack's *directory index* instead of byte-scanning the entire ~1.77 GB `SlayTheSpire2.pck`.** `SkinModScanner.ScanBaseCharacters` previously fed the whole pack through `PckPathReader.ReadAsciiRuns` (`File.ReadAllBytes` + a pass over every byte) just to find the `animations/characters/{char}/` spine paths — on the main thread, before the main menu, every launch. It now uses `PckFileExtractor.TryReadIndex` (added in 0.14.0), which seeks straight to the path table and reads only a few MB. On a heavily-modded install, measured time-to-main-menu dropped from ~36–46 s to ~22–29 s. Falls back to the byte-scan automatically if a pack can't be parsed as a standalone GDPC.
- **Mod-pack classification is intentionally left on the byte-scan.** Some mixed mods (e.g. AncientWaifus, ATA IronClad) reference their spine / card-portrait paths from inside file *contents* (scenes, atlases) rather than as packed file paths, which the directory index does not expose — switching those to index-only mis-classified them. Only base-character detection (the single 1.77 GB read, the dominant cost) was migrated.

## [0.14.0] - 2026-05-27

### Added — "vanilla body, keep cards" for mixed character+card mods (config-only; UI to follow)
- **Mixed mods that bundle a character reskin *and* custom card art (e.g. [ATA IronClad](https://www.nexusmods.com/slaythespire2/mods/), a RitsuLib/Lance-based mod) can now keep their card art while reverting the *character body* to vanilla.** Previously this combination was impossible: such mods drive both the body and the card art from their own DLL (Harmony path-rewrites into `res://{Mod}/...`), and the card overrides are owned by the same character registration, so the only states were "full mod skin (body + cards)" or "mod disabled (neither)". There was no way to say "I like the custom card art but want the original character".
- **New mechanism — a non-destructive runtime overlay.** When a mod id is listed under the new `_vanilla_body_mods` key in `skin_choices.json`, SkinManager keeps the mod's DLL loaded (so its card art stays) and, on a deferred next-frame timer (after every mod's pck has mounted), builds and mounts a small generated overlay pck that re-points the mod's own character paths back to the vanilla base game:
  - character **scene** remaps (`scenes/creature_visuals/{char}.tscn`, `…/merchant/characters/{char}_merchant.tscn`, `…/rest_site/characters/{char}_rest_site.tscn`, `…/ui/character_icons/{char}_icon.tscn`, `…/character_select/char_select_bg_{char}.tscn`) → the vanilla `res://scenes/…` scene, matched by basename so the differing folder layout (`scenes/character_select/` vs `scenes/screens/char_select/`) is handled automatically;
  - character **image** imports (top-panel icon + outline, char-select portrait, the four multiplayer-hand textures) → the vanilla `.png.import`, which already targets the vanilla `.ctex` shipped in the base pck.
  - Card art paths (`images/atlases/*cards*`, `card_portraits`) are deliberately left untouched, so the mod's DLL keeps injecting its custom card visuals. **The mod's own files are never modified** — the overlay lives under `user_data/Sts2SkinManager/overlays/` and is regenerated each boot.
- **Why redirect the *scene* and not just the spine leaf assets:** overriding only the leaf `.spskel`/`.spatlas`/`.ctex` reverts the texture/skeleton but leaves the mod's scene node transform in place, so the vanilla body renders at the wrong scale. Redirecting at the `.tscn.remap` level loads the complete vanilla scene (node scale included), keeping everything consistent.
- **No dedicated UI yet** — enable per mod by adding its id to `_vanilla_body_mods` in `skin_choices.json` (e.g. `"_vanilla_body_mods": ["ATA_IronClad"]`). A "vanilla body (keep cards)" toggle on the Character Select panel is the planned next step. (This mirrors how EventArt shipped in 0.13.0: backend first, surfaced through existing config, dedicated UI as a follow-up.)

### Fixed — `PckFileExtractor` can now read large packs (e.g. `SlayTheSpire2.pck`)
- **The directory locator now reads the pack-format-v3 header's directory offset first, falling back to the backward tail-scan only when that offset is missing/implausible.** The tail-scan inspected just the last 512 KB, which cannot reach the directory start of the base game pack (15k+ entries → >1 MB directory); `TryReadIndex` returned null for it. This was a no-op before 0.14.0 (nothing read the base pack), but the vanilla-body overlay builder needs the base pack's index to resolve vanilla counterparts. Mod-pack reads are unchanged — the header path resolves to the same directory the scan would have found.

### Internal
- New `PckFileWriter` — a minimal Godot 4.5 PCK (pack format v3) writer (header + 16-byte-aligned data + tail directory, `PACK_REL_FILEBASE`), reverse-engineered and validated against `ATA_IronClad.pck` with a byte-identical 283-entry round-trip before porting to C#.
- New `VanillaBodyOverlayBuilder` — reads a mod pck + the base pck and emits the redirect overlay described above.

## [0.13.0] - 2026-05-26

### Added — event-background / Ancient retexture mods are now a managed mod kind
- **Mods like [AncientRetexture](https://www.nexusmods.com/slaythespire2/mods/) that retexture Neow-equivalent Ancient NPCs (`images/ancients/{name}_placeholder.png`) and event scene backgrounds (`images/events/{event_name}.png`) are now recognised as a first-class managed kind.** Previously, every PCK-path classification branch missed them: no character spine (`animations/characters/{base}/`), no card art (`MegaCrit.Sts2.Core.Models.Cards.`), no card portraits (`/card_portraits/`), no char-select assets. They fell through every branch in `SkinModScanner.Scan` and the manager never surfaced them — the user had no way to toggle or even see them, even though the pck was still being auto-mounted by STS2's normal mod loader. New `EventArtRegex` in `AssetDomainCatalog` matches `images/ancients/|images/events/` (unanchored substring, so namespaced mod paths like `AncientRetexture/images/ancients/...` plus DLL-side path-redirect also match). New `SkinModKind.EventArt` and `UnifiedModCategory.EventArt` extend the classification surface.
- **EventArt mods surface in the "Other Mods" tab as toggleable rows.** No dedicated panel yet — the existing checkbox flow (`_pendingModEnabled` → `mod_list.is_enabled` in `settings.save`) is sufficient for the one-mod-per-event-collection cardinality typical of this kind. If multiple event-art mods with overlapping coverage emerge, a dedicated tab with priority ordering (mirroring Card Skins) is the natural next step. Boot log includes a new `[events] {ModId} event_art:N` line and the unified `[all-mods]` summary uses category label `events`.
- **The collapsible Skin Manager accordion now builds whenever there is anything to manage** — previously, a setup with only event-art mods (no character variants, no card packs, no mixed) would suppress the UI entirely.

### Fixed — `characters.json` under `localization/{lang}/` no longer misclassified as a BaseLib custom-character manifest
- **`CustomCharacterIndicatorRegex` now excludes `characters.json` paths under `localization/{2-4 letter lang}/`** via a negative lookbehind. The previous regex was an unanchored substring match — a mod that ships an event/dialog NPC name dictionary at `MyMod/localization/eng/characters.json` would get a single `custom_char` hit and be silently skipped as a custom-character mod, never reaching downstream classification branches. This was the exact failure mode that hid AncientRetexture from the new EventArt branch on first deploy: `event_art:16` was correctly counted, but `custom_char:1` (from the localization file) won the branch race because `IsCustomCharacterMod` is evaluated before `IsEventArtMod` in `SkinModScanner.Scan`. Real BaseLib registration manifests live at the mod root or under content paths, never under `localization/` — so the exclusion preserves all existing custom-character detection (Watcher, Ryoshu, MzmChar, BaseLib all keep their original signal counts on `Code/Character/` or `CustomCharacterModel` strings).

## [0.12.2] - 2026-05-26

### Fixed — `modpack_preset.json` no longer triggers a "missing the 'id' field" error on every boot
- **Preset file renamed `modpack_preset.json` → `modpack_preset.preset`.** STS2's `ModManager.ReadModsInDirRecursive` walks the entire `mods/` tree and tries to deserialize every `.json` as a mod manifest. Our preset (written next to the DLL by `SkinChoicesConfig.Save()`) was being picked up, failing the manifest schema check, and producing one ERROR line in the log on every game boot:
  ```
  [ERROR] Mod manifest ...\modpack_preset.json is missing the 'id' field! This is not allowed. The mod will not be loaded.
  ```
  Behavior was unaffected — our actual DLL still loaded from `Sts2SkinManager.json` — but the error spammed user logs and surfaced as a recurring report. Switching the extension takes the file out of the framework's manifest scan entirely; the content is still JSON, and `SkinChoicesConfig.Save()` mirrors to the new path on every save as before.
- **Auto-migration on first boot.** Any existing `modpack_preset.json` (either next to the DLL or at the pre-v0.11.6 hardcoded path `mods/Sts2SkinManager/`) is copied to `modpack_preset.preset` and the old file is deleted, so the framework error stops after one more boot. Curators who already redistributed bundles containing `modpack_preset.json` don't need to re-zip — recipient installs auto-migrate on first launch.

## [0.12.1] - 2026-05-20

### Fixed — BaseLib custom-character mods with mod-namespaced asset paths no longer hijacked as base skins
- **Mods like [MzmChar (Wakaba Mutsumi)](https://www.nexusmods.com/slaythespire2/mods/180) that pack assets under `res://{ModId}/characters/...` instead of the STS2-standard `res://animations/characters/{id}/...` are now correctly classified as custom-character mods.** Previously, every PCK-based signal missed them: no `animations/characters/{base}/` paths (so `chars` was empty), no `Code/Character/` or `CustomCharacterModel` strings inside the pck (so `IsCustomCharacterMod` was false), no `card_art/` matches. The scanner fell through with no classification, but the deferred `CharacterIdSuggester` then scored the mod's DLL — which legitimately references the base Ironclad character data as a framework template — at 34/0 dominance and auto-wrote `MzmChar → ironclad` into `_dll_skin_assignments`. The result: whenever the user activated any other Ironclad skin, MzmChar.dll was DLL-blocked and the Wakaba Mutsumi character disappeared from the roster.
- **New `CustomCharacterFrameworkDetector` adds two signals SkinModScanner now consults whenever the PCK-path scan returns no character paths and no card-art hits:**
  1. **Manifest `dependencies: ["BaseLib"]`.** The canonical, author-declared signal — BaseLib is the custom-character framework, and only mods that add new characters depend on it. Both MzmChar.json and Watcher.json declare it.
  2. **DLL byte reference to `CustomCharacterModel` (ASCII or UTF-16 LE).** The framework's base class name. A mod that inherits from it is by definition adding a new character. Defense-in-depth for any future custom-character mod that ships without declaring BaseLib in its manifest.
  Either signal triggers `skippedCustomCharacterMods` — the mod stays auto-mounted by STS2's normal mod loader, never DLL-blocked, never surfaced in the character/card panels where the user could accidentally disable it.
- **Auto-heal extended to existing mis-assignments.** If `_dll_skin_assignments` already contains an entry like `MzmChar → ironclad` from a previous boot, the scanner now also ignores it when the new detector fires — so users hit by this on v0.11.0–0.12.0 self-recover on the next boot. The warning log line names the trigger (`manifest declares BaseLib dependency or DLL references CustomCharacterModel`) so users can find and remove the stale entry from `skin_choices.json`.

## [0.12.0] - 2026-05-19

### Fixed — content mods (Act 4: Final Ascent style) no longer hijacked as character skins
- **Entity-definition rescue for false-positive DLL skin assignments.** v0.11.0–.9 auto-assigned DLL-driven character skin candidates via `CharacterIdSuggester` (byte-frequency scan of the mod's DLL + pck). Content mods like [Act 4: Final Ascent](https://www.nexusmods.com/slaythespire2/mods/37) (Nexus #37, "Adds The Architect as a full Act 4 boss encounter") reuse Defect's spine/sprite assets inside their pck and pass the suggester's dominance ratio — they were written into `_dll_skin_assignments` as defect skins, then DLL-blocked whenever the user picked a non-default Defect skin. New `EntityDefinitionDetector` reads each mod's DLL via `System.Reflection.Metadata` (PE/TypeDef parsing only, no assembly load) and checks whether it defines new `MonsterModel` / `EncounterModel` / `EventModel` / `CardModel` / `PowerModel` / `RelicModel` / `PotionModel` subclasses. Skin mods never extend these bases; content mods almost always do. Any positive signal demotes the assignment from `_dll_skin_assignments` to `_dll_skin_skipped` at `MainFile.Initialize` time — before `SkinModScanner` reads the (now-cleaned) assignment map — so the rescued mod's DLL is no longer blocked starting from the next boot.
- **Auto-suggester now gated by the same signal.** New suspects discovered by `HarmonyPatchInspector` at the deferred 2-second pass are routed through `EntityBasedRescue.TryGateSuspect` before reaching `CharacterIdSuggester`. A mod that defines content entities is added to `_dll_skin_skipped` silently — no restart modal, no false-positive assignment to clean up later.

### Added — "Other Mods" tab (sibling of Card / Mixed tabs)
- **New "Other Mods" tab covers everything not handled by the Card or Mixed tabs.** Surfaces pck-detected character variants (animeDefect), user-skipped DLL mods (Act4FinalAscent after rescue), pending DLL+pck mods awaiting a decision (Hcxmmx_King_Skin pre-confirmation), and any card/mixed mod the user has force-assigned into a character slot via `_dll_skin_assignments`. Pure card and pure mixed mods continue to live in their dedicated tabs.
- **Each row has a checkbox toggle + reclassification dropdown.** Checkbox is the on/off switch for "Skin Manager is managing this mod" — unchecking adds the mod to `_dll_skin_skipped` (its DLL stays loaded, no panel surfaces it). Dropdown picks the explicit assignment when managed: `Auto` (no override, scanner re-classifies) or `Skin for {char}` (force into `_dll_skin_assignments`). Save persists to `skin_choices.json` and triggers the standard restart modal.
- **`SkinModScanner` now honors user overrides for any mod.** `_dll_skin_assignments` previously only injected DLL-only mods (no character pck paths) as Character variants; it now overrides classification for ANY modId — so a user can force a card-art mod into a character skin slot if they want its DLL gated when a different skin for that character is active. `_dll_skin_skipped` now also short-circuits at the scanner stage: skipped mods are excluded from all panels and never DLL-blocked, regardless of pck content.
- **Boot-time `[all-mods]` log.** Every boot prints a one-line summary per tracked mod (`Act4FinalAscent → skipped [content-mod]`, `animeDefect → char→defect`) so users can confirm classifications without opening the UI.

## [0.11.9] - 2026-05-17

### Added — single-source asset catalog + richer per-mod diagnostics
- **All pck path-pattern recognition now lives in `Discovery/AssetDomainCatalog.cs`.** Previously, `SkinModScanner` and `UnclassifiedModInventory` each defined their own copies of the character-spine / card-art / card-portraits regex literals — drift was already starting (UnclassifiedModInventory still required the strict `card_art/` prefix even after v0.11.8 generalised it in SkinModScanner). The catalog exposes a single `ScanPaths()` method returning a `PathScan` record with per-domain hit counts; both consumers now read from it.
- **Per-mod boot log now shows which asset domains were detected.** Each `[char] / [cards] / [skip]` line ends with a compact label like `spine:42 char_select:7 card_art:71 card_portraits:0 custom_char:2` — only non-zero domains appear. Users can now self-diagnose mis-classifications by reading the boot log instead of grepping pck bytes.
- **New `CustomCharacter` indicator domain.** Matches BaseLib-style custom-character signals: `Code/Character/` paths, `CustomCharacterModel` class name, `characters.json` registration manifest. Used by the scanner to skip Watcher-style mods that pack their cards under a private namespace (e.g. `res://Watcher/images/card_portraits/`) but ship a brand-new character — previously those misclassified as base-card portrait redirects (RegentFemPortraits-style) and surfaced in the card-skin panel, where the user could accidentally disable them.
- **New `CharSelectAsset` indicator domain.** Matches `char_select_X.*` files and `animations/character_select/` paths. Doesn't change classification on its own (a mod touching only char-select assets without spine still falls through) but enables the broader mixed-detection rule below.
- **Broadened mixed-mod detection.** Cards-kind mods that also touch character-select assets are now flagged `IsMixed = true` — e.g. `TheDefectCardArtMod` overrides `char_select_bg_defect.tscn` alongside its card portraits. Mount routing is unchanged (still mod_list toggle via `CardPackApplier`); the flag is purely diagnostic.
- **Dedicated `[mixed]` log section.** After the main `[char]` / `[cards]` listing, a new block enumerates every mod with `IsMixed = true` regardless of Kind, with a `(mounted as char|cards)` tag — helps users spot mods most likely to visually conflict with character skins targeting the same base character.

### Fixed
- **Skipped custom-character mods no longer double-report in the forensic forensic log.** `BaseLib`, `Watcher`, etc. were appearing both under `[skip]` (correctly classified as custom-character pattern) and `[unclassified]` (the dll-skin forensic forensic pass didn't know they were already handled). `UnclassifiedModInventory.Build()` now takes the `customCharacterModIds` set and filters them out.

## [0.11.8] - 2026-05-17

### Fixed — card-art mods with non-standard asset paths are now detected
- **Card-art mods that store portraits under arbitrary directory prefixes are now recognised as card skins.** The previous `CardArtBaseOverrideRegex` required the literal `card_art/` segment immediately before the base-game card namespace, which matched RegentCardsAnimeRework (`card_art/MegaCrit.Sts2.Core.Models.Cards.X_card_art.png`) but missed mods that store their portraits elsewhere — most visibly `TheDefectCardArtMod`, which uses `assets/images/cards/MegaCrit.Sts2.Core.Models.Cards.X_portrait.png` and a Harmony-driven DLL to redirect portrait lookups. Those mods fell through both classification branches (no `animations/characters/{base}/`, no path matching the strict regex) so the scanner never added them to its result and the manager UI never showed them; users had no way to toggle them. The regex is now loosened to match the namespace `MegaCrit.Sts2.Core.Models.Cards.` anywhere in the pck — the namespace is specific enough to base-game cards that any pck mentioning it is overriding card visuals.
- **DLL suggester no longer mis-classifies card-art mods as base-character skins.** Card-art mods like `TheDefectCardArtMod` ship a DLL containing every base-game card class name (e.g. `MegaCrit.Sts2.Core.Models.Cards.AdaptiveStrike`) as string literals for redirect targets. The v0.11.0–.4 byte-frequency suggester would see the heavy concentration of `Defect`-prefixed card names and auto-assign the mod as a defect character skin — which would then DLL-block the mod whenever the user picked any other defect skin. With the scanner fix above, these mods now classify as `SkinModKind.Cards` via the pck pass and land in `alreadyDetectedModIds`, so the suggester's `alreadyDetected.Contains` short-circuit at `DllSkinDetectionService.cs:88` skips them naturally. No separate guard code was needed.

## [0.11.7] - 2026-05-17

### Fixed — defense-in-depth against DLL-skin false positives
- **Custom-character mods are now suppressed from byte-frequency auto-suggestion.** v0.11.0–.4 introduced a dual-encoding byte-pattern suggester so DLL-driven character skins (e.g. `Hcxmmx_Touhou_Sakuya_Skin`) could be auto-detected and DLL-blocked while inactive. The suggester has a known failure mode on STS1→STS2 ports: when a mod adds a brand-new character but its DLL references base-game asset paths (e.g. reusing Necrobinder SFX events for stage hooks), the suggester mis-attributes those references to a base character and writes a `_dll_skin_assignments` entry. The next boot's v0.7.0 DLL block then strands the custom character whenever the user picks "default" or any other skin for that base. The detection service now receives the list of custom-character mods identified by the pck scanner (`animations/characters/{non_base}/` paths) and short-circuits before suggesting for any of them.
- **Stale `_dll_skin_assignments` entries are self-healed on next boot.** If `skin_choices.json` already contains a false-positive assignment from a prior session, the pck scanner now detects the contradiction (assignment points to a base character, but the pck adds non-base characters) and ignores the entry with a one-line warning explaining how to remove it manually. Without this, users hit by the v0.11.0–.4 mis-classification would have to edit JSON by hand to recover.
- **Skip log format clarified.** The "skipped custom-character mod" startup log now prints `{modId} → [chars]` instead of a pre-formatted string, so the list of detected character ids is always visible (useful when diagnosing whether a mod was correctly classified as custom-character or not).

## [0.11.6] - 2026-05-15

### Fixed
- **`modpack_preset.json` now resolves relative to the DLL location.** Previously the preset path was hardcoded to `mods/Sts2SkinManager/`, ignoring where the DLL was actually loaded from. Users with the mod installed under a subdirectory (e.g. `mods/utils/Sts2SkinManager/`) would have their preset written to the wrong location, and `SkinChoicesConfig.Save()`'s `Directory.CreateDirectory` mirror branch would silently create a phantom `mods/Sts2SkinManager/` folder as a side-effect. The path is now derived from `typeof(MainFile).Assembly.Location` so nested installs work correctly. A one-time migration block copies any existing preset from the legacy hardcoded path to the new DLL-relative path on first boot; the block is marked with `[NOTE] Migration block` in `MainFile.cs` and can be removed in a future release. Thanks to [@skay138](https://github.com/skay138) for the fix ([#6](https://github.com/ing-gom/Sts2SkinManager/pull/6)).

## [0.11.5] - 2026-05-15

### Fixed
- **Save / Discard panel now appears for character-skin-only setups.** Previously the panel that hosts the Save and Discard buttons was only built when the user had at least one card-skin or mixed-addon mod installed (`SkinSelectorOverlay.cs:277`). Users with only character-skin mods could change the active variant from the dropdown but had no way to commit it — the dirty mark would appear on the dropdown label, but no Save button was visible. The panel is now also built when any character has at least one detected variant.

### Changed
- **Empty TabContainer no longer appears for character-skin-only setups.** When the Save/Discard panel is shown purely because of character-skin variants (no card-skin or mixed-addon mods present), the outer expand/collapse toggle and the empty TabContainer are skipped entirely. Only Save and Discard buttons are placed in the top row, keeping the character select screen clean. Existing setups with card-skin or mixed-addon mods are unaffected.

## [0.11.4] - 2026-05-15

### Changed — character suggestion algorithm rewrite
- **Dual-encoding byte-pattern matching.** v0.11.0–.3 character suggester only scanned ASCII bytes — but every .NET-based mod stores its `CHARACTER.{X}` enum constants and `ResourceLoader.Load("res://...")` path strings as UTF-16 in the assembly user-string heap. Without UTF-16 awareness we were blind to the most reliable signal in any DLL-driven character skin (Hcxmmx_Touhou_Sakuya_Skin.dll has `SILENT` ×2 in UTF-16 and zero ASCII hits).
- **Weighted scoring with dominance rule.** New scoring per character id:
  - `+5` per `characters/{id}/` ASCII match in pck (literal asset override)
  - `+5` per `characters/{id}/` UTF-16 match in dll (ResourceLoader path)
  - `+3` per `{ID_UPPERCASE}` UTF-16 match in dll (CHARACTER.{X} enum)
  - `+1` per `{id}` UTF-16 match in dll (any user-string ref)
  
  Selection requires top score ≥ 4 AND top score ≥ 2× runner-up. ASCII-inside-DLL matches are intentionally not scored (random alignment inside DLL metadata produces noisy hits — Sts2CardAdvisor's DLL has 16-66 ASCII matches per character, would have falsely-classified to "defect" under v0.11.3).
- **Why this scales without per-mod maintenance:** any mod that targets a single base character must reference that character's id somewhere in its IL — as an enum constant, an asset path, or a string literal. Mods that touch every character (advisors, save tools) hit no clear single dominant character. The detection now follows directly from "what does the binary actually reference," not from hand-curated keywords or type whitelists.

### Detection priority (final)
1. Concrete-character patch on `CharacterModel.{Defect/Ironclad/...}` — strongest signal, used as-is.
2. Dual-encoding byte-pattern scan (this release) — handles all mainstream DLL-driven skin patterns.
3. Manifest keyword scan (v0.11.3) — fallback for the tiny fraction of mods whose IL has zero character refs (mods that load asset paths via reflection-built strings).
4. Otherwise: log as ambiguous with manifest excerpt + manual-edit instructions.

## [0.11.3] - 2026-05-15

### Added
- **Manifest keyword fallback for character suggestion.** When the byte-frequency suggester finds zero base-character hits in a mod's pck/dll (common for mods authored outside the English-speaking community — e.g. `Hcxmmx_Touhou_Sakuya_Skin`'s description says "替换静默猎手外观" with no English "silent" anywhere in the binary), Skin Manager now scans the mod's `mod_manifest.json` `name` + `description` against a localized keyword table (English + Simplified/Traditional Chinese + Japanese + Korean) and uses the result as a third-tier fallback.
- **Ambiguous-mod logs now print manifest excerpt.** When all three suggesters fail, the log line includes the mod's manifest `name` and (truncated) `description` so the user can see at a glance what character it likely targets, plus a copy-paste JSON snippet for adding to `_dll_skin_assignments` or `_dll_skin_skipped`.

### Detection priority
1. Concrete-character patch (`CharacterModel.Defect/Ironclad/Necrobinder/Regent/Silent`) — strongest signal, used as-is.
2. Byte-frequency over pck + dll bytes — single dominant base-character ID.
3. Manifest keyword scan — localized character names in `name`/`description`.
4. Otherwise: log as ambiguous with manifest excerpt + manual-edit instructions.

## [0.11.2] - 2026-05-15

### Added
- **Wider Harmony spine whitelist.** Detection now also flags patches on the concrete character subclasses (`MegaCrit.Sts2.Core.Models.Characters.Defect/Ironclad/Necrobinder/Regent/Silent`), `NCharacterSelectScreen`, `NTopBarPortrait`, and `NVfxSpine`. A patch on a concrete character class short-circuits straight to that character — no byte-frequency guess needed.
- **Forensic boot log for unclassified DLL+pck mods.** Every boot, Skin Manager prints a list of mods that ship both a `.dll` and a `.pck` but have neither standard skin paths in their pck nor Harmony patches on a whitelisted type. For each, the byte-frequency suggester also prints its best character guess (or "no hint"). This gives the user a durable trail for DLL-skin patterns we don't yet auto-detect — they can copy the printed JSON snippet into `_dll_skin_assignments` (to manage) or `_dll_skin_skipped` (to silence).
- **Visibility log for existing assignments / skipped.** Every boot lists current `_dll_skin_assignments` and `_dll_skin_skipped` contents so the user doesn't need to grep the JSON to see what Skin Manager believes.

## [0.11.1] - 2026-05-15

### Fixed
- **False positives from sister mods.** The v0.11.0 dll-skin sweep flagged Sts2CardAdvisor (and would have flagged any inggom Sts2-prefixed sister mod) as a possible character skin because it patches `NCharacterSelectButton` for advisor-overlay reasons. Auto-blocking that mod's DLL would silently disable the advisor on the next boot. Mods whose id starts with `Sts2` are now skipped before suggestion, alongside an explicit non-skin allowlist (`BaseLib` etc.).
- **"Restart later" no longer leaves stale assignments.** Cancelling the v0.11 dll-skin restart modal previously kept the auto-written `_dll_skin_assignments` on disk, so the next boot would still apply them. Cancel now reverts only the keys that this session added (pre-existing assignments are preserved).

### Migration note
- If you booted v0.11.0 once with sister mods installed, open `<user_data>/Sts2SkinManager/skin_choices.json` and remove any `_dll_skin_assignments` entries pointing at `Sts2*` mods (e.g. `"Sts2CardAdvisor": "ironclad"`). v0.11.1 won't add them back.

## [0.11.0] - 2026-05-15

### Added
- **DLL-driven character skin auto-detection.** Mods that swap a base character via Harmony patches (rather than overriding `animations/characters/{char}/...` paths in their pck — e.g. Hcxmmx_King_Skin replacing the Regent with Dead Cells' King) are now picked up automatically. After every other mod finishes initializing, Skin Manager walks `Harmony.GetAllPatchedMethods()` and flags any mod whose patches touch character-spine types (`CharacterModel`, `NCreatureVisuals`, `NCharacterSelectButton`, `MegaSprite`, `NMerchantCharacter`, `NRestSiteCharacter`). For each flagged mod, a byte-frequency scan over its pck + dll suggests which base character it targets; high-confidence matches get auto-assigned and a single restart modal lets you toggle them like any other skin from the next boot onward.
- New `_dll_skin_assignments` (modId → base character id) and `_dll_skin_skipped` (mods you marked as not-a-skin) keys in `skin_choices.json`. Once assigned, the v0.7.0 DLL-load block path automatically blocks the DLL when a different variant is selected.
- 16-language coverage for the new `dll_skin_modal_title` / `dll_skin_modal_body_summary` keys (full translations for EN/KO/JA/ZHS/ZHT/DE/FR/ES/IT/PT-BR/PT/PL/RU/TH/TR; ESP shares SPA).

### Internal
- New `Discovery/HarmonyPatchInspector.cs` (whitelist-driven Harmony scan + assembly→modId map), `Discovery/CharacterIdSuggester.cs` (token-boundary base-character-id frequency counter, threshold 3+ hits with margin 2), `Runtime/DllSkinDetectionService.cs` (defers 2 s after Initialize, writes assignments + shows modal). `SkinModScanner.Scan` now accepts an optional assignments dict and injects assigned mods as Character variants even when their pck has zero standard skin paths.

## [0.10.0] - 2026-05-15

### Added
- **Recursive `mods/` scan.** Skin Manager's pck discovery now walks the entire `mods/` tree at any depth, so users can organize pcks under category folders like `mods/Characters/`, `mods/Artwork/`, `mods/Utility/` and they'll still be picked up. Hidden / `__MACOSX` / dotted folders are skipped. Duplicate pck filenames across subfolders log a warning and the first occurrence wins.

### Documentation
- README EN/KO clarify that STS2 itself also walks `mods/` recursively (`ModManager.ReadModsInDirRecursive`), so DLL+manifest+pck bundles work at any depth — **delete the original `mods/<modName>/` folder after relocating**, otherwise the framework discovers both copies and reports `DUPLICATE_ID`.

### Internal
- Auto-junction prototype (PR #2/#3) was reverted in PR #4 once `sts2.dll` decompilation confirmed the framework already handles nested mod folders natively. No runtime shim is needed.

## [0.9.0] - 2026-05-14

### Added
- **Configurable overlay anchor.** The character-select overlay can now be docked to either the **top-left** (original layout) or the **top-right** corner. Switch live via the optional [ModConfig (Nexus #27)](https://www.nexusmods.com/slaythespire2/mods/27) dropdown — *Overlay position (character select)*. Without ModConfig installed, the mod silently uses the default.
- Overlay layout is now **anchor-based** instead of absolute pixel coordinates — stays correctly placed across resolutions and aspect ratios. `AnchorTopLeft` / `AnchorTopRight` helpers in `SkinSelectorOverlay`; `ModConfigBridge.cs` mirrors the reflection-based pattern used by Sts2ShopVarianceTuner (zero hard dependency on ModConfig).

### Changed
- **Overlay default position is now Top Right** (was Top Left in v0.8 and earlier). The change avoids collision with the multiplayer lobby panel and other UI the game itself parks in the top-left corner of Character Select. Users who prefer the original layout can flip it back to Top Left via the ModConfig dropdown — the change applies immediately, no restart required.

## [0.8.0] - 2026-05-13

### Added
- **Modpack preset sharing.** Every Save now mirrors the current selection to `<sts2>/mods/Sts2SkinManager/modpack_preset.json`. To share a full modpack with a friend, zip your `mods/` folder and send it — on first launch their `skin_choices.json` is seeded from the bundled preset, so dropdown picks, card-skin order, and mixed-mod toggles all apply automatically without anyone having to touch the Roaming/AppData folder.
- README "Sharing your setup" section in both EN and KO with a warning that Nexus release zips must not contain `modpack_preset.json`.

### Notes
- Preset seeding only happens when `<user_data>/Sts2SkinManager/skin_choices.json` doesn't exist yet. Existing users with saved choices are unaffected.
- If a preset references a mod that isn't installed on the recipient's machine, that selection falls back to `default` via the existing `SyncAvailableVariants` path. The recipient's `Save` then mirrors the fallback back into the preset, so re-sharing carries the corrected state forward.

## [0.7.0] - 2026-05-13

### Added
- **DLL load blocking for non-active character mods.** Second Harmony patch on `ModManager.TryLoadMod` intercepts and skips DLL load for any character skin mod that isn't the currently selected variant (or an enabled mixed mod). Without this, mods like `Booba-Necrobinder-Mod` would register Harmony patches that force-override `CharacterModel.CreateVisuals` (scale `0.12`, position `(40, -250)`, skeleton swap) on every instance of the base character — even when you'd selected a completely different skin. Block list rebuilds every boot from `skin_choices.json`.
- **Restart modal on first-boot self-bootstrap.** When `LoadOrderEnforcer` reorders `settings.save` to put SkinManager first in the mod list, a 10-second countdown modal now appears (previously only a `Logger.Warn` line). Without restart, this session's character mods that loaded before SkinManager still have their Harmony patches live; the restart is what makes blocking actually take effect.
- 16-language coverage for the new `load_order_modal_title` / `load_order_modal_body` strings.

### Changed
- `RestartCountdownModal.ShowOrReset` accepts optional `titleKey` / `bodyKey` parameters so the same modal infrastructure can carry different copy for the load-order vs. skin-change cases.

## [0.6.0] - 2026-05-13

### Added
- **Mixed-mod awareness.** Mods that bundle a character spine with card art / event scenes (e.g. AncientWaifus) are now detected as mixed. They appear in the character dropdown with a `📦` indicator (selecting one applies spine + extras together) AND in a new "Mixed mods" panel, where you can toggle them independently to layer their extras on top of a different main-spine pick (the dropdown's character pick always wins spine conflicts).
- **Boot mount priority.** Mixed addons are mounted first (in reverse-priority order); the dropdown's main-spine choice is mounted last so it overrides any conflicting paths.
- **Collapsible Skin Manager section.** The whole UI is now wrapped in a single toggle header (`▶ 스킨 매니저`) — collapsed by default to keep Character Select clean. Save / Discard stay visible alongside the toggle no matter what state the body is in.
- **Tabbed inner layout.** Card-skin and mixed-mod sections live as tabs inside one panel — only one row list shows at a time, with a generous content area when expanded.
- 16-language coverage for every new key (mixed panel + skin manager header).

### Changed
- Dropdown item text for mixed mods is prefixed with `📦` and ships an explicit per-item tooltip (`SetItemTooltip`) so popup hover surfaces the explanation reliably.
- Inline help label inside the Mixed mod tab so the explanation is always visible without depending on hover tooltips.

## [0.5.0] - 2026-05-12

### Added
- **Per-mod display aliases.** Rename any character variant or card skin from the in-game panel — click ✏️, type a friendly name, ✓ to save (Enter also saves) or ✕ to cancel. The mod ID stays as the unique key; aliases are cosmetic and never break matching.
- **Alias uniqueness validation.** Names that collide with another mod ID or another alias are rejected inline (red highlight + tooltip explaining the conflict).

### Fixed
- **Custom-character mods are no longer blocked.** Mods that add brand-new characters (e.g. Ryoshu) had their `.pck` auto-mount intercepted because they shared the `animations/characters/{char}/` path pattern with skin mods, causing the character to disappear from Character Select. SkinManager now reads the base-game roster from `SlayTheSpire2.pck` and only manages mods that target a base character; custom-character mods stay auto-mountable.
- The ✏️ rename button stayed enabled after switching to a character that had no detected skin variants.

## [0.4.0] - 2026-05-12

### Added
- Skin preview on hover. Character skins: hover the 👁 icon beside the dropdown. Card skins: hover the row label. Sources: `{ModFolder}/preview.png|jpg|jpeg|webp` (author convention) or auto-extracted from the `.pck` (character-select art for characters, first card art for card packs). 120 ms hide-debounce to handle cursor traversal.
- Godot 4 PCK v2/v3 parser and `.ctex` WebP/PNG decoder so previews work without mounting the `.pck`.

## [0.3.0] - 2026-05-12

### Added
- Unified Save / Discard pattern: character dropdown and card-skin panel share a single Save button; one click, one modal, one restart.
- Drag-and-drop reordering for card skins with on/off ✓/✗ status icons.

### Changed
- "Card packs" naming → "Card skins" across all 16 languages.

## [0.2.1] - 2026-05-12

### Changed
- Card-pack panel UX polish: `ScrollContainer`, collapsible header, explicit order numbers, top-wins priority order with one-shot schema migration.

## [0.2.0] - 2026-05-12

### Added
- Card pack management: auto-detection of card-skin mods, JSON schema for ordering/enabled state, in-game UI panel, and integration with STS2's `settings.save` mod list.

## [0.1.3] - 2026-05-12

### Fixed
- Overlay was lost when the user changed STS2 language at runtime; now re-attached via `LocManager.SubscribeToLocaleChange`.

## [0.1.2] - 2026-05-12

### Changed
- Modal body wording and dropdown placeholder strings clarified across all locales.

## [0.1.1] - 2026-05-12

### Added
- i18n support — UI follows STS2's current language. 16 locales bundled; missing keys fall back to English.

## [0.1.0] - 2026-05-12

### Added
- Initial public release. Detects character-skin `.pck` mods, blocks their auto-mount, and mounts the chosen variant per character via an in-game dropdown on Character Select. Restart confirmation modal with auto-restart through Steam.
