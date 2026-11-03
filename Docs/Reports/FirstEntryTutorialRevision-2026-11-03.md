## 후속 변경: 보상 없는 튜토리얼 완료 연출 (2026-11-03 19:00 KST)

5웨이브 완료와 진행 저장 뒤, 기존 스테이지의 승리 배지·파란 리본 등장 애니메이션 및 StageClearEffects의 빛·별·색종이 효과를 재사용한 튜토리얼 전용 완료 화면을 3.2초 표시한다. 마지막 0.3초는 페이드 아웃하며 전투는 정지 상태를 유지한다. 완료 연출을 닫은 뒤 기존 캐릭터 완료 말풍선과 로비/메뉴 복귀 버튼이 등장한다. 첫 진입과 메뉴 재연습이 같은 완료 메서드를 사용한다.

Main의 Tutorial_Victory는 미리 배치한 별도 UI다. ResultManager, 보상 정산 서비스, 보상 카드, 보상 버튼을 포함하지 않는다. 원본 다운로드 애니메이션은 보존하고, 보상 AnimationEvent를 제거한 TutorialVictory_Icon과 OverrideController를 별도로 연결했다. StageClearEffects에는 씬에 준비한 시각 참조를 재사용하는 경로를 추가했다. 튜토리얼의 고정 효과는 반복 입장 때 생성/삭제하지 않는다. 정상 스테이지의 런타임 효과 생성 경로는 유지한다.

새 Tutorial/victory.title 번역은 ko ‘훈련 완료’, en ‘TRAINING\nCOMPLETE’, ja ‘訓練完了’다. Display 역할의 기존 Gmarket Bold / Sen ExtraBold / Noto Sans JP ExtraBold를 재사용한다. 한국어 80·일본어 72는 한 줄, 영어 48은 높이 124의 두 줄 전용 영역으로 관리한다. 첫 화면 검사에서 영어 높이 부족을 발견해 영어 전용 영역을 조정한 뒤 다시 검증했다. 폰트 원본이나 새 TMP는 만들지 않았다.

원본 Unity Device Simulator 1284×2778의 실제 5웨이브 Play 검증 PASS 2026-11-03T09:59:40.5601350Z. 완료 말풍선보다 먼저 승리 연출이 표시되고 전투 정지가 유지됨, ko/en/ja 실제 번역·넘침 검사 및 화면 확인, 보상 관련 컴포넌트 부재와 계정 재화/소유 데이터 불변, 같은 시각 객체로 두 번 재생·중단 시 화면/후속 작업 취소를 확인했다. 일반 말풍선·카드 직접 선택·보스·패배 재도전·이어하기·메뉴 진입 회귀도 통과했다. 최초 진입의 온라인 완료 저장, 일반 스테이지 클리어 전체 동선, 다른 비율과 iOS 실기기는 이번 검증에 포함하지 않는다. 검증 화면의 1000 피해 숫자와 00:00 시간은 처치 일정을 가속한 테스트 환경이다.

[한국어 완료 연출](FirstEntryTutorial/Revision-2026-11-03/tutorial-victory-ko.png) · [영어](FirstEntryTutorial/Revision-2026-11-03/tutorial-victory-en.png) · [일본어](FirstEntryTutorial/Revision-2026-11-03/tutorial-victory-ja.png) · [실행 결과](FirstEntryTutorial/Revision-2026-11-03/tutorial-victory-play-result.txt)

## 후속 변경: 하단 말풍선·8칸 점선·도움말 버튼 숨김 (2026-11-03 18:33 KST)

전투 안내의 캐릭터와 말풍선을 조준 영역 중심보다 350 Canvas 단위 위로 배치해 박스 줄 위에서 설명하도록 변경했다. 캐릭터와 말풍선은 함께 Safe Area 안으로 보정한다. 스킬 선택 안내는 카드를 가리지 않도록 기존 카드 위 위치를 유지하고, 완료·실패 모달과 로비 안내도 각 화면의 배치를 유지한다. 언어별 폰트·크기·번역은 변경하지 않았다.

다운로드된 기존 divider의 점선 크기 55×17.5와 간격 30을 유지한 채 4개에서 8개로 늘렸다. 전체 가이드 영역은 770×72, 화살표 중심은 좌우 ±349다. Main에 미리 배치하고 설치 도구에도 같은 구성을 적용했다. Tutorial_Help는 안내 종료 후 다시 활성화하던 경로를 제거해 계속 숨긴다. 자동 안내와 메뉴의 튜토리얼 재진입 기능은 유지한다.

