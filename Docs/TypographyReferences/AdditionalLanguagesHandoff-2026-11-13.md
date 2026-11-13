# 여섯 언어 추가 작업 인계 — 2026-11-13

> **후속 작업 결과:** 아래는 중단 당시의 과거 기록이다. 여섯 언어는 현재 프로젝트 카탈로그에서 `Released`이며 실제 적용·빌드·회귀 결과와 남은 전문 번역 검수, 실기기·서버 배포 범위는 [최신 적용 및 검증 기록](AdditionalLanguagesValidation-2026-11-13.md)을 기준으로 한다. 아래의 `Development`, 영웅 카드 미적용, 마지막 씬 해시 등은 현재 상태가 아니다.

## 과거 중단 시점 기록

사용자의 요청으로 작업을 중지했다. 이후 이 파일과 [진행 기록](AdditionalLanguagesProgress-2026-11-13.md)을 함께 읽고 이어서 작업한다. 기존 미커밋 변경 사항과 사용자 작업을 보존하며 `git reset`, 무분별한 `git restore`, 전체 씬 저장은 하지 않는다.

## 현재 상태

- 프랑스어 `fr`, 독일어 `de`, 러시아어 `ru`, 중남미 스페인어 `es-419`, 태국어 `th`, 베트남어 `vi`의 Unity Localization Locale·String Table과 폰트 프로필을 만들었다. 27개 컬렉션의 1,001키에 여섯 언어 초안이 들어 있다. 일부 문구는 게임 문맥에 맞게 직접 보정했으나 전체 전문 번역 검수는 끝나지 않았다.
- **여섯 언어는 아직 `Development`이며 실제 설정 목록에 표시되지 않는다.** 미완료 UI와 번역·회귀 검증이 남아 있어 출시 상태로 바꾸지 않았다. 사용자의 목표는 기존 한국어·영어·일본어와 같은 파이프라인과 UX로 실제 선택 가능하게 완료하는 것이다.
- 언어 선택 목록과 설정 화면은 기존 `ProjectSLanguageCatalog`, `ProjectSLocalization`, Unity Localization과 `UiTextStyle`을 이용한다. `LocalizeStringEvent`가 실제로 완료한 테이블의 언어에 폰트를 맞춰 비동기 언어 왕복 중 이전 문장에 새 폰트가 적용되는 문제를 고쳤다. 동적 자국어 이름은 해당 언어의 서체를 사용한다.
- 공식 Noto Sans Thai 및 Noto Sans의 500/700/800 원본·라이선스·출처와 TMP 에셋을 추가했다. 프랑스어·독일어·스페인어는 기존 Sen, 러시아어·베트남어는 동일 Noto Sans TMP를 공유한다. 태국어·베트남어 조합 부호 적용 및 언어 왕복 복원 검사가 있다.
- Main 씬에는 설정·홈·우편함·상점 등 일부 언어별 배치를 적용했다. 상점 확률 행의 네 언어 보정과 태국어 몬스터 제목 보정은 해당 컴포넌트/프리팹 인스턴스만 변경했다. 각 변경 전후 대상 외 씬 바이트가 동일한 것을 확인했다. 마지막으로 기록한 Main SHA-256은 `913134bd899d09bd00a19fd1244bba6ab951353c9aec81d787a16ce483e8c58f`이다.
- 중지 시점에 `Library/RegressionFailure.request`는 없었다. 원본 에디터는 마지막 확인 당시 Main 씬을 연 비재생 상태였고 씬은 dirty가 아니었다. 이후 상태는 다시 확인해야 한다. 원본 에디터의 마지막 컴파일보다 `ProjectSAdditionalLanguageCapture.cs`와 `ProjectSAdditionalLanguageLayout.cs`가 나중에 변경되어, 안전한 시점에 다시 컴파일해야 한다. 사용자가 Play 중이거나 씬에 저장하지 않은 변경이 있으면 중단하거나 씬을 교체하지 않는다.

## 중요한 보존 사항

- **한국어 Bold TMP의 의도치 않은 변경은 2026-11-13 후속 작업에서 복구했다.** Git의 미참조 blob `9a42ac3c75aa32d5832d2407436fff5b53c3a440`에서 작업 시작 당시의 사용자 미커밋 원본을 찾아 기록된 SHA-256 `ea7434995edcc691669e9916bd5cca4c1ee98155dec0d55e5c9ececeff41b2f5`과 일치시켰다. 원본 Unity Editor에서 폰트·머티리얼·아틀라스가 dirty가 아님을 확인한 뒤 복구하고 GUID `cfd44f9dd527e451b895f9144bd0a50e`를 유지했다. 근거: `Logs/LocalizationRegressionFix/korean-bold-exact-recovery.txt`. 변경 전 원본 사본은 `Logs/AdditionalLanguages/KoreanBold-prework-recovered.asset`, 변경 후 사본은 `Logs/AdditionalLanguages/KoreanBold-post-mutation-preserved.asset`이다. 한국어 화면 회귀는 별도로 다시 확인한다.
- 일본어 Bold TMP는 작업 시작 시 해시 `22a005498be930059cd27ea17f1a48c9989550b485f5770251e3519810e08e43`와 일치한다. 기존 Sen은 새 언어에 필요한 글리프 준비로 변경되어 있다. 기존 TMP GUID는 유지했다.
- `git status`에는 이 작업 외에도 시작 전부터 있던 변경과 삭제가 섞여 있다. 파일별 출처를 확인하기 전 일괄 정리하지 않는다. `Logs/`의 캡처·결과와 `/private/tmp`의 보조 스크립트는 로컬 증거이며 임시 파일은 사라질 수 있다.

## 실행한 검증과 한계

