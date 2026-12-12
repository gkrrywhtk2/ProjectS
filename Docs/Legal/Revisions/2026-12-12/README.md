# Shoot Shoot Hero 이용약관 및 개인정보 처리방침

**문서 시행일은 2026년 12월 12일이다.** 같은 날 17시 35분(한국 시간)에 한국어와 10개 번역본을 [공개 사이트](https://d2wx9yigc6yy84.cloudfront.net/ko/)에 게시했다. 기존 이용자 대상 별도 공지와 게임 내 재동의는 이번 배포에 포함하지 않았다.

## 웹 배포 확인

- [이용약관](https://d2wx9yigc6yy84.cloudfront.net/ko/terms/)과 [개인정보 처리방침](https://d2wx9yigc6yy84.cloudfront.net/ko/privacy/) 등 22개 문서를 검토용 ZIP의 본문과 대조했다. 버전 관리가 켜진 전용 버킷에 새 CSS를 먼저 올리고 HTML 37개를 동기화했다. 기존 CSS도 유지했다.
- CloudFront 전체 경로 무효화 요청 `I325EPNGZB5HLXV35JPS67R6Q3`의 완료를 확인했다. 공개 HTTPS 경로 63개에서 응답 코드 200과 배포 파일의 바이트 일치를 확인했다. 문서 22개와 한국어 단축 주소 2개의 끝 슬래시 유무, 언어별 홈과 루트, 404 문서 파일, CSS·JS를 검사했다.
- 문서별 시행일, 조항 수, 언어 선택 항목, 내부 링크 및 바로가기 대상도 확인했다. 외부 기관 링크의 응답이나 앱에서의 재동의 동작은 검사 범위에 포함하지 않았다.

## 언어별 문서

| 언어 | 이용약관 18개 조항 | 개인정보 처리방침 15개 항목 |
|---|---|---|
| 한국어 | [이용약관](TermsOfService-ko.md) | [개인정보 처리방침](PrivacyPolicy-ko.md) |
| 영어 | [이용약관](TermsOfService-en.md) | [개인정보 처리방침](PrivacyPolicy-en.md) |
| 일본어 | [이용약관](TermsOfService-ja.md) | [개인정보 처리방침](PrivacyPolicy-ja.md) |
| 독일어 | [이용약관](TermsOfService-de.md) | [개인정보 처리방침](PrivacyPolicy-de.md) |
| 스페인어(중남미) | [이용약관](TermsOfService-es-419.md) | [개인정보 처리방침](PrivacyPolicy-es-419.md) |
| 프랑스어 | [이용약관](TermsOfService-fr.md) | [개인정보 처리방침](PrivacyPolicy-fr.md) |
| 포르투갈어(브라질) | [이용약관](TermsOfService-pt-BR.md) | [개인정보 처리방침](PrivacyPolicy-pt-BR.md) |
| 포르투갈어(포르투갈) | [이용약관](TermsOfService-pt-PT.md) | [개인정보 처리방침](PrivacyPolicy-pt-PT.md) |
| 러시아어 | [이용약관](TermsOfService-ru.md) | [개인정보 처리방침](PrivacyPolicy-ru.md) |
| 태국어 | [이용약관](TermsOfService-th.md) | [개인정보 처리방침](PrivacyPolicy-th.md) |
| 베트남어 | [이용약관](TermsOfService-vi.md) | [개인정보 처리방침](PrivacyPolicy-vi.md) |

이전 11월 16일 약관과 11월 27일 처리방침은 Git의 `b566a8b6e` 시점에 보존돼 있다. [라이브 서비스 검토서](../../LiveServiceReadinessReview-2026-12-12.md)의 미해결 사항은 아래와 같다.

## 이번에 결정한 범위

- 현행 만 13세 이상 대상 기준을 유지했다. 국내 만 14세 이상으로 조정할지에 대한 결정은 보류했다. 실제 연령 확인이나 법정대리인 동의 절차를 구현하지 않았다.
- 현재 고지된 회사명, 주소, 이메일을 유지했다. 보호책임자 성명, 담당 부서·전화번호, 대표자, 사업자등록번호와 통신판매업 신고 정보는 추가하지 않았다. 이 결정으로 법령상 공개 의무가 면제되지는 않는다.
- 한국어 원문의 대한민국 법령과 적용 범위를 유지해 번역했다. 각 국가의 법률 검토나 원어민 감수는 진행하지 않았다. 게임의 동의 버전, 스토어 설정과 서버 동작은 유지했다.

## 공개 후에도 남은 검토 사항

| 대상 | 판단하거나 검증할 내용 |
|---|---|
| 약관 2조, 처리방침 1·13항 | 국내 만 13세 이용자가 직접 체크할 수 있는 상태다. 동의가 필요한 처리는 법정대리인의 동의와 확인이 선행돼야 한다. 현재 앱은 이를 보장하지 않는다. 본문 안내만으로 해결되지 않는다. [개인정보 보호법 제22조의2](https://www.law.go.kr/LSW/lsLinkCommonInfo.do?chrClsCd=010202&lsJoLnkSeq=1020398521) |
| 처리방침 14항, 약관 18조 | 개인정보 보호책임자 성명 또는 관련 부서 명칭과 전화번호 등 연락처 표시 요건이 남아 있다. 실제 판매 주체와 통신판매 신고 여부에 따른 거래 단계의 표시사항도 따로 검토한다. [개인정보 보호법 제30조](https://www.law.go.kr/LSW/lsLinkCommonInfo.do?chrClsCd=010202&lsJoLnkSeq=1025127653) · [전자상거래법 제13조](https://www.law.go.kr/LSW/lsLinkCommonInfo.do?lsJoLnkSeq=1027063329) |
| 처리방침 1~6항 | 기존 필수 체크에 맞춰 기본 계정과 진행 기록은 동의, 요청한 로그인·결제·문의 등은 계약 이행, 의무 보존은 법령으로 구분한 안이다. 각각의 필요성과 최소 수집 범위, 특히 프로필·순위·보상 기록을 필수로 받을 근거와 광고 처리를 검토한다. 선택 사항은 분리한다. [제15·16조](https://www.law.go.kr/LSW/lsLinkCommonInfo.do?lsJoLnkSeq=1029334879) · [제22조](https://www.law.go.kr/lsInfoP.do?lsId=011357) |
| 처리방침 7·8항 | AWS·CloudFront, Google 로그인·Play·UMP·광고·Gmail, Apple 인증·결제에 대해 회사가 이전하는 자료와 상대방이 직접 수집하는 자료를 구분한다. 실제 계약 주체·연락처, 국가, 항목, 시기·방법, 목적, 기간, 거부 방법·영향과 법적 근거를 흐름별로 확정해야 한다. 사업자 정책 링크만으로 충분하지 않다. [제28조의8](https://www.law.go.kr/LSW/lsLinkCommonInfo.do?chrClsCd=010202&lsJoLnkSeq=1029334743) · [시행령 제31조](https://www.law.go.kr/LSW/lsLinkCommonInfo.do?lsJoLnkSeq=1029331787) |
| 처리방침 6·9·10항 | 현행 공개본의 로그 보존 기간을 유지했다. 현재 설정과 임시 진단 로그 정리, 백업, 문의 종료 후 파기, 탈퇴 식별값의 보관 근거·만료 기준, 별도 보관되는 거래 이력을 확인한다. 유예 후 실제 삭제와 Apple 인증 철회, 완료 안내 방식도 검증한다. [전자상거래법 시행령 제6조](https://www.law.go.kr/lsLinkCommonInfo.do?lsJoLnkSeq=1018638379) · [Apple 계정 삭제 지침](https://developer.apple.com/help/app-review/guideline-reference/5-1-1-account-deletion) |
| 약관 5~10조 | 합산 젬 잔액에서 미사용 유료분을 산정하는 기준, 보너스·부분 환불, 다른 계정의 광고 제거 권한 이전 시 안내, 스토어별 복원, 미성년자 취소 및 청약철회 제한의 구매 전 고지를 점검한다. 구매 전 상자 확률 노출과 국내 표시 범위도 확인한다. [전자상거래법 제17·18조](https://www.law.go.kr/LSW/lsLinkCommonInfo.do?chrClsCd=010202&lsJoLnkSeq=1029561303) · [게임산업법 제33조](https://www.law.go.kr/LSW/lsLinkCommonInfo.do?chrClsCd=010202&lsJoLnkSeq=1025570491) |
| 약관 11·14·16조 | 제재 사전 통지와 이의 처리, 서비스 종료 30일 전 공지와 종료 후 최소 30일 환불 대응, 약관 개정 일반 7일·중요 변경 30일 전 고지는 운영 제안이다. 모두에게 일률적으로 적용되는 법정 기한으로 간주하지 않는다. 실제 수단과 인력을 확인한 후 확정한다. [공정위 표준약관 개정 설명](https://www.korea.kr/news/policyNewsView.do?newsId=156617123) |

## 생성과 적용

- [한국어 원본](../../../../LegalSite/revision_ko.py)과 [번역 원본](../../../../LegalSite/locales/)을 사용한다. 저장소 루트에서 `python3 -B LegalSite/build_site.py`와 `python3 -B LegalSite/preview_revision.py`를 실행하면 사이트와 검토본이 생성된다. 미리보기 첫 페이지는 `LegalSite/preview/2026-12-12/index.html`이다.
- 언어별 목차와 결제·환불, 동의 안내, 계정 삭제 바로가기를 제공한다. 원문과 같은 한국어 외부 지원 문서로 연결한다.
- **공지와 시행 시점**을 구분한다. 약관 제16조는 일반 변경 7일 전, 중요하거나 불리한 변경 30일 전 공지를 정한다. 기존 이용자에 대한 종전 약관의 변경 절차와 실제 사전 공지 이력, 재동의 시점 및 경과조치를 확인한다. 오늘을 시행일로 기재한 사실만으로 기존 이용자에 대한 절차가 완료되지는 않는다.
- Apple 결제는 [12월 10일 점검](../../../Reports/IosProductionIapPreflight-2026-12-10.md) 당시 운영 결제가 비활성 상태였다. 출시 시점의 기능과 실제 전송, [동의 버전](../../../../Assets/Scripts/UI/TermsAgreementStore.cs), 신규·전환 계정, 앱의 내용 보기, 외부 삭제 경로와 스토어 신고를 확인한다.
