# ProjectS 한국어 폰트 정책

2026-11-01 후속 사용자 지시: Main의 `Group_ResourceBar` 내부 재화 수량·에너지 회복 시간은 씬 원본 폰트·공유 머티리얼·크기·배치를 언어와 관계없이 유지한다. 해당 5개 그룹의 텍스트 14개에만 `UiTextStyle` 대신 `LocalizedFontIgnore`를 사용하며 실제 값 갱신은 유지한다. 다른 가격·타이머·Numeric에는 확대하지 않는다.

2026-11-01 후속 사용자 지시: 보상 획득 카드의 수령 수량(`ItemFrameData.count`)은 원본 씬·프리팹의 폰트·공유 머티리얼·자동 크기·배치를 모든 언어에서 유지한다. 수량 값은 Bind에서 계속 갱신한다. 해당 텍스트만 `UiTextStyle` 대신 `LocalizedFontIgnore`로 명시하며 제목·안내·상점 확률 행·다른 Numeric에 확대하지 않는다.

2026-11-01 사용자 후속 예외: 전투 HUD 런타임 레벨 `InGameTopSlider.lv`(`Text_LV`)는 한국어에서도 씬 원본 폰트·공유 머티리얼·배치를 유지한다. 이 필드만 `LocalizedFontIgnore`로 명시하고 `UiTextStyle`을 연결하지 않는다. 한국어 복원·격리 HUD 렌더 검사는 `Logs/RuntimeLevelFont/`에 기록했으며 실제 전투·실기기는 미검증이다.

작성일: 2026-10-31 · 상태: 한국어 UI 정책 적용 및 Unity 검증 완료

한국어 UI는 **꽉 찬 고딕 계열의 굵은 글자, 흰색을 기본으로 한 글자 면, 검정에 가까운 외곽선**을 공통 언어로 삼는다. 제목·버튼·일반 설명에 Gmarket Sans Bold를 사용하고, 긴 보조 설명과 약관에만 같은 계열의 Medium을 사용한다. 크기, 강조색, 정렬과 외곽선 강도로 정보의 위계를 만든다.

이 정책은 `ko/IMG_1266.PNG`부터 `IMG_1290.PNG`까지 히어로즈 크루 스크린샷 25장(각 1206 × 2622)을 바탕으로 설계했다. 스크린샷의 정확한 폰트명, TMP 수치, 엔진 구현은 확인되지 않았다. 아래 폰트 선택과 수치는 ProjectS용 제안이며, 참고 게임의 내부 설정을 식별한 값이 아니다. 영어와 일본어는 각 언어의 참고 자료 분석 후 별도로 설계한다.

## 1. 참고 화면에서 확인되는 규칙

| 항목 | 관찰 | ProjectS 적용 방향 |
| --- | --- | --- |
| 서체 인상 | 제목과 설명 모두 획이 두껍고 네모틀을 채우는 고딕 인상 | 일반 게임 UI의 주 서체를 한 계열로 통일 |
| 제목과 본문 | 제목만 별도의 장식 서체로 바뀌는 차이가 크지 않음 | 동일 Bold 안에서 크기와 배치로 구분 |
| 외곽선 | 버튼, 제목뿐 아니라 스킬 설명, 설정 항목, 우편 내용에도 어두운 외곽선이 보임 | 일반 본문에도 얇은 외곽선 제공 |
| 밝은 면 | 상점의 밝은 상품 카드에는 검은 글자도 사용됨 | 밝은 면 전용의 어두운 글자 변형 허용 |
| 강조색 | 가이드 제목은 노랑, 축복 이름은 청록, 등급은 등급색 | 의미를 가진 위치에만 강조색 적용 |
| 정렬 | 참고 화면은 중앙 안내와 왼쪽 본문을 함께 사용 | ProjectS는 짧은 독립 안내는 중앙, 스킬 선택 카드와 긴 설명은 왼쪽 정렬 |
| 숫자 | 타이머·수량·가격·확률이 충분한 크기와 외곽선을 가짐 | 한국어 UI의 숫자도 정책에 포함 |
| 밀도 | 작은 표·카드도 굵은 글자 유지, 중요한 내용은 면적을 확보 | 지나친 자동 축소보다 영역과 줄 수를 먼저 조정 |
| 장식 | 로고와 프로모션은 본문보다 큰 크기와 강한 강조 사용 | 브랜드 로고는 별도 아트, 일반 UI 정책과 구분 |

