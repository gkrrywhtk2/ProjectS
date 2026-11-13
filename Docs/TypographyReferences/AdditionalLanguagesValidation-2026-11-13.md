# 여섯 언어 적용 및 검증 기록 — 2026-11-13

## 적용 상태

- 프랑스어 `fr`, 독일어 `de`, 러시아어 `ru`, 중남미 스페인어 `es-419`, 태국어 `th`, 베트남어 `vi`를 기존과 같은 Unity Localization Locale·String Table·Addressables·`ProjectSLanguageCatalog` 경로에 연결했다. 여섯 언어는 카탈로그의 `Released` 상태이며 설정 화면에서 선택할 수 있다. `es-419`의 숫자 표시 문화권은 `es-MX`다.
- 27개 컬렉션, 1,001개 키의 여섯 언어 값 6,006개를 채웠다. 기기 내 번역 초안을 사용하고 스킬, 몬스터, 전투, 상점, 튜토리얼, 보상과 주요 UI 문구를 문맥에 맞춰 수정했다. **전체 6,006개 항목이 원어민 전문 검수를 통과한 것은 아니다.** 구조 검증 통과와 번역 의미·자연스러움의 전문 검수는 별개다.
- 설정 목록의 자국어 이름은 해당 언어의 서체를 사용한다. 비동기 String Table 로딩이 끝나기 전에 이전 문구에 새 폰트를 적용하지 않도록 직접 연결된 `LocalizeStringEvent`와 `UiTextStyle`의 순서를 보정했다. 초기 로딩 실패 또는 로컬라이저 비활성화 시 라벨 복구 경로도 추가했다.
- 프랑스어·독일어·스페인어는 기존 Sen을 재사용한다. 러시아어·베트남어는 Noto Sans 500/700/800 TMP를 공유하고, 태국어는 Noto Sans Thai 500/700/800 TMP를 사용한다. 원본·라이선스·출처 및 해시는 `Assets/FontDownload/International`과 `Assets/FontDownload/Thai`에 있다. 역할별 아틀라스 중복을 만들지 않는다.
- 영웅 카드 경험치, 하단 메뉴, 태국어 일시정지 제목, 스킬 상세·잠금 카드, 스킬 선택 카드, 결과 보상 제목과 전투 HUD 스테이지명을 실제 소유자·문구에 맞춰 필요한 언어에만 조정했다. 결과 화면은 실제 아이콘 애니메이션 마지막 위치와 `ResultManager`의 제목 갱신을 각각 확인했다. 한국어·영어·일본어·포르투갈어의 해당 수정 전후 화면을 비교했다.
- 현 소스 기준 Main 씬 SHA-256: `3e20f758105f1b7cf4043585562412c6a1b7a0392d59960fc774282316d1af9f`. 작업 전부터 존재하던 다른 미커밋 변경과 삭제는 일괄 복원하지 않았다.

## 한국어 Bold TMP

작업 중 변형됐던 `NotoSansKR-Bold SDF.asset`은 기록된 사용자 작업 전 원본으로 복구했다. 그 원본은 `m_ClearDynamicDataOnBuild: 1`이었고, 별도 Unity 프로젝트의 빌드 및 에디터 종료에서 TMP가 동적 글리프를 비워 에셋이 변경되는 현상을 재현했다. 기존 98개 글리프, 아틀라스, 머티리얼과 GUID `cfd44f9dd527e451b895f9144bd0a50e`를 보존하면서 해당 설정만 `0`으로 변경했다. 변경 전 SHA-256은 `ea7434995edcc691669e9916bd5cca4c1ee98155dec0d55e5c9ececeff41b2f5`, 변경 후는 `d1a3cd8759dc21691bf98e26716335205d0046545f176c18a3f8aac2c335264e`다. 설정을 되돌리면 파일 바이트 전체가 변경 전과 일치한다. 별도 프로젝트에서 Addressables 빌드, iOS 내보내기 및 에디터 종료 후 변경 후 해시가 유지됐다. 빌드 사전 검사도 미리 채워진 폴백 폰트가 삭제 설정을 갖는 경우를 감지한다.

일본어 Bold TMP는 기록된 사용자 작업 전 SHA-256 `22a005498be930059cd27ea17f1a48c9989550b485f5770251e3519810e08e43`를 유지했다. 관련 근거는 `Logs/LocalizationRegressionFix/korean-bold-exact-recovery.txt`, `korean-bold-after-reimport.txt`, `Logs/AdditionalLanguages/isolated-addressables-protected.log`에 있다.

## 검증 결과

