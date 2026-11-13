# 메시지 코드와 로컬 번역 전환

2026-11-14 후속 작업으로 관리자 우편에 자주 쓰는 안내를 추가했다. 실제 배포와 검증 상태는 [서버 검증 수정 보고서](Reports/ServerValidationFix-2026-11-14.md)를, 변경 전 조사 결과는 [서버 검증 조사](Reports/ServerValidationAudit-2026-11-14.md)를 참고한다.

## 게임 프로토콜

새 클라이언트는 `X-ProjectS-Text-Protocol: keys-v1`을 보낸다. 서버의 고정 안내는 언어별 문구 대신 코드와 필요한 수치만 반환하고, `RemoteLocalizedText`가 코드를 기존 Unity Localization String Table 키로 해석한다. 언어 선택과 fallback, 숫자 포맷은 다른 UI와 같은 `ProjectSLocalization` 경로를 쓴다. 테이블이 초기화되기 전에는 같은 테이블로 만든 로컬 snapshot을 사용한다.

| 서버 코드 | 로컬 테이블/키 | 값 |
| --- | --- | --- |
| `MAIL_DEFAULT_TITLE`, `MAIL_DEFAULT_BODY` | `RuntimeUI/mail.default_title`, `RuntimeUI/mail.default_body` | 없음 |
| `MAIL_GIFT_THANKS` | `RuntimeUI/mail.message_gift_thanks` | 없음 |
| `MAIL_EVENT_GIFT` | `RuntimeUI/mail.message_event_gift` | 없음 |
| `MAIL_MAINTENANCE_GIFT` | `RuntimeUI/mail.message_maintenance_gift` | 없음 |
| `MAIL_COMPENSATION` | `RuntimeUI/mail.message_compensation` | 없음 |
| `BOSS_SEASON_REWARD_TITLE` | `RuntimeUI/mail.boss_reward_title` | `seasonNumber` |
| `BOSS_SEASON_REWARD_BODY` | `RuntimeUI/mail.boss_reward_body` | `rank`, `tier` |
| `SERVICE_MAINTENANCE`, `SERVICE_READ_ONLY`, `SERVICE_UPDATE_REQUIRED` | `ButtomUI/system.service.*.message` | 없음 |

서버는 `MAIL_` 접두사가 있는 메시지 코드의 형식과 길이만 검사한다. 게임은 코드를 소문자로 바꿔 `RuntimeUI/mail.message_…` 키를 조회하며, 클라이언트에 없는 코드는 그대로 노출하지 않고 기본 보상 제목을 표시한다. 서비스 안내는 기존 상태별 기본 문구를 표시한다. 코드에 필요한 수치가 없거나 잘못된 과거 보스 우편은 호환 문구 경로로 보낸다.

프로필 `languageCode`는 서버에서 출시 목록과 비교하지 않는다. 빈 값은 기존 저장값을 유지하며, 값이 있으면 길이 제한과 ASCII locale 태그 형식만 검사해 그대로 보관한다. 장래의 언어도 서버 언어 계약 파일을 갱신하지 않고 저장할 수 있다. 관리자 우편 아이템 이름은 운영 화면용 기존 목록이며 게임은 보상 ID를 기존 `RewardItemData`에서 현지화한다. 신규 클라이언트 언어를 추가해도 관리자 표시 자료 동기화나 서버 배포가 필요하지 않다.

## 호환 및 이관

- 새 클라이언트는 코드 응답과 기존 `ko`/`en`/`ja` 및 `entries` 응답을 모두 읽는다. 기존 서버는 새 헤더를 무시하고 예전 응답을 계속 보낼 수 있다.
- 기존 클라이언트에는 원래 응답을 유지한다. 새 기본 우편은 이 구형 앱을 위해 기존 세 언어의 호환 문구도 저장하지만, `keys-v1` 클라이언트에는 코드만 보낸다. 새 보스 보상도 이전 앱에 필요한 기존 문구를 보존한다.
- **과거 운영자가 직접 작성한 공지·우편과 구형 보스 우편은 자동으로 코드화할 수 없다.** 내용이 사라지지 않도록 새 클라이언트에도 기존 문구를 전달하는 예외가 남는다. 사용 중인 과거 데이터의 분류·종료 또는 각 문구의 로컬 테이블 이관과 검증이 끝나기 전에는 모든 응답이 코드뿐이라고 주장하지 않는다.
- 관리자 화면에서 기본 보상, 감사 선물, 이벤트 선물, 점검 보상, 불편 보상 안내 코드를 선택한다. 현재 우편 행에서 제목만 볼 수 있으므로 새 문구는 완결된 한 문장으로 제목과 본문에 같은 코드를 사용한다. 임의 제목·본문 입력은 제공하지 않는다. `keys-v1` 이전 앱에는 호환용 기본 안내가 표시된다. 코드 프로토콜을 사용하지만 새 문구를 모르는 중간 버전 앱의 표시 결과는 해당 빌드에 따라 별도 확인해야 한다. 기존 공지는 그대로 유지하거나 게임의 기본 공지로 전환할 수 있다. 구형 관리자 API 요청은 과거 요청 및 멱등 재시도를 위해 계속 수용한다.
- 기존 다국어 우편 재시도는 저장된 우편 값과 비교해 같은 내용임을 증명할 수 있는 경우 이전 확장 해시를 인식한다. 증명할 수 없거나 다른 내용에 같은 요청 ID를 재사용하면 계속 충돌한다.