Unity Device Simulator 1284×2778에서 ko/en/ja 실제 화면을 확인했다. 한국어의 요청 위치·8개 점선·캐릭터/말풍선 간격, 영어와 일본어의 잘림 없는 안내를 각각 확인했다. Play 검증 PASS 2026-11-03T09:33:06.3545370Z: 5웨이브 동안 Help 비활성 검사, 일반 말풍선 탭/정지, 세 번의 카드 직접 선택, 보스 안내, 재도전·이어하기·메뉴 재진입 회귀 통과. 첫 실행은 Scene 탭이 활성화되어 캡처 파일을 만들지 못했고 Simulator로 전환 후 재실행해 통과했다. iOS 실기기 및 다른 화면 비율은 이번 검증에 포함하지 않는다.

[한국어 화면](FirstEntryTutorial/Revision-2026-11-03/lower-bubble-eight-dashes-ko.png) · [영어 화면](FirstEntryTutorial/Revision-2026-11-03/lower-bubble-eight-dashes-en.png) · [일본어 화면](FirstEntryTutorial/Revision-2026-11-03/lower-bubble-eight-dashes-ja.png) · [실행 결과](FirstEntryTutorial/Revision-2026-11-03/lower-bubble-eight-dashes-play-result.txt)

## 후속 변경: 선택 안내에서 카드 바로 선택 (2026-11-03 14:24 KST)

카드 선택용 캐릭터 안내는 별도 닫기 탭을 요구하지 않는다. 안내 Dimmed는 기존처럼 투명하게 유지하면서 raycastTarget을 끄고, 선택 안내의 WaitingForTap을 false로 분리했다. 손 안내와 전투 pause lease는 유지한다. 기존 카드 버튼으로 선택하면 선택 결과 처리에서 안내와 손을 닫고 자신의 pause를 해제한다. 새 스킬을 고른 뒤의 기능 설명은 기존대로 표시한다. 일반 조준·보스·모달 안내의 탭 동작은 유지한다.

Unity Play 검증 PASS 2026-11-03T05:24:19.3483400Z. 각 카드의 실제 Canvas 카메라와 버튼 중심으로 EventSystem raycast를 실행해 세 카드 모두 첫 입력을 받음을 확인했다. 선택을 직접 적용하는 테스트 호출 대신 raycast 대상에 pointerClick을 보내 실제 Button/RandomSkillFrame 경로로 3회 선택했으며 매번 정확히 하나 적용되고 선택 UI와 안내가 정리됨을 확인했다. 카드 도움말도 즉시 선택 가능하며 다른 소유자의 pause를 보존한다. 5웨이브·일반 말풍선 탭·재도전·이어하기·ko/en/ja 표시 회귀 통과. iOS 실기기 터치는 미검증이다. [검증 결과](FirstEntryTutorial/Revision-2026-11-03/direct-card-choice-play-result.txt).

## 후속 변경: 기본 배속 1.5 (2026-11-03)

기본 전투·튜토리얼 속도를 ×1.5로 낮췄다. 일반 순환은 1.5 → 2 → 2.5 → 1.5, Editor 체크박스 활성화 시에는 1.5 → 2 → 2.5 → 10 → 1.5다. ×10에서 옵션을 끄면 ×2.5로 돌아가고 일시정지는 유지된다. Main의 버튼 원본 표시도 `x 1.5`로 갱신했다. 이전 ×2 기본 배속 기록을 대체한다.

실제 버튼·Time.timeScale·게임 시계·정지/재개·ko/en/ja 표시 검사와 ×1.5 튜토리얼 5웨이브·재도전·이어하기 검증 통과. iOS 실기기는 미검증이다. [실행 결과](FirstEntryTutorial/Revision-2026-11-03/game-speed-1.5-play-result.txt), [기본 배속 화면](FirstEntryTutorial/Revision-2026-11-03/speed-1.5-ko.png).

## 후속 수정: 점선 크기 고정·반복 배치 (2026-11-03 14:10 KST)

