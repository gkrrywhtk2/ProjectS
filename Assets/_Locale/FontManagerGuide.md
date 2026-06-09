# UI Font Manager Guide

## Purpose

This project changes UI fonts by the selected localization language.

Text translation and font switching are handled separately:

- Text content is handled by Unity Localization string tables or code that calls `LocalizationSettings.StringDatabase`.
- Font switching is handled by `LocalizedFontManager` and `UIFontRoleComponent`.

## Font Switching Modes

`LocalizedFontManager` supports two ways to change fonts.

### Original Font Mappings

Use this when every text that uses a specific TMP font should switch to another
font for Korean or Japanese.

In `LocalizedFontManager`, add an item to `Original Font Mappings`:

- Source Font: the prefab/default TMP font to detect.
- English Font: the font to use for English. This is usually the same as Source Font.
- Korean Font: the font to use when the locale code starts with `ko`.
- Japanese Font: the font to use when the locale code starts with `ja`.

Example:

- Source Font: `Sen_Line_s_Black SDF`
- English Font: `Sen_Line_s_Black SDF`
- Korean Font: `Cafe24Ssurround-v2`
- Japanese Font: `NotoSansJP-ExtraBold SDF`

The manager remembers each `TMP_Text` object's original font the first time it
sees it. This lets the text switch from English to Korean to Japanese without
losing which prefab/default font it came from.

### Role Components

`UIFontRoleComponent` supports two roles:

- `Title`
- `Desc`

Only `TMP_Text` objects with `UIFontRoleComponent` are changed by the font manager.
If a `TMP_Text` does not have `UIFontRoleComponent`, its font is left untouched.
This role-based font is applied after original-font mappings, so it can override
the mapping for specific texts.

## Scene Setup

Add `LocalizedFontManager` to the root UI canvas or another UI parent that contains the target text objects.

In the inspector, assign six TMP font assets:

- English Title
- English Desc
- Korean Title
- Korean Desc
- Japanese Title
- Japanese Desc

For role-based text that should change font:

1. Keep or add its `TMP_Text` / `TextMeshProUGUI` component.
2. Add `UIFontRoleComponent`.
3. Set the role to `Title` or `Desc`.

Texts without `UIFontRoleComponent` can still be changed by `Original Font Mappings`
when their original TMP font matches a mapping source font.

## Runtime Behavior

`LocalizedFontManager` applies fonts in these cases:

- When the manager is enabled.
- After Unity Localization initialization finishes.
- When `LocalizationSettings.SelectedLocaleChanged` is fired.
- When `ApplyFonts(root)` is called for a newly created UI subtree.

The selected locale code is mapped like this:

- Locale code starting with `ko` uses Korean fonts.
- Locale code starting with `ja` uses Japanese fonts.
- Everything else uses English fonts.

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

With the current simple structure, adding a new language requires code changes:

1. Add new serialized font fields to `LocalizedFontManager`.
2. Add locale-code handling in `GetFont`.
3. Assign the new fonts in the inspector.

If many more languages or font roles are added later, consider replacing the hardcoded fields with a `UIFontSet` ScriptableObject or a Localization Asset Table.

## Adding A New Font Mapping

To add another source font such as `Sen_Line_s_Orange SDF`:

1. Add a new item to `Original Font Mappings`.
2. Assign the source, English, Korean, and Japanese TMP font assets.
3. No code change is needed.

## Adding A New Font Role

To add a role such as `Button` or `Number`:

1. Add the value to `UIFontRole`.
2. Add corresponding font fields to `LocalizedFontManager`.
3. Update `GetFont`.
4. Set the new role on target `UIFontRoleComponent` objects.

## Important Files

- `Assets/_Locale/LocalizedFontManager.cs`
- `Assets/_Locale/UIFontRoleComponent.cs`
- `Assets/Scripts/UI/SelectEvent/ChoiceSkillManager.cs`
- `Assets/Scripts/UI/SelectEvent/RandomSkillFrame.cs`
