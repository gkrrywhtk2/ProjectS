# 포르투갈·브라질 포르투갈어 구현 및 검증

작업 시작: 2026-11-07 KST · 검증 완료: 2026-11-08 KST · 대상: `pt-PT`, `pt-BR` · 상태: 로컬 출시 후보, 운영 배포 전

## 구현 결과

두 지역을 독립 Locale로 구현했다. 기존 27개 컬렉션에 54개 테이블을 추가하고 각 지역 991키, 총 1,982개 번역을 채웠다. 전체는 5 Locale·135 String Table·4,955개 번역이다. Shared Data GUID와 Entry ID를 유지했으며 한국어·영어·일본어의 번역 및 Shared Data 파일은 이번 작업 시작 시점과 바이트가 같다.

카탈로그의 두 지역은 이 작업 공간에서 `Released`인 출시 후보 데이터다. 실제 서비스·스토어에 배포했다는 뜻은 아니다. `pt`는 명시적으로 `pt-BR`의 별칭이며 `pt-PT`와 `pt-BR`는 서로의 별칭이 아니다. 저장한 지역 선호를 계정 국가나 결제 통화로 덮어쓰지 않는다. 초기 선택 순서는 기존 명령행 → 저장 선호 → 영어 기본값을 유지한다.

원본과 TMP는 기존 Sen 500/700/800을 공유한다. 새 TTF나 지역별 TMP를 만들거나 내려받지 않았다. 두 프로필과 화면 보정은 독립 데이터다. 역할별 굵기·용어집·지역별 숫자/복수 규칙은 [포르투갈어 정책](/Users/kimseungki/Unity/ProjectS/Docs/TypographyReferences/PortugueseTypographyPolicy.md)에 기록했다.

## 공통 구조와 지역별 데이터

| 범위 | 구현 |
| --- | --- |
| 언어 등록 | Locale 2개, 카탈로그 항목·fallback·별칭, Addressables Locale 및 테이블 그룹 |
| 번역 | 27컬렉션 전체, 각 지역 991키, 인자·Smart flag·태그 유지 |
| 타이포그래피 | 기존 Sen 참조를 공유하는 독립 프로필, 필요한 화면만 localeOverrides |
| 폰트 준비 | 실제 번역과 동적 숫자·날짜 문자 수집, Development Locale 명시 준비 메뉴 |
| 지역 포맷 | 표시 숫자의 CultureInfo 전달, 저장·서명·통신 포맷 및 스토어 가격 문자열 보존 |
| 복수형 | Unity String Database와 초기 snapshot에 같은 지역 보존 formatter 적용 |
| 언어 선택 | 기존 세 행 보존, 출시 카탈로그에서 누락 행 생성, native TMP 두 줄 표시·기존 PT/BR 국기 |
| 확장 목록 | 8항목 배치, 표시 높이를 초과하는 14항목 스크롤·마스크·터치 슬롯 검사 |
| 서버/관리자 | 5언어 계약·기본 우편·보상 이름 생성, 언어별 신규 DTO 필드 없이 entries 사용 |
| 호환성 | 기존 ko/en/ja 응답 필드 유지, 기존 우편 재시도 해시와 서비스 요청 정규화 보존 |

설정 제목·긴 언어 이름·작은 로비 라벨·우편 수령 버튼·룬 융합·보상 제목·상점 상품명·스킬 속성 열·확률표를 실제 문구로 보정했다. 확률표는 행 소유자가 지역별 높이를 관리하고, 이름 영역도 두 줄 높이를 확보한다. 무료 가격의 SDF 외곽선 여백은 해당 지역의 inlineTextPadding으로 지정한다. 기존 세 언어의 보정값을 일괄 복사하거나 전체 글자를 축소하지 않았다.

늦게 도착하는 번역 이벤트가 설정의 두 줄 지역 이름을 한 줄로 덮어쓰는 문제는 `settings.currentLanguage` 번역과 카탈로그 표시 계약을 일치시켜 수정했다. 새 목록 라벨은 선택 배경에서 밝게, 흰 배경에서 어둡게 표시한다.

우편 보상 이름 내보내기에 남아 있던 고정 ko/en/ja 필드도 사전 형태로 바꿨다. 49개 실제 보상 이름을 5개 출시 언어로 내보내며 서버·관리자 생성 자료를 동기화했다. 과거 세 언어 요청을 재시도할 때 언어 추가만으로 멱등 해시가 달라지지 않도록 호환 경계를 유지했다. 명시적으로 추가한 지역 번역의 변경은 새 해시에 반영한다.

## 기존 언어와 에셋 보존