넓어진 화살표 간격은 유지하고, 점선을 가로로 늘리던 구성을 제거했다. 기존 divider 텍스처의 온전한 가운데 한 칸(22×7)을 UV로 참조하여 원래 표시 크기 55×17.5로 4개 배치했다. 중심 간격은 85, 빈 간격은 30이다. 다운로드 원본 파일은 변경하지 않았고 씬에 미리 배치한 요소를 재사용한다. Main과 설치 도구에 동일하게 적용했다. 1284×2778 실제 화면에서 네 칸의 크기·간격·화살표 모양을 확인했다. [적용 화면](FirstEntryTutorial/Revision-2026-11-03/drag-guide-repeated-dashes-ko.png).

## 후속 수정: 드래그 표시 비율·외곽선 (2026-11-03 14:05 KST)

앞선 표시에서 화살표 두 장을 200×64로 눌러 겹친 형태가 부적절했다. 해당 구성을 교체했다. 다운로드된 `PictoIcon_Arrow_Left_2` / `PictoIcon_Arrow_Right_2`는 각각 72×72와 Preserve Aspect로 원본 비율을 유지한다. 중앙에는 기존 `CardFrame04_Bg_DividerLine`을 원본 비율(170×17.5)로 배치하고 말풍선과 같은 하늘색을 적용했다. 각 요소에 2px 어두운 Outline을 추가하고 서로 겹치지 않도록 간격을 조절했다. 설치 도구도 기존 가이드가 있으면 새 구성으로 갱신한다.

1284×2778 실제 Play 캡처에서 비율·간격·손과의 배치를 확인했다. 기존 흐름 검증 PASS: 2026-11-03T05:04:52.8073380Z. [수정 화면](FirstEntryTutorial/Revision-2026-11-03/drag-guide-polished-ko.png), [검증](FirstEntryTutorial/Revision-2026-11-03/drag-guide-polished-play-result.txt). 이전 시각 구성은 이 수정으로 대체한다.

## 후속 변경: 조준 드래그 양방향 화살표 (2026-11-03 14:00 KST)

다운로드된 GUI Pro Super Casual의 `PictoIcon_Arrow_Left_1` / `PictoIcon_Arrow_Right_1`을 연결한 흰색 양방향 표시를 손 위에 추가했다. Main의 `Tutorial_2/DragGuide`에 미리 배치하며 조준 설명(`wave.1`, `hint.aim`)에서만 활성화한다. 손 애니메이션과 별도로 중앙에 고정하고 탭을 가로채지 않는다. 설치 도구에도 같은 에셋 구성을 반영했다. 새 이미지·폰트 생성은 없다.

Unity Device Simulator 1284×2778에서 손 위 간격과 방향 표시, 보스 안내에서 숨김을 실제 캡처로 확인했다. 기존 5웨이브·탭·정지·재진입·이어하기 검증 PASS: 2026-11-03T05:00:43.7739810Z. iOS 실기기는 미검증이다. [적용 화면](FirstEntryTutorial/Revision-2026-11-03/drag-guide-ko.png), [실행 결과](FirstEntryTutorial/Revision-2026-11-03/drag-guide-play-result.txt).

## 후속 변경: 기본 전투 배속과 Editor 테스트 배속 (2026-11-03 13:54 KST)

기본 전투·튜토리얼 속도를 ×2로 변경했다. 실제 `Button_GameSpeed`는 ×2 → ×2.5 → ×3 → ×2로 순환하며 표시도 같은 값을 사용한다. Main의 `TOP_Slider` → `Game Time Manager` → `Editor Testing` → `Enable Editor 10x Speed`를 체크하면 Editor에서만 ×3 다음에 ×10을 추가한다. 체크 기본값은 꺼짐이며 ×10에서 해제하면 ×3으로 돌아간다. Player 코드에서는 Editor 옵션이 제외된다. 정지 중 체크를 해제해도 정지 소유권은 유지한다. 기존 버튼·폰트·배치는 재사용했다.

Unity Play 검증 PASS: 2026-11-03T04:54:22.2877460Z. 실제 버튼 이벤트의 두 순환, 표시와 Time.timeScale 일치, 실제 게임 시계의 배속, 정지·재개, ko/en/ja 숫자 넘침과 ×10 화면을 확인했다. ×2 튜토리얼 5웨이브·보스 안내·재도전·이어하기·로비 복귀도 통과했다. 자동 검증의 초기 실행은 오프라인 일반 전투 종료에서 서버 저장을 호출해 멈췄으며 해당 테스트 호출을 제거했다. 일반 온라인 클리어/게임오버의 서버 저장, Player 빌드 및 iOS 실기기는 이번 검증 범위가 아니다.

