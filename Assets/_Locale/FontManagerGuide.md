# UI Font Manager Guide

## Purpose

This project changes UI fonts by the selected localization language.

Text translation and font switching are handled separately:

- Text content is handled by Unity Localization string tables or code that calls `LocalizationSettings.StringDatabase`.
- Font switching is handled by `LocalizedFontManager`.

## Font Switching Mode

### Original Font Mappings

Use this when every text that uses a specific TMP font should switch to another
font for the selected language.

In `LocalizedFontManager`, add an item to `Original Font Mappings`:

- Source Font: the prefab/default TMP font to detect.
- Default Font: the fallback font to use when no locale-specific font matches.
- Locale Fonts: language-specific TMP fonts, matched by locale code prefix.

Example:

- Source Font: `Sen_Line_s_Black SDF`
- Default Font: `Sen_Line_s_Black SDF`
- Locale Fonts:
  - `en`: `Sen_Line_s_Black SDF`
  - `ko`: `Cafe24Ssurround-v2`
  - `ja`: `NotoSansJP-ExtraBold SDF`

The manager remembers each `TMP_Text` object's original font the first time it
sees it. This lets the text switch from English to Korean to Japanese without
losing which prefab/default font it came from.

## Scene Setup

Add `LocalizedFontManager` to the root UI canvas or another UI parent that contains the target text objects.

In the inspector, add one `Original Font Mappings` item per English/default TMP
font that should switch by language. Texts whose original TMP font does not match
any mapping are left untouched.

For TMP objects that should keep their original font, such as number-only labels,
add `LocalizedFontIgnore` to the same GameObject as the `TMP_Text`.

## Runtime Behavior

`LocalizedFontManager` applies fonts in these cases:

- When the manager is enabled.
- After Unity Localization initialization finishes.
- When `LocalizationSettings.SelectedLocaleChanged` is fired.
- When `ApplyFonts(root)` is called for a newly created UI subtree.

The selected locale code is matched against each mapping's `Locale Fonts` by
prefix. For example, `en` matches `en` and `en-US`, while `zh-Hans` can be used
for a more specific Chinese font. If multiple entries match, the longest locale
code wins. If none match, `Default Font` is used.

## Runtime Generated UI

Some UI is created after the scene starts, such as skill choice frames.
Those objects may not exist when `LocalizedFontManager` first scans the canvas.

For that reason, `ChoiceSkillManager` calls:

```csharp
localizedFontManager.ApplyFonts(frame.transform);
```

right after each skill frame is instantiated and initialized.

This is important for the lobby flow:

1. Player changes language in the lobby.
2. Player starts the game.
3. Game scene opens with the locale already selected.
4. Skill choice frame is created later.
5. `ApplyFonts(frame.transform)` applies the current language font immediately.

Without this explicit call, the font can remain as the prefab/default font because no new locale-change event occurs after the frame is created.

## Text Translation Notes

`LocalizedFontManager` only changes fonts. It does not change text strings.

`RandomSkillFrame` stores its current `SkillChoicePresentationData` and refreshes `title` / `desc` when `SelectedLocaleChanged` fires.

The `LocalizeStringEvent` components on `BannerFrame04_Divided.prefab` currently have empty table/entry references, so that prefab's skill title and description are updated by `RandomSkillFrame` code instead.

## Adding A New Language

With the current list-based structure, adding a new language does not require
code changes:

1. Add a new item under `Locale Fonts` for each relevant mapping.
2. Set `Locale Code` to the Unity Localization code, such as `zh-Hans`.
3. Assign the language-specific TMP font asset.

If many more font groups or scenes are added later, consider moving the mapping
data into a shared `ScriptableObject` or a Localization Asset Table.

## Adding A New Font Mapping

To add another source font such as `Sen_Line_s_Orange SDF`:

1. Add a new item to `Original Font Mappings`.
2. Assign the source/default TMP font assets.
3. Add the needed `Locale Fonts` entries.
4. No code change is needed.

## Important Files

- `Assets/_Locale/LocalizedFontManager.cs`
- `Assets/_Locale/LocalizedFontIgnore.cs`
- `Assets/Scripts/UI/SelectEvent/ChoiceSkillManager.cs`
- `Assets/Scripts/UI/SelectEvent/RandomSkillFrame.cs`