- 작업 시작 상태 254개 파일을 `Logs/PortugueseLocalization/initial-working-state.zip`으로 보관했다. 이전 작업의 변경은 되돌리지 않았다.
- 기존 3개 프로필은 직렬화 데이터 비교가 동일하다. 기존 번역·Shared Data·Entry ID도 보존했다.
- Sen 세 TMP에 필요한 24개 문자를 추가했다. NBSP, 포르투갈어 악센트, º, €가 포함된다. 기존 글리프 정의·좌표 변경은 0건이다.
- 숫자 포맷 문자 수집을 보완하면서 일본어 세 TMP에는 실제 문화권 통화 기호 `￥`를 준비했다. 기존 글리프는 바꾸지 않았다.
- 기존 한국어 fallback의 동적 캐시에는 새 언어 이름에 쓰이는 악센트 5자가 추가됐다. 기존 글리프·머티리얼·레이아웃은 그대로다.
- 폰트 원본·굵기·GUID·fallback·공유 머티리얼 연결을 보존했다. 지역별 중복 TMP나 역할별 아틀라스를 생성하지 않았다.
- 재화 바 14개 텍스트, 피해 숫자 2개 프리팹, 플레이어 런타임 레벨, 보상 카드 수량의 원본 유지 예외를 확대하거나 변경하지 않았다.

보존 근거: [번역·키](/Users/kimseungki/Unity/ProjectS/Docs/Reports/PortugueseLocalizationImplementation-2026-11-07/preservation.json), [프로필·글리프](/Users/kimseungki/Unity/ProjectS/Docs/Reports/PortugueseLocalizationImplementation-2026-11-07/font-preservation.json).

## 검증 결과

최종 자동 검사 수치와 빌드 결과는 [verification.json](/Users/kimseungki/Unity/ProjectS/Docs/Reports/PortugueseLocalizationImplementation-2026-11-07/verification.json)에 기록했다. 원본 ProjectS의 Unity 6000.3.13f1 Editor·Metal·iOS 빌드 대상을 사용했으며 프로젝트 복사본은 실행하지 않았다.

| 검사 | 범위 | 결과 |
| --- | --- | --- |
| Unity Edit Mode | 새 지역 포맷·번역·목록, 기존 타이포그래피·참조·상점·보상·보스·초기화 회귀 | 264/264 |
| Unity Play Mode | 실제 프레임, 열린 안내, 재활성화·복제·씬 이동·선호 저장 | 52/52 |
| 방향별 전환 | 다섯 Locale의 서로 다른 20방향 | 통과 |
| 관리자 API | 신규 지역 저장·기존 wire·멱등성 포함 | 86/86 |
| 게임 인프라 | 프로필 지역 보존·기존 클라이언트 포함 | 177/177 |
| 공용 도메인 | 보스·정산·작업자 회귀 | 62/62 |
| 관리자 UI | 단위 검사·타입 검사·프로덕션 빌드 | 35/35 및 빌드 통과 |
| 관리자 브라우저 E2E | 모의 API, 두 지역 입력·저장·재열기 포함 | 16/16 |
| Addressables | 로컬 콘텐츠 빌드 | 통과 |
| iOS 내보내기 | 새 개발용 Xcode 프로젝트 생성 | 성공, 오류 0·경고 1, 290.6초 |
| Xcode 읽기 | 대상·스킴 열거 | 통과 |

정적 번역 검증은 오류 0건, 경고 52건이다. 경고는 기존의 선택적 설명 필드가 legacy fallback을 쓰는 경우이며 두 지역 테이블의 빈 번역을 허용한 결과가 아니다. 폰트 준비 검사도 오류 0건이다.

iOS 출력의 `CFBundleLocalizations` 및 `.lproj`에는 `en`, `ja`, `ko`, `pt_BR`, `pt_PT`가 포함된다. Apple 내보내기 표기는 밑줄을 사용하지만 앱·서버 계약의 canonical code는 `pt-BR`, `pt-PT`를 유지한다. [내보내기 결과](/Users/kimseungki/Unity/ProjectS/Docs/Reports/PortugueseLocalizationImplementation-2026-11-07/ios-export.json), [Xcode 대상·스킴](/Users/kimseungki/Unity/ProjectS/Docs/Reports/PortugueseLocalizationImplementation-2026-11-07/xcode-list.json)

pt-PT와 pt-BR는 각각 28개 격리 화면, 784개 표시 텍스트 인스턴스를 검사했다. 두 지역 모두 TMP overflow·잘림·글리프/SDF 경계·물리 버튼 경계 문제는 0건이다. 실제 스킬 11종, 상점 확률표, 던전 입장, 보상 Bind, 공개 프로필 Render 등 소유 코드가 지원하는 경로를 사용했다. 이 수치는 28개의 실제 온라인 플레이 동선을 완주했다는 뜻이 아니다.

