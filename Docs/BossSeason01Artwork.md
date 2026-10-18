# 시즌 01 보스 입장 배경

현재 런타임에서는 [레이어 모션](BossSeason01Motion.md)을 적용한다. 아래 한 장짜리 이미지는 씬 편집용 표시와 모션을 끈 상태에 사용하며, 보스 화면을 열면 환경 배경·캐릭터·효과를 나누어 재생한다.

- 적용 에셋: `Assets/Art/Boss/Season01BattleBackground.png` (887 × 1774, 불투명 PNG)
- 생성 방식: 내장 `image_gen` 도구. 게임 내 Bos04와 영웅 원본 에셋을 디자인 참고로 사용했다.
- 적용 위치: `Main / BossStageEntry / Play_Stage_Select_5 / Background_05 / SeasonBattleArtwork`
- 기존 독립 보스 스프라이트와 장식 레이어는 이 화면에서 비활성화했다. 전투 몬스터 원본은 유지한다.
- 이미지 비율은 `AspectRatioFitter.EnvelopeParent`로 유지하고, 부모의 `RectMask2D`로 화면 밖을 자른다.
- 상단 제목·시간·점수 및 하단 영웅 선택·시작 버튼 공간을 고려해 전투 구도를 중앙에 배치했다.
- 타이머는 기존 `HorizontalLayoutGroup`이 TMP의 줄바꿈 없는 preferred size를 사용하고, `ContentSizeFitter`가 배경의 가로·세로 크기를 맞춘다. 언어 또는 남은 날짜가 바뀌어도 다시 계산된다.
- 타이머는 제목·점수판과 같은 중앙 앵커를 사용해 화면 비율이 바뀌어도 간격을 유지한다.

## 검증

검증: 실제 Main 씬의 보스 UI 계층에서 화면 표시용 컴포넌트와 에셋을 추출한 별도 Unity 프로젝트에서 585×1266, 720×1280, 540×1200 크기로 렌더링했다. 영어 날짜·마지막 1초·종료·미확인 4종을 각 화면 크기로 확인하고, 한국어·일본어 날짜·종료 문구까지 총 16개 네이티브 레이아웃 검사를 통과했다. 배경 비율·중앙 전투 장면·상하 UI 간격을 렌더 이미지로 점검했다. 런타임과 수정된 Editor 설치 코드도 별도 C# 컴파일로 확인했다. 실제 계정으로 전체 게임 실행을 검증한 것은 아니며, 미리보기의 영웅·룬·전투력은 저장된 씬 예시 값이다.

## 입력 참고 에셋

- 보스: `Assets/AssetDownloads/MonsterSprites/Bos04/Bos04-animation_00.png`
- 기사: `Assets/AssetDownloads/VerticalUI/GUI-VerticalCasual/ResourcesData/Sprites/Demo/Demo_Character/Character_01_1_l.png`
- 해적: `Assets/AssetDownloads/VerticalUI/GUI-VerticalCasual/ResourcesData/Sprites/Demo/Demo_Character/Character_05_l.png`
- 화염 영웅: `Assets/AssetDownloads/VerticalUI/GUI-VerticalCasual/ResourcesData/Sprites/Demo/Demo_Character/Character_08_l.png`

## 최초 생성 프롬프트

```text
Use case: stylized-concept
Asset type: production background illustration for the existing portrait mobile game's SEASON BOSS entry screen. Generate a new, unified hand-authored-looking battle illustration, portrait 1:2 aspect ratio (1024 x 2048 preferred). Full bleed opaque artwork, NO UI, NO text.
References: Image 1 is the exact seasonal boss character model/design reference. Image 2 is the blue armored cannon-knight hero design reference. Image 3 is the pirate barrel-cannon hero design reference. Image 4 is the flame-headed red cannon hero design reference. Redraw these characters naturally together in a new scene, do not paste the source sprites or make character cards.
Scene: ruined volcanic courtyard at dusk, a distant simple silhouette of a broken fortress, deep violet sky fading to muted warm terracotta stone and sparse glowing embers. Three small heroes team up to face the larger seasonal boss in a readable, energetic standoff.
Character fidelity: Boss has the reference's magenta-purple rounded floating body, ONE white eye, broad dark purple open mouth with salmon tongue, two short separated mitten-like pink arms and huge orange-red open-top cylindrical crown/cannon with a pale yellow elliptical rim and two small gold side studs. Preserve this instantly recognizable silhouette. No horns, no extra eyes or limbs. Heroes retain their unusual built-in cannon faces, not human faces. Blue knight has metal visor, red cannon snout and angular silver shield; orange wooden barrel pirate has green hat, one red eye, gray cannon snout, a hook and peg leg; flame-headed hero has a red poncho, yellow-orange fire head and red cannon snout. Exactly these three heroes and one boss.
Style: cohesive polished 2D game key art matching the reference sprites: confident dark plum ink outlines, crisp chunky silhouettes, selective cel-shaded forms, restrained hand-painted gouache texture on the environment, intentional asymmetric composition, clean readable shapes. Consistent perspective and lighting, limited purposeful detail. Not photorealistic, not shiny 3D, no generic AI airbrush glow, no noisy micro-detail or mushy anatomy.
Composition for real UI: top 0-32 percent must stay quiet, dark violet, low detail, suitable for white title, countdown and score overlay. Put the boss dominant in the midground at x50%, y43-49%, with its entire crown starting below y34% and body ending before y56%. Heroes in three-quarter rear/side poses at y57-66%, looking and aiming upward toward the boss, one on left and two on right, each silhouette clear and wholly above y69%. They form a visual triangle pointing to the boss. A small, crisp projectile arc or muzzle burst may connect the fight, without obscuring characters. All essential characters stay within middle 80% width, and within y34-68%. Bottom 29% is quiet dark stone/atmosphere reserved behind the existing opaque hero/START controls, with no essential subjects. Keep no straight horizon divider or blank panel; natural scene continues under UI.
Lighting: restrained warm orange rim light from lava against cool purple shadows, atmospheric depth, decisive focal contrast on the boss and heroes.
Constraints: no typography, no labels, no numbers, no logos, no watermark, no border, no phone frame, no UI widgets, no duplicated creatures, no human hero faces. The output is only a finished background game illustration.
```

