# 빠른 서식·기본 글꼴·코드 블록·부분 가림

2026-11-19 구현 및 검증 기록.

- 본문 위에 서식 도구를 표시한다. 부분 선택을 유지한 채 굵게, 기울임, 밑줄, 취소선, 글자색, 목록을 적용한다.
- 설정의 설치 글꼴 목록과 미리보기에서 기본 글꼴을 선택한다. 새 메모부터 적용하며, 구형 설정 파일은 맑은 고딕을 기본으로 읽는다.
- 코드 블록은 문단에 Consolas와 배경색을 적용한다. 연속된 코드 문단의 여러 줄과 들여쓰기를 함께 복사한다. 명령 실행과 구문 강조는 제공하지 않는다.
- 선택한 내용의 가림 표시는 RTF 서식으로 저장한다. 화면 덮개가 선택 강조 위에도 그려진다. ‘눌러 보기’를 누르는 동안만 덮개를 제거하며 문서와 자동 저장 내용은 바꾸지 않는다.
- 마우스/키 해제, 포커스 이탈, 창 비활성화, 컨트롤 해제 시 다시 가린다. 자동 제목, 본문 검색, 복구 미리보기는 가린 원문을 제외한다. 가린 내용의 복사·잘라내기·코드 복사는 차단한다.
- 화면 노출을 줄이는 기능으로, 별도의 비밀번호 인증 잠금은 아니다. 기존 Windows 사용자 계정 DPAPI 암호화 저장을 유지한다.

## 검증

실행 중인 사용자 앱의 EXE가 잠겨 있어 별도 출력 폴더에서 빌드했다. 사용자 앱을 강제 종료하지 않았다.

```powershell
dotnet build tests/WindowsMemo.Tests/WindowsMemo.Tests.csproj --configuration Release --nologo --no-restore -p:BaseOutputPath=artifacts/editor-build/
& './tests/WindowsMemo.Tests/artifacts/editor-build/Release/net10.0-windows/WindowsMemo.Tests.exe' --editor-only
& './tests/WindowsMemo.Tests/artifacts/editor-build/Release/net10.0-windows/WindowsMemo.Tests.exe' --editor-render
```

- 빌드: 경고 0, 오류 0.
- 편집기·설정·목록·본문 검색·복구 UI·미리보기 스케줄링: 45개 검사 통과.
- RTF 왕복, 부분 선택 범위 유지, 가림 실행 취소, 보기 중 저장 데이터 불변, 재실행 후 가림, 구형 설정 호환, 글꼴 저장, 현재/숨긴 메모의 비밀 검색 제외 확인.
- 260×200, 320×300, 480×360의 WPF 렌더를 확인했다. 최소 크기에서도 본문과 스크롤에 접근할 수 있다. 렌더 출력은 테스트 실행 폴더의 `editor-renders`와 `settings-title-renders`에 있다.
- 전체 테스트는 `RecoveryIdentityTests`의 ‘백업만 남은 사본’ 검사에서 미완료 임시 파일 경로를 찾지 못하는 Win32Exception(3)으로 중단됐다. 전체 테스트 통과를 주장하지 않는다.
- 실제 사용자 바탕화면 앱에서의 마우스 드래그·길게 누르기와 Alt+Tab은 이번 실행에서 직접 조작하지 않았다. 선택·키 해제·포커스 이탈은 WPF 입력 이벤트 검사로 확인했다.

적용은 트레이의 ‘모든 메모 저장 후 종료’를 선택한 다음 프로젝트 루트의 ‘메모 실행.cmd’를 실행한다.

## 2026-11-22 원격 변경 통합 후 재검증

- `origin/main`의 `4d7849a`까지 현재 `feat/note-body-search` 브랜치에 병합했다. 병합 커밋은 `c69d90f`다.
- 원격의 날짜별 체크리스트·현재 시각 삽입·메모 관리 화면 개선과 로컬 본문 검색을 함께 유지했다. 미커밋 편집기 작업을 복원하면서 날짜별 새 메모에도 기본 글꼴을 적용하도록 생성 인수를 통합했다.
- 원래 미커밋 파일 13개와 새 파일 4개를 보존했다. 복원 전 스냅샷은 `pre-remote-sync-2026-11-22-editor-privacy` Git stash에도 남겼다.
- `dotnet build WindowsMemo.slnx --configuration Release --nologo -p:RestoreLockedMode=true -p:BaseOutputPath=artifacts/sync-build/`: 경고 0, 오류 0. 기본 실행 파일과 분리된 출력으로 검증했다.
- `dotnet tests/WindowsMemo.Tests/artifacts/sync-build/Release/net10.0-windows/WindowsMemo.Tests.dll`: 전체 181개 검사 통과. 위 11월 19일의 전체 검사 중단 기록 이후 이번 실행에서는 해당 복구 검사도 통과했다.
- 같은 테스트 DLL의 `--crash-probe`: 저장 중단 8개와 새 프로세스 복구 ID 2개 시나리오 통과. 감시 도구의 `--self-test`도 통과했다.
- 초기 샌드박스 실행은 NuGet 설정 접근 및 DPAPI 사용자 프로필 제한으로 실패했다. 빌드와 전체·중단 복구 검사는 승인된 일반 사용자 환경에서 재실행한 결과다.
- 실제 Win+D·IME·마우스 조작·장시간 상주 검증은 이번 자동 검사에 포함되지 않는다. 실행 중인 앱 재시작과 원격 push는 수행하지 않았다.
