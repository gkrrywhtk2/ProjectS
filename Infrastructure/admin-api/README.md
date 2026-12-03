# 관리자 API

관리자 API는 Cognito 관리자 JWT를 검증하고 URL의 `dev` 또는 `live`에 연결된 서버 테이블만 사용한다. 개발 전용 포털의 기존 `/v1/...` URL은 `dev`에만 연결된다. 브라우저가 보낸 테이블명이나 클라이언트 보고 환경으로 대상을 바꾸지 않는다.

룬 합성 비용은 테이블의 `rune_fusion`에서 관리한다. CSV의 `level`은 재료 룬의 현재 레벨이며 1~5의 다섯 행이 각각 다음 레벨로 합성하는 골드다. 기본값은 모두 0이고 0~100,000,000을 허용한다. 기존 테이블과 같은 미리보기·게시·버전 충돌 검사·감사·되돌리기 흐름을 사용한다. 게임은 합성 화면을 열 때와 새 합성을 확정하기 직전에 서버 값을 읽고, 표시 가격이 바뀌었다면 갱신된 가격을 다시 확인받는다. 저장 응답을 잃은 합성의 재시도는 처음 확정한 비용을 다시 차감하지 않는다.

이 비용은 현재 클라이언트 소유 스냅샷 방식에서 게임이 차감한다. 이 테이블 자체는 서버가 합성의 재료와 골드 차감을 독립적으로 검증하는 권위형 합성 API가 아니다. 서버와 관리자 API를 배포하고 새 클라이언트를 적용한 뒤 사용해야 하며, 이전 클라이언트에는 새 비용이 적용되지 않는다.

## 플레이어 데이터 조회와 수정

`GET /v1/environments/{dev|live}/users/{playerId}`는 조회용 `player`, `economy`와 수정 원본 `editableData`를 반환한다. `editableData[section]`은 `{ "version": 4, "value": { ... } }` 형식이다. 조회 카드에는 진단용 메타데이터가 포함될 수 있으므로 JSON 편집기는 반드시 이 원본의 `value`를 사용한다.

`PUT /v1/environments/{dev|live}/users/{playerId}/data/{section}`은 **admin 역할만** 사용할 수 있다. viewer와 operator는 상세를 조회할 수 있지만 데이터 수정은 403으로 거절한다. 한 요청은 한 section의 업무 데이터 전체를 교체한다. DynamoDB row, key, version, contentVersion 또는 임의 메타데이터를 편집하는 API는 제공하지 않는다.

로컬 변경본의 live 플레이어 상세는 전용 `gem-wallet`에서 실제 젬과 `gemVersion`을 읽는다. 지갑이 없거나 유효하지 않으면 409로 표시한다. 기존 wallet 편집기는 이 전용 지갑을 수정하지 못하므로 live `wallet` 편집 원본과 수정 API는 잠시 차단한다. 이 기간에는 gold도 해당 편집기로 수정할 수 없다. dev 편집은 유지한다. 이 변경은 아직 배포되지 않았다.

로컬 변경본의 `GET /v1/environments/live/users/{playerId}/google-purchases`는 operator·admin만 호출할 수 있다. 플레이어 구매 인덱스를 역순 페이지로 읽고 각 원장의 상품·주문 번호·지급량·테스트 여부·지급/환불 및 소비 상태를 반환한다. 구매 토큰과 암호문은 반환하지 않는다. 페이지 커서는 토큰 해시를 포함한 내부 키를 부호화하므로 민감한 운영 데이터로 취급한다. 조회나 페이지 이동은 환불을 실행하지 않는다. 계정당 상태 조회 1회, 페이지 질의 1회와 구매 건당 원장 조회 1회가 든다. 개발 구매 내역 조회 및 계정 삭제 후 원장 조회는 이 경로에 포함하지 않는다.

| section | 수정하는 값 |
| --- | --- |
| `profile` | `displayName`, `languageCode`, `countryCode`, `equippedProfileIconId`, `tutorialComplete`, `highestCombatPower`, `unlockedProfileIconIds` |
| `progression` | 플레이어 `level`, 현재 레벨 내 `exp` |
| `wallet` | `gold`, `gem` |
| `resources` | `normalKey`, `epicKey`, `dungeonKey`, `energy` |
| `heroes` | `selectedHeroId`, 전체 `heroes` 목록의 `heroId`, `isOwned`, `level`, `exp` |
| `skills` | 전체 `skills` 목록의 `skillId`, `isOwned`, `level`, `exp` |
| `stages` | `stages` 목록의 `stageNumber`, `stageLevel`, `cleared`, 세 보상 상자의 `boxIndex`, `unlocked`, `claimed` |
| `box` | `level`, `selectedSkinId`, 전체 `skins` 목록의 `skinId`, `isUnlocked` |

각 객체의 필드를 모두 유지해야 하며 알 수 없는 필드는 거절한다. 영웅·스킬·박스 스킨은 기존 ID 목록을 유지한다. 룬 보유 목록·장착 정보와 Active Run 카드는 조회 전용이다.

예를 들어 Wallet 수정 요청은 다음과 같다.