새 문구 종류를 추가할 때는 먼저 모든 출시 언어의 Unity String Table과 코드 매핑을 준비하고, 해당 클라이언트가 설치되기 전에는 그 코드만 필요한 데이터를 발송하지 않는다. 임의의 새로운 운영 문구는 코드만으로 생성할 수 없으므로 미리 번역된 템플릿과 앱 콘텐츠 배포가 필요하다. 사용자 닉네임 등 고정 문구가 아닌 실제 데이터는 별도로 취급한다.

## 배포 시 확인

도메인 레이어의 `project_s_locale_code.py`, 게임 Lambda, 관리자 API를 함께 배포해야 이 프로토콜과 언어 독립 저장이 실제로 작동한다. 게임과 관리자에 호환 레이어를 먼저 적용하고 함수 코드를 바꾼 뒤 새 관리자 화면을 배포한다. 이후 클라이언트 언어를 추가할 때 서버의 언어 계약을 다시 배포하는 단계는 없다. 개발 서버에서는 코드 응답, 이전 응답과 우편 재시도를 확인했다. live 환경에는 적용하거나 검증하지 않았다.

언어별 프리팹 크기·글리프 검증, Unity Editor 회귀와 실제 기기/온라인 검증은 별도로 기록한다. 코드 조회는 우편 Bind·언어 변경 시 실행하고, 초 단위 남은 시간 갱신은 기존 숫자 갱신 경로만 사용한다.

## 로컬 검증 결과

- Unity 원본 Editor Edit Mode 회귀 116/116 통과: `Logs/LocalizationRegressionFix/code-final-editor-116.xml`. 11개 언어의 실제 우편 행에 기본 보상과 시즌 12·999 보상을 바인딩하고 제목의 글리프, 텍스트 영역, 남은 시간·수령 버튼과의 겹침을 검사했다.
- Unity Editor Play Mode에서 실제 우편 프리팹의 11개 언어 왕복 2회와 콜백을 검사했다. `Logs/LocalizationRegressionFix/code-mail-playmode-cache-final.xml` 및 `Logs/AdditionalLanguages/code-mail-screens/`의 11개 캡처에 실제 보상 아이콘과 버튼을 사용했다. 세로 Game View 한 해상도의 격리 화면이며 전체 우편 동선과 실기기 검증은 아니다.
- Unity Localization 검증은 11 Locale, 27개 컬렉션, 1,003개 키, 11,033개 번역에 오류 0건·기존 경고 52건이다: `Logs/LocalizationRegressionFix/code-localization-data-final.json`.
- 서비스 코드 1,000회 반복 조회의 Editor 관리 힙 할당이 4KiB 미만인 것을 검사했다. 이는 격리된 캐시 검사이며 실제 기기 메모리·전체 프레임 성능 측정은 아니다. 우편 시간 갱신 경로에는 메시지 코드 조회를 넣지 않았다.
- 로컬 Python 테스트에서 게임/관리 프로필의 장래 언어 코드, 구형 및 코드 우편, 서비스 제어, 구형 요청 재시도, 도메인 패키지와 관리자 보상 목록 동기화를 검증했다. 관리자 Vitest 35/35와 공지 전환·기본 우편 발송의 Playwright 모의 API 검사 2/2, TypeScript·프런트엔드 빌드 및 관리자 API 패키징이 통과했다. 보스 시즌 회귀 42/42와 관리자 프로필 수정 25/25도 통과했다.
- 2026-11-14 새 안내 4종은 실제 Unity 우편 프리팹을 사용한 11개 언어 글리프·겹침 검사를 통과했고, Play Mode에서 언어를 두 번 왕복하며 44개 화면을 캡처했다. 기존 보스 보상 제목 11개 화면도 같은 테스트에 포함했다. 필요한 글리프만 기존 한국어 Gmarket Bold와 일본어 Noto Bold TMP 아틀라스에 추가했으며 GUID와 아틀라스 수는 유지했다. Main 씬, NotoSansKR Bold 및 한국어 자동 TMP는 이 후속 작업 전후 동일하다. 검사는 격리 프리팹의 단일 Editor 해상도이며 실제 iOS/Android 기기, 온라인 전체 UI 동선 및 원어민 전수 검수는 아니다.
