# 빌드 결과물 Google Drive 보관

이 Mac에서는 Google Drive 데스크톱 앱의 파일 스트리밍과 내 드라이브의 `ProjectS Build Archives`를 사용한다. 연결 경로는 `~/Library/Application Support/ProjectS/build-archive.json`에 저장한다. 다른 Mac이나 계정에서는 해당 폴더를 만들고 경로를 별도로 설정해야 한다.

`Tools/GooglePlay/build.sh`가 서명과 검증에 성공하면 AAB, 디버그·심볼 폴더와 빌드 기록을 tar.gz로 복사한다. `Tools/TestFlight/build.sh`는 아카이브와 관련 기록을 복사하고, TestFlight 업로드가 성공하면 업로드 기록과 Xcode가 갱신한 아카이브 `Info.plist`를 별도의 tar.gz로 복사한다. 서명 키, 서버 복구 자료, Unity 작업 프로젝트, Xcode 내보내기와 DerivedData는 복사하지 않는다.

출력의 `Drive copy queued`는 로컬 Drive 폴더에 복사됐다는 뜻이며, 클라우드 업로드 완료를 의미하지 않는다. 정리 단계는 Google Drive 파일 식별자와 macOS File Provider의 업로드 완료·오류·충돌 상태를 확인하고, 백업의 각 파일과 로컬 원본을 비교한다. TestFlight는 스토어 업로드 성공과 빌드·업로드 두 백업을 모두 확인한 뒤에만 정리한다. 대기 시간은 기본 900초이며 `PROJECTS_DRIVE_SYNC_TIMEOUT_SECONDS`로 조정할 수 있다. 확인하지 못하면 정리를 중단하고 재시도 자료를 남긴다.

검증 후 iOS의 Xcode 내보내기와 DerivedData를 정리하되 재업로드 검사에 필요한 `Xcode/Podfile.lock`, 환불 QA의 네이티브 소스와 기록을 보존한다. 앱·프로필별로 최신과 직전 성공 xcarchive는 로컬에 남긴다. 그보다 오래된 xcarchive는 해당 빌드가 이미 정리됐고 Drive 백업과 다시 일치함이 확인된 경우에만 로컬에서 지운다. 백업이 없거나 확인할 수 없는 이전 빌드는 그대로 둔다. Android는 백업한 디버그·심볼 폴더만 정리하고 Google Play 업로드에 필요한 AAB와 기록을 남긴다. 격리 Unity 작업 프로젝트, 원본 프로젝트, 서명 키와 서버 복구 자료도 보존한다. 검증한 Drive 백업은 macOS File Provider로 로컬 캐시만 비워 온라인 전용으로 전환한다. 다시 열면 내려받을 수 있으며, 빌드 중에는 로컬 디스크와 Drive 임시 캐시 공간이 필요하다. Google Drive 파일을 직접 삭제하면 클라우드에서도 삭제될 수 있다.

Drive가 닫혀 있거나 연결이 끊겨 복사·확인에 실패해도 빌드 결과는 남는다. 실패가 업로드 이후라면 같은 빌드를 스토어에 다시 올리지 않는다. Drive 연결을 복구한 후 빠진 백업을 다시 만들고 정리를 재시도한다. 기존 빌드의 정리 대상은 먼저 `--dry-run`으로 확인한다. 예:

```sh
python3 Tools/BuildProfiles/archive_build.py GooglePlay build "Builds/GooglePlay/1.0.9-18"
python3 Tools/BuildProfiles/archive_build.py TestFlight build "Builds/TestFlight/Live/1.0.9-218712287"
python3 Tools/BuildProfiles/archive_build.py TestFlight upload "Builds/TestFlight/Live/1.0.9-218712287"
python3 Tools/BuildProfiles/archive_finalize.py TestFlight "Builds/TestFlight/Live/1.0.9-218712287" --dry-run
python3 Tools/BuildProfiles/archive_finalize.py TestFlight "Builds/TestFlight/Live/1.0.9-218712287"
python3 Tools/BuildProfiles/archive_finalize.py GooglePlay "Builds/GooglePlay/1.0.9-18"
```

TestFlight 백업을 복원할 때는 같은 실행의 `build-*.tar.gz`를 먼저 풀고 `upload-*.tar.gz`를 그 위에 풀어 최종 배포 기록을 복원한다. 새 파이프라인은 기존 `Builds` 전체를 소급 업로드하거나 자동 정리하지 않는다.