```json
{
  "requestId": "f44f804f-0445-4c55-8c41-e40b77b1b488",
  "reason": "고객 문의 확인 후 누락된 골드 보상 복구",
  "expectedVersion": 4,
  "value": { "gold": 250, "gem": 2 }
}
```

`requestId`는 UUID다. `reason`은 선택 입력이며 생략·빈 문자열·짧은 메모를 허용한다(입력 시 최대 500자). `expectedVersion`은 조회한 section의 원본 version이다. 성공 응답에는 `dataEnvironment`, `playerId`, `section`, 새 `version`, `auditEventId`, `changedAt`, `replayed`가 포함된다. UI는 성공 후 상세와 룬 목록을 다시 조회한다.

같은 운영자의 동일 `requestId`·내용 재시도는 이미 저장한 결과를 반환하며 감사 이벤트를 추가하지 않는다. 같은 requestId로 내용을 바꾸면 `REQUEST_ID_REUSE_MISMATCH`다. 응답 유실 시 새 requestId를 만들어 중복 저장하지 말고 동일 요청을 재시도한다.

## 원본, 동시 수정과 게임 반영

조회와 수정은 게임의 `/economy`가 복원하는 업무 데이터 원본을 따른다. 진행도 정책 적용 전 계정의 Wallet·스킬·스테이지·박스와 영웅·룬 상태는 저장된 `player-snapshot`에 유효 값이 있을 수 있다. 진행도 정책 적용 후 Wallet·스킬·스테이지·박스는 개별 aggregate가 우선이다. 프로필·진행도·Resource는 해당 서버 row가 기준이다. 따라서 진단용 aggregate가 오래되었다고 그 값으로 snapshot을 덮어쓰지 않는다.

수정은 유효 업무 데이터를 개별 aggregate에 정리하고, 대상 section·프로필 state·플레이어 progression 및 필요한 파생 데이터와 `player-snapshot`을 함께 갱신한다. 변경된 row의 version과 snapshotVersion을 올리고 감사 이벤트·재시도 ledger까지 한 DynamoDB transaction으로 저장한다. 읽은 row의 version도 조건 검사하므로 조회 후 게임이나 다른 운영자가 수정한 값을 덮어쓰지 않는다.

admin 편집은 새 state/progression/snapshot revision을 발행한다. 게임 화면에 푸시하지 않으며 접속 중인 게임은 다음 서버 동기화 또는 재로그인 시 새 데이터를 반영한다. 기존 로컬 `/save-all` outbox와 관리자 수정이 충돌하면 클라이언트는 서버의 더 높은 progression revision을 확인하고 최신 서버 snapshot으로 복원한다. 오래된 로컬 재화 값을 다시 덮어쓰는 방식으로 재시도하지 않는다. 라이브 `/save-all` 제한은 이 관리자 권한과 별도로 유지된다.

프로필의 이름·언어·국가를 수정할 때 기존 UserDirectory row도 같은 transaction으로 갱신한다. 디렉터리는 게임 Lambda가 bootstrap·프로필 이름 변경·save-all 성공 때 직접 갱신하며 DynamoDB stream을 사용하지 않는다. 관리자 보정은 기존 row만 갱신하고 목록 인덱스·접속 기록·플레이어 수를 새로 만들거나 늘리지 않는다. 플레이어 레벨은 상세의 Player Progression 카드에서 확인한다.

## 서버 검증과 충돌 처리

- `PLAYER_DATA_ACTIVE_BATTLE` (409): `PREPARING`/`RUNNING` 전투 또는 유효한 기존 stage-run이 있다. 게임에서 전투를 완료하거나 취소한 뒤 수정한다. Active Run 조회 카드는 두 실행 방식을 모두 표시한다.
- `PLAYER_DATA_VERSION_CONFLICT` (409): 수정 원본 또는 함께 읽은 데이터가 바뀌었다. UI는 입력을 유지한다. **최신 원본 불러오기**는 현재 JSON과 사유를 새 원본으로 교체하므로 값을 다시 확인한 뒤 저장한다.
- `PLAYER_STATE_INCOMPLETE` (409): 필요한 플레이어 aggregate가 없다. 불완전한 계정을 임의 기본값으로 덮어쓰지 않는다.
- `INVALID_REQUEST` (422): 필드·형식·범위·서로 연관된 상태가 유효하지 않다. 서버 오류 메시지에 따라 수정한다. `PLAYER_DATA_NO_CHANGES`는 값이 그대로인 요청이다.
- `PLAYER_DATA_TOO_LARGE` (413): 편집 값은 UTF-8 JSON 기준 100 KiB 이하이며 transaction item에도 별도 크기 제한을 적용한다.

재화는 음수가 될 수 없고 에너지는 0~30이다. 진행도 EXP는 레벨 요구량에 따라 정리되며 Lv.30에서 EXP는 0이다. 기존 상한 초과 계정의 레벨은 보존할 수 있다. 레벨에서 얻은 콘텐츠·스킬 권한과 과거 최초 클리어 기록은 레벨 하향이나 스테이지 보정으로 회수하지 않는다. 현재 레벨로 보장되는 스킬은 잠글 수 없으며 미출시 스킬을 새로 지급할 수 없다.