### 화면별 근거

| 파일 | 화면 | 분석에 사용한 특징 |
| --- | --- | --- |
| [IMG_1266.PNG](ko/IMG_1266.PNG) | 타이틀 | 로고의 장식성과 시작 안내의 위계 차이 |
| [IMG_1267.PNG](ko/IMG_1267.PNG) | 로딩 | 작은 상태 안내와 배경 대비 |
| [IMG_1268.PNG](ko/IMG_1268.PNG) | 튜토리얼 대화 | 이름표와 짧은 중앙 정렬 대사의 굵기·외곽선 |
| [IMG_1269.PNG](ko/IMG_1269.PNG) | 소환 안내 | 큰 행동 문구와 색으로 구분한 남은 횟수 |
| [IMG_1270.PNG](ko/IMG_1270.PNG) | 영웅 스킬 정보 | 제목·태그·두 줄 설명·수치의 관계 |
| [IMG_1271.PNG](ko/IMG_1271.PNG) | 전투 HUD | 웨이브, 타이머, 처치 수, 작은 전투 수치 |
| [IMG_1272.PNG](ko/IMG_1272.PNG) | 영웅 소환 | 획득 강조 제목과 하단 카드 수량·가격 |
| [IMG_1273.PNG](ko/IMG_1273.PNG) | 영웅 모집 | 리본 제목, 중앙 안내, 무료 강조, 부족한 수량의 색 |
| [IMG_1274.PNG](ko/IMG_1274.PNG) | 영웅 상세 | 항목명과 수치, 레벨별 효과, 문장 안의 이름 강조 |
| [IMG_1275.PNG](ko/IMG_1275.PNG) | 장비 튜토리얼 | 가로 안내 문구와 인벤토리의 작은 라벨 |
| [IMG_1276.PNG](ko/IMG_1276.PNG) | 아이템 정보 | 아이템명·분류·짧은 효과 문장의 위계 |
| [IMG_1277.PNG](ko/IMG_1277.PNG) | 상점 | 큰 상품 수량, 밝은 카드의 검은 글자, 짧은 설명 |
| [IMG_1278.PNG](ko/IMG_1278.PNG) | 왕관 정보 | 이름·레벨·진행 수치와 중앙 정렬 효과 설명 |
| [IMG_1279.PNG](ko/IMG_1279.PNG) | 전투 전체 UI | 한 화면의 다양한 수치와 조작 라벨의 일관성 |
| [IMG_1280.PNG](ko/IMG_1280.PNG) | 클리어 가이드 | 노란 소제목, 흰 설명문, 왼쪽 정렬, 카드별 여백 |
| [IMG_1281.PNG](ko/IMG_1281.PNG) | 확률표 | 등급색과 조밀한 수치 표, 작은 숫자의 외곽선 |
| [IMG_1282.PNG](ko/IMG_1282.PNG) | 전투 카운트다운 | 단일 숫자의 큰 크기와 강조색 |
| [IMG_1283.PNG](ko/IMG_1283.PNG) | 축복 선택 | 청록 이름·흰 본문·중앙 버튼, 열 사이의 일관된 크기 |
| [IMG_1284.PNG](ko/IMG_1284.PNG) | 스킬 상세 | 다단계 효과 수치의 제한적 색 강조 |
| [IMG_1285.PNG](ko/IMG_1285.PNG) | 일일 보상 | 작은 날짜 라벨, 보상 수량, 하단 획득 버튼 |
| [IMG_1286.PNG](ko/IMG_1286.PNG) | 기간 상품 | 판매 문구·가격·타이머와 작은 구매 안내의 위계 |
| [IMG_1287.PNG](ko/IMG_1287.PNG) | 첫 결제 혜택 | 큰 한 줄 핵심 문장과 작고 어두운 보조 안내 |
| [IMG_1288.PNG](ko/IMG_1288.PNG) | 설정 | 동일한 글자 인상으로 통일된 제목·항목·버튼 |
| [IMG_1289.PNG](ko/IMG_1289.PNG) | 우편함 | 반복 행 제목·노란 시간·보상 버튼의 고정된 위계 |
| [IMG_1290.PNG](ko/IMG_1290.PNG) | 재화 정보 | 종류·이름·중앙 아이콘·짧은 설명의 단계 |