## UI 공간을 위한 구도 수정

```text
Use case: precise-object-edit
Edit the provided game background illustration. Preserve its appealing crisp 2D character designs, palette, linework and volcanic fortress environment. Change ONLY the scale and composition to fit real mobile UI.
CRITICAL: All four complete characters must fit entirely within a compact horizontal battle band between 35% and 67% of the canvas height (measured from the top). Shrink the entire group substantially: the boss should be only about 22% of canvas height with crown top at y35%, feet/base y55%. The three heroes should each be about 11-13% of canvas height, at y53-66%, and are fully visible above y67%. Move the pirate up into line with the other two heroes. Move heroes inward away from edges. Their silhouettes should not overlap each other. They aim at and face the boss, with consistent built-in cannon anatomy. Keep exactly one boss and three heroes, no duplicated barrels or bodies.
The upper 34% is low-detail dark purple sky with only distant subtle fortress silhouettes, because title, timer and score are overlaid there by the app. Bottom 32% is only quiet dark volcanic ground, because the app places a large opaque control panel there. This layout is essential, even if the heroes look smaller than in the input. Treat the fight as a compact middle-distance scene, not a closeup poster.
Preserve portrait 1:2 aspect ratio. Full bleed. No UI, no text, no lettering, no borders, no watermark.
```

## 최종 해적 포신 수정

```text
Use case: precise-object-edit
Keep this finished portrait game background EXACTLY the same composition, character positions and sizes, dark top sky and empty bottom ground, boss, blue knight, fire hero, colors and style. Make one precise correction to the small ORANGE PIRATE HERO in the center foreground: it accidentally has two cannon muzzles, one round gray muzzle on its body facing the viewer and a second large raised tube above/behind its green hat. Redraw ONLY this pirate as a coherent three-quarter side/rear view aiming at the boss. It is ONE orange wooden barrel-bodied pirate with ONE integrated gray cannon muzzle aimed diagonally up toward the boss, ONE green pirate hat with yellow ornament, two short arms, one boot and one peg leg. Remove the extra forward-facing circular muzzle entirely and keep the wooden barrel body shape continuous. The existing black cannonball and muzzle burst should originate from its ONE upper-facing muzzle. No extra cannon anywhere. Preserve the pirate's current position, bounding size, expressive cartoon look, and do not move it lower. Leave all other pixels as close as possible to the reference. Output full-bleed opaque portrait artwork only, no text or UI.
```

## 짧은 세로 화면의 하단 UI를 위한 최종 구도 조정

```text
Use case: precise-object-edit
Refine ONLY the vertical spacing of the battle group in this exact portrait illustration to prevent the three heroes being hidden by game controls on shorter phones. Keep the artwork's character identities, colors, linework, one-muzzle pirate correction, and the current whole background.
Precise composition: keep the boss crown top at 34% of canvas height. Reduce the boss overall height by 10% so its body ends at 48%. Move all three heroes UP and make them about 10% smaller, so the very lowest boot/peg leg of every hero is at or above 60% of the canvas height, instead of the current 66%. All three heroes stand at the same general depth, facing the boss, entirely between y51% and y60%. Keep projectiles between their muzzles and the boss. This is a deliberately compact battle scene located in the middle of a tall background. From y62% to the bottom there should only be volcanic courtyard ground, no characters or essential action. Do not shift the boss upward into the upper title/score area, do not enlarge any character, do not invent extra barrels, hands or weapons. Preserve the quiet purple upper third.
Do not change aspect ratio (1:2), no text, no UI, no logos.
```