- Unity Localization 검사: 11 Locale, 27 컬렉션, 1,001키, 11,011개 항목, 오류 0건, 기존 선택적 참조 경고 52건. 결과: `Logs/LocalizationRegressionFix/additional-languages-after-all-copy-review.json`. 번역 의미의 통과를 보장하는 검사는 아니다.
- 격리 Unity Editor Play Mode의 설정 화면 11개 언어 간 전환 110회와 몬스터 데이터 121개 조합에서 누락 글리프 0건이었다. 태국어 제목 높이는 이때 **임시 런타임 후보**로 시험했고, 이후 동일한 보정을 씬 인스턴스에 저장했다. 저장된 최종 씬으로 이 Play Mode 검사를 재실행해야 한다. `Logs/LocalizationRegressionFix/locale-sync-candidate-v8-play.xml`, `locale-sync-candidate-v8-glyphs.txt`, `locale-sync-candidate-v8-monster-overflow.txt`.
- 같은 후보에서 기존 언어를 포함한 Edit Mode 검사 151/151이 통과했다. 이후 추가한 영웅 카드 캡처·감사 코드와 저장된 최종 씬을 포함한 최종 재실행은 아직 하지 않았다. `Logs/LocalizationRegressionFix/locale-sync-candidate-v8-edit.xml`.
- 실제 GUI Unity Editor의 PlayerLoop에서 테스트용 복사본에만 여섯 언어를 Released로 설정하여 11개 언어의 스테이지 진입 화면 재사용을 확인했다. 전투 상태 120프레임에서 숨겨진 로비 갱신 0회, Ready 복귀 시 1회였고 테스트 1/1 통과했다. `Logs/LocalizationRegressionFix/playerloop-isolated-playerloop-multilingual.xml`, `Logs/AdditionalLanguages/playerloop-multilingual-captures`. 전체 전투 FPS나 iOS 실기기 통과 결과는 아니다.
- 상점 확률 행 스크롤 화면 6장과 몬스터 팝업 33장을 격리 Editor에서 캡처했다. 태국어 제목 씬 인스턴스 보정 전후 기존 다섯 언어의 몬스터 화면 15장은 바이트 단위로 동일했다. `Logs/AdditionalLanguages/isolated-scene-commit-captures`, `Logs/AdditionalLanguages/isolated-monster-title-probe`.
- Editor의 11,000회 공유 머티리얼 캐시 조회와 아틀라스 크기를 별도로 측정했다. 이는 기기 메모리나 실전 프레임 측정이 아니다. iOS 시뮬레이터는 설치되어 있으나 시험하지 않았고, 확인 당시 물리 iPhone은 unavailable이었다.

## 다음 작업

1. [공통 타이포그래피 정책](MultilingualTypographyPolicy.md), 기존 언어별 정책과 `Assets/_Locale/FontManagerGuide.md`를 다시 읽고, 현 소스·씬 상태와 사용자 미커밋 변경을 확인한다.
2. 저장된 최종 씬에서 11개 언어 전환·설정창 재활성화·복제·몬스터 121개 조합 및 기존 언어 Edit/Play 회귀를 다시 실행한다. `ProjectSTypographyFramePlayModeTests.ElevenLocalePickerCallbacksAndRoundTrips`는 `ProjectSAdditionalLanguageCapture.VerifyElevenLocaleRuntimeRoundTrips`를 호출한다. 테스트는 격리 프로젝트에서 실행하고 사용자 작업 중인 씬을 닫지 않는다.
3. 영웅 카드의 실제 `HeroHome_HeroCard.sliderText`를 `99999/100000`으로 Bind한 Editor 캡처에서 숫자가 레벨 배지에 겹쳤다. `Assets/Editor/Localization/ProjectSAdditionalLanguageLayout.cs`의 여섯 언어별 `size.x = 174`, `positionOffset.x = 8`은 **검증 전 후보**일 뿐 프리팹에 적용되지 않았다. `ProjectSAdditionalLanguageCapture.CaptureHeroCardsPilot`과 `AuditHeroCards`도 작성했지만, 사용자의 중지 요청으로 실행을 종료하여 결과가 없다. 실제 표시·숫자 최대 범위·배지와의 충돌 및 기존 다섯 언어 화면을 확인하고 필요한 경우 해당 소유 텍스트에만 보정한다.
4. `Logs/AdditionalLanguages/expanded-captures/report.json`의 남은 화면 경고를 실제 소유자와 Bind 순서로 분류한다. 일부 캡처는 샘플 데이터 또는 비활성화한 소유자를 사용한다. 특히 결과 화면의 원본 `DEFEAT` 표시는 `ResultManager`를 끈 미리보기이므로 실제 현지화 결과로 판단하지 말고 `ResultManager`의 실제 갱신을 검증한다. 영웅 상세, 하단 메뉴, 러시아어 던전 설명 등도 잘림·겹침을 확인한다.
5. 여섯 언어의 남은 게임 문맥·자연스러움과 중남미 스페인어 표현을 검토하고, 실제 UI의 글리프·마스크·외곽선·수치와 풀링·씬 이동을 검사한다. 빌더 및 마이그레이션 재실행이 승인된 프로필과 GUID를 보존하는지도 확인한다.
6. 실제 빌드와 가능한 기기에서 언어 전환·메모리·성능을 확인한다. 검증이 끝난 뒤에만 카탈로그를 Released로 변경하고 Unity Localization의 bootstrap/deployment 데이터와 Addressables를 기존 절차로 재생성해 설정에서 실제 선택 가능하게 한다. 미확인 언어·기기·동선을 통과로 표시하지 않는다.

사용자 요청 직후 진행 중이던 격리 Unity 영웅 카드 캡처 프로세스는 종료했다. 해당 실행은 실패나 통과 결과가 아닌 **중단**이다.