## 2. 다운로드할 폰트

**권장 조합: Gmarket Sans Bold + Gmarket Sans Medium. Light는 이번 정책에서 사용하지 않는다.**

- [Gmarket 공식 배포 페이지](https://corp.gmarket.com/fonts/)
- [공식 TTF 압축 파일 다운로드](https://corp.gmarket.com/fonts/GmarketSansTTF.zip)

| 원본 파일 | 용도 | 만들 TMP 에셋 |
| --- | --- | --- |
| `GmarketSansTTFBold.ttf` | 제목, 소제목, 버튼, 일반 설명, 항목명, 한국어 UI 수치 | `GmarketSansTTFBold SDF.asset` |
| `GmarketSansTTFMedium.ttf` | 긴 약관, 긴 도움말, 보조 설명 | `GmarketSansTTFMedium SDF.asset` |

공식 안내는 한글 11,172자와 영문·특수문자 지원 및 SIL Open Font License에 따른 개인·기업의 영리·비영리 사용을 명시한다. 배포 파일에도 저작권 고지와 라이선스가 들어 있다. 게임에 폰트를 포함할 때 이 고지와 라이선스를 함께 보관한다. 출처: [Gmarket 공식 안내](https://corp.gmarket.com/fonts/).

공식 TTF의 문자표를 검사했으며, Bold는 현대 한글 11,172자와 이 문서에 동봉한 현재 문자 목록 465자를 모두 지원했다. 현재 문자 목록은 한국어 번역 테이블 25개의 774개 항목에서 모은 문자에 ASCII 및 기본 기호를 합친 결과다. 향후 추가 번역, 사용자 닉네임과 다른 언어까지 완전 지원한다는 뜻은 아니다.

### 선택 이유와 비교 범위

Gmarket Sans Bold는 꽉 찬 네모꼴과 충분한 획 두께를 제공하며, 같은 계열의 Medium으로 긴 설명의 밀도를 낮출 수 있다. 참고 화면의 정확한 원본 서체라는 의미는 아니다.

Gmarket과 LINE Seed 공식 TTF, 프로젝트에 있는 Paperlogy Black·Pretendard Black·Noto Sans KR ExtraBold·Cafe24 Ssurround를 같은 문장과 검은 외곽선으로 비교했다. Cafe24 Ssurround의 둥근 획 끝보다 Gmarket의 단단한 형태가 이번 방향에 어울린다고 판단했다. Paperlogy Black도 강한 제목 후보지만, 이번 제안은 일반 설명까지 같은 계열로 운영하는 Gmarket Bold/Medium 조합이다.

[서체 비교 이미지](Previews/KoreanFontComparison.png)는 실제 폰트 파일로 렌더링했다. 맨 위는 참고 화면의 제목을 잘라낸 이미지다. 후보들은 동일한 글자 크기로 렌더링했으므로 폰트마다 보이는 글자 높이가 다를 수 있다. Unity TMP에서 캡처한 결과는 아니며, 실제 외곽선과 줄바꿈은 TMP 적용 후 확인한다.

## 3. 역할별 크기와 표현

아래는 ProjectS Main 씬의 기준 해상도 **1170 × 2532**에 맞춘 초기값이다. 참고 이미지의 픽셀 높이를 TMP `fontSize`로 직접 옮긴 수치가 아니다. 실제 글자 높이와 여백을 비교하며 확정한다. 다른 Canvas는 자체 스케일 설정을 확인한 뒤 같은 시각적 위계를 맞춘다.

| 역할 | 초기 TMP 크기 | 서체 | 글자색 기본값 | 외곽선의 목표 두께 | 정렬 기본값 |
| --- | --- | --- | --- | --- | --- |
| 큰 결과·카운트다운 | 80, 상황별 72–96 | Bold | 흰색 또는 의미색 | 3–4 기준 캔버스 단위 | 중앙 |
| 창·화면 제목 | 60, 범위 56–68 | Bold | 흰색 | 약 3 | 중앙 |
| 카드·섹션 제목 | 44, 범위 40–48 | Bold | 흰색 또는 강조색 | 약 2 | 스킬 선택 카드명은 왼쪽, 그 외는 구조에 맞춤 |
| 행동 버튼 | 44, 범위 40–48 | Bold | 흰색 | 약 2–2.5 | 중앙 |
| 일반 설명·스킬 본문 | 36, 범위 34–40 | Bold | 흰색 | 약 1.5 | 짧은 독립 안내는 중앙, 긴 설명은 왼쪽 |
| 항목명·탭·짧은 상태 | 32, 범위 30–36 | Bold | 흰색 | 약 1–1.5 | 구조에 맞춤 |
| 긴 보조 설명·약관 | 28, 범위 26–30 | Medium | 밝은 보조색 또는 어두운 글자 | 0–1 | 긴 설명은 왼쪽, 독립 상태 안내는 중앙 |
| 일반 수량·가격·레벨 | 40, 역할별 32–48 | Bold | 흰색 또는 상태색 | 약 1.5–2 | 중앙 또는 오른쪽 |
| 주요 타이머 | 64, 범위 56–68 | Bold | 흰색 | 약 2.5–3 | 중앙 |
| 전투 피해·회복 수치 | 40에서 장면별 조정 | Bold | 피해·회복·치명타의 의미색 | 배경과 이동 중 판독성을 보며 조정 | 연출에 맞춤 |

외곽선 두께는 최종 화면에서 보이는 두께의 목표이며, TMP 머티리얼의 정규화된 `Outline Width` 값이 아니다. 아틀라스의 Sampling Point Size·Padding과 실제 표시 크기를 고려해 머티리얼을 조절한다. 전투 수치는 표시 개수와 겹침을 함께 검토한다.

### 색과 배경

- 기본 글자 면은 `#FFFFFF`, 외곽선은 검정에 가까운 `#151018`을 초기 색으로 삼는다.
- 보상·가이드의 핵심 강조는 `#FFCC33`, 스킬·축복 이름의 강조는 `#1ED8B4`, 부족·주의는 `#FF7272`를 시작점으로 삼는다. 이 색은 제안 팔레트이며 원본 이미지의 정확한 색 측정값이 아니다.
- 등급색과 피해·회복색은 게임에 이미 존재하는 의미 체계를 확인해 일관되게 연결한다. 같은 의미에 서로 다른 색을 임의로 부여하지 않는다.
- 밝은 카드의 작은 설명은 어두운 글자와 약한 외곽선 또는 무외곽선으로 표시할 수 있다. 어두운 글자 면에 두꺼운 검은 외곽선을 더하지 않는다.
- 한 문장 안에서는 이름·효과의 핵심어만 제한적으로 강조한다. 모든 숫자를 자동으로 색칠하지 않는다.
- 비활성 상태는 배경·테두리·글자색을 함께 조정하며, 글자만 과도하게 투명하게 만들지 않는다.

### 간격과 줄바꿈

- 자간은 기본 0에서 시작한다. 원본 폰트의 굵기를 사용하며 합성 Bold나 과도한 Face Dilate로 획을 부풀리지 않는다.
- 일반 설명은 행 높이를 글자 크기의 약 1.15–1.25배, 긴 도움말은 1.25–1.4배부터 비교한다. 이는 목표 행 높이 비율이며 TMP `lineSpacing`에 그대로 입력하는 값이 아니다.
- 제목·버튼·확인/완료 팝업·토스트·독립 상태 안내는 중앙 정렬한다. 스킬 선택 이벤트 카드의 스킬명과 설명, 긴 상세 설명과 효과 목록은 왼쪽 정렬한다. 항목명과 수치가 짝을 이루는 룬·영웅·스탯·확률표는 기존 열 정렬을 유지하며, 입력란과 HUD 타이머도 기능에 맞는 정렬을 보존한다. 텍스트 길이에 따라 실행 중 정렬을 자동 전환하지 않는다. 양끝 정렬은 기본으로 사용하지 않는다.
- 제목과 버튼은 한 줄을 우선한다. 카드명은 필요할 때 두 줄, 일반 설명은 영역을 확보해 여러 줄로 읽게 한다.
- `20%`, `4.0초`, `Lv.12` 같은 수치와 단위는 함께 읽히도록 줄바꿈을 제어한다. 한국어 어절 경계를 우선하고, 한 줄보다 긴 어절은 별도로 확인한다.
- 자동 축소는 예외적으로 허용한다. 제시한 역할 범위 아래로 계속 줄이지 않고, 영역 확장·줄 수 조절·스크롤·문구 정리를 먼저 검토한다. 같은 반복 카드·버튼은 공통 크기를 사용한다.
- 글자 영역에는 외곽선과 그림자 여백을 포함한다. 글자 면만 RectTransform 안에 들어오는 상태는 통과로 보지 않는다.

## 4. TMP 제작 안내

제작할 폰트 아틀라스는 **Bold와 Medium 두 종류**다. 제목용·본문용·버튼용으로 같은 Bold 아틀라스를 중복 생성하지 않는다. 표현 차이는 역할·언어·표면별 공유 머티리얼로 만든다.

### 권장 제작 순서

1. 공식 TTF 압축 파일에서 Bold와 Medium을 꺼내 `Assets/TextMesh Pro/Fonts/` 아래에 넣는다. 공식 원본과 저작권·라이선스 고지를 보관한다.
2. 각각의 TTF에서 `Create > TextMeshPro > Font Asset > SDF`로 생성한다. 프로젝트의 uGUI 패키지에서 이 경로는 Sampling Point Size 90, Padding 9의 Dynamic SDFAA 에셋을 만든다.
3. 생성한 에셋의 Atlas Population Mode를 **Dynamic**, Atlas Width/Height를 **2048 × 2048**, Multi Atlas Textures를 **활성화**한다. 원본 Source Font File 연결을 유지한다.
4. `GmarketSansTTFBold SDF.asset`, `GmarketSansTTFMedium SDF.asset` 이름으로 사용자가 제작한 위치인 `Assets/TextMesh Pro/Fonts/`에 보관한다. 해당 위치에서도 직접 참조로 사용할 수 있으므로 Resources로 옮길 필요가 없다.
5. 한국어 문장을 입력해 한글, 영문, 숫자와 기본 기호가 표시되는지 확인한다. 기존 프리팹 전체에 수동 할당할 필요는 없다. 정책 연결은 UiTypographyTheme과 UiTextStyle에서 수행한다.

현재 프로젝트 패키지의 생성 메뉴와 Dynamic 폰트 문서에 근거한 안내다. Dynamic 에셋은 실행 중 필요한 글리프를 추가할 수 있고 원본 폰트를 빌드에 포함하므로, TTF를 삭제하지 않는다. Padding은 외곽선이 표현될 공간을 제공한다. 원리 참고: [Unity Learn의 TMP 폰트 생성 안내](https://learn.unity.com/tutorial/textmesh-pro-font-asset-creation-1?version=2019.3).

### 미리 채울 문자

[KoreanTMPCharacters.txt](KoreanTMPCharacters.txt)에 현재 테이블에서 추출한 문자와 ASCII·기본 기호를 합친 465자의 목록을 준비했다. 끝의 줄바꿈은 문자 수에서 제외한다. 이는 현재 번역 문자의 시작 집합이며 사용자 닉네임 전체의 정적 문자집합은 아니다. 실행 중 추가되는 글리프는 Dynamic 다중 아틀라스를 사용한다.

미리 베이크하려면 이 파일을 Unity가 읽을 수 있는 `Assets` 아래로 복사해 Font Asset Creator의 `Characters from File`로 지정할 수 있다. 위의 Sampling 90·Padding 9·2048 설정으로 한 장에 전부 들어가지 않으면 글자 크기를 무리하게 낮추지 말고 Dynamic 에셋의 다중 아틀라스와 후속 예열 처리를 사용한다. Font Asset Creator의 수동 베이크만으로 모든 글자가 여러 장에 자동 저장된다고 가정하지 않는다.

사용자 제작 단계에서는 기본 SDF 머티리얼이면 충분하다. 적용 단계에서 제목·버튼·본문·밝은 면·전투 수치용 프리셋을 연결하고 화면에서 조절한다.

### 제작된 에셋 검수 결과

두 에셋은 `Assets/TextMesh Pro/Fonts/`에서 제자리 정비했다. 기존 에셋 GUID와 기본 머티리얼·첫 번째 아틀라스의 fileID를 유지했다. 원본 TTF 연결 및 Include Font Data도 정상이다.

| 설정 | 제작 직후 두 에셋 | 정비 후 두 에셋 |
| --- | --- | --- |
| Population Mode | Dynamic | Dynamic 유지 |
| 아틀라스 | 4096 × 4096, 1장씩 | 2048 × 2048, 2장씩 |
| Multi Atlas Textures | 꺼짐 | 켜짐 |
| Sampling Point Size | 60 | 90 |
| Padding / SDF Gradient Scale | 5 / 6 | 9 / 10 |
| 현재 문자 목록 포함 | 465자 중 369자 미포함, 한글 0자 | 465자 모두 포함 |
| 합성 Bold / Bold Spacing | 0.75 / 7 | 0 / 0 |
| Medium의 700 굵기 | 별도 서체 미지정 | 실제 Gmarket Bold 에셋 연결 |
| 빌드 시 Dynamic 데이터 초기화 | 꺼짐 | 꺼짐 유지, 미리 채운 문자 유지 |

두 폰트의 Alpha8 아틀라스 원본 데이터 합계는 32MiB에서 16MiB로 감소했다. 폰트 에셋은 계속 두 개이며, 다중 아틀라스는 각 폰트 내부의 텍스처 하위 에셋으로 추가된다. 현재 문자 목록을 모두 채운 뒤 대표 문장과 드문 한글을 실제 TMP로 렌더링했으며, 준비 단계에서는 각 에셋에 검증 문자를 포함해 469자가 저장되었다. 구현 후 추가된 글리프와 현재 설정은 [불변 조건 검증](Implementation/font-invariants.json)에 기록한다.

[검수 기록](KoreanTMPAssetAudit.json) · [Unity TMP 렌더링 확인 이미지](Previews/KoreanTMPAssetPreview.png)

확인 이미지는 폰트 에셋의 문자·기호·외곽선 렌더링 검증용이다. 최종 게임 화면의 역할별 크기와 머티리얼은 `UiTypographyTheme.asset` 및 아래 구현 기록을 기준으로 한다.

## 5. 현재 ProjectS 구조에서 바꿀 부분

아래의 기존 문제는 한국어 전용 역할·표면·크기·머티리얼 분기로 개선했다. 실제 구현과 검증 기록은 `Implementation/`에 보관한다.

| 기존 구조에서 확인한 점 | 적용한 개선 |
| --- | --- |
| `UiTypographyTheme`는 한국어 title/body/label 세 에셋만 구분 | 역할별 크기·머티리얼·보조 설명·표면 변형을 표현할 데이터 설계 |
| 한국어 title은 Cafe24, 현재 body/label 에셋은 모두 Noto Sans KR Bold | 선택한 Gmarket Bold/Medium을 연결하고 가이드의 기존 Medium 표기와 실제 설정도 정리 |
| `GetMaterial`은 본문 외곽선을 0으로 만들고 역할별 외곽선 값을 언어 공통으로 사용 | 한국어의 본문 외곽선과 표면별 규칙을 독립적으로 적용 |
| `UiTextStyle`은 본문의 줄 간격을 일괄 8로 설정 | 글자 크기와 문단 유형에 따른 행 높이 적용 |
| `Numeric`은 폰트·머티리얼·크기 적용을 모두 건너뜀 | 한국어 UI 수량·가격·타이머·단위와 전투 수치도 명시적 정책 대상으로 포함 |
| 일부 텍스트는 기존 크기와 Auto Size 최소값을 그대로 계승 | 역할별 기준과 허용 범위를 주고 초과 영역은 개별 조정 |
| 런타임 생성 UI와 원본 폰트 매핑이 함께 존재 | 역할 기반 정책을 우선하고 생성 직후 및 언어 전환에도 동일하게 적용 |

기존 적용 목록 `Docs/UiTypographyAudit/applied-roles.json`을 출발점으로 삼되, 최신 씬·프리팹·런타임 생성 텍스트를 다시 대조한다. 기존 문서에 기록된 개수를 최신 전체 조사 결과로 간주하지 않는다. 한국어 숫자의 영문 기호와 단위도 같은 계열로 맞추고, 혼합 언어 닉네임에 필요한 폴백은 별도로 검증한다. 한국어 변경이 영어·일본어 화면의 설정을 덮어쓰지 않도록 언어별 설정을 분리한다.

## 6. 적용 완료 판단 기준

1. 로비·상점·영웅·장비·룬·보상·우편·설정·확인창·전투 HUD·결과·로딩과 런타임 생성 UI를 한국어로 확인한다.
2. 같은 역할의 텍스트가 같은 계열, 크기 범위, 외곽선·색 규칙을 따르는지 본다.
3. 긴 실제 번역, 닉네임, 큰 수량, 소수·퍼센트·시간·한글 단위를 넣어 잘림·겹침·원치 않는 축소·부적절한 줄바꿈을 확인한다.
4. 초기 씬 진입, 팝업을 반복해서 열기, 한국어로 전환하기, 한국어 상태에서 씬을 이동하기, 생성된 UI를 모두 확인한다.
5. 아틀라스가 늘어난 뒤에도 머티리얼·외곽선·마스킹이 맞고 누락 글리프 경고가 없는지 확인한다.
6. 기준 해상도와 다른 화면 비율, 작은 모바일 표시 크기에서 판독성과 여백을 비교한다. 영어·일본어의 기존 동작도 회귀 확인한다.
7. 대표 화면의 적용 전후 캡처를 비교해 한국어 정책 수치와 필요한 예외를 확정하고 FontManagerGuide를 갱신한다.

## 7. 구현 확정 사항

- Title / SectionTitle / Body / Action / Label / Numeric의 기존 직렬화 번호를 유지하고,
  Caption / Display / Timer / CombatNumeric을 추가했다. 한국어는 Caption만 Medium이며 나머지는 Bold다.
- 한국어 본문에도 외곽선이 적용된다. TMP Outline Width는 Title .38, Section .28,
  Action .32, Body .20, Label .18, Numeric .24, Caption .08, Display .42, Timer .30,
  CombatNumeric .28이다. 밝은 면은 외곽선 0이다.
- 외곽선이 흰 글자 면을 깎는 것을 막기 위해 같은 값의 Face Dilate로 바깥 방향을 보정한다.
  이는 합성 Bold를 추가하려는 처리가 아니며, 기본 폰트 에셋의 Bold Style / Spacing은 0을 유지한다.
- 같은 역할 안에서 기존 시각적 위계를 허용 범위로 제한하고, 작성 당시 Canvas 배율을 보정한다.
  작은 반복 카드·탭은 Compact 최소 26을 사용한다. 월드 피해 텍스트는 기존 월드 단위를 보존한다.
- 수치·단위는 한 줄을 유지한다. 스킬 스탯의 항목명은 왼쪽, 현재 값과 증가 값은 오른쪽 위·아래로 나눠 배치한다.
  탐색 라벨의 영역을 확보하고, 레이아웃 그룹 때문에 높이가 음수가 되던 상점 타이머를 고쳤다.
- 한국어 상태에서 복제한 팝업도 원래 언어 설정을 복원하도록 적용 전/후 상태를 보관한다.
  생성 이후 변경된 상태색과 레이아웃은 보존하며 자동 축소의 계산 결과는 기준 크기로 흡수하지 않는다.
- Gmarket 두 에셋의 GUID와 아틀라스 설정을 유지한다. Font Builder와 확률표 설치 도구를 실행해도
  예전 한국어 서체로 되돌아가지 않는다. 이 절은 한국어 구현 당시 확정 기록이다.
  후속 영어·일본어 적용은 [다국어 구현 기록](MultilingualImplementation/ImplementationReport.md)을 참고한다.

[구현·검증 기록](Implementation/README.md) · [실제 적용 목록](Implementation/applied-korean-roles.json)

## 관련 자료

- [Gmarket 공식 폰트와 다운로드](https://corp.gmarket.com/fonts/)
- [LINE Seed 공식 소개와 다운로드](https://seed.line.me/index_kr.html) — 비교 후보
- [Unity Learn TMP 폰트 생성 안내](https://learn.unity.com/tutorial/textmesh-pro-font-asset-creation-1?version=2019.3)
- 프로젝트 설치본: `Library/PackageCache/com.unity.ugui@8ccc29d23a79/Editor/TMP/TMP_FontAsset_CreationMenu.cs`
- 프로젝트 설치본: `Library/PackageCache/com.unity.ugui@8ccc29d23a79/Documentation~/TextMeshPro/FontAssetsDynamicFonts.md`
- 기존 구조: `Assets/_Locale/UiTypographyTheme.cs`, `Assets/_Locale/UiTextStyle.cs`, `Assets/_Locale/LocalizedFontManager.cs`


2026-11-01 iOS 빌드 사전 검사 수정: 일일퀘스트 한국어 문구 `엘리트 몬스터 처치`의
U+C5D8(엘)이 미준비 상태였으므로 기존 Font Builder를 원본 Unity Editor에서 실행해 Gmarket
Bold/Medium 두 TMP에 해당 글리프만 추가했다. 새 폰트/TMP를 생성하지 않았고 GUID·원본 폰트·
아틀라스 설정·다국어 테마와 나머지 폰트 에셋을 작업 전 상태와 대조해 보존했다.
Localization Settings에는 Apple App Info를 등록해 iOS의 en/ja/ko 지역 정보를 생성한다. 앱 이름과
미사용 권한 설명은 기존 PlayerSettings 값을 유지한다. 참조 검증기는 등록된 Apple AppInfo의
정확한 6개 선택 필드가 모두 빈 경우만 허용한다. 부분 바인딩·없는 테이블/키·일반 UI의 빈 참조는
계속 오류다. 원본 Editor의 참조/포맷 회귀 검사 29/29, 전체 번역 2499개·참조 894개의 오류 0건,
ko/en/ja 실제 폰트 preflight 통과 및 iOS 내보내기 성공(48.67초·오류 0건)을 확인했다.
생성 Xcode Info.plist의 en/ja/ko와 `Project_S Dev` 이름을 검사했다. 별도 Addressables의
`ProfileValueReference: GetValue called with empty id` 경고 1건은 남아 있다. 이번 검증은 Unity의
Xcode 프로젝트 내보내기까지이며 Xcode 컴파일·서명·실기기·UI 화면/언어 왕복 검증은 포함하지 않는다.
기존 Xcode 출력 `ios41`은 보존하고 검증 출력은 `Temp/TypographyBuildFix-iOS`에 생성했다.
근거는 `Logs/TypographyBuildFix/verification.json`, `native-preflight.txt`, `player-build.txt`,
`ReferenceValidationTests.xml`, `localization-validation.json`, `asset-preservation.json`에 있다.


2026-11-01 Xcode 열기 후속 수정: Apple App Info 내보내기가 Unity 템플릿의 테스트용
`InfoPlist.strings` PBXVariantGroup을 앱에서도 재사용하면서 루트와 테스트 Supporting Files에
중복 소속시키고 en 참조도 중복 생성했다. Unity 내보내기 성공 후 Xcode 27.2가 프로젝트를 거부한
실제 원인이다. `ProjectSIosLocalizationProjectPostprocessor`가 Localization 후처리 뒤(order 1000)
앱용 SOURCE_ROOT의 en/ja/ko 파일과 기존 테스트용 상대 경로 en 파일을 별도 variant group으로
분리하고 앱 resources 참조만 갱신한다. 서명·타깃·테스트 리소스 설정은 보존하며 반복 적용은 동일한
결과를 유지한다. 현재 ios41을 백업 후 복구했고 재빌드(25.00초·오류 0건)에도 자동 적용을 확인했다.
기존·신규 프로젝트 모두 `xcodebuild -list -json`이 통과했으며 중복 부모 연결 0건, 관련 회귀 3/3이다.
Xcode 컴파일·서명·실기기와 언어별 게임 UI 화면은 이번 검증에 포함하지 않는다. 이전 기록의
Unity 내보내기 성공은 Xcode 프로젝트 읽기 검증을 포함하지 않았으며 이 후속 검사로 보완했다.
근거와 원본 백업은 `Logs/IosLocalizationGroupFix/`에 있다.
