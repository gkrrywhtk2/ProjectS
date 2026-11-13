# 언어 선택 국기 연결

2026-11-14. 기존 `Assets/Resources/CountryFlags` 스프라이트를 언어 카탈로그의 `flagResourcePath`에 연결했다. 기존 한국어·영어·일본어의 씬에 작성된 아이콘과 포르투갈어 두 지역의 연결은 유지한다.

| 언어 코드 | 사용한 기존 아이콘 |
| --- | --- |
| `fr` | `CountryFlags/FR` |
| `de` | `CountryFlags/DE` |
| `ru` | `CountryFlags/RU` |
| `es-419` | `CountryFlags/MX` |
| `th` | `CountryFlags/TH` |
| `vi` | `CountryFlags/VN` |

`es-419`는 중남미 스페인어다. 멕시코 국기는 기존 에셋을 이용한 대표 표시이며 중남미 전체가 멕시코라는 뜻은 아니다. 프로젝트에서 중남미 전체를 나타내는 별도 공통 아이콘은 찾지 못했다. 여섯 표시용 국기 이미지는 모두 기존 에셋에 있다.

- Unity 원본 Editor Edit Mode에서 카탈로그·기존 언어·국기 연결 회귀 52/52 통과: `Logs/LocalizationRegressionFix/language-flags-edit.xml`.
- Unity Editor Play Mode에서 11개 언어를 110회 왕복하고 실제 언어 버튼 11개를 눌러, 카탈로그의 스프라이트와 선택된 국기 표시가 일치하는지 검사했다: `Logs/LocalizationRegressionFix/language-flags-playmode.xml`.
- 실제 Main 설정 화면을 복제하여 11개 언어와 두 화면 비율(1170×2532, 1170×2080)을 캡처했다. 생성된 22개 프레임의 작업 실패 및 언어명 텍스트 넘침·잘림 경고는 0건이다: `Logs/LanguageFlags-2026-11-14/portrait/`, `Logs/LanguageFlags-2026-11-14/compact/`.
- 국기는 기존 동적 언어 버튼의 생성 시점에 로드한다. 매 프레임 로드하거나 새로운 국기 이미지를 제작하지 않는다. 실제 모바일 기기와 전체 설정 동선은 별도 검증이다.
