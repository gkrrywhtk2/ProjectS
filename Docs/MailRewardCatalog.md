# 관리자 우편 전체 보상 목록과 인게임 이름

2026-11-13 후속 로컬 변경: 아래 서버 목록의 표시명은 기존 관리자 화면 호환을 위한 고정 자료다.
새 게임 언어의 표시명은 클라이언트의 `RewardItemData`에서 가져오며 서버 목록 동기화나 배포를 요구하지 않는다.

작업일: 2026-11-02. 사용자가 승인한 **DEV 관리자페이지와 게임 서버**에 배포했다. LIVE에는 배포하지 않았고 실제 유저에게 우편을 발송하지 않았다.

## 적용 결과

총 49종: 재화·열쇠 6종, 영웅 조각 8종, 스킬 조각 10종, 룬 24종, 플레이어 경험치 1종.

- 관리자 선택창은 ID 자동완성 대신 인게임 이름을 쓰는 종류별 선택 목록이다. `hero_enerzen_exp`는 `펑키 조각`, `epic_key`는 `고급 상자 열쇠`로 표시한다. 실제 발송은 기존의 안정된 itemId를 사용한다.
- 발송 확인, 발송 내역, 취소 확인도 같은 이름을 사용한다. 서버가 정한 아이템별 수량 상한을 입력창과 서버 양쪽에서 검사한다.
- 게임에서 합성으로 얻을 수 있는 룬 24종 전체를 지원한다. 기존에 보상 에셋이 없던 높은 등급 룬 9종은 원래 RuneData와 같은 등급의 보상 표현을 재사용해 RewardItemData로 등록했다. 상자 확률·스테이지 보상표·출석 7일차 펑키 50개는 변경하지 않았다.
- Resources에 있던 `RewardItem_PlayerExp`도 표시용 카탈로그와 우편 지원 목록에 포함한다. 플레이어 경험치는 서버 진행도 정책으로 레벨·경험치·콘텐츠/스킬 해금을 갱신한다. 우편 수령 기록, 진행도, 프로필, 스킬, 스냅샷을 같은 DynamoDB transaction으로 저장하므로 재요청에도 한 번만 지급한다. 전체 우편의 기존 계정 조건은 프로필 조건부 쓰기에 포함한다. 레벨 상한은 기존 전투 EXP와 같은 규칙을 따른다.

## 목록 생성과 유지

1. Unity `ProjectS > Hero Fragments > Rebuild Catalog and Export`를 실행한다. MailRewardCatalogBuilder는 프로젝트 전체 RewardItemData를 읽고, 모든 RuneData에 대응하는 보상이 있는지 보완한다. 같은 타입·같은 ID의 기존 에셋을 유지하고 기존 GUID를 교체하지 않는다.
2. `Docs/BackendContent/mail-rewards.v1.json`에는 각 아이템의 대상과 ko/en/ja 실제 `RewardItemData.ItemName` 결과를 기록한다. 룬은 게임과 동일한 이름+로마 등급을 사용한다. 원문에서 이름을 추측하거나 번역을 합성하지 않는다. 각 언어 테이블의 실제 번역이 없으면 export를 실패시킨다.
3. `Docs/BackendContent/content.v1.json`은 기존 서버 콘텐츠 export다. 지급 대상과 모든 보상 ID를 두 파일 사이에서 대조한다.
4. `python3 Infrastructure/scripts/sync_mail_reward_catalog.py`를 실행해 게임 MAIL_ITEM_CATALOG, 일반 보상 resolver의 등록, 관리자 MAIL_ITEMS/MAIL_ITEM_NAMES를 갱신한다. `--check`는 읽기 전용이며 보상 누락·없는 대상·지원하지 않는 타입·빠진 번역을 거부한다.
5. 기존 `sync_hero_reward_catalog.py --check`와도 양립한다. 게임 배포 전 검사와 관리자 API 패키징에 전체 목록 검사를 연결했다. 새 아이템이 추가되면 클라이언트와 서버의 export를 함께 갱신해야 한다.

새 룬 보상 등록으로 stageContentVersion이 바뀌었지만 스테이지 진행·수령 규칙은 같다. 이전 `5648ce51…` 및 `6ff10b7d…` 저장 버전의 진행·수령 기록을 보존한다. 임의 버전을 허용하거나 수령 기록을 초기화하지 않는다.

## 검증

| 범위 | 결과 |
| --- | --- |
| Unity 원본 Editor Edit Mode | 85/85 통과. 전체 RewardItemData/룬/PlayerExp 카탈로그, ko/en/ja 실제 표시명, 반복 재생성, PlayerExp의 서버 우편 경로, 영웅 조각/상자/알림/전투 중 로비 집계 회귀 포함 |
| Infrastructure Python | 119/119 통과. 기존 룬 목록 불일치 해결, 전 등급 룬 우편, 개인/전체 PlayerExp 우편의 레벨·스킬 해금/즉시 응답/재요청 단일 지급 포함 |
| 관리자 API Python | 77/77 통과 |
| 관리자 프런트엔드 | TypeScript 검사·단위 테스트 33/33·빌드 통과 |
| 브라우저 E2E | 관련 7/7 통과. 실제 Unity export의 49개 선택 항목 이름·ID, 기본 메시지 발송 요청과 권한/환경/편집 회귀 검사. 발송 요청은 로컬 모의 API에만 보냄 |
| 화면 | 로컬 모의 데이터로 실제 페이지 렌더 캡처·시각 확인. 선택창과 발송 확인에 `골드` 표시 |
| 보존 | 기존 Main, 한국어/영어/일본어 폰트 에셋 해시 유지. 작업 전부터 있던 NotoSansKR Bold/Medium 사용자 변경도 유지 |

## DEV 배포 확인

- 관리자페이지: https://d36wp6oa3fomki.cloudfront.net/dev/mails
- 도메인 레이어, DEV 게임 Lambda, DEV 관리 API와 프런트엔드를 배포했다.
- 배포된 관리 Lambda의 읽기 전용 catalog 응답 49종과 ko/en/ja 이름을 Unity export와 대조했다. 실제 우편 발송/취소/수령 요청은 하지 않았다.
- 배포 게임 Lambda 소스가 현재 코드와 같고 같은 49개 itemId를 지원하는지 확인했다. 관리 API 코드 SHA와 실제 CloudFront JS가 검증한 빌드와 일치하며 runtime-config가 DEV 전용임을 확인했다.
- 증거: `Logs/MailCatalog/`의 EditModeTests.xml, backend-tests.txt, admin-tests.txt, admin-mail.png, deployed-verification.json, deployed-ui.json, verification.json 및 배포 로그.

게임 Editor에는 새 카탈로그와 수령 처리를 반영했다. **기존 설치 앱에는 클라이언트 업데이트가 필요하다.** 이전 앱에 없던 보상 에셋/PlayerExp 수령 판정은 서버 배포만으로 갱신되지 않는다. 설치 앱의 실제 온라인 수령·재접속·iOS 기기 검증은 이번 작업에 포함하지 않는다.