- 실제 프로젝트 카탈로그에서 Unity Play Mode 언어 간 110회 전환, 설정 버튼 11개 클릭, 실제 몬스터 데이터 121개 조합을 검사했다. 누락 글리프와 몬스터 팝업 넘침은 0건이었다. 초기 로딩 복구·비활성 설정 화면 재활성화 포함 4/4 통과: `Logs/LocalizationRegressionFix/released-eleven-runtime-final.xml`. 실패한 Addressables 작업 핸들을 이용한 로딩 실패 검사는 합성 콜백 검사이며 실제 네트워크 장애 통합 검사는 아니다.
- Unity Edit Mode에서 기존 언어와 신규 언어의 설정·계정 초기화·결과·로비 갱신·폰트 빌더·상점 타이머 등 관련 171/171 통과: `Logs/LocalizationRegressionFix/edit-regression-released-final-v2.xml`. 활성 출시 언어가 추가되며 프랑스어를 미지원으로 가정하던 테스트를 실제 미지원 언어로 고쳤다. 한국어 정적 연결 검사에서는 Music이 실제로 `settings.music`에 연결돼 있었는데 검증 목록이 `settings.sfx`를 기대하던 오류를 고쳤고, 포르투갈어 키 개수를 과거 991개에 고정하던 검사도 현재 목록 기준으로 수정했다.
- 실제 상품 바인딩·복제·폭 변경과 상점 타이머, 기존 및 신규 11개 언어의 상점 레이블을 포함한 별도 상점 Edit Mode 검사 36/36 통과: `Logs/LocalizationRegressionFix/shop-eleven-full-localization.xml`.
- Unity Localization 구조 검사는 Locale 11개, 컬렉션 27개, 키 1,001개, 번역 항목 11,011개, 오류 0건이다. 기존 선택적 레거시 참조 경고 52건은 남아 있다: `Logs/LocalizationRegressionFix/additional-final-data-after-cleanup.json`.
- 폰트 빌더를 실제 출시 프로필에 재실행하는 검사에서 기존 GUID·프로필·폴백이 보존됐고, 11개 언어의 32개 프로필별 폰트 검사에서 필요한 고정 문구의 누락 글리프가 없었다: `Logs/AdditionalLanguages/font-character-diagnostics.txt`.
- 1170×2080 Editor 캡처는 신규 언어의 확장 화면 144장과 기존 언어를 포함한 설정·언어 목록·일시정지·상점·콘텐츠 화면 55장이다. 상점 타이머는 실제 `ShopManager` 소유 메서드로 선택 언어를 적용했다. 일부 긴 텍스트의 TMP 사각형 경고는 남아 있으므로 예외 0건을 전체 UI의 시각 합격으로 해석하지 않는다. 결과: `Logs/AdditionalLanguages/expanded-compact-final/report.json`, `core-compact-final/report.json`.
- 실제 `SkillInfo.Refresh` 스킬 121개 화면, 잠긴 스킬·최대 보유량 33개 화면, `RandomSkillFrame.Init` 선택지의 신규 언어 조합 738개를 확인했다. 변경 범위의 선택지 넘침·겹침 감사는 0건이다. 결과: `Logs/AdditionalLanguages/skill-captures/report.json`, `skill-locked/report.json`, `choice-captures/report.json`.
- Unity Device Simulator 1284×2778에서 실제 프로젝트 카탈로그의 11개 언어, 로딩 팁 77개, Safe Area 및 화면 재사용을 확인했다. Ready+팁과 Playing/Paused/Clear/GameOver 각 120프레임에서 숨겨진 로비 집계가 실행되지 않았고, Ready 복귀 시 한 번 갱신됐다. 테스트 1/1: `Logs/LocalizationRegressionFix/playerloop-eleven-released-safearea.xml`, `Logs/AdditionalLanguages/playerloop-original/`. 이는 격리된 Editor PlayerLoop 측정이며 전체 전투 FPS 측정이 아니다.
- 격리 Editor의 TMP 역할·공유 머티리얼 조회 11,000회는 약 14.5ms였다. 아틀라스 텍스처의 Editor 합계는 기존 다섯 언어 65,021,345바이트, 11개 언어 77,610,050바이트다. 중복 제거한 Editor 텍스처 합계로서 모바일 실제 상주 메모리가 아니다. 근거: `Logs/AdditionalLanguages/editor-memory-cache-before-release.json`.
- 별도 프로젝트에서 iOS Addressables 빌드 및 iOS Development Xcode 프로젝트 내보내기에 성공했다. 내보낸 `Info.plist`와 `.lproj`에 11개 언어가 포함됐다. 오류 0, 경고 2개는 Addressables 프로필 값과 Unity Cloud 심볼 업로드 인증에 대한 것이다. 내보낸 프로젝트는 `Logs/AdditionalLanguages/iOS-Development-20261113`에 보존했고, 임시 Unity 프로젝트 복제본은 제거했다. 결과: `Logs/AdditionalLanguages/isolated-addressables-protected-result.txt`, `isolated-ios-export-persistent-result.txt`, `isolated-ios-export-check.json`.
- 생성된 서버 언어 계약 및 기본 우편 문구로 프로필 저장, 관리자 우편, 기존 언어 및 확장 계약 테스트를 실행했다. 프랑스어를 미지원으로 가정하거나 언어 수를 8개에 고정하던 기존 테스트를 데이터 기반으로 수정했다. 관련 Python 테스트 71개가 통과했다.

## 별도 범위와 남은 확인

- 기존 일본어·포르투갈어 잠긴 스킬 일부 설명과 기존 포르투갈어 전투 HUD의 긴 스테이지명은 신규 변경 전부터 겹침이 있는 기준 화면으로 확인됐다. 이번 변경에서 기존 승인 화면을 임의로 변경하지 않았으며 신규 언어 회귀와 구분한다.
- Xcode 프로젝트 내보내기는 실제 iOS 설치·실기기 표시·프레임 시간·메모리 시험이 아니다. Android, 전체 플레이 동선, 실제 서버 왕복과 원어민 전수 검수도 확인하지 않았다.
- 당시 생성한 서버 언어 계약은 배포하지 않았다. 이후 코드 기반 메시지 및 언어 독립 프로필 저장으로 바꾸는 로컬 변경은 `Docs/LocalizationMessageCodes.md`에 기록한다. 이 변경도 실제 서버에 배포하거나 온라인 왕복을 검증하지 않았다. 현재 배포된 서버 버전은 확인되지 않았으므로 적용 전 새 언어 저장이 거부될 가능성은 남아 있다.