근거: [실행 결과](FirstEntryTutorial/Revision-2026-11-03/game-speed-play-result.txt), [소스·검증 범위](FirstEntryTutorial/Revision-2026-11-03/game-speed-verification.json), [한국어 ×10](FirstEntryTutorial/Revision-2026-11-03/speed-10-ko.png), [영어 ×10](FirstEntryTutorial/Revision-2026-11-03/speed-10-en.png), [일본어 ×10](FirstEntryTutorial/Revision-2026-11-03/speed-10-ja.png).

## 후속 변경: 보스 직전 마무리 안내 (2026-11-03 13:42 KST)

5웨이브 일반 적 전멸과 보스 스폰 시간 조건을 만족하면, 보스를 생성하기 직전에 기존 캐릭터 말풍선으로 “기본 조작은 모두 배웠어요! / 보스 몬스터를 처치해 보세요.”를 표시한다. Dimmed·손 안내와 전투 정지를 유지하고, 새 탭으로 닫은 뒤 보스를 생성한다. 스폰 항목의 `explainBossBeforeSpawn`으로 지정하며 웨이브마다 한 번 표시하고 재시도 때 초기화한다. `wave.5`의 ko/en/ja 실제 번역과 설치 원본을 함께 갱신했다.

검증 PASS: 2026-11-03T04:41:58.9250540Z. Unity Editor Device Simulator 1284×2778에서 일반 적 전멸 후·보스 생성 전 안내, 탭 대기 중 스폰과 전투 시간 정지, 한 번 표시, 탭 이후 보스 처치와 5웨이브 완료를 확인했다. ko/en/ja의 실제 화면에서 두 줄·폰트·넘침 검사와 육안 확인을 통과했다. 재도전·이어하기·3개 카드·402개 선택 복원 경로도 회귀 통과했다. iOS 실기기와 온라인 전체 동선은 이번에 실행하지 않았다.

근거: [실행 결과](FirstEntryTutorial/Revision-2026-11-03/boss-briefing-play-result.txt), [한국어](FirstEntryTutorial/Revision-2026-11-03/before-boss-ko.png), [영어](FirstEntryTutorial/Revision-2026-11-03/before-boss-en.png), [일본어](FirstEntryTutorial/Revision-2026-11-03/before-boss-ja.png). 캡처의 1000 피해 수치와 짧은 타이머는 전투를 가속한 검증 환경의 표시다.

## 후속 변경: 예고 제거와 빠른 기능 설명 (2026-11-03 13:35 KST)

2~5웨이브 시작 예고를 제거했다. 첫 조준 설명과 실제 카드 선택 설명을 유지하고, 새 스킬 선택 후에는 자동 공격을 설명한다. 표창 강화 직후의 중복 설명은 자동 표시하지 않는다. 박스 방어는 4웨이브 첫 빠른 적이 실제 등장하는 6초에 설명한다. 실제 말풍선의 정지·탭 진행·손 안내는 유지한다. 카드 획득 전 도움말은 아직 사용할 수 없는 강화/새 스킬 대신 조준을 설명한다.

처치 경험치의 1초 지연을 제거했다. 2/3/4웨이브 첫 적은 각각 15/55/75 EXP를 지급하여 첫 처치로 카드 선택이 열린다. 나머지 적의 경험치를 재분배하여 총합 15/20/60/80/55와 체크포인트 EXP 15/5/5/5/60은 유지한다. 스폰 간격은 2웨이브 1.5초, 3웨이브 1.2초, 4웨이브 1초로 단축했다. 기존 저장 형식과 서버 버전은 그대로다.

