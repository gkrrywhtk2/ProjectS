# 영웅 구매 최종 확인 팝업의 표시 순서

2026-11-09 KST. 영웅 상세의 Spine 캐릭터는 UI 정렬 레이어의 순서 1, 캐릭터 장식 Canvas는 순서 10을 사용하지만 `HeroDetail.finalCheckUI`는 별도 Canvas 없이 기본 순서 0을 따랐다. 이 때문에 캐릭터가 구매 확인 팝업의 제목을 가렸다.

Main의 `UIRoot/Canvas/Hero_Detail/FinalCheck`에만 Canvas와 GraphicRaycaster를 추가했다. Canvas는 기존 UI 정렬 레이어에서 `overrideSorting = true`, 순서 100을 사용한다. 딤과 팝업 전체가 캐릭터보다 앞에 표시되며, 새 Canvas의 버튼이 입력을 계속 받도록 자체 레이캐스터를 연결했다. 런타임 구매 코드·활성화 조건·버튼 이벤트·텍스트·RectTransform·캐릭터의 기존 정렬은 유지했다. 씬 변경은 FinalCheck의 컴포넌트 목록 1개와 추가 컴포넌트 블록 2개뿐이다.

원본 Unity 6000.3.13f1 Editor·Metal·iOS 대상의 1170×2532 격리 화면에서 실제 Spine 메시를 생성해 캐릭터 8종의 수정 전후 16개 화면을 캡처했다. 수정 전 화면은 검증 복사에서 새 Canvas/레이캐스터만 제거해 비교했다. 요청 이미지의 노란 캐릭터(index 3)에서 팝업 제목이 온전히 보이고 캐릭터가 딤 뒤로 들어가는 것을 시각 확인했다. 8종 모두 실제 `HeroDetail`의 열기·닫기·재열기·확인 후 닫힘과 로컬 구매 콜백 1회를 검사했고, 렌더 후 확인·닫기 버튼의 레이캐스트 16개가 통과했다. 격리 확인 콜백은 서버 구매를 호출하지 않는다.

일부 반복 프리뷰 캡처(index 6의 수정 후 등)에서는 TMP 메시 정보가 있어도 글자가 이미지에 나오지 않는 현상이 남아 해당 텍스트 시각 결과는 통과로 표시하지 않는다. Main 프리뷰를 여는 동안 중복 Global Light 2D 콘솔 로그도 발생했으며 프리뷰 씬은 종료했다. 실제 Play Mode 확인은 BackendStartup 로딩 단계에서 영웅 화면에 도달하지 못해 미완료로 남겼고, Play Mode를 종료해 Main으로 복귀했다. 실제 구매 동선·물리 iOS 기기·다른 화면 비율·TestFlight는 미검증이다.

기존 미커밋 씬 변경과 앞선 SkillFrame 폰트 유지 예외를 보존했다. HeroDetail 구매 코드·텍스트·배치 블록과 폰트 파일 39개의 해시가 동일하다. 근거와 백업은 `Logs/HeroPurchasePopupSorting/verification.json`, `source-verification.json`, `captures-final.json`, `captures/`, `before/`에 있다. 원본 Editor의 `Library/KoreanTypography.request`에 `hero-purchase-sorting-3`을 기록하면 해당 캐릭터의 격리 검증을 다시 실행할 수 있다.