기존 언어도 같은 화면 집합으로 따로 검사했다. ko 5건은 기존 기획 가격 미리보기의 텍스트 영역 경계, en 2건은 기존 긴 확률표 아이템명, ja는 0건이다. 기존 화면의 이 경고를 새로 통과 처리하거나 원래 레이아웃을 변경하지 않았다. [언어별 화면 결과](/Users/kimseungki/Unity/ProjectS/Docs/Reports/PortugueseLocalizationImplementation-2026-11-07/capture-summary.json)

검증 도구의 Main 미리보기는 게임 씬의 전역 2D 조명을 함께 로드한다. 활성 Main과 미리보기의 중복으로 발생하는 URP 진단을 숨기지 않도록 원본 씬의 미저장 여부를 확인한 뒤 검사 환경을 격리하고 복원한다. 실제 게임의 조명 데이터는 수정하지 않았다. 실제 프레임 검사에서는 임시 UI 소유 객체·콜백과 원본 테이블을 쓰며 네트워크 요청·재화 지급을 실행하지 않는다.

검사 후 원본 Main을 다시 열고 Test Runner가 바꾼 `runInBackground`를 작업 전 값으로 복원했다. 빌드가 비운 fallback TMP 동적 캐시는 내보내기 직전 바이트로 복원한 뒤 폰트 검사를 다시 통과했다. 내보내기 성공 직후 backend ScriptableObject 참조가 해제되어 발생했던 정리 예외는 에셋을 재취득하도록 수정하고 출력·원본 설정을 재검사했다. [복원 기록](/Users/kimseungki/Unity/ProjectS/Docs/Reports/PortugueseLocalizationImplementation-2026-11-07/export-state-restoration.json)

실제 PlayMode 언어 목록: [브라질 선택](/Users/kimseungki/Unity/ProjectS/Docs/Reports/PortugueseLocalizationImplementation-2026-11-07/runtime-picker-pt-BR.png), [포르투갈 선택](/Users/kimseungki/Unity/ProjectS/Docs/Reports/PortugueseLocalizationImplementation-2026-11-07/runtime-picker-pt-PT.png).

## 출시 전 남은 범위

이번 번역은 두 지역별 구현 초안이다. 자연스러움·게임 용어·튜토리얼 전달·계정 삭제 안내에 대한 지역별 언어 검수는 별도 출시 조건이다. 자동 파서·글리프·화면 통과는 원어민 승인 기록이 아니다.

실제 스테이징의 새 지역 프로필 저장·로그인·우편 수령·서비스 메시지 왕복과 실제 iOS/Android 기기는 아직 별도 검증 대상이다. 운영 배포와 스토어 업로드는 수행하지 않았다. 로컬 도메인 레이어와 관리자 API 패키지는 준비했으며 공용 레이어 → 게임/관리자 API → 클라이언트 순서로 배포해야 한다. 두 JSON 계약이 없는 이전 레이어와 새 클라이언트를 조합하지 않는다.

스토어 설명·스크린샷의 포르투갈/브라질 메타데이터도 앱 내부 번역과 별도로 준비한다. iOS 내보내기·Xcode 읽기가 통과하더라도 Xcode 컴파일·서명·TestFlight 업로드·실기기 성능 통과로 보고하지 않는다.

## 2026-11-08 TestFlight 후속

사용자의 후속 요청으로 준비된 `0.1.0 (216233057)` 아카이브를 서명 검증 후 업로드했다. Apple 처리가 완료됐으며 `Dev Internal`·`TEST` 두 내부 그룹이 `테스트 중`으로 설치할 수 있는 상태다. [빌드 검증 기록](/Users/kimseungki/Unity/ProjectS/Builds/TestFlight/0.1.0-216233057/verification.json), [완료 화면](/Users/kimseungki/Unity/ProjectS/Builds/TestFlight/0.1.0-216233057/testflight-testing.jpg).

클라이언트와 호환되도록 개발 환경의 공용 계약 레이어를 19→20으로 갱신하고 게임 API의 언어 선호 검증·서비스 메시지·우편 응답을 반영했다. 로컬 결정적 패키지와 배포 해시를 비교하고 변경 집합을 검토했으며, 새 패키지의 해시 일치와 Lambda 정상 상태를 확인했다. 운영 환경·IAM 역할·DynamoDB 리소스는 변경하지 않았다. 관리자 API·관리자 웹과 지역별 원어민 검수, 실제 기기의 언어 전환·광고·보상 저장, 실제 플레이어의 서버 왕복 검증은 이 후속 배포의 통과 범위에 포함하지 않는다.