검증 PASS: 2026-11-03T04:35:26.6098040Z. Unity 1284×2778에서 ko/en/ja 화면, 정지 중 손 애니메이션, 터치·마우스 진행, 카드 3장, 5웨이브, 402개 선택 복구 경로, 실패 재도전·재진입·이어하기·메뉴 복귀를 확인했다. 3웨이브 이어하기에서 예고 없이 전투가 시작되고 실제 첫 적 사망 후 2프레임 이내에 선택창이 열리며 아직 두 번째 적은 스폰되지 않았음을 검사했다. 새 UI·폰트 없이 기존 에셋을 사용했고 Main 씬은 이번 작업 시작 시점과 동일하다. 프리뷰/자동 검증 메뉴의 실패한 실행 요청이 다음 실행 모드에 남지 않도록 모드 선택도 정리했다.

근거: [실행 결과](FirstEntryTutorial/Revision-2026-11-03/pacing-play-result.txt), [소스 해시·검증 범위](FirstEntryTutorial/Revision-2026-11-03/pacing-verification.json). iOS 실기기와 새 온라인 전체 동선은 미검증이다. 이 변경은 클라이언트 콘텐츠 변경으로 서버 재배포는 하지 않았다. 아래 이전 기록보다 이 변경을 우선한다.

# 튜토리얼 강화 선택·캐릭터 말풍선 수정

2026-11-03. 클라이언트 수정과 Unity Editor 검증 완료. dev 서버의 고정 카드·EXP 검증 제거도 배포하고 실제 API를 확인했다. live 및 iOS 실기기는 이번 검증 범위에 포함하지 않는다.

## 반영한 동작

- 첫 번째와 세 번째 강화 이벤트: `BuildAvailableUpgradeCandidates`의 현재 수리검 전체 후보 중 3장을 중복 없이 추첨한다. 등급을 제한하지 않는다. 첫 후보는 12개이며 관통 해금 노드 선택 후 후속 2개가 추가로 열린다. 이미 획득한 노드는 제외한다. 같은 이름이어도 효과가 다른 노드는 서로 다른 카드다.
- 두 번째 선택: 기존 파이어볼·볼 라이트닝·워터 캐논 3장을 유지한다.
- 저장 복원: 다시 추첨하지 않고 전체 유효 후보에서 저장된 ID를 찾아 순서대로 적용한다. 기존 첫 고정 카드로 시작한 기록도 이어 할 수 있다.
- 목표·선택·조준/카드 힌트·저장·연결 오류·재시도·완료·로비 안내 모두 기존 `Tutorial_1`의 캐릭터 초상과 꼬리 달린 말풍선을 사용한다. `Tutorial_2`는 손만 사용한다. 힌트 종료 시 진행 중이던 선택 안내로 돌아간다.
- 전투 안내는 HUD 아래, 모달은 화면 중앙, 로비 안내는 스테이지 버튼 위에 배치한다. 초상과 말풍선을 함께 Safe Area 안으로 이동한다. 네트워크 모달의 버튼은 저장 재시도 이벤트를 호출한다.
- 기존 다운로드 이미지·버튼·스킬 카드와 언어별 폰트를 재사용했다. 이번 작업 시작 시점의 Main 씬, Tutorial_1/2 프리팹, TMP 폰트 파일은 바이트 단위로 동일하다. 기존 사용자 변경도 보존했다.

## 클라이언트와 서버의 책임

보상 없는 튜토리얼의 강화 후보·선행 조건·전투 학습·게임 EXP 규칙은 클라이언트가 검증한다. 서버는 진행 위치, 선택 ID, 내부 레벨/EXP와 완료 결과를 저장한다. 이어 하기와 응답 유실 복구를 위해 웨이브별 체크포인트는 유지한다.

서버는 계정/대상 여부, run, revision, 연속 웨이브 저장, 기존 선택 접두부 보존, 멱등 요청, 데이터 형식과 크기를 검사한다. 선택 ID는 정해진 `trait:skill:trait:node` / `acquire:skill` 형식과 필드 길이만 검사한다. 고정 카드 허용 목록과 EXP 표는 제거했다. 앞으로 후보·대사·EXP 밸런스 변경에는 서버 배포가 필요하지 않으며, 저장 프로토콜이나 대상 버전 변경은 별도 서버 변경 사항이다.

기존 dev 서버에 남아 있던 고정 목록을 제거하기 위해 이번 한 번 배포했다. 도메인 v15→v16 ZIP 비교에서 달라진 파일은 `python/project_s_tutorial.py` 하나였다. CloudFormation은 기존 템플릿을 사용하고 게임의 레이어 참조만 변경했다. 기존 카탈로그 버전과 나머지 게임 파라미터는 보존했다. API Method 25개는 Lambda 의존성의 재평가이며 새 라우트·권한·테이블 변경은 없다. 두 스택은 `UPDATE_COMPLETE`, Lambda는 `Successful`이다.

