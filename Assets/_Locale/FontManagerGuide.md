# UI Font Manager Guide

## Purpose

This project changes UI fonts by semantic role and selected language. Use
`UiTextStyle` for game UI. Original-font mappings remain a fallback for older
or external UI without an explicit role.

## Typography Theme

The shared theme is `Assets/Resources/UI/UiTypographyTheme.asset`.

| Role | Korean | English | Japanese |
| --- | --- | --- | --- |
| Title / SectionTitle | Cafe24 Ssurround | Sen ExtraBold | Noto Sans JP ExtraBold |
| Body | Noto Sans KR Medium | Sen Medium | Noto Sans JP Medium |
| Action | Cafe24 Ssurround | Sen ExtraBold | Noto Sans JP Bold |
| Label | Noto Sans KR Bold | Sen Bold | Noto Sans JP Bold |
| Numeric | Keep the authored font and material | Keep the authored font and material | Keep the authored font and material |

Use Title for modal/screen headings, SectionTitle for card and section names,
Body for descriptions/instructions, Action for short button captions, Label for
compact navigation tabs, status text and player names, and Numeric for amounts,
damage, timers and levels.
Numeric can include stable notation such as `Lv.`, `%`, and an upgrade arrow.

Add `UiTextStyle` to the same GameObject as `TMP_Text`. The role is serialized
in the scene or prefab, so cloned UI keeps its purpose. `Unassigned` leaves the
legacy font mapping in control. Explicit roles take precedence over both
original-font mappings and `LocalizedFontIgnore`.

For generated text, finish configuring its size and autosizing bounds first:

```csharp
text.fontSize = 38;
text.enableAutoSizing = true;
text.fontSizeMin = 32;
text.fontSizeMax = 38;
UiTextStyle.SetRole(text, UiTextRole.Body);
```

`pointSize = 0` retains the authored size; `minimumSizeRatio = 0` retains its
minimum. Confirmation popups use title 72, body 45 and action 57 canvas units,
with a readable 85% minimum. Other layouts retain their authored sizing unless
an explicit override is needed. Reapply `SetRole` after changing a generated
text object's autosizing configuration.

The component responds to locale changes and applies a shared material whose
atlas matches the selected font. Body text has no heavy outline or synthetic
bold. Titles and actions retain restrained outlines. Confirmation body text is
dark navy on the existing cyan panel. Numeric styling is untouched. TMP's modern
Hangul wrapping is enabled to prefer word boundaries.

TMP Settings also uses Noto Sans KR Bold / Noto Sans JP Bold as global fallback
fonts. This is required for Numeric text that combines the original Sen digits
with localized units, such as `3회`, `4.0초`, `3回` and `4.0秒`. Only missing
characters use these fonts; digits keep their original font and material.
Keep Match Material Preset enabled so unit glyphs retain the value's outline.

## Font Assets and Validation

Licensed sources and pinned source URLs are in `Assets/FontDownload/Typography`.
`Tools > ProjectS > Typography > Create Missing Font Assets` generates missing
dynamic TMP assets, prewarms translation-table characters, and wires fallback
fonts for mixed-script player names. Existing atlas assets are retained.

The application manifest is `Docs/UiTypographyAudit/applied-roles.json`:
862 direct TMP definitions across 73 scene/prefab assets. Prefab instances also
inherit roles from their source assets. Unused vendor demos are outside the
game UI audit. Runtime factories assign roles explicitly rather than guessing
from object names.

`UiTypographyTests` checks the actual confirmation/skill-choice prefabs in
English, Korean and Japanese, cloned roles, mixed-script glyphs, matching
materials, and preservation of reward-number typography.

Text translation and font switching are handled separately:

- Text content is handled by Unity Localization string tables or code that calls `LocalizationSettings.StringDatabase`.
- Role styling is handled by `UiTextStyle`; legacy mapping and subtree refresh
  are handled by `LocalizedFontManager`.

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

For game labels that should keep their original font, use the Numeric role.
`LocalizedFontIgnore` still opts legacy, unassigned text out of font mapping.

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

For legacy original-font mappings, adding a language requires these steps:

1. Add a new item under `Locale Fonts` for each relevant mapping.
2. Set `Locale Code` to the Unity Localization code, such as `zh-Hans`.
3. Assign the language-specific TMP font asset.

For role-based UI, also add the language's title/body/label set to
`UiTypographyTheme` and its locale selection, then verify translated strings
against actual prefab bounds before release.

## Adding A New Font Mapping

To add another source font such as `Sen_Line_s_Orange SDF`:

1. Add a new item to `Original Font Mappings`.
2. Assign the source/default TMP font assets.
3. Add the needed `Locale Fonts` entries.
4. No code change is needed.

## Important Files

- `Assets/_Locale/LocalizedFontManager.cs`
- `Assets/_Locale/UiTextStyle.cs`
- `Assets/_Locale/UiTypographyTheme.cs`
- `Assets/Resources/UI/UiTypographyTheme.asset`
- `Assets/_Locale/LocalizedFontIgnore.cs`
- `Assets/Scripts/UI/SelectEvent/ChoiceSkillManager.cs`
- `Assets/Scripts/UI/SelectEvent/RandomSkillFrame.cs`
