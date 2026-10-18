# 시즌 01 보스 입장 화면 모션

## 적용

`Main/BossStageEntry`에 `BossStageEntryMotion`을 연결했다. 기존 한 장짜리 그림은 씬 편집과 모션을 끈 상태의 표시용으로 유지하며, 화면을 열면 환경 배경과 분리된 캐릭터를 조합한다. 전투 진행, 점수, 시즌 시간, 서버 요청 로직은 이 컴포넌트에서 다루지 않는다.

- 환경: `Assets/Art/Boss/Season01BattleEnvironment.png`
- 캐릭터 아틀라스: `Assets/Art/Boss/Season01BattleCharacters.png`
- 런타임: `Assets/Scripts/Stage/Boss/BossStageEntryMotion.cs`
- 생성 방식: 내장 `image_gen`. 기존 `Season01BattleBackground.png`를 기준으로 환경 복원 및 투명 아틀라스를 생성했다. 생성 PNG를 그대로 보관하고 Unity Sprite Importer에서 보스·기사·해적·화염 영웅을 나눠 사용한다.

## 재생

6.6초 주기로 기사가 0.95초, 해적이 2.8초, 화염 영웅이 4.65초에 공격한다. 발사 반동·포구 섬광·발사체·잔광·명중 섬광·보스 반응이 연결된다. 보스는 부유하며 미세하게 몸을 늘였다 줄이고, 영웅들은 서로 다른 호흡 타이밍을 가진다. 불씨 18개와 용암 조명은 주기 경계에서 위치나 밝기가 튀지 않도록 맞췄다.

진입 시 배경은 어두운 바탕 위로 나타나고, 제목·타이머·점수·하단 패널은 짧은 시차를 두고 나타난다. 진입 전체 길이는 0.65초다. 별도의 대기 화면이나 입력 잠금은 추가하지 않는다.

DOTween의 unscaled update를 사용해 `Time.timeScale == 0`에서도 재생한다. 화면을 닫거나 파괴할 때 소유한 두 Tween을 종료하고 UI 위치·투명도·원본 그림을 복원한다. 재진입 시 만들어 둔 레이어를 재사용한다. 효과 이미지에는 raycast를 사용하지 않고, 효과용 하위 Canvas에는 GraphicRaycaster를 붙이지 않는다.

모든 캐릭터와 효과는 기존 배경 Image의 실제 맞춤 크기를 기준으로 배치한다. 기존 AspectRatioFitter와 RectMask2D 안에서 같은 좌표계를 사용하므로 화면 비율이 달라져도 포구·발사체·보스 위치가 맞는다. 보스의 최고 부유 위치에 점수판 여백을 둔다.

## 검증

[Unity 렌더 미리보기 영상](Previews/BossSeason01Motion.mp4): 진입 연출과 한 주기의 교대 공격을 담았다.

검증: 수정 런타임 소스의 별도 C# 컴파일을 통과했다. 실제 Unity Play Mode에서 기존 첫 진입 검사 3개와 모션 검사 4개, 총 7개가 통과했다. Main 씬의 실제 UI 계층·에셋·모션 컴포넌트를 추출한 별도 Unity 프로젝트에서 585×1266, 720×1280, 540×1200 화면의 대기·공격·피격 장면을 확인했다. 실제 계정으로 전체 게임을 플레이한 검증은 아니며, 영상의 하단 영웅·룬·전투력은 저장된 씬 예시 값이다.

## 이미지 생성 프롬프트

### 환경 배경

```text
Use case: precise-object-edit
Asset type: clean background plate for a layered animated mobile game illustration.
Edit the supplied illustration in place. Remove the floating pink/orange boss, all three foreground heroes, every blue or orange projectile streak, the black cannonball and every muzzle flash. Reconstruct the volcanic courtyard and fortress scenery behind them so no trace or silhouette of a character or projectile remains. The floating boss was at the center, and the heroes were at the lower middle. Remove their cast shadows too. Keep the large scenic lava eruption behind the boss as environmental light, but remove detached large rocks suspended in midair so animation will not look frozen.
Preserve the exact portrait 1:2 framing, the quiet dark purple upper third for UI, the fortress silhouettes, painted lava-lit paving, orange atmospheric clouds and foreground dark rocks. Match the same hand-painted and crisp 2D game style and palette. Make the reconstruction blend naturally; no blurred patches. No characters anywhere. No objects resembling the boss crown or hero silhouettes. No UI, no text, no watermark. Opaque full-bleed background only.
```

### 투명 캐릭터 아틀라스

```text
Use case: background-extraction
Asset type: ONE production 2D game character sprite atlas, 1024x1024 square, genuine transparent alpha background.
Extract/redraw the FOUR characters from the supplied illustration into a clean evenly spaced 2x2 atlas. Preserve their exact visual identities, colors, outlines and distinctive faces from the reference. NO environment or ground, NO cast shadows, NO projectile trails, NO cannonballs, NO muzzle flashes, NO labels or borders. Transparent padding of at least 35 pixels around each character. Each character entirely contained in its own 512x512 quadrant, centered and filling about 75% of that quadrant. No overlapping quadrants. Consistent crisp 2D game painting, clean anti-aliased silhouettes, no white/gray matte.
TOP LEFT: the entire floating single-eyed magenta boss with both pink mitten arms, orange open-top cylindrical crown with cream elliptical rim, gold side studs, purple open mouth and salmon tongue. Front view, exactly as in illustration. Include all arms/crown, no clipped edges.
TOP RIGHT: the small blue armored cannon knight, metal visor, glowing red eye, red cannon snout, pale silver shield, blue tied cloth, both feet, seen in the same dynamic three-quarter stance from the illustration. Facing diagonally up-right toward a boss. All parts connected and no duplicate weapon.
BOTTOM LEFT: the orange wooden barrel pirate with green hat and yellow ornament, arms, metal barrel hoops, one boot and peg leg. Same three-quarter REAR view as illustration, facing diagonally up-left toward the boss, ONE integrated gray cannon barrel pointing up-left, no second muzzle on its back. Keep the whole figure.
BOTTOM RIGHT: the red-poncho flame-headed cannon hero from the illustration, yellow-orange flame head with one white glowing eye, red cannon muzzle pointing diagonally up-left, belt, brown gloves and dark boots. Same pose and perspective. Flame is part of silhouette, no extra fireball.
This is a transparent animation-ready sprite sheet, not a new scene. Exactly four isolated characters, one per quadrant. Preserve coherent hands, feet, weapons and reference style.
```