## 검증 증거

| 검증 | 결과 |
| --- | --- |
| 전체 서버 단위 테스트 | 146개 통과. 이전 고정 선택 호환, 변경된 후보/EXP 허용, 잘못된 형식·범위·저장 순서·기존 선택 변경 거부 포함 |
| 실제 강화 컴포넌트 | 최초 12개 후보 모두 추첨 가능, 매번 서로 다른 3장, 신규 스킬 3종을 포함한 유효 선택 경로 402개 복원 통과 |
| Unity Core | 학습 게이트·5웨이브 모듈·계정 분리·outbox·응답 유실·재접속·취소 통과 |
| Main Play | 750×1334 / 1284×2778 각각 5웨이브, 실제 표시 카드 3장 적용, 중첩 일시정지, 반복 입장, 실패 재시도, 이어 하기, 메뉴 복귀 통과 |
| 실제 투사체 | 원래 스폰 일정과 실제 투사체로 5웨이브 완료. 자동 조준 검증이며 사람의 터치 사용성 검사는 아님 |
| 한국어 | 두 비율에서 목표·카드·힌트·저장·오류·실패·완료·로비 안내의 기존 역할 폰트, 텍스트 넘침/숨은 줄, 캐릭터/꼬리 표시 검사 통과 |
| 영어 | 동일 경로 독립 검사 통과. 화면에서 발견한 연결 안내의 세 번째 숨은 줄은 짧은 문구로 수정 후 재검증 |
| 일본어 | 동일 경로 독립 검사 통과. 기존 Noto Sans JP 역할 폰트 재사용 |
| 숨겨진 로비 집계 | 실제 PlayerLoop Ready/Playing/Paused에서 각각 1.1초 이상 집계 0회, 로비 복귀 시 1회 갱신 |
| 실제 dev API | 새 QA 게스트 1개만 생성. 관통 해금→워터 캐논→관통 후속 강화의 저장·3웨이브 재접속·5웨이브 완료·중복 요청·프로필 보호·재화 불변 확인 |

검사 중 Editor 검증의 프레임 대기가 비활성 창에서 멈추는 문제를 확인해 테스트가 PlayerLoop를 요청하도록 보완했다. 테스트의 전체 선택 경로 탐색으로 바뀐 임시 스킬 상태는 실제 플레이 검증 전에 초기화한다. 실제 표시된 카드를 읽어 선택하며 검사 중 후보를 다시 추첨하지 않는다.

- [서버 테스트](FirstEntryTutorial/Revision-2026-11-03/backend-tests.txt)
- [Core](FirstEntryTutorial/Revision-2026-11-03/core-result.txt), [작은 화면 Play](FirstEntryTutorial/Revision-2026-11-03/play-750x1334.txt), [대형 화면 Play](FirstEntryTutorial/Revision-2026-11-03/play-1284x2778.txt), [실제 투사체](FirstEntryTutorial/Revision-2026-11-03/natural-play-result.txt)
- [dev 배포 메타데이터](FirstEntryTutorial/Revision-2026-11-03/deployment.json), [실제 API 결과](FirstEntryTutorial/Revision-2026-11-03/api-verification.txt), [선택 결과 JSON](FirstEntryTutorial/Revision-2026-11-03/api-verification.json)

![수리검 강화 3장과 캐릭터 말풍선](FirstEntryTutorial/Revision-2026-11-03/choice-1-ko-1284x2778.png)

추가 대표 캡처: [작은 화면 목표](FirstEntryTutorial/Revision-2026-11-03/ready-ko-750x1334.png), [일본어 선택](FirstEntryTutorial/Revision-2026-11-03/choice-1-ja-750x1334.png), [영어 연결 안내](FirstEntryTutorial/Revision-2026-11-03/network-en-750x1334.png), [일본어 손 안내](FirstEntryTutorial/Revision-2026-11-03/hint-ja-1284x2778.png), [완료](FirstEntryTutorial/Revision-2026-11-03/completed-ko-1284x2778.png).