영웅 보정은 `rune-state.heroEligibility`도 동기화한다. 장착한 룬이 있는 영웅의 소유권을 회수하거나 해당 룬 슬롯이 잠기는 레벨로 내리면 거절하므로 먼저 게임에서 룬을 해제해야 한다. 룬 instance·equipment는 이 API가 임의로 이동하거나 삭제하지 않는다. 스테이지 보상 상자의 수령은 해금과 클리어를 필요로 하며, 박스 스킨 선택은 해금 상태와 일치해야 한다.

## 감사 로그와 IAM

저장할 때 `PLAYER_DATA_ADJUSTED` 감사 이벤트를 남긴다. 대상은 `{ "type": "PLAYER_DATA", "id": "playerId", "section": "wallet" }`이며 운영자, 사유, requestId와 수정 전후 `{version,value}`를 기록한다. 저장 완료 링크에서 같은 환경의 감사 로그를 열 수 있다. Actor sub 필터는 운영자 ID로 조회하며 특정 플레이어나 section 필터를 대신하지 않는다.

공용 `project-s-admin-portal.yml`과 개발 전용 `project-s-dev-admin-portal.yml`은 PlayerState에 `PutItem`·`ConditionCheckItem`, 기존 UserDirectory에 `PutItem`을 분리해 허용한다. 데이터 보정 때문에 일반 `UpdateItem`·`DeleteItem`·`Scan` 권한을 추가하지 않는다. 감사 테이블의 기존 conditional Put 권한을 재사용한다. 관리자 Lambda 코드와 이 IAM 변경을 함께 배포해야 프로필 보정이 디렉터리까지 저장된다. 배포 명령은 [Infrastructure README](../README.md)의 관리자 포털 절을 따른다.

## 로컬 검증

`Infrastructure/boss-season-domain/requirements-test.txt`가 설치된 Python 환경을 사용한다. 아래 명령은 저장소 루트에서 실행하며 다른 가상환경을 쓴다면 `python3`를 해당 interpreter로 바꾼다.

```sh
PYTHONPATH=Infrastructure/boss-season-domain/python python3 -m unittest discover -s Infrastructure/admin-api/tests -v
python3 -m unittest discover -s Infrastructure/tests -p test_admin_infrastructure.py -v
cd AdminPortal
npm run typecheck
npm test
npm run test:e2e
npm run build
```

브라우저 E2E는 Cognito와 API를 더미 응답으로 대체해 admin 저장 payload·원본 재조회·조회 역할 제한·버전 충돌·환경 전환을 검증한다. 실제 AWS 권한 및 배포된 서버의 데이터 수정 성공은 별도 배포 검증이 필요하다.


## 선택 입력과 우편 기본 문구

모든 관리자 변경의 `reason`은 생략할 수 있으며 빈 메모로 정규화된다. 사유 유무와 관계없이
기존 운영자·변경 전후·요청 ID 감사 이벤트와 리비전 검증을 유지한다.

우편 `title`/`body`는 생략, 단일 문자열 또는 출시 언어 코드의 맵을 받는다. 누락/공백 언어는
기존 ko→en→ja 순서와 그 뒤의 추가 출시 코드 중 첫 유효 문구를 재사용한다. 입력 자체가 없으면
Unity String Tables에서 생성한 기본 제목과 안내를 언어별로 채운다. 저장은 언어 맵이며 게임 응답은
기존 ko/en/ja 필드와 `entries: [{ locale, text }]`를 함께 제공한다. 구형 JsonUtility 클라이언트와
새 언어를 읽는 클라이언트를 함께 지원한다.

언어 목록과 기본 문구의 원본은 Unity 카탈로그와 String Tables다.
`Tools > ProjectS > Localization > Generate Bootstrap and Deployment Data`로
`boss-season-domain/python/project_s_languages.json`과 `project_s_localized_defaults.json`을 생성한다.
게임 API와 관리자 API의 `project_s_localization.py`, 관리자 UI가 이 계약을 소비한다.
서버는 canonical Released 코드만 저장하며 Development/미등록 코드는 거부한다.
서비스 메시지는 출시 코드의 맵을 받되 기존 ko/en 요청의 정규화 형태와 멱등 해시를 보존한다.

새 언어 출시 시 JSON 두 개와 공용 모듈을 포함한 도메인 레이어를 먼저 패키징하고, 게임/관리자
Lambda가 새 레이어를 사용하게 배포한다. 관리자 UI도 같은 계약으로 빌드한다. 서버의 새 코드 저장과
신·구 메시지 응답을 검증한 뒤 새 언어를 노출하는 클라이언트를 배포한다. 소스 변경만으로 운영 서버의
언어 목록이 바뀌지는 않는다. 실행 결과와 미배포 범위는
[일반화 구현 보고서](/Users/kimseungki/Unity/ProjectS/Docs/Reports/LocalizationGeneralization-2026-11-07.md)를 참고한다.
