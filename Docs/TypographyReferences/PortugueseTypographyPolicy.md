# 포르투갈·브라질 포르투갈어 UI 정책

대상은 `pt-PT`, `pt-BR`이며 두 Locale의 번역·타이포그래피 프로필·화면 보정·검수 결과를 독립 관리한다. 공통 규칙은 `MultilingualTypographyPolicy.md`를 따른다. 구현 근거와 검증 범위는 `Docs/Reports/PortugueseLocalizationImplementation-2026-11-07.md`에 기록한다. 지역 원어민 검수와 실제 모바일 출시 검증은 별도 완료 조건이다.

## 서체와 역할

기존 Sen Medium 500, Bold 700, ExtraBold 800 원본 및 TMP GUID를 재사용한다. 지역별 TMP를 복제하지 않는다. `UiTypographyTheme.localeProfiles`에는 두 프로필이 각각 존재하고 같은 폰트 에셋만 참조한다.

| 역할 | 실제 굵기 |
| --- | --- |
| Title / SectionTitle / Action / Display / Timer / CombatNumeric | Sen ExtraBold 800 |
| Body / Label / Numeric | Sen Bold 700 |
| Caption | Sen Medium 500 |

기본 역할 크기와 행 메트릭은 Sen을 사용하는 공통 출발값을 쓰되 화면 보정은 각 Locale의 `localeOverrides`에 기록한다. 영어의 화면 보정 배열이나 한국어 열 비율을 일괄 복사하지 않는다. 설정의 지역 이름은 `pickerLabel`로 두 줄을 명시하고 국기는 기존 PT/BR Sprite의 비율을 보존한다. 스킬 속성은 이름과 숫자 열을 함께 보정한다. 상점 확률표의 긴 아이템명은 행 소유자의 지역별 높이로 처리한다.

재화 바, 전투 피해 숫자, 전투 HUD 런타임 레벨, 보상 카드 수량의 기존 원본 유지 예외를 그대로 따른다. 다른 Numeric으로 예외를 확대하지 않는다.

## 번역과 지역 표기

원본은 27개 String Table Collection의 두 지역 테이블이다. Shared Data GUID·Entry ID·인자·Smart flag·Rich Text 태그를 유지한다. 동일한 번역이 자연스러우면 같은 문구를 각각의 테이블에 기록한다. 영문 fallback은 번역 완료를 대신하지 않는다.

| 개념 | pt-PT | pt-BR |
| --- | --- | --- |
| 화면 / 연결 / 저장 | ecrã / ligação / guardar | tela / conexão / salvar |
| 설정 제목 | Definições | Configurações |
| 로비의 작은 설정 버튼 | Opções | Opções |
| 보너스 / 확률 / 탭 | bónus / probabilidade / separador | bônus / chance / aba |
| 명령형 | Toca, escolhe, verifica | Toque, escolha, confira |
| 로비 / 웨이브 | átrio / vaga | saguão / onda |
| 영웅 / 스킬 / 룬 / 스탯 | herói / habilidade / runa / atributo | herói / habilidade / runa / atributo |
| 공격 / 치명타 / 재사용 시간 | ATQ / crítico / recarga | ATQ / crítico / recarga |
| Disco Ball | Bola de discoteca | Globo de discoteca |
| HP / EXP / 레벨 | PV / EXP / Nv. | PV / EXP / Nv. |

Moki, Dunk, Funky, Igni, Cannon, Teco, Suri, Pico와 Shuriken은 고유명 표기를 유지한다. 숫자·시간 단위만 있는 키와 고유명은 영문과 같을 수 있다. 이 문서는 구현 용어집이며 지역 원어민의 승인 기록을 대신하지 않는다.

## 지역 포맷과 복수형

화면 숫자와 날짜는 `ProjectSLocalization.CultureFor(code)`를 전달한다. 저장·서명·통신·CSV용 불변 포맷과 스토어가 제공하는 실제 결제 가격은 기존 계약을 유지한다. 언어로 결제 통화를 결정하지 않는다.

`ProjectSRegionalPluralFormatter`를 Unity String Database와 초기 snapshot formatter 양쪽에 사용한다. Unity 1.5.11의 두 글자 언어 축약을 피하고 포르투갈어 지역을 보존한다. 다른 언어·사용자 지정 plural provider·명시적 다른 언어 옵션은 기존 처리를 유지한다.

- 두 분기: `one|other` — `many`는 마지막 분기로 합친다.
- 세 분기: `one|many|other` — CLDR의 일반 cardinal 숫자에 대응한다.
- `pt-BR`: 정수 부분이 0 또는 1이면 `one`이다.
- `pt-PT`: 소수 자릿수가 없는 정수 1만 `one`이다.
- 소수 자릿수가 없는 0 이외의 백만 배수는 `many`이다. compact exponent 표기 전용 규칙은 지원 선언하지 않는다.
- 표시상 소수 0이 중요하면 `1m`과 `1.0m`을 구분해 전달한다. 문자열로 포맷한 뒤 숫자의 표시 자릿수를 역추정하지 않는다.

규칙 출처: [Unicode CLDR 49](https://www.unicode.org/cldr/charts/49/supplemental/language_plural_rules.html). 정책 변경 시 0·1·2·1.0·1.5·큰 수·음수와 Unity/snapshot 결과를 함께 검사한다.

## 폰트 준비와 출시 검사

Font Builder는 실제 번역과 지역 숫자·날짜 포맷에서 생성되는 문자를 기존 에셋에 추가한다. NBSP U+00A0은 기존 Sen이 지원한다. U+202F는 원본에서 지원하지 않으므로 새 포맷이나 번역에 들어오면 별도 해결해야 한다. 현재 번역은 NFC 문자열이다.

Development 단계는 선택한 Locale 에셋에 `Prepare Selected Locale`을 실행해 준비할 수 있다. 이 도구는 출시 상태를 바꾸지 않는다. 실제 선택 화면과 초기 snapshot은 출시 후보 데이터에서 검사한다.

다섯 Locale의 20방향 전환, 비활성/재활성, 복제·풀링·씬 이동, 프로필 선호 저장, 열린 시스템 안내, Numeric과 실제 소유자 Bind를 구분해 검사한다. Editor 격리 렌더, Play Mode, Addressables/iOS export, Xcode 읽기, 실제 기기·온라인 환경·언어 검수의 결과를 합쳐서 하나의 통과로 쓰지 않는다.