iOS 실기기, 타이틀부터 실제 신규 계정으로 진행하는 Unity 온라인 전체 동선, 실통신 단절/강제 종료, 정확한 1170×2532·1170×2080 비율은 미검증이다. 기존 11월 2일의 131개 EditMode 회귀 결과는 과거 증거이며 이번 재실행 결과로 표시하지 않는다.

## 후속 변경: 말풍선 Dimmed 포커스

2026-11-03 후속 요청으로 목표·힌트·로비 안내에도 기존 Tutorial_1 Dimmed를 표시한다. 캐릭터와 말풍선은 밝게 유지하고 배경을 어둡게 하며, 안내가 사라지면 부모 루트와 함께 Dimmed도 숨긴다. 조준·로비 안내는 raycast를 통과시키고, 저장·실패·완료 모달은 기존처럼 입력을 차단한다. 카드 선택에서는 선택창이 소유한 Dimmed 한 장을 유지해 카드를 추가로 어둡게 만들지 않는다. 새 이미지·씬 오브젝트·서버 변경은 없다.

Main의 5웨이브 Play 검증에서 한국어·영어·일본어 안내별 딤 표시와 모달 여부에 따른 입력 차단을 확인했다. 대표 화면은 [Dimmed 목표 안내](FirstEntryTutorial/Revision-2026-11-03/dimmed-ready-ko.png), 실행 결과는 [후속 Play 검증](FirstEntryTutorial/Revision-2026-11-03/dimmed-play-result.txt)에 남긴다. 대형 노치 1284×2778 Editor 검증이며 실기기 결과는 아니다.
# 후속 변경: 말풍선 일시정지와 탭 진행 (2026-11-03 13:26 KST)

목표·카드 안내·도움말·로비 안내의 자동 닫힘을 제거했다. 캐릭터 말풍선은 독립 pause lease로 시간을 정지한다. 새 탭으로 설명을 닫으면 자신의 pause만 해제한다. 첫 목표·재도전·재접속 안내를 닫으면 전투가 시작된다. 카드 설명을 닫는 탭은 카드를 선택하지 않으며 카드 선택의 pause는 유지한다. 카드 적용 후에는 해당 행동의 설명을 탭으로 확인한다. 완료·실패·네트워크 안내는 화면 탭 또는 기존 버튼으로 진행한다. 저장 중에는 저장 완료 전 탭으로 건너뛰지 않는다.

기존 손은 unscaled time으로 반복하며 말풍선·Dimmed는 탭 전까지 유지한다. Dimmed의 raycast로 조준·카드·스테이지 버튼을 차단한다. 카드 위의 추가 Dimmed만 투명하게 만들어 원래 선택창 딤과 중복하지 않는다. 메시지 표시 전에 시작된 입력과 같은 프레임의 중복 진행을 차단한다. 새 UI·폰트 에셋을 생성하지 않았다.

Unity PlayerLoop 검증 PASS: 2026-11-03T04:26:06.6629730Z. 1284×2778 Device Simulator에서 ko/en/ja 실제 번역·폰트·줄수·넘침을 검사했다. 4초 초과 대기 유지, 전투 시계 정지, 정지 중 손 위치 변화, Input System 터치·마우스 press/release 진행, 다른 pause 소유권 유지, 카드 위치 raycast 차단, 5웨이브·3회 선택·402개 복구 경로·재도전·중단·웨이브3 재개·메뉴 복귀를 확인했다. 숨겨진 로비 알림은 정지/전투 중 집계 0회, 복귀 시 1회였다.

근거: [실행 결과](FirstEntryTutorial/Revision-2026-11-03/tap-pause-play-result.txt), [소스 해시와 범위](FirstEntryTutorial/Revision-2026-11-03/tap-pause-verification.json), [한국어 시작 안내](FirstEntryTutorial/Revision-2026-11-03/tap-pause-ready-ko.png), [영어 카드 안내](FirstEntryTutorial/Revision-2026-11-03/tap-pause-choice-1-en.png), [일본어 힌트](FirstEntryTutorial/Revision-2026-11-03/tap-pause-hint-ja.png). Main 씬은 이번 작업 시작 시점과 byte 동일하다. iOS 실기기와 이번 변경의 온라인 전체 동선은 미검증이며, 서버 코드는 변경·배포하지 않았다. 아래 기존 기록보다 이 후속 변경을 우선한다.
